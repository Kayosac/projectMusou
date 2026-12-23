using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou.Rendering
{
    /// <summary>Туман по высоте и объёмный. Имена и числа как у Fog в HDRP.</summary>
    [Serializable, VolumeComponentMenu("Musou/Туман")]
    public sealed class HdFog : VolumeComponent
    {
        public BoolParameter enabled = new BoolParameter(false);
        [Tooltip("Цвет берётся у неба, tint его подкрашивает. Выключить — туман будет цвета tint")] public BoolParameter skyColour = new BoolParameter(true);
        public ColorParameter tint = new ColorParameter(Color.white, true, false, true);
        [Tooltip("Через сколько метров видно треть")] public MinFloatParameter meanFreePath = new MinFloatParameter(400f, 1f);
        [Tooltip("Ниже этого туман ровный")] public FloatParameter baseHeight = new FloatParameter(0f);
        [Tooltip("К этой высоте почти кончается")] public FloatParameter maximumHeight = new FloatParameter(50f);
        public MinFloatParameter maxDistance = new MinFloatParameter(5000f, 0f);
        [Tooltip("Небо в тумане: размытие вдали")] public ClampedFloatParameter skyBlur = new ClampedFloatParameter(0.5f, 0f, 1f);
        public MinFloatParameter skyNear = new MinFloatParameter(0f, 0f), skyFar = new MinFloatParameter(1000f, 0f);

        [Header("Объёмный: лучи солнца и свет ламп")]
        public BoolParameter volumetric = new BoolParameter(false);
        [Tooltip("Сколько света рассеивает")] public ColorParameter albedo = new ColorParameter(Color.white, false, false, true);
        [Tooltip("1 — светится вокруг солнца, 0 — ровно во все стороны")] public ClampedFloatParameter anisotropy = new ClampedFloatParameter(0f, -0.95f, 0.95f);
        [Tooltip("До скольких метров от камеры")] public MinFloatParameter depth = new MinFloatParameter(64f, 1f);
        [Tooltip("Клетка сетки, точек экрана")] public ClampedIntParameter cell = new ClampedIntParameter(12, 4, 32);
        public ClampedIntParameter slices = new ClampedIntParameter(64, 16, 128);
        [Tooltip("Сколько берётся с прошлых кадров: больше — ровнее, но тянется")] public ClampedFloatParameter smooth = new ClampedFloatParameter(0.9f, 0f, 0.97f);
        [Tooltip("Лампы тоже светят в тумане")] public BoolParameter lamps = new BoolParameter(true);
    }
}
