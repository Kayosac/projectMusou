using Unity.Mathematics;

namespace Musou
{
    public sealed partial class GunSim
    {
        /// <summary>Мигнуло то, что лежит на земле: короткий ореол, свет вокруг и горсть искр вверх. Те же, что у живой бомбы.</summary>
        public void Wink(float3 at, float power, float life, int tone)
        {
            Tone = tone;
            var up = new float3(0f, 1f, 0f);
            Halo(at, 0.8f + 1.1f * power, 0.14f + 0.3f * power, life, true);
            Light(at + up * 0.4f, 0.5f + 2f * power, 3.5f + 3f * power, life, 0, false);
            for (int i = Round((3f + 9f * power) * Sparks); i > 0; i--)
                Spark(at, math.normalize(random.NextFloat3Direction() + up * 0.9f), random.NextFloat(2.5f, 5f + 5f * power), random.NextFloat(0.15f, 0.35f), true);
            Tone = 0;
        }
    }
}
