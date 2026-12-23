using UnityEditor;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Инспектор ветра скорости: показывает эффект в окне Game без запуска игры. Во время игры те же кнопки работают поверх бега.
    /// </summary>
    [CustomEditor(typeof(SpeedLinesLook))]
    public sealed class SpeedLinesLookEditor : Editor
    {
        private SpeedLinesRig rig;
        private float power, burst, turn, clock;
        private double last;

        [MenuItem("Musou/Speed/Настройки ветра")]
        private static void Open() => Selection.activeObject = AssetDatabase.LoadAssetAtPath<SpeedLinesLook>(SpeedLinesShots.LookPath);

        private void OnEnable()
        {
            last = EditorApplication.timeSinceStartup;
            EditorApplication.update += Step;
            AssemblyReloadEvents.beforeAssemblyReload += Close;
            EditorApplication.playModeStateChanged += OnPlay;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Step;
            AssemblyReloadEvents.beforeAssemblyReload -= Close;
            EditorApplication.playModeStateChanged -= OnPlay;
            SpeedLinesFx.Preview = 0f;
            Close();
        }

        private void OnPlay(PlayModeStateChange change)
        {
            power = burst = 0f;
            Close();
        }

        private void Close()
        {
            if (rig == null) return;
            rig.Dispose();
            rig = null;
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        public override void OnInspectorGUI()
        {
            EditorGUILayout.LabelField("Предпросмотр в окне Game", EditorStyles.boldLabel);
            power = EditorGUILayout.Slider("Сила", power, 0f, 1f);
            if (!EditorApplication.isPlaying) turn = EditorGUILayout.Slider(new GUIContent("Бежит в сторону", "Градусы от взгляда камеры"), turn, -180f, 180f);
            if (GUILayout.Button("Порыв"))
            {
                burst = 1f;
                SpeedLinesFx.Burst(1f);
            }
            EditorGUILayout.Space();
            DrawDefaultInspector();
        }

        private void Step()
        {
            float dt = Mathf.Min((float)(EditorApplication.timeSinceStartup - last), 0.1f);
            last = EditorApplication.timeSinceStartup;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SpeedLinesFx.Preview = power;
                return;
            }

            var look = (SpeedLinesLook)target;
            burst = Mathf.MoveTowards(burst, 0f, dt / Mathf.Max(look.burstTime, 0.01f));
            if (power <= 0f && burst <= 0f)
            {
                Close();
                return;
            }
            Camera view = Camera.main;
            if (view == null || look.shader == null) return;
            rig ??= new SpeedLinesRig(look);
            var hero = FindFirstObjectByType<PlayerController>();
            Vector3 ahead = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
            float flash = Mathf.SmoothStep(0f, 1f, burst);
            clock = Mathf.Repeat(clock + dt * SpeedLinesRig.Flow(look, power, flash), 5000f);
            rig.Set(view, hero != null ? hero.transform.position : view.transform.position + ahead * 4f - Vector3.up, Quaternion.Euler(0f, turn, 0f) * ahead,
                Mathf.Max(power, flash * 0.8f) * look.amount, flash * look.amount, clock);
            EditorApplication.QueuePlayerLoopUpdate();
        }
    }
}
