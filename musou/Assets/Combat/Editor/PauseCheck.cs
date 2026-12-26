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
    /// Проверка паузы без рук, на «Береге» (открыта другая сцена — откроет его и потом вернёт прежнюю): сама входит в Play, открывает Esc с пробным билдом, водит по карточкам и меню, закрывает,
    /// начинает новую вылазку, потом открывает окно карточек с той же живой героиней. Итог в Logs/PauseCheck.log, кадры в Logs/Pause.
    /// Запуск: меню Musou/Combat. Или положить рядом pause.pending.txt, тогда запустится сама, как только редактор освободится.
    /// </summary>
    public static class PauseCheck
    {
        private const string PendingPath = "Assets/Combat/Editor/pause.pending.txt", ScenePath = "Assets/Levels/Shore/Shore.unity";
        private const string LogPath = "Logs/PauseCheck.log", Shots = "Logs/Pause", Key = "Musou.PauseCheck";

        private static readonly StringBuilder report = new StringBuilder();
        private static IEnumerator<float> run;
        private static float until;
        private static int frame, failed;

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                string was = SessionState.GetString(Key + ".Was", "");
                if (state == PlayModeStateChange.EnteredEditMode && was.Length > 0)
                {
                    SessionState.EraseString(Key + ".Was");
                    if (File.Exists(was) && !EditorSceneManager.GetActiveScene().isDirty) EditorSceneManager.OpenScene(was);
                }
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

        [MenuItem("Musou/Combat/Проверка без рук: пауза и билд")]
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
                SessionState.SetString(Key + ".Was", open.path); // потом вернём
                EditorSceneManager.OpenScene(ScenePath);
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

        private static void Shot(string name) => ScreenCapture.CaptureScreenshot(Shots + "/" + name + ".png");

        /// <summary>Середина места на экране, в точках экрана.</summary>
        private static Vector2 Middle(RectTransform box) => RectTransformUtility.WorldToScreenPoint(null, box.TransformPoint(box.rect.center));

        private const int Places = BuildSheet.Buttons + BuildSheet.Asides; // четыре кнопки, потом пассивные

        private static RectTransform PlaceOf(PauseMenu pause, int i) => i < BuildSheet.Buttons ? pause.SlotAt(i, 0) : pause.AsideAt(i - BuildSheet.Buttons);
        private static BuildSheet.Effect SampleAt(int i) => i < BuildSheet.Buttons ? Sample(i, 0) : Aside(i - BuildSheet.Buttons);

        private static BuildSheet.Effect Aside(int index) =>
            index == 0 ? new BuildSheet.Effect { Name = "Шипы", About = "Раз в 4 с бьют из луж крови", Level = 2, Count = 14, Next = 20, Unit = "врагов" }
            : index == 1 ? new BuildSheet.Effect { Name = "Эхо", About = "Увернись, и призраки повторят серию", Level = 5, Count = 8, Unit = "нажатий" }
            : new BuildSheet.Effect { Name = "Минирование", About = "Трупы мигают и взрываются. Раз в 4 с", Level = 3, Count = 4, Next = 6, Unit = "бомбы" };

        /// <summary>Билд для пробы: разные уровни, одна кнопка пустая.</summary>
        private static BuildSheet.Effect Sample(int button, int slot)
        {
            BuildSheet.Effect Make(string name, string about, int level, int count, int next) => new BuildSheet.Effect { Name = name, About = about, Level = level, Count = count, Next = next };
            switch (button)
            {
                case 0: return Make("Молния", "Скачет с врага на врага", 3, 8, 12);
                case 1: return Make("Бомба", "Задетый взрывается", 5, 40, 0);
                case 2: return Make("Лёд", "Замирают. Ударь, и разобьются все", 4, 72, 100);
                default: return null;
            }
        }

        private static IEnumerator<float> Steps()
        {
            yield return 1f;
            var pause = UnityEngine.Object.FindFirstObjectByType<PauseMenu>();
            var stage = UnityEngine.Object.FindFirstObjectByType<HeroStage>();
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerController>();
            Is(pause != null && stage != null, "пауза и героиня для окон появились сами");
            if (pause == null || stage == null) yield break;
            var input = player.GetComponent<PlayerInputReader>();
            var vitals = player.GetComponent<PlayerVitals>();
            var upgrades = player.GetComponent<PlayerUpgrades>();
            var animator = player.GetComponentInChildren<Animator>();
            var cards = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>();
            Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            input.enabled = false; // дальше кнопки жмём отсюда
            input.Move = input.Look = Vector2.zero;
            Func<int, int, BuildSheet.Effect> real = BuildSheet.Source;
            Func<int, BuildSheet.Effect> apart = BuildSheet.Passive;
            BuildSheet.Source = Sample;
            BuildSheet.Passive = Aside;

            for (float waited = 0f; waited < 12f; waited += 0.25f)
            {
                int close = 0;
                foreach (EnemyBody enemy in EnemyBody.All)
                    if (enemy.IsAlive && enemy.IsOnFeet && (enemy.transform.position - player.transform.position).sqrMagnitude < 49f) close++;
                if (close >= 25) break;
                yield return 0.25f;
            }

            // ───── Открыть ─────
            input.Pointer = Vector2.zero;
            float plain = 0f;
            for (int i = 0; i < 60; i++)
            {
                yield return 0f;
                plain += Time.unscaledDeltaTime;
            }
            report.AppendLine($"     игра без окон: кадр в среднем {plain / 60f * 1000f:0.0} мс"); // с чем сравнивать: рядом бывает занят весь компьютер
            Shot("0_live");
            yield return 0.3f;
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            yield return 0f;
            yield return 0f;
            Quaternion before = chest.rotation;
            float worst = 0f, spent = 0f;
            for (int i = 0; i < 400 && spent < 0.8f; i++)
            {
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                spent += Time.unscaledDeltaTime;
                yield return 0f;
            }
            report.AppendLine($"     пока окно раскрывается, самый длинный кадр {worst * 1000f:0} мс");
            Is(pause.IsOpen && Time.timeScale == 0f && input.Paused && stage.IsLive, "Esc открыл паузу, время стоит");
            Shot("1_pause");
            yield return 1.2f;
            Shot("1_pause_later");
            yield return 0.3f;
            float total = 0f;
            for (int i = 0; i < 60; i++)
            {
                yield return 0f;
                total += Time.unscaledDeltaTime;
            }
            report.AppendLine($"     открытая пауза: кадр в среднем {total / 60f * 1000f:0.0} мс");
            float matter = vitals.Materiality, ran = vitals.RunTime;
            Vector3 place = player.transform.position;
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 0.2f;
            Is(!cards.IsOpen, "Tab под паузой ничего не открывает");

            // ───── Карточки ─────
            for (int i = 0; i < Places; i++)
            {
                input.Pointer = Middle(PlaceOf(pause, i));
                yield return 0.45f;
                if (i != 3) Shot("2_slot_" + i);
                yield return 0.1f;
                bool full = SampleAt(i) != null;
                float tall = PlaceOf(pause, i).sizeDelta.y;
                Is(full ? tall > EffectCard.TallOn - 4f : tall < EffectCard.TallOn - 40f, $"место {(i < BuildSheet.Buttons ? BuildSheet.NameOf(i) : "пассивных")}: " + (full ? "выросло" : "пустое, не растёт"));
            }

            // ───── Меню ─────
            input.Pointer = Middle(pause.LineAt(1));
            yield return 0.35f;
            yield return 0.5f;
            Shot("3_menu_1");
            yield return 0.1f;
            input.Pointer = Middle(pause.LineAt(2));
            yield return 0.35f;
            Shot("3_menu_2");
            yield return 1.3f;
            Shot("3_menu_2_later");
            yield return 0.1f;
            input.Clicked = true;
            yield return 0f;
            input.Clicked = false;
            yield return 0.35f;
            Is(pause.IsOpen && EditorApplication.isPlaying, "«Выйти» с первого раза переспрашивает");
            Shot("3_sure");
            yield return 0.1f;
            Is(vitals.Materiality == matter && vitals.RunTime == ran && player.transform.position == place, "материальность, время вылазки и героиня стоят");

            // ───── Закрыть ─────
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            yield return 0.05f;
            Shot("4_shut");
            yield return 0f;
            Quaternion held = chest.rotation;
            yield return 0.35f;
            Is(!pause.IsOpen && Time.timeScale == 1f && !input.Paused && animator.enabled && cards.enabled && !stage.IsLive, "Esc закрыл, игра пошла, героиня для окон спит");
            Is(Quaternion.Angle(before, held) < 0.05f, $"под окном она стояла в той же позе: сдвиг {Quaternion.Angle(before, held):0.0}°");

            // ───── Пустой билд и новая вылазка ─────
            BuildSheet.Source = null;
            BuildSheet.Passive = null;
            float time = vitals.RunTime;
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            yield return 0.7f;
            Shot("5_empty");
            yield return 0.2f;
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
            yield return 1.5f;
            Is(!pause.IsOpen && Time.timeScale == 1f && vitals.RunTime < time, "«Новая вылазка» со второго раза началась заново");

            // ───── Окно карточек с живой героиней ─────
            BuildSheet.Source = real;
            BuildSheet.Passive = apart;
            upgrades.Gain();
            upgrades.Gain();
            yield return 1f;
            input.Pointer = Vector2.zero;
            input.UpgradePressed = true;
            yield return 0f;
            input.UpgradePressed = false;
            yield return 0.12f;
            Shot("6_cards_open");
            yield return 0.8f;
            Vector2 first = Middle(cards.CardAt(0));
            Is(cards.IsOpen && stage.IsLive && cards.GetComponent<Canvas>().pixelRect.Contains(first), $"Tab открыл карточки, героиня живая, первая карточка на экране: {first}");
            Shot("6_cards");
            yield return 0.3f;
            total = 0f;
            for (int i = 0; i < 60; i++)
            {
                yield return 0f;
                total += Time.unscaledDeltaTime;
            }
            report.AppendLine($"     открытые карточки: кадр в среднем {total / 60f * 1000f:0.0} мс");
            foreach (string mood in new[] { "редкая", "легендарная" }) // такие карточки выпадают не всегда: лица смотрим так
            {
                stage.Play(mood);
                yield return 0.4f;
                Shot("6_" + mood);
                yield return 0.9f;
                Shot("6_" + mood + "_дальше");
                yield return 0.1f;
            }
            input.NumberPressed = 1;
            yield return 0f;
            input.NumberPressed = 0;
            for (int i = 0; i < 4; i++)
            {
                yield return 0.07f;
                Shot("7_strike_" + i);
            }
            yield return 0.5f;
            Shot("8_next");
            yield return 0.2f;
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            input.UpgradePressed = false;
            yield return 0.4f;
            Is(!cards.IsOpen && !pause.IsOpen && Time.timeScale == 1f, "Esc закрыл окно карточек и паузу за ним не открыл");

            // ───── Настоящий билд ─────
            int stands = 0;
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
                if (upgrade.Level == 0 && stands < 6 && upgrades.Put(upgrade, 1 + stands % 5)) stands++;
            yield return 0.3f;
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            worst = spent = 0f;
            for (int i = 0; i < 400 && spent < 0.8f; i++)
            {
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                spent += Time.unscaledDeltaTime;
                yield return 0f;
            }
            int shown = 0, set = 0;
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
                if (upgrade.Level > 0) set++;
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.Passives)
                if (upgrade.Level > 0) set++;
            for (int i = 0; i < Places; i++)
                if ((i < BuildSheet.Buttons ? BuildSheet.At(i, 0) : BuildSheet.PassiveAt(i - BuildSheet.Buttons)) != null) shown++;
            Is(pause.IsOpen && shown == set && set > 1, $"настоящий билд на экране: стоит {set}, показано {shown}; самый длинный кадр при повторном открытии {worst * 1000f:0} мс");
            Shot("9_real");
            yield return 0.3f;
        }
    }
}
