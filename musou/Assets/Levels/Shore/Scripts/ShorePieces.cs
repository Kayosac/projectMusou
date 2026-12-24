using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>Место на краю куска, откуда уходит дорога на соседний.</summary>
    public struct ShorePort
    {
        /// <summary>Точка на краю, по земле, от середины куска.</summary>
        public Vector2 At;
        /// <summary>0 — восток, 1 — север, 2 — запад, 3 — юг.</summary>
        public int Side;
    }

    /// <summary>
    /// Один кусок берега: форма, выходы и что на нём стоит. Координаты свои, от середины, в метрах, земля на нуле.
    /// Новый кусок: наследник с Ground и Dress, плюс строчка в ShoreLayout.Pieces.
    /// </summary>
    public abstract class ShorePiece
    {
        public abstract string Name { get; }
        public abstract Vector2Int Columns { get; }
        public abstract ShorePort[] Ports { get; }
        /// <summary>Где появляется игрок, если вылазка началась здесь.</summary>
        public abstract Vector2 Start { get; }
        /// <summary>Главный выход, номер стороны: у него сосед есть всегда. -1 — такого нет.</summary>
        public virtual int Lead => -1;
        /// <summary>По краям низко. У кого там скалы, тот на сгибе наваливается ими на соседа, и к главному выходу такого не ставят.</summary>
        public virtual bool Low => true;
        /// <summary>На что она при этом смотрит. Пусто — на дорогу к соседу.</summary>
        public virtual Vector2? Face => null;

        /// <summary>Насколько торчит вверх и вниз от земли, м. По этой коробке куски расходятся в пространстве.</summary>
        public virtual float Tall => 22f;
        public virtual float Deep => 34f;

        /// <summary>Край ровный, а не рваный: здесь кусок склеен с соседом.</summary>
        public readonly bool[] Straight = new bool[4];
        /// <summary>Выходы, к которым что-то подвели.</summary>
        public readonly List<ShorePort> Used = new List<ShorePort>();
        public int Seed;

        public Vector2 Half => new Vector2(Columns.x, Columns.y) * (ShoreSlab.Pitch * 0.5f);

        /// <summary>Высота земли. NaN — пустота.</summary>
        protected abstract float Ground(float x, float z);
        /// <summary>Расставляет всё, что не столбы.</summary>
        public virtual void Dress(ShoreKit kit) { }

        public ShoreSlab Build() => new ShoreSlab(Columns.x, Columns.y, (ix, iz) =>
        {
            float x = (ix + 0.5f - Columns.x * 0.5f) * ShoreSlab.Pitch, z = (iz + 0.5f - Columns.y * 0.5f) * ShoreSlab.Pitch;
            return Torn(x, z) ? ShoreSlab.Void : Ground(x, z);
        }, Seed, Deep);

        /// <summary>Рваный край. У выходов и вдоль склейки он ровный.</summary>
        protected virtual bool Torn(float x, float z)
        {
            Vector2 half = Half;
            for (int side = 0; side < 4; side++)
            {
                bool wide = (side & 1) == 0;
                float inside = wide ? half.x - (side == 0 ? x : -x) : half.y - (side == 1 ? z : -z), along = wide ? z : x;
                float rag = 13f * Mathf.Pow(Noise(along / 17f + side * 40f, inside / 60f, 3), 1.3f) + 4f * Noise(along / 5f, side * 9f, 4);
                if (Straight[side]) rag = 0f;
                foreach (ShorePort port in Used)
                    if (port.Side == side) rag *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(9f, 24f, Mathf.Abs(along - (wide ? port.At.y : port.At.x))));
                if (inside < rag) return true;
            }
            // Углы отломаны.
            bool glued = Straight[x > 0f ? 0 : 2] || Straight[z > 0f ? 1 : 3];
            return !glued && half.x - Mathf.Abs(x) + (half.y - Mathf.Abs(z)) < 20f + 14f * Noise(x / 11f, z / 11f, 5);
        }

        protected float Noise(float x, float y, int salt) => ShoreNoise.Soft(x, y, Seed * 31 + salt);
        /// <summary>Мелкая неровность: ноги её чувствуют, а бег нет.</summary>
        protected float Rough(float x, float z) => 0.12f * ShoreNoise.Hash(Mathf.FloorToInt(x / ShoreSlab.Pitch), Mathf.FloorToInt(z / ShoreSlab.Pitch), Seed + 11);
        protected static float Between(float value, float from, float to) => Mathf.Clamp01(Mathf.InverseLerp(from, to, value));

        /// <summary>Далеко ли до ближайшего используемого выхода.</summary>
        protected float ToPort(float x, float z)
        {
            float nearest = 999f;
            foreach (ShorePort port in Used) nearest = Mathf.Min(nearest, Vector2.Distance(port.At, new Vector2(x, z)));
            return nearest;
        }

        protected static ShorePort Port(int side, float x, float z) => new ShorePort { Side = side, At = new Vector2(x, z) };
    }

    /// <summary>Плато: простор для орды, дыры в земле и редкие группы столбов.</summary>
    public sealed class ShorePlateau : ShorePiece
    {
        public override string Name => "Плато";
        public override Vector2Int Columns => new Vector2Int(68, 68);
        public override ShorePort[] Ports => new[] { Port(0, 102f, 0f), Port(1, 0f, 102f), Port(2, -102f, 0f), Port(3, 0f, -102f) };
        public override Vector2 Start => new Vector2(0f, -8f);

        private Vector4[] holes, stones;

        protected override float Ground(float x, float z)
        {
            if (holes == null) Scatter();
            foreach (Vector4 hole in holes)
                if (Vector2.Distance(new Vector2(x, z), new Vector2(hole.x, hole.y)) < hole.z * (0.72f + 0.55f * Noise(x / 7f, z / 7f, 21))) return ShoreSlab.Void;

            float h = Rough(x, z);
            // Две широкие ступени по полю: на них запрыгивают, а толпа обходит.
            float swell = Noise(x / 46f, z / 46f, 22);
            if (swell > 0.7f && ToPort(x, z) > 30f && new Vector2(x, z).magnitude > 20f) h += 1.5f;
            foreach (Vector4 stone in stones)
            {
                float far = Vector2.Distance(new Vector2(x, z), new Vector2(stone.x, stone.y));
                if (far > stone.z) continue;
                float own = ShoreNoise.Hash(Mathf.FloorToInt(x / 3f), Mathf.FloorToInt(z / 3f), Seed + 23);
                return stone.w * (1f - 0.55f * far / stone.z) * (0.7f + 0.5f * own);
            }
            return h;
        }

        private void Scatter()
        {
            holes = new Vector4[5];
            for (int i = 0; i < holes.Length; i++)
            {
                float angle = (i + 0.7f * ShoreNoise.Hash(i, 1, Seed)) * 72f * Mathf.Deg2Rad, far = Mathf.Lerp(38f, 66f, ShoreNoise.Hash(i, 2, Seed));
                holes[i] = new Vector4(Mathf.Cos(angle) * far, Mathf.Sin(angle) * far, Mathf.Lerp(6f, 12f, ShoreNoise.Hash(i, 3, Seed)), 0f);
            }
            stones = new Vector4[11];
            for (int i = 0; i < stones.Length; i++)
            {
                float angle = (i * 137.5f + 40f * ShoreNoise.Hash(i, 4, Seed)) * Mathf.Deg2Rad, far = Mathf.Lerp(22f, 84f, ShoreNoise.Hash(i, 5, Seed));
                var at = new Vector2(Mathf.Cos(angle) * far, Mathf.Sin(angle) * far);
                float size = ToPort(at.x, at.y) < 26f ? 0f : Mathf.Lerp(3.5f, 9f, ShoreNoise.Hash(i, 6, Seed));
                stones[i] = new Vector4(at.x, at.y, size, Mathf.Lerp(2.6f, 9f, ShoreNoise.Hash(i, 7, Seed)));
            }
        }
    }

    /// <summary>Ущелье: извилистое дно, стены уступами по три метра, поперёк висят упавшие столбы.</summary>
    public sealed class ShoreGorge : ShorePiece
    {
        public override string Name => "Ущелье";
        public override Vector2Int Columns => new Vector2Int(52, 76);
        public override ShorePort[] Ports => new[] { Port(1, Middle(114f), 114f), Port(3, Middle(-114f), -114f) };
        public override Vector2 Start => new Vector2(Middle(0f), 0f);
        public override bool Low => false;

        private const float FallsAt = 34f;

        private static float Middle(float z) => 15f * Mathf.Sin(z / 36f);
        private float HalfWidth(float z) => 13f + 9f * Noise(z / 30f, 0.5f, 31) + 5f * Mathf.Exp(-(z - FallsAt) * (z - FallsAt) / 300f);

        protected override float Ground(float x, float z)
        {
            float off = x - Middle(z), far = Mathf.Abs(off) - HalfWidth(z);
            if (far <= 0f)
            {
                float pool = Vector2.Distance(new Vector2(x, z), Pool);
                return pool < 11f ? -0.28f : Rough(x, z);
            }
            // Где-то уступы, по которым можно забраться, где-то глухая стена.
            float stairs = Noise(z / 24f + (off > 0f ? 50f : 0f), 0.5f, 32), own = ShoreNoise.Hash(Mathf.FloorToInt(x / 3f), Mathf.FloorToInt(z / 3f), Seed + 33);
            bool falls = off < 0f && Mathf.Abs(z - FallsAt) < 12f;
            float h = 3.1f * Mathf.Ceil(far / (stairs < 0.42f ? 1.6f : 6.2f)) - 0.35f * own;
            float top = 17f + 5f * Noise(x / 20f, z / 20f, 34);
            if (falls) return top - 0.4f * own;
            return h > top ? top - 0.4f * own : h;
        }

        private Vector2 Pool => new Vector2(Middle(FallsAt) - HalfWidth(FallsAt) + 5f, FallsAt);

        public override void Dress(ShoreKit kit)
        {
            Vector2 pool = Pool;
            kit.Disc("Вода", new Vector3(pool.x, -0.06f, pool.y), 11.5f, kit.Water);
            kit.Falls("Водопад", new Vector3(pool.x - 4.2f, 17.5f, pool.y), 9f, 17.6f, 0f);
            for (int i = 0; i < 3; i++)
            {
                float z = -78f + i * 62f + 14f * ShoreNoise.Hash(i, 35, Seed), y = 6.4f + 3.2f * i;
                float reach = HalfWidth(z) + 9f, lean = 9f * (ShoreNoise.Hash(i, 36, Seed) - 0.5f);
                kit.Prism("Упавший столб", new Vector3(Middle(z) - reach, y, z - lean), new Vector3(Middle(z) + reach, y + 0.6f, z + lean), 1.7f, kit.Rock, true);
            }
        }
    }

    /// <summary>Дорога над обрывом: длинная прямая под разгон, в двух местах оборвана, вдоль скалы остаётся тропа.</summary>
    public sealed class ShoreRoad : ShorePiece
    {
        public const float Middle = 16f;
        private const float Lane = 7f;
        private static readonly Vector2[] Cuts = { new Vector2(-62f, 4.6f), new Vector2(58f, 4.6f) };

        public override string Name => "Дорога";
        public override Vector2Int Columns => new Vector2Int(26, 104);
        public override ShorePort[] Ports => new[] { Port(1, Middle, 156f), Port(3, Middle, -156f), Port(0, 39f, -6f) };
        public override Vector2 Start => new Vector2(Middle, -130f);
        public override bool Low => false;

        protected override float Ground(float x, float z)
        {
            foreach (Vector2 cut in Cuts)
                if (x > 5f && Mathf.Abs(z - cut.x + 2f * (Noise(x / 6f, cut.x, 41) - 0.5f)) < cut.y) return ShoreSlab.Void;
            float wall = 1.5f - x; // скала начинается слева от тропы
            if (wall <= 0f) return x > Middle - Lane && x < Middle + Lane ? -0.05f : Rough(x, z);
            float own = ShoreNoise.Hash(Mathf.FloorToInt(x / 3f), Mathf.FloorToInt(z / 3f), Seed + 42);
            float stairs = Noise(z / 26f, 0.5f, 43);
            float h = 3.1f * Mathf.Ceil(wall / (stairs > 0.6f ? 6f : 1.8f)), top = 9f + 13f * Noise(z / 34f, x / 40f, 44);
            return Mathf.Min(h, top) - 0.5f * own;
        }

        public override void Dress(ShoreKit kit)
        {
            float half = Half.y;
            float from = -half;
            foreach (Vector2 cut in Cuts)
            {
                Slab(kit, from, cut.x - cut.y - 1.2f);
                from = cut.x + cut.y + 1.2f;
            }
            Slab(kit, from, half);

            // Пробка: машины бросили кто как, но проезд для разгона остался.
            for (int i = 0; i < 26; i++)
            {
                float z = -half + 14f + i * 11.4f + 5f * ShoreNoise.Hash(i, 45, Seed);
                bool cut = false;
                foreach (Vector2 c in Cuts) cut |= Mathf.Abs(z - c.x) < c.y + 5f;
                if (cut || Mathf.Abs(z - Start.y) < 9f || ToPort(Middle, z) < 20f || ShoreNoise.Hash(i, 46, Seed) < 0.24f) continue;
                float lane = ShoreNoise.Hash(i, 47, Seed) < 0.5f ? -4.6f : 4.6f, turn = (ShoreNoise.Hash(i, 48, Seed) - 0.5f) * 34f;
                kit.Car(new Vector3(Middle + lane, 0.1f, z), turn + (lane > 0f ? 0f : 180f), i);
            }

            // Отбойник: сам край не держит, кое-где вырван.
            for (float z = -half + 6f; z < half - 6f; z += 6f)
            {
                if (ShoreNoise.Hash(Mathf.RoundToInt(z), 49, Seed) < 0.35f || ToPort(28f, z) < 22f) continue;
                bool cut = false;
                foreach (Vector2 c in Cuts) cut |= Mathf.Abs(z - c.x) < c.y + 6f;
                if (!cut) kit.Box("Отбойник", new Vector3(Middle + Lane + 1.2f, 0.62f, z), new Vector3(0.18f, 0.42f, 5.8f), 0f, kit.Metal);
            }
        }

        private static void Slab(ShoreKit kit, float from, float to)
        {
            for (float z = from; z < to - 0.5f; z += 24f)
            {
                float end = Mathf.Min(z + 24f, to);
                kit.Box("Асфальт", new Vector3(Middle, -0.1f, (z + end) * 0.5f), new Vector3(Lane * 2f, 0.4f, end - z), 0f, kit.Asphalt);
            }
            for (float z = from + 3f; z < to - 4f; z += 8f) kit.Box("Разметка", new Vector3(Middle, 0.105f, z + 1.5f), new Vector3(0.22f, 0.012f, 3.4f), 0f, kit.Paint, false);
        }
    }

    /// <summary>Хранилище: главное место. Мачту видно отовсюду, на крышу можно забраться по контейнерам.</summary>
    public sealed class ShoreVault : ShorePiece
    {
        public override string Name => "Хранилище";
        public override Vector2Int Columns => new Vector2Int(66, 62);
        public override ShorePort[] Ports => new[] { Port(0, 99f, -30f), Port(1, -40f, 93f), Port(2, -99f, -30f), Port(3, 0f, -93f) };
        public override Vector2 Start => new Vector2(0f, -56f);

        protected override float Ground(float x, float z)
        {
            // Двор ровный, к краям скала сама собой.
            bool yard = Mathf.Abs(x) < 66f && z > -44f && z < 62f;
            if (yard) return 0f;
            float h = Rough(x, z);
            float rise = Noise(x / 15f, z / 15f, 51);
            return rise > 0.76f && ToPort(x, z) > 26f && Mathf.Abs(x) > 28f ? h + (rise - 0.76f) * 26f : h;
        }

        public override void Dress(ShoreKit kit)
        {
            // Главный корпус ступенями: 3,2, 6,4 и 9,6 м, каждая берётся прыжком.
            kit.Box("Корпус", new Vector3(0f, 4.8f, 34f), new Vector3(78f, 9.6f, 34f), 0f, kit.Concrete);
            kit.Box("Корпус низкий", new Vector3(-46f, 3.2f, 30f), new Vector3(16f, 6.4f, 26f), 0f, kit.Concrete);
            kit.Box("Крыльцо", new Vector3(0f, 1.6f, 13f), new Vector3(26f, 3.2f, 10f), 0f, kit.Concrete);
            kit.Box("Ворота", new Vector3(0f, 1.3f, 7.93f), new Vector3(9f, 2.6f, 0.2f), 0f, kit.Dark, false);
            for (int i = 0; i < 9; i++) kit.Box("Щель", new Vector3(-34f + i * 8.5f, 6.6f, 16.95f), new Vector3(1.1f, 4.2f, 0.16f), 0f, kit.Dark, false);

            // Охлаждение на крыше.
            for (int i = 0; i < 8; i++)
            {
                var at = new Vector3(-27f + i % 4 * 13f, 9.6f, 28f + i / 4 * 11f);
                kit.Tube("Вентилятор", at, 3.6f, 1.7f, kit.Metal);
                kit.Tube("Решётка", at + Vector3.up * 1.7f, 3.1f, 0.06f, kit.Dark, false);
            }

            // Мачта с красным огнём.
            var foot = new Vector3(30f, 9.6f, 42f);
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1f : 1f, sz = i < 2 ? -1f : 1f;
                kit.Beam("Мачта", foot + new Vector3(sx * 2.4f, 0f, sz * 2.4f), foot + new Vector3(sx * 0.5f, 46f, sz * 0.5f), 0.32f, kit.Metal);
            }
            for (int i = 1; i < 9; i++)
            {
                float r = Mathf.Lerp(2.4f, 0.5f, i / 9f) * 2f + 0.3f;
                kit.Box("Мачта", foot + Vector3.up * (i * 5.1f), new Vector3(r, 0.24f, r), 0f, kit.Metal, false);
            }
            kit.Box("Огонь", foot + Vector3.up * 47f, new Vector3(1.4f, 1.8f, 1.4f), 0f, kit.Lamp, false);

            // Двор: контейнеры с серверами рядами, проходы между ними шире, чем нужно для разгона.
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 6; i++)
                {
                    if (ShoreNoise.Hash(row, i, Seed + 52) < 0.2f) continue;
                    float x = (i - 2.5f) * 17f + (row & 1) * 5f, z = -4f - row * 14f, turn = (ShoreNoise.Hash(row, i, Seed + 53) - 0.5f) * 12f;
                    if (Mathf.Abs(x) < 6f) continue;
                    kit.Box("Контейнер", new Vector3(x, 1.35f, z), new Vector3(9f, 2.7f, 2.9f), turn, row == 1 ? kit.Paint : kit.Metal);
                    if (ShoreNoise.Hash(row, i, Seed + 54) > 0.72f) kit.Box("Контейнер", new Vector3(x + 1f, 4.05f, z), new Vector3(9f, 2.7f, 2.9f), turn + 7f, kit.Rust);
                }
        }
    }
}
