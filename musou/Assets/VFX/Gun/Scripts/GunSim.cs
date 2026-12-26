using Unity.Mathematics;

namespace Musou
{
    /// <summary>Мазок огня, как его видит шейдер. Порядок полей тот же в Gun.shader.</summary>
    public struct GunBitData
    {
        public float4 place; // xyz середина, w половина ширины
        public float4 look;  // x возраст 0…1, y зерно, z вид (см. GunSim.Kind), w освещённость солнцем
        public float4 way;   // xyz куда вытянут, w половина длины
        public float4 heat;  // x жар: от 1 фигура белая, меньше огненная; у клуба сколько его ещё горит, ниже нуля одна пыль; y картинка по счёту; zw у блика длина лучей вверх и толщина, у остальных z насколько ближе к камере, w цвет, см. Tone (у разряда толщина)
    }

    /// <summary>Каким выглядит один выстрел. Таблица лежит в Resources/Gun.</summary>
    [System.Serializable]
    public struct GunShotLook
    {
        [UnityEngine.Tooltip("Имя удара в аниматоре. Пустое — для всех, кого в таблице нет")] public string strike;
        [UnityEngine.Tooltip("Размер вспышки, м")] public float size;
        [UnityEngine.Tooltip("Во сколько раз язык вперёд длиннее")] public float reach;
        [UnityEngine.Tooltip("Боковые лепестки")] public int petals;
        [UnityEngine.Tooltip("Насколько лепестки отогнуты от ствола, градусы")] public float spread;
        public int sparks;
        [UnityEngine.Tooltip("Толщина следа пули, м")] public float trace;
        [UnityEngine.Tooltip("Выстрел навылет: огонь бьёт из спины врага, м. 0 — нет")] public float exit;
        [UnityEngine.Tooltip("Яркость света на сцене")] public float light;
    }

    /// <summary>
    /// Рождение и полёт огня. Чистая математика: о сцене, свете и героине ничего не знает, их даёт GunSystem.
    /// Рисованный темп: первый кадр сразу во всю силу, дальше фигура рвётся и выгорает.
    /// </summary>
    public sealed partial class GunSim
    {
        public enum Kind { Tongue, Star, Puff, Line, Flame, Glow, Glint, Bolt, Mote, Well, Funnel }

        /// <summary>Вспышка света, которую GunSystem показывает настоящим источником.</summary>
        public struct Flash
        {
            public float3 at;
            public float power, range, age, life;
            public bool shade; // сильная: пока горит, даёт тени
            public int tone;   // цвет: огонь, молния, воронка
        }

        private const float ShadeFrom = 4f; // взрыв, «В упор», «Занавес», прицельный выстрел

        private struct Bit
        {
            public float3 at, velocity, way;
            public float2 length, width;     // половины, в начале и в конце жизни
            public float2 heat;              // жар в начале и в конце
            public float extra, thin;        // у блика: длина лучей вверх (вбок в lit) и их толщина, доли половины
            public float age, life, seed, drag, fall, floor, lit, layer;
            public float3 heart, off;        // у пылинки: куда летит и откуда, считая от этой точки
            public float orbit;              // у пылинки: на сколько завернёт по дороге, радианы
            public float bias;               // на сколько метров ближе к камере рисуется: чужие тела перед ним его не закрывают
            public int tone;                 // цвет: огонь, молния, воронка
            public Kind kind;
            public bool world;               // живёт во времени мира: вязнет вместе с врагами
            public bool rides;               // вытянут туда, куда летит
        }

        private readonly Bit[] bits;
        private readonly float[] keys;
        private Random random;
        private float scrapeDebt, emberDebt, gatherDebt;

        public int Count { get; private set; }
        public readonly Flash[] Flashes = new Flash[8];
        /// <summary>Свет того, что горит прямо сейчас: ствол, враги. Собирается заново каждый кадр.</summary>
        public readonly Flash[] Held = new Flash[12];
        public int HeldCount { get; private set; }

        /// <summary>Общие множители из настроек.</summary>
        public float Size = 1f, Life = 1f, Sparks = 1f, Smoke = 1f;
        /// <summary>Сколько рисунков в секунду у огня и дыма. 0 — плавно.</summary>
        public float Drawn = 16f;
        public const int Volt = 1, Void = 2, Frost = 3, Riot = 4, Blood = 5, Steel = 6, Amber = 7; // 0 огонь; Amber это бомба и мины: янтарь, чтобы не путать с огнём
        /// <summary>Пока не ноль, всё новое рождается этого цвета: выстрел с молнией на ПКМ голубой целиком.</summary>
        public int Tone;

