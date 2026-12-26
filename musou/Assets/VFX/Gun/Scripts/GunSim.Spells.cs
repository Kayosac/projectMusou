using Unity.Mathematics;

namespace Musou
{
    /// <summary>Лёд и мятеж. Сам лёд на теле и перекрашенного врага рисует шейдер врага, здесь только то, что вокруг.</summary>
    public sealed partial class GunSim
    {
        // ───────── Лёд ─────────

        /// <summary>Мороз пошёл по земле: холодный свет и ледяная крошка в стороны.</summary>
        public void Chill(float3 floor, float radius, int many)
        {
            float3 low = floor + new float3(0f, 0.1f, 0f);
            for (int i = Round(many * Sparks); i > 0; i--)
            {
                float angle = random.NextFloat(6.283f);
                Fleck(low, new float3(math.cos(angle), random.NextFloat(0.1f, 0.6f), math.sin(angle)), 3f + radius * 3f, Frost);
            }
            Light(low + new float3(0f, 0.6f, 0f), 2.2f, radius * 2f + 3f, 0.3f, Frost, false);
        }

        /// <summary>Лёд лопнул: крошка и свет. Сами куски рисует IceBreaker. rank — который по счёту: свет у первых, иначе всё белеет.</summary>
        public void Crush(float3 chest, float3 way, int rank)
        {
            for (int i = Round(5f * Sparks); i > 0; i--)
                Fleck(chest + random.NextFloat3Direction() * new float3(0.2f, 0.6f, 0.2f), way * 0.7f + random.NextFloat3Direction() + new float3(0f, 0.4f, 0f), 7f, Frost);
            if (rank < 3) Light(chest, 2f, 6f, 0.18f, Frost, false);
        }

        // ───────── Мятеж ─────────

        /// <summary>Зов: светящаяся капля летит от удара в грудь того, кто переметнётся.</summary>
        public void Call(float3 from, float3 to, float life)
        {
            float3 off = from - to;
            Add(new Bit { kind = Kind.Mote, at = from, heart = to, off = off, orbit = random.NextFloat(-0.7f, 0.7f), way = math.normalizesafe(-off, new float3(0f, 1f, 0f)), width = 0.075f, length = 0.075f, thin = 0.075f, life = math.max(life, 0.05f), tone = Riot, bias = Near, layer = 1f, world = true });
        }

        /// <summary>Мятежник ударил: короткая вспышка его цвета и искры туда, куда бил.</summary>
        public void Slap(float3 at, float3 way, float size)
        {
            Tint(Kind.Star, at, size * 0.3f * Size, 0.6f, 0.1f, Riot);
            Tint(Kind.Star, at, size * 0.17f * Size, 1f, 0.07f, Riot);
            for (int i = Round(4f * Sparks); i > 0; i--) Fleck(at, way, 9f, Riot);
            Light(at, 0.8f, 4f, 0.12f, Riot, false);
        }

        /// <summary>Клич по земле: искры кольцом в стороны и свет.</summary>
        public void Rouse(float3 floor, float radius, int tone = Riot)
        {
            float3 low = floor + new float3(0f, 0.12f, 0f);
            for (int i = Round(radius * 9f * Sparks); i > 0; i--)
            {
                float angle = random.NextFloat(6.283f);
                Fleck(low, new float3(math.cos(angle), random.NextFloat(0.1f, 0.5f), math.sin(angle)), 4f + radius * 3f, tone);
            }
            Light(low + new float3(0f, 0.6f, 0f), 2f, radius * 2f + 3f, 0.24f, tone, false);
        }

        // ───────── Шипы ─────────

        /// <summary>Шип вышел из тела: горячие брызги следом за остриём.</summary>
        public void Pierce(float3 at, float3 way, int rank)
        {
            for (int i = Round((rank < 12 ? 4f : 1f) * Sparks); i > 0; i--) Fleck(at, way * 1.4f, 8f, Blood);
            if (rank < 2) Light(at, 0.9f, 5f, 0.26f, Blood, false);
        }

        /// <summary>Лужи вокруг разом ударили вверх.</summary>
        public void Gush(float3 floor, float radius) => Light(floor + new float3(0f, 2.2f, 0f), 0.9f, radius + 2f, 0.36f, Blood, false);

        // ───────── Сюрикены ─────────

        /// <summary>Росчерк по телу: белая черта и искры вслед.</summary>
        public void Slice(float3 at, float3 along, float near)
        {
            along = math.normalizesafe(along + new float3(0f, random.NextFloat(-0.35f, 0.35f), 0f), new float3(1f, 0f, 0f));
            Slit(at, along, 0.34f * near, 0.045f, 0.6f, 0.1f);
            Slit(at, along, 0.24f * near, 0.022f, 1f, 0.08f);
            for (int i = Round(3f * Sparks); i > 0; i--) Fleck(at, along * 1.5f, 8f, Steel);
        }

        private void Slit(float3 at, float3 along, float half, float thick, float heat, float life) =>
            Add(new Bit { kind = Kind.Line, at = at, way = along, length = new float2(half, half * 1.15f), width = new float2(thick, thick * 0.15f), heat = heat, life = life, floor = float.NegativeInfinity, tone = Steel, bias = Near, layer = 0.6f, world = true });

        // ───────── Ядро ─────────

        /// <summary>Сшибло: искры вслед за ядром, у первых ещё и короткая вспышка.</summary>
        public void Knock(float3 at, float3 way, int rank, float near)
        {
            if (rank < 4) Tint(Kind.Star, at, 0.11f * near * Size, 0.8f, 0.06f, Steel);
            for (int i = Round((rank < 10 ? 3f : 1f) * Sparks); i > 0; i--) Fleck(at, way * 1.2f, 11f, Steel);
        }

        /// <summary>Срыв или удар в конце пути.</summary>
        public void Crash(float3 at, float3 way, float size)
        {
            Tint(Kind.Star, at, size * 0.5f * Size, 0.6f, 0.12f, Steel);
            Tint(Kind.Star, at, size * 0.3f * Size, 1f, 0.09f, Steel);
            for (int i = Round(12f * size * Sparks); i > 0; i--) Fleck(at, way, 12f, Steel);
            Light(at, 1.6f * size, 7f, 0.16f, Steel, false);
        }

        // ───────── Общее ─────────

        /// <summary>Искра этого цвета.</summary>
        public void Fleck(float3 at, float3 way, float speed, int tone)
        {
            way = math.normalizesafe(way + random.NextFloat3Direction() * 0.6f, new float3(0f, 1f, 0f));
            speed *= random.NextFloat(0.5f, 1.3f);
            Add(new Bit { kind = Kind.Line, at = at, way = way, velocity = way * speed, length = new float2(0.012f * speed + 0.03f, 0.02f), width = new float2(0.012f, 0.005f), heat = 0.6f, life = random.NextFloat(0.12f, 0.3f), drag = 4f, fall = 8f, rides = true, floor = float.NegativeInfinity, tone = tone, bias = 0.6f, layer = 0.25f, world = true });
        }

        private void Tint(Kind kind, float3 at, float half, float heat, float life, int tone) =>
            Add(new Bit { kind = kind, at = at, way = new float3(0f, 1f, 0f), length = new float2(half, half * 0.12f), width = new float2(half, half * 0.12f), heat = heat, life = life, tone = tone, bias = Near, layer = 0.6f, world = true });
    }
}
