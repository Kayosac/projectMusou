using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Команды редактору из файла Logs/remote.txt, по одной в строке: refresh, menu путь, scene путь, play, stop, wait секунд, shot имя ширина высота, errors.
    /// Ответ — в Logs/remote.log. Отдельная сборка: работает и тогда, когда остальной код не собрался.
    /// </summary>
    [InitializeOnLoad]
    internal static class HdRemote
    {
        private const string In = "Logs/remote.txt", Out = "Logs/remote.log", Left = "Musou.Remote.Left", Errors = "Logs/compile.log";

        private static readonly StringBuilder Problems = new StringBuilder();
        private static double next, resume;

        static HdRemote()
        {
            EditorApplication.update += Tick;
            CompilationPipeline.compilationStarted += _ => Problems.Clear();
            CompilationPipeline.assemblyCompilationFinished += (path, messages) =>
            {
                foreach (CompilerMessage m in messages.Where(m => m.type == CompilerMessageType.Error)) Problems.AppendLine(m.message);
            };
            CompilationPipeline.compilationFinished += _ =>
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllText(Errors, DateTime.Now.ToString("HH:mm:ss") + "\n" + (Problems.Length == 0 ? "OK\n" : Problems.ToString()));
            };
            Application.logMessageReceived += (text, trace, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert || text.StartsWith("[")) Say(type + ": " + text + (type == LogType.Exception ? "\n" + trace : ""));
            };
        }

        private static void Say(string text)
        {
            try
            {
                Directory.CreateDirectory("Logs");
                File.AppendAllText(Out, DateTime.Now.ToString("HH:mm:ss ") + text + "\n");
            }
            catch (IOException) { }
        }

        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now < next || now < resume) return;
            next = now + 0.3;
            if (File.Exists(In))
            {
                string got = File.ReadAllText(In);
                File.Delete(In);
                SessionState.SetString(Left, SessionState.GetString(Left, "") + got.Trim() + "\n");
            }
            string left = SessionState.GetString(Left, "").TrimStart('\n', ' ');
            // Скрипт поменяли посреди игры: редактор ждёт её конца, поэтому stop проходит и сейчас. То, что стояло в очереди до него, пропускаем:
            // оно ждало бы конца сборки, а сборка ждёт конца игры.
            if (EditorApplication.isPlaying && (EditorApplication.isCompiling || EditorApplication.isUpdating))
            {
                int at = ("\n" + left).IndexOf("\nstop", StringComparison.Ordinal);
                if (at > 0) left = left.Substring(at);
            }
            bool stops = EditorApplication.isPlaying && left.StartsWith("stop");
            if (!stops && (EditorApplication.isCompiling || EditorApplication.isUpdating)) return;
            if (left.Length == 0) return;
            int end = left.IndexOf('\n');
            string line = (end < 0 ? left : left.Substring(0, end)).Trim();
            SessionState.SetString(Left, end < 0 ? "" : left.Substring(end + 1));
            if (line.Length == 0) return;
            Say("> " + line);
            try
            {
                Do(line);
            }
            catch (Exception e)
            {
                Say("FAILED " + e);
            }
        }

        private static void Do(string line)
        {
            int cut = line.IndexOf(' ');
            string what = cut < 0 ? line : line.Substring(0, cut), rest = cut < 0 ? "" : line.Substring(cut + 1).Trim();
            switch (what)
            {
                case "refresh": AssetDatabase.Refresh(); break;
                case "resolve": UnityEditor.PackageManager.Client.Resolve(); break;
                case "size":
                    string[] side = rest.Split(' ');
                    PlayModeWindow.SetCustomRenderingResolution(uint.Parse(side[0]), uint.Parse(side[1]), "Musou " + rest);
                    break;
                case "fps": // fps секунд подпись
                    int gap = rest.IndexOf(' ');
                    Count(float.Parse(gap < 0 ? rest : rest.Substring(0, gap), System.Globalization.CultureInfo.InvariantCulture), gap < 0 ? "" : rest.Substring(gap + 1));
                    break;
                case "gpu": Gpu(rest.Length == 0 ? 60 : int.Parse(rest)); break;
                case "time": Time.timeScale = float.Parse(rest, System.Globalization.CultureInfo.InvariantCulture); break;
                case "off": // off Имя.Класса: выключить компоненты на сцене, on — включить обратно
                case "on":
                    Type kind = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(rest)).FirstOrDefault(t => t != null);
                    foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(kind))
                        if (o is Behaviour b && b.gameObject.scene.IsValid()) b.enabled = what == "on";
                    break;
                case "set": // set Имя.Класса.Свойство значение: у всех таких компонентов на сцене
                    string[] bits = rest.Split(' ');
                    int point = bits[0].LastIndexOf('.');
                    Type own = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(bits[0].Substring(0, point))).FirstOrDefault(t => t != null);
                    const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                    string member = bits[0].Substring(point + 1);
                    System.Reflection.PropertyInfo property = own.GetProperty(member, Any);
                    System.Reflection.FieldInfo field = own.GetField(member, Any);
                    foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(own))
                    {
                        if (!(o is Component c) || !c.gameObject.scene.IsValid()) continue;
                        object value = Convert.ChangeType(bits[1], property != null ? property.PropertyType : field.FieldType, System.Globalization.CultureInfo.InvariantCulture);
                        if (property != null) property.SetValue(o, value);
                        else field.SetValue(o, value);
                    }
                    break;
                case "look": // look x y z вниз вбок: камера для следующих снимков, look без чисел возвращает главную
                    look = rest.Length == 0 ? null : rest.Split(' ').Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    break;
                case "grab": ScreenCapture.CaptureScreenshot("Logs/Shots/" + rest + ".png"); break;
                case "call": // call Имя.Класса.Метод: статический метод без параметров
                    int dot = rest.LastIndexOf('.');
                    Type type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(rest.Substring(0, dot))).FirstOrDefault(t => t != null);
                    object answer = type?.GetMethod(rest.Substring(dot + 1), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.Invoke(null, null);
                    Say(type == null ? "нет класса" : "ok " + answer);
                    break;
                case "restart": EditorApplication.OpenProject(Directory.GetCurrentDirectory()); break;
                case "compile": CompilationPipeline.RequestScriptCompilation(); break;
                case "reimport": AssetDatabase.ImportAsset(rest, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ImportRecursive); break;
                case "menu": Say(EditorApplication.ExecuteMenuItem(rest) ? "ok" : "нет такого меню"); break;
                case "scene": EditorSceneManager.OpenScene(rest); break;
                case "play": EditorApplication.EnterPlaymode(); break;
                case "stop": EditorApplication.ExitPlaymode(); break;
                case "wait": resume = EditorApplication.timeSinceStartup + double.Parse(rest, System.Globalization.CultureInfo.InvariantCulture); break;
                case "shaders": Shaders(); break;
                case "shot":
                    string[] part = rest.Split(' ');
                    Shot(part[0], int.Parse(part[1]), int.Parse(part[2]));
                    break;
                default: Say("не понял"); break;
            }
        }

        private static float[] look;

        /// <summary>Время видеокарты по проходам, если она умеет его мерить.</summary>
        private static void Gpu(int frames)
        {
            var names = new List<string>();
            UnityEngine.Profiling.Sampler.GetNames(names);
            var all = names.Distinct().Select(n => (n, r: UnityEngine.Profiling.Recorder.Get(n))).Where(p => p.r.isValid).ToArray();
            foreach (var p in all) p.r.enabled = true;
            var sums = new double[all.Length];
            int left = frames, last = Time.frameCount;
            resume = EditorApplication.timeSinceStartup + 30;
            void Step()
            {
                if (Time.frameCount == last) return;
                last = Time.frameCount;
                for (int i = 0; i < all.Length; i++) sums[i] += all[i].r.gpuElapsedNanoseconds * 1e-6;
                if (--left > 0) return;
                EditorApplication.update -= Step;
                resume = 0;
                foreach (var p in all) p.r.enabled = false;
                Say("gpu умеет: " + SystemInfo.supportsGpuRecorder + ", имён " + all.Length + "\n" + string.Join("\n", Enumerable.Range(0, all.Length).Where(i => sums[i] / frames > 0.03).OrderByDescending(i => sums[i]).Take(60).Select(i => "    " + (sums[i] / frames).ToString("0.00") + "  " + all[i].n)));
            }
            EditorApplication.update += Step;
        }

        private static readonly string[] Meters = { "Main Thread", "Render Thread", "CPU Main Thread Frame Time", "CPU Render Thread Frame Time", "GPU Frame Time" };

        /// <summary>Среднее время кадра игры, худший процент и кто его съел, за столько секунд.</summary>
        private static void Count(float seconds, string note)
        {
            var times = new List<float>();
            var meters = Meters.Select(m => new Unity.Profiling.ProfilerRecorder(m.EndsWith("Frame Time") ? Unity.Profiling.ProfilerCategory.Render : Unity.Profiling.ProfilerCategory.Internal, m, 1)).ToArray();
            var sums = new double[Meters.Length];
            foreach (Unity.Profiling.ProfilerRecorder m in meters) m.Start();
            double end = EditorApplication.timeSinceStartup + seconds;
            int last = Time.frameCount;
            resume = end + 0.5;
            void Step()
            {
                if (Time.frameCount != last)
                {
                    last = Time.frameCount;
                    times.Add(Time.unscaledDeltaTime);
                    for (int i = 0; i < meters.Length; i++) sums[i] += meters[i].LastValue * 1e-6;
                }
                if (EditorApplication.timeSinceStartup < end) return;
                EditorApplication.update -= Step;
                foreach (Unity.Profiling.ProfilerRecorder m in meters) m.Dispose();
                if (times.Count < 5)
                {
                    Say("fps: кадров нет, игра стоит");
                    return;
                }
                float all = times.Sum();
                int count = times.Count;
                times.Sort();
                Camera camera = Camera.main;
                Say($"fps {count / all:0} ({1000f * all / count:0.00} мс), худший процент {1000f * times[Mathf.Min(count - 1, (int)(count * 0.99f))]:0.0} мс, {(camera != null ? camera.pixelWidth + "x" + camera.pixelHeight : "?")}; " + string.Join(", ", Meters.Select((m, i) => m + " " + (sums[i] / count).ToString("0.00"))) + " | " + note);
            }
            EditorApplication.update += Step;
        }

        /// <summary>Ошибки во всех шейдерах проекта.</summary>
        private static void Shaders()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Shader t:ComputeShader", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                IEnumerable<ShaderMessage> all = shader != null ? ShaderUtil.GetShaderMessages(shader) : ShaderUtil.GetComputeShaderMessages(AssetDatabase.LoadAssetAtPath<ComputeShader>(path));
                foreach (ShaderMessage m in all.Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error).Take(6)) Say(path + ": " + m.message + " (" + m.file + ":" + m.line + ") " + m.platform);
            }
            Say("шейдеры проверены");
        }

        /// <summary>Кадр главной камеры в Logs/Shots. В игре ещё можно ScreenCapture, но так размер не зависит от окна.</summary>
        private static void Shot(string name, int width, int height)
        {
            Camera camera = Camera.main != null ? Camera.main : UnityEngine.Object.FindAnyObjectByType<Camera>();
            if (camera == null)
            {
                Say("нет камеры");
                return;
            }
            Vector3 at = camera.transform.position;
            Quaternion turn = camera.transform.rotation;
            if (look != null) camera.transform.SetPositionAndRotation(new Vector3(look[0], look[1], look[2]), Quaternion.Euler(look[3], look[4], 0f));
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture was = camera.targetTexture;
            camera.targetTexture = target;
            for (int i = 0; i < 12; i++) camera.Render();
            camera.targetTexture = was;
            if (look != null) camera.transform.SetPositionAndRotation(at, turn);
            RenderTexture.active = target;
            var picture = new Texture2D(width, height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            RenderTexture.active = null;
            Directory.CreateDirectory("Logs/Shots");
            File.WriteAllBytes("Logs/Shots/" + name + ".png", picture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(picture);
            target.Release();
            if (look != null) (at, turn) = (new Vector3(look[0], look[1], look[2]), Quaternion.Euler(look[3], look[4], 0f));
            Say("снято " + name + " " + at + " " + turn.eulerAngles);
        }
    }
}
