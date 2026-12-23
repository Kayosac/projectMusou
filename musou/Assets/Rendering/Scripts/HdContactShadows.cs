using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou.Rendering
{
    /// <summary>Контактные тени: короткие, там, где предмет касается земли. Как Contact Shadows в HDRP.</summary>
    [Serializable, VolumeComponentMenu("Musou/Контактные тени")]
    public sealed class HdContactShadows : VolumeComponent
    {
        public BoolParameter enabled = new BoolParameter(false);
        public ClampedFloatParameter length = new ClampedFloatParameter(0.15f, 0f, 1f), opacity = new ClampedFloatParameter(1f, 0f, 1f), distanceScale = new ClampedFloatParameter(0.5f, 0f, 1f);
        public MinFloatParameter maxDistance = new MinFloatParameter(50f, 0f), minDistance = new MinFloatParameter(0f, 0f), fadeDistance = new MinFloatParameter(5f, 0f), fadeInDistance = new MinFloatParameter(0f, 0f);
        public ClampedFloatParameter bias = new ClampedFloatParameter(0.2f, 0f, 1f), thickness = new ClampedFloatParameter(0.15f, 0.02f, 1f);
        public ClampedIntParameter samples = new ClampedIntParameter(10, 4, 64);
    }
}
