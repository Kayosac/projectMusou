using Unity.Mathematics;

namespace Musou
{
    /// <summary>Молния и бомба: эффекты на кнопках. Те же мазки, что у огня пистолета, молния своим цветом.</summary>
    public sealed partial class GunSim
    {
        private const float Near = 1.3f; // толпа плотная: разряд и вспышку соседи впереди не закрывают, м

        private float fuseDebt;

        // ───────── Молния ─────────

        /// <summary>Скачок от врага к врагу. thick — толщина в восьми метрах от камеры, rise — насколько выгнут вверх, м.</summary>
        public void Hop(float3 from, float3 to, float thick, float rise) => Arc(from, to, thick, rise, 0.2f, 1f);

        /// <summary>Ток вошёл в тело: рваная вспышка, брызги искр, холодный свет.</summary>
        public void Struck(float3 at, float size)
        {
            float s = size * Size;
            Cold(Kind.Star, at, s * 0.34f, 0.6f, 0.11f, 0.5f);
            Cold(Kind.Star, at, s * 0.2f, 1f, 0.08f, 0.7f);
            for (int i = Round(5f * Sparks); i > 0; i--) ColdSpark(at, random.NextFloat3Direction() + new float3(0f, 0.4f, 0f), random.NextFloat(3f, 9f), random.NextFloat(0.1f, 0.26f));
            Shine(at, 1.3f, 5f, 0.14f);
        }

        /// <summary>Разряд расходится по земле от этого места.</summary>
        public void Discharge(float3 floor, float radius, int arms, float thick)
        {
            float first = random.NextFloat(6.283f);
            float3 low = floor + new float3(0f, 0.12f, 0f);
            for (int i = 0; i < arms; i++)
            {
                float angle = first + (i + random.NextFloat(-0.25f, 0.25f)) / arms * 6.283f, far = radius * random.NextFloat(0.65f, 1f);
                float3 end = low + new float3(math.cos(angle), 0f, math.sin(angle)) * far;
                Arc(low, end, thick, far * 0.12f, random.NextFloat(0.16f, 0.26f), 0.6f);
            }
            Cold(Kind.Star, low + new float3(0f, 0.15f, 0f), radius * 0.3f, 1f, 0.1f, 0.4f);
            for (int i = Round(arms * 2f * Sparks); i > 0; i--)
            {
                float3 way = random.NextFloat3Direction();
                way.y = math.abs(way.y) + 0.2f;
                ColdSpark(low, way, random.NextFloat(4f, 11f), random.NextFloat(0.12f, 0.3f));
            }
            Shine(low + new float3(0f, 0.5f, 0f), 2.6f, radius * 3f + 3f, 0.18f);
        }

        /// <summary>Короткий разряд по телу, живёт пару рисунков.</summary>
        public void Crawl(float3 from, float3 to) => Arc(from, to, 0.02f, random.NextFloat(-0.08f, 0.16f), 0.09f, 0.5f);

        private void Arc(float3 from, float3 to, float thick, float rise, float life, float bias)
        {
            float3 way = to - from;
            float length = math.length(way);
            if (length < 0.08f) return;
            Add(new Bit { kind = Kind.Bolt, at = (from + to) * 0.5f, way = way / length, length = length * 0.5f, width = math.abs(rise) + math.min(length * 0.3f, 0.75f) + thick * 4f, heat = 1f, lit = rise, thin = thick * 0.5f, life = life, bias = bias * Near, layer = 0.6f, world = true });
        }

        private void Cold(Kind kind, float3 at, float half, float heat, float life, float layer) =>
            Add(new Bit { kind = kind, at = at, way = new float3(0f, 1f, 0f), length = new float2(half, half * 0.15f), width = new float2(half, half * 0.15f), heat = heat, life = life, cold = true, bias = Near, layer = layer, world = true });

        private void ColdSpark(float3 at, float3 way, float speed, float life)
        {
            way = math.normalizesafe(way, new float3(0f, 1f, 0f));
            Add(new Bit { kind = Kind.Line, at = at, way = way, velocity = way * speed, length = new float2(0.012f * speed + 0.03f, 0.02f), width = new float2(0.011f, 0.005f), heat = 0.6f, life = life, drag = 4f, fall = 10f, rides = true, floor = float.NegativeInfinity, cold = true, bias = 0.6f, layer = 0.25f, world = true });
        }

        private void Shine(float3 at, float power, float range, float life) => Light(at, power, range, life, true, false);

        // ───────── Бомба ─────────

