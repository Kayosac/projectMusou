using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Эффекты на кнопках. Диздок, «Усиления в забеге», «Пачка 1». Что на какой кнопке стоит, знает PlayerUpgrades, а запускает всё это компонент:
    /// одно нажатие, которое кого-то достало, даёт одно срабатывание (Press) с местом, направлением и числом врагов.
    /// ЛКМ и ПКМ сообщают PlayerCombat и KatanaFlight, до урона. Перекат PlayerDash, приземление с прыжка PlayerController.
    /// Эффекты одной кнопки идут по очереди, в том порядке, в котором здесь стоят их поля. Все числа в инспекторе на Player.prefab.
    /// Урон только через EnemyBody.TakeHit: оттуда же приходят опыт, материальность и круг удержания. Сам эффект другие эффекты не запускает.
    /// </summary>
    [DefaultExecutionOrder(12)] // после героини и врагов этого кадра, до роботов и шага толпы: разбуженных дальних она заберёт обратно
    [RequireComponent(typeof(PlayerCombat))]
    public sealed class PlayerEffects : MonoBehaviour
    {
        [Header("Сколько врагов цепляет одно нажатие, по уровням")]
        [SerializeField, Tooltip("ЛКМ, и роботы тоже")] private int[] attack = { 3, 5, 8, 12, 16 };
        [SerializeField, Tooltip("ПКМ")] private int[] shot = { 8, 14, 20, 28, 40 };
        [SerializeField, Tooltip("Shift и Пробел")] private int[] wide = { 12, 18, 26, 36, 50 };

        [Header("Потолок и крупные")]
        [SerializeField, Tooltip("Скольких врагов все эффекты вместе трогают за один кадр. Остальные ждут следующего")] private int perFrame = 14;
        [SerializeField, Tooltip("Обычного врага эффект убивает, у крупного снимает столько")] private int bigDamage = 4;

        // Порядок полей это порядок срабатывания. Новый эффект: файл в Combat/Scripts/Effects и строка здесь.
        [Header("Эффекты")]
        [SerializeField] private Vortex vortex = new Vortex();
        [SerializeField] private Ice ice = new Ice();
        [SerializeField] private Lightning lightning = new Lightning();
        [SerializeField] private Fire fire = new Fire();
        [SerializeField] private Bomb bomb = new Bomb();
        [SerializeField] private Cannonball cannonball = new Cannonball();

        private const float PathStep = 0.4f; // м между точками, по которым запоминаем путь переката
        private const float Leap = 5f;       // дальше этого за кадр не бегают: героиню перенесло

        private enum Turn { Waits, Goes, Done }

        /// <summary>Нажатие и очередь его эффектов.</summary>
        private sealed class Cast
        {
            public readonly List<Run> Runs = new List<Run>();
            public readonly List<Effect> Of = new List<Effect>(); // чьи они, по тем же номерам
            public readonly List<Turn> Turns = new List<Turn>();
            public PressKey Key;
        }

        private readonly List<Cast> casts = new List<Cast>();
        private readonly List<Vector3> path = new List<Vector3>();
        private List<Effect> all;
        private EffectView view;
        private PlayerUpgrades upgrades;
        private PlayerController player;
        private PlayerDash dash;
        private PlayerVitals vitals;
        private EnemyCrowd crowd;
        private ShoreSpace space;
        private bool rolling, planted;
        private int left, turn;

        /// <summary>Все эффекты по порядку.</summary>
        public IReadOnlyList<Effect> All
        {
            get
            {
                if (all != null) return all;
                all = new List<Effect>();
                foreach (FieldInfo field in GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
                    if (typeof(Effect).IsAssignableFrom(field.FieldType)) all.Add((Effect)field.GetValue(this));
                return all;
            }
        }

        public EffectView View => view;
        /// <summary>Сколько нажатий ещё доигрывают свои эффекты.</summary>
        public int Playing => casts.Count;
        /// <summary>Эффект закончил: какой кнопки, какой и скольких зацепил.</summary>
        public event Action<PressKey, Effect, int> Ended;

        /// <summary>Сколько врагов цепляет одно нажатие этой кнопки. На нулевом уровне никого.</summary>
        public int Count(Effect effect, PressKey key, int level)
        {
            if (level <= 0) return 0;
            int[] row = key == PressKey.Attack ? attack : key == PressKey.Shot ? shot : wide;
            return Mathf.CeilToInt(row[Mathf.Min(level, row.Length) - 1] * effect.Share - 0.001f);
        }

        // ───────── Нажатие ─────────

        /// <summary>Нажатие кого-то достало. Звать до урона: бомбе нужно тело, которое ещё не разрубили.</summary>
        public void Begin(Press press)
        {
            if (vitals != null && vitals.IsDead) return;
            Cast cast = null;
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
            {
                if (upgrade.Key != press.Key || upgrade.Level <= 0) continue;
                cast ??= new Cast { Key = press.Key };
                cast.Runs.Add(upgrade.Effect.Make(this, press, upgrade.CountAt(upgrade.Level)));
                cast.Of.Add(upgrade.Effect);
                cast.Turns.Add(Turn.Waits);
            }
            if (cast == null) return;
            Follow();
            foreach (Run run in cast.Runs) run.Hold();
            casts.Add(cast);
        }

        private void OnDashed()
        {
            if (rolling) Roll();
            rolling = true;
            planted = false;
            path.Clear();
            path.Add(transform.position);
        }

        private void OnPlanted() => planted = true;

        /// <summary>Перекатилась: эффект расходится вдоль всего пути.</summary>
        private void Roll()
        {
            rolling = false;
            path.Add(transform.position);
            Begin(new Press(path.ToArray(), dash.Way));
        }

        private void OnLanded(Vector3 at) => Begin(new Press(PressKey.Jump, at, transform.forward, null));

        // ───────── Кадр ─────────

        private void Update()
        {
            float dt = WorldTime.DeltaTime;
            if (dt <= 0f) return; // пауза: открыто окно
            view.Begin();
            if (rolling)
            {
                Vector3 step = transform.position - path[path.Count - 1];
                if (step.sqrMagnitude > Leap * Leap) rolling = false;
                else if (planted || !dash.Leads) Roll();
                else if (step.sqrMagnitude > PathStep * PathStep) path.Add(transform.position);
            }
            left = perFrame;
            // Начинаем каждый кадр с другого нажатия: иначе одно длинное забирало бы весь потолок.
            int count = casts.Count;
            turn = count > 0 ? (turn + 1) % count : 0;
            for (int i = 0; i < count && casts.Count == count; i++) Play(casts[(turn + i) % count], dt);
            casts.RemoveAll(c => c.Turns.TrueForAll(t => t == Turn.Done));
        }

        private void Play(Cast cast, float dt)
        {
            bool free = true; // все прежние своё сделали
            for (int i = 0; i < cast.Runs.Count; i++)
            {
                Run run = cast.Runs[i];
                if (cast.Turns[i] == Turn.Done) continue;
                if (cast.Turns[i] == Turn.Waits)
                {
                    if (!free)
                    {
                        run.Wait();
                        continue;
                    }
                    cast.Turns[i] = Turn.Goes;
                    run.Begin();
                }
                if (run.Step(dt))
                {
                    free &= run.Handed;
                    continue;
                }
                if (cast.Turns[i] == Turn.Done) return; // пока шёл, всё убрали
                cast.Turns[i] = Turn.Done;
                run.End();
                Ended?.Invoke(cast.Key, cast.Of[i], run.Taken);
            }
        }

        private void LateUpdate()
        {
            float dt = WorldTime.DeltaTime;
            if (dt > 0f) view.Draw(dt);
        }

        /// <summary>Убирает всё начатое: новая вылазка, смерть, героиня на другом куске.</summary>
        private void Clear()
        {
            foreach (Cast cast in casts)
                for (int i = 0; i < cast.Runs.Count; i++)
                {
                    if (cast.Turns[i] == Turn.Done) continue;
                    cast.Turns[i] = Turn.Done;
                    cast.Runs[i].End();
                }
            casts.Clear();
            rolling = false;
            view.Clear();
        }

        // ───────── Чем пользуются эффекты ─────────

        /// <summary>Можно ли тронуть ещё одного врага в этом кадре.</summary>
        public bool Allow() => left-- > 0;

        /// <summary>Урон от эффекта. Обычный враг от него гибнет всегда. still — падает там, где стоял.</summary>
        public void Hurt(EnemyBody enemy, Vector3 way, float push, float lift, float freeze, bool still) =>
            enemy.TakeHit(way, enemy.IsBig ? bigDamage : Mathf.Max(enemy.Health, 1), push, lift, freeze, HitBy.Weapon, still);

        /// <summary>Оживляет нарисованных врагов вокруг места на земле. Бить их надо в этом же кадре.</summary>
        public void Wake(Vector3 feet, float radius)
        {
            if (crowd != null) crowd.Wake(feet - Vector3.forward * 0.05f, feet + Vector3.forward * 0.05f, radius);
        }

        /// <summary>То же вдоль отрезка.</summary>
        public void WakeLine(Vector3 from, Vector3 to, float radius)
        {
            if (crowd != null) crowd.Wake(from, to, radius);
        }

        /// <summary>Место на земле в осях куска, на котором она стоит: куски поворачиваются. Обратно — Unpin.</summary>
        public Vector3 Pin(Vector3 at)
        {
            Transform home = space != null && space.Current != null ? space.Current.Home : null;
            return home != null ? home.InverseTransformPoint(at) : at;
        }

        public Vector3 Unpin(Vector3 at)
        {
            Transform home = space != null && space.Current != null ? space.Current.Home : null;
            return home != null ? home.TransformPoint(at) : at;
        }

        /// <summary>Этого врага эффект может взять.</summary>
        private static bool Fits(EnemyBody enemy, HashSet<EnemyBody> except, Pick pick) =>
            enemy.IsAlive && enemy.Claim == null
            && ((pick & Pick.Standing) == 0 || (enemy.IsOnFeet && !enemy.IsBig && !enemy.Emerging))
            && ((pick & Pick.Warm) == 0 || !enemy.IsIced)
            && (except == null || !except.Contains(enemy));

        /// <summary>
        /// Ближайший к месту на земле, кого ещё можно взять: горящих, бомбы и прочих занятых пропускает. Если это нарисованный враг толпы,
        /// оживляет его одного. Пусто — рядом никого.
        /// </summary>
        public EnemyBody Nearest(Vector3 feet, float radius, HashSet<EnemyBody> except = null, Pick pick = Pick.Any, float from = 0f)
        {
            EnemyBody best = null;
            float nearest = radius * radius, inner = from * from;
            for (int i = 0; i < EnemyBody.All.Count; i++)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (!Fits(enemy, except, pick)) continue;
                float far = Far(enemy.transform.position, feet);
                if (far >= nearest || far < inner) continue;
                nearest = far;
                best = enemy;
            }
            if (crowd == null || crowd.View == null) return best;
            Vector3 spot = default, shown = default;
            bool drawn = false;
            for (int i = 0; i < crowd.Count; i++)
            {
                CrowdAgent agent = crowd[i];
                if (agent.Held != 0 || agent.Birth != 0) continue;
                float far = Far(agent.ShownPos, feet);
                if (far >= nearest || far < inner || crowd.View.IsLive(i)) continue;
                nearest = far;
                spot = agent.Pos;
                shown = agent.ShownPos;
                drawn = true;
            }
            if (!drawn) return best;
            crowd.Wake(spot - Vector3.forward * 0.02f, spot + Vector3.forward * 0.02f, 0.1f);
            for (int i = 0; i < EnemyBody.All.Count; i++)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if ((enemy.transform.position - shown).sqrMagnitude < 0.09f && Fits(enemy, except, pick)) return enemy;
            }
            return best; // живых тел не хватило: берём того, кто дальше, но настоящий
        }

        /// <summary>Квадрат расстояния по земле. На другом ярусе — бесконечность.</summary>
        private static float Far(Vector3 at, Vector3 feet)
        {
            float x = at.x - feet.x, y = at.y - feet.y, z = at.z - feet.z;
            return y > 3f || y < -3f ? float.PositiveInfinity : x * x + z * z;
        }

        /// <summary>Между этими точками камень.</summary>
        public bool Walled(Vector3 from, Vector3 to)
        {
            Vector3 way = to - from;
            float far = way.magnitude;
            return far > 0.1f && Physics.Raycast(from, way / far, out RaycastHit wall, far - 0.1f, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player");
        }

        /// <summary>Земля под точкой. Не нашлась — other.</summary>
        public Vector3 Foot(Vector3 at, Vector3 other)
        {
            if (!Physics.Raycast(at + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 8f, 1, QueryTriggerInteraction.Ignore) || floor.collider.CompareTag("Player")) return other;
            return floor.point;
        }

        // ───────── Жизнь ─────────

        private void Awake()
        {
            view = new EffectView();
            upgrades = GetComponent<PlayerUpgrades>();
            player = GetComponent<PlayerController>();
            dash = GetComponent<PlayerDash>();
            vitals = GetComponent<PlayerVitals>();
        }

        private void Start() => crowd = FindFirstObjectByType<EnemyCrowd>();

        private void OnEnable()
        {
            player.Landed += OnLanded;
            if (dash != null)
            {
                dash.Dashed += OnDashed;
                dash.Planted += OnPlanted;
            }
            if (vitals == null) return;
            vitals.Began += Clear;
            vitals.Died += Clear;
        }

        private void OnDisable()
        {
            Clear();
            player.Landed -= OnLanded;
            if (dash != null)
            {
                dash.Dashed -= OnDashed;
                dash.Planted -= OnPlanted;
            }
            if (space != null) space.Caught -= OnCaught;
            space = null;
            if (vitals == null) return;
            vitals.Began -= Clear;
            vitals.Died -= Clear;
        }

        private void OnDestroy() => view.Dispose();

        /// <summary>Уровень из кусков собирает себя сам и позже нас, поэтому ищем его, когда уже есть что убирать.</summary>
        private void Follow()
        {
            if (space != null) return;
            space = FindFirstObjectByType<ShoreSpace>();
            if (space != null) space.Caught += OnCaught;
        }

        private void OnCaught(ShoreBody from, ShoreBody to) => Clear();
    }
}
