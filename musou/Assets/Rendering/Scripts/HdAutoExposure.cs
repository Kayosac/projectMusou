using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou.Rendering
{
    /// <summary>Глаз сам привыкает к свету: экспозиция по гистограмме кадра, как Automatic Histogram в HDRP.</summary>
    [Serializable, VolumeComponentMenu("Musou/Автоэкспозиция")]
    public sealed class HdAutoExposure : VolumeComponent
    {
        public BoolParameter enabled = new BoolParameter(false);
        public FloatParameter least = new FloatParameter(-1f), most = new FloatParameter(14f), compensation = new FloatParameter(0f);
        [Tooltip("Какая часть точек считается, от тёмных к светлым, %")] public FloatRangeParameter part = new FloatRangeParameter(new Vector2(40f, 90f), 0f, 100f);
        [Tooltip("Привыкание к светлому и к тёмному, EV в секунду")] public MinFloatParameter toLight = new MinFloatParameter(3f, 0.001f), toDark = new MinFloatParameter(1f, 0.001f);
    }
}
