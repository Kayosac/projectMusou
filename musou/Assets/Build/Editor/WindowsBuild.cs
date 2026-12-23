using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>Сборка под Windows, которая рисует в 4K на любом экране, с синими врагами. Настройки проекта и саму игру не меняет. Итог — в Builds/Windows4K.txt.</summary>
    public static class WindowsBuild
    {
        private const string Folder = "Builds/Musou-HDRP-4K", Exe = Folder + "/Musou.exe", Note = "Builds/Windows4K.txt", Blue = "Assets/Characters/Enemy/Crowd/Crowd_Enemy.asset";

        [MenuItem("Musou/Собрать под Windows 4K", priority = -100)]
        public static void Run()
        {
            Directory.CreateDirectory(Folder);
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
            {
                File.WriteAllText(Note, "нет модуля Windows Build Support (Mono) для " + Application.unityVersion);
                Debug.LogError("[Musou] Нет модуля Windows Build Support (Mono) для " + Application.unityVersion + ": Unity Hub → Installs → Add modules");
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                Debug.LogError("[Musou] Сначала останови игру");
                return;
            }
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            // Синим кадры для дальней толпы сейчас не запечены: в игре их доля 0. Печём только на время сборки, потом файл возвращается прежним.
            byte[] kept = File.ReadAllBytes(Blue);
            try
            {
                BakeBlue();
                Build();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                File.WriteAllBytes(Blue, kept);
                AssetDatabase.ImportAsset(Blue, ImportAssetOptions.ForceUpdate);
            }
        }

        private static void BakeBlue()
        {
            MethodInfo bake = typeof(EnemyCrowdBaker).GetMethod("Bake", BindingFlags.NonPublic | BindingFlags.Static, null,
                new[] { typeof(GameObject), typeof(bool), typeof(EnemyCrowdBake), typeof(bool).MakeByRefType() }, null);
            var shared = AssetDatabase.LoadAssetAtPath<EnemyCrowdBake>(EnemyCrowdBaker.BakePath);
            // true в конце: общие данные толпы уже есть, их не трогаем.
            bake.Invoke(null, new object[] { AssetDatabase.LoadAssetAtPath<GameObject>(EnemyCrowdBaker.PrefabPath), true, shared, true });
        }

        private static void Build()
        {
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Levels/Shore/Shore.unity" },
                locationPathName = Exe,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.CompressWithLz4,
                extraScriptingDefines = new[] { "MUSOU_4K" },
            });
            BuildSummary sum = report.summary;
            File.WriteAllText(Note, (File.Exists(Exe) ? sum.result.ToString() : "файла нет, если модуль Windows только что поставлен, перезапусти Unity") + ", ошибок " + sum.totalErrors + ", " + sum.totalTime + ", " + sum.totalSize / 1048576 + " МБ");
            Debug.Log("[Musou] Сборка под Windows: " + File.ReadAllText(Note));
        }
    }
}