        public GunSim(int capacity, uint seed = 7)
        {
            bits = new Bit[math.clamp(capacity, 64, 4000)];
            keys = new float[bits.Length];
            random = new Random(math.max(seed, 1u));
        }

        public void Clear()
        {
            Count = 0;
            for (int i = 0; i < Flashes.Length; i++) Flashes[i] = default;
        }

        // ───────── Выстрел ─────────

        /// <summary>Вспышка у ствола: огненный язык вперёд, лепестки, белая звезда и искры. Без дыма: клубы только у взрыва.</summary>
        public void Muzzle(float3 at, float3 way, in GunShotLook shot)
        {
            float s = shot.size * Size;
            if (s <= 0f) return;
            Axes(way, out float3 right, out float3 up);

            float tongue = s * 0.62f * shot.reach;
            Add(new Bit { kind = Kind.Tongue, at = at + way * (tongue * 0.96f), way = way, length = new float2(tongue, tongue * 1.12f), width = new float2(s * 0.24f, s * 0.2f), heat = 0.6f, life = 0.085f, layer = 0.3f, velocity = way * (s * 2.5f) });
            float first = random.NextFloat(6.283f);
            for (int i = 0; i < shot.petals; i++)
            {
                float angle = first + (i + random.NextFloat(-0.2f, 0.2f)) / shot.petals * 6.283f, bend = math.radians(shot.spread * random.NextFloat(0.8f, 1.2f));
                float3 to = math.normalize(way * math.cos(bend) + (right * math.cos(angle) + up * math.sin(angle)) * math.sin(bend));
                float half = s * random.NextFloat(0.24f, 0.36f);
                Add(new Bit { kind = Kind.Tongue, at = at + to * (half * 0.95f), way = to, length = new float2(half, half * 1.15f), width = new float2(s * 0.12f, s * 0.09f), heat = new float2(0.9f, 0.4f), life = random.NextFloat(0.06f, 0.08f), layer = 0.2f, velocity = to * s });
            }
            Add(new Bit { kind = Kind.Star, at = at + way * (s * 0.08f), way = up, length = new float2(s * 0.34f, s * 0.08f), width = new float2(s * 0.34f, s * 0.08f), heat = 1f, life = 0.07f, layer = 0.4f });

            for (int i = Round(shot.sparks * Sparks); i > 0; i--)
                Spark(at + way * (s * 0.2f), math.normalize(way + random.NextFloat3Direction() * 0.45f), random.NextFloat(7f, 19f), random.NextFloat(0.1f, 0.26f), false);
            Halo(at + way * (s * 0.3f), s * 1.5f, 0.8f, 0.13f, false);
            Light(at + way * (s * 0.4f), shot.light * 2f, 10f, 0.15f);
        }

        /// <summary>След пули: раскалённая черта, которая догоняет сама себя.</summary>
        public void Trace(float3 from, float3 to, float thick)
        {
            float length = math.distance(from, to);
            if (length < 0.05f || thick <= 0f) return;
            float3 way = (to - from) / length;
            Add(new Bit { kind = Kind.Line, at = (from + to) * 0.5f, way = way, length = length * 0.5f, width = new float2(thick, thick * 0.35f) * 0.5f, heat = 0.6f, life = 0.09f, seed = 1f, layer = 0.1f });
        }

        /// <summary>Пуля нашла цель. По камню сыплет искрами, по телу только вспышка: остальное скажет кровь.</summary>
        public void Hit(float3 at, float3 normal, float size, bool stone)
        {
            float s = size * Size;
            Axes(normal, out _, out float3 up);
            Add(new Bit { kind = Kind.Star, at = at + normal * 0.05f, way = up, length = new float2(s * 0.28f, s * 0.05f), width = new float2(s * 0.28f, s * 0.05f), heat = 0.6f, life = 0.07f, layer = 0.35f });
            Halo(at + normal * 0.1f, s * 0.8f, 0.6f, 0.1f, true);
            Light(at + normal * 0.25f, 0.7f, 6f, 0.1f);
            for (int i = Round((stone ? 9f : 4f) * Sparks); i > 0; i--)
                Spark(at + normal * 0.05f, math.normalize(normal + random.NextFloat3Direction() * 0.8f), random.NextFloat(4f, 12f), random.NextFloat(0.12f, 0.32f), true);
        }

