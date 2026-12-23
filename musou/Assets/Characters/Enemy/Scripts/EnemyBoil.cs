using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Нарыв: нарост, который у некоторых врагов время от времени надувается. Надувшийся лопается от прицельного выстрела, см. PlayerCombat.Boils.
    /// Рисует его шейдер, поэтому здесь та же арифметика, что в FleshBoilOf и FleshSwell из EnemyFleshCore.hlsl: где видно шар, туда и надо попасть.
    /// Менять только вместе. Кто с нарывом и когда он надут, целиком решает личное число врага и время мира, хранить ничего не нужно.
    /// </summary>
    public static class EnemyBoil
    {
        private const float Tall = 1.75f;   // FLESH_TALL
        private const float Enough = 0.5f;  // с какой доли считаем, что надулся
        private const float Up = 0.9f, Down = 0.5f; // за сколько секунд надувается и спадает

        /// <summary>Кожа облика: места в позе покоя и всё, чтобы поставить их в нынешнюю позу.</summary>
        private sealed class Hide
        {
            public Vector3[] Points, Normals;
            public Color[] Marks;
            public BoneWeight[] Weights;
            public Matrix4x4[] Binds;
        }

        private sealed class Worn
        {
            public SkinnedMeshRenderer[] Skins;
            public Transform[][] Bones;
            public Transform Hips, Neck;
        }

        private static readonly Dictionary<Mesh, Hide> hides = new Dictionary<Mesh, Hide>();
        private static readonly Dictionary<EnemyBody, Worn> bodies = new Dictionary<EnemyBody, Worn>();
        private static readonly List<Vector4> shell = new List<Vector4>();
        private static Matrix4x4[] posed = new Matrix4x4[128];
        private static bool[] ready = new bool[128];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            hides.Clear();
            bodies.Clear();
        }

        /// <summary>Надут ли сейчас нарыв у врага с этим личным числом.</summary>
        public static bool IsSwollen(float seed) => Place(seed, out _, out _, out float full) && full >= Enough;

        /// <summary>Личное число врага: оно лежит в его материале. Меньше нуля — нет.</summary>
        public static float SeedOf(EnemyBody enemy)
        {
            Worn worn = Of(enemy);
            return worn != null ? Seed(worn) : -1f;
        }

        /// <summary>Где сейчас надувшийся нарыв этого врага. false — его нет или он спал. at — середина шара в мире, size — радиус, м.</summary>
        public static bool Find(EnemyBody enemy, out Vector3 at, out float size)
        {
            at = default;
            size = 0f;
            Worn worn = Of(enemy);
            if (worn == null) return false;
            float seed = Seed(worn);
            if (seed < 0f || !Place(seed, out Vector3 spot, out float wide, out float full) || full < Enough) return false;

            // Берём кожу вокруг нарыва в нынешней позе и раздуваем её так же, как шейдер.
            shell.Clear();
            float bulge = Tall * EnemyFlesh.Book.bulge, sum = 0f;
            for (int s = 0; s < worn.Skins.Length; s++)
            {
                Hide hide = Read(worn.Skins[s].sharedMesh);
                if (hide == null) continue;
                Transform[] bones = worn.Bones[s];
                if (posed.Length < bones.Length)
                {
                    posed = new Matrix4x4[bones.Length];
                    ready = new bool[bones.Length];
                }
                System.Array.Clear(ready, 0, bones.Length);
                for (int i = 0; i < hide.Marks.Length; i++)
                {
                    Color mark = hide.Marks[i];
                    float x = (mark.r - 0.5f) / 0.85f - spot.x, y = (mark.g - 0.05f) / 0.9f - spot.y, z = (mark.b - 0.5f) * 0.5f - spot.z;
                    float near = 1f - (x * x + y * y + z * z) / (wide * wide);
                    if (near <= 0f || mark.r >= 0.999f) continue;
                    BoneWeight w = hide.Weights[i];
                    Vector3 point = Vector3.zero, normal = Vector3.zero;
                    Add(bones, hide, w.boneIndex0, w.weight0, i, ref point, ref normal);
                    Add(bones, hide, w.boneIndex1, w.weight1, i, ref point, ref normal);
                    Add(bones, hide, w.boneIndex2, w.weight2, i, ref point, ref normal);
                    Add(bones, hide, w.boneIndex3, w.weight3, i, ref point, ref normal);
                    float high = wide * Mathf.Sqrt(near) * (0.95f * Smooth(0f, 0.35f, near + 0.12f) + 0.14f) * bulge * mark.a; // 0,14 — комки поверх шара, в среднем
                    point += normal.normalized * high;
                    shell.Add(new Vector4(point.x, point.y, point.z, near));
                    at += point * near;
                    sum += near;
                }
            }
            if (sum <= 0f) return false;
            at /= sum;
            float square = 0f;
            foreach (Vector4 point in shell) square = Mathf.Max(square, ((Vector3)point - at).sqrMagnitude * point.w);
            // У самого края кожа ещё лежит на теле, поэтому край в счёт почти не идёт. Совсем маленьким шар не бывает.
            size = Mathf.Max(Mathf.Sqrt(square), wide * Tall);
            return true;
        }

        /// <summary>
        /// Заслоняет ли нарыв кто-нибудь ближе него: то, чего не видно, под прицелом не считается. Смотрим только туловище и голову,
        /// в просвет между плечами и под рукой прицел проходит. Хозяин заслоняет сам себя: в грудь тому, у кого нарыв на спине, не считается.
        /// </summary>
        /// <param name="far">Сколько до нарыва по лучу, м.</param>
        public static bool IsHidden(Vector3 from, Vector3 way, float far)
        {
            const float Torso = 0.15f, Skull = 0.12f, Ahead = 0.12f;
            for (int i = 0; i < EnemyBody.All.Count; i++)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (enemy.IsGone) continue;
                float size = enemy.transform.localScale.y;
                Vector3 to = enemy.transform.position + Vector3.up * size - from;
                float along = Vector3.Dot(to, way);
                if (along < -1f || along > far + 1f || (to - way * along).sqrMagnitude > 1.5f * 1.5f) continue;
                Worn worn = Of(enemy);
                if (worn == null || worn.Hips == null || worn.Neck == null) continue;
                if (Crosses(from, way, worn.Hips.position, worn.Neck.position, Torso * size, far - Ahead) || Crosses(from, way, enemy.HeadAt, enemy.HeadAt, Skull * size, far - Ahead)) return true;
            }
            return false;
        }

        /// <summary>Проходит ли луч ближе wide от отрезка a–b раньше, чем через far метров.</summary>
        private static bool Crosses(Vector3 from, Vector3 way, Vector3 a, Vector3 b, float wide, float far)
        {
            Vector3 along = b - a, gap = a - from;
            float length = along.sqrMagnitude, lean = Vector3.Dot(along, way), square = length - lean * lean, t = 0f;
            if (square > 0.0001f) t = Mathf.Clamp01((lean * Vector3.Dot(gap, way) - Vector3.Dot(gap, along)) / square);
            Vector3 to = a + along * t - from;
            float distance = Vector3.Dot(to, way);
            return distance > 0f && distance < far && (to - way * distance).sqrMagnitude < wide * wide;
        }

        private static void Add(Transform[] bones, Hide hide, int bone, float weight, int vertex, ref Vector3 point, ref Vector3 normal)
        {
            if (weight <= 0f || bones[bone] == null) return;
            if (!ready[bone])
            {
                posed[bone] = bones[bone].localToWorldMatrix * hide.Binds[bone];
                ready[bone] = true;
            }
            point += posed[bone].MultiplyPoint3x4(hide.Points[vertex]) * weight;
            normal += posed[bone].MultiplyVector(hide.Normals[vertex]) * weight;
        }

        private static Hide Read(Mesh mesh)
        {
            if (mesh == null) return null;
            if (hides.TryGetValue(mesh, out Hide hide)) return hide;
            if (mesh.isReadable && mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color))
            {
                hide = new Hide { Points = mesh.vertices, Normals = mesh.normals, Marks = mesh.colors, Weights = mesh.boneWeights, Binds = mesh.bindposes };
                if (hide.Marks.Length != hide.Points.Length || hide.Weights.Length != hide.Points.Length || hide.Normals.Length != hide.Points.Length) hide = null;
            }
            return hides[mesh] = hide;
        }

        private static Worn Of(EnemyBody enemy)
        {
            if (enemy == null) return null;
            if (bodies.TryGetValue(enemy, out Worn worn)) return worn;
            var animator = enemy.GetComponentInChildren<Animator>();
            SkinnedMeshRenderer[] skins = animator != null ? animator.GetComponentsInChildren<SkinnedMeshRenderer>(true) : null;
            if (skins != null && skins.Length > 0) worn = new Worn
            {
                Skins = skins, Bones = System.Array.ConvertAll(skins, s => s.bones), Hips = animator.GetBoneTransform(HumanBodyBones.Hips), Neck = animator.GetBoneTransform(HumanBodyBones.Neck),
            };
            return bodies[enemy] = worn;
        }

        private static float Seed(Worn worn)
        {
            foreach (SkinnedMeshRenderer skin in worn.Skins)
            {
                Material material = skin.sharedMaterial;
                if (material != null && material.HasProperty(EnemyFlesh.SeedId)) return material.GetFloat(EnemyFlesh.SeedId);
            }
            return -1f;
        }

        // ───────── Двойник шейдера ─────────

        /// <summary>FleshBoilOf: место в позе покоя (рост принят за 1), нынешний радиус и насколько надут.</summary>
        private static bool Place(float seed, out Vector3 at, out float size, out float full)
        {
            EnemyFlesh.Boils(out Vector4 boil, out Vector4 moment);
            at = default;
            size = full = 0f;
            Vector3 a = Luck(seed, 30);
            if (a.x >= boil.x) return false;
            Vector3 b = Luck(seed, 31), c = Luck(seed, 32);
            float side = b.x < 0.5f ? -1f : 1f, front = b.y < 0.8f ? 1f : -1f;
            if (c.x < 0.36f) at = new Vector3(side * Mathf.Lerp(0.075f, 0.105f, c.y), 0.825f, front * 0.02f);
            else if (c.x < 0.60f) at = new Vector3(side * 0.03f, 0.935f, front * 0.03f);
            else at = new Vector3(side * Mathf.Lerp(0f, 0.06f, c.y), Mathf.Lerp(0.60f, 0.74f, c.z), front * 0.075f);
            float now = moment.y > 0f ? Mathf.Floor(moment.x * moment.y + Frac(seed * 91.7f)) / moment.y : moment.x;
            float t = Frac(now / boil.z + a.y) * boil.z;
            full = Smooth(0f, Up, t) * (1f - Smooth(Up + boil.w, Up + boil.w + Down, t));
            size = boil.y * Mathf.Lerp(0.85f, 1.15f, a.z) * full;
            return true;
        }

        /// <summary>FleshHash и FleshLuck.</summary>
        private static Vector3 Luck(float seed, uint n)
        {
            unchecked
            {
                float scaled = seed * 65535f;
                scaled += 0.5f;
                uint x = (uint)scaled * 1664525u + 1013904223u, y = n * 1664525u + 1013904223u, z = 77u * 1664525u + 1013904223u;
                x += y * z; y += z * x; z += x * y;
                x ^= x >> 16; y ^= y >> 16; z ^= z >> 16;
                x += y * z; y += z * x; z += x * y;
                const float Unit = 1f / 16777216f;
                return new Vector3((x >> 8) * Unit, (y >> 8) * Unit, (z >> 8) * Unit);
            }
        }

        private static float Frac(float v) => v - Mathf.Floor(v);

        private static float Smooth(float from, float to, float v)
        {
            float t = Mathf.Clamp01((v - from) / (to - from));
            return t * t * (3f - 2f * t);
        }
    }
}
