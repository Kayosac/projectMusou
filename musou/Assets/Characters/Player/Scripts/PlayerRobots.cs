using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Роботы героини: кто уже летает рядом, чья очередь за награду и всё, что им нужно знать о бое. Диздок, раздел «Роботы».
    /// Даёт их пройденное испытание (ShoreRun.Passed): пока не хватает двоих, игрок выбирает в окне UpgradeMenu, последний прилетает сам.
    /// Своих карточек у них нет: бьют эффектами с ПКМ. Новая вылазка — снова без роботов.
    /// Роботы общие для всех персонажей, поэтому о самой героине отсюда знают только её клинок и выстрел на ПКМ.
    /// </summary>
    [DefaultExecutionOrder(15)] // после героини и врагов этого кадра, до шага толпы
    [RequireComponent(typeof(PlayerCombat))]
    public sealed class PlayerRobots : MonoBehaviour
    {
        /// <summary>Что написано о роботе в окне, когда его выбирают за испытание.</summary>
        public sealed class Gift
        {
            public readonly RobotKind Kind;
            public readonly string Name;
            /// <summary>Что он делает: сам и на ПКМ.</summary>
            public readonly string Alone, Volley;

            internal Gift(RobotKind kind, string title, string alone, string volley)
            {
                Kind = kind;
                Name = title;
                Alone = alone;
                Volley = volley;
            }
        }

        private static readonly Gift[] Known =
        {
            new Gift(RobotKind.Gun, "Пулемёт", "Косит дальних очередями", "Вся очередь в твою цель"),
            new Gift(RobotKind.Saw, "Пила", "Кружит чуть дальше клинка", "Летит вперёд и возвращается"),
        };

        [Header("Награда")]
        [SerializeField, Tooltip("Через сколько секунд после испытания открывается выбор: волна успевает всех раскидать")] private float showAfter = 1.4f;

        [Header("Темп")]
        [SerializeField, Tooltip("Раз в сколько секунд робот сам убивает одного базового врага")] private float every = 1f;

        [Header("Пулемёт")]
        [SerializeField] private RobotGun.Rules gun = RobotGun.Rules.Default;
        [SerializeField, Tooltip("Модель. Пусто — временная, из простых тел. Что в ней должно быть, написано в RobotShape")] private GameObject gunModel;

        [Header("Пила")]
        [SerializeField] private RobotSaw.Rules saw = RobotSaw.Rules.Default;
        [SerializeField] private GameObject sawModel;

        private const float Leap = 5f; // дальше этого за кадр не бегают: героиню перенесло

        private readonly List<Robot> flying = new List<Robot>();
        private readonly List<float> since = new List<float>(); // сколько секунд он уже здесь
        private readonly List<Gift> choice = new List<Gift>();
        private RobotShape shape;
        private PlayerCombat combat;
        private PlayerEffects effects;
        private PlayerVitals vitals;
        private PlayerCamera eye;
        private ShoreRun run;
        private Vector3 last;
        private int owed;        // наград ещё не забрано
        private float callIn = -1f; // через сколько откроется окно. Меньше нуля — не звали

        public IReadOnlyList<Robot> Flying => flying;
        /// <summary>Из кого выбирать за награду. Пусто — выбирать не за что или не из кого.</summary>
        public IReadOnlyList<Gift> Choice => choice;
        /// <summary>Пора открыть окно. Зовёт один раз: закрыли не выбрав — дальше его открывает сам игрок.</summary>
        public bool Calls { get; private set; }
        /// <summary>Прилетел новый. true — сам, без выбора.</summary>
        public event Action<Gift, bool> Joined;

        // ───────── Что знают роботы ─────────

        public float Every => EveryWith(Sooner);
        /// <summary>«Напарник»: на столько секунд чаще. Ставит PlayerPerks.</summary>
        public float Sooner { get; set; }
        /// <summary>Раз в сколько секунд он бил бы, если чаще на sooner секунд.</summary>
        public float EveryWith(float sooner) => Mathf.Max(every - sooner, 0.1f);
        public RobotGun.Rules Gun => gun;
        public RobotSaw.Rules Saw => saw;
        public EnemyCrowd Crowd { get; private set; }
        public Vector3 Feet => transform.position;
        /// <summary>Куда смотрит героиня.</summary>
        public Vector3 Ahead => transform.forward;
        /// <summary>Куда смотрит игрок, по земле.</summary>
        public Quaternion View => Quaternion.Euler(0f, eye != null ? eye.Yaw : transform.eulerAngles.y, 0f);
        /// <summary>Докуда достаёт её клинок, м.</summary>
        public float Blade => combat.BladeReach;
        /// <summary>Уже прилетел и держится рядом, а не догоняет издалека.</summary>
        public bool Settled(RobotKind kind)
        {
            for (int i = 0; i < flying.Count; i++)
                if (flying[i].Kind == kind) return since[i] > 1f;
            return false;
        }

        /// <summary>Оживляет нарисованных врагов вдоль отрезка на земле. Бить их надо в этом же кадре: потом толпа заберёт дальних обратно.</summary>
        public void Wake(Vector3 from, Vector3 to, float radius)
        {
            if (Crowd != null) Crowd.Wake(from, to, radius);
        }

        /// <summary>Враг толпы под этим номером пока только нарисован, живого тела у него нет.</summary>
        public bool IsDrawn(int index, out Vector3 feet)
        {
            CrowdAgent agent = Crowd[index];
            feet = agent.ShownPos;
            return agent.Held == 0 && agent.Birth == 0 && !Crowd.View.IsLive(index);
        }

        /// <summary>
        /// Ближайший к этому месту на земле. Если это нарисованный, оживляет его одного. Пусто — рядом никого.
        /// </summary>
        /// <param name="hers">Не брать тех, до кого героиня достанет сама, и тех, кого она подкинула: они ждут её удара.</param>
        public EnemyBody Nearest(Vector3 feet, float radius, bool hers)
        {
            EnemyBody best = null;
            float nearest = radius * radius, blade = Blade - 0.3f;
            for (int i = 0; i < EnemyBody.All.Count; i++)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (!enemy.IsAlive || (hers && !enemy.IsOnFeet) || !Closer(enemy.transform.position)) continue;
                best = enemy;
            }
            int drawn = -1;
            Vector3 there = default;
            for (int i = 0; Crowd != null && Crowd.View != null && i < Crowd.Count; i++)
                if (IsDrawn(i, out Vector3 at) && Closer(at))
                {
                    drawn = i;
                    there = at;
                }
            if (drawn < 0) return best;
            Wake(there - Vector3.forward * 0.02f, there + Vector3.forward * 0.02f, 0.1f);
            for (int i = 0; i < EnemyBody.All.Count; i++)
                if (EnemyBody.All[i].IsAlive && (EnemyBody.All[i].transform.position - there).sqrMagnitude < 0.25f) return EnemyBody.All[i];
            return best;

            bool Closer(Vector3 at)
            {
                float far = (at - feet).sqrMagnitude;
                if (far >= nearest) return false;
                if (hers)
                {
                    Vector3 from = at - Feet;
                    from.y = 0f;
                    if (from.sqrMagnitude < blade * blade && Vector3.Angle(Ahead, from) < 110f) return false;
                }
                nearest = far;
                return true;
            }
        }

        /// <summary>Робот попал: от этого врага расходятся эффекты, которые стоят на ПКМ. Звать до урона, один раз на очередь или укус.</summary>
        public void Spark(EnemyBody enemy, Vector3 way, Vector3 from)
        {
            if (effects != null) effects.Begin(Press.ByRobot(enemy, way, from));
        }

        /// <summary>Между этими точками камень.</summary>
        public bool Walled(Vector3 from, Vector3 to)
        {
            Vector3 way = to - from;
            float far = way.magnitude;
            return far > 0.1f && Physics.Raycast(from, way / far, out RaycastHit wall, far - 0.1f, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player");
        }

        // ───────── Жизнь ─────────

        private void Awake()
        {
            combat = GetComponent<PlayerCombat>();
            effects = GetComponent<PlayerEffects>();
            vitals = GetComponent<PlayerVitals>();
            shape = new RobotShape();
        }

        private void Start()
        {
            Crowd = FindFirstObjectByType<EnemyCrowd>();
            eye = FindFirstObjectByType<PlayerCamera>();
            run = FindFirstObjectByType<ShoreRun>();
            if (run != null) run.Passed += OnPassed;
            last = transform.position;
        }

        private void OnEnable()
        {
            combat.Fired += OnFired;
            if (vitals != null) vitals.Began += Forget;
        }

        private void OnDisable()
        {
            combat.Fired -= OnFired;
            if (vitals != null) vitals.Began -= Forget;
        }

        private void OnDestroy()
        {
            if (run != null) run.Passed -= OnPassed;
            Forget();
            shape.Dispose();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            Vector3 step = transform.position - last;
            last = transform.position;
            if (step.sqrMagnitude > Leap * Leap)
            {
                foreach (Robot robot in flying) robot.Shift(step);
                for (int i = 0; i < volleys.Count; i++) volleys[i] = (volleys[i].due, volleys[i].mark, volleys[i].at + step);
            }
            if (dt <= 0f) return;
            bool alive = vitals == null || !vitals.IsDead;
            Again(dt, alive);
            // «Сквозняк»: разрезанные стоят и ещё не знают об этом, пуля в спину сломала бы щелчок.
            bool fights = alive && !combat.RidesBlade;
            Camera sight = Camera.main;
            for (int i = 0; i < flying.Count; i++)
            {
                since[i] += dt;
                flying[i].Tick(dt, fights);
                // У самого объектива прячется, иначе закрыл бы собой пол-экрана.
                if (sight != null) flying[i].Body.localScale = Vector3.one * Mathf.InverseLerp(0.5f, 1.1f, Vector3.Distance(sight.transform.position, flying[i].Body.position));
            }
            if (callIn < 0f || !alive) return;
            callIn -= dt;
            if (callIn >= 0f) return;
            callIn = -1f;
            Calls = choice.Count > 0;
        }

        /// <summary>Сколько залпов даёт каждый робот на один ПКМ. Ставят модули базы, см. BaseGear.</summary>
        public int Volleys { get; set; } = 1;
        private const float VolleyGap = 0.5f; // следующий начинается, когда прежний отстрелялся, с
        private readonly List<(float due, EnemyBody mark, Vector3 at)> volleys = new List<(float, EnemyBody, Vector3)>();

        private void OnFired(EnemyBody mark, Vector3 at)
        {
            if (vitals != null && vitals.IsDead) return;
            foreach (Robot robot in flying) robot.Volley(mark, at);
            for (int i = 1; i < Volleys && flying.Count > 0; i++) volleys.Add((VolleyGap * i, mark, at));
        }

        private void Again(float dt, bool alive)
        {
            if (!alive) volleys.Clear();
            for (int i = 0; i < volleys.Count; i++)
            {
                (float due, EnemyBody mark, Vector3 at) = volleys[i];
                due -= dt;
                volleys[i] = (due, mark, at);
                if (due > 0f) continue;
                volleys.RemoveAt(i--);
                foreach (Robot robot in flying) robot.Volley(mark, at);
            }
        }

        // ───────── Награда ─────────

        private void OnPassed(ShoreTrial trial) => Earn();

        /// <summary>Заслужила робота. Для проб зовут и просто так: в игре это F5.</summary>
        public void Earn()
        {
            owed++;
            Settle();
            if (choice.Count > 0) callIn = showAfter;
        }

        /// <summary>Вылазка начинается с роботов: с выбора одного или сразу со всех. Ставит модуль базы, см. BaseGear.</summary>
        public void Bring(bool all)
        {
            if (!all) Earn();
            else
                foreach (Gift gift in Known)
                    if (!flying.Exists(r => r.Kind == gift.Kind)) Give(gift, false);
        }

        /// <summary>Игрок выбрал.</summary>
        public void Take(Gift robot)
        {
            if (owed <= 0 || !choice.Contains(robot)) return;
            owed--;
            Give(robot, false);
            Settle();
        }

        /// <summary>Окно открылось: больше не зовёт.</summary>
        public void Answer() => Calls = false;

        /// <summary>Из чего выбирать за следующую награду. Остался один — он прилетает без вопросов.</summary>
        private void Settle()
        {
            choice.Clear();
            foreach (Gift gift in Known)
                if (!flying.Exists(r => r.Kind == gift.Kind)) choice.Add(gift);
            if (owed > 0 && choice.Count == 1)
            {
                owed--;
                Give(choice[0], true);
            }
            if (owed > 0 && choice.Count > 1) return;
            owed = 0; // все уже летают: роботом эту награду не взять
            choice.Clear();
            Calls = false;
            callIn = -1f;
        }

        private void Give(Gift gift, bool alone)
        {
            flying.Add(Make(gift.Kind));
            since.Add(0f);
            Joined?.Invoke(gift, alone);
        }

        private Robot Make(RobotKind kind) => kind == RobotKind.Saw ? new RobotSaw(this, shape.Saw(sawModel)) : (Robot)new RobotGun(this, shape.Gun(gunModel));

        /// <summary>Новая вылазка: все улетели.</summary>
        private void Forget()
        {
            foreach (Robot robot in flying) robot.Dispose();
            flying.Clear();
            since.Clear();
            choice.Clear();
            volleys.Clear();
            owed = 0;
            callIn = -1f;
            Calls = false;
        }
    }
}