        /// <summary>Выстрел навылет: огонь бьёт дальше, из спины.</summary>
        public void Exit(float3 at, float3 way, float length)
        {
            float s = length * Size;
            Axes(way, out float3 right, out float3 up);
            for (int i = 0; i < 7; i++)
            {
                float angle = i * 2.4f + random.NextFloat(0.6f), bend = i == 0 ? 0f : random.NextFloat(0.15f, 0.5f);
                float3 to = math.normalize(way + (right * math.cos(angle) + up * math.sin(angle) * 0.7f) * bend);
                float half = s * (i == 0 ? 0.5f : random.NextFloat(0.22f, 0.42f));
                Add(new Bit { kind = Kind.Tongue, at = at + to * half, way = to, length = new float2(half * 0.85f, half * 1.1f), width = new float2(half * 0.34f, half * 0.24f), heat = 0.6f, life = random.NextFloat(0.1f, 0.17f), velocity = to * (s * 3f), drag = 9f, layer = 0.15f });
            }
            for (int i = Round(16f * Sparks); i > 0; i--) Spark(at, math.normalize(way + random.NextFloat3Direction() * 0.5f), random.NextFloat(8f, 20f), random.NextFloat(0.18f, 0.4f), true);
        }

        // ───────── Поджиг ─────────

        /// <summary>Ствол чиркает по клинку: сноп искр и дрожащая звезда в точке касания. Звать каждый кадр.</summary>
        public void Scrape(float3 at, float3 way, float dt)
        {
            scrapeDebt += 260f * Sparks * dt;
            for (; scrapeDebt >= 1f; scrapeDebt -= 1f)
                Spark(at, math.normalize(way + random.NextFloat3Direction() * 0.42f), random.NextFloat(4f, 13f), random.NextFloat(0.14f, 0.4f), false);
            float s = random.NextFloat(0.09f, 0.19f) * Size;
            Add(new Bit { kind = Kind.Star, at = at, way = new float3(0f, 1f, 0f), length = s, width = s, heat = 1f, life = 0.03f, layer = 0.4f });
            Halo(at, 0.5f * Size, 0.5f, 0.04f, false);
            Light(at, 0.5f, 5f, 0.06f);
        }

        /// <summary>Занялось: короткий хлопок, из которого вырастает пламя.</summary>
        public void Catch(float3 at)
        {
            float s = 0.42f * Size;
            Add(new Bit { kind = Kind.Star, at = at, way = new float3(0f, 1f, 0f), length = new float2(s, s * 0.2f), width = new float2(s, s * 0.2f), heat = 0.6f, life = 0.1f, layer = 0.35f });
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 1.257f + random.NextFloat(0.5f);
                float3 to = math.normalize(new float3(math.cos(angle), random.NextFloat(0.5f, 1.3f), math.sin(angle)));
                Add(new Bit { kind = Kind.Tongue, at = at + to * (s * 0.5f), way = to, length = new float2(s * 0.4f, s * 0.6f), width = new float2(s * 0.2f, s * 0.12f), heat = new float2(0.95f, 0.2f), life = random.NextFloat(0.1f, 0.16f), velocity = to * 2f, layer = 0.2f });
            }
            for (int i = Round(14f * Sparks); i > 0; i--) Spark(at, math.normalize(random.NextFloat3Direction() + new float3(0f, 0.7f, 0f)), random.NextFloat(2f, 7f), random.NextFloat(0.2f, 0.45f), false);
            Halo(at, 1.3f * Size, 0.9f, 0.22f, false);
            Light(at, 1.4f, 8f, 0.22f);
        }

