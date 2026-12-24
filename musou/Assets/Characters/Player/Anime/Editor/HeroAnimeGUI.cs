using UnityEditor;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>Skin material inspector. Per-material properties on top, shared settings of all skins from Resources/HeroAnime.asset below.</summary>
    public sealed class HeroAnimeGUI : ShaderGUI
    {
        private const string BookPath = "Assets/Characters/Player/Anime/Resources/HeroAnime.asset";
        private static readonly string[] Kinds = { "Body", "Face", "Hair", "Prop" };
        private Editor knobs;

        public override void OnGUI(MaterialEditor editor, MaterialProperty[] properties)
        {
            MaterialProperty Find(string name) => FindProperty(name, properties);

            EditorGUILayout.LabelField("This Material Only", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            MaterialProperty map = Find("_BaseColorMap"), mask = Find("_MaskMap"), normal = Find("_NormalMap");
            editor.TexturePropertySingleLine(new GUIContent("Base Map"), map, Find("_BaseColor"));
            editor.TexturePropertySingleLine(new GUIContent("Mask Map", "Red: metallic, green: occlusion, alpha: smoothness. Same as in HD Lit"), mask);
            if (mask.textureValue == null)
            {
                editor.ShaderProperty(Find("_Metallic"), "Metallic");
                editor.ShaderProperty(Find("_Smoothness"), "Smoothness");
            }
            editor.ShaderProperty(Find("_RoughShift"), new GUIContent("Roughness Offset", "Added to the roughness from the mask map. Right: more matte, left: smoother with sharper highlights"));
            editor.TexturePropertySingleLine(new GUIContent("Normal Map"), normal, normal.textureValue != null ? Find("_NormalScale") : null);
            editor.ShaderProperty(Find("_LineShare"), new GUIContent("Outline Width", "Multiplier of the shared value"));
            editor.ShaderProperty(Find("_RimShare"), new GUIContent("Rim Light", "Multiplier of the shared value"));
            MaterialProperty kind = Find("_Kind"), holes = Find("_AlphaCutoffEnable");
            kind.floatValue = EditorGUILayout.Popup(new GUIContent("Fallback Surface Type", "Only used when the skin form is not baked. Normally face, hair and body are detected automatically"), (int)kind.floatValue, System.Array.ConvertAll(Kinds, k => new GUIContent(k)));
            editor.ShaderProperty(holes, "Alpha Clipping");
            if (holes.floatValue > 0.5f) editor.ShaderProperty(Find("_AlphaCutoff"), "Alpha Cutoff");
            editor.ShaderProperty(Find("_CullMode"), "Cull");
            if (EditorGUI.EndChangeCheck())
                foreach (Object target in editor.targets) HeroAnimeBaker.Keys((Material)target);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("All Skins", EditorStyles.boldLabel);
            var book = AssetDatabase.LoadAssetAtPath<HeroAnime>(BookPath);
            if (book == null) return;
            Editor.CreateCachedEditor(book, null, ref knobs);
            knobs.OnInspectorGUI();
        }

        public override void OnClosed(Material material) => Object.DestroyImmediate(knobs);

        public override void AssignNewShaderToMaterial(Material material, Shader old, Shader fresh)
        {
            base.AssignNewShaderToMaterial(material, old, fresh);
            HeroAnimeBaker.Keys(material);
            material.SetShaderPassEnabled("MotionVectors", true);
        }

        [MenuItem("Musou/Player/Hero Look")]
        private static void Open()
        {
            Object book = AssetDatabase.LoadAssetAtPath<HeroAnime>(BookPath);
            Selection.activeObject = book;
            EditorGUIUtility.PingObject(book);
        }
    }

    /// <summary>Inspector of the asset itself: sliders and reset to defaults.</summary>
    [CustomEditor(typeof(HeroAnime))]
    internal sealed class HeroAnimeEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            if (GUILayout.Button("Reset to Defaults"))
            {
                Undo.RecordObject(target, "Reset Hero Look");
                var fresh = CreateInstance<HeroAnime>();
                string name = target.name;
                EditorUtility.CopySerialized(fresh, target);
                target.name = name;
                DestroyImmediate(fresh);
                EditorUtility.SetDirty(target);
            }
            DrawDefaultInspector();
        }
    }
}
