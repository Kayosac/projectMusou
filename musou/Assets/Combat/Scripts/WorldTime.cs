using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Время мира. После уклонения «Сквозь» враги, толпа и кровь вязнут, а героиня живёт в обычном темпе.
    /// Кого время замедляет, тот берёт DeltaTime отсюда, а не из Time. Героиня, её клинок, камера и интерфейс сюда не смотрят.
    /// </summary>
    public static class WorldTime
    {
        private static float low = 1f, until = -1f, ease = 0.01f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            low = 1f;
            until = -1f;
        }

        /// <summary>Темп мира: 1 — обычный, 0,1 — в десять раз медленнее.</summary>
        public static float Pace
        {
            get
            {
                float over = Time.time - until;
                return over <= 0f ? low : over >= ease ? 1f : Mathf.Lerp(low, 1f, Mathf.SmoothStep(0f, 1f, over / ease));
            }
        }

        public static float DeltaTime => Time.deltaTime * Pace;

        /// <summary>Замедляет мир сразу, держит seconds секунд и отпускает за release секунд.</summary>
        public static void Slow(float pace, float seconds, float release)
        {
            low = Mathf.Clamp(pace, 0f, 1f);
            until = Time.time + seconds;
            ease = Mathf.Max(release, 0.01f);
        }
    }
}