        /// <summary>
        /// Пламя, которое держится на месте или едет за предметом: рисуется заново каждый кадр.
        /// grow 0…1 — насколько разгорелось, move — скорость предмета: огонь сносит назад.
        /// </summary>
        public void Burn(float3 at, float3 move, float height, float grow, float clock, float seed, bool embers, float dt)
        {
            float h = height * Size * grow;
            if (h <= 0.01f) return;
            float3 up = math.normalize(new float3(0f, 1f, 0f) - math.clamp(move * 0.11f, -1.6f, 1.6f));
            for (int i = 0; i < 2; i++)
            {
                float half = h * (i == 0 ? 0.5f : 0.33f), sway = math.sin(clock * 11f + seed * 17f + i * 2.6f) * 0.16f;
                float3 way = math.normalize(up + new float3(sway, 0f, math.cos(clock * 9f + seed * 9f + i) * 0.16f));
                Add(new Bit { kind = Kind.Flame, at = at + way * (half * 0.86f) + new float3(i == 0 ? 0f : sway, 0f, 0f) * h, way = way, length = half, width = half * 0.62f, heat = i == 0 ? 0.9f : 0.75f, life = 0f, seed = math.frac(seed + i * 0.37f), layer = 0.1f * i, age = clock });
            }
            Add(new Bit { kind = Kind.Glow, at = at + up * (h * 0.4f), way = up, length = h * 1.5f, width = h * 1.5f, heat = 0.5f + 0.12f * math.sin(clock * 31f + seed * 20f), life = 0f, layer = -0.4f });
            if (!embers) return;
            if (HeldCount < Held.Length) Held[HeldCount++] = new Flash { at = at + up * (h * 0.6f), power = 0.55f * grow * (0.8f + 0.2f * math.sin(clock * 37f + seed * 11f) * math.sin(clock * 23f)), range = 7f };
            emberDebt += 26f * Sparks * grow * dt;
            for (; emberDebt >= 1f; emberDebt -= 1f)
                Ember(at + up * (h * random.NextFloat(0.3f, 0.9f)), up * random.NextFloat(0.8f, 2.2f) + random.NextFloat3Direction() * 0.6f, random.NextFloat(0.25f, 0.55f));
        }

        // ───────── Предвестник удара врага ─────────

        /// <summary>Крошечная быстрая искра, с которой блик рождается. size — размах готовой звезды, м.</summary>
        public void OmenBorn(float3 at, float size, float seed)
        {
            AddGlint(at, size * 0.5f, 0.45f, 0.35f, 0.08f, seed, 0f, 0.5f);
        }

        /// <summary>
        /// Искра разгорается в тонкую звезду и стягивает к себе черты из воздуха. Рисуется заново каждый кадр.
        /// left — сколько секунд до удара, whole — за сколько родилась, window — с какой секунды можно уклониться.
        /// lands — удар придётся по героине: тогда к его приходу звезды уже нет, и это значит «поздно». Иначе она горит до конца.
        /// </summary>
        public void Omen(float3 at, float size, float left, float whole, float window, bool lands, float seed, float dt)
        {
            // Сперва точка быстро вытягивается в лучи, потом они выстреливают во всю длину: пора уходить.
            float grown = math.saturate((whole - left) / math.max(whole - window, 0.05f)), open = math.saturate((window - left) / 0.08f);
            float jump = open * (1f + 0.3f * math.sin(open * math.PI)), gone = lands ? math.smoothstep(0f, 0.1f, left) : 1f;
            float half = size * 0.5f, tall = 0.16f + 0.4f * grown + 0.42f * jump, side = 0.14f + 0.26f * grown + 0.42f * jump;
            if (gone > 0.02f) AddGlint(at, half, math.min(tall, 1f) * gone, side * gone, 0f, seed, whole - left, math.lerp(0.5f, 1f, open) * math.lerp(0.3f, 1f, gone));

            gatherDebt += dt * (6f + 12f * grown) * Sparks;
            for (; gatherDebt >= 1f && left > 0.15f; gatherDebt -= 1f)
            {
                float3 from = random.NextFloat3Direction();
                float far = half * random.NextFloat(1.1f, 1.7f), life = random.NextFloat(0.08f, 0.13f);
                Add(new Bit { kind = Kind.Line, at = at + from * far, way = -from, velocity = from * (-far * 0.85f / life), length = new float2(0.03f, 0.1f) * math.sqrt(size), width = new float2(0.002f, 0.006f), heat = new float2(0.5f, 1f), life = life, floor = float.NegativeInfinity, layer = 0.3f, world = true });
            }
            gatherDebt = math.min(gatherDebt, 1f);
            if (HeldCount < Held.Length) Held[HeldCount++] = new Flash { at = at, power = (0.03f + 0.05f * grown + 0.12f * open) * gone, range = 2.5f };
        }

