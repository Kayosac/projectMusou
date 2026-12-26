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
    /// Проверка базы без рук, на «Береге» (открыта другая сцена — откроет его и потом вернёт прежнюю): смерть, пауза и выход ведут на базу, база на новую карту, модули таскает мышью,
    /// ловит перегруз, качает питание, смотрит, что модули меняют на вылазке, и во втором запуске игры читает сохранённое. Итог в Logs/BaseCheck.log, кадры в Logs/Base.
    /// Ток и базу пишет в свои файлы Logs/BaseCheck.*.json, сохранение автора не трогает.
    /// Запуск: меню Musou/База. Или положить рядом base.pending.txt, тогда запустится сама, как только редактор освободится.
    /// </summary>
    public static class BaseCheck
    {
        private const string PendingPath = "Assets/Base/Editor/base.pending.txt", ScenePath = "Assets/Levels/Shore/Shore.unity";
        private const string LogPath = "Logs/BaseCheck.log", Shots = "Logs/Base", Key = "Musou.BaseCheck", AgainKey = "Musou.BaseCheck.Again";
        private const string PursePath = "Logs/BaseCheck.current.json", DicePath = "Logs/BaseCheck.dice.current.json";

        private static readonly StringBuilder report = new StringBuilder();
        private static IEnumerator<float> run;
        private static float until;
        private static int frame, failed;
        private static bool again;
        private static ShoreMap map;
        private static PlayerInputReader input;
        private static PlayerVitals vitals;

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode)
                {
                    RunPurse.Place = null;
                    if (SessionState.GetBool(AgainKey, false)) EditorApplication.update += Second;
                    else Back();
                }
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                again = SessionState.GetBool(AgainKey, false);
                SessionState.SetBool(Key, false);
                SessionState.SetBool(AgainKey, false);
                Begin();
            };
            // Раньше, чем проснётся сцена: она читает ток и базу сразу.
            if (SessionState.GetBool(Key, false)) RunPurse.Place = PursePath;
            if (File.Exists(PendingPath)) EditorApplication.update += Wait;
        }

        private static bool Busy => EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode;

        private static void Wait()
        {
            if (Busy) return;
            EditorApplication.update -= Wait;
            if (!File.Exists(PendingPath)) return;
            AssetDatabase.DeleteAsset(PendingPath);
            Launch();
        }

        private static void Second()
        {
            if (Busy) return;
            EditorApplication.update -= Second;
            Enter();
        }

        private static void Back()
        {
            string was = SessionState.GetString(Key + ".Was", "");
            if (was.Length == 0) return;
            SessionState.EraseString(Key + ".Was");
            if (File.Exists(was) && !EditorSceneManager.GetActiveScene().isDirty) EditorSceneManager.OpenScene(was);
        }

        [MenuItem("Musou/База/Проверка без рук")]
        private static void Launch()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.WriteAllText(LogPath, "Уже идёт Play, проверка не запускалась\n");
                return;
            }
            UnityEngine.SceneManagement.Scene open = EditorSceneManager.GetActiveScene();
            if (open.path != ScenePath)
            {
                if (open.isDirty)
                {
                    File.WriteAllText(LogPath, "Открыта другая сцена с несохранёнными правками, проверка не запускалась\n");
                    return;
                }
                SessionState.SetString(Key + ".Was", open.path);
                EditorSceneManager.OpenScene(ScenePath);
            }
            File.WriteAllText(PursePath, "{}");
            File.WriteAllText(BaseStore.FileFor(PursePath), "{}");
            File.WriteAllText(LogPath, "");
            SessionState.SetBool(AgainKey, false);
            Enter();
        }

        private static void Enter()
        {
            SessionState.SetBool(Key, true);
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
            run = again ? Restarted() : Alones ? Alone() : Steps();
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
            until -= Mathf.Min(Time.unscaledDeltaTime, Time.maximumDeltaTime);
            if (until > 0f) return;
            try
            {
                if (run.MoveNext()) until = run.Current;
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
            report.AppendLine((again ? "Второй запуск: " : "Первый запуск: ") + (why == null && failed == 0 ? "ВСЁ СОШЛОСЬ" : "НЕ СОШЛОСЬ: " + failed));
            File.AppendAllText(LogPath, report.ToString());
            run = null;
            Time.timeScale = 1f;
            if (why == null && !again && !Brief && !Alones) SessionState.SetBool(AgainKey, true); // теперь то же сохранение в новом запуске игры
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

        private static void Shot(string name) => ScreenCapture.CaptureScreenshot(Shots + "/" + name + ".png");

        /// <summary>Слово look в Logs/BaseCheck.only оставляет одну базу с кадрами, без вылазок и второго запуска.</summary>
        private static bool Brief => Only("look");

        /// <summary>Слова loot, mates, crafts, greets оставляют только эти части: добычу, соседей, жителей, первое возвращение.</summary>
        private static bool Alones => Only("loot") || Only("mates") || Only("crafts") || Only("greets");

        private static IEnumerator<float> Rest()
        {
            var parts = new (string word, Func<IEnumerator<float>> steps)[] { ("loot", Haul), ("mates", Mates), ("crafts", Crafts), ("greets", Greets) };
            foreach ((string word, Func<IEnumerator<float>> steps) in parts)
            {
                if (Alones && !Only(word)) continue;
                for (IEnumerator<float> act = steps(); act.MoveNext();) yield return act.Current;
            }
        }

        private static bool Only(string word) => File.Exists("Logs/BaseCheck.only") && File.ReadAllText("Logs/BaseCheck.only").Contains(word);

        private static IEnumerator<float> Alone()
        {
            yield return 1.5f;
            if (!Find()) throw new Exception("нет базы");
            for (IEnumerator<float> act = Die(); act.MoveNext();) yield return act.Current;
            for (IEnumerator<float> act = Rest(); act.MoveNext();) yield return act.Current;
        }

        // ───────── Руки ─────────

        private static IEnumerator<float> Click(Vector2 at)
        {
            input.Pointer = at;
            yield return 0.15f;
            input.Clicked = input.ClickHeld = true;
            yield return 0f;
            input.Clicked = false;
            yield return 0f;
            input.ClickHeld = false;
            yield return 0f;
            yield return 0f;
        }

        private static IEnumerator<float> Drag(Vector2 at, Vector2 to, string shot = null)
        {
            input.Pointer = at;
            yield return 0.1f;
            input.Clicked = input.ClickHeld = true;
            yield return 0f;
            input.Clicked = false;
            for (int i = 1; i <= 12; i++)
            {
                input.Pointer = Vector2.Lerp(at, to, i / 12f);
                yield return 0f;
            }
            if (shot != null)
            {
                yield return 0.25f;
                Shot(shot);
                yield return 0.2f;
            }
            input.ClickHeld = false;
            yield return 0f;
            yield return 0f;
        }

        private static IEnumerator<float> Die()
        {
            vitals.Mortal = true;
            for (int i = 0; i < 40 && !vitals.IsDead; i++) vitals.TakeBlow(true);
            for (float waited = 0f; waited < 12f && !map.Base.IsOpen; waited += 0.1f) yield return 0.1f;
            yield return 0.5f;
        }

        private static IEnumerator<float> Go()
        {
            var steps = Click(map.Base.GoAt);
            while (steps.MoveNext()) yield return steps.Current;
            for (float waited = 0f; waited < 10f && map.Base.IsOpen; waited += 0.05f) yield return 0.05f;
            yield return 0.8f;
        }

        private static bool Away => !map.Base.IsOpen && !map.Base.gameObject.activeSelf && Time.timeScale == 1f && !input.Paused;

        private static bool Find()
        {
            map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            vitals = UnityEngine.Object.FindFirstObjectByType<PlayerVitals>();
            input = vitals != null ? vitals.GetComponent<PlayerInputReader>() : null;
            if (input == null || map == null || map.Base == null) return false;
            input.enabled = false; // дальше кнопки жмём отсюда
            input.Move = input.Look = Vector2.zero;
            return true;
        }

        private static IEnumerator<float> Steps()
        {
            yield return 1.5f;
            bool found = Find();
            Is(found && BaseStore.FileFor(RunPurse.Home).EndsWith("BaseCheck.base.json"), "база есть, пишет в файл проверки");
            if (!found) yield break;
            BaseScreen home = map.Base;
            BaseStore store = home.Store;
            var charges = vitals.GetComponent<PlayerCharges>();
            IEnumerator<float> act;

            // ───── Первая вылазка и смерть ─────
            var eyes = Camera.main;
            var brain = eyes.GetComponent<Unity.Cinemachine.CinemachineBrain>();
            (int mask, float far) = (eyes.cullingMask, eyes.farClipPlane);
            Is(Away && charges.Most == 6 && vitals.Lives == 0, "первая вылазка без базы и без модулей: 6 патронов, второго шанса нет");
            int seed = map.Seed;
            typeof(RunSources).GetProperty("Carried").SetValue(map.Run.Sources, 12);
            for (act = Die(); act.MoveNext();) yield return act.Current;
            Is(home.IsOpen && Time.timeScale == 0f && input.Paused, "погибла, и сразу база, время стоит");
            Is(map.Seed == seed && map.Run.Purse.Total == 0 && map.Run.Sources.Carried == 0, "несённый ток пропал, новой карты ещё нет");
            Is(!store.CanBuild && !home.Grows, "рабочей платы нет: только запаянная и кнопка");
            Shot("1_sealed");
            yield return 0.3f;
            for (act = Go(); act.MoveNext();) yield return act.Current;
            Is(Away && map.Seed == seed + 1 && !vitals.IsDead && vitals.Health == 1f, "«На вылазку»: новая карта, база закрылась, время идёт");
            int suns = 0, sheets = 0;
            foreach (Light light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (light.enabled && light.type == LightType.Directional) suns++;
            foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (!canvas.enabled) sheets++;
            float apart = Vector3.Distance(eyes.transform.position, vitals.transform.position);
            Is(brain.enabled && eyes.cullingMask == mask && eyes.farClipPlane == far && suns == 1 && sheets == 0 && apart < 12f, $"камера вернулась к героине, солнце и шкалы на месте: до неё {apart:0.0} м");

            // ───── «Новая вылазка» из паузы ─────
            seed = map.Seed;
            var pause = UnityEngine.Object.FindFirstObjectByType<PauseMenu>();
            typeof(RunSources).GetProperty("Carried").SetValue(map.Run.Sources, 7);
            input.Pointer = Vector2.zero;
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            yield return 0.8f;
            input.StepPressed = 1;
            yield return 0f;
            input.StepPressed = 0;
            for (int i = 0; i < 2; i++)
            {
                input.ConfirmPressed = true;
                yield return 0f;
                input.ConfirmPressed = false;
                yield return 0.2f;
            }
            yield return 1f;
            Is(!pause.IsOpen && home.IsOpen && map.Seed == seed && map.Run.Purse.Total == 0, "«Новая вылазка» из паузы: несённое пропало, дальше база");
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            yield return 0.3f;
            Is(!pause.IsOpen && home.IsOpen, "Esc на базе паузу не открывает");

            // ───── Панель для проб ─────
            for (act = Click(home.ProbeAt(-1)); act.MoveNext();) yield return act.Current;
            for (int i = 0; i < 3; i++)
                for (act = Click(home.ProbeAt(i)); act.MoveNext();) yield return act.Current;
            yield return 0.8f;
            Is(store.Current == 50 && store.Modules.Count == store.Book.modules.Length && store.CanBuild, "панель дала 50 тока, все модули и рабочую плату");
            store.Meet(); // первое возвращение проверяется отдельно
            BaseStore.Module mechanic = store.Find("mechanic");
            Is(store.Supply == 3 && store.Demand == 2 && mechanic.Port == "work1/C" && mechanic.IsOn, $"плата пришла с Механиком в порту C: занято {store.Demand} из {store.Supply}");
            yield return 1.2f;
            Is(home.ResidentOf("mechanic") == BaseResident.Mood.Awake, "Механик проснулся и вышел на плату");
            Is(home.ResidentOf("mapper") == BaseResident.Mood.Away, "Картографа нет, пока его модуль не вставлен");
            Shot("2_board");
            yield return 0.3f;
            float total = 0f;
            for (int i = 0; i < 60; i++)
            {
                yield return 0f;
                total += Time.unscaledDeltaTime;
            }
            report.AppendLine($"     открытая база: кадр в среднем {total / 60f * 1000f:0.0} мс");

            // ───── Вытащили жителя ─────
            for (act = Drag(home.ChipAt("mechanic"), home.ShelfAt); act.MoveNext();) yield return act.Current;
            yield return 0.35f;
            Is(home.ResidentOf("mechanic") == BaseResident.Mood.Leaving && store.Demand == 1, "вытащили модуль, и Механик исчезает");
            Shot("2_leaving");
            yield return 1.4f;
            Is(home.ResidentOf("mechanic") == BaseResident.Mood.Away, "и пропал");

            // ───── Порты ─────
            BaseStore.Module drum = store.Find("drum"), chance = store.Find("chance");
            for (act = Drag(home.ChipAt("drum"), home.PortAt("work1/D"), "3_wrong"); act.MoveNext();) yield return act.Current;
            Is(!drum.IsSet, "малый модуль в большой порт не встаёт");
            yield return 0.4f;
            for (act = Drag(home.ChipAt("drum"), home.PortAt("work1/A"), "3_drag"); act.MoveNext();) yield return act.Current;
            Is(drum.Port == "work1/A" && drum.IsOn && store.Demand == 2, "Барабан встал в A и включился");
            yield return 0.4f;
            input.Pointer = Vector2.zero;
            yield return 0.1f;
            input.Pointer = home.ChipAt("drum");
            yield return 0.6f;
            Shot("4_tip");
            yield return 0.3f;
            for (act = Drag(home.ChipAt("drum"), home.PortAt("work1/C")); act.MoveNext();) yield return act.Current;
            Is(drum.Port == "work1/C" && drum.IsOn, "из порта в порт переставляется");
            yield return 0.4f;
            for (act = Drag(home.ChipAt("drum"), home.ShelfAt); act.MoveNext();) yield return act.Current;
            Is(!drum.IsSet && !drum.IsOn && store.Demand == 1, "вытащили, и он не ест");
            yield return 0.4f;
            for (act = Drag(home.ChipAt("drum"), home.PortAt("work1/B")); act.MoveNext();) yield return act.Current;
            yield return 0.4f;

            // ───── Перегруз ─────
            for (act = Drag(home.ChipAt("chance"), home.PortAt("work1/D")); act.MoveNext();) yield return act.Current;
            Is(drum.IsSet && chance.IsSet && drum.IsOn != chance.IsOn && store.Demand <= 3, $"просили 4 из 3: выключился один, {(drum.IsOn ? "Второй шанс" : "Барабан")}, и остался в порту");
            yield return 0.2f;
            Shot("5_overload");
            yield return 0.8f;
            Shot("6_blown");
            yield return 0.3f;
            BaseStore.Module off = drum.IsOn ? chance : drum;
            input.Pointer = Vector2.zero;
            yield return 0.1f;
            input.Pointer = home.ChipAt(off.Row.id);
            yield return 0.6f;
            Shot("6_off_tip");
            yield return 0.3f;
            for (act = Click(home.GrowAt); act.MoveNext();) yield return act.Current;
            Is(store.Supply == 4 && store.Current == 40 && map.Run.Purse.Total == 50, "блок питания 4 за 10 тока, вынесенный ток в RunPurse не тронут");
            Is(!off.IsOn, "сам выключенный не включается");
            for (act = Click(home.ChipAt(off.Row.id)); act.MoveNext();) yield return act.Current;
            Is(drum.IsOn && chance.IsOn && store.Demand == 4, "щелчок включил его обратно, теперь хватает: 4 из 4");
            yield return 0.4f;
            Shot("7_full");
            yield return 0.3f;

            // ───── Житель спит, пока модуль вырублен ─────
            for (act = Drag(home.ChipAt("mapper"), home.PortAt("work1/A")); act.MoveNext();) yield return act.Current;
            BaseStore.Module mapper = store.Find("mapper");
            for (int i = 0; i < 40 && mapper.IsOn; i++)
            {
                // Вырубает случайный: крутим, пока не попадёт на Картографа.
                store.Remove(mapper);
                foreach (BaseStore.Module each in new[] { drum, chance }) store.TurnOn(each);
                store.Insert(mapper, "work1/A");
            }
            yield return 2.4f;
            Is(!mapper.IsOn && home.ResidentOf("mapper") == BaseResident.Mood.Asleep, "модуль вырубило, и Картограф спит");
            Shot("7_asleep");
            yield return 0.3f;
            store.Remove(mapper);
            foreach (BaseStore.Module each in new[] { drum, chance }) store.TurnOn(each);
            yield return 1.4f;
            if (Brief)
            {
                for (int i = 0; i < 4; i++) store.BuyPower();
                store.Insert(mapper, "work1/A");
                store.Insert(mechanic, "work1/C");
                foreach (BaseStore.Module each in new[] { drum, chance, mapper, mechanic }) store.TurnOn(each);
                input.Pointer = new Vector2(Screen.width * 0.5f, Screen.height * 0.45f);
                for (int i = 0; i < 6; i++)
                {
                    yield return 1.6f;
                    Shot("all_" + i);
                }
                yield return 0.3f;
                yield break;
            }

            // ───── Что дают на вылазке ─────
            seed = map.Seed;
            for (act = Go(); act.MoveNext();) yield return act.Current;
            Is(Away && map.Seed == seed + 1 && charges.Most == 8 && charges.Left == 8, $"Барабан: патронов {charges.Left} из {charges.Most}");
            Is(vitals.Lives == 1, "Второй шанс заряжен на один раз");
            vitals.Mortal = false;
            yield return 1f;
            Shot("8_run");
            yield return 6f; // пусть толпа подойдёт
            vitals.Mortal = true;
            var reel = vitals.GetComponent<PlayerReel>();
            Vector3 stood = vitals.transform.position;
            for (int i = 0; i < 40 && vitals.Lives > 0; i++) vitals.TakeBlow(false);
            Is(!vitals.IsDead && Mathf.Abs(vitals.Health - 1f / 3f) < 0.001f && Mathf.Abs(vitals.Materiality - 0.5f) < 0.001f, $"вместо смерти встаёт: здоровья {vitals.Health:0.00}, материальности {vitals.Materiality:0.00}");
            yield return 0.3f;
            Is(reel.IsUntouchable, "пока лежит, её не задеть");
            Shot("9_wave");
            yield return 0.4f;
            Shot("9_wave_later");
            yield return 2.4f;
            Is(!reel.IsUntouchable && !vitals.IsDead && !home.IsOpen && map.Run.Flung > 0, $"поднялась в {Vector3.Distance(stood, vitals.transform.position):0.0} м от того места, волна подбросила {map.Run.Flung}");
            for (act = Die(); act.MoveNext();) yield return act.Current;
            Is(home.IsOpen, "второй раз за вылазку уже погибла, база");
            Is(drum.Port == "work1/B" && chance.Port == "work1/D" && drum.IsOn && chance.IsOn && store.Current == 40, "на смерти база цела: модули, плата, ток");

            // ───── Без модулей всё как раньше ─────
            for (act = Drag(home.ChipAt("drum"), home.ShelfAt); act.MoveNext();) yield return act.Current;
            yield return 0.4f;
            for (act = Drag(home.ChipAt("chance"), home.ShelfAt); act.MoveNext();) yield return act.Current;
            yield return 0.4f;
            map.Next(); // то же, что R: мимо кнопки
            yield return 1f;
            Is(Away && charges.Most == 6 && charges.Left == 6 && vitals.Lives == 0, "R на базе начинает вылазку сразу; модули вытащены, и снова 6 патронов без второго шанса");

            // ───── Выход ─────
            vitals.Mortal = false;
            seed = map.Seed;
            Transform vault = map.Space.Bodies[0].Home;
            var eye = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
            map.Space.Jump(map.Space.Bodies[0]);
            map.Move(vault.TransformPoint(new Vector3(0f, 0.3f, -4f)), Quaternion.LookRotation(vault.forward));
            eye.Snap();
            typeof(RunSources).GetProperty("Carried").SetValue(map.Run.Sources, 15);
            yield return 0.8f;
            for (float waited = 0f; !map.Run.IsWon && waited < 8f; waited += Time.unscaledDeltaTime)
            {
                eye.Yaw = Quaternion.LookRotation(vault.forward).eulerAngles.y;
                input.Move = Vector2.up;
                yield return 0f;
            }
            input.Move = Vector2.zero;
            yield return 1.6f;
            Is(map.Run.IsWon && !home.IsOpen, "вышла: сначала экран итогов");
            Shot("10_end");
            yield return 0.3f;
            input.ConfirmPressed = true;
            yield return 0f;
            input.ConfirmPressed = false;
            yield return 1.2f;
            Is(home.IsOpen && map.Seed == seed && Time.timeScale == 0f && store.Current == 55, $"с итогов на базу, ток её: {store.Current}");
            input.Pointer = home.ChipAt("chance");
            yield return 0.6f;
            Shot("11_home");
            yield return 0.3f;

            // ───── Кого вырубает ─────
            RunPurse.Place = DicePath;
            File.Delete(DicePath);
            File.Delete(BaseStore.FileFor(DicePath));
            var trial = new BaseStore(store.Book, new RunPurse());
            trial.GiveBoard(store.Book.BoardOf("work1"));
            trial.Remove(trial.Find("mechanic")); // пришёл с платой, а тут бросаем кости на двоих
            BaseStore.Module small = trial.GiveModule(store.Book.ModuleOf("drum")), big = trial.GiveModule(store.Book.ModuleOf("chance"));
            int hitSmall = 0, hitBig = 0;
            for (int i = 0; i < 200; i++)
            {
                trial.Remove(small);
                trial.Remove(big);
                trial.Insert(small, "work1/A");
                foreach (BaseStore.Module blown in trial.Insert(big, "work1/D"))
                    if (blown == small) hitSmall++;
                    else hitBig++;
            }
            trial.Dispose();
            RunPurse.Place = PursePath;
            Is(hitSmall > 60 && hitBig > 60 && hitSmall + hitBig == 200, $"перегруз случайный: из 200 раз Барабан {hitSmall}, Второй шанс {hitBig}");

            // ───── Оставить второму запуску ─────
            for (act = Drag(home.ChipAt("drum"), home.PortAt("work1/C")); act.MoveNext();) yield return act.Current;
            yield return 0.4f;
        }

        /// <summary>Новый запуск игры с тем же сохранением.</summary>
        private static IEnumerator<float> Restarted()
        {
            yield return 1.5f;
            if (!Find()) throw new Exception("нет базы");
            BaseStore store = map.Base.Store;
            BaseStore.Module drum = store.Find("drum"), chance = store.Find("chance");
            Is(store.Current == 55 && store.Supply == 4, $"ток {store.Current}, питание {store.Supply}");
            Is(store.CanBuild && drum != null && drum.Port == "work1/C" && drum.IsOn && chance != null && !chance.IsSet, "плата, модули и расстановка на месте");
            int seed = map.Seed;
            Is(map.Base.IsOpen && Time.timeScale == 0f && input.Paused && map.Run.Seconds == 0f, "плата уже есть, и игра началась с базы, время стоит");
            Shot("12_start");
            yield return 0.3f;
            for (IEnumerator<float> act = Go(); act.MoveNext();) yield return act.Current;
            Is(Away && map.Seed == seed && !vitals.IsDead && vitals.Health == 1f && map.Run.Trials.Count == 2 && map.Run.Seconds > 0f, "«На вылазку»: та же карта, что собралась при запуске, время идёт");
            float apart = Vector3.Distance(Camera.main.transform.position, vitals.transform.position);
            Is(apart < 12f && UnityEngine.Object.FindFirstObjectByType<VitalsHud>() != null && UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>() != null, $"камера у героини, до неё {apart:0.0} м, шкалы и окно усилений на месте");
            Is(vitals.GetComponent<PlayerCharges>().Most == 8, "Барабан действует с первой же вылазки");
            Shot("13_start_run");
            yield return 0.3f;
            for (IEnumerator<float> act = Die(); act.MoveNext();) yield return act.Current;
            map.Run.Sources.Refill();
            Is(store.Current == 0, "F12 обнуляет ток без долга");
            store.Grant(50);
            Is(store.Current == 50 && store.Supply == 4, "и новый ток считается с нуля, блок питания остаётся");
            for (IEnumerator<float> act = Click(map.Base.ProbeAt(-1)); act.MoveNext();) yield return act.Current;
            for (IEnumerator<float> act = Click(map.Base.ProbeAt(3)); act.MoveNext();) yield return act.Current;
            yield return 0.3f;
            Is(store.Current == 0 && store.Supply == 3 && !store.CanBuild && store.Modules.Count == 0, "«сбросить базу» оставляет одну запаянную плату");
            for (IEnumerator<float> act = Rest(); act.MoveNext();) yield return act.Current;
        }

        // ───────── Добыча ─────────

        private static IEnumerator<float> Near(Vector3 place, float yaw = 0f)
        {
            Transform vault = map.Space.Bodies[0].Home;
            if (map.Space.Current != map.Space.Bodies[0]) map.Space.Jump(map.Space.Bodies[0]);
            Vector3 way = vault.rotation * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            map.Move(vault.TransformPoint(place), Quaternion.LookRotation(way, vault.up));
            var eye = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
            eye.Yaw = Quaternion.LookRotation(vault.forward).eulerAngles.y + yaw;
            eye.Snap();
            yield return 0.5f;
        }

        /// <summary>Проходит испытание и сразу берёт робота, если его предлагают: окно открылось бы и остановило время.</summary>
        private static IEnumerator<float> Pass(PlayerRobots robots)
        {
            map.Run.Skip();
            yield return 0.25f;
            if (robots.Choice.Count > 0) robots.Take(robots.Choice[0]);
        }

        private static string Names(IEnumerable<BaseBook.Module> rows)
        {
            var names = new List<string>();
            foreach (BaseBook.Module row in rows) names.Add(row.title);
            return names.Count > 0 ? string.Join(", ", names) : "ничего";
        }

        private static IEnumerator<float> Haul()
        {
            BaseScreen home = map.Base;
            BaseStore store = home.Store;
            var robots = vitals.GetComponent<PlayerRobots>();
            var upgrades = vitals.GetComponent<PlayerUpgrades>();
            var hero = vitals.GetComponent<PlayerController>();
            var menu = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>(FindObjectsInactive.Include);
            IEnumerator<float> act;

            // ───── Несла и погибла ─────
            for (act = Go(); act.MoveNext();) yield return act.Current;
            vitals.Mortal = false;
            ShoreRun run = map.Run;
            Is(run.Find != null && run.Loot.Left().Count == store.Book.modules.Length - 1 && !run.Loot.Left().Exists(m => m.id == "mechanic"), $"плата лежит у ворот; выпасть может {run.Loot.Left().Count}: {Names(run.Loot.Left())}");
            for (act = Near(new Vector3(0f, 0.3f, -16f)); act.MoveNext();) yield return act.Current;
            yield return 1f;
            Shot("20_gate_far");
            yield return 0.3f;
            for (act = Near(new Vector3(6f, 0.3f, -2f)); act.MoveNext();) yield return act.Current;
            yield return 0.6f;
            Shot("21_gate_near");
            yield return 0.3f;
            for (act = Near(new Vector3(-6f, 0.3f, -14f)); act.MoveNext();) yield return act.Current;
            for (act = Pass(robots); act.MoveNext();) yield return act.Current;
            Is(run.Loot.Carried.Count == 1 && store.Modules.Count == 0 && run.Loot.Left().Count == store.Book.modules.Length - 2, $"испытание дало модуль: {Names(run.Loot.Carried)}. Он ещё не на базе");
            yield return 0.4f;
            Shot("22_module");
            yield return 0.3f;
            for (act = Die(); act.MoveNext();) yield return act.Current;
            Is(home.IsOpen && store.Modules.Count == 0 && run.Loot.Carried.Count == 0 && !store.CanBuild, "погибла: модуль пропал, базы без платы нет");

            // ───── Плата навсегда, два модуля и выход ─────
            for (act = Go(); act.MoveNext();) yield return act.Current;
            Is(run.Find != null && run.Loot.Left().Count == store.Book.modules.Length - 1, "на новой карте плата снова лежит, модуль снова среди наград");
            vitals.Mortal = false;
            for (act = Near(new Vector3(6.6f, 0.3f, -2f)); act.MoveNext();) yield return act.Current;
            for (float waited = 0f; run.Find != null && waited < 5f; waited += Time.unscaledDeltaTime)
            {
                input.Move = Vector2.up;
                yield return 0f;
            }
            input.Move = Vector2.zero;
            Is(run.Find == null && store.CanBuild && store.Find("mechanic") is { IsOn: true, Port: "work1/C" } && !run.IsWon, "подбежала и подобрала: плата сразу на базе, с Механиком");
            yield return 0.6f;
            Shot("23_board");
            yield return 0.3f;
            for (act = Die(); act.MoveNext();) yield return act.Current;
            Is(home.IsOpen && store.CanBuild && store.Modules.Count == 1, "погибла после этого: плата осталась");
            for (float waited = 0f; home.Hinted == "" && waited < 7f; waited += 0.05f) yield return 0.05f;
            Is(home.Hinted == "power" && home.ResidentOf("mechanic") == BaseResident.Mood.Awake, "первое возвращение без модуля: Механик проснулся, подсвечен блок питания");
            Shot("24_first_board");
            yield return 0.3f;
            for (act = Go(); act.MoveNext();) yield return act.Current;
            Is(run.Find == null, "второй раз плата не лежит");
            vitals.Mortal = false;
            for (int i = 0; i < 2; i++)
            {
                for (act = Pass(robots); act.MoveNext();) yield return act.Current;
                yield return 1f;
            }
            string brought = Names(run.Loot.Carried);
            Is(run.Loot.Carried.Count == 2 && run.Loot.Carried[0] != run.Loot.Carried[1] && robots.Flying.Count == 2, $"два испытания, два разных модуля: {brought}. И оба робота");
            typeof(RunSources).GetProperty("Carried").SetValue(run.Sources, 25);
            yield return 0.6f;
            Shot("25_carried");
            for (act = Near(new Vector3(0f, 0.3f, -4f)); act.MoveNext();) yield return act.Current;
            for (float waited = 0f; !run.IsWon && waited < 8f; waited += Time.unscaledDeltaTime)
            {
                input.Move = Vector2.up;
                yield return 0f;
            }
            input.Move = Vector2.zero;
            yield return 1.4f;
            input.ConfirmPressed = true;
            yield return 0f;
            input.ConfirmPressed = false;
            yield return 1.4f;
            Is(home.IsOpen && store.Modules.Count == 3 && run.Loot.Carried.Count == 0, $"вышла: на базе Механик и {brought}");
            Shot("26_home");
            yield return 0.3f;

            // ───── Что дают остальные ─────
            store.Grant(200);
            for (int i = 0; i < 4; i++) store.BuyPower();
            foreach (BaseBook.Module row in store.Book.modules) store.GiveModule(row);
            yield return 0.8f;
            Shot("27_all_shelf");
            yield return 0.3f;
            store.Remove(store.Find("mechanic"));
            foreach ((string id, string port) in new[] { ("swap", "work1/A"), ("rush", "work1/B"), ("cure", "work1/C"), ("partner", "work1/D") }) store.Insert(store.Find(id), port);
            Is(store.Has(store.Book.BoardOf("work2")) && store.Supply == 7 && store.Demand == 7, $"за оба испытания пришла Рабочая 2; вставлены Переброс, Форсаж, Аптечка и Напарник: занято {store.Demand} из {store.Supply}");
            yield return 1f;
            Shot("28_all_set");
            yield return 0.3f;
            for (act = Go(); act.MoveNext();) yield return act.Current;
            vitals.Mortal = false;
            for (float waited = 0f; !menu.IsOpen && waited < 4f; waited += 0.05f) yield return 0.05f;
            Is(menu.IsOpen && robots.Choice.Count == 2 && robots.Flying.Count == 0, "Напарник: вылазка началась с выбора из двух роботов");
            yield return 1.2f;
            Shot("29_partner");
            yield return 0.3f;
            input.NumberPressed = 1;
            yield return 0f;
            input.NumberPressed = 0;
            for (float waited = 0f; menu.IsOpen && waited < 3f; waited += 0.05f) yield return 0.05f;
            Is(!menu.IsOpen && robots.Flying.Count == 1, "выбрала, робот рядом");
            Is(upgrades.Rerolls == 5, $"Переброс: {upgrades.Rerolls} перебросов");
            Is(run.Loot.Left().Count == 0, "все модули уже есть, выпадать нечему");

            // Форсаж меряем бегом по двору.
            for (act = Near(new Vector3(0f, 0.3f, -42f)); act.MoveNext();) yield return act.Current;
            var turned = new float[3];
            float ran = 0f;
            void OnGear(int from, int to) { if (to > from && turned[to] == 0f) turned[to] = ran; }
            hero.GearChanged += OnGear;
            while (ran < 3f && turned[2] == 0f)
            {
                input.Move = Vector2.up;
                yield return 0f;
                ran += Time.deltaTime;
            }
            input.Move = Vector2.zero;
            hero.GearChanged -= OnGear;
            Is(Mathf.Abs(turned[1] - 1f) < 0.12f && Mathf.Abs(turned[2] - 2.5f) < 0.15f, $"Форсаж: «Разгон» через {turned[1]:0.00} с, «Пуля» через {turned[2]:0.00} с");
            for (act = Near(new Vector3(-6f, 0.3f, -14f)); act.MoveNext();) yield return act.Current;
            typeof(PlayerVitals).GetProperty("Health").SetValue(vitals, 0.3f);
            for (act = Pass(robots); act.MoveNext();) yield return act.Current;
            Is(Mathf.Abs(vitals.Health - 0.8f) < 0.01f, $"Аптечка: испытание вернуло половину, было 0,30, стало {vitals.Health:0.00}");
            Is(robots.Flying.Count == 2 && run.Loot.Carried.Count == 0, "за испытание прилетел второй робот, модуля больше нет");
            for (act = Pass(robots); act.MoveNext();) yield return act.Current;
            yield return 2f;
            Is(robots.Flying.Count == 2 && !menu.IsOpen, "за второе испытание роботов больше нет, окно не открылось");

            // ───── Прокачанные. Самой прокачки ещё нет, это шаг 4 ─────
            foreach (BaseStore.Module module in store.Modules) module.IsGrown = module.Row.Grows;
            map.Next();
            yield return 2.2f;
            Is(upgrades.Rerolls == 7 && Mathf.Approximately(hero.NextAfter(0), 0.5f) && Mathf.Approximately(hero.NextAfter(1), 1f) && vitals.Cure == 0.75f && robots.Flying.Count == 2 && !menu.IsOpen,
                $"прокачанные: перебросов {upgrades.Rerolls}, передачи через {hero.NextAfter(0)} и ещё {hero.NextAfter(1)} с, испытание лечит {vitals.Cure}, роботов сразу {robots.Flying.Count}");

            // ───── Вытащили всё ─────
            foreach (BaseStore.Module module in store.Modules) store.Remove(module);
            map.Next();
            yield return 2.2f;
            Is(upgrades.Rerolls == 3 && Mathf.Approximately(hero.NextAfter(0), 1.5f) && Mathf.Approximately(hero.NextAfter(1), 2.5f) && vitals.Cure == null && robots.Flying.Count == 0 && robots.Choice.Count == 0 && !menu.IsOpen, "без модулей всё как раньше: 3 переброса, 1,5 и 2,5 с, треть здоровья, без робота");
        }

        /// <summary>Выходит через ворота и щёлкает экран итогов.</summary>
        private static IEnumerator<float> Leave()
        {
            for (IEnumerator<float> act = Near(new Vector3(0f, 0.3f, -4f)); act.MoveNext();) yield return act.Current;
            for (float waited = 0f; !map.Run.IsWon && waited < 8f; waited += Time.unscaledDeltaTime)
            {
                input.Move = Vector2.up;
                yield return 0f;
            }
            input.Move = Vector2.zero;
            yield return 1.4f;
            input.ConfirmPressed = true;
            yield return 0f;
            input.ConfirmPressed = false;
            for (float waited = 0f; !map.Base.IsOpen && waited < 4f; waited += 0.05f) yield return 0.05f;
        }

        /// <summary>Обе платы, все модули, полный блок питания, Механик вынут. База открыта.</summary>
        private static IEnumerator<float> Fill()
        {
            BaseStore store = map.Base.Store;
            if (!map.Base.IsOpen) for (IEnumerator<float> act = Die(); act.MoveNext();) yield return act.Current;
            store.Reset();
            store.Grant(200);
            for (int i = 0; i < 4; i++) store.BuyPower();
            store.Meet();
            store.GiveBoard(store.Book.BoardOf("work1"));
            store.GiveBoard(store.Book.BoardOf("work2"));
            foreach (BaseBook.Module row in store.Book.modules) store.GiveModule(row);
            store.Remove(store.Find("mechanic"));
            yield return 1.6f;
        }

        // ───────── Соседи ─────────

        private static IEnumerator<float> Mates()
        {
            BaseScreen home = map.Base;
            BaseStore store = home.Store;
            var robots = vitals.GetComponent<PlayerRobots>();
            IEnumerator<float> act;
            for (act = Fill(); act.MoveNext();) yield return act.Current;
            Is(store.BoardDraw == 2 && store.Demand == 2, "две рабочие платы едят 2");
            Shot("30_two_boards");
            yield return 0.3f;
            for (act = Drag(home.ChipAt("cure"), home.PortAt("work2/E")); act.MoveNext();) yield return act.Current;
            yield return 0.3f;
            for (act = Drag(home.ChipAt("chance"), home.PortAt("work2/G")); act.MoveNext();) yield return act.Current;
            yield return 0.6f;
            Is(store.In("work2/E") != null && store.In("work2/G") != null && home.Paired.Count == 0 && store.Bonus("cure", "chance") == null, "Аптечка в E, Второй шанс в G: не соединены, бонуса нет");
            for (act = Drag(home.ChipAt("chance"), home.PortAt("work2/F")); act.MoveNext();) yield return act.Current;
            yield return 0.6f;
            Is(home.Paired.Count == 1 && store.Bonus("cure", "chance") != null, "переставили в F: дорожка E–F загорелась. " + home.News);
            Shot("31_pair");
            yield return 0.3f;
            for (act = Go(); act.MoveNext();) yield return act.Current;
            yield return 1f;
            vitals.Mortal = true;
            for (int i = 0; i < 60 && vitals.Lives > 0; i++) vitals.TakeBlow(false);
            Is(!vitals.IsDead && vitals.Health == 1f && Mathf.Abs(vitals.Materiality - 0.5f) < 0.01f, $"Аптечка и Второй шанс рядом: встаёт со здоровьем {vitals.Health:0.00}");
            yield return 3f;
            for (act = Die(); act.MoveNext();) yield return act.Current;

            store.Remove(store.Find("cure"));
            store.Remove(store.Find("chance"));
            store.Insert(store.Find("drum"), "work1/A");
            store.Insert(store.Find("partner"), "work1/D");
            yield return 0.5f;
            Is(home.Paired.Count == 0 && store.Demand == 5, "Барабан в A, Напарник в D: дорожки между ними нет");
            store.Insert(store.Find("drum"), "work1/B");
            yield return 0.5f;
            Is(home.Paired.Count == 1, "Барабан в B: дорожка B–D загорелась. " + home.News);
            for (act = Go(); act.MoveNext();) yield return act.Current;
            vitals.Mortal = false;
            var menu = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>(FindObjectsInactive.Include);
            for (float waited = 0f; !menu.IsOpen && waited < 4f; waited += 0.05f) yield return 0.05f;
            yield return 1.2f;
            input.NumberPressed = 1;
            yield return 0f;
            input.NumberPressed = 0;
            for (float waited = 0f; menu.IsOpen && waited < 3f; waited += 0.05f) yield return 0.05f;
            yield return 2.2f;
            const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var bursts = (System.Collections.IList)typeof(RobotGun).GetField("bursts", inside).GetValue(robots.Flying[0]);
            int Volleys()
            {
                int count = 0;
                foreach (object burst in bursts) if ((bool)burst.GetType().GetField("IsVolley").GetValue(burst)) count++;
                return count;
            }
            int seen = 0, now = 0;
            input.ShotPressed = true;
            yield return 0f;
            input.ShotPressed = false;
            for (float waited = 0f; waited < 2.5f; waited += Time.unscaledDeltaTime)
            {
                int count = Volleys();
                if (count > now) seen += count - now;
                now = count;
                yield return 0f;
            }
            Is(robots.Volleys == 2 && seen == 2, $"Барабан и Напарник рядом: на один ПКМ залпов {seen}");
            for (act = Die(); act.MoveNext();) yield return act.Current;
            store.Remove(store.Find("drum"));
            store.Remove(store.Find("partner"));
        }

        // ───────── Жители ─────────

        private static IEnumerator<float> Crafts()
        {
            BaseScreen home = map.Base;
            BaseStore store = home.Store;
            var charges = vitals.GetComponent<PlayerCharges>();
            IEnumerator<float> act;
            for (act = Fill(); act.MoveNext();) yield return act.Current;
            BaseStore.Module mechanic = store.Find("mechanic"), drum = store.Find("drum"), chance = store.Find("chance"), mapper = store.Find("mapper");
            store.Insert(mechanic, "work1/C");
            yield return 1.6f;
            for (act = Click(home.ChipAt("mechanic")); act.MoveNext();) yield return act.Current;
            Is(!home.Picks && home.News.Contains("нечего"), "Механику нечего дать: " + home.News);
            store.Insert(drum, "work1/A");
            store.Insert(chance, "work1/D");
            yield return 0.6f;
            int had = store.Current;
            for (act = Click(home.BodyAt("mechanic")); act.MoveNext();) yield return act.Current;
            Is(home.Picks, "щёлкнули по самому Механику: спрашивает, кого прокачать");
            yield return 0.5f;
            Shot("40_picking");
            yield return 0.3f;
            for (act = Click(home.ChipAt("drum")); act.MoveNext();) yield return act.Current;
            Is(store.Task?.What == drum && store.Current == had - 10 && !home.Picks && Mathf.Abs(store.Task.Left - 480f) < 2f, $"отдали Барабан: взял {had - store.Current} тока, осталось {store.Task?.Left:0} с");
            Is(store.Working("drum") == null && drum.IsOn && store.Demand == 7 - 1, $"Барабан ест, но не действует: занято {store.Demand}");
            yield return 6f;
            Is(home.ResidentOf("mechanic") == BaseResident.Mood.Working && home.SaysOf("mechanic").StartsWith("Барабан"), "Механик работает, над головой: " + home.SaysOf("mechanic").Replace("\n", " "));
            Shot("41_working");
            yield return 0.3f;
            input.Pointer = home.ChipAt("drum");
            yield return 0.6f;
            Is(home.TipText.Contains("осталось"), "подсказка: " + home.TipText.Replace("\n", " | "));
            Shot("42_tip");
            yield return 0.3f;

            // Время настоящее: на вылазке, в паузе, и без прыжка.
            for (act = Go(); act.MoveNext();) yield return act.Current;
            vitals.Mortal = false;
            Is(charges.Most == 6 && store.Task != null, "ушли на вылазку: патронов 6, Барабан у Механика");
            float left = store.Task.Left, since = Time.realtimeSinceStartup;
            yield return 3f;
            float went = left - store.Task.Left, real = Time.realtimeSinceStartup - since;
            Is(Mathf.Abs(went - real) < 0.4f, $"на вылазке прошло {real:0.0} с, прокачка сдвинулась на {went:0.0}");
            var pause = UnityEngine.Object.FindFirstObjectByType<PauseMenu>();
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            yield return 0.6f;
            left = store.Task.Left;
            since = Time.realtimeSinceStartup;
            yield return 2f;
            Is(pause.IsOpen && Mathf.Abs(left - store.Task.Left - (Time.realtimeSinceStartup - since)) < 0.4f, "и в паузе идёт");
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            yield return 1f;
            left = store.Task.Left;
            store.Tick(300f);
            Is(left - store.Task.Left < 0.3f, "свёрнутое на пять минут окно не засчиталось");

            // Сохранение: новый запуск продолжит с остатка.
            store.Dispose();
            var again = new BaseStore(store.Book, new RunPurse());
            Is(again.Task != null && again.Task.What.Row.id == "drum" && Mathf.Abs(again.Task.Left - store.Task.Left) < 0.5f && again.Find("drum").IsPaid, $"в файле остаток {again.Task?.Left:0} с");
            again.Dispose();

            // Закончилась на вылазке.
            store.Hasten();
            yield return 1f;
            Is(!drum.IsGrown && store.Task != null && charges.Most == 6, "срок вышел на вылазке: новый уровень ждёт базы");
            for (act = Die(); act.MoveNext();) yield return act.Current;
            yield return 0.5f;
            Is(drum.IsGrown && store.Task == null && store.Demand == 7, $"на базе Барабан прокачан, ест больше: занято {store.Demand}. {home.News}");
            Shot("43_grown");
            yield return 0.3f;
            for (act = Go(); act.MoveNext();) yield return act.Current;
            Is(charges.Most == 10, $"прокачанный Барабан: патронов {charges.Most}");
            for (act = Die(); act.MoveNext();) yield return act.Current;

            // Сорвалось: вытащили, потом вторая попытка бесплатна.
            had = store.Current;
            Is(store.Ask(chance) && store.Current == had - 15, "Второй шанс стоит 15");
            yield return 1f;
            for (act = Drag(home.ChipAt("chance"), home.ShelfAt); act.MoveNext();) yield return act.Current;
            yield return 0.2f;
            Is(store.Task == null && !chance.IsGrown && home.News.Contains("сорвалась"), "вытащили модуль: " + home.News);
            store.Insert(chance, "work1/D");
            had = store.Current;
            Is(store.Ask(chance) && store.Current == had && store.Task.Left > 470f, "вторая попытка тока не берёт, срок с начала");
            for (act = Drag(home.ChipAt("mechanic"), home.ShelfAt); act.MoveNext();) yield return act.Current;
            Is(store.Task == null, "вытащили Механика: снова сорвалось");
            store.Insert(mechanic, "work1/C");
            store.Ask(chance);
            for (int i = 0; i < 60 && store.Task != null; i++)
            {
                store.Insert(store.Find("cure"), "work2/E"); // 8 из 7
                store.Remove(store.Find("cure"));
                foreach (BaseStore.Module each in new[] { drum, chance, mechanic }) store.TurnOn(each);
            }
            Is(store.Task == null, "вырубило перегрузом: сорвалось");

            // Рядом с Механиком вдвое быстрее.
            foreach (BaseStore.Module each in store.Modules) store.Remove(each);
            BaseStore.Module swap = store.Find("swap");
            store.Insert(swap, "work1/A");
            store.Insert(mechanic, "work1/B");
            store.Ask(swap);
            left = store.Task.Left;
            since = Time.realtimeSinceStartup;
            yield return 3f;
            went = (left - store.Task.Left) / (Time.realtimeSinceStartup - since);
            Is(Mathf.Abs(went - 2f) < 0.25f && home.Paired.Count == 1, $"Механик рядом: прокачка в {went:0.0} раза быстрее. {home.News}");
            Shot("44_beside");
            yield return 0.3f;
            for (act = Click(home.ProbeAt(-1)); act.MoveNext();) yield return act.Current;
            for (act = Click(home.ProbeAt(4)); act.MoveNext();) yield return act.Current;
            yield return 0.4f;
            Is(swap.IsGrown && store.Task == null, "«закончить прокачку» из панели проб. " + home.News);

            // Картограф.
            store.Insert(mapper, "work1/C");
            yield return 1.8f;
            Is(home.SaysOf("mapper").Contains("ток"), "Картограф говорит: " + home.SaysOf("mapper").Replace("\n", " "));
            input.Pointer = home.BodyAt("mapper");
            yield return 0.6f;
            Is(home.TipText.Contains("Морское дно: 40") && home.TipText.Contains("Дорога: 15"), "подсказка Картографа: " + home.TipText.Replace("\n", " | "));
            Shot("45_mapper");
            yield return 0.3f;
            for (act = Go(); act.MoveNext();) yield return act.Current;
            yield return 1f;
            var says = GameObject.Find("Картограф")?.GetComponent<TMPro.TextMeshProUGUI>();
            Is(map.Run.Scouts && says != null && says.text.StartsWith("до тока"), "на вылазке: " + says?.text);
            Shot("46_scout");
            yield return 0.3f;
        }

        // ───────── Первое возвращение ─────────

        private static IEnumerator<float> Greets()
        {
            BaseScreen home = map.Base;
            BaseStore store = home.Store;
            var robots = vitals.GetComponent<PlayerRobots>();
            IEnumerator<float> act;
            for (act = Die(); act.MoveNext();) yield return act.Current;
            store.Reset();
            yield return 0.4f;
            for (act = Go(); act.MoveNext();) yield return act.Current;
            vitals.Mortal = false;
            for (act = Pass(robots); act.MoveNext();) yield return act.Current;
            BaseBook.Module brought = map.Run.Loot.Carried[0];
            for (act = Near(new Vector3(6.6f, 0.3f, 0f)); act.MoveNext();) yield return act.Current;
            for (float waited = 0f; map.Run.Find != null && waited < 5f; waited += Time.unscaledDeltaTime)
            {
                input.Move = Vector2.up;
                yield return 0f;
            }
            input.Move = Vector2.zero;
            for (act = Leave(); act.MoveNext();) yield return act.Current;
            yield return 0.8f;
            Is(home.IsOpen && !store.IsMet && home.Hinted == "" && home.ResidentOf("mechanic") == BaseResident.Mood.Away, "первое возвращение: сначала одна запаянная");
            Shot("50_first");
            yield return 0.9f;
            Shot("51_board_lands");
            for (float waited = 0f; home.Hinted == "" && waited < 6f; waited += 0.05f) yield return 0.05f;
            string slot = home.Hinted;
            Is(home.ResidentOf("mechanic") == BaseResident.Mood.Awake && store.Fits(store.Find(brought.id), slot), $"плата встала, Механик проснулся; подсвечены {brought.title} и порт {slot}");
            yield return 0.6f;
            Shot("52_hint");
            yield return 0.3f;
            for (act = Drag(home.ChipAt(brought.id), home.PortAt(slot)); act.MoveNext();) yield return act.Current;
            yield return 0.3f;
            Is(store.IsMet && home.Hinted == "" && store.Find(brought.id).Port == slot, "вставили, дальше без подсказок. " + home.News);
            for (act = Go(); act.MoveNext();) yield return act.Current;
            for (act = Die(); act.MoveNext();) yield return act.Current;
            yield return 1f;
            Is(home.Hinted == "" && home.ResidentOf("mechanic") != BaseResident.Mood.Away, "во второй раз база открылась обычно");
        }
    }
}
