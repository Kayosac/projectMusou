using UnityEngine;

namespace Musou
{
    /// <summary>Свет от заминированного трупа. Сам жар на теле рисует шейдер, ведёт EnemyCorpses, а взрыв тот же, что у бомбы: GunFx.Burst. Зовёт Mines.</summary>
    public sealed partial class GunFx
    {
        /// <summary>Мигнуло. power от 0 до 1, seconds — сколько гаснет. mine — это заминированный труп, цвет у него тот же, что у бомбы; иначе цвет огня («Панцирь»).</summary>
        public static void Wink(Vector3 at, float power, float seconds, bool mine = false)
        {
            if (instance != null) instance.system.Sim.Wink(at, Mathf.Clamp01(power) * Close(at, 0.5f), seconds, mine ? GunSim.Amber : 0);
        }
    }
}
