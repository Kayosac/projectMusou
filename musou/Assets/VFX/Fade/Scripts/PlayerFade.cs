using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Musou
{
    /// <summary>
    /// Когда материальности остаётся меньше половины, это видно и по самой героине. От стоп, кистей и оружия к груди ползёт чернота,
    /// остаётся плоский силуэт с тонким белым контуром, а с границы черноты слетают лепестки: Цубаки по-японски камелия.
    /// Чем меньше материальности, тем выше чернота и гуще лепестки. На смерти она вся осыпается, от правой кисти и стоп к лицу.
    /// Черноту и распад рисует материал Musou/Fade Lit: на старте всё, что под героиней на HDRP/Lit, переезжает на него со всеми настройками.
    /// Контур — HeroLinesPass, лепестки — HeroPetals.
    /// </summary>
    [DefaultExecutionOrder(45)] // после всех, кто двигает кости и катану
    [RequireComponent(typeof(PlayerVitals))]
    public sealed class PlayerFade : MonoBehaviour
    {
        [SerializeField, Tooltip("Musou/Fade Lit")] private Shader shader;

        [Header("Когда")]
        [SerializeField, Range(0.05f, 1f), Tooltip("С какой материальности всё начинается. Пока её больше, героиня обычная. На нуле она чёрная целиком")] private float from = 0.5f;
        [SerializeField, Range(0.3f, 2f), Tooltip("Меньше единицы — чернота быстро забирает руки и ноги, а под конец ползёт медленно. 1 — поровну")] private float curve = 0.85f;
        [SerializeField, Tooltip("За сколько секунд вид догоняет материальность")] private float ease = 0.25f;
        [SerializeField, Range(-0.01f, 1f), Tooltip("Посмотреть любую материальность прямо в игре. Меньше нуля — настоящая")] private float preview = -0.01f;

        [Header("Чернота")]
        [SerializeField] private Color ink = new Color(0.05f, 0.05f, 0.06f);
        [SerializeField, Tooltip("Кайма на границе черноты, тонкая линия контура с тёмной стороны и алые лепестки")] private Color red = new Color(0.78f, 0.08f, 0.16f);
        [SerializeField, Range(0f, 0.1f), Tooltip("Шире этого алая кайма не бывает, доля пути от пальцев до груди. Обычно она в две точки экрана. 0 — без каймы")] private float edge = 0.02f;
        [SerializeField, Range(0f, 0.02f), Tooltip("Толщина белого контура, доля роста. 0 — без контура")] private float line = 0.0055f;

        [Header("Лепестки")]
        [SerializeField, Range(0f, 3f), Tooltip("Сколько их. 1 — как задумано, 0 — выключить")] private float petals = 1f;
        [SerializeField, Tooltip("Половина длины лепестка, м")] private float petalSize = 0.03f;
        [SerializeField, Range(0f, 1f), Tooltip("Доля алых. Много нельзя: сольются с кровью")] private float petalReds = 0.14f;

        [Header("Распад на смерти")]
        [SerializeField, Range(0.01f, 0.4f), Tooltip("Ширина светлой каймы")] private float rim = 0.07f;
        [SerializeField, Tooltip("Яркость каймы, 1 — просто белая")] private float glow = 4f;

        private const float Tall = 1.4f, HandReach = 0.55f; // от лица до стоп и от кисти до плеча, м
        private const float MarksGone = 0.55f;              // на этой доле распада пропадает и кровь на теле: иначе пятна легли бы на стену за спиной
        private const uint Stays = 1u << 15, Tool = 1u << 14; // эти биты читает шейдер: вещь не распадается; оружие, чернеет первым

        private static readonly int MeltId = Shader.PropertyToID("_HeroMelt"), HeadId = Shader.PropertyToID("_HeroHead"), HandId = Shader.PropertyToID("_HeroHand");
        private static readonly int ShadeId = Shader.PropertyToID("_HeroShade"), InkId = Shader.PropertyToID("_HeroInk"), EdgeId = Shader.PropertyToID("_HeroEdge");
        private static readonly int RightId = Shader.PropertyToID("_HeroRight"), AheadId = Shader.PropertyToID("_HeroAhead");
        private static readonly int FromId = Shader.PropertyToID("_HeroFrom"), ToId = Shader.PropertyToID("_HeroTo"), ThickId = Shader.PropertyToID("_HeroThick");

        /// <summary>Кусок тела вдоль кости. Near и Far — насколько его концы далеки от груди: 0 чернеет последним, 1 первым.</summary>
        private struct Limb
        {
            public Transform From, To;
            public Vector3 Reach; // конец кости, если следующей за ней нет, в её осях
            public float Thick, Near, Far;
            public Vector3 Start => From.position;
            public Vector3 End => To != null ? To.position : From.TransformPoint(Reach);
        }

        private readonly List<Material> made = new List<Material>();
        private readonly List<Renderer> parts = new List<Renderer>();
        private readonly List<Limb> limbs = new List<Limb>();
        private readonly Vector4[] starts = new Vector4[18], ends = new Vector4[18]; // столько же, сколько HERO_BONES в HeroShade.hlsl
        private readonly float[] thicks = new float[18];
        private readonly System.Random chance = new System.Random(); // свой, чтобы не сбивать чужие случайные числа
        private PlayerVitals vitals;
        private PlayerReel reel;
        private Transform chest, neck, head, hand;
        private Camera view;
        private CustomPassVolume volume;
        private HeroLinesPass pass;
        private HeroPetals flock;
        private Vector3 before;
        private float shown = 1f, speed, owed;
        private bool washed;

        private void Awake()
        {
            vitals = GetComponent<PlayerVitals>();
            reel = GetComponent<PlayerReel>();
            var animator = GetComponentInChildren<Animator>();
            Transform hips = Bone(animator, HumanBodyBones.Hips);
            chest = Bone(animator, HumanBodyBones.Chest);
            neck = Bone(animator, HumanBodyBones.Neck);
            head = Bone(animator, HumanBodyBones.Head);
            hand = Bone(animator, HumanBodyBones.RightHand);

            float size = Mathf.Max(Vector3.Distance(head.position, Bone(animator, HumanBodyBones.LeftFoot).position) / 1.5f, 0.1f); // толщины ниже сняты с фигуры ростом 1,75 м
            Add(chest, neck, 0.11f, 0f, 0.16f);
            Add(chest, hips, 0.12f, 0f, 0.28f);
            Add(neck, null, 0.10f, 0.18f, 0.40f, (head.position - neck.position).normalized * (0.30f * size));
            Transform leftLeg = Bone(animator, HumanBodyBones.LeftUpperLeg), rightLeg = Bone(animator, HumanBodyBones.RightUpperLeg);
            Add(leftLeg, rightLeg, 0.12f, 0.33f, 0.33f);
            Side(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
            Side(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
            for (int i = 0; i < limbs.Count; i++) thicks[i] = limbs[i].Thick * size;

            void Add(Transform a, Transform b, float thick, float near, float far, Vector3 reach = default)
            {
                if (limbs.Count < starts.Length) limbs.Add(new Limb { From = a, To = b, Reach = b == null ? a.InverseTransformPoint(a.position + reach) : default, Thick = thick, Near = near, Far = far });
            }

            void Side(HumanBodyBones upperArm, HumanBodyBones lowerArm, HumanBodyBones palm, HumanBodyBones finger, HumanBodyBones thigh, HumanBodyBones shin, HumanBodyBones foot, HumanBodyBones toes)
            {
                Transform shoulder = Bone(animator, upperArm), elbow = Bone(animator, lowerArm), wrist = Bone(animator, palm), knee = Bone(animator, shin), ankle = Bone(animator, foot);
                Add(chest, shoulder, 0.07f, 0.05f, 0.18f);
                Add(shoulder, elbow, 0.05f, 0.18f, 0.48f);
                Add(elbow, wrist, 0.04f, 0.48f, 0.76f);
                Add(wrist, null, 0.04f, 0.76f, 0.96f, (wrist.position - elbow.position).normalized * (0.17f * size));
                Add(Bone(animator, thigh), knee, 0.08f, 0.35f, 0.60f);
                Add(knee, ankle, 0.055f, 0.60f, 0.86f);
                Transform tip = animator != null && animator.isHuman ? animator.GetBoneTransform(toes) : null;
                Add(ankle, tip, 0.045f, 0.86f, 0.98f, transform.forward * (0.16f * size));
            }
        }

        private Transform Bone(Animator animator, HumanBodyBones bone)
        {
            Transform found = animator != null && animator.isHuman ? animator.GetBoneTransform(bone) : null;
            return found != null ? found : transform;
        }

        private void Start()
        {
            before = transform.position;
            bool swaps = shader != null && shader.isSupported;
            if (!swaps) Debug.LogWarning("[Fade] Нет шейдера Musou/Fade Lit, черноты и распада на смерти не будет: меню Musou → Combat → Повесить бой на префабы", this);
            foreach (Renderer part in GetComponentsInChildren<Renderer>(true))
            {
                if (swaps) Swap(part, shader, made);
                if (IsBody(part)) parts.Add(part);
            }
            var weapons = GetComponent<PlayerWeapons>();
            if (weapons != null)
            {
                Mark(weapons.Sword, Tool | Stays); // катана после смерти остаётся торчать в земле
                Mark(weapons.Gun, Tool);
            }

            Shader petal = Find("HeroPetals"), lines = Find("HeroLines");
            if (petal != null) flock = new HeroPetals(petal, chance);
            if (lines == null) return;
            // Именно том, а не глобальный проход: про глобальный HDRP в релизной сборке забывает и рисует сразу на экран.
            volume = new GameObject("Контур героини").AddComponent<CustomPassVolume>();
            volume.isGlobal = true;
            volume.priority = 10f; // раньше ветра скорости: он дует поверх неё
            volume.injectionPoint = CustomPassInjectionPoint.AfterPostProcess;
            pass = volume.AddPassOfType<HeroLinesPass>();
            pass.name = "Hero Lines";
            pass.targetColorBuffer = CustomPass.TargetBuffer.Camera;
            pass.targetDepthBuffer = CustomPass.TargetBuffer.None;
            pass.enabled = false;
            pass.Shader = lines;
            pass.Parts = parts;
            pass.Stays = Stays;
            pass.Tool = Tool;
        }

        private Shader Find(string name)
        {
            var found = Resources.Load<Shader>(name);
            if (found != null && found.isSupported) return found;
            Debug.LogWarning($"[Fade] Нет шейдера Assets/VFX/Fade/Resources/{name}.shader", this);
            return null;
        }

        private static void Mark(Transform thing, uint bits)
        {
            if (thing != null) foreach (Renderer part in thing.GetComponentsInChildren<Renderer>(true)) part.renderingLayerMask |= bits;
        }

        /// <summary>Тело и оружие, без следов клинка, линий и частиц.</summary>
        private static bool IsBody(Renderer part) =>
            (part is SkinnedMeshRenderer || part is MeshRenderer) && part.sharedMaterial != null && part.sharedMaterial.renderQueue <= (int)RenderQueue.GeometryLast;

        /// <summary>Пересаживает на свой шейдер всё, что нарисовано обычным HDRP/Lit. Свойства, ключевые слова и очередь остаются.</summary>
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
            else if (part is SkinnedMeshRenderer) Debug.LogWarning($"[Fade] «{part.name}» не на HDRP/Lit: контур на нём будет, черноты и распада нет", part);
        }

        private void OnEnable() => vitals.Began += Restore;

        private void OnDisable()
        {
            vitals.Began -= Restore;
            Shader.SetGlobalVector(MeltId, Vector4.zero);
            Shader.SetGlobalVector(ShadeId, Vector4.zero);
            if (pass != null) pass.enabled = false;
        }

        private void OnDestroy()
        {
            foreach (Material material in made) Destroy(material);
            if (volume != null) Destroy(volume.gameObject);
            flock?.Dispose();
        }

        private void Restore()
        {
            shown = 1f;
            speed = owed = 0f;
            washed = false;
            flock?.Clear();
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime, real = preview >= 0f ? preview : vitals.Materiality;
            if (dt > 0f) shown = Mathf.SmoothDamp(shown, real, ref speed, ease);
            float lost = Mathf.Pow(Mathf.Clamp01((from - shown) / Mathf.Max(from, 0.01f)), curve), gone = reel != null ? reel.Melt : 0f;
            float border = Mathf.Lerp(1.12f, -0.16f, lost); // за концами пальцев, чтобы рваный край не вылез раньше времени

            Shader.SetGlobalVector(MeltId, new Vector4(gone, rim, glow, 0f));
            Shader.SetGlobalVector(HeadId, Point(Face(), Tall));
            Shader.SetGlobalVector(HandId, Point(hand.position, HandReach));
            if (lost > 0f) Shade(border);
            else Shader.SetGlobalVector(ShadeId, Vector4.zero);

            if (view == null || !view.isActiveAndEnabled) view = Camera.main;
            if (pass != null)
            {
                pass.enabled = view != null && lost > 0f && line > 0f;
                if (pass.enabled && volume.targetCamera != view) volume.targetCamera = view;
                pass.Middle = chest.position;
                pass.Thick = line;
                pass.White = new Color(0.96f, 0.95f, 0.94f);
                pass.Red = red;
            }
            if (flock != null) Shed(lost, border, gone, dt);

            if (washed || gone < MarksGone) return;
            washed = true;
            BloodFx.Wash(transform);
        }

        private void Shade(float border)
        {
            for (int i = 0; i < limbs.Count; i++)
            {
                Vector3 a = limbs[i].Start, b = limbs[i].End;
                starts[i] = new Vector4(a.x, a.y, a.z, limbs[i].Near);
                ends[i] = new Vector4(b.x, b.y, b.z, limbs[i].Far);
            }
            Shader.SetGlobalVectorArray(FromId, starts);
            Shader.SetGlobalVectorArray(ToId, ends);
            Shader.SetGlobalFloatArray(ThickId, thicks);
            Shader.SetGlobalVector(RightId, transform.right);
            Shader.SetGlobalVector(AheadId, transform.forward);
            Shader.SetGlobalVector(InkId, ink.linear);
            Shader.SetGlobalVector(EdgeId, red.linear);
            Shader.SetGlobalVector(ShadeId, new Vector4(border, edge, limbs.Count, 1f));
        }

        /// <summary>Лепестки: чем больше потеряно, тем гуще, и ещё за каждый метр бега. На смерти сыплются оттуда, где она сейчас тает.</summary>
        private void Shed(float lost, float border, float gone, float dt)
        {
            Vector3 at = transform.position, run = dt > 0f ? (at - before) / dt : Vector3.zero;
            before = at;
            if (run.sqrMagnitude > 3600f) run = Vector3.zero; // её перенесло на другое место
            bool melts = gone > 0f && gone < 1f;
            if (melts) owed += 300f * petals * dt;
            else if (gone <= 0f && lost > 0f) owed += (Mathf.Lerp(18f, 95f, lost) + run.magnitude * Mathf.Lerp(1.5f, 6f, lost)) * petals * dt;
            else owed = 0f;
            for (; owed >= 1f; owed -= 1f)
            {
                Vector3 best = default, away = Vector3.up;
                float least = float.MaxValue;
                for (int i = 0; i < 6; i++) // из нескольких случайных мест на теле берём ближайшее к границе
                {
                    Limb limb = limbs[chance.Next(limbs.Count)];
                    float share = (float)chance.NextDouble();
                    Vector3 a = limb.Start, b = limb.End, bone = Vector3.Lerp(a, b, share);
                    Vector3 side = Vector3.Cross(b - a, new Vector3((float)chance.NextDouble() - 0.5f, (float)chance.NextDouble() - 0.5f, (float)chance.NextDouble() - 0.5f)).normalized;
                    Vector3 place = bone + side * (limb.Thick * 1.05f);
                    float past = melts ? MeltOrder(place) - gone : Mathf.Lerp(limb.Near, limb.Far, share) - border;
                    float miss = past < 0f ? -past * 3f : past; // лучше с уже чёрного, чем с ещё живого
                    if (miss >= least) continue;
                    least = miss;
                    best = place;
                    away = side;
                }
                flock.Drop(best, away, run, petalSize, petalReds);
            }
            flock.Tick(WorldTime.DeltaTime);
            flock.Draw(at, 1.6f, red);
        }

        private Vector3 Face() => head.position + (head.position - neck.position).normalized * 0.1f; // кость кончается у подбородка

        /// <summary>Когда эта точка растает: 0 первой, 1 последней. То же, что в HeroMelt.hlsl, только без шума.</summary>
        private float MeltOrder(Vector3 at) =>
            1f - Mathf.Max(Mathf.Clamp01(Vector3.Distance(at, Face()) / Tall - 0.1f), Mathf.Clamp01(1f - Vector3.Distance(at, hand.position) / HandReach));

        private static Vector4 Point(Vector3 at, float reach) => new Vector4(at.x, at.y, at.z, 1f / Mathf.Max(reach, 0.1f));
    }
}
