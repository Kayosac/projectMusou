using System.Collections.Generic;
using Musou.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Живая героиня для окон: та же модель, оружие и аниме-шейдер, что в игре, только своя копия и своя камера, в стороне от мира.
    /// Живёт по настоящему времени: игровое под окном стоит. Позы, мимика и сцены играет HeroActor по HeroMoods.txt. Окно берёт готовую картинку: Hang вешает её куда нужно.
    /// Нового персонажа подхватит сам: копия снимается с той модели, которая стоит у игрока.
    /// </summary>
    [DefaultExecutionOrder(32)] // после окна: оно в этом же кадре говорит, куда смотреть
    public sealed class HeroStage : MonoBehaviour
    {
        /// <summary>Как её снять. Высота и сдвиги в метрах, на уровне самой героини.</summary>
        public struct View
        {
            public string Pose;      // состояние аниматора: ноги и дыхание берём из него
            public Vector2 Span;     // какой кусок клипа ходит туда и обратно, секунды; ноль — весь клип по кругу
            public string Mood;      // сцена из HeroMoods.txt, которой она живёт, пока ничего не происходит
            public string Entry;     // разовая сцена, с которой появляется
            public float Turn;       // насколько повёрнута от камеры, градусы
            public float Tall;       // сколько метров помещается в картинку по высоте
            public Vector2 Middle;   // что в середине картинки: вбок и вверх от стоп
            public float Rise;       // камера смотрит снизу вверх, градусы
            public Vector2 Neck;     // докуда голова поворачивается за взглядом влево и вправо, от −1 до 1; дальше смотрят одни глаза
        }

        private const int Layer = 5;                  // UI: игровая камера её не увидит, а эта не увидит ничего другого
        private const float Lens = 20f;               // узкий угол: лицо и руки не раздувает
        private const float Sharp = 2f;                 // во столько раз картинка плотнее экрана: это и есть сглаживание
        private const int Kept = 2;                   // у каждого окна своя картинка: создавать её заново при каждом открытии дорого
        private const int Most = 2520;                // но не больше стольких точек по высоте
        private static readonly Vector3 Away = new Vector3(0f, -3000f, 0f);
        private static readonly int ShadeId = Shader.PropertyToID("_HeroShade"), MeltId = Shader.PropertyToID("_HeroMelt");

        private static HeroStage current;

        private readonly List<Material> paints = new List<Material>();
        private Animator animator;
        private HeroCreases creases;
        private HeroActor actor;
        private Transform sword, gun;
        private Quaternion gunRest;
        private Camera eye;
        private RenderTexture picture; // та, в которую снимаем сейчас
        private readonly Queue<(View, Vector2)> first = new Queue<(View, Vector2)>();
        private int born;
        private float walk;
        private readonly List<RenderTexture> pictures = new List<RenderTexture>();
        private View view;
        private Material look;

        public Texture Picture => picture;
        public bool IsLive { get; private set; }

        /// <summary>
        /// Одна на сцену: открыто всегда только одно окно. Первый раз звать, пока аниматор игрока ещё не работал, сразу после загрузки сцены:
        /// исходная поза нужна сгибам и рукам.
        /// </summary>
        public static HeroStage Get()
        {
            if (current != null) return current;
            var hero = FindFirstObjectByType<PlayerWeapons>();
            return hero != null ? current = Make(hero) : null;
        }

        /// <summary>Снимает копию с модели игрока, из сцены или прямо из префаба.</summary>
        public static HeroStage Make(PlayerWeapons hero)
        {
            Animator source = hero.GetComponentInChildren<Animator>();
            var stage = new GameObject("Героиня для окон").AddComponent<HeroStage>();
            stage.transform.position = Away;
            stage.Build(source, hero.Sword, hero.Gun);
            stage.Live(false);
            return stage;
        }

        private void Build(Animator source, Transform hersSword, Transform hersGun)
        {
            born = Time.frameCount;
            animator = Instantiate(source.gameObject, transform, false).GetComponent<Animator>();
            animator.name = source.name;
            animator.transform.localPosition = Vector3.zero;
            animator.transform.localRotation = Quaternion.identity;
            foreach (MonoBehaviour extra in animator.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(extra);
            foreach (Renderer part in animator.GetComponentsInChildren<Renderer>(true))
            {
                if (part is SkinnedMeshRenderer || part is MeshRenderer)
                {
                    part.shadowCastingMode = ShadowCastingMode.Off;
                    if (part is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = skin.forceMatrixRecalculationPerRender = true; // снимаем сами, посреди кадра: иначе тело отстаёт от костей
                }
                else DestroyImmediate(part); // следы и линии оружия здесь не нужны
            }
            foreach (Transform bone in animator.GetComponentsInChildren<Transform>(true)) bone.gameObject.layer = Layer;
            HeroForms.Dress(animator.gameObject);
            Paint();

            sword = Twin(source.transform, hersSword);
            gun = Twin(source.transform, hersGun);
            if (gun != null) gunRest = gun.localRotation;
            creases = new HeroCreases(animator);
            actor = new HeroActor(animator, sword, gun);
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;

            eye = new GameObject("Камера").AddComponent<Camera>();
            eye.transform.SetParent(transform, false);
            eye.enabled = false; // рисует, когда скажем: из общего круга камер она бы сбивала размер кадра
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = Color.clear;
            eye.cullingMask = 1 << Layer;
            eye.fieldOfView = Lens;
            eye.allowHDR = eye.allowMSAA = false; // восемь бит с прозрачностью; у HDR-кадра её нет
            eye.useOcclusionCulling = false;
            UniversalAdditionalCameraData own = eye.GetUniversalAdditionalCameraData();
            own.renderPostProcessing = own.renderShadows = false;
            own.antialiasing = AntialiasingMode.None;
            own.volumeLayerMask = 0;
        }

        /// <summary>Та же кость или вещь у копии: идём тем же путём от корня.</summary>
        private Transform Twin(Transform root, Transform thing)
        {
            if (thing == null) return null;
            string path = thing.name;
            for (Transform up = thing.parent; up != null && up != root; up = up.parent) path = up.name + "/" + path;
            return animator.transform.Find(path);
        }

        /// <summary>Своя краска для окон: тот же аниме-шейдер, но в цветах интерфейса и с жёсткими тонами. Игровые материалы не трогает.</summary>
        private void Paint()
        {
            var shader = Resources.Load<Shader>("HeroAnimeUi");
            if (shader == null)
            {
                Debug.LogWarning("[Hero] Нет шейдера HeroAnimeUi: в окнах героиня будет в игровой краске");
                return;
            }
            var made = new Dictionary<Material, Material>();
            foreach (Renderer part in animator.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = part.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == null || slots[i].shader == null || slots[i].shader.name != HeroForms.ShaderName) continue;
                    if (!made.TryGetValue(slots[i], out Material own))
                    {
                        made[slots[i]] = own = new Material(slots[i]) { shader = shader, hideFlags = HideFlags.HideAndDontSave };
                        paints.Add(own);
                    }
                    slots[i] = own;
                }
                part.sharedMaterials = slots;
            }
        }

        private void OnDestroy()
        {
            if (HdFeature.Portrait == eye) HdFeature.Portrait = null;
            foreach (RenderTexture each in pictures)
            {
                each.Release();
                Drop(each);
            }
            Drop(look);
            foreach (Material paint in paints) Drop(paint);
        }

        // ───────── Для окна ─────────

        /// <summary>Вешает картинку в окно.</summary>
        public void Hang(RawImage on)
        {
            var shader = Resources.Load<Shader>("HeroPicture");
            if (shader == null)
            {
                Debug.LogWarning("[Hero] Нет шейдера Assets/Combat/Resources/HeroPicture.shader");
                on.enabled = false;
                return;
            }
            if (look == null) look = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            on.material = look;
            on.raycastTarget = false;
        }

        /// <summary>Снять один раз сразу после загрузки сцены, никому не показывая: первый снимок самый долгий, и без этого рывок пришёлся бы на открытие окна.</summary>
        public void Warm(View how, Vector2 size) => first.Enqueue((how, size));

        /// <summary>Встаёт в позу и готовит картинку. size — сколько места она займёт на экране, в точках экрана.</summary>
        public void Show(View how, Vector2 size)
        {
            view = how;
            Live(true);
            int tall = Mathf.Clamp(Mathf.RoundToInt(size.y * Sharp), 64, Most), wide = Mathf.Max(Mathf.RoundToInt(tall * size.x / size.y), 64);
            picture = pictures.Find(p => Mathf.Abs(p.width - wide) < 2 && Mathf.Abs(p.height - tall) < 2);
            if (picture == null)
            {
                if (pictures.Count >= Kept) // сменили размер экрана: самая старая больше не нужна
                {
                    pictures[0].Release();
                    Drop(pictures[0]);
                    pictures.RemoveAt(0);
                }
                picture = new RenderTexture(wide, tall, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Героиня", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, useMipMap = true }; // по уменьшенным копиям HeroPicture рисует обводку
                picture.Create();
                pictures.Add(picture);
            }
            eye.targetTexture = picture;
            eye.aspect = (float)wide / tall;
            float far = view.Tall * 0.5f / Mathf.Tan(Lens * 0.5f * Mathf.Deg2Rad);
            Quaternion from = Quaternion.Euler(-view.Rise, 0f, 0f);
            var at = new Vector3(view.Middle.x, view.Middle.y, 0f);
            eye.transform.localPosition = at - from * Vector3.forward * far;
            eye.transform.localRotation = from;
            eye.nearClipPlane = Mathf.Max(far - 3f, 0.05f);
            eye.farClipPlane = far + 3f;
            animator.transform.localRotation = Quaternion.Euler(0f, 180f + view.Turn, 0f);
            animator.Rebind();
            animator.speed = 1f; // не ноль: при нуле PlayInFixedTime всегда ставит начало клипа
            animator.PlayInFixedTime(view.Pose, 0, view.Span.x);
            walk = 0f;
            actor.Neck = view.Neck;
            actor.Begin(view.Mood, view.Entry);
            if (look != null) look.SetFloat("_Tall", size.y * 1080f / Mathf.Max(Screen.height, 1)); // полосы вокруг неё в точках экрана
        }

        /// <summary>Настроение, которым она живёт дальше. Имена сцен в HeroMoods.txt.</summary>
        public void Mood(string scene) => actor.Mood(scene);

        /// <summary>Разовая сцена: ответ на то, что случилось в окне. Доиграет и вернётся к настроению.</summary>
        public void Play(string scene) => actor.Play(scene);

        /// <summary>Куда смотреть: вправо и вверх на картинке, от −1 до 1. Ноль — на зрителя.</summary>
        public void LookAt(Vector2 way) => actor.LookAt(new Vector2(Mathf.Clamp(way.x, -1f, 1f), Mathf.Clamp(way.y, -1f, 1f)));

        public HeroActor Actor => actor;

        public void Live(bool on)
        {
            IsLive = on;
            if (animator != null) animator.gameObject.SetActive(on);
        }

        // ───────── Каждый кадр ─────────

        private void LateUpdate()
        {
            if (IsLive) Draw(CutScreen.Step);
            else if (first.Count > 0 && Time.frameCount > born + 2)
            {
                (View how, Vector2 size) = first.Dequeue();
                Show(how, size);
                Draw(0f);
                Live(false);
            }
        }

        /// <summary>Аниматор уже поставил кости: дальше её играет HeroActor, потом снимаем.</summary>
        public void Draw(float dt)
        {
            if (view.Span.y > 0f) Sway(dt);
            actor.Tick(dt);
            actor.Body();
            creases.Fold();
            if (gun != null) gun.localRotation = gunRest * Quaternion.AngleAxis(actor.Spin * 360f, Vector3.right);
            actor.Top(eye.transform, dt);
            Shoot();
        }

        /// <summary>Спокойный кусок клипа туда и обратно, на концах замедляется. Быстрее самого клипа не идёт.</summary>
        private void Sway(float dt)
        {
            walk += dt;
            float half = (view.Span.y - view.Span.x) * 0.5f;
            animator.PlayInFixedTime(view.Pose, 0, view.Span.x + (half > 0f ? half * (1f - Mathf.Cos(walk / half)) : 0f));
            animator.Update(0f);
        }

        /// <summary>Чернота и распад в игре идут по месту в мире, на копию они бы легли как попало. На время снимка их нет.</summary>
        private void Shoot()
        {
            Vector4 shade = Shader.GetGlobalVector(ShadeId), melt = Shader.GetGlobalVector(MeltId);
            Shader.SetGlobalVector(ShadeId, Vector4.zero);
            Shader.SetGlobalVector(MeltId, Vector4.zero);
            HdFeature.Portrait = eye;
            eye.Render();
            Shader.SetGlobalVector(ShadeId, shade);
            Shader.SetGlobalVector(MeltId, melt);
        }

        private static void Drop(Object thing)
        {
            if (thing == null) return;
            if (Application.isPlaying) Destroy(thing);
            else DestroyImmediate(thing);
        }
    }
}
