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
    /// Долго: минут десять. В Logs/UpgradeCheck.only можно перечислить, что гонять: menu, tricks, spikes, mines, perks, perkview, echo, volley, heavy, clean, pairs, fight и имена классов эффектов.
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
            if (EditorApplication.isPlayingOrWillChangePlaymode) return; // иначе проверка запустилась бы сама на следующем Play, хоть бы и у автора
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                File.WriteAllText(LogPath, "Открыт не «Берег», проверка не запускалась\n");
                return;
            }
            // Чужую проверку позвали, пока шёл Play: она ждёт следующего и в общем испортила бы итог и себе, и нам. Пусть пройдёт одна.
            foreach (string other in new[] { "Musou.RunCheck", "Musou.RunCheck.Again", "Musou.RobotCheck", "Musou.AirCheck", "Musou.PauseCheck", "Musou.BaseCheck", "Musou.BaseCheck.Again" })
                if (SessionState.GetBool(other, false))
                {
                    File.WriteAllText(LogPath, "Сначала идёт чужая проверка: " + other + "\n");
                    EditorApplication.EnterPlaymode();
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
            EditorApplication.LockReloadAssemblies(); // рядом работают другие: их пересборка подождёт конца проверки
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
            EditorApplication.UnlockReloadAssemblies();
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
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.Passives) upgrades.Put(upgrade, 0);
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
            if (Wants("spikes"))
                foreach (float wait in Thorns()) yield return wait;
            if (Wants("mines"))
                foreach (float wait in Blasts()) yield return wait;
            if (asked != null && Wants("mineview"))
                foreach (float wait in MineView()) yield return wait;
            if (Wants("perks"))
                foreach (float wait in Simples()) yield return wait;
            if (Wants("perkview"))
                foreach (float wait in PerkView()) yield return wait;
            if (asked != null && Wants("perkpace"))
                foreach (float wait in Paces()) yield return wait;
            if (Wants("volley"))
                foreach (float wait in Volleys()) yield return wait;
            if (Wants("heavy"))
                foreach (float wait in Heavy()) yield return wait;
            if (Wants("echo"))
                foreach (float wait in Echoes()) yield return wait;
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
            var plainly = new List<PlayerUpgrades.Card>(upgrades.Offer());
            bool dealt = menu.IsOpen && plainly.Count == 3 && plainly.TrueForAll(c => c.Upgrade.Perk != null && c.Gain == 1);
            input.NumberPressed = 1;
            yield return 0f;
            input.NumberPressed = 0;
            yield return 0.6f;
            Is(dealt && !menu.IsOpen && Time.timeScale == 1f && upgrades.Pending == 0, "второй уровень раздало сразу, и он из простых, потом окно закрылось само");
            input.ShotHeld = false;
            vitals.Mortal = false;

            // ───── Правила раздачи, редкость, полный билд ─────
            var rolls = new int[3];
            for (int i = 0; i < 20000; i++) rolls[(int)(UpgradeRarity)Call(upgrades, "Roll", 5)]++;
            Is(Near(rolls[1] / 20000f, 0.25f, 0.02f) && Near(rolls[2] / 20000f, 0.05f, 0.015f), $"редких {rolls[1] / 20000f:P0}, легендарных {rolls[2] / 20000f:P0}");
            bool differs = true, raises = true, turns = true;
            int taken = 0, onces = 0, shown = 0;
            for (int run = 0; run < 200; run++)
            {
                vitals.Begin();
                for (taken = 0; taken < 220; taken++)
                {
                    upgrades.Gain();
                    IReadOnlyList<PlayerUpgrades.Card> offer = upgrades.Offer();
                    if (offer.Count == 0) break;
                    bool simple = offer[0].Upgrade.Perk != null;
                    // Раз в четыре уровня эффекты, между ними простые. Кончились одни — выпадают другие.
                    turns &= simple == (taken % 4 != 0) || ((List<PlayerUpgrades.Upgrade>)Call(upgrades, simple ? "AbleEffects" : "AblePerks")).Count == 0;
                    for (int i = 0; i < offer.Count; i++)
                    {
                        turns &= (offer[i].Upgrade.Perk != null) == simple;
                        for (int k = 0; k < i; k++) turns &= offer[i].Upgrade != offer[k].Upgrade;
                        if (!simple || taken > 12) continue;
                        shown++;
                        if (offer[i].Upgrade.Perk.Once) onces++;
                    }
                    if (simple) { }
                    else if (taken == 0) differs &= Differ(offer, kinds);
                    else raises &= Raises(offer, true) || (!Raisable(true) && (Raises(offer, false) || !Raisable(false)));
                    upgrades.Take(offer[UnityEngine.Random.Range(0, offer.Count)]);
                    foreach (PressKey key in PressKeys.All) raises &= upgrades.On(key) <= upgrades.PerKey;
                }
            }
            Is(differs, "двести вылазок: первый выбор всегда из трёх разных кнопок и эффектов" + (kinds < 3 ? " (эффектов пока меньше трёх, поэтому только кнопок)" : ""));
            Is(turns, $"эффекты на 1-м, 5-м, 9-м уровне, между ними три разные простые; из простых одноразовых {100f * onces / Mathf.Max(shown, 1):0}% карточек");
            Is(raises, "со второго выбора всегда есть чем поднять то, что стоит на кнопках, а на кнопке один эффект");
            int sum = 0, seconds = 0;
            bool paired = true;
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) sum += upgrade.Level;
            foreach (PlayerUpgrades.Upgrade extra in upgrades.Extras)
            {
                seconds += extra.Level;
                paired &= extra.Level == (extra.Main.Level > 0 ? upgrades.Most : 0);
            }
            foreach (PlayerUpgrades.Upgrade passive in upgrades.Passives) paired &= passive.Level == upgrades.Most;
            foreach (PlayerUpgrades.Upgrade perk in upgrades.Perks) paired &= perk.Level == (perk.Perk.Drops ? upgrades.MostOf(perk) : 0);
            Is(sum == places * upgrades.Most && paired && upgrades.Pending == 0 && upgrades.IsFull, $"полный билд за {taken} карточек: {sum} уровней эффектов, {seconds} вторых карточек, пассивные и простые докачаны, лишних нет");

            // ───── Вид окна ─────
            vitals.Begin();
            foreach (PressKey key in PressKeys.All)
                if (key != PressKey.Dash) upgrades.Put(Of(key, effects.All[key == PressKey.Shot ? 0 : kinds - 1]), 1 + (int)key);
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

            // ───── Карточка «Канонады» ─────
            var before2 = new List<PlayerUpgrades.Card>(list);
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 0.5f;
            var stood = new Dictionary<PlayerUpgrades.Upgrade, int>();
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) stood[upgrade] = upgrade.Level;
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) upgrades.Put(upgrade, 0);
            foreach (PressKey key in PressKeys.All) upgrades.Put(Of(key, Kind("Cannonball")), 3);
            upgrades.Put(upgrades.Passives[0], 2);
            upgrades.Put(upgrades.Passives[1], 1);
            upgrades.Put(upgrades.Passives[2], 1);
            upgrades.Put(Of(PressKey.Attack, Kind("Cannonball")).Extra, 2);
            bool dealt2 = false;
            for (int i = 0; i < 6000 && !dealt2; i++)
            {
                list.Clear();
                upgrades.Offer();
                dealt2 = list[0].Upgrade.Main != null && list[1].Upgrade.Main == null;
            }
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 1f;
            ScreenCapture.CaptureScreenshot(Shots + "/2_cards_volley.png");
            yield return 0.3f;
            // ───── Карточка пассивного ─────
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 0.5f;
            bool passively = false;
            for (int i = 0; i < 6000 && !passively; i++)
            {
                list.Clear();
                upgrades.Offer();
                passively = list[1].Upgrade == upgrades.Passives[2]; // минирование: самое длинное название, и слово после числа своё
            }
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 1f;
            ScreenCapture.CaptureScreenshot(Shots + "/2_cards_passive.png");
            yield return 0.3f;
            Is(passively, "пассивная карточка выпадает: " + list[1].Upgrade);
            Is(dealt2, "вторая карточка выпадает, пока её эффект стоит");
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 0.5f;
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All) upgrades.Put(upgrade, 0);
            foreach (PlayerUpgrades.Upgrade passive in upgrades.Passives) upgrades.Put(passive, 0);
            foreach (KeyValuePair<PlayerUpgrades.Upgrade, int> was in stood) upgrades.Put(was.Key, was.Value);
            list.Clear();
            list.AddRange(before2);
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 1f;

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
                fresh &= list.Count == 3 && upgrades.Rerolls == Mathf.Max(2 - turn, 0) && upgrades.Pending == 2 && menu.IsOpen && Raises(list, false);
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
            // Вторая карточка: без своего эффекта не ставится, вместе с ним и снимается.
            PlayerUpgrades.Upgrade ball = Of(PressKey.Shot, Kind("Cannonball")), more = ball.Extra;
            foreach (float wait in Click(menu.List.SquareOf(more, 3))) yield return wait;
            put &= more.Level == 0;
            foreach (float wait in Click(menu.List.SquareOf(ball, 5))) yield return wait;
            foreach (float wait in Click(menu.List.SquareOf(more, 3))) yield return wait;
            put &= more.Level == 3 && upgrades.On(PressKey.Shot) == 1;
            yield return 0.2f;
            ScreenCapture.CaptureScreenshot(Shots + "/3_list_volley.png");
            yield return 0.3f;
            foreach (float wait in Click(menu.List.SquareOf(ball, 5))) yield return wait;
            put &= more.Level == 0;
            foreach (float wait in Click(menu.List.SquareOf(upgrades.Passives[0], 3))) yield return wait;
            foreach (float wait in Click(menu.List.SquareOf(upgrades.Passives[1], 2))) yield return wait;
            foreach (float wait in Click(menu.List.SquareOf(upgrades.Passives[2], 5))) yield return wait;
            put &= upgrades.Passives[0].Level == 3 && upgrades.Passives[1].Level == 2 && upgrades.Passives[2].Level == 5;
            // Кнопка занята: новый эффект встаёт вместо прежнего.
            PlayerUpgrades.Upgrade other = Of(PressKey.Jump, effects.All[0]);
            foreach (float wait in Click(menu.List.SquareOf(other, 3))) yield return wait;
            put &= other.Level == 3 && two.Level == 0 && upgrades.On(PressKey.Jump) == 1;
            foreach (float wait in Click(menu.List.SquareOf(other, 3))) yield return wait;
            yield return 0.2f;
            ScreenCapture.CaptureScreenshot(Shots + "/3_list_passive.png");
            yield return 0.3f;
            menu.List.Close();
            yield return 0.2f;
            Is(put && Time.timeScale == 1f && !input.Paused, "F7: щелчок ставит уровень, второй снимает, время при закрытии пошло");

            // ───── Пауза: ядро с «Канонадой» ─────
            var pause = UnityEngine.Object.FindFirstObjectByType<PauseMenu>();
            upgrades.Put(upgrades.Passives[0], 4);
            upgrades.Put(upgrades.Passives[1], 5);
            upgrades.Put(upgrades.Passives[2], 2);
            upgrades.Put(ball, 4);
            upgrades.Put(more, 5);
            upgrades.Put(Of(PressKey.Jump, ball.Effect), 4);
            upgrades.Put(Of(PressKey.Jump, ball.Effect).Extra, 5);
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            yield return 1.2f;
            ScreenCapture.CaptureScreenshot(Shots + "/4_pause_volley.png");
            foreach (PressKey key in new[] { PressKey.Shot, PressKey.Jump })
            {
                RectTransform slot = pause.SlotAt((int)key, 0);
                input.Pointer = slot.TransformPoint(slot.rect.center);
                yield return 0.7f;
                ScreenCapture.CaptureScreenshot($"{Shots}/4_pause_volley_{key}.png");
                yield return 0.2f;
            }
            input.Pointer = pause.AsideAt(1).TransformPoint(pause.AsideAt(1).rect.center);
            yield return 0.7f;
            ScreenCapture.CaptureScreenshot(Shots + "/4_pause_echo.png");
            yield return 0.2f;
            input.Pointer = pause.AsideAt(2).TransformPoint(pause.AsideAt(2).rect.center);
            yield return 0.7f;
            ScreenCapture.CaptureScreenshot(Shots + "/4_pause_mines.png");
            yield return 0.2f;
            input.Pointer = Vector2.zero;
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            yield return 0.8f;
            Is(!pause.IsOpen && Time.timeScale == 1f, "пауза открылась и закрылась");
            vitals.Begin();
        }

        private static IEnumerable<float> Each(Effect effect)
        {
            foreach (PressKey key in PressKeys.All)
            {
                int low = 0, high = 0, runs = 0;
                foreach (float wait in Try(key, effect, 1, false, (amount, times, deaths) => { low = amount; runs = times; })) yield return wait;
                PlayerUpgrades.Upgrade upgrade = Of(key, effect);
                int least = upgrade.CountAt(1), most = upgrade.CountAt(5);
                for (int turn = 0; turn < 3 && high <= least; turn++) // уперлось в камень или толпа жидкая: ещё раз
                    foreach (float wait in Try(key, effect, 5, true, (amount, times, deaths) => { high = Mathf.Max(high, amount); runs = Mathf.Max(runs, times); })) yield return wait;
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

        /// <summary>Шипы: бьют только из настоящих луж, раз в свой срок, не больше числа, и лужи после них пропадают.</summary>
        /// <summary>Убивает рядом столько-то врагов: каждого третьего пополам, остальные падают целыми. Так под ногами появляются трупы.</summary>
        private static void Fell(int many, float reach)
        {
            foreach (EnemyBody enemy in new List<EnemyBody>(EnemyBody.All))
            {
                if (many <= 0) return;
                Vector3 to = enemy.transform.position - hero.position;
                if (!enemy.IsAlive || !enemy.IsOnFeet || enemy.IsBig || enemy.Claim != null || to.sqrMagnitude > reach * reach || to.sqrMagnitude < 4f || UnityEngine.Random.value < 0.6f) continue;
                many--;
                Vector3 way = to.normalized;
                enemy.TakeHit(way, 99, 3f, 2f, 0f);
                if (many % 3 == 0) EnemyPieces.Cut(enemy, "Katana_4", 0, way, 3f, 2f, 0f);
            }
        }

        /// <summary>Где лежат бомбы, которые сейчас мигают.</summary>
        private static List<Vector3> Armed(Passive mines)
        {
            var at = new List<Vector3>();
            if (!(Peek(mines, "waves") is System.Collections.IEnumerable waves)) return at;
            foreach (object wave in waves)
                foreach (object mine in (System.Collections.IEnumerable)Peek(wave, "mines"))
                    if (!(bool)mine.GetType().GetField("Blown").GetValue(mine)) at.Add((Vector3)mine.GetType().GetField("Feet").GetValue(mine));
            return at;
        }

        /// <summary>Как это выглядит: вокруг пусто, видно сами трупы.</summary>
        private static IEnumerable<float> MineView()
        {
            UnityEngine.Object.FindFirstObjectByType<ShoreMap>().Next();
            foreach (float wait in Gather(30)) yield return wait;
            var rules = (Mines)upgrades.Passives[2].Passive;
            var eye = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
            float reach = rules.reach;
            rules.reach = 5f; // для съёмки только те, что лежат у ног
            Only(4, upgrades.Passives[2]);
            for (int take = 0, shots = 0; take < 2; take++, shots = 0)
            {
                // Ближних валим на месте, пока не зарядятся: у ног остаются трупы, живые стоят кругом.
                for (float began = Time.time; Time.time - began < 15f && EnemyCorpses.Claimed == 0;)
                {
                    eye.Pitch = 34f;
                    foreach (EnemyBody enemy in new List<EnemyBody>(EnemyBody.All))
                    {
                        Vector3 to = enemy.transform.position - hero.position;
                        if (!enemy.IsAlive || !enemy.IsOnFeet || to.sqrMagnitude > 25f) continue;
                        enemy.TakeHit(to.normalized, 99, 0.3f, 0f, 0f);
                        if (UnityEngine.Random.value < 0.3f) EnemyPieces.Cut(enemy, "Katana_4", 0, to.normalized, 2f, 2f, 0f);
                    }
                    yield return 0.1f;
                }
                for (float start = effects.Clock; effects.Clock - start < 2.6f;)
                {
                    if (effects.Clock - start >= shots * 0.05f && shots < 50) ScreenCapture.CaptureScreenshot($"{Shots}/mineview_{take}_{shots++:00}.png");
                    yield return 0f;
                }
                yield return 0.5f;
            }
            rules.reach = reach;
            eye.Pitch = 8f;
            Only(0);
        }

        /// <summary>Минирование: сколько бомб, когда рвутся, скольких убивают, ждёт ли трупов, остаётся ли лужа и убирает ли за собой.</summary>
        private static IEnumerable<float> Blasts()
        {
            PlayerUpgrades.Upgrade upgrade = upgrades.Passives[2];
            var rules = (Mines)upgrade.Passive;
            var map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            var menu = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>();
            int worked = 0, taken = 0, deaths = 0;
            Action<Passive, int> look = (passive, amount) =>
            {
                worked++;
                taken = amount;
            };
            Action<EnemyBody> count = enemy => deaths++;
            effects.Worked += look;
            EnemyBody.Killed += count;

            // Трупов нет: ждёт. Лёг первый — срабатывает сразу.
            map.Next();
            yield return 0.2f;
            foreach (float wait in Gather(30)) yield return wait;
            Only(5, upgrade);
            bool early = false;
            for (float began = Time.time; Time.time - began < rules.Every(5) + 1.5f; early |= EnemyCorpses.Claimed > 0) yield return 0f;
            Is(!early && worked == 0 && EnemyCorpses.Count == 0, "трупов нет: минирование ждёт" + (EnemyCorpses.Count > 0 ? $", но {EnemyCorpses.Count} откуда-то легло" : ""));
            Fell(1, 7f);
            float lain = -1f, armed = -1f;
            for (float began = Time.time; Time.time - began < 6f && armed < 0f;)
            {
                if (lain < 0f && EnemyCorpses.Count > 0) lain = Time.time;
                if (EnemyCorpses.Claimed > 0) armed = Time.time;
                yield return 0f;
            }
            Is(lain > 0f && armed > 0f && armed - lain < 0.3f, $"лёг первый труп, и он заряжен через {armed - lain:0.00} с");
            yield return 2.5f;

            foreach (int level in new[] { 1, 3, 5 })
            {
                Only(0);
                yield return 1.5f;
                Only(level, upgrade);
                int most = 0, over = 0, rounds = 0, wet = 0, bombs = 0, killed = 0, bad = 0;
                float last = -1f;
                var pauses = new List<float>();
                var fuses = new List<float>();
                var steps = new List<float>();
                var pools = new List<(Vector3 at, float due)>();
                // Время мира: пропустила удар — мир на миг вязнет, и бомбы вместе с ним.
                for (float began = Time.time, fed = 0f; Time.time - began < 60f && (rounds < 4 || pools.Count > 0);)
                {
                    for (int i = pools.Count - 1; i >= 0; i--)
                    {
                        if (effects.Clock < pools[i].due) continue;
                        if (BloodFx.WetAt(pools[i].at) >= BloodMap.Pool) wet++;
                        pools.RemoveAt(i);
                    }
                    if (rounds >= 4)
                    {
                        yield return 0f;
                        continue;
                    }
                    if (Time.time >= fed)
                    {
                        Fell(3, 10f);
                        fed = Time.time + 0.3f;
                    }
                    if (EnemyCorpses.Claimed == 0)
                    {
                        yield return 0f;
                        continue;
                    }
                    // Зарядились. Дальше сами никого не трогаем: все убитые на счету взрывов.
                    float start = effects.Clock, boom = -1f;
                    List<Vector3> at = Armed(rules);
                    int lit = at.Count, now = lit;
                    if (last >= 0f) pauses.Add(start - last);
                    last = start;
                    most = Mathf.Max(most, lit);
                    if (lit > upgrade.CountAt(level)) over++;
                    deaths = worked = 0;
                    while (worked == 0 && effects.Clock - start < 5f)
                    {
                        int still = EnemyCorpses.Claimed;
                        if (still < now)
                        {
                            if (boom < 0f) fuses.Add(effects.Clock - start);
                            else steps.Add((effects.Clock - boom) / (now - still));
                            boom = effects.Clock;
                            now = still;
                        }
                        yield return 0f;
                    }
                    bombs += lit;
                    killed += deaths;
                    if (now != 0 || taken != deaths || deaths > rules.kills * lit) bad++;
                    foreach (Vector3 place in at) pools.Add((place, effects.Clock + 1.2f));
                    rounds++;
                }
                string Each(List<float> list) => string.Join(" ", list.ConvertAll(v => v.ToString("0.00")));
                Is(rounds == 4 && over == 0 && most == upgrade.CountAt(level), $"минирование, {level}-й уровень: до {most} бомб из {upgrade.CountAt(level)}, всего {bombs} за {rounds} раза, убито {killed}, в среднем {killed / Mathf.Max(bombs, 1f):0.0} на бомбу");
                Is(bad == 0, "каждая заряженная взорвалась, убитых не больше шести на бомбу, счёт сходится" + (bad > 0 ? $": не сошлось {bad}" : ""));
                Is(fuses.TrueForAll(f => Near(f, rules.fuse, 0.08f)) && steps.TrueForAll(s => Near(s, rules.gap, 0.045f)), $"от первого мигания до взрыва {Each(fuses)} с, шаг очереди {Each(steps)} с");
                Is(pauses.TrueForAll(p => p > rules.Every(level) - 0.1f), $"перезарядка {rules.Every(level)} с, вышло {Each(pauses)}");
                Is(wet >= bombs * 0.9f, $"на месте бомбы лужа: у {wet} из {bombs}");
            }

            // Пауза, новая вылазка и смерть посреди мигания.
            for (int way = 0; way < 2; way++)
            {
                foreach (float wait in Gather(40)) yield return wait;
                Only(5, upgrade);
                for (float began = Time.time, fed = 0f; Time.time - began < 15f && EnemyCorpses.Claimed == 0;)
                {
                    if (Time.time >= fed)
                    {
                        Fell(3, 10f);
                        fed = Time.time + 0.3f;
                    }
                    yield return 0f;
                }
                yield return 0.5f;
                int lit = EnemyCorpses.Claimed;
                bool stood = true;
                if (way == 0)
                {
                    menu.List.Open();
                    yield return 2f;
                    stood = EnemyCorpses.Claimed == lit;
                    menu.List.Close();
                    yield return 0f;
                    vitals.Begin();
                }
                else
                {
                    vitals.Mortal = true;
                    for (int i = 0; i < 25 && !vitals.IsDead; i++) vitals.TakeBlow(false);
                    yield return 0f;
                }
                int left = EnemyCorpses.Claimed;
                worked = 0;
                yield return 1.5f;
                bool quiet = worked == 0 && Free();
                for (float dying = 0f; dying < 12f && vitals.IsDead; dying += 0.2f) yield return 0.2f;
                vitals.Mortal = false;
                Is(lit > 0 && stood && left == 0 && quiet, way == 0 ? $"пауза: {lit} бомб стоят; новая вылазка посреди мигания всё убрала" : $"смерть посреди мигания: было {lit} бомб, не взорвалась ни одна");
                yield return 0.5f;
            }

            // Вместе с шипами: взрывы заливают пол, шипы бьют из этих луж.
            map.Next();
            foreach (float wait in Gather(40)) yield return wait;
            Only(5, upgrade, upgrades.Passives[0]);
            int thorns = 0, blasts = 0, byThorns = 0, byBlasts = 0;
            Action<Passive, int> split = (passive, amount) =>
            {
                if (passive == upgrade.Passive) (blasts, byBlasts) = (blasts + 1, byBlasts + amount);
                else (thorns, byThorns) = (thorns + 1, byThorns + amount);
            };
            effects.Worked += split;
            Fell(4, 8f);
            for (float began = Time.time; Time.time - began < 25f;)
            {
                if (EnemyCorpses.Count == 0 && Time.time - began > 3f) Fell(1, 8f);
                yield return 0f;
            }
            effects.Worked -= split;
            Is(blasts > 2 && thorns > 1, $"вместе с шипами за 25 с, сама почти не бьёт: взрывов {blasts}, убили {byBlasts}; шипы {thorns} раз, насадили {byThorns}");
            Only(0);
            effects.Worked -= look;
            EnemyBody.Killed -= count;
        }

        private static IEnumerable<float> Thorns()
        {
            PlayerUpgrades.Upgrade upgrade = upgrades.Passives[0];
            var rules = (Spikes)upgrade.Passive;
            var map = UnityEngine.Object.FindFirstObjectByType<ShoreMap>();
            int worked = 0, taken = 0, dry = 0, deaths = 0;
            float last = 0f;
            var gaps = new List<float>();
            Action<Passive, int> look = (passive, amount) =>
            {
                worked++;
                taken = amount;
            };
            Action<EnemyBody> count = enemy => deaths++;
            effects.Worked += look;
            EnemyBody.Killed += count;

            // Сухо: ждут. Падающие сверху тоже мажут пол, поэтому подтираем каждый кадр.
            map.Next();
            yield return 0.2f;
            foreach (float wait in Gather(30)) yield return wait;
            BloodFx.Drink(hero.position, 20f, 0.01f);
            Only(5, upgrade);
            for (float began = Time.time; Time.time - began < rules.every + 2f;)
            {
                BloodFx.Drink(hero.position, 20f, 0.01f);
                yield return 0f;
            }
            Is(worked == 0, "на сухой земле шипов нет" + (worked > 0 ? $": сработали {worked} раз, в последний задели {taken}" : ""));

            // Луж налили сами, больше никто крови не льёт: видно, что шипы забирают их целиком.
            Only(0);
            map.Next();
            yield return 2.5f;
            for (int i = 0; i < 45; i++)
            {
                Vector2 off = UnityEngine.Random.insideUnitCircle * 7f;
                BloodFx.Fall(hero.position + new Vector3(off.x, 0f, off.y), new Vector3(off.x, 0f, off.y), true);
                if (i % 5 == 0) yield return 0.05f;
            }
            yield return 1.5f;
            var spots = new List<Vector3>();
            int full = 0, gone = -1;
            Only(1, upgrade);
            worked = 0;
            for (float began = Time.time, started = -1f, seen = 0f; Time.time - began < 14f && gone < 0;)
            {
                spots.Clear();
                BloodFx.Pools(hero.position, rules.reach * 0.7f, spots);
                bool held = false;
                foreach (EnemyBody enemy in EnemyBody.All) held |= enemy.Claim != null;
                if (held && started < 0f) started = Time.time;
                if (started < 0f)
                {
                    full = spots.Count;
                    if (Time.time - began > 3f && seen == 0f) ScreenCapture.CaptureScreenshot($"{Shots}/drink_00.png");
                    if (Time.time - began > 3f) seen = 1f;
                }
                else
                {
                    if (Time.time - started >= (seen - 1f) * 0.1f && seen < 9f) ScreenCapture.CaptureScreenshot($"{Shots}/drink_{(int)seen++:00}.png");
                    if (Time.time - started > 0.8f) gone = spots.Count;
                }
                yield return 0f;
            }
            Is(full > 20 && gone >= 0 && gone <= full / 10, $"лужи ушли в шипы: было {full} мест, стало {gone}");

            foreach (int level in new[] { 1, 5 })
            {
                int best = 0, over = 0;
                gaps.Clear();
                last = 0f;
                Only(0);
                yield return 1.6f;
                Only(level, upgrade);
                worked = taken = 0;
                int shots = 0;
                float hit = -1f, began = Time.time;
                while (Time.time - began < 40f && gaps.Count < 4)
                {
                    // Крови подливает сама: пара убитых в секунду рядом, катаной.
                    if (Time.time - last > 0.3f && Time.frameCount % 12 == 0)
                        foreach (EnemyBody enemy in EnemyBody.All)
                            if (enemy.IsAlive && enemy.IsOnFeet && enemy.Claim == null && (enemy.transform.position - hero.position).sqrMagnitude < 36f && UnityEngine.Random.value < 0.12f)
                            {
                                BloodFx.Wound("Katana_4", 0, enemy.transform, hero.forward, true, 0f);
                                enemy.TakeHit(hero.forward, 99, 4f, 3f, 0f);
                                break;
                            }
                    int held = 0;
                    foreach (EnemyBody enemy in EnemyBody.All)
                        if (enemy.Claim != null) held++;
                    if (held > 0 && hit < 0f)
                    {
                        hit = Time.time;
                        if (last > 0f) gaps.Add(hit - last);
                        last = hit;
                        shots = 0;
                    }
                    if (hit >= 0f && gaps.Count == 1 && Time.time - hit >= shots * 0.12f && shots < 12) ScreenCapture.CaptureScreenshot($"{Shots}/spikes_{level}_{shots++:00}.png");
                    if (hit >= 0f && held == 0)
                    {
                        hit = -1f;
                        best = Mathf.Max(best, taken);
                    }
                    if (taken > upgrade.CountAt(level)) over++;
                    yield return 0f;
                }
                string pace = string.Join(", ", gaps.ConvertAll(g => g.ToString("0.0")));
                Is(gaps.Count >= 3 && gaps.TrueForAll(g => g > rules.every - 0.2f) && over == 0 && best > 0, $"шипы, {level}-й уровень: до {best} из {upgrade.CountAt(level)}, через {pace} с");
            }

            // Новая вылазка посреди шипов.
            Only(5, upgrade);
            for (int i = 0; i < 20; i++) BloodFx.Fall(hero.position + Quaternion.Euler(0f, i * 18f, 0f) * Vector3.forward * 11f, hero.forward, true); // дальше, чем достают шипы
            bool caught = false;
            for (float began = Time.time; Time.time - began < 15f && !caught;)
            {
                foreach (EnemyBody enemy in EnemyBody.All)
                {
                    caught |= enemy.Claim != null;
                    if (!caught && Time.frameCount % 10 == 0 && enemy.IsAlive && enemy.IsOnFeet && (enemy.transform.position - hero.position).sqrMagnitude < 25f && UnityEngine.Random.value < 0.1f)
                    {
                        BloodFx.Wound("Katana_4", 0, enemy.transform, hero.forward, true, 0f);
                        enemy.TakeHit(hero.forward, 99, 4f, 3f, 0f);
                        break;
                    }
                }
                yield return 0f;
            }
            var stains = new List<Vector3>();
            BloodFx.Pools(hero.position, 20f, stains);
            int before = stains.Count;
            stains.Clear();
            vitals.Begin();
            BloodFx.Pools(hero.position, 20f, stains);
            Is(caught && Free() && upgrade.Level == 0, "новая вылазка посреди шипов: никто не занят, карточки нет");
            Is(before > 0 && stains.Count == 0, $"новая вылазка: крови с прошлой на полу нет, было {before} мест, стало {stains.Count}");
            yield return 0.5f;
            effects.Worked -= look;
            EnemyBody.Killed -= count;
        }

        // ───────── Простые карточки ─────────

        private static PlayerUpgrades.Upgrade Simple(string name)
        {
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.Perks)
                if (upgrade.Name == name) return upgrade;
            throw new InvalidOperationException("Нет карточки " + name);
        }

        private static void Set(string name, int level) => upgrades.Put(Simple(name), level);

        private static void Bare()
        {
            Only(0);
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.Perks) upgrades.Put(upgrade, 0);
        }

        /// <summary>Докуда по земле достаёт касание с таким радиусом: самый дальний из задетых, м.</summary>
        private static float Touches(PlayerCombat.Blow blow)
        {
            var hurt = (List<EnemyBody>)Peek(combat, "hurt");
            hurt.Clear();
            Call(combat, "Reach", blow, hero.forward, 2.2f, false);
            float far = 0f;
            foreach (EnemyBody enemy in hurt) far = Mathf.Max(far, Vector3.ProjectOnPlane(enemy.transform.position - hero.position, Vector3.up).magnitude - EnemyBody.Radius);
            hurt.Clear();
            return far;
        }

        private static IEnumerable<float> Simples()
        {
            var player = upgrades.GetComponent<PlayerController>();
            var charges = upgrades.GetComponent<PlayerCharges>();
            var robots = upgrades.GetComponent<PlayerRobots>();
            var perks = upgrades.GetComponent<PlayerPerks>();
            var dash = upgrades.GetComponent<PlayerDash>();
            vitals.Begin();
            Is(upgrades.Perks.Count == 17, "простых карточек семнадцать: " + upgrades.Perks.Count);
            string cards = "";
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.Perks)
                cards += "\n          " + upgrade.Name + ". " + upgrade.Line + ": " + (upgrade.Perk.Once ? "один раз" : (upgrade.Name == "Напарник" && robots == null ? "" : upgrade.Change(0, 1) + ", " + upgrade.Change(4, 5)).Replace("<size=56%>", ""));
            report.AppendLine("     что на карточках:" + cards);

            // Размах
            foreach (float wait in Gather(60)) yield return wait;
            var spin = ((PlayerCombat.Strike[])Peek(combat, "series"))[2].blows[1];
            Bare();
            yield return 0f;
            float near = Touches(spin);
            Set("Размах", 1);
            float wider = Touches(spin);
            Set("Размах", 5);
            float widest = Touches(spin);
            Is(near <= spin.reach && wider <= spin.reach + 0.5f && widest <= spin.reach + 2.5f && widest > spin.reach + 1.6f, $"«Размах»: круговой удар с радиусом {spin.reach} м достаёт до {near:0.0}, с карточкой до {wider:0.0} и до {widest:0.0} м");

            // Цепкость
            Bare();
            Effect lightning = Kind("Lightning");
            PlayerUpgrades.Upgrade bolt = Of(PressKey.Shot, lightning), spikes = upgrades.Passives[0], mines = upgrades.Passives[2];
            int one = bolt.CountAt(1), thorns = spikes.CountAt(1), bombs = mines.CountAt(1);
            Set("Цепкость", 5);
            int took = 0;
            foreach (float wait in Try(PressKey.Shot, lightning, 1, false, (amount, times, deaths) => took = amount)) yield return wait;
            Is(bolt.CountAt(1) == one + 5 && spikes.CountAt(1) == thorns + 5 && mines.CountAt(1) == bombs && bolt.CountAt(0) == 0 && took > one && took <= one + 5, $"«Цепкость»: молния на ПКМ {one} → {bolt.CountAt(1)}, задела {took}; шипы {thorns} → {spikes.CountAt(1)}, минирование прежнее");

            // Заряд, Перезарядка, Трофей
            Bare();
            charges.Fill();
            int own = charges.Most;
            Set("Заряд", 2);
            bool filled = charges.Most == own + 2 && charges.Left == own + 2;
            Set("Заряд", 0);
            Is(filled && charges.Most == own && charges.Left == own, $"«Заряд»: было {own}, с двумя {own + 2}, новые сразу готовы");
            foreach (int level in new[] { 0, 5 })
            {
                Set("Перезарядка", level);
                while (charges.Spend()) { }
                yield return 0f;
                float began = Time.time;
                while (charges.Left < 2 && Time.time - began < 6f) yield return 0f;
                float took2 = (Time.time - began) / 2f;
                Is(Near(took2, 2f - 0.2f * level, 0.08f), $"«Перезарядка», {level}: заряд за {took2:0.00} с");
            }
            Bare();
            foreach (int level in new[] { 1, 5 })
            {
                Set("Трофей", 0);
                Set("Трофей", level);
                int need = level == 1 ? 30 : 10, killed = 0;
                foreach (float wait in Gather(40)) yield return wait;
                while (charges.Spend()) { }
                foreach (EnemyBody enemy in Alive())
                {
                    if (charges.Left > 0) break;
                    enemy.TakeHit(hero.forward, 99, 5f, 3f, 0f);
                    killed++;
                }
                Is(charges.Left == 1 && killed == need, $"«Трофей», {level}: заряд на {killed}-м убийстве");
            }

            // Лёгкие ноги и Бег
            Bare();
            float top = player.NextAfter(0) + player.NextAfter(1);
            string tops = "";
            bool sooner = true;
            for (int level = 1; level <= 5; level++)
            {
                Set("Лёгкие ноги", level);
                float now = player.NextAfter(0) + player.NextAfter(1);
                tops += $" {now:0.00}";
                sooner &= Near(now, top - 0.5f * level, 0.06f);
            }
            Is(sooner, $"«Лёгкие ноги»: «Пуля» через {top:0.0} с, по уровням{tops}");
            Bare();
            foreach (int level in new[] { 0, 5 })
            {
                Bare();
                Set("Лёгкие ноги", level);
                Set("Бег", level);
                float best = 99f, fast = 0f;
                for (int turn = 0; turn < 6 && best > 90f; turn++) // мешают обрывы и камни: пробуем в разные стороны
                {
                    UnityEngine.Object.FindFirstObjectByType<ShoreMap>().Next();
                    yield return 0.4f;
                    Set("Лёгкие ноги", level);
                    Set("Бег", level);
                    yield return 0.6f;
                    float began = Time.time, slowest = 0f;
                    input.Move = Quaternion.Euler(0f, 0f, turn * 60f) * Vector2.up;
                    while (Time.time - began < 5f && !player.IsBullet)
                    {
                        slowest = Mathf.Max(slowest, player.PlanarVelocity.magnitude);
                        yield return 0f;
                    }
                    if (player.IsBullet)
                    {
                        best = Time.time - began;
                        for (float reached = Time.time; Time.time - reached < 0.5f; fast = Mathf.Max(fast, player.PlanarVelocity.magnitude)) yield return 0f;
                    }
                    input.Move = Vector2.zero;
                    yield return 0.5f;
                }
                Is(best < 4.6f - 0.5f * level && Near(player.BaseSpeed + player.Faster, 11f + 0.5f * level, 0.01f) && (fast < 1f || Near(fast, 20f + 0.5f * level, 0.6f)), $"бежит с «Лёгкими ногами» и «Бегом» {level}: «Пуля» через {best:0.0} с, на ней {fast:0.0} м/с");
            }

            // Перекат
            var rolled = new float[2];
            UnityEngine.Object.FindFirstObjectByType<ShoreMap>().Next(); // после бега она могла упереться в стену
            foreach (int level in new[] { 0, 5 })
            {
                Bare();
                Set("Перекат", level);
                for (int turn = 0; turn < 4; turn++)
                {
                    foreach (float wait in Gather(5)) yield return wait;
                    yield return 0.6f;
                    Vector3 from = hero.position;
                    foreach (float wait in Press(PressKey.Dash)) yield return wait;
                    yield return 1.1f;
                    rolled[level / 5] = Mathf.Max(rolled[level / 5], Vector3.ProjectOnPlane(hero.position - from, Vector3.up).magnitude);
                }
            }
            Is(Near(rolled[1] - rolled[0], 2.5f, 0.5f), $"«Перекат»: с места катится на {rolled[0]:0.0} м, с пятью на {rolled[1]:0.0}");

            // Вязкий миг
            var stuck = new float[2];
            foreach (int level in new[] { 0, 5 })
                for (int turn = 0; turn < 4 && stuck[level / 5] <= 0f; turn++)
                {
                    Bare();
                    Set("Вязкий миг", level);
                    foreach (float wait in Gather(30)) yield return wait;
                    bool slipped = false;
                    foreach (float wait in Slip(done => slipped = done)) yield return wait;
                    if (!slipped) continue;
                    float began = Time.time;
                    while (WorldTime.Pace < 0.99f && Time.time - began < 6f) yield return 0f;
                    stuck[level / 5] = Time.time - began;
                }
            Is(stuck[0] > 0f && Near(stuck[1] - stuck[0], 1.5f, 0.15f), $"«Вязкий миг»: после «Сквозь» мир вязнет {stuck[0]:0.0} с, с пятью {stuck[1]:0.0}");

            // Живучесть, Плотность, Панцирь
            Bare();
            vitals.Begin();
            vitals.Mortal = true;
            float sting = vitals.Sting;
            for (int i = 0; i < 10; i++) vitals.TakeBlow(false);
            float half = vitals.Health;
            Set("Живучесть", 5);
            float grown = vitals.Health;
            vitals.TakeBlow(false);
            float blow = (grown - vitals.Health) / sting;
            Is(Near(half, 1f - 0.5f * sting, 0.01f) && Near(blow, 1f / 30f, 0.0005f) && Near(grown, (half * 20f + 10f) / 30f, 0.01f), $"«Живучесть»: здоровья на {1f / blow:0} ударов, прибавленное сразу целое ({half:0.00} → {grown:0.00})");
            vitals.Begin();
            var melts = new float[2];
            foreach (int level in new[] { 0, 5 })
            {
                Set("Плотность", level);
                float was = vitals.Materiality, began = Time.time;
                yield return 1.5f;
                melts[level / 5] = (Time.time - began) / Mathf.Max(was - vitals.Materiality, 0.0001f);
            }
            Is(Near(melts[1] - melts[0], 25f, 3f), $"«Плотность»: материальность тает за {melts[0]:0} с, с пятью за {melts[1]:0}");
            vitals.Begin();
            Set("Панцирь", 5);
            yield return 0f;
            float whole = vitals.Health;
            for (float waited = 0f; waited < 5f && (!player.CanStrike || player.Dashing); waited += 0.1f) yield return 0.1f;
            bool passed = player.TakeBlow(hero.forward);
            bool kept = !passed && vitals.Health == whole && !player.IsHurt;
            bool second = false;
            for (int i = 0; i < 40 && !second; i++)
            {
                yield return 0.05f;
                second = player.TakeBlow(hero.forward);
            }
            float since = Time.time;
            while (!perks.IsCovered && Time.time - since < 20f) yield return 0f;
            Is(kept && second && Near(Time.time - since, 14f, 2.2f), $"«Панцирь»: первый удар не прошёл, следующий прошёл, снова готов через {Time.time - since:0.0} с");
            vitals.Mortal = false;

            // Опыт
            Bare();
            vitals.Begin();
            int cost = upgrades.Cost;
            Set("Опыт", 5);
            Is(cost == 100 && upgrades.Cost == 75, $"«Опыт»: первый уровень стоит {cost}, с пятью {upgrades.Cost}");

            // Напарник
            Bare();
            bool absent = !((List<PlayerUpgrades.Upgrade>)Call(upgrades, "AblePerks")).Contains(Simple("Напарник"));
            robots.Bring(true);
            yield return 2.5f;
            bool present = ((List<PlayerUpgrades.Upgrade>)Call(upgrades, "AblePerks")).Contains(Simple("Напарник"));
            var paces = new float[2];
            foreach (int level in new[] { 0, 5 })
            {
                Set("Напарник", level);
                foreach (float wait in Gather(40)) yield return wait;
                int before = 0, after = 0;
                foreach (Robot robot in robots.Flying) before += robot.OwnKills;
                yield return 14f;
                foreach (Robot robot in robots.Flying) after += robot.OwnKills;
                paces[level / 5] = (after - before) / 14f / Mathf.Max(robots.Flying.Count, 1);
            }
            Is(absent && present && paces[1] > paces[0] * 1.5f, $"«Напарник»: без робота не выпадает, с ним выпадает; один робот сам убивает {paces[0]:0.0} в секунду, с пятью {paces[1]:0.0}");
            vitals.Begin();

            // Двойной прыжок
            foreach (int level in new[] { 0, 1 })
            {
                Bare();
                Set("Двойной прыжок", level);
                foreach (float wait in Gather(10)) yield return wait;
                yield return 0.5f;
                int landed = 0;
                Action<Vector3> touch = at => landed++;
                player.Landed += touch;
                float floor = hero.position.y, high = 0f, began = Time.time;
                int step = 0, shots = 0;
                bool bad = false;
                foreach (float wait in Press(PressKey.Jump)) yield return wait;
                while (Time.time - began < 3.2f && (landed == 0 || Time.time - began < 1f))
                {
                    float now = Time.time - began;
                    high = Mathf.Max(high, hero.position.y - floor);
                    input.JumpPressed = false;
                    if ((step == 0 && now > 0.55f) || (step == 1 && now > 0.95f))
                    {
                        step++;
                        input.JumpPressed = true;
                    }
                    if (level == 1 && now > 0.4f + shots * 0.06f && shots < 16) ScreenCapture.CaptureScreenshot($"{Shots}/perk_jump_{shots++:00}.png");
                    bad |= float.IsNaN(hero.position.y);
                    yield return 0f;
                }
                input.JumpPressed = false;
                player.Landed -= touch;
                Is(!bad && landed == 1 && (level == 0 ? high < 4.4f : high > 5.2f && high < 9f), $"«Двойной прыжок», {level}: поднялась на {high:0.0} м, приземлилась {landed} раз");
                yield return 0.6f;
            }
            // После приёма в воздухе второй прыжок тоже есть, а «Гвоздь» он не обрывает.
            Bare();
            Set("Двойной прыжок", 1);
            bool again = false;
            for (int turn = 0; turn < 4 && !again; turn++)
            {
                foreach (float wait in Gather(20)) yield return wait;
                yield return 0.5f;
                int leaps = 0;
                Action count = () => leaps++;
                player.LeaptAgain += count;
                foreach (float wait in Press(PressKey.Jump)) yield return wait;
                yield return 0.35f;
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                yield return 0.55f;
                foreach (float wait in Press(PressKey.Jump)) yield return wait;
                yield return 0.15f;
                again = leaps == 1 && player.VerticalSpeed > 0f && !combat.IsAttacking;
                yield return 2f;
                player.LeaptAgain -= count;
            }
            Is(again, "второй прыжок после удара в воздухе");

            // Таран
            foreach (int level in new[] { 0, 1 })
            {
                int fallen = 0, dead = 0;
                for (int turn = 0; turn < 3; turn++)
                {
                    Bare();
                    Set("Таран", level);
                    foreach (float wait in Gather(40)) yield return wait;
                    yield return 0.8f;
                    Action<EnemyBody> count = enemy => dead++;
                    EnemyBody.Killed += count;
                    var down = new HashSet<EnemyBody>();
                    // Катится в толпу, а не куда смотрела: там могло быть пусто.
                    Vector3 pile = Vector3.zero;
                    foreach (EnemyBody enemy in Alive())
                        if ((enemy.transform.position - hero.position).sqrMagnitude < 36f) pile += enemy.transform.position - hero.position;
                    pile = Quaternion.Euler(0f, -UnityEngine.Object.FindFirstObjectByType<PlayerCamera>().Yaw, 0f) * pile;
                    input.Move = new Vector2(pile.x, pile.z).normalized;
                    foreach (float wait in Press(PressKey.Dash)) yield return wait;
                    int shots = 0;
                    for (float began = Time.time; Time.time - began < 0.6f;)
                    {
                        foreach (EnemyBody enemy in EnemyBody.All)
                            if (enemy.IsAlive && enemy.IsAloft && !enemy.Diving) down.Add(enemy);
                        if (level == 1 && turn == 0 && Time.time - began > shots * 0.07f && shots < 8) ScreenCapture.CaptureScreenshot($"{Shots}/perk_ram_{shots++}.png");
                        yield return 0f;
                    }
                    input.Move = Vector2.zero;
                    EnemyBody.Killed -= count;
                    fallen += down.Count;
                }
                Is(dead == 0 && (level == 0 ? fallen == 0 : fallen > 3), $"«Таран», {level}: за три переката сбито {fallen}, убито {dead}");
            }

            // Тяжёлая рука
            foreach (int level in new[] { 0, 1 })
            {
                Bare();
                Set("Тяжёлая рука", level);
                int hits = 0, dead = 0;
                Action<string, int, int> look = (name, index, victims) => hits += victims;
                Action<EnemyBody> count = enemy => dead++;
                for (int turn = 0; turn < 5; turn++)
                {
                    foreach (float wait in Gather(40)) yield return wait;
                    yield return 1.2f; // серия остыла: каждый раз первый удар
                    combat.Contacted += look;
                    EnemyBody.Killed += count;
                    foreach (float wait in Press(PressKey.Attack)) yield return wait;
                    yield return 0.3f;
                    combat.Contacted -= look;
                    EnemyBody.Killed -= count;
                }
                Is(hits > 5 && (level == 0 ? dead < hits * 0.7f : dead == hits), $"«Тяжёлая рука», {level}: первый удар серии задел {hits}, убил {dead}");
            }
            // Бой в воздухе с ней не ломается: подброшенные живы и ждут следующего удара.
            bool aloft = false;
            string waits = "";
            for (int turn = 0; turn < 4 && !aloft; turn++)
            {
                foreach (float wait in Gather(40)) yield return wait;
                yield return 1f;
                foreach (float wait in Press(PressKey.Jump)) yield return wait;
                yield return 0.04f;
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                yield return 0.45f;
                int hang = 0;
                foreach (EnemyBody enemy in EnemyBody.All)
                    if (enemy.IsAlive && enemy.IsAloft && !enemy.Diving) hang++;
                int dead = 0;
                Action<EnemyBody> count = enemy => dead++;
                EnemyBody.Killed += count;
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                yield return 0.5f;
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                yield return 1.2f;
                EnemyBody.Killed -= count;
                aloft = hang > 0 && dead > 0;
                waits = $"висело живых {hang}, потом убито {dead}";
            }
            Is(aloft, "«Взмыв» с «Тяжёлой рукой»: " + waits);

            // Новая вылазка снимает всё.
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.Perks) upgrades.Put(upgrade, 5);
            yield return 0f;
            bool set = combat.Wider == 2.5f && combat.IsHeavy && player.AirJumps == 1 && charges.Most == own + 5;
            vitals.Begin();
            bool gone = combat.Wider == 0f && !combat.IsHeavy && effects.Grip == 0 && charges.Most == own && charges.Left == own && charges.Sooner == 0f && player.Lighter == 0f && player.Faster == 0f && player.AirJumps == 0
                && dash.Farther == 0f && dash.Longer == 0f && vitals.MoreBlows == 0f && vitals.MoreFade == 0f && vitals.Health == 1f && upgrades.Cheaper == 0 && robots.Sooner == 0f && !upgrades.GetComponent<PlayerRam>().Rams;
            Is(set && gone, "новая вылазка снимает все простые карточки");
            yield return 0.5f;
        }

        /// <summary>
        /// Драка, в которой она сама идёт к ближайшей толпе, как играет человек: стоя на месте, отшвыривающий удар выглядел бы хуже, чем он есть.
        /// Несколько коротких заходов на разных картах.
        /// </summary>
        private static IEnumerable<float> Hunt(string name, Action build, int turns = 3, float length = 12f)
        {
            var eye = UnityEngine.Object.FindFirstObjectByType<PlayerCamera>();
            var paces = new List<float>();
            int frames = 0;
            float spent = 0f, slow = 0f;
            for (int turn = 0; turn < turns; turn++)
            {
                UnityEngine.Object.FindFirstObjectByType<ShoreMap>().Next();
                yield return 0.5f;
                foreach (float wait in Gather(50)) yield return wait;
                Bare();
                build?.Invoke();
                int kills = 0, step = 0;
                Action<EnemyBody> fall = enemy => kills++;
                EnemyBody.Killed += fall;
                float next = 0f, seek = 0f;
                Vector3 way = Vector3.zero;
                for (float start = Time.time; Time.time - start < length;)
                {
                    Rest();
                    float now = Time.time - start;
                    if (now >= seek)
                    {
                        seek = now + 0.15f;
                        int near = 0;
                        way = Vector3.zero;
                        float best = float.PositiveInfinity;
                        foreach (EnemyBody enemy in EnemyBody.All)
                        {
                            Vector3 to = Vector3.ProjectOnPlane(enemy.transform.position - hero.position, Vector3.up);
                            if (!enemy.IsAlive || !enemy.IsOnFeet || Mathf.Abs(enemy.transform.position.y - hero.position.y) > 1.5f) continue;
                            if (to.magnitude < 2.4f) near++;
                            if (to.sqrMagnitude >= best) continue;
                            best = to.sqrMagnitude;
                            way = to.normalized;
                        }
                        if (near >= 3) way = Vector3.zero;
                    }
                    Vector3 local = Quaternion.Euler(0f, -eye.Yaw, 0f) * way;
                    input.Move = new Vector2(local.x, local.z);
                    if (now >= next)
                    {
                        int act = ++step % 10;
                        if (act == 5) input.ShotPressed = true;
                        else if (act == 9) input.DashPressed = true;
                        else input.AttackPressed = true;
                        next = now + (act == 9 ? 0.55f : 0.35f);
                    }
                    yield return 0f;
                    frames++;
                    spent += Time.unscaledDeltaTime * 1000f;
                    slow = Mathf.Max(slow, Time.unscaledDeltaTime * 1000f);
                }
                Rest();
                input.Move = Vector2.zero;
                EnemyBody.Killed -= fall;
                paces.Add(kills / length);
            }
            float sum = 0f;
            foreach (float pace in paces) sum += pace;
            report.AppendLine($"     {name}: убийств в секунду {sum / paces.Count:0.0} ({string.Join(", ", paces.ConvertAll(p => p.ToString("0")))}), кадр {spent / Mathf.Max(frames, 1):0.0} мс, худший {slow:0}");
        }

        /// <summary>Насколько простые карточки ускоряют рубку.</summary>
        private static IEnumerable<float> Paces()
        {
            foreach (float wait in Hunt("без карточек", null)) yield return wait;
            foreach (float wait in Hunt("без карточек, ещё раз", null)) yield return wait;
            foreach (int level in new[] { 1, 3, 5 })
                foreach (float wait in Hunt($"«Размах» {level}", () => Set("Размах", level))) yield return wait;
            foreach (float wait in Hunt("«Тяжёлая рука»", () => Set("Тяжёлая рука", 1))) yield return wait;
            foreach (float wait in Hunt("все простые разом", () => { foreach (PlayerUpgrades.Upgrade upgrade in upgrades.Perks) upgrades.Put(upgrade, 5); })) yield return wait;
            foreach (float wait in Minute("все простые и ядро с «Канонадой» на всех кнопках, шипы, эхо, минирование", () =>
            {
                Effect ball = Kind("Cannonball");
                foreach (PlayerUpgrades.Upgrade upgrade in upgrades.Perks) upgrades.Put(upgrade, 5);
                foreach (PressKey key in PressKeys.All)
                {
                    upgrades.Put(Of(key, ball), 5);
                    upgrades.Put(Of(key, ball).Extra, 5);
                }
                foreach (PlayerUpgrades.Upgrade passive in upgrades.Passives) upgrades.Put(passive, 5);
            }, 25f)) yield return wait;
            Bare();
        }

        /// <summary>Как простые карточки выглядят: окно, обе страницы F7, пауза.</summary>
        private static IEnumerable<float> PerkView()
        {
            var menu = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>();
            var pause = UnityEngine.Object.FindFirstObjectByType<PauseMenu>();
            vitals.Begin();
            foreach (float wait in Gather(20)) yield return wait;
            // След клинка с «Размахом»: без него и на пятом.
            foreach (int level in new[] { 0, 5 })
            {
                Bare();
                Set("Размах", level);
                foreach (float wait in Gather(30)) yield return wait;
                yield return 1f;
                // Взмах длится пару кадров, поэтому ждём саму ленту, а не время.
                var trail = GameObject.Find("SwordTrail").GetComponent<MeshRenderer>();
                for (int shot = 0; shot < 4; shot++)
                {
                    foreach (float wait in Press(PressKey.Attack)) yield return wait;
                    for (float left = Time.time + 1.5f; !trail.enabled && Time.time < left;) yield return 0f;
                    ScreenCapture.CaptureScreenshot($"{Shots}/perk_reach_{level}_{shot}.png");
                    yield return 0.3f;
                }
                yield return 1f;
            }
            var list = (List<PlayerUpgrades.Card>)Peek(upgrades, "offer");
            string[][] sets = { new[] { "Перезарядка", "Размах", "Двойной прыжок" }, new[] { "Трофей", "Живучесть", "Опыт" }, new[] { "Тяжёлая рука", "Панцирь", "Цепкость" }, new[] { "Бег", "Вязкий миг", "Таран" } };
            for (int i = 0; i < sets.Length; i++)
            {
                vitals.Begin();
                upgrades.Gain();
                upgrades.Take(upgrades.Offer()[0]);
                upgrades.Gain();
                Set("Размах", 1);
                Set("Бег", 2);
                Set("Опыт", 4);
                upgrades.Offer();
                Is(list.Count == 3 && list.TrueForAll(c => c.Upgrade.Perk != null), "второй выбор из простых: " + string.Join(", ", list.ConvertAll(c => c.Upgrade.ToString())));
                var made = new List<PlayerUpgrades.Card>();
                foreach (string name in sets[i]) made.Add((PlayerUpgrades.Card)Activator.CreateInstance(typeof(PlayerUpgrades.Card), Hidden, null, new object[] { Simple(name), UpgradeRarity.Common }, null));
                list.Clear();
                list.AddRange(made);
                input.UpgradePressed = true;
                yield return 0f;
                input.UpgradePressed = false;
                yield return 1.2f;
                ScreenCapture.CaptureScreenshot($"{Shots}/5_simple_{i}.png");
                yield return 0.3f;
                PlayerUpgrades.Upgrade wanted = Simple(sets[i][1]);
                int had = wanted.Level;
                input.NumberPressed = 2;
                yield return 0f;
                input.NumberPressed = 0;
                yield return 0.8f;
                Is(wanted.Level == had + 1 && !menu.IsOpen && upgrades.Pending == 0, $"взята «{wanted.Name}»: {had} → {wanted.Level}, окно закрылось");
            }
            menu.List.Open();
            yield return 0.3f;
            ScreenCapture.CaptureScreenshot(Shots + "/5_list_0.png");
            yield return 0.3f;
            foreach (float wait in Click(menu.List.TurnButton)) yield return wait;
            foreach (float wait in Click(menu.List.SquareOf(Simple("Размах"), 5))) yield return wait;
            foreach (float wait in Click(menu.List.SquareOf(Simple("Таран"), 1))) yield return wait;
            foreach (float wait in Click(menu.List.SquareOf(Simple("Панцирь"), 3))) yield return wait;
            bool put = Simple("Размах").Level == 5 && Simple("Таран").Level == 1 && Simple("Панцирь").Level == 3;
            foreach (float wait in Click(menu.List.SquareOf(Simple("Панцирь"), 3))) yield return wait;
            Is(put && Simple("Панцирь").Level == 0, "F7, вторая страница: щелчок ставит, второй снимает");
            yield return 0.2f;
            ScreenCapture.CaptureScreenshot(Shots + "/5_list_1.png");
            yield return 0.3f;
            foreach (float wait in Click(menu.List.TurnButton)) yield return wait;
            menu.List.Close();
            yield return 0.3f;
            foreach (bool every in new[] { false, true })
            {
                if (every) foreach (PlayerUpgrades.Upgrade upgrade in upgrades.Perks) upgrades.Put(upgrade, 5);
                if (every) foreach (PlayerUpgrades.Upgrade passive in upgrades.Passives) upgrades.Put(passive, 3);
                input.PausePressed = true;
                yield return 0f;
                input.PausePressed = false;
                yield return 1.2f;
                ScreenCapture.CaptureScreenshot($"{Shots}/5_pause_{(every ? 1 : 0)}.png");
                yield return 0.3f;
                input.PausePressed = true;
                yield return 0f;
                input.PausePressed = false;
                yield return 0.8f;
            }
            vitals.Begin();
        }

        /// <summary>«Канонада»: сколько ядер вылетает и скольких они сносят. Ядро 5-го уровня, «Канонада» от нуля до пятого.</summary>
        private static IEnumerable<float> Volleys()
        {
            Effect ball = Kind("Cannonball");
            int took = -1;
            Action<PressKey, Effect, int> look = (k, e, amount) => took = amount;
            effects.Ended += look;
            foreach (int main in new[] { 5, 1 })
                foreach (PressKey key in PressKeys.All)
                {
                    string line = "";
                    bool right = true;
                    int least = 0, last = 0;
                    foreach (int level in main == 5 ? new[] { 0, 1, 3, 5 } : new[] { 0, 5 })
                    {
                        PlayerUpgrades.Upgrade upgrade = Of(key, ball);
                        int flown = 0, sum = 0, hits = 0, best = 0;
                        for (int turn = 0; turn < 7 && hits < 3; turn++)
                        {
                            foreach (float wait in Gather(40)) yield return wait;
                            yield return 0.6f;
                            Only(0);
                            upgrades.Put(upgrade, main);
                            upgrades.Put(upgrade.Extra, level);
                            took = -1;
                            foreach (float wait in Press(key)) yield return wait;
                            float began = Time.time, lit = -1f;
                            int shots = 0;
                            while (Time.time - began < 5f && took < 0)
                            {
                                if (lit < 0f && effects.Playing > 0) lit = Time.time;
                                if (lit < 0f && Time.time - began > 3f) break;
                                int now = 0;
                                foreach (EnemyBody enemy in EnemyBody.All)
                                    if (enemy.KeepsWhole) now++;
                                flown = Mathf.Max(flown, now);
                                if (hits == 0 && lit >= 0f && Time.time - lit >= shots * 0.1f && shots < 9) ScreenCapture.CaptureScreenshot($"{Shots}/volley_{main}_{key}_{level}_{shots++}.png");
                                yield return 0f;
                            }
                            yield return 0.4f;
                            Only(0);
                            if (took <= 0) continue;
                            hits++;
                            sum += took;
                            best = Mathf.Max(best, took);
                        }
                        int many = ball.Extra.Many(key, level), most = effects.Count(ball, key, key, main, level);
                        right &= hits > 0 && flown <= many && flown >= Mathf.Min(many, 2) && best <= most;
                        line += $"; {many} ядер: вылетело {flown}, снесло в среднем {sum / Mathf.Max(hits, 1f):0} и до {best} из {most}";
                        if (level == 0) least = sum / Mathf.Max(hits, 1);
                        last = sum / Mathf.Max(hits, 1);
                    }
                    Is(right && last > least, $"«Канонада» на {key.Title()}, ядро {main}-го уровня{line}");
                }
            effects.Ended -= look;
        }

        /// <summary>Самое тяжёлое: ядро с «Канонадой» на всех кнопках и эхо. Рядом для сравнения то же без карточек и без «Канонады».</summary>
        private static IEnumerable<float> Heavy()
        {
            Effect ball = Kind("Cannonball");
            foreach (float wait in Minute("без карточек", null, 25f)) yield return wait;
            foreach (float wait in Minute("одни шипы", () => upgrades.Put(upgrades.Passives[0], 5), 25f)) yield return wait;
            foreach (float wait in Minute("одно минирование", () => upgrades.Put(upgrades.Passives[2], 5), 25f)) yield return wait;
            foreach (float wait in Minute("ядро на всех кнопках", () =>
            {
                foreach (PressKey key in PressKeys.All) upgrades.Put(Of(key, ball), 5);
            }, 25f)) yield return wait;
            foreach (float wait in Minute("ядро с «Канонадой» на всех кнопках, шипы, эхо и минирование", () =>
            {
                foreach (PressKey key in PressKeys.All)
                {
                    upgrades.Put(Of(key, ball), 5);
                    upgrades.Put(Of(key, ball).Extra, 5);
                }
                foreach (PlayerUpgrades.Upgrade passive in upgrades.Passives) upgrades.Put(passive, 5);
            }, 40f)) yield return wait;
            Only(0);
        }

        /// <summary>Ждёт, пока кто-нибудь замахнётся так, что можно уйти «Сквозь», и жмёт Shift. done — получилось ли.</summary>
        private static IEnumerable<float> Slip(Action<bool> done)
        {
            var dash = upgrades.GetComponent<PlayerDash>();
            bool slipped = false;
            Action<EnemyBody> look = enemy => slipped = true;
            dash.Slipped += look;
            for (float began = Time.time; Time.time - began < 15f && !slipped;)
            {
                if (Call(dash, "FindStriker") as EnemyBody != null)
                {
                    foreach (float wait in Press(PressKey.Dash)) yield return wait;
                    yield return 0f;
                }
                yield return 0f;
            }
            dash.Slipped -= look;
            done(slipped);
        }

        /// <summary>Скольких задело каждое нажатие, которое помнит эхо.</summary>
        private static string Struck(Passive echo)
        {
            var each = new List<string>();
            if (Peek(echo, "past") is System.Collections.IEnumerable past)
                foreach (object memory in past) each.Add(memory.GetType().GetField("Struck").GetValue(memory).ToString());
            return string.Join(" ", each);
        }

        /// <summary>Эхо: на «Сквозь» повторяет последние нажатия вместе с эффектами, не больше числа с карточки и каждое один раз.</summary>
        private static IEnumerable<float> Echoes()
        {
            PlayerUpgrades.Upgrade upgrade = upgrades.Passives[1];
            Effect lightning = Kind("Lightning"), bomb = Kind("Bomb");
            var charges = upgrades.GetComponent<PlayerCharges>();
            int worked = 0, repeated = 0, runs = 0, taken = 0, deaths = 0, most = 0;
            Action<Passive, int> look = (passive, amount) =>
            {
                worked++;
                repeated = amount;
            };
            Action<PressKey, Effect, int> count = (k, e, amount) =>
            {
                runs++;
                taken += amount;
                most = Mathf.Max(most, amount);
            };
            Action<EnemyBody> fall = enemy => deaths++;
            effects.Worked += look;
            effects.Ended += count;
            EnemyBody.Killed += fall;
            foreach (int level in new[] { 1, 3, 5 })
            {
                bool right = false;
                string line = "";
                for (int turn = 0; turn < 4 && !right; turn++)
                {
                    foreach (float wait in Gather(40)) yield return wait;
                    for (float waited = 0f; waited < 8f && charges.Left < 4; waited += 0.2f) yield return 0.2f;
                    Only(0);
                    runs = 0;
                    upgrades.Put(Of(PressKey.Attack, lightning), 2);
                    upgrades.Put(Of(PressKey.Shot, bomb), 2);
                    upgrades.Put(upgrade, level);
                    int presses = level == 5 ? 20 : 10;
                    for (int i = 0; i < presses; i++) // нажатий больше, чем он повторяет
                    {
                        foreach (float wait in Press(i % 4 == 3 ? PressKey.Shot : PressKey.Attack)) yield return wait;
                        yield return 0.45f;
                    }
                    for (float waited = 0f; waited < 4f && effects.Playing > 0; waited += 0.1f) yield return 0.1f;
                    foreach (float wait in Gather(30)) yield return wait;
                    int hits = runs, expected = Mathf.Min(upgrade.CountAt(level), hits); // сколько нажатий кого-то достало
                    string struck2 = Struck(upgrade.Passive);
                    worked = repeated = runs = taken = deaths = most = 0;
                    bool slipped = false;
                    foreach (float wait in Slip(done => slipped = done)) yield return wait;
                    int shown = 0, shots = 0, frames = 0;
                    float spent = 0f, slow = 0f; // на пятом уровне снимков нет: меряем кадр
                    for (float began = Time.time; Time.time - began < 5f;)
                    {
                        if (level == 5 && Time.time - began < 1.6f)
                        {
                            frames++;
                            spent += Time.unscaledDeltaTime;
                            slow = Mathf.Max(slow, Time.unscaledDeltaTime);
                        }
                        shown = Mathf.Max(shown, effects.Ghosts != null ? effects.Ghosts.Shown : 0);
                        if (level < 5 && Time.time - began >= shots * 0.09f && shots < 12) ScreenCapture.CaptureScreenshot($"{Shots}/echo_{level}_{shots++:00}.png");
                        yield return 0f;
                    }
                    right = slipped && expected == upgrade.CountAt(level) && worked == 1 && repeated == expected && shown == expected && runs <= expected && runs >= Mathf.CeilToInt(expected * 0.6f) && most <= Of(PressKey.Shot, bomb).CountAt(2);
                    line = $"нажатий с попаданием {hits}, задели {struck2}; повторил {repeated} из {upgrade.CountAt(level)}, призраков {shown}, эффектов сработало {runs}, зацепили {taken}, убито всего {deaths}" + (frames > 0 ? $", кадр в среднем {1000f * spent / frames:0.0} мс, худший {1000f * slow:0}" : "") + (slipped ? "" : ", «Сквозь» не вышел");
                }
                Is(right, $"эхо, {level}-й уровень: {line}");
            }
            // Сразу ещё раз: всё уже повторено, новой серии не было.
            worked = 0;
            bool again = false;
            foreach (float wait in Slip(done => again = done)) yield return wait;
            yield return 1f;
            Is(again && worked == 0, $"второй «Сквозь» без новой серии ничего не повторяет: «Сквозь» {(again ? "вышел" : "не вышел")}, эхо {worked}");

            // Перекат и приземление: сами никого не бьют, повторяется их эффект.
            bool wide = false;
            string wides = "";
            for (int turn = 0; turn < 4 && !wide; turn++)
            {
                foreach (float wait in Gather(40)) yield return wait;
                Only(0);
                upgrades.Put(Of(PressKey.Dash, lightning), 2);
                upgrades.Put(Of(PressKey.Jump, bomb), 2);
                upgrades.Put(upgrade, 5);
                for (int i = 0; i < 4; i++)
                {
                    foreach (float wait in Gather(20)) yield return wait;
                    foreach (float wait in Press(i % 2 == 0 ? PressKey.Dash : PressKey.Jump)) yield return wait;
                    yield return 1.6f;
                }
                string kept = Struck(upgrade.Passive);
                foreach (float wait in Gather(30)) yield return wait;
                for (float waited = 0f; waited < 4f && effects.Playing > 0; waited += 0.1f) yield return 0.1f;
                worked = repeated = runs = most = 0;
                bool slipped = false;
                foreach (float wait in Slip(done => slipped = done)) yield return wait;
                for (int shot = 0; shot < 10; shot++)
                {
                    ScreenCapture.CaptureScreenshot($"{Shots}/echo_wide_{shot:00}.png");
                    yield return 0.09f;
                }
                yield return 3f;
                wide = slipped && worked == 1 && repeated >= 3 && repeated <= 4 && runs >= repeated && runs <= repeated + 1 && most <= Of(PressKey.Dash, lightning).CountAt(2);
                wides = $"помнил {kept}; повторил {repeated}, эффектов сработало {runs} вместе с её собственным перекатом, самый большой зацепил {most}";
            }
            Is(wide, "эхо повторяет перекаты и приземления: " + wides);

            // Эффектов на кнопках нет: призраки просто бьют.
            bool plain = false;
            string struck = "";
            for (int turn = 0; turn < 4 && !plain; turn++)
            {
                foreach (float wait in Gather(40)) yield return wait;
                Only(0);
                upgrades.Put(upgrade, 5);
                for (int i = 0; i < 6; i++)
                {
                    foreach (float wait in Press(PressKey.Attack)) yield return wait;
                    yield return 0.45f;
                }
                foreach (float wait in Gather(30)) yield return wait;
                struck = Struck(upgrade.Passive);
                worked = repeated = runs = deaths = 0;
                bool slipped = false;
                foreach (float wait in Slip(done => slipped = done)) yield return wait;
                yield return 1.2f;
                plain = slipped && worked == 1 && repeated >= 2 && runs == 0 && deaths > repeated;
                struck = $"задели {struck}; повторил {repeated}, убито {deaths}, эффектов {runs}";
            }
            Is(plain, "эхо без эффектов на кнопках повторяет удары: " + struck);

            // Новая вылазка посреди призраков.
            bool caught = false;
            for (int turn = 0; turn < 4 && !caught; turn++)
            {
                foreach (float wait in Gather(40)) yield return wait;
                Only(0);
                upgrades.Put(Of(PressKey.Attack, bomb), 3);
                upgrades.Put(upgrade, 5);
                for (int i = 0; i < 6; i++)
                {
                    foreach (float wait in Press(PressKey.Attack)) yield return wait;
                    yield return 0.4f;
                }
                foreach (float wait in Slip(_ => { })) yield return wait;
                yield return 0.3f;
                caught = effects.Ghosts != null && effects.Ghosts.Shown > 0;
            }
            vitals.Begin();
            bool clean = effects.Ghosts.Shown == 0 && effects.Playing == 0 && Free();
            worked = 0;
            yield return 0.6f;
            Is(caught && clean && worked == 0 && Free(), "новая вылазка посреди призраков: пропали, никто не занят");
            effects.Worked -= look;
            effects.Ended -= count;
            EnemyBody.Killed -= fall;
            Only(0);
        }

        /// <summary>Пары из диздока собираются двумя кнопками: одной подготовила, другой ударила.</summary>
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
            // Воронка на Пробеле, потом удар или выстрел по куче: с воронкой должно доставать не меньше, чем без неё.
            foreach (Effect second in new[] { bomb, ball })
                foreach (PressKey key in new[] { PressKey.Attack, PressKey.Shot })
                {
                    int alone = 0, both = 0, one = 0, two = 0; // удар мог и промахнуться, поэтому считаем в среднем за попадание
                    for (int turn = 0; turn < 8; turn++)
                    {
                        foreach (float wait in Gather(40)) yield return wait;
                        for (float waited = 0f; waited < 6f && charges.Left < 2; waited += 0.2f) yield return 0.2f;
                        yield return 0.4f;
                        Only(5, Of(key, second));
                        if (turn % 2 == 1) upgrades.Put(Of(PressKey.Jump, vortex), 5);
                        amounts.Clear();
                        bool landed = false;
                        Action<Vector3> touch = at => landed = true;
                        var player = upgrades.GetComponent<PlayerController>();
                        player.Landed += touch;
                        foreach (float wait in Press(PressKey.Jump)) yield return wait;
                        for (float began = Time.time; Time.time - began < 3f && !landed;) yield return 0f;
                        player.Landed -= touch;
                        yield return 0.55f; // полсекунды тянет, полсекунды куча стоит
                        foreach (float wait in Press(key)) yield return wait;
                        for (float began = Time.time, shot = 0f; Time.time - began < 4f && !amounts.ContainsKey(second);)
                        {
                            if (turn == 1 && Time.time - began > shot * 0.13f && shot < 9f) ScreenCapture.CaptureScreenshot($"{Shots}/pair_{second.GetType().Name}_{key}_{shot++}.png");
                            yield return 0f;
                        }
                        if (!amounts.TryGetValue(second, out int took)) continue;
                        if (turn % 2 == 0)
                        {
                            alone += took;
                            one++;
                        }
                        else
                        {
                            both += took;
                            two++;
                        }
                    }
                    float with = both / Mathf.Max(two, 1f), without = alone / Mathf.Max(one, 1f);
                    Is(two > 0 && with >= without - 1f, $"воронка на Пробеле и {second.Name.ToLower()} на {key.Title()}: в среднем {with:0.0}, без воронки {without:0.0}");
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
                yield return 0.65f;
                deaths = 0;
                foreach (float wait in Press(PressKey.Attack)) yield return wait;
                yield return 0.15f;
                if (turn == 1) ScreenCapture.CaptureScreenshot(Shots + "/pair_strip.png");
                yield return 1f;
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
            Effect mutiny = Kind("Mutiny");
            // Мятежники: не больше сорока, её удары их не берут.
            foreach (float wait in Gather(40)) yield return wait;
            for (float waited = 0f; waited < 6f && charges.Left < 2; waited += 0.2f) yield return 0.2f;
            Only(5, Of(PressKey.Jump, mutiny), Of(PressKey.Dash, mutiny), Of(PressKey.Shot, mutiny));
            int crowd = 0, hurt = 0, step = 0;
            var whole = new Dictionary<EnemyBody, int>();
            float start = Time.time;
            deaths = 0;
            for (int turn = 0; Time.time - start < 4.2f; turn++)
            {
                Rest();
                float at = Time.time - start;
                if (turn == 0) input.JumpPressed = true;
                else if (at > 1.2f && step == 0 && ++step > 0) input.DashPressed = true;
                else if (at > 2f && step == 1 && ++step > 0) input.ShotPressed = true;
                else if (at > 2.5f && step < 6 && at > 2.5f + (step - 2) * 0.35f && ++step > 0) input.AttackPressed = true;
                yield return 0.04f;
                int now = 0;
                foreach (EnemyBody enemy in EnemyBody.All)
                {
                    if (!enemy.Rebels) continue;
                    now++;
                    if (whole.TryGetValue(enemy, out int had) && enemy.Health < had) hurt++;
                    whole[enemy] = enemy.Health;
                }
                crowd = Mathf.Max(crowd, now);
            }
            Rest();
            Is(crowd > 25 && crowd <= 40 && hurt == 0, $"мятежников разом до {crowd}, задето своими {hurt}");
            yield return 5f;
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
            // Каждый эффект обрываем посреди дела.
            string left = "";
            foreach (Effect effect in effects.All)
            {
                foreach (float wait in Gather(40)) yield return wait;
                yield return 0.5f;
                Only(5, Of(PressKey.Shot, effect));
                for (int i = 0; i < 6 && effects.Playing == 0; i++)
                {
                    foreach (float wait in Press(PressKey.Shot)) yield return wait;
                    for (float began = Time.time; Time.time - began < 1f && effects.Playing == 0;) yield return 0f;
                }
                bool caught2 = effects.Playing > 0;
                yield return 0.35f;
                vitals.Begin();
                if (!caught2 || effects.Playing > 0 || !Free()) left += " " + effect.Name;
                yield return 0.3f;
                if (!Free()) left += " " + effect.Name + " (позже)";
            }
            Is(left == "", "новая вылазка посреди каждого из эффектов: всё убрано" + left);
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

        private static float plain; // кадр без карточек, мс

        private static IEnumerable<float> Fight()
        {
            foreach (float wait in Minute("без карточек", null, 25f)) yield return wait;
            for (int first = 0; first < effects.All.Count; first += 3)
            {
                int from = first;
                foreach (float wait in Minute("полный билд с " + effects.All[first].Name, () =>
                {
                    for (int i = 0; i < PressKeys.All.Length * upgrades.PerKey; i++) upgrades.Put(Of(PressKeys.All[i / upgrades.PerKey], effects.All[(i + from) % effects.All.Count]), 5);
                    foreach (PlayerUpgrades.Upgrade extra in upgrades.Extras) upgrades.Put(extra, 5); // встанут только те, чей эффект стоит
                    foreach (PlayerUpgrades.Upgrade passive in upgrades.Passives) upgrades.Put(passive, 5);
                }, 60f)) yield return wait;
            }
        }

        /// <summary>Драка на новой карте с таким билдом: кадр и убийства. build пуст — без карточек.</summary>
        private static IEnumerable<float> Minute(string name, Action build, float length)
        {
            UnityEngine.Object.FindFirstObjectByType<ShoreMap>().Next();
            foreach (float wait in Gather(40)) yield return wait;
            Only(0);
            build?.Invoke();
            int kills = 0, frames = 0, long16 = 0, live = 0;
            Action<EnemyBody> fall = enemy => kills++;
            EnemyBody.Killed += fall;
            float total = 0f, slow = 0f, start = Time.time, next = 0f;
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
            report.AppendLine($"     {name}: кадр в среднем {total / frames:0.0} мс, худший {slow:0}, длиннее 16,7 мс {100f * long16 / frames:0.0}% кадров, убийств в секунду {kills / length:0.0}, живых тел до {live}");
            if (build != null) Is(total / frames < 16f, $"{name}, кадр держит: {total / frames:0.0} мс, без карточек {plain:0.0}");
            else plain = total / frames;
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
                if (enemy.Claim != null || enemy.KeepsWhole || enemy.IsIced || enemy.Rebels || !Mathf.Approximately(enemy.GetComponentInChildren<Animator>().transform.localScale.x, 1f)) return false;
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

        /// <param name="onKeys">Пассивные не в счёт.</param>
        private static bool Raises(IReadOnlyList<PlayerUpgrades.Card> cards, bool onKeys)
        {
            foreach (PlayerUpgrades.Card card in cards)
                if ((card.Upgrade.Level > 0 || card.Upgrade.Main != null) && !(onKeys && card.Upgrade.Passive != null)) return true;
            return false;
        }

        /// <summary>Есть что поднимать: стоит и не докачано.</summary>
        private static bool Raisable(bool onKeys)
        {
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
                if (upgrade.Level > 0 && (upgrade.Level < upgrades.Most || (upgrade.Extra != null && upgrade.Extra.Level < upgrades.Most))) return true;
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.Passives)
                if (!onKeys && upgrade.Level > 0 && upgrade.Level < upgrades.Most) return true;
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
