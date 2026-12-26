using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Инспектор материала врагов. Вид у всех обликов общий и лежит в Resources/EnemyFlesh.asset, поэтому его ползунки показаны прямо здесь.
    /// Отсюда же ряд врагов в сцене: крутить вид можно без Play.
    /// </summary>
    public sealed class EnemyFleshGUI : ShaderGUI
    {
        private const string RowName = "Ряд врагов (не сохраняется)", BookPath = "Assets/Characters/Enemy/Resources/EnemyFlesh.asset";
        private Editor knobs;

        public override void OnGUI(MaterialEditor editor, MaterialProperty[] properties)
        {
            EditorGUILayout.LabelField("Только этот облик", EditorStyles.boldLabel);
            MaterialProperty map = FindProperty("_BaseColorMap", properties);
            editor.TexturePropertySingleLine(new GUIContent("Текстура и цвет одежды"), map, FindProperty("_BaseColor", properties));
            editor.TextureScaleOffsetProperty(map);
            editor.ShaderProperty(FindProperty("_Seed", properties), new GUIContent("Личное число", "Только для просмотра. В игре у каждого врага своё, от него зависят наросты"));

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Все враги сразу", EditorStyles.boldLabel);
            Knobs(ref knobs);
        }

        public override void OnClosed(Material material) => Object.DestroyImmediate(knobs);

        /// <summary>Кнопки и ползунки общего файла.</summary>
        private static void Knobs(ref Editor knobs)
        {
            var book = AssetDatabase.LoadAssetAtPath<EnemyFlesh>(BookPath);
            if (book == null)
            {
                EditorGUILayout.HelpBox("Нет файла " + BookPath + ". Меню Musou → Enemy → Собрать облики из папки Guises создаст его.", MessageType.Warning);
                return;
            }
            Editor.CreateCachedEditor(book, null, ref knobs);
            knobs.OnInspectorGUI();
        }

        [MenuItem("Musou/Enemy/Вид врагов")]
        private static void Open()
        {
            Object book = AssetDatabase.LoadAssetAtPath<EnemyFlesh>(BookPath);
            Selection.activeObject = book;
            EditorGUIUtility.PingObject(book);
        }

        internal static bool HasRow => GameObject.Find(RowName) != null;

        internal static void Reset(EnemyFlesh book)
        {
            Undo.RecordObject(book, "Исходный вид врагов");
            var fresh = ScriptableObject.CreateInstance<EnemyFlesh>();
            string name = book.name;
            BloodEffect burst = book.burst, pool = book.pool; // это ссылки на файлы, а не числа
            EditorUtility.CopySerialized(fresh, book);
            book.name = name;
            book.burst = burst;
            book.pool = pool;
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(book);
        }

        /// <summary>Ставит перед камерой сцены по три врага каждого облика с разными личными числами. В сцену не записывается, второй раз убирает.</summary>
        [MenuItem("Musou/Enemy/Вид врагов: ряд в сцене")]
        internal static void Row()
        {
            GameObject old = GameObject.Find(RowName);
            if (old != null)
            {
                foreach (SkinnedMeshRenderer skin in old.GetComponentsInChildren<SkinnedMeshRenderer>())
                    foreach (Material material in skin.sharedMaterials)
                        if (material != null && !EditorUtility.IsPersistent(material)) Object.DestroyImmediate(material);
                Object.DestroyImmediate(old);
                return;
            }
            var crowd = Object.FindFirstObjectByType<EnemyCrowd>(FindObjectsInactive.Include);
            EnemyGuises set = crowd != null ? crowd.Guises : EnemyGuises.Spare; // враги открытого уровня
            SceneView view = SceneView.lastActiveSceneView;
            if (set == null || view == null || Application.isPlaying) return;
            Transform eye = view.camera.transform;
            Vector3 ahead = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            if (ahead == Vector3.zero) ahead = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, ahead), middle = eye.position + ahead * 7f + Vector3.down * 1.5f;
            var root = new GameObject(RowName) { hideFlags = HideFlags.DontSave };
            EnemyGuiseBake[] guises = set.guises.Where(g => g.Luck > 0f).Select(g => g.bake).ToArray();
            for (int line = 0; line < 3; line++)
                for (int i = 0; i < guises.Length; i++)
                {
                    float seed = Mathf.Repeat(0.071f + i * 0.193f + line * 0.317f, 1f);
                    Vector3 at = middle + right * ((i - (guises.Length - 1) * 0.5f) * 1.25f + line * 0.4f) + ahead * (line * 1.6f);
                    GameObject one = Object.Instantiate(guises[i].prefab, at, Quaternion.LookRotation(-ahead), root.transform);
                    foreach (Transform part in one.GetComponentsInChildren<Transform>(true)) part.gameObject.hideFlags = HideFlags.DontSave;
                    var animator = one.GetComponentInChildren<Animator>();
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    SkinnedMeshRenderer[] skins = one.GetComponentsInChildren<SkinnedMeshRenderer>();
                    for (int s = 0; s < skins.Length; s++)
                    {
                        if (s < guises[i].puppetMeshes.Length && guises[i].puppetMeshes[s] != null) skins[s].sharedMesh = guises[i].puppetMeshes[s];
                        skins[s].sharedMaterials = System.Array.ConvertAll(skins[s].sharedMaterials, m =>
                        {
                            if (m == null || !m.HasProperty(EnemyFlesh.SeedId)) return m;
                            var own = new Material(m) { hideFlags = HideFlags.DontSave };
                            own.SetFloat(EnemyFlesh.SeedId, seed);
                            return own;
                        });
                    }
                    animator.Play("Idle", 0, 0.13f * i + 0.31f * line);
                    animator.Update(0f);
                }
            SceneView.RepaintAll();
        }

        /// <summary>Перед входом в Play ряд убирается сам, иначе толпа примет его за расставленных врагов.</summary>
        [InitializeOnLoadMethod]
        private static void Watch() => EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode && GameObject.Find(RowName) != null) Row();
        };
    }

    /// <summary>Инспектор самого файла: кнопки и ползунки.</summary>
    [CustomEditor(typeof(EnemyFlesh))]
    internal sealed class EnemyFleshEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(Application.isPlaying))
                    if (GUILayout.Button(EnemyFleshGUI.HasRow ? "Убрать ряд из сцены" : "Показать ряд в сцене")) EnemyFleshGUI.Row();
                if (GUILayout.Button("Вернуть исходные числа")) EnemyFleshGUI.Reset((EnemyFlesh)target);
            }
            DrawDefaultInspector();
        }
    }
}
