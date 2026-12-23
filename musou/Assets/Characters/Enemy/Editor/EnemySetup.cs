using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Собирает врага-плейсхолдер (Y Bot) из FBX: Humanoid-аватар, клипы, Animator Controller и префаб.
    /// Один раз запускается сам (пока рядом лежит setup.pending.txt), дальше только из меню Musou/Enemy.
    /// </summary>
    public static class EnemySetup
    {
        private const string Root = "Assets/Characters/Enemy";
        private const string ModelPath = Root + "/Model/YBot.fbx";
        private const string AnimationsDir = Root + "/Animations";
        private const string ControllerPath = Root + "/Enemy.controller";
        private const string PrefabPath = Root + "/Enemy.prefab";
        private const string PendingPath = Root + "/Editor/setup.pending.txt";
        private const string LogPath = "Logs/EnemySetup.log";

        // Действие это состояние аниматора. Клипы: Enemy_Run, Enemy_Run_2, Enemy_Run_3 и так далее.
        // Новый вариант: положить клип в Animations и увеличить число. Длина и момент удара как у первого клипа действия,
        // бег с тем же шагом 2.05 м/с, а Fall_N кончается той позой, с которой начинается GetUp_N.
        private static readonly (string name, bool loop, int clips)[] Actions =
        {
            ("Idle", true, 3), ("Run", true, 4), ("Attack", false, 3), ("Death", false, 3),
            ("Hit", false, 3), ("Air", true, 3), ("Fall", false, 3), ("GetUp", false, 3),
            ("Spawn_Ground", false, 3), ("Spawn_Wall", false, 3),
        };

        // Какие действия делят один номер варианта. Полёт, падение и подъём обязаны быть из одного набора.
        private static readonly (string parameter, string[] states)[] Kinds =
        {
            ("AttackKind", new[] { "Attack" }), ("HitKind", new[] { "Hit" }), ("DeathKind", new[] { "Death" }),
            ("TumbleKind", new[] { "Air", "Fall", "GetUp" }), ("SpawnKind", new[] { "Spawn_Ground", "Spawn_Wall" }),
        };
        private static readonly string[] Gaits = { "Idle", "Run" };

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
            BuildAll();
        }

        [MenuItem("Musou/Enemy/Пересобрать импорт и Animator")]
        private static void BuildAll()
        {
            Report.Clear();
            try
            {
                Avatar avatar = ImportModel();
                foreach (var action in Actions)
                    for (int i = 0; i < action.clips; i++) ImportClip(ClipName(action.name, i), action.loop, avatar);
                AnimatorController controller = BuildController();
                BuildPrefab(controller);
                AssetDatabase.SaveAssets();
                Log("OK");
                Debug.Log("[Enemy] Готово: " + PrefabPath);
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

        private static void Log(string line) => Report.AppendLine(line);

        private static Avatar ImportModel()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer == null) throw new FileNotFoundException("Нет модели", ModelPath);
            // Переимпорт модели тянет за собой все клипы, поэтому без нужды его не делаем.
            if (importer.animationType != ModelImporterAnimationType.Human || importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel || importer.importAnimation)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.SaveAndReimport();
            }

            Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
                throw new InvalidOperationException("Unity не собрал Humanoid-аватар для " + ModelPath);
            Log("avatar " + avatar.name + " human=" + avatar.isHuman + " valid=" + avatar.isValid);
            return avatar;
        }

        private static string ClipName(string action, int index) => index == 0 ? action : action + "_" + (index + 1);
        private static int ClipCount(string action) => Actions.First(a => a.name == action).clips;
        private static string ClipPath(string name) => AnimationsDir + "/Enemy_" + name + ".fbx";

        private static void ImportClip(string name, bool loop, Avatar avatar)
        {
            string path = ClipPath(name);
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (importer == null) throw new FileNotFoundException("Нет клипа", path);
            ModelImporterClipAnimation[] clips = importer.clipAnimations.Length == 1 ? importer.clipAnimations : importer.defaultClipAnimations;
            if (clips.Length != 1) throw new InvalidOperationException(path + ": ожидался 1 клип, найдено " + clips.Length);
            ModelImporterClipAnimation clip = clips[0];
            bool ready = importer.animationType == ModelImporterAnimationType.Human && importer.sourceAvatar == avatar && importer.clipAnimations.Length == 1
                && clip.name == name && clip.loopTime == loop && clip.lockRootRotation && clip.lockRootHeightY && clip.lockRootPositionXZ;
            if (!ready)
            {
                importer.preserveHierarchy = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = true;
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                importer.sourceAvatar = avatar;
                importer.animationCompression = ModelImporterAnimationCompression.Optimal;
                importer.animationRotationError = 0.1f;
                importer.animationPositionError = 0.1f;
                clip.name = name;
                clip.loopTime = loop;
                // Клипы сделаны на месте: качание и падение таза остаются в позе, врага двигает код.
                clip.lockRootRotation = true;
                clip.lockRootHeightY = true;
                clip.lockRootPositionXZ = true;
                clip.keepOriginalOrientation = true;
                clip.keepOriginalPositionY = true;
                clip.keepOriginalPositionXZ = true;
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }

            AnimationClip result = LoadClip(name);
            Log("clip " + name + " length=" + result.length.ToString("F3") + " loop=" + result.isLooping + " human=" + result.humanMotion);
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
            foreach (AnimatorStateTransition old in sm.anyStateTransitions) sm.RemoveAnyStateTransition(old);
            foreach (ChildAnimatorState child in sm.states) sm.RemoveState(child.state);
            foreach (BlendTree old in AssetDatabase.LoadAllAssetsAtPath(ControllerPath).OfType<BlendTree>().ToArray())
                UnityEngine.Object.DestroyImmediate(old, true);

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            // Airborne: подбросили или снесли. Снять в тот кадр, когда высота врага дошла до нуля.
            controller.AddParameter("Airborne", AnimatorControllerParameterType.Bool);
            // Dead: стоя играет Death, а если он в воздухе или лежит, то после падения просто не встаёт.
            controller.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            // Темп клипов под симуляцию: RunRate = скорость врага / 2.05, AttackRate = 1.5 / длительность замаха.
            controller.AddParameter(new AnimatorControllerParameter { name = "RunRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            controller.AddParameter(new AnimatorControllerParameter { name = "AttackRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

            // Темп появления: у каждого врага чуть свой (0.85-1.25), чтобы толпа не лезла строем.
            controller.AddParameter(new AnimatorControllerParameter { name = "SpawnRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

            // Варианты клипов. Все нули это первый клип каждого действия. Эти параметры ведёт EnemyVariety.
            foreach (var kind in Kinds) controller.AddParameter(kind.parameter, AnimatorControllerParameterType.Float);
            foreach (string gait in Gaits)
            {
                controller.AddParameter(gait + "X", AnimatorControllerParameterType.Float);
                controller.AddParameter(gait + "Y", AnimatorControllerParameterType.Float);
            }
            controller.AddParameter("Varied", AnimatorControllerParameterType.Bool);

            AnimatorState idle = sm.AddState("Idle", new Vector3(300, 100));
            idle.motion = Variants(controller, "Idle");
            sm.defaultState = idle;
            AnimatorState run = sm.AddState("Run", new Vector3(300, 200));
            run.motion = Variants(controller, "Run");
            run.speedParameterActive = true;
            run.speedParameter = "RunRate";
            AnimatorState attack = sm.AddState("Attack", new Vector3(580, 150));
            attack.motion = Variants(controller, "Attack");
            attack.speedParameterActive = true;
            attack.speedParameter = "AttackRate";
            AnimatorState death = sm.AddState("Death", new Vector3(580, 0));
            death.motion = Variants(controller, "Death");
            AnimatorState hit = sm.AddState("Hit", new Vector3(580, 300));
            hit.motion = Variants(controller, "Hit");
            AnimatorState air = sm.AddState("Air", new Vector3(20, 420));
            air.motion = Variants(controller, "Air");
            AnimatorState fall = sm.AddState("Fall", new Vector3(300, 420));
            fall.motion = Variants(controller, "Fall");
            AnimatorState getUp = sm.AddState("GetUp", new Vector3(580, 420));
            getUp.motion = Variants(controller, "GetUp");

            // Подбросить можно из любого состояния. Проверяется раньше остальных переходов.
            AnimatorStateTransition launch = sm.AddAnyStateTransition(air);
            launch.hasExitTime = false;
            launch.hasFixedDuration = true;
            launch.duration = 0.08f;
            launch.canTransitionToSelf = false;
            launch.AddCondition(AnimatorConditionMode.If, 0f, "Airborne");

            foreach (AnimatorState from in new[] { idle, run, attack, hit })
                Link(from, death, 0.08f).AddCondition(AnimatorConditionMode.If, 0f, "Dead");
            // Вздрагивание начинается заново от каждого удара.
            foreach (AnimatorState from in new[] { idle, run, attack, hit })
                Link(from, hit, 0.03f).AddCondition(AnimatorConditionMode.If, 0f, "Hit");

            Link(idle, run, 0.25f).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            Link(run, idle, 0.35f).AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
            Link(idle, attack, 0.15f).AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            Link(run, attack, 0.2f).AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            Link(attack, run, 0.35f, 0.86f).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            Link(attack, idle, 0.25f, 0.92f);
            Link(hit, run, 0.25f, 0.6f).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            Link(hit, idle, 0.2f, 0.78f);

            // В воздухе удар встряхивает позу, лежачего подбивает от пола, встающего роняет обратно.
            AnimatorStateTransition juggle = Link(air, air, 0.06f);
            juggle.offset = 0.45f;
            juggle.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
            Link(air, fall, 0.04f).AddCondition(AnimatorConditionMode.IfNot, 0f, "Airborne");
            Link(fall, fall, 0.04f).AddCondition(AnimatorConditionMode.If, 0f, "Hit");
            Link(getUp, fall, 0.1f).AddCondition(AnimatorConditionMode.If, 0f, "Hit");
            Link(getUp, fall, 0.12f).AddCondition(AnimatorConditionMode.If, 0f, "Dead");
            Link(fall, getUp, 0.1f, 1f).AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
            Link(getUp, run, 0.3f, 0.93f).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            Link(getUp, idle, 0.2f, 0.95f);

            // Появление включает код: animator.Play("Spawn_Ground") или animator.Play("Spawn_Wall").
            // Земля: корень на полу. Стена: корень в 1 м перед стеной, лицом от неё.
            for (int i = 0; i < 2; i++)
            {
                AnimatorState spawn = sm.AddState(i == 0 ? "Spawn_Ground" : "Spawn_Wall", new Vector3(20, i == 0 ? 200 : 280));
                spawn.motion = Variants(controller, spawn.name);
                spawn.speedParameterActive = true;
                spawn.speedParameter = "SpawnRate";
                // Удар вышибает недолезшего наружу, на спину.
                Link(spawn, fall, 0.1f).AddCondition(AnimatorConditionMode.If, 0f, "Hit");
                Link(spawn, fall, 0.1f).AddCondition(AnimatorConditionMode.If, 0f, "Dead");
                Link(spawn, run, 0.3f, 0.93f).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
                Link(spawn, idle, 0.2f, 0.95f);
            }

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            Log("controller states=" + sm.states.Length);
            return controller;
        }

        /// <summary>
        /// Дерево из всех клипов действия, за каждым его зеркальная копия.
        /// Разовые действия: целое число в параметре включает ровно один клип.
        /// Айдл и бег: первый клип в центре, остальные по кругу, поэтому от центра к любому можно идти плавно и без примеси соседей.
        /// </summary>
        private static BlendTree Variants(AnimatorController controller, string action)
        {
            bool gait = Gaits.Contains(action);
            int kinds = ClipCount(action) * 2;
            var tree = new BlendTree { name = action, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(tree, controller);
            tree.blendType = gait ? BlendTreeType.SimpleDirectional2D : BlendTreeType.Simple1D;
            tree.useAutomaticThresholds = false;
            tree.blendParameter = gait ? action + "X" : Kinds.First(k => k.states.Contains(action)).parameter;
            if (gait) tree.blendParameterY = action + "Y";
            var children = new ChildMotion[kinds];
            for (int i = 0; i < kinds; i++)
            {
                bool mirror = i % 2 == 1;
                children[i] = new ChildMotion
                {
                    motion = LoadClip(ClipName(action, i / 2)), timeScale = 1f, mirror = mirror, threshold = i,
                    // Зеркальный бег сдвинут на полцикла: у всех вариантов левая нога касается земли в один момент.
                    cycleOffset = mirror && gait ? 0.5f : 0f,
                    position = gait && i > 0 ? EnemyVariety.Direction(i, kinds) : Vector2.zero,
                    directBlendParameter = tree.blendParameter,
                };
            }
            tree.children = children;
            EditorUtility.SetDirty(tree);
            return tree;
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

        private static void BuildPrefab(AnimatorController controller)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
            {
                Log("prefab kept"); // ручные правки префаба не трогаем
                WriteVariety();
                return;
            }

            var root = new GameObject("Enemy");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
                model.name = "Model";
                model.transform.SetParent(root.transform, false);
                var animator = model.GetComponent<Animator>();
                if (animator == null) animator = model.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Log("prefab created");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
            WriteVariety();
        }

        /// <summary>Ставит на префаб EnemyVariety и записывает в него, сколько у чего вариантов. Остальное в префабе не меняется.</summary>
        private static void WriteVariety()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var variety = root.GetComponent<EnemyVariety>();
                if (variety == null) variety = root.AddComponent<EnemyVariety>();
                var data = new SerializedObject(variety);
                SerializedProperty actions = data.FindProperty("actions");
                actions.arraySize = Kinds.Length;
                for (int i = 0; i < Kinds.Length; i++)
                {
                    SerializedProperty action = actions.GetArrayElementAtIndex(i);
                    int[] counts = Kinds[i].states.Select(ClipCount).Distinct().ToArray();
                    if (counts.Length != 1) throw new InvalidOperationException(Kinds[i].parameter + ": у связанных действий разное число клипов");
                    action.FindPropertyRelative("parameter").stringValue = Kinds[i].parameter;
                    action.FindPropertyRelative("kinds").intValue = counts[0] * 2;
                    SerializedProperty states = action.FindPropertyRelative("states");
                    states.arraySize = Kinds[i].states.Length;
                    for (int s = 0; s < states.arraySize; s++) states.GetArrayElementAtIndex(s).stringValue = Kinds[i].states[s];
                }
                SerializedProperty gaits = data.FindProperty("gaits");
                gaits.arraySize = Gaits.Length;
                for (int i = 0; i < Gaits.Length; i++)
                {
                    SerializedProperty gait = gaits.GetArrayElementAtIndex(i);
                    gait.FindPropertyRelative("x").stringValue = Gaits[i] + "X";
                    gait.FindPropertyRelative("y").stringValue = Gaits[i] + "Y";
                    gait.FindPropertyRelative("kinds").intValue = ClipCount(Gaits[i]) * 2;
                }
                if (data.ApplyModifiedPropertiesWithoutUndo()) PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Log("variety written");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
