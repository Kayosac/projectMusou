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
    /// Проверка вида карточек без рук, на «Береге»: сдаёт заданные тройки (все двенадцать эффектов и простые), наводит на каждую, берёт, снимает кадры и меряет, сколько стоит окно.
    /// Итог в Logs/CardCheck.log, кадры в Logs/Cards. Запуск: меню Musou/Combat.
    /// </summary>
    public static class CardCheck
    {
        private const string ScenePath = "Assets/Levels/Shore/Shore.unity", LogPath = "Logs/CardCheck.log", Shots = "Logs/Cards", Key = "Musou.CardCheck";

        private static readonly StringBuilder report = new StringBuilder();
        private static IEnumerator<float> run;
        private static float until;
        private static int frame, failed;

        [InitializeOnLoadMethod]
        private static void Hook() => EditorApplication.playModeStateChanged += state =>
        {
            string was = SessionState.GetString(Key + ".Was", "");
            if (state == PlayModeStateChange.EnteredEditMode && was.Length > 0)
            {
                SessionState.EraseString(Key + ".Was");
                if (File.Exists(was) && !EditorSceneManager.GetActiveScene().isDirty) EditorSceneManager.OpenScene(was);
            }
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
            SessionState.SetBool(Key, false);
            report.Clear();
            failed = 0;
            until = 0f;
            Application.runInBackground = true;
            Directory.CreateDirectory(Shots);
            Application.logMessageReceived += OnLog;
            run = Steps();
            EditorApplication.update += Tick;
        };

        [MenuItem("Musou/Combat/Проверка без рук: карточки")]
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

        // Что сдаём: название, кнопка (у пассивных и простых любая), редкость, какой уровень уже стоит.
        private static readonly (string name, PressKey key, int kind, int level)[][] decks =
        {
            new[] { ("Молния", PressKey.Attack, 0, 1), ("Лёд", PressKey.Shot, 1, 0), ("Шипы", PressKey.Dash, 2, 1) },
            new[] { ("Огонь", PressKey.Attack, 0, 0), ("Бомба", PressKey.Shot, 1, 2), ("Воронка", PressKey.Jump, 2, 0) },
            new[] { ("Эхо", PressKey.Attack, 0, 1), ("Сюрикены", PressKey.Dash, 1, 1), ("Минирование", PressKey.Attack, 2, 0) },
            new[] { ("Мятеж", PressKey.Jump, 0, 0), ("Ядро", PressKey.Dash, 1, 0), ("Канонада", PressKey.Attack, 0, 2) },
            null, // простые: первые три, какие есть
        };

        /// <summary>Шейдер листа собирается и под Windows, а не только под этот Мак.</summary>
        private static void Shaders()
        {
            var shader = Resources.Load<Shader>("CardPaint");
            Is(!ShaderUtil.ShaderHasError(shader), "у шейдера листа нет ошибок, карточки не розовые");
            foreach (ShaderMessage said in ShaderUtil.GetShaderMessages(shader)) report.AppendLine("     " + said.severity + ": " + said.message + " " + said.file + " " + said.line);
            ShaderData.Pass pass = ShaderUtil.GetShaderData(shader).GetSubshader(0).GetPass(0);
            Is(pass.CompileVariant(UnityEditor.Rendering.ShaderType.Vertex, new string[0], UnityEditor.Rendering.ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64).Success, "вершинная часть собралась под Windows");
            foreach (string key in shader.keywordSpace.keywordNames)
            {
                if (!key.StartsWith("FX_")) continue;
                double from = EditorApplication.timeSinceStartup;
                ShaderData.VariantCompileInfo made = pass.CompileVariant(UnityEditor.Rendering.ShaderType.Fragment, new[] { key }, UnityEditor.Rendering.ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64);
                Is(made.Success, $"{key} собрался под Windows за {EditorApplication.timeSinceStartup - from:0.0} с, {made.ShaderData.Length / 1024} КБ");
                foreach (ShaderMessage said in made.Messages) report.AppendLine("     " + said.severity + ": " + said.message + " " + said.line);
            }
        }

        private static IEnumerator<float> Steps()
        {
            yield return 2f;
            var menu = UnityEngine.Object.FindFirstObjectByType<UpgradeMenu>();
            var upgrades = UnityEngine.Object.FindFirstObjectByType<PlayerUpgrades>();
            var input = upgrades.GetComponent<PlayerInputReader>();
            input.enabled = false;
            var vitals = upgrades.GetComponent<PlayerVitals>();
            vitals.Mortal = false;
            input.Move = input.Look = Vector2.zero;
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var offer = (List<PlayerUpgrades.Card>)typeof(PlayerUpgrades).GetField("offer", hidden).GetValue(upgrades);
            ConstructorInfo make = typeof(PlayerUpgrades.Card).GetConstructors(hidden)[0];

            PlayerUpgrades.Upgrade Find(string name, PressKey key)
            {
                foreach (IEnumerable<PlayerUpgrades.Upgrade> all in new IEnumerable<PlayerUpgrades.Upgrade>[] { upgrades.All, upgrades.Extras, upgrades.Passives, upgrades.Perks })
                    foreach (PlayerUpgrades.Upgrade one in all)
                        if (one.Name == name && (one.Passive != null || one.Perk != null || one.Key == key)) return one;
                return null;
            }

            void Lay((string name, PressKey key, int kind, int level)[] deck)
            {
                offer.Clear();
                if (deck == null)
                    foreach (PlayerUpgrades.Upgrade perk in upgrades.Perks)
                    {
                        if (offer.Count < 3) offer.Add((PlayerUpgrades.Card)make.Invoke(new object[] { perk, UpgradeRarity.Common }));
                    }
                else
                {
                    var dealt = new List<PlayerUpgrades.Card>();
                    foreach ((string name, PressKey key, int kind, int level) in deck)
                    {
                        PlayerUpgrades.Upgrade found = Find(name, key);
                        Is(found != null, "нашлась карточка: " + name);
                        if (found == null) continue;
                        if (level > 0) upgrades.Put(found, level); // раздачу при этом сбрасывает, поэтому сдаём после
                        dealt.Add((PlayerUpgrades.Card)make.Invoke(new object[] { found, (UpgradeRarity)kind }));
                    }
                    offer.Clear();
                    offer.AddRange(dealt);
                }
            }

            float total = 0f, worst = 0f;
            for (int i = 0; i < 90; i++)
            {
                yield return 0f;
                total += Time.unscaledDeltaTime;
            }
            report.AppendLine($"     без окна: кадр в среднем {total / 90f * 1000f:0.0} мс");

            // Одно и то же окно, когда игра под ним рисуется и когда спит.
            Camera game = Camera.main;
            upgrades.Gain();
            for (int turn = 0; turn < 4; turn++)
            {
                bool rests = turn % 2 == 1, shoot = turn < 2; // снимки сами вешают кадр, поэтому закрытие меряем во втором круге
                CutScreen.Rests = rests;
                Lay(decks[1]);
                if (shoot) Shot(rests ? "8_до" : "8_до_прежнее");
                yield return 0.1f;
                for (int i = 0; i < 30 && !menu.IsOpen; i++)
                {
                    input.UpgradePressed = true;
                    yield return 0f;
                }
                input.UpgradePressed = false;
                yield return 1.2f;
                Is(menu.IsOpen && game.enabled != rests, rests ? "игра под окном не рисуется" : "для сравнения рисуется");
                total = 0f;
                for (int i = 0; i < 120; i++)
                {
                    yield return 0f;
                    total += Time.unscaledDeltaTime;
                }
                float longest = 0f;
                input.UpgradePressed = true;
                yield return 0f;
                input.UpgradePressed = false;
                int late = 0;
                for (int i = 0; i < 400 && menu.IsOpen; i++)
                {
                    yield return 0f;
                    longest = Mathf.Max(longest, Time.unscaledDeltaTime);
                    late++;
                }
                Is(!menu.IsOpen && game.enabled && Camera.main == game, $"закрылось за {late} кадров, игровая камера снова рисует");
                if (shoot) Shot(rests ? "8_после_0" : "8_после_0_прежнее");
                yield return 0f;
                yield return 0f;
                if (shoot) Shot(rests ? "8_после_1" : "8_после_1_прежнее");
                for (int i = 0; i < 20; i++)
                {
                    yield return 0f;
                    longest = Mathf.Max(longest, Time.unscaledDeltaTime);
                }
                report.AppendLine($"     игра под окном {(rests ? "спит    " : "рисуется")}: кадр в среднем {total / 120f * 1000f:0.0} мс{(shoot ? "" : $", на закрытии самый длинный {longest * 1000f:0} мс")}");
                yield return 0.4f;
            }
            CutScreen.Rests = true;

            for (int i = 1; i < decks.Length; i++) upgrades.Gain(); // один уже есть
            Lay(decks[0]);
            input.Pointer = Vector2.zero;
            for (int i = 0; i < 30 && !menu.IsOpen; i++)
            {
                input.UpgradePressed = true;
                yield return 0f;
            }
            input.UpgradePressed = false;
            Is(menu.IsOpen, $"окно открылось: уровней {upgrades.Pending}, здоровье {vitals.Health:0.00}, жива {!vitals.IsDead}, окно живо {menu.isActiveAndEnabled}");
            if (!menu.IsOpen) yield break;
            for (int i = 0; i < 40; i++)
            {
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                yield return 0f;
            }
            report.AppendLine($"     открытие: самый длинный кадр {worst * 1000f:0} мс");
            for (int d = 0; d < decks.Length; d++)
            {
                yield return 0.9f;
                Is(menu.IsOpen && menu.CardAt(2) != null, "раздача " + d + " на столе");
                for (int c = 0; c < 3; c++)
                {
                    input.Pointer = (Vector2)menu.CardAt(c).position + new Vector2(20f, 60f);
                    yield return 0.16f;
                    if (d == 0) Shot($"{d}_{c}_вспышка");
                    yield return 0.75f;
                    Shot($"{d}_{c}");
                    yield return 0.2f;
                    total = 0f;
                    for (int i = 0; i < 90; i++)
                    {
                        yield return 0f;
                        total += Time.unscaledDeltaTime;
                    }
                    report.AppendLine($"     раздача {d}, выбрана {c}: кадр в среднем {total / 90f * 1000f:0.0} мс");
                    if (d < decks.Length - 1) Shot($"{d}_{c}_позже"); // эффект живой, второй кадр другого мига
                    yield return 0.1f;
                }
                int take = d < 3 ? d : 2;
                input.NumberPressed = take + 1;
                yield return 0f;
                input.NumberPressed = 0;
                if (d + 1 < decks.Length) Lay(decks[d + 1]);
                for (int i = 0; i < 3; i++)
                {
                    yield return 0.08f;
                    Shot($"{d}_взята_{i}");
                }
            }
            yield return 0.8f;
            Is(!menu.IsOpen, "уровни кончились, окно закрылось");

            var pause = UnityEngine.Object.FindFirstObjectByType<PauseMenu>();
            input.Pointer = Vector2.zero;
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            yield return 1f;
            Is(pause.IsOpen && !game.enabled, "пауза открылась, игра под ней не рисуется");
            total = 0f;
            for (int i = 0; i < 90; i++)
            {
                yield return 0f;
                total += Time.unscaledDeltaTime;
            }
            report.AppendLine($"     пауза: кадр в среднем {total / 90f * 1000f:0.0} мс");
            Shot("9_билд");
            yield return 0.3f;
            input.PausePressed = true;
            yield return 0f;
            input.PausePressed = false;
            yield return 0.6f;
            Is(!pause.IsOpen && game.enabled, "пауза закрылась, игра рисуется");
            Shaders(); // в самом конце: сборка держит редактор секунд восемь
        }
    }
}
