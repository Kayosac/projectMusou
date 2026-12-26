using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Вид заражённых врагов: контровой свет, свет сверху вниз, наросты, кровь под ними. Одни ручки на все облики.
    /// Лежит в Resources, правки видны сразу, и в редакторе, и на ходу. Те же ползунки видны в инспекторе любого материала с шейдером
    /// Musou/Enemy Flesh и через меню Musou/Enemy/Вид врагов.
    /// Непохожими врагов делает не этот файл, а личное число каждого (Seed).
    /// </summary>
    [CreateAssetMenu(menuName = "Musou/Вид врагов", fileName = "EnemyFlesh")]
    public sealed class EnemyFlesh : ScriptableObject
    {
        [Header("Контровой свет")]
        public Color rim = new Color(1f, 0.978f, 0.964f);
        [Range(0f, 4f), Tooltip("Яркость. 0 — выключить")] public float rimPower = 2.2f;
        [Range(0.2f, 5f), Tooltip("Толщина в самом ярком месте, см. К тени сходит на нет")] public float rimWidth = 1.6f;
        [Range(-1f, 1f), Tooltip("С какого бока светит: −1 слева, 1 справа")] public float rimSide = -0.35f;
        [Range(0f, 1f), Tooltip("Сколько света сверху")] public float rimAbove = 0.75f;
        [Range(0.05f, 1f), Tooltip("Насколько дальше должно быть то, что за краем, чтобы край загорелся, м. Меньше — больше линий внутри тела")] public float rimGap = 0.25f;

        [Header("Свет сверху вниз")]
        public Color top = new Color(0.965f, 0.968f, 1f);
        [Range(0f, 5f)] public float topPower = 2.8f;
        public Color bottom = new Color(0.05f, 0.05f, 0.079f);
        [Range(0f, 1f), Tooltip("Темнеет к ступням")] public float byHeight = 0.98f;
        [Range(0f, 1f), Tooltip("Темнеет там, где поверхность смотрит вниз")] public float bySlope = 0.8f;

        [Header("Одежда и кожа")]
        [Range(0f, 1f), Tooltip("Насыщенность текстуры. Чем меньше, тем заметнее красное")] public float saturation = 0.5f;
        [Range(0f, 1f), Tooltip("Насколько оттенок и яркость гуляют от врага к врагу")] public float spread = 0.5f;

        [Header("Наросты")]
        [Range(0f, 2f)] public float amount = 1f;
        [Range(0.3f, 2f), Tooltip("Размер заражённых мест")] public float reach = 1f;
        [Range(0.4f, 2.5f), Tooltip("Размер комков")] public float lumps = 1f;
        [Range(0f, 2f), Tooltip("Насколько выпирают")] public float bulge = 1f;
        [Tooltip("Макушки, основной цвет, края")] public Color hot = new Color(1f, 0.294f, 0.206f), mid = new Color(0.708f, 0.077f, 0.095f), deep = new Color(0.168f, 0f, 0.04f);
        [Range(0f, 4f), Tooltip("Яркость наростов")] public float glow = 1.3f;
        [Range(0f, 0.4f), Tooltip("Размах пульса")] public float pulse = 0.12f;
        [Range(0f, 3f), Tooltip("Скорость пульса")] public float tempo = 1f;
        [Range(0f, 1f), Tooltip("Яркость жил")] public float veins = 1f;
        [Range(0f, 0.15f), Tooltip("Толщина жил")] public float veinWidth = 0.045f;

        [Header("Под наростами")]
        public Color blood = new Color(0.634f, 0f, 0.1f);
        [Range(0f, 1f)] public float bloodPower = 0.95f;
        [Range(0f, 1f), Tooltip("Чернота у корней и в складках")] public float black = 0.96f;

        [Header("Нарывы: надувшийся лопается от прицельного выстрела")]
        [Range(0f, 1f), Tooltip("У какой доли врагов есть нарыв. 0 — ни у кого")] public float boils = 0.12f;
        [Range(0.03f, 0.14f), Tooltip("Размер надувшегося, доли роста")] public float boilSize = 0.08f;
        [Range(2f, 30f), Tooltip("Раз во сколько секунд надувается. В прицеле мир вязнет, и секунды идут медленнее")] public float boilEvery = 9f;
        [Range(0.5f, 20f), Tooltip("Сколько секунд стоит надутым")] public float boilHold = 5f;
        [Range(1f, 6f), Tooltip("Во сколько раз ярче, пока игрок целится. 1 — не подсвечивать. Без прицела он всегда такой же, как остальные наросты")] public float boilAimed = 2.2f;
        [Tooltip("Кровь взрыва. Сила волны и радиус лежат у героини: PlayerCombat, раздел «Нарыв»")] public BloodEffect burst;

        [Header("Трупы: незаметно тают в своей крови")]
        [Tooltip("Сколько секунд лежит, пока не начнёт таять: от и до. Ещё 1,3 с до этого он падает. Кто к этому времени за кадром, пропадает сразу")] public Vector2 lie = new Vector2(1.3f, 2.3f);
        [Range(0.3f, 8f), Tooltip("За сколько секунд тает. Больше — незаметнее")] public float melt = 2.6f;
        [Range(10, 300), Tooltip("Сколько трупов лежит сразу. Лишние исчезают раньше: сначала те, кого не видно, потом самые старые")] public int corpses = 100;
        [Tooltip("Лужа, которая натекает под тающим, если под ним сухо")] public BloodEffect pool;

        /// <summary>Личное число врага в материале. У отрубленных кусков оно идёт массивом, под вторым именем.</summary>
        public static readonly int SeedId = Shader.PropertyToID("_Seed"), PieceSeedId = Shader.PropertyToID("_PieceSeed");

        private static readonly int RimId = Shader.PropertyToID("_FleshRim"), RimShapeId = Shader.PropertyToID("_FleshRimShape"), TopId = Shader.PropertyToID("_FleshTop"),
            BottomId = Shader.PropertyToID("_FleshBottom"), LightId = Shader.PropertyToID("_FleshLight"), HotId = Shader.PropertyToID("_FleshHot"), MidId = Shader.PropertyToID("_FleshMid"),
            DeepId = Shader.PropertyToID("_FleshDeep"), BloodId = Shader.PropertyToID("_FleshBlood"), AmountId = Shader.PropertyToID("_FleshAmount"), VeinsId = Shader.PropertyToID("_FleshVeins"),
            ClockId = Shader.PropertyToID("_FleshClock"), BoilId = Shader.PropertyToID("_FleshBoil"), MomentId = Shader.PropertyToID("_FleshMoment");

        /// <summary>Насколько героиня целится, от 0 до 1. Ставит PlayerAim.</summary>
        public static float Aimed { get; set; }

        private static EnemyFlesh book, spare;
        private static float clock;
        private static int frame = -1;

        public static EnemyFlesh Book
        {
            get
            {
                if (book != null) return book;
                book = Resources.Load<EnemyFlesh>("EnemyFlesh");
                if (book != null) return book;
                // Файла нет: числа по умолчанию, пока он не появится.
                if (spare == null) spare = CreateInstance<EnemyFlesh>();
                return spare;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        private static void Begin()
        {
            clock = Aimed = 0f;
            frame = -1;
            RenderPipelineManager.beginContextRendering -= Push;
            RenderPipelineManager.beginContextRendering += Push;
        }

#if UNITY_EDITOR
        /// <summary>Ползунок сдвинули: окна сцены и игры перерисовываются и без Play.</summary>
        private void OnValidate() => UnityEditor.EditorApplication.delayCall += UnityEditorInternal.InternalEditorUtility.RepaintAllViews;
#endif

        /// <summary>Перед каждой отрисовкой отдаёт числа шейдеру. Пульс живёт во времени мира и в такт с позами: в вязком мире он тоже вязнет.</summary>
        private static void Push(ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras)
        {
            if (frame != Time.frameCount)
            {
                frame = Time.frameCount;
                clock = Mathf.Repeat(clock + (Application.isPlaying ? WorldTime.DeltaTime : 0f), 3600f);
            }
            EnemyFlesh b = Book;
            Shader.SetGlobalVector(RimId, Linear(b.rim, Mathf.Clamp01(b.rimPower), Mathf.Max(b.rimPower, 1f)));
            Shader.SetGlobalVector(RimShapeId, new Vector4(b.rimWidth * 0.01f, b.rimSide, b.rimAbove, b.rimGap));
            Shader.SetGlobalVector(TopId, Linear(b.top, 1f, b.topPower));
            Shader.SetGlobalVector(BottomId, Linear(b.bottom, 1f));
            Shader.SetGlobalVector(LightId, new Vector4(b.byHeight, b.bySlope, b.saturation, b.spread));
            Shader.SetGlobalVector(HotId, Linear(b.hot, 1f, b.glow));
            Shader.SetGlobalVector(MidId, Linear(b.mid, 1f, b.glow));
            Shader.SetGlobalVector(DeepId, Linear(b.deep, 1f, b.glow));
            Shader.SetGlobalVector(BloodId, Linear(b.blood, b.bloodPower));
            Shader.SetGlobalVector(AmountId, new Vector4(b.amount, b.reach, b.lumps, b.bulge));
            Shader.SetGlobalVector(VeinsId, new Vector4(b.veins, b.veinWidth, b.black, b.pulse));
            Shader.SetGlobalVector(ClockId, new Vector4(clock * b.tempo, EnemyFrames.Smooth ? 0f : EnemyFrames.Rate));
            Boils(out Vector4 boil, out Vector4 moment);
            Shader.SetGlobalVector(BoilId, boil);
            Shader.SetGlobalVector(MomentId, moment);
        }

        /// <summary>Числа нарывов ровно такие, какие сейчас на экране. По ним же EnemyBoil считает попадание.</summary>
        internal static void Boils(out Vector4 boil, out Vector4 moment)
        {
            EnemyFlesh b = Book;
            boil = new Vector4(b.boils, b.boilSize, Mathf.Max(b.boilEvery, b.boilHold + 1.5f), b.boilHold);
            moment = new Vector4(clock, EnemyFrames.Smooth ? 0f : EnemyFrames.Rate, Mathf.Lerp(1f, b.boilAimed, Aimed));
        }

        private static Vector4 Linear(Color color, float w, float power = 1f)
        {
            Color c = color.linear * power;
            return new Vector4(c.r, c.g, c.b, w);
        }
    }
}
