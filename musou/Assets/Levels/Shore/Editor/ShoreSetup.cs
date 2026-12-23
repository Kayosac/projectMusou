using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace Musou.EditorTools
{
    /// <summary>
    /// Собирает сцену Shore.unity: берёт BasaltBlockout с его героиней, камерой, толпой и светом, убирает оттуда уровень
    /// и ставит генератор берега. Свет меняет на пасмурный в своей копии настроек, BasaltBlockout не трогает.
    /// Один раз запускается сам (пока рядом лежит shore.pending.txt), дальше только из меню Musou/Shore.
    /// </summary>
    public static class ShoreSetup
    {
        private const string Root = "Assets/Levels/Shore";
        private const string ScenePath = Root + "/Shore.unity", LookPath = Root + "/ShoreLook.asset";
        private const string PendingPath = Root + "/Editor/shore.pending.txt";
        private const string SourceScene = "Assets/Scenes/BasaltBlockout.unity", SourceLook = "Assets/Scenes/BasaltBlockout/Settings/BasaltLook.asset";
        private const string WhitePath = "Assets/Scenes/BasaltBlockout/Materials/M_Blockout_White.mat", FontPath = "Assets/Fonts/ChironSungHK/ChironSungHK-Regular.ttf";
        private const string LogPath = "Logs/ShoreSetup.log";
        private const int Pieces = 4;

        private static readonly StringBuilder Report = new StringBuilder();

        [InitializeOnLoadMethod]
        private static void RunOnce()
        {
            if (File.Exists(PendingPath)) EditorApplication.update += WaitAndRun;
        }

        private static void WaitAndRun()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= WaitAndRun;
            if (!File.Exists(PendingPath)) return;
            AssetDatabase.DeleteAsset(PendingPath);
            Build();
        }

        [MenuItem("Musou/Shore/Открыть берег")]
        private static void Open()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Musou/Shore/Собрать сцену заново")]
        private static void Rebuild()
        {
            if (SceneManager.GetSceneByPath(ScenePath).isLoaded)
            {
                Debug.LogWarning("[Shore] Сцена открыта. Откройте любую другую и повторите");
                return;
            }
            AssetDatabase.DeleteAsset(ScenePath);
            Build();
        }

        [MenuItem("Musou/Shore/Собрать сцену заново", true)]
        [MenuItem("Musou/Shore/Открыть берег", true)]
        private static bool NotPlaying() => !EditorApplication.isPlayingOrWillChangePlaymode;

        private static void Build()
        {
            Report.Clear();
            try
            {
                VolumeProfile look = MakeLook();
                if (File.Exists(ScenePath)) Report.AppendLine("scene kept");
                else MakeScene(look);
                AssetDatabase.SaveAssets();
                Report.AppendLine("OK");
                Debug.Log("[Shore] Готово: " + ScenePath);
            }
            catch (Exception e)
            {
                Report.AppendLine("FAILED " + e);
                Debug.LogException(e);
            }
            File.WriteAllText(LogPath, Report.ToString());
        }

        /// <summary>Пасмурный день: ровное серое небо, слабое рассеянное солнце, туман в пустоте.</summary>
        private static VolumeProfile MakeLook()
        {
            var look = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LookPath);
            if (look == null)
            {
                if (!AssetDatabase.CopyAsset(SourceLook, LookPath)) throw new InvalidOperationException("Не скопировалось " + SourceLook);
                look = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LookPath);
            }
            if (look.TryGet(out Exposure exposure)) exposure.fixedExposure.Override(12.75f);
            if (look.TryGet(out GradientSky sky))
            {
                sky.top.Override(new Color(0.5f, 0.54f, 0.58f));
                sky.middle.Override(new Color(0.66f, 0.69f, 0.71f));
                sky.bottom.Override(new Color(0.46f, 0.49f, 0.51f));
                sky.gradientDiffusion.Override(1.2f);
                sky.exposure.Override(13.2f);
            }
            if (look.TryGet(out Fog fog))
            {
                fog.tint.Override(new Color(0.93f, 0.97f, 1f));
                fog.meanFreePath.Override(330f);
                fog.baseHeight.Override(-22f);
                fog.maximumHeight.Override(130f);
                fog.maxFogDistance.Override(3000f);
            }
            if (look.TryGet(out ColorAdjustments color))
            {
                color.saturation.Override(-6f);
                color.contrast.Override(14f);
            }
            foreach (VolumeComponent part in look.components) EditorUtility.SetDirty(part);
            EditorUtility.SetDirty(look);
            Report.AppendLine("look made");
            return look;
        }

        private static void MakeScene(VolumeProfile look)
        {
            if (!AssetDatabase.CopyAsset(SourceScene, ScenePath)) throw new InvalidOperationException("Не скопировалась " + SourceScene);
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                foreach (GameObject extra in scene.GetRootGameObjects().Where(g => g.name == "Level" || g.name == "Enemies" || g.name == "Markers")) UnityEngine.Object.DestroyImmediate(extra);
                GameObject[] roots = scene.GetRootGameObjects();

                foreach (Volume volume in roots.SelectMany(g => g.GetComponentsInChildren<Volume>(true))) volume.sharedProfile = look;
                foreach (MonoBehaviour sky in roots.SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true)).Where(b => b != null && b.GetType().Name == "StaticLightingSky"))
                {
                    var link = new SerializedObject(sky);
                    SerializedProperty profile = link.FindProperty("m_Profile");
                    if (profile == null) continue;
                    profile.objectReferenceValue = look;
                    link.ApplyModifiedPropertiesWithoutUndo();
                }
                foreach (Light sun in roots.SelectMany(g => g.GetComponentsInChildren<Light>(true)).Where(l => l.type == LightType.Directional))
                {
                    sun.intensity = 14000f;
                    sun.color = new Color(0.93f, 0.96f, 1f);
                    sun.transform.rotation = Quaternion.Euler(58f, -38f, 0f);
                    var data = sun.GetComponent<HDAdditionalLightData>();
                    if (data != null) data.angularDiameter = 5f;
                }

                var home = new GameObject("Shore");
                SceneManager.MoveGameObjectToScene(home, scene);
                var marks = new Transform[Pieces];
                for (int i = 0; i < Pieces; i++)
                {
                    marks[i] = new GameObject("EnemySpawn_" + (i + 1)).transform;
                    marks[i].SetParent(home.transform, false);
                }

                EnemyCrowd crowd = roots.Select(g => g.GetComponentInChildren<EnemyCrowd>(true)).First(c => c != null);
                var crowdLink = new SerializedObject(crowd);
                crowdLink.FindProperty("count").intValue = 700;
                crowdLink.FindProperty("birth.nearPlayer").floatValue = 1f;
                crowdLink.FindProperty("cell").floatValue = 0.75f;
                crowdLink.FindProperty("abyss").boolValue = true;
                Fill(crowdLink.FindProperty("spawnPoints"), marks);
                crowdLink.ApplyModifiedPropertiesWithoutUndo();

                var map = new SerializedObject(home.AddComponent<ShoreMap>());
                map.FindProperty("seed").intValue = 3;
                map.FindProperty("source").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(WhitePath);
                map.FindProperty("crowd").objectReferenceValue = crowd;
                map.FindProperty("font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
                Fill(map.FindProperty("marks"), marks);
                map.ApplyModifiedPropertiesWithoutUndo();
                home.AddComponent<ShoreFall>();

                EditorSceneManager.MarkSceneDirty(scene);
                Report.AppendLine("saved=" + EditorSceneManager.SaveScene(scene) + " roots: " + string.Join(", ", scene.GetRootGameObjects().Select(g => g.name)));
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void Fill(SerializedProperty list, Transform[] items)
        {
            list.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }
    }
}
