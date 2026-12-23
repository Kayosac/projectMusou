using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou.EditorTools
{
    /// <summary>
    /// Собирает EnemyCrowd.prefab и ставит его в сцену. Точками появления берёт объекты с именами EnemySpawn…
    /// Один раз запускается сам (пока рядом лежит crowd.pending.txt), дальше только из меню Musou/Enemy.
    /// Готовый префаб и уже стоящую толпу не трогает: цифры крутить в них самих.
    /// </summary>
    public static class EnemyCrowdSetup
    {
        private const string PrefabPath = "Assets/Characters/Enemy/EnemyCrowd.prefab";
        private const string PendingPath = "Assets/Characters/Enemy/Editor/crowd.pending.txt";
        private const string ScenePath = "Assets/Scenes/BasaltBlockout.unity";
        private const string LogPath = "Logs/EnemyCrowdSetup.log";
        private const string FontPath = "Assets/Fonts/ChironSungHK/ChironSungHK-Regular.ttf";
        private const string SpawnName = "EnemySpawn";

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
            Run(() => InstallInto(ScenePath));
        }

        [MenuItem("Musou/Enemy/Поставить толпу в открытую сцену")]
        private static void InstallIntoActiveScene()
        {
            Run(() =>
            {
                Scene scene = SceneManager.GetActiveScene();
                if (Install(scene)) EditorSceneManager.MarkSceneDirty(scene);
            });
        }

        [MenuItem("Musou/Enemy/Поставить толпу в открытую сцену", true)]
        private static bool CanInstall() => !EditorApplication.isPlayingOrWillChangePlaymode;

        private static void Run(Action action)
        {
            Report.Clear();
            try
            {
                action();
                Log("OK");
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

        private static GameObject LoadOrBuildPrefab()
        {
            var ready = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (ready != null) return ready;

            var bake = AssetDatabase.LoadAssetAtPath<EnemyCrowdBake>(EnemyCrowdBaker.BakePath);
            if (bake == null) bake = EnemyCrowdBaker.Bake();
            if (bake == null) throw new InvalidOperationException("Толпа не запеклась, подробности в Logs/EnemyCrowdBake.log");
            var root = new GameObject("EnemyCrowd");
            try
            {
                var crowd = new SerializedObject(root.AddComponent<EnemyCrowd>());
                crowd.FindProperty("enemyPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyCrowdBaker.PrefabPath);
                crowd.FindProperty("bake").objectReferenceValue = bake;
                crowd.ApplyModifiedPropertiesWithoutUndo();
                var hud = new SerializedObject(root.AddComponent<EnemyCrowdHud>());
                hud.FindProperty("font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
                hud.ApplyModifiedPropertiesWithoutUndo();
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Log("prefab created");
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void InstallInto(string path)
        {
            Scene scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                bool hadEdits = scene.isDirty;
                if (!Install(scene)) return;
                EditorSceneManager.MarkSceneDirty(scene);
                // Чужие несохранённые правки сами не сохраняем: это решает автор.
                if (hadEdits) Log(path + ": в сцене были несохранённые правки, сохраните её сами (Ctrl+S)");
                else Log(path + ": saved=" + EditorSceneManager.SaveScene(scene));
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <returns>false — толпа в сцене уже стоит, ничего не менялось.</returns>
        private static bool Install(Scene scene)
        {
            GameObject prefab = LoadOrBuildPrefab();
            GameObject[] roots = scene.GetRootGameObjects();
            if (roots.Any(g => g.GetComponentInChildren<EnemyCrowd>(true) != null))
            {
                Log(scene.name + ": crowd kept");
                return false;
            }

            Transform[] points = roots.SelectMany(g => g.GetComponentsInChildren<Transform>()).Where(t => t.name.StartsWith(SpawnName)).ToArray();
            var crowd = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).GetComponent<EnemyCrowd>();
            var link = new SerializedObject(crowd);
            SerializedProperty list = link.FindProperty("spawnPoints");
            list.arraySize = points.Length;
            for (int i = 0; i < points.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
            link.ApplyModifiedPropertiesWithoutUndo();
            Log(scene.name + ": crowd installed, " + points.Length + " spawn points: " + string.Join(", ", points.Select(p => p.name)));
            return true;
        }
    }
}