        /// <summary>
        /// Тело раскаляется изнутри. Рисуется заново каждый кадр, само свечение тела рисует шейдер врага.
        /// ripe 0…1 — сколько догорело, pulse 0…1 — мигание этого кадра.
        /// </summary>
        public void Fuse(float3 chest, float ripe, float pulse, float dt)
        {
            float hot = ripe * ripe;
            Add(new Bit { kind = Kind.Glow, at = chest, way = new float3(0f, 1f, 0f), length = 0.7f + 0.9f * ripe, width = 0.7f + 0.9f * ripe, heat = (0.12f + 0.55f * hot) * (0.4f + 0.6f * pulse), life = 0f, bias = 0.5f, layer = -0.4f });
            fuseDebt += dt * (14f + 60f * hot) * Sparks;
            for (; fuseDebt >= 1f; fuseDebt -= 1f)
            {
                float3 way = math.normalize(random.NextFloat3Direction() + new float3(0f, 0.5f, 0f));
                Spark(chest + way * 0.25f, way, random.NextFloat(2f, 5f + 5f * ripe), random.NextFloat(0.12f, 0.3f), true);
            }
            if (HeldCount < Held.Length) Held[HeldCount++] = new Flash { at = chest, power = (0.15f + 1.6f * hot) * (0.45f + 0.55f * pulse), range = 4f + 2f * ripe };
        }

        /// <summary>Тело рвануло. Короче и чище «Занавеса»: таких взрывов много, и земля после них не горит.</summary>
        public void Burst(float3 chest, float3 floor, float radius, float3 push, float lit)
        {
            float r = radius * Size;
            float3 up = new float3(0f, 1f, 0f);
            Add(new Bit { kind = Kind.Star, at = chest, way = up, length = new float2(r * 0.95f, r * 0.2f), width = new float2(r * 0.95f, r * 0.2f), heat = 0.6f, life = 0.15f, bias = r * 0.5f, layer = 0.8f, world = true });
            Add(new Bit { kind = Kind.Star, at = chest, way = up, length = new float2(r * 0.68f, r * 0.05f), width = new float2(r * 0.68f, r * 0.05f), heat = 1f, life = 0.11f, bias = r * 0.55f, layer = 1.2f, world = true });

            const int Spikes = 16;
            float first = random.NextFloat(6.283f);
            for (int i = 0; i < Spikes; i++)
            {
                float angle = first + i * 2.399963f, lift = math.lerp(-0.25f, 0.95f, (i + 0.5f) / Spikes), flat = math.sqrt(1f - lift * lift);
                float3 way = math.normalize(new float3(math.cos(angle) * flat, lift, math.sin(angle) * flat) + push * 0.2f);
                float half = r * random.NextFloat(0.22f, 0.44f);
                Add(new Bit { kind = Kind.Tongue, at = chest + way * (r * 0.16f + half), way = way, length = new float2(half * 0.8f, half * 1.25f), width = new float2(half * 0.3f, half * 0.14f), heat = i % 4 == 0 ? 1f : 0.6f, life = random.NextFloat(0.12f, 0.24f), velocity = way * (r * 4.6f), drag = 9f, bias = r * 0.4f, layer = 0.5f, world = true });
            }

            int puffs = Round(14f * math.lerp(0.5f, 1f, math.saturate(Smoke)));
            for (int i = 0; i < puffs; i++)
            {
                float angle = first + i * 2.399963f, out_ = random.NextFloat(0.55f, 1f);
                float3 way = new float3(math.cos(angle) * out_, random.NextFloat(-0.1f, 0.75f), math.sin(angle) * out_);
                if (i % 5 == 0) way = new float3(way.x * 0.3f, 1.05f, way.z * 0.3f);
                Puff(chest + way * (r * 0.14f), (way + push * 0.2f) * (r * random.NextFloat(2.6f, 4.2f)) + up * 0.6f, new float2(0.12f, random.NextFloat(0.16f, 0.32f)) * r, random.NextFloat(0.42f, 0.75f), new float2(random.NextFloat(0.98f, 1.2f), -1f), random.NextFloat(0f, 0.04f), lit, true, 5.6f, floor.y);
            }

            for (int i = Round(30f * Sparks); i > 0; i--) Spark(chest, math.normalize(random.NextFloat3Direction() + up * 0.35f), random.NextFloat(6f, 20f), random.NextFloat(0.25f, 0.65f), true);
            Halo(chest, r * 2.1f, 1f, 0.26f, true);
            Light(chest + up * 0.4f, 14f, r * 6f, 0.3f, false, false);
            Light(floor + up * 0.8f, 2.4f, r * 4f, 0.7f, false, false);
        }
    }
}
