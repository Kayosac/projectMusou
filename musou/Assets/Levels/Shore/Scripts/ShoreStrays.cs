using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Бродячий кусок: метров пятьдесят в поперечнике, по форме как скруглённый квадрат, приставать может любой стороной.
    /// Поэтому середины сторон держим пустыми: с них прыгают и на них приземляются. Куда он плывёт, решает ShoreOrbit.
    /// </summary>
    public abstract class ShoreStray : ShorePiece
    {
        public override ShorePort[] Ports => new[] { Port(0, Half.x, 0f), Port(1, 0f, Half.y), Port(2, -Half.x, 0f), Port(3, 0f, -Half.y) };
        public override float Deep => 20f;
        public override float Tall => 12f;

        protected override bool Torn(float x, float z)
        {
            float a = Mathf.Abs(x) / Half.x, b = Mathf.Abs(z) / Half.y;
            return a * a * a + b * b * b > 1f - 0.12f * Noise(x / 5f, z / 5f, 6);
        }
    }

    /// <summary>Маяк на скале. Огонь видно отовсюду, даже когда он плывёт вверх ногами.</summary>
    public sealed class ShoreBeacon : ShoreStray
    {
        public override string Name => "Маяк";
        public override Vector2Int Columns => new Vector2Int(18, 18);
        public override Vector2 Start => new Vector2(0f, -18f);
        public override float Tall => 27f;

        protected override float Ground(float x, float z)
        {
            // Скала под башней: две ступени, каждая берётся прыжком.
            float far = new Vector2(x, z).magnitude + 3f * (Noise(x / 6f, z / 6f, 61) - 0.5f), own = ShoreNoise.Hash(Mathf.FloorToInt(x / 3f), Mathf.FloorToInt(z / 3f), Seed + 62);
            return far < 6f ? 4.6f : far < 11f ? 2.2f + 0.7f * own : Rough(x, z);
        }

        public override void Dress(ShoreKit kit)
        {
            const float foot = 4.6f;
            kit.Tube("Башня", new Vector3(0f, foot - 1f, 0f), 2.7f, 6.4f, kit.Paint);
            kit.Tube("Башня, полоса", new Vector3(0f, foot + 5.4f, 0f), 2.45f, 4.4f, kit.Rust);
            kit.Tube("Башня", new Vector3(0f, foot + 9.8f, 0f), 2.2f, 4.6f, kit.Paint);
            kit.Tube("Балкон", new Vector3(0f, foot + 14.4f, 0f), 3.5f, 0.4f, kit.Metal);
            kit.Tube("Огонь", new Vector3(0f, foot + 14.8f, 0f), 1.5f, 2.6f, kit.Lamp, false);
            kit.Tube("Крыша", new Vector3(0f, foot + 17.4f, 0f), 2.1f, 0.7f, kit.Dark);
            kit.Tube("Крыша", new Vector3(0f, foot + 18.1f, 0f), 1f, 1.1f, kit.Dark, false);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * 45f * Mathf.Deg2Rad;
                var post = new Vector3(Mathf.Cos(angle) * 1.6f, foot + 14.8f, Mathf.Sin(angle) * 1.6f);
                kit.Beam("Переплёт", post, post + Vector3.up * 2.6f, 0.14f, kit.Dark);
            }
            kit.Box("Сторожка", new Vector3(14f, 1.5f, 13f), new Vector3(5.4f, 3f, 4.2f), 20f, kit.Concrete);
            kit.Box("Крыша сторожки", new Vector3(14f, 3.12f, 13f), new Vector3(6.2f, 0.24f, 5f), 20f, kit.Rust);
        }
    }

    /// <summary>Обрывок дороги: прямая от края до края, разогнаться и прыгнуть.</summary>
    public sealed class ShoreScrap : ShoreStray
    {
        private const float Lane = 7f;

        public override string Name => "Обрывок дороги";
        public override Vector2Int Columns => new Vector2Int(14, 22);
        public override Vector2 Start => new Vector2(0f, -20f);
        public override float Tall => 9f;

        protected override float Ground(float x, float z)
        {
            if (Mathf.Abs(x) < Lane) return -0.05f;
            float own = ShoreNoise.Hash(Mathf.FloorToInt(x / 3f), Mathf.FloorToInt(z / 3f), Seed + 63);
            return Mathf.Abs(x) > 12f && Mathf.Abs(z) > 9f && Noise(x / 9f, z / 9f, 64) > 0.45f ? 2.4f + 0.7f * own : Rough(x, z);
        }

        public override void Dress(ShoreKit kit)
        {
            float half = Half.y - 3.2f;
            kit.Box("Асфальт", new Vector3(0f, -0.1f, 0f), new Vector3(Lane * 2f, 0.4f, half * 2f), 0f, kit.Asphalt);
            for (float z = -half + 3f; z < half - 4f; z += 8f) kit.Box("Разметка", new Vector3(0f, 0.105f, z + 1.5f), new Vector3(0.22f, 0.012f, 3.4f), 0f, kit.Paint, false);
            for (int i = 0; i < 4; i++)
            {
                float z = (i - 1.5f) * 13f + 4f * ShoreNoise.Hash(i, 65, Seed), side = ShoreNoise.Hash(i, 66, Seed) < 0.5f ? -4.4f : 4.4f;
                kit.Car(new Vector3(side, 0.1f, z), (ShoreNoise.Hash(i, 67, Seed) - 0.5f) * 50f, i + Seed);
            }
            // Дорожный щит. Под ним проезжают, на него запрыгивают.
            kit.Beam("Опора", new Vector3(-8.4f, 0f, 10f), new Vector3(-8.4f, 6.6f, 10f), 0.4f, kit.Metal);
            kit.Beam("Опора", new Vector3(8.4f, 0f, 10f), new Vector3(8.4f, 6.6f, 10f), 0.4f, kit.Metal);
            kit.Box("Ферма", new Vector3(0f, 6.8f, 10f), new Vector3(17.4f, 0.5f, 0.9f), 0f, kit.Metal);
            kit.Box("Щит", new Vector3(-1f, 5.3f, 9.8f), new Vector3(7f, 2.5f, 0.16f), 0f, kit.Dark, false);
        }
    }

    /// <summary>Орган: столбы амфитеатром, от площадки ступенями вверх.</summary>
    public sealed class ShoreOrgan : ShoreStray
    {
        public override string Name => "Орган";
        public override Vector2Int Columns => new Vector2Int(18, 18);
        public override Vector2 Start => new Vector2(0f, -15f);
        public override float Tall => 16f;

        protected override float Ground(float x, float z)
        {
            // Подкова из трёх рядов, открыта на юг. Боковые края остаются ровными.
            float far = new Vector2(x, z - 1f).magnitude, own = ShoreNoise.Hash(Mathf.FloorToInt(x / 3f), Mathf.FloorToInt(z / 3f), Seed + 68);
            float round = Mathf.Abs(Mathf.Atan2(x, z - 1f)) * Mathf.Rad2Deg;
            if (far < 9.5f || far > 19f || round > 118f) return Rough(x, z);
            float step = Mathf.Floor((far - 9.5f) / 3.2f) + 1f, fade = Mathf.InverseLerp(125f, 55f, round);
            return Mathf.Max(step * 3.1f * (0.35f + 0.65f * fade) + (step > 2.5f ? 4.2f * own * fade : 0.4f * own), 0.6f);
        }
    }

    /// <summary>Обломок хранилища: бетонная площадка с серверами, оторвало вместе с куском стены.</summary>
    public sealed class ShoreDepot : ShoreStray
    {
        public override string Name => "Обломок хранилища";
        public override Vector2Int Columns => new Vector2Int(18, 16);
        public override Vector2 Start => new Vector2(0f, -15f);

        protected override float Ground(float x, float z) => Mathf.Abs(x) < 18f && Mathf.Abs(z) < 15f ? 0f : Rough(x, z);

        public override void Dress(ShoreKit kit)
        {
            kit.Box("Корпус", new Vector3(-9f, 1.6f, 8.5f), new Vector3(13f, 3.2f, 8f), 0f, kit.Concrete);
            kit.Box("Корпус", new Vector3(-11.5f, 4.8f, 9.5f), new Vector3(8f, 3.2f, 6f), 0f, kit.Concrete);
            for (int i = 0; i < 3; i++) kit.Box("Щель", new Vector3(-13.4f + i * 2.4f, 5f, 6.45f), new Vector3(0.7f, 2f, 0.12f), 0f, kit.Dark, false);
            kit.Tube("Вентилятор", new Vector3(-5f, 3.2f, 8.6f), 1.7f, 1.2f, kit.Metal);
            kit.Tube("Решётка", new Vector3(-5f, 4.4f, 8.6f), 1.4f, 0.06f, kit.Dark, false);
            kit.Box("Контейнер", new Vector3(11f, 1.35f, 7.5f), new Vector3(9f, 2.7f, 2.9f), 14f, kit.Metal);
            kit.Box("Контейнер", new Vector3(11.6f, 4.05f, 7.8f), new Vector3(9f, 2.7f, 2.9f), 32f, kit.Rust);
            kit.Box("Контейнер", new Vector3(12f, 1.35f, -8.5f), new Vector3(9f, 2.7f, 2.9f), 82f, kit.Paint);
            kit.Box("Контейнер", new Vector3(-12.5f, 1.35f, -7.5f), new Vector3(9f, 2.7f, 2.9f), -24f, kit.Metal);
            kit.Box("Огонь", new Vector3(-14.6f, 7f, 11.6f), new Vector3(0.5f, 1.2f, 0.5f), 0f, kit.Lamp, false);
        }
    }
}
