using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Базовое перемещение игрока: бег, повороты, остановка, разворот, прыжок. Ходьбы нет. Ввод берёт из PlayerInputReader,
    /// во время удара скорость берёт из PlayerCombat, во время переката из PlayerDash,
    /// поворот тела в полёте делает PlayerFlight, наклон в поворотах PlayerLean.
    /// У героини есть масса: куда смотрит корпус и куда её несёт — разные вещи. Корпус входит в поворот первым,
    /// скорость догоняет по дуге.
    /// Если долго бежать, не сбавляя темп, скорость растёт рывками: «Бег», «Разгон», «Пуля». Правила в диздоке, раздел «Разгон цундере».
    /// Модель лежит дочерним объектом "Model": чтобы сменить плейсхолдер, подмените её
    /// на любую Humanoid-модель с Animator и тем же Player.controller.
    /// </summary>
    [RequireComponent(typeof(CharacterController), typeof(PlayerInputReader))]
    public sealed class PlayerController : MonoBehaviour
    {
        // Скорость совпадает с длиной шага в клипе Run, поэтому стопы не скользят.
        public const float RunClipSpeed = 11.0f;
        // То же для клипа Run_Bullet. На «Пуле» он играет в 2,2 раза быстрее, чем записан: 7,4 шага в секунду.
        // На «Разгоне» их 5,8, на обычном бегу 4,3. Частота шагов должна расти с каждой передачей, иначе глаз видит торможение.
        private const float BulletClipSpeed = 9f;
        private const float Least = 0.05f; // быстрее этого передачи друг за другом не включаются, с

        // Разворот подогнан под клип Run_Turn, секунды: торможение, рывок обратно, начало и конец поворота корпуса.
        // Клип сделан относительно корня, который крутится ровно по этой кривой. Менять только вместе с клипом.
        private const float TurnLength = 0.46f, TurnBrake = 0.20f, TurnPush = 0.24f, TurnSpinFrom = 0.06f, TurnSpinTo = 0.42f;

        /// <summary>Передача поверх обычного бега.</summary>
        [Serializable]
        public sealed class Boost
        {
            public string name;
            [Tooltip("м/с")] public float speed;
            [Tooltip("Сколько секунд бежать на прошлой передаче, чтобы включилась эта")] public float after;
            [Tooltip("Как быстро доворачивает направление движения, градусов в секунду")] public float turn;
            [Tooltip("Прибавка к обзору камеры, градусы")] public float view;
        }

        [Header("Движение, м/с")]
        [SerializeField] private float runSpeed = RunClipSpeed;
        [SerializeField] private float acceleration = 45f;
        [SerializeField, Tooltip("Быстрее этого корпус на земле не поворачивается, градусов в секунду")] private float turnSpeed = 900f;

        [Header("Повороты на бегу")]
        [SerializeField, Tooltip("Радиус дуги на полной скорости, м. Больше — тяжелее. На меньшей скорости дуга сама становится круче")] private float carveRadius = 3.2f;
        [SerializeField, Tooltip("Сколько секунд поворот набирает силу и гаснет")] private float carveEase = 0.13f;
        [SerializeField, Range(0f, 0.8f), Tooltip("Какую долю скорости съедает самый резкий поворот")] private float carveLoss = 0.4f;
        [SerializeField, Range(0f, 80f), Tooltip("На сколько градусов корпус опережает движение. Это и есть занос")] private float carveDrift = 40f;

        [Header("В воздухе")]
        [SerializeField, Tooltip("Насколько сильно можно подруливать, м/с²")] private float airAcceleration = 14f;
        [SerializeField, Tooltip("Сколько скорости съедает воздух, если ничего не нажато, м/с²")] private float airDrag = 2f;
        [SerializeField, Tooltip("За сколько секунд подруливание набирает силу")] private float airEase = 0.1f;
        [SerializeField, Tooltip("Быстрее этого тело в воздухе не разворачивается, градусов в секунду")] private float airTurnSpeed = 330f;
        [SerializeField, Range(0f, 80f), Tooltip("На сколько градусов нос опережает полёт")] private float airDrift = 45f;

        [Header("Разгон")]
        [SerializeField, Tooltip("Передачи по порядку. Нулевая — обычный бег, она здесь не записана")] private Boost[] boosts =
        {
            new Boost { name = "Разгон", speed = 15f, after = 1.5f, turn = 200f, view = 4f },
            new Boost { name = "Пуля", speed = 20f, after = 2.5f, turn = 130f, view = 8f },
        };
        [SerializeField, Range(20f, 130f), Tooltip("Повернуть резче — минус одна передача, градусы")] private float sharpAngle = 60f;
        [SerializeField, Tooltip("Резкий поворот снимает не больше одной передачи за это время, с")] private float sharpPause = 0.3f;
        [SerializeField, Tooltip("Столько секунд после отпущенных кнопок скорость ещё держится, потом остановка сбрасывает разгон")] private float releaseTime = 0.15f;
        [SerializeField, Tooltip("Стена: если столько секунд бежит вдвое медленнее, чем должна, разгон сброшен")] private float wallTime = 0.1f;

        [Header("Остановка с бега")]
        [SerializeField, Tooltip("Сколько секунд героиню несёт по инерции с полной скорости. Путь примерно runSpeed × это время / 3")] private float slideTime = 0.6f;
        [SerializeField, Tooltip("С какой скорости начинается проезд. Медленнее — встаёт сразу, м/с")] private float slideFrom = 5f;

        [Header("Разворот на бегу")]
        [SerializeField, Tooltip("С какой скорости разворачивается с заносом, м/с")] private float turnFrom = 6f;
        [SerializeField, Range(90f, 180f), Tooltip("Насколько резко надо повернуть, чтобы сработал занос, градусы")] private float turnAngle = 130f;

        [Header("Прыжок")]
        [SerializeField] private float jumpHeight = 4f;
        [SerializeField] private float gravity = 28f;
        [SerializeField, Tooltip("Присед перед рывком с места, секунды (под клип Jump_Start)")] private float jumpWindup = 0.2f;
        [SerializeField, Tooltip("Во сколько раз присед короче, если прыгаем на бегу")] private float runWindupRate = 2f;
        [SerializeField, Tooltip("Сколько ещё можно прыгнуть после схода с края")] private float coyoteTime = 0.1f;
        [SerializeField, Tooltip("Сколько помним прыжок, нажатый раньше времени")] private float jumpBuffer = 0.15f;

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int GroundedId = Animator.StringToHash("Grounded");
        private static readonly int JumpId = Animator.StringToHash("Jump");
        private static readonly int StartRateId = Animator.StringToHash("StartRate");
        private static readonly int SlidingId = Animator.StringToHash("Sliding");
        private static readonly int TurningId = Animator.StringToHash("Turning");
        private static readonly int RunRateId = Animator.StringToHash("RunRate");
        private static readonly int BulletId = Animator.StringToHash("Bullet");

        private CharacterController body;
        private PlayerInputReader input;
        private PlayerCombat combat;
        private PlayerDash dash;
        private PlayerReel reel;
        private PlayerVitals vitals;
        private PlayerPerks perks;
        private Animator animator;
        private Transform view;
        private PlayerCamera look;
        private Vector3 planar;
        private float vertical;
        private float windupLeft = -1f;
        private float sinceGrounded;
        private float sinceJumpAsked = 99f;
        private float turnTime, turnYaw, turnBy, turnByRate;
        private Vector3 turnVelocity;
        private float courseRate, yawRate; // как быстро сейчас крутятся движение и корпус, градусов в секунду
        private Vector3 airForce;
        private float bullet; // насколько бег уже лёг в позу «Пули», от 0 до 1
        private float gearTime, sinceSharp = 99f, sinceSteer = 99f, blocked;
        private bool leapt; // в воздухе потому, что прыгнула по Пробелу
        private int airJumped; // сколько раз уже прыгнула в этом полёте
        private Vector3 stood;

        /// <summary>В воздухе: после отрыва в прыжке или после схода с края.</summary>
        public bool IsAirborne => IsJumping || sinceGrounded > coyoteTime;
        public bool IsJumping { get; private set; }
        /// <summary>Присела перед прыжком, вот-вот оторвётся.</summary>
        public bool IsCrouching => windupLeft >= 0f;
        /// <summary>Тормозит после бега: ноги едут, скорость гаснет сама. Любое движение или прыжок это прерывает.</summary>
        public bool IsSliding { get; private set; }
        /// <summary>Разворачивается на бегу: занос, упор ногой и рывок обратно.</summary>
        public bool IsTurning { get; private set; }
        /// <summary>Стоит на земле, не приседает перед прыжком и не кувыркается: можно бить.</summary>
        public bool CanStrike => !IsAirborne && windupLeft < 0f && !Dashing && !IsOut;
        /// <summary>Прыжок нажат, но ещё не начался.</summary>
        public bool WantsJump => sinceJumpAsked <= jumpBuffer;
        /// <summary>Куда игрок хочет бежать, в мире. Ноль, если никуда.</summary>
        public Vector3 Heading { get; private set; }
        /// <summary>То же, но по кнопкам прямо сейчас: Heading до шага героини хранит прошлый кадр.</summary>
        public Vector3 Wish => WorldDirection();
        /// <summary>Передача: 0 — обычный бег, дальше по списку Boosts.</summary>
        public int Gear { get; private set; }
        public int TopGear => boosts.Length;
        /// <summary>За сколько секунд бега от нуля включается каждая передача. Пусто — свои числа. Ставит модуль базы, см. BaseGear.</summary>
        public float[] Ready { get; set; }
        private float OwnAfter(int gear) => Ready == null || gear >= Ready.Length ? boosts[gear].after : Mathf.Max(Ready[gear] - (gear > 0 ? Ready[gear - 1] : 0f), Least);
        /// <summary>Сколько секунд бежать на этой передаче, чтобы включилась следующая.</summary>
        public float NextAfter(int gear)
        {
            // «Лёгкие ноги» снимают срок с последней передачи, а чего не хватило, с прежних.
            float cut = Lighter;
            for (int i = TopGear - 1; i > gear; i--) cut -= OwnAfter(i) - Least;
            return cut > 0f ? Mathf.Max(OwnAfter(gear) - cut, Least) : OwnAfter(gear);
        }
        /// <summary>Через сколько секунд бега от нуля включалась бы последняя передача, если раньше на lighter секунд.</summary>
        public float TopWith(float lighter)
        {
            float whole = -lighter;
            for (int i = 0; i < TopGear; i++) whole += OwnAfter(i);
            return Mathf.Max(whole, Least * TopGear);
        }

        // ───────── Простые карточки, ставит PlayerPerks ─────────

        /// <summary>«Лёгкие ноги»: последняя передача включается на столько секунд раньше.</summary>
        public float Lighter { get; set; }
        /// <summary>«Бег»: на столько м/с быстрее на любой передаче.</summary>
        public float Faster { get; set; }
        /// <summary>«Двойной прыжок»: сколько раз за полёт можно прыгнуть, не касаясь земли.</summary>
        public int AirJumps { get; set; }
        /// <summary>Прыгнула ещё раз прямо в воздухе.</summary>
        public event Action LeaptAgain;

        /// <summary>«Пуля»: последняя передача.</summary>
        public bool IsBullet => Gear > 0 && Gear == TopGear;
        /// <summary>Насколько сильнее прижимать к земле, м/с. Нужно, пока пол под ней заваливается (ShoreSpace), иначе с разбега она с него слетает.</summary>
        public float FloorHold { get; set; }
        /// <summary>Прибавка к обзору камеры на этой передаче, градусы.</summary>
        public float GearView => Gear > 0 ? boosts[Gear - 1].view : 0f;
        /// <summary>
        /// Приземлилась после прыжка по Пробелу: место под стопами. Шаг с края и удар в воздухе, который сам довёл её до земли, прыжком не считаются.
        /// </summary>
        public event Action<Vector3> Landed;
        /// <summary>По героине попали: куда толкнуло.</summary>
        public event Action<Vector3> Struck;
        /// <summary>Передача сменилась: какая была и какая стала.</summary>
        public event Action<int, int> GearChanged;
        /// <summary>Скорость по земле, в мире.</summary>
        public Vector3 PlanarVelocity => planar;
        /// <summary>
        /// Перегрузка: куда и насколько сильно героиню сейчас тянет в сторону новой скорости. Единица — самый крутой поворот,
        /// на который она способна. Ноль, пока движением управляет клип: удар, остановка, разворот.
        /// </summary>
        public Vector3 Load { get; private set; }
        public float VerticalSpeed => vertical;
        public float Gravity => gravity;
        public float TakeoffSpeed => Mathf.Sqrt(2f * gravity * jumpHeight);
        /// <summary>Через сколько секунд стопы коснутся земли. Бесконечность, если земли под ногами не видно.</summary>
        public float TimeToGround { get; private set; } = float.PositiveInfinity;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            input = GetComponent<PlayerInputReader>();
            combat = GetComponent<PlayerCombat>();
            dash = GetComponent<PlayerDash>();
            reel = GetComponent<PlayerReel>();
            vitals = GetComponent<PlayerVitals>();
            perks = GetComponent<PlayerPerks>();
            animator = GetComponentInChildren<Animator>();
        }

        private void Start() => look = FindFirstObjectByType<PlayerCamera>();

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return; // пауза: время стоит, сглаживание на нуле делит на ноль
            bool onGround = body.isGrounded && vertical <= 0f;
            if ((transform.position - stood).sqrMagnitude > 25f) leapt = false; // её перенесло
            if (onGround)
            {
                bool landed = leapt && sinceGrounded > 0.05f; // стопы отрываются не в тот же кадр
                if (landed)
                {
                    leapt = false;
                    if (!Floats) Landed?.Invoke(transform.position);
                }
                sinceGrounded = 0f;
                airJumped = 0;
                IsJumping = false;
                vertical = -2f - FloorHold; // прижимаем к земле, чтобы isGrounded не мигал
            }
            else
            {
                sinceGrounded += dt;
            }

            Heading = WorldDirection();
            sinceSteer = Heading == Vector3.zero ? sinceSteer + dt : 0f;
            Move(Heading, dt);
            Jump(dt);

            float before = vertical;
            if (Floats && (!onGround || combat.Rise > 0.01f)) // «Взмыв» отрывается прямо с земли
            {
                before = vertical = combat.Rise; // висит: гравитации нет, высоту ведёт клип
                IsJumping = true;                // и падать дальше будет «пулей», даже если просто сошла с края
            }
            else if (!onGround || vertical > 0f) vertical -= gravity * dt;
            // Среднее за кадр: высота прыжка не зависит от частоты кадров.
            Vector3 from = transform.position;
            CollisionFlags hit = body.Move((planar + Vector3.up * ((before + vertical) * 0.5f)) * dt);
            if ((hit & CollisionFlags.Above) != 0 && vertical > 0f) vertical = 0f;
            FeelWall(transform.position - from, dt);
            stood = transform.position;

            TimeToGround = IsAirborne ? PredictLanding() : 0f;
            animator.SetBool(GroundedId, !IsAirborne && windupLeft < 0f);
            animator.SetBool(SlidingId, IsSliding);
            animator.SetBool(TurningId, IsTurning);
            // Пока играют свои клипы, бег под ними держим наготове: после проезда стоим, после разворота бежим.
            if (IsSliding) animator.SetFloat(SpeedId, 0f, 0.05f, dt);
            else if (IsTurning) animator.SetFloat(SpeedId, runSpeed);
            else if (Striking) animator.SetFloat(SpeedId, Heading == Vector3.zero ? 0f : runSpeed);
            else if (Reeling || (dash != null && dash.Leads)) animator.SetFloat(SpeedId, 0f); // эти клипы до конца ведут PlayerReel и PlayerDash
            else animator.SetFloat(SpeedId, planar.magnitude, 0.08f, dt);
            bullet = Mathf.MoveTowards(bullet, IsBullet ? 1f : 0f, dt / 0.16f);
            float pose = Mathf.SmoothStep(0f, 1f, bullet);
            animator.SetFloat(BulletId, pose);
            // Ноги перебирают во столько раз чаще, во сколько скорость выше той, под которую сделан клип: стопы не скользят.
            animator.SetFloat(RunRateId, Mathf.Max(planar.magnitude / Mathf.Lerp(RunClipSpeed, BulletClipSpeed, pose), 1f), 0.05f, dt);
        }

        private bool Striking => combat != null && combat.IsAttacking;
        /// <summary>По воздуху её ведёт приём или прицел: гравитации нет.</summary>
        public bool Floats => combat != null && combat.Floats;
        /// <summary>Кувыркается, ноги ещё не на земле.</summary>
        public bool Dashing => dash != null && dash.IsDashing;

        private bool Reeling => reel != null && reel.Leads;
        /// <summary>Не слушается: пошатнулась от удара, сбита с ног, встаёт или умирает.</summary>
        public bool IsOut => reel != null && reel.IsOut;
        /// <summary>Играет клип «получила удар».</summary>
        public bool IsHurt => reel != null && reel.IsHurt;
        /// <summary>Кувыркается или пошатнулась: нажатое сейчас не пропадает, а ждёт, пока она снова сможет.</summary>
        public bool HoldsPresses => Dashing || (reel != null && reel.IsStunned);
        public bool IsDead => vitals != null && vitals.IsDead;

        /// <summary>Катится прямо через врага: тела перед ней не расступаются.</summary>
        public bool PassesThrough => dash != null && dash.IsThrough;

        private Vector3 WorldDirection()
        {
            var direction = new Vector3(input.Move.x, 0f, input.Move.y);
            if (IsDead || direction.sqrMagnitude < 0.04f) return Vector3.zero;
            direction = direction.normalized; // бежим всегда в полную силу
            // «Вперёд» это куда смотрит игрок. Сама камера может облетать героиню на ударах и прыжках, управление от этого не уходит.
            if (look != null) return Quaternion.Euler(0f, look.Yaw, 0f) * direction;
            if (view == null && Camera.main != null) view = Camera.main.transform;
            return view == null ? direction : Quaternion.Euler(0f, view.eulerAngles.y, 0f) * direction;
        }

        private void Move(Vector3 direction, float dt)
        {
            if (Reeling)
            {
                IsSliding = IsTurning = false;
                Load = Vector3.zero;
                courseRate = yawRate = 0f;
                windupLeft = -1f;
                planar = reel.Velocity;
                DropGears();
                return;
            }

            if (Striking)
            {
                IsSliding = IsTurning = false;
                Load = Vector3.zero;
                courseRate = yawRate = 0f;
                planar = combat.Velocity;
                if (!combat.KeepsGear) DropGears(); // обычный удар катаной съедает весь разгон
                return;
            }

            if (dash != null && dash.Leads)
            {
                IsSliding = IsTurning = false;
                Load = Vector3.zero;
                courseRate = yawRate = 0f;
                planar = dash.Velocity;
                // Перекат в любую сторону разгон хранит, и счётчик идёт. Но если игрок никуда не бежит, это уже остановка.
                if (sinceSteer >= releaseTime) DropGears();
                else gearTime += dt;
                return;
            }

            bool steering = direction.sqrMagnitude > 0.01f;
            if (!steering && Gear > 0 && !IsAirborne && sinceSteer < releaseTime)
            {
                // Палец перескакивает с кнопки на кнопку: разгон этого не замечает.
                direction = planar.normalized;
                steering = true;
            }
            if (Turn(direction, steering, dt))
            {
                Load = Vector3.zero;
                courseRate = yawRate = 0f;
                return;
            }

            Shift(direction, steering, dt);

            if (steering || IsAirborne || planar == Vector3.zero) IsSliding = false;
            else if (planar.magnitude > slideFrom) IsSliding = true;

            Vector3 before = planar;
            if (IsAirborne) Glide(direction, steering, dt);
            else if (IsSliding) Slide(dt);
            else if (steering) Carve(direction, dt);
            else planar = Vector3.MoveTowards(planar, Vector3.zero, acceleration * dt);
            if (!IsAirborne) airForce = Vector3.zero;
            if (IsAirborne || !steering) courseRate = 0f;
            Load = IsSliding ? Vector3.zero : (planar - before) / (dt * (IsAirborne ? airAcceleration : Gear > 0 ? Pace * boosts[Gear - 1].turn * Mathf.Deg2Rad : Grip));
            Face(direction, steering, dt);
        }

        /// <summary>Обычный бег, без передач и карточек, м/с.</summary>
        public float BaseSpeed => runSpeed;
        /// <summary>Скорость бега на нынешней передаче, м/с.</summary>
        public float Pace => PaceOf(Gear);
        private float PaceOf(int gear) => (gear > 0 ? boosts[gear - 1].speed : runSpeed) + Faster;

        /// <summary>Набирает и теряет передачи. Сбросы от удара, разворота и стены — там, где они случаются.</summary>
        private void Shift(Vector3 direction, bool steering, float dt)
        {
            sinceSharp += dt;
            float speed = planar.magnitude;
            if (IsAirborne)
            {
                // Прыжок разгон хранит, счётчик стоит. Но если в полёте погасить скорость, передача уходит вместе с ней.
                while (Gear > 0 && speed < PaceOf(Gear - 1)) SetGear(Gear - 1);
                return;
            }
            if (!steering)
            {
                if (Gear > 0 || sinceSteer >= releaseTime) DropGears();
                return;
            }

            float off = speed > 3f ? Vector3.Angle(planar, direction) : 0f;
            if (off > turnAngle)
            {
                DropGears();
            }
            else if (off > sharpAngle)
            {
                if (sinceSharp < sharpPause) return;
                sinceSharp = 0f;
                SetGear(Mathf.Max(Gear - 1, 0));
            }
            else
            {
                gearTime += dt;
                if (Gear < TopGear && gearTime >= NextAfter(Gear)) SetGear(Gear + 1);
            }
        }

        /// <summary>Включает передачу и начинает счётчик заново.</summary>
        private void SetGear(int gear)
        {
            int before = Gear;
            Gear = gear;
            gearTime = 0f;
            if (gear != before) GearChanged?.Invoke(before, gear);
        }

        private void DropGears() => SetGear(0);

        /// <summary>Вскользь по стене можно, в лоб нельзя: сравнивает, сколько пробежала на самом деле и сколько должна была.</summary>
        private void FeelWall(Vector3 moved, float dt)
        {
            moved.y = 0f;
            float wanted = planar.magnitude;
            blocked = wanted > 3f && moved.magnitude < wanted * 0.5f * dt ? blocked + dt : 0f;
            if (blocked > wallTime) DropGears();
        }

        /// <summary>Самое большое ускорение вбок на обычном бегу, м/с²: столько нужно, чтобы пройти дугу carveRadius.</summary>
        private float Grip => runSpeed * runSpeed / Mathf.Max(carveRadius, 0.1f);

        /// <summary>Бег по дуге: скорость не перескакивает на новое направление, а доворачивает, насколько хватает сцепления.</summary>
        private void Carve(Vector3 direction, float dt)
        {
            float speed = planar.magnitude, wish = Yaw(direction);
            float course = speed > 0.5f ? Yaw(planar) : wish;
            float sharp = Mathf.InverseLerp(20f, 120f, Mathf.Abs(Mathf.DeltaAngle(course, wish)));

            bool boosted = Gear > 0;
            float limit = boosted ? boosts[Gear - 1].turn : Mathf.Min(Grip / Mathf.Max(speed, 0.5f) * Mathf.Rad2Deg, 1080f);
            course = Mathf.SmoothDampAngle(course, wish, ref courseRate, carveEase * Mathf.Clamp01(speed / runSpeed), limit, dt);

            // На обычном бегу сцепление одно на всё: пока ноги держат дугу, разогнаться нечем. На передачах поворот скорость не ест.
            float busy = Mathf.Clamp01(Mathf.Abs(courseRate) / limit);
            float goal = Pace * (boosted ? 1f : 1f - carveLoss * sharp);
            float share = boosted ? 1f : goal > speed ? 1f - busy * busy : 0.6f;
            speed = Mathf.MoveTowards(speed, goal, acceleration * share * dt);
            planar = Quaternion.Euler(0f, course, 0f) * Vector3.forward * speed;
        }

        /// <summary>Полёт: набранная скорость остаётся, её можно только подталкивать.</summary>
        private void Glide(Vector3 direction, bool steering, float dt)
        {
            float ease = Mathf.Max(airEase, 0.01f);
            Vector3 force = steering
                ? Vector3.ClampMagnitude((direction * Pace - planar) / (3f * ease), airAcceleration)
                : Vector3.ClampMagnitude(planar / -dt, airDrag);
            airForce = Vector3.Lerp(airForce, force, 1f - Mathf.Exp(-dt / ease));
            planar += airForce * dt;
        }

        /// <summary>
        /// Поворот корпуса. На скорости он уходит вперёд движения не дальше заноса, на месте смотрит сразу куда надо.
        /// На передачах заноса нет: корпус смотрит туда, куда героиня летит.
        /// </summary>
        private void Face(Vector3 direction, bool steering, float dt)
        {
            float yaw = transform.eulerAngles.y, speed = planar.magnitude;
            bool nose = IsAirborne && speed > 2f; // в полёте без ввода нос возвращается по ходу движения
            if (!steering && !nose)
            {
                yawRate = 0f;
                return;
            }
            float wish = steering ? Yaw(direction) : Yaw(planar);
            float course = speed > 0.5f ? Yaw(planar) : wish;
            float drift = Mathf.Lerp(180f, IsAirborne ? airDrift : Gear > 0 ? 0f : carveDrift, Mathf.InverseLerp(2f, 7f, speed));
            float aim = course + Mathf.Clamp(Mathf.DeltaAngle(course, wish), -drift, drift);
            yaw = Mathf.SmoothDampAngle(yaw, aim, ref yawRate, IsAirborne ? 0.16f : 0.06f, IsAirborne ? airTurnSpeed : turnSpeed, dt);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private static float Yaw(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

        /// <summary>
        /// Резкий сброс в начале и долгий мягкий хвост: управление чувствуется сразу, а инерция видна.
        /// Корень скорости убывает равномерно, поэтому с меньшей скорости проезд сам выходит короче.
        /// </summary>
        private void Slide(float dt)
        {
            float speed = planar.magnitude;
            float root = Mathf.Sqrt(speed) - Mathf.Sqrt(runSpeed) / Mathf.Max(slideTime, 0.01f) * dt;
            planar = root > 0f ? planar * (root * root / speed) : Vector3.zero;
        }

        /// <summary>Разворот через правое плечо. Возвращает true, пока сам управляет движением.</summary>
        private bool Turn(Vector3 direction, bool steering, float dt)
        {
            if (IsAirborne || !steering || windupLeft >= 0f)
            {
                IsTurning = false;
                return false;
            }
            if (!IsTurning)
            {
                if (planar.magnitude < turnFrom || Vector3.Angle(planar, direction) < turnAngle) return false;
                // Клип крутит только через правое плечо. Если она уже заходит влево, пусть доходит дугой, а не вертится обратно.
                if (Mathf.Repeat(Yaw(direction) - transform.eulerAngles.y, 360f) > 215f) return false;
                IsTurning = true;
                IsSliding = false;
                turnTime = 0f;
                turnYaw = transform.eulerAngles.y;
                turnVelocity = planar;
                turnBy = TurnTo(direction);
                turnByRate = 0f;
                DropGears();
            }
            else if (turnTime < TurnBrake && Vector3.Angle(turnVelocity, direction) < 60f)
            {
                IsTurning = false; // передумал ещё в заносе: бежим дальше, как бежали
                return false;
            }

            turnTime += dt;
            // Куда выбежать, решает стик прямо сейчас, а не в момент нажатия. Доворачиваем плавно, без рывка корпусом.
            turnBy = Mathf.SmoothDamp(turnBy, TurnTo(direction), ref turnByRate, 0.08f, turnSpeed, dt);
            transform.rotation = Quaternion.Euler(0f, turnYaw + turnBy * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(TurnSpinFrom, TurnSpinTo, turnTime)), 0f);
            planar = turnTime < TurnBrake
                ? turnVelocity * (1f - turnTime / TurnBrake)
                : Quaternion.Euler(0f, turnYaw + turnBy, 0f) * Vector3.forward * (runSpeed * Mathf.Min((turnTime - TurnBrake) / TurnPush, 1f));
            if (turnTime >= TurnLength) IsTurning = false;
            return true;
        }

        /// <summary>На сколько градусов вправо надо повернуть от начала разворота, чтобы смотреть по стику.</summary>
        private float TurnTo(Vector3 direction) => Mathf.Clamp(Mathf.Repeat(Yaw(direction) - turnYaw, 360f), 90f, 270f);

        private void Jump(float dt)
        {
            if (input.JumpPressed) sinceJumpAsked = 0f;
            else if (!HoldsPresses) sinceJumpAsked += dt; // нажатый в кувырке прыжок ждёт, пока она встанет на ноги
            // Прыжок прерывает удар, но не раньше, чем тот попадёт.
            if (!IsAirborne && windupLeft < 0f && !Dashing && !IsOut && WantsJump && (combat == null || combat.CanLeave))
            {
                sinceJumpAsked = 99f;
                if (combat != null) combat.Leave();
                // С места присед читается целиком, на бегу он короче, чтобы не терять темп.
                float rate = planar.magnitude > runSpeed * 0.6f ? runWindupRate : 1f;
                windupLeft = jumpWindup / rate;
                animator.SetFloat(StartRateId, rate);
                animator.SetTrigger(JumpId);
            }

            else if (LeapsAgain) LeapAgain();

            if (windupLeft < 0f) return;
            windupLeft -= dt;
            if (windupLeft >= 0f) return;
            windupLeft = -1f;
            IsJumping = leapt = true;
            vertical = TakeoffSpeed;
        }

        /// <summary>
        /// «Двойной прыжок»: Пробел в воздухе. Прерывает приём, как и на земле, но не раньше, чем тот попал. У самой земли нажатие ждёт её:
        /// это уже обычный следующий прыжок.
        /// </summary>
        private bool LeapsAgain => airJumped < AirJumps && IsAirborne && windupLeft < 0f && WantsJump && !Dashing && !IsOut && (vertical > 0f || TimeToGround > jumpBuffer)
            && (combat == null || (combat.CanLeave && !combat.IsNailing));

        private void LeapAgain()
        {
            airJumped++;
            sinceJumpAsked = 99f;
            if (combat != null) combat.Leave();
            IsJumping = leapt = true;
            vertical = TakeoffSpeed;
            animator.CrossFadeInFixedTime("Jump_Air", 0.08f);
            DustFx.Ring(transform.position, planar, 0.6f);
            LeaptAgain?.Invoke();
        }

        /// <summary>Прыжок по Пробелу, в который её уносит сам приём: приземление после него считается.</summary>
        public void Vault() => leapt = true;

        /// <summary>Присед отменён: с земли её уносит сам удар.</summary>
        public void Uncrouch()
        {
            sinceJumpAsked = 99f;
            windupLeft = -1f;
            animator.ResetTrigger(JumpId);
        }

        /// <summary>Взлёт без приседа, сразу с этой скоростью по земле: выход из «Сквозняка».</summary>
        public void Leap(Vector3 velocity)
        {
            sinceJumpAsked = 99f;
            windupLeft = -1f;
            planar = velocity;
            IsJumping = leapt = true;
            vertical = TakeoffSpeed;
        }

        /// <summary>Скорость, с которой её отпустил перекат.</summary>
        public void Carry(Vector3 velocity)
        {
            planar = velocity;
            animator.SetFloat(SpeedId, velocity.magnitude);
        }

        /// <summary>
        /// По героине ударили: сгорает разгон, уходит здоровье. Возвращает false, если мимо: в кувырке, на «Сквозняке» и пока она лежит, её не задеть.
        /// Крупный враг бьёт сильнее и роняет на землю. От обычного удара она шатается (PlayerReel, клипы Hurt_…), а посреди тяжёлого приёма,
        /// на бегу и в прыжке её только качает (PlayerLean).
        /// </summary>
        public bool TakeBlow(Vector3 way, bool big = false)
        {
            if (Dashing || IsDead || (reel != null && reel.IsUntouchable) || (combat != null && combat.RidesBlade)) return false;
            if (perks != null && perks.Covers()) return false; // «Панцирь»: удар не прошёл
            DropGears();
            if (big && reel != null) reel.Knock(way);
            if (vitals != null) vitals.TakeBlow(big);
            if (!big && reel != null) reel.Stagger(way);
            Struck?.Invoke(way);
            return true;
        }

        private float PredictLanding()
        {
            const float radius = 0.2f;
            float falling = Mathf.Max(-vertical, 0f);
            Vector3 from = transform.position + Vector3.up;
            // Запас по дальности: столько пролетим за секунду.
            if (!Physics.SphereCast(from, radius, Vector3.down, out RaycastHit hit, falling + gravity * 0.5f + 1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return float.PositiveInfinity;
            float height = Mathf.Max(hit.distance + radius - 1f, 0f);
            return (-falling + Mathf.Sqrt(falling * falling + 2f * gravity * height)) / gravity;
        }
    }
}
