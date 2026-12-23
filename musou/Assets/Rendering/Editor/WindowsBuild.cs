using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>Сборка под Windows, которая рисует в 4K на любом экране. Настройки проекта не меняет. Итог — в Builds/Windows4K.txt.</summary>
    public static class WindowsBuild
    {
        private const string Folder = "Builds/Musou-URP-4K", Exe = Folder + "/Musou.exe", Note = "Builds/Windows4K.txt";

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
            Home();
        }

        /// <summary>Сборка оставляет редактор переключённым на Windows, возвращаем его домой.</summary>
        private static void Home()
        {
            if (Application.platform == RuntimePlatform.OSXEditor) EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX);
        }
    }
}
