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
    /// Проверка уровней и карточек без рук, на открытом «Береге»: сама входит в Play, копит уровни, открывает окно, собирает полный билд
    /// и меряет, что каждая карточка делает на самом деле. Итог в Logs/UpgradeCheck.log, кадры в Logs/Upgrades.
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

        /// <summary>В билде остаётся одна карточка такого уровня.</summary>
        private static void Only(PlayerUpgrades upgrades, UpgradeKind kind, int level)
        {
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
                typeof(PlayerUpgrades.Upgrade).GetProperty("Level").SetValue(upgrade, upgrade.Kind == kind ? level : 0);
            Call(upgrades, "Apply");
        }

        /// <summary>Ждёт, пока вокруг героини наберётся толпа.</summary>
        private static IEnumerable<float> Gather(Transform hero, int amount)
        {
            for (float waited = 0f; waited < 25f; waited += 0.25f)
            {
                int close = 0;
                foreach (EnemyBody enemy in EnemyBody.All)
                    if (enemy.IsAlive && enemy.IsOnFeet && (enemy.transform.position - hero.position).sqrMagnitude < 36f) close++;
                if (close >= amount) yield break;
                yield return 0.25f;
            }
        }

        private static float Flat(Vector3 a, Vector3 b)
        {
            a.y = b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private static IEnumerator<float> Steps()
        {
            yield return 1f;
            var upgrades = UnityEngine.Object.FindFirstObjectByType<PlayerUpgrades>();
            var menu = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>();
            var map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            Is(upgrades != null && menu != null, "компонент на героине, окно появилось само");
            if (upgrades == null || menu == null) yield break;
            Transform hero = upgrades.transform;
            var input = upgrades.GetComponent<PlayerInputReader>();
            var vitals = upgrades.GetComponent<PlayerVitals>();
            var charges = upgrades.GetComponent<PlayerCharges>();
            var combat = upgrades.GetComponent<PlayerCombat>();
            var flight = upgrades.GetComponent<KatanaFlight>();
            var ram = upgrades.GetComponent<PlayerRam>();
            var animator = upgrades.GetComponentInChildren<Animator>();
            Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            input.enabled = false; // дальше кнопки жмём отсюда
            input.Move = input.Look = Vector2.zero;
            vitals.Mortal = false;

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
            foreach (EnemyBody enemy in Alive().GetRange(0, 5)) enemy.TakeHit(Vector3.forward, 99, 5f, 3f, 0f, HitBy.Pin);
            Is(counted == 5 && upgrades.Share > 0f, "сбитые по цепочке дают");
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
            Is(offered.Count == 3 && offered[0].Upgrade != offered[1].Upgrade && offered[1].Upgrade != offered[2].Upgrade && offered[0].Upgrade != offered[2].Upgrade, "три разные карточки: " + offered[0].Upgrade.Name + ", " + offered[1].Upgrade.Name + ", " + offered[2].Upgrade.Name);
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
            Is(offered[1].Upgrade.Level == offered[1].Gain && upgrades.Pending == 1, $"цифра 2 взяла вторую: {offered[1].Upgrade.Name}, {offered[1].Rarity}, +{offered[1].Gain}");
            yield return 0.6f;
            bool dealt = menu.IsOpen && upgrades.Offer().Count == 3;
            input.NumberPressed = 1;
            yield return 0f;
            input.NumberPressed = 0;
            yield return 0.6f;
            Is(dealt && !menu.IsOpen && Time.timeScale == 1f && upgrades.Pending == 0, "второй уровень раздало сразу, потом окно закрылось само");
            input.ShotHeld = false;
            vitals.Mortal = false;

            // ───── Редкость и полный билд ─────
            foreach (int lucky in new[] { 0, 5 })
            {
                Only(upgrades, UpgradeKind.Luck, lucky);
                var rolls = new int[3];
                for (int i = 0; i < 20000; i++) rolls[(int)(UpgradeRarity)Call(upgrades, "Roll", 5)]++;
                float rare = rolls[1] / 20000f, legendary = rolls[2] / 20000f;
                Is(Near(rare, lucky == 0 ? 0.25f : 0.5f, 0.02f) && Near(legendary, lucky == 0 ? 0.05f : 0.15f, 0.015f), $"удача {lucky}: редких {rare:P0}, легендарных {legendary:P0}");
            }
            vitals.Begin();
            int taken = 0;
            for (; taken < 80; taken++)
            {
                upgrades.Gain();
                IReadOnlyList<PlayerUpgrades.Card> offer = upgrades.Offer();
                if (offer.Count == 0) break;
                upgrades.Take(offer[taken % offer.Count]);
            }
            int sum = 0, numbers = 0;
            var build = new StringBuilder();
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
            {
                sum += upgrade.Level;
                if (upgrade.IsNumber && upgrade.Level > 0) numbers++;
                build.Append(upgrade.Name + " " + upgrade.Level + ", ");
            }
            Is(sum == 50 && numbers == 4 && upgrades.Pending == 0 && upgrades.IsFull, $"полный билд за {taken} карточек, чисел четыре, лишних уровней нет: {build}");

            // ───── Вид окна ─────
            vitals.Begin();
            upgrades.Gain();
            upgrades.Gain();
            var list = (List<PlayerUpgrades.Card>)Peek(upgrades, "offer");
            for (int i = 0; i < 3000; i++)
            {
                list.Clear();
                upgrades.Offer();
                if (list[0].Rarity != list[1].Rarity && list[1].Rarity != list[2].Rarity && list[0].Rarity != list[2].Rarity && !list[0].Upgrade.IsNumber && list[2].Upgrade.IsNumber) break;
            }
            input.Pointer = Vector2.zero;
            yield return 1.2f;
            ScreenCapture.CaptureScreenshot(Shots + "/2_live.png");
            yield return 0f;
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 0f;
            ScreenCapture.CaptureScreenshot(Shots + "/2_open_0.png");
            yield return 0.06f;
            ScreenCapture.CaptureScreenshot(Shots + "/2_open_1.png");
            yield return 0.06f;
            ScreenCapture.CaptureScreenshot(Shots + "/2_open_2.png");
            yield return 0.8f;
            ScreenCapture.CaptureScreenshot(Shots + "/2_cards.png");
            yield return 0.3f;

            // ───── Переброс: дважды цифрой, раз мышью, четвёртого нет ─────
            // Куда щёлкать, спрашиваем у самих плашек: Screen отсюда отдаёт размер не игры, а активного окна редактора.
            Transform swap = menu.Swap;
            bool fresh = upgrades.Rerolls == 3;
            for (int turn = 0; turn < 4; turn++)
            {
                var past = new List<PlayerUpgrades.Card>(list);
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
                        fresh &= turn == 3 ? list.Contains(old) : card.Upgrade != old.Upgrade;
                fresh &= list.Count == 3 && upgrades.Rerolls == Mathf.Max(2 - turn, 0) && upgrades.Pending == 2 && menu.IsOpen;
                if (turn == 0 || turn == 3) ScreenCapture.CaptureScreenshot(Shots + "/2_reroll_" + upgrades.Rerolls + ".png");
                yield return 0.2f;
            }
            Is(fresh, "переброс: три раза все карточки новые, цифрой и мышью, на четвёртый не меняются, уровень не тратится");

            PlayerUpgrades.Upgrade wanted = list[0].Upgrade;
            int had = wanted.Level, gives = list[0].Gain;
            input.Pointer = menu.CardAt(0).position;
            input.Clicked = true;
            yield return 0f;
            input.Clicked = false;
            input.Pointer = Vector2.zero;
            yield return 0.1f;
            ScreenCapture.CaptureScreenshot(Shots + "/2_strike.png");
            yield return 0.6f;
            Is(wanted.Level == had + gives && upgrades.Pending == 1 && menu.IsOpen, "щелчок мышью взял левую карточку");

            bool opened = menu.IsOpen;
            map.Next();
            yield return 0.3f;
            Is(opened && !menu.IsOpen && Time.timeScale == 1f && upgrades.Pending == 0 && upgrades.Rerolls == 3, "новая карта при открытом окне закрыла его, пустила время и вернула перебросы");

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

            // ───── Не глядя ─────
            foreach (float wait in Gather(hero, 30)) yield return wait;
            Only(upgrades, UpgradeKind.Glance, 5);
            int was = combat.Landed;
            input.ShotPressed = true;
            yield return 0f;
            input.ShotPressed = false;
            yield return 0.15f;
            ScreenCapture.CaptureScreenshot(Shots + "/3_glance.png");
            yield return 0.5f;
            Is(combat.Landed - was == 6, "«Не глядя»: одна пуля задела " + (combat.Landed - was));

            // ───── Карусель ─────
            yield return 0.5f;
            foreach (float wait in Gather(hero, 45)) yield return wait;
            Only(upgrades, UpgradeKind.Carousel, 5);
            var spun = (Dictionary<EnemyBody, int>)Peek(combat, "spun");
            int bullets = 0;
            float far = 0f;
            Action<string, int, int> look = (name, index, amount) =>
            {
                if (name != "Gun_2") return;
                bullets = Mathf.Max(bullets, index + 1);
                foreach (EnemyBody enemy in spun.Keys) far = Mathf.Max(far, Flat(enemy.transform.position, hero.position));
            };
            combat.Contacted += look;
            for (int attempt = 0; attempt < 4 && bullets == 0; attempt++) // толпа бьёт и может сорвать серию
            {
                for (int i = 0; i < 2; i++)
                {
                    input.AttackPressed = true;
                    yield return 0f;
                    input.AttackPressed = false;
                    yield return 0.2f;
                }
                input.ShotPressed = true;
                yield return 0f;
                input.ShotPressed = false;
                yield return 0.4f;
                ScreenCapture.CaptureScreenshot(Shots + "/4_carousel.png");
                yield return 0.9f;
            }
            combat.Contacted -= look;
            Is(bullets == 16 && far > 6f, $"«Карусель»: пуль {bullets}, задетых {spun.Count}, достала до {far:0.0} м");

            // ───── Бросок ─────
            foreach (float wait in Gather(hero, 45)) yield return wait;
            Only(upgrades, UpgradeKind.Toss, 5);
            int flying = 0;
            bool shot = false;
            input.AttackPressed = input.AttackHeld = true;
            yield return 0f;
            input.AttackPressed = false;
            for (float began = Time.time; Time.time - began < 2.2f;)
            {
                if (flight.IsAway) input.AttackHeld = false;
                flying = Mathf.Max(flying, flight.GhostsFlying);
                if (!shot && flight.GhostsFlying == 5 && Time.time - began > 0.85f)
                {
                    shot = true;
                    ScreenCapture.CaptureScreenshot(Shots + "/5_toss.png");
                }
                yield return 0f;
            }
            Is(flying == 5 && flight.GhostsFlying == 0 && !flight.IsAway, "«Бросок»: призрачных летело " + flying + ", все вернулись");

            // ───── Гильотина ─────
            foreach (float wait in Gather(hero, 45)) yield return wait;
            Only(upgrades, UpgradeKind.Guillotine, 5);
            var surges = (System.Collections.IList)Peek(combat, "surges");
            Vector3 origin = Vector3.zero;
            far = 0f;
            int washed = 0, waves = 0;
            for (float began = Time.time; Time.time - began < 3f;)
            {
                input.AttackPressed = Time.time - began < 1.6f && Time.frameCount % 6 == 0;
                if (surges.Count > 0)
                {
                    object surge = surges[0];
                    var at = (Vector3)surge.GetType().GetField("At").GetValue(surge);
                    if (washed == 0) origin = hero.position;
                    washed = Mathf.Max(washed, ((HashSet<EnemyBody>)surge.GetType().GetField("Hit").GetValue(surge)).Count);
                    far = Mathf.Max(far, Flat(at, origin));
                    if (far > 5f + 4f * waves && waves < 4) ScreenCapture.CaptureScreenshot(Shots + "/6_wave_" + ++waves + ".png");
                }
                yield return 0f;
            }
            input.AttackPressed = false;
            Is(far > 8f, $"«Гильотина»: волна дошла до {far:0.0} м (без стен и обрывов 20), задела вместе с ударом {washed}");

            // ───── Кегли ─────
            map.Next();
            yield return 0.1f;
            // Волна отдельно, пока толпы нет: как она выглядит без крови.
            Only(upgrades, UpgradeKind.Guillotine, 5);
            var series = (PlayerCombat.Strike[])Peek(combat, "series");
            Call(combat, "Surges", series[3].blows[0], hero.forward);
            yield return 0.15f;
            ScreenCapture.CaptureScreenshot(Shots + "/6_wave_clean_1.png");
            yield return 0.25f;
            ScreenCapture.CaptureScreenshot(Shots + "/6_wave_clean_2.png");
            yield return 1f;
            List<EnemyBody> crowd;
            foreach (float wait in Gather(hero, 45)) yield return wait;
            Only(upgrades, UpgradeKind.Pins, 5);
            var links = (System.Collections.IList)Peek(ram, "links");
            // Самый тесный угол толпы: цепочке должно быть кого валить.
            EnemyBody pin = null;
            Vector3 outward = Vector3.forward;
            int crowded = 0;
            crowd = Alive();
            foreach (EnemyBody enemy in crowd)
            {
                int near = 0;
                Vector3 middle = Vector3.zero;
                foreach (EnemyBody other in crowd)
                {
                    if (other == enemy || Flat(other.transform.position, enemy.transform.position) > 4f) continue;
                    near++;
                    middle += other.transform.position - enemy.transform.position;
                }
                if (near <= crowded) continue;
                crowded = near;
                pin = enemy;
                outward = middle;
            }
            outward.y = 0f;
            pin.TakeHit(outward.normalized, 1, 10f, 5f, 0f, HitBy.Body);
            Call(ram, "Chain", pin, outward.normalized);
            object chain = links[0];
            yield return 2.5f;
            int felled = ((HashSet<EnemyBody>)chain.GetType().GetField("Hit").GetValue(chain)).Count;
            Is(felled == 6 && links.Count == 0, "кегли: один сбитый повалил ещё " + (felled - 1) + ", рядом стояло " + crowded);

            // ───── Сквозняк ─────
            var lengths = new float[2];
            for (int k = 0; k < 2; k++)
            {
                map.Next();
                Only(upgrades, UpgradeKind.Draft, k * 5);
                input.Move = Vector2.up;
                yield return 0.7f;
                input.AttackPressed = true;
                yield return 0f;
                input.AttackPressed = false;
                yield return 0f;
                Vector3 from = hero.position;
                float top = 0f;
                while (combat.StrikeName == "Draft")
                {
                    top = Flat(hero.position, from);
                    yield return 0f;
                }
                lengths[k] = top;
                input.Move = Vector2.zero;
                yield return 1f;
            }
            Is(Near(upgrades.DraftWide, 2f, 0.001f) && Near(upgrades.DraftLong, 1.5f, 0.001f), $"«Сквозняк»: длина {lengths[0]:0.0} и {lengths[1]:0.0} м, шире в {upgrades.DraftWide} раза");

            // ───── Числа ─────
            float plain = 0f, longest = 0f, slowPlain = 0f, slowLong = 0f;
            Only(upgrades, UpgradeKind.Reach, 0);
            foreach (float wait in Swing(combat, input, "7_reach_0", (reached, slow) => { plain = reached; slowPlain = slow; })) yield return wait;
            Only(upgrades, UpgradeKind.Reach, 5);
            foreach (float wait in Swing(combat, input, "8_reach_5", (reached, slow) => { longest = reached; slowLong = slow; })) yield return wait;
            Is(longest > plain * 1.3f, $"«Размах»: серия достала до {plain:0.0} и {longest:0.0} м. Самый длинный кадр {slowPlain * 1000f:0} и {slowLong * 1000f:0} мс");

            Only(upgrades, UpgradeKind.Double, 5);
            foreach (float wait in Gather(hero, 45)) yield return wait;
            int doubled = 0, tried = 0;
            foreach (EnemyBody enemy in Alive())
            {
                if (enemy.Health != 2) continue;
                tried++;
                enemy.TakeHit(Vector3.forward, 1, 3f, 0f, 0f);
                if (!enemy.IsAlive) doubled++;
            }
            Is(tried > 25 && doubled > tried * 0.32f && doubled < tried * 0.68f, $"«Двойной удар»: {doubled} из {tried}");

            Only(upgrades, UpgradeKind.Refill, 5);
            yield return 1.5f;
            for (int i = 0; i < 6; i++)
            {
                charges.Press();
                charges.Pay();
            }
            int empty = charges.Left;
            float started = Time.time;
            while (charges.Left < 1 && Time.time - started < 4f) yield return 0f;
            float back = Time.time - started;
            Is(empty == 0 && Near(back, 2f / 2.25f, 0.06f), $"«Быстрые руки»: заряд вернулся за {back:0.00} с");

            Only(upgrades, UpgradeKind.Bond, 5);
            foreach (float wait in Gather(hero, 1)) yield return wait;
            vitals.Mortal = true;
            vitals.Fall();
            vitals.Fall();
            vitals.Mortal = false;
            matter = vitals.Materiality;
            Alive()[0].TakeHit(Vector3.forward, 99, 5f, 3f, 0f);
            Is(Near(vitals.Materiality - matter, 0.003f, 0.0001f), $"«Крепкая связь»: убийство вернуло {100f * (vitals.Materiality - matter):0.00}% материальности");
        }

        /// <summary>Ждёт толпу вокруг и рубит полную серию. Сообщает, до кого самого дальнего достала, и самый длинный кадр.</summary>
        private static IEnumerable<float> Swing(PlayerCombat combat, PlayerInputReader input, string shot, Action<float, float> done)
        {
            Transform hero = combat.transform;
            for (float waited = 0f; waited < 30f; waited += 0.25f)
            {
                int close = 0;
                foreach (EnemyBody enemy in EnemyBody.All)
                    if (enemy.IsAlive && (enemy.transform.position - hero.position).sqrMagnitude < 36f) close++;
                if (close >= 45) break;
                yield return 0.25f;
            }
            var list = (List<EnemyBody>)typeof(PlayerCombat).GetField("hurt", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(combat);
            float far = 0f, slow = 0f;
            int victims = 0, strikes = 0;
            Action<string, int, int> look = (name, index, amount) =>
            {
                if (!name.StartsWith("Katana_")) return;
                strikes++;
                victims += amount;
                if (name == "Katana_4") return; // её трещина и так идёт на пять метров
                foreach (EnemyBody enemy in list)
                {
                    Vector3 to = enemy.transform.position - hero.position;
                    to.y = 0f;
                    far = Mathf.Max(far, to.magnitude);
                }
            };
            combat.Contacted += look;
            var shown = new HashSet<string>();
            double end = EditorApplication.timeSinceStartup + 2.6;
            while (EditorApplication.timeSinceStartup < end)
            {
                input.AttackPressed = Time.frameCount % 6 == 0;
                slow = Mathf.Max(slow, Time.unscaledDeltaTime);
                if (combat.IsCutting && strikes > shown.Count && shown.Add(combat.StrikeName)) ScreenCapture.CaptureScreenshot(Shots + "/" + shot + "_" + combat.StrikeName + ".png");
                yield return 0f;
            }
            input.AttackPressed = false;
            combat.Contacted -= look;
            report.AppendLine($"     серия: касаний {strikes}, задето {victims}, дальше всех {far:0.0} м");
            done(far, slow);
            yield return 1f;
        }
    }
}
