using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Пила. Кружит вокруг героини над головами толпы, чуть дальше клинка, и раз в пару секунд ныряет: одного врага пополам.
    /// На ПКМ срывается с круга, летит вперёд сквозь толпу и возвращается. Пока летит, следующий ПКМ сразу шлёт её в новую цель.
    /// </summary>
    public sealed class RobotSaw : Robot
    {
        [Serializable]
        public struct Rules
        {
            [Tooltip("Круг дальше клинка на столько, м. «Размах» удлиняет клинок, а с ним и круг")] public float beyond;
            [Tooltip("Высота круга над землёй, м")] public float height;
            [Tooltip("Градусов в секунду по кругу. С прокачкой быстрее")] public float turn;
            [Tooltip("Сколько секунд ныряет к врагу и сколько поднимается обратно")] public Vector2 dive;
            [Tooltip("Урон нырка: два это один базовый враг")] public int damage;
            [Tooltip("На ПКМ летит за цель на столько, м")] public float past;
            [Tooltip("Но не ближе и не дальше этого, м. «Размах» удлиняет")] public Vector2 range;
            [Tooltip("Секунд туда, на месте и обратно")] public Vector3 flight;
            [Tooltip("Полуширина полосы на лету, м. «Размах» расширяет")] public float wide;
            [Tooltip("Урон на лету, за один проход: туда ранит, обратно добивает")] public int flightDamage;
            [Tooltip("Отталкивает и подбрасывает на лету, м/с")] public Vector2 force;

            public static Rules Default => new Rules
            {
                beyond = 1f, height = 2.5f, turn = 150f, dive = new Vector2(0.2f, 0.25f), damage = 2,
                past = 2.5f, range = new Vector2(5.5f, 9.5f), flight = new Vector3(0.34f, 0.08f, 0.45f), wide = 0.5f, flightDamage = 1, force = new Vector2(3f, 0f),
            };
        }

        private enum State { Ring, Dive, Rise, Out, Hang, Back }

        private const string Move = KatanaFlight.Move; // кровь и разрезы те же, что у брошенной катаны
        private const float Bite = 2.2f;       // на столько от своего пути дотягивается в нырке, м
        private const float Low = 1.55f;       // высота над землёй на лету, м: по шеям, иначе за толпой её не видно
        private const float SameEnemy = 0.25f; // на одном проходе враг получает один раз
        private const float Clear = 35f;       // в этом секторе у камеры не ныряет, градусы

        private readonly Dictionary<EnemyBody, float> spared = new Dictionary<EnemyBody, float>();
        private readonly Transform disc;
        private readonly TrailRenderer tail;
        private State state;
        private EnemyBody victim, nextMark;
        private Vector3 centre, drift, point, start, way, nextAt, victimAt;
        private float angle, time, length, clock, rest = 0.6f, seekIn, reach;
        private bool nexts;

        public RobotSaw(PlayerRobots owner, Transform body) : base(owner, UpgradeKind.RobotSaw, body)
        {
            disc = RobotShape.Find(body, RobotShape.Disc);
            tail = body.GetComponentInChildren<TrailRenderer>();
            centre = owner.Feet;
            point = body.position;
            Enter(State.Rise, 0.9f); // прилетает издалека и встаёт на круг
        }

        private Rules R => Owner.Saw;
        /// <summary>Радиус круга, м.</summary>
        public float Ring => Owner.Blade + R.beyond;
        /// <summary>За сколько секунд ныряет и поднимается. С прокачкой быстрее, иначе не успевала бы за своим темпом.</summary>
        private Vector2 Dip => R.dive / Mathf.Sqrt(Speed);
        /// <summary>Летит на ПКМ.</summary>
        public bool IsFlying => state == State.Out || state == State.Hang || state == State.Back;

        public override void Tick(float dt, bool fights)
        {
            time += dt;
            clock += dt;
            rest -= dt;
            centre = Vector3.SmoothDamp(centre, Owner.Feet, ref drift, 0.07f, Mathf.Infinity, dt);
            if (!fights)
            {
                nexts = false;
                if (state == State.Dive) Enter(State.Rise, Dip.y);
            }
            if (!IsFlying) angle = Mathf.Repeat(angle + R.turn * Speed * dt, 360f);
            Vector3 from = point, ring = RingAt(angle);
            switch (state)
            {
                case State.Ring:
                    point = ring;
                    if (nexts) Launch();
                    else if (fights && rest <= 0f) Seek();
                    break;
                case State.Dive:
                {
                    float s = Mathf.Clamp01(time / length);
                    if (Holds(victim, victimAt)) victimAt = Chest(victim);
                    else victim = null;
                    point = Vector3.Lerp(ring, victimAt, s * s * (3f - 2f * s));
                    if (s < 1f) break;
                    if (victim == null) victim = Owner.Nearest(victimAt + Vector3.down * 1.2f, 1.2f, true);
                    if (victim == null)
                    {
                        rest = 0f; // увели из-под носа: ищет другого
                        Enter(State.Rise, Dip.y);
                        break;
                    }
                    Vector3 along = point - from;
                    along.y = 0f;
                    along = along.sqrMagnitude > 0.0001f ? along.normalized : Tangent(angle);
                    Hit(victim, along, R.damage, 5f, 3.5f, Move, true, false);
                    victim = null;
                    Enter(State.Rise, Dip.y);
                    break;
                }
                case State.Rise:
                {
                    float s = Mathf.Clamp01(time / length);
                    point = Vector3.Lerp(start, ring, s * s * (3f - 2f * s));
                    if (s >= 1f) state = State.Ring;
                    if (nexts) Launch();
                    break;
                }
                case State.Out:
                {
                    float s = Mathf.Clamp01(time / length), gone = 1f - (1f - s) * (1f - s);
                    point = Ground(Vector3.Lerp(start, start + way * reach, gone), Mathf.Lerp(start.y, Owner.Feet.y + Low, Mathf.Clamp01(s * 3f)), s);
                    Slash(from, true);
                    if (s >= 1f) Enter(State.Hang, R.flight.y);
                    break;
                }
                case State.Hang:
                    if (nexts) Launch();
                    else if (time >= length)
                    {
                        // Возвращается той же дорогой: кого ранила по пути туда, того добивает.
                        angle = Quaternion.LookRotation(way).eulerAngles.y;
                        Enter(State.Back, R.flight.z / Mathf.Sqrt(Speed));
                    }
                    break;
                case State.Back:
                {
                    if (nexts)
                    {
                        Launch();
                        break;
                    }
                    // Разгоняется домой и только у самого круга поднимается над головами.
                    float s = Mathf.Clamp01(time / length), k = Mathf.Pow(s, 1.7f);
                    Vector3 flat = Vector3.Lerp(start, ring, k);
                    flat.y = Mathf.Lerp(start.y, ring.y, Mathf.InverseLerp(0.6f, 1f, k));
                    point = flat;
                    if (k < 0.75f) Slash(from, false);
                    if (s >= 1f) state = State.Ring;
                    break;
                }
            }
            Place(from, dt);
        }

        public override void Volley(EnemyBody mark, Vector3 at)
        {
            nexts = true;
            nextMark = mark;
            nextAt = at;
        }

        // ───────── Круг ─────────

        private Vector3 RingAt(float degrees)
        {
            Vector3 out_ = Quaternion.Euler(0f, degrees, 0f) * Vector3.forward, at = centre + out_ * Ring;
            float high = R.height;
            Camera eye = Camera.main;
            if (eye != null)
            {
                // Камера висит как раз на этом круге. Над ней пила проходит сверху, за краем кадра.
                Vector3 to = eye.transform.position - centre;
                float above = to.y + 1.3f;
                to.y = 0f;
                if (above > high && to.sqrMagnitude > 1f && to.magnitude < Ring + 3f) high = Mathf.Lerp(high, above, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(60f, 25f, Vector3.Angle(out_, to))));
            }
            at.y += high;
            return at;
        }

        private static Vector3 Tangent(float degrees) => Quaternion.Euler(0f, degrees, 0f) * Vector3.right;

        /// <summary>Ищет, в кого нырнуть: кого-нибудь прямо по ходу круга.</summary>
        private void Seek()
        {
            if (Time.time < seekIn) return;
            float lead = angle + R.turn * Speed * Dip.x;
            Vector3 under = RingAt(lead);
            under.y = centre.y;
            Camera eye = Camera.main;
            if (eye != null)
            {
                Vector3 to = eye.transform.position - centre, out_ = under - centre;
                to.y = 0f;
                if (to.sqrMagnitude > 1f && Vector3.Angle(to, out_) < Clear) return; // перед самым объективом не пилим
            }
            victim = Owner.Nearest(under, Bite, true);
            if (victim == null)
            {
                seekIn = Time.time + 0.06f; // под ней пусто: перебирать всю толпу каждый кадр незачем
                return;
            }
            victimAt = Chest(victim);
            rest = Mathf.Max(rest, -0.5f) + Every; // пролетая мимо камеры, ждёт: потом навёрстывает
            Enter(State.Dive, Dip.x);
        }

        // ───────── Полёт на ПКМ ─────────

        private void Launch()
        {
            nexts = false;
            Vector3 at = nextMark != null && nextMark.IsAlive ? Chest(nextMark) : nextAt, feet = Owner.Feet, to = at - feet;
            to.y = 0f;
            // Летит от героини, как и её пуля. Сама пила в этот миг может быть где угодно на круге.
            Vector3 ahead = to.sqrMagnitude > 0.25f ? to.normalized : Owner.Ahead;
            float far = Mathf.Clamp(to.magnitude + R.past, R.range.x, R.range.y) * Owner.Reach;
            Vector3 from = feet + Vector3.up * Low;
            if (Physics.Raycast(from, ahead, out RaycastHit wall, far + 0.6f, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player")) far = Mathf.Max(wall.distance - 0.6f, 0.5f);
            Vector3 goal = from + ahead * far, path = goal - point;
            path.y = 0f;
            Enter(State.Out, R.flight.x / Mathf.Sqrt(Speed));
            reach = path.magnitude;
            way = reach > 0.01f ? path / reach : ahead;
        }

        /// <summary>Идёт вдоль земли на одной высоте, а с круга на неё опускается.</summary>
        private Vector3 Ground(Vector3 at, float high, float s)
        {
            if (s > 0.3f && Physics.Raycast(new Vector3(at.x, Owner.Feet.y + 3f, at.z), Vector3.down, out RaycastHit floor, 7f, 1, QueryTriggerInteraction.Ignore) && !floor.collider.CompareTag("Player"))
                high = Mathf.MoveTowards(high, floor.point.y + Low, 1.6f);
            at.y = high;
            return at;
        }

        /// <summary>Пилит всех вдоль пройденного за кадр отрезка.</summary>
        private void Slash(Vector3 from, bool outward)
        {
            float wide = R.wide * Owner.Reach + EnemyBody.Radius;
            Vector3 low = Vector3.down * Low;
            Owner.Wake(from + low, point + low, wide);
            Vector3 path = point - from;
            path.y = 0f;
            float square = path.sqrMagnitude;
            Vector3 move = square > 0.000001f ? path.normalized : way;
            for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (!enemy.CanBeHit) continue;
                Vector3 offset = enemy.transform.position + Vector3.up * Low - from;
                if (Mathf.Abs(offset.y - (point.y - from.y) * 0.5f) > 1.4f) continue;
                offset.y = 0f;
                if (square > 0.000001f) offset -= path * Mathf.Clamp01(Vector3.Dot(offset, path) / square);
                if (offset.magnitude > wide) continue;
                if (spared.TryGetValue(enemy, out float until) && clock < until) continue;
                spared[enemy] = clock + SameEnemy;
                // Туда толкает по ходу, обратно только в стороны: под ноги героине тела не сыплем.
                Vector3 aside = offset.sqrMagnitude > 0.0001f ? offset.normalized : Vector3.Cross(Vector3.up, move);
                Vector3 push = outward ? (aside * 0.6f + move).normalized : aside;
                Hit(enemy, push, R.flightDamage, R.force.x, R.force.y, Move, true, true);
            }
        }

        // ───────── Общее ─────────

        private void Enter(State next, float seconds)
        {
            state = next;
            time = 0f;
            length = Mathf.Max(seconds, 0.02f);
            start = point;
            if (next == State.Out || next == State.Back) spared.Clear();
        }

        private void Place(Vector3 from, float dt)
        {
            Vector3 move = point - from;
            move.y *= 0.4f;
            Vector3 out_ = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            // По кругу заваливается внутрь, в полёте лежит почти плоско.
            Vector3 up = IsFlying ? Vector3.up + Vector3.Cross(way, Vector3.up) * 0.2f : Vector3.up - out_ * 0.4f;
            if (move.sqrMagnitude > 0.000001f) Body.rotation = Quaternion.Slerp(Body.rotation, Quaternion.LookRotation(Vector3.ProjectOnPlane(move, up), up), 1f - Mathf.Exp(-16f * dt));
            Body.position = point;
            if (disc != null) disc.localRotation *= Quaternion.AngleAxis((IsFlying ? 2600f : 1500f) * dt, Vector3.up);
        }

        public override void Shift(Vector3 by)
        {
            base.Shift(by);
            centre += by;
            point += by;
            start += by;
            nextAt += by;
            if (tail != null) tail.Clear();
        }
    }
}
