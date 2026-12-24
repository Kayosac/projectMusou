using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Ядро: задетый улетает по прямой, как из пушки, и сносит всех на пути, пока не кончится число. Сбитые гибнут и разлетаются в стороны,
    /// само ядро гибнет в конце. Удар его не разрубает, даже если убил: он снаряд.
    /// </summary>
    [Serializable]
    public sealed class Cannonball : Effect
    {
        [Tooltip("Не дальше этого, м")] public float reach = 15f;
        [Tooltip("м/с")] public float speed = 25f;
        [Tooltip("Кого задевает: столько от середины его пути, м")] public float width = 1f;
        [Tooltip("Сколько ядер сразу на Shift и на Пробеле. Число врагов у них общее")] public int many = 3;
        [Tooltip("Сбитых отбрасывает и подбрасывает, м/с")] public Vector2 force = new Vector2(13f, 7f);

        [Header("Вид")]
        public Color color = new Color(1.9f, 1.85f, 1.75f);
        [Tooltip("Длина хвоста, м")] public float tail = 4.5f;

        public override string Name => "Ядро";
        public override string Line => "Задетый сносит всех на пути";

        internal override Run Make(PlayerEffects owner, Press press, int count) => new Volley(this, owner, press, count);

        private sealed class Ball
        {
            public EnemyBody Body;
            public Vector3 At, Way; // середина тела
            public float Flown;
        }

        private sealed class Volley : Run
        {
            private const float Look = 3f, Middle = 0.95f; // не дальше этого ищет, кому стать ядром; середина тела над ступнями

            private readonly Cannonball rules;
            private readonly List<Ball> balls = new List<Ball>();
            private readonly List<(float along, float aside, EnemyBody enemy)> ahead = new List<(float, float, EnemyBody)>();
            private readonly HashSet<EnemyBody> hit = new HashSet<EnemyBody>(); // крупный остаётся на месте: дважды одного не бьём
            private bool flying;

            public Volley(Cannonball rules, PlayerEffects owner, Press press, int count) : base(owner, press, count) => this.rules = rules;

            public override void Hold()
            {
                if (Press.IsWide)
                {
                    for (int i = 0; i < rules.many; i++) Take(Owner.Nearest(Press.Spot(i, rules.many), Look, null, Pick.Standing | Pick.Warm), Press.IsStrip ? Press.Way : Press.Out(i, rules.many));
                    return;
                }
                EnemyBody first = Press.First;
                Take(first != null && first.Claim == null && !first.IsBig && !first.IsIced ? first : Owner.Nearest(Press.At, Look, null, Pick.Standing | Pick.Warm), Press.Way);
            }

            private void Take(EnemyBody enemy, Vector3 way)
            {
                if (enemy == null) return;
                enemy.Claim = this;
                enemy.KeepsWhole = true;
                enemy.Daze(0.2f);
                balls.Add(new Ball { Body = enemy, Way = way });
            }

            private bool Holds(Ball ball) => ball.Body != null && ball.Body.isActiveAndEnabled && !ball.Body.IsGone && ball.Body.Claim == this;

            public override void Wait()
            {
                foreach (Ball ball in balls)
                    if (Holds(ball)) ball.Body.Daze(0.2f);
            }

            public override void Begin()
            {
                balls.RemoveAll(b => !Holds(b));
                if (balls.Count == 0) Hold(); // пока ждал своей очереди, тела пропали: берёт новые там же
                foreach (Ball ball in balls)
                {
                    Vector3 feet = ball.Body.transform.position;
                    ball.At = feet + Vector3.up * Middle;
                    DustFx.Ring(feet, ball.Way * 3f, 1.1f);
                }
                flying = balls.Count > 0;
            }

            public override bool Step(float dt)
            {
                if (!flying) return false;
                for (int i = balls.Count - 1; i >= 0; i--)
                    if (!Fly(balls[i], dt))
                    {
                        Drop(balls[i], true);
                        balls.RemoveAt(i);
                    }
                return balls.Count > 0;
            }

            /// <summary>Сколько в числе надо оставить самим ядрам: они гибнут последними.</summary>
            private int Kept()
            {
                int kept = 0;
                foreach (Ball ball in balls)
                    if (Holds(ball) && ball.Body.IsAlive) kept++;
                return kept;
            }

            /// <summary>Кадр полёта. false — долетело.</summary>
            private bool Fly(Ball ball, float dt)
            {
                if (!Holds(ball)) return false;
                float step = Mathf.Min(rules.speed * dt, rules.reach - ball.Flown);
                if (step <= 0.001f) return false;
                bool wall = Physics.Raycast(ball.At, ball.Way, out RaycastHit stone, step + 0.45f, 1, QueryTriggerInteraction.Ignore) && !stone.collider.CompareTag("Player");
                if (wall) step = Mathf.Max(stone.distance - 0.45f, 0f);
                Vector3 feet = ball.At - Vector3.up * Middle;
                Owner.WakeLine(feet, feet + ball.Way * step, rules.width + 0.1f);
                ahead.Clear();
                foreach (EnemyBody enemy in EnemyBody.All)
                {
                    if (!enemy.IsAlive || enemy.Claim != null || hit.Contains(enemy)) continue;
                    Vector3 to = enemy.transform.position - feet;
                    if (Mathf.Abs(to.y) > 1.8f) continue;
                    float along = Vector3.Dot(to, ball.Way), aside = to.x * ball.Way.z - to.z * ball.Way.x;
                    if (along < -rules.width || along > step + 0.3f || Mathf.Abs(aside) > rules.width) continue;
                    ahead.Add((along, aside, enemy));
                }
                ahead.Sort((a, b) => a.along.CompareTo(b.along));
                bool spent = false;
                foreach ((float along, float aside, EnemyBody enemy) in ahead)
                {
                    if (Left <= Kept())
                    {
                        spent = true;
                        break;
                    }
                    if (!Owner.Allow())
                    {
                        step = Mathf.Clamp(along - 0.3f, 0f, step); // остальных собьёт в следующем кадре
                        wall = false;
                        break;
                    }
                    hit.Add(enemy);
                    Vector3 side = new Vector3(ball.Way.z, 0f, -ball.Way.x) * (aside >= 0f ? 1f : -1f);
                    float power = UnityEngine.Random.Range(0.8f, 1.2f);
                    Kill(enemy, (side + ball.Way * 0.7f).normalized, rules.force.x * power, rules.force.y * power, 0f, false);
                }
                ball.At += ball.Way * step;
                ball.Flown += step;
                Vector3 below = ball.At - Vector3.up * Middle, floor = Owner.Foot(below + Vector3.up * 0.6f, below);
                if (Mathf.Abs(floor.y - below.y) < 1.5f) ball.At.y = Mathf.MoveTowards(ball.At.y, floor.y + Middle, 9f * dt);
                // Летит головой вперёд и крутится вокруг своей оси.
                Quaternion turn = Quaternion.AngleAxis(ball.Flown * 150f, ball.Way) * Quaternion.LookRotation(Vector3.down, ball.Way);
                ball.Body.Carry(ball.At - ball.Way * (Middle * ball.Body.transform.localScale.y), turn);
                Show(ball);
                return !spent && !wall && ball.Flown < rules.reach - 0.01f;
            }

            private void Show(Ball ball)
            {
                Vector3 head = ball.At + ball.Way * 1.05f, side = Vector3.Cross(Vector3.up, ball.Way);
                float tail = Mathf.Min(rules.tail, ball.Flown + 0.5f);
                for (int i = 0; i < 5; i++)
                {
                    float turn = i * 1.2566f + ball.Flown * 0.9f;
                    Vector3 aside = (side * Mathf.Cos(turn) + Vector3.up * Mathf.Sin(turn)) * 0.62f;
                    Owner.View.Streak(rules.color, head + aside * 1.5f - ball.Way * (tail * (0.65f + 0.35f * (i % 2))), head + aside - ball.Way * 0.5f, 0.17f);
                }
            }

            /// <summary>Конец полёта: ядро гибнет и катится дальше само.</summary>
            private void Drop(Ball ball, bool dies)
            {
                EnemyBody body = ball.Body;
                if (!Holds(ball)) return;
                body.Claim = null;
                body.KeepsWhole = false;
                if (!dies)
                {
                    if (flying) body.transform.rotation = Quaternion.LookRotation(-ball.Way);
                    return;
                }
                body.transform.SetPositionAndRotation(ball.At - Vector3.up * (Middle * 0.6f), Quaternion.LookRotation(-ball.Way));
                if (body.IsAlive && Left > 0) Kill(body, ball.Way, 6f, 5f, 0f, false);
                else body.TakeHit(ball.Way, 0, 6f, 5f, 0f);
                Owner.View.Star(rules.color, ball.At, 1.1f, 9, 0.14f);
                DustFx.Ring(ball.At - Vector3.up * Middle, ball.Way * 2f, 1.2f);
            }

            public override void End()
            {
                foreach (Ball ball in balls) Drop(ball, false);
                balls.Clear();
            }
        }
    }
}
