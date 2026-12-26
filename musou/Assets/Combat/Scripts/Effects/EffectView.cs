using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Временный вид эффектов: плоские одноцветные фигуры лицом к камере. Каждому цвету своя сетка, поэтому стоит всё это почти ничего.
    /// Разряд и вспышка живут сами, диск нужно звать каждый кадр. Время им даёт PlayerEffects, на паузе картинка стоит.
    /// </summary>
    public sealed class EffectView
    {
        private const float Reroll = 1f / 15f; // раз в столько секунд разряд меняет излом

        private struct BoltShape
        {
            public Vector3 From, To;
            public float Width, Rise, Age, Life;
            public int Seed;
        }

        private struct StarShape
        {
            public Vector3 At;
            public float Size, Age, Life, Turn;
            public int Rays;
        }

        private struct DiscShape
        {
            public Vector3 At;
            public float Size;
        }

        private struct StreakShape
        {
            public Vector3 Tail, Head;
            public float Width;
        }

        private struct FlameShape
        {
            public Vector3 At;
            public float Height, Width;
            public int Seed;
        }

        private struct ArcShape
        {
            public Vector3 At;
            public float Radius, Turn, Sweep, Width, Shrink;
        }

        private struct LeafShape
        {
            public Vector3 At, Along;
            public float Length, Width;
        }

        private struct ConeShape
        {
            public Vector3 Foot, Tip;
            public float Width, Side;
        }

        private struct ShardShape
        {
            public Vector3 At, Speed, Axis;
            public float Size, Age, Life;
        }

        private sealed class Ink
        {
            public readonly List<BoltShape> Bolts = new List<BoltShape>();
            public readonly List<StarShape> Stars = new List<StarShape>();
            public readonly List<DiscShape> Discs = new List<DiscShape>();
            public readonly List<StreakShape> Streaks = new List<StreakShape>();
            public readonly List<FlameShape> Flames = new List<FlameShape>();
            public readonly List<ArcShape> Arcs = new List<ArcShape>();
            public readonly List<LeafShape> Leaves = new List<LeafShape>();
            public readonly List<ConeShape> Cones = new List<ConeShape>();
            public readonly List<ShardShape> Shards = new List<ShardShape>();
            public readonly List<Vector3> Points = new List<Vector3>();
            public readonly List<int> Faces = new List<int>();
            public Mesh Mesh;
            public Material Look;
            public MeshRenderer View;

            public bool IsEmpty => Bolts.Count + Stars.Count + Discs.Count + Streaks.Count + Flames.Count + Arcs.Count + Leaves.Count + Cones.Count + Shards.Count == 0;

            /// <summary>Те, кого рисуют на один кадр.</summary>
            public void Wipe()
            {
                Discs.Clear();
                Streaks.Clear();
                Flames.Clear();
                Arcs.Clear();
                Leaves.Clear();
                Cones.Clear();
            }
        }

        private readonly Dictionary<Color, Ink> inks = new Dictionary<Color, Ink>();
        private Vector3 eye, right, up;
        private int seeds;
        private float clock;

        private Ink Of(Color color)
        {
            if (inks.TryGetValue(color, out Ink ink)) return ink;
            ink = new Ink { Mesh = new Mesh { name = "Эффекты" }, Look = new Material(Shader.Find("Musou/HD Unlit")) };
            ink.Mesh.MarkDynamic();
            ink.Look.SetColor("_UnlitColor", color);
            ink.Look.SetFloat("_CullMode", (float)CullMode.Off);
            var holder = new GameObject("Эффекты", typeof(MeshFilter), typeof(MeshRenderer));
            holder.GetComponent<MeshFilter>().sharedMesh = ink.Mesh;
            ink.View = holder.GetComponent<MeshRenderer>();
            ink.View.sharedMaterial = ink.Look;
            ink.View.shadowCastingMode = ShadowCastingMode.Off;
            ink.View.receiveShadows = false;
            ink.View.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            ink.View.enabled = false;
            return inks[color] = ink;
        }

        // ───────── Что нарисовать ─────────

        /// <summary>Ломаный разряд из точки в точку. rise — насколько выгнут вверх: в толпе прямой прячется за телами.</summary>
        public void Bolt(Color color, Vector3 from, Vector3 to, float width, float rise, float life)
        {
            if ((to - from).sqrMagnitude < 0.01f) return;
            Of(color).Bolts.Add(new BoltShape { From = from, To = to, Width = width, Rise = rise, Life = Mathf.Max(life, 0.02f), Seed = ++seeds });
        }

        /// <summary>Вспышка с лучами: вырастает рывком и сжимается.</summary>
        public void Star(Color color, Vector3 at, float size, int rays, float life) =>
            Of(color).Stars.Add(new StarShape { At = at, Size = size, Rays = rays, Life = Mathf.Max(life, 0.02f), Turn = Random.value * 6.28f });

        /// <summary>Шар. Плоский цвет, поэтому хватает диска. Только на этот кадр.</summary>
        public void Disc(Color color, Vector3 at, float size) => Of(color).Discs.Add(new DiscShape { At = at, Size = size });

        /// <summary>Росчерк: у головы во всю ширину, к хвосту сходит на нет. Только на этот кадр.</summary>
        public void Streak(Color color, Vector3 tail, Vector3 head, float width) => Of(color).Streaks.Add(new StreakShape { Tail = tail, Head = head, Width = width });

        /// <summary>Язык пламени, сам качается. Только на этот кадр.</summary>
        public void Flame(Color color, Vector3 at, float height, float width, int seed) => Of(color).Flames.Add(new FlameShape { At = at, Height = height, Width = width, Seed = seed });

        /// <summary>Рукав воронки: лента по кругу, лёжа. turn и sweep в градусах, shrink — какую долю радиуса теряет к концу. Только на этот кадр.</summary>
        public void Arc(Color color, Vector3 at, float radius, float turn, float sweep, float width, float shrink) =>
            Of(color).Arcs.Add(new ArcShape { At = at, Radius = radius, Turn = turn * Mathf.Deg2Rad, Sweep = sweep * Mathf.Deg2Rad, Width = width, Shrink = shrink });

        /// <summary>Лепесток, вытянутый вдоль along. Только на этот кадр.</summary>
        public void Leaf(Color color, Vector3 at, Vector3 along, float length, float width) => Of(color).Leaves.Add(new LeafShape { At = at, Along = along, Length = length, Width = width });

        /// <summary>Грань шипа: side 1 — правая половина, −1 — левая. Вместе с другим цветом выходит объём. Только на этот кадр.</summary>
        public void Cone(Color color, Vector3 foot, Vector3 tip, float width, float side) => Of(color).Cones.Add(new ConeShape { Foot = foot, Tip = tip, Width = width, Side = side });

        /// <summary>Осколок: летит, крутится и падает.</summary>
        public void Shard(Color color, Vector3 at, Vector3 speed, float size, float life) =>
            Of(color).Shards.Add(new ShardShape { At = at, Speed = speed, Axis = Random.onUnitSphere, Size = size, Life = Mathf.Max(life, 0.02f) });

        // ───────── Кадр ─────────

        /// <summary>Начало кадра: то, что рисовали на один кадр, больше не нужно.</summary>
        public void Begin()
        {
            foreach (Ink ink in inks.Values) ink.Wipe();
        }

        /// <summary>Рисует всё, что накопилось. Звать после камеры.</summary>
        public void Draw(float dt)
        {
            Camera camera = Camera.main;
            if (camera == null) return;
            eye = camera.transform.position;
            right = camera.transform.right;
            up = camera.transform.up;
            clock += dt;
            foreach (Ink ink in inks.Values)
            {
                bool had = ink.View.enabled;
                if (!had && ink.IsEmpty) continue;
                ink.Points.Clear();
                ink.Faces.Clear();
                for (int i = ink.Bolts.Count - 1; i >= 0; i--)
                {
                    BoltShape bolt = ink.Bolts[i];
                    if (bolt.Age >= bolt.Life)
                    {
                        ink.Bolts.RemoveAt(i);
                        continue;
                    }
                    Add(ink, bolt);
                    bolt.Age += dt; // после: любой разряд виден хотя бы кадр
                    ink.Bolts[i] = bolt;
                }
                for (int i = ink.Stars.Count - 1; i >= 0; i--)
                {
                    StarShape star = ink.Stars[i];
                    if (star.Age >= star.Life)
                    {
                        ink.Stars.RemoveAt(i);
                        continue;
                    }
                    Add(ink, star);
                    star.Age += dt;
                    ink.Stars[i] = star;
                }
                for (int i = ink.Shards.Count - 1; i >= 0; i--)
                {
                    ShardShape shard = ink.Shards[i];
                    if (shard.Age >= shard.Life)
                    {
                        ink.Shards.RemoveAt(i);
                        continue;
                    }
                    Add(ink, shard);
                    shard.Age += dt;
                    shard.Speed += Vector3.down * (14f * dt);
                    shard.At += shard.Speed * dt;
                    ink.Shards[i] = shard;
                }
                foreach (DiscShape disc in ink.Discs) Add(ink, disc);
                foreach (StreakShape streak in ink.Streaks) Add(ink, streak);
                foreach (FlameShape flame in ink.Flames) Add(ink, flame);
                foreach (ArcShape arc in ink.Arcs) Add(ink, arc);
                foreach (LeafShape leaf in ink.Leaves) Add(ink, leaf);
                foreach (ConeShape cone in ink.Cones) Add(ink, cone);
                ink.Mesh.Clear();
                ink.View.enabled = ink.Points.Count > 0;
                if (!ink.View.enabled) continue;
                ink.Mesh.indexFormat = ink.Points.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                ink.Mesh.SetVertices(ink.Points);
                ink.Mesh.SetTriangles(ink.Faces, 0);
                ink.Mesh.RecalculateBounds();
            }
        }

        private void Add(Ink ink, in BoltShape bolt)
        {
            Vector3 way = bolt.To - bolt.From;
            float length = way.magnitude, left = 1f - bolt.Age / bolt.Life;
            Vector3 side = Vector3.Cross(way, eye - (bolt.From + bolt.To) * 0.5f);
            if (side.sqrMagnitude < 0.0001f) return;
            side.Normalize();
            Vector3 other = Vector3.Cross(way, side).normalized;
            int pieces = Mathf.Clamp(Mathf.CeilToInt(length / 0.4f), 5, 14), roll = bolt.Seed * 31 + Mathf.FloorToInt(bolt.Age / Reroll) * 7919;
            // Вдали толще, у самой камеры тоньше: на экране разряд примерно одинаковый.
            float half = bolt.Width * 0.5f * Mathf.Sqrt(left) * Mathf.Clamp(Vector3.Distance(eye, (bolt.From + bolt.To) * 0.5f) / 8f, 0.1f, 2.5f);
            float rise = bolt.Rise * Mathf.Clamp(length / 3f, 0.4f, 1f);
            int first = ink.Points.Count;
            for (int i = 0; i <= pieces; i++)
            {
                float share = (float)i / pieces, bend = i == 0 || i == pieces ? 0f : Mathf.Min(0.34f, length * 0.14f);
                Vector3 at = bolt.From + way * share + Vector3.up * (4f * share * (1f - share) * rise) + side * (bend * Noise(roll + i * 2)) + other * (bend * Noise(roll + i * 2 + 1));
                ink.Points.Add(at + side * half);
                ink.Points.Add(at - side * half);
                if (i == 0) continue;
                int a = first + i * 2 - 2;
                Face(ink, a, a + 1, a + 2);
                Face(ink, a + 2, a + 1, a + 3);
            }
        }

        private void Add(Ink ink, in StarShape star)
        {
            // Мало лучей — искра с тонкими иглами, много — сплошная вспышка. У самого объектива сжимается, иначе закрыла бы пол-экрана.
            float u = star.Age / star.Life, inner = star.Rays < 7 ? 0.14f : 0.36f, near = Mathf.InverseLerp(1f, 6f, Vector3.Distance(eye, star.At));
            float size = star.Size * near * (u < 0.3f ? Mathf.Lerp(0.45f, 1f, u / 0.3f) : 1f - (u - 0.3f) / 0.7f);
            int first = ink.Points.Count, count = star.Rays * 2;
            ink.Points.Add(star.At);
            for (int i = 0; i < count; i++)
            {
                float angle = star.Turn + Mathf.PI * i / star.Rays, far = size * (i % 2 == 0 ? 0.75f + 0.25f * Noise(i * 13 + star.Rays) : inner);
                ink.Points.Add(star.At + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * far);
                Face(ink, first, first + 1 + i, first + 1 + (i + 1) % count);
            }
        }

        private void Add(Ink ink, in DiscShape disc)
        {
            const int Steps = 18;
            // Ближе к камере на радиус: спереди шар торчит из тела, а не тонет в нём. У самого объектива сжимается, иначе закрыл бы пол-экрана.
            float size = disc.Size * Mathf.InverseLerp(1f, 4f, Vector3.Distance(eye, disc.At));
            Vector3 middle = disc.At + (eye - disc.At).normalized * size;
            int first = ink.Points.Count;
            ink.Points.Add(middle);
            for (int i = 0; i < Steps; i++)
            {
                float angle = Mathf.PI * 2f * i / Steps;
                ink.Points.Add(middle + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * size);
                Face(ink, first, first + 1 + i, first + 1 + (i + 1) % Steps);
            }
        }

        private void Add(Ink ink, in StreakShape streak)
        {
            Vector3 side = Vector3.Cross(streak.Head - streak.Tail, eye - streak.Head);
            if (side.sqrMagnitude < 0.0001f) return;
            side = side.normalized * (streak.Width * 0.5f * Mathf.InverseLerp(0.6f, 3f, Vector3.Distance(eye, streak.Head)));
            int first = ink.Points.Count;
            ink.Points.Add(streak.Tail);
            ink.Points.Add(streak.Head + side);
            ink.Points.Add(streak.Head - side);
            ink.Points.Add(streak.Head + (streak.Head - streak.Tail).normalized * (streak.Width * 0.8f));
            Face(ink, first, first + 1, first + 2);
            Face(ink, first + 1, first + 3, first + 2);
        }

        private void Add(Ink ink, in FlameShape flame)
        {
            float near = Mathf.InverseLerp(0.8f, 3f, Vector3.Distance(eye, flame.At)), beat = Mathf.Floor(clock * 12f), wild = Noise(flame.Seed * 7 + (int)beat);
            float tall = flame.Height * near * (0.8f + 0.2f * wild), half = flame.Width * 0.5f * near;
            if (tall < 0.02f) return;
            Vector3 lean = right * (flame.Width * 0.45f * Noise(flame.Seed * 3 + (int)beat * 5));
            int first = ink.Points.Count;
            // Капля с двумя языками: широкая внизу, острая сверху.
            ink.Points.Add(flame.At);
            ink.Points.Add(flame.At + right * half * 0.8f + Vector3.up * (tall * 0.16f));
            ink.Points.Add(flame.At + right * half * 0.95f + Vector3.up * (tall * (0.6f - 0.16f * wild)) + lean * 0.5f);
            ink.Points.Add(flame.At + right * half * 0.3f + Vector3.up * (tall * 0.45f) + lean * 0.3f);
            ink.Points.Add(flame.At + Vector3.up * tall + lean);
            ink.Points.Add(flame.At - right * half * 0.4f + Vector3.up * (tall * 0.42f) + lean * 0.3f);
            ink.Points.Add(flame.At - right * half * 0.95f + Vector3.up * (tall * (0.48f + 0.16f * wild)) + lean * 0.5f);
            ink.Points.Add(flame.At - right * half * 0.8f + Vector3.up * (tall * 0.16f));
            Face(ink, first, first + 1, first + 7);
            Face(ink, first + 1, first + 3, first + 7);
            Face(ink, first + 3, first + 5, first + 7);
            Face(ink, first + 1, first + 2, first + 3);
            Face(ink, first + 3, first + 4, first + 5);
            Face(ink, first + 5, first + 6, first + 7);
        }

        private void Add(Ink ink, in ArcShape arc)
        {
            const int Pieces = 14;
            int first = ink.Points.Count;
            Vector3 last = default;
            for (int i = 0; i <= Pieces; i++)
            {
                float share = (float)i / Pieces, angle = arc.Turn + arc.Sweep * share, far = arc.Radius * (1f - arc.Shrink * share);
                Vector3 at = arc.At + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * far;
                Vector3 along = i == 0 ? new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle)) : at - last;
                Vector3 side = Vector3.Cross(along, eye - at).normalized;
                // Снаружи остриё, к середине толще.
                float half = arc.Width * 0.5f * Mathf.Sin(Mathf.PI * Mathf.Pow(share, 0.7f)) * Mathf.InverseLerp(0.8f, 3f, Vector3.Distance(eye, at));
                ink.Points.Add(at + side * half);
                ink.Points.Add(at - side * half);
                last = at;
                if (i == 0) continue;
                int a = first + i * 2 - 2;
                Face(ink, a, a + 1, a + 2);
                Face(ink, a + 2, a + 1, a + 3);
            }
        }

        private void Add(Ink ink, in LeafShape leaf)
        {
            Vector3 side = Vector3.Cross(leaf.Along, eye - leaf.At);
            if (side.sqrMagnitude < 0.0001f) return;
            float near = Mathf.InverseLerp(0.7f, 3.5f, Vector3.Distance(eye, leaf.At));
            // Немного лежит: иначе все смотрели бы на камеру, как наклейки.
            side = (side.normalized + right * 0.25f).normalized * (leaf.Width * 0.5f * near);
            Vector3 along = leaf.Along * (leaf.Length * 0.5f * near);
            int first = ink.Points.Count;
            // Острый у основания, широкий и с выемкой на конце.
            ink.Points.Add(leaf.At + along * 0.8f);
            ink.Points.Add(leaf.At + along + side * 0.45f);
            ink.Points.Add(leaf.At + along * 0.5f + side);
            ink.Points.Add(leaf.At - along * 0.25f + side * 0.7f);
            ink.Points.Add(leaf.At - along);
            ink.Points.Add(leaf.At - along * 0.25f - side * 0.7f);
            ink.Points.Add(leaf.At + along * 0.5f - side);
            ink.Points.Add(leaf.At + along - side * 0.45f);
            for (int i = 1; i < 7; i++) Face(ink, first, first + i, first + i + 1);
        }

        private void Add(Ink ink, in ConeShape cone)
        {
            Vector3 side = Vector3.Cross(cone.Tip - cone.Foot, eye - cone.Foot);
            if (side.sqrMagnitude < 0.0001f) return;
            float near = Mathf.InverseLerp(0.8f, 3f, Vector3.Distance(eye, cone.Foot));
            side = side.normalized * (cone.Width * 0.5f * cone.Side * near);
            int first = ink.Points.Count;
            ink.Points.Add(cone.Foot);
            ink.Points.Add(cone.Foot + side);
            ink.Points.Add(cone.Tip);
            Face(ink, first, first + 1, first + 2);
        }

        private static void Add(Ink ink, in ShardShape shard)
        {
            Quaternion turn = Quaternion.AngleAxis(shard.Age * 700f, shard.Axis);
            float size = shard.Size * Mathf.Clamp01((1f - shard.Age / shard.Life) * 2.5f);
            int first = ink.Points.Count;
            ink.Points.Add(shard.At + turn * new Vector3(0f, size, 0f));
            ink.Points.Add(shard.At + turn * new Vector3(size * 0.45f, -size * 0.35f, 0f));
            ink.Points.Add(shard.At + turn * new Vector3(-size * 0.35f, -size * 0.6f, 0f));
            Face(ink, first, first + 1, first + 2);
        }

        private static void Face(Ink ink, int a, int b, int c)
        {
            ink.Faces.Add(a);
            ink.Faces.Add(b);
            ink.Faces.Add(c);
        }

        /// <summary>От −1 до 1, для одного числа всегда одно и то же.</summary>
        private static float Noise(int seed)
        {
            float wave = Mathf.Sin(seed * 12.9898f) * 43758.547f;
            return (wave - Mathf.Floor(wave)) * 2f - 1f;
        }

        /// <summary>Убрать всё сразу.</summary>
        public void Clear()
        {
            foreach (Ink ink in inks.Values)
            {
                ink.Bolts.Clear();
                ink.Stars.Clear();
                ink.Shards.Clear();
                ink.Wipe();
                if (ink.View != null) ink.View.enabled = false;
            }
        }

        public void Dispose()
        {
            foreach (Ink ink in inks.Values)
            {
                if (ink.View != null) Object.Destroy(ink.View.gameObject);
                Object.Destroy(ink.Mesh);
                Object.Destroy(ink.Look);
            }
            inks.Clear();
        }
    }
}
