using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou.EditorTools
{
    /// <summary>
    /// Нарезает врага на куски для EnemyPieces. Берёт облегчённые модели, которые готовит EnemyCrowdBaker, и работает сразу после него,
    /// поэтому новый облик нарежется сам. Настройки в EnemyCuts.asset не трогает, пересобирает только меши и материалы.
    /// </summary>
    public static class EnemyCutsBaker
    {
        private const string Root = "Assets/Characters/Enemy", AssetPath = Root + "/Resources/EnemyCuts.asset", FallPath = Root + "/Cuts/Piece_Fall.asset";
        private const string LogPath = "Logs/EnemyCuts.log";
        private const string Folder = Root + "/Cuts";
        private const int Version = 3;

        private static readonly StringBuilder Report = new StringBuilder();

        /// <summary>Скин врага в исходной позе.</summary>
        private sealed class Skin
        {
            public SkinnedMeshRenderer Renderer;
            public Mesh Mesh;
            public Vector3[] Vertices, Normals;
            public Vector4[] Tangents;
            public Vector2[] Uv;
            /// <summary>Место на теле, смотри EnemyCrowdBaker.Marks. Пусто у моделей без текстуры.</summary>
            public Color[] Marks;
            public BoneWeight[] Weights;
            public int[] Corners, Groups;
            public int Parts, First;
        }

        [MenuItem("Musou/Enemy/Нарезать врага")]
        private static void BakeFromMenu()
        {
            Bake(null);
            EnemyCrowdBaker.Link();
        }

        private static string PathOf(GameObject prefab) => Folder + "/Cuts_" + prefab.name + ".asset";
        internal static EnemyGuiseCuts CutsOf(GameObject prefab) => AssetDatabase.LoadAssetAtPath<EnemyGuiseCuts>(PathOf(prefab));

        /// <param name="fresh">У кого новая облегчённая модель. Остальных режем, только если они ещё не нарезаны. Пусто — режем всех заново.</param>
        internal static void Bake(ICollection<GameObject> fresh)
        {
            Report.Clear();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var crowd = AssetDatabase.LoadAssetAtPath<EnemyCrowdBake>(EnemyCrowdBaker.BakePath);
                if (crowd == null || !crowd.IsReady) throw new FileNotFoundException("Сначала нужна запечённая толпа", EnemyCrowdBaker.BakePath);
                var book = AssetDatabase.LoadAssetAtPath<EnemyCuts>(AssetPath);
                bool all = fresh == null || book == null || book.version != Version || book.flesh == null;
                if (all)
                {
                    book = OpenAsset();
                    book.flesh = EnemyCrowdBaker.Keep(book, Flesh());
                }
                GameObject[] prefabs = EnemyCrowdBaker.Wanted().Select(w => w.Key).ToArray();
                int done = 0;
                for (int i = 0; i < prefabs.Length; i++)
                {
                    GameObject prefab = prefabs[i];
                    EnemyGuiseCuts ready = CutsOf(prefab);
                    if (!all && !fresh.Contains(prefab) && ready != null && ready.prefab == prefab && ready.cuts.Length > 0) continue;
                    EnemyGuiseBake guise = EnemyCrowdBaker.BakeOf(prefab);
                    if (guise == null) throw new FileNotFoundException("Облик не запечён для толпы", prefab.name);
                    EditorUtility.DisplayProgressBar("Расчленёнка", prefab.name, (float)i / prefabs.Length);
                    Log("== " + prefab.name);
                    GameObject body = UnityEngine.Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
                    body.hideFlags = HideFlags.HideAndDontSave;
                    try
                    {
                        Bake(body, guise, book.flesh);
                        done++;
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(body);
                    }
                }
                if (all)
                {
                    book.pieceFall = Splash();
                    book.version = Version;
                    EditorUtility.SetDirty(book);
                    AssetDatabase.SaveAssetIfDirty(book);
                }
                EnemyCrowdBaker.Tidy(Folder, "Cuts_", prefabs.Select(PathOf));
                Log("OK, cut " + done + " of " + prefabs.Length + ", " + watch.ElapsedMilliseconds + " ms");
            }
            catch (Exception e)
            {
                Log("FAILED " + e);
                Debug.LogException(e);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                Directory.CreateDirectory("Logs");
                File.WriteAllText(LogPath, Report.ToString());
            }
        }

        private static void Log(string line) => Report.AppendLine(line);

        private static EnemyGuiseCuts Bake(GameObject body, EnemyGuiseBake crowd, Material flesh)
        {
            var animator = body.GetComponentInChildren<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;
            if (!animator.isHuman) throw new InvalidOperationException("Разрезы считаются от костей Humanoid, а у модели их нет");
            SkinnedMeshRenderer[] renderers = body.GetComponentsInChildren<SkinnedMeshRenderer>();
            var scratch = new Mesh { hideFlags = HideFlags.HideAndDontSave };

            // Исходная поза: аниматор ещё ни разу не работал.
            var at = new List<Vector3>();
            var skins = new List<Skin>();
            for (int i = 0; i < renderers.Length; i++)
            {
                Mesh mesh = i < crowd.puppetMeshes.Length ? crowd.puppetMeshes[i] : null;
                if (mesh == null) throw new InvalidOperationException("В запечённой толпе нет облегчённого меша для " + renderers[i].name);
                skins.Add(Read(renderers[i], mesh, at.Count));
                renderers[i].sharedMesh = mesh;
                at.AddRange(Capture(renderers[i], scratch, out _));
            }

            Transform Bone(HumanBodyBones bone)
            {
                Transform t = animator.GetBoneTransform(bone);
                if (t == null) throw new InvalidOperationException("В скелете врага нет кости " + bone);
                return t;
            }
            float[] Chain(HumanBodyBones top) => skins.SelectMany(s => Belongs(s, Bone(top))).ToArray();
            var figure = new EnemyCutsPlan.Figure
            {
                Bone = b => Bone(b).position, At = at.ToArray(),
                Head = Chain(HumanBodyBones.Neck), LeftArm = Chain(HumanBodyBones.LeftUpperArm), RightArm = Chain(HumanBodyBones.RightUpperArm),
                LeftLeg = Chain(HumanBodyBones.LeftUpperLeg), RightLeg = Chain(HumanBodyBones.RightUpperLeg),
            };

            EnemyGuiseCuts book = EnemyCrowdBaker.Open<EnemyGuiseCuts>(PathOf(crowd.prefab));
            Material[][] worn = renderers.Select(r => r.sharedMaterials).ToArray();
            Material[] unique = worn.SelectMany(m => m).Distinct().ToArray();
            bool textured = unique.Any(m => m.GetTexturePropertyNames().Any(t => m.GetTexture(t) != null));
            book.prefab = crowd.prefab;
            book.model = crowd.prefab.GetComponentInChildren<Animator>();
            book.materials = unique.Select(m => EnemyCrowdBaker.Instanced(book, m, "_Piece")).Append(flesh).ToArray();

            var cuts = new List<EnemyCuts.Cut>();
            var loose = new List<Mesh[]>(); // отрезанные конечности, ещё на костях
            foreach (EnemyCutsPlan.Line line in EnemyCutsPlan.Build(figure))
            {
                bool half = line.Kind == EnemyCuts.Kind.Half;
                Transform bone = Bone(line.Bone);
                Quaternion back = Quaternion.Inverse(bone.rotation);
                var cut = new EnemyCuts.Cut
                {
                    name = line.Name, kind = line.Kind, turn = line.Turn, bone = line.Bone, rest = new Mesh[skins.Count], off = half ? new Mesh[skins.Count] : Array.Empty<Mesh>(),
                    pieceParts = Array.Empty<int>(), away = back * line.Normal,
                };
                var off = new Mesh[skins.Count];
                Vector3 middle = Vector3.zero;
                float area = 0f;
                int kept = 0, gone = 0;
                for (int s = 0; s < skins.Count; s++)
                {
                    Skin skin = skins[s];
                    Vector3[] own = at.GetRange(skin.First, skin.Vertices.Length).ToArray();
                    var field = new float[own.Length];
                    Array.Copy(line.Field, skin.First, field, 0, own.Length);
                    EnemyCutsSlicer.Slice(own, skin.Corners, skin.Groups, skin.Parts, field, line.Normal, out EnemyCutsSlicer.Side below, out EnemyCutsSlicer.Side above);
                    cut.rest[s] = EnemyCrowdBaker.Keep(book, Build(skin, below, -1f, line.Normal, textured, line.Name + "_Rest_" + s));
                    off[s] = Build(skin, above, 1f, line.Normal, textured, line.Name + "_Off_" + s);
                    if (half) cut.off[s] = EnemyCrowdBaker.Keep(book, off[s]);
                    kept += below.Count;
                    gone += above.Count;
                    for (int t = 0; t < below.Cap.Count; t += 3)
                    {
                        Vector3 a = EnemyCutsSlicer.Place(own, below.Points[below.Cap[t]]), b = EnemyCutsSlicer.Place(own, below.Points[below.Cap[t + 1]]), c = EnemyCutsSlicer.Place(own, below.Points[below.Cap[t + 2]]);
                        float piece = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                        area += piece;
                        middle += (a + b + c) * (piece / 3f);
                    }
                }
                if (area < 0.0005f) throw new InvalidOperationException("Разрез " + line.Name + " прошёл мимо модели");
                cut.stump = back * (middle / area - bone.position);
                cuts.Add(cut);
                loose.Add(half ? null : off);
                Log($"{line.Name}: stays {kept}, goes {gone}, section {area * 10000f:0} cm2 at {middle / area}");
            }

            // Конечности застывают в естественной позе: с чуть согнутым локтем и коленом.
            animator.Play("Idle", 0, 0.4f);
            animator.Update(0f);
            for (int i = 0; i < cuts.Count; i++)
                if (loose[i] != null) Freeze(book, cuts[i], loose[i], renderers, worn, unique, Bone(cuts[i].bone), scratch, textured);

            book.cuts = cuts.ToArray();
            UnityEngine.Object.DestroyImmediate(scratch);
            EditorUtility.SetDirty(book);
            AssetDatabase.SaveAssetIfDirty(book);
            Log("materials " + string.Join(", ", unique.Select(m => m.name)) + ", textured " + textured);
            return book;
        }

        private static Skin Read(SkinnedMeshRenderer renderer, Mesh mesh, int first)
        {
            var skin = new Skin
            {
                Renderer = renderer, Mesh = mesh, First = first, Parts = mesh.subMeshCount,
                Vertices = mesh.vertices, Normals = mesh.normals, Tangents = mesh.tangents, Uv = mesh.uv, Marks = mesh.colors, Weights = mesh.boneWeights,
            };
            var corners = new List<int>();
            var groups = new List<int>();
            for (int part = 0; part < skin.Parts; part++)
            {
                int[] triangles = mesh.GetTriangles(part);
                corners.AddRange(triangles);
                groups.AddRange(Enumerable.Repeat(part, triangles.Length / 3));
            }
            skin.Corners = corners.ToArray();
            skin.Groups = groups.ToArray();
            return skin;
        }

        /// <summary>Насколько каждая вершина держится за эту кость и всё, что на ней висит.</summary>
        private static float[] Belongs(Skin skin, Transform top)
        {
            bool[] mine = skin.Renderer.bones.Select(b => b != null && b.IsChildOf(top)).ToArray();
            float Share(int bone, float weight) => bone < mine.Length && mine[bone] ? weight : 0f;
            return skin.Weights.Select(w => Share(w.boneIndex0, w.weight0) + Share(w.boneIndex1, w.weight1) + Share(w.boneIndex2, w.weight2) + Share(w.boneIndex3, w.weight3)).ToArray();
        }

        /// <summary>Вершины в текущей позе, в метрах от корня.</summary>
        private static List<Vector3> Capture(SkinnedMeshRenderer renderer, Mesh scratch, out List<Vector3> normals)
        {
            renderer.BakeMesh(scratch, true);
            Matrix4x4 toRoot = renderer.transform.localToWorldMatrix;
            var points = new List<Vector3>();
            normals = new List<Vector3>();
            scratch.GetVertices(points);
            scratch.GetNormals(normals);
            for (int i = 0; i < points.Count; i++) points[i] = toRoot.MultiplyPoint3x4(points[i]);
            for (int i = 0; i < normals.Count; i++) normals[i] = toRoot.MultiplyVector(normals[i]).normalized;
            return points;
        }

        /// <summary>Кусок на тех же костях. Последний сабмеш это срез.</summary>
        /// <param name="side">−1 для того, что осталось, 1 для отрезанного.</param>
        private static Mesh Build(Skin skin, EnemyCutsSlicer.Side part, float side, Vector3 normal, bool textured, string name)
        {
            int count = part.Points.Count;
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var tangents = new Vector4[count];
            var uv = new Vector2[count];
            var marks = new Color[count];
            var weights = new BoneWeight[count];
            // Нормаль среза в осях самого меша: он может лежать в файле повёрнутым.
            Matrix4x4 bind = Bind(skin);
            Vector3 cap = bind.inverse.MultiplyVector(normal * -side).normalized;
            for (int i = 0; i < count; i++)
            {
                EnemyCutsSlicer.Point p = part.Points[i];
                vertices[i] = Vector3.Lerp(skin.Vertices[p.a], skin.Vertices[p.b], p.t);
                normals[i] = p.cap ? cap : Vector3.Lerp(skin.Normals[p.a], skin.Normals[p.b], p.t).normalized;
                if (skin.Tangents.Length > 0) tangents[i] = p.t < 0.5f ? skin.Tangents[p.a] : skin.Tangents[p.b];
                if (skin.Uv.Length > 0) uv[i] = Vector2.Lerp(skin.Uv[p.a], skin.Uv[p.b], p.t);
                if (skin.Marks.Length > 0)
                {
                    marks[i] = Color.Lerp(skin.Marks[p.a], skin.Marks[p.b], p.t);
                    if (p.cap || p.a != p.b) marks[i].a = 0f; // край среза остаётся на месте, иначе между кожей и срезом щель
                }
                weights[i] = p.a == p.b ? skin.Weights[p.a] : Mix(skin.Weights[p.a], skin.Weights[p.b], p.t);
            }
            var mesh = new Mesh { name = name, vertices = vertices, normals = normals };
            if (textured && skin.Tangents.Length > 0) mesh.tangents = tangents;
            if (textured && skin.Uv.Length > 0) mesh.uv = uv;
            if (skin.Marks.Length > 0) mesh.colors = marks;
            mesh.boneWeights = weights;
            mesh.bindposes = skin.Mesh.bindposes;
            mesh.subMeshCount = part.Triangles.Length;
            for (int t = 0; t < part.Triangles.Length; t++) mesh.SetTriangles(part.Triangles[t], t, false);
            mesh.bounds = skin.Mesh.bounds;
            return mesh;
        }

        /// <summary>Из координат меша в координаты корня, в исходной позе.</summary>
        private static Matrix4x4 Bind(Skin skin)
        {
            Matrix4x4[] poses = skin.Mesh.bindposes;
            return skin.Renderer.bones[0].localToWorldMatrix * poses[0];
        }

        private static BoneWeight Mix(BoneWeight a, BoneWeight b, float t)
        {
            var sum = new Dictionary<int, float>();
            void Add(int bone, float weight)
            {
                if (weight <= 0f) return;
                sum.TryGetValue(bone, out float had);
                sum[bone] = had + weight;
            }
            Add(a.boneIndex0, a.weight0 * (1f - t));
            Add(a.boneIndex1, a.weight1 * (1f - t));
            Add(a.boneIndex2, a.weight2 * (1f - t));
            Add(a.boneIndex3, a.weight3 * (1f - t));
            Add(b.boneIndex0, b.weight0 * t);
            Add(b.boneIndex1, b.weight1 * t);
            Add(b.boneIndex2, b.weight2 * t);
            Add(b.boneIndex3, b.weight3 * t);
            KeyValuePair<int, float>[] best = sum.OrderByDescending(p => p.Value).Take(4).ToArray();
            float all = Mathf.Max(best.Sum(p => p.Value), 0.0001f);
            var mixed = new BoneWeight();
            if (best.Length > 0) { mixed.boneIndex0 = best[0].Key; mixed.weight0 = best[0].Value / all; }
            if (best.Length > 1) { mixed.boneIndex1 = best[1].Key; mixed.weight1 = best[1].Value / all; }
            if (best.Length > 2) { mixed.boneIndex2 = best[2].Key; mixed.weight2 = best[2].Value / all; }
            if (best.Length > 3) { mixed.boneIndex3 = best[3].Key; mixed.weight3 = best[3].Value / all; }
            return mixed;
        }

        /// <summary>Делает из отрезанной конечности жёсткий кусок: один меш, начало в середине, оси как у кости.</summary>
        private static void Freeze(EnemyGuiseCuts book, EnemyCuts.Cut cut, Mesh[] off, SkinnedMeshRenderer[] renderers, Material[][] worn, Material[] unique, Transform bone, Mesh scratch, bool textured)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var uv = new List<Vector2>();
            var marks = new List<Color>();
            var parts = new SortedDictionary<int, List<int>>();
            Quaternion back = Quaternion.Inverse(bone.rotation);
            for (int s = 0; s < off.Length; s++)
            {
                if (off[s].vertexCount == 0) continue;
                renderers[s].sharedMesh = off[s];
                int first = vertices.Count;
                List<Vector3> points = Capture(renderers[s], scratch, out List<Vector3> facing);
                vertices.AddRange(points.Select(p => back * (p - bone.position)));
                normals.AddRange(facing.Select(n => back * n));
                if (textured)
                {
                    Matrix4x4 toRoot = renderers[s].transform.localToWorldMatrix;
                    Vector4[] along = scratch.tangents;
                    for (int i = 0; i < points.Count; i++)
                    {
                        Vector3 t = along.Length > 0 ? back * toRoot.MultiplyVector(along[i]).normalized : Vector3.right;
                        tangents.Add(new Vector4(t.x, t.y, t.z, along.Length > 0 ? along[i].w : 1f));
                    }
                    Vector2[] own = off[s].uv;
                    uv.AddRange(own.Length > 0 ? own : new Vector2[points.Count]);
                }
                marks.AddRange(off[s].colors);
                for (int p = 0; p < off[s].subMeshCount; p++)
                {
                    int[] triangles = off[s].GetTriangles(p);
                    if (triangles.Length == 0) continue;
                    int material = p == off[s].subMeshCount - 1 ? unique.Length : Array.IndexOf(unique, worn[s][Mathf.Min(p, worn[s].Length - 1)]);
                    if (!parts.TryGetValue(material, out List<int> list)) parts[material] = list = new List<int>();
                    list.AddRange(triangles.Select(v => v + first));
                }
            }
            foreach (Mesh mesh in off) UnityEngine.Object.DestroyImmediate(mesh);

            // Середина и самая длинная ось: от них зависит, как кусок ложится на землю.
            var bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (Vector3 v in vertices) bounds.Encapsulate(v);
            Vector3 middle = bounds.center, axis = new Vector3(0.3f, 1f, 0.2f).normalized;
            for (int turn = 0; turn < 24; turn++)
            {
                Vector3 next = Vector3.zero;
                foreach (Vector3 v in vertices) next += (v - middle) * Vector3.Dot(v - middle, axis);
                if (next.sqrMagnitude < 0.0000001f) break;
                axis = next.normalized;
            }
            float half = 0f, thick = 0f;
            for (int i = 0; i < vertices.Count; i++)
            {
                vertices[i] -= middle;
                float along = Vector3.Dot(vertices[i], axis);
                half = Mathf.Max(half, Mathf.Abs(along));
                thick = Mathf.Max(thick, (vertices[i] - axis * along).magnitude);
            }
            cut.middle = middle;
            cut.along = axis;
            cut.half = half;
            cut.thick = Mathf.Min(thick * 0.62f, half); // лежит не на самом широком месте

            var piece = new Mesh { name = cut.name + "_Piece" };
            piece.SetVertices(vertices);
            piece.SetNormals(normals);
            if (textured)
            {
                piece.SetTangents(tangents);
                piece.SetUVs(0, uv);
            }
            if (marks.Count == vertices.Count) piece.SetColors(marks);
            piece.subMeshCount = parts.Count;
            cut.pieceParts = parts.Keys.ToArray();
            int index = 0;
            foreach (List<int> triangles in parts.Values) piece.SetTriangles(triangles, index++, false);
            piece.RecalculateBounds();
            cut.piece = EnemyCrowdBaker.Keep(book, piece);
            Log($"piece {cut.name}: {parts.Values.Sum(p => p.Count) / 3} triangles, half {half:F2}, thick {cut.thick:F2}, middle {middle}");
        }

        /// <summary>Срез: тот же плоский матовый цвет, что у луж. Сам цвет приходит в игре из книги крови.</summary>
        private static Material Flesh()
        {
            var flesh = new Material(Shader.Find("Musou/HD Lit")) { name = "Cut_Flesh", enableInstancing = true };
            flesh.SetColor("_BaseColor", new Color(0.55f, 0f, 0.02f));
            flesh.SetFloat("_Smoothness", 0f);
            flesh.SetFloat("_Metallic", 0f);
            return flesh;
        }

        /// <summary>Кусок шлёпнулся: немного капель и клякса. Файл создаётся один раз, дальше его можно крутить руками.</summary>
        private static BloodEffect Splash()
        {
            var effect = AssetDatabase.LoadAssetAtPath<BloodEffect>(FallPath);
            if (effect != null) return effect;
            effect = ScriptableObject.CreateInstance<BloodEffect>();
            effect.note = "Отрубленная голова, рука или нога шлёпнулась на землю";
            effect.sprays = new[]
            {
                new BloodSpray
                {
                    name = "Брызги", strands = 3, drops = 16, spread = new Vector2(180f, 16f), speed = new Vector2(1f, 3.4f), turn = new Vector3(-28f, 0f, 0f), radius = 0.1f,
                },
            };
            effect.stains = new[] { new BloodStain { name = "Клякса", kind = BloodStainKind.Splat, size = new Vector2(0.5f, 0.85f) } };
            AssetDatabase.CreateAsset(effect, FallPath);
            return effect;
        }

        /// <summary>Файл переиспользуем: настройки автора остаются, меняются только меши и материалы внутри.</summary>
        private static EnemyCuts OpenAsset()
        {
            var book = AssetDatabase.LoadAssetAtPath<EnemyCuts>(AssetPath);
            if (book == null)
            {
                if (!AssetDatabase.IsValidFolder(Root + "/Resources")) AssetDatabase.CreateFolder(Root, "Resources");
                book = ScriptableObject.CreateInstance<EnemyCuts>();
                AssetDatabase.CreateAsset(book, AssetPath);
                return book;
            }
            foreach (UnityEngine.Object part in AssetDatabase.LoadAllAssetsAtPath(AssetPath))
                if (part != null && part != book) UnityEngine.Object.DestroyImmediate(part, true);
            return book;
        }

        /// <summary>Нарезки ещё нет или она от прежней версии: режем сами, как только редактор освободится.</summary>
        [InitializeOnLoadMethod]
        private static void Watch() => EditorApplication.delayCall += () =>
        {
            var book = AssetDatabase.LoadAssetAtPath<EnemyCuts>(AssetPath);
            if (book != null && book.version == Version) return;
            // Толпа ещё не запечена или запечена по-старому: после неё нарежется само.
            var crowd = AssetDatabase.LoadAssetAtPath<EnemyCrowdBake>(EnemyCrowdBaker.BakePath);
            if (crowd == null || !crowd.IsReady || !EnemyCrowdBaker.IsFresh(crowd)) return;
            EditorApplication.update += Soon;
        };

        private static void Soon()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= Soon;
            BakeFromMenu();
        }
    }
}
