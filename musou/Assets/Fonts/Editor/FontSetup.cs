using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Musou.EditorTools
{
    /// <summary>
    /// Готовит TextMeshPro: импортирует TMP Essentials, если их нет, и собирает динамические ассеты из Chiron Sung HK.
    /// Один раз запускается сам (пока рядом лежит setup.pending.txt), дальше только из меню Musou/Fonts.
    /// Уже собранные ассеты не пересоздаёт, только убирает лишний кернинг. Чтобы пересобрать, удали нужный «... SDF.asset» и запусти меню.
    /// </summary>
    public static class FontSetup
    {
        private const string FontFolder = "Assets/Fonts/ChironSungHK/";
        private const string RegularName = "ChironSungHK-Regular";
        private const string BlackName = "ChironSungHK-Black";
        private const string SettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        private const string PendingPath = "Assets/Fonts/Editor/setup.pending.txt";
        private const string LogPath = "Logs/FontSetup.log";
        private const string ShaderName = "TextMeshPro/Distance Field";
        private const double ImportTimeout = 180;

        private const int SamplingSize = 90;
        private const int Padding = 9;
        private const int AtlasSize = 2048;
        private const int BoldSlot = 7; // вес 700 в таблице начертаний, его берёт тег <b>

        private const string ExtraCyrillic = "ҐґҒғҚқҢңҮүҰұҺһӘәӨө";
        private const string Signs = "–—‘’‚“”„†•…‰‹›€₸₽№™−×÷∞←↑→↓★☆●○■□▲△▼▽◆◇♥♪✓";

        private static readonly StringBuilder Report = new StringBuilder();
        private static double importStarted = -1;

        [InitializeOnLoadMethod]
        private static void RunOnce()
        {
            if (File.Exists(PendingPath)) EditorApplication.update += WaitAndRun;
        }

        [MenuItem("Musou/Fonts/Собрать шрифты TextMeshPro")]
        private static void RunFromMenu()
        {
            importStarted = -1;
            EditorApplication.update -= WaitAndRun;
            EditorApplication.update += WaitAndRun;
        }

        private static void WaitAndRun()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;

            // Essentials импортируются не сразу, поэтому ждём, пока появятся настройки и шейдер.
            if (!EssentialsReady())
            {
                if (importStarted < 0)
                {
                    importStarted = EditorApplication.timeSinceStartup;
                    TMP_PackageResourceImporter.ImportResources(true, false, false);
                    return;
                }
                if (EditorApplication.timeSinceStartup - importStarted < ImportTimeout) return;
            }

            EditorApplication.update -= WaitAndRun;
            if (File.Exists(PendingPath)) AssetDatabase.DeleteAsset(PendingPath);
            Build();
        }

        private static bool EssentialsReady()
        {
            return AssetDatabase.LoadAssetAtPath<TMP_Settings>(SettingsPath) != null && Shader.Find(ShaderName) != null;
        }

        private static void Build()
        {
            Report.Clear();
            try
            {
                if (!EssentialsReady()) throw new InvalidOperationException("TMP Essentials не импортировались");
                Log("essentials ready");

                TMP_FontAsset black = LoadOrCreate(BlackName);
                TMP_FontAsset regular = LoadOrCreate(RegularName);
                TrimKerning(black);
                TrimKerning(regular);

                // Тег <b> берёт настоящий Black, а не утолщённый Regular.
                if (regular.fontWeightTable[BoldSlot].regularTypeface == null)
                {
                    regular.fontWeightTable[BoldSlot].regularTypeface = black;
                    EditorUtility.SetDirty(regular);
                    Log("bold linked");
                }

                var settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>(SettingsPath);
                var serialized = new SerializedObject(settings);
                serialized.FindProperty("m_defaultFontAsset").objectReferenceValue = regular;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Log("default font: " + regular.name);

                AssetDatabase.SaveAssetIfDirty(black);
                AssetDatabase.SaveAssetIfDirty(regular);
                AssetDatabase.SaveAssetIfDirty(settings);
                Log("OK");
                Debug.Log("[Fonts] Готово: " + FontFolder);
            }
            catch (Exception e)
            {
                Log("FAILED " + e);
                Debug.LogException(e);
            }
            finally
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllText(LogPath, Report.ToString());
            }
        }

        private static void Log(string line) => Report.AppendLine(line);

        private static TMP_FontAsset LoadOrCreate(string fontName)
        {
            string assetPath = FontFolder + fontName + " SDF.asset";
            var ready = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (ready != null)
            {
                Log(fontName + ": kept");
                return ready;
            }

            string fontPath = FontFolder + fontName + ".ttf";
            var font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            if (font == null) throw new FileNotFoundException("Нет файла шрифта", fontPath);

            TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(font, SamplingSize, Padding, GlyphRenderMode.SDFAA, AtlasSize, AtlasSize);
            if (asset == null) throw new InvalidOperationException("TextMeshPro не прочитал " + fontPath);

            asset.name = fontName + " SDF";
            asset.creationSettings = new FontAssetCreationSettings
            {
                sourceFontFileGUID = AssetDatabase.AssetPathToGUID(fontPath),
                pointSize = SamplingSize,
                padding = Padding,
                paddingMode = 2,
                atlasWidth = AtlasSize,
                atlasHeight = AtlasSize,
                characterSetSelectionMode = 7,
                characterSequence = string.Empty,
                renderMode = (int)GlyphRenderMode.SDFAA
            };

            // Полный шейдер вместо мобильного: в нём есть обводка, свечение и объём.
            asset.material.shader = Shader.Find(ShaderName);
            asset.material.name = fontName + " Material";
            asset.atlasTexture.name = fontName + " Atlas";

            AssetDatabase.CreateAsset(asset, assetPath);
            AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
            AssetDatabase.AddObjectToAsset(asset.material, asset);

            // Базовые буквы остаются в сборке, а не рисуются заново при первом показе текста.
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            asset.TryAddCharacters(BaseCharacters(), out string missing, true);
            EditorUtility.SetDirty(asset);
            Log(fontName + ": created, characters=" + asset.characterTable.Count + " atlases=" + asset.atlasTextures.Length
                + " missing=" + (string.IsNullOrEmpty(missing) ? "-" : missing));
            return asset;
        }

        /// <summary>
        /// В шрифте больше ста тысяч пар кернинга, с ними ассет весит 60 МБ и дольше грузится.
        /// Оставляем пары между основными буквами: английский, русский, украинский, казахский и знаки.
        /// </summary>
        private static void TrimKerning(TMP_FontAsset asset)
        {
            string characters = KerningCharacters();
            var glyphs = new HashSet<uint>();
            foreach (TMP_Character character in asset.characterTable)
                if (character.unicode <= char.MaxValue && characters.IndexOf((char)character.unicode) >= 0)
                    glyphs.Add(character.glyphIndex);

            List<GlyphPairAdjustmentRecord> pairs = asset.fontFeatureTable.glyphPairAdjustmentRecords;
            int before = pairs.Count;
            pairs.RemoveAll(pair => !glyphs.Contains(pair.firstAdjustmentRecord.glyphIndex) || !glyphs.Contains(pair.secondAdjustmentRecord.glyphIndex));
            Log(asset.name + ": kerning pairs " + before + " -> " + pairs.Count);
            if (pairs.Count == before) return;
            asset.ReadFontAssetDefinition();
            EditorUtility.SetDirty(asset);
        }

        private static string KerningCharacters()
        {
            var text = new StringBuilder();
            AddRange(text, 0x0020, 0x007E);
            AddRange(text, 0x0410, 0x044F);
            return text.Append("ЁёІіЇїЄє«»–—…‘’‚“”„").Append(ExtraCyrillic).ToString();
        }

        /// <summary>Латиница всей Европы, кириллица с украинской и казахской, знаки. Остальное добавится само при показе.</summary>
        private static string BaseCharacters()
        {
            var text = new StringBuilder();
            AddRange(text, 0x0020, 0x007E);
            AddRange(text, 0x00A0, 0x00FF);
            AddRange(text, 0x0100, 0x017F);
            AddRange(text, 0x0218, 0x021B);
            AddRange(text, 0x0400, 0x045F);
            text.Append(ExtraCyrillic).Append(Signs);
            return text.ToString();
        }

        private static void AddRange(StringBuilder text, int first, int last)
        {
            for (int code = first; code <= last; code++) text.Append((char)code);
        }
    }
}
