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
    /// Проверка роботов без рук, на открытом «Береге»: награда за испытания, окно выбора, сколько убивает каждый сам и залпом
    /// и новая вылазка. Итог в Logs/RobotCheck.log, кадры в Logs/Robots. Занимает около пяти минут.
    /// Запуск: меню Musou/Combat. Или положить рядом robots.pending.txt, тогда запустится сама, как только редактор освободится.
    /// </summary>
    public static class RobotCheck
    {
        private const string PendingPath = "Assets/Combat/Editor/robots.pending.txt", ScenePath = "Assets/Levels/Shore/Shore.unity";
        private const string LogPath = "Logs/RobotCheck.log", Shots = "Logs/Robots", Key = "Musou.RobotCheck";
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        private static readonly StringBuilder report = new StringBuilder();
        private static IEnumerator<float> steps;
        private static double calm;
        private static float until;
        private static int frame, failed, frames, quiet;
        private static float sum, worst;

        private static PlayerInputReader input;
        private static PlayerUpgrades upgrades;
        private static PlayerRobots robots;
        private static PlayerCombat combat;
        private static PlayerCamera eye;
        private static Transform hero;
        private static UpgradeMenu menu;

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

        /// <summary>Ждёт, пока редактор освободится. Чужой проверке уступает, но не вечно: та может ждать, пока закончится эта.</summary>
        private static void Wait()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                calm = EditorApplication.timeSinceStartup + 6.0;
                return;
            }
            bool alone = Directory.GetFiles("Assets", "*.pending.txt", SearchOption.AllDirectories).Length <= 1;
            if (EditorApplication.timeSinceStartup < calm + (alone ? 0.0 : 20.0)) return;
            EditorApplication.update -= Wait;
            if (!File.Exists(PendingPath)) return;
            AssetDatabase.DeleteAsset(PendingPath);
            Launch();
        }

        [MenuItem("Musou/Combat/Проверка без рук: роботы")]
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
            until = 0f;
            Application.runInBackground = true;
            EditorApplication.LockReloadAssemblies(); // рядом работают другие: их пересборка подождёт конца проверки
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
            if (input != null)
            {
                input.ShotPressed = input.AttackPressed = input.UpgradePressed = input.Clicked = false;
                input.NumberPressed = 0;
            }
            until -= Mathf.Min(Time.unscaledDeltaTime, Time.maximumDeltaTime);
            if (until > 0f) return;
            try
            {
                if (steps.MoveNext()) until = steps.Current;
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
            EditorApplication.UnlockReloadAssemblies();
            if (why != null) report.AppendLine("ПРЕРВАНО: " + why);
            report.AppendLine(why == null && failed == 0 ? "ВСЁ СОШЛОСЬ" : "НЕ СОШЛОСЬ: " + failed);
            File.WriteAllText(LogPath, report.ToString());
            steps = null;
            input = null;
            Time.timeScale = 1f;
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        }

        private static void OnLog(string text, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            failed++;
            Say("ОШИБКА В КОНСОЛИ: " + text + "\n" + stack);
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

        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        private static int Close(float reach)
        {
            int close = 0;
            foreach (EnemyBody enemy in EnemyBody.All)
                if (enemy.IsAlive && enemy.IsOnFeet && Flat(enemy.transform.position, hero.position) < reach) close++;
            return close;
        }

        private static IEnumerable<float> Gather(int amount)
        {
            for (float waited = 0f; waited < 25f && Close(6f) < amount; waited += 0.25f) yield return 0.25f;
        }

        /// <summary>Героиня стоит, убивает только робот. Меряет его темп и где стояли убитые.</summary>
        private static IEnumerable<float> Alone(string name, float seconds, float expected, bool shoot)
        {
            foreach (float wait in Gather(35)) yield return wait;
            yield return 1f;
            int killed = 0, near = 0;
            float closest = 99f, farthest = 0f, blade = combat.BladeReach;
            Action<EnemyBody> look = enemy =>
            {
                Vector3 to = enemy.transform.position - hero.position;
                to.y = 0f;
                killed++;
                closest = Mathf.Min(closest, to.magnitude);
                farthest = Mathf.Max(farthest, to.magnitude);
                if (to.magnitude < blade - 0.7f && Vector3.Angle(hero.forward, to) < 100f) near++; // запас: пока очередь летит, враг успевает подойти
            };
            EnemyBody.Killed += look;
            Pace();
            float began = Time.time;
            int shots = 0;
            while (Time.time - began < seconds)
            {
                if (shoot && shots < 6 && Time.time - began > 3f + shots * 0.37f) Shot($"{name}_{shots++}");
                yield return 0f;
            }
            EnemyBody.Killed -= look;
            float rate = killed / (Time.time - began);
            Is(Mathf.Abs(rate - expected) < expected * 0.2f, $"{name}: сам убивает {rate:0.00} в секунду, по диздоку {expected:0.00}; от {closest:0.0} до {farthest:0.0} м, под клинком {near} из {killed}; {Pace()}");
        }

        /// <summary>Шесть ПКМ подряд с паузами. Меряет, скольких на каждый убивает залп.</summary>
        private static IEnumerable<float> Salvo(string name, Robot robot, int presses)
        {
            int before = robot.VolleyKills;
            for (int i = 0; i < presses; i++)
            {
                foreach (float wait in Gather(35)) yield return wait;
                input.ShotPressed = true;
                yield return 0f;
                for (int k = 0; i == 0 && k < 7; k++)
                {
                    yield return 0.1f;
                    Shot($"{name}_{k}");
                }
                yield return 1.4f;
            }
            Say($"     {name}: залпом убивает {(robot.VolleyKills - before) / (float)presses:0.0} на одно ПКМ");
            Is(robot.VolleyKills > before, name + ": на ПКМ бьёт вместе с ней");
        }

        /// <summary>Все шесть зарядов подряд, оба робота: самый тяжёлый залп.</summary>
        private static IEnumerable<float> Volleys(Robot gun, Robot saw)
        {
            yield return 12f; // заряды вернулись
            foreach (float wait in Gather(35)) yield return wait;
            int before = gun.VolleyKills + saw.VolleyKills;
            Pace();
            for (int i = 0; i < 6; i++)
            {
                input.ShotPressed = true;
                yield return 0f;
                yield return 0.17f;
            }
            yield return 1.2f;
            Say($"     шесть ПКМ подряд: залпами убито {gun.VolleyKills + saw.VolleyKills - before}; {Pace()}");
        }

        private static IEnumerator<float> Steps()
        {
            yield return 1f;
            upgrades = UnityEngine.Object.FindFirstObjectByType<PlayerUpgrades>();
            robots = UnityEngine.Object.FindFirstObjectByType<PlayerRobots>();
            menu = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>();
            eye = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
            var map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            Is(robots != null, "компонент на героине");
            if (robots == null) yield break;
            hero = robots.transform;
            combat = robots.GetComponent<PlayerCombat>();
            var vitals = robots.GetComponent<PlayerVitals>();
            input = robots.GetComponent<PlayerInputReader>();
            input.enabled = false;
            input.Move = input.Look = Vector2.zero;
            vitals.Mortal = false;
            ShoreRun run = map.Run;

            Is(robots.Flying.Count == 0, "вначале роботов нет");
            vitals.Begin();

            // ───────── Первая награда: выбор ─────────
            foreach (float wait in Gather(25)) yield return wait;
            vitals.Mortal = true;
            run.Skip();
            float opened = 0f;
            while (!menu.IsOpen && opened < 4f)
            {
                opened += Time.unscaledDeltaTime;
                yield return 0f;
            }
            float matter = vitals.Materiality;
            Is(menu.IsOpen && Time.timeScale == 0f && robots.Choice.Count == 2, $"после испытания окно открылось само через {opened:0.0} с, в нём двое");
            input.NumberPressed = 1;
            yield return 0f;
            yield return 0.4f;
            Is(robots.Flying.Count == 0, "случайное нажатие в первый миг не считается");
            yield return 0.6f;
            Shot("01_choice");
            yield return 0.3f;
            Is(vitals.Materiality == matter, "пока выбирает, материальность не тает");
            input.UpgradePressed = true;
            yield return 0f;
            yield return 0.5f;
            bool shut = !menu.IsOpen && Time.timeScale == 1f && robots.Choice.Count == 2;
            Shot("02_reminder");
            yield return 2f;
            Is(shut && !menu.IsOpen, "Tab закрыл, само больше не открывается");
            input.UpgradePressed = true;
            yield return 0f;
            yield return 1f;
            input.NumberPressed = 1;
            yield return 0f;
            yield return 0.6f;
            vitals.Mortal = false;
            Is(!menu.IsOpen && Time.timeScale == 1f && robots.Flying.Count == 1 && robots.Flying[0] is RobotGun, "взяла пулемёт, окно закрылось");

            // ───────── Пулемёт ─────────
            float share = upgrades.Level + upgrades.Share;
            int kills = run.Kills;
            foreach (float wait in Alone("03_gun", 40f, 1f, true)) yield return wait;
            Is(upgrades.Level + upgrades.Share > share && run.Kills > kills, $"убитые им дают опыт и считаются в вылазке: {run.Kills - kills}");
            foreach (float wait in Salvo("04_gun_volley", robots.Flying[0], 6)) yield return wait;

            // ───────── Вторая награда: оставшийся ─────────
            run.Skip();
            yield return 1f;
            Shot("06_news");
            yield return 1.5f;
            Is(robots.Flying.Count == 2 && robots.Flying[1] is RobotSaw && !menu.IsOpen, "за второе испытание сама прилетела пила, окна не было");

            // ───────── Пила ─────────
            var flying = (List<Robot>)typeof(PlayerRobots).GetField("flying", Hidden).GetValue(robots);
            var since = (List<float>)typeof(PlayerRobots).GetField("since", Hidden).GetValue(robots);
            Robot gun = flying[0];
            gun.Body.gameObject.SetActive(false);
            flying.RemoveAt(0);
            since.RemoveAt(0);
            foreach (float wait in Alone("07_saw", 40f, 1f, true)) yield return wait;
            foreach (float wait in Salvo("08_saw_volley", flying[0], 6)) yield return wait;
            Is(!((RobotSaw)flying[0]).IsFlying && Flat(flying[0].Body.position, hero.position) < combat.BladeReach + 2f, "вернулась на круг");

            // ───────── Сколько стоят двое ─────────
            gun.Body.gameObject.SetActive(true);
            flying.Insert(0, gun);
            since.Insert(0, 5f);
            gun.Shift(hero.position + Vector3.up * 2f - gun.Body.position);
            float with = 0f, without = 0f;
            for (int turn = 0; turn < 6; turn++)
            {
                robots.enabled = turn % 2 == 0;
                yield return 0.5f;
                Pace();
                yield return 2.5f;
                if (robots.enabled) with += 1000f * sum / frames;
                else without += 1000f * sum / frames;
            }
            robots.enabled = true;
            Say($"     цена двоих: кадр {with / 3f:0.0} мс с ними и {without / 3f:0.0} без них, врагов {UnityEngine.Object.FindFirstObjectByType<EnemyCrowd>().Count}");
            foreach (float wait in Volleys(gun, flying[1])) yield return wait;

            // ───────── Эффекты с ПКМ ─────────
            var effects = robots.GetComponent<PlayerEffects>();
            var runs = new Dictionary<Effect, int>();
            var most = new Dictionary<Effect, int>();
            int hers = 0;
            Action<PressKey, Effect, int> look = (key, effect, taken) =>
            {
                runs[effect] = (runs.TryGetValue(effect, out int had) ? had : 0) + 1;
                most[effect] = Mathf.Max(most.TryGetValue(effect, out int top) ? top : 0, taken);
                if (key == PressKey.Shot) hers++;
            };
            effects.Ended += look;
            foreach (Effect effect in effects.All)
            {
                foreach (float wait in Gather(35)) yield return wait;
                foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) upgrades.Put(upgrade, upgrade.Key == PressKey.Shot && upgrade.Effect == effect ? 1 : 0);
                float began = Time.time;
                for (int shots = 0; Time.time - began < 7f;)
                {
                    if (shots < 3 && Time.time - began > 2f + shots * 0.6f) Shot($"09_{effect.GetType().Name}_{shots++}");
                    yield return 0f;
                }
                foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) upgrades.Put(upgrade, 0);
                for (float waited = 0f; waited < 9f && effects.Playing > 0; waited += 0.1f) yield return 0.1f;
                int times = runs.TryGetValue(effect, out int got) ? got : 0, top = most.TryGetValue(effect, out int best) ? best : 0, row = effects.Count(effect, PressKey.Attack, 1);
                Is(times >= 6 && top > 0 && top <= row, $"роботы бьют эффектом с ПКМ, {effect.Name}: за 7 с сработал {times} раз, цепляет до {top} из {row}");
            }
            // Ядро с «Канонадой»: роботы стреляют столькими же, сколько она с ПКМ.
            foreach (float wait in Gather(35)) yield return wait;
            foreach (PlayerUpgrades.Upgrade extra in upgrades.Extras)
                if (extra.Key == PressKey.Shot)
                {
                    upgrades.Put(extra.Main, 1);
                    upgrades.Put(extra, 5);
                    most[extra.Effect] = 0;
                    float began = Time.time;
                    for (int shots = 0; Time.time - began < 7f;)
                    {
                        if (shots < 3 && Time.time - began > 2f + shots * 0.6f) Shot($"09_volley_{shots++}");
                        yield return 0f;
                    }
                    upgrades.Put(extra.Main, 0);
                    for (float waited = 0f; waited < 9f && effects.Playing > 0; waited += 0.1f) yield return 0.1f;
                    int alone = effects.Count(extra.Effect, PressKey.Attack, 1), all = effects.Count(extra.Effect, PressKey.Shot, PressKey.Attack, 1, 5);
                    Is(most[extra.Effect] > alone && most[extra.Effect] <= all, $"роботы бьют и вторую карточку, {extra.Name}: цепляет до {most[extra.Effect]} из {all}, без неё {alone}");
                }
            // Залп вместе с ней второй раз не запускает.
            FieldInfo pace = typeof(PlayerRobots).GetField("every", Hidden);
            object every = pace.GetValue(robots);
            pace.SetValue(robots, 60f);
            yield return 2f;
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) upgrades.Put(upgrade, upgrade.Key == PressKey.Shot && upgrade.Effect is Lightning ? 1 : 0);
            hers = 0;
            // Не сошлось: по строке видно, был ли выстрел, в кого и сколько оставалось зарядов.
            int fired = 0;
            string how = "";
            Action<EnemyBody, Vector3> onFired = (mark, at) =>
            {
                fired++;
                how += mark != null ? $" в цель за {Flat(mark.transform.position, hero.position):0.0} м;" : " мимо;";
            };
            combat.Fired += onFired;
            for (int i = 0; i < 9 && fired < 3; i++) // кулак врага срывает и начатый выстрел
            {
                foreach (float wait in Gather(35)) yield return wait;
                how += $" [{Close(6f)} рядом, зарядов {hero.GetComponent<PlayerCharges>().Left}]";
                input.ShotPressed = true;
                yield return 0f;
                yield return 2f;
            }
            combat.Fired -= onFired;
            Is(fired == 3 && hers == 3, $"три ПКМ вместе с двумя роботами: молния сработала {hers} раза, выстрелов {fired}:{how}");
            pace.SetValue(robots, every);
            effects.Ended -= look;
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) upgrades.Put(upgrade, 0);

            // ───────── Бег ─────────
            input.Move = Vector2.up;
            float lag = 0f;
            for (float began = Time.time; Time.time - began < 3f;)
            {
                lag = Mathf.Max(lag, Vector3.Distance(gun.Body.position, hero.position));
                if (Time.frameCount % 40 == 0) Shot($"10_run_{Time.frameCount % 400 / 40}");
                yield return 0f;
            }
            input.Move = Vector2.zero;
            Is(lag < 6f, $"на бегу не отстаёт дальше {lag:0.0} м");

            // ───────── Новая вылазка ─────────
            map.Next();
            yield return 0.5f;
            Is(robots.Flying.Count == 0 && GameObject.Find("Робот: пулемёт") == null, "новая карта: роботов снова нет");
            vitals.Begin();
            run.Skip();
            run.Skip();
            yield return 2.2f;
            Is(menu.IsOpen && robots.Choice.Count == 2, "оба испытания подряд: выбор один");
            yield return 0.6f;
            input.NumberPressed = 2;
            yield return 0f;
            yield return 0.8f;
            Is(!menu.IsOpen && robots.Flying.Count == 2 && robots.Flying[0] is RobotSaw && robots.Flying[1] is RobotGun, "взяла пилу, пулемёт прилетел следом");
            vitals.Mortal = true;
            for (int i = 0; i < 25; i++) vitals.TakeBlow(false);
            yield return 1.5f;
            Is(vitals.IsDead, "погибла");
            Shot("12_death");
            for (float waited = 0f; waited < 12f && vitals.IsDead; waited += 0.2f) yield return 0.2f;
            vitals.Mortal = false;
            yield return 0.5f;
            Is(robots.Flying.Count == 0, "смерть: роботов снова нет");
        }

    }
}
