using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>Свет дня для рисованных эффектов: сколько его падает на ровный белый пол. Общий для пыли и огня.</summary>
    public static class DayLight
    {
        private static readonly Vector3[] Up = { Vector3.up };
        private static readonly Color[] Seen = new Color[1];

        /// <summary>Свет неба. HDRP каждый кадр кладёт его в RenderSettings. По одному солнцу эффекты в пасмурной сцене чернеют.</summary>
        public static Vector4 Sky()
        {
            RenderSettings.ambientProbe.Evaluate(Up, Seen);
            return new Vector4(Mathf.Max(Seen[0].r, 0f), Mathf.Max(Seen[0].g, 0f), Mathf.Max(Seen[0].b, 0f), 0f);
        }

        /// <summary>Прямой свет солнца.</summary>
        public static Vector4 Beam(Light sun)
        {
            if (sun == null) return Vector4.zero;
            return sun.color.linear * (sun.intensity * Mathf.Clamp01(-sun.transform.forward.y) / Mathf.PI);
        }
    }
}
