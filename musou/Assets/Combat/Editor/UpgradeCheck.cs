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
    /// Проверка усилений без рук, на открытом «Береге»: сама входит в Play, копит уровни, открывает окно, собирает полный билд,
    /// потом жмёт каждую кнопку с каждым эффектом на 1-м и 5-м уровне и считает, скольких он зацепил. Под конец минута драки с полным билдом.
    /// Новые эффекты берёт из PlayerEffects сама. Итог в Logs/UpgradeCheck.log, кадры в Logs/Upgrades.
    /// Долго: минут десять. В Logs/UpgradeCheck.only можно перечислить, что гонять: menu, tricks, clean, pairs, fight и имена классов эффектов.
    /// Запуск: меню Musou/Combat. Или положить рядом check.pending.txt, тогда запустится сама, как только редактор освободится.
    /// </summary>
    public static class UpgradeCheck
    {
        private const string PendingPath = "Assets/Combat/Editor/check.pending.txt", ScenePath = "Assets/Levels/Shore/Shore.unity";
        private const string LogPath = "Logs/UpgradeCheck.log", Shots = "Logs/Upgrades", Key = "Musou.UpgradeCheck";

        private static readonly StringBuilder report = new StringBuilder();
        private static IEnumerator<float> run;
        private static float until;
        private static int frame, failed;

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
            AssetDatabase.DeleteAsset(PendingPath);
            Launch();
        }

        [MenuItem("Musou/Combat/Проверка без рук: уровни и усиления")]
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
            run = Steps();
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
            // Ждём по времени игры: снимок большого окна подвешивает кадр на полсекунды, за него в игре проходит куда меньше.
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
            report.AppendLine(why == null && failed == 0 ? "ВСЁ СОШЛОСЬ" : "НЕ СОШЛОСЬ: " + failed);
            File.WriteAllText(LogPath, report.ToString());
            run = null;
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
            report.AppendLine((right ? "да   " : "НЕТ  ") + what);
        }

        private static string[] asked;

        /// <summary>Просили ли проверить это. Списка нет — всё.</summary>
        private static bool Wants(string part) => asked == null || Array.IndexOf(asked, part) >= 0;

        private static bool Near(float a, float b, float slack) => Mathf.Abs(a - b) <= slack;

        private static List<EnemyBody> Alive()
        {
            var alive = new List<EnemyBody>();
            foreach (EnemyBody enemy in EnemyBody.All)
                if (enemy.IsAlive && !enemy.IsBig && enemy.IsOnFeet) alive.Add(enemy);
            return alive;
        }

        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        private static object Peek(object from, string field) => from.GetType().GetField(field, Hidden).GetValue(from);
        private static object Call(object on, string method, params object[] with) => on.GetType().GetMethod(method, Hidden).Invoke(on, with);

        private static PlayerUpgrades upgrades;
        private static PlayerEffects effects;
        private static PlayerInputReader input;
        private static PlayerCombat combat;
        private static PlayerVitals vitals;
        private static Transform hero;

        /// <summary>В билде остаются только эти карточки, все одного уровня.</summary>
        private static void Only(int level, params PlayerUpgrades.Upgrade[] kept)
        {
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) upgrades.Put(upgrade, 0);
            foreach (PlayerUpgrades.Upgrade upgrade in kept) upgrades.Put(upgrade, level);
        }

        private static PlayerUpgrades.Upgrade Of(PressKey key, Effect effect)
        {
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
                if (upgrade.Key == key && upgrade.Effect == effect) return upgrade;
            return null;
        }

        private static int Near(float reach)
        {
            int near = 0;
            foreach (EnemyBody enemy in EnemyBody.All)
                if (enemy.IsAlive && enemy.IsOnFeet && (enemy.transform.position - hero.position).sqrMagnitude < reach * reach) near++;
            return near;
        }

        /// <summary>Ждёт, пока вокруг героини наберётся толпа.</summary>
        private static IEnumerable<float> Gather(int amount)
        {
            for (float waited = 0f; waited < 25f && Near(6f) < amount; waited += 0.25f) yield return 0.25f;
        }

        private static void Rest() => input.AttackPressed = input.AttackHeld = input.ShotPressed = input.ShotHeld = input.DashPressed = input.JumpPressed = input.UpgradePressed = input.Clicked = false;

        /// <summary>Жмёт кнопку на один кадр.</summary>
        private static IEnumerable<float> Press(PressKey key)
        {
            Rest();
            if (key == PressKey.Attack) input.AttackPressed = true;
            else if (key == PressKey.Shot) input.ShotPressed = true;
            else if (key == PressKey.Dash) input.DashPressed = true;
            else input.JumpPressed = true;
            yield return 0f;
            Rest();
        }

        /// <summary>
        /// Одно нажатие с одним эффектом: скольких зацепил и один ли раз сработал. Толпа может сорвать удар, поэтому пробует до пяти раз.
        /// </summary>
        private static IEnumerable<float> Try(PressKey key, Effect effect, int level, bool shoot, Action<int, int, int> done)
        {
            PlayerUpgrades.Upgrade upgrade = Of(key, effect);
            int taken = -1, runs = 0, deaths = 0;
            Action<PressKey, Effect, int> look = (k, e, amount) =>
            {
                runs++;
                taken = amount;
            };
            Action<EnemyBody> count = enemy => deaths++;
            for (int attempt = 0; attempt < 5 && taken <= 0; attempt++)
            {
                foreach (float wait in Gather(40)) yield return wait;
                yield return 0.5f;
                Only(level, upgrade);
                runs = deaths = 0;
                taken = -1;
                effects.Ended += look;
                EnemyBody.Killed += count;
                foreach (float wait in Press(key)) yield return wait;
                float began = Time.time, lit = -1f;
                int shots = 0;
                while (Time.time - began < 9f && runs == 0)
                {
                    if (lit < 0f && effects.Playing > 0) lit = Time.time;
                    if (shoot && lit >= 0f && Time.time - lit >= shots * 0.13f && shots < 9) ScreenCapture.CaptureScreenshot($"{Shots}/fx_{effect.GetType().Name}_{key}_{shots++}.png");
                    if (lit < 0f && Time.time - began > 3f) break;
                    yield return 0f;
                }
                yield return 0.3f; // второй раз от того же нажатия сработать не должен
                effects.Ended -= look;
                EnemyBody.Killed -= count;
                Only(0);
            }
            done(taken, runs, deaths);
            yield return 0.4f;
        }

        private static IEnumerator<float> Steps()
        {
            yield return 1f;
            asked = File.Exists("Logs/UpgradeCheck.only") ? File.ReadAllText("Logs/UpgradeCheck.only").Split(new[] { ' ', '\n', '\r', ',' }, StringSplitOptions.RemoveEmptyEntries) : null;
            if (asked != null && asked.Length == 0) asked = null;
            if (asked != null) report.AppendLine("Проверяли только: " + string.Join(", ", asked));
            upgrades = UnityEngine.Object.FindFirstObjectByType<PlayerUpgrades>();
            var menu = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>();
            var map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            effects = upgrades != null ? upgrades.GetComponent<PlayerEffects>() : null;
            Is(effects != null && menu != null, "компоненты на героине, окно появилось само");
            if (effects == null || menu == null) yield break;
            hero = upgrades.transform;
            input = upgrades.GetComponent<PlayerInputReader>();
            vitals = upgrades.GetComponent<PlayerVitals>();
            combat = upgrades.GetComponent<PlayerCombat>();
            input.enabled = false; // дальше кнопки жмём отсюда
            input.Move = input.Look = Vector2.zero;
            Rest();
            vitals.Mortal = false;
            int kinds = effects.All.Count;
            Is(upgrades.All.Count == kinds * PressKeys.All.Length, $"эффектов {kinds}, карточек {upgrades.All.Count}");

            if (Wants("menu"))
                foreach (float wait in Menu()) yield return wait;
            foreach (Effect effect in effects.All)
                if (Wants(effect.GetType().Name))
                    foreach (float wait in Each(effect)) yield return wait;
            if (Wants("tricks"))
                foreach (float wait in Tricks()) yield return wait;
            if (Wants("pairs"))
                foreach (float wait in Pairs()) yield return wait;
            if (Wants("clean"))
                foreach (float wait in Clean()) yield return wait;
            if (Wants("fight"))
                foreach (float wait in Fight()) yield return wait;
        }

        private static IEnumerable<float> Menu()
        {
            var menu = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>();
            var map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            int kinds = effects.All.Count, places = Mathf.Min(kinds, upgrades.PerKey) * PressKeys.All.Length;
            var animator = upgrades.GetComponentInChildren<Animator>();
            Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);

            // ───── Опыт ─────
            float waited = 0f;
            while (Alive().Count < 40 && waited < 25f)
            {
                waited += 0.25f;
                yield return 0.25f;
            }
            int counted = 0, bodies = 0;
            Action<EnemyBody> count = enemy => { if (enemy.KilledBy == HitBy.Body) bodies++; else counted++; };
            EnemyBody.Killed += count;
            foreach (EnemyBody enemy in Alive().GetRange(0, 5)) enemy.TakeHit(Vector3.forward, 99, 5f, 3f, 0f, HitBy.Body);
            Is(bodies == 5 && upgrades.Share == 0f, "снесённые телом опыта не дают");
            int first = -1, second = -1;
            while (second < 0 && waited < 60f)
            {
                foreach (EnemyBody enemy in Alive())
                {
                    if (second >= 0) break;
                    enemy.TakeHit(Vector3.forward, 99, 5f, 3f, 0f);
                    if (first < 0 && upgrades.Level == 1) first = counted;
                    if (upgrades.Level == 2) second = counted;
                }
                waited += 0.2f;
                yield return 0.2f;
            }
            EnemyBody.Killed -= count;
            Is(first == 100 && second == 225 && upgrades.Pending == 2, "первый уровень за 100 убийств, второй ещё за 125, оба ждут выбора: вышло на " + first + " и " + second);

            // ───── Окно посреди прицела ─────
            input.ShotPressed = input.ShotHeld = true;
            yield return 0f;
            input.ShotPressed = false;
            yield return 0.7f;
            bool aimed = combat.IsAiming;
            vitals.Mortal = true;
            Quaternion before = chest.rotation;
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 0f;
            yield return 0f;
            Quaternion held = chest.rotation;
            float matter = vitals.Materiality, ran = vitals.RunTime;
            Vector3 place = hero.position;
            input.NumberPressed = 1;
            yield return 0f;
            input.NumberPressed = 0;
            yield return 0f;
            Is(menu.IsOpen && Time.timeScale == 0f && upgrades.Pending == 2, "Tab открыл окно, время стоит, первые мгновения цифра не срабатывает");
            var offered = new List<PlayerUpgrades.Card>(upgrades.Offer());
            Is(offered.Count == 3 && Differ(offered, kinds), "первый выбор, кнопки и эффекты разные: " + offered[0].Upgrade + ", " + offered[1].Upgrade + ", " + offered[2].Upgrade);
            yield return 0.6f;
            Is(vitals.Materiality == matter && vitals.RunTime == ran && hero.position == place, "материальность, время вылазки и героиня стоят");
            Is(aimed && combat.IsAiming && Quaternion.Angle(held, chest.rotation) < 0.05f && Quaternion.Angle(before, held) < 3f, "прицел и поза пережили окно");
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 0.3f; // половины экрана захлопываются, до этого время ещё стоит
            var again = new List<PlayerUpgrades.Card>(upgrades.Offer());
            Is(!menu.IsOpen && Time.timeScale == 1f && animator.enabled && again[0] == offered[0] && again[1] == offered[1] && again[2] == offered[2], "Tab закрыл, карточки остались те же");
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            float worst = 0f, spent = 0f;
            for (int i = 0; i < 400 && spent < 0.7f; i++)
            {
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                spent += Time.unscaledDeltaTime;
                yield return 0f;
            }
            report.AppendLine($"     пока окно раскрывается, самый длинный кадр {worst * 1000f:0} мс");
            input.NumberPressed = 2;
            yield return 0f;
            input.NumberPressed = 0;
            yield return 0f;
            Is(offered[1].Upgrade.Level == offered[1].Gain && upgrades.Pending == 1, $"цифра 2 взяла вторую: {offered[1].Upgrade}, {offered[1].Rarity}, +{offered[1].Gain}");
            yield return 0.6f;
            bool dealt = menu.IsOpen && upgrades.Offer().Count == 3 && Raises(upgrades.Offer());
            input.NumberPressed = 1;
            yield return 0f;
            input.NumberPressed = 0;
            yield return 0.6f;
            Is(dealt && !menu.IsOpen && Time.timeScale == 1f && upgrades.Pending == 0, "второй уровень раздало сразу, в нём есть чем поднять взятое, потом окно закрылось само");
            input.ShotHeld = false;
            vitals.Mortal = false;

            // ───── Правила раздачи, редкость, полный билд ─────
            var rolls = new int[3];
            for (int i = 0; i < 20000; i++) rolls[(int)(UpgradeRarity)Call(upgrades, "Roll", 5)]++;
            Is(Near(rolls[1] / 20000f, 0.25f, 0.02f) && Near(rolls[2] / 20000f, 0.05f, 0.015f), $"редких {rolls[1] / 20000f:P0}, легендарных {rolls[2] / 20000f:P0}");
            bool differs = true, raises = true;
            int taken = 0;
            for (int run = 0; run < 200; run++)
            {
                vitals.Begin();
                for (taken = 0; taken < 80; taken++)
                {
                    upgrades.Gain();
                    IReadOnlyList<PlayerUpgrades.Card> offer = upgrades.Offer();
                    if (offer.Count == 0) break;
                    if (taken == 0) differs &= Differ(offer, kinds);
                    else raises &= Raises(offer) || !Raisable();
                    upgrades.Take(offer[UnityEngine.Random.Range(0, offer.Count)]);
                    foreach (PressKey key in PressKeys.All) raises &= upgrades.On(key) <= upgrades.PerKey;
                }
            }
            Is(differs, "двести вылазок: первый выбор всегда из трёх разных кнопок и эффектов" + (kinds < 3 ? " (эффектов пока меньше трёх, поэтому только кнопок)" : ""));
            Is(raises, "со второго выбора всегда есть чем поднять взятое, на кнопке не больше двух эффектов");
            int sum = 0;
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) sum += upgrade.Level;
            Is(sum == places * upgrades.Most && upgrades.Pending == 0 && upgrades.IsFull, $"полный билд за {taken} карточек: {sum} уровней, лишних нет");

            // ───── Вид окна ─────
            vitals.Begin();
            foreach (PressKey key in PressKeys.All)
                if (key != PressKey.Dash) upgrades.Put(Of(key, effects.All[key == PressKey.Shot ? 0 : kinds - 1]), 1 + (int)key);
            upgrades.Put(Of(PressKey.Attack, effects.All[0]), 3);
            upgrades.Gain();
            upgrades.Gain();
            var list = (List<PlayerUpgrades.Card>)Peek(upgrades, "offer");
            for (int i = 0; i < 6000; i++)
            {
                list.Clear();
                upgrades.Offer();
                if (list[0].Rarity != list[1].Rarity && list[1].Rarity != list[2].Rarity && list[0].Rarity != list[2].Rarity && list[1].Upgrade.Key != list[0].Upgrade.Key) break;
            }
            input.Pointer = Vector2.zero;
            yield return 1.2f;
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 1f;
            ScreenCapture.CaptureScreenshot(Shots + "/2_cards.png");
            yield return 0.3f;

            // ───── Переброс: дважды цифрой, раз мышью, четвёртого нет ─────
            // Куда щёлкать, спрашиваем у самих плашек: Screen отсюда отдаёт размер не игры, а активного окна редактора.
            Transform swap = menu.Swap;
            bool fresh = upgrades.Rerolls == 3;
            for (int turn = 0; turn < 4; turn++)
            {
                var past = new List<PlayerUpgrades.Card>(list);
                bool scarce = ((List<PlayerUpgrades.Upgrade>)Call(upgrades, "Able")).Count < 6 || !Spare(past);
                if (turn == 2)
                {
                    input.Pointer = swap.position;
                    input.Clicked = true;
                }
                else input.NumberPressed = 4;
                yield return 0f;
                input.NumberPressed = 0;
                input.Clicked = false;
                input.Pointer = Vector2.zero;
                yield return 0.4f;
                foreach (PlayerUpgrades.Card card in list)
                    foreach (PlayerUpgrades.Card old in past)
                        fresh &= turn == 3 ? list.Contains(old) : scarce || card.Upgrade != old.Upgrade;
                fresh &= list.Count == 3 && upgrades.Rerolls == Mathf.Max(2 - turn, 0) && upgrades.Pending == 2 && menu.IsOpen && Raises(list);
                if (turn == 3) ScreenCapture.CaptureScreenshot(Shots + "/2_reroll_0.png");
                yield return 0.2f;
            }
            Is(fresh, "переброс: три раза карточки новые, цифрой и мышью, на четвёртый не меняются, уровень не тратится");

            PlayerUpgrades.Upgrade wanted = list[0].Upgrade;
            int had = wanted.Level, gives = list[0].Gain;
            input.Pointer = menu.CardAt(0).position;
            input.Clicked = true;
            yield return 0f;
            input.Clicked = false;
            input.Pointer = Vector2.zero;
            yield return 0.7f;
            Is(wanted.Level == Mathf.Min(had + gives, upgrades.Most) && upgrades.Pending == 1 && menu.IsOpen, "щелчок мышью взял левую карточку");

            map.Next();
            yield return 0.3f;
            Is(!menu.IsOpen && Time.timeScale == 1f && upgrades.Pending == 0 && upgrades.Rerolls == 3, "новая карта при открытом окне закрыла его, пустила время и вернула перебросы");

            // ───── То же окно с роботами ─────
            var robots = upgrades.GetComponent<PlayerRobots>();
            robots.Earn();
            for (float called = 0f; called < 4f && !menu.IsOpen; called += 0.1f) yield return 0.1f;
            yield return 1.2f;
            ScreenCapture.CaptureScreenshot(Shots + "/2_robots.png");
            yield return 0.2f;
            input.NumberPressed = 1;
            yield return 0f;
            input.NumberPressed = 0;
            yield return 0.8f;
            Is(!menu.IsOpen && Time.timeScale == 1f && robots.Flying.Count == 1, "робот взят из того же окна, окно закрылось");
            vitals.Begin();

            // ───── Список на F7 ─────
            menu.List.Open();
            yield return 0.2f;
            PlayerUpgrades.Upgrade one = Of(PressKey.Dash, effects.All[0]), two = Of(PressKey.Jump, effects.All[kinds - 1]);
            foreach (float wait in Click(menu.List.SquareOf(one, 4))) yield return wait;
            foreach (float wait in Click(menu.List.SquareOf(two, 2))) yield return wait;
            bool put = one.Level == 4 && two.Level == 2 && Time.timeScale == 0f;
            yield return 0.2f;
            ScreenCapture.CaptureScreenshot(Shots + "/3_list.png");
            yield return 0.3f;
            foreach (float wait in Click(menu.List.SquareOf(one, 4))) yield return wait;
            put &= one.Level == 0;
            menu.List.Close();
            yield return 0.2f;
            Is(put && Time.timeScale == 1f && !input.Paused, "F7: щелчок ставит уровень, второй снимает, время при закрытии пошло");
        }

        private static IEnumerable<float> Each(Effect effect)
        {
            foreach (PressKey key in PressKeys.All)
            {
                int low = 0, high = 0, runs = 0;
                foreach (float wait in Try(key, effect, 1, false, (amount, times, deaths) => { low = amount; runs = times; })) yield return wait;
                PlayerUpgrades.Upgrade upgrade = Of(key, effect);
                foreach (float wait in Try(key, effect, 5, true, (amount, times, deaths) => { high = amount; runs = Mathf.Max(runs, times); })) yield return wait;
                int least = upgrade.CountAt(1), most = upgrade.CountAt(5);
                Is(runs == 1 && low > 0 && low <= least && high <= most && high > least, $"{upgrade}: на 1-м уровне {low} из {least}, на 5-м {high} из {most}, сработал раз на нажатие");
            }
        }

        private static IEnumerable<float> Tricks()
        {
            Effect probe = Kind("Lightning");
            // ───── Одно нажатие, одно срабатывание ─────
            int fired = 0;
            Action<PressKey, Effect, int> tell = (k, e, amount) => fired++;
            foreach (float wait in Gather(40)) yield return wait;
            Only(1, Of(PressKey.Shot, probe));
            effects.Ended += tell;
            for (int i = 0; i < 2; i++) // «Карусель»: два удара и выстрел
            {
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                yield return 0.2f;
            }
            foreach (float wait in Press(PressKey.Shot)) yield return wait;
            yield return 2f;
            Is(fired == 1, "два удара и ПКМ: шесть пуль, эффект сработал раз: " + fired);
            Only(1, Of(PressKey.Attack, probe));
            for (int attempt = 0; attempt < 4; attempt++) // кулак врага может сорвать серию
            {
                fired = 0;
                foreach (float wait in Gather(40)) yield return wait;
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                yield return 0.2f;
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                yield return 0.55f; // пауза
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                yield return 0.5f;
                bool flurry = combat.StrikeName == "Katana_Flurry";
                yield return 3f;
                if (flurry) break;
            }
            Is(fired == 3, "два удара и «Сто порезов»: нажатий три, срабатываний " + fired);

            // ───── Остальные приёмы: каждый запускает свою кнопку, и один раз ─────
            effects.Ended -= tell;
            const string a = "A", h = "H", g = "S", aim = "R", d = "D", j = "J", m = "M"; // удар, удар с удержанием, выстрел, прицел, перекат, прыжок, бег
            foreach (float wait in Trick("«Подброс»", PressKey.Shot, 1, (0f, a), (0.35f, g))) yield return wait;
            foreach (float wait in Trick("«В упор»", PressKey.Shot, 1, (0f, a), (0.35f, a), (0.7f, a), (1.4f, g))) yield return wait;
            foreach (float wait in Trick("«Занавес»", PressKey.Shot, 1, (0f, a), (0.35f, a), (0.7f, a), (1.4f, a), (1.9f, g))) yield return wait;
            foreach (float wait in Trick("выстрел из прицела", PressKey.Shot, 1, (0f, aim))) yield return wait;
            foreach (float wait in Trick("«Дождь»", PressKey.Shot, 1, (0f, j), (0.45f, g))) yield return wait;
            foreach (float wait in Trick("удар и «Бросок» с него", PressKey.Attack, 2, (0f, h))) yield return wait;
            foreach (float wait in Trick("«Сквозняк»", PressKey.Attack, 1, (0f, m), (0.7f, a))) yield return wait;
            foreach (float wait in Trick("«Взмыв» и два удара в воздухе", PressKey.Attack, 3, (0f, j), (0.05f, a), (0.5f, a), (1f, a))) yield return wait;
            foreach (float wait in Trick("он же, но эффект на Пробеле", PressKey.Jump, 0, (0f, j), (0.05f, a), (0.5f, a), (1f, a))) yield return wait;
            foreach (float wait in Trick("«Гвоздь»", PressKey.Dash, 1, (0f, j), (0.45f, d))) yield return wait;
            foreach (float wait in Trick("он же, но эффект на Пробеле", PressKey.Jump, 0, (0f, j), (0.45f, d))) yield return wait;
            effects.Ended += tell;

            var map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            // ───── Никого рядом — ничего ─────
            map.Next();
            yield return 0.1f;
            fired = 0;
            Only(5, Of(PressKey.Attack, probe), Of(PressKey.Shot, probe));
            foreach (EnemyBody enemy in new List<EnemyBody>(EnemyBody.All)) // кто успел подойти, тех убираем
                if (enemy.IsAlive && (enemy.transform.position - hero.position).sqrMagnitude < 64f) enemy.Shatter();
            foreach (float wait in Press(PressKey.Attack)) yield return wait;
            yield return 0.6f;
            Is(fired == 0 && effects.Playing == 0, "ударила пустоту: эффекта нет");
            effects.Ended -= tell;
        }

        /// <summary>Пары, которые по диздоку должны получиться сами.</summary>
        private static IEnumerable<float> Pairs()
        {
            Effect vortex = Kind("Vortex"), ice = Kind("Ice"), bomb = Kind("Bomb"), ball = Kind("Cannonball");
            var charges = upgrades.GetComponent<PlayerCharges>();
            var amounts = new Dictionary<Effect, int>();
            Action<PressKey, Effect, int> look = (k, e, amount) => amounts[e] = amount;
            int deaths = 0;
            Action<EnemyBody> count = enemy => deaths++;
            effects.Ended += look;
            EnemyBody.Killed += count;
            // Воронка и то, что бьёт по куче: с воронкой должно доставать больше, чем без неё.
            foreach (Effect second in new[] { bomb, ball })
                foreach (PressKey key in new[] { PressKey.Attack, PressKey.Shot })
                {
                    int alone = 0, both = 0;
                    for (int turn = 0; turn < 6; turn++)
                    {
                        foreach (float wait in Gather(40)) yield return wait;
                        yield return 0.4f;
                        if (turn % 2 == 0) Only(5, Of(key, second));
                        else Only(5, Of(key, vortex), Of(key, second));
                        amounts.Clear();
                        foreach (float wait in Press(key)) yield return wait;
                        for (float began = Time.time, shot = 0f; Time.time - began < 4f && !amounts.ContainsKey(second);)
                        {
                            if (turn == 1 && Time.time - began > shot * 0.13f + 0.35f && shot < 9f) ScreenCapture.CaptureScreenshot($"{Shots}/pair_{second.GetType().Name}_{key}_{shot++}.png");
                            yield return 0f;
                        }
                        if (!amounts.TryGetValue(second, out int took)) continue;
                        if (turn % 2 == 0) alone += took;
                        else both += took;
                    }
                    Is(both >= alone && both > 0, $"воронка и {second.Name.ToLower()} на {key.Title()}: за три раза {both}, без воронки {alone}");
                }
            // Воронка на Shift, потом «Сквозняк» по полосе.
            int plain = 0, lined = 0;
            for (int turn = 0; turn < 8; turn++)
            {
                foreach (float wait in Gather(40)) yield return wait;
                for (float waited = 0f; waited < 6f && charges.Left < 2; waited += 0.2f) yield return 0.2f;
                Only(5, turn % 2 == 0 ? Array.Empty<PlayerUpgrades.Upgrade>() : new[] { Of(PressKey.Dash, vortex) });
                input.Move = Vector2.up;
                yield return 0.3f;
                foreach (float wait in Press(PressKey.Dash)) yield return wait;
                yield return 0.35f;
                input.Move = Vector2.down; // назад по той же полосе
                yield return 0.55f;
                deaths = 0;
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                yield return 0.15f;
                if (turn == 1) ScreenCapture.CaptureScreenshot(Shots + "/pair_strip.png");
                yield return 0.55f;
                input.Move = Vector2.zero;
                if (turn % 2 == 0) plain += deaths;
                else lined += deaths;
                yield return 0.6f;
            }
            report.AppendLine($"     воронка на Shift и удар назад по полосе: за четыре раза убито {lined}, без воронки {plain}");
            // Лёд на Пробеле и выстрел: одной пулей всех.
            int best = 0, iced = 0;
            for (int turn = 0; turn < 4 && best < Of(PressKey.Jump, ice).CountAt(1); turn++)
            {
                foreach (float wait in Gather(40)) yield return wait;
                for (float waited = 0f; waited < 6f && charges.Left < 2; waited += 0.2f) yield return 0.2f;
                Only(1, Of(PressKey.Jump, ice));
                foreach (float wait in Press(PressKey.Jump)) yield return wait;
                for (float began = Time.time; Time.time - began < 3f && effects.Playing == 0;) yield return 0f;
                yield return 0.5f;
                iced = 0;
                foreach (EnemyBody enemy in EnemyBody.All)
                    if (enemy.IsIced) iced++;
                deaths = 0;
                foreach (float wait in Press(PressKey.Shot)) yield return wait;
                for (int shot = 0; shot < 6; shot++)
                {
                    if (turn == 0) ScreenCapture.CaptureScreenshot($"{Shots}/pair_ice_{shot}.png");
                    yield return 0.1f;
                }
                best = Mathf.Max(best, deaths);
            }
            Is(best >= Of(PressKey.Jump, ice).CountAt(1), $"лёд на Пробеле и выстрел: замёрзло {iced}, одним выстрелом убито {best}");
            effects.Ended -= look;
            EnemyBody.Killed -= count;
            Only(0);
        }

        private static Effect Kind(string name)
        {
            foreach (Effect effect in effects.All)
                if (effect.GetType().Name == name) return effect;
            return null;
        }

        private static IEnumerable<float> Clean()
        {
            var menu = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>();
            var map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            // ───── Чистка ─────
            foreach (float wait in Gather(40)) yield return wait;
            var held2 = new List<PlayerUpgrades.Upgrade>();
            foreach (Effect effect in effects.All)
                if (held2.Count < upgrades.PerKey) held2.Insert(0, Of(PressKey.Attack, effect));
            Only(5, held2.ToArray());
            for (int i = 0; i < 5 && effects.Playing == 0; i++)
            {
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                for (float began = Time.time; Time.time - began < 1f && effects.Playing == 0;) yield return 0f;
            }
            yield return 0.1f;
            bool played = effects.Playing > 0;
            // Пауза посреди эффекта: всё стоит.
            menu.List.Open();
            int playing = effects.Playing, alive = Alive().Count;
            yield return 1f;
            bool froze = effects.Playing == playing && Alive().Count == alive;
            menu.List.Close();
            yield return 0f;
            vitals.Begin();
            bool clean = effects.Playing == 0 && Free();
            yield return 0.5f;
            Is(played && froze, "эффект на паузе стоит");
            Is(clean && effects.Playing == 0 && Free(), "новая вылазка убрала начатое: никто не занят и не раздут");

            var space = UnityEngine.Object.FindFirstObjectByType<ShoreSpace>();
            var caught = space != null ? (Delegate)typeof(ShoreSpace).GetField("Caught", Hidden)?.GetValue(space) : null;
            Is(caught != null && Array.Exists(caught.GetInvocationList(), c => ReferenceEquals(c.Target, effects)), "переход на другой кусок чистит эффекты: подписка на месте");
            foreach (float wait in Gather(40)) yield return wait;
            Only(5, held2.ToArray());
            for (int i = 0; i < 5 && effects.Playing == 0; i++)
            {
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                for (float began = Time.time; Time.time - began < 1f && effects.Playing == 0;) yield return 0f;
            }
            played = effects.Playing > 0;
            vitals.Mortal = true;
            for (int i = 0; i < 25 && !vitals.IsDead; i++) vitals.TakeBlow(false);
            yield return 0f;
            clean = effects.Playing == 0 && Free();
            for (float dying = 0f; dying < 12f && vitals.IsDead; dying += 0.2f) yield return 0.2f;
            vitals.Mortal = false;
            Is(played && clean && !vitals.IsDead, "смерть посреди эффекта убрала начатое, потом началась новая вылазка");
            yield return 1f;
        }

        private static IEnumerable<float> Fight()
        {
            var map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            // ───── Минута драки ─────
            float plain = 0f;
            for (int first = -1; first < effects.All.Count; first += first < 0 ? 1 : 3)
            {
                bool full = first >= 0;
                map.Next();
                foreach (float wait in Gather(40)) yield return wait;
                Only(0);
                if (full)
                    for (int i = 0; i < PressKeys.All.Length * upgrades.PerKey; i++) upgrades.Put(Of(PressKeys.All[i / upgrades.PerKey], effects.All[(i + first) % effects.All.Count]), 5);
                int kills = 0, frames = 0, long16 = 0, live = 0;
                Action<EnemyBody> fall = enemy => kills++;
                EnemyBody.Killed += fall;
                float total = 0f, slow = 0f, start = Time.time, length = full ? 60f : 25f, next = 0f;
                int turn = 0;
                while (Time.time - start < length)
                {
                    Rest();
                    float now = Time.time - start;
                    if (now >= next)
                    {
                        turn++;
                        int act = turn % 8;
                        if (act == 5) input.ShotPressed = true;
                        else if (act == 6) input.DashPressed = true;
                        else if (act == 7) input.JumpPressed = true;
                        else input.AttackPressed = true;
                        next = now + (act == 7 ? 1.5f : act == 6 ? 0.6f : 0.35f);
                    }
                    yield return 0f;
                    float took = Time.unscaledDeltaTime * 1000f;
                    frames++;
                    total += took;
                    slow = Mathf.Max(slow, took);
                    if (took > 16.7f) long16++;
                    live = Mathf.Max(live, EnemyBody.All.Count);
                }
                Rest();
                EnemyBody.Killed -= fall;
                report.AppendLine($"     {(full ? "полный билд с " + effects.All[first].Name : "без карточек")}: кадр в среднем {total / frames:0.0} мс, худший {slow:0}, длиннее 16,7 мс {100f * long16 / frames:0.0}% кадров, убийств в секунду {kills / length:0.0}, живых тел до {live}");
                if (full) Is(total / frames < 16f, $"полный билд держит кадр: {total / frames:0.0} мс, без карточек {plain:0.0}");
                else plain = total / frames;
            }
        }

        /// <summary>Играет приём по секундам и считает, сколько раз сработала его кнопка. Кулак врага может сорвать приём, поэтому пробует до четырёх раз.</summary>
        private static IEnumerable<float> Trick(string name, PressKey key, int expected, params (float at, string what)[] steps)
        {
            int runs = 0;
            Action<PressKey, Effect, int> look = (k, e, amount) => runs++;
            var charges = upgrades.GetComponent<PlayerCharges>();
            for (int attempt = 0; attempt < 4; attempt++)
            {
                foreach (float wait in Gather(40)) yield return wait;
                for (float waited = 0f; waited < 6f && charges.Left < 2; waited += 0.2f) yield return 0.2f;
                yield return 0.6f;
                Only(1, Of(key, Kind("Lightning")));
                runs = 0;
                effects.Ended += look;
                float began = Time.time;
                int next = 0;
                while (Time.time - began < steps[steps.Length - 1].at + 3.2f)
                {
                    input.AttackPressed = input.ShotPressed = input.DashPressed = input.JumpPressed = false;
                    float now = Time.time - began;
                    if (next < steps.Length && now >= steps[next].at)
                    {
                        string what = steps[next++].what;
                        if (what == "A" || what == "H") input.AttackPressed = true;
                        if (what == "S" || what == "R") input.ShotPressed = true;
                        if (what == "D") input.DashPressed = true;
                        if (what == "J") input.JumpPressed = true;
                        if (what == "H") input.AttackHeld = true;
                        if (what == "R") input.ShotHeld = true;
                        if (what == "M") input.Move = Vector2.up;
                    }
                    if (now > 0.8f) input.ShotHeld = input.AttackHeld = false;
                    if (now > 1.2f) input.Move = Vector2.zero;
                    yield return 0f;
                }
                effects.Ended -= look;
                Rest();
                input.Move = Vector2.zero;
                if (runs == expected) break;
            }
            Is(runs == expected, $"{name}: {key.Title()} сработал {runs} из {expected}");
        }

        private static IEnumerable<float> Click(RectTransform at)
        {
            input.Pointer = at.TransformPoint(at.rect.center);
            input.Clicked = true;
            yield return 0f;
            input.Clicked = false;
            yield return 0f;
        }

        /// <summary>Никто не занят эффектом и не раздут.</summary>
        private static bool Free()
        {
            foreach (EnemyBody enemy in EnemyBody.All)
                if (enemy.Claim != null || enemy.KeepsWhole || enemy.IsIced || !Mathf.Approximately(enemy.GetComponentInChildren<Animator>().transform.localScale.x, 1f)) return false;
            return true;
        }

        /// <summary>Все на разные кнопки и с разными эффектами. Эффектов меньше трёх — хотя бы на разные кнопки.</summary>
        private static bool Differ(IReadOnlyList<PlayerUpgrades.Card> cards, int kinds)
        {
            for (int i = 0; i < cards.Count; i++)
                for (int k = 0; k < i; k++)
                    if (cards[i].Upgrade.Key == cards[k].Upgrade.Key || (kinds >= 3 && cards[i].Upgrade.Effect == cards[k].Upgrade.Effect)) return false;
            return true;
        }

        private static bool Raises(IReadOnlyList<PlayerUpgrades.Card> cards)
        {
            foreach (PlayerUpgrades.Card card in cards)
                if (card.Upgrade.Level > 0) return true;
            return false;
        }

        /// <summary>Есть что поднимать: стоит и не докачано.</summary>
        private static bool Raisable()
        {
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
                if (upgrade.Level > 0 && upgrade.Level < upgrades.Most) return true;
            return false;
        }

        /// <summary>Кроме этих есть ещё чем поднять стоящее.</summary>
        private static bool Spare(List<PlayerUpgrades.Card> past)
        {
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
                if (upgrade.Level > 0 && upgrade.Level < upgrades.Most && !past.Exists(c => c.Upgrade == upgrade)) return true;
            return false;
        }
    }
}
