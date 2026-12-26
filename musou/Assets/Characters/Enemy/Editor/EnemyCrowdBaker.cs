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
    /// Облики берёт из всех наборов врагов (EnemyGuises), у каждого облика свой файл рядом с общим. Когда меняются модели, клипы, префабы
    /// или наборы, перепекает сам, и только то, что правда изменилось.
    /// </summary>
    public static class EnemyCrowdBaker
    {
        public const string PrefabPath = Root + "/Enemy.prefab";
        public const string BakePath = Folder + "/EnemyCrowdBake.asset";
        public const string ListPath = Root + "/Resources/EnemyGuises.asset", GuisesDir = Root + "/Guises";

        private const string Root = "Assets/Characters/Enemy";
        private const string Folder = Root + "/Crowd";
        private const string LogPath = "Logs/EnemyCrowdBake.log";
        private const int IdleFrames = 72, RunFrames = 24;
        private const float BirthFramesPerSecond = 12f;
        private const int Version = 3; // 3: в вершинах лежит место на теле, по нему шейдер наклеивает наросты
        // Треугольники: ближние живые враги, средние и дальние из толпы.
        private const int PuppetTriangles = 10000, NearTriangles = 3500, SimpleTriangles = 900;
        // С текстурой мелочь видна и без лишних треугольников, а вершин на швах развёртки и так больше.
        private const int PaintedNearTriangles = 2600, PaintedSimpleTriangles = 1000;
        // Детали мельче этого, м, в толпе не рисуем: с расстояния, где такая модель появляется, это уже меньше пары точек экрана.
        private static readonly float[] Crumbs = { 0f, 0.02f, 0.06f };

        [StructLayout(LayoutKind.Sequential)]
        private struct Plain
        {
            public half4 Position;
            public uint Normal;
        }

        /// <summary>То же с развёрткой и с местом на теле в позе покоя: по нему шейдер Musou/Enemy Flesh рисует наросты.</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct Marked
        {
            public half4 Position;
            public uint Normal;
            public Color32 Mark;
            public half2 Uv;
        }

        /// <summary>И с касательными: для карт нормалей.</summary>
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
            MarkLayout = new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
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
        private static void BakeFromMenu() => Bake(true);

        /// <param name="all">Перепечь и то, что не менялось. Иначе пекутся только новые облики и те, у которых сменилась модель или клипы.</param>
        public static EnemyCrowdBake Bake(bool all = false)
        {
            Report.Clear();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                OpenList();
                KeyValuePair<GameObject, bool>[] wanted = Wanted();
                if (!wanted.Any(w => w.Value)) throw new InvalidOperationException("В наборах врагов нет ни одного облика с долей больше нуля");
                foreach (IGrouping<string, KeyValuePair<GameObject, bool>> twins in wanted.GroupBy(w => w.Key.name).Where(g => g.Count() > 1))
                    throw new InvalidOperationException("Два облика с одним именем: " + string.Join(", ", twins.Select(w => AssetDatabase.GetAssetPath(w.Key))));
                var bake = AssetDatabase.LoadAssetAtPath<EnemyCrowdBake>(BakePath);
                if (bake == null) bake = Open<EnemyCrowdBake>(BakePath);
                all |= !IsFresh(bake) || !bake.IsReady;
                bool shared = !all;
                var stamps = new Dictionary<string, string>();
                var looks = new List<EnemyCrowdBake.Look>();
                var fresh = new HashSet<GameObject>();
                foreach (KeyValuePair<GameObject, bool> one in wanted)
                {
                    GameObject prefab = one.Key;
                    string print = Print(prefab, stamps), was = bake.looks.FirstOrDefault(l => l.name == prefab.name).print;
                    if (all || !IsWhole(BakeOf(prefab), prefab, one.Value) || !string.IsNullOrEmpty(was) && was != print)
                    {
                        progress = (float)looks.Count / wanted.Length;
                        step = 1f / wanted.Length;
                        Show(prefab.name, 0f);
                        Log("== " + prefab.name + (one.Value ? "" : ", not in crowd"));
                        Bake(prefab, one.Value, bake, ref shared);
                        fresh.Add(prefab);
                    }
                    looks.Add(new EnemyCrowdBake.Look { name = prefab.name, print = print });
                }
                if (fresh.Count > 0 || !looks.SequenceEqual(bake.looks))
                {
                    bake.looks = looks.ToArray();
                    bake.version = Version;
                    EditorUtility.SetDirty(bake);
                    AssetDatabase.SaveAssetIfDirty(bake);
                }
                Tidy(Folder, "Crowd_", wanted.Select(w => PathOf(w.Key)));
                Log("OK, baked " + fresh.Count + " of " + wanted.Length + ", " + watch.ElapsedMilliseconds + " ms");
                if (fresh.Count > 0) Debug.Log("[Crowd] Запечено обликов: " + fresh.Count + " из " + wanted.Length);
                EnemyCutsBaker.Bake(fresh); // куски режутся из той же облегчённой модели
                Link();
                return bake;
            }
            catch (Exception e)
            {
                Log("FAILED " + e);
                Debug.LogException(e);
                return null;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                Directory.CreateDirectory("Logs");
                File.WriteAllText(LogPath, Report.ToString());
            }
        }

        private static void Log(string line) => Report.AppendLine(line);

        /// <summary>Запечено этой версией. Старое перепечётся само, и разрезы следом.</summary>
        internal static bool IsFresh(EnemyCrowdBake bake) => bake.version == Version;

        private static float progress, step;

        private static void Show(string what, float part) => EditorUtility.DisplayProgressBar("Толпа", what, progress + step * part);

        /// <summary>Все наборы врагов в проекте: тестовый и по одному на уровень.</summary>
        internal static IEnumerable<EnemyGuises> Sets() =>
            SetPaths().Select(AssetDatabase.LoadAssetAtPath<EnemyGuises>).Where(s => s != null);

        private static IEnumerable<string> SetPaths() => AssetDatabase.FindAssets("t:EnemyGuises").Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.Ordinal);

        /// <summary>Облики из всех наборов, каждый по разу. Значение: бывает ли он хоть где-то в толпе.</summary>
        internal static KeyValuePair<GameObject, bool>[] Wanted() => Sets().SelectMany(s => s.guises).Where(g => g.prefab != null)
            .GroupBy(g => g.prefab).Select(g => new KeyValuePair<GameObject, bool>(g.Key, g.Any(one => one.share > 0f))).ToArray();

        private static string PathOf(GameObject prefab) => Folder + "/Crowd_" + prefab.name + ".asset";
        internal static EnemyGuiseBake BakeOf(GameObject prefab) => AssetDatabase.LoadAssetAtPath<EnemyGuiseBake>(PathOf(prefab));

        private static bool IsWhole(EnemyGuiseBake bake, GameObject prefab, bool crowd) =>
            bake != null && bake.prefab == prefab && bake.puppetWhole != null && (bake.details.Length > 0 || !crowd);

        /// <summary>
        /// С чего пекут этот облик: модель, клипы толпы, размер в префабе и чем покрашен. Пока это прежнее, перепекать нечего.
        /// Здоровья, скриптов и состояний аниматора тут нет, поэтому правка Enemy.prefab не перепекает всех врагов игры.
        /// </summary>
        private static string Print(GameObject prefab, Dictionary<string, string> stamps)
        {
            var animator = prefab.GetComponentInChildren<Animator>();
            var text = new StringBuilder();
            for (Transform t = animator.transform; t != null; t = t.parent)
            {
                text.Append(t.localScale.ToString("F4"));
                if (t != prefab.transform) text.Append(t.localPosition.ToString("F4")).Append(t.localRotation.ToString("F4"));
            }
            var files = new SortedSet<string>(StringComparer.Ordinal) { AssetDatabase.GetAssetPath(animator.avatar) };
            foreach (SkinnedMeshRenderer skin in prefab.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                files.Add(AssetDatabase.GetAssetPath(skin.sharedMesh));
                foreach (Material m in skin.sharedMaterials) text.Append(m.name).Append(m.shader.name).Append(m.enableInstancing);
            }
            foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
                if (clip.name == "Idle" || clip.name == "Run" || clip.name.StartsWith("Spawn_")) files.Add(AssetDatabase.GetAssetPath(clip));
            foreach (string file in files)
            {
                if (!stamps.TryGetValue(file, out string stamp))
                {
                    using var md5 = System.Security.Cryptography.MD5.Create();
                    stamp = "";
                    foreach (string part in new[] { file, file + ".meta" })
                        if (File.Exists(part)) stamp += BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(part)));
                    stamps[file] = stamp;
                }
                text.Append(stamp);
            }
            return Hash128.Compute(text.ToString()).ToString();
        }

        /// <summary>Вписывает в наборы то, что запечено для их обликов.</summary>
        internal static void Link()
        {
            foreach (EnemyGuises set in Sets())
            {
                bool changed = false;
                for (int i = 0; i < set.guises.Length; i++)
                {
                    GameObject prefab = set.guises[i].prefab;
                    EnemyGuiseBake bake = prefab != null ? BakeOf(prefab) : null;
                    EnemyGuiseCuts cuts = prefab != null ? EnemyCutsBaker.CutsOf(prefab) : null;
                    if (set.guises[i].bake == bake && set.guises[i].cuts == cuts) continue;
                    set.guises[i].bake = bake;
                    set.guises[i].cuts = cuts;
                    changed = true;
                }
                if (!changed) continue;
                EditorUtility.SetDirty(set);
                AssetDatabase.SaveAssetIfDirty(set);
            }
        }

        /// <summary>Тестовый набор: он работает везде, где свой не назначен. Пока его нет, облик один: Enemy.prefab.</summary>
        internal static EnemyGuises OpenList()
        {
            var list = AssetDatabase.LoadAssetAtPath<EnemyGuises>(ListPath);
            if (list != null) return list;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) throw new FileNotFoundException("Нет префаба врага", PrefabPath);
            list = ScriptableObject.CreateInstance<EnemyGuises>();
            list.guises = new[] { new EnemyGuises.Guise { prefab = prefab, share = 1f } };
            AssetDatabase.CreateAsset(list, ListPath);
            return list;
        }

        /// <summary>Убирает запечённое для обликов, которых в списке больше нет.</summary>
        internal static void Tidy(string folder, string start, IEnumerable<string> keep)
        {
            var alive = new HashSet<string>(keep);
            foreach (string file in Directory.GetFiles(folder, start + "*.asset"))
            {
                string path = file.Replace('\\', '/');
                if (!alive.Contains(path)) AssetDatabase.DeleteAsset(path);
            }
        }

        private static EnemyGuiseBake Bake(GameObject prefab, bool crowd, EnemyCrowdBake shared, ref bool ready)
        {
            GameObject body = UnityEngine.Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            body.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                return Bake(body, prefab, crowd, shared, ref ready);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(body);
            }
        }

        /// <param name="crowd">Бывает ли этот облик в толпе. Если нет, кадры ему не нужны, только облегчённая модель для разрезов.</param>
        /// <param name="shared">Общее для всех обликов: заполняет первый, у кого есть кадры.</param>
        private static EnemyGuiseBake Bake(GameObject body, GameObject prefab, bool crowd, EnemyCrowdBake shared, ref bool ready)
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
            List<Color> marks = Marks(Capture(skins, scratch).Positions); // аниматор ещё ни разу не работал, это поза покоя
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

            Show(prefab.name + ": упрощаю модель", 0.1f);
            Material[] unique = materials.Distinct().ToArray();
            bool textured = unique.Any(m => m.GetTexturePropertyNames().Any(t => m.GetTexture(t) != null));
            bool bumped = unique.Any(m => m.HasProperty("_NormalMap") && m.GetTexture("_NormalMap") != null);
            EnemyCrowdReducer.Result[] reduced = EnemyCrowdReducer.Reduce(
                samples.Select(p => p.Positions.ToArray()).ToArray(), samples[0].Normals.ToArray(), textured ? uvs.ToArray() : null,
                corners.ToArray(), groups.ToArray(),
                new[] { PuppetTriangles, textured ? PaintedNearTriangles : NearTriangles, textured ? PaintedSimpleTriangles : SimpleTriangles }, textured ? Crumbs : null);
            Log("reduced " + string.Join(" / ", reduced.Select(r => r.Groups.Length)));

            int[] slot = materials.Select(m => Array.IndexOf(unique, m)).ToArray();
            // Дальним хватит одного материала, того, которым покрыто больше всего.
            int main = groups.GroupBy(g => slot[g]).OrderByDescending(g => g.Count()).First().Key;
            var near = new Cut(reduced[1], g => slot[g]);
            var simple = new Cut(reduced[2], g => main);

            EnemyGuiseBake bake = Open<EnemyGuiseBake>(PathOf(prefab));
            bake.prefab = prefab;
            bake.materials = unique.Select(m => Instanced(bake, m, "_Crowd")).ToArray();
            bake.details = Array.Empty<EnemyGuiseBake.Detail>();
            if (!textured) marks = null; // серой заготовке наросты не нужны
            bake.puppetMeshes = Puppets(bake, skins, starts, skinOfGroup, reduced[0], marks);
            var whole = new Cut(reduced[0], g => slot[g]);
            bake.puppetWhole = Merge(bake, "Whole", skins, starts, whole, textured, bumped, marks);
            bake.wholeMaterials = whole.Materials.Select(m => skinOfGroup[Array.IndexOf(slot, m)]).Select(p => new Vector2Int(p.skin, p.part)).ToArray();
            bake.puppetShade = Merge(bake, "Shade", skins, starts, new Cut(reduced[1], g => 0), false, false, null);
            if (!crowd)
            {
                UnityEngine.Object.DestroyImmediate(scratch);
                return Save(bake);
            }

            Show(prefab.name + ": запекаю кадры", 0.4f);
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

            if (!ready)
            {
                shared.idleFrames = IdleFrames;
                shared.runFrames = RunFrames;
                shared.births = births.ToArray();
                shared.groundBirths = fromGround;
                shared.idleLength = idle.length;
                shared.runLength = run.length;
                Match(shared, simple, frames);
                ready = true;
            }
            else if (shared.Frames != frames.Count) throw new InvalidOperationException(prefab.name + ": клипы не те, что у первого облика. Animator Controller у всех должен быть один");
            Show(prefab.name + ": складываю меши", 0.8f);
            bake.details = new[] { Detail(bake, "Near", near, frames, uvs, marks, bumped), Detail(bake, "Simple", simple, frames, uvs, marks, bumped) };
            UnityEngine.Object.DestroyImmediate(scratch);
            Log("materials " + string.Join(", ", unique.Select(m => m.name)) + "; near " + near.Vertices.Length + " vertices, simple " + simple.Vertices.Length
                + ", frames " + frames.Count + ", textured " + textured);
            return Save(bake);
        }

        private static EnemyGuiseBake Save(EnemyGuiseBake bake)
        {
            EditorUtility.SetDirty(bake);
            AssetDatabase.SaveAssetIfDirty(bake);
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

        /// <summary>
        /// Место каждой вершины на теле, упакованное в цвет: рост врага принят за 1, ступни на нуле. Распаковывает FleshPlace в EnemyFlesh.hlsl,
        /// числа менять только вместе. Альфа — насколько тут могут выпирать наросты, у срезов её обнуляет EnemyCutsBaker.
        /// </summary>
        private static List<Color> Marks(List<Vector3> rest)
        {
            Bounds size = Fit(rest);
            float tall = math.max(size.size.y, 0.01f);
            return rest.ConvertAll(p => new Color(p.x / tall * 0.85f + 0.5f, (p.y - size.min.y) / tall * 0.9f + 0.05f, p.z / tall * 2f + 0.5f, 1f));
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

        private static EnemyGuiseBake.Detail Detail(EnemyGuiseBake bake, string name, Cut cut, List<Shape> frames, List<Vector2> uvs, List<Color> marks, bool bumped)
        {
            bool textured = marks != null;
            int size = cut.Vertices.Length, parts = cut.Triangles.Length;
            var mesh = new Mesh { name = name };
            var bounds = new Bounds[frames.Count];
            var plain = new Plain[textured ? 0 : size * frames.Count];
            var painted = new Marked[textured && !bumped ? size * frames.Count : 0];
            var full = new Textured[textured && bumped ? size * frames.Count : 0];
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
                    if (textured)
                    {
                        var uv = new half2(new float2(uvs[v].x, uvs[v].y));
                        if (bumped) full[f * size + i] = new Textured { Position = position, Normal = normal, Tangent = Pack(frames[f].Tangents[v]), Uv = uv };
                        else painted[f * size + i] = new Marked { Position = position, Normal = normal, Mark = marks[v], Uv = uv };
                    }
                    else plain[f * size + i] = new Plain { Position = position, Normal = normal };
                }
            }
            if (textured && !bumped)
            {
                mesh.SetVertexBufferParams(painted.Length, PositionLayout, NormalLayout, MarkLayout, UvLayout);
                mesh.SetVertexBufferData(painted, 0, 0, painted.Length);
            }
            else if (textured)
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
            // Unity 6.7 ворчит на каждый кадр: куски делят одни треугольники. Так и задумано, а журнал от этого вырастал до сотен мегабайт.
            StackTraceLogType traces = Application.GetStackTraceLogType(LogType.Warning);
            Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
            for (int f = 0; f < frames.Count; f++)
            {
                all.Encapsulate(bounds[f]);
                for (int part = 0, start = 0; part < parts; start += cut.Triangles[part++].Length)
                    mesh.SetSubMesh(f * parts + part, new SubMeshDescriptor(start, cut.Triangles[part].Length)
                    {
                        baseVertex = f * size, firstVertex = f * size, vertexCount = size, bounds = bounds[f],
                    }, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            }
            Application.SetStackTraceLogType(LogType.Warning, traces);
            mesh.bounds = all;
            return new EnemyGuiseBake.Detail { triangles = indices.Length / 3, materials = cut.Materials, mesh = Keep(bake, mesh) };
        }

        private static uint Pack(Vector4 v)
        {
            uint Byte(float x) => (byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(x, -1f, 1f) * 127f);
            return Byte(v.x) | Byte(v.y) << 8 | Byte(v.z) << 16 | Byte(v.w) << 24;
        }

        /// <summary>Для ближних врагов: те же кости и веса, только треугольников меньше.</summary>
        private static Mesh[] Puppets(EnemyGuiseBake bake, SkinnedMeshRenderer[] skins, int[] starts, List<(int skin, int part)> skinOfGroup, EnemyCrowdReducer.Result reduced, List<Color> marks)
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
                int start = starts[s];
                if (marks != null) mesh.colors = from.Select(v => marks[v + start]).ToArray();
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
        private static Mesh Merge(EnemyGuiseBake bake, string name, SkinnedMeshRenderer[] skins, int[] starts, Cut cut, bool textured, bool bumped, List<Color> marks)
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
            if (bumped) mesh.tangents = cut.Vertices.Select(v => tangents[v]).ToArray();
            if (textured) mesh.uv = cut.Vertices.Select(v => uvs[v]).ToArray();
            if (marks != null) mesh.colors = cut.Vertices.Select(v => marks[v]).ToArray();
            mesh.boneWeights = cut.Vertices.Select(v => weights[v]).ToArray();
            mesh.bindposes = rests.ToArray();
            mesh.subMeshCount = cut.Triangles.Length;
            for (int part = 0; part < cut.Triangles.Length; part++) mesh.SetTriangles(cut.Triangles[part], part, true);
            bake.mergedBones = bones.ToArray();
            Log(name + " " + cut.Triangles.Sum(t => t.Length) / 3 + " triangles in " + cut.Triangles.Length + " parts, " + cut.Vertices.Length + " vertices, " + bones.Count + " bones of " + skins.Sum(s => s.bones.Length) + (marks != null ? ", marks " + mesh.GetVertexAttributeFormat(VertexAttribute.Color) : ""));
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

        /// <summary>Файл переиспользуем, а не пересоздаём: ссылки на него в сценах и префабах сохраняются. Старое содержимое убираем.</summary>
        internal static T Open<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                string folder = path.Substring(0, path.LastIndexOf('/'));
                if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(folder.Substring(0, folder.LastIndexOf('/')), folder.Substring(folder.LastIndexOf('/') + 1));
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
                return asset;
            }
            foreach (UnityEngine.Object part in AssetDatabase.LoadAllAssetsAtPath(path))
                if (part != null && part != asset) UnityEngine.Object.DestroyImmediate(part, true);
            return asset;
        }

        /// <summary>Материал с Enable GPU Instancing берём как есть, тогда его правки видны сразу. Остальным нужна копия.</summary>
        internal static Material Instanced(ScriptableObject bake, Material m, string suffix) =>
            m.enableInstancing ? m : Keep(bake, new Material(m) { name = m.name + suffix, enableInstancing = true });

        internal static T Keep<T>(ScriptableObject bake, T part) where T : UnityEngine.Object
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
                if (!imported.Any(p => p == PrefabPath || p.StartsWith(Root + "/Model/") || p.StartsWith(Root + "/Animations/") || p.StartsWith(GuisesDir + "/") && (p.EndsWith(".fbx") || p.EndsWith(".prefab"))
                    || p.EndsWith(".asset") && AssetDatabase.GetMainAssetTypeAtPath(p) == typeof(EnemyGuises) && IsStale())) return;
                SessionState.SetBool(Key, true); // переживёт перекомпиляцию
                Wait();
            }

            [InitializeOnLoadMethod]
            private static void Resume()
            {
                if (SessionState.GetBool(Key, false)) Wait();
                // Запечено прежней версией или в наборе есть облик без модели для толпы.
                EditorApplication.delayCall += () =>
                {
                    var bake = AssetDatabase.LoadAssetAtPath<EnemyCrowdBake>(BakePath);
                    if (bake != null && (!IsFresh(bake) || !bake.IsReady || SetPaths().Any(IsBare))) Wait();
                };
            }

            /// <summary>В каком-то наборе есть облик, для которого ничего не запечено. Одни только доли перепекать не нужно.</summary>
            private static bool IsStale() => Sets().Any(s => s.guises.Any(g => g.prefab != null && (g.cuts == null || !IsWhole(g.bake, g.prefab, g.share > 0f))));

            /// <summary>То же по тексту файла. Загрузить сами наборы значит поднять с диска запечённых врагов всех уровней, и так после каждой сборки кода.</summary>
            private static bool IsBare(string set)
            {
                string text = File.ReadAllText(set);
                return text.Contains("prefab: {fileID: ") && (!text.Contains(" bake: {") || text.Contains(" bake: {fileID: 0}") || text.Contains(" cuts: {fileID: 0}"));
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
                if (File.Exists(EnemyGuiseSetup.PendingPath)) return; // сначала соберутся облики, иначе запекать придётся дважды
                EditorApplication.update -= Rebake;
                waiting = false;
                SessionState.EraseBool(Key);
                Bake();
            }
        }
    }
}
