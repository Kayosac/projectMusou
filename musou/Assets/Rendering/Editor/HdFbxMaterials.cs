using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>Материалы, которые Unity делает из FBX, сразу на Musou/HD Lit, а не на URP/Lit: свет в проекте в люксах, чужой шейдер был бы втрое ярче.</summary>
    internal sealed class HdFbxMaterials : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        public override int GetPostprocessOrder() => 100; // после URP

        private void OnPreprocessMaterialDescription(MaterialDescription description, Material material, AnimationClip[] clips) => Move(material);

        /// <summary>Пересаживает материал с URP/Lit на Musou/HD Lit со всеми картинками.</summary>
        internal static bool Move(Material material)
        {
            if (material.shader == null || material.shader.name != "Universal Render Pipeline/Lit") return false;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Rendering/Shaders/HdLit.shader");
            if (shader == null) return false;
            Color colour = material.GetColor("_BaseColor"), glow = material.IsKeywordEnabled("_EMISSION") ? material.GetColor("_EmissionColor") : Color.black;
            float metal = material.GetFloat("_Metallic"), smooth = material.GetFloat("_Smoothness"), bump = material.GetFloat("_BumpScale");
            Texture map = material.GetTexture("_BaseMap"), normal = material.GetTexture("_BumpMap");
            Vector2 scale = material.GetTextureScale("_BaseMap"), offset = material.GetTextureOffset("_BaseMap");
            material.shader = shader;
            material.SetColor("_BaseColor", colour);
            material.SetColor("_EmissiveColor", glow);
            material.SetFloat("_Metallic", metal);
            material.SetFloat("_Smoothness", smooth);
            material.SetFloat("_NormalScale", bump);
            material.SetTexture("_BaseColorMap", map);
            material.SetTextureScale("_BaseColorMap", scale);
            material.SetTextureOffset("_BaseColorMap", offset);
            material.SetTexture("_NormalMap", normal);
            Keys(material);
            return true;
        }

        /// <summary>Ключевые слова по тому, какие картинки стоят. Старые слова HDRP снимаются.</summary>
        internal static void Keys(Material material)
        {
            material.shaderKeywords = null;
            Key(material, "_NORMALMAP", Has(material, "_NormalMap"));
            Key(material, "_MASKMAP", Has(material, "_MaskMap"));
            Key(material, "_EMISSIVE_COLOR_MAP", Has(material, "_EmissiveColorMap"));
            Key(material, "_THICKNESSMAP", Has(material, "_ThicknessMap"));
            Key(material, "_ALPHATEST_ON", material.HasFloat("_AlphaCutoffEnable") && material.GetFloat("_AlphaCutoffEnable") > 0.5f);
            Key(material, "_DOUBLESIDED_ON", material.HasFloat("_DoubleSidedEnable") && material.GetFloat("_DoubleSidedEnable") > 0.5f);
        }

        private static bool Has(Material material, string map) => material.HasTexture(map) && material.GetTexture(map) != null;

        private static void Key(Material material, string word, bool on)
        {
            if (on) material.EnableKeyword(word);
        }
    }
}