        /// <summary>Удар пришёлся мимо: лучи хлещут во всю длину и истончаются до волоска. way — куда бил.</summary>
        public void OmenStrike(float3 at, float size, float3 way, float seed)
        {
            AddGlint(at, size, 1f, 0.75f, 0.22f, seed, 0f);
            for (int i = Round(7f * Sparks); i > 0; i--) Spark(at, math.normalize(way * 0.6f + random.NextFloat3Direction()), random.NextFloat(3f, 7f), random.NextFloat(0.08f, 0.18f), true);
            Light(at, 0.5f, 3f, 0.14f);
        }

        /// <summary>Замах сбили: искра гаснет, не раскрывшись. grown 0…1 — насколько успела вырасти.</summary>
        public void OmenFade(float3 at, float size, float grown, float seed)
        {
            AddGlint(at, size * 0.5f, 0.16f + 0.8f * grown, 0.14f + 0.6f * grown, 0.1f, seed, 0f);
        }

        private void AddGlint(float3 at, float half, float tall, float side, float life, float seed, float age, float thick = 1f) =>
            Add(new Bit { kind = Kind.Glint, at = at, way = new float3(0f, 1f, 0f), length = half, width = half, heat = 1f, extra = tall, lit = side, thin = 0.0135f * thick * math.sqrt(half / 0.25f) / half, life = life, seed = seed, age = age, layer = 4f, world = true });

        // ───────── Взрыв ─────────

        /// <summary>Взрыв на земле. push — куда его несёт: пуля пришла оттуда.</summary>
        public void Blast(float3 floor, float radius, float3 push, float lit)
        {
            float r = radius * Size;
            float3 up = new float3(0f, 1f, 0f), at = floor + up * (r * 0.3f);

            // Первый рисунок: белая рваная звезда во весь размер. На хитстопе держится именно он.
            Add(new Bit { kind = Kind.Star, at = at, way = up, length = new float2(r * 1.05f, r * 0.3f), width = new float2(r * 1.05f, r * 0.3f), heat = 0.6f, life = 0.17f, layer = 0.8f, world = true });
            Add(new Bit { kind = Kind.Star, at = at, way = up, length = new float2(r * 0.7f, r * 0.05f), width = new float2(r * 0.7f, r * 0.05f), heat = 1f, life = 0.12f, layer = 1.2f, world = true });

            // Шипы веером по полусфере.
            const int Spikes = 17;
            float first = random.NextFloat(6.283f);
            for (int i = 0; i < Spikes; i++)
            {
                float angle = first + i * 2.399963f, lift = math.lerp(0.04f, 0.98f, (i + 0.5f) / Spikes);
                float flat = math.sqrt(1f - lift * lift);
                float3 way = math.normalize(new float3(math.cos(angle) * flat, lift, math.sin(angle) * flat) + push * 0.25f);
                float half = r * random.NextFloat(0.26f, 0.5f);
                Add(new Bit { kind = Kind.Tongue, at = at + way * (r * 0.2f + half), way = way, length = new float2(half * 0.8f, half * 1.25f), width = new float2(half * 0.3f, half * 0.16f), heat = 0.6f, life = random.NextFloat(0.16f, 0.3f), velocity = way * (r * 4.2f), drag = 9f, layer = 0.5f, world = true });
            }

            // Клубы: из белого в оранжевый, алый и дым.
            int puffs = Round(24f * math.lerp(0.5f, 1f, math.saturate(Smoke)));
            for (int i = 0; i < puffs; i++)
            {
                float angle = first + i * 2.399963f, lift = random.NextFloat(0f, 1f), out_ = random.NextFloat(0.5f, 1f);
                float3 way = new float3(math.cos(angle) * out_, lift * 0.85f, math.sin(angle) * out_);
                bool top = i % 4 == 0;
                if (top) way = new float3(way.x * 0.35f, 1.1f, way.z * 0.35f);
                else if (i % 3 == 0) way = new float3(way.x * 1.15f, 0.02f, way.z * 1.15f); // стелется по земле
                Puff(floor + up * (r * 0.13f) + way * (r * 0.16f), (way + push * 0.2f) * (r * random.NextFloat(2.5f, 4.1f)) + up * 0.4f, new float2(0.13f, random.NextFloat(0.20f, 0.44f)) * r, random.NextFloat(0.75f, 1.2f) * (top ? 1.15f : 1f),
                    new float2(random.NextFloat(0.95f, 1.15f), -1f), random.NextFloat(0f, 0.05f), lit, true, 5.2f, floor.y);
            }

            for (int i = Round(46f * Sparks); i > 0; i--)
            {
                float3 way = random.NextFloat3Direction();
                way.y = math.abs(way.y) + 0.25f;
                Spark(at, math.normalize(way), random.NextFloat(6f, 20f), random.NextFloat(0.3f, 0.8f), true);
            }

            // Земля догорает.
            for (int i = 0; i < 11; i++)
            {
                float angle = first + i * 2.399963f, off = r * 0.72f * math.sqrt((i + 0.5f) / 11f), half = random.NextFloat(0.16f, 0.36f) * Size;
                Add(new Bit { kind = Kind.Flame, at = floor + new float3(math.cos(angle) * off, half * 0.9f, math.sin(angle) * off), way = up, length = new float2(half, half * 0.55f), width = new float2(half * 0.62f, half * 0.3f), heat = new float2(0.95f, 0.45f), life = random.NextFloat(0.8f, 1.6f), age = -random.NextFloat(0.08f, 0.2f), seed = random.NextFloat(), layer = 0.05f, world = true });
            }
            Halo(at, r * 2.6f, 1.1f, 0.34f, true);
            Halo(floor + up * (r * 0.3f), r * 1.7f, 0.5f, 1.1f, true);
            Light(at + up * (r * 0.25f), 26f, r * 7f, 0.42f);
            Light(floor + up * (r * 0.35f), 5f, r * 5f, 1.3f);
        }

