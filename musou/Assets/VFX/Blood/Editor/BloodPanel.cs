using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>Пускает кровь прямо в окне Scene, без запуска игры.</summary>
    [InitializeOnLoad]
    public static class BloodPreview
    {
        private static BloodSystem system;
        private static BloodBook book;
        private static double last;

        static BloodPreview()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Close;
            EditorApplication.playModeStateChanged += _ => Close();
            EditorApplication.quitting += Close;
        }

        public static BloodBook Book => book != null ? book : book = AssetDatabase.LoadAssetAtPath<BloodBook>(BloodSetup.BookPath);

        public static void Play(BloodEffect effect)
        {
            if (Application.isPlaying)
            {
                var hero = Object.FindFirstObjectByType<PlayerController>();
                Vector3 way = hero != null ? hero.transform.forward : Vector3.forward;
                BloodFx.Play(effect, (hero != null ? hero.transform.position : Vector3.zero) + way * 1.8f + Vector3.up * 1.1f, way);
                return;
            }
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null || Book == null) return;
            Vector3 forward = view.camera.transform.forward;
            forward.y = 0f;
            // Ставим на землю под серединой окна Scene.
            Vector3 at = view.pivot;
            if (Physics.Raycast(view.camera.transform.position, view.camera.transform.forward, out RaycastHit hit, 200f, 1)) at = hit.point;
            if (system == null)
            {
                system = new BloodSystem(Book, at, true);
                last = EditorApplication.timeSinceStartup;
                EditorApplication.update += Tick;
            }
            system.Map.Follow(at);
            system.Play(effect, at + Vector3.up * 1.1f, Quaternion.LookRotation(forward.sqrMagnitude > 0.001f ? forward : Vector3.forward));
        }

        public static void Wipe()
        {
            if (Application.isPlaying) BloodFx.Live?.Clear();
            else Close();
            SceneView.RepaintAll();
        }

        private static void Tick()
        {
            if (system == null) return;
            double now = EditorApplication.timeSinceStartup;
            float dt = (float)(now - last);
            if (dt < 0.012f) return;
            last = now;
            system.Tick(dt);
            system.Draw(SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero);
            if (system.IsBusy) SceneView.RepaintAll();
        }

        private static void Close()
        {
            if (system == null) return;
            EditorApplication.update -= Tick;
            system.Dispose();
            system = null;
        }
    }

    [CustomEditor(typeof(BloodEffect)), CanEditMultipleObjects]
    public sealed class BloodEffectEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Пустить кровь", GUILayout.Height(30f))) BloodPreview.Play((BloodEffect)target);
                if (GUILayout.Button("Стереть", GUILayout.Height(30f), GUILayout.Width(80f))) BloodPreview.Wipe();
            }
            EditorGUILayout.Space();
            DrawDefaultInspector();
        }
    }

    /// <summary>Пульт: все эффекты кнопками и главные ручки книги рядом.</summary>
    public sealed class BloodPanel : EditorWindow
    {
        private List<BloodEffect> effects;
        private Vector2 scroll;

        [MenuItem("Musou/Blood/Пульт", priority = -10)]
        private static void Open() => GetWindow<BloodPanel>("Кровь").minSize = new Vector2(280f, 320f);

        private void OnEnable() => Refresh();
        private void OnProjectChange() => Refresh();

        private void Refresh() => effects = AssetDatabase.FindAssets("t:BloodEffect")
            .Select(id => AssetDatabase.LoadAssetAtPath<BloodEffect>(AssetDatabase.GUIDToAssetPath(id)))
            .Where(e => e != null).OrderBy(e => e.name).ToList();

        private void OnGUI()
        {
            BloodBook book = BloodPreview.Book;
            if (book == null)
            {
                EditorGUILayout.HelpBox("Книги крови ещё нет. Меню Musou → Blood → Собрать.", MessageType.Info);
                return;
            }
            var so = new SerializedObject(book);
            foreach (string field in new[] { "amount", "flood", "scale", "color", "airBrightness", "wet", "onBodies", "onWalls" }) EditorGUILayout.PropertyField(so.FindProperty(field));
            so.ApplyModifiedProperties();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Вся книга")) Selection.activeObject = book;
                if (GUILayout.Button("Стереть кровь")) BloodPreview.Wipe();
            }
            EditorGUILayout.Space();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (BloodEffect effect in effects)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent(effect.name, effect.note), GUILayout.Height(24f))) BloodPreview.Play(effect);
                    if (GUILayout.Button("→", GUILayout.Width(26f), GUILayout.Height(24f))) Selection.activeObject = effect;
                }
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
