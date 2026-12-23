using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou.Rendering
{
    /// <summary>Как свет расходится в коже. Четыре профиля, материал выбирает свой номером. Как Diffusion Profile в HDRP.</summary>
    [Serializable, VolumeComponentMenu("Musou/Кожа")]
    public sealed class HdSkin : VolumeComponent
    {
        public BoolParameter enabled = new BoolParameter(false);
        [Tooltip("Как далеко уходит каждый цвет, мм")] public Vector3Parameter first = new Vector3Parameter(new Vector3(4.8f, 1.7f, 1.0f)), second = new Vector3Parameter(new Vector3(3f, 3f, 3f)), third = new Vector3Parameter(Vector3.one), fourth = new Vector3Parameter(Vector3.one);
        [Tooltip("Метров в единице сцены")] public MinFloatParameter metres = new MinFloatParameter(1f, 0.001f);
        public ClampedIntParameter samples = new ClampedIntParameter(24, 8, 32);
    }
}
