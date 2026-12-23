using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Musou.EditorTools
{
    /// <summary>
    /// Снимает ветер скорости настоящим HDRP в открытой сцене и кладёт кадры в Logs/SpeedLines. Игру не запускает, сцену не меняет.
    /// Запускается сам, пока рядом лежит setup.pending.txt, дальше только из меню Musou/Speed.
    /// </summary>
    public static class SpeedLinesShots
    {
        public const string LookPath = "Assets/VFX/Speed/Resources/SpeedLines.asset";
        private const string PendingPath = "Assets/VFX/Speed/Editor/setup.pending.txt";
        private const string Folder = "Logs/SpeedLines";
        private const int Settle = 4; // HDRP нужны несколько кадров на экспозицию

        private static IEnumerator<object> work;
        private static SpeedLinesRig rig;
        private static GameObject host;
        private static RenderTexture target;
        private static StringBuilder log;

        [InitializeOnLoadMethod]
        private static void RunOnce()
        {
            if (File.Exists(PendingPath)) EditorApplication.update += WaitAndRun;
        }

        /// <summary>Файл-просьба появился без пересборки скриптов — замечаем и так.</summary>
        private sealed class Watch : AssetPostprocessor
        {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
            {
                if (!imported.Contains(PendingPath)) return;
                EditorApplication.update -= WaitAndRun;
                EditorApplication.update += WaitAndRun;
            }
        }

        private static void WaitAndRun()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= WaitAndRun;
            if (!File.Exists(PendingPath)) return;
            AssetDatabase.DeleteAsset(PendingPath);
            Take();
        }

        [MenuItem("Musou/Speed/Снять кадры в Logs")]
        private static void Take()
        {
            if (work != null) return;
            Directory.CreateDirectory(Folder);
            log = new StringBuilder();
            work = Steps();
            Application.logMessageReceived += Hear;
            AssemblyReloadEvents.beforeAssemblyReload += Finish;
            EditorApplication.update += Next;
        }

        [MenuItem("Musou/Speed/Снять кадры в Logs", true)]
        private static bool CanTake() => !EditorApplication.isPlayingOrWillChangePlaymode;

        private static void Hear(string message, string stack, LogType type)
        {
            if (type != LogType.Log && type != LogType.Warning && log.Length < 6000) log.AppendLine(type + ": " + message);
        }

        private static void Next()
        {
            try
            {
                if (work.MoveNext()) return;
                log.AppendLine("OK");
            }
            catch (Exception e)
            {
                log.AppendLine("FAILED " + e);
                Debug.LogException(e);
            }
            Finish();
        }

        private static void Finish()
        {
            if (work == null) return;
            work = null;
            EditorApplication.update -= Next;
            Application.logMessageReceived -= Hear;
            AssemblyReloadEvents.beforeAssemblyReload -= Finish;
            rig?.Dispose();
            rig = null;
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            if (target != null)
            {
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
            }
            File.WriteAllText(Folder + "/log.txt", log.ToString());
        }

        private static IEnumerator<object> Steps()
        {
            var look = AssetDatabase.LoadAssetAtPath<SpeedLinesLook>(LookPath);
            if (look == null || look.shader == null) throw new FileNotFoundException("Нет настроек или шейдера", LookPath);
            var hero = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
            Vector3 at = hero != null ? hero.transform.position : Vector3.zero;
            float yaw = hero != null ? hero.transform.eulerAngles.y : 0f;
            log.AppendLine("hero " + (hero != null) + " at " + at);

            // Кадр как у игровой камеры на «Пуле»: правое плечо, ближе, ниже, шире.
            host = new GameObject("Speed camera") { hideFlags = HideFlags.HideAndDontSave };
            var camera = host.AddComponent<Camera>();
            camera.enabled = false;
            camera.fieldOfView = 69f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 2000f;
            var extra = host.AddComponent<HDAdditionalCameraData>();
            if (Camera.main != null && Camera.main.TryGetComponent(out HDAdditionalCameraData main)) main.CopyTo(extra);
            target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target.Create();
            rig = new SpeedLinesRig(look);

            (string name, float power, float burst, float turn)[] plan =
            {
                ("run", 0f, 0f, 0f),
                ("razgon", look.PowerAt(1), 0f, 0f),
                ("pulya", look.PowerAt(2), 0f, 0f),
                ("burst", 1f, 1f, 0f),
                ("side", 1f, 0f, 90f),
                ("to_camera", 1f, 0f, 160f),
            };
            for (int i = 0; i < plan.Length; i++)
            {
                var p = plan[i];
                Quaternion facing = Quaternion.Euler(3f, yaw - p.turn, 0f);
                camera.transform.SetPositionAndRotation(at + Vector3.up * 1.2f + facing * new Vector3(0.65f, 0f, -3.2f), facing);
                rig.Set(camera, at, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, p.power, p.burst, 5f + i * 3f);
                for (int n = 0; n < Settle; n++)
                {
                    var request = new RenderPipeline.StandardRequest { destination = target };
                    if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request);
                    else
                    {
                        camera.targetTexture = target;
                        camera.Render();
                    }
                    yield return null;
                }
                RenderTexture before = RenderTexture.active;
                RenderTexture.active = target;
                var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0);
                picture.Apply();
                RenderTexture.active = before;
                File.WriteAllBytes(Folder + "/" + (i + 1) + "_" + p.name + ".jpg", picture.EncodeToJPG(92));
                UnityEngine.Object.DestroyImmediate(picture);
                log.AppendLine(p.name);
            }
            foreach (var m in ShaderUtil.GetShaderMessages(look.shader).Take(8)) log.AppendLine("shader " + m.severity + " " + m.file + ":" + m.line + " " + m.message);
            log.AppendLine("shader " + (ShaderUtil.ShaderHasError(look.shader) ? "ERROR" : "ok"));
        }
    }
}