        // ───────── Кирпичики ─────────

        private void Spark(float3 at, float3 way, float speed, float life, bool world) =>
            Add(new Bit { kind = Kind.Line, at = at, way = way, velocity = way * speed, length = new float2(0.011f * speed + 0.03f, 0.02f) * Size, width = new float2(0.012f, 0.006f) * math.sqrt(Size), heat = 0.6f, life = life, drag = 3.5f, fall = 9f, rides = true, floor = float.NegativeInfinity, layer = 0.25f, world = world });

        private void Ember(float3 at, float3 velocity, float life) =>
            Add(new Bit { kind = Kind.Line, at = at, way = math.normalizesafe(velocity, new float3(0f, 1f, 0f)), velocity = velocity, length = new float2(0.03f, 0.012f), width = new float2(0.009f, 0.005f), heat = new float2(0.8f, 0.2f), life = life, fall = -1.5f, rides = true, floor = float.NegativeInfinity, layer = 0.2f });

        private void Puff(float3 at, float3 velocity, float2 radius, float life, float2 heat, float delay, float lit, bool world, float drag, float floor) =>
            Add(new Bit { kind = Kind.Puff, at = at, way = new float3(0f, 1f, 0f), velocity = velocity, length = radius, width = radius, heat = heat, life = life, age = -delay, drag = drag, fall = -0.5f, floor = floor, lit = lit, world = world });

        private void Halo(float3 at, float radius, float power, float life, bool world) =>
            Add(new Bit { kind = Kind.Glow, at = at, way = new float3(0f, 1f, 0f), length = new float2(radius * 0.85f, radius), width = new float2(radius * 0.85f, radius), heat = power, life = life, layer = -0.6f, world = world });

        private void Light(float3 at, float power, float range, float life) => Light(at, power, range, life, 0, power >= ShadeFrom);

        private void Light(float3 at, float power, float range, float life, int tone, bool shade)
        {
            if (power <= 0f) return;
            int slot = 0;
            for (int i = 0; i < Flashes.Length; i++)
            {
                if (Flashes[i].life <= 0f) { slot = i; break; }
                if (Flashes[i].power < Flashes[slot].power) slot = i;
            }
            Flashes[slot] = new Flash { at = at, power = power, range = range, life = life, shade = shade, tone = tone == 0 ? Tone : tone };
        }

        private void Add(Bit bit)
        {
            if (Count >= bits.Length) return;
            if (bit.tone == 0) bit.tone = Tone;
            if (bit.seed == 0f) bit.seed = random.NextFloat(0.001f, 1f);
            if (bit.life > 0f && bit.kind != Kind.Tongue && bit.kind != Kind.Star && bit.kind != Kind.Glint && bit.kind < Kind.Bolt) bit.life *= Life;
            bits[Count++] = bit;
        }

