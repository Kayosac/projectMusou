using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace Musou
{
    /// <summary>Чем врага задели: оружием (роботы и эффекты с карточек тоже) или телом героини на «Пуле».</summary>
    public enum HitBy { Weapon, Body }

    /// <summary>
    /// Насколько злы все враги сразу. Ставит уровень, на «Береге» это ступени орды (RunHorde). По умолчанию каждый бьёт так, как записано в префабе.
    /// </summary>
    public struct EnemyFury
    {
        /// <summary>Сколько врагов замахивается одновременно. 0 — как в префабе.</summary>
        public int AtOnce;
        /// <summary>Во сколько раз чаще замахиваются.</summary>
        public float Often;
        /// <summary>С какой скоростью враг бежит за героиней, пока замахивается, м/с. 0 — тормозит, как обычно, и бегущую не достаёт.</summary>
        public float Chase;

        public static EnemyFury Calm => new EnemyFury { Often = 1f };
    }

    /// <summary>
    /// Простой враг толпы: идёт на героиню, получает удары, летит, падает, умирает и через пару секунд возвращается.
    /// Коллайдеров у него нет: удары и толкотню считаем по списку All. Так дешевле для орды, и камера за толпу не цепляется.
    /// Сам бьёт медленно и предупреждает: долгий замах, у головы разгорается звезда и горит, пока можно увернуться. Урона пока нет, у героини нет ни здоровья, ни клипа «получила удар».
    /// Живёт по WorldTime: после уклонения «Сквозь» враги вязнут, а героиня нет.
    /// Если врага ведёт толпа (EnemyCrowd), ходит за него она, а удар, полёт, падение и смерть остаются здесь.
    /// </summary>
    [DefaultExecutionOrder(5)]
    public sealed class EnemyBody : MonoBehaviour
    {
        private enum State { Stand, Stagger, Air, Down, Dead, Gone, Swing, Obey }

        public const float Radius = 0.35f;
        private const float BigFrom = 1.25f; // с такого роста враг считается крупным
        private const float RunClipSpeed = 2.05f; // под этот шаг сделан клип Run
        private const float Gravity = 28f;
        private const float FallSeconds = 1.2f, GetUpSeconds = 3.6f; // длина клипов Fall и GetUp
        private const float DeathSeconds = 2.1f; // клип Death и ещё немного
        private const float SettleSeconds = FallSeconds + 0.15f; // после этого упавший уже не шевелится
        private const float PunchRest = 0.3f; // столько после касания мятежник ещё стоит в позе удара

        // В клипе Attack: с какой секунды начинаем (до неё он только приседает), когда попадает и когда уже уходит в айдл.
        private const float ClipFrom = 0.3f, ClipContact = 1.5f, ClipSwing = 3.05f;
        private const float Touch = 0.9f; // на таком расстоянии от центра до центра кулак как раз приходит в героиню
        private const float SwingBlend = 0.2f; // за сколько переходит из айдла или бега в замах
        private const float ChaseReach = 0.15f; // разогнанный замахивается издалека: за столько секунд бега до цели
        private const float LungeFrom = 0.25f; // какую долю этого времени (cue) ещё стоит, потом шагает

        private static readonly ProfilerMarker UpdateTime = new ProfilerMarker("Musou.Enemy.Body"), CrowdTime = new ProfilerMarker("Musou.Enemy.Push");
        private static readonly List<EnemyBody> all = new List<EnemyBody>();
        // Кто где стоит и сколько замахов в этом кадре. Считаем один раз на всех: в драке это спрашивают десятки врагов.
        private static EnemyBody[] standing = new EnemyBody[256];
        private static Vector3[] spots = new Vector3[256];
        private static int spotCount, spotFrame = -1, swings, swingFrame = -1;
        private static float nextSwing; // раньше этого никто новый не замахнётся
        public static IReadOnlyList<EnemyBody> All => all;
        /// <summary>Насколько злы все враги сразу.</summary>
        public static EnemyFury Fury { get; set; } = EnemyFury.Calm;

        [SerializeField, Tooltip("Обычный удар снимает 1")] private int health = 2;
        [SerializeField, Tooltip("Здоровье крупного врага (капитан). В нём застревает брошенная катана")] private int bigHealth = 40;
        [SerializeField, Tooltip("м/с")] private float runSpeed = 2.4f;
        [SerializeField, Tooltip("С какого расстояния замечает героиню, м")] private float sight = 25f;
        [SerializeField, Tooltip("Кольцо вокруг героини, м: ближний и дальний край")] private Vector2 ring = new Vector2(1.5f, 3.2f);
        [SerializeField, Tooltip("Через сколько секунд после смерти возвращается. 0 — не возвращается")] private float respawn = 1f;
        [SerializeField, Tooltip("На каком расстоянии от героини возвращается, м")] private Vector2 returnRing = new Vector2(8f, 13f);

        [Header("Удар")]
        [SerializeField, Tooltip("Бьют одновременно не больше стольких. 0 — не бьёт никто")] private int atOnce = 3;
        [SerializeField, Tooltip("Сколько секунд замахивается. 1,2 — как в клипе, меньше — быстрее клипа")] private float windup = 1.1f;
        [SerializeField, Tooltip("За сколько секунд до удара у головы врага рождается искра. Дальше она разгорается в звезду и гаснет, когда уворачиваться поздно")] private float omen = 0.65f;
        [SerializeField, Tooltip("За сколько секунд до удара перекат уже считается уклонением «Сквозь». В этот миг звезда раскрывается во весь размер")] private float dodge = 0.45f;
        [SerializeField, Tooltip("За сколько секунд до удара враг перестаёт доворачиваться и шагает к героине")] private float cue = 0.35f;
        [SerializeField, Tooltip("Вместе с ударом шагает к героине не дальше этого, м. Крупный дальше")] private float lunge = 0.85f;
        [SerializeField, Tooltip("Кулак задевает героиню, если от центра до центра не больше этого, м. Руки в клипах длиной около метра. Крупный достаёт дальше")] private float blowReach = 1.2f;
        [SerializeField, Range(0f, 360f), Tooltip("Размах, градусы")] private float blowArc = 60f;
        [SerializeField, Tooltip("Отдыхает между своими ударами, с: от и до")] private Vector2 rest = new Vector2(2f, 6f);
        [SerializeField, Tooltip("Пауза между замахами разных врагов, с: от и до")] private Vector2 apart = new Vector2(0.5f, 1.4f);
        [SerializeField, Range(0f, 1f), Tooltip("Как охотно бьёт, когда его не видно в кадре: 0 — никогда")] private float unseen = 0.25f;

        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int AttackId = Animator.StringToHash("Attack"); // состояние, не триггер
        private static readonly int AttackRateId = Animator.StringToHash("AttackRate");
        private static readonly int RunRateId = Animator.StringToHash("RunRate");
        private static readonly int HitId = Animator.StringToHash("Hit");
        private static readonly int AirId = Animator.StringToHash("Air");
        private static readonly int AirborneId = Animator.StringToHash("Airborne");
        private static readonly int DeadId = Animator.StringToHash("Dead");
        private static readonly int DeathId = Animator.StringToHash("Death"); // состояние
        private static readonly int IdleId = Animator.StringToHash("Idle"), RunId = Animator.StringToHash("Run"); // состояния

        private Animator animator;
        private Transform model;
        private Transform hero;
        private PlayerController heroine;
        private Vector3 home, modelRest, modelSize, scale;
        private Vector3 velocity;
        private EnemyFrames frames;
        private State state;
        private int left;
        private float timer, frozen, resting, leap, myRing, myPace;
        private Transform head, neck;
        private bool omened, cued, struck, dragged;
        private float pull; // с каким ускорением падает, пока его не сбили
        private float climb, hang; // взлетает рывком: чем тормозит вместо тяжести, м/с², и сколько потом висит, с
        private System.Action<EnemyBody> slam; // вбит в землю: кого позвать, когда долетит
        private System.Action<EnemyBody> crack; // во льду: кого позвать, когда по нему попадут
        private Vector3 order; // куда велел бежать эффект, длина это скорость
        private float aim; // куда велел смотреть, градусы
        private float punch, gait; // сколько ещё занят ударом, с; под какую скорость включён клип, меньше нуля — никакой
        private SkinnedMeshRenderer[] skins;
        private Material[][] own; // свои материалы, пока он одет в чужой

        public bool IsAlive => left > 0 && state != State.Gone && !Buried && !Rebels;
        /// <summary>Тело ещё можно подбить, пока оно в воздухе, даже если враг уже мёртв.</summary>
        public bool CanBeHit => IsAlive || (state == State.Air && !Rebels);

        /// <summary>Врага ведёт толпа: пока он не под ударом, она сама ставит его на место и крутит ноги.</summary>
        public bool Led { get; private set; }
        /// <summary>Удар ещё не отпустил. Толпа в это время врага не трогает.</summary>
        public bool IsBusy => state != State.Stand || frozen > 0f || crack != null;
        public bool IsOnFeet => state == State.Stand || state == State.Stagger || state == State.Swing || state == State.Obey;
        /// <summary>В воздухе: подброшен, падает или висит.</summary>
        public bool IsAloft => state == State.Air;
        public bool IsGone => state == State.Gone;
        /// <summary>Убит и уже на земле.</summary>
        public bool IsLying => state == State.Dead;
        /// <summary>
        /// Падает с соседнего куска сам, а не от удара, и пока не задет. Долетел целым — остаётся true, но уже не IsBusy:
        /// дальше толпа поднимает его из приземления.
        /// </summary>
        public bool Diving { get; private set; }
        /// <summary>Звезда раскрылась, а кулак ещё не прилетел: самое время уклониться.</summary>
        public bool IsAboutToHit => state == State.Swing && !struck && timer <= dodge && frozen <= 0f;
        /// <summary>Через сколько секунд мира прилетит кулак. Имеет смысл, пока IsSwinging.</summary>
        public float HitsIn => timer;
        /// <summary>С какой секунды до удара перекат считается уклонением.</summary>
        public float DodgeFrom => dodge;
        /// <summary>Насколько разгорелась звезда: 0 родилась, 1 удар.</summary>
        public float Ripe => 1f - Mathf.Clamp01(timer / Mathf.Max(omen, 0.05f));
        /// <summary>Удар только что прилетел, попал он или нет.</summary>
        public bool HasStruck => state == State.Swing && struck;
        /// <summary>Удар прилетел и достал героиню.</summary>
        public bool HasLanded { get; private set; }
        /// <summary>За сколько секунд до удара рождается звезда.</summary>
        public float OmenFrom => omen;
        /// <summary>Если ничего не изменится, удар придётся по героине.</summary>
        public bool WillLand => heroine != null && !heroine.Dashing && Reaches(hero.position, 0f);
        /// <summary>Середина головы.</summary>
        public Vector3 HeadAt => head == null ? transform.position + Vector3.up * (1.7f * transform.localScale.y)
            : head.position + (neck != null ? (head.position - neck.position).normalized : Vector3.up) * (0.1f * transform.localScale.y);
        /// <summary>Замахивается: удар или пуля сейчас собьют ему замах.</summary>
        public bool IsSwinging => state == State.Swing && !struck;
        /// <summary>Вылезает из земли или стены. Ставит толпа. Удар в это время вышибает врага наружу, на спину.</summary>
        public bool Emerging { get; set; }
        /// <summary>Ещё не показался: бить некого.</summary>
        public bool Buried { get; set; }
        /// <summary>Крупный: обычный удар его не подбрасывает и почти не сдвигает, брошенная катана в нём застревает.</summary>
        public bool IsBig => transform.localScale.y >= BigFrom;
        public int MaxHealth => IsBig ? bigHealth : health;
        public int Health => left;
        /// <summary>С какой скоростью его ведёт толпа, м/с. По ней он тормозит, когда замахивается с подхода.</summary>
        public Vector3 Going { get; set; }
        /// <summary>Сдвиг такта позы. Пока врага ведёт толпа, он у них общий.</summary>
        public float Beat => frames.Beat;
        /// <summary>Сколько секунд мира прошло с прошлой позы. Для тех, кто работает только в её кадр.</summary>
        public float PoseSeconds => frames.Passed;
        /// <summary>Чем его убили. За снесённых телом материальность не возвращается.</summary>
        public HitBy KilledBy { get; private set; }
        /// <summary>Кого-то убили. Приходит сразу после удара, тело ещё на месте.</summary>
        public static event System.Action<EnemyBody> Killed;
        /// <summary>
        /// Какой эффект с карточки его занял: бомба, горящий и прочие. Пусто — свободен. Занятого другие эффекты не берут.
        /// Тело ушло в запас или в землю — отметка снимается сама.
        /// </summary>
        public object Claim { get; set; }
        /// <summary>Удар его не разрубает: тело ещё нужно эффекту.</summary>
        public bool KeepsWhole { get; set; }
        /// <summary>Мятежник: дерётся за героиню. Для всех, кто ищет, кого ударить, он не жив, и ни её удары, ни роботы его не берут.</summary>
        public bool Rebels { get; set; }
        /// <summary>Застыл во льду: любой удар его расколет.</summary>
        public bool IsIced => crack != null;
        /// <summary>Его тащат: воронка или клинок.</summary>
        public bool IsDragged => dragged && state == State.Stagger;
        /// <summary>Бежал, куда велел эффект, и упёрся.</summary>
        public bool IsStuck { get; private set; }
        /// <summary>Раздувает тело, во столько раз. Рост врага от этого не меняется, крупным он не станет.</summary>
        public void Swell(float times) => model.localScale = modelSize * times;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            nextSwing = 0f;
            Fury = EnemyFury.Calm;
            Killed = null;
            spotFrame = swingFrame = -1;
            System.Array.Clear(standing, 0, standing.Length);
        }

        /// <summary>Толпа берёт врага из запаса: он снова цел и стоит, место и позу она задаст сама.</summary>
        public void Join(int healthLeft, Vector3 size, float beat)
        {
            frames.Reset(beat);
            Led = true;
            Emerging = Buried = dragged = Diving = false;
            left = healthLeft;
            state = State.Stand;
            velocity = Vector3.zero;
            frozen = 0f;
            resting = Random.Range(0.3f, rest.y);
            model.localPosition = modelRest;
            transform.localScale = size;
            Loose();
        }

        /// <summary>Эффектам он больше не нужен.</summary>
        private void Loose()
        {
            Claim = null;
            KeepsWhole = Rebels = false;
            crack = null;
            punch = 0f;
            Swell(1f);
            Coat(null);
        }

        private void Awake()
        {
            animator = GetComponentInChildren<Animator>();
            model = animator.transform;
            frames = new EnemyFrames(animator);
            modelRest = model.localPosition;
            modelSize = model.localScale;
            home = transform.position;
            scale = transform.localScale;
            left = MaxHealth;
            myRing = Random.Range(ring.x, ring.y);
            myPace = Random.Range(0.85f, 1.2f);
            resting = Random.Range(0.3f, rest.y);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        }

        private void Start()
        {
            var player = FindFirstObjectByType<PlayerController>();
            if (player != null)
            {
                heroine = player;
                hero = player.transform;
            }
            if (!Led) animator.Play("Idle", 0, Random.value); // чтобы толпа не качалась в такт
        }

        private void OnEnable() => all.Add(this);
        private void OnDisable() => all.Remove(this);

        /// <param name="way">Куда сносит, по земле, длина 1.</param>
        /// <param name="still">Если это его убьёт, падает там, где стоял, и никуда не летит.</param>
        public void TakeHit(Vector3 way, int damage, float push, float lift, float freeze, HitBy by = HitBy.Weapon, bool still = false)
        {
            if (crack != null && damage > 0)
            {
                System.Action<EnemyBody> tell = crack;
                Thaw();
                tell(this);
            }
            bool wasAlive = left > 0;
            dragged = Diving = false;
            climb = hang = 0f;
            slam = null;
            // Замах только начался, аниматор ещё перетекает в него и сам на удар не отзовётся: переключаем напрямую.
            bool early = state == State.Swing && timer > windup - SwingBlend - 0.05f;
            left -= damage;
            bool dying = wasAlive && left <= 0;
            still &= dying && IsOnFeet && !Emerging;
            if (dying)
            {
                KilledBy = by;
                // Последний удар всегда сносит с ног: так видно, кого убили.
                push = Mathf.Max(push, 5f);
                lift = Mathf.Max(lift, 3f);
                animator.SetBool(DeadId, true);
            }
            else if (IsBig)
            {
                push *= 0.2f;
                lift = 0f;
            }

            transform.rotation = Quaternion.LookRotation(-way);
            if (still)
            {
                velocity = Vector3.zero;
                animator.CrossFadeInFixedTime(DeathId, 0.06f, 0, 0f);
                state = State.Dead;
                timer = DeathSeconds;
            }
            else if (lift > 0f || state == State.Air)
            {
                if (state == State.Air) animator.SetTrigger(HitId);
                velocity = way * push + Vector3.up * Mathf.Max(lift, 2f);
                animator.SetBool(AirborneId, true);
                if (early) animator.CrossFadeInFixedTime(AirId, 0.06f, 0, 0f);
                state = State.Air;
            }
            else
            {
                velocity = way * push;
                if (early) animator.CrossFadeInFixedTime(HitId, 0.03f, 0, 0f); // состояние зовут так же, как триггер
                else animator.SetTrigger(HitId);
                if (Emerging)
                {
                    state = State.Down; // аниматор кладёт его на спину, дальше он поднимается сам
                    timer = FallSeconds + GetUpSeconds;
                }
                else if (state != State.Down)
                {
                    state = State.Stagger;
                    timer = 0.55f;
                }
            }
            Emerging = false;
            frozen = freeze;
            if (freeze > 0f) frames.Hold();
            else frames.Snap(true);
            if (dying) Killed?.Invoke(this);
        }

        /// <summary>
        /// Взлетает рывком на height метров за seconds и зависает наверху не дольше wait секунд: ждёт следующего удара.
        /// along — скорость по земле, м/с. Звать сразу после TakeHit, который его подбросил. Крупный остался на ногах, его это не касается.
        /// </summary>
        public void Loft(Vector3 along, float height, float seconds, float wait)
        {
            if (state != State.Air) return;
            float speed = 2f * height / Mathf.Max(seconds, 0.05f);
            climb = speed / Mathf.Max(seconds, 0.05f);
            velocity = along + Vector3.up * speed;
            hang = wait;
        }

        /// <summary>К нему уже летит следующий удар: долетит до верхней точки и повисит столько секунд. Падающий останавливается.</summary>
        public void Await(float seconds)
        {
            if (state != State.Air) return;
            Diving = false;
            hang = Mathf.Max(hang, seconds);
        }

        /// <summary>Едет на клинке по воздуху: место задаёт код боя. Звать каждый кадр, перестали звать — ещё миг висит и падает.</summary>
        public void Haul(Vector3 at)
        {
            if (state != State.Air) return;
            transform.position = at;
            velocity = Vector3.zero;
            climb = 0f;
            hang = Mathf.Max(hang, 0.15f);
        }

        /// <summary>Вбит вниз. Когда ударится о землю, позовёт landed.</summary>
        public void Slam(Vector3 along, float speed, System.Action<EnemyBody> landed)
        {
            if (state != State.Air) return;
            climb = hang = 0f;
            velocity = along + Vector3.down * speed;
            slam = landed;
        }

        /// <summary>Летит к героине с соседнего куска. Попали — дальше обычный полёт от удара, не попали — приземлится на ноги.</summary>
        /// <param name="down">Ускорение вниз, м/с². Его подбирают так, чтобы он упал точно, куда метил.</param>
        public void Dive(Vector3 speed, float down)
        {
            Diving = true;
            velocity = speed;
            pull = down;
            state = State.Air;
            animator.SetBool(AirborneId, true);
            animator.Play(AirId, 0, Random.value);
            animator.Update(0f);
        }

        /// <summary>Уже разрезан, но ещё не понял: стоит как стоял, пока не придёт удар. Толпа его в это время не трогает.</summary>
        public void Daze(float seconds)
        {
            if (!IsOnFeet) return;
            timer = state == State.Stagger ? Mathf.Max(timer, seconds) : seconds;
            state = State.Stagger;
            velocity = Vector3.zero;
        }

        /// <summary>
        /// Насажен на клинок: место ему задаёт код боя, сам он не шагает и от соседей не пятится. Звать каждый кадр.
        /// Перестали звать — через seconds стоит на своих ногах.
        /// </summary>
        public void Drag(Vector3 at, float seconds)
        {
            if (!IsOnFeet) return;
            state = State.Stagger;
            timer = seconds;
            velocity = Vector3.zero;
            dragged = true;
            at.y = transform.position.y;
            transform.position = at;
        }

        // ───────── Чем пользуются эффекты ─────────

        /// <summary>Застывает в той позе, в которой был, где угодно, хоть в воздухе. Первый же удар снимает лёд и зовёт cracked.</summary>
        public void Freeze(System.Action<EnemyBody> cracked)
        {
            if (!IsAlive) return;
            crack = cracked;
            frames.Hold();
        }

        /// <summary>Оттаял и продолжает с того же места. Кто замахивался, опускает руки.</summary>
        public void Thaw()
        {
            if (crack == null) return;
            crack = null;
            Coat(null);
            if (state == State.Swing)
            {
                state = State.Stagger;
                timer = 0.3f;
                animator.CrossFadeInFixedTime(IdleId, 0.2f, 0, 0f);
            }
            frames.Snap(false);
        }

        /// <summary>
        /// Тянет к этому месту: стоящий едет по земле, упавшего и летящего подвигает. На стены не лезет и с обрывов не сходит.
        /// Звать каждый кадр. Перестали — ещё seconds стоит оглушённый, где оставили.
        /// </summary>
        public void Pull(Vector3 at, float seconds)
        {
            if (state == State.Gone) return;
            Vector3 move = at - transform.position;
            move.y = 0f;
            if (IsOnFeet)
            {
                if (!IsDragged && crack == null) animator.SetTrigger(HitId);
                state = State.Stagger;
                timer = seconds;
                velocity = Vector3.zero;
                dragged = true;
            }
            else velocity.x = velocity.z = 0f;
            if (state != State.Air) Step(move);
            else if (!Blocked(move)) transform.position += move;
        }

        /// <summary>Летит там, где велит эффект, даже мёртвый. Звать каждый кадр, перестали — падает.</summary>
        public void Carry(Vector3 at, Quaternion turn)
        {
            if (state == State.Gone) return;
            if (state != State.Air)
            {
                state = State.Air;
                animator.SetBool(AirborneId, true);
                animator.CrossFadeInFixedTime(AirId, 0.05f, 0, 0f);
                frames.Snap(false);
            }
            Emerging = Diving = dragged = false;
            transform.SetPositionAndRotation(at, turn);
            velocity = Vector3.zero;
            slam = null;
            climb = frozen = 0f;
            hang = 0.1f;
            model.localPosition = modelRest;
        }

        /// <summary>
        /// Слушается эффекта: бежит вдоль way, а при speed 0 стоит к ней лицом. Звать каждый кадр, перестали — через миг снова сам по себе.
        /// Сквозь своих проходит. Крупный не бежит.
        /// </summary>
        public void Obey(Vector3 way, float speed)
        {
            if (!IsOnFeet || crack != null) return;
            if (IsBig) speed = 0f;
            bool fresh = state != State.Obey;
            if (fresh) punch = 0f;
            if (fresh) gait = -1f;
            order = way * speed;
            if (way.sqrMagnitude > 0.0001f) aim = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            timer = 0.2f;
            state = State.Obey;
            velocity = Vector3.zero;
            dragged = Emerging = false;
            if (punch > 0f || (gait >= 0f && gait > 0.1f == speed > 0.1f)) return;
            gait = speed;
            animator.CrossFadeInFixedTime(speed > 0.1f ? RunId : IdleId, 0.12f, 0, fresh ? Random.value * 0.5f : 0f);
            frames.Snap(false);
        }

        /// <summary>Бьёт туда, куда смотрит: кулак приходит через seconds. Урон наносит сам эффект. Звать вместе с Obey, один раз на удар.</summary>
        public void Punch(float seconds)
        {
            if (state != State.Obey) return;
            punch = seconds + PunchRest;
            gait = -1f;
            animator.SetFloat(AttackRateId, (ClipContact - ClipFrom) / Mathf.Max(seconds, 0.1f));
            animator.CrossFadeInFixedTime(AttackId, Mathf.Min(SwingBlend, seconds * 0.4f), 0, ClipFrom);
            frames.Snap(false);
        }

        /// <summary>Объединённую модель и тень толпа вешает на врага уже после Awake, поэтому ищем, когда понадобились.</summary>
        private SkinnedMeshRenderer[] Skins => skins == null || skins.Length == 0 ? skins = GetComponentsInChildren<SkinnedMeshRenderer>(true) : skins;

        /// <summary>Одевает всего врага в один материал. Пусто — возвращает свои.</summary>
        public void Coat(Material material)
        {
            if (own != null)
            {
                for (int i = 0; i < skins.Length; i++)
                    if (skins[i] != null) skins[i].sharedMaterials = own[i];
                own = null;
            }
            if (material == null) return;
            own = new Material[Skins.Length][];
            for (int i = 0; i < skins.Length; i++)
            {
                own[i] = skins[i].sharedMaterials;
                var coat = new Material[own[i].Length];
                for (int k = 0; k < coat.Length; k++) coat[k] = material;
                skins[i].sharedMaterials = coat;
            }
        }

        private void Follow(float dt)
        {
            if (punch > 0f)
            {
                bool before = punch > PunchRest;
                punch -= dt;
                if (before && punch <= PunchRest)
                {
                    animator.SetFloat(AttackRateId, 1f);
                    frames.Snap(false); // поза касания обязана попасть на экран
                }
            }
            timer -= dt;
            if (timer <= 0f)
            {
                state = State.Stand;
                animator.SetFloat(SpeedId, 0f);
                animator.CrossFadeInFixedTime(IdleId, 0.15f, 0, 0f);
                return;
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0f, aim, 0f), 720f * dt);
            float speed = punch > 0f ? 0f : order.magnitude;
            animator.SetFloat(SpeedId, speed); // каждый кадр: толпа ставит занятым ноль
            animator.SetFloat(RunRateId, Mathf.Max(speed / RunClipSpeed, 0.4f));
            if (speed > 0f && frames.Due) IsStuck = !Step(order * Mathf.Min(frames.Passed, 0.15f)); // шагает в такт с позой
            Crowd(false);
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f) return; // пауза: в хитстопе он дрожал бы, пока открыто окно
            using ProfilerMarker.AutoScope time = UpdateTime.Auto();
            float pace = WorldTime.Pace, dt = Time.deltaTime * pace;
            if (frozen > 0f)
            {
                frozen -= Time.deltaTime; // хитстоп длится одинаково, даже когда мир вязнет
                model.localPosition = modelRest + new Vector3(Random.Range(-0.04f, 0.04f), 0f, Random.Range(-0.04f, 0.04f));
                if (frozen > 0f)
                {
                    frames.Hold();
                    return;
                }
                model.localPosition = modelRest;
                frames.Snap(true);
            }
            if (crack != null)
            {
                frames.Hold();
                return;
            }
            frames.Begin(dt);

            switch (state)
            {
                case State.Stand:
                    if (!Led && frames.Due) Walk(frames.Passed); // шагает в такт с позой, иначе едут стопы
                    Itch(dt);
                    break;
                case State.Swing: Swing(dt); break;
                case State.Obey: Follow(dt); break;
                case State.Stagger:
                    Skid(8f, dt);
                    if (!dragged) Crowd();
                    if ((timer -= dt) > 0f) break;
                    state = State.Stand;
                    dragged = false;
                    break;
                case State.Air: Fly(dt); break;
                case State.Down:
                    Skid(6f, dt);
                    if ((timer -= dt) <= 0f) state = State.Stand;
                    break;
                case State.Dead:
                    Skid(6f, dt);
                    timer -= dt;
                    // Замер. Дальше труп лежит готовым мешем, а это тело нужно толпе.
                    if (timer <= 0f && EnemyCorpses.Lay(transform, Skins, transform.position.y)) Vanish();
                    break;
                case State.Gone:
                    if (!Led && respawn > 0f && (timer -= dt) <= 0f) Return();
                    break;
            }
            frames.End();
        }

        private void Walk(float dt)
        {
            Vector3 want = Vector3.zero;
            if (hero != null)
            {
                Vector3 to = hero.position - transform.position;
                to.y = 0f;
                float distance = to.magnitude;
                if (distance < sight && distance > 0.1f)
                {
                    // Гистерезис: дошёл до своего места в кольце и стоит, пока героиня не отойдёт.
                    bool moving = velocity.sqrMagnitude > 0.05f;
                    // Когда чешутся кулаки, подходит на расстояние удара.
                    float near = resting <= 0f && atOnce > 0 ? Mathf.Min(myRing, (Touch + lunge * 0.6f) * transform.localScale.y) : myRing;
                    if (distance > near + (moving ? 0f : near < myRing ? 0.1f : 0.7f)) want = to / distance * (runSpeed * myPace);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 220f * dt);
                }
            }
            velocity = Vector3.MoveTowards(velocity, want, 7f * dt);
            if (!Step(velocity * dt)) velocity = Vector3.zero;
            Crowd();
            float speed = velocity.magnitude;
            animator.SetFloat(SpeedId, speed);
            animator.SetFloat(RunRateId, Mathf.Max(speed / RunClipSpeed, 0.4f));
        }

        // ───────── Удар ─────────

        /// <summary>Чешутся кулаки: героиня рядом, отдохнул, и бьют ещё не все, кому можно.</summary>
        private void Itch(float dt)
        {
            if (heroine == null || heroine.IsDead || atOnce <= 0 || Emerging || Buried || (resting -= dt) > 0f) return;
            // Замахивается, только когда шаг приведёт его к ней вплотную: иначе она выходит из-под удара, просто стоя на месте.
            if (Time.time < nextSwing || Swinging() >= (Fury.AtOnce > 0 ? Fury.AtOnce : atOnce)) return;
            Vector3 to = hero.position - transform.position;
            if (Mathf.Abs(to.y) > 1.2f) return;
            to.y = 0f;
            if (to.magnitude > (Touch + lunge) * transform.localScale.y + Chase * ChaseReach || !Clear(to)) return;
            if (!Seen() && Random.value > unseen)
            {
                resting = Random.Range(rest.x, rest.y) * 0.5f / Fury.Often;
                return;
            }
            nextSwing = Time.time + Random.Range(apart.x, apart.y) / Fury.Often;
            state = State.Swing;
            swings++;
            timer = windup;
            leap = 0f;
            omened = cued = struck = HasLanded = false;
            // Подошёл с разбега: тормозит, пока заносит руки, а не встаёт как вкопанный.
            if (Led) velocity = Vector3.ClampMagnitude(Going, Mathf.Max(Chase, 3f));
            animator.SetFloat(AttackRateId, (ClipContact - ClipFrom) / Mathf.Max(windup, 0.1f));
            animator.CrossFadeInFixedTime(AttackId, SwingBlend, 0, ClipFrom);
            frames.Snap(false); // клип и таймер удара должны тронуться вместе
        }

        /// <summary>Замах со звездой у головы, шаг с ударом, потом долго приходит в себя. Последние cue секунд он уже не доворачивает.</summary>
        private void Swing(float dt)
        {
            float before = Stepped(timer);
            timer -= dt;
            if (!omened && timer <= omen)
            {
                omened = true;
                GunFx.Omen(this);
            }
            if (!cued)
            {
                Vector3 to = hero.position - transform.position;
                to.y = 0f;
                float chase = Chase;
                if (chase > 0f)
                {
                    // Орда: замахивается на бегу и бьёт туда, где героиня окажется, если не свернёт. Спасают поворот, перекат и разгон.
                    velocity = Vector3.MoveTowards(velocity, to.normalized * Mathf.Min(chase, Mathf.Max(to.magnitude - Touch, 0f) * 14f), chase * 6f * dt);
                    Step(velocity * dt);
                    to += heroine.PlanarVelocity * Mathf.Clamp(timer, 0f, cue);
                }
                else Skid(9f, dt);
                if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), (160f + chase * 40f) * dt);
                if (timer <= cue)
                {
                    cued = true;
                    frames.Snap(false); // занесённый кулак обязан попасть на экран
                    leap = Lunge(to, Stride);
                }
            }
            else if (!struck) Step(transform.forward * (leap * (Stepped(timer) - before)));

            if (!struck && timer <= 0f)
            {
                struck = true;
                animator.SetFloat(AttackRateId, 1f);
                frames.Snap(false); // поза касания обязана попасть на экран вместе с ударом
                HasLanded = Reaches(hero.position, 0f) && heroine.TakeBlow(transform.forward, IsBig);
            }
            // Соседей вокруг живого места расставляет толпа, сам он от них не пятится: иначе его увозит посреди удара.
            Crowd(!Led);
            if (timer > ClipContact - ClipSwing) return;
            state = State.Stand;
            resting = Random.Range(rest.x, rest.y) / Fury.Often;
        }

        /// <summary>С какой скоростью он бежит за ней, пока замахивается. Кто быстрее орды, за тем не тянется: на разгоне от неё уходят.</summary>
        private float Chase => Fury.Chase <= 0f || IsBig || heroine.PlanarVelocity.sqrMagnitude > Fury.Chase * Fury.Chase * 1.1f ? 0f : Fury.Chase;

        /// <summary>Как далеко он может шагнуть вместе с ударом, м.</summary>
        private float Stride => lunge * transform.localScale.y + Chase * cue;

        /// <summary>Какая доля шага уже пройдена, когда до удара осталось столько секунд.</summary>
        private float Stepped(float left)
        {
            float t = Mathf.Clamp01((1f - left / Mathf.Max(cue, 0.05f) - LungeFrom) / (1f - LungeFrom));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Сколько шагнуть, чтобы кулак пришёл в эту точку. to — по земле от него.</summary>
        private float Lunge(Vector3 to, float most) => Mathf.Clamp(Vector3.Dot(to, transform.forward) - Touch * transform.localScale.y, 0f, most);

        /// <summary>Достанет ли удар до этой точки вместе с шагом, который ещё впереди. slack — запас, м.</summary>
        public bool Reaches(Vector3 point, float slack)
        {
            Vector3 to = point - transform.position;
            if (Mathf.Abs(to.y) > 1.2f) return false;
            to.y = 0f;
            float ahead = state != State.Swing || !cued ? Stride : struck ? 0f : leap * (1f - Stepped(timer));
            to -= transform.forward * Lunge(to, ahead);
            float distance = to.magnitude;
            return distance <= blowReach * transform.localScale.y + slack
                && (distance < 0.3f || Vector3.Angle(transform.forward, to) <= blowArc * 0.5f + slack * 40f);
        }

        /// <summary>Между ним и героиней никто не стоит: сквозь своих не бьёт.</summary>
        private bool Clear(Vector3 to)
        {
            float distance = to.magnitude;
            if (distance < 0.1f) return true;
            to /= distance;
            foreach (EnemyBody other in all)
            {
                if (other == this || !other.IsOnFeet) continue;
                Vector3 at = other.transform.position - transform.position;
                at.y = 0f;
                float along = Vector3.Dot(at, to);
                if (along > 0.2f && along < distance - 0.3f && (at - to * along).sqrMagnitude < 0.16f) return false;
            }
            return true;
        }

        private static int Swinging()
        {
            if (swingFrame == Time.frameCount) return swings;
            swingFrame = Time.frameCount;
            swings = 0;
            foreach (EnemyBody other in all)
                if (other.state == State.Swing && !other.struck) swings++;
            return swings;
        }

        private static void Survey()
        {
            if (spotFrame == Time.frameCount) return;
            spotFrame = Time.frameCount;
            spotCount = 0;
            if (spots.Length < all.Count)
            {
                spots = new Vector3[all.Count * 2];
                standing = new EnemyBody[all.Count * 2];
            }
            foreach (EnemyBody other in all)
            {
                if (!other.IsOnFeet) continue;
                standing[spotCount] = other;
                spots[spotCount++] = other.transform.position;
            }
        }

        private bool Seen()
        {
            Camera eye = Camera.main;
            return eye == null || Vector3.Angle(eye.transform.forward, transform.position - eye.transform.position) < 50f;
        }

        /// <summary>Не даёт толпе слипаться и расступается перед героиней.</summary>
        private void Crowd(bool shy = true)
        {
            using ProfilerMarker.AutoScope time = CrowdTime.Auto();
            Vector3 away = Vector3.zero, at = transform.position;
            if (shy)
            {
                Survey();
                for (int i = 0; i < spotCount; i++)
                    if (!ReferenceEquals(standing[i], this)) away += Overlap(at, spots[i], 0.95f) * 0.5f;
            }
            if (heroine != null && !heroine.PassesThrough) away += Overlap(at, hero.position, 0.8f);
            if (away.sqrMagnitude > 0.000001f) Step(Vector3.ClampMagnitude(away, 6f * Time.deltaTime));
        }

        private Vector3 Overlap(Vector3 at, Vector3 other, float distance)
        {
            Vector3 from = at - other;
            if (from.x > distance || from.x < -distance || from.z > distance || from.z < -distance || from.y > 1.5f || from.y < -1.5f) return Vector3.zero;
            from.y = 0f;
            float length = from.magnitude;
            if (length >= distance) return Vector3.zero;
            return (length > 0.01f ? from / length : transform.right) * (distance - length);
        }

        private void Skid(float friction, float dt)
        {
            velocity.y = 0f;
            velocity *= Mathf.Exp(-friction * dt);
            if (velocity.sqrMagnitude > 0.01f) Step(velocity * dt);
        }

        private void Fly(float dt)
        {
            Vector3 before = velocity;
            if (!Diving && climb > 0f && before.y > 0f) velocity.y = Mathf.Max(before.y - climb * dt, 0f);
            else if (!Diving && hang > 0f && before.y > 0f) velocity.y = Mathf.Max(before.y - Gravity * dt, 0f);
            else if (!Diving && hang > 0f)
            {
                hang -= dt;
                climb = 0f;
                velocity *= Mathf.Exp(-12f * dt); // висит
            }
            else velocity.y -= (Diving ? pull : Gravity) * dt;
            Vector3 move = (before + velocity) * (0.5f * dt);
            var along = new Vector3(move.x, 0f, move.z);
            if (Blocked(along))
            {
                along = Vector3.zero;
                velocity.x = velocity.z = 0f;
            }
            Vector3 next = transform.position + along + Vector3.up * move.y;
            // Землю ищем от того места, где он сейчас: вбитый вниз за кадр пролетает больше метра и проскочил бы под неё.
            Vector3 probe = next;
            probe.y = Mathf.Max(next.y, transform.position.y);
            bool landing = Ground(probe, out float floor) && velocity.y <= 0f && next.y <= floor;
            if (landing) next.y = floor;
            transform.position = next;
            if (next.y < home.y - 40f) Vanish(); // улетел за край уровня
            if (!landing) return;
            if (Diving)
            {
                DustFx.Ring(transform.position, Vector3.zero, 0.55f);
                state = State.Stand; // встаёт уже в толпе
                return;
            }
            BloodFx.Fall(transform.position, velocity, left <= 0);

            animator.SetBool(AirborneId, false);
            frames.Snap(true);
            state = left > 0 ? State.Down : State.Dead;
            timer = left > 0 ? FallSeconds + GetUpSeconds : SettleSeconds;
            System.Action<EnemyBody> tell = slam;
            slam = null;
            tell?.Invoke(this);
        }

        /// <summary>Шаг по земле. Не лезет на стены и не сходит с обрывов.</summary>
        private bool Step(Vector3 move)
        {
            if (Blocked(move)) return false;
            Vector3 next = transform.position + move;
            if (!Ground(next, out float floor) || Mathf.Abs(floor - transform.position.y) > 0.6f) return false;
            next.y = floor;
            transform.position = next;
            return true;
        }

        private bool Blocked(Vector3 move)
        {
            float length = move.magnitude;
            if (length < 0.00001f) return false;
            return Physics.Raycast(transform.position + Vector3.up * 0.8f, move / length, out RaycastHit hit, length + Radius, 1, QueryTriggerInteraction.Ignore)
                && !hit.collider.CompareTag("Player");
        }

        private static bool Ground(Vector3 at, out float floor)
        {
            bool found = Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 12f, 1, QueryTriggerInteraction.Ignore);
            floor = found ? hit.point.y : 0f;
            return found && !hit.collider.CompareTag("Player");
        }

        /// <summary>Место для возвращения: неподалёку от героини, чтобы толпа не кончалась, но не у неё под ногами.</summary>
        private bool FindPlace(out Vector3 place)
        {
            place = home;
            if (hero == null || (hero.position - home).sqrMagnitude > sight * sight) return true;
            for (int i = 0; i < 6; i++)
            {
                float angle = Random.Range(0f, 360f), distance = Random.Range(returnRing.x, returnRing.y);
                place = hero.position + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * distance;
                if (!Ground(place, out float floor) || Mathf.Abs(floor - hero.position.y) > 1f) continue;
                place.y = floor;
                // Между ним и героиней не должно быть стены, иначе не дойдёт.
                Vector3 to = hero.position - place;
                if (!Physics.Raycast(place + Vector3.up * 0.8f, to.normalized, out RaycastHit wall, distance, 1, QueryTriggerInteraction.Ignore)
                    || wall.collider.CompareTag("Player")) return true;
            }
            return false;
        }

        /// <summary>Разрублен: дальше его куски ведёт EnemyPieces, а сам он сразу уходит.</summary>
        public void Shatter()
        {
            frozen = 0f;
            Vanish();
        }

        private void Vanish()
        {
            Loose();
            model.localPosition = modelRest;
            state = State.Gone;
            slam = null;
            timer = respawn;
            transform.localScale = Vector3.zero;
        }

        private void Return()
        {
            if (!FindPlace(out Vector3 place))
            {
                timer = 0.5f; // подходящего места пока нет, попробуем позже
                return;
            }
            transform.position = place;
            transform.localScale = scale;
            velocity = Vector3.zero;
            left = MaxHealth;
            state = State.Stand;
            animator.Rebind();
            animator.Play("Idle", 0, Random.value);
            frames.Snap(false);
        }
    }
}
