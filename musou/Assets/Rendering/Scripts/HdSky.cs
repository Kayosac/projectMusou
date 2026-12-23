using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou.Rendering
{
    public enum HdSkyKind
    {
        Gradient,
        Atmosphere,
    }

    [Serializable]
    public sealed class HdSkyKindParameter : VolumeParameter<HdSkyKind>
    {
        public HdSkyKindParameter(HdSkyKind value) : base(value) { }
    }

    /// <summary>Небо. Те же ручки, что у Gradient Sky и Physically Based Sky в HDRP. От него же свет в тенях, отражения и цвет тумана.</summary>
    [Serializable, VolumeComponentMenu("Musou/Небо")]
    public sealed class HdSky : VolumeComponent
    {
        public HdSkyKindParameter kind = new HdSkyKindParameter(HdSkyKind.Gradient);
        public ColorParameter top = new ColorParameter(Color.blue, true, false, true), middle = new ColorParameter(new Color(0.3f, 0.7f, 1f), true, false, true), bottom = new ColorParameter(Color.white, true, false, true);
        [Tooltip("Резкость перехода")] public MinFloatParameter diffusion = new MinFloatParameter(1f, 0f);
        [Tooltip("Яркость, EV")] public FloatParameter exposure = new FloatParameter(0f);
        [Tooltip("Атмосфера: цвет земли под горизонтом")] public ColorParameter ground = new ColorParameter(new Color(0.12f, 0.1f, 0.09f), false, false, true);
        [Tooltip("Атмосфера: сколько дымки")] public MinFloatParameter haze = new MinFloatParameter(1f, 0f);
        [Tooltip("Атмосфера: дымка светится вокруг солнца")] public ClampedFloatParameter glow = new ClampedFloatParameter(0.8f, 0f, 0.95f);
        [Tooltip("Рисовать диск солнца")] public BoolParameter disk = new BoolParameter(false);
    }
}
