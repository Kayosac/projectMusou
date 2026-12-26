using UnityEditor;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>Слои рисунков на карточках это числа, а не цвет: без sRGB, с мелкими копиями, без подгонки размера.</summary>
    public sealed class CardLayers : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Combat/Resources/Cards/")) return;
            var importer = (TextureImporter)assetImporter;
            bool signs = assetPath.EndsWith("/Signs.png");
            importer.textureType = signs ? TextureImporterType.SingleChannel : TextureImporterType.Default;
            if (signs)
            {
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
                importer.SetTextureSettings(settings);
            }
            importer.sRGBTexture = false;
            importer.alphaIsTransparency = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
