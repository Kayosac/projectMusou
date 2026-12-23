using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Musou
{
    /// <summary>
    /// Кровь на земле: одна большая карта вокруг героини. Каждая капля и каждое пятно добавляют в неё немного крови,
    /// соседние сливаются в лужи, лужи в море. Цена не зависит от числа убитых: это всегда одна наклейка HDRP.
    /// Карта закольцована и едет вместе с героиней, дальние края забываются.
    /// </summary>
    public sealed class BloodMap
    {
        private const int Cells = 8;      // карта едет такими кусками
        private const int Coarse = BloodLayJob.Coarse;
        private const int MaxStamps = 8192;

        [StructLayout(LayoutKind.Sequential)]
        public struct Stamp
        {
            public Vector4 place; // xy центр в долях карты, z поворот, w вид (−1 стереть)
            public Vector4 size;  // xy полуразмер в долях карты, z сколько, w высота пола
            public Vector4 seed;
        }

        private static readonly int MapId = Shader.PropertyToID("_BloodMap");
        private static readonly int MapInfoId = Shader.PropertyToID("_BloodMapInfo");
        private static readonly int StampsId = Shader.PropertyToID("_Stamps");
        private static readonly int FirstId = Shader.PropertyToID("_First");
        private static readonly int KeepId = Shader.PropertyToID("_Keep");

        private readonly BloodBook book;
        private readonly Material stampMaterial, groundMaterial;
        private readonly RenderTexture map;
        private readonly GraphicsBuffer buffer;
        private readonly CommandBuffer commands = new CommandBuffer { name = "Blood map" };
        private readonly GameObject host;
        private readonly DecalProjector projector;
        private readonly List<Stamp> wipes = new List<Stamp>(64);
        private NativeList<Stamp> stamps;
        private NativeList<BloodDab> fresh, growing;
        private readonly Vector2Int[] owner = new Vector2Int[Cells * Cells];
        private NativeArray<float> coarse;
        private readonly float side;
        private readonly float baseHeight;
        private Vector2Int centre;
        private float dryClock, shownAt;

        public RenderTexture Texture => map;
        /// <summary>Сюда складывают новые пятна, их заберёт ближайший Lay.</summary>
        internal NativeList<BloodDab> Fresh => fresh;

        public BloodMap(BloodBook book, Vector3 at, bool hidden)
        {
            this.book = book;
            side = Mathf.Max(16f, book.mapMeters);
            baseHeight = at.y;
            stampMaterial = new Material(book.stampShader) { hideFlags = HideFlags.HideAndDontSave };
            // Без инстансинга HDRP не рисует наклейки, а роняет весь кадр в чёрный.
            groundMaterial = new Material(book.groundShader) { hideFlags = HideFlags.HideAndDontSave, enableInstancing = true };
            int pixels = Mathf.Clamp(book.mapPixels, 256, 8192);
            map = new RenderTexture(pixels, pixels, 0, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear)
            {
                name = "Blood map", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave,
            };
            map.Create();
            stamps = new NativeList<Stamp>(MaxStamps, Allocator.Persistent);
            fresh = new NativeList<BloodDab>(2048, Allocator.Persistent);
            growing = new NativeList<BloodDab>(512, Allocator.Persistent);
            coarse = new NativeArray<float>(Coarse * Coarse, Allocator.Persistent);
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxStamps, Marshal.SizeOf<Stamp>());

            host = new GameObject("Кровь на земле") { hideFlags = Flags(hidden) };
            host.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // проектор светит вдоль своей оси Z
            projector = host.AddComponent<DecalProjector>();
            projector.material = groundMaterial;
            projector.pivot = Vector3.zero;
            projector.size = new Vector3(side, side, 40f);
            projector.drawDistance = 1000f;
            projector.fadeScale = 1f;
            projector.enabled = false; // пока на земле сухо, наклейка не стоит ничего
            Clear();
            Follow(at, true);
        }

        /// <summary>
        /// В игре проекторы держим без DontSave. URP заводит учёт наклеек заново при каждой пересборке рендерера и ищет готовые обычным
        /// поиском по сцене, а объекты с DontSave он не находит: наклейка, включённая до первого кадра, молча пропадает.
        /// </summary>
        internal static HideFlags Flags(bool hidden) => hidden ? HideFlags.HideAndDontSave : Application.isPlaying ? HideFlags.None : HideFlags.DontSave;

        public void Dispose()
        {
            commands.Release();
            stamps.Dispose();
            fresh.Dispose();
            growing.Dispose();
            coarse.Dispose();
            buffer.Release();
            map.Release();
            Kill(map);
            Kill(stampMaterial);
            Kill(groundMaterial);
            if (host != null) Kill(host);
        }

        private static void Kill(Object what)
        {
            if (Application.isPlaying) Object.Destroy(what);
            else Object.DestroyImmediate(what);
        }

        /// <summary>Дождаться фоновой задачи, которая может складывать сюда пятна.</summary>
        internal System.Action Settle;

        public void Clear()
        {
            Settle?.Invoke();
            stamps.Clear();
            wipes.Clear();
            growing.Clear();
            fresh.Clear();
            for (int i = 0; i < coarse.Length; i++) coarse[i] = 0f;
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = map;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = before;
        }

        /// <summary>Сколько крови под этой точкой: 0 сухо, от 0,5 лужа.</summary>
        public float WetAt(Vector3 at) => coarse[BloodLayJob.Index(math.frac(new float2(at.x, at.z) / side))];

        /// <summary>Карта едет за героиней рывками по 1/8 стороны. Куски, которые ушли с одного края, чистыми появляются на другом.</summary>
        public void Follow(Vector3 at, bool force = false)
        {
            float step = side / Cells;
            var now = new Vector2Int(Mathf.RoundToInt(at.x / step), Mathf.RoundToInt(at.z / step));
            // Наклейка высотой 40 м: мелкие подскоки героини её не касаются.
            if (force || now != centre || Mathf.Abs(at.y - shownAt) > 2f)
            {
                shownAt = at.y;
                host.transform.position = new Vector3(now.x * step, at.y, now.y * step);
            }
            if (!force && now == centre) return;
            centre = now;
            for (int y = -Cells / 2; y < Cells / 2; y++)
            for (int x = -Cells / 2; x < Cells / 2; x++)
            {
                var cell = new Vector2Int(now.x + x, now.y + y);
                int i = Mod(cell.x), j = Mod(cell.y), index = j * Cells + i;
                if (owner[index] == cell && !force) continue;
                owner[index] = cell;
                wipes.Add(new Stamp
                {
                    place = new Vector4((i + 0.5f) / Cells, (j + 0.5f) / Cells, 0f, -1f),
                    size = new Vector4(0.5f / Cells, 0.5f / Cells, 0f, 0f),
                });
                const int n = Coarse / Cells;
                for (int b = 0; b < n; b++)
                for (int a = 0; a < n; a++) coarse[(j * n + b) * Coarse + i * n + a] = 0f;
            }
        }

        private static int Mod(int a) => ((a % Cells) + Cells) % Cells;

        /// <summary>Готовит слои этого кадра в фоне. Когда закончит, зовём Paint.</summary>
        internal JobHandle Lay(float dt, JobHandle after) => new BloodLayJob
        {
            fresh = fresh, growing = growing, stamps = stamps, coarse = coarse, middle = new float2(centre.x, centre.y) * (side / Cells), side = side, height = baseHeight, dt = dt, max = MaxStamps - Cells * Cells,
        }.Schedule(after);

        public void Paint(float dt)
        {
            bool dries = false;
            if (book.dry > 0f)
            {
                dryClock += dt;
                dries = dryClock > 0.25f;
            }
            if (stamps.Length == 0 && wipes.Count == 0 && !dries) return;

            if (stamps.Length > 0 && !projector.enabled) projector.enabled = true;
            int first = Mathf.Min(wipes.Count, Cells * Cells), total = first + stamps.Length;
            if (first > 0) buffer.SetData(wipes, 0, 0, first);
            if (total > first) buffer.SetData(stamps.AsArray(), 0, first, stamps.Length);
            commands.Clear();
            commands.SetRenderTarget(map);
            commands.SetGlobalBuffer(StampsId, buffer);
            commands.SetGlobalFloat(FirstId, 0f);
            if (first > 0) commands.DrawProcedural(Matrix4x4.identity, stampMaterial, 1, MeshTopology.Triangles, first * 6);
            if (dries)
            {
                float keep = Mathf.Pow(0.5f, dryClock / book.dry);
                commands.SetGlobalFloat(KeepId, keep);
                commands.DrawProcedural(Matrix4x4.identity, stampMaterial, 2, MeshTopology.Triangles, 6);
                for (int i = 0; i < coarse.Length; i++) coarse[i] *= keep;
                dryClock = 0f;
            }
            if (total > first)
            {
                commands.SetGlobalFloat(FirstId, first);
                commands.DrawProcedural(Matrix4x4.identity, stampMaterial, 0, MeshTopology.Triangles, (total - first) * 6);
            }
            Graphics.ExecuteCommandBuffer(commands);
            stamps.Clear();
            wipes.Clear();
        }

        /// <summary>Цвета и карта для наклейки. Зовём каждый кадр, чтобы ручки в книге работали на ходу.</summary>
        public void Dress()
        {
            groundMaterial.SetTexture(MapId, map);
            groundMaterial.SetVector(MapInfoId, new Vector4(1f / side, 1f / map.width, baseHeight, book.drip));
            Color c = book.color.linear;
            groundMaterial.SetVector("_Color", new Vector4(c.r, c.g, c.b, book.wet));
        }
    }
}
