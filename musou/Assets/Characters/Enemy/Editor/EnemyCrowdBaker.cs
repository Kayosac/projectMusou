using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou.EditorTools
{
    /// <summary>
    /// Готовит врага для толпы: упрощает модель и запекает кадры Idle, Run и всех клипов появления в готовые меши.
    /// Берёт всё из Enemy.prefab. Когда меняется модель, клипы или префаб, перепекает сам.
    /// </summary>
    public static class EnemyCrowdBaker
    {
        public const string PrefabPath = Root + "/Enemy.prefab";
        public const string BakePath = Folder + "/EnemyCrowdBake.asset";

        private const string Root = "Assets/Characters/Enemy";
        private const string Folder = Root + "/Crowd";
        private const string LogPath = "Logs/EnemyCrowdBake.log";
        private const int IdleFrames = 72, RunFrames = 24;
        private const float BirthFramesPerSecond = 12f;
        // Треугольники: ближние живые враги, средние и дальние из толпы.
        private const int PuppetTriangles = 10000, NearTriangles = 3500, SimpleTriangles = 900;

        [StructLayout(LayoutKind.Sequential)]
        private struct Plain
        {
            public half4 Position;
            public uint Normal;
        }

        /// <summary>То же с развёрткой: нужна, только если на материалах есть текстуры.</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct Textured
        {
            public half4 Position;
            public uint Normal, Tangent;
            public half2 Uv;
        }

        private static readonly VertexAttributeDescriptor
            PositionLayout = new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float16, 4),
            NormalLayout = new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            TangentLayout = new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm8, 4),
            UvLayout = new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2);

        /// <summary>Все меши врага одной кучей, в пространстве корня префаба.</summary>
        private sealed class Shape
        {
            public readonly List<Vector3> Positions = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector4> Tangents = new List<Vector4>();
        }

        private static readonly StringBuilder Report = new StringBuilder();

        [MenuItem("Musou/Enemy/Запечь толпу")]
        private static void BakeFromMenu() => Bake();

        public static EnemyCrowdBake Bake()
        {
            Report.Clear();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            GameObject body = null;
            try
            {
                EditorUtility.DisplayProgressBar("Толпа", "Запекаю врага", 0.1f);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                if (prefab == null) throw new FileNotFoundException("Нет префаба врага", PrefabPath);
                body = UnityEngine.Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
                body.hideFlags = HideFlags.HideAndDontSave;
                EnemyCrowdBake result = Bake(body);
                Log("OK, " + watch.ElapsedMilliseconds + " ms");
                Debug.Log("[Crowd] Толпа запечена: " + BakePath);
                EnemyCutsBaker.Bake(); // куски режутся из той же облегчённой модели
                return result;
            }
            catch (Exception e)
            {
                Log("FAILED " + e);
                Debug.LogException(e);
                return null;
            }
            finally
            {
                if (body != null) UnityEngine.Object.DestroyImmediate(body);
                EditorUtility.ClearProgressBar();
                Directory.CreateDirectory("Logs");
                File.WriteAllText(LogPath, Report.ToString());
            }
        }

        private static void Log(string line) => Report.AppendLine(line);

        private static EnemyCrowdBake Bake(GameObject body)
        {
            var animator = body.GetComponentInChildren<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;
            SkinnedMeshRenderer[] skins = body.GetComponentsInChildren<SkinnedMeshRenderer>();
            AnimationClip idle = Clip(animator, "Idle"), run = Clip(animator, "Run");

            // Общий список вершин и треугольников: скины один за другим.
            var corners = new List<int>();
            var groups = new List<int>();
            var uvs = new List<Vector2>();
            var materials = new List<Material>();
            var skinOfGroup = new List<(int skin, int part)>();
            var starts = new int[skins.Length + 1];
            var scratch = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            for (int s = 0; s < skins.Length; s++)
            {
                skins[s].BakeMesh(scratch, true);
                int vertices = scratch.vertexCount;
                starts[s + 1] = starts[s] + vertices;
                Vector2[] uv = scratch.uv;
                uvs.AddRange(uv.Length == vertices ? uv : new Vector2[vertices]);
                Material[] used = skins[s].sharedMaterials;
                for (int part = 0; part < scratch.subMeshCount; part++)
                {
                    int[] triangles = scratch.GetTriangles(part);
                    foreach (int v in triangles) corners.Add(v + starts[s]);
                    int group = skinOfGroup.Count;
                    skinOfGroup.Add((s, part));
                    materials.Add(used[math.min(part, used.Length - 1)]);
                    for (int t = 0; t < triangles.Length / 3; t++) groups.Add(group);
                }
            }
            Log("source " + corners.Count / 3 + " triangles, " + starts[skins.Length] + " vertices, " + skins.Length + " skins");

            Shape Pose(string state, float phase, int kind = 0)
            {
                if (state.StartsWith("Spawn")) animator.SetFloat("SpawnKind", kind);
                animator.Play(state, 0, phase);
                animator.Update(0f);
                return Capture(skins, scratch);
            }

            // Упрощаем сразу по нескольким позам, чтобы суставы в движении не ломались.
            Shape[] samples = { Pose("Run", 0.05f), Pose("Run", 0.3f), Pose("Run", 0.65f), Pose("Idle", 0.4f) };
            Bounds size = Fit(samples[3].Positions);
            Log("idle pose size " + size.size + " from " + size.min);
            if (size.size.y < 0.8f || size.size.y > 3.5f) throw new InvalidOperationException("Странный размер врага в позе: " + size.size);
            float moved = 0f;
            for (int v = 0; v < samples[0].Positions.Count; v += 97) moved = math.max(moved, Vector3.Distance(samples[0].Positions[v], samples[2].Positions[v]));
            Log("run pose moves up to " + moved.ToString("F2") + " m");
            if (moved < 0.05f) throw new InvalidOperationException("Клип Run не двигает модель: позы одинаковые");

            EditorUtility.DisplayProgressBar("Толпа", "Упрощаю модель", 0.3f);
            EnemyCrowdReducer.Result[] reduced = EnemyCrowdReducer.Reduce(
                samples.Select(p => p.Positions.ToArray()).ToArray(), samples[0].Normals.ToArray(),
                corners.ToArray(), groups.ToArray(), new[] { PuppetTriangles, NearTriangles, SimpleTriangles });
            Log("reduced " + string.Join(" / ", reduced.Select(r => r.Groups.Length)));

            EditorUtility.DisplayProgressBar("Толпа", "Запекаю кадры", 0.6f);
            Material[] unique = materials.Distinct().ToArray();
            int[] slot = materials.Select(m => Array.IndexOf(unique, m)).ToArray();
            // Дальним хватит одного материала, того, которым покрыто больше всего.
            int main = groups.GroupBy(g => slot[g]).OrderByDescending(g => g.Count()).First().Key;
            var near = new Cut(reduced[1], g => slot[g]);
            var simple = new Cut(reduced[2], g => main);

            var frames = new List<Shape>();
            for (int i = 0; i < IdleFrames; i++) frames.Add(Pose("Idle", (float)i / IdleFrames));
            for (int i = 0; i < RunFrames; i++) frames.Add(Pose("Run", (float)i / RunFrames));
            var births = new List<EnemyCrowdBake.Birth>();
            int fromGround = 0;
            foreach (string state in new[] { "Spawn_Ground", "Spawn_Wall" })
            {
                for (int i = 0; ; i++)
                {
                    AnimationClip clip = Find(animator, i == 0 ? state : state + "_" + (i + 1));
                    if (clip == null) break;
                    // В дереве аниматора за каждым клипом стоит его зеркальная копия, поэтому номер варианта вдвое больше.
                    var birth = new EnemyCrowdBake.Birth { firstFrame = frames.Count, frames = Mathf.CeilToInt(clip.length * BirthFramesPerSecond), length = clip.length, kind = i * 2 };
                    for (int f = 0; f < birth.frames; f++) frames.Add(Pose(state, (float)f / birth.frames, birth.kind));
                    birth.toIdle = Closest(simple, frames, Pose(state, 0.94f, birth.kind));
                    births.Add(birth);
                    Bounds start = Fit(frames[birth.firstFrame].Positions), end = Fit(frames[frames.Count - 1].Positions);
                    Log("birth " + clip.name + " " + clip.length.ToString("F2") + " s, " + birth.frames + " frames, top at start " + start.max.y.ToString("F2")
                        + ", front at start " + start.max.z.ToString("F2") + ", feet at end " + end.min.y.ToString("F2") + ", height at end " + end.max.y.ToString("F2"));
                }
                if (state == "Spawn_Ground") fromGround = births.Count;
            }
            if (fromGround == 0 || births.Count == fromGround) throw new InvalidOperationException("В Enemy.controller нет клипов появления Spawn_Ground и Spawn_Wall");

            EnemyCrowdBake bake = OpenAsset();
            bake.idleFrames = IdleFrames;
            bake.runFrames = RunFrames;
            bake.births = births.ToArray();
            bake.groundBirths = fromGround;
            bake.idleLength = idle.length;
            bake.runLength = run.length;
            bake.materials = unique.Select(m => Keep(bake, new Material(m) { name = m.name + "_Crowd", enableInstancing = true })).ToArray();
            bool textured = unique.Any(m => m.GetTexturePropertyNames().Any(t => m.GetTexture(t) != null));
            bake.details = new[] { Detail(bake, "Near", near, frames, uvs, textured), Detail(bake, "Simple", simple, frames, uvs, textured) };
            bake.puppetMeshes = Puppets(bake, skins, starts, skinOfGroup, reduced[0]);
            var whole = new Cut(reduced[0], g => slot[g]);
            bake.puppetWhole = Merge(bake, "Whole", skins, starts, whole, textured);
            bake.wholeMaterials = whole.Materials.Select(m => skinOfGroup[Array.IndexOf(slot, m)]).Select(p => new Vector2Int(p.skin, p.part)).ToArray();
            bake.puppetShade = Merge(bake, "Shade", skins, starts, new Cut(reduced[1], g => 0), false);
            Match(bake, simple, frames);
            UnityEngine.Object.DestroyImmediate(scratch);

            EditorUtility.SetDirty(bake);
            AssetDatabase.SaveAssetIfDirty(bake);
            Log("materials " + string.Join(", ", unique.Select(m => m.name)) + "; near " + near.Vertices.Length + " vertices, simple " + simple.Vertices.Length
                + ", frames " + frames.Count + ", textured " + textured);
            return bake;
        }

        private static AnimationClip Find(Animator animator, string name) =>
            animator.runtimeAnimatorController.animationClips.FirstOrDefault(c => c.name == name);

        private static AnimationClip Clip(Animator animator, string name)
        {
            AnimationClip clip = Find(animator, name);
            if (clip == null) throw new InvalidOperationException("В Enemy.controller нет клипа " + name);
            Log("clip " + name + " " + clip.length.ToString("F3") + " s");
            return clip;
        }

        private static Shape Capture(SkinnedMeshRenderer[] skins, Mesh scratch)
        {
            var shape = new Shape();
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            foreach (SkinnedMeshRenderer skin in skins)
            {
                skin.BakeMesh(scratch, true);
                Matrix4x4 toRoot = skin.transform.localToWorldMatrix;
                scratch.GetVertices(positions);
                scratch.GetNormals(normals);
                scratch.GetTangents(tangents);
                for (int v = 0; v < positions.Count; v++)
                {
                    shape.Positions.Add(toRoot.MultiplyPoint3x4(positions[v]));
                    shape.Normals.Add(normals.Count > 0 ? toRoot.MultiplyVector(normals[v]).normalized : Vector3.up);
                    Vector3 along = tangents.Count > 0 ? toRoot.MultiplyVector(tangents[v]).normalized : Vector3.right;
                    shape.Tangents.Add(new Vector4(along.x, along.y, along.z, tangents.Count > 0 ? tangents[v].w : 1f));
                }
            }
            return shape;
        }

        private static Bounds Fit(List<Vector3> points)
        {
            var bounds = new Bounds(points[0], Vector3.zero);
            foreach (Vector3 p in points) bounds.Encapsulate(p);
            return bounds;
        }

        /// <summary>Какие вершины остались после упрощения и как они соединены. Один на все кадры.</summary>
        private sealed class Cut
        {
            public readonly int[] Vertices, Materials;
            public readonly int[][] Triangles;

            public Cut(EnemyCrowdReducer.Result reduced, Func<int, int> materialOf)
            {
                var index = new Dictionary<int, int>();
                var parts = new SortedDictionary<int, List<int>>();
                for (int t = 0; t < reduced.Groups.Length; t++)
                {
                    int material = materialOf(reduced.Groups[t]);
                    if (!parts.TryGetValue(material, out List<int> part)) parts[material] = part = new List<int>();
                    for (int k = 0; k < 3; k++)
                    {
                        int source = reduced.Corners[t * 3 + k];
                        if (!index.TryGetValue(source, out int v)) index[source] = v = index.Count;
                        part.Add(v);
                    }
                }
                Vertices = index.OrderBy(p => p.Value).Select(p => p.Key).ToArray();
                Materials = parts.Keys.ToArray();
                Triangles = parts.Values.Select(p => p.ToArray()).ToArray();
            }
        }

        private static EnemyCrowdBake.Detail Detail(EnemyCrowdBake bake, string name, Cut cut, List<Shape> frames, List<Vector2> uvs, bool textured)
        {
            int size = cut.Vertices.Length, parts = cut.Triangles.Length;
            var mesh = new Mesh { name = name };
            var bounds = new Bounds[frames.Count];
            var plain = new Plain[textured ? 0 : size * frames.Count];
            var full = new Textured[textured ? size * frames.Count : 0];
            for (int f = 0; f < frames.Count; f++)
            {
                bounds[f] = new Bounds(frames[f].Positions[cut.Vertices[0]], Vector3.zero);
                for (int i = 0; i < size; i++)
                {
                    int v = cut.Vertices[i];
                    Vector3 p = frames[f].Positions[v], n = frames[f].Normals[v];
                    bounds[f].Encapsulate(p);
                    var position = new half4(new float4(p.x, p.y, p.z, 1f));
                    uint normal = Pack(new Vector4(n.x, n.y, n.z, 0f));
                    if (textured) full[f * size + i] = new Textured { Position = position, Normal = normal, Tangent = Pack(frames[f].Tangents[v]), Uv = new half2(new float2(uvs[v].x, uvs[v].y)) };
                    else plain[f * size + i] = new Plain { Position = position, Normal = normal };
                }
            }
            if (textured)
            {
                mesh.SetVertexBufferParams(full.Length, PositionLayout, NormalLayout, TangentLayout, UvLayout);
                mesh.SetVertexBufferData(full, 0, 0, full.Length);
            }
            else
            {
                mesh.SetVertexBufferParams(plain.Length, PositionLayout, NormalLayout);
                mesh.SetVertexBufferData(plain, 0, 0, plain.Length);
            }

            // Треугольники одни на все кадры: кадр выбирает только сдвиг по вершинам.
            ushort[] indices = cut.Triangles.SelectMany(t => t).Select(i => (ushort)i).ToArray();
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length, MeshUpdateFlags.DontValidateIndices);
            mesh.subMeshCount = frames.Count * parts;
            Bounds all = bounds[0];
            for (int f = 0; f < frames.Count; f++)
            {
                all.Encapsulate(bounds[f]);
                for (int part = 0, start = 0; part < parts; start += cut.Triangles[part++].Length)
                    mesh.SetSubMesh(f * parts + part, new SubMeshDescriptor(start, cut.Triangles[part].Length)
                    {
                        baseVertex = f * size, firstVertex = f * size, vertexCount = size, bounds = bounds[f],
                    }, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            }
            mesh.bounds = all;
            return new EnemyCrowdBake.Detail { triangles = indices.Length / 3, materials = cut.Materials, mesh = Keep(bake, mesh) };
        }

        private static uint Pack(Vector4 v)
        {
            uint Byte(float x) => (byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(x, -1f, 1f) * 127f);
            return Byte(v.x) | Byte(v.y) << 8 | Byte(v.z) << 16 | Byte(v.w) << 24;
        }

        /// <summary>Для ближних врагов: те же кости и веса, только треугольников меньше.</summary>
        private static Mesh[] Puppets(EnemyCrowdBake bake, SkinnedMeshRenderer[] skins, int[] starts, List<(int skin, int part)> skinOfGroup, EnemyCrowdReducer.Result reduced)
        {
            var result = new Mesh[skins.Length];
            for (int s = 0; s < skins.Length; s++)
            {
                Mesh source = Readable(skins[s].sharedMesh);
                BoneWeight[] weights = source.boneWeights;
                if (weights.Length != starts[s + 1] - starts[s])
                {
                    Log("puppet " + skins[s].name + ": нет доступа к весам, останется полный меш");
                    continue;
                }
                var index = new Dictionary<int, int>();
                var parts = new List<int>[source.subMeshCount];
                for (int part = 0; part < parts.Length; part++) parts[part] = new List<int>();
                for (int t = 0; t < reduced.Groups.Length; t++)
                {
                    (int skin, int part) = skinOfGroup[reduced.Groups[t]];
                    if (skin != s) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int v = reduced.Corners[t * 3 + k] - starts[s];
                        if (!index.TryGetValue(v, out int kept)) index[v] = kept = index.Count;
                        parts[part].Add(kept);
                    }
                }
                int[] from = index.OrderBy(p => p.Value).Select(p => p.Key).ToArray();
                Vector3[] vertices = source.vertices, normals = source.normals;
                Vector4[] tangents = source.tangents;
                Vector2[] uv = source.uv;
                var mesh = new Mesh { name = "Puppet_" + skins[s].name, vertices = from.Select(v => vertices[v]).ToArray() };
                if (normals.Length > 0) mesh.normals = from.Select(v => normals[v]).ToArray();
                if (tangents.Length > 0) mesh.tangents = from.Select(v => tangents[v]).ToArray();
                if (uv.Length > 0) mesh.uv = from.Select(v => uv[v]).ToArray();
                mesh.boneWeights = from.Select(v => weights[v]).ToArray();
                mesh.bindposes = source.bindposes;
                mesh.subMeshCount = parts.Length;
                for (int part = 0; part < parts.Length; part++) mesh.SetTriangles(parts[part], part, false);
                mesh.bounds = skins[s].sharedMesh.bounds;
                result[s] = Keep(bake, mesh);
                if (source != skins[s].sharedMesh) UnityEngine.Object.DestroyImmediate(source);
                Log("puppet " + skins[s].name + " " + parts.Sum(p => p.Count) / 3 + " triangles, " + from.Length + " vertices");
            }
            return result;
        }

        /// <summary>Все скины врага одним мешем на общих костях.</summary>
        private static Mesh Merge(EnemyCrowdBake bake, string name, SkinnedMeshRenderer[] skins, int[] starts, Cut cut, bool textured)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var bones = new List<Vector2Int>();
            var owners = new List<Transform>();
            var rests = new List<Matrix4x4>();
            for (int s = 0; s < skins.Length; s++)
            {
                Mesh source = Readable(skins[s].sharedMesh);
                BoneWeight[] own = source.boneWeights;
                Matrix4x4[] poses = source.bindposes;
                Transform[] joints = skins[s].bones;
                if (own.Length != starts[s + 1] - starts[s]) throw new InvalidOperationException("Нет доступа к весам " + skins[s].name);
                // Кость у скинов общая. Второй раз её заводим, только если в исходной позе она стоит иначе.
                var place = new int[joints.Length];
                for (int b = 0; b < joints.Length; b++)
                {
                    place[b] = -1;
                    for (int k = 0; k < bones.Count && place[b] < 0; k++)
                        if (owners[k] == joints[b] && Same(rests[k], poses[b])) place[b] = k;
                    if (place[b] >= 0) continue;
                    place[b] = bones.Count;
                    bones.Add(new Vector2Int(s, b));
                    owners.Add(joints[b]);
                    rests.Add(poses[b]);
                }
                vertices.AddRange(source.vertices);
                normals.AddRange(source.normals);
                tangents.AddRange(source.tangents.Length == own.Length ? source.tangents : new Vector4[own.Length]);
                uvs.AddRange(source.uv.Length == own.Length ? source.uv : new Vector2[own.Length]);
                foreach (BoneWeight w in own)
                    weights.Add(new BoneWeight
                    {
                        boneIndex0 = place[w.boneIndex0], boneIndex1 = place[w.boneIndex1], boneIndex2 = place[w.boneIndex2], boneIndex3 = place[w.boneIndex3],
                        weight0 = w.weight0, weight1 = w.weight1, weight2 = w.weight2, weight3 = w.weight3,
                    });
                if (source != skins[s].sharedMesh) UnityEngine.Object.DestroyImmediate(source);
            }
            var mesh = new Mesh { name = name, vertices = cut.Vertices.Select(v => vertices[v]).ToArray() };
            mesh.normals = cut.Vertices.Select(v => normals[v]).ToArray();
            if (textured)
            {
                mesh.tangents = cut.Vertices.Select(v => tangents[v]).ToArray();
                mesh.uv = cut.Vertices.Select(v => uvs[v]).ToArray();
            }
            mesh.boneWeights = cut.Vertices.Select(v => weights[v]).ToArray();
            mesh.bindposes = rests.ToArray();
            mesh.subMeshCount = cut.Triangles.Length;
            for (int part = 0; part < cut.Triangles.Length; part++) mesh.SetTriangles(cut.Triangles[part], part, true);
            bake.mergedBones = bones.ToArray();
            Log(name + " " + cut.Triangles.Sum(t => t.Length) / 3 + " triangles in " + cut.Triangles.Length + " parts, " + cut.Vertices.Length + " vertices, " + bones.Count + " bones of " + skins.Sum(s => s.bones.Length));
            return Keep(bake, mesh);
        }

        private static bool Same(Matrix4x4 a, Matrix4x4 b)
        {
            for (int i = 0; i < 16; i++)
                if (Mathf.Abs(a[i] - b[i]) > 0.0005f) return false;
            return true;
        }

        /// <summary>В импорте чтение меша выключено. Включаем его на копии, сам импорт не трогаем.</summary>
        private static Mesh Readable(Mesh mesh)
        {
            if (mesh.isReadable) return mesh;
            Mesh copy = UnityEngine.Object.Instantiate(mesh);
            var serialized = new SerializedObject(copy);
            serialized.FindProperty("m_IsReadable").boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return copy;
        }

        /// <summary>Для каждого кадра Idle и Run ищет самую похожую позу в другом клипе.</summary>
        private static void Match(EnemyCrowdBake bake, Cut cut, List<Shape> frames)
        {
            bake.runToIdle = new float[RunFrames];
            bake.idleToRun = new float[IdleFrames];
            for (int r = 0; r < RunFrames; r++) bake.runToIdle[r] = Closest(cut, frames, frames[IdleFrames + r]);
            for (int i = 0; i < IdleFrames; i++) bake.idleToRun[i] = Closest(cut, frames, frames[i], true);
        }

        /// <summary>Место в Idle (или в Run), где поза ближе всего к этой.</summary>
        private static float Closest(Cut cut, List<Shape> frames, Shape pose, bool inRun = false)
        {
            int first = inRun ? IdleFrames : 0, count = inRun ? RunFrames : IdleFrames, best = 0;
            float least = float.MaxValue;
            for (int f = 0; f < count; f++)
            {
                float difference = 0f;
                foreach (int v in cut.Vertices) difference += (frames[first + f].Positions[v] - pose.Positions[v]).sqrMagnitude;
                if (difference >= least) continue;
                least = difference;
                best = f;
            }
            return (float)best / count;
        }

        /// <summary>Файл переиспользуем, а не пересоздаём: ссылки на него в сценах и префабах сохраняются.</summary>
        private static EnemyCrowdBake OpenAsset()
        {
            var bake = AssetDatabase.LoadAssetAtPath<EnemyCrowdBake>(BakePath);
            if (bake == null)
            {
                if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Root, "Crowd");
                bake = ScriptableObject.CreateInstance<EnemyCrowdBake>();
                AssetDatabase.CreateAsset(bake, BakePath);
                return bake;
            }
            foreach (UnityEngine.Object part in AssetDatabase.LoadAllAssetsAtPath(BakePath))
                if (part != null && part != bake) UnityEngine.Object.DestroyImmediate(part, true);
            return bake;
        }

        private static T Keep<T>(EnemyCrowdBake bake, T part) where T : UnityEngine.Object
        {
            part.hideFlags = HideFlags.HideInHierarchy; // иначе в папке будет двести мешей россыпью
            AssetDatabase.AddObjectToAsset(part, bake);
            return part;
        }

        /// <summary>Модель, клипы или префаб врага изменились: толпа перепекается следом.</summary>
        private sealed class Watcher : AssetPostprocessor
        {
            private const string Key = "crowd.rebake";
            private static bool waiting;

            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
            {
                if (!File.Exists(BakePath)) return;
                if (!imported.Any(p => p == PrefabPath || p.StartsWith(Root + "/Model/") || p.StartsWith(Root + "/Animations/"))) return;
                SessionState.SetBool(Key, true); // переживёт перекомпиляцию
                Wait();
            }

            [InitializeOnLoadMethod]
            private static void Resume()
            {
                if (SessionState.GetBool(Key, false)) Wait();
                // Запечено прежней версией, без клипов появления или без цельного врага.
                EditorApplication.delayCall += () =>
                {
                    var bake = AssetDatabase.LoadAssetAtPath<EnemyCrowdBake>(BakePath);
                    if (bake != null && (bake.births == null || bake.births.Length == 0 || bake.puppetWhole == null)) Wait();
                };
            }

            private static void Wait()
            {
                if (waiting) return;
                waiting = true;
                EditorApplication.update += Rebake;
            }

            private static void Rebake()
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
                EditorApplication.update -= Rebake;
                waiting = false;
                SessionState.EraseBool(Key);
                Bake();
            }
        }
    }
}