        private int Round(float many) => (int)math.floor(many + random.NextFloat());

        private static void Axes(float3 way, out float3 right, out float3 up)
        {
            right = math.normalizesafe(math.cross(new float3(0f, 1f, 0f), way), new float3(1f, 0f, 0f));
            up = math.cross(way, right);
        }

        // ───────── Время ─────────

        /// <summary>Убирает то, что рисуется заново каждый кадр. Звать в начале кадра, до Burn.</summary>
        public void Begin()
        {
            HeldCount = 0;
            for (int i = Count - 1; i >= 0; i--) if (bits[i].life <= 0f) bits[i] = bits[--Count];
        }

        /// <param name="dt">Время героини.</param>
        /// <param name="slow">Время мира: в нём живут взрыв, искры от попаданий и дым.</param>
        public void Tick(float dt, float slow)
        {
            for (int i = 0; i < Flashes.Length; i++)
            {
                if (Flashes[i].life <= 0f) continue;
                Flashes[i].age += Flashes[i].power > 3f ? slow : dt;
                if (Flashes[i].age >= Flashes[i].life) Flashes[i] = default;
            }
            for (int i = Count - 1; i >= 0; i--)
            {
                ref Bit b = ref bits[i];
                if (b.life <= 0f) continue; // пламя этого кадра
                float step = b.world ? slow : dt;
                b.age += step;
                if (b.age < 0f) continue;
                if (b.age >= b.life)
                {
                    bits[i] = bits[--Count];
                    continue;
                }
                if (b.kind == Kind.Mote)
                {
                    Fall(ref b, step);
                    continue;
                }
                b.velocity *= math.exp(-b.drag * step);
                b.velocity.y -= b.fall * step;
                b.at += b.velocity * step;
                // Клуб лежит на земле, а не тонет в ней: иначе пол срезал бы его по линейке.
                if (b.kind == Kind.Puff) b.at.y = math.max(b.at.y, b.floor + 0.68f * math.lerp(b.width.x, b.width.y, 1f - math.pow(1f - b.age / b.life, 3f)));
                if (b.kind == Kind.Line && b.fall > 0f && b.at.y < b.floor + 0.03f)
                {
                    b.at.y = b.floor + 0.03f;
                    b.velocity = new float3(b.velocity.x * 0.5f, math.abs(b.velocity.y) * 0.3f, b.velocity.z * 0.5f);
                }
                if (b.rides) b.way = math.normalizesafe(b.velocity, b.way);
            }
        }

        /// <summary>Складывает всё для шейдера: дальние раньше ближних, белое поверх красного.</summary>
        public int Pack(GunBitData[] into, float3 eye)
        {
            int shown = 0;
            for (int i = 0; i < Count; i++)
            {
                ref Bit b = ref bits[i];
                if (b.age < 0f && b.life > 0f) continue;
                bool held = b.life <= 0f;
                float age = held ? 0f : b.age, picture = held ? b.age * math.max(Drawn, 1f) : age * math.max(Drawn, 1f);
                // Рисованный огонь меняет фигуру не каждый кадр, а Drawn раз в секунду. Летит при этом плавно.
                if (!held && Drawn > 0f && (b.kind == Kind.Puff || b.kind == Kind.Flame)) age = math.floor(age * Drawn) / Drawn;
                float t = held ? b.kind == Kind.Bolt ? 0.25f : 0f : math.saturate(age / b.life), open = b.kind == Kind.Star || b.kind == Kind.Glint ? t * t : b.kind >= Kind.Mote ? 0f : 1f - (1f - t) * (1f - t) * (1f - t);
                keys[shown] = -(math.distance(b.at, eye) - b.layer);
                into[shown++] = new GunBitData
                {
                    place = new float4(b.at, math.lerp(b.width.x, b.width.y, open)),
                    look = new float4(t, b.seed, (float)b.kind, b.lit),
                    way = new float4(b.way, math.lerp(b.length.x, b.length.y, open)),
                    heat = new float4(math.lerp(b.heat.x, b.heat.y, b.kind == Kind.Puff ? math.pow(t, 0.62f) : t), math.floor(picture), b.kind == Kind.Glint ? b.extra : b.bias, b.kind == Kind.Glint || b.kind == Kind.Bolt ? b.thin : b.tone),
                };
            }
            System.Array.Sort(keys, into, 0, shown);
            return shown;
        }
    }
}
