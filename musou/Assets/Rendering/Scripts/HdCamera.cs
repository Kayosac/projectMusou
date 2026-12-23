using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Musou.Rendering
{
    /// <summary>Временная камера с настройками другой: сглаживание, слои профилей, постобработка.</summary>
    public static class HdCamera
    {
        public static UniversalAdditionalCameraData Copy(Camera from, Camera to)
        {
            UniversalAdditionalCameraData own = to.GetUniversalAdditionalCameraData();
            own.renderPostProcessing = true;
            if (from == null) return own;
            UniversalAdditionalCameraData main = from.GetUniversalAdditionalCameraData();
            own.antialiasing = main.antialiasing;
            own.antialiasingQuality = main.antialiasingQuality;
            own.dithering = main.dithering;
            own.renderPostProcessing = main.renderPostProcessing;
            own.renderShadows = main.renderShadows;
            own.volumeLayerMask = main.volumeLayerMask;
            own.volumeTrigger = main.volumeTrigger;
            return own;
        }
    }
}
