using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Ядро: задетый улетает по прямой, как из пушки, и сносит всех на пути, пока не кончится число. Сбитые гибнут и разлетаются в стороны,
    /// само ядро гибнет в конце. Удар его не разрубает, даже если убил: он снаряд.
    /// Вторая карточка, «Канонада», прибавляет ядер: на ЛКМ, ПКМ и Shift они летят веером, на Пробеле во все стороны.
    /// </summary>
    [Serializable]
    public sealed class Cannonball : Effect
    {
        [Tooltip("Не дальше этого, м")] public float reach = 15f;
        [Tooltip("м/с")] public float speed = 25f;
        [Tooltip("Кого задевает: столько от середины его пути, м")] public float width = 1f;
        [Tooltip("Сколько ядер сразу на ЛКМ и ПКМ: без «Канонады» и на каждом её уровне. Число врагов у них общее")] public int[] few = { 1, 2, 3, 4, 5, 6 };
        [Tooltip("То же на Shift и на Пробеле")] public int[] wide = { 3, 5, 7, 9, 11, 13 };
        [Tooltip("Веер: угол между соседними ядрами, градусы")] public float fan = 18f;
        [Tooltip("Сбитых отбрасывает и подбрасывает, м/с")] public Vector2 force = new Vector2(13f, 7f);

        [Header("Вид")]
        public Color color = new Color(1.9f, 1.85f, 1.75f);
        [Tooltip("Длина хвоста, м")] public float tail = 4.5f;

        public override string Name => "Ядро";
        public override UseGlow Glow => UseGlow.Steel;
        public override string Line => "Задетый сносит всех на пути";

        public override Extra Extra => cannonade ??= new Cannonade(this);

        [NonSerialized] private Cannonade cannonade;
        [NonSerialized] private Material coat;
        [NonSerialized] private Vector4[] path;

        private Material Coat
        {
            get
            {
                if (coat != null) return coat;
                coat = GunFx.HotBody(color);
                if (coat == null)
                {
                    coat = new Material(Shader.Find("Musou/HD Unlit")) { hideFlags = HideFlags.DontSave };
                    coat.SetColor("_UnlitColor", color);
                }
                coat.name = "Ядро";
                return coat;
            }
        }

        /// <summary>Сколько ядер за нажатие.</summary>
        private sealed class Cannonade : Extra
        {
            private readonly Cannonball rules;

            public Cannonade(Cannonball rules) => this.rules = rules;

            public override string Name => "Канонада";
            public override string Line => "Больше ядер за раз";

            public override int Many(PressKey key, int level)
            {
                int[] row = key == PressKey.Attack || key == PressKey.Shot ? rules.few : rules.wide;
                return row[Mathf.Clamp(level, 0, row.Length - 1)];
            }

            public override string Word(int many)
            {
                int tens = many % 100, ones = many % 10;
                return tens > 10 && tens < 20 || ones == 0 || ones > 4 ? "ядер" : ones == 1 ? "ядро" : "ядра";
            }
        }

        internal override Run Make(PlayerEffects owner, Press press, int count) => new Volley(this, owner, press, count);

        private sealed class Ball
        {
            public EnemyBody Body;
            public Vector3 At, Way; // середина тела
            public float Flown;
        }

        private sealed class Volley : Run
        {
            private const float Look = 3f, LookMore = 4.5f; // не дальше этого ищет, кому стать ядром; и остальным, когда их много
            private const float Middle = 0.95f, Hop = 1.1f; // середина тела над ступнями; такую ступень перелетает

            private readonly Cannonball rules;
            private readonly List<Ball> balls = new List<Ball>();
            private readonly List<(float along, float aside, EnemyBody enemy)> ahead = new List<(float, float, EnemyBody)>();
            private readonly HashSet<EnemyBody> hit = new HashSet<EnemyBody>(); // крупный остаётся на месте: дважды одного не бьём
            private bool flying;
            private int knocked, lamps;

            public Volley(Cannonball rules, PlayerEffects owner, Press press, int count) : base(owner, press, count) => this.rules = rules;

            public override void Hold()
            {
                if (Press.IsStrip)
                {
                    // Ёлочкой: первые с пути расходятся шире всех, последнее летит прямо.
                    for (int i = 0; i < Many; i++)
                    {
                        int far = Many - 1 - i, side = far % 2 == 0 ? 1 : -1;
                        Vector3 way = Fan(side * ((far + 1) / 2));
                        Take(Owner.Nearest(Press.Spot(i, Many) + way * 0.8f, Look, null, Pick.Standing | Pick.Warm), way);
                    }
                    return;
                }
                if (Press.IsWide)
                {
                    for (int i = 0; i < Many; i++) Take(Owner.Nearest(Press.Spot(i, Many), Look, null, Pick.Standing | Pick.Warm), Press.Out(i, Many));
                    return;
                }
                EnemyBody first = Press.First;
                Take(first != null && first.Claim == null && !first.IsBig && !first.IsIced ? first : Owner.Nearest(Press.At, Look, null, Pick.Standing | Pick.Warm), Press.Way);
                for (int i = 1; i < Many; i++) Take(Owner.Nearest(Press.At + Press.Way, LookMore, null, Pick.Standing | Pick.Warm), Press.Way);
                Spread();
            }

            private Vector3 Fan(float place) => Quaternion.AngleAxis(rules.fan * place, Vector3.up) * Press.Way;

            /// <summary>Разводит ядра веером вокруг удара: кто стоял левее, тот левее и летит, поэтому они не перекрещиваются.</summary>
            private void Spread()
            {
                Vector3 right = Vector3.Cross(Vector3.up, Press.Way);
                balls.Sort((a, b) => Vector3.Dot(a.Body.transform.position, right).CompareTo(Vector3.Dot(b.Body.transform.position, right)));
                for (int i = 0; i < balls.Count; i++) balls[i].Way = Fan(i - (balls.Count - 1) * 0.5f);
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
                if (!Press.IsWide) Spread(); // воронка могла их перетасовать
                foreach (Ball ball in balls)
                {
                    Vector3 feet = ball.Body.transform.position;
                    ball.At = feet + Vector3.up * Middle;
                    ball.Body.Coat(rules.Coat);
                    GunFx.Crash(ball.At, -ball.Way, 0.5f);
                    DustFx.Ring(feet, ball.Way * 3f, balls.Count > 2 ? 0.45f : 0.7f); // пыль не должна закрывать само ядро
                }
                flying = balls.Count > 0;
            }

            public override bool Step(float dt)
            {
                if (!flying) return false;
                lamps = 0;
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
                if (wall && !Physics.Raycast(ball.At + Vector3.up * Hop, ball.Way, step + 1f, 1, QueryTriggerInteraction.Ignore))
                {
                    ball.At.y += Hop; // не стена, а плита: перелетает
                    wall = false;
                }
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
                    GunFx.Knock(ball.At + ball.Way * along + side * 0.3f, side + ball.Way, knocked++);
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
                if (lamps++ < 4) GunFx.Beam(ball.At, 0.5f, 5f); // светят первые четыре: у Канонады остальные рядом
                // Хвост кометы: толстый в середине, по бокам две тонкие нитки. Пока не разогналось, хвоста нет.
                float tail = Mathf.Min(rules.tail, ball.Flown);
                if (tail < 0.6f) return;
                Vector3 side = Vector3.Cross(Vector3.up, ball.Way);
                Vector4[] path = rules.path ??= new Vector4[Shurikens.Points];
                for (int line = 0; line < 3; line++)
                {
                    for (int i = 0; i < path.Length; i++)
                    {
                        float share = i / (path.Length - 1f), run = tail * Mathf.Pow(share, 1.6f), back = 0.35f + run; // у тела точки чаще: нос хвоста круглый
                        Vector3 at = ball.At - ball.Way * back;
                        float wide = 0.55f * Mathf.Sqrt(Mathf.Clamp01(run / 0.6f));
                        if (line > 0)
                        {
                            at += side * (line == 1 ? 0.5f : -0.5f) + Vector3.up * (line == 1 ? 0.22f : -0.12f);
                            wide = 0.07f * Mathf.SmoothStep(0f, 1f, run / 0.5f);
                        }
                        path[i] = new Vector4(at.x, at.y, at.z, wide);
                    }
                    GunFx.Tail(path);
                }
            }

            /// <summary>Конец полёта: ядро гибнет и катится дальше само.</summary>
            private void Drop(Ball ball, bool dies)
            {
                EnemyBody body = ball.Body;
                if (!Holds(ball)) return;
                body.Claim = null;
                body.KeepsWhole = false;
                body.Coat(null);
                if (!dies)
                {
                    if (flying) body.transform.rotation = Quaternion.LookRotation(-ball.Way);
                    return;
                }
                body.transform.SetPositionAndRotation(ball.At - Vector3.up * (Middle * 0.6f), Quaternion.LookRotation(-ball.Way));
                if (body.IsAlive && Left > 0) Kill(body, ball.Way, 6f, 5f, 0f, false);
                else body.TakeHit(ball.Way, 0, 6f, 5f, 0f);
                GunFx.Crash(ball.At, ball.Way, 0.8f);
                DustFx.Ring(ball.At - Vector3.up * Middle, ball.Way * 2f, 0.7f);
            }

            public override void End()
            {
                foreach (Ball ball in balls) Drop(ball, false);
                balls.Clear();
            }
        }
    }
}
