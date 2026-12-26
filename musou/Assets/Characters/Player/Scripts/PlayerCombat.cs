using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Musou
{
    /// <summary>
    /// Ближний бой. ЛКМ ведёт серию катаны, а приёмы вокруг неё зависят от того, как и когда нажата кнопка:
    /// пауза после второго удара — «Сто порезов», удержание — бросок катаны, ЛКМ без катаны — ноги,
    /// ЛКМ в момент прилёта — «Возврат», ПКМ по застрявшей катане — «Гвоздик», ЛКМ на бегу — «Сквозняк» с пятью выходами,
    /// ЛКМ после уклонения «Сквозь» — «Ответ». ПКМ стреляет, а каким из пяти выстрелов, решает число ударов серии до него.
    /// Если ПКМ не отпускать, она прицеливается (PlayerAim), мир вязнет, а отпущенная кнопка стреляет навылет.
    /// Каждое нажатие ПКМ стоит один заряд (PlayerCharges), выстрелы в такт ударам ног бесплатны.
    /// Воздух лежит отдельно, в PlayerCombat.Air.cs.
    /// Перекат (PlayerDash) прерывает любой удар, кроме «Занавеса» до выстрела.
    /// Когда удар попадает и когда принимает следующее нажатие, берём из Combat.json аниматора,
    /// а силу, размах и урон — из списков ниже. Двигает героиню PlayerController: он спрашивает отсюда Velocity.
    /// </summary>
    [DefaultExecutionOrder(-5)] // после ввода, до PlayerController
    [RequireComponent(typeof(PlayerController), typeof(PlayerInputReader))]
    public sealed partial class PlayerCombat : MonoBehaviour
    {
        /// <summary>Одно касание. Первое в списке — для первых касаний удара, последнее — всегда для последнего.</summary>
        [Serializable]
        public sealed class Blow
        {
            [Tooltip("Дальность от центра героини, м")] public float reach = 2.6f;
            [Tooltip("Размах, градусы. 360 — вокруг себя")] public float arc = 200f;
            public int damage = 1;
            [Tooltip("Отталкивает, м/с")] public float push = 2.5f;
            [Tooltip("Подбрасывает, м/с. 0 — враг остаётся на ногах")] public float lift;
            [Tooltip("Трещина вперёд, м. 0 — без неё")] public float crack;
            [Tooltip("Хитстоп: на сколько секунд замирают героиня и задетые")] public float freeze = 0.04f;
            [Tooltip("Куда бьёт: 0 вперёд, 180 назад")] public float turn;
            [Tooltip("Сколько врагов задевает за раз. 0 — всех")] public int limit;
            [Tooltip("Только режет: враг прижат на месте, а весь урон получит с последним касанием удара")] public bool marks;
        }

        [Serializable]
        public sealed class Strike
        {
            [Tooltip("Имя состояния в аниматоре и в Combat.json")] public string name;
            public Blow[] blows;
            [Tooltip("С какой секунды клинок режет, а не замахивается: отсюда начинается след. 0 — со второй половины пути до касания, меньше нуля — не режет")] public float cutFrom;
            [Tooltip("Не подшагивает к цели")] public bool stays;
            [Tooltip("Насколько быстро её можно доворачивать во время удара, °/с")] public float steer;
            [Tooltip("На каком расстоянии от цели хочет оказаться, м. 0 — как у всех, см. «Доводка»")] public float gap;

            [NonSerialized] internal Timing timing;
        }

        public enum StrikePhase { None, Windup, Hold, Recover }

        [Serializable] private sealed class Timings { public Timing[] clips = Array.Empty<Timing>(); }
        [Serializable] internal sealed class Timing
        {
            public string name;
            public float seconds, next, hold, blend;
            public float[] hits, shots;
            public bool away; // катаны в руке нет
            public float intoFrom, intoPhase; // с какой секунды и на какую долю цикла перейти в бег
            public float leap;                // когда стопы отрываются
            public Curve[] curves;
            [NonSerialized] public float[] risen, gone; // на сколько метров клип поднял и продвинул её к этому кадру
            [NonSerialized] public float[] turned; // на сколько градусов клип уже повернул корень, покадрово
        }
        [Serializable] internal sealed class Curve { public string name; public float[] values; }

        [SerializeField, Tooltip("Combat.json от аниматора")] private TextAsset timings;
        [SerializeField] private Strike[] series =
        {
            new Strike { name = "Katana_1", cutFrom = 0.165f, blows = new[] { new Blow() } },
            new Strike { name = "Katana_2", blows = new[] { new Blow { arc = 150f, push = 6f, freeze = 0.05f } } },
            new Strike { name = "Katana_3", cutFrom = 0.165f, blows = new[]
            {
                new Blow { reach = 2.7f, arc = 360f, push = 1f, freeze = 0.03f },
                new Blow { reach = 3f, arc = 360f, push = 8f, lift = 4.5f, freeze = 0.06f },
            } },
            new Strike { name = "Katana_4", blows = new[] { new Blow { reach = 2.4f, arc = 130f, damage = 2, push = 3f, lift = 6.5f, crack = 5f, freeze = 0.11f } } },
        };

        [Header("Сто порезов: два удара, пауза, ЛКМ")]
        [SerializeField] private Strike flurry = new Strike
        {
            name = "Katana_Flurry", steer = 130f, blows = new[]
            {
                new Blow { reach = 3.6f, arc = 130f, damage = 0, push = 0.4f, freeze = 0f, limit = 5, marks = true },
                new Blow { reach = 4.4f, arc = 160f, damage = 3, push = 7f, lift = 5.5f, freeze = 0.14f },
            },
        };
        [SerializeField, Tooltip("Когда после начала второго удара нажатие считается паузой, с: от и до")] private Vector2 pause = new Vector2(0.42f, 1f);
        [SerializeField, Tooltip("Сколько порезов вспыхивает в воздухе за взмах, кроме тех, что на врагах")] private int airCuts = 3;

        [Header("Бросок: удержать ЛКМ на любом ударе")]
        [SerializeField] private Strike toss = new Strike { name = KatanaFlight.Move, cutFrom = 0.17f, stays = true, blows = Array.Empty<Blow>() };
        [SerializeField, Tooltip("Сколько держать кнопку, с")] private float holdTime = 0.28f;
        [SerializeField, Tooltip("Когда катана срывается с руки в клипе броска, с")] private float tossAt = 0.25f;
        [SerializeField, Tooltip("Как далеко летит, м: по цели вплотную и без цели")] private Vector2 tossRange = new Vector2(5f, 9f);

        [Header("Ноги: ЛКМ, пока катаны нет в руке")]
        [SerializeField] private Strike[] kicks =
        {
            new Strike { name = "Kick_1", blows = new[] { new Blow { reach = 2.1f, arc = 360f, push = 1.5f, lift = 2.6f, freeze = 0.04f } } },
            new Strike { name = "Kick_2", blows = new[] { new Blow { reach = 2.2f, arc = 110f, push = 9f, lift = 2.5f, freeze = 0.05f } } },
            new Strike { name = "Kick_3", blows = new[] { new Blow { reach = 2.5f, arc = 240f, damage = 2, push = 9f, lift = 5.5f, freeze = 0.08f } } },
        };
        [SerializeField, Tooltip("Дальность выстрелов в такт ударам ног, м")] private float shotRange = 11f;
        [SerializeField, Range(0f, 90f), Tooltip("Насколько в сторону пуля готова довернуться к цели, градусы")] private float shotAngle = 40f;
        [SerializeField] private int shotDamage = 1;
        [SerializeField, Tooltip("Отталкивает, м/с")] private float shotPush = 4f;

        [Header("Возврат: ЛКМ в момент прилёта катаны")]
        [SerializeField] private Strike catching = new Strike { name = "Katana_Catch", cutFrom = 0.11f, stays = true, blows = new[] { new Blow { reach = 3.6f, arc = 360f, damage = 2, push = 10f, lift = 5f, freeze = 0.09f } } };
        [SerializeField, Tooltip("За сколько секунд до прилёта и сколько после нажатие попадает в такт")] private Vector2 catchWindow = new Vector2(0.22f, 0.12f);
        [SerializeField, Tooltip("Нажатие раньше такта на столько секунд срывает возврат: молотить по кнопке не выйдет. 0 — прощать")] private float catchRush = 0.25f;

        [Header("Гвоздик: ПКМ, пока катана торчит в крупном враге")]
        [SerializeField] private Strike nail = new Strike { name = "Gun_Nail", stays = true, blows = new[] { new Blow { damage = 4, push = 3f, freeze = 0.1f } } };

        [Header("Пистолет: ПКМ. Номер выстрела — сколько ударов серии было до него")]
        [SerializeField] private Strike[] guns =
        {
            // Не глядя. Reach — дальность, arc — насколько в стороны ищет цель. Частые нажатия дают очередь.
            new Strike { name = "Gun_0", cutFrom = -1f, blows = new[] { new Blow { reach = 18f, arc = 120f, push = 4f, freeze = 0.04f } } },
            // Подброс.
            new Strike { name = "Gun_1", cutFrom = -1f, gap = 0.7f, blows = new[] { new Blow { reach = 2.4f, arc = 170f, push = 1.2f, lift = 13f, freeze = 0.07f } } },
            // Карусель: шесть пуль по кругу, каждый задетый получает одну.
            new Strike { name = "Gun_2", cutFrom = -1f, stays = true, blows = new[] { new Blow { reach = 4.6f, push = 9f, lift = 5f, freeze = 0.03f } } },
            // В упор: укол, выстрел в грудь и то, что вылетело из спины.
            new Strike { name = "Gun_3", cutFrom = 0.05f, gap = 1.9f, blows = new[]
            {
                new Blow { reach = 2.5f, arc = 80f, damage = 0, push = 0f, freeze = 0.05f },
                new Blow { reach = 2.4f, arc = 80f, damage = 5, push = 15f, lift = 5f, freeze = 0.12f },
                new Blow { reach = 6f, arc = 50f, push = 9f, lift = 4.5f, freeze = 0.06f },
            } },
            // Занавес: взрыв. Reach — радиус.
            new Strike { name = "Gun_4", cutFrom = -1f, stays = true, steer = 120f, blows = new[] { new Blow { reach = 4f, damage = 3, push = 9f, lift = 8f, freeze = 0.12f } } },
        };
        [SerializeField, Tooltip("«Занавес» взрывается не ближе и не дальше этого, м")] private Vector2 blastRange = new Vector2(3f, 9f);
        [SerializeField, Tooltip("Пуля не даёт упасть тому, кто в воздухе: подкидывает на столько, м/с")] private float juggle = 4.5f;

        [Header("Прицел: ПКМ зажата, выстрел по отпусканию")]
        [SerializeField, Tooltip("Reach — как далеко летит пуля. Бьёт всех на своём пути")] private Strike aimShot = new Strike { name = AimShot, cutFrom = -1f, stays = true, blows = new[] { new Blow { reach = 70f, damage = 8, push = 17f, lift = 4.5f, freeze = 0.07f } } };
        [SerializeField, Tooltip("Держит ПКМ дольше этого — прицел, отпустила раньше — обычный выстрел, а в воздухе «Дождь», с")] private float aimHold = 0.2f;
        [SerializeField, Range(0.05f, 1f), Tooltip("Темп мира в прицеле. 1 — не замедлять")] private float aimPace = 0.3f;
        [SerializeField, Tooltip("За сколько секунд мир замедляется")] private float aimSlowIn = 0.2f;
        [SerializeField, Tooltip("Шаг в прицеле, м/с: вбок, вперёд, назад. Подогнано под клипы Aim_L, Aim_F и Aim_B")] private Vector3 aimWalk = new Vector3(1.6f, 2f, 1.7f);
        [SerializeField, Tooltip("Выстрел из прицела в воздухе")] private Strike airAimShot = new Strike { name = AirAimShot, cutFrom = -1f, stays = true, blows = new[] { new Blow { reach = 70f, damage = 8, push = 17f, lift = 4.5f, freeze = 0.07f } } };
        [SerializeField, Tooltip("В прыжке прицелиться можно, когда взлёт замедлился до этой скорости, м/с. Раньше она ещё у самой земли")] private float airAimFrom = 6f;
        [SerializeField, Tooltip("Как быстро в воздухе гаснет набранная скорость: доля за секунду")] private float airAimBrake = 5f;

        [Header("Сквозняк: ЛКМ на бегу")]
        [SerializeField, Tooltip("Reach здесь — насколько в сторону от её пути достаёт клинок")] private Strike draft = new Strike
        {
            name = "Draft", cutFrom = 0.05f, stays = true, steer = 80f,
            blows = new[] { new Blow { reach = 1.35f, damage = 2, push = 5f, lift = 3.2f, freeze = 0.1f } },
        };
        [SerializeField, Tooltip("С какой скорости ЛКМ это «Сквозняк», м/с")] private float draftFrom = 7f;
        [SerializeField, Tooltip("Во сколько раз длиннее на каждой передаче: Бег, Разгон, Пуля")] private float[] draftStretch = { 1f, 1.33f, 1.78f };
        [SerializeField, Tooltip("С какой по какую секунду летит сквозь строй")] private Vector2 draftPass = new Vector2(0.04f, 0.33f);
        [SerializeField, Tooltip("До какой секунды ждём, что игрок выберет дальше. Не выбрал — разворот лицом к врагам")] private float draftWait = 0.53f;
        [SerializeField, Tooltip("Второй раньше чем через столько секунд выходит вдвое короче")] private float draftAgain = 0.6f;
        [SerializeField, Tooltip("Выход: держит вперёд")] private Strike draftRun = new Strike { name = "Draft_Run", stays = true, steer = 300f, blows = Array.Empty<Blow>() };
        [SerializeField, Tooltip("Выход: отпустил. Считается первым ударом серии")] private Strike draftTurn = new Strike { name = "Draft_Turn", stays = true, blows = Array.Empty<Blow>() };
        [SerializeField, Tooltip("Выход: ЛКМ. Это второй удар серии")] private Strike draftKatana = new Strike { name = "Draft_Katana", blows = new[] { new Blow { arc = 150f, push = 6f, freeze = 0.05f } } };
        [SerializeField, Tooltip("Выход: ПКМ, выстрел назад")] private Strike draftShot = new Strike { name = "Draft_Shot", stays = true, blows = Array.Empty<Blow>() };
        [SerializeField, Tooltip("Пуля этого выстрела")] private Blow draftBullet = new Blow { damage = 2, push = 9f, lift = 3f, freeze = 0.05f };
        [SerializeField, Tooltip("Выход: прыжок")] private Strike draftJump = new Strike { name = "Draft_Jump", stays = true, steer = 200f, blows = Array.Empty<Blow>() };

        [Header("Ответ: ЛКМ сразу после уклонения «Сквозь»")]
        [SerializeField] private Strike reply = new Strike { name = "Katana_Reply", stays = true, blows = new[] { new Blow { reach = 2.8f, arc = 110f, damage = 3, push = 7f, lift = 3f, freeze = 0.1f, turn = 180f } } };

        [Header("После боя: стряхивает клинок, крутит пистолет, задирает нос")]
        [SerializeField, Tooltip("Столько секунд стоит спокойно, и рядом никого. 0 — никогда")] private float restAfter = 1.2f;
        [SerializeField, Tooltip("Рядом это ближе стольких метров")] private float restRange = 8f;

        [Header("Отклик, секунды")]
        [SerializeField, Tooltip("Сколько помним нажатие, сделанное раньше времени")] private float buffer = 0.22f;
        [SerializeField, Tooltip("Через сколько после окна следующего удара бег прерывает позу")] private float runAfter = 0.15f;
        [SerializeField, Tooltip("Сколько серия помнит себя после выхода из позы")] private float memory = 0.4f;

        [Header("Доводка")]
        [SerializeField, Tooltip("Как далеко ищем цель, м")] private float aimRange = 4f;
        [SerializeField, Range(0f, 180f), Tooltip("Насколько в сторону готовы повернуться к цели, градусы")] private float aimAngle = 75f;
        [SerializeField, Tooltip("На каком расстоянии от цели хотим оказаться, м")] private float aimGap = 1.4f;
        [SerializeField, Tooltip("Самый длинный подшаг, м")] private float maxStep = 1.8f;
        [SerializeField, Range(0f, 1f), Tooltip("Сколько скорости бега уносим в первый удар")] private float carryOver = 0.6f;

        private const float TurnRate = 2400f; // градусов в секунду: первый удар попадает уже через 4 кадра
        private const float MinGap = 0.95f;   // ближе к цели не подъезжаем, чтобы не проходить её насквозь
        private const float CatchLead = 0.08f; // в клипе возврата катана приходит в руку на этой секунде
        private const float KickBeat = 0.1f;  // после третьего удара ногой катана прилетает через столько после окна
        private const float BleedLead = 0.42f; // кровь порезов сама раскрывается через столько: зовём её заранее
        public static readonly Vector3 Muzzle = new Vector3(0f, 0.088f, 0.36f); // срез ствола от середины рукояти

        private const float LiveTo = 4.2f;     // докуда вокруг неё все враги точно живые, а не нарисованные, м
        private const float ReplyRange = 3.2f; // дальше этого «Ответ» уже не достаёт

        // Подогнано под клипы пистолета, менять вместе с ними.
        private const float RapidFrom = 0.05f; // очередь повторяет «Не глядя» отсюда: так она не выходит из стойки
        private const float CarouselFrom = -74f, CarouselStep = -69f; // куда смотрит ствол в «Карусели»: первый выстрел и шаг, градусы
        private const float HookAt = 0.765f, HookRate = 24f; // на каком месте клинка сидит насаженный, м от рукояти, и как быстро его туда тянет, м/с
        private const float MatchFrom = 0.17f, FlameFrom = 0.26f; // «Занавес»: чиркнула стволом по клинку, загорелось

        /// <summary>Имя выстрела из прицела.</summary>
        public const string AimShot = "Aim_Shot";
        private const string AirAimShot = "Air_Aim_Shot";
        private const float AimRaised = 0.13f; // за столько в начале прицела рука поднимается из любой позы
        private const float AimPlant = 0.24f; // столько в начале прицела стоит на месте: ноги ещё переставляются

        private const float DraftDeaf = 0.12f; // дребезг и двойной щелчок в начале «Сквозняка» за выбор выхода не считаем
        private const float DraftTired = 0.3f; // к концу повторного «Сквозняка» от скорости остаётся столько

        private static readonly int AttackSpeedId = Animator.StringToHash("AttackSpeed");
        private static readonly int AttackSideId = Animator.StringToHash("AttackSide");
        private static readonly int AttackRiseId = Animator.StringToHash("AttackRise");
        private static readonly int AimXId = Animator.StringToHash("AimX"), AimYId = Animator.StringToHash("AimY"), AimRateId = Animator.StringToHash("AimRate");

        private readonly List<EnemyBody> hurt = new List<EnemyBody>();
        private readonly Dictionary<EnemyBody, int> cuts = new Dictionary<EnemyBody, int>(); // кого уже порезали «Сто порезов»

        private PlayerController player;
        private PlayerInputReader input;
        private PlayerWeapons weapons;
        private KatanaFlight flight;
        private StrikeLines lines;
        private EnemyCrowd crowd;
        private Animator animator;
        private PlayerAim aim;
        private PlayerCharges charges;
        private PlayerEffects effects;
        private PlayerCamera view;

        // Прицел живёт как удар без касаний: длится, пока держат кнопку, и его можно прервать чем угодно.
        private readonly Strike aiming = new Strike
        {
            name = "Aim", cutFrom = -1f, stays = true, blows = Array.Empty<Blow>(),
            timing = new Timing { name = "Aim", seconds = float.PositiveInfinity, hold = float.PositiveInfinity, hits = Array.Empty<float>(), shots = Array.Empty<float>() },
        };
        // То же в воздухе: лежит боком и висит, пока держат кнопку.
        private readonly Strike hanging = new Strike
        {
            name = "Air_Aim", cutFrom = -1f, stays = true, blows = Array.Empty<Blow>(),
            timing = new Timing { name = "Air_Aim", seconds = float.PositiveInfinity, hold = float.PositiveInfinity, hits = Array.Empty<float>(), shots = Array.Empty<float>() },
        };
        private const float AirAimSettled = 0.4f; // вход Air_Aim_In кончился, дальше петля Air_Aim
        private const float AirAimDown = 29f; // настолько ствол в клипе и так смотрит вниз, градусы
        private float fall;    // остаток взлёта или падения, с которым она зависла, м/с вверх
        private Vector3 drift; // и скорость по земле, она тоже гаснет
        private Vector3 stroll; // шаг в прицеле, относительно взгляда
        private bool strolling;

        private Strike strike; // текущий, а между ударами последний
        private int nextBlow, nextShot, landed;
        private float time, sinceBegan = 99f, sinceEnd = 99f, frozen;
        private float sincePress = 99f, sinceShot = 99f, sinceDown = 99f, held, shotHeld, replyLeft;
        private bool undecided; // ПКМ нажата, и ещё неясно, выстрел это или прицел: решится, когда её отпустят или передержат
        private bool holdSpent, tossed, bled, catchAsked, rushed;
        private EnemyBody replyTo;
        private EnemyBody hooked; // насажен на клинок в «В упор»
        private readonly HashSet<EnemyBody> swept = new HashSet<EnemyBody>(); // кого уже задели «Карусель» и «Дождь»
        private bool sparked; // это нажатие свои эффекты уже запустило
        private float aimYaw, stepSpeed;
        private Vector3 carry;
        private EnemyBody target;

        private enum Exit { None, Katana, Shot, Jump }
        private Exit exit;              // что игрок нажал во время «Сквозняка», считается последнее
        private float sinceDraft = 99f; // сколько прошло после прошлого
        private float entry, stretch = 1f, baseYaw;
        private bool tired, hushed, reaped;
        private Vector3 passFrom, passLast;

        public bool IsAttacking { get; private set; }
        /// <summary>Имя текущего удара. null, если сейчас не бьёт.</summary>
        public string StrikeName => IsAttacking ? Known(strike) : null;
        /// <summary>Для огня, крови и камеры выстрел из прицела один, стоит она или висит.</summary>
        private string Known(Strike s) => s == airAimShot ? AimShot : s == hanging ? aiming.name : s.name;
        /// <summary>Замах длится до последнего касания: в «Сто порезов» это весь град, а поза идёт после удара сверху.</summary>
        public StrikePhase Phase => !IsAttacking ? StrikePhase.None
            : strike == nailFall ? StrikePhase.Hold
            : nextBlow < strike.timing.hits.Length ? StrikePhase.Windup
            : time < strike.timing.hold ? StrikePhase.Hold : StrikePhase.Recover;
        /// <summary>
        /// Касание: имя удара, номер касания, сколько врагов задето (бывает и ноль). Кроме ударов сюда приходят
        /// Gun_Shot (выстрел в такт), Draft_Hush (тишина перед щелчком «Сквозняка»), Katana_Spin (диск рубит в полёте), Katana_Stuck (застряла) и Katana_Home (вернулась в руку).
        /// </summary>
        public event Action<string, int, int> Contacted;
        /// <summary>
        /// Выстрелила по ПКМ: в кого (пусто — ни в кого) и куда пришлась пуля. Один раз на выстрел, сколько бы пуль в нём ни было.
        /// Выстрелы в такт ударам ног сюда не приходят. По этому событию дают залп роботы.
        /// </summary>
        public event Action<EnemyBody, Vector3> Fired;
        /// <summary>
        /// Клинок уже режет, а не замахивается. Замах ведёт клинок в другую сторону, и след от него ломался бы зигзагом,
        /// а возврат из позы в стойку это уже не удар.
        /// Летящая катана режет всё время.
        /// </summary>
        public bool IsCutting => flight.IsSpinning || (IsAttacking && !flight.IsAway && !strike.timing.away && strike.timing.hits.Length > 0
            && strike.cutFrom >= 0f && time >= (strike.cutFrom > 0f ? strike.cutFrom : strike.timing.hits[0] * 0.5f)
            && time < (strike == guns[3] ? strike.timing.hits[0] + 0.06f : strike.timing.hold)); // в «В упор» клинок колет, а дальше просто держит
        /// <summary>Скорость по земле, которую задаёт удар.</summary>
        public Vector3 Velocity { get; private set; }
        /// <summary>Удар уже попал и отпускает: можно прыгнуть или ударить дальше.</summary>
        public bool CanLeave => !IsAttacking || (frozen <= 0f && time >= strike.timing.next && strike != draft);
        /// <summary>Перекат прерывает всё, даже замах и хитстоп. Не пускают его только «Сквозняк» до щелчка и «Занавес» до выстрела.</summary>
        public bool CanBreak => !IsAttacking || (strike == draft ? nextBlow > 0 && frozen <= 0f : strike != guns[4] || nextShot > 0);
        /// <summary>
        /// Тяжёлый приём, который удар обычного врага не сбивает: последний удар серии, «Сто порезов», «В упор», «Занавес» и выстрел
        /// из прицела, а ещё всё, что ведёт её по воздуху. Пока он не попал, её только качает. Остальные удары пропущенный кулак обрывает.
        /// </summary>
        public bool StandsFirm => IsAttacking && !CanLeave && (strike == series[series.Length - 1] || strike == flurry || strike == guns[3] || strike == guns[4]
            || strike == aimShot || strike == airAimShot || strike == nailLand || Soars);
        /// <summary>«Сквозняк»: клинок неподвижен, режет её собственная скорость.</summary>
        public bool RidesBlade => IsAttacking && strike == draft;
        /// <summary>«Сквозняк» и выходы, после которых она бежит дальше. Для камеры бег не прерывался.</summary>
        public bool IsDrafting => IsAttacking && (strike == draft || strike == draftRun || strike == draftJump);
        /// <summary>Разгон переживает удар: «Сквозняк» и «Взмыв» его сохраняют, если кого-то задели. Пока рез не раскрылся, ждём.</summary>
        public bool KeepsGear => (IsDrafting && (reaped || (strike == draft && nextBlow == 0))) || KeepsGearAloft;
        /// <summary>Катаны нет в руке: летит или торчит во враге.</summary>
        public bool IsKatanaAway => flight.IsAway;
        /// <summary>Целится: ПКМ зажата, выстрела ещё не было.</summary>
        public bool IsAiming => IsAttacking && (strike == aiming || strike == hanging);
        /// <summary>По воздуху её ведёт приём или прицел: гравитации нет, высоту ведёт клип, скорость вверх лежит в Rise.</summary>
        public bool Floats => IsAttacking && (strike == hanging || strike == airAimShot || Soars);
        public float Rise { get; private set; }
        /// <summary>Наклон висящего тела вслед за взглядом, градусы: плюс — головой вперёд. Без него поясница гнулась бы одна.</summary>
        public float Pitch { get; private set; }
        /// <summary>Сколько врагов задето с начала игры.</summary>
        public int Landed => landed;
        /// <summary>Докуда достаёт обычная серия, м. Дальше начинается работа роботов.</summary>
        public float BladeReach
        {
            get
            {
                float far = 0f;
                foreach (Strike s in series)
                    foreach (Blow blow in s.blows) far = Mathf.Max(far, blow.reach);
                return far + Wider;
            }
        }

        // ───────── Простые карточки, ставит PlayerPerks ─────────

        /// <summary>«Размах»: на столько метров дальше достаёт каждый её удар: катана, ноги, брошенный клинок, волны. Пуль и взрывов не касается.</summary>
        public float Wider { get; set; }
        /// <summary>«Тяжёлая рука»: обычный враг умирает с одного удара.</summary>
        public bool IsHeavy { get; set; }

        /// <summary>Урон с «Тяжёлой рукой». Крупного она не касается.</summary>
        public int Harm(EnemyBody enemy, int damage) => IsHeavy && damage > 0 && !enemy.IsBig ? Mathf.Max(damage, enemy.Health) : damage;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            input = GetComponent<PlayerInputReader>();
            weapons = GetComponent<PlayerWeapons>();
            flight = GetComponent<KatanaFlight>();
            lines = GetComponent<StrikeLines>();
            aim = GetComponent<PlayerAim>();
            charges = GetComponent<PlayerCharges>();
            effects = GetComponent<PlayerEffects>();
            animator = GetComponentInChildren<Animator>();

            Timing[] all = JsonUtility.FromJson<Timings>(timings.text).clips;
            foreach (Strike s in series) Bind(s, all);
            foreach (Strike s in kicks) Bind(s, all);
            foreach (Strike s in guns) Bind(s, all);
            Bind(aimShot, all);
            Bind(airAimShot, all);
            Bind(flurry, all);
            Bind(toss, all);
            Bind(catching, all);
            Bind(nail, all);
            Bind(reply, all);
            Bind(draft, all);
            Bind(draftRun, all);
            Bind(draftTurn, all);
            Bind(draftKatana, all);
            Bind(draftShot, all);
            Bind(draftJump, all);
            BindAir(all);

            flight.Struck += victims => Touch("Katana_Spin", 0, victims);
            flight.Stuck += () => Touch("Katana_Stuck", 0, 1);
            flight.Landed += () => Touch("Katana_Home", 0, 1);
        }

        private void Start()
        {
            crowd = FindFirstObjectByType<EnemyCrowd>();
            view = FindFirstObjectByType<PlayerCamera>();
        }

        private static void Bind(Strike strike, Timing[] all)
        {
            Timing timing = Array.Find(all, t => t.name == strike.name) ?? throw new InvalidOperationException("В Combat.json нет удара " + strike.name);
            strike.timing = timing;
            if (timing.hits == null) timing.hits = Array.Empty<float>();
            if (timing.shots == null) timing.shots = Array.Empty<float>();
            // Поворот корня берём прямо из файла: через аниматор он на переходе между клипами недобирает градусы.
            Curve turn = timing.curves != null ? Array.Find(timing.curves, c => c.name == "AttackTurn") : null;
            if (turn != null)
            {
                timing.turned = new float[turn.values.Length + 1];
                for (int i = 0; i < turn.values.Length; i++) timing.turned[i + 1] = timing.turned[i] + turn.values[i] / 60f;
            }
            timing.risen = Path(timing.curves, "AttackRise");
            timing.gone = Path(timing.curves, "AttackSpeed");
            timing.curves = null;
        }

        private void OnDisable()
        {
            if (animator != null) animator.speed = 1f;
            if (flight != null) flight.Drop();
            IsAttacking = false;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            Roll(dt);
            Listen(dt);
            ListenAloft(dt);
            // Пока она дерётся ногами, катана ждёт в дальней точке. Третий удар зовёт её сам, см. Begin.
            flight.Waits = IsAttacking && (strike == kicks[0] || strike == kicks[1]) && time < strike.timing.next + buffer;
            flight.Step(dt);

            if (frozen > 0f)
            {
                frozen -= dt;
                Velocity = Vector3.zero;
                Rise = 0f;
                if (frozen > 0f) return;
                animator.speed = 1f;
            }

            if (Launches() || Chases() || Soars)
            {
                Soar(dt);
                return;
            }
            if (player.IsAirborne)
            {
                Hang(dt);
                return;
            }
            airStep = 0;
            Flaunt(dt);
            if (!player.CanStrike || Floats) // Floats на земле: опустилась на неё, пока висела
            {
                Leave();
                return;
            }

            if (IsAttacking) Advance(dt);
            else sinceEnd += dt;

            // Прыжок важнее удара, нажатого заранее: иначе из серии не выпрыгнуть.
            bool jumping = input.JumpPressed || player.WantsJump;
            if (IsAttacking && strike == draft) ChooseExit();
            else if (!jumping && Answer()) { }
            else if (IsAttacking && !IsAiming && time >= strike.timing.next + runAfter && player.Heading.sqrMagnitude > 0.01f)
            {
                Leave();
                animator.CrossFadeInFixedTime("Move", 0.1f);
            }

            if (IsAiming)
            {
                // Отпустила сразу, как только начала целиться: стреляет, когда рука дошла, а не от бедра.
                if (input.ShotHeld || time < AimRaised) Steady(dt);
                else Loose();
            }
            else if (IsAttacking && frozen <= 0f) Drive(dt);
        }

        /// <summary>Насаженного на клинок ведём после аниматора: иначе он отстаёт от клинка на кадр.</summary>
        private void LateUpdate()
        {
            Ferry(Time.deltaTime);
            if (hooked == null) return;
            if (!IsAttacking || strike != guns[3] || !hooked.IsAlive)
            {
                hooked = null;
                return;
            }
            if (hooked.IsBig) return; // такого не сдвинуть
            Transform blade = weapons.Sword;
            Vector3 now = hooked.transform.position, want = blade.position + blade.forward * HookAt;
            want.y = now.y;
            hooked.Drag(Vector3.MoveTowards(now, want, HookRate * Time.deltaTime), 0.15f);
        }

        /// <summary>Закончить удар. Позу дальше ведёт тот, кто прервал.</summary>
        public void Leave()
        {
            if (!IsAttacking) return;
            if (strike == draft && nextBlow == 0 && cuts.Count > 0)
            {
                // Слетела с края, не доехав: кого задела, те всё равно разрезаны.
                Land(0);
                frozen = 0f;
                animator.speed = 1f;
            }
            if (strike == draft) sinceDraft = 0f;
            IsAttacking = false;
            sinceEnd = 0f;
            target = null;
            if (cuts.Count > 0) lines.Drop();
            cuts.Clear();
        }

        /// <summary>Перекат оборвал удар. Нажатия до него забыты, нажатые в кувырке сработают после.</summary>
        public void Break()
        {
            sincePress = sinceShot = 99f;
            undecided = false;
            sinceBegan = 99f; // перекат это не пауза: после него серия идёт дальше, а не в «Сто порезов»
            catchAsked = false;
            Leave();
            if (frozen <= 0f) return;
            frozen = 0f;
            animator.speed = 1f;
        }

        /// <summary>«Сквозь» удался: столько секунд ЛКМ бьёт «Ответом», уколом назад во врага, который промахнулся.</summary>
        public void OfferReply(float seconds, EnemyBody enemy)
        {
            replyLeft = seconds;
            replyTo = enemy;
        }

        // ───────── Нажатия ─────────

        private void Listen(float dt)
        {
            if (!player.HoldsPresses) // нажатое в кувырке сработает, как только она встанет на ноги
            {
                sincePress += dt;
                sinceShot += dt;
                sinceDown += dt;
            }
            sinceBegan += dt;
            sinceDraft += dt;
            replyLeft -= dt;
            // Ушла от него или он уже упал: колоть назад некого.
            if (replyLeft > 0f && (replyTo == null || !replyTo.IsAlive || (player.CanStrike && (replyTo.transform.position - transform.position).sqrMagnitude > ReplyRange * ReplyRange))) replyLeft = 0f;
            // Зарядов нет: щёлкнула вхолостую, и для серии этого нажатия не было.
            if (input.ShotPressed && !player.IsDead)
            {
                undecided = charges == null || charges.Press();
                if (undecided) sinceDown = shotHeld = 0f;
            }
            // Стреляет, когда кнопку отпустили: пока держит, это может оказаться прицел, и лишнего выстрела перед ним быть не должно.
            bool shoots = undecided && !input.ShotHeld;
            if (shoots) undecided = false;
            if (IsAttacking && strike == draft && time > DraftDeaf)
            {
                if (shoots) exit = Exit.Shot;
                if (input.AttackPressed) exit = Exit.Katana;
                if (input.JumpPressed) exit = Exit.Jump;
                if (input.AttackPressed || input.JumpPressed) undecided = false; // решает последнее нажатие
            }
            if (shoots) sinceShot = 0f;
            held = input.AttackHeld ? held + dt : 0f;
            shotHeld = input.ShotHeld && (charges == null || !charges.IsDud) ? shotHeld + dt : 0f;
            if (!input.AttackPressed) return;

            sincePress = held = 0f;
            holdSpent = false;
            if (flight.IsReturning)
            {
                if (flight.ArrivesIn > catchWindow.x) rushed |= flight.ArrivesIn <= catchWindow.x + catchRush;
                else catchAsked = !rushed;
            }
            else if (!flight.IsAway && flight.SinceHome <= catchWindow.y) catchAsked = !rushed;
        }

        private bool IsHeld => held >= holdTime && !holdSpent;

        /// <summary>Списывает заряд за зажатую ПКМ, второй раз за то же нажатие не берёт: прицел после удара возвращается даром.</summary>
        private bool Pay() => charges == null || charges.Pay();
        /// <summary>Списывает заряд за короткое нажатие.</summary>
        private bool Spend() => charges == null || charges.Spend();

        /// <summary>Отвечает на нажатия: начинает следующий удар, если он уже можно. true — ответила или ждёт такта.</summary>
        private bool Answer()
        {
            if (frozen > 0f) return false;
            bool pressed = sincePress <= buffer;

            if (catchAsked)
            {
                // Ловить можно и посреди удара ногой, лишь бы он уже попал.
                bool free = CanLeave || nextBlow > 0;
                if (flight.IsReturning && flight.ArrivesIn > CatchLead) return free;
                if (flight.IsReturning || flight.SinceHome <= catchWindow.y)
                {
                    if (!free) return false;
                    Begin(catching, flight.IsReturning ? Mathf.Max(CatchLead - flight.ArrivesIn, 0f) : CatchLead);
                    return true;
                }
                catchAsked = false;
            }

            if (flight.IsStuck && IsHeld)
            {
                holdSpent = true;
                flight.Recall();
            }
            if (!CanLeave) return false;
            // Держит ПКМ: прицел. Новое нажатие ЛКМ важнее.
            if (aim != null && !IsAiming && !Shoots && !pressed && shotHeld >= aimHold && Pay())
            {
                Raise();
                return true;
            }

            if (flight.IsAway)
            {
                if (flight.IsStuck && sinceShot <= buffer && Spend()) Begin(nail);
                else if (Shoots && Spend()) BeginShot(0);
                // Катана вот-вот вернётся: ногой уже не бьём, нажатие подождёт и начнёт серию.
                else if (pressed && flight.ArrivesIn > catchWindow.x) Begin(kicks[Follows(kicks, out int kick) ? (kick + 1) % kicks.Length : 0]);
                else return false;
                return true;
            }

            // Какой выстрел, решает миг нажатия, а не отпускания: серия не должна остыть, пока палец на кнопке.
            if (Shoots && Spend()) BeginShot(Follows(series, out int struck, sinceDown) ? struck + 1 : 0);
            else if (pressed && replyLeft > 0f) Begin(reply);
            else if (IsAttacking && IsHeld) Begin(toss);
            else if (pressed)
            {
                bool goesOn = Follows(series, out int step);
                bool fast = !IsAttacking && !player.IsTurning && player.PlanarVelocity.magnitude >= draftFrom;
                // Пауза после второго удара меняет третий. Окно длиннее памяти серии, поэтому смотрим на начало удара.
                bool paused = step == 1 && sinceBegan >= pause.x && sinceBegan <= pause.y;
                if (paused && (goesOn || !fast)) Begin(flurry);
                else if (goesOn) Begin(series[(step + 1) % series.Length]);
                else Begin(fast ? draft : series[0]);
            }
            else return false;
            return true;
        }

        /// <summary>ПКМ нажата, и нажата позже, чем ЛКМ.</summary>
        private bool Shoots => sinceShot <= buffer && sinceDown < sincePress;

        private void BeginShot(int number)
        {
            bool rapid = number == 0 && IsAttacking && strike == guns[0];
            Begin(guns[Mathf.Min(number, guns.Length - 1)], rapid ? RapidFrom : 0f);
        }

        // ───────── Прицел ─────────

        private void Raise()
        {
            if (cuts.Count > 0) lines.Drop();
            cuts.Clear();
            undecided = false;
            // После выстрела рука уже поднята, из любой другой позы ей нужно чуть больше времени.
            bool raised = IsAttacking && Array.IndexOf(guns, strike) >= 0;
            strike = aiming;
            sparked = false;
            IsAttacking = true;
            time = sinceBegan = 0f;
            sincePress = sinceShot = 99f;
            nextBlow = nextShot = 0;
            hooked = target = null;
            stroll = Vector3.zero;
            strolling = false;
            animator.CrossFadeInFixedTime("Aim_In", raised ? 0.07f : AimRaised);
        }

        /// <summary>Держит прицел: корпус идёт за взглядом, ноги шагают в любую сторону, мир вязнет.</summary>
        private void Steady(float dt)
        {
            float yaw = Watch(dt);
            Quaternion ahead = Quaternion.Euler(0f, yaw, 0f);
            Vector3 wish = time < AimPlant ? Vector3.zero : Quaternion.Inverse(ahead) * player.Heading;
            stroll = Vector3.MoveTowards(stroll, wish * StrollPace(wish), 16f * dt);
            Velocity = ahead * stroll;
            float speed = stroll.magnitude;
            bool walks = speed > (strolling ? 0.1f : 0.3f);
            if (walks)
            {
                Vector3 way = stroll / speed;
                float ease = strolling ? 0.07f : 0f;
                animator.SetFloat(AimXId, way.x, ease, dt);
                animator.SetFloat(AimYId, way.z, ease, dt);
                animator.SetFloat(AimRateId, speed / StrollPace(way), ease, dt);
            }
            if (walks != strolling)
            {
                strolling = walks;
                animator.CrossFadeInFixedTime(walks ? "Aim_Walk" : "Aim", 0.15f);
            }

        }

        /// <summary>Корпус идёт за взглядом, мир вязнет, прицел ищет цель. Возвращает, куда смотрит игрок.</summary>
        private float Watch(float dt)
        {
            float yaw = view != null ? view.Yaw : Quaternion.LookRotation(Look()).eulerAngles.y;
            transform.rotation = Quaternion.Euler(0f, Mathf.LerpAngle(transform.eulerAngles.y, yaw, 1f - Mathf.Exp(-22f * dt)), 0f);
            // «Сквозь» замедляет сильнее, его не перебиваем.
            float slow = Mathf.Lerp(1f, aimPace, Mathf.SmoothStep(0f, 1f, time / Mathf.Max(aimSlowIn, 0.01f)));
            if (WorldTime.Pace >= slow - 0.001f) WorldTime.Slow(slow, 0.05f, 0.3f);
            aim.Look(aimShot.blows[0].reach);
            return yaw;
        }

        /// <summary>Просто летит или висит в прицеле. Отсюда начинаются все приёмы в воздухе.</summary>
        private void Hang(float dt)
        {
            if (!Floats) Leave(); // слетела с края посреди удара
            if (AnswerAloft() && Soars)
            {
                Soar(dt);
                return;
            }
            if (!Floats) return;
            float before = time;
            time += dt;
            fall *= Mathf.Exp(-12f * dt);
            Rise = animator.GetFloat(AttackRiseId) + fall;
            if (strike == hanging)
            {
                if (before < AirAimSettled && time >= AirAimSettled) animator.CrossFadeInFixedTime("Air_Aim", 0.05f);
                drift *= Mathf.Exp(-airAimBrake * dt);
                Velocity = drift;
                if (!input.ShotHeld)
                {
                    Loose();
                    return;
                }
                Watch(dt);
                float below = -Mathf.Asin(Mathf.Clamp(aim.Way.y, -1f, 1f)) * Mathf.Rad2Deg;
                Pitch = Mathf.Lerp(Pitch, Mathf.Clamp((below - AirAimDown) * 0.6f, -40f, 25f), 1f - Mathf.Exp(-9f * dt));
                return;
            }
            Pitch *= Mathf.Exp(-9f * dt);
            Velocity = transform.forward * animator.GetFloat(AttackSpeedId);
            if (time < strike.timing.hold) return;
            Leave(); // сальто от отдачи докрутила, дальше обычное падение
            animator.CrossFadeInFixedTime("Jump_Air", 0.12f);
        }

        /// <summary>Зависает и целится.</summary>
        private void Hover()
        {
            if (cuts.Count > 0) lines.Drop();
            cuts.Clear();
            undecided = false;
            strike = hanging;
            sparked = false;
            IsAttacking = true;
            time = sinceBegan = 0f;
            sincePress = sinceShot = 99f;
            nextBlow = nextShot = 0;
            hooked = target = null;
            fall = player.VerticalSpeed;
            drift = player.PlanarVelocity;
            Pitch = 0f;
            animator.CrossFadeInFixedTime("Air_Aim_In", 0.06f);
        }

        /// <summary>С какой скоростью она шагает в эту сторону. Наискось — посередине.</summary>
        private float StrollPace(Vector3 way)
        {
            float side = way.x / aimWalk.x, along = way.z / (way.z > 0f ? aimWalk.y : aimWalk.z), size = Mathf.Sqrt(side * side + along * along);
            return size > 0.0001f ? 1f / size : 0f;
        }

        /// <summary>Отпустила ПКМ. Пуля уходит в тот же кадр, клип играет уже отдачу.</summary>
        private void Loose()
        {
            Strike shot = strike == hanging ? airAimShot : aimShot;
            Blow blow = shot.blows[0];
            aim.Look(blow.reach);
            Vector3 from = weapons.Gun.position + weapons.Gun.rotation * Muzzle, way = (Sighted(out Vector3 boil) ? boil : aim.Point) - from; // прицел на нарыве, а пуля идёт от ствола, чуть сбоку: наводим её на него
            // Враг вплотную, ближе ствола: стреляем просто туда, куда смотрим.
            way = way.sqrMagnitude > 0.36f && Vector3.Dot(way, aim.Way) > 0f ? way.normalized : aim.Way;
            float reach = Physics.Raycast(from, way, out RaycastHit wall, blow.reach, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player") ? wall.distance : blow.reach;

            Begin(shot);
            nextBlow = nextShot = 1;
            // От плеча, а не от ствола: кто стоит вплотную, тому тоже достанется.
            aim.Pierce(from - way * 0.8f, way, reach + 0.8f, hurt);
            var flat = new Vector3(way.x, 0f, way.z);
            flat = flat.sqrMagnitude > 0.0001f ? flat.normalized : transform.forward;
            boils.RemoveAll(b => Vector3.Dot(b.At - from, way) > reach + b.Size + 0.3f); // виден, но от ствола за углом
            foreach (Boil b in boils) hurt.Remove(b.Host);
            Spark(PressKey.Shot, boils.Count > 0 ? boils[0].Host : Closest(aim.Point), flat);
            foreach (EnemyBody enemy in hurt) Pierce(enemy, flat, blow, 0);
            foreach (Boil b in boils) Pop(b, flat);
            int victims = hurt.Count + boils.Count;
            lines.Shot(weapons.Gun, Muzzle, from + way * reach);
            landed += hurt.Count;
            Touch(AimShot, 0, victims);
            Fired?.Invoke(hurt.Count > 0 ? hurt[0] : boils.Count > 0 ? boils[0].Host : null, boils.Count > 0 ? boils[0].At : aim.Point);
            Freeze(boils.Count > 0 ? boilBlast.freeze : victims > 0 ? blow.freeze : blow.freeze * 0.5f);
            // Первые мгновения полёт видно, а взрыву нужно чуть дольше: волна успевает разойтись на глазах.
            if (WorldTime.Pace >= aimPace - 0.001f) WorldTime.Slow(aimPace, boils.Count > 0 ? 0.32f : 0.16f, boils.Count > 0 ? 0.5f : 0.4f);
        }

        /// <summary>Продолжается ли цепочка: какой удар из списка был последним и не застоялась ли она.</summary>
        /// <param name="ago">Сколько секунд назад нажали: серия живая, если была живой тогда.</param>
        private bool Follows(Strike[] chain, out int index, float ago = 0f)
        {
            // Выходы из «Сквозняка» стоят в серии на месте первого и второго удара.
            Strike last = strike == draftTurn ? series[0] : strike == draftKatana ? series[1] : strike;
            index = last == null ? -1 : Array.IndexOf(chain, last);
            return index >= 0 && (IsAttacking ? time <= strike.timing.hold + memory + ago : sinceEnd <= memory + ago);
        }

        // ───────── Сквозняк ─────────

        /// <summary>Скольжение кончилось. Куда дальше, решает то, что игрок нажал или держит.</summary>
        private void ChooseExit()
        {
            if (frozen > 0f || time < draft.timing.next) return;
            if (undecided && shotHeld < aimHold && time < draftWait) return; // ПКМ ещё нажата: выстрел назад или прицел
            bool steers = player.Heading.sqrMagnitude > 0.01f;
            if (exit == Exit.Jump) Begin(draftJump);
            else if (exit == Exit.Shot && Spend()) Begin(draftShot);
            else if (exit == Exit.Katana) Begin(draftKatana);
            else if (steers && Vector3.Angle(transform.forward, player.Heading) <= 100f) Begin(draftRun);
            else if (steers || time >= draftWait) Begin(draftTurn);
        }

        /// <summary>Помечает всех, сквозь кого прошла за кадр. Они застывают и узнают о резе вместе с щелчком.</summary>
        private void Pass()
        {
            Vector3 now = transform.position;
            float wide = draft.blows[0].reach + Wider + EnemyBody.Radius;
            if (crowd != null) crowd.Wake(passLast, now, wide);
            for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (!enemy.CanBeHit || cuts.ContainsKey(enemy)) continue;
                Vector3 at = enemy.transform.position, path = now - passLast, offset = at - passLast;
                if (Mathf.Abs(offset.y) > 1.7f) continue;
                path.y = offset.y = 0f;
                float square = path.sqrMagnitude;
                offset -= path * (square > 0.000001f ? Mathf.Clamp01(Vector3.Dot(offset, path) / square) : 0f);
                if (offset.magnitude > wide) continue;
                cuts[enemy] = 1;
                enemy.Daze(draft.timing.hits[0] - time + 0.15f);
            }
            passLast = now;
        }

        /// <summary>Тишина перед щелчком: сквозь весь строй повисает один тонкий порез.</summary>
        private void Hush()
        {
            hushed = true;
            if (cuts.Count == 0) return;
            Vector3 blade = Vector3.up * 1.05f - transform.right * 0.45f;
            lines.Cut(passFrom + blade, transform.position + blade + transform.forward * 0.6f, 2f);
            Touch("Draft_Hush", 0, cuts.Count);
        }

        // ───────── Удар ─────────

        private void Begin(Strike next, float from = 0f)
        {
            if (IsAttacking && strike == draft) sinceDraft = 0f;
            if (next == draft)
            {
                entry = player.PlanarVelocity.magnitude;
                stretch = draftStretch.Length > 0 ? draftStretch[Mathf.Min(player.Gear, draftStretch.Length - 1)] : 1f;
                tired = sinceDraft < draftAgain;
                exit = Exit.None;
                hushed = reaped = false;
                passFrom = passLast = transform.position;
                SpeedLinesFx.Burst(tired ? 0.5f : 0.9f);
            }
            else if (!reaped) stretch = 1f; // промах: разгон уже потерян, выход обычной длины
            baseYaw = transform.eulerAngles.y;
            carry = IsAttacking || next.stays ? Vector3.zero : player.PlanarVelocity * carryOver;
            if (cuts.Count > 0) lines.Drop();
            cuts.Clear();
            strike = next;
            sparked = false;
            IsAttacking = true;
            time = from;
            sinceBegan = 0f;
            sincePress = sinceShot = 99f;
            nextBlow = nextShot = 0;
            hooked = null;
            swept.Clear();
            tossed = bled = catchAsked = false;
            if (next == toss)
            {
                holdSpent = true;
                rushed = false;
            }
            if (Array.IndexOf(kicks, next) >= 0) rushed = false;
            if (next == reply) replyLeft = 0f;
            // Третий удар ногой зовёт катану обратно: она прилетит в такт, как раз под следующее нажатие.
            if (next == kicks[kicks.Length - 1] && !flight.IsStuck) flight.Recall(next.timing.next + KickBeat);

            Vector3 wish = player.Heading.sqrMagnitude > 0.01f ? player.Heading : transform.forward;
            if (next == nail) target = flight.Host;
            else if (next == draft)
            {
                // Летит туда, куда бежит. Стик успевает подправить, но не развернуть.
                target = null;
                Vector3 course = player.PlanarVelocity;
                if (Vector3.Angle(course, wish) > 60f) wish = course;
            }
            else if (next == reply || next == catching || next == draftRun || next == draftTurn || next == draftShot || next == draftJump || next == aimShot || next == airAimShot || next == nailLand)
            {
                target = null;
                wish = transform.forward;
                if (next == reply && replyTo != null)
                {
                    // Колет, не оборачиваясь: встаёт к нему ровно спиной.
                    Vector3 away = transform.position - replyTo.transform.position;
                    away.y = 0f;
                    if (away.sqrMagnitude > 0.01f) wish = away;
                }
            }
            else if (next == guns[0] || next == guns[4])
            {
                // Без кнопок движения стреляет туда, куда смотрит игрок.
                if (player.Heading.sqrMagnitude <= 0.01f) wish = Look();
                target = next == guns[0] ? FindMark(wish) : FindPile(wish);
            }
            else if (next == guns[2]) target = null; // стреляет вокруг себя, доворачиваться незачем
            else target = next == toss ? FindTarget(wish, 0f, tossRange.y, aimAngle * 0.6f, 4f) : FindTarget(wish, 0f, aimRange, aimAngle, 0f);

            stepSpeed = 0f;
            if (target != null)
            {
                wish = target.transform.position - transform.position;
                wish.y = 0f;
                if (!next.stays && next != guns[0]) stepSpeed = Mathf.Clamp(wish.magnitude - (next.gap > 0f ? next.gap : aimGap), 0f, maxStep) / next.timing.hits[0];
                if (wish.sqrMagnitude < 0.0001f) wish = transform.forward;
            }
            aimYaw = Quaternion.LookRotation(wish).eulerAngles.y;
            animator.CrossFadeInFixedTime(next.name, next.timing.blend > 0f ? next.timing.blend : 0.03f, 0, from);
        }

        private void Advance(float dt)
        {
            time += dt;
            Timing now = strike.timing;
            if (strike == toss && !tossed && time >= tossAt) Toss();
            if (strike == draft && nextBlow == 0 && time >= draftPass.x) Pass();
            if (strike == draft && !hushed && time >= draftPass.y) Hush();
            if (strike == draftJump && time >= now.leap)
            {
                // Отрывается с той скоростью, с какой вбежала. Если никого не разрезала, разгон уже потерян.
                player.Leap(transform.forward * Mathf.Min(entry, player.Pace));
                Leave();
                return;
            }
            if (strike == draftRun && time >= now.intoFrom)
            {
                Leave();
                animator.CrossFade("Move", 0.05f / now.seconds, 0, now.intoPhase);
                return;
            }
            int gun = Array.IndexOf(guns, strike);
            if (gun == 4 && nextShot == 0)
            {
                if (time >= MatchFrom) Smoulder(dt);
                // За паузу толпа успевает сдвинуться, поэтому целится заново.
                if ((int)(time * 10f) != (int)((time - dt) * 10f)) target = FindPile(player.Heading.sqrMagnitude > 0.01f ? player.Heading : transform.forward);
            }
            // Укол раньше выстрела, даже если за один длинный кадр прошло и то и другое.
            if (gun == 3 && nextBlow == 0 && time >= now.hits[0]) Hook();
            while (nextShot < now.shots.Length && time >= now.shots[nextShot])
            {
                if (gun >= 0) Fire(gun, nextShot);
                else Shoot();
                nextShot++;
            }
            if (strike == flurry && cuts.Count > 0 && !bled && time >= now.hits[now.hits.Length - 1] - BleedLead) Bleed();
            while (nextBlow < now.hits.Length && time >= now.hits[nextBlow])
            {
                if (gun < 0 && strike.blows.Length > 0) Land(Slot(nextBlow, now.hits.Length, strike.blows.Length));
                nextBlow++;
            }
            if (time >= now.seconds) Leave(); // дальше аниматор сам уходит в стойку
        }

        /// <summary>Какой настройкой из списка пользуется касание: последнее — последней, остальные по порядку, а лишние повторяют предпоследнюю.</summary>
        private static int Slot(int touch, int touches, int count) => touch >= touches - 1 ? count - 1 : Mathf.Min(touch, Mathf.Max(count - 2, 0));

        /// <summary>То же для чужих списков, например толчков камеры.</summary>
        public int SlotOf(string name, int touch, int count) => Slot(touch, name == StrikeName ? strike.timing.hits.Length : 1, count);

        /// <summary>Поворот и движение во время удара.</summary>
        private void Drive(float dt)
        {
            Vector3 steerTo = player.Heading;
            if (strike == guns[4] && target != null && target.IsAlive) steerTo = nextShot == 0 ? Away(target) : Vector3.zero;
            if (strike.steer > 0f && steerTo.sqrMagnitude > 0.01f)
                aimYaw = Mathf.MoveTowardsAngle(aimYaw, Quaternion.LookRotation(steerTo).eulerAngles.y, strike.steer * dt);
            float[] turned = strike.timing.turned;
            if (turned != null)
            {
                float frame = Mathf.Min(time * 60f, turned.Length - 1.001f);
                int whole = (int)frame;
                transform.rotation = Quaternion.Euler(0f, baseYaw + Mathf.Lerp(turned[whole], turned[whole + 1], frame - whole), 0f);
            }
            else transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0f, aimYaw, 0f), TurnRate * dt);
            carry *= Mathf.Exp(-14f * dt);
            // AttackSpeed ведёт клип: с ней стопы не скользят. Подшаг добавляем только до первого касания.
            float speed = animator.GetFloat(AttackSpeedId) + (nextBlow == 0 ? stepSpeed : 0f);
            if (IsDrafting) speed *= stretch;
            if (strike == draft && tired) speed *= Mathf.Lerp(1f, DraftTired, time / 0.2f);
            Vector3 velocity = transform.forward * speed + transform.right * animator.GetFloat(AttackSideId) + carry;
            if (target != null && target.IsAlive && dt > 0f)
            {
                Vector3 to = target.transform.position - transform.position;
                to.y = 0f;
                float gap = to.magnitude;
                Vector3 way = gap > 0.01f ? to / gap : transform.forward;
                float closing = Vector3.Dot(velocity, way), allowed = Mathf.Max(gap - (strike.gap > 0f ? strike.gap : MinGap), 0f) / dt;
                if (closing > allowed) velocity -= way * (closing - allowed);
            }
            Velocity = velocity;
        }

        /// <param name="near">Ближе этого не ищем: там уже достают ноги.</param>
        /// <param name="big">На сколько метров крупный враг «ближе» остальных.</param>
        private EnemyBody FindTarget(Vector3 wish, float near, float range, float cone, float big)
        {
            EnemyBody best = null;
            float bestScore = float.PositiveInfinity;
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.IsAlive) continue;
                Vector3 to = enemy.transform.position - transform.position;
                if (Mathf.Abs(to.y) > 1.5f) continue;
                to.y = 0f;
                float distance = to.magnitude, angle = Vector3.Angle(wish, to);
                if (distance < near || distance > range || angle > cone) continue;
                float score = distance + angle / 45f; // 45 градусов в сторону стоят как метр пути
                if (enemy.IsBig) score -= big;
                if (score >= bestScore) continue;
                bestScore = score;
                best = enemy;
            }
            return best;
        }

        private void Land(int slot)
        {
            Blow blow = strike.blows[slot];
            Vector3 ahead = Quaternion.AngleAxis(blow.turn, Vector3.up) * transform.forward;
            hurt.Clear();
            if (strike == nail)
            {
                if (flight.Host != null) hurt.Add(flight.Host);
                flight.Nail();
            }
            else if (strike == draft)
            {
                foreach (KeyValuePair<EnemyBody, int> cut in cuts)
                    if (cut.Key.CanBeHit) hurt.Add(cut.Key);
                reaped = hurt.Count > 0;
            }
            else Reach(blow, ahead);

            if (strike == nailLand) Spark(PressKey.Dash, null, transform.forward, transform.position); // «Гвоздь» это Shift, задела она кого-то или нет
            else if (strike == draft) Spark(PressKey.Attack, hurt.Find(e => e.IsAlive), ahead); // первый, сквозь кого прошла
            else if (strike != nail && !blow.marks) Spark(PressKey.Attack, Closest(transform.position), ahead);

            foreach (EnemyBody enemy in hurt)
            {
                Vector3 way = enemy.transform.position - transform.position;
                way.y = 0f;
                way = way.sqrMagnitude > 0.0001f && strike != draft ? way.normalized : ahead; // «Сквозняк» валит всех по ходу бега
                bool alive = enemy.IsAlive;
                int harm = Harm(enemy, blow.damage);
                enemy.TakeHit(way, harm, blow.push, blow.lift, blow.freeze);
                if (strike == draft)
                {
                    float size = enemy.transform.localScale.y;
                    Vector3 middle = enemy.transform.position + Vector3.up * (1.05f * size), across = transform.right * (0.55f * size);
                    lines.Cut(middle - across, middle + across + Vector3.up * Random.Range(-0.15f, 0.15f), 1.5f);
                }
                if (blow.marks)
                {
                    cuts.TryGetValue(enemy, out int count);
                    cuts[enemy] = count + 1;
                    float size = enemy.transform.localScale.y;
                    Slash(enemy.transform.position + Vector3.up * (Random.Range(0.5f, 1.55f) * size), Random.Range(0.8f, 1.5f) * size);
                }
                else
                {
                    // Убитого катана разваливает на куски. Рана и следы крови переходят на то, что от него осталось.
                    bool killed = alive && !enemy.IsAlive;
                    Transform rest = killed ? EnemyPieces.Cut(enemy, strike.name, slot, way, blow.push, blow.lift, blow.freeze) : null;
                    BloodFx.Wound(strike.name, slot, rest != null ? rest : enemy.transform, way, killed && rest == null, blow.freeze);
                }
            }
            int victims = hurt.Count;
            if (blow.marks) SlashAir(blow, ahead);
            else if (cuts.Count > 0)
            {
                lines.Open();
                cuts.Clear();
            }

            landed += victims;
            Touch(strike.name, nextBlow, victims);
            if (victims > 0 && !blow.marks) BloodFx.Swing(strike.name, slot, transform, blow.freeze);
            if (victims == 0 || blow.freeze <= 0f) return;
            frozen = blow.freeze;
            animator.speed = 0f;
            Velocity = Vector3.zero;
        }

        // ───────── Эффекты с карточек ─────────

        /// <summary>
        /// Нажатие достало врага: запускает эффекты своей кнопки. Один раз, сколько бы касаний и пуль в нём ни было.
        /// Звать до урона: бомбе нужно целое тело, а удар его разрубит.
        /// </summary>
        private void Spark(PressKey key, EnemyBody first, Vector3 way)
        {
            if (first != null) Spark(key, first, way, first.transform.position);
        }

        /// <param name="at">Откуда расходится эффект, на земле.</param>
        private void Spark(PressKey key, EnemyBody first, Vector3 way, Vector3 at)
        {
            if (sparked || effects == null) return;
            sparked = true;
            effects.Begin(new Press(key, at, way, first));
        }

        /// <summary>Из тех, кого касание сейчас достаёт (hurt), живой и ближайший к этому месту.</summary>
        private EnemyBody Closest(Vector3 at)
        {
            EnemyBody best = null;
            float nearest = float.PositiveInfinity;
            foreach (EnemyBody enemy in hurt)
            {
                float far = (Chest(enemy) - at).sqrMagnitude;
                if (!enemy.IsAlive || far >= nearest) continue;
                nearest = far;
                best = enemy;
            }
            return best;
        }

        // ───────── Кого достаёт ─────────

        /// <summary>Собирает в hurt всех, кого достаёт касание. tall — насколько выше или ниже неё ещё достаёт. shot — это пуля, «Размах» ей не помогает.</summary>
        private void Reach(Blow blow, Vector3 ahead, float tall = 2.2f, bool shot = false)
        {
            float far = blow.reach + (shot ? 0f : Wider);
            // В плотной толпе живые тела кончаются в нескольких метрах, дальше враги нарисованные. Клинок с «Размахом» их сначала оживляет.
            if (!shot && Wider > 0f && far > LiveTo && crowd != null) crowd.Wake(transform.position, transform.position + ahead * 0.1f, far + EnemyBody.Radius);
            for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (!enemy.CanBeHit || hurt.Contains(enemy)) continue;
                // Последнее касание раскрывает все порезы, как бы далеко враг ни отшатнулся.
                if (!blow.marks && cuts.ContainsKey(enemy))
                {
                    hurt.Add(enemy);
                    continue;
                }
                Vector3 to = enemy.transform.position - transform.position;
                if (Mathf.Abs(to.y) > tall) continue;
                to.y = 0f;
                float distance = to.magnitude, along = Vector3.Dot(to, ahead);
                bool cut = distance - EnemyBody.Radius <= far && (distance < 0.01f || Vector3.Angle(ahead, to) <= blow.arc * 0.5f);
                bool cracked = blow.crack > 0f && along > 0f && along <= blow.crack && (to - ahead * along).magnitude <= 0.9f + EnemyBody.Radius;
                if (cut || cracked) hurt.Add(enemy);
            }
            // Лишних отпускаем, начиная с самых порезанных: так за град взмахов достаётся каждому.
            while (blow.limit > 0 && hurt.Count > blow.limit)
            {
                int most = 0;
                float worst = float.NegativeInfinity;
                for (int i = 0; i < hurt.Count; i++)
                {
                    cuts.TryGetValue(hurt[i], out int count);
                    float score = count + Random.value;
                    if (score <= worst) continue;
                    worst = score;
                    most = i;
                }
                hurt.RemoveAt(most);
            }
        }

        // ───────── Сто порезов ─────────

        /// <summary>Порез под случайным углом. Плоскость поперёк взгляда героини, поэтому из-за спины видна вся длина.</summary>
        private void Slash(Vector3 middle, float length)
        {
            float angle = Random.Range(-75f, 75f);
            Vector3 along = Quaternion.AngleAxis(angle, transform.forward) * transform.right * (Random.value < 0.5f ? -length : length) * 0.5f;
            lines.Cut(middle - along, middle + along);
        }

        private void SlashAir(Blow blow, Vector3 ahead)
        {
            for (int i = 0; i < airCuts; i++)
            {
                Vector3 way = Quaternion.AngleAxis(Random.Range(-0.45f, 0.45f) * blow.arc, Vector3.up) * ahead;
                Slash(transform.position + way * Random.Range(1.2f, blow.reach) + Vector3.up * Random.Range(0.3f, 2.1f), Random.Range(0.9f, 2.2f));
            }
        }

        /// <summary>Порезы начинают сочиться. Раскроются сами, вместе с последним ударом.</summary>
        private void Bleed()
        {
            bled = true;
            foreach (KeyValuePair<EnemyBody, int> cut in cuts)
                if (cut.Key.IsAlive) BloodFx.Wound(strike.name, 0, cut.Key.transform, (cut.Key.transform.position - transform.position).normalized, false, 0f);
        }

        // ───────── Бросок и пистолет ─────────

        private void Toss()
        {
            tossed = true;
            Vector3 way = transform.forward;
            float distance = tossRange.y;
            if (target != null && target.IsAlive)
            {
                Vector3 to = target.transform.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f) way = to.normalized;
                distance = Mathf.Clamp(to.magnitude + 2.5f, tossRange.x, tossRange.y);
            }
            flight.Throw(way, distance);
            Touch(toss.name, 0, 1);
        }

        private void Shoot()
        {
            Transform gun = weapons.Gun;
            bool back = strike == draftShot;
            Vector3 muzzle = gun.position + gun.rotation * Muzzle, ahead = back ? -transform.forward : transform.forward;
            if (strike == nail)
            {
                lines.Shot(muzzle, flight.Handle); // урон здесь же наносит касание, см. Land
                if (flight.Host != null && flight.Host.IsAlive) Spark(PressKey.Shot, flight.Host, ahead);
                Fired?.Invoke(flight.Host, flight.Handle);
                return;
            }

            if (crowd != null) crowd.Wake(transform.position, transform.position + ahead * shotRange, 1f);
            EnemyBody hit = FindTarget(ahead, back ? 0f : strike.blows[0].reach, shotRange, shotAngle, 0f);
            Vector3 end;
            if (hit != null) end = hit.transform.position + Vector3.up * (1.25f * hit.transform.localScale.y);
            else if (Physics.Raycast(transform.position + Vector3.up * 1.2f, ahead, out RaycastHit wall, shotRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) end = wall.point;
            else end = muzzle + ahead * shotRange;
            lines.Shot(muzzle, end);
            if (hit != null)
            {
                Vector3 way = hit.transform.position - transform.position;
                way.y = 0f;
                way.Normalize();
                bool alive = hit.IsAlive;
                if (back) Spark(PressKey.Shot, hit, way);
                int harm = Harm(hit, back ? draftBullet.damage : shotDamage);
                if (back) hit.TakeHit(way, harm, draftBullet.push, draftBullet.lift, draftBullet.freeze);
                else hit.TakeHit(way, harm, shotPush, 0f, 0.03f);
                BloodFx.Wound("Gun_Shot", 0, hit.transform, way, alive && !hit.IsAlive, 0.03f);
                landed++;
            }
            Touch(back ? strike.name : "Gun_Shot", 0, hit != null ? 1 : 0);
            if (back) Fired?.Invoke(hit, end);
        }

        // ───────── Пять выстрелов ─────────

        /// <summary>Куда смотрит игрок, по земле.</summary>
        private Vector3 Look()
        {
            Camera eye = Camera.main;
            Vector3 way = eye != null ? eye.transform.forward : transform.forward;
            way.y = 0f;
            return way.sqrMagnitude > 0.0001f ? way.normalized : transform.forward;
        }

        private static Vector3 Chest(EnemyBody enemy) => enemy.transform.position + Vector3.up * (1.2f * enemy.transform.localScale.y);

        /// <summary>
        /// Цель для «Не глядя». Сначала тот, кто уже замахнулся: пуля сбивает ему замах. Потом тот, кто в воздухе.
        /// Рядом стоящего находит и за спиной: она стреляет, не глядя.
        /// </summary>
        private EnemyBody FindMark(Vector3 wish)
        {
            Blow blow = guns[0].blows[0];
            if (crowd != null) crowd.Wake(transform.position, transform.position + wish * blow.reach, 1.5f);
            Vector3 eye = transform.position + Vector3.up * 1.3f;
            EnemyBody best = null;
            float bestScore = float.PositiveInfinity;
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.IsAlive) continue;
                Vector3 to = enemy.transform.position - transform.position;
                if (Mathf.Abs(to.y) > 7f) continue;
                to.y = 0f;
                float distance = to.magnitude, angle = Vector3.Angle(wish, to);
                if (distance > blow.reach || (angle > blow.arc * 0.5f && distance > 3.5f)) continue;
                float score = distance + angle / 12f;
                if (enemy.IsSwinging && distance < 4f) score -= 6f;
                else if (!enemy.IsOnFeet && enemy.transform.position.y > transform.position.y + 0.5f) score -= 4f;
                if (score >= bestScore) continue;
                Vector3 line = Chest(enemy) - eye;
                if (Physics.Raycast(eye, line.normalized, out RaycastHit wall, line.magnitude, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player")) continue;
                bestScore = score;
                best = enemy;
            }
            return best;
        }

        /// <summary>Цель для «Занавеса»: где толпа гуще всего.</summary>
        private EnemyBody FindPile(Vector3 wish)
        {
            if (crowd != null) crowd.Wake(transform.position, transform.position + wish * blastRange.y, 2.5f);
            float around = guns[4].blows[0].reach * 0.8f;
            EnemyBody best = null;
            float bestScore = float.NegativeInfinity;
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.IsAlive) continue;
                Vector3 to = enemy.transform.position - transform.position;
                if (Mathf.Abs(to.y) > 2.5f) continue;
                to.y = 0f;
                float distance = to.magnitude, angle = Vector3.Angle(wish, to);
                if (distance > blastRange.y || angle > 75f) continue;
                float score = (enemy.IsBig ? 5f : 0f) - Mathf.Abs(distance - 5.5f) * 0.3f - angle / 20f;
                foreach (EnemyBody other in EnemyBody.All)
                    if (other.IsAlive && (other.transform.position - enemy.transform.position).sqrMagnitude < around * around) score += 1f;
                if (score <= bestScore) continue;
                bestScore = score;
                best = enemy;
            }
            return best;
        }

        /// <summary>«В упор»: клинок вошёл. Дальше враг едет за ним, см. LateUpdate.</summary>
        private void Hook()
        {
            Blow blow = strike.blows[0];
            hooked = target != null && target.IsAlive && target.IsOnFeet && (target.transform.position - transform.position).magnitude <= blow.reach + 0.6f
                ? target : FindTarget(transform.forward, 0f, blow.reach, blow.arc * 0.5f, 1f);
            if (hooked != null) Pierce(hooked, transform.forward, blow, 0);
            Touch(strike.name, 0, hooked != null ? 1 : 0);
            Freeze(hooked != null ? blow.freeze : 0f);
        }

        /// <summary>«Занавес»: искры от клинка, потом огонь на стволе.</summary>
        private void Smoulder(float dt)
        {
            if (time < FlameFrom) lines.Scrape();
            else lines.Flame();
        }

        private void Fire(int gun, int round)
        {
            Blow blow = strike.blows[Mathf.Min(1, strike.blows.Length - 1)];
            Vector3 here = transform.position, ahead = transform.forward;
            int victims = 0;
            float stop = blow.freeze;
            EnemyBody mark = target;
            Vector3 mouth = here + ahead * 3f + Vector3.up * 1.2f; // куда пришёлся выстрел, для роботов
            switch (gun)
            {
                case 0:
                {
                    EnemyBody hit = target != null && target.IsAlive ? target : FindTarget(ahead, 0f, blow.reach, 20f, 0f);
                    mark = hit;
                    mouth = hit != null ? Chest(hit) : Wall(ahead, blow.reach);
                    lines.Shot(weapons.Gun, Muzzle, mouth);
                    if (hit != null)
                    {
                        Spark(PressKey.Shot, hit, Away(hit));
                        Pierce(hit, Away(hit), blow, 0);
                        victims = 1;
                    }
                    stop = 0f; // очередь не должна спотыкаться
                    break;
                }
                case 1:
                    if (crowd != null) crowd.Wake(here, here + ahead, blow.reach);
                    hurt.Clear();
                    Reach(blow, ahead, 2.2f, true);
                    popped.Clear();
                    Spark(PressKey.Shot, Closest(here), ahead);
                    foreach (EnemyBody enemy in hurt)
                    {
                        Pierce(enemy, Away(enemy), blow, 0);
                        if (enemy.IsAloft) popped.Add(enemy); // за ними можно прыгнуть
                    }
                    victims = hurt.Count;
                    lines.Shot(weapons.Gun, Muzzle, 4.5f);
                    break;
                case 2:
                {
                    if (round == 0 && crowd != null) crowd.Wake(here - ahead, here + ahead, blow.reach);
                    Vector3 way = Quaternion.AngleAxis(CarouselFrom + CarouselStep * round, Vector3.up) * ahead;
                    for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
                    {
                        EnemyBody enemy = EnemyBody.All[i];
                        Vector3 to = enemy.transform.position - here;
                        if (!enemy.CanBeHit || Mathf.Abs(to.y) > 2f || swept.Contains(enemy)) continue;
                        to.y = 0f;
                        if (to.magnitude - EnemyBody.Radius > blow.reach || (to.sqrMagnitude > 0.04f && Vector3.Angle(way, to) > Mathf.Abs(CarouselStep) * 0.5f + 1f)) continue;
                        swept.Add(enemy);
                        if (enemy.IsAlive) Spark(PressKey.Shot, enemy, Away(enemy));
                        Pierce(enemy, Away(enemy), blow, 0);
                        victims++;
                    }
                    lines.Shot(weapons.Gun, Muzzle, here + way * (blow.reach + 2f) + Vector3.up * 1.1f);
                    stop = 0f; // вращение не рвём
                    break;
                }
                case 3:
                {
                    EnemyBody main = hooked != null && hooked.IsAlive ? hooked : FindTarget(ahead, 0f, blow.reach, blow.arc * 0.5f, 1f);
                    hooked = null;
                    mark = main;
                    Blow splash = strike.blows[strike.blows.Length - 1];
                    if (crowd != null) crowd.Wake(here, here + ahead * splash.reach, 2f);
                    Spark(PressKey.Shot, main, ahead);
                    if (main != null) Pierce(main, ahead, blow, 1);
                    hurt.Clear();
                    Reach(splash, ahead, 2.2f, true);
                    hurt.Remove(main);
                    if (main == null) Spark(PressKey.Shot, Closest(here), ahead);
                    foreach (EnemyBody enemy in hurt) Pierce(enemy, Away(enemy), splash, 1);
                    victims = hurt.Count + (main != null ? 1 : 0);
                    lines.Shot(weapons.Gun, Muzzle, Wall(ahead, splash.reach + 3f));
                    break;
                }
                default:
                {
                    Vector3 centre = Pile(ahead);
                    mouth = centre + Vector3.up * 1.2f;
                    float radius = blow.reach;
                    if (crowd != null) crowd.Wake(centre - ahead * 0.5f, centre + ahead * 0.5f, radius);
                    hurt.Clear();
                    for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
                    {
                        EnemyBody enemy = EnemyBody.All[i];
                        Vector3 to = enemy.transform.position - centre;
                        if (!enemy.CanBeHit || Mathf.Abs(to.y) > 3f) continue;
                        to.y = 0f;
                        if (to.magnitude - EnemyBody.Radius <= radius) hurt.Add(enemy);
                    }
                    EnemyBody middle = Closest(mouth);
                    if (middle != null) Spark(PressKey.Shot, middle, ahead, centre);
                    foreach (EnemyBody enemy in hurt)
                    {
                        // Из середины взрыва летят по ходу пули, с краёв — от него.
                        Vector3 way = enemy.transform.position - centre + ahead * 0.8f;
                        way.y = 0f;
                        Pierce(enemy, way.sqrMagnitude > 0.0001f ? way.normalized : ahead, blow, 0);
                    }
                    victims = hurt.Count;
                    lines.Shot(weapons.Gun, Muzzle, centre + Vector3.up * 1.1f);
                    lines.Blast(centre + Vector3.up * 1.1f, radius * 0.85f);
                    DustFx.Ring(centre, Vector3.zero, 2f);
                    for (int i = 0; i < 5; i++) DustFx.Kick(centre, Quaternion.Euler(0f, 72f * i + 20f, 0f) * ahead * 13f, 1.2f);
                    DustFx.Kick(here, -ahead * 15f, 1.1f); // отдача тащит её назад
                    BloodMove gore = victims > 0 && BloodFx.Book != null ? BloodFx.Book.Find(strike.name, 0) : null;
                    if (gore != null && gore.swing != null) BloodFx.Play(gore.swing, centre + Vector3.up * gore.swingHeight, ahead, null, blow.freeze);
                    break;
                }
            }
            landed += victims;
            Touch(strike.name, gun == 3 ? 1 : round, victims);
            if (round == 0) Fired?.Invoke(mark, mouth);
            Freeze(victims > 0 ? stop : 0f);
        }

        /// <summary>Куда придётся «Занавес»: в цель, а если её нет, то вперёд, до стены.</summary>
        private Vector3 Pile(Vector3 ahead)
        {
            Vector3 here = transform.position;
            float distance = 5.5f;
            if (target != null && target.IsAlive) distance = Vector3.Dot(target.transform.position - here, ahead);
            distance = Mathf.Clamp(distance, blastRange.x, blastRange.y);
            Vector3 to = Wall(ahead, distance) - here;
            to.y = 0f;
            Vector3 centre = here + ahead * Mathf.Min(distance, to.magnitude);
            if (Physics.Raycast(centre + Vector3.up * 1.2f, Vector3.down, out RaycastHit floor, 5f, 1, QueryTriggerInteraction.Ignore) && !floor.collider.CompareTag("Player")) centre.y = floor.point.y;
            return centre;
        }

        /// <summary>Где пуля упрётся в стену. Стены нет — просто точка на этом расстоянии.</summary>
        private Vector3 Wall(Vector3 ahead, float distance)
        {
            Vector3 from = transform.position + Vector3.up * 1.2f;
            return Physics.Raycast(from, ahead, out RaycastHit wall, distance, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player") ? wall.point : from + ahead * distance;
        }

        private Vector3 Away(EnemyBody enemy)
        {
            Vector3 way = enemy.transform.position - transform.position;
            way.y = 0f;
            return way.sqrMagnitude > 0.0001f ? way.normalized : transform.forward;
        }

        /// <summary>Пуля нашла цель. Того, кто в воздухе, подкидывает снова.</summary>
        private void Pierce(EnemyBody enemy, Vector3 way, Blow blow, int slot)
        {
            bool alive = enemy.IsAlive, flying = enemy.transform.position.y > transform.position.y + 0.5f;
            float lift = flying ? Mathf.Max(blow.lift, juggle) : blow.lift;
            bool pops = strike == guns[1]; // «Подброс» только подкидывает: этих она добьёт в воздухе, поэтому ни убивать, ни отшвыривать их нельзя
            int harm = pops ? blow.damage : Harm(enemy, blow.damage);
            enemy.TakeHit(way, harm, blow.push, lift, blow.freeze);
            BloodFx.Wound(Known(strike), slot, enemy.transform, way, alive && !enemy.IsAlive, blow.freeze);
        }

        // ───────── После боя ─────────

        private const string AfterFight = "After_Fight";
        private const float FlickAt = 0.29f, FlauntLength = 2.05f; // стряхнула клинок, клип доиграл
        private bool fought;
        private int counted;
        private float calm, flaunting = -1f;

        /// <summary>Стряхивает клинок и красуется: бой кончился. Любое нажатие это прерывает.</summary>
        public bool IsFlaunting => flaunting >= 0f;

        private void Flaunt(float dt)
        {
            fought |= landed != counted;
            counted = landed;
            bool moves = player.Heading != Vector3.zero || player.Wish != Vector3.zero;
            bool taken = IsAttacking || !player.CanStrike || player.IsHurt || (input.AttackPressed || input.ShotPressed || input.JumpPressed || input.DashPressed);
            if (IsFlaunting)
            {
                float before = flaunting;
                flaunting += dt;
                if (before < FlickAt && flaunting >= FlickAt) BloodFx.Swing(AfterFight, 0, transform, 0f);
                if (!taken && !moves && flaunting < FlauntLength) return;
                flaunting = -1f;
                if (moves && !taken) animator.CrossFadeInFixedTime("Move", 0.1f); // удар, прыжок и перекат включают свои клипы сами
                return;
            }
            bool still = fought && restAfter > 0f && !taken && !moves && !player.IsSliding && !player.IsTurning && !flight.IsAway && player.PlanarVelocity.sqrMagnitude < 0.01f;
            calm = still ? calm + dt : 0f;
            if (calm < restAfter) return;
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.IsAlive || (enemy.transform.position - transform.position).sqrMagnitude > restRange * restRange) continue;
                calm = restAfter * 0.5f; // кто-то ещё рядом, посмотрим чуть позже
                return;
            }
            fought = false;
            calm = flaunting = 0f;
            animator.CrossFadeInFixedTime(AfterFight, 0.15f);
        }

        private void Freeze(float seconds)
        {
            if (seconds <= 0f) return;
            frozen = seconds;
            animator.speed = 0f;
            Velocity = Vector3.zero;
        }

        private void Touch(string name, int index, int victims) => Contacted?.Invoke(name, index, victims);
    }
}
