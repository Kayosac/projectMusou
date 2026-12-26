using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Получила удар, сбита с ног и смерть. Обычный враг её шатает: клип Hurt_… с той стороны, откуда прилетело. Удар крупного врага роняет
    /// её на спину, встаёт она рывком. Когда здоровье кончилось, играет распад.
    /// Пока ведёт этот скрипт, ни бить, ни бежать нельзя. Сбитую с ног ещё и не задеть, пошатнувшуюся можно. Двигает героиню PlayerController: он спрашивает отсюда Velocity.
    /// </summary>
    [DefaultExecutionOrder(-7)] // после ввода, до PlayerCombat и PlayerDash: они в этот же кадр видят, что управление забрали
    [RequireComponent(typeof(PlayerController), typeof(PlayerVitals))]
    public sealed class PlayerReel : MonoBehaviour
    {
        // Подогнано под клипы Hurt_…, Knockdown, Get_Up и Death, секунды. Менять только вместе с ними.
        private const float HurtPeak = 0.06f, HurtFree = 13f / 60f, HurtLength = 0.6f; // сильнее всего согнута, снова слушается, клип доиграл
        private const float DownLength = 64f / 60f, MayRise = 46f / 60f;   // лежит до конца клипа, но по любой кнопке встаёт раньше
        private const float RiseFree = 0.5f, RiseLength = 70f / 60f;       // на ногах и слушается, клип доиграл
        private const float DeathLength = 220f / 60f, MeltFrom = 1f, MeltTo = 3.65f;
        private const float FaceRate = 2400f, DeathFaceRate = 540f, HurtFaceRate = 900f;        // как быстро разворачивается к обидчику и спиной к камере, °/с
        private const float KnockWait = 0.6f;                              // сбили в воздухе: столько ждём земли

        [Header("Пропустила удар обычного врага")]
        [SerializeField, Tooltip("На сколько метров её отбрасывает")] private float push = 0.55f;
        [SerializeField, Range(0f, 0.2f), Tooltip("На сколько секунд всё замирает в самый миг удара. 0 — не замирает")] private float freeze = 0.05f;
        [SerializeField, Tooltip("Чаще, чем раз в столько секунд, с ног не сбивают: удары ранят, но только покачивают")] private float steady = 0.7f;
        [SerializeField, Tooltip("Обрывает начатый удар. Тяжёлые приёмы не обрывает никогда. Выключить — не обрывает никакие")] private bool breaksStrikes = true;
        [SerializeField, Tooltip("Бежит быстрее этого — не останавливается, её только качает, м/с")] private float footing = 6f;

        private static readonly int AttackSpeedId = Animator.StringToHash("AttackSpeed");

        private enum State { None, Hurt, Down, Rise, Dying, Gone }

        private PlayerController player;
        private PlayerInputReader input;
        private PlayerVitals vitals;
        private PlayerCombat combat;
        private PlayerDash dash;
        private KatanaFlight flight;
        private PlayerFeet feet;
        private PlayerGaze gaze;
        private PlayerCamera view;
        private Animator animator;
        private State state;
        private Quaternion face;
        private Vector3 shove; // куда отбрасывает, по земле, вместе с длиной
        private float time, due, frozen, sinceHurt = 99f;

        /// <summary>Движением и позой сейчас управляет этот скрипт.</summary>
        public bool Leads => IsUntouchable || IsStunned;
        /// <summary>Лежит, встаёт или умирает: её не задеть.</summary>
        public bool IsUntouchable => state == State.Down || state == State.Dying || state == State.Gone || (state == State.Rise && time < RiseFree);
        /// <summary>Пошатнулась от удара и ещё не слушается. Нажатое в это время сработает, как только она соберётся.</summary>
        public bool IsStunned => state == State.Hurt && time < HurtFree;
        /// <summary>Играет клип «получила удар», до самого конца.</summary>
        public bool IsHurt => state == State.Hurt;
        /// <summary>Не слушается: пошатнулась, лежит, встаёт, умирает или вот-вот упадёт.</summary>
        public bool IsOut => Leads || due > 0f || vitals.IsDead;
        /// <summary>Скорость по земле.</summary>
        public Vector3 Velocity { get; private set; }
        /// <summary>Насколько уже распалась, от 0 до 1.</summary>
        public float Melt => state == State.Gone ? 1f : state == State.Dying ? Mathf.InverseLerp(MeltFrom, MeltTo, time) : 0f;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            input = GetComponent<PlayerInputReader>();
            vitals = GetComponent<PlayerVitals>();
            combat = GetComponent<PlayerCombat>();
            dash = GetComponent<PlayerDash>();
            flight = GetComponent<KatanaFlight>();
            feet = GetComponent<PlayerFeet>();
            gaze = GetComponent<PlayerGaze>();
            animator = GetComponentInChildren<Animator>();
        }

        private void Start() => view = FindFirstObjectByType<PlayerCamera>();
        private void OnEnable()
        {
            vitals.Began += Stand;
            vitals.Rose += OnRose;
        }

        private void OnDisable()
        {
            vitals.Began -= Stand;
            vitals.Rose -= OnRose;
            Thaw();
        }

        /// <summary>Второй шанс: падает там, где стояла, и встаёт. Пока лежит, её не задеть.</summary>
        private void OnRose() => Knock(-transform.forward);

        /// <summary>Сбить с ног. way — куда ударили, по земле.</summary>
        public void Knock(Vector3 way)
        {
            if (IsUntouchable) return;
            way.y = 0f;
            face = Quaternion.LookRotation(way.sqrMagnitude > 0.0001f ? -way : transform.forward);
            due = KnockWait;
        }

        /// <summary>
        /// Пошатнуть: удар обычного врага. way — куда ударили, по земле. Тяжёлый приём он не сбивает, бегущую и прыгающую не останавливает:
        /// тогда возвращает false, и её только качает.
        /// </summary>
        public bool Stagger(Vector3 way)
        {
            way.y = 0f;
            if (IsOut || sinceHurt < steady || way.sqrMagnitude < 0.0001f) return false;
            if (player.IsAirborne || player.IsCrouching || player.IsTurning) return false;
            // Выходы из «Сквозняка» это уже бег, хотя для боя ещё удар.
            if (combat.IsAttacking && !combat.IsDrafting ? combat.StandsFirm || (!breaksStrikes && !combat.CanLeave) : player.PlanarVelocity.magnitude > footing) return false;
            way.Normalize();

            // Клипов четыре, а бьют с любой стороны: остаток доворачивает корпус, и взгляд в клипе приходится ровно на обидчика.
            float from = Vector3.SignedAngle(transform.forward, -way, Vector3.up), side = Mathf.Round(from / 90f) * 90f;
            string clip = side == 0f ? "Hurt_F" : side == 90f ? "Hurt_R" : side == -90f ? "Hurt_L" : "Hurt_B";
            face = Quaternion.Euler(0f, transform.eulerAngles.y + from - side, 0f);
            // С края мелкий враг её не сталкивает.
            bool footed = Physics.Raycast(transform.position + way * (push + 0.3f) + Vector3.up * 0.5f, Vector3.down, out _, 1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            shove = footed ? way * push : Vector3.zero;

            combat.Break();
            Enter(State.Hurt, clip, 0.02f);
            sinceHurt = 0f;
            frozen = freeze;
            // Мир замирает вместе с ней. Если он уже вязнет, то замедление длиннее, и перебивать его нельзя.
            if (freeze > 0f && WorldTime.Pace > 0.99f) WorldTime.Slow(0.08f, HurtPeak + freeze, 0.08f);
            if (footed) DustFx.Kick(transform.position, way * 4f, 0.25f);
            return true;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Velocity = Vector3.zero;
            sinceHurt += dt;
            if (state == State.Hurt && frozen > 0f && time >= HurtPeak)
            {
                // Замерла согнутой: этот миг и читается как удар.
                frozen -= dt;
                animator.speed = frozen > 0f ? 0f : 1f;
                if (frozen > 0f) dt = 0f;
            }
            float before = time;
            time += dt;
            switch (state)
            {
                case State.None: break;
                case State.Hurt:
                    if (player.IsAirborne)
                    {
                        state = State.None;
                        Thaw();
                        break;
                    }
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, face, HurtFaceRate * dt);
                    // Точный путь за кадр: длина отброса не зависит от частоты кадров.
                    if (before < HurtFree && dt > 0f) Velocity = shove * ((Pushed(time) - Pushed(before)) / dt);
                    if (time >= HurtFree) Release(HurtLength);
                    break;
                case State.Down:
                    if (player.IsAirborne) // проехала на спине до края и сорвалась
                    {
                        state = State.None;
                        break;
                    }
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, face, FaceRate * dt);
                    Velocity = face * Vector3.forward * animator.GetFloat(AttackSpeedId);
                    if (time >= DownLength || (time >= MayRise && Asks)) Enter(State.Rise, "Get_Up", 0.05f);
                    break;
                case State.Rise:
                    if (time >= RiseFree) Release(RiseLength);
                    break;
                case State.Dying:
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, face, DeathFaceRate * dt);
                    if (time < DeathLength) break;
                    state = State.Gone;
                    vitals.End();
                    break;
            }
            if (IsUntouchable) return;

            if (vitals.IsDead)
            {
                if (!player.IsAirborne) Die();
                else if (combat.Floats)
                {
                    // Зависла в прицеле: отпускаем, умирать она будет на земле.
                    combat.Break();
                    animator.CrossFadeInFixedTime("Jump_Air", 0.12f);
                }
            }
            else if (due > 0f)
            {
                if (!player.IsAirborne) Fall();
                else due -= dt;
            }
        }

        /// <summary>Уже слушается. Удар, перекат и прыжок сами включают свои клипы, бег включаем здесь.</summary>
        private void Release(float length)
        {
            bool taken = combat.IsAttacking || dash.Leads || player.IsCrouching || player.IsAirborne;
            bool runs = !taken && player.Wish != Vector3.zero;
            if (runs) animator.CrossFadeInFixedTime("Move", 0.12f);
            if (taken || runs || time >= length) state = State.None;
        }

        /// <summary>Какую долю отброса уже проехала: почти весь он в первую десятую секунды.</summary>
        private static float Pushed(float t)
        {
            float left = 1f - Mathf.Clamp01(t / HurtFree);
            return 1f - left * left * left;
        }

        private void Thaw()
        {
            if (frozen > 0f && animator != null) animator.speed = 1f;
            frozen = 0f;
        }

        private bool Asks => input.Move.sqrMagnitude > 0.04f || input.AttackPressed || input.ShotPressed || input.JumpPressed || input.DashPressed;

        private void Fall()
        {
            due = 0f;
            combat.Break();
            Enter(State.Down, "Knockdown", 0.03f);
        }

        private void Die()
        {
            due = 0f;
            combat.Break();
            if (flight.IsAway) flight.Recall(0.15f); // в клипе она опирается на катану
            // В клипе она сама разворачивается лицом к игроку, для этого в начале должна стоять к нему спиной.
            face = Quaternion.Euler(0f, view != null ? view.Yaw : transform.eulerAngles.y, 0f);
            if (feet != null) feet.enabled = false;
            if (gaze != null) gaze.enabled = false;
            Enter(State.Dying, "Death", 0.05f);
        }

        private void Enter(State next, string clip, float blend)
        {
            Thaw();
            state = next;
            time = 0f;
            animator.CrossFadeInFixedTime(clip, blend, 0, 0f);
        }

        /// <summary>Новая вылазка: снова цела и на ногах.</summary>
        private void Stand()
        {
            if (state == State.Dying || state == State.Gone)
            {
                if (feet != null) feet.enabled = true;
                if (gaze != null) gaze.enabled = true;
            }
            Thaw();
            state = State.None;
            due = 0f;
            Velocity = Vector3.zero;
            combat.Break();
            flight.Drop();
            animator.Play("Idle", 0, 0f);
        }
    }
}
