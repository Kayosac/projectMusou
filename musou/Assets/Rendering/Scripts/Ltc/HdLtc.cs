using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Musou.Rendering
{
    /// <summary>Таблицы LTC: по ним считается свет от больших поверхностей. Сами числа посчитаны Unity для HDRP.</summary>
    internal static partial class HdLtc
    {
        private static Texture2DArray made;

        public static Texture2DArray Get()
        {
            if (made != null) return made;
            made = new Texture2DArray(64, 64, 2, GraphicsFormat.R16G16B16A16_SFloat, TextureCreationFlags.None) { name = "Musou LTC", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            made.SetPixelData(s_LtcMatrixData_BRDF_GGX, 0, 0);
            made.SetPixelData(s_LtcMatrixData_BRDF_Disney, 0, 1);
            made.Apply(false, true);
            return made;
        }

        public static void Drop()
        {
            CoreUtils.Destroy(made);
            made = null;
        }
    }
}
