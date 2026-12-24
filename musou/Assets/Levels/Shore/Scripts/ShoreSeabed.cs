using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Морское дно: чаша чёрного песка с обмелевшим руслом, вокруг уступы. На мели два траулера.
    /// Большой лежит кормой в песке, носом над пропастью: с кормы по аппарели взбегают на палубу, разгоняются вдоль левого борта и прыгают с носа.
    /// </summary>
    public sealed class ShoreSeabed : ShorePiece
    {
        public override string Name => "Морское дно";
        public override Vector2Int Columns => new Vector2Int(70, 66);
        public override ShorePort[] Ports => new[] { Port(0, 105f, -22f), Port(1, 8f, 99f), Port(2, -105f, -22f), Port(3, 8f, -99f) };
        public override Vector2 Start => new Vector2(12f, -46f);
        public override Vector2? Face => new Vector2(-24f, 40f);
        public override int Lead => 1; // туда смотрит нос траулера

        /// <summary>Как лежит большой траулер, в координатах острова.</summary>
        public static ShorePose Ship => Big;

        /// <summary>Как лежат корабли: середина палубы и наклон. Корма большого увязла, нос задран.</summary>
        private static readonly ShorePose Big = new ShorePose(new Vector3(-24f, 6.7f, 58f), Quaternion.Euler(-5.5f, -7f, -3.5f));
        private static readonly ShorePose Small = new ShorePose(new Vector3(60f, 2.3f, -64f), Quaternion.Euler(-2f, 118f, 15f));
        private const float SmallScale = 0.42f;

        // Кекуры: x, z, радиус, высота.
        private static readonly Vector4[] Stacks = { new Vector4(-72f, 20f, 7f, 7.4f), new Vector4(-64f, 62f, 8f, 9.5f), new Vector4(-80f, -58f, 9f, 5.2f), new Vector4(-46f, -76f, 6f, 4.1f), new Vector4(84f, -58f, 7f, 6.3f) };
        // Лужи: x, z, радиус.
        private static readonly Vector3[] Pools = { new Vector3(-48f, 6f, 8f), new Vector3(-3f, 40f, 6f), new Vector3(-60f, -38f, 10f), new Vector3(26f, -74f, 6f), new Vector3(-22f, -58f, 5f) };

        protected override float Ground(float x, float z)
        {
            Vector3 ship = Big.Unpoint(new Vector3(x, 6.7f, z));
            float own = ShoreNoise.Hash(Mathf.FloorToInt(x / 3f), Mathf.FloorToInt(z / 3f), Seed + 75);
            // Под носом земли нет: он висит над пропастью.
            if (z > 79f && Mathf.Abs(ship.x) < 9f + 5f * Noise(x / 6f, z / 6f, 76)) return ShoreSlab.Void;
            if (ship.z > 4f && ship.z < 21f)
            {
                float aside = Mathf.Abs(ship.x), rim = Big.Point(new Vector3(7.8f * Mathf.Sign(ship.x), 0f, ship.z)).y;
                // Держит корпус под скулами.
                if (aside < 11.5f) return rim - 3f - 0.4f * own;
                if (aside < 14.8f) return rim - 5.4f - 0.5f * own;
            }

            // У правого борта ступень: с неё запрыгивают на палубу. Борт здесь отвесный, у носа он нависает и не пускает.
            if (ship.z > -14f && ship.z < -3f && ship.x > 6f && ship.x < 15f) return Big.Point(new Vector3(7.8f, 0f, ship.z)).y - 2.7f - 0.4f * own;

            float bank = Bank(x, z);
            if (bank > 0f) return 3.1f * Mathf.Min(Mathf.Floor(bank / 6.5f) + 1f, 5f) - 0.45f * own;
            foreach (Vector4 stack in Stacks)
            {
                float far = Vector2.Distance(new Vector2(x, z), new Vector2(stack.x, stack.y)) + 3f * (Noise(x / 5f, z / 5f, 77) - 0.5f);
                if (far < stack.z) return stack.w * (1f - 0.6f * far / stack.z) * (0.72f + 0.5f * own);
            }
            // Гряды: низкие рёбра камня поперёк песка, через них перепрыгивают на бегу.
            float ridge = Mathf.Abs(Noise(x / 34f, z / 34f, 81) - 0.5f), thick = 0.115f * Between(Noise(x / 19f, z / 19f, 84), 0.42f, 0.8f);
            bool open = ToPort(x, z) > 32f && Vector2.Distance(new Vector2(x, z), Start) > 20f && !(Mathf.Abs(ship.x) < 19f && ship.z > -58f);
            if (open && ridge < thick * (0.75f + 0.5f * own)) return 0.7f + 2f * own * Between(ridge, thick, 0f);
            if (Wet(x, z, 2.3f) > 0f) return -0.42f;
            if (Sand(x, z) > 0f) return -0.06f;
            // Кромка дна: битые столбы торчат вразнобой.
            return Noise(x / 9f, z / 9f, 74) > 0.58f && ToPort(x, z) > 25f && Mathf.Abs(ship.x) > 16f ? 0.7f + 2f * own : Rough(x, z);
        }

        /// <summary>Вдали от выходов из дна вырваны куски побольше: сверху оно не должно читаться квадратом.</summary>
        protected override bool Torn(float x, float z)
        {
            if (base.Torn(x, z)) return true;
            Vector2 half = Half;
            for (int side = 0; side < 4; side++)
            {
                bool wide = (side & 1) == 0;
                float inside = wide ? half.x - (side == 0 ? x : -x) : half.y - (side == 1 ? z : -z), along = wide ? z : x;
                ShorePort port = Ports[side];
                float room = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 58f, Mathf.Abs(along - (wide ? port.At.y : port.At.x))));
                if (inside < 34f * room * Mathf.Pow(Noise(along / 30f + side * 13f, 0.5f, 82), 1.4f) + 5f * room * Noise(x / 6f, z / 6f, 83)) return true;
            }
            return false;
        }

        /// <summary>Уступы на северо-востоке, метров вглубь. Меньше нуля — ещё дно.</summary>
        private float Bank(float x, float z) => (x - 46f) * 0.8f + (z - 26f) * 0.55f + 16f * (Noise(x / 26f, z / 26f, 71) - 0.5f) - 46f * (1f - Between(ToPort(x, z), 20f, 46f));

        /// <summary>Песок там, где больше нуля. К краям и к уступам он сходит на камень.</summary>
        private float Sand(float x, float z)
        {
            float edge = Mathf.Min(Half.x - Mathf.Abs(x), Half.y - Mathf.Abs(z)), corner = Half.x - Mathf.Abs(x) + (Half.y - Mathf.Abs(z)) - 40f;
            return Mathf.Min(Mathf.Min(edge - 17f, corner) / 6f, (-3f - Bank(x, z)) / 5f) + 2.4f * (Noise(x / 13f, z / 13f, 72) - 0.5f);
        }

        /// <summary>Русло и лужи: 0 — сухо, 1 — самая глубина.</summary>
        /// <param name="wider">На сколько метров шире считать берега.</param>
        private float Wet(float x, float z, float wider)
        {
            float deep = 0f, turn = z / 27f;
            if (z > -84f && z < 70f)
            {
                float off = Mathf.Abs(x - 36f - 20f * Mathf.Sin(turn)) / Mathf.Sqrt(1f + 0.55f * Mathf.Cos(turn) * Mathf.Cos(turn));
                float wide = (3.6f + 3f * Noise(z / 15f, 0.5f, 73)) * Between(z, -84f, -66f) * Between(z, 70f, 46f) + wider;
                deep = Mathf.Clamp01((wide - off) / 2.6f);
            }
            foreach (Vector3 pool in Pools)
                deep = Mathf.Max(deep, Mathf.Clamp01((pool.z * (0.75f + 0.5f * Noise(x / 7f, z / 7f, 78)) + wider - Vector2.Distance(new Vector2(x, z), new Vector2(pool.x, pool.y))) / 2.6f));
            return deep;
        }

        public override void Dress(ShoreKit kit)
        {
            Shore(kit);
            ShoreTrawler.Build(kit, Big, 1f, kit.Hull);
            ShoreTrawler.Build(kit, Small, SmallScale, kit.Yellow);

            // Аппарель упала кормой на песок: по ней наверх идёт и толпа.
            Vector3 lip = Big.Point(new Vector3(0f, -0.12f, 0.6f - ShoreTrawler.Length * 0.5f)), back = Big.Turn * Vector3.back;
            back = new Vector3(back.x, 0f, back.z).normalized;
            Vector3 low = lip + back * 10.5f;
            low.y = -0.2f;
            kit.Plank("Аппарель", lip, low, 7.4f, 0.3f, kit.Metal, Big.Turn * Vector3.up);

            // Якорные цепи висят в пустоту.
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 from = Big.Point(new Vector3(side * 2.5f, -1.7f, 28.6f));
                float drop = side > 0 ? 17f : 11f;
                kit.Beam("Цепь", from, from + Vector3.down * drop, 0.34f, kit.Dark);
                kit.Box("Якорь", from + Vector3.down * drop, new Vector3(0.5f, 3f, 0.5f), 0f, kit.Dark, false);
                kit.Box("Якорь", from + Vector3.down * (drop + 1.3f), new Vector3(2.6f, 0.6f, 0.6f), 20f, kit.Dark, false);
            }

            // Улов остался в ящиках.
            for (int i = 0; i < 7; i++)
            {
                var at = new Vector3(-6f + i % 4 * 1.9f, 0.5f + i / 4 * 0.9f, 15f + 1.3f * ShoreNoise.Hash(i, 79, Seed));
                kit.Box("Ящик", at, new Vector3(1.6f, 0.9f, 1.1f), 40f * (ShoreNoise.Hash(i, 80, Seed) - 0.5f), i % 3 == 0 ? kit.Yellow : i % 3 == 1 ? kit.Metal : kit.Paint);
            }
            foreach (Vector3 buoy in new[] { new Vector3(-4.5f, 0.6f, 11f), new Vector3(-9f, 0.6f, 19f), new Vector3(24f, 0.5f, -14f), new Vector3(46f, 0.6f, -58f), new Vector3(-40f, 0.6f, -20f), new Vector3(66f, 0.6f, -44f) })
                kit.Ball("Буй", buoy, 0.75f, kit.Orange);
        }

        /// <summary>Песок и вода. Песок твёрдый: по нему бегут, поэтому у русла берег пологий, а не ступеньками столбов.</summary>
        private void Shore(ShoreKit kit)
        {
            const float step = 1.5f;
            int wide = Columns.x * 2, deep = Columns.y * 2;
            var firm = new bool[Columns.x * Columns.y];
            for (int i = 0; i < firm.Length; i++)
            {
                float x = (i % Columns.x + 0.5f - Columns.x * 0.5f) * ShoreSlab.Pitch, z = (i / Columns.x + 0.5f - Columns.y * 0.5f) * ShoreSlab.Pitch;
                firm[i] = !Torn(x, z) && !float.IsNaN(Ground(x, z));
            }
            // Песок держится, только если камень есть и под ним, и на столб вокруг: иначе он повис бы над пропастью.
            bool Held(int ix, int iz)
            {
                for (int cz = (iz - 3) / 2; cz <= (iz + 2) / 2; cz++)
                    for (int cx = (ix - 3) / 2; cx <= (ix + 2) / 2; cx++)
                        if (cx < 0 || cz < 0 || cx >= Columns.x || cz >= Columns.y || !firm[cz * Columns.x + cx]) return false;
                return true;
            }

            var level = new float[(wide + 1) * (deep + 1)];
            var wet = new bool[level.Length];
            for (int iz = 0; iz <= deep; iz++)
                for (int ix = 0; ix <= wide; ix++)
                {
                    float x = (ix - wide * 0.5f) * step, z = (iz - deep * 0.5f) * step, water = Wet(x, z, 0f);
                    int i = iz * (wide + 1) + ix;
                    wet[i] = water > 0f;
                    level[i] = Sand(x, z) <= 0f || !Held(ix, iz) ? float.NaN : 0.03f - 0.4f * water * water * (3f - 2f * water);
                }
            var sand = new ShoreMesh();
            var sea = new ShoreMesh();
            for (int iz = 0; iz < deep; iz++)
                for (int ix = 0; ix < wide; ix++)
                {
                    int i = iz * (wide + 1) + ix, up = i + wide + 1;
                    float a = level[i], b = level[up], c = level[up + 1], d = level[i + 1], x = (ix - wide * 0.5f) * step, z = (iz - deep * 0.5f) * step;
                    if (float.IsNaN(a) && float.IsNaN(b) && float.IsNaN(c) && float.IsNaN(d)) continue;
                    // Где песок кончается, он уходит под камень.
                    float Y(float y) => float.IsNaN(y) ? -0.5f : y;
                    sand.Quad(new Vector3(x, Y(a), z), new Vector3(x, Y(b), z + step), new Vector3(x + step, Y(c), z + step), new Vector3(x + step, Y(d), z), 0.5f, 0.5f, 0.5f);
                    if (!wet[i] && !wet[up] && !wet[up + 1] && !wet[i + 1]) continue;
                    const float shallow = -0.11f;
                    sea.Quad(new Vector3(x, shallow, z), new Vector3(x, shallow, z + step), new Vector3(x + step, shallow, z + step), new Vector3(x + step, shallow, z), 0.5f, 0.5f, 0.5f);
                }
            kit.Solid(kit.Shape("Песок", sand, kit.Sand, false));
            kit.Shape("Вода", sea, kit.Water, false);
        }
    }

    /// <summary>
    /// Траулер для блокаута. Свои координаты: начало посреди палубы, палуба на нуле, нос вперёд.
    /// Вдоль левого борта от кормы до носа пусто: это дорожка под разгон. Надстройка у правого, на неё запрыгивают в два приёма.
    /// </summary>
    public static class ShoreTrawler
    {
        public const float Length = 68f;
        private const float Beam = 7.8f, Depth = 7.6f, WaterLine = 0.4f;

        private static readonly float[] Stations = { -34f, -31f, -28f, -22f, -14f, -6f, 2f, 9f, 13f, 17f, 20.5f, 23.5f, 26f, 28.5f, 30.5f, 32.5f, 34f };
        private static readonly float[] Rows = { 0f, 0.1f, 0.26f, WaterLine, 0.6f, 0.8f, 1f };

        public static void Build(ShoreKit kit, ShorePose place, float scale, Material paint)
        {
            Transform home = kit.Parent, ship = new GameObject("Траулер").transform;
            ship.SetParent(home, false);
            ship.localPosition = place.At;
            ship.localRotation = place.Turn;
            ship.localScale = Vector3.one * scale;
            kit.Parent = ship;
            Hull(kit, paint);
            Bow(kit);
            Rails(kit);
            House(kit);
            Gear(kit);
            kit.Parent = home;
        }

        /// <summary>Половина ширины палубы.</summary>
        private static float Wide(float z)
        {
            float bow = Mathf.InverseLerp(10f, 34f, z);
            return Beam * (1f - Mathf.Pow(bow, 2.4f)) * (1f - 0.1f * Mathf.InverseLerp(-26f, -34f, z));
        }

        /// <summary>Точка на борту. h: 0 — киль, 1 — палуба.</summary>
        private static Vector3 Side(float z, float h, float side)
        {
            float bow = Mathf.InverseLerp(10f, 34f, z), stern = Mathf.InverseLerp(-20f, -34f, z);
            float full = h < 0.1f ? Mathf.Lerp(0.06f, 0.6f, h / 0.1f) : h < 0.26f ? Mathf.Lerp(0.6f, 0.88f, (h - 0.1f) / 0.16f) : Mathf.Lerp(0.88f, 1f, Mathf.Pow((h - 0.26f) / 0.74f, 0.6f));
            full *= 1f - 0.78f * Mathf.Pow(bow, 1.4f) * (1f - h);
            float keel = -Depth + 3.4f * stern * stern + 1.3f * bow * bow * bow;
            return new Vector3(side * Wide(z) * full, Mathf.Lerp(keel, 0f, h), z - 9f * bow * bow * Mathf.Pow(1f - h, 1.3f));
        }

        /// <summary>
        /// Борт на ощупь. Настоящий чуть нависает, и героиня, прыгая к нему вплотную, билась об него головой.
        /// Поэтому твёрдый верх борта идёт с лёгким наклоном внутрь: по нему она скользит вверх, на палубу.
        /// </summary>
        private static Vector3 Felt(float z, float h, float side)
        {
            Vector3 at = Side(z, h, side);
            if (h >= 0.6f && z < 10f) at.x = side * (Wide(z) + (1f - h) * Depth * 0.09f);
            return at;
        }

        /// <summary>Четырёхугольник, повёрнутый лицом в сторону face.</summary>
        private static void Plate(ShoreMesh mesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 face)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a);
            if (normal.sqrMagnitude < 0.0001f) return;
            if (Vector3.Dot(normal, face) >= 0f) mesh.Quad(a, b, c, d, 0.5f, 0.5f, 0.5f);
            else mesh.Quad(d, c, b, a, 0.5f, 0.5f, 0.5f);
        }

        private static void Hull(ShoreKit kit, Material paint)
        {
            ShoreMesh low = new ShoreMesh(), high = new ShoreMesh(), deck = new ShoreMesh(), body = new ShoreMesh();
            void Add(ShoreMesh look, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 face)
            {
                Plate(look, a, b, c, d, face);
                Plate(body, a, b, c, d, face);
            }
            for (int i = 0; i + 1 < Stations.Length; i++)
            {
                float z = Stations[i], next = Stations[i + 1];
                for (int side = -1; side <= 1; side += 2)
                    for (int row = 0; row + 1 < Rows.Length; row++)
                    {
                        float h = Rows[row], over = Rows[row + 1];
                        var face = new Vector3(side, h < 0.2f ? -1f : 0f, 0f);
                        Plate(h < WaterLine ? low : high, Side(z, h, side), Side(z, over, side), Side(next, over, side), Side(next, h, side), face);
                        Plate(body, Felt(z, h, side), Felt(z, over, side), Felt(next, over, side), Felt(next, h, side), face);
                    }
                Add(low, Side(z, 0f, -1f), Side(next, 0f, -1f), Side(next, 0f, 1f), Side(z, 0f, 1f), Vector3.down);
                Add(deck, Side(z, 1f, -1f), Side(next, 1f, -1f), Side(next, 1f, 1f), Side(z, 1f, 1f), Vector3.up);
            }
            float stern = Stations[0];
            for (int row = 0; row + 1 < Rows.Length; row++)
                Add(Rows[row] < WaterLine ? low : high, Side(stern, Rows[row], -1f), Side(stern, Rows[row + 1], -1f), Side(stern, Rows[row + 1], 1f), Side(stern, Rows[row], 1f), Vector3.back);
            kit.Shape("Корпус, низ", low, kit.Keel);
            kit.Shape("Корпус, борт", high, paint);
            GameObject floor = kit.Shape("Палуба", deck, kit.Deck);
            kit.Solid(floor, body);
        }

        /// <summary>Полосы на скулах и фальшборт у носа. Самый кончик открыт: с него прыгают.</summary>
        private static void Bow(ShoreKit kit)
        {
            ShoreMesh stripe = new ShoreMesh(), wall = new ShoreMesh();
            for (int side = -1; side <= 1; side += 2)
            {
                var face = new Vector3(side, 0f, 0f);
                foreach (Vector2 band in new[] { new Vector2(11f, 4.6f), new Vector2(18.4f, 1.5f) })
                    for (int i = 0; i < 8; i++)
                        for (int k = 0; k < 5; k++) // мелко, иначе полоса срезает изгиб борта и ныряет под него
                        {
                            float a = i / 8f, b = (i + 1) / 8f, from = band.y * k / 5f, to = band.y * (k + 1) / 5f;
                            Vector3 At(float t, float shift) => Side(band.x + 6.5f * t + shift, Mathf.Lerp(0.42f, 0.985f, t), side) + face * 0.09f;
                            Plate(stripe, At(a, from), At(b, from), At(b, to), At(a, to), face);
                        }
                for (float z = 21f; z < 31f; z += 2.4f)
                {
                    float next = Mathf.Min(z + 2.4f, 31.4f);
                    Vector3 a = Side(z, 1f, side), b = Side(next, 1f, side), up = Vector3.up * Mathf.Lerp(0.2f, 1.3f, Mathf.InverseLerp(21f, 26f, z)), top = Vector3.up * Mathf.Lerp(0.2f, 1.3f, Mathf.InverseLerp(21f, 26f, next));
                    Plate(wall, a, b, b + top, a + up, face);
                    Plate(wall, a, b, b + top, a + up, -face);
                }
            }
            kit.Shape("Полосы", stripe, kit.Paint, false);
            kit.Shape("Фальшборт", wall, kit.Paint);
        }

        /// <summary>Леера. Не держат: через них прыгают и с них падают.</summary>
        private static void Rails(ShoreKit kit)
        {
            var mesh = new ShoreMesh();
            for (int side = -1; side <= 1; side += 2)
                for (float z = -31f; z < 20f; z += 3.5f)
                {
                    Vector3 In(float at) => new Vector3(side * (Wide(at) - 0.2f), 0f, at);
                    Vector3 a = In(z), b = In(z + 3.5f);
                    Bar(mesh, a, a + Vector3.up * 1.05f, 0.09f);
                    Bar(mesh, a + Vector3.up * 1.05f, b + Vector3.up * 1.05f, 0.08f);
                    Bar(mesh, a + Vector3.up * 0.55f, b + Vector3.up * 0.55f, 0.05f);
                }
            kit.Shape("Леера", mesh, kit.Paint);
        }

        private static void Bar(ShoreMesh mesh, Vector3 from, Vector3 to, float thick)
        {
            Vector3 way = (to - from).normalized, x = Vector3.Cross(Mathf.Abs(way.y) > 0.9f ? Vector3.forward : Vector3.up, way).normalized * (thick * 0.5f), y = Vector3.Cross(way, x.normalized) * (thick * 0.5f);
            Plate(mesh, from + x - y, to + x - y, to + x + y, from + x + y, x);
            Plate(mesh, from - x - y, to - x - y, to - x + y, from - x + y, -x);
            Plate(mesh, from + y - x, to + y - x, to + y + x, from + y + x, y);
            Plate(mesh, from - y - x, to - y - x, to - y + x, from - y + x, -y);
        }

        /// <summary>Надстройка: 3,2 и 6,5 м, каждая берётся прыжком. В рубке горит свет.</summary>
        private static void House(ShoreKit kit)
        {
            kit.Box("Надстройка", new Vector3(3.3f, 1.6f, 6.5f), new Vector3(7.4f, 3.2f, 17f), 0f, kit.Cabin);
            for (int i = 0; i < 5; i++) kit.Box("Иллюминатор", new Vector3(-0.42f, 1.9f, 0.5f + i * 3f), new Vector3(0.1f, 0.8f, 0.8f), 0f, kit.Dark, false);
            kit.Box("Рубка", new Vector3(3.5f, 4.7f, 8.5f), new Vector3(6.2f, 3f, 9.5f), 0f, kit.Cabin);
            kit.Box("Окна", new Vector3(3.5f, 5.15f, 8.5f), new Vector3(6.34f, 1.1f, 9.64f), 0f, kit.Dark, false);
            for (int i = 0; i < 2; i++) kit.Box("Свет в рубке", new Vector3(2.3f + i * 2.4f, 5.15f, 13.35f), new Vector3(1.9f, 0.8f, 0.08f), 0f, kit.Warm, false);
            kit.Box("Свет в рубке", new Vector3(0.31f, 5.15f, 10.6f), new Vector3(0.08f, 0.8f, 2.2f), 0f, kit.Warm, false);
            kit.Box("Крыша", new Vector3(3.5f, 6.35f, 8.5f), new Vector3(7f, 0.3f, 10.6f), 0f, kit.Paint);
            kit.Tube("Труба", new Vector3(5f, 3.2f, 0.4f), 1.1f, 3.4f, kit.Keel);
            kit.Tube("Труба, верх", new Vector3(5f, 6.6f, 0.4f), 1.15f, 0.5f, kit.Dark, false);
            var foot = new Vector3(3.5f, 6.5f, 6f);
            kit.Beam("Мачта", foot, foot + Vector3.up * 8f, 0.42f, kit.Paint);
            kit.Beam("Мачта", foot + new Vector3(-2.4f, 4.4f, 0f), foot + new Vector3(2.4f, 4.4f, 0f), 0.24f, kit.Paint);
            kit.Beam("Мачта", foot + new Vector3(-1.4f, 6.4f, 0f), foot + new Vector3(1.4f, 6.4f, 0f), 0.2f, kit.Paint);
            kit.Beam("Растяжка", foot + Vector3.up * 7.6f, new Vector3(0.2f, 0.2f, 27f), 0.07f, kit.Dark);
            kit.Beam("Растяжка", foot + Vector3.up * 7.6f, new Vector3(5.8f, 7.4f, -26f), 0.07f, kit.Dark);
            kit.Ball("Локатор", new Vector3(3.5f, 7.6f, 10f), 1.1f, kit.Paint);
        }

        /// <summary>Корма: портал, лебёдка с сетью, кран. Всё справа, слева и посередине место для драки.</summary>
        private static void Gear(ShoreKit kit)
        {
            for (int side = -1; side <= 1; side += 2) kit.Box("Портал", new Vector3(side * 6.7f, 4f, -26f), new Vector3(0.8f, 8f, 1f), 0f, kit.Yellow);
            kit.Box("Портал", new Vector3(0f, 8.3f, -26f), new Vector3(14.4f, 0.9f, 1.2f), 0f, kit.Yellow);
            kit.Prism("Лебёдка с сетью", new Vector3(1.4f, 1.55f, -16f), new Vector3(6.6f, 1.55f, -16f), 1.45f, kit.Net, true);
            for (int side = 0; side < 2; side++) kit.Box("Щека лебёдки", new Vector3(1.2f + side * 5.6f, 1.7f, -16f), new Vector3(0.3f, 3.4f, 3.4f), 0f, kit.Yellow);
            kit.Beam("Кран", new Vector3(5.6f, 0f, -7f), new Vector3(5.6f, 5.6f, -7.6f), 0.9f, kit.Yellow);
            kit.Beam("Кран", new Vector3(5.6f, 5.6f, -7.6f), new Vector3(0.4f, 9.6f, -17f), 0.65f, kit.Yellow);
            kit.Beam("Трос", new Vector3(0.4f, 9.6f, -17f), new Vector3(0.4f, 5.2f, -17f), 0.1f, kit.Dark);
            kit.Box("Люк", new Vector3(3.6f, 0.25f, -10.6f), new Vector3(4.6f, 0.5f, 3.6f), 0f, kit.Metal);
            kit.Box("Сеть за бортом", new Vector3(7.75f, -1.3f, -19f), new Vector3(0.25f, 3.6f, 7f), 0f, kit.Net, false);
            for (int i = 0; i < 3; i++) kit.Ball("Буй", new Vector3(8.1f, -2.6f - 0.4f * i, -21f + i * 2.1f), 0.6f, kit.Orange);
        }
    }
}
