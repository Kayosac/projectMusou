using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Брошенная катана. Летит диском вперёд, крутится в дальней точке и возвращается в руку другой стороной,
    /// рубит всех на пути. В крупном враге застревает: тогда её можно вбить глубже выстрелом или отозвать.
    /// Когда бросать, ждать и возвращать, решает PlayerCombat: он же зовёт Step раз в кадр.
    /// </summary>
    [DefaultExecutionOrder(40)] // после PlayerWeapons и аниматоров, до следа клинка
    [RequireComponent(typeof(PlayerWeapons))]
    public sealed partial class KatanaFlight : MonoBehaviour
    {
        /// <summary>Имя броска: Combat.json, таблица крови, список камеры.</summary>
        public const string Move = "Katana_Throw";

        private enum State { Home, Out, Hang, Back, Stuck }

        [Header("Полёт")]
        [SerializeField, Tooltip("Секунд до дальней точки")] private float outTime = 0.3f;
        [SerializeField, Tooltip("Сколько секунд крутится в дальней точке, если её никто не ждёт")] private float hangTime = 0.1f;
        [SerializeField, Tooltip("Дольше этого не висит, даже если героиня дерётся ногами")] private float hangLimit = 3f;
        [SerializeField, Tooltip("Секунд на возврат в руку")] private float backTime = 0.45f;
        [SerializeField, Tooltip("Оборотов в секунду")] private float spin = 6.5f;
        [SerializeField, Tooltip("Насколько путь выгнут в сторону: туда правее, обратно левее, м")] private float bulge = 1.2f;
        [SerializeField, Tooltip("Высота над землёй, м")] private float height = 1.15f;

        [Header("Удар")]
        [SerializeField, Tooltip("Радиус диска, м")] private float reach = 1.15f;
        [SerializeField, Tooltip("Урон на пролёте")] private int damage = 2;
        [SerializeField, Tooltip("Урон, пока крутится на месте")] private int hangDamage = 1;
        [SerializeField, Tooltip("Как часто рубит, пока крутится на месте, с")] private float hangEvery = 0.13f;
        [SerializeField, Tooltip("Отталкивает и подбрасывает, м/с")] private Vector2 force = new Vector2(5f, 3.5f);
        [SerializeField, Tooltip("На сколько секунд замирают задетые")] private float freeze = 0.05f;

        [Header("Застряла в крупном")]
        [SerializeField, Tooltip("Через сколько секунд возвращается сама")] private float stuckTime = 4f;
        [SerializeField, Tooltip("На сколько вошёл клинок, м")] private float depth = 0.3f;
        [SerializeField, Tooltip("На сколько глубже вгоняет каждая пуля, м")] private float nailDepth = 0.12f;

        private const float BladeLength = 0.98f, Middle = 0.42f; // от середины рукояти до кончика и до центра вращения
        private const float SameEnemy = 0.25f;                   // на одном пролёте враг получает один раз
        private static readonly int TiltId = Animator.StringToHash("SwordTilt");

        private readonly Dictionary<EnemyBody, float> spared = new Dictionary<EnemyBody, float>();
        private PlayerWeapons weapons;
        private PlayerUpgrades upgrades;
        private Animator animator;
        private EnemyCrowd crowd;
        private Transform sword, bone;
        private Vector3 restPosition, stuckPosition, leftPosition;
        private Quaternion restRotation, stuckRotation, leftRotation;
        private Vector3 start, way, point;
        private State state;
        private float time, length, distance, angle, clock, nextCut, sinceDeath;

        /// <summary>Катаны нет в руке.</summary>
        public bool IsAway => state != State.Home;
        /// <summary>Летит или крутится: рубит и оставляет след.</summary>
        public bool IsSpinning => state == State.Out || state == State.Hang || state == State.Back;
        public bool IsStuck => state == State.Stuck;
        public bool IsReturning => state == State.Back;
        /// <summary>В ком застряла.</summary>
        public EnemyBody Host { get; private set; }
        /// <summary>Через сколько секунд будет в руке. Бесконечность, если ещё не возвращается.</summary>
        public float ArrivesIn => state == State.Back ? length - time : float.PositiveInfinity;
        /// <summary>Сколько секунд назад вернулась в руку.</summary>
        public float SinceHome { get; private set; } = 99f;
        /// <summary>Героиня дерётся ногами: катана ждёт в дальней точке.</summary>
        public bool Waits { get; set; }
        /// <summary>Рукоять, в мире.</summary>
        public Vector3 Handle => sword.position;

        /// <summary>Диск задел врагов: сколько.</summary>
        public event Action<int> Struck;
        /// <summary>Застряла в крупном враге.</summary>
        public event Action Stuck;
        /// <summary>Вернулась в руку.</summary>
        public event Action Landed;

        private void Awake()
        {
            weapons = GetComponent<PlayerWeapons>();
            upgrades = GetComponent<PlayerUpgrades>();
            animator = GetComponentInChildren<Animator>();
            sword = weapons.Sword;
            restPosition = sword.localPosition;
            restRotation = sword.localRotation;
        }

        private void Start() => crowd = FindFirstObjectByType<EnemyCrowd>();

        /// <summary>Отпустить катану из руки. Начинает с того места, где клип её держит.</summary>
        public void Throw(Vector3 direction, float metres)
        {
            leftPosition = sword.position;
            leftRotation = sword.rotation;
            way = direction;
            start = transform.position + Vector3.up * height;
            distance = metres;
            // Сквозь стены не летает.
            if (Physics.Raycast(start, way, out RaycastHit wall, metres + 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(wall.distance - 0.6f, 0.5f);
            point = start;
            angle = clock = 0f;
            spared.Clear();
            weapons.SwordAway = true;
            Enter(State.Out, outTime);
            ThrowGhosts(metres);
        }

        /// <summary>Позвать обратно: будет в руке через seconds. Если уже летит назад, ничего не меняет.</summary>
        public void Recall(float seconds)
        {
            if (state == State.Home || state == State.Back) return;
            if (state == State.Stuck)
            {
                point = sword.position + sword.rotation * Vector3.forward * Middle;
                Host = null;
            }
            start = point;
            spared.Clear();
            Enter(State.Back, Mathf.Max(seconds, 0.05f));
        }

        public void Recall() => Recall(backTime);

        /// <summary>Пуля в рукоять: клинок входит глубже и остаётся ещё ненадолго.</summary>
        public void Nail()
        {
            if (state != State.Stuck) return;
            stuckPosition = bone.InverseTransformPoint(sword.position + sword.rotation * Vector3.forward * nailDepth);
            time = Mathf.Min(time, stuckTime * 0.4f);
        }

        /// <summary>Сразу в руку, без полёта.</summary>
        public void Drop()
        {
            DropGhosts();
            Arrive();
        }

        private void Arrive()
        {
            state = State.Home;
            Host = null;
            if (weapons != null) weapons.SwordAway = false;
        }

        /// <summary>Один кадр полёта. Хитстоп героини катану не останавливает.</summary>
        public void Step(float dt)
        {
            SinceHome += dt;
            if (dt > 0f) StepGhosts(dt);
            if (state == State.Home || dt <= 0f) return;
            time += dt;
            clock += dt;
            if (state == State.Stuck)
            {
                sinceDeath = Host != null && Host.IsAlive ? 0f : sinceDeath + dt;
                if (time >= stuckTime || sinceDeath > 0.25f) Recall(backTime);
                return;
            }

            angle = Mathf.Repeat(angle + spin * 360f * dt, 360f);
            Vector3 from = point;
            float s = Mathf.Clamp01(time / length);
            switch (state)
            {
                case State.Out:
                    // Срывается с места и замирает у дальней точки.
                    point = start + way * (distance * (1f - (1f - s) * (1f - s))) + Vector3.Cross(Vector3.up, way) * (bulge * Mathf.Sin(Mathf.PI * s));
                    Slash(from, damage, SameEnemy);
                    if (state == State.Out && s >= 1f) Enter(State.Hang, hangTime);
                    break;
                case State.Hang:
                    if (clock >= nextCut)
                    {
                        nextCut = clock + hangEvery;
                        Slash(from, hangDamage, 0f);
                    }
                    if (state == State.Hang && time >= (Waits ? hangLimit : length)) Recall(backTime);
                    break;
                case State.Back:
                    // Разгоняется к руке: ловить надо шлепок, а не подплывающую железку.
                    Vector3 hand = Hand, home = hand - start;
                    home.y = 0f;
                    Vector3 side = home.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, home.normalized) : Vector3.zero;
                    point = Vector3.Lerp(start, hand, Mathf.Pow(s, 1.7f)) + side * (Mathf.Min(bulge, home.magnitude * 0.3f) * Mathf.Sin(Mathf.PI * s));
                    Slash(from, damage, SameEnemy);
                    if (s < 1f) break;
                    Arrive();
                    SinceHome = 0f;
                    Landed?.Invoke();
                    break;
            }
        }

        private void LateUpdate()
        {
            if (state == State.Home) return;
            if (state == State.Stuck)
            {
                sword.SetPositionAndRotation(bone.TransformPoint(stuckPosition), bone.rotation * stuckRotation);
                return;
            }
            Quaternion turn = Quaternion.LookRotation(way) * Quaternion.AngleAxis(12f, Vector3.forward) * Quaternion.AngleAxis(angle, Vector3.up);
            Vector3 place = point - turn * Vector3.forward * Middle;
            if (state == State.Out && time < 0.06f)
            {
                float k = time / 0.06f;
                place = Vector3.Lerp(leftPosition, place, k);
                turn = Quaternion.Slerp(leftRotation, turn, k);
            }
            else if (state == State.Back && ArrivesIn < 0.08f)
            {
                float k = 1f - ArrivesIn / 0.08f;
                place = Vector3.Lerp(place, Hand, k);
                turn = Quaternion.Slerp(turn, sword.parent.rotation * restRotation * Quaternion.AngleAxis(animator.GetFloat(TiltId), Vector3.right), k);
            }
            sword.SetPositionAndRotation(place, turn);
        }

        private Vector3 Hand => sword.parent.TransformPoint(restPosition);

        private void Enter(State next, float seconds)
        {
            state = next;
            time = 0f;
            length = seconds;
            nextCut = 0f;
        }

        /// <summary>Рубит всех вдоль пройденного за кадр отрезка.</summary>
        private void Slash(Vector3 from, int harm, float spare)
        {
            int victims = Cut(from, point, way, state == State.Out, harm, spare, spared, state != State.Back);
            if (victims > 0) Struck?.Invoke(victims);
        }

        /// <summary>То же для любого диска, и призрачного тоже. Возвращает, скольких задел.</summary>
        /// <param name="way">Куда его бросили.</param>
        /// <param name="outward">Летит от героини: сносит по ходу.</param>
        /// <param name="sticks">Застревает в крупном.</param>
        private int Cut(Vector3 from, Vector3 to, Vector3 way, bool outward, int harm, float spare, Dictionary<EnemyBody, float> spared, bool sticks)
        {
            float wide = reach * (upgrades != null ? upgrades.Reach : 1f) + EnemyBody.Radius; // «Размах» растит и диск
            if (crowd != null) crowd.Wake(from, to, wide);
            Vector3 move = to - from;
            move.y = 0f;
            move = move.sqrMagnitude > 0.000001f ? move.normalized : Vector3.zero;
            int victims = 0;
            for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (!enemy.CanBeHit) continue;
                Vector3 at = enemy.transform.position + Vector3.up * height, offset = at - Nearest(from, to, at);
                if (Mathf.Abs(offset.y) > 1.4f) continue;
                offset.y = 0f;
                if (offset.magnitude > wide) continue;
                if (spare > 0f && spared.TryGetValue(enemy, out float until) && clock < until) continue;
                spared[enemy] = clock + spare;

                // Туда сносит по ходу, обратно только в стороны: под ноги героине тела не сыплем.
                Vector3 aside = offset.sqrMagnitude > 0.0001f ? offset.normalized : Vector3.Cross(Vector3.up, way);
                Vector3 push = aside + move * (outward ? 1.2f : 0f);
                push = push.sqrMagnitude > 0.0001f ? push.normalized : way;
                bool alive = enemy.IsAlive;
                enemy.TakeHit(push, harm, force.x, force.y, freeze);
                bool killed = alive && !enemy.IsAlive;
                Transform rest = killed ? EnemyPieces.Cut(enemy, Move, 0, push, force.x, force.y, freeze) : null;
                BloodFx.Wound(Move, 0, rest != null ? rest : enemy.transform, push, killed && rest == null, freeze);
                victims++;
                if (sticks && enemy.IsBig && enemy.IsAlive)
                {
                    Stick(enemy);
                    break;
                }
            }
            return victims;
        }

        private void Stick(EnemyBody enemy)
        {
            Host = enemy;
            var body = enemy.GetComponentInChildren<Animator>();
            bone = body != null ? body.GetBoneTransform(HumanBodyBones.Chest) : null;
            Vector3 chest = bone != null ? bone.position : enemy.transform.position + Vector3.up * (1.2f * enemy.transform.localScale.y);
            if (bone == null) bone = enemy.transform;
            Vector3 aim = chest - (transform.position + Vector3.up * height);
            aim.y = 0f;
            aim = aim.sqrMagnitude > 0.01f ? aim.normalized : way;
            Quaternion turn = Quaternion.LookRotation(aim) * Quaternion.AngleAxis(9f, Vector3.right);
            Vector3 grip = chest + turn * Vector3.forward * (depth - BladeLength);
            stuckPosition = bone.InverseTransformPoint(grip);
            stuckRotation = Quaternion.Inverse(bone.rotation) * turn;
            sinceDeath = 0f;
            Enter(State.Stuck, stuckTime);
            Stuck?.Invoke();
        }

        /// <summary>Ближайшая к точке at точка отрезка, если смотреть сверху.</summary>
        private static Vector3 Nearest(Vector3 from, Vector3 to, Vector3 at)
        {
            Vector3 path = to - from, offset = at - from;
            path.y = offset.y = 0f;
            float square = path.sqrMagnitude;
            return square < 0.000001f ? to : Vector3.Lerp(from, to, Vector3.Dot(offset, path) / square);
        }
    }
}
