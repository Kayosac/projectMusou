using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Debug = UnityEngine.Debug;
using Random = UnityEngine.Random;

namespace Musou.EditorTools
{
    /// <summary>
    /// Меряет, сколько миллисекунд стоит кровь: отдельно процессор, отдельно картинка. Игру не запускает, сцену не меняет.
    /// Худший случай: каждый удар серии задевает двадцать врагов сразу. Итог в Logs/BloodBench.log, прошлые замеры остаются в нём же.
    /// </summary>
    public static class BloodBench
    {
        private const string LogPath = "Logs/BloodBench.log";
        private const int Victims = 20, Rounds = 9;
        private const float Step = 1f / 60f;

        private static IEnumerator<object> work;
        private static StringBuilder log;
        private static GameObject stage, host;
        private static BloodSystem system;
        private static RenderTexture target;
        private static Camera camera;
        private static bool quick;

        [MenuItem("Musou/Blood/Замерить скорость в Logs")]
        private static void Menu() => Run();

        /// <param name="pictureOnly">Пропустить процессор: картинка меряется честно, только пока окно Unity активно.</param>
        public static void Run(bool pictureOnly = false)
        {
            quick = pictureOnly;
            if (work != null || BloodPreview.Book == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
            log = new StringBuilder("\n=== " + DateTime.Now.ToString("dd.MM HH:mm") + ", " + SystemInfo.graphicsDeviceName + ", " + SystemInfo.processorType + "\n");
            work = Steps(BloodPreview.Book);
            AssemblyReloadEvents.beforeAssemblyReload += Finish;
            EditorApplication.update += Next;
        }

        private static void Next()
        {
            try
            {
                if (work.MoveNext())
                {
                    EditorApplication.QueuePlayerLoopUpdate();
                    return;
                }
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
            AssemblyReloadEvents.beforeAssemblyReload -= Finish;
            system?.Dispose();
            system = null;
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            if (stage != null) UnityEngine.Object.DestroyImmediate(stage);
            if (target != null)
            {
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
            }
            Save();
        }

        private static void Save()
        {
            Directory.CreateDirectory("Logs");
            File.AppendAllText(LogPath, log.ToString());
            log.Clear();
        }

        private static double Ms(long from) => (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency;

        private static string Sum(List<double> times)
        {
            times.Sort();
            return "avg " + times.Average().ToString("0.000") + "  p95 " + times[(int)((times.Count - 1) * 0.95f)].ToString("0.000") + "  max " + times[times.Count - 1].ToString("0.000") + " ms";
        }

        private static IEnumerator<object> Steps(BloodBook book)
        {
            Random.State before = Random.state;
            Random.InitState(7);
            // Своя площадка высоко над сценой: цифры не зависят от того, что открыто.
            var at = new Vector3(0f, 300f, 0f);
            Quaternion facing = Quaternion.identity;
            stage = new GameObject("Blood bench") { hideFlags = HideFlags.DontSave };
            BloodArena.Build(stage.transform, at, facing);
            Transform her = Actor("Assets/Characters/Player/Player.prefab", at, facing);
            var victims = new Transform[Victims];
            for (int i = 0; i < Victims; i++)
            {
                Vector3 way = facing * Quaternion.Euler(0f, -100f + 200f * i / (Victims - 1), 0f) * Vector3.forward;
                victims[i] = Actor("Assets/Characters/Enemy/Enemy.prefab", at + way * (1.6f + 0.9f * (i % 3)), Quaternion.LookRotation(-way));
            }
            yield return null;

            // ── Процессор
            long clock = Stopwatch.GetTimestamp();
            for (int i = 0; i < 2000; i++) Physics.Raycast(at + new Vector3(Random.value * 8f - 4f, 1.6f, Random.value * 8f - 4f), Vector3.down, 30f, 1);
            log.AppendLine("one ray " + (Ms(clock) / 2000 * 1000).ToString("0.00") + " us");

            system = new BloodSystem(book, at, true);
            clock = Stopwatch.GetTimestamp();
            system.Prepare(at, her);
            log.AppendLine("on scene load " + Ms(clock).ToString("0.00") + " ms");
            if (her != null) system.Marks.SetHero(her);
            (string move, int blow)[] combo = { ("Katana_1", 0), ("Katana_2", 0), ("Katana_3", 0), ("Katana_3", 1), ("Katana_4", 0) };
            List<double> hits = new List<double>(), ticks = new List<double>(), draws = new List<double>(), marks = new List<double>();
            int mostDrops = 0, mostStrands = 0;
            long memory = 0;
            clock = Stopwatch.GetTimestamp();
            foreach (Transform v in victims) system.Marks.Meet(v);
            log.AppendLine("meet one enemy " + (Ms(clock) / Victims).ToString("0.000") + " ms");
            string[] names = { "Musou.Blood.Emit", "Musou.Blood.Fly", "Musou.Blood.Bodies", "Musou.Blood.Wait", "Musou.Blood.Paint", "Musou.Blood.Draw", "BloodBirthJob (Burst)", "BloodMoveJob (Burst)", "BloodAnswerJob (Burst)", "BloodLayJob (Burst)", "BloodWallJob (Burst)", "BloodPackJob (Burst)" };
            const ProfilerRecorderOptions Way = ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.SumAllSamplesInFrame;
            var meters = names.Select(n => new ProfilerRecorder(n.EndsWith(")") ? new ProfilerCategory("Jobs") : ProfilerCategory.Scripts, n, 64, Way)).ToArray();
            for (int warm = quick ? 1 : 0; warm < 2; warm++) // первый круг греет код
            {
                hits.Clear();
                ticks.Clear();
                draws.Clear();
                marks.Clear();
                memory = 0;
                foreach (ProfilerRecorder m in meters) m.Reset();
                foreach (ProfilerRecorder m in meters) m.Start();
                for (int n = 0; n < 15; n++)
                {
                    long used = GC.GetTotalMemory(false);
                    clock = Stopwatch.GetTimestamp();
                    Hit(book, combo[n % combo.Length].move, combo[n % combo.Length].blow, at, facing, victims, her);
                    double first = Ms(clock);
                    if (warm == 0 && n == 0) log.AppendLine("very first hit " + first.ToString("0.00") + " ms");
                    hits.Add(first);
                    for (int f = 0; f < 18; f++)
                    {
                        // Враги шевелятся, как живые: стоячие следы ничего не стоят, и замер бы льстил.
                        foreach (Transform v in victims) v.Rotate(0f, f % 2 == 0 ? 1f : -1f, 0f);
                        if (her != null) her.Rotate(0f, f % 2 == 0 ? 1f : -1f, 0f);
                        system.Map.Follow(at);
                        clock = Stopwatch.GetTimestamp();
                        system.Begin(Step);
                        double half = Ms(clock);
                        // Между половинами в игре проходит вся анимация, миллисекунды две. Ждём, но в счёт не берём.
                        clock = Stopwatch.GetTimestamp();
                        while (Ms(clock) < 1.5) { }
                        clock = Stopwatch.GetTimestamp();
                        system.Finish();
                        ticks.Add(half + Ms(clock));
                        foreach (Transform v in victims) v.Rotate(0f, 0.5f, 0f);
                        clock = Stopwatch.GetTimestamp();
                        system.Marks.TickBodies(0f);
                        marks.Add(Ms(clock));
                        mostDrops = Mathf.Max(mostDrops, system.DropCount);
                        mostStrands = Mathf.Max(mostStrands, system.StrandCount);
                        if (f % 6 != 0) continue;
                        clock = Stopwatch.GetTimestamp();
                        system.Draw(at);
                        draws.Add(Ms(clock));
                    }
                    memory += Math.Max(0, GC.GetTotalMemory(false) - used);
                    yield return null;
                }
            }
            string split = "per tick, us:";
            for (int m = 0; m < meters.Length; m++)
            {
                double total = 0;
                for (int i = 0; i < meters[m].Count; i++) total += meters[m].GetSample(i).Value;
                split += "  " + names[m].Replace("Musou.Blood.", "") + " " + (total / 1000.0 / ticks.Count).ToString("0");
                meters[m].Dispose();
            }
            log.AppendLine(split);
            if (!quick)
            {
            log.AppendLine("hit on " + Victims + "  " + Sum(hits));
            log.AppendLine("tick       " + Sum(ticks));
            log.AppendLine("  of them marks " + Sum(marks));
            log.AppendLine("draw       " + Sum(draws));
            log.AppendLine("wet " + system.Map.WetAt(at + Vector3.forward * 2f).ToString("0.0") + ", garbage per hit " + memory / 15 / 1024 + " KB, peak drops " + mostDrops + ", strands " + mostStrands + ", marks " + system.Marks.BodyCount + "/" + system.Marks.WallCount);
            }

            // ── Картинка: тот же кадр с кровью и без неё, разница и есть цена
            host = new GameObject("Blood bench camera") { hideFlags = HideFlags.DontSave };
            camera = host.AddComponent<Camera>();
            camera.enabled = false;
            camera.fieldOfView = 55f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 600f;
            target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target.Create();
            var extra = host.AddComponent<HDAdditionalCameraData>();
            if (Camera.main != null && Camera.main.TryGetComponent(out HDAdditionalCameraData main)) main.CopyTo(extra);

            Hit(book, "Katana_4", 0, at, facing, victims, her);
            for (int i = 0; i < 9; i++) system.Tick(Step);
            var all = Resources.FindObjectsOfTypeAll<DecalProjector>();
            DecalProjector[] stuck = all.Where(d => d.enabled && d.material != null && d.material.shader == book.markShader).ToArray();
            DecalProjector[] ground = all.Where(d => d.enabled && d.material != null && d.material.shader == book.groundShader).ToArray();
            log.AppendLine("frame 1920x1080: strands " + system.StrandCount + " drops " + system.DropCount + " marks " + stuck.Length);
            Save(); // пересборка скриптов может оборвать картинку, процессор уже посчитан
            var parts = new[] { ("dry", false, false), ("ground", true, false), ("marks", false, true), ("both", true, true), ("ground full, tiny map", true, false), ("ground dry, tiny map", true, false) };
            // Те же пиксели, но карта крошечная: сплошь мокрая и сплошь сухая. Разница покажет, за что платим.
            Texture2D Tiny(float wet)
            {
                var made = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true) { hideFlags = HideFlags.HideAndDontSave };
                made.SetPixels(Enumerable.Repeat(new Color(wet, 0f, 0f, 0f), 16).ToArray());
                made.Apply();
                return made;
            }
            Texture2D wetMap = Tiny(1f), dryMap = Tiny(0f);
            Material floor = ground.Length > 0 ? ground[0].material : null;
            var views = new[] { ("close view", new Vector3(0.4f, 1.6f, -1.3f), new Vector3(0.1f, 1.1f, 2f)), ("game view ", new Vector3(0.65f, 1.9f, -4.2f), new Vector3(0.3f, 1.1f, 2f)) };
            void Look(int v)
            {
                host.transform.position = at + facing * views[v].Item2;
                host.transform.rotation = Quaternion.LookRotation(at + facing * views[v].Item3 - host.transform.position);
            }
            double Frame()
            {
                Wait();
                long start = Stopwatch.GetTimestamp();
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                Wait();
                return Ms(start);
            }
            // Сначала наклейки: их можно включать и выключать сколько угодно.
            for (int v = 0; v < views.Length; v++)
            {
                Look(v);
                var times = parts.Select(_ => new List<double>()).ToArray();
                int still = 0;
                for (int i = 0; i < Rounds * 2; i++)
                for (int n = 0; n < parts.Length; n++)
                {
                    int k = i % 2 == 0 ? n : parts.Length - 1 - n; // туда и обратно: постепенный нагрев сокращается
                    foreach (DecalProjector d in ground) d.enabled = parts[k].Item2;
                    foreach (DecalProjector d in stuck) d.enabled = parts[k].Item3;
                    if (floor != null) floor.SetTexture("_BloodMap", k == 4 ? wetMap : k == 5 ? dryMap : (Texture)system.Map.Texture);
                    double one = Frame();
                    if (i > 1) times[k].Add(one);
                    int frame = Time.frameCount;
                    for (int w = 0; w < 6 && Time.frameCount == frame; w++) yield return null;
                    if (Time.frameCount == frame) still++;
                }
                log.Append(still + " still, ");
                log.Append(views[v].Item1);
                for (int k = 0; k < parts.Length; k++)
                {
                    times[k].Sort();
                    log.Append("  " + parts[k].Item1 + " " + times[k][0].ToString("0.00") + " / " + times[k][times[k].Count / 2].ToString("0.00"));
                }
                log.AppendLine("  (best / middle ms)");
                if (floor != null) floor.SetTexture("_BloodMap", system.Map.Texture);
                Save();
            }

            UnityEngine.Object.DestroyImmediate(wetMap);
            UnityEngine.Object.DestroyImmediate(dryMap);
            // Потом воздух. Вызовы отрисовки внутри одного кадра редактора копятся, поэтому кладём их пачкой и делим.
            const int Pile = 10;
            for (int v = 0; v < views.Length; v++)
            {
                Look(v);
                yield return null;
                var without = new List<double>();
                var with = new List<double>();
                for (int i = 0; i < 8; i++) without.Add(Frame());
                for (int i = 0; i < Pile; i++) system.Draw(at);
                for (int i = 0; i < 8; i++) with.Add(Frame());
                log.AppendLine(views[v].Item1 + "  air " + ((with.Min() - without.Min()) / Pile).ToString("0.00") + " ms, from " + without.Min().ToString("0.00") + " to " + with.Min().ToString("0.00"));
                Save();
                int frame = Time.frameCount;
                for (int n = 0; n < 600 && Time.frameCount == frame; n++) yield return null;
            }
            Random.state = before;
        }

        private static void Wait() => AsyncGPUReadback.Request(target, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();

        /// <summary>То же, что делает BloodFx на настоящем ударе.</summary>
        private static void Hit(BloodBook book, string move, int blow, Vector3 at, Quaternion facing, Transform[] victims, Transform her)
        {
            BloodMove m = book.Find(move, blow);
            for (int i = 0; i < victims.Length; i++)
            {
                Vector3 way = victims[i].position - at;
                way.y = 0f;
                bool killed = i % 2 == 0;
                system.Wound(m, victims[i], way.normalized, killed, 0.05f, i < book.fullWounds ? 1f : 0.45f);
                system.Marks.SplashOn(her, victims[i].position + Vector3.up * 1.2f, 0.6f);
                system.Marks.Bloody(her, 0.22f);
                system.Marks.SplashOn(victims[(i + 3) % victims.Length], victims[i].position + Vector3.up * 1.2f, 0.4f);
            }
            system.Play(m.swing, at + Vector3.up * m.swingHeight, facing, null, 0.05f);
        }

        private static Transform Actor(string prefab, Vector3 at, Quaternion turn)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
            return source != null ? UnityEngine.Object.Instantiate(source, at, turn, stage.transform).transform : null;
        }
    }
}
