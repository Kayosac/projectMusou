using Unity.Mathematics;

namespace Musou
{
    /// <summary>Облачко, как его видит шейдер. Порядок полей тот же в Dust.shader.</summary>
    public struct DustPuffData
    {
        public float4 place; // xyz место, w радиус
        public float4 look;  // x возраст 0…1, y зерно, z вид: 0 клуб, 1 осколок, w освещённость солнцем
        public float4 way;   // xyz куда бьёт, w во сколько раз вытянуто
    }

    /// <summary>
    /// Рождение и полёт пыли. Чистая математика: о сцене, свете и героине ничего не знает, их даёт DustSystem.
    /// Рисованный темп: резкий выброс, мгновенное торможение, быстрое исчезновение.
    /// </summary>
    public sealed class DustSim
    {
        private struct Puff
        {
            public float3 at, velocity, way;
            public float small, large, stretch, age, life, seed, lit, floor;
            public bool shard;
        }

        private readonly Puff[] puffs;
        private Random random;
        private float skidDebt;

        public int Count { get; private set; }

        /// <summary>Общие множители из настроек.</summary>
        public float Size = 1f, Life = 1f, Sharp = 1f, Shards = 1f;

        public DustSim(int capacity, uint seed = 7)
        {
            puffs = new Puff[math.clamp(capacity, 16, 4000)];
            random = new Random(math.max(seed, 1u));
        }

        public void Clear()
        {
            Count = 0;
            skidDebt = 0f;
        }

        /// <summary>Толчок ноги: клин пыли бьёт назад и вверх, следом клуб, по земле хлещут осколки.</summary>
        /// <param name="run">Скорость героини по земле, м/с.</param>
        /// <param name="power">0…1: от лёгкого шага до «Пули».</param>
        public void Step(float3 at, float3 run, float power, float amount, float lit)
        {
            float3 back = -math.normalizesafe(run, new float3(0f, 0f, 1f));
            for (int i = Round((1.4f + 1.8f * power) * amount); i > 0; i--)
                Spike(at, back, run, 0.32f, 0.22f + 0.16f * power, new float2(0.085f, 0.125f) * (1f + 0.5f * power), 3f + 2.2f * power, 0.9f, lit);
            for (int i = Round((0.8f + 0.9f * power) * amount); i > 0; i--)
                Cloud(at, back, run, 0.8f, 1.5f + 1.5f * power, new float2(0.075f, 0.13f) * (1f + 0.45f * power), 0.85f, lit);
            for (int i = Round((0.4f + 3.2f * power) * amount * Shards); i > 0; i--) Shard(at, run, 0.35f, power, lit);
        }

        /// <summary>Стопы едут по земле: остановка, разворот. Клинья летят вперёд, куда её несёт.</summary>
        public void Skid(float3 at, float3 run, float amount, float lit, float dt)
        {
            float speed = math.length(run);
            if (speed < 1f) return;
            float share = math.saturate(speed / 11f);
            skidDebt += share * 34f * amount * dt;
            float3 ahead = run / speed;
            for (; skidDebt >= 1f; skidDebt -= 1f)
            {
                if (random.NextFloat() < 0.45f) Spike(at, ahead, float3.zero, 0.6f, 0.40f, new float2(0.09f, 0.15f), 3.4f * (0.4f + 0.6f * share), 0f, lit);
                else Cloud(at, ahead, float3.zero, 1.1f, 1.5f + 4f * share, new float2(0.10f, 0.18f), 0f, lit);
                if (random.NextFloat() < 0.6f * Shards) Shard(at, run, 0.2f, share * 0.5f, lit);
            }
        }

        /// <summary>Кольцо по земле: отрыв и приземление. Клинья веером наружу и венок клубов.</summary>
        /// <param name="power">0…1 и больше: сила удара о землю.</param>
        /// <param name="carry">Скорость героини по земле: кольцо сносит вслед за ней.</param>
        public void Ring(float3 at, float3 carry, float power, float amount, float lit)
        {
            int count = Round((7f + 6f * power) * amount);
            float first = random.NextFloat(6.283f);
            for (int i = 0; i < count; i++)
            {
                float angle = first + (i + random.NextFloat(-0.25f, 0.25f)) / count * 6.283f;
                float3 way = new float3(math.sin(angle), 0f, math.cos(angle));
                float3 from = at + way * 0.15f;
                if ((i & 1) == 0) Spike(from, way, carry, 0.12f, 0.20f + 0.12f * power, new float2(0.09f, 0.13f) * (0.9f + 0.4f * power), 3.2f + 1.4f * power, 0.55f, lit);
                else Cloud(from, way, carry, 0.2f, 2.5f + 3.5f * power, new float2(0.09f, 0.16f) * (0.9f + 0.4f * power), 0.55f, lit);
            }
        }

