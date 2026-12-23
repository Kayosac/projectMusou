using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Проверка воздушного боя без рук, на открытом «Береге»: сама входит в Play, жмёт кнопки за игрока и следит, что клипы не обрываются,
    /// враги взлетают вместе с героиней, а после приземления она возвращается в стойку. Итог в Logs/AirCheck.log, кадры в Logs/Air.
    /// Запуск: меню Musou/Combat. Или положить рядом aircheck.pending.txt, тогда запустится сама, как только редактор освободится.
    /// Если в нём слово «ролик», вместо проверки снимет настоящую игру покадрово в Logs/Air/film.mjpeg, 60 кадров в секунду.
    /// </summary>
    public static class AirCheck
    {
        private const string PendingPath = "Assets/Combat/Editor/aircheck.pending.txt", ScenePath = "Assets/Levels/Shore/Shore.unity";
        private const string LogPath = "Logs/AirCheck.log", Shots = "Logs/Air", Key = "Musou.AirCheck";
        private static readonly string[] States =
        {
            "Idle", "Move", "Run_Stop", "Run_Turn", "Jump_Start", "Jump_Air", "Jump_Flip", "Jump_Land", "Katana_1", "Katana_2", "Gun_0", "Gun_1", "Gun_1_Jump",
            "Air_Launch", "Air_Launch_Run", "Air_1", "Air_2", "Air_3", "Air_Rain", "Air_Nail", "Air_Nail_Fall", "Air_Nail_Land", "Air_Aim_In", "Air_Aim", "Air_Aim_Shot",
            "After_Fight", "Hurt_F", "Hurt_B", "Hurt_L", "Hurt_R", "Draft", "Draft_Run", "Draft_Turn",
        };

        private static readonly StringBuilder report = new StringBuilder();
        private static readonly Dictionary<int, string> names = new Dictionary<int, string>();
        private static IEnumerator<float> run;
        private static double until;
        private static int frame, failed;

        private static PlayerCombat combat;
        private static PlayerController player;
        private static PlayerInputReader input;
        private static Animator animator;
        private static readonly HashSet<string> seen = new HashSet<string>();
        private static readonly Dictionary<string, int> hits = new Dictionary<string, int>();
        private static float peak, torn, longest;
        private static FileStream film;
        private static bool rolling;

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                SessionState.SetBool(Key, false);
                Begin();
            };
            if (File.Exists(PendingPath)) EditorApplication.update += Wait;
        }

        private static void Wait()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= Wait;
            if (!File.Exists(PendingPath)) return;
            SessionState.SetBool(Key + ".film", File.ReadAllText(PendingPath).Contains("ролик"));
            AssetDatabase.DeleteAsset(PendingPath);
            Launch();
        }

        [MenuItem("Musou/Combat/Проверка без рук: воздушный бой")]
        private static void Launch()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllText(LogPath, "Открыт не «Берег», проверка не запускалась\n");
                return;
            }
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        private static void Begin()
        {
            report.Clear();
            names.Clear();
            foreach (string state in States) names[Animator.StringToHash(state)] = state;
            failed = 0;
            until = 0;
            Application.runInBackground = true;
            Directory.CreateDirectory(Shots);
            Application.logMessageReceived += OnLog;
            bool films = SessionState.GetBool(Key + ".film", false);
            SessionState.SetBool(Key + ".film", false);
            run = films ? Film() : Steps();
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                End("Play остановили раньше времени");
                return;
            }
            if (Time.frameCount == frame || EditorApplication.timeSinceStartup < until) return;
            frame = Time.frameCount;
            try
            {
                if (run.MoveNext()) until = run.Current > 0f ? EditorApplication.timeSinceStartup + run.Current : 0;
                else End(null);
            }
            catch (Exception e)
            {
                failed++;
                End(e.ToString());
            }
        }

        private static void End(string why)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            if (why != null) report.AppendLine("ПРЕРВАНО: " + why);
            report.AppendLine(why == null && failed == 0 ? "ВСЁ СОШЛОСЬ" : "НЕ СОШЛОСЬ: " + failed);
            File.WriteAllText(LogPath, report.ToString());
            run = null;
            rolling = false;
            film?.Dispose();
            film = null;
            Time.captureFramerate = 0;
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        }

        private static void OnLog(string text, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            failed++;
            report.AppendLine("ОШИБКА В КОНСОЛИ: " + text + "\n" + stack);
        }

        private static void Is(bool right, string what)
        {
            if (!right) failed++;
            report.AppendLine((right ? "да   " : "НЕТ  ") + what);
        }

        private static string State()
        {
            AnimatorStateInfo now = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            return names.TryGetValue(now.shortNameHash, out string name) ? name : now.shortNameHash.ToString();
        }

        private static void Quiet()
        {
            FieldInfo most = typeof(EnemyBody).GetField("atOnce", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (EnemyBody enemy in EnemyBody.All) most.SetValue(enemy, 0); // сами пусть не бьют: проверяем её, а не их
        }

        /// <summary>Ждёт, пока вокруг соберутся, и поворачивает камеру туда, где их гуще.</summary>
        private static IEnumerable<float> Gather(int wanted, float reach)
        {
            input.Move = Vector2.zero;
            for (float waited = 0f; waited < 25f; waited += 0.25f)
            {
                Quiet();
                int close = 0;
                Vector3 middle = Vector3.zero;
                foreach (EnemyBody enemy in EnemyBody.All)
                {
                    Vector3 to = enemy.transform.position - combat.transform.position;
                    if (!enemy.IsAlive || !enemy.IsOnFeet || to.sqrMagnitude > reach * reach) continue;
                    close++;
                    middle += to;
                }
                if (close >= wanted && !combat.IsAttacking && !player.IsAirborne)
                {
                    middle.y = 0f;
                    var view = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
                    if (middle.sqrMagnitude > 0.1f) view.Yaw = Quaternion.LookRotation(middle).eulerAngles.y;
                    yield return 0.4f;
                    yield break;
                }
                yield return 0.25f;
            }
            report.AppendLine("     столько врагов рядом так и не собралось");
        }

        /// <summary>
        /// Жмёт кнопки по расписанию и записывает, что вышло. Буква и секунда: A ЛКМ, J прыжок, D Shift, S ПКМ коротко, H ПКМ держит 0,8 с, M бежит вперёд с самого начала.
        /// snaps — в какие секунды снять кадр.
        /// </summary>
        private static IEnumerable<float> Act(string title, string script, float length, params float[] snaps)
        {
            var keys = new List<(char key, float at)>();
            foreach (string part in script.Split(' ')) keys.Add((part[0], float.Parse(part.Substring(1), System.Globalization.CultureInfo.InvariantCulture)));
            seen.Clear();
            hits.Clear();
            peak = torn = longest = 0f;
            report.AppendLine("— " + title + ": " + script);
            float clock = 0f, held = -1f, ground = combat.transform.position.y;
            string lastStrike = null, lastState = null;
            float since = 0f;
            int snap = 0;
            while (clock < length)
            {
                input.AttackPressed = input.JumpPressed = input.DashPressed = input.ShotPressed = false;
                input.Move = Vector2.zero;
                foreach ((char key, float at) in keys)
                {
                    if (key == 'M' && clock >= at) input.Move = new Vector2(0f, 1f);
                    if (clock < at || clock - Time.deltaTime >= at) continue;
                    if (key == 'A') input.AttackPressed = true;
                    if (key == 'J') input.JumpPressed = true;
                    if (key == 'D') input.DashPressed = true;
                    if (key != 'S' && key != 'H') continue;
                    input.ShotPressed = true;
                    held = clock + (key == 'S' ? 0.08f : 0.8f);
                }
                input.ShotHeld = clock < held;
                yield return 0f;
                clock += Time.deltaTime;
                since += Time.deltaTime;
                longest = Mathf.Max(longest, Time.unscaledDeltaTime);

                string strike = combat.StrikeName, state = State();
                float height = combat.transform.position.y - ground;
                peak = Mathf.Max(peak, height);
                if (strike != lastStrike)
                {
                    since = 0f;
                    if (strike != null) seen.Add(strike);
                }
                if (strike != lastStrike || state != lastState)
                {
                    int aloft = 0;
                    foreach (EnemyBody enemy in EnemyBody.All)
                        if (enemy.IsAloft && (enemy.transform.position - combat.transform.position).sqrMagnitude < 9f) aloft++;
                    report.AppendLine($"     {clock:0.00} удар {strike ?? "-"}, клип {state}, высота {height:0.0}, рядом в воздухе {aloft}");
                }
                // Аниматор ушёл из клипа, пока удар ещё идёт.
                bool own = strike == null || !((strike.StartsWith("Air_") && strike != "Air_Nail_Land") || strike == "Gun_1_Jump") || state == strike || strike.StartsWith("Air_Aim");
                if (!own && since > 0.05f) torn += Time.deltaTime;
                if (state == "After_Fight") seen.Add(state);
                lastStrike = strike;
                lastState = state;
                if (snap < snaps.Length && clock >= snaps[snap])
                {
                    ScreenCapture.CaptureScreenshot($"{Shots}/{title}_{snap}.png");
                    snap++;
                }
            }
            input.ShotHeld = input.ShotPressed = input.AttackPressed = false;
            input.Move = Vector2.zero;
            var counted = new StringBuilder();
            foreach (KeyValuePair<string, int> pair in hits) counted.Append(pair.Key + " " + pair.Value + ", ");
            report.AppendLine($"     выше всего {peak:0.0} м, задела: {counted}самый длинный кадр {longest * 1000f:0} мс");
            Is(torn == 0f, "клипы ударов аниматор не обрывал" + (torn > 0f ? $", чужой клип {torn:0.00} с" : ""));
        }

        private static bool Did(params string[] strikes) => Array.TrueForAll(strikes, seen.Contains);
        private static int Of(string strike) => hits.TryGetValue(strike, out int count) ? count : 0;

        /// <summary>Каждый показанный кадр пишет в один файл подряд: такой поток картинок читает любой видеоредактор.</summary>
        private static System.Collections.IEnumerator Roll()
        {
            var shown = new WaitForEndOfFrame();
            while (film != null)
            {
                yield return shown;
                if (!rolling || film == null) continue;
                Texture2D picture = ScreenCapture.CaptureScreenshotAsTexture();
                byte[] bytes = picture.EncodeToJPG(80);
                film.Write(bytes, 0, bytes.Length);
                UnityEngine.Object.Destroy(picture);
            }
        }

        private static IEnumerator<float> Film()
        {
            Meet();
            yield return 1f;
            var hud = UnityEngine.Object.FindFirstObjectByType<EnemyCrowdHud>();
            if (hud != null) hud.enabled = false;
            film = new FileStream(Shots + "/film.mjpeg", FileMode.Create);
            Time.captureFramerate = 60;
            combat.StartCoroutine(Roll());
            foreach ((string title, string script, float length) in new[]
            {
                ("vzmyv", "J0.3 A0.35 A0.78 A1.28", 3f), ("podbros", "A0.15 S0.5 J0.87 A1.13 A1.53 A2.03", 3.7f),
                ("s_bega", "M0 J0.55 A0.6 A1.1 A1.6", 2.9f), ("dozhd", "J0.2 S0.62", 2.1f), ("gvozd", "J0.2 D0.62", 2.6f),
            })
            {
                foreach (float wait in Gather(title == "s_bega" ? 6 : 18, title == "s_bega" ? 9f : 4f)) yield return wait;
                rolling = true;
                foreach (float wait in Act(title, script, length)) yield return wait;
                rolling = false;
            }
        }

        private static void Meet()
        {
            combat = UnityEngine.Object.FindFirstObjectByType<PlayerCombat>();
            player = combat.GetComponent<PlayerController>();
            input = combat.GetComponent<PlayerInputReader>();
            animator = combat.GetComponentInChildren<Animator>();
            input.enabled = false; // дальше кнопки жмём отсюда
            input.Move = input.Look = Vector2.zero;
            combat.GetComponent<PlayerVitals>().Mortal = false;
            combat.Contacted += (name, index, victims) => hits[name] = (hits.TryGetValue(name, out int had) ? had : 0) + victims;
        }

        private static IEnumerator<float> Steps()
        {
            yield return 1f;
            Meet();

            foreach (float wait in Gather(18, 4f)) yield return wait;
            foreach (float wait in Act("1_vzmyv", "J0 A0.05 A0.45 A0.95", 3.4f, 0.14f, 0.27f, 0.5f, 0.75f, 0.92f, 1.3f, 1.52f, 1.66f)) yield return wait;
            Is(Did("Air_Launch", "Air_2", "Air_3"), "взмыв, второй и третий удар");
            Is(Of("Air_Launch") > 0 && Of("Air_2") > 0 && Of("Air_3") > 0 && Of("Air_Slam") > 0, "все попали, волна прошла");
            Is(!player.IsAirborne && (State() == "Idle" || State() == "Jump_Land"), "приземлилась, клип " + State());

            foreach (float wait in Gather(18, 4f)) yield return wait;
            foreach (float wait in Act("2_podbros", "A0 S0.35 J0.72 A0.98 A1.38 A1.88", 4.6f, 0.62f, 0.9f, 1.1f, 1.25f, 1.65f, 2.3f)) yield return wait;
            Is(Did("Gun_1", "Gun_1_Jump", "Air_1", "Air_2", "Air_3"), "подброс, прыжок следом и вся серия");
            Is(Of("Air_1") > 0 && Of("Air_2") > 0, "в воздухе попала");

            foreach (float wait in Gather(18, 4f)) yield return wait;
            foreach (float wait in Act("3_dozhd", "J0 S0.42", 3f, 0.6f, 0.75f, 0.9f)) yield return wait;
            Is(Did("Air_Rain") && Of("Air_Rain") > 3, "дождь, пуль попало " + Of("Air_Rain"));

            foreach (float wait in Gather(18, 4f)) yield return wait;
            foreach (float wait in Act("4_gvozd", "J0 D0.42", 3.2f, 0.7f, 0.95f, 1.15f, 1.3f, 1.7f)) yield return wait;
            Is(Did("Air_Nail", "Air_Nail_Fall", "Air_Nail_Land") && Of("Air_Nail_Land") > 0, "гвоздь, волна задела " + Of("Air_Nail_Land"));

            foreach (float wait in Gather(18, 4f)) yield return wait;
            foreach (float wait in Act("5_pricel_i_udar", "J0 H0.4 A0.8", 3.4f, 0.75f, 1.05f)) yield return wait;
            Is(Did("Aim", "Air_1"), "прицел в воздухе прерван ударом");

            foreach (float wait in Gather(6, 9f)) yield return wait;
            foreach (float wait in Act("6_s_bega", "M0 J0.6 A0.65 A1.15", 3f, 0.72f, 0.9f, 1.4f)) yield return wait;
            Is(Did("Air_Launch_Run", "Air_2"), "взмыв с бега и второй удар");

            // После боя: толпа не даст побыть одной, поэтому «рядом» сжимаем до нуля.
            typeof(PlayerCombat).GetField("restRange", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(combat, 0f);
            foreach (float wait in Gather(6, 4f)) yield return wait;
            foreach (float wait in Act("7_posle_boya", "A0", 5.6f, 2.8f, 3.1f, 3.6f, 4.2f)) yield return wait;
            Is(Did("After_Fight") && State() == "Idle", "сценка сыграла и вернулась в стойку, клип " + State());
        }
    }
}
