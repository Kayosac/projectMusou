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
    /// Проверка вылазки без рук, на открытом «Береге»: где встали испытания и источники тока, как их берут, выносят и теряют, видна ли метка выхода,
    /// сколько минут рубить круг, пустеет ли он, раскидывает ли волна, что бывает после экрана с итогом, как злеет орда и можно ли от неё уйти. Итог в Logs/RunCheck.log, кадры в Logs/Run.
    /// Ток она пишет в свой файл Logs/RunCheck.current.json и оставляет его второй проверке, «ток после перезапуска»: та читает его уже в новом запуске игры.
    /// Слово horde в Logs/RunCheck.only оставляет одну орду, under только выход и смерть под ней, пустой файл гоняет всё.
    /// Запуск: меню Musou/Shore. Или положить рядом run.pending.txt, тогда запустится сама, как только редактор освободится.
    /// </summary>
    public static class RunCheck
    {
        private const string PendingPath = "Assets/Levels/Shore/Editor/run.pending.txt", ScenePath = "Assets/Levels/Shore/Shore.unity";
        private const string LogPath = "Logs/RunCheck.log", Shots = "Logs/Run", Key = "Musou.RunCheck", AgainKey = "Musou.RunCheck.Again";
        private const string PursePath = "Logs/RunCheck.current.json", AgainPath = "Logs/RunCheck2.log", OnlyPath = "Logs/RunCheck.only";

        private static readonly StringBuilder report = new StringBuilder();
        private static IEnumerator<float> steps;
        private static double until, calm, opened;
        private static bool chosen, again;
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
                if (state == PlayModeStateChange.EnteredEditMode) RunPurse.Place = null;
                if (state != PlayModeStateChange.EnteredPlayMode) return;
                again = SessionState.GetBool(AgainKey, false);
                if (!again && !SessionState.GetBool(Key, false)) return;
                SessionState.SetBool(Key, false);
                SessionState.SetBool(AgainKey, false);
                Begin();
            };
            // Раньше, чем проснётся сцена: она читает ток сразу.
            if (SessionState.GetBool(Key, false) || SessionState.GetBool(AgainKey, false)) RunPurse.Place = PursePath;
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
            if (File.Exists(PursePath)) File.WriteAllText(PursePath, "{}");
            SessionState.SetBool(Key, true);
            RunPurse.Place = PursePath;
            EditorApplication.EnterPlaymode();
        }

        [MenuItem("Musou/Shore/Проверка без рук, ток после перезапуска")]
        private static void LaunchAgain()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath || !File.Exists(PursePath))
            {
                File.WriteAllText(AgainPath, "Открыт не «Берег» или не было первой проверки, эта не запускалась\n");
                return;
            }
            SessionState.SetBool(AgainKey, true);
            RunPurse.Place = PursePath;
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
            steps = again ? Restarted() : Steps();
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
            File.WriteAllText(again ? AgainPath : LogPath, report.ToString());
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
            File.WriteAllText(again ? AgainPath : LogPath, report.ToString());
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

        private static RunSources.Source Find(string name)
        {
            foreach (RunSources.Source source in map.Run.Sources.All) if (source.Row.Name == name) return source;
            return null;
        }

        /// <summary>Ставит её рядом с источником, в стороне aside от него, лицом к нему. Возвращает на землю под этим местом.</summary>
        private static void Beside(RunSources.Source source, Vector3 aside)
        {
            Transform home = source.Home;
            if (map.Living) map.Space.Jump(Body(home));
            Vector3 at = home.TransformPoint(source.At + aside);
            if (Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out RaycastHit floor, 12f, 1, QueryTriggerInteraction.Ignore)) at = floor.point;
            Put(home, home.InverseTransformPoint(at), new Vector3(-aside.x, 0f, -aside.z));
        }

        private static int Taken()
        {
            int taken = 0;
            foreach (RunSources.Source source in map.Run.Sources.All) if (source.IsTaken) taken++;
            return taken;
        }

        /// <summary>Доводит до ворот хранилища и ждёт, пока вылазка кончится.</summary>
        private static IEnumerator<float> Leave()
        {
            Transform vault = map.Space.Bodies[0].Home;
            Put(vault, new Vector3(0f, 0f, -4f), Vector3.forward);
            yield return 0.8f;
            for (float began = Time.time; !map.Run.IsWon && Time.time - began < 8f;)
            {
                eye.Yaw = Quaternion.LookRotation(vault.forward).eulerAngles.y;
                input.Move = Vector2.up;
                yield return 0f;
            }
            input.Move = Vector2.zero;
        }

        private static float Flat(Vector3 way) => new Vector2(way.x, way.z).magnitude;

        private static int counted;
        private static float last;

        private static void Materiality() => typeof(PlayerVitals).GetProperty("Materiality").SetValue(vitals, 1f);

        private static void Count()
        {
            if (vitals.Health < last - 0.001f) counted++;
            last = vitals.Health;
        }

        /// <summary>Считает попадания, а умереть не даёт: после каждого здоровье снова полное.</summary>
        private static void Endure()
        {
            Materiality();
            if (vitals.Mortal) Count();
            Health(1f);
            last = 1f;
            vitals.Mortal = true;
        }

        /// <summary>Где сейчас все, кто бежит издалека.</summary>
        private static Dictionary<int, Vector3> Places()
        {
            var places = new Dictionary<int, Vector3>();
            for (int i = 0; i < crowd.Count; i++)
            {
                CrowdAgent a = crowd[i];
                if (a.Birth == 0 && a.Held == 0 && a.Fall == 0f && Vector3.Distance(a.Pos, hero.transform.position) > 14f) places[a.Id] = a.Pos;
            }
            return places;
        }

        /// <summary>С какой скоростью бегут девять из десяти, какая доля стоит на месте вдали от неё и сколько сорвалось.</summary>
        private static void Measure(Dictionary<int, Vector3> was, float seconds, ref float fast, ref float stuck, ref int fell)
        {
            var paces = new List<float>();
            int still = 0;
            for (int i = 0; i < crowd.Count; i++)
            {
                CrowdAgent a = crowd[i];
                if (a.Fall < 0f && a.Pos.y < -4f) fell++;
                if (a.Held != 0 || a.Fall < 0f || !was.TryGetValue(a.Id, out Vector3 before)) continue;
                float pace = Vector3.Distance(a.Pos, before) / seconds;
                paces.Add(pace);
                if (pace < 0.4f) still++;
            }
            paces.Sort();
            fast += paces.Count > still ? paces[still + (int)((paces.Count - still) * 0.6f)] : 0f; // стоящие в очереди скорость не портят
            stuck += paces.Count > 0 ? still / (float)paces.Count : 0f;
        }

        /// <summary>Вторая проверка: игру запустили заново, ток и пустые источники должны прочитаться с диска.</summary>
        private static IEnumerator<float> Restarted()
        {
            yield return 1f;
            map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            ShoreRun run = map.Run;
            Is(run.Purse.Total == 5 && run.Purse.IsSpent("road.car.middle") && run.Sources.Carried == 0, $"после перезапуска тока всего {run.Purse.Total}, вынесенный источник помнит");
            for (int i = 0; i < 12 && Find("road.car.middle") == null; i++)
            {
                map.Next();
                yield return 0.5f;
            }
            Is(Find("road.car.middle").IsSpent && Find("road.car.north").IsFull, "на карте он пуст, остальные полные");
            const string torn = "Logs/RunCheck.torn.json";
            File.WriteAllText(torn, "{ \"total\": 7, \"spe");
            var purse = new RunPurse();
            purse.Open(torn);
            Is(purse.Total == 0 && File.Exists(torn + ".broken"), "испорченный файл игру не ломает и отложен в сторону");
        }

        /// <summary>Ступени орды, бег от неё, выход и смерть под ней.</summary>
        private static IEnumerator<float> Horde()
        {
            ShoreRun run = map.Run;
            // ───────── Орда ─────────
            Is(run.Horde.Now == 0 && Mathf.Abs(run.TimeLeft - 900f) < 5f && crowd.Haste == 1f && Mathf.Abs(vitals.Sting - 1f) < 0.01f && EnemyBody.Fury.AtOnce == 3, $"таймер до орды: осталось {run.TimeLeft:0} с, ступень первая");
            run.Sources.Refill();
            Transform road = Find("road.car.middle")?.Home;
            for (int i = 0; i < 12 && road == null; i++)
            {
                map.Next();
                yield return 0.5f;
                road = Find("road.car.middle")?.Home;
            }
            var hits = new int[4];
            for (int stage = 0; stage < 4; stage++)
            {
                if (stage > 0)
                {
                    run.Hurry(5f);
                    float left = run.Horde.Next - run.Seconds;
                    for (float began_ = Time.time; run.Horde.Now < stage && Time.time - began_ < 8f;) yield return 0f;
                    RunHorde.Stage rules = run.Horde.Stages[stage];
                    float want = rules.speed > 0f ? rules.speed : crowd.BaseSpeed;
                    Is(Mathf.Abs(left - 5f) < 0.1f && run.Horde.Now == stage, $"F6: через пять секунд ступень {stage + 1}, на вылазке {run.Seconds / 60f:0.00} мин");
                    Is(Mathf.Abs(crowd.Haste * crowd.BaseSpeed - want) < 0.01f && Mathf.Abs(vitals.Blows / vitals.Sting - rules.blows) < 0.01f && EnemyBody.Fury.AtOnce == rules.atOnce && EnemyBody.Fury.Often == rules.often, $"числа ступени дошли: бегут {want:0.0} м/с, убивают за {vitals.Blows / vitals.Sting:0}, замахиваются до {EnemyBody.Fury.AtOnce} и чаще в {EnemyBody.Fury.Often:0.0}");
                    bool torn = false;
                    for (int i = 0; i < 6; i++)
                    {
                        yield return 0f;
                        torn |= run.IsTorn;
                        Shot($"horde_{stage + 1}_tear_{i}");
                    }
                    Is(torn && Time.timeScale == 1f, "экран рвётся, игра идёт");
                    yield return 1.5f;
                    Is(!run.IsTorn, "и отпустил");
                }
                // Дорога: длинная и ровная, видно и скорость, и кто застрял.
                Put(road, new Vector3(ShoreRoad.Middle - 2.3f, 0f, 40f), Vector3.back);
                yield return 4f;
                Pace();
                (float fast, float stuck, int fell) = (0f, 0f, 0);
                int samples = 0;
                for (int i = 0; i < 6; i++)
                {
                    Vector3 hop = new Vector3(ShoreRoad.Middle - 2.3f, 0f, i % 2 == 0 ? -40f : 40f);
                    Put(road, hop, Vector3.forward);
                    yield return 1.2f;
                    Dictionary<int, Vector3> was = Places();
                    float at = Time.time;
                    yield return 0.4f;
                    Measure(was, Time.time - at, ref fast, ref stuck, ref fell);
                    samples++;
                }
                float wants = run.Horde.Stages[stage].speed > 0f ? run.Horde.Stages[stage].speed : crowd.BaseSpeed;
                Is(fast / samples > wants * 0.8f && fast / samples < wants * 1.6f, $"ступень {stage + 1}: бегут {fast / samples:0.0} м/с при заданных {wants:0.0}, стоят вдали {stuck / samples * 100f:0}%, сорвалось с края {fell}, врагов {crowd.Count}; {Pace()}");
                // Стоит десять секунд среди толпы.
                Put(road, new Vector3(ShoreRoad.Middle - 2.3f, 0f, 20f), Vector3.back);
                for (float began_ = Time.time; Time.time - began_ < 15f && Close(4f) < 6;) yield return 0.2f;
                counted = 0;
                var swinging = new HashSet<EnemyBody>();
                int most = 0;
                for (float began_ = Time.time; Time.time - began_ < 20f;)
                {
                    Endure();
                    foreach (EnemyBody enemy in EnemyBody.All)
                        if (!enemy.IsSwinging) swinging.Remove(enemy);
                        else if (swinging.Add(enemy)) hits[stage]++;
                    most = Mathf.Max(most, swinging.Count);
                    yield return 0f;
                }
                vitals.Mortal = false;
                Shot($"horde_{stage + 1}_stands");
                Say($"     стоит 20 с: замахнулись {hits[stage]} раз, сразу до {most}, попали {counted}; {Pace()}");
                yield return 0.3f;
            }
            Is(hits[1] > hits[0] * 1.5f, $"замахиваются чаще: {hits[0]}, {hits[1]}, {hits[2]}, {hits[3]} замахов за 20 с");
            Is(run.TimeLeft < 0f && !run.IsWon, $"после нуля вылазка идёт, таймер считает вверх: {-run.TimeLeft:0} с");

            // Бежит от неё: обычным бегом, на «Разгоне», на «Пуле». Дорога прямая, толпа и сзади, и навстречу.
            MethodInfo shift = typeof(PlayerController).GetMethod("SetGear", BindingFlags.Instance | BindingFlags.NonPublic);
            var caught = new float[3];
            for (int gear = 0; gear < 3; gear++)
            {
                const int tries = 3;
                int behind = 0;
                for (int go = 0; go < tries; go++)
                {
                    Put(road, new Vector3(ShoreRoad.Middle - 2.3f, 0f, -51f), Vector3.forward);
                    Vector3 ahead = road.TransformDirection(Vector3.forward);
                    vitals.Mortal = false;
                    for (float began_ = Time.time; Time.time - began_ < 12f && Close(12f) < 8;) yield return 0.05f;
                    counted = 0;
                    float ran = 0f;
                    bool told = false;
                    var trace = new StringBuilder();
                    float noted = -1f;
                    for (float began_ = Time.time; Time.time - began_ < 5f; ran = Time.time - began_)
                    {
                        eye.Yaw = Quaternion.LookRotation(ahead).eulerAngles.y;
                        input.Move = Vector2.up;
                        // Обычный бег держим на нуле, иначе через полторы секунды он сам станет разгоном. Передачи только включаем в начале.
                        if (gear == 0 && hero.Gear > 0 || gear > 0 && ran < 0.3f && hero.Gear != gear || gear == 1 && hero.Gear > 1) shift.Invoke(hero, new object[] { gear });
                        if (ran > 1f) Endure(); // первую секунду выбирается из толпы
                        if (go == 0 && ran - noted > 0.25f)
                        {
                            noted = ran;
                            Vector3 on = road.InverseTransformPoint(hero.transform.position);
                            trace.Append($" {hero.Gear}/{hero.PlanarVelocity.magnitude:0}({on.x:0},{on.y:0.0},{on.z:0}){(hero.IsAirborne ? "^" : "")}{(hero.IsHurt ? "!" : "")}[{Close(4f)}]");
                        }
                        if (go == 0 && Mathf.Abs(ran - 2.5f) < 0.02f) Shot($"horde_run_{gear}");
                        if (counted > 0 && gear > 0 && !told)
                        {
                            told = true;
                            Say($"     попали на {ran:0.0} с, передача {hero.Gear}, скорость {hero.PlanarVelocity.magnitude:0}");
                        }
                        yield return 0f;
                    }
                    input.Move = Vector2.zero;
                    if (go == 0) Say("     путь:" + trace);
                    vitals.Mortal = false;
                    caught[gear] += counted / (float)tries;
                    behind += Close(8f);
                }
                Say($"     передача {gear}: за 4 с бега попали {caught[gear]:0.0} раз, рядом в конце {behind / tries}");
            }
            Is(caught[0] >= 1f && caught[0] > caught[1] && caught[1] <= 1f && caught[2] <= 1f, $"обычный бег орда догоняет, от разогнанной отстаёт: {caught[0]:0.0}, {caught[1]:0.0}, {caught[2]:0.0}");

            // Кадр в самой гуще, с полным билдом: два разных набора эффектов по полминуты.
            var upgrades = hero.GetComponent<PlayerUpgrades>();
            var effects = hero.GetComponent<PlayerEffects>();
            for (int from = -1; from < effects.All.Count; from += from < 0 ? 1 : 4)
            {
                int built = 0;
                if (from >= 0)
                {
                    foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) upgrades.Put(upgrade, 0); // место на кнопке одно
                    for (int key = 0; key < PressKeys.All.Length; key++)
                        foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
                            if (upgrade.Key == PressKeys.All[key] && upgrade.Effect == effects.All[(from + key) % effects.All.Count] && upgrades.Put(upgrade, 5)) built++;
                    foreach (PlayerUpgrades.Upgrade extra in upgrades.Extras) upgrades.Put(extra, 5);
                    foreach (PlayerUpgrades.Upgrade passive in upgrades.Passives) upgrades.Put(passive, 5);
                }
                Put(road, new Vector3(ShoreRoad.Middle - 2.3f, 0f, 20f), Vector3.back);
                for (float began_ = Time.time; Time.time - began_ < 15f && Close(5f) < 10;) yield return 0.2f;
                int fallen = run.Kills, turn = 0;
                float fought = Time.time, next = 0f;
                Pace();
                while (Time.time - fought < 30f)
                {
                    Materiality();
                    Health(1f);
                    if (Time.time - fought >= next)
                    {
                        int act = ++turn % 8;
                        if (act == 5) input.ShotPressed = true;
                        else if (act == 6) input.DashPressed = true;
                        else if (act == 7) input.JumpPressed = true;
                        else input.AttackPressed = true;
                        next = Time.time - fought + (act == 7 ? 1.5f : act == 6 ? 0.6f : 0.35f);
                    }
                    yield return 0f;
                }
                float mean = 1000f * sum / Mathf.Max(frames, 1);
                string what = $"драка под ордой, {(from < 0 ? "без карточек" : $"полный билд с {effects.All[from].Name}, эффектов {built}")}: убийств в секунду {(run.Kills - fallen) / 30f:0.0}, врагов {crowd.Count}, {Pace()}";
                if (from < 0) Say("     " + what);
                else Is(mean < 16f && built == PressKeys.All.Length, what);
                Shot($"horde_fight_{from + 1}");
                yield return 1.5f;
            }
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) upgrades.Put(upgrade, 0);
        }

        /// <summary>Выход и смерть под смертельной ордой.</summary>
        private static IEnumerator<float> UnderHorde()
        {
            ShoreRun run = map.Run;
            for (int i = 0; i < 12 && Find("road.car.middle") == null; i++)
            {
                map.Next();
                yield return 0.5f;
            }
            for (int stage = run.Horde.Now + 1; stage < 4; stage++)
            {
                run.Hurry(0f);
                yield return 0.2f;
            }
            var felt = new StringBuilder();
            Action<string, int, int> feel = (name, touch, victims) => felt.Append($" {name}/{victims}({Flat(hero.transform.position - Find("road.car.middle").Heart):0.0})");
            var combat = hero.GetComponent<PlayerCombat>();
            combat.Contacted += feel;
            // Выход во время орды.
            Beside(Find("road.car.middle"), new Vector3(-2.6f, 0f, 0f));
            yield return 0.6f;
            for (int i = 0; i < 60 && !Find("road.car.middle").IsTaken; i++) // удары орды сбивают замах
            {
                if (i % 15 == 14) Beside(Find("road.car.middle"), new Vector3(-2.6f, 0f, 0f)); // оттеснили
                input.AttackPressed = true;
                yield return 0.35f;
            }
            for (IEnumerator<float> walk = Leave(); walk.MoveNext();) yield return walk.Current;
            Is(run.IsWon && run.Purse.Total == 5 && run.TimeLeft < 0f && Time.timeScale == 0f, $"вышла под ордой, вынесла, всего {run.Purse.Total}; касания:{felt}");
            combat.Contacted -= feel;
            yield return 2.2f;
            Shot("horde_page");
            yield return 0.3f;
            int seed = map.Seed;
            input.Clicked = true;
            yield return 0f;
            yield return 0f;
            yield return 0f;
            Is(map.Seed == seed + 1 && !run.IsWon && run.Horde.Now == 0 && run.TimeLeft > 895f && crowd.Haste == 1f && Mathf.Abs(vitals.Sting - 1f) < 0.01f, "новая вылазка: ступень первая, толпа обычная, таймер снова полный");

            // Стоит под ордой, пока не убьют.
            for (int stage = 1; stage < 4; stage++)
            {
                run.Hurry(0f);
                yield return 0.2f;
            }
            Is(run.Horde.Now == 3, "снова орда");
            for (int i = 0; i < run.Trials.Count && Close(4f) < 6; i++)
            {
                Put(run.Trials[i].Home, run.Trials[i].At, Vector3.forward); // до одного из кругов толпа бывает не доходит
                for (float began_ = Time.time; Time.time - began_ < 12f && Close(4f) < 6;) yield return 0.1f;
            }
            Shot("horde_stands");
            seed = map.Seed;
            Health(1f);
            counted = 0;
            last = 1f;
            vitals.Mortal = true;
            float stood2 = Time.time;
            while (!vitals.IsDead && Time.time - stood2 < 40f)
            {
                Materiality();
                Count();
                yield return 0f;
            }
            Count();
            Is(vitals.IsDead && counted == 4, $"стоя погибла за {Time.time - stood2:0.0} с с {counted} ударов");
            for (float waited = 0f; waited < 12f && map.Seed == seed; waited += 0.2f) yield return 0.2f;
            yield return 0.3f;
            vitals.Mortal = false;
            Is(map.Seed == seed + 1 && run.Horde.Now == 0 && run.TimeLeft > 890f && crowd.Haste == 1f && run.Purse.Total == 5, $"смерть сбросила ступень, вынесенное осталось: {run.Purse.Total}");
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

            string only = File.Exists(OnlyPath) ? File.ReadAllText(OnlyPath) : "";
            if (only.Contains("horde") || only.Contains("under"))
            {
                Say("Проверяли только орду: " + only.Trim());
                run.Sources.Refill();
                if (only.Contains("horde")) for (IEnumerator<float> horde = Horde(); horde.MoveNext();) yield return horde.Current;
                for (IEnumerator<float> under = UnderHorde(); under.MoveNext();) yield return under.Current;
                yield break;
            }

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

            // ───────── Источники ─────────
            run.Sources.Refill();
            for (int i = 0; i < 12 && Find("road.car.middle") == null; i++)
            {
                map.Next();
                yield return 0.5f;
            }
            var stood_ = new StringBuilder();
            foreach (RunSources.Source source in run.Sources.All) stood_.Append($" {source.Row.Name} {source.Row.Amount} ({source.At.x:0.0}, {source.At.y:0.0}, {source.At.z:0.0})");
            Is(run.Sources.All.Count == 8 && run.Sources.Carried == 0 && run.Purse.Total == 0, $"карта {map.Seed}, источники:{stood_}");
            Is(!run.ExitSeen, "выход открыт, но метки на нём ещё нет");
            int people = crowd.Target;
            crowd.Target = 0;
            RunSources.Source trawler = Find("seabed.trawler"), boat = Find("seabed.boat");
            Beside(trawler, new Vector3(36f, -4f, -106f)); // отсюда вылазка и начинается
            yield return 2.5f;
            Shot("20_source_far");
            yield return 0.6f; // первый снимок долгий: иначе на нём уже следующее место
            Is(Close(40f) == 0, $"толпу убрали: рядом {Close(40f)}");

            // На траулер: с палубы прыжком на крышу надстройки, и удар на пустом месте.
            ShorePose ship = ShoreSeabed.Ship;
            Put(trawler.Home, ship.Point(new Vector3(-1.6f, 0.3f, 2.4f)), ship.Turn * Vector3.right);
            yield return 0.8f;
            Shot("21_source_deck");
            input.JumpPressed = true;
            yield return 0.45f;
            for (float began_ = Time.time; Time.time - began_ < 1.6f;)
            {
                float across = ship.Unpoint(trawler.Home.InverseTransformPoint(hero.transform.position)).x;
                input.Move = across < 1.2f ? Vector2.up : Vector2.zero;
                yield return 0f;
            }
            input.Move = Vector2.zero;
            Vector3 stands = trawler.Home.InverseTransformPoint(hero.transform.position) - trawler.At;
            Is(!hero.IsAirborne && Mathf.Abs(stands.y) < 1f, $"с палубы запрыгнула к источнику: от него {new Vector2(stands.x, stands.z).magnitude:0.0} м, по высоте {stands.y:0.0}");
            Shot("22_source_near");
            input.ShotPressed = true;
            yield return 1.2f;
            Is(trawler.IsFull, "выстрел источник не берёт");
            input.AttackPressed = true;
            yield return 0.28f;
            Shot("23_source_hit");
            yield return 0.5f;
            Is(trawler.IsTaken && run.Sources.Carried == 30, $"удар на пустом острове взял траулер, несёт {run.Sources.Carried}");
            input.AttackPressed = true;
            yield return 0.8f;
            Is(run.Sources.Carried == 30, "второй раз тот же источник ничего не даёт");
            Shot("24_source_empty");

            Beside(boat, new Vector3(-1.8f, 0f, -3f));
            yield return 0.8f;
            Shot("25_boat");
            input.AttackPressed = true;
            yield return 0.8f;
            Is(boat.IsTaken && run.Sources.Carried == 40, $"маленький траулер взят от борта, несёт {run.Sources.Carried}");

            foreach (string name in new[] { "road.car.south", "road.car.north" })
            {
                RunSources.Source car = Find(name);
                Beside(car, new Vector3(-2.6f, 0f, 0f));
                yield return 0.8f;
                Shot("26_" + name);
                int had_ = run.Sources.Carried;
                input.AttackPressed = true;
                yield return 0.8f;
                Is(car.IsTaken && run.Sources.Carried == had_ + 5, $"{name} взята, несёт {run.Sources.Carried}");
            }
            // «Сквозняк»: бежит мимо машины и бьёт на ходу.
            RunSources.Source middle = Find("road.car.middle");
            Beside(middle, new Vector3(-2.3f, 0f, -13f));
            Vector3 along = middle.Home.TransformDirection(Vector3.forward);
            hero.transform.rotation = Quaternion.LookRotation(along);
            eye.Yaw = Quaternion.LookRotation(along).eulerAngles.y;
            yield return 0.4f;
            input.Move = Vector2.up;
            for (float began_ = Time.time; Time.time - began_ < 3f && middle.Home.InverseTransformPoint(hero.transform.position).z < middle.At.z - 4f;) yield return 0f;
            input.AttackPressed = true;
            yield return 0.6f;
            input.Move = Vector2.zero;
            yield return 0.5f;
            Is(middle.IsTaken && run.Sources.Carried == 55, $"«Сквозняк» мимо машины взял и её, несёт {run.Sources.Carried}, взято {Taken()}");

            // Бродячие куски. К обломку хранилища и маяку подниматься прыжками, поэтому до них она добирается сама.
            foreach ((string name, Vector3 from, Vector3 aside_, int hops) in new[]
            {
                ("scrap.sign", new Vector3(0f, 0f, -9f), new Vector3(0f, 0f, -2.4f), 0),
                ("beacon.lamp", new Vector3(0f, 0f, -14f), new Vector3(0f, 0f, -1.6f), 2),
                ("depot.shield", new Vector3(12.5f, 0f, -1.6f), new Vector3(1.6f, 0f, -1.6f), 2),
            })
            {
                RunSources.Source there = Find(name);
                int had_ = run.Sources.Carried;
                Beside(there, from);
                yield return 0.8f;
                Shot("32_" + name + "_far");
                yield return 0.4f;
                Vector3 goal = there.At + aside_;
                float lowest = there.Home.InverseTransformPoint(hero.transform.position).y, hopped = -9f, moved = 9f;
                Vector3 stoodAt = hero.transform.position;
                int jumps = 0;
                for (float began_ = Time.time; Time.time - began_ < 14f;)
                {
                    Vector3 way = goal - there.Home.InverseTransformPoint(hero.transform.position);
                    float height = way.y;
                    way.y = 0f;
                    if (way.magnitude < 0.7f && Mathf.Abs(height) < 1f && !hero.IsAirborne) break;
                    eye.Yaw = Quaternion.LookRotation(there.Home.TransformDirection(way)).eulerAngles.y;
                    input.Move = way.magnitude > 0.5f ? Vector2.up * (hero.IsAirborne || height < 0.8f ? Mathf.Clamp(way.magnitude / 5f, 0.15f, 1f) : 1f) : Vector2.zero; // у цели притормаживает
                    // Прыгает, когда упёрлась в ступень.
                    moved = Mathf.Lerp(moved, Flat(hero.transform.position - stoodAt) / Mathf.Max(Time.deltaTime, 0.001f), 0.2f);
                    stoodAt = hero.transform.position;
                    if (height > 0.8f && !hero.IsAirborne && Time.time - hopped > 0.5f && moved < 1f)
                    {
                        input.JumpPressed = true;
                        hopped = Time.time;
                        jumps++;
                    }
                    yield return 0f;
                }
                input.Move = Vector2.zero;
                Vector3 look_ = there.At - there.Home.InverseTransformPoint(hero.transform.position);
                Quaternion facing = Quaternion.LookRotation(there.Home.TransformDirection(new Vector3(look_.x, 0f, look_.z)));
                eye.Yaw = facing.eulerAngles.y;
                yield return 0.6f;
                hero.transform.rotation = facing;
                Shot("33_" + name);
                yield return 0.1f;
                look_ = there.At - there.Home.InverseTransformPoint(hero.transform.position);
                input.AttackPressed = true;
                yield return 0.8f;
                float climbed = there.Home.InverseTransformPoint(hero.transform.position).y - lowest;
                Is(there.IsTaken && run.Sources.Carried == had_ + there.Row.Amount, $"{name} взят, поднялась на {climbed:0.0} м за {jumps} прыжка, несёт {run.Sources.Carried}, до источника {new Vector2(look_.x, look_.z).magnitude:0.0} м и {look_.y:0.0} вверх");
                Shot("34_" + name + "_empty");
                yield return 0.4f;
            }
            Is(run.Sources.Carried == 110 && Taken() == 8, $"собрала весь ток карты: {run.Sources.Carried}");

            // Погибла: всё пропало, источники снова полные.
            vitals.Mortal = true;
            for (int i = 0; i < 25; i++) vitals.TakeBlow(false);
            yield return 0.3f;
            Is(vitals.IsDead && run.Sources.Carried == 0, "погибла и потеряла весь ток");
            int before = map.Seed;
            for (float waited = 0f; waited < 12f && map.Seed == before; waited += 0.2f) yield return 0.2f;
            vitals.Mortal = false;
            yield return 0.5f;
            bool all_ = true;
            foreach (RunSources.Source source in run.Sources.All) all_ &= source.IsFull;
            Is(map.Seed == before + 1 && all_ && run.Purse.Total == 0, $"после смерти источники полные, всего тока {run.Purse.Total}");

            // Разряд в толпе и вынос без единого испытания.
            crowd.Target = people;
            for (int i = 0; i < 12 && Find("road.car.middle") == null; i++)
            {
                map.Next();
                yield return 0.5f;
            }
            middle = Find("road.car.middle");
            Beside(middle, new Vector3(-2.6f, 0f, 0f));
            for (float began_ = Time.time; Time.time - began_ < 25f && Close(6f) < 15;) yield return 0.2f;
            // Сам удар достаёт до трёх метров: считаем и тех, кто стоит дальше, их мог взять только разряд.
            int felled = run.Kills, round = Close(5.5f), swept = round - Close(3.2f);
            Shot("27_crowd_before");
            input.AttackPressed = true;
            for (float began_ = Time.time; Time.time - began_ < 1.5f && !middle.IsTaken;) yield return 0f;
            for (int i = 0; i < 4; i++)
            {
                yield return 0.05f;
                Shot($"28_blast_{i}");
            }
            yield return 0.6f;
            Is(middle.IsTaken && swept > 1 && run.Kills - felled >= round * 0.8f, $"разряд в толпе: рядом было {round}, из них {swept} дальше клинка; убито и засчитано {run.Kills - felled}");
            Is(!run.ExitSeen, "метки выхода всё ещё нет");
            Transform far_ = map.Space.Bodies[0].Home;
            Put(far_, new Vector3(0f, 0f, -34f), Vector3.back);
            yield return 1.2f;
            Is(!run.ExitSeen, "стоит спиной к воротам: метки нет");
            Put(far_, new Vector3(0f, 0f, -34f), Vector3.forward);
            yield return 1.5f;
            Is(run.ExitSeen, "повернулась к воротам: метка появилась");
            Shot("29_gate_seen");
            yield return 0.3f;
            int brought = run.Sources.Carried;
            for (IEnumerator<float> walk = Leave(); walk.MoveNext();) yield return walk.Current;
            Is(run.IsWon && brought == 5 && run.Purse.Total == 5 && !run.Trials[0].IsOver && !run.Trials[1].IsOver, $"вышла без испытаний, вынесла {brought}, всего {run.Purse.Total}");
            yield return 1.8f;
            Shot("30_page");
            yield return 0.3f;
            input.Clicked = true;
            for (float waited = 0f; waited < 4f && run.IsWon; waited += 0.1f) yield return 0.1f;
            yield return 0.5f;
            for (int i = 0; i < 12 && Find("road.car.middle") == null; i++)
            {
                map.Next();
                yield return 0.5f;
            }
            Is(Find("road.car.middle").IsSpent && Find("road.car.north").IsFull && Find("seabed.trawler").IsFull && run.Sources.Carried == 0 && !run.ExitSeen, "новая вылазка: вынесенный источник пуст, остальные полные, метки выхода нет");
            Beside(Find("road.car.middle"), new Vector3(-2.6f, 0f, 0f));
            yield return 1f;
            Shot("31_spent");
            input.AttackPressed = true;
            yield return 0.8f;
            Is(run.Sources.Carried == 0, "из пустого ток не берётся");
            run.Sources.Refill();
            Is(Find("road.car.middle").IsFull && run.Purse.Total == 0, "F12 снова наполняет источники и обнуляет ток");

            // ───────── Круг ─────────
            // Всегда на одной и той же карте: бывают карты, где толпа до круга не доходит, и рубить там некого.
            typeof(ShoreMap).GetField("seed", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(map, 8);
            map.Next();
            yield return 0.5f;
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
            Is(map.Tide.Passed == 1, $"мир получил рывок; {Pace()}");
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
            yield return 0.7f;
            began = Time.time;
            while (!map.Tide.IsClosed && Time.time - began < 20f) yield return 0.2f;
            Is(map.Tide.IsClosed, $"мир сомкнулся за {Time.time - began:0.0} с; {Pace()}");
            Shot("07_exit_far");
            yield return 5f;
            Is(crowd.Press < 1.1f, "после испытаний толпа не гуще обычного");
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
            Is(run.Kills == 0 && !run.ExitSeen && !run.IsWon && run.Trials.Count == 2 && !run.Trials[0].IsOver && vitals.Health == 1f && crowd.Press == 1f, "всё началось сначала");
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

            for (IEnumerator<float> horde = Horde(); horde.MoveNext();) yield return horde.Current;
            for (IEnumerator<float> under = UnderHorde(); under.MoveNext();) yield return under.Current;

            // ───────── Ровный мир ─────────
            map.Toggle();
            yield return 1f;
            Is(run.Trials.Count == 2 && Find("seabed.trawler") != null, "в ровном мире испытания и источники тоже есть");
            Put(run.Trials[0].Home, run.Trials[0].At, Vector3.forward);
            yield return 3f;
            run.Skip();
            yield return 0.6f;
            Shot("13_flat_wave");
            Is(run.Flung > 5, $"в ровном мире волна подняла {run.Flung}");
            map.Toggle();
            yield return 1f;
        }
    }
}
