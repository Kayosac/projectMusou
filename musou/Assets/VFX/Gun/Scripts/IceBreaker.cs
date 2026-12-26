using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace Musou
{
    /// <summary>
    /// Замёрзший враг разваливается, как статуя, на десяток крупных кусков: голова, руки, торс, ноги. Мельче не делить: сотня разбитых сразу превращается в конфетти.
    /// Меш каждого облика один раз делится на куски в фоне, каждый слом закрыт своей неровной стенкой, поэтому куски сплошные.
    /// На разбитого уходит только его поза (матрицы костей), всё остальное считает видеокарта: шейдер Musou/Ice Break.
    /// Ни объектов, ни физики нет, поэтому сотня разбитых сразу ничего не стоит процессору.
    /// </summary>
    public sealed class IceBreaker : IDisposable
    {
        private const int Most = 160, BonesEach = 64;
        private const float Life = 1.15f;       // столько же живут куски в шейдере, с
        private const float Tall = 1.75f;       // рост, принятый за 1 в метках тела, м
        private const float Weld = 0.015f;      // мельче этого меш не нужен, доли роста

        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            public Vector4 Place, Normal, Rest, Uv, Weights;
            public uint B0, B1, B2, B3;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Chunk
        {
            public Vector4 Place, Luck, Weights;
            public uint B0, B1, B2, B3;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Broken
        {
            public Vector4 Where, Time, Push;
        }

        private sealed class Model
        {
            public Task<(Vertex[] vertices, Chunk[] chunks)> Work;
            public GraphicsBuffer Vertices, Chunks;
            public Material Look;
            public Matrix4x4[] Binds;
            public int Count;
            public MaterialPropertyBlock Paint;
        }

        private sealed class Piece
        {
            public Model Model;
            public Broken Data;
            public int Slot;
        }

        private static readonly int VerticesId = Shader.PropertyToID("_Vertices"), ChunksId = Shader.PropertyToID("_Chunks"), BrokenId = Shader.PropertyToID("_Broken"), BonesId = Shader.PropertyToID("_Bones");
        private static readonly int FirstId = Shader.PropertyToID("_First"), EachId = Shader.PropertyToID("_BonesEach"), MapId = Shader.PropertyToID("_BaseColorMap"), SeedId = Shader.PropertyToID("_Seed"), HeroId = Shader.PropertyToID("_Hero");

        private readonly Shader shader;
        private readonly Dictionary<Mesh, Model> models = new Dictionary<Mesh, Model>();
        private readonly Dictionary<EnemyBody, SkinnedMeshRenderer> wholes = new Dictionary<EnemyBody, SkinnedMeshRenderer>();
        private readonly Dictionary<SkinnedMeshRenderer, Transform[]> bones = new Dictionary<SkinnedMeshRenderer, Transform[]>();
        private readonly Dictionary<EnemyBody, Vector4[]> grips = new Dictionary<EnemyBody, Vector4[]>();
        private readonly List<Piece> alive = new List<Piece>();
        private readonly Stack<int> free = new Stack<int>();
        private readonly Vector4[] pose = new Vector4[BonesEach * 3];
        private readonly Broken[] packed = new Broken[Most];
        private GraphicsBuffer poses, broken;
        private int look;

        // Откуда растут куски: место в позе покоя, доли роста, руки в стороны. У каждого облика середины чуть сдвинуты.
        private static readonly Vector3[] Seeds =
        {
            new Vector3(0f, 0.93f, 0.01f), new Vector3(0.045f, 0.75f, 0f), new Vector3(-0.055f, 0.70f, 0f), new Vector3(0f, 0.55f, 0f),
            new Vector3(0.18f, 0.79f, 0f), new Vector3(-0.18f, 0.79f, 0f), new Vector3(0.36f, 0.79f, 0f), new Vector3(-0.36f, 0.79f, 0f),
            new Vector3(0.06f, 0.37f, 0f), new Vector3(-0.06f, 0.37f, 0f), new Vector3(0.06f, 0.12f, 0f), new Vector3(-0.06f, 0.12f, 0f)
        };

        public IceBreaker(GunLook look)
        {
            shader = look.ice;
            if (shader == null)
            {
                Debug.LogWarning("[Gun] Нет шейдера льда в Resources/Gun: разбитые будут просто пропадать");
                return;
            }
            poses = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Most * BonesEach * 3, 16);
            broken = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Most, Marshal.SizeOf<Broken>());
            for (int i = Most - 1; i >= 0; i--) free.Push(i);
        }

        public void Dispose()
        {
            poses?.Dispose();
            broken?.Dispose();
            foreach (Model model in models.Values)
            {
                if (model == null) continue;
                model.Vertices?.Dispose();
                model.Chunks?.Dispose();
                CoreUtils.Destroy(model.Look);
            }
            models.Clear();
        }

        // ───────── Снаружи ─────────

        /// <summary>Запоминает позу этого мига.</summary>
        public void Grip(EnemyBody enemy, Renderer[] skins)
        {
            if (shader == null || !Read(enemy, skins, out _)) return;
            if (!grips.TryGetValue(enemy, out Vector4[] kept)) grips[enemy] = kept = new Vector4[pose.Length];
            Array.Copy(pose, kept, pose.Length);
        }

        /// <param name="floor">Высота пола под ним.</param>
        /// <param name="haste">Во сколько раз быстрее растают куски.</param>
        public void Break(EnemyBody enemy, Renderer[] skins, Vector3 way, float floor, float haste)
        {
            if (shader == null || !Read(enemy, skins, out Model model) || model.Count == 0) return;
            if (grips.TryGetValue(enemy, out Vector4[] kept))
            {
                Array.Copy(kept, pose, pose.Length);
                grips.Remove(enemy);
            }
            if (free.Count == 0) Remove(0); // самые старые уже почти растаяли
            var piece = new Piece { Model = model, Slot = free.Pop() };
            Vector3 at = enemy.transform.position;
            SkinnedMeshRenderer skin = wholes[enemy];
            float seed = skin.sharedMaterial != null && skin.sharedMaterial.HasProperty(SeedId) ? Mathf.Abs(skin.sharedMaterial.GetFloat(SeedId)) : UnityEngine.Random.value;
            piece.Data = new Broken { Where = new Vector4(at.x, at.y, at.z, floor), Time = new Vector4(0f, seed, piece.Slot, enemy.transform.localScale.y), Push = new Vector4(way.x, way.y, way.z, haste) };
            poses.SetData(pose, 0, piece.Slot * pose.Length, pose.Length);
            alive.Add(piece);
        }

        /// <summary>Кадр. dt — время мира, hero — где героиня: куски между ней и камерой не рисуются, как и враги.</summary>
        public void Tick(float dt, Vector3 hero)
        {
            if (shader == null) return;
            Prepare();
            for (int i = alive.Count - 1; i >= 0; i--)
            {
                alive[i].Data.Time.x += dt;
                if (alive[i].Data.Time.x >= Life) Remove(i);
            }
            if (alive.Count == 0) return;
            int count = 0;
            foreach (Model model in models.Values)
            {
                if (model == null || model.Count == 0) continue;
                int first = count;
                foreach (Piece piece in alive)
                    if (piece.Model == model) packed[count++] = piece.Data;
                if (count == first) continue;
                model.Paint.SetFloat(FirstId, first);
                model.Paint.SetVector(HeroId, hero);
                var set = new RenderParams(model.Look) { worldBounds = new Bounds(alive[0].Data.Where, Vector3.one * 200f), matProps = model.Paint, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                Graphics.RenderPrimitives(set, MeshTopology.Triangles, model.Count, count - first);
            }
            broken.SetData(packed, 0, 0, count);
        }

        private void Remove(int index)
        {
            free.Push(alive[index].Slot);
            alive.RemoveAt(index);
        }

        // ───────── Поза ─────────

        private SkinnedMeshRenderer Whole(EnemyBody enemy, Renderer[] skins)
        {
            if (wholes.TryGetValue(enemy, out SkinnedMeshRenderer whole) && whole != null) return whole;
            // Цельный враг одним мешем: из всех, у кого есть метки тела, он самый большой.
            whole = null;
            foreach (Renderer skin in skins)
                if (skin is SkinnedMeshRenderer one && one.sharedMesh != null && one.sharedMesh.HasVertexAttribute(VertexAttribute.Color) && (whole == null || one.sharedMesh.vertexCount >= whole.sharedMesh.vertexCount)) whole = one;
            return wholes[enemy] = whole;
        }

        private bool Read(EnemyBody enemy, Renderer[] skins, out Model model)
        {
            model = null;
            SkinnedMeshRenderer whole = Whole(enemy, skins);
            if (whole == null) return false;
            model = Of(whole);
            if (model == null) return false;
            if (!bones.TryGetValue(whole, out Transform[] joints)) bones[whole] = joints = whole.bones;
            int count = Mathf.Min(joints.Length, model.Binds.Length, BonesEach);
            for (int i = 0; i < count; i++)
            {
                Matrix4x4 m = joints[i] != null ? joints[i].localToWorldMatrix * model.Binds[i] : Matrix4x4.identity;
                pose[i * 3] = m.GetRow(0);
                pose[i * 3 + 1] = m.GetRow(1);
                pose[i * 3 + 2] = m.GetRow(2);
            }
            return true;
        }

        // ───────── Куски ─────────

        /// <summary>Понемногу смотрит, какие облики вообще есть, и режет их заранее: на первом ударе ждать нельзя.</summary>
        private void Prepare()
        {
            if (EnemyBody.All.Count == 0) return;
            look = (look + 1) % EnemyBody.All.Count;
            EnemyBody enemy = EnemyBody.All[look];
            if (enemy != null && !wholes.ContainsKey(enemy))
            {
                SkinnedMeshRenderer whole = Whole(enemy, enemy.GetComponentsInChildren<SkinnedMeshRenderer>(true));
                if (whole != null) Of(whole);
            }
            foreach (Model model in models.Values)
            {
                if (model?.Work == null || !model.Work.IsCompleted) continue;
                Task<(Vertex[] vertices, Chunk[] chunks)> work = model.Work;
                model.Work = null;
                if (work.IsFaulted)
                {
                    Debug.LogException(work.Exception);
                    continue;
                }
                (Vertex[] vertices, Chunk[] chunks) = work.Result;
                if (vertices.Length == 0) continue;
                model.Vertices = new GraphicsBuffer(GraphicsBuffer.Target.Structured, vertices.Length, Marshal.SizeOf<Vertex>());
                model.Vertices.SetData(vertices);
                model.Chunks = new GraphicsBuffer(GraphicsBuffer.Target.Structured, chunks.Length, Marshal.SizeOf<Chunk>());
                model.Chunks.SetData(chunks);
                model.Paint = new MaterialPropertyBlock();
                model.Paint.SetBuffer(VerticesId, model.Vertices);
                model.Paint.SetBuffer(ChunksId, model.Chunks);
                model.Paint.SetBuffer(BrokenId, broken);
                model.Paint.SetBuffer(BonesId, poses);
                model.Paint.SetFloat(EachId, BonesEach);
                model.Count = vertices.Length;
                break; // по одному за кадр
            }
        }

        private Model Of(SkinnedMeshRenderer skin)
        {
            Mesh mesh = skin.sharedMesh;
            if (models.TryGetValue(mesh, out Model model)) return model;
            if (!mesh.isReadable || mesh.boneWeights.Length != mesh.vertexCount) return models[mesh] = null;
            models[mesh] = model = new Model { Binds = mesh.bindposes, Look = new Material(shader) { hideFlags = HideFlags.HideAndDontSave } };
            Material worn = skin.sharedMaterial;
            if (worn != null && worn.HasProperty(MapId)) model.Look.SetTexture(MapId, worn.GetTexture(MapId));
            Vector3[] points = mesh.vertices, normals = mesh.normals;
            Color[] marks = mesh.colors;
            Vector2[] uv = mesh.uv;
            BoneWeight[] weights = mesh.boneWeights;
            int[] corners = mesh.triangles;
            model.Work = Task.Run(() => Cut(points, normals, marks, uv, weights, corners));
            return model;
        }

        /// <summary>Делит меш на куски. Работает в фоне, Unity здесь не трогать.</summary>
        private static (Vertex[], Chunk[]) Cut(Vector3[] points, Vector3[] normals, Color[] marks, Vector2[] uv, BoneWeight[] weights, int[] corners)
        {
            var random = new Random(corners.Length);
            // Место в позе покоя, доли роста. Распаковка та же, что в FleshPlace.
            var rest = new Vector3[points.Length];
            for (int i = 0; i < rest.Length; i++) rest[i] = new Vector3((marks[i].r - 0.5f) / 0.85f, (marks[i].g - 0.05f) / 0.9f, (marks[i].b - 0.5f) * 0.5f);

            // Сливаем вершины по сетке: заодно срастаются швы развёртки, иначе у куска нашёлся бы край там, где его нет.
            var cells = new Dictionary<(int, int, int), int>();
            var owner = new int[points.Length];
            var first = new List<int>();
            for (int i = 0; i < points.Length; i++)
            {
                var cell = (Mathf.FloorToInt(rest[i].x / Weld), Mathf.FloorToInt(rest[i].y / Weld), Mathf.FloorToInt(rest[i].z / Weld));
                if (!cells.TryGetValue(cell, out int id))
                {
                    cells[cell] = id = first.Count;
                    first.Add(i);
                }
                owner[i] = id;
            }
            // После слияния нормали берём средние, иначе лёд на куске рябит. Изнанку и другую сторону ткани не смешиваем.
            var soft = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
                if (Vector3.Dot(normals[i], normals[first[owner[i]]]) > 0.2f) soft[first[owner[i]]] += normals[i];
            for (int i = 0; i < soft.Length; i++) soft[i] = soft[i].sqrMagnitude > 0.0001f ? soft[i].normalized : normals[i];
            var faces = new List<(int a, int b, int c, int from)>();
            for (int t = 0; t + 2 < corners.Length; t += 3)
            {
                int a = owner[corners[t]], b = owner[corners[t + 1]], c = owner[corners[t + 2]];
                if (a != b && b != c && a != c) faces.Add((a, b, c, t));
            }
            if (faces.Count == 0) return (Array.Empty<Vertex>(), Array.Empty<Chunk>());

            // Ещё раз по соседям: на крупных треугольниках остаток неровностей виден сильнее всего.
            var calm = (Vector3[])soft.Clone();
            foreach ((int a, int b, int c, int _) in faces)
            {
                Vector3 one = soft[first[a]], two = soft[first[b]], three = soft[first[c]];
                if (Vector3.Dot(one, two) > 0f) { calm[first[a]] += two * 0.35f; calm[first[b]] += one * 0.35f; }
                if (Vector3.Dot(two, three) > 0f) { calm[first[b]] += three * 0.35f; calm[first[c]] += two * 0.35f; }
                if (Vector3.Dot(three, one) > 0f) { calm[first[c]] += one * 0.35f; calm[first[a]] += three * 0.35f; }
            }
            normals = calm;

            // Во сколько раз единица меша отличается от метра.
            float inMesh = 0f, inRest = 0f;
            foreach ((int a, int b, int c, int _) in faces)
            {
                inMesh += Vector3.Distance(points[first[a]], points[first[b]]);
                inRest += Vector3.Distance(rest[first[a]], rest[first[b]]) * Tall;
            }
            float metre = inMesh / Mathf.Max(inRest, 0.0001f);

            // Кому из кусков ближе, тому треугольник и достаётся. Волна по расстоянию делает линию слома неровной.
            var seeds = Array.ConvertAll(Seeds, seed => seed + new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 0.05f);
            float turn = (float)random.NextDouble() * 20f;
            var piece = new int[faces.Count];
            for (int t = 0; t < piece.Length; t++)
            {
                Vector3 at = (rest[first[faces[t].a]] + rest[first[faces[t].b]] + rest[first[faces[t].c]]) / 3f;
                float best = float.PositiveInfinity;
                for (int k = 0; k < seeds.Length; k++)
                {
                    float d = Far(at, k);
                    if (d >= best) continue;
                    best = d;
                    piece[t] = k;
                }
            }

            // У одежды есть изнанка, карманы и пуговицы. Отдельными лоскутами они дают рябь, поэтому у куска остаётся только крупное.
            {
                var up = new Dictionary<(int, int), (int, int)>();
                (int, int) Top((int, int) v)
                {
                    if (!up.ContainsKey(v)) up[v] = v;
                    while (up[v] != v) v = up[v] = up[up[v]];
                    return v;
                }
                for (int t = 0; t < faces.Count; t++)
                {
                    up[Top((faces[t].a, piece[t]))] = Top((faces[t].b, piece[t]));
                    up[Top((faces[t].b, piece[t]))] = Top((faces[t].c, piece[t]));
                }
                var area = new Dictionary<(int, int), float>();
                var most = new float[seeds.Length];
                for (int t = 0; t < faces.Count; t++)
                {
                    Vector3 a = rest[first[faces[t].a]], b = rest[first[faces[t].b]], c = rest[first[faces[t].c]];
                    (int, int) top = Top((faces[t].a, piece[t]));
                    area.TryGetValue(top, out float had);
                    area[top] = had += Vector3.Cross(b - a, c - a).magnitude;
                    most[piece[t]] = Mathf.Max(most[piece[t]], had);
                }
                var whole = new List<(int a, int b, int c, int from)>();
                var kept = new List<int>();
                for (int t = 0; t < faces.Count; t++)
                {
                    if (area[Top((faces[t].a, piece[t]))] < most[piece[t]] * 0.22f) continue;
                    whole.Add(faces[t]);
                    kept.Add(piece[t]);
                }
                faces = whole;
                piece = kept.ToArray();
            }

            // Край куска идёт по треугольникам и выходит зубчатым. Сдвигаем его вершины на саму линию слома: дальше оба соседа стыкуются по ней.
            Matrix4x4 into = Fit(rest, points);
            var touch = new int[first.Count];
            var torn = new bool[first.Count];
            for (int i = 0; i < touch.Length; i++) touch[i] = -1;
            for (int t = 0; t < faces.Count; t++)
                foreach (int id in new[] { faces[t].a, faces[t].b, faces[t].c })
                {
                    if (touch[id] < 0) touch[id] = piece[t];
                    else if (touch[id] != piece[t]) torn[id] = true;
                }
            points = (Vector3[])points.Clone();
            for (int id = 0; id < torn.Length; id++)
            {
                if (!torn[id]) continue;
                Vector3 at = rest[first[id]], from = at;
                for (int step = 0; step < 3; step++)
                {
                    int one = 0, two = 1;
                    if (Far(at, 1) < Far(at, 0)) (one, two) = (1, 0);
                    for (int k = 2; k < seeds.Length; k++)
                    {
                        float d = Far(at, k);
                        if (d < Far(at, one)) (one, two) = (k, one);
                        else if (d < Far(at, two)) two = k;
                    }
                    Vector3 slope = (at - seeds[one]).normalized - (at - seeds[two]).normalized;
                    at -= slope * ((Far(at, one) - Far(at, two)) / Mathf.Max(slope.sqrMagnitude, 0.3f));
                }
                Vector3 move = Vector3.ClampMagnitude(at - from, 0.022f);
                points[first[id]] += into.MultiplyVector(move);
                rest[first[id]] = from + move;
            }

            // Край куска: ребро, по другую сторону которого уже чужой треугольник.
            var shared = new Dictionary<(int, int, int), int>();
            void Count(int a, int b, int k)
            {
                var key = (Mathf.Min(a, b), Mathf.Max(a, b), k);
                shared.TryGetValue(key, out int had);
                shared[key] = had + 1;
            }
            for (int t = 0; t < faces.Count; t++)
            {
                Count(faces[t].a, faces[t].b, piece[t]);
                Count(faces[t].b, faces[t].c, piece[t]);
                Count(faces[t].c, faces[t].a, piece[t]);
            }

            var chunks = new Chunk[seeds.Length];
            for (int k = 0; k < chunks.Length; k++)
            {
                Vector3 sum = Vector3.zero;
                int many = 0;
                for (int t = 0; t < faces.Count; t++)
                {
                    if (piece[t] != k) continue;
                    foreach (int v in new[] { first[faces[t].a], first[faces[t].b], first[faces[t].c] })
                    {
                        sum += points[v];
                        many++;
                    }
                }
                if (many == 0) continue;
                sum /= many;
                float size = 0f, nearest = float.PositiveInfinity;
                int like = 0;
                for (int t = 0; t < faces.Count; t++)
                {
                    if (piece[t] != k) continue;
                    int v = first[faces[t].a];
                    float d = (points[v] - sum).magnitude;
                    size = Mathf.Max(size, d);
                    if (d >= nearest) continue;
                    nearest = d;
                    like = v;
                }
                BoneWeight w = weights[like];
                chunks[k] = new Chunk
                {
                    Place = new Vector4(sum.x, sum.y, sum.z, size / metre), Weights = new Vector4(w.weight0, w.weight1, w.weight2, w.weight3),
                    Luck = new Vector4((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble()),
                    B0 = (uint)w.boneIndex0, B1 = (uint)w.boneIndex1, B2 = (uint)w.boneIndex2, B3 = (uint)w.boneIndex3,
                };
            }

            var vertices = new List<Vertex>(faces.Count * 4);
            var rims = new List<(int a, int b)>[seeds.Length];
            for (int t = 0; t < faces.Count; t++)
            {
                (int a, int b, int c, int from) = faces[t];
                int k = piece[t];
                vertices.Add(Corner(a, corners[from], k));
                vertices.Add(Corner(b, corners[from + 1], k));
                vertices.Add(Corner(c, corners[from + 2], k));
                Rim(a, b, k);
                Rim(b, c, k);
                Rim(c, a, k);
            }
            for (int k = 0; k < rims.Length; k++)
                if (rims[k] != null) Close(rims[k], k);
            return (vertices.ToArray(), chunks);

            float Far(Vector3 at, int k) => (at - seeds[k]).magnitude + 0.016f * Mathf.Sin(at.x * 41f + turn + k * 2.1f) * Mathf.Sin(at.y * 37f + turn * 1.7f + k) * Mathf.Sin(at.z * 45f + turn * 0.6f + k * 3.3f);
            Vertex Corner(int id, int look, int k)
            {
                int v = first[id];
                return Point(points[v], normals[v], rest[v], uv.Length > look ? uv[look] : Vector2.zero, weights[v], k, 0f, 0f);
            }
            void Rim(int a, int b, int k)
            {
                if (shared[(Mathf.Min(a, b), Mathf.Max(a, b), k)] == 1) (rims[k] ??= new List<(int, int)>()).Add((b, a));
            }
            // У куска бывает несколько сломов: у торса шея, плечи, пояс. Каждый замкнутый край закрываем отдельно, своей стенкой из двух поясов.
            void Close(List<(int a, int b)> edges, int k)
            {
                var root = new Dictionary<int, int>();
                int Find(int v)
                {
                    if (!root.ContainsKey(v)) root[v] = v;
                    while (root[v] != v) v = root[v] = root[root[v]];
                    return v;
                }
                foreach ((int a, int b) in edges) root[Find(a)] = Find(b);
                var loops = new Dictionary<int, List<(int a, int b)>>();
                foreach ((int a, int b) in edges)
                {
                    int id = Find(a);
                    if (!loops.TryGetValue(id, out List<(int a, int b)> loop)) loops[id] = loop = new List<(int a, int b)>();
                    loop.Add((a, b));
                }
                foreach (List<(int a, int b)> loop in loops.Values)
                {
                    if (loop.Count < 3) continue;
                    Vector3 middle = Vector3.zero, home = Vector3.zero;
                    foreach ((int a, int _) in loop)
                    {
                        middle += points[first[a]];
                        home += rest[first[a]];
                    }
                    middle /= loop.Count;
                    home /= loop.Count;
                    float wide = 0f;
                    int like = loop[0].a;
                    float nearest = float.PositiveInfinity;
                    foreach ((int a, int _) in loop)
                    {
                        float d = (points[first[a]] - middle).magnitude;
                        wide = Mathf.Max(wide, d);
                        if (d >= nearest) continue;
                        nearest = d;
                        like = a;
                    }
                    // Скол: несколько больших плоскостей, как у колотого льда. Мелкие грани рябят.
                    var planes = new (Vector3 lean, float deep)[5];
                    for (int i = 0; i < planes.Length; i++)
                        planes[i] = (new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 1.1f, 0.22f * (float)random.NextDouble());
                    var core = new Vector3(chunks[k].Place.x, chunks[k].Place.y, chunks[k].Place.z);
                    Vector3 inward = (core - middle).normalized;
                    BoneWeight w = weights[first[like]];
                    Vector3 Sunk(Vector3 at)
                    {
                        float deep = -1f;
                        foreach ((Vector3 lean, float start) in planes) deep = Mathf.Max(deep, Vector3.Dot(lean, at - middle) / Mathf.Max(wide, 0.0001f) + start);
                        return at + inward * (wide * (deep - 0.12f));
                    }
                    Vertex heart = Point(Sunk(middle), -inward, home, Vector2.zero, w, k, 1f, 1f);
                    var ring = new Dictionary<(int, int), Vertex>();
                    Vertex Belt(int id, int belt)
                    {
                        if (ring.TryGetValue((id, belt), out Vertex made)) return made;
                        float u = belt == 0 ? 0.3f : 0.65f;
                        return ring[(id, belt)] = Point(Sunk(Vector3.Lerp(points[first[id]], middle, u)), -inward, rest[first[id]], Vector2.zero, weights[first[id]], k, u, 1f);
                    }
                    void Quad(Vertex one, Vertex two, Vertex three, Vertex four)
                    {
                        vertices.Add(one);
                        vertices.Add(two);
                        vertices.Add(three);
                        vertices.Add(three);
                        vertices.Add(two);
                        vertices.Add(four);
                    }
                    foreach ((int a, int b) in loop)
                    {
                        Vertex one = Point(points[first[a]], normals[first[a]], rest[first[a]], Vector2.zero, weights[first[a]], k, 0f, 1f), two = Point(points[first[b]], normals[first[b]], rest[first[b]], Vector2.zero, weights[first[b]], k, 0f, 1f);
                        Quad(one, two, Belt(a, 0), Belt(b, 0));
                        Quad(Belt(a, 0), Belt(b, 0), Belt(a, 1), Belt(b, 1));
                        vertices.Add(Belt(a, 1));
                        vertices.Add(Belt(b, 1));
                        vertices.Add(heart);
                    }
                }
            }
        }

        /// <summary>Как сдвиг в позе покоя переходит в сдвиг в меше: поворот и размер у них могут быть разные.</summary>
        private static Matrix4x4 Fit(Vector3[] from, Vector3[] to)
        {
            Vector3 midFrom = Vector3.zero, midTo = Vector3.zero;
            for (int i = 0; i < from.Length; i++)
            {
                midFrom += from[i];
                midTo += to[i];
            }
            midFrom /= from.Length;
            midTo /= to.Length;
            var cross = new double[3, 3];
            var square = new double[3, 3];
            for (int i = 0; i < from.Length; i++)
            {
                Vector3 f = from[i] - midFrom, t = to[i] - midTo;
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        cross[r, c] += t[r] * f[c];
                        square[r, c] += f[r] * f[c];
                    }
            }
            double A(int r, int c) => square[r, c];
            double det = A(0, 0) * (A(1, 1) * A(2, 2) - A(1, 2) * A(2, 1)) - A(0, 1) * (A(1, 0) * A(2, 2) - A(1, 2) * A(2, 0)) + A(0, 2) * (A(1, 0) * A(2, 1) - A(1, 1) * A(2, 0));
            Matrix4x4 result = Matrix4x4.identity;
            if (Math.Abs(det) < 1e-12) return result;
            var back = new double[3, 3];
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                {
                    int r1 = (c + 1) % 3, r2 = (c + 2) % 3, c1 = (r + 1) % 3, c2 = (r + 2) % 3;
                    back[r, c] = (A(r1, c1) * A(r2, c2) - A(r1, c2) * A(r2, c1)) / det;
                }
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    result[r, c] = (float)(cross[r, 0] * back[0, c] + cross[r, 1] * back[1, c] + cross[r, 2] * back[2, c]);
            return result;
        }

        private static Vertex Point(Vector3 at, Vector3 normal, Vector3 rest, Vector2 uv, BoneWeight w, int piece, float deep, float wall) => new Vertex
        {
            Place = new Vector4(at.x, at.y, at.z, deep), Normal = new Vector4(normal.x, normal.y, normal.z, wall), Rest = new Vector4(rest.x, rest.y, rest.z, piece), Uv = uv,
            Weights = new Vector4(w.weight0, w.weight1, w.weight2, w.weight3), B0 = (uint)w.boneIndex0, B1 = (uint)w.boneIndex1, B2 = (uint)w.boneIndex2, B3 = (uint)w.boneIndex3,
        };
    }
}
