using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou.EditorTools
{
    /// <summary>
    /// Собирает игрока из FBX: Humanoid-аватар, клипы, Animator Controller, префаб и тестовую сцену.
    /// Один раз запускается сам (пока рядом лежит setup.pending.txt), дальше только из меню Musou/Player.
    /// </summary>
    public static class PlayerSetup
    {
        private const string Root = "Assets/Characters/Player";
        /// <summary>Скелет, на котором записаны все клипы. Самой героини на нём больше не видно.</summary>
        private const string ModelPath = Root + "/Model/XBot.fbx";
        /// <summary>Как выглядит героиня. Клипы с X Bot на неё переносит Humanoid.</summary>
        private const string BodyPath = "Assets/Characters/RedJacket/RedJacket.fbx";
        private const string AnimationsDir = Root + "/Animations";
        private const string WeaponsDir = Root + "/Weapons";
        private const string CombatPath = AnimationsDir + "/Combat.json";
        private const string ControllerPath = Root + "/Player.controller";
        private const string PrefabPath = Root + "/Player.prefab";
        private const string TestDir = "Assets/Scenes/PlayerTest";
        private const string SourceScenePath = "Assets/OutdoorsScene.unity";
        private const string TestScenePath = "Assets/Scenes/PlayerTest.unity";
        private const string PendingPath = Root + "/Editor/setup.pending.txt";
        private const string LogPath = "Logs/PlayerSetup.log";

        private static readonly (string name, bool loop)[] Clips =
        {
            ("Idle", true), ("Walk", true), ("Run", true),
            ("Run_Bullet", true), ("Run_Stop", false), ("Run_Turn", false),
            ("Jump_Start", false), ("Jump_Air", true), ("Jump_Flip", false), ("Jump_Land", false),
            ("Roll", false), ("Roll_Stop", false),
            ("Aim_In", false), ("Aim", true), ("Aim_F", true), ("Aim_B", true), ("Aim_L", true), ("Aim_R", true),
        };

        // Прокрутка пистолета на пальце: клип, начало и конец в секундах, обороты.
        private static readonly (string clip, float from, float to, int turns)[] GunSpins =
        {
            ("Idle", 4.12f, 4.95f, 3), ("Jump_Land", 0.52f, 0.90f, 2), ("Run_Stop", 0.60f, 0.90f, 2),
        };

        // Угол катаны в ладони по клипам: пары «секунда, градусы».
        private static readonly (string clip, float[] keys)[] SwordTilts =
        {
            ("Idle", new[] { 0f, -26f }), ("Walk", new[] { 0f, -26f }), ("Run", new[] { 0f, -11f }), ("Run_Bullet", new[] { 0f, 38f }),
            ("Run_Stop", new[] { 0f, -11f, 0.12f, 8f, 0.42f, 8f, 0.62f, -5f, 0.90f, -26f }), ("Run_Turn", new[] { 0f, -11f }),
            ("Jump_Start", new[] { 0f, -26f, 0.07f, 0f, 0.20f, 0f, 0.32f, 8f }), ("Jump_Air", new[] { 0f, 8f }),
            ("Jump_Flip", new[] { 0f, 8f, 0.12f, 0f }), ("Jump_Land", new[] { 0f, 0f, 0.55f, 0f, 0.95f, -26f }),
            ("Roll", new[] { 0f, -11f, 0.067f, 20f, 0.30f, 20f, 0.433f, -11f }), ("Roll_Stop", new[] { 0f, -11f, 0.067f, 20f, 0.50f, 20f, 0.767f, -26f }),
            ("Aim_In", new[] { 0f, 8f, 0.10f, 8f, 0.36f, -26f }), ("Aim", new[] { 0f, -26f }),
            ("Aim_F", new[] { 0f, -26f }), ("Aim_B", new[] { 0f, -26f }), ("Aim_L", new[] { 0f, -26f }), ("Aim_R", new[] { 0f, -26f }),
        };

        /// <summary>
        /// Combat.json: список ударов, их тайминги в секундах и кривые, записанные покадрово (60 к/с).
        /// hits — когда удар попадает, next — с какого момента принимается следующее нажатие, hold — до какого момента держится поза.
        /// </summary>
        [Serializable] private sealed class CombatData { public CombatClip[] clips = Array.Empty<CombatClip>(); }
        [Serializable] private sealed class CombatClip
        {
            public string name;
            public bool loop;
            public float seconds, next, hold;
            public float[] hits, tilt, spin;
            public CombatCurve[] curves;
        }
        [Serializable] private sealed class CombatCurve { public string name; public float[] values; }

        private static CombatClip[] combat = Array.Empty<CombatClip>();

        private static readonly StringBuilder Report = new StringBuilder();

        [InitializeOnLoadMethod]
        private static void RunOnce()
        {
            if (File.Exists(PendingPath)) EditorApplication.update += WaitAndRun;
        }

        private static void WaitAndRun()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= WaitAndRun;
            if (!File.Exists(PendingPath)) return;
            AssetDatabase.DeleteAsset(PendingPath);
            foreach (string old in new[] { "Dash", "Dash_Through" }) AssetDatabase.MoveAssetToTrash(ClipPath(old)); // первый вариант рывка, его заменил Roll
            BuildAll();
        }

        [MenuItem("Musou/Player/Пересобрать импорт и Animator")]
        private static void BuildAll()
        {
            Report.Clear();
            try
            {
                Avatar avatar = ImportModel();
                ImportWeapons();
                combat = JsonUtility.FromJson<CombatData>(File.ReadAllText(CombatPath)).clips;
                foreach (var clip in Clips) ImportClip(clip.name, clip.loop, avatar);
                foreach (CombatClip clip in combat) ImportClip(clip.name, clip.loop, avatar);
                FitClips(avatar);
                AnimatorController controller = BuildController();
                GameObject prefab = BuildPrefab(controller);
                BuildTestScene(prefab);
                AssetDatabase.SaveAssets();
                Log("OK");
                Debug.Log("[Player] Готово: " + PrefabPath + ", тестовая сцена " + TestScenePath);
            }
            catch (Exception e)
            {
                Log("FAILED " + e);
                Debug.LogException(e);
            }
            finally
            {
                Directory.CreateDirectory("Logs");
                File.WriteAllText(LogPath, Report.ToString());
            }
        }

        /// <summary>Play сразу в тестовой сцене. Открытая сцена и несохранённые правки в ней остаются на месте.</summary>
        [MenuItem("Musou/Player/Запустить тестовую сцену")]
        private static void PlayTestScene()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(TestScenePath);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        private static void ResetStartScene()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode) EditorSceneManager.playModeStartScene = null;
            };
        }

        private static void Log(string line) => Report.AppendLine(line);

        private static Avatar ImportModel()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer == null) throw new FileNotFoundException("Нет модели", ModelPath);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.SaveAndReimport();

            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
                throw new InvalidOperationException("Unity не собрал Humanoid-аватар для " + ModelPath);
            Log("avatar " + avatar.name + " human=" + avatar.isHuman + " valid=" + avatar.isValid);
            return avatar;
        }

        /// <summary>Новые и поменявшиеся клипы меряет на фигуре героини и вписывает в них поправки. Остальные уже подогнаны.</summary>
        private static void FitClips(Avatar avatar)
        {
            PlayerFitting.Forget();
            var all = Clips.Concat(combat.Select(c => (c.name, c.loop))).ToArray();
            string[] stale = PlayerFitting.Stale(all.Select(c => c.name), ClipPath, ModelPath, BodyPath);
            Log("fit " + (stale.Length == 0 ? "kept" : string.Join(" ", stale)));
            if (stale.Length == 0) return;
            PlayerFitting.Measure(stale, ClipPath, LoadClip, (name, curve) => combat.FirstOrDefault(c => c.name == name)?.curves.FirstOrDefault(c => c.name == curve)?.values,
                (name, length) => SwordTiltCurve(name, length), ModelPath, BodyPath);
            foreach (var clip in all.Where(c => stale.Contains(c.name))) ImportClip(clip.name, clip.loop, avatar);
        }

        private static string ClipPath(string name) => AnimationsDir + "/Player_" + name + ".fbx";

        private static void ImportClip(string name, bool loop, Avatar avatar)
        {
            string path = ClipPath(name);
            if (AssetImporter.GetAtPath(path) == null) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport); // лёг на диск только что, Unity его ещё не видела
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (importer == null) throw new FileNotFoundException("Нет клипа", path);
            importer.preserveHierarchy = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = true;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = avatar;
            importer.animationCompression = ModelImporterAnimationCompression.Optimal;
            importer.animationRotationError = 0.1f;
            importer.animationPositionError = 0.1f;
            importer.SaveAndReimport();

            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            if (clips.Length != 1) throw new InvalidOperationException(path + ": ожидался 1 клип, найдено " + clips.Length);
            ModelImporterClipAnimation clip = clips[0];
            clip.name = name;
            clip.loopTime = loop;
            // Клипы сделаны на месте: всё движение таза остаётся в позе, персонажа двигает код.
            clip.lockRootRotation = true;
            clip.lockRootHeightY = true;
            clip.lockRootPositionXZ = true;
            clip.keepOriginalOrientation = true;
            clip.keepOriginalPositionY = true;
            clip.keepOriginalPositionXZ = true;
            float length = (clip.lastFrame - clip.firstFrame) / 60f;
            var curves = new List<ClipAnimationInfoCurve>
            {
                new ClipAnimationInfoCurve { name = "GunSpin", curve = GunSpinCurve(name, length) },
                new ClipAnimationInfoCurve { name = "SwordTilt", curve = SwordTiltCurve(name, length) },
            };
            CombatClip attack = combat.FirstOrDefault(c => c.name == name);
            PlayerFitting.Fit fit = PlayerFitting.Of(name);
            if (attack != null) curves.AddRange(attack.curves.Select(c => new ClipAnimationInfoCurve { name = c.name, curve = FrameCurve(Fitted(attack, c, fit)) }));
            foreach (string curve in PlayerFitting.Curves) // поправки под её фигуру, их применяет PlayerFit
                curves.Add(new ClipAnimationInfoCurve { name = curve, curve = fit != null ? SparseCurve(fit.Of(curve), 0.0007f) : AnimationCurve.Constant(0f, 1f, 0f) });
            clip.curves = curves.ToArray();
            importer.clipAnimations = clips;
            importer.SaveAndReimport();

            AnimationClip result = LoadClip(name);
            Log("clip " + name + " length=" + result.length.ToString("F3") + " loop=" + result.isLooping + " human=" + result.humanMotion);
        }

        /// <summary>Путь оружия вне руки записан для кисти X Bot. Сдвигаем его так, чтобы он начинался и кончался в её ладони.</summary>
        private static float[] Fitted(CombatClip clip, CombatCurve curve, PlayerFitting.Fit fit)
        {
            if (fit == null) return curve.values;
            foreach (var (weight, prefix, way) in new[] { ("SwordFree", "Sword", fit.sword), ("GunAir", "GunAir", fit.gun) })
            {
                int axis = curve.name.Length == prefix.Length + 1 && curve.name.StartsWith(prefix) ? "XYZ".IndexOf(curve.name[prefix.Length]) : -1;
                float[] free = axis < 0 ? null : clip.curves.FirstOrDefault(c => c.name == weight)?.values;
                if (free != null) return PlayerFitting.Shift(curve.values, free, way, axis);
            }
            return curve.values;
        }

        private static AnimationCurve GunSpinCurve(string clip, float length)
        {
            var spin = GunSpins.FirstOrDefault(s => s.clip == clip);
            CombatClip attack = combat.FirstOrDefault(c => c.name == clip);
            if (attack != null && attack.spin.Length == 3) spin = (clip, attack.spin[0], attack.spin[1], (int)attack.spin[2]);
            if (spin.turns == 0) return AnimationCurve.Constant(0f, 1f, 0f);
            // Время у кривых импорта от 0 до 1. После целого числа оборотов сразу возвращаемся в 0,
            // иначе при переходе в другой клип пистолет открутился бы назад.
            var end = new Keyframe(spin.to / length, spin.turns, 0f, float.PositiveInfinity);
            return new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(spin.from / length, 0f), end, new Keyframe(spin.to / length + 0.0005f, 0f), new Keyframe(1f, 0f));
        }

        private static AnimationCurve SwordTiltCurve(string clip, float length)
        {
            CombatClip attack = combat.FirstOrDefault(c => c.name == clip);
            float[] keys = attack != null ? attack.tilt : SwordTilts.First(s => s.clip == clip).keys;
            if (keys.Length == 2) return AnimationCurve.Constant(0f, 1f, keys[1]);
            var curve = new AnimationCurve();
            for (int i = 0; i < keys.Length; i += 2) curve.AddKey(new Keyframe(keys[i] / length, keys[i + 1], 0f, 0f));
            curve.AddKey(new Keyframe(1f, keys[keys.Length - 1], 0f, 0f));
            return curve;
        }

        /// <summary>Покадровые значения, между кадрами прямые отрезки.</summary>
        private static AnimationCurve FrameCurve(float[] values)
        {
            int last = values.Length - 1;
            var keys = new Keyframe[values.Length];
            for (int i = 0; i <= last; i++)
            {
                float before = i > 0 ? (values[i] - values[i - 1]) * last : 0f, after = i < last ? (values[i + 1] - values[i]) * last : 0f;
                keys[i] = new Keyframe((float)i / last, values[i], before, after);
            }
            return new AnimationCurve(keys);
        }

        /// <summary>То же, но без кадров, которые и так лежат на прямой между соседями с точностью до slack.</summary>
        private static AnimationCurve SparseCurve(float[] values, float slack)
        {
            int last = values.Length - 1;
            var kept = new SortedSet<int> { 0, last };
            Split(0, last);
            int[] at = kept.ToArray();
            var keys = new Keyframe[at.Length];
            for (int i = 0; i < at.Length; i++)
            {
                float before = i > 0 ? (values[at[i]] - values[at[i - 1]]) * last / (at[i] - at[i - 1]) : 0f;
                float after = i < at.Length - 1 ? (values[at[i + 1]] - values[at[i]]) * last / (at[i + 1] - at[i]) : 0f;
                keys[i] = new Keyframe((float)at[i] / last, values[at[i]], before, after);
            }
            return new AnimationCurve(keys);

            void Split(int a, int b)
            {
                int worst = -1;
                float most = slack;
                for (int i = a + 1; i < b; i++)
                {
                    float off = Mathf.Abs(values[i] - Mathf.Lerp(values[a], values[b], (float)(i - a) / (b - a)));
                    if (off > most) (most, worst) = (off, i);
                }
                if (worst < 0) return;
                kept.Add(worst);
                Split(a, worst);
                Split(worst, b);
            }
        }

        private static void ImportWeapons()
        {
            Material dark = WeaponMaterial("Weapon_Dark", new Color(0.05f, 0.05f, 0.06f), 0.6f, 0.45f);
            Material steel = WeaponMaterial("Weapon_Steel", new Color(0.82f, 0.84f, 0.90f), 0.35f, 0.55f);
            Material accent = WeaponMaterial("Weapon_Accent", new Color(0.55f, 0.02f, 0.05f), 0.2f, 0.6f);
            foreach (string name in new[] { "Weapon_Gun", "Weapon_Sword" })
            {
                string path = WeaponsDir + "/" + name + ".fbx";
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                if (importer == null) throw new FileNotFoundException("Нет оружия", path);
                importer.animationType = ModelImporterAnimationType.None;
                importer.importAnimation = false;
                foreach (Material m in new[] { dark, steel, accent })
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), m);
                importer.SaveAndReimport();
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Mesh mesh = asset.GetComponentInChildren<MeshFilter>().sharedMesh;
                Log(name + " min=" + mesh.bounds.min.ToString("F3") + " max=" + mesh.bounds.max.ToString("F3") + " scale=" + asset.transform.localScale + " rot=" + asset.transform.eulerAngles);
            }
        }

        private static Material WeaponMaterial(string name, Color color, float metallic, float smoothness)
        {
            string path = WeaponsDir + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Musou/HD Lit")) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static AnimationClip LoadClip(string name)
        {
            AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(ClipPath(name)).OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (clip == null) throw new InvalidOperationException("Клип не импортировался: " + name);
            return clip;
        }

        private static AnimatorController BuildController()
        {
            // Существующий контроллер очищаем, а не удаляем: ссылки на него в префабах сохраняются.
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            while (controller.parameters.Length > 0) controller.RemoveParameter(0);
            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            foreach (ChildAnimatorState child in sm.states) sm.RemoveState(child.state);
            foreach (BlendTree old in AssetDatabase.LoadAllAssetsAtPath(ControllerPath).OfType<BlendTree>().ToArray())
                UnityEngine.Object.DestroyImmediate(old, true);

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            controller.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Landing", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Sliding", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Turning", AnimatorControllerParameterType.Bool);
            controller.AddParameter(new AnimatorControllerParameter { name = "StartRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            controller.AddParameter(new AnimatorControllerParameter { name = "RunRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f }); // темп бега на передачах
            controller.AddParameter("Bullet", AnimatorControllerParameterType.Float); // 0 — обычный бег, 1 — «Пуля»
            controller.AddParameter("AimX", AnimatorControllerParameterType.Float); // шаг в прицеле: вправо и вперёд
            controller.AddParameter("AimY", AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter { name = "AimRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            controller.AddParameter("GunSpin", AnimatorControllerParameterType.Float); // эти две ведут кривые клипов
            controller.AddParameter("SwordTilt", AnimatorControllerParameterType.Float);
            foreach (string curve in PlayerFitting.Curves) controller.AddParameter(curve, AnimatorControllerParameterType.Float);
            foreach (string curve in combat.SelectMany(c => c.curves).Select(c => c.name).Distinct()) // и эти тоже
                controller.AddParameter(curve, AnimatorControllerParameterType.Float);

            AnimatorState idle = sm.AddState("Idle", new Vector3(300, 0));
            idle.motion = LoadClip("Idle");
            sm.defaultState = idle;

            // Ходьбы в бою нет: с места сразу бег. Клип Walk лежит отдельно и ждёт базу.
            AnimatorState move = sm.AddState("Move", new Vector3(300, 100));
            // На «Пуле» тот же бег ложится на воздух. Левая и правая нога в обоих клипах касаются земли в одной доле цикла,
            // поэтому они смешиваются в одном состоянии без каши в ногах, и все переходы у них общие.
            var run = new BlendTree { name = "Move", blendParameter = "Bullet", blendType = BlendTreeType.Simple1D, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(run, controller);
            run.AddChild(LoadClip("Run"), 0f);
            run.AddChild(LoadClip("Run_Bullet"), 1f);
            move.motion = run;
            move.speedParameter = "RunRate";
            move.speedParameterActive = true;

            AnimatorState runStop = sm.AddState("Run_Stop", new Vector3(50, 50));
            runStop.motion = LoadClip("Run_Stop");
            AnimatorState runTurn = sm.AddState("Run_Turn", new Vector3(50, 120));
            runTurn.motion = LoadClip("Run_Turn");

            AnimatorState jumpStart = sm.AddState("Jump_Start", new Vector3(600, 0));
            jumpStart.motion = LoadClip("Jump_Start");
            jumpStart.speedParameter = "StartRate";
            jumpStart.speedParameterActive = true;
            AnimatorState jumpAir = sm.AddState("Jump_Air", new Vector3(850, 0));
            jumpAir.motion = LoadClip("Jump_Air");
            AnimatorState jumpFlip = sm.AddState("Jump_Flip", new Vector3(850, 100));
            jumpFlip.motion = LoadClip("Jump_Flip");
            AnimatorState jumpLand = sm.AddState("Jump_Land", new Vector3(600, 100));
            jumpLand.motion = LoadClip("Jump_Land");

            foreach (AnimatorState from in new[] { idle, move, jumpLand, runStop, runTurn })
                Link(from, jumpStart, 0.04f).AddCondition(AnimatorConditionMode.If, 0f, "Jump");
            foreach (AnimatorState from in new[] { idle, move, jumpLand, runStop, runTurn })
                Link(from, jumpAir, 0.25f).AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");

            // Остановка с бега: доигрывает до айдла сама, а если снова побежали, сразу отпускает.
            Link(move, runStop, 0.07f).AddCondition(AnimatorConditionMode.If, 0f, "Sliding");
            foreach (AnimatorState from in new[] { move, runStop })
                Link(from, runTurn, 0.05f).AddCondition(AnimatorConditionMode.If, 0f, "Turning");
            AnimatorStateTransition resume = Link(runStop, move, 0.12f);
            resume.AddCondition(AnimatorConditionMode.IfNot, 0f, "Sliding");
            resume.AddCondition(AnimatorConditionMode.Greater, 0.3f, "Speed");
            Link(runStop, idle, 0.10f, 1f - 0.10f / 1.05f);
            // Разворот кончается на 8,6 кадре бега из 28: оттуда бег и подхватывает шаг.
            AnimatorStateTransition away = Link(runTurn, move, 0.06f);
            away.AddCondition(AnimatorConditionMode.IfNot, 0f, "Turning");
            away.offset = 8.6f / 28f;

            Link(idle, move, 0.15f).AddCondition(AnimatorConditionMode.Greater, 0.3f, "Speed");
            Link(move, idle, 0.25f).AddCondition(AnimatorConditionMode.Less, 0.2f, "Speed");
            foreach (AnimatorState from in new[] { jumpStart, jumpAir })
                Link(from, jumpFlip, 0.06f).AddCondition(AnimatorConditionMode.If, 0f, "Landing");
            foreach (AnimatorState from in new[] { jumpStart, jumpAir, jumpFlip })
                Link(from, jumpLand, 0.05f).AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
            Link(jumpStart, jumpAir, 0.05f, 0.95f);
            Link(jumpLand, move, 0.18f, 0.08f).AddCondition(AnimatorConditionMode.Greater, 0.3f, "Speed");
            Link(jumpLand, idle, 0.08f, 0.92f);

            // Перекат включает PlayerDash. Roll приходит в позу бега, дальше код уводит в бег. Roll_Stop до 0,267 с совпадает с ним, потом занос и стойка.
            foreach (var (name, seconds, x) in new[] { ("Roll", 0.533f, 50f), ("Roll_Stop", 0.9f, 300f) })
            {
                AnimatorState roll = sm.AddState(name, new Vector3(x, -60));
                roll.motion = LoadClip(name);
                Link(roll, jumpStart, 0.04f).AddCondition(AnimatorConditionMode.If, 0f, "Jump");
                Link(roll, jumpAir, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");
                Link(roll, move, 0.12f).AddCondition(AnimatorConditionMode.Greater, 0.3f, "Speed");
                Link(roll, idle, 0.08f, 1f - 0.08f / seconds);
            }

            // Прицел включает PlayerCombat. Вход сам доигрывает в стойку, между стойкой и шагом переключает код. Выстрел Aim_Shot лежит в Combat.json.
            AnimatorState aimIn = sm.AddState("Aim_In", new Vector3(50, -130));
            aimIn.motion = LoadClip("Aim_In");
            AnimatorState aim = sm.AddState("Aim", new Vector3(300, -130));
            aim.motion = LoadClip("Aim");
            // Во всех четырёх шагах левая стопа касается земли в начале цикла, правая в середине: их можно смешивать.
            var steps = new BlendTree { name = "Aim_Walk", blendParameter = "AimX", blendParameterY = "AimY", blendType = BlendTreeType.SimpleDirectional2D, useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(steps, controller);
            steps.AddChild(LoadClip("Aim_F"), new Vector2(0f, 1f));
            steps.AddChild(LoadClip("Aim_B"), new Vector2(0f, -1f));
            steps.AddChild(LoadClip("Aim_L"), new Vector2(-1f, 0f));
            steps.AddChild(LoadClip("Aim_R"), new Vector2(1f, 0f));
            AnimatorState aimWalk = sm.AddState("Aim_Walk", new Vector3(550, -130));
            aimWalk.motion = steps;
            aimWalk.speedParameter = "AimRate";
            aimWalk.speedParameterActive = true;
            foreach (AnimatorState from in new[] { aimIn, aim, aimWalk })
            {
                Link(from, jumpStart, 0.04f).AddCondition(AnimatorConditionMode.If, 0f, "Jump");
                Link(from, jumpAir, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");
            }
            Link(aimIn, aim, 0.05f, 1f - 0.05f / 0.45f);

            // Удары включает PlayerCombat (CrossFadeInFixedTime по имени состояния).
            // Доигранный до конца удар сам возвращается в стойку.
            for (int i = 0; i < combat.Length; i++)
            {
                AnimatorState attack = sm.AddState(combat[i].name, new Vector3(300 + 250 * (i % 4), 250 + 70 * (i / 4)));
                attack.motion = LoadClip(combat[i].name);
                // Поза до самого конца клипа (hold равен seconds) значит, что дальше ведёт код: сам аниматор из неё не уходит.
                bool ends = !combat[i].loop && combat[i].hold < combat[i].seconds - 0.001f;
                if (combat[i].name == "Gun_1_Jump" || (combat[i].name.StartsWith("Air_") && combat[i].name != "Air_Nail_Land"))
                {
                    // Бьёт на лету: отрыв от земли её не прерывает. «Взмыв» начинается с земли, «Воздух 1» может от неё оттолкнуться,
                    // поэтому касание у ударов ловит код. Прицел в воздухе касание прерывает само.
                    if (combat[i].name.StartsWith("Air_Aim")) Link(attack, jumpLand, 0.05f).AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
                    if (ends || combat[i].name == "Gun_1_Jump") Link(attack, jumpAir, 0.05f, 1f - 0.05f / combat[i].seconds);
                    continue;
                }
                Link(attack, jumpStart, 0.04f).AddCondition(AnimatorConditionMode.If, 0f, "Jump");
                Link(attack, jumpAir, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");
                if (ends) Link(attack, idle, 0.05f, 1f - 0.05f / combat[i].seconds);
            }

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            Log("controller states=" + sm.states.Length);
            return controller;
        }

        private static AnimatorStateTransition Link(AnimatorState from, AnimatorState to, float seconds, float exitTime = -1f)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasFixedDuration = true;
            t.duration = seconds;
            t.hasExitTime = exitTime >= 0f;
            t.exitTime = Mathf.Max(exitTime, 0f);
            return t;
        }

        private static GameObject BuildPrefab(AnimatorController controller)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
            {
                // Готовый префаб не пересобираем: только добавляем то, чего в нём ещё нет.
                GameObject contents = PrefabUtility.LoadPrefabContents(PrefabPath);
                try
                {
                    bool dressed = Dress(contents);
                    bool armed = contents.GetComponent<PlayerWeapons>() != null, flying = contents.GetComponent<PlayerFlight>() != null;
                    if (!armed) Equip(contents);
                    if (!flying)
                    {
                        AddFlight(contents);
                        ResetMovement(contents.GetComponent<PlayerController>());
                    }
                    bool fits = contents.GetComponent<PlayerFit>() != null && contents.GetComponent<PlayerCreases>() != null && contents.GetComponent<PlayerHair>() != null;
                    if (contents.GetComponent<PlayerFit>() == null) contents.AddComponent<PlayerFit>();
                    if (contents.GetComponent<PlayerCreases>() == null) contents.AddComponent<PlayerCreases>();
                    if (contents.GetComponent<PlayerHair>() == null) contents.AddComponent<PlayerHair>();
                    bool kept = armed && flying && fits && !dressed;
                    if (!kept) PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
                    Log(kept ? "prefab kept" : "prefab updated");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
                return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            }

            var root = new GameObject("Player");
            try
            {
                var body = root.AddComponent<CharacterController>();
                body.height = 1.8f;
                body.radius = 0.28f;
                body.center = new Vector3(0f, 0.92f, 0f);
                body.skinWidth = 0.02f;
                body.stepOffset = 0.3f;
                root.AddComponent<PlayerController>();

                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(BodyPath));
                model.name = "Model";
                model.transform.SetParent(root.transform, false);
                var animator = model.GetComponent<Animator>();
                if (animator == null) animator = model.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                Equip(root);
                AddFlight(root);
                root.AddComponent<PlayerFit>();
                root.AddComponent<PlayerCreases>();
                root.AddComponent<PlayerHair>();
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Log("prefab created");
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [MenuItem("Musou/Player/Надеть модель на героиню")]
        private static void DressPrefab()
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                bool changed = Dress(contents);
                if (changed) PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
                Debug.Log("[Player] " + (changed ? "Модель сменилась на " : "Уже надета ") + BodyPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        /// <summary>
        /// Меняет модель в готовом префабе на BodyPath. Оружие берётся заново, по кистям новой модели, числа всех компонентов остаются.
        /// Модель должна стоять в T-позе, лицом вперёд, стопами на полу. Возвращает false, если она уже та.
        /// </summary>
        private static bool Dress(GameObject root)
        {
            var old = root.GetComponentInChildren<Animator>(true);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(BodyPath);
            if (asset == null) throw new FileNotFoundException("Нет модели", BodyPath);
            if (PrefabUtility.GetCorrespondingObjectFromOriginalSource(old.gameObject) == asset) return false;

            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, root.transform);
            model.name = old.name;
            model.transform.SetSiblingIndex(old.transform.GetSiblingIndex());
            var animator = model.GetComponent<Animator>();
            if (animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
                throw new InvalidOperationException("У " + BodyPath + " нет Humanoid-аватара");
            animator.runtimeAnimatorController = old.runtimeAnimatorController;
            animator.applyRootMotion = old.applyRootMotion;
            animator.updateMode = old.updateMode;
            animator.cullingMode = old.cullingMode;
            UnityEngine.Object.DestroyImmediate(old.gameObject); // вместе с оружием в его руках

            if (root.GetComponent<PlayerWeapons>() != null) Equip(root);
            var flight = root.GetComponent<PlayerFlight>();
            if (flight != null) Point(flight, model.transform);
            return true;
        }

        private static void AddFlight(GameObject root) => Point(root.AddComponent<PlayerFlight>(), root.GetComponentInChildren<Animator>().transform);

        private static void Point(PlayerFlight component, Transform model)
        {
            var flight = new SerializedObject(component);
            flight.FindProperty("model").objectReferenceValue = model;
            flight.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Вкладывает блокаут-оружие в кисти. Хват считаем по T-позе аватара: сама модель может стоять с чуть опущенными кистями.</summary>
        private static void Equip(GameObject root)
        {
            var animator = root.GetComponentInChildren<Animator>();
            Transform sword = Attach("Weapon_Sword", animator, true), gun = Attach("Weapon_Gun", animator, false);

            var hands = root.GetComponent<PlayerWeapons>();
            var weapons = new SerializedObject(hands != null ? hands : root.AddComponent<PlayerWeapons>());
            weapons.FindProperty("gun").objectReferenceValue = gun;
            weapons.FindProperty("sword").objectReferenceValue = sword;
            weapons.ApplyModifiedPropertiesWithoutUndo();
        }

        // Середина хвата от кисти в T-позе, лицом к +Z, ладони вниз: вдоль пальцев, вниз из ладони, к большому пальцу.
        private static readonly Vector3 SwordGrip = new Vector3(-0.086f, -0.032f, 0.006f), GunGrip = new Vector3(0.084f, -0.030f, 0.003f);
        private const float Palm = 0.0955f; // от запястья X Bot до костяшки среднего пальца

        // Базовый хват катаны по диагонали ладони. Дальше угол в каждом клипе меняет кривая SwordTilt.
        private static readonly Quaternion Diagonal = Quaternion.AngleAxis(35f, Vector3.Cross(Vector3.forward, Vector3.left));

        /// <summary>Кость кисти, место хвата и поворот оружия в её осях. Хват снят с ладони X Bot, у длинной ладони он настолько же дальше от запястья.</summary>
        internal static (Transform hand, Vector3 at, Quaternion turn) Grip(Animator animator, bool sword)
        {
            HumanDescription body = animator.avatar.humanDescription;
            string bone = body.human.First(b => b.humanName == (sword ? "LeftHand" : "RightHand")).boneName;
            Transform hand = animator.GetComponentsInChildren<Transform>().First(t => t.name == bone);
            Quaternion flat = Quaternion.identity; // поворот кисти в T-позе аватара: сама модель может стоять чуть иначе
            for (Transform t = hand; t != animator.transform; t = t.parent) flat = body.skeleton.First(b => b.name == t.name).rotation * flat;

            Transform knuckle = animator.GetBoneTransform(sword ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            Vector3 at = sword ? SwordGrip : GunGrip;
            if (knuckle != null) at.x *= Vector3.Distance(hand.position, knuckle.position) / Palm;
            Quaternion turn = sword ? Quaternion.LookRotation(Diagonal * Vector3.forward, -(Diagonal * Vector3.left)) : Quaternion.LookRotation(Vector3.right, Vector3.forward);
            return (hand, Quaternion.Inverse(flat) * at, Quaternion.Inverse(flat) * turn);
        }

        private static Transform Attach(string name, Animator animator, bool sword)
        {
            (Transform hand, Vector3 at, Quaternion turn) = Grip(animator, sword);
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(WeaponsDir + "/" + name + ".fbx");
            var weapon = (GameObject)PrefabUtility.InstantiatePrefab(asset, hand);
            weapon.name = name;
            weapon.transform.SetLocalPositionAndRotation(at, turn);
            return weapon.transform;
        }

        /// <summary>Возвращает параметры движения к значениям по умолчанию из PlayerController.cs.</summary>
        private static void ResetMovement(PlayerController player)
        {
            var probe = new GameObject("Defaults") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var defaults = new SerializedObject(probe.AddComponent<PlayerController>());
                var target = new SerializedObject(player);
                foreach (string field in new[] { "runSpeed", "acceleration", "airAcceleration", "turnSpeed", "jumpHeight", "gravity", "jumpWindup", "runWindupRate", "coyoteTime" })
                    target.FindProperty(field).floatValue = defaults.FindProperty(field).floatValue;
                target.ApplyModifiedPropertiesWithoutUndo();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probe);
            }
        }

        private static void BuildTestScene(GameObject prefab)
        {
            if (File.Exists(TestScenePath))
            {
                Log("scene kept");
                return;
            }
            if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
            // Копия OutdoorsScene: те же солнце, небо и экспозиция HDRP. Сама OutdoorsScene не меняется.
            if (!AssetDatabase.CopyAsset(SourceScenePath, TestScenePath))
                throw new InvalidOperationException("Не удалось скопировать " + SourceScenePath);

            Scene scene = EditorSceneManager.OpenScene(TestScenePath, OpenSceneMode.Additive);
            try
            {
                if (!AssetDatabase.IsValidFolder(TestDir)) AssetDatabase.CreateFolder("Assets/Scenes", "PlayerTest");
                Material grid = GridMaterial("TestGrid", new Color(0.30f, 0.29f, 0.35f), 30f); // клетка 1 м при полу 60 м
                Material ground = GridMaterial("TestBlock", new Color(0.42f, 0.36f, 0.50f), 1f);

                Block(scene, grid, "Ground", new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f));
                Block(scene, ground, "Step_0.5m", new Vector3(3f, 0.25f, 5f), new Vector3(3f, 0.5f, 3f));
                Block(scene, ground, "Step_1.2m", new Vector3(6.5f, 0.6f, 5f), new Vector3(3f, 1.2f, 3f));

                var player = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Camera camera = scene.GetRootGameObjects().Select(g => g.GetComponentInChildren<Camera>()).FirstOrDefault(c => c != null);
                if (camera == null) throw new InvalidOperationException("В сцене нет камеры");
                camera.gameObject.AddComponent<ThirdPersonCamera>().Target = player.transform;
                camera.transform.SetPositionAndRotation(new Vector3(1.3f, 1.7f, 3.7f), Quaternion.Euler(8f, 200f, 0f));
                Light sun = scene.GetRootGameObjects().Select(g => g.GetComponent<Light>()).FirstOrDefault(l => l != null);
                if (sun != null) sun.transform.rotation = Quaternion.Euler(42f, 215f, 0f); // светит персонажу в лицо
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Log("scene created");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Material GridMaterial(string name, Color color, float tiling)
        {
            string texturePath = TestDir + "/Checker.png";
            if (!File.Exists(texturePath))
            {
                var pixels = new Texture2D(64, 64, TextureFormat.RGB24, false);
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++)
                        pixels.SetPixel(x, y, (x < 32) == (y < 32) ? Color.white : new Color(0.72f, 0.72f, 0.72f));
                File.WriteAllBytes(texturePath, pixels.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(pixels);
                AssetDatabase.ImportAsset(texturePath);
            }
            var material = new Material(Shader.Find("Musou/HD Lit")) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.25f);
            material.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            material.SetTextureScale("_BaseColorMap", new Vector2(tiling, tiling));
            AssetDatabase.CreateAsset(material, TestDir + "/" + name + ".mat");
            return material;
        }

        private static void Block(Scene scene, Material material, string name, Vector3 position, Vector3 size)
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(block, scene);
            block.name = name;
            block.transform.position = position;
            block.transform.localScale = size;
            block.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