        /// <summary>Взрыв под ногой: старт с места, смена передачи, будущий рывок на Shift.</summary>
        public void Kick(float3 at, float3 run, float power, float amount, float lit)
        {
            float3 back = -math.normalizesafe(run, new float3(0f, 0f, 1f));
            for (int i = Round((3f + 5f * power) * amount); i > 0; i--)
                Spike(at, back, run, 0.75f, 0.24f + 0.22f * power, new float2(0.10f, 0.15f) * (0.9f + 0.45f * power), 3.4f + 2f * power, 0.9f, lit);
            for (int i = Round((3f + 4f * power) * amount); i > 0; i--)
                Cloud(at, back, run, 1.2f, 3f + 3f * power, new float2(0.10f, 0.19f) * (0.9f + 0.4f * power), 0.9f, lit);
            for (int i = Round((3f + 7f * power) * amount * Shards); i > 0; i--) Shard(at, run, 0.7f, math.max(power, 0.3f), lit);
        }

        public void Tick(float dt)
        {
            for (int i = Count - 1; i >= 0; i--)
            {
                ref Puff p = ref puffs[i];
                p.age += dt;
                if (p.age >= p.life)
                {
                    puffs[i] = puffs[--Count];
                    continue;
                }
                p.velocity *= math.exp((p.shard ? -2f : -5.5f) * dt);
                p.at += p.velocity * dt;
                p.at.y = math.max(p.at.y, p.floor + (p.shard ? 0.02f : Radius(p) * 0.45f));
            }
        }

        public void Pack(DustPuffData[] into)
        {
            for (int i = 0; i < Count; i++)
            {
                ref Puff p = ref puffs[i];
                float t = p.age / p.life;
                // Клин живёт мгновение, дальше это уже круглый клуб.
                float stretch = p.shard ? p.stretch * math.lerp(0.5f, 1f, math.saturate(t * 5f)) : 1f + (p.stretch - 1f) * (1f - math.smoothstep(0.12f, 0.75f, t));
                into[i] = new DustPuffData
                {
                    place = new float4(p.at, Radius(p)), look = new float4(t, p.seed, p.shard ? 1f : 0f, p.lit), way = new float4(p.way, stretch),
                };
            }
        }

        /// <summary>Выскакивает почти сразу в полный размер, потом чуть дышит.</summary>
        private static float Radius(in Puff p)
        {
            if (p.shard) return p.large;
            float t = p.age / p.life;
            return math.lerp(p.small, p.large, 1f - math.exp(-9f * t));
        }

        private void Spike(float3 at, float3 way, float3 run, float fan, float lift, float2 size, float stretch, float keep, float lit)
        {
            float3 aim = Turn(way, random.NextFloat(-fan, fan));
            aim.y = lift * random.NextFloat(0.6f, 1.3f);
            aim = math.normalize(aim);
            float radius = random.NextFloat(size.x, size.y) * Size;
            float length = math.max(1f, 1f + (stretch - 1f) * Sharp * random.NextFloat(0.75f, 1.25f));
            // Клин начинается у ступни: середина сдвинута вдоль него.
            Add(at + aim * (radius * length * 0.7f), aim * random.NextFloat(1.5f, 3.5f) + run * (keep * random.NextFloat(0.8f, 1.2f)), aim,
                radius * 0.45f, radius, length, random.NextFloat(0.26f, 0.44f), lit, at.y, false);
        }

        private void Cloud(float3 at, float3 way, float3 run, float fan, float push, float2 size, float keep, float lit)
        {
            float3 aim = Turn(way, random.NextFloat(-fan, fan)) * random.NextFloat(0.3f, 1f) * push;
            aim.y = random.NextFloat(0.3f, 1.2f) * (0.7f + 0.15f * push);
            float radius = random.NextFloat(size.x, size.y) * Size;
            Add(at + new float3(0f, 0.03f, 0f) + aim * 0.03f, aim + run * (keep * random.NextFloat(0.6f, 1.3f)), math.normalizesafe(aim, way),
                radius * 0.3f, radius, 1f, random.NextFloat(0.34f, 0.62f), lit, at.y, false);
        }

        private void Shard(float3 at, float3 run, float spread, float power, float lit)
        {
            float3 along = math.normalizesafe(run, new float3(0f, 0f, 1f)), side = new float3(along.z, 0f, -along.x);
            float3 from = at + side * random.NextFloat(-spread, spread) - along * random.NextFloat(0f, 0.5f);
            from.y = at.y + random.NextFloat(0.02f, 0.10f + 0.30f * power);
            Add(from, run * random.NextFloat(0.35f, 0.7f), along, 0.012f, random.NextFloat(0.010f, 0.022f) * (0.8f + 0.5f * power) * Size,
                random.NextFloat(24f, 46f), random.NextFloat(0.12f, 0.24f), lit, at.y, true);
        }

        private void Add(float3 at, float3 velocity, float3 way, float small, float large, float stretch, float life, float lit, float floor, bool shard)
        {
            int slot = Count < puffs.Length ? Count++ : random.NextInt(puffs.Length);
            puffs[slot] = new Puff
            {
                at = at, velocity = velocity, way = way, small = small, large = large, stretch = stretch, floor = floor, lit = lit, shard = shard,
                seed = random.NextFloat(), life = life * math.max(Life, 0.05f),
            };
        }

        private static float3 Turn(float3 way, float angle)
        {
            math.sincos(angle, out float s, out float c);
            return new float3(way.x * c + way.z * s, way.y, way.z * c - way.x * s);
        }

        private int Round(float value)
        {
            int whole = (int)value;
            return whole + (random.NextFloat() < value - whole ? 1 : 0);
        }
    }
}
