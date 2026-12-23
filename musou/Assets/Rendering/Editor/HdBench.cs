using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Musou.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Musou.EditorTools
{
    /// <summary>
    /// Сколько миллисекунд стоит каждая часть картинки. Запускать в игре: мир замирает, части по очереди выключаются, потом всё возвращается.
    /// Итог в Logs/HdBench.log, прошлые замеры остаются в нём же.
    /// </summary>
    public static class HdBench
    {
        private const string LogPath = "Logs/HdBench.log";
        private const float Calm = 0.12f, Seconds = 0.3f;
        private const int Rounds = 24;

        private static IEnumerator<float> work;
        private static double until;

        [MenuItem("Musou/URP/Замерить по частям, 4K")]
        private static void Whole()
        {
            Scale(1f);
            Begin(3840, 2160);
        }

        [MenuItem("Musou/URP/Замерить по частям, 1080p")]
        private static void Small() => Begin(1920, 1080);

        [MenuItem("Musou/URP/Замерить по частям, 4K, рендер 0,59")]
        private static void Upscaled()
        {
            Scale(0.59f);
            Begin(3840, 2160);
        }

        [MenuItem("Musou/URP/Замерить по частям, 4K, рендер 0,5 STP")]
        private static void HalfStp()
        {
            Scale(0.5f);
            With(HdUpscaler.Stp);
            Begin(3840, 2160);
        }

        [MenuItem("Musou/URP/Рендер 1,0")]
        private static void Full() => Scale(1f);

        [MenuItem("Musou/URP/Рендер 0,67")]
        private static void Quality() => Scale(0.667f);

        [MenuItem("Musou/URP/Рендер 0,59")]
        private static void Fast() => Scale(0.59f);

        [MenuItem("Musou/URP/Рендер 0,5")]
        private static void Half() => Scale(0.5f);

        [MenuItem("Musou/URP/Рендер сам решает")]
        private static void Auto() => Scale(0f);

        [MenuItem("Musou/URP/Достраивать: MetalFX")]
        private static void Metal() => With(HdUpscaler.MetalFx);

        [MenuItem("Musou/URP/Достраивать: STP")]
        private static void Stp() => With(HdUpscaler.Stp);

        private static void With(HdUpscaler one) => HdFeature.SetUpscaler(one);

        [MenuItem("Musou/URP/Собрать игру для замера")]
        private static void Build()
        {
            Directory.CreateDirectory("Builds/Bench");
            UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(new[] { "Assets/Levels/Shore/Shore.unity" }, "Builds/Bench/Musou.app", BuildTarget.StandaloneOSX, BuildOptions.None);
            Debug.Log("[URP] Сборка: " + report.summary.result + ", ошибок " + report.summary.totalErrors + ", " + report.summary.totalTime);
        }

        [MenuItem("Musou/URP/Запустить замер сборки без окна")]
        private static void Launch()
        {
            string binary = Directory.GetFiles("Builds/Bench/Musou.app/Contents/MacOS").First(), root = Directory.GetCurrentDirectory();
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.GetFullPath(binary), "-batchmode -musoubench \"" + root + "/Logs/PlayerBench.log\" -logFile \"" + root + "/Logs/Player.log\"") { UseShellExecute = false });
            Debug.Log("[URP] Замер сборки запущен");
        }

        private static void Scale(float share) => HdResolution.Forced = share;

        private static void Begin(int width, int height)
        {
            if (!EditorApplication.isPlaying || work != null)
            {
                Debug.LogWarning("[URP] Замер работает только в игре");
                return;
            }
            PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)height, "Musou " + width + " " + height);
            work = Steps(width, height);
            until = 0;
            EditorApplication.update += Next;
        }

        private static void Next()
        {
            if (EditorApplication.isPlaying && EditorApplication.timeSinceStartup < until) return;
            try
            {
                if (EditorApplication.isPlaying && work.MoveNext())
                {
                    until = EditorApplication.timeSinceStartup + work.Current;
                    return;
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            EditorApplication.update -= Next;
            work = null;
        }

        private static IEnumerator<float> Steps(int width, int height)
        {
            var log = new StringBuilder("\n=== " + DateTime.Now.ToString("dd.MM HH:mm") + ", " + width + "x" + height + ", рендер " + HdResolution.Share + ", " + ((UniversalRenderPipeline)RenderPipelineManager.currentPipeline).GetType().Name + ", " + SystemInfo.graphicsDeviceName + "\n");
            var asset = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var renderer = asset.rendererDataList[0];
            UniversalAdditionalCameraData camera = Camera.main.GetUniversalAdditionalCameraData();
            float speed = Time.timeScale;
            Time.timeScale = 0f;
            var volume = new GameObject("Musou Bench") { hideFlags = HideFlags.DontSave }.AddComponent<Volume>();
            volume.priority = 100000f;
            volume.isGlobal = true;

            T Over<T>() where T : VolumeComponent
            {
                if (!volume.profile.TryGet(out T one)) one = volume.profile.Add<T>();
                return one;
            }

            void Force<T>(VolumeParameter<T> parameter, T value, bool on)
            {
                parameter.overrideState = on;
                parameter.value = value;
            }

            void Feature<T>(bool on) where T : ScriptableRendererFeature
            {
                foreach (ScriptableRendererFeature f in renderer.rendererFeatures.OfType<T>()) f.SetActive(on);
            }

            Camera view = Camera.main;
            int mask = view.cullingMask;
            var canvases = UnityEngine.Object.FindObjectsByType<Canvas>().Where(c => c.isActiveAndEnabled).ToArray();
            var ui = UnityEngine.Object.FindObjectsByType<MonoBehaviour>().Where(m => m.enabled && m.GetType().GetMethod("OnGUI", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public) != null).ToArray();
            var crowd = UnityEngine.Object.FindAnyObjectByType<EnemyCrowd>();
            float distance = asset.shadowDistance, scale = HdResolution.Forced;
            int side = asset.mainLightShadowmapResolution;
            AntialiasingMode smooth = camera.antialiasing;
            var sun = UnityEngine.Object.FindAnyObjectByType<HdSun>();
            LightShadows shadows = sun != null ? sun.GetComponent<Light>().shadows : LightShadows.None;

            var parts = new (string name, Action<bool> set)[]
            {
                //("контактные тени", off => Force(Over<HdContactShadows>().enabled, false, off)),
                //("туман", off => Force(Over<HdFog>().enabled, false, off)),
                //("кожа", off => Force(Over<HdSkin>().enabled, false, off)),
                ("затенение в углах", off => Feature<ScreenSpaceAmbientOcclusion>(!off)),
                //("наклейки (кровь)", off => Feature<DecalRendererFeature>(!off)),
                ("размытие движения", off => Force(Over<MotionBlur>().intensity, 0f, off)),
                ("свечение", off => Force(Over<Bloom>().intensity, 0f, off)),
                ("вся постобработка", off => camera.renderPostProcessing = !off),
                ("сглаживание " + smooth, off => camera.antialiasing = off ? AntialiasingMode.None : smooth),
                ("мягкость теней", off => { if (sun != null) sun.soft = !off; }),
                ("тени солнца целиком", off => { if (sun != null) sun.GetComponent<Light>().shadows = off ? LightShadows.None : shadows; }),
                //("карта теней 2048", off => asset.mainLightShadowmapResolution = off ? 2048 : side),
                //("тени до 110 м", off => asset.shadowDistance = off ? 110f : distance),
                //("без каскадов (1)", off => asset.shadowCascadeCount = off ? 1 : 4),
                //("надписи и шкалы", off => { foreach (Canvas c in canvases) c.enabled = !off; foreach (MonoBehaviour m in ui) m.enabled = !off; }),
                ("вообще всё, пустой кадр", off => view.cullingMask = off ? 0 : mask),
                ("всё наше (HdFeature)", off => Feature<HdFeature>(!off)),
                ("толпа", off => { if (crowd != null) crowd.gameObject.SetActive(!off); }),
                ("MetalFX вместо STP", off => With(off ? HdUpscaler.MetalFx : HdUpscaler.Stp)),
                ("рендер 0,67", off => HdResolution.Forced = off ? 0.667f : scale),
                ("рендер 0,59", off => HdResolution.Forced = off ? 0.59f : scale),
                ("рендер 0,5", off => HdResolution.Forced = off ? 0.5f : scale),
            };

            yield return 2f;
            // Видеокарта общая, и на ней может считать кто-то ещё. Поэтому гоняем все варианты по кругу и верим самым тихим окнам каждого.
            var box = new float[1];
            var found = new List<float>[parts.Length + 1];
            for (int i = 0; i < found.Length; i++) found[i] = new List<float>();
            for (int round = 0; round < Rounds; round++)
            {
                for (int i = 0; i <= parts.Length; i++)
                {
                    if (i > 0) parts[i - 1].set(true);
                    foreach (float wait in Measure(box)) yield return wait;
                    if (i > 0) parts[i - 1].set(false);
                    found[i].Add(box[0]);
                }
                File.WriteAllText("Logs/HdBench.now.log", log + Report(parts.Select(p => p.name).ToArray(), found) + "кругов " + (round + 1) + "\n");
            }
            log.Append(Report(parts.Select(p => p.name).ToArray(), found));
            UnityEngine.Object.Destroy(volume.gameObject);
            Time.timeScale = speed;
            File.AppendAllText(LogPath, log.ToString());
            Debug.Log("[URP] Замер готов");
        }

        private static string Report(string[] names, List<float>[] found)
        {
            // Среднее трёх самых тихих окон.
            float[] best = found.Select(f => f.OrderBy(t => t).Take(3).Average()).ToArray();
            var text = new StringBuilder("всё включено: " + Text(best[0]) + "\n");
            for (int i = 0; i < names.Length; i++) text.AppendLine($"{names[i],-30} без него {Text(best[i + 1])}, стоит {(best[0] - best[i + 1]) * 1000f:0.00} мс");
            return text.ToString();
        }

        private static string Text(float seconds) => $"{seconds * 1000f:0.00} мс ({1f / seconds:0} к/с)";

        /// <summary>Не среднее, а то, быстрее чего треть кадров: чужая работа на той же видеокарте меньше портит число.</summary>
        private static IEnumerable<float> Measure(float[] to)
        {
            yield return Calm;
            var times = new List<float>();
            long last = 0;
            void Frame(ScriptableRenderContext context, List<Camera> cameras)
            {
                if (!cameras.Exists(c => c.cameraType == CameraType.Game)) return;
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                if (last != 0) times.Add((float)((now - last) / (double)System.Diagnostics.Stopwatch.Frequency));
                last = now;
            }
            RenderPipelineManager.endContextRendering += Frame;
            yield return Seconds;
            RenderPipelineManager.endContextRendering -= Frame;
            times.Sort();
            to[0] = times.Count == 0 ? float.MaxValue : times[times.Count / 2];
        }
    }
}
