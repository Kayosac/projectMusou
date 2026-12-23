using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Musou
{
    /// <summary>
    /// Материальность видна по самой героине: чем её меньше, тем она прозрачнее. Сначала тают края силуэта и концы (пальцы, пряди),
    /// к нулю остаётся почти призрак. На смерти тем же шейдером она распадается на свет: от правой кисти и стоп к лицу.
    /// Материалы подменяет сам на старте: всё, что под героиней на HDRP/Lit, переезжает на его копию Musou/Fade Lit со всеми настройками.
    /// </summary>
    [DefaultExecutionOrder(45)] // после всех, кто двигает кости и катану
    [RequireComponent(typeof(PlayerVitals))]
    public sealed class PlayerFade : MonoBehaviour
    {
        [SerializeField, Tooltip("Musou/Fade Lit")] private Shader shader;

        [Header("Призрак")]
        [SerializeField, Range(0f, 1f), Tooltip("Сколько остаётся от краёв, когда материальность на нуле")] private float edge = 0.05f;
        [SerializeField, Range(0f, 1f), Tooltip("Сколько остаётся от середины. Меньше — в драке её уже не видно")] private float middle = 0.32f;
        [SerializeField, Range(0.05f, 2f), Tooltip("Насколько плавно таяние идёт от краёв к середине")] private float soft = 0.7f;
        [SerializeField, Tooltip("Дальше этого от середины тела — концы, они тают раньше, м")] private float reach = 0.95f;
        [SerializeField, Range(0.3f, 2f), Tooltip("Меньше единицы — первые потери заметны сразу, больше — таяние видно только под конец")] private float curve = 0.7f;
        [SerializeField, Range(0f, 1f), Tooltip("Насколько убирать резкость, которую добавляет сглаживание камеры, пока героиня прозрачна. Без этого на тёмном фоне по ней видна мелкая сетка. 0 — не трогать")] private float calm = 1f;
        [SerializeField, Tooltip("За сколько секунд прозрачность догоняет материальность")] private float ease = 0.25f;
        [SerializeField, Range(-0.01f, 1f), Tooltip("Посмотреть любую материальность прямо в игре. Меньше нуля — настоящая")] private float preview = -0.01f;

        [Header("Распад")]
        [SerializeField, Range(0.01f, 0.4f), Tooltip("Ширина светлой каймы")] private float rim = 0.07f;
        [SerializeField, Tooltip("Яркость каймы, 1 — просто белая")] private float glow = 4f;

        private const float Tall = 1.4f, HandReach = 0.55f; // от лица до стоп и от кисти до плеча, м
        private const float MarksGone = 0.55f;              // на этой доле распада пропадает и кровь на теле: иначе пятна легли бы на стену за спиной
        private const uint Stays = 1u << 15;                // этот бит читает шейдер: вещь не распадается

        private static readonly int FadeId = Shader.PropertyToID("_HeroFade"), HeartId = Shader.PropertyToID("_HeroHeart");
        private static readonly int MeltId = Shader.PropertyToID("_HeroMelt"), HeadId = Shader.PropertyToID("_HeroHead"), HandId = Shader.PropertyToID("_HeroHand");

        private readonly List<Material> made = new List<Material>();
        private PlayerVitals vitals;
        private PlayerReel reel;
        private Transform heart, neck, head, hand;
        private HDAdditionalCameraData eye;
        private float shown = 1f, speed, crisp;
        private bool washed;

        private void Awake()
        {
            vitals = GetComponent<PlayerVitals>();
            reel = GetComponent<PlayerReel>();
            var animator = GetComponentInChildren<Animator>();
            heart = Bone(animator, HumanBodyBones.Chest);
            neck = Bone(animator, HumanBodyBones.Neck);
            head = Bone(animator, HumanBodyBones.Head);
            hand = Bone(animator, HumanBodyBones.RightHand);
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("[Fade] Нет шейдера Musou/Fade Lit, прозрачности не будет: меню Musou → Combat → Повесить бой на префабы", this);
                enabled = false;
            }
        }

        private Transform Bone(Animator animator, HumanBodyBones bone)
        {
            Transform found = animator != null && animator.isHuman ? animator.GetBoneTransform(bone) : null;
            return found != null ? found : transform;
        }

        private void Start()
        {
            foreach (Renderer part in GetComponentsInChildren<Renderer>(true)) Swap(part, shader, made);
            if (Camera.main != null && Camera.main.TryGetComponent(out eye)) crisp = eye.taaSharpenStrength;
            var weapons = GetComponent<PlayerWeapons>();
            if (weapons == null) return;
            // Катана после смерти остаётся торчать в земле.
            foreach (Renderer part in weapons.Sword.GetComponentsInChildren<Renderer>(true)) part.renderingLayerMask |= Stays;
        }

        /// <summary>Пересаживает на прозрачный шейдер всё, что нарисовано обычным HDRP/Lit. Свойства, ключевые слова и очередь остаются.</summary>
        private static void Swap(Renderer part, Shader shader, List<Material> made)
        {
            Material[] own = part.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < own.Length; i++)
            {
                if (own[i] == null || own[i].shader == null || own[i].shader.name != "HDRP/Lit") continue;
                int queue = own[i].renderQueue;
                var copy = new Material(own[i]) { name = own[i].name + " (Fade)" };
                copy.shader = shader;
                copy.renderQueue = queue;
                own[i] = copy;
                made.Add(copy);
                changed = true;
            }
            if (changed) part.sharedMaterials = own;
            else if (part is SkinnedMeshRenderer) Debug.LogWarning($"[Fade] «{part.name}» не на HDRP/Lit, прозрачность на нём не видна", part);
        }

        private void OnEnable() => vitals.Began += Restore;

        private void OnDisable()
        {
            vitals.Began -= Restore;
            Shader.SetGlobalVector(FadeId, Vector4.zero);
            Shader.SetGlobalVector(MeltId, Vector4.zero);
            if (eye != null) eye.taaSharpenStrength = crisp;
        }

        private void OnDestroy()
        {
            foreach (Material material in made) Destroy(material);
        }

        private void Restore()
        {
            shown = 1f;
            speed = 0f;
            washed = false;
        }

        private void LateUpdate()
        {
            float real = preview >= 0f ? preview : vitals.Materiality;
            if (Time.deltaTime > 0f) shown = Mathf.SmoothDamp(shown, real, ref speed, ease);
            float lost = Mathf.Pow(Mathf.Clamp01(1f - shown), curve), gone = reel != null ? reel.Melt : 0f;
            // Первые доли процента не видны, а полный рисунок без пропусков чище.
            Shader.SetGlobalVector(FadeId, new Vector4(lost < 0.02f ? 0f : lost, edge, middle, soft));
            Shader.SetGlobalVector(HeartId, Point(heart.position, reach));
            Shader.SetGlobalVector(MeltId, new Vector4(gone, rim, glow, 0f));
            Shader.SetGlobalVector(HeadId, Point(head.position + (head.position - neck.position).normalized * 0.1f, Tall)); // кость кончается у подбородка
            Shader.SetGlobalVector(HandId, Point(hand.position, HandReach));
            if (eye != null) eye.taaSharpenStrength = Mathf.Lerp(crisp, 0f, lost * calm);
            if (washed || gone < MarksGone) return;
            washed = true;
            BloodFx.Wash(transform);
        }

        private static Vector4 Point(Vector3 at, float reach) => new Vector4(at.x, at.y, at.z, 1f / Mathf.Max(reach, 0.1f));
    }
}
