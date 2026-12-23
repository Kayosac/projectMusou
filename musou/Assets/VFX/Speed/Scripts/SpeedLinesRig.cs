using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Musou
{
    /// <summary>Ветер скорости на одной камере. Одинаково работает в игре и в предпросмотре редактора.</summary>
    public sealed class SpeedLinesRig : IDisposable
    {
        private readonly GameObject host;
        private readonly CustomPassVolume volume;
        private readonly SpeedLinesPass pass;

        public SpeedLinesRig(SpeedLinesLook look)
        {
            host = new GameObject("Ветер скорости") { hideFlags = Application.isPlaying ? HideFlags.None : HideFlags.HideAndDontSave };
            // Именно том, а не глобальный проход: про глобальный HDRP в релизной сборке забывает и рисует сразу на экран.
            volume = host.AddComponent<CustomPassVolume>();
            volume.isGlobal = true;
            volume.injectionPoint = CustomPassInjectionPoint.AfterPostProcess;
            pass = volume.AddPassOfType<SpeedLinesPass>();
            pass.name = "Speed Lines";
            pass.targetColorBuffer = CustomPass.TargetBuffer.Camera;
            pass.targetDepthBuffer = CustomPass.TargetBuffer.None;
            pass.enabled = false;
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
            if (volume.targetCamera != camera) volume.targetCamera = camera;
            pass.Hero = hero;
            pass.Way = way;
            pass.Power = Mathf.Clamp01(power);
            pass.Burst = Mathf.Clamp01(burst);
            pass.Clock = clock;
        }

        public void Dispose()
        {
            if (host != null) CoreUtils.Destroy(host);
        }
    }
}
