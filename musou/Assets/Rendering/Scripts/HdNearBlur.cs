using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou.Rendering
{
    /// <summary>Размытие вблизи камеры, когда героиня целится. Дальше ничего не размывает.</summary>
    [Serializable, VolumeComponentMenu("Musou/Размытие вблизи")]
    public sealed class HdNearBlur : VolumeComponent
    {
        [Tooltip("Радиус, точек экрана высотой 1080")] public MinFloatParameter blur = new MinFloatParameter(0f, 0f);
        public MinFloatParameter from = new MinFloatParameter(0.4f, 0f), to = new MinFloatParameter(2f, 0f);
        public ClampedIntParameter samples = new ClampedIntParameter(24, 7, 32);
    }
}
