using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Перекат на Shift: кувырок туда, куда жмёт игрок, а без направления вперёд. Прерывает любой удар катаны, разгон не сбивает.
    /// Если нажать, когда враг вот-вот ударит (у его кулака уже вспыхнул блик), выходит «Сквозь»: время вокруг героини вязнет.
    /// Когда игрок жмёт на врага или никуда, она перекатывается прямо через него и встаёт к нему спиной. ЛКМ сразу после этого даёт «Ответ».
    /// Клипов два. Roll кончается бегом. Если к концу кувырка игрок никуда не жмёт, его подхватывает Roll_Stop: занос в низком выпаде и подъём.
    /// Двигает героиню PlayerController: он спрашивает отсюда Velocity.
    /// </summary>
    [DefaultExecutionOrder(-3)] // после ввода и PlayerCombat, до PlayerController
    [RequireComponent(typeof(PlayerController), typeof(PlayerInputReader))]
    public sealed class PlayerDash : MonoBehaviour
    {
        // Подогнано под клипы Roll и Roll_Stop, секунды: коснулась плечом, выбор между бегом и заносом, упёрлась ногой, Roll пришёл в позу бега.
        // До Choose клипы совпадают кадр в кадр. IntoRun — доля цикла бега, в которую выходит Roll. Менять только вместе с клипами.
        private const float Touch = 0.15f, Choose = 0.25f, Free = 20f / 60f, Length = 32f / 60f, StopLength = 0.9f, IntoRun = 1f / 28f;
        private const float Skid = 1.5f * (Length - Choose); // занос: при таком времени путь с места выходит ровно fromRest

        [Header("Перекат")]
        [SerializeField, Tooltip("На сколько метров обгоняет бег")] private float ahead = 2.2f;
        [SerializeField, Tooltip("Путь, если никуда не бежит, м")] private float fromRest = 4.8f;
        [SerializeField, Tooltip("Сколько секунд помним нажатие, сделанное раньше времени")] private float buffer = 0.2f;
        [SerializeField, Tooltip("Сколько стоит на ногах, прежде чем перекатится снова, с")] private float pause = 0.12f;

        [Header("Сквозь: перекат, когда враг вот-вот ударит")]
        [SerializeField, Tooltip("На сколько дальше своей руки враг ещё считается опасным, м")] private float margin = 0.6f;
        [SerializeField, Range(0f, 90f), Tooltip("Жмёт на врага с такой точностью — катится прямо через него, градусы. Иначе туда, куда жмёт")] private float aim = 40f;
        [SerializeField, Tooltip("За спиной врага встаёт на таком расстоянии, м")] private float behind = 1.9f;
        [SerializeField, Tooltip("Сколько секунд после переката ЛКМ бьёт «Ответом»")] private float reply = 1f;
        [SerializeField, Range(0.02f, 1f), Tooltip("Темп мира: 0,12 — в восемь раз медленнее. Героиня движется как обычно")] private float slow = 0.12f;
        [SerializeField, Tooltip("Сколько секунд мир вязнет после переката и за сколько отпускает")] private Vector2 slowHold = new Vector2(0.9f, 0.35f);

        private const float Late = 0.08f;     // направление, нажатое чуть позже Shift, тоже считается
        private const float TurnRate = 2400f; // градусов в секунду: разворот на месте занимает три-четыре кадра

        private PlayerController player;
        private PlayerInputReader input;
        private PlayerCombat combat;
        private Animator animator;

        private bool through, stops, touched, planted;
        private float time, ends, rush, scrape;
        private float sinceAsked = 99f, sinceEnd = 99f;

        /// <summary>Движением сейчас управляет перекат: и сам кувырок, и подъём после него.</summary>
        public bool Leads { get; private set; }
        /// <summary>Кувырок, ноги ещё не на земле: её не задеть, но и ударить она не может.</summary>
        public bool IsDashing => Leads && time < Free;
        /// <summary>Катится прямо через врага.</summary>
        public bool IsThrough => Leads && through;
        /// <summary>Скорость по земле, которую задаёт перекат.</summary>
        public Vector3 Velocity { get; private set; }
        /// <summary>Куда катится, длина 1.</summary>
        public Vector3 Way { get; private set; } = Vector3.forward;
        /// <summary>С какой скоростью побежит дальше.</summary>
        public Vector3 Exit => stops ? Vector3.zero : Way * ends;
        /// <summary>Сколько длится: выход в бег короче, занос дольше.</summary>
        private float Whole => stops ? Choose + Skid : Length;
        /// <summary>«Перекат»: катится на столько метров дальше. Ставит PlayerPerks. Сквозь врага путь прежний: за его спиной встаёт там же.</summary>
        public float Farther { get; set; }
        /// <summary>«Вязкий миг»: после «Сквозь» мир вязнет на столько секунд дольше. Ставит PlayerPerks.</summary>
        public float Longer { get; set; }
        /// <summary>От чьего удара уходит этим перекатом. Пусто — просто катится.</summary>
        public EnemyBody Striker { get; private set; }
        /// <summary>Начался перекат.</summary>
        public event Action Dashed;
        /// <summary>«Сквозь» удался, увернулась от этого врага. Приходит после Dashed. Часть материальности возвращает PlayerVitals.</summary>
        public event Action<EnemyBody> Slipped;
        /// <summary>Вышла из кувырка и упёрлась ногой в землю.</summary>
        public event Action Planted;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            input = GetComponent<PlayerInputReader>();
            combat = GetComponent<PlayerCombat>();
            animator = GetComponentInChildren<Animator>();
        }

        private void OnDisable() => Leads = false;

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            // «Сквозняк» до щелчка и «Занавес» до выстрела не прервать: нажатие ждёт их конца.
            // То же, пока она пошатнулась от удара.
            bool waits = (combat != null && !combat.CanBreak) || (player.HoldsPresses && !IsDashing);
            if (input.DashPressed) sinceAsked = 0f;
            else if (!waits || sinceAsked > buffer) sinceAsked += dt;
            sinceEnd += dt;

            if (Leads)
            {
                // Едва встала на ноги, удар и прыжок уже забирают её себе.
                bool taken = (combat != null && combat.IsAttacking) || player.IsCrouching || player.IsOut;
                if (taken) Stop();
                else if (time >= Whole || player.IsAirborne || (stops && time >= Free && player.Wish != Vector3.zero)) Finish();
            }
            bool ready = Leads ? time >= Free + pause : sinceEnd >= pause;
            if (ready && sinceAsked <= buffer && !player.IsOut && !player.IsAirborne && !player.IsCrouching && (combat == null || combat.CanBreak)) Begin();
            if (Leads) Advance(dt);
        }

        private void Begin()
        {
            sinceAsked = 99f;
            if (combat != null) combat.Break();
            time = 0f;
            Leads = true;
            stops = touched = planted = false;

            EnemyBody striker = Striker = FindStriker();
            Vector3 wish = player.Wish, to = striker != null ? striker.transform.position - transform.position : Vector3.zero;
            to.y = 0f;
            through = striker != null && (wish == Vector3.zero || Vector3.Angle(wish, to) <= aim);
            if (through)
            {
                float gap = to.magnitude;
                Way = gap > 0.05f ? to / gap : transform.forward;
                ends = 0f;
                Rush(gap + behind);
            }
            else Aim(wish);

            animator.CrossFadeInFixedTime("Roll", 0.04f);
            SpeedLinesFx.Burst(striker != null ? 1f : 0.8f);
            DustFx.Kick(transform.position, Way * 16f, 1f);
            Dashed?.Invoke();
            if (striker == null) return;
            WorldTime.Slow(slow, Length + slowHold.x + Longer, slowHold.y);
            if (combat != null) combat.OfferReply(Length + reply, striker);
            Slipped?.Invoke(striker);
        }

        private void Aim(Vector3 heading)
        {
            bool steers = heading != Vector3.zero;
            Way = steers ? heading : transform.forward;
            ends = steers ? player.Pace : 0f;
            Rush((steers ? ahead : fromRest) + Farther);
        }

        /// <summary>Враг, чей удар вот-вот придётся по героине. Если таких несколько, тот, кто ударит раньше.</summary>
        private EnemyBody FindStriker()
        {
            EnemyBody best = null;
            float soonest = float.PositiveInfinity;
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.IsAboutToHit || enemy.HitsIn >= soonest || !enemy.Reaches(transform.position, margin)) continue;
                soonest = enemy.HitsIn;
                best = enemy;
            }
            return best;
        }

        // Выстреливает и сразу теряет разгон: path(t) = ends·t + rush·(t − t²/2L). В заносе скорость гаснет до нуля за Skid.
        private void Rush(float distance) => rush = distance * 2f / Length;

        private float Path(float t)
        {
            float run = Mathf.Min(t, stops ? Choose : Length);
            float path = ends * run + rush * (run - run * run / (2f * Length));
            if (!stops) return path + Mathf.Max(t - Length, 0f) * ends;
            float left = 1f - Mathf.Clamp01((t - Choose) / Skid);
            return path + (ends + rush * (1f - Choose / Length)) * Skid / 3f * (1f - left * left * left);
        }

        private void Advance(float dt)
        {
            Vector3 wish = player.Wish;
            if (time < Late && wish != Vector3.zero && (!through || Vector3.Angle(wish, Way) > aim))
            {
                through = false;
                Aim(wish);
            }
            float from = time;
            time += dt;
            if (from < Choose && time >= Choose && wish == Vector3.zero)
            {
                stops = true;
                animator.CrossFadeInFixedTime("Roll_Stop", 0.05f, 0, time);
            }
            // Считаем точный путь за кадр, поэтому длина переката не зависит от частоты кадров.
            Velocity = Way * ((Path(time) - Path(from)) / dt);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(Way), TurnRate * dt);
            Dust(dt);
        }

        private void Dust(float dt)
        {
            if (!touched && time >= Touch)
            {
                touched = true;
                DustFx.Ring(transform.position, Velocity, 0.5f);
            }
            if (time < Free) return;
            if (!planted)
            {
                planted = true;
                scrape = 0f;
                DustFx.Kick(transform.position, Velocity, 0.8f);
                Planted?.Invoke();
            }
            // В заносе пыль летит из-под ноги, пока героиня едет.
            scrape += dt;
            if (!stops || scrape < 0.06f || Velocity.magnitude < 2.5f) return;
            scrape = 0f;
            DustFx.Kick(transform.position + transform.right * 0.35f, Velocity, 0.45f);
        }

        /// <summary>Докатилась: бежит дальше или встаёт.</summary>
        private void Finish()
        {
            Stop();
            if (player.IsAirborne)
            {
                player.Carry(Way * Mathf.Max(ends, 6f)); // слетела с края
                return;
            }
            Vector3 wish = player.Wish, speed = Exit;
            // Из заноса и из переката через врага уходит с разбега, а не с нуля. Назад сначала развернётся.
            if (speed == Vector3.zero && wish != Vector3.zero && Vector3.Angle(Way, wish) < 90f) speed = wish * Mathf.Max(Velocity.magnitude, player.Pace * 0.6f);
            player.Carry(speed);
            if (speed == Vector3.zero || player.WantsJump) return;
            // Длительность перехода задаётся в долях клипа, из которого уходим. Из заноса бег начинается с левой ноги: она уже впереди.
            animator.CrossFade("Move", stops ? 0.1f / StopLength : 0.06f / Length, 0, stops ? 0f : IntoRun);
        }

        private void Stop()
        {
            Leads = false;
            sinceEnd = 0f;
        }
    }
}
