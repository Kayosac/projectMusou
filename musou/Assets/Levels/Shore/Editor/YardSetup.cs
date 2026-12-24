using System;
using System.IO;
using System.Linq;
using System.Text;
using Musou.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Musou.EditorTools
{
    /// <summary>
    /// Собирает сцену Islands.unity, где все острова стоят по сетке: берёт с берега свет, камеру и героиню, остальное убирает.
    /// Свет тот же, что на берегу, только туман тоньше: иначе острова не рассмотреть целиком.
    /// </summary>
    public static class YardSetup
    {
        private const string Root = "Assets/Levels/Shore", ScenePath = Root + "/Islands.unity", LookPath = Root + "/IslandsLook.asset";
        private const string ShorePath = Root + "/Shore.unity", ShoreLook = Root + "/ShoreLook.asset", LogPath = "Logs/YardSetup.log";
        private const string WhitePath = "Assets/Scenes/BasaltBlockout/Materials/M_Blockout_White.mat", FontPath = "Assets/Fonts/ChironSungHK/ChironSungHK-Regular.ttf";

        [MenuItem("Musou/Shore/Открыть острова по сетке")]
        private static void Open()
        {
            if (!File.Exists(ScenePath)) Make();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
            Frame();
        }

        [MenuItem("Musou/Shore/Открыть острова по сетке", true)]
        private static bool NotPlaying() => !EditorApplication.isPlayingOrWillChangePlaymode;

        /// <summary>Окно Scene сразу смотрит на все острова.</summary>
        private static void Frame()
        {
            SceneView window = SceneView.lastActiveSceneView;
            if (window != null) window.LookAt(new Vector3(0f, 0f, 150f), Quaternion.Euler(38f, 0f, 0f), 330f, false, true);
        }

        /// <summary>Собирает сцену заново. Открытую не трогает.</summary>
        public static string Make()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "идёт Play";
            var report = new StringBuilder();
            try
            {
                if (SceneManager.GetSceneByPath(ScenePath).isLoaded) throw new InvalidOperationException("Сцена открыта, сначала закройте её");
                var look = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LookPath);
                if (look == null)
                {
                    if (!AssetDatabase.CopyAsset(ShoreLook, LookPath)) throw new InvalidOperationException("Не скопировалось " + ShoreLook);
                    look = AssetDatabase.LoadAssetAtPath<VolumeProfile>(LookPath);
                    if (look.TryGet(out HdFog fog)) fog.meanFreePath.Override(2600f);
                    foreach (VolumeComponent part in look.components) EditorUtility.SetDirty(part);
                    EditorUtility.SetDirty(look);
                }
                AssetDatabase.DeleteAsset(ScenePath);
                if (!AssetDatabase.CopyAsset(ShorePath, ScenePath)) throw new InvalidOperationException("Не скопировалась " + ShorePath);
                Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
                try
                {
                    // Остаются только свет, камера и героиня.
                    foreach (GameObject each in scene.GetRootGameObjects())
                    {
                        bool stays = Has<Light>(each) || Has<Volume>(each) || Has<Camera>(each) || Has<PlayerController>(each) || Has<PlayerCamera>(each);
                        report.AppendLine((stays ? "есть  " : "нет   ") + each.name);
                        if (!stays) UnityEngine.Object.DestroyImmediate(each);
                    }
                    GameObject[] roots = scene.GetRootGameObjects();
                    foreach (Volume volume in roots.SelectMany(g => g.GetComponentsInChildren<Volume>(true)))
                        if (volume.sharedProfile == AssetDatabase.LoadAssetAtPath<VolumeProfile>(ShoreLook)) volume.sharedProfile = look;

                    PlayerController hero = roots.Select(g => g.GetComponentInChildren<PlayerController>(true)).First(c => c != null);
                    if (hero.TryGetComponent(out PlayerVitals vitals))
                    {
                        var mortal = new SerializedObject(vitals);
                        mortal.FindProperty("mortal").boolValue = false; // смотреть остров, а не таять на нём
                        mortal.ApplyModifiedPropertiesWithoutUndo();
                    }

                    var home = new GameObject("Площадка");
                    SceneManager.MoveGameObjectToScene(home, scene);
                    var yard = new SerializedObject(home.AddComponent<ShoreYard>());
                    yard.FindProperty("source").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(WhitePath);
                    yard.FindProperty("font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
                    yard.ApplyModifiedPropertiesWithoutUndo();
                    hero.transform.position = new Vector3(0f, 0.05f, 50f);
                    EditorSceneManager.MarkSceneDirty(scene);
                    report.AppendLine("сохранена: " + EditorSceneManager.SaveScene(scene));
                }
                finally
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
                AssetDatabase.SaveAssets();
                report.AppendLine("OK");
            }
            catch (Exception e)
            {
                report.AppendLine("FAILED " + e);
                Debug.LogException(e);
            }
            File.WriteAllText(LogPath, report.ToString());
            return report.ToString();
        }

        /// <summary>Открывает сцену, если в редакторе нечего терять. Для работы без рук.</summary>
        public static string Show()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "идёт Play";
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) return "есть несохранённая сцена: " + SceneManager.GetSceneAt(i).name;
            EditorSceneManager.OpenScene(ScenePath);
            Frame();
            return "открыта";
        }

        private static bool Has<T>(GameObject root) where T : Component => root.GetComponentInChildren<T>(true) != null;
    }
}
