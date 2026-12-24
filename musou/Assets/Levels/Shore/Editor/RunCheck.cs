using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Проверка вылазки без рук, на открытом «Береге»: где встали испытания, сколько минут рубить круг, пустеет ли он, раскидывает ли волна,
    /// открывается ли выход, что бывает после экрана с итогом и когда вышло время. Итог в Logs/RunCheck.log, кадры в Logs/Run.
    /// Запуск: меню Musou/Shore. Или положить рядом run.pending.txt, тогда запустится сама, как только редактор освободится.
    /// </summary>
    public static class RunCheck
    {
        private const string PendingPath = "Assets/Levels/Shore/Editor/run.pending.txt", ScenePath = "Assets/Levels/Shore/Shore.unity";
        private const string LogPath = "Logs/RunCheck.log", Shots = "Logs/Run", Key = "Musou.RunCheck";

        private static readonly StringBuilder report = new StringBuilder();
        private static IEnumerator<float> steps;
        private static double until, calm, opened;
        private static bool chosen;
        private static UpgradeMenu menu;
        private static int frame, failed, frames, quiet;
        private static float sum, worst;
        private static ShoreMap map;
        private static PlayerController hero;
        private static PlayerInputReader input;
        private static PlayerVitals vitals;
        private static PlayerCamera eye;
        private static EnemyCrowd crowd;

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                SessionState.SetBool(Key, false);
                Begin();
            };
            calm = EditorApplication.timeSinceStartup + 6.0;
            if (File.Exists(PendingPath)) EditorApplication.update += Wait;
        }

        /// <summary>Ждёт, пока редактор освободится и чужие проверки закончатся.</summary>
        private static void Wait()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                calm = EditorApplication.timeSinceStartup + 6.0;
                return;
            }
            if (EditorApplication.timeSinceStartup < calm || Directory.GetFiles("Assets", "*.pending.txt", SearchOption.AllDirectories).Length > 1) return;
            EditorApplication.update -= Wait;
            if (!File.Exists(PendingPath)) return;
            AssetDatabase.DeleteAsset(PendingPath);
            Launch();
        }

        [MenuItem("Musou/Shore/Проверка без рук, вылазка целиком")]
        private static void Launch()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                File.WriteAllText(LogPath, "Открыт не «Берег», проверка не запускалась\n");
                return;
            }
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        private static void Begin()
        {
            report.Clear();
            failed = 0;
            until = 0;
            Application.runInBackground = true;
            Directory.CreateDirectory(Shots);
            Application.logMessageReceived += OnLog;
            steps = Steps();
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                End("Play остановили раньше времени");
                return;
            }
            if (Time.frameCount == frame) return;
            frame = Time.frameCount;
            frames++;
            sum += Time.unscaledDeltaTime;
            if (--quiet < 0) worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            if (input != null) input.JumpPressed = input.AttackPressed = input.ShotPressed = input.DashPressed = input.Clicked = input.ConfirmPressed = false;
            if (input != null) input.Look = Vector2.zero; // ввод выключен и помнит последнее движение мыши
            if (Chooses()) return;
            if (EditorApplication.timeSinceStartup < until) return;
            try
            {
                if (steps.MoveNext()) until = steps.Current > 0f ? EditorApplication.timeSinceStartup + steps.Current : 0;
                else End(null);
            }
            catch (Exception e)
            {
                failed++;
                End(e.ToString());
            }
        }

        /// <summary>После испытания окно с роботами открывается само и держит время. Берёт первого, проверка пока ждёт.</summary>
        private static bool Chooses()
        {
            if (input == null) return false;
            input.NumberPressed = 0;
            if (menu == null) menu = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>();
            if (menu == null || !menu.IsOpen)
            {
                if (opened > 0) until += EditorApplication.timeSinceStartup - opened;
                opened = 0;
                return false;
            }
            if (opened == 0) opened = EditorApplication.timeSinceStartup;
            double held = EditorApplication.timeSinceStartup - opened;
            if (held > 1.5 && !chosen) Shot("06_robots");
            if (held > 1.5) chosen = true;
            if (held > 2 && Time.frameCount % 20 == 0) input.NumberPressed = 1;
            return true;
        }

        private static void End(string why)
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            if (why != null) report.AppendLine("ПРЕРВАНО: " + why);
            report.AppendLine(why == null && failed == 0 ? "ВСЁ СОШЛОСЬ" : "НЕ СОШЛОСЬ: " + failed);
            File.WriteAllText(LogPath, report.ToString());
            steps = null;
            map = null;
            input = null;
            menu = null;
            opened = 0;
            chosen = false;
            Time.timeScale = 1f;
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
            Say((right ? "да   " : "НЕТ  ") + what);
        }

        private static void Say(string what)
        {
            report.AppendLine(what);
            File.WriteAllText(LogPath, report.ToString());
        }

        private static void Shot(string name)
        {
            quiet = 8; // сам снимок стоит больше 100 мс
            ScreenCapture.CaptureScreenshot($"{Shots}/{name}.png");
        }

        private static string Pace()
        {
            string text = $"кадр в среднем {1000f * sum / Mathf.Max(frames, 1):0.0} мс, худший {1000f * worst:0}";
            frames = 0;
            sum = worst = 0f;
            return text;
        }

        private static ShoreBody Body(Transform home) => map.Space.Bodies.Find(body => body.Home == home);

        /// <summary>Ставит её на кусок, в это место, лицом туда.</summary>
        private static void Put(Transform home, Vector3 at, Vector3 look)
        {
            if (map.Living) map.Space.Jump(Body(home));
            Vector3 way = home.TransformDirection(look);
            way.y = 0f;
            map.Move(home.TransformPoint(at) + Vector3.up * 0.3f, Quaternion.LookRotation(way));
            eye.Snap();
            input.Move = Vector2.zero;
        }

        private static void Health(float share) => typeof(PlayerVitals).GetProperty("Health").SetValue(vitals, share);

        /// <summary>Рубит без изысков: ЛКМ, иногда ПКМ, крутится и держится у середины круга.</summary>
        private static void Hack(ShoreTrial trial)
        {
            Vector3 to = trial.Middle - hero.transform.position;
            to.y = 0f;
            bool strays = to.magnitude > trial.Radius * 0.55f;
            if (strays) eye.Yaw = Quaternion.LookRotation(to).eulerAngles.y;
            else eye.Yaw += 55f * Time.deltaTime;
            input.Move = strays || Time.time % 1.6f < 0.5f ? Vector2.up : Vector2.zero;
            if (Time.frameCount % 11 == 0) input.AttackPressed = true;
            if (Time.time % 5f < 0.03f) input.ShotPressed = true;
        }

        private static int Close(float reach)
        {
            int close = 0;
            foreach (EnemyBody enemy in EnemyBody.All)
                if (enemy.IsAlive && enemy.IsOnFeet && (enemy.transform.position - hero.transform.position).sqrMagnitude < reach * reach) close++;
            return close;
        }

        private static IEnumerator<float> Steps()
        {
            yield return 1f;
            map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            hero = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
            input = hero.GetComponent<PlayerInputReader>();
            vitals = hero.GetComponent<PlayerVitals>();
            eye = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
            crowd = UnityEngine.Object.FindFirstObjectByType<EnemyCrowd>();
            input.enabled = false;
            vitals.Mortal = false; // рубит она тупо, а смерть проверяем отдельно
            ShoreRun run = map.Run;
            Cursor.lockState = CursorLockMode.Locked;

            // ───────── Где встали ─────────
            for (int i = 0; i < 7; i++)
            {
                if (i > 0) map.Next();
                yield return 0.5f;
                var names = new StringBuilder();
                bool good = run.Trials.Count == 2 && run.Trials[0].Home != run.Trials[1].Home;
                foreach (ShoreTrial trial in run.Trials)
                {
                    good &= trial.Home.name != "Хранилище" && trial.Home.name != map.Drift.Start.Piece.Name;
                    names.Append($" {trial.Home.name} ({trial.At.x:0}, {trial.At.z:0})");
                }
                Is(good, $"карта {map.Seed}, старт {map.Drift.Start.Piece.Name}, испытания:{names}");
            }

            // ───────── Круг ─────────
            Shot("01_far");
            yield return 0.6f;
            ShoreTrial first = run.Trials[0];
            Vector3 aside = first.At - Vector3.forward * (first.Radius + 9f);
            Put(first.Home, aside, Vector3.forward);
            yield return 2.5f;
            Shot("02_outside");
            Is(run.Inside == null, "снаружи круга она не внутри");
            yield return 0.4f;
            Put(first.Home, first.At, Vector3.forward);
            yield return 3f;
            Shot("03_empty");
            Is(run.Inside == first && first.Share < 0.05f, $"внутри круга, заполнено {first.Share:0.00}, осталось {first.Left}, врагов {crowd.Count}");
            Pace();
            Health(0.4f); // сама она не лечится, поэтому к концу круга будет столько же
            float began = Time.time, mark = 0.25f;
            int killed = run.Kills;
            while (!first.IsOver && Time.time - began < 300f)
            {
                Hack(first);
                if (first.Share >= mark)
                {
                    float went = Time.time - began;
                    Say($"     {mark * 100f:0}% за {went:0} с, убито {run.Kills - killed}, это {(run.Kills - killed) / went:0.0} в секунду; врагов {crowd.Count}, напор {crowd.Press:0.00}; {Pace()}");
                    Shot($"04_fill_{mark * 100f:0}");
                    mark += 0.25f;
                    if (mark > 0.98f) mark = 2f;
                    else if (mark > 0.9f) mark = 0.98f;
                }
                yield return 0f;
            }
            Is(first.IsOver, $"круг заполнен за {Time.time - began:0} с, убито {run.Kills - killed}, врагов {crowd.Count}");
            input.Move = Vector2.zero;
            int stood = crowd.Count;
            for (int i = 0; i < 9; i++)
            {
                yield return 0.12f;
                Shot($"05_wave_{i}");
            }
            Is(Mathf.Abs(vitals.Health - 0.4f - 1f / 3f) < 0.02f, $"вернулась треть здоровья: было 0,40, стало {vitals.Health:0.00}");
            Is(run.Trials[1].Left == (run.Settings.need + run.Settings.needStep).ToString(), $"второму кругу теперь нужно {run.Trials[1].Left}");
            Is(run.Flung > 60, $"волна подняла {run.Flung} из {stood}, рядом с ней на ногах осталось {Close(8f)}, летит {map.Herds.Flying}");
            yield return 1.2f;
            Shot("06_after");
            Is(map.Tide.Passed == 1 && !run.IsOpen, $"мир получил рывок, выход ещё закрыт; {Pace()}");
            yield return 7f;
            Say($"     после передышки врагов {crowd.Count}, напор {crowd.Press:0.00}, упало {hero.transform.position.y:0.0}");

            // ───────── Пустеет ─────────
            ShoreTrial second = run.Trials[1];
            Put(second.Home, second.At, Vector3.forward);
            yield return 3f;
            began = Time.time;
            while (second.Share < 0.25f && Time.time - began < 60f)
            {
                Hack(second);
                yield return 0f;
            }
            Is(second.Share >= 0.25f, $"второй круг: четверть за {Time.time - began:0} с");
            input.Move = Vector2.zero;
            yield return 1f;
            float had = second.Share, since = Time.time;
            killed = run.Kills;
            yield return 8f;
            float full = (Time.time - since) / Mathf.Max(had - second.Share + (run.Kills - killed) / (float)(run.Settings.need + run.Settings.needStep), 0.001f);
            // Чуть дольше заданного: на каждом пропущенном ударе мир замирает, и круг вместе с ним.
            Is(full > run.Settings.empties - 8f && full < run.Settings.empties * 1.3f, $"сам пустеет: полного хватило бы на {full:0} с");
            Shot("07_drained");

            // ───────── Выход ─────────
            Pace();
            run.Skip();
            yield return 0.2f;
            yield return 0.5f;
            Is(run.IsOpen, "оба испытания позади, выход открылся");
            began = Time.time;
            while (!map.Tide.IsClosed && Time.time - began < 20f) yield return 0.2f;
            Is(map.Tide.IsClosed, $"мир сомкнулся за {Time.time - began:0.0} с; {Pace()}");
            Shot("07_exit_far");
            yield return 5f;
            Say($"     напор {crowd.Press:0.00}, врагов {crowd.Count}, летит {map.Herds.Flying}; {Pace()}");
            Transform vault = map.Drift != null ? map.Space.Bodies[0].Home : null;
            Put(vault, new Vector3(0f, 0f, -34f), Vector3.forward);
            yield return 1.5f;
            Shot("08_gate");
            yield return 0.3f;
            int kills = run.Kills, seed = map.Seed;
            float lasted = run.Seconds;
            began = Time.time;
            while (!run.IsWon && Time.time - began < 15f)
            {
                eye.Yaw = Quaternion.LookRotation(vault.forward).eulerAngles.y;
                input.Move = Vector2.up;
                yield return 0f;
            }
            input.Move = Vector2.zero;
            Is(run.IsWon && Time.timeScale == 0f, $"добежала за {Time.time - began:0.0} с, время стоит");
            kills = run.Kills;
            lasted = run.Seconds;
            input.Clicked = true; // хвост серии ударов
            yield return 0.15f;
            Shot("09_flood");
            yield return 1.6f;
            Shot("10_page");
            Is(map.Seed == seed && run.IsWon, $"ранний клик экран не закрыл; на нём {kills} и {lasted / 60f:0.0} мин");
            yield return 0.3f;

            // ───────── Дальше сразу новая ─────────
            input.Clicked = true;
            yield return 0f;
            yield return 0f;
            yield return 0f;
            Is(map.Seed == seed + 1 && Time.timeScale == 1f && !input.Paused, $"новая карта {map.Seed}, время идёт");
            Is(run.Kills == 0 && !run.IsOpen && !run.IsWon && run.Trials.Count == 2 && !run.Trials[0].IsOver && vitals.Health == 1f && crowd.Press == 1f, "всё началось сначала");
            yield return 0.25f;
            Shot("11_clearing");
            yield return 2f;
            Shot("12_new");
            Is(hero.GetComponentInChildren<Animator>().enabled && UnityEngine.Object.FindFirstObjectByType<VitalsHud>() != null && UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>() != null, "аниматор, шкалы и уровни на месте");

            // ───────── Смерть ─────────
            run.Skip();
            yield return 1f;
            seed = map.Seed;
            vitals.Mortal = true;
            for (int i = 0; i < 25; i++) vitals.TakeBlow(false);
            Is(vitals.IsDead, "погибла");
            for (float waited = 0f; waited < 12f && map.Seed == seed; waited += 0.2f) yield return 0.2f;
            yield return 0.3f;
            vitals.Mortal = false;
            Is(map.Seed == seed + 1 && run.Seconds < 2f && !run.Trials[0].IsOver && !run.Trials[1].IsOver, "смерть начала новую вылазку, испытания целы");

            // ───────── Время вышло ─────────
            Is(run.Limit == 900f && run.TimeLeft > 890f, $"таймер на {run.Limit / 60f:0} минут, осталось {run.TimeLeft:0} с");
            Put(run.Trials[0].Home, run.Trials[0].At, Vector3.forward);
            yield return 2f;
            Shot("time_0_inside");
            yield return 0.3f;
            run.Skip();
            yield return 4f;
            run.Hurry(3f);
            yield return 1f;
            Shot("time_1_last");
            seed = map.Seed;
            for (float waited = 0f; waited < 8f && !run.IsWon; waited += 0.02f) yield return 0.02f;
            Is(run.IsWon && run.ByTime && !vitals.IsDead && Time.timeScale == 0f && run.TimeLeft == 0f, "время вышло: вылазка удалась, время стоит");
            input.Clicked = true; // хвост серии ударов
            for (int i = 0; i < 12; i++)
            {
                Shot($"time_2_glitch_{i:00}");
                yield return 0.12f;
            }
            yield return 2.5f;
            Shot("time_3_page");
            Is(map.Seed == seed && run.IsWon, "ранний клик ничего не пропустил");
            yield return 0.3f;
            input.Clicked = true;
            yield return 0f;
            yield return 0f;
            yield return 0f;
            Is(map.Seed == seed + 1 && Time.timeScale == 1f && !input.Paused && !run.IsWon && !run.ByTime && run.TimeLeft > 895f, $"новая вылазка, на таймере снова {run.TimeLeft:0} с");
            yield return 2f;
            Shot("time_4_new");
            Is(hero.GetComponentInChildren<Animator>().enabled && UnityEngine.Object.FindFirstObjectByType<VitalsHud>() != null && UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>() != null, "аниматор, шкалы и уровни на месте");

            // ───────── Ровный мир ─────────
            map.Toggle();
            yield return 1f;
            Is(run.Trials.Count == 2, "в ровном мире испытания тоже есть");
            Put(run.Trials[0].Home, run.Trials[0].At, Vector3.forward);
            yield return 3f;
            run.Skip();
            yield return 0.6f;
            Shot("13_flat_wave");
            Is(run.Flung > 5, $"в ровном мире волна подняла {run.Flung}");
            run.Skip();
            yield return 1f;
            Is(run.IsOpen, "и выход открылся");
            map.Toggle();
            yield return 1f;
        }
    }
}
