using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>Один дальний враг: где стоит и какой готовый кадр показывает.</summary>
    public struct CrowdInstance
    {
        public float3 Pos;
        /// <summary>Наклон земли под ним, для врагов на висящих кусках. Не задан — стоит прямо.</summary>
        public quaternion Tilt;
        public float Yaw, Scale;
        public int Frame;
        /// <summary>Личное число врага, 0–1. От него зависит облик.</summary>
        public float Seed;

        /// <summary>Личный множитель расстояния. Размывает границу подробности, иначе по толпе бежит ровная линия смены мешей.</summary>
        internal float Far => 0.9f + Seed * 0.2f;
        internal bool Upright => math.all(Tilt.value == 0f);
    }

    /// <summary>
    /// Рисует дальнюю толпу через BatchRendererGroup. Кого видно, считает фоновая задача, отдельно для камеры и для каждого
    /// каскада теней, поэтому главный поток почти свободен, а в каскад попадают только те, чья тень в нём лежит.
    /// В тень всегда идёт самый простой меш: на глаз её не отличить.
    /// Лежит отдельной сборкой, потому что без unsafe тут нельзя, а включать его всему проекту незачем.
    /// </summary>
    public sealed unsafe class CrowdBatch : IDisposable
    {
        private const float BodyMiddle = 0.85f, BodyRadius = 1.5f; // с запасом на вытянутые руки и на клипы появления
        private const int HeadBytes = 64, MatrixBytes = 48, SeedBytes = 4; // первые 64 байта нулевые: оттуда шейдер берёт всё, чего ему не дали
        private const uint PerInstance = 0x80000000;

        /// <summary>Подмеш это кадр и материал: кадр * число материалов + материал.</summary>
        public struct Detail
        {
            public Mesh Mesh;
            public Material[] Materials;
        }

        private struct Part
        {
            public BatchMeshID Mesh;
            public BatchMaterialID Material;
        }

        private struct Split
        {
            public int FirstPlane, PlaneCount;
            /// <summary>Сфера каскада в осях света.</summary>
            public float4 Sphere;
            public float Core;
        }

        private readonly int frames;
        private readonly byte layer;
        private readonly uint renderingLayers;
        private readonly BatchRendererGroup group;
        private readonly int depth; // сколько подробностей у каждого облика
        private NativeArray<Part> parts;
        private NativeArray<int2> partsOf; // облик * depth + подробность: первый материал и сколько их
        private NativeArray<float> edges;
        private NativeArray<CrowdInstance> instances;
        private NativeArray<float4> data;
        private NativeArray<float> seeds;
        private NativeArray<float3> bounds;
        private GraphicsBuffer buffer;
        private BatchID batch;
        private JobHandle pending;
        private int count;
        private float simpleFrom, shadowRange;

        /// <summary>Какой облик у врага с таким личным числом. Один и тот же у живого, у дальнего и у летящего.</summary>
        /// <param name="edges">До какой доли идёт каждый облик, по нарастающей, последняя 1.</param>
        public static int GuiseOf(NativeArray<float> edges, float seed)
        {
            float luck = math.frac(seed * 977.13f); // своя случайность: рост, темп и характер берут то же число
            int guise = 0;
            while (guise < edges.Length - 1 && luck >= edges[guise]) guise++;
            return guise;
        }

        /// <param name="guises">Облики. У каждого подробности от подробной к простой, у всех поровну. Пустой — этого облика в толпе не бывает.</param>
        /// <param name="edges">До какой доли идёт каждый облик, смотри GuiseOf.</param>
        public CrowdBatch(Detail[][] guises, float[] edges, int frames, int layer)
        {
            this.frames = frames;
            this.edges = new NativeArray<float>(edges, Allocator.Persistent);
            this.layer = (byte)layer;
            group = new BatchRendererGroup(Cull, IntPtr.Zero);
            group.SetEnabledViewTypes(new[] { BatchCullingViewType.Camera, BatchCullingViewType.Light });
            int total = 0;
            Material any = null;
            foreach (Detail[] details in guises)
            {
                depth = Mathf.Max(depth, details.Length);
                foreach (Detail detail in details)
                {
                    total += detail.Materials.Length;
                    any = detail.Materials[0];
                }
            }
            parts = new NativeArray<Part>(total, Allocator.Persistent);
            partsOf = new NativeArray<int2>(guises.Length * depth, Allocator.Persistent);
            for (int g = 0, next = 0; g < guises.Length; g++)
                for (int d = 0; d < guises[g].Length; d++)
                {
                    Detail detail = guises[g][d];
                    partsOf[g * depth + d] = new int2(next, detail.Materials.Length);
                    BatchMeshID mesh = group.RegisterMesh(detail.Mesh);
                    foreach (Material material in detail.Materials) parts[next++] = new Part { Mesh = mesh, Material = group.RegisterMaterial(material) };
                }
            renderingLayers = new RenderParams(any).renderingLayerMask;
            bounds = new NativeArray<float3>(2, Allocator.Persistent);
        }

        public void Dispose()
        {
            pending.Complete();
            group.Dispose();
            buffer?.Dispose();
            parts.Dispose();
            partsOf.Dispose();
            edges.Dispose();
            bounds.Dispose();
            if (!instances.IsCreated) return;
            instances.Dispose();
            data.Dispose();
            seeds.Dispose();
        }

        public void Reserve(int capacity)
        {
            if (instances.IsCreated && instances.Length >= capacity) return;
            pending.Complete();
            count = 0;
            if (instances.IsCreated)
            {
                group.RemoveBatch(batch);
                buffer.Dispose();
                instances.Dispose();
                data.Dispose();
                seeds.Dispose();
            }
            instances = new NativeArray<CrowdInstance>(capacity, Allocator.Persistent);
            int bytes = HeadBytes + MatrixBytes * capacity * 2;
            data = new NativeArray<float4>(bytes / 16, Allocator.Persistent);
            seeds = new NativeArray<float>(capacity, Allocator.Persistent);
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Raw, (bytes + SeedBytes * capacity) / 4, 4);
            buffer.SetData(data);
            using var properties = new NativeArray<MetadataValue>(3, Allocator.Temp)
            {
                [0] = new MetadataValue { NameID = Shader.PropertyToID("unity_ObjectToWorld"), Value = PerInstance | HeadBytes },
                [1] = new MetadataValue { NameID = Shader.PropertyToID("unity_WorldToObject"), Value = PerInstance | (uint)(HeadBytes + MatrixBytes * capacity) },
                [2] = new MetadataValue { NameID = Shader.PropertyToID("_Seed"), Value = PerInstance | (uint)bytes }, // по нему шейдер делает врагов непохожими
            };
            batch = group.AddBatch(properties, buffer.bufferHandle);
        }

        /// <summary>Сюда складывать врагов перед Submit.</summary>
        public NativeArray<CrowdInstance> Fill()
        {
            pending.Complete(); // прошлый кадр ещё мог их читать
            return instances;
        }

        /// <summary>Показать первых amount врагов из Fill.</summary>
        /// <param name="simple">С какого расстояния до камеры рисовать самым простым мешем, м.</param>
        /// <param name="shadows">Дальше этого тень не нужна, м.</param>
        public void Submit(int amount, float simple, float shadows)
        {
            count = amount;
            simpleFrom = simple;
            shadowRange = shadows;
            if (amount == 0) return;
            new PackJob { Count = amount, Capacity = instances.Length, Instances = instances, Data = data, Seeds = seeds, Bounds = bounds }.Run();
            int head = HeadBytes / 16, second = head + instances.Length * 3;
            buffer.SetData(data, head, head, amount * 3);
            buffer.SetData(data, second, second, amount * 3);
            buffer.SetData(seeds, 0, data.Length * 4, amount);
            var box = new Bounds();
            box.SetMinMax(bounds[0], bounds[1]);
            group.SetGlobalBounds(box);
        }

        private JobHandle Cull(BatchRendererGroup owner, BatchCullingContext context, BatchCullingOutput output, IntPtr user)
        {
            if (count == 0) return default;
            bool light = context.viewType == BatchCullingViewType.Light;
            var planes = new NativeArray<float4>(context.cullingPlanes.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < planes.Length; i++) planes[i] = new float4(context.cullingPlanes[i].normal, context.cullingPlanes[i].distance);

            float3x3 toLight = math.transpose((float3x3)(float4x4)context.localToWorldMatrix);
            var splits = new NativeArray<Split>(context.cullingSplits.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            bool cascades = light && splits.Length > 1;
            for (int i = 0; i < splits.Length; i++)
            {
                CullingSplit split = context.cullingSplits[i];
                cascades &= split.sphereRadius > 0f;
                splits[i] = new Split
                {
                    FirstPlane = split.cullingPlaneOffset, PlaneCount = split.cullingPlaneCount,
                    Sphere = new float4(math.mul(toLight, split.sphereCenter), split.sphereRadius), Core = split.sphereRadius * split.cascadeBlendCullingFactor,
                };
            }
            JobHandle job = new CullJob
            {
                Count = count, Frames = frames, Depth = depth, Layer = layer, RenderingLayers = renderingLayers, Batch = batch,
                Light = light, Cascades = cascades, ToLight = toLight, FirstReceiver = context.receiverPlaneOffset, ReceiverCount = context.receiverPlaneCount,
                Eye = context.lodParameters.cameraPosition, SimpleFrom = simpleFrom, ShadowRange = shadowRange,
                Instances = instances, Planes = planes, Splits = splits, Parts = parts, PartsOf = partsOf, Edges = edges, Output = output.drawCommands,
            }.Schedule();
            planes.Dispose(job);
            splits.Dispose(job);
            pending = JobHandle.CombineDependencies(pending, job);
            return job;
        }

        /// <summary>Раскладывает места врагов так, как их ждёт шейдер.</summary>
        [BurstCompile]
        private struct PackJob : IJob
        {
            public int Count, Capacity;
            [ReadOnly] public NativeArray<CrowdInstance> Instances;
            [WriteOnly] public NativeArray<float4> Data;
            [WriteOnly] public NativeArray<float> Seeds;
            [WriteOnly] public NativeArray<float3> Bounds;

            public void Execute()
            {
                float3 low = float.MaxValue, high = float.MinValue;
                int place = HeadBytes / 16, back = place + Capacity * 3;
                for (int i = 0; i < Count; i++, place += 3, back += 3)
                {
                    CrowdInstance a = Instances[i];
                    Seeds[i] = a.Seed;
                    float3x3 turn = float3x3.RotateY(a.Yaw);
                    if (!a.Upright) turn = math.mul(new float3x3(a.Tilt), turn);
                    Write(place, turn.c0 * a.Scale, turn.c1 * a.Scale, turn.c2 * a.Scale, a.Pos);
                    float3x3 undo = math.transpose(turn) * (1f / a.Scale);
                    Write(back, undo.c0, undo.c1, undo.c2, -math.mul(undo, a.Pos));
                    low = math.min(low, a.Pos);
                    high = math.max(high, a.Pos);
                }
                Bounds[0] = low - 2.5f;
                Bounds[1] = high + 2.5f;
            }

            private void Write(int at, float3 x, float3 y, float3 z, float3 w)
            {
                Data[at] = new float4(x, y.x);
                Data[at + 1] = new float4(y.yz, z.xy);
                Data[at + 2] = new float4(z.z, w);
            }
        }

        /// <summary>Отбирает видимых и складывает в пачки: одна пачка это один облик, один кадр клипа и один набор каскадов.</summary>
        [BurstCompile]
        private struct CullJob : IJob
        {
            public int Count, Frames, Depth, FirstReceiver, ReceiverCount;
            public byte Layer;
            public uint RenderingLayers;
            public BatchID Batch;
            public bool Light, Cascades;
            public float3x3 ToLight;
            public float3 Eye;
            public float SimpleFrom, ShadowRange;
            [ReadOnly] public NativeArray<CrowdInstance> Instances;
            [ReadOnly] public NativeArray<float4> Planes;
            [ReadOnly] public NativeArray<Split> Splits;
            [ReadOnly] public NativeArray<Part> Parts;
            [ReadOnly] public NativeArray<int2> PartsOf;
            [ReadOnly] public NativeArray<float> Edges;
            public NativeArray<BatchCullingOutputDrawCommands> Output;

            public void Execute()
            {
                // Каскадов не больше четырёх. Если частей вдруг больше, рисуем во все.
                int bits = Splits.Length <= 4 ? Splits.Length : 0, masks = 1 << bits, whole = (1 << Splits.Length) - 1;
                var counts = new NativeArray<int>(PartsOf.Length * Frames * masks, Allocator.Temp);
                var bucketOf = new NativeArray<int>(Count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                int visible = 0;
                for (int i = 0; i < Count; i++)
                {
                    bucketOf[i] = -1;
                    CrowdInstance a = Instances[i];
                    float distance = math.distance(a.Pos, Eye);
                    if (Light && distance > ShadowRange) continue;
                    var middle = new float3(0f, BodyMiddle * a.Scale, 0f);
                    float3 center = a.Pos + (a.Upright ? middle : math.mul(a.Tilt, middle));
                    float radius = BodyRadius * a.Scale;
                    int mask = Seen(center, radius);
                    if (mask != 0 && Cascades) mask &= Cast(center, radius);
                    if (mask == 0) continue;
                    int detail = GuiseOf(Edges, a.Seed) * Depth + (Light || distance * a.Far > SimpleFrom ? Depth - 1 : 0);
                    int bucket = (detail * Frames + a.Frame) * masks + (bits > 0 ? mask : 0);
                    // Маска никогда не ноль, поэтому последняя сдвигается на его место.
                    if (bits > 0) bucket--;
                    bucketOf[i] = bucket;
                    counts[bucket]++;
                    visible++;
                }
                if (visible == 0) return;

                int commands = 0;
                for (int bucket = 0; bucket < counts.Length; bucket++)
                    if (counts[bucket] > 0) commands += PartsOf[bucket / (Frames * masks)].y;

                var result = new BatchCullingOutputDrawCommands
                {
                    drawCommands = Take<BatchDrawCommand>(commands), drawCommandCount = commands,
                    visibleInstances = Take<int>(visible), visibleInstanceCount = visible,
                    drawRanges = Take<BatchDrawRange>(1), drawRangeCount = 1,
                };
                result.drawRanges[0] = new BatchDrawRange
                {
                    drawCommandsType = BatchDrawCommandType.Direct, drawCommandsBegin = 0, drawCommandsCount = (uint)commands,
                    filterSettings = new BatchFilterSettings
                    {
                        renderingLayerMask = RenderingLayers, layer = Layer, receiveShadows = true,
                        shadowCastingMode = ShadowCastingMode.On, motionMode = MotionVectorGenerationMode.Camera,
                    },
                };
                for (int bucket = 0, start = 0, command = 0; bucket < counts.Length; bucket++)
                {
                    int amount = counts[bucket];
                    counts[bucket] = start;
                    if (amount == 0) continue;
                    int detail = bucket / (Frames * masks), frame = bucket / masks % Frames;
                    int mask = bits > 0 ? bucket % masks + 1 : whole;
                    int2 of = PartsOf[detail];
                    for (int part = 0; part < of.y; part++)
                        result.drawCommands[command++] = new BatchDrawCommand
                        {
                            visibleOffset = (uint)start, visibleCount = (uint)amount, batchID = Batch, materialID = Parts[of.x + part].Material,
                            meshID = Parts[of.x + part].Mesh, submeshIndex = (ushort)(frame * of.y + part), splitVisibilityMask = (ushort)mask,
                        };
                    start += amount;
                }
                for (int i = 0; i < Count; i++)
                    if (bucketOf[i] >= 0) result.visibleInstances[counts[bucketOf[i]]++] = i;
                Output[0] = result;
            }

            private static T* Take<T>(int amount) where T : unmanaged =>
                (T*)UnsafeUtility.Malloc(UnsafeUtility.SizeOf<T>() * (long)amount, UnsafeUtility.AlignOf<T>(), Allocator.TempJob);

            /// <summary>В какие части вида попадает шар.</summary>
            private int Seen(float3 center, float radius)
            {
                int mask = 0;
                for (int s = 0; s < Splits.Length; s++)
                {
                    Split split = Splits[s];
                    bool inside = true;
                    for (int p = split.FirstPlane; p < split.FirstPlane + split.PlaneCount && inside; p++)
                        inside = math.dot(Planes[p].xyz, center) + Planes[p].w >= -radius;
                    if (inside) mask |= 1 << s;
                }
                return mask;
            }

            /// <summary>
            /// В какие каскады ложится тень. Тот же расчёт, что у самой Unity (ReceiverSphereCuller): тень тянется капсулой вдоль света,
            /// и если она целиком внутри сердцевины ближнего каскада, в остальные её рисовать незачем.
            /// </summary>
            private int Cast(float3 center, float radius)
            {
                float3 way = math.transpose(ToLight).c2;
                float reach = float.MaxValue;
                for (int p = FirstReceiver; p < FirstReceiver + ReceiverCount; p++)
                {
                    float4 plane = Planes[p];
                    float facing = -math.dot(plane.xyz, way);
                    if (facing < 0f) continue; // тень уходит через те плоскости, что смотрят на свет
                    float cos = math.max(math.abs(facing), 0.001f), sin = math.sqrt(math.max(1f - cos * cos, 0f));
                    reach = math.min(reach, (math.dot(plane.xyz, center) + plane.w) / cos + radius * sin / cos);
                }
                reach = math.max(reach, 0f);

                float3 at = math.mul(ToLight, center);
                int mask = 0;
                for (int s = 0; s < Splits.Length; s++)
                {
                    Split split = Splits[s];
                    float3 offset = at - split.Sphere.xyz;
                    float touch = radius + split.Sphere.w, depth = touch * touch - math.lengthsq(offset.xy);
                    if (depth < 0f || offset.z > 0f && offset.z * offset.z > depth) continue;
                    mask |= 1 << s;
                    float core = split.Core - radius;
                    float farthest = math.max(math.lengthsq(offset), math.lengthsq(offset + new float3(0f, 0f, reach)));
                    if (core > 0f && farthest < core * core) break;
                }
                return mask;
            }
        }
    }
}
