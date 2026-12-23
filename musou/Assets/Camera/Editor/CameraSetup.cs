using System;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou.EditorTools
{
    /// <summary>
    /// Собирает префаб камеры на Cinemachine и ставит его в сцены вместо ThirdPersonCamera.
    /// Один раз запускается сам (пока рядом лежит setup.pending.txt), дальше только из меню Musou/Camera.
    /// Меню готовый префаб не меняет: цифры крутить в нём самом.
    /// </summary>
    public static class CameraSetup
    {
        private const string Root = "Assets/Camera";
        private const string PrefabPath = Root + "/PlayerCamera.prefab";
        private const string PlayerPrefabPath = "Assets/Characters/Player/Player.prefab";
        private const string PendingPath = Root + "/Editor/setup.pending.txt";
        private const string LogPath = "Logs/CameraSetup.log";
        private const string PlayerTag = "Player";

        private static readonly string[] Scenes = { "Assets/Scenes/BasaltBlockout.unity", "Assets/Scenes/PlayerTest.unity" };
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
            Run(() =>
            {
                UpgradePrefab();
                foreach (string path in Scenes) InstallInto(path);
            });
        }

        [MenuItem("Musou/Camera/Поставить камеру в открытую сцену")]
        private static void InstallIntoActiveScene()
        {
            Run(() =>
            {
                Scene scene = SceneManager.GetActiveScene();
                if (Install(scene)) EditorSceneManager.MarkSceneDirty(scene);
            });
        }

        [MenuItem("Musou/Camera/Поставить камеру в открытую сцену", true)]
        private static bool CanInstall() => !EditorApplication.isPlayingOrWillChangePlaymode;

        private static void Run(Action action)
        {
            Report.Clear();
            try
            {
                TagPlayer();
                action();
                AssetDatabase.SaveAssets();
                Log("OK");
                Debug.Log("[Camera] Готово: " + PrefabPath);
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

        /// <summary>По этому тегу камера не считает препятствием саму героиню.</summary>
        private static void TagPlayer()
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                if (contents.CompareTag(PlayerTag))
                {
                    Log("player tag kept");
                    return;
                }
                contents.tag = PlayerTag;
                PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
                Log("player tag set");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static GameObject LoadOrBuildPrefab()
        {
            var ready = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (ready != null) return ready;

            var root = new GameObject("PlayerCamera");
            try
            {
                Transform pivot = new GameObject("Pivot").transform;
                pivot.SetParent(root.transform, false);
                var view = new GameObject("CM_Base");
                view.transform.SetParent(root.transform, false);

                var camera = view.AddComponent<CinemachineCamera>();
                camera.Follow = pivot;
                // Кадр как у прежней камеры в BasaltBlockout.
                LensSettings lens = LensSettings.Default;
                lens.FieldOfView = 52f;
                lens.NearClipPlane = 0.1f;
                lens.FarClipPlane = 2000f;
                camera.Lens = lens;

                var follow = view.AddComponent<CinemachineThirdPersonFollow>();
                Frame(follow);
                CinemachineThirdPersonFollow.ObstacleSettings obstacles = follow.AvoidObstacles;
                obstacles.Enabled = true;
                obstacles.CollisionFilter = 1; // слой Default
                obstacles.IgnoreTag = PlayerTag;
                obstacles.CameraRadius = 0.2f;
                obstacles.DampingIntoCollision = 0.05f;
                obstacles.DampingFromCollision = 0.6f;
                follow.AvoidObstacles = obstacles;
                AddReactions(view);

                var rig = new SerializedObject(root.AddComponent<PlayerCamera>());
                rig.FindProperty("pivot").objectReferenceValue = pivot;
                rig.ApplyModifiedPropertiesWithoutUndo();

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Log("prefab created");
                return prefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>Базовый кадр: из-за правого плеча.</summary>
        private static void Frame(CinemachineThirdPersonFollow follow)
        {
            follow.ShoulderOffset = new Vector3(0.65f, 0f, 0f);
            follow.VerticalArmLength = 0f;
            follow.CameraSide = 1f; // 1 — правое плечо, 0 — левое
            follow.CameraDistance = 4.2f;
            // Вбок, по высоте, вглубь: секунды, за которые камера догоняет.
            follow.Damping = new Vector3(0.12f, 0.2f, 0.2f);
        }

        /// <summary>Чего не хватает, то и добавляет. Уже стоящие реакции и их цифры не трогает.</summary>
        private static void AddReactions(GameObject view)
        {
            if (view.GetComponent<RunCameraReaction>() == null) view.AddComponent<RunCameraReaction>();
            if (view.GetComponent<GearCameraReaction>() == null) view.AddComponent<GearCameraReaction>();
            if (view.GetComponent<JumpCameraReaction>() == null) view.AddComponent<JumpCameraReaction>();
            if (view.GetComponent<StrikeCameraReaction>() == null) view.AddComponent<StrikeCameraReaction>();
            if (view.GetComponent<DashCameraReaction>() == null) view.AddComponent<DashCameraReaction>();
            if (view.GetComponent<AimCameraReaction>() == null) view.AddComponent<AimCameraReaction>();
            if (view.GetComponent<CameraReactions>() == null) view.AddComponent<CameraReactions>();
        }

        /// <summary>Добавляет в готовый префаб недостающие реакции. Кадр и настройки не трогает.</summary>
        private static void UpgradePrefab()
        {
            LoadOrBuildPrefab();
            GameObject contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var follow = contents.GetComponentInChildren<CinemachineThirdPersonFollow>();
                AddReactions(follow.gameObject);
                PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
                Log("prefab reactions=" + follow.GetComponents<ICameraReaction>().Length + " extension=" + (follow.GetComponent<CameraReactions>() != null));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static void InstallInto(string path)
        {
            if (!File.Exists(path))
            {
                Log(path + ": нет такой сцены");
                return;
            }
            Scene scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                bool hadEdits = scene.isDirty;
                if (!Install(scene)) return;
                EditorSceneManager.MarkSceneDirty(scene);
                // Чужие несохранённые правки сами не сохраняем: это решает автор.
                if (hadEdits) Log(path + ": в сцене были несохранённые правки, сохраните её сами (Ctrl+S)");
                else Log(path + ": saved=" + EditorSceneManager.SaveScene(scene));
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <returns>false — камера в сцене уже стоит, ничего не менялось.</returns>
        private static bool Install(Scene scene)
        {
            GameObject prefab = LoadOrBuildPrefab();
            GameObject[] roots = scene.GetRootGameObjects();
            if (roots.Any(g => g.GetComponentInChildren<PlayerCamera>() != null))
            {
                Log(scene.name + ": rig kept");
                return false;
            }

            Camera[] cameras = roots.SelectMany(g => g.GetComponentsInChildren<Camera>(true)).ToArray();
            Camera camera = cameras.FirstOrDefault(c => c.CompareTag("MainCamera")) ?? cameras.FirstOrDefault();
            if (camera == null) throw new InvalidOperationException(scene.name + ": в сцене нет камеры");
            PlayerController player = roots.Select(g => g.GetComponentInChildren<PlayerController>()).FirstOrDefault(p => p != null);
            if (player == null) throw new InvalidOperationException(scene.name + ": в сцене нет игрока");

            foreach (ThirdPersonCamera old in camera.GetComponents<ThirdPersonCamera>())
                UnityEngine.Object.DestroyImmediate(old);

            var brain = camera.GetComponent<CinemachineBrain>();
            if (brain == null)
            {
                brain = camera.gameObject.AddComponent<CinemachineBrain>();
                // Героиню двигает Update, поэтому камера всегда обновляется после него, в LateUpdate.
                brain.UpdateMethod = CinemachineBrain.UpdateMethods.LateUpdate;
                brain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;
                brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.4f);
            }

            var rig = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).GetComponent<PlayerCamera>();
            var link = new SerializedObject(rig);
            link.FindProperty("player").objectReferenceValue = player;
            link.ApplyModifiedPropertiesWithoutUndo();
            rig.Snap(); // чтобы в редакторе Game показывал кадр из-за спины, а не ноль сцены
            PrefabUtility.RecordPrefabInstancePropertyModifications(rig.Pivot);
            Log(scene.name + ": rig installed, player at " + player.transform.position);
            return true;
        }
    }
}
