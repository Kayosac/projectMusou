using System;
using System.Collections.Generic;
using System.IO;
using Musou.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Musou.EditorTools
{
    /// <summary>
    /// Железо базы: картинки и модели из Assets/Base/Art превращает в материалы, префаб сцены и записи BaseBook.
    /// Готовые материалы и префаб не трогает, в них правки автора: заново ставит только то, чего нет. Чертежи, которые делают сами файлы, в Docs/Concepts/Base/Pipeline.
    /// </summary>
    internal static class BaseArt
    {
        private const string Folder = "Assets/Base/Art/", ScenePath = Folder + "BaseScene.prefab", Book = "Assets/Base/Resources/BaseBook.asset", LookPath = "Assets/Base/Resources/BaseLook.asset";

        [Serializable] private sealed class Sheet { public Row[] items; }
        [Serializable] private sealed class Row { public string name, @base, mask, normal; public float[] color, glow; public float metal, smooth, tile; }

        [MenuItem("Musou/База/Собрать железо")]
        private static void Menu() => Debug.Log("[Base] " + Build());

        /// <summary>Пересобирает всё с нуля, вместе с материалами, светом и картинкой. Правки автора пропадут.</summary>
        internal static string Fresh()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { Folder + "Materials" })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(guid));
            AssetDatabase.DeleteAsset(ScenePath);
            Look();
            return Build();
        }

        internal static string Build()
        {
            Pictures();
            Dictionary<string, Material> paints = Paints();
            Models(paints);
            if (!File.Exists(ScenePath)) Scene();
            Records();
            AssetDatabase.SaveAssets();
            return $"железо собрано, материалов {paints.Count}";
        }

        private static void Pictures()
        {
            foreach (string path in Directory.GetFiles(Folder + "Textures", "*.png"))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                bool bump = path.EndsWith("_Normal.png"), colour = path.EndsWith("_Base.png");
                TextureImporterType kind = bump ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (importer.textureType == kind && importer.sRGBTexture == colour && importer.npotScale == TextureImporterNPOTScale.None && importer.anisoLevel == 8) continue;
                importer.textureType = kind;
                importer.sRGBTexture = colour;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.maxTextureSize = 4096;
                importer.anisoLevel = 8;
                importer.mipmapEnabled = true;
                importer.alphaIsTransparency = false;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
        }

        private static Texture Picture(string name) => string.IsNullOrEmpty(name) ? null : AssetDatabase.LoadAssetAtPath<Texture>(Folder + "Textures/" + name + ".png");

        private static Dictionary<string, Material> Paints()
        {
            var all = new Dictionary<string, Material>();
            Directory.CreateDirectory(Folder + "Materials");
            foreach (Row row in JsonUtility.FromJson<Sheet>(File.ReadAllText(Folder + "materials.json")).items)
            {
                string path = Folder + "Materials/" + row.name + ".mat";
                var paint = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (paint == null)
                {
                    paint = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Rendering/Shaders/HdLit.shader"));
                    paint.SetColor("_BaseColor", new Color(row.color[0], row.color[1], row.color[2]));
                    paint.SetFloat("_Metallic", row.metal);
                    paint.SetFloat("_Smoothness", Mathf.Min(row.smooth, 0.95f));
                    paint.SetFloat("_MetallicRemapMax", row.metal);
                    paint.SetFloat("_SmoothnessRemapMax", row.smooth);
                    paint.SetFloat("_AORemapMin", 0f);
                    paint.SetTexture("_BaseColorMap", Picture(row.@base));
                    paint.SetTexture("_MaskMap", Picture(row.mask));
                    paint.SetTexture("_NormalMap", Picture(row.normal));
                    // Сами светятся только полосы и огоньки корпуса. Остальным свечение ставит игра.
                    float nits = row.name == "Strip" ? 16000f : row.name.StartsWith("Led") ? 26000f : 0f;
                    paint.SetColor("_EmissiveColor", new Color(row.glow[0], row.glow[1], row.glow[2]).linear * nits);
                    HdFbxMaterials.Keys(paint);
                    paint.enableInstancing = true;
                    AssetDatabase.CreateAsset(paint, path);
                }
                all[row.name] = paint;
            }
            // Голограммы: части чибика различаются только светлотой.
            foreach ((string name, float tone, float solid) in new[] { ("HoloLight", 1f, 0.88f), ("HoloMid", 0.42f, 0.88f), ("HoloDark", 0.12f, 0.9f), ("HoloInk", 0.005f, 0.96f), ("HoloSpark", 1.5f, 0.9f) })
            {
                string path = Folder + "Materials/" + name + ".mat";
                var paint = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (paint == null)
                {
                    paint = new Material(AssetDatabase.LoadAssetAtPath<Shader>(Folder + "Hologram.shader"));
                    paint.SetFloat("_Tone", tone);
                    paint.SetFloat("_Solid", solid);
                    AssetDatabase.CreateAsset(paint, path);
                }
                all[name] = paint;
            }
            return all;
        }

        private static void Models(Dictionary<string, Material> paints)
        {
            foreach (string path in Directory.GetFiles(Folder + "Models", "*.fbx"))
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                importer.importCameras = importer.importLights = importer.importAnimation = importer.importBlendShapes = false;
                importer.animationType = ModelImporterAnimationType.None;
                importer.isReadable = false;
                importer.importNormals = ModelImporterNormals.Import;
                importer.importTangents = ModelImporterTangents.CalculateMikk;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                foreach (KeyValuePair<string, Material> each in paints) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), each.Key), each.Value);
                importer.SaveAndReimport();
            }
        }

        private static GameObject Model(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Models/" + name + ".fbx");

        /// <summary>Корпус, свет и картинка одним префабом. Дальше его правит автор.</summary>
        private static void Scene()
        {
            var root = new GameObject("BaseScene");
            var shell = (GameObject)PrefabUtility.InstantiatePrefab(Model("Case"), root.transform);
            shell.name = "Корпус";
            Area(root, "Холодный сзади", new Vector3(3f, 7f, 7f), Vector3.zero, new Vector2(9f, 1.2f), new Color(0.82f, 0.93f, 1f), 9500000f, true);
            Area(root, "Тёплый слева", new Vector3(-7f, 7.5f, -3.5f), new Vector3(-0.5f, 0f, 0f), new Vector2(3f, 3f), new Color(1f, 0.84f, 0.68f), 7500000f, true);
            Area(root, "Бирюзовый справа", new Vector3(8.5f, 5f, -1f), new Vector3(1f, 0f, 0f), new Vector2(0.6f, 6f), new Color(0.45f, 0.92f, 0.85f), 3500000f, false);
            var look = new GameObject("Картинка").AddComponent<Volume>();
            look.transform.SetParent(root.transform, false);
            look.isGlobal = true;
            look.priority = 100f;
            look.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LookPath);
            PrefabUtility.SaveAsPrefabAsset(root, ScenePath);
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static void Area(GameObject root, string name, Vector3 at, Vector3 to, Vector2 size, Color colour, float lumens, bool shadows)
        {
            var light = new GameObject(name).AddComponent<HdAreaLight>();
            light.transform.SetParent(root.transform, false);
            light.transform.localPosition = at;
            light.transform.localRotation = Quaternion.LookRotation(to - at);
            (light.size, light.colour, light.lumens, light.range, light.shadows) = (size, colour, lumens, 45f, shadows);
        }

        private static void Records()
        {
            var book = AssetDatabase.LoadAssetAtPath<BaseBook>(Book);
            book.scene = AssetDatabase.LoadAssetAtPath<GameObject>(ScenePath);
            foreach (BaseBook.Board board in book.boards) if (board.model == null) board.model = Model("Board_" + board.id);
            foreach (BaseBook.Module module in book.modules)
            {
                if (module.model == null) module.model = Model("Module_" + module.id);
                if (module.resident == null) module.resident = Model("Chibi_" + module.id);
            }
            EditorUtility.SetDirty(book);
        }

        /// <summary>Картинка базы: профиль берега без тумана и пасмурного неба, тёмная, со свечением.</summary>
        internal static string Look()
        {
            if (!File.Exists(LookPath)) AssetDatabase.CopyAsset("Assets/Levels/Shore/ShoreLook.asset", LookPath);
            var look = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LookPath);
            if (look.TryGet(out HdSky sky))
            {
                sky.top.Override(new Color(0.34f, 0.42f, 0.55f));
                sky.middle.Override(new Color(0.12f, 0.16f, 0.22f));
                sky.bottom.Override(new Color(0.03f, 0.035f, 0.045f));
                sky.exposure.Override(12f);
            }
            if (look.TryGet(out HdFog fog)) fog.enabled.Override(false);
            if (look.TryGet(out WhiteBalance white))
            {
                white.temperature.Override(0f);
                white.tint.Override(0f);
            }
            if (look.TryGet(out ColorAdjustments tones))
            {
                tones.postExposure.Override(0.35f);
                tones.contrast.Override(12f);
                tones.saturation.Override(4f);
            }
            if (look.TryGet(out Bloom bloom))
            {
                bloom.intensity.Override(0.16f);
                bloom.scatter.Override(0.68f);
            }
            if (!look.TryGet(out Vignette dark))
            {
                dark = look.Add<Vignette>();
                AssetDatabase.AddObjectToAsset(dark, look);
            }
            dark.intensity.Override(0.32f);
            dark.smoothness.Override(0.5f);
            foreach (VolumeComponent part in look.components)
            {
                if (part.GetType().Name == "ScreenSpaceAmbientOcclusionVolumeOverride")
                {
                    var raw = new SerializedObject(part);
                    raw.FindProperty("m_Radius.m_Value").floatValue = 0.35f;
                    raw.FindProperty("m_Intensity.m_Value").floatValue = 1.6f;
                    raw.ApplyModifiedPropertiesWithoutUndo();
                }
                EditorUtility.SetDirty(part);
            }
            EditorUtility.SetDirty(look);
            AssetDatabase.SaveAssets();
            return "готов";
        }
    }
}
