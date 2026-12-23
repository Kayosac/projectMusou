using System;
using UnityEngine;
using Musou.Rendering;

namespace Musou
{
    /// <summary>Ветер скорости на одной камере. Одинаково работает в игре и в предпросмотре редактора.</summary>
    public sealed class SpeedLinesRig : IDisposable
    {
        private readonly SpeedLinesPass pass;

        public SpeedLinesRig(SpeedLinesLook look)
        {
            pass = new SpeedLinesPass { name = "Speed Lines" };
            pass.Add(20f); // после контура героини: ветер дует поверх неё
            pass.Look = look;
        }

        /// <summary>Как быстро сейчас летит ветер: сильнее дует — быстрее несётся.</summary>
        public static float Flow(SpeedLinesLook look, float power, float burst) => look.flow * (0.6f + 0.4f * power + 0.5f * burst);

        /// <param name="hero">Стопы героини.</param>
        /// <param name="way">Куда она движется, в мире.</param>
        /// <param name="power">0…1. На нуле проход выключен и ничего не стоит.</param>
        /// <param name="clock">Сколько ветра пролетело с начала, см. Flow.</param>
        public void Set(Camera camera, Vector3 hero, Vector3 way, float power, float burst, float clock)
        {
            pass.enabled = camera != null && power > 0.01f;
            if (!pass.enabled) return;
            pass.camera = camera;
            pass.Hero = hero;
            pass.Way = way;
            pass.Power = Mathf.Clamp01(power);
            pass.Burst = Mathf.Clamp01(burst);
            pass.Clock = clock;
        }

        public void Dispose() => pass.Remove();
    }
}
