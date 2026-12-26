using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Шипы: кнопка им не нужна. Раз в несколько секунд из всех луж крови вокруг героини бьют шипы, и лужи уходят в них без остатка. Рисует их GunFx: BloodThorns.
    /// Гибнут те, кто в этот миг стоит в крови, начиная с ближних к ней, пока не кончится число. Насаженные висят и только потом падают.
    /// Своих луж не рисует: кровь настоящая, из карты BloodMap. В лужах никого — ждёт, пока кто-нибудь наступит.
    /// </summary>
    [Serializable]
    public sealed class Spikes : Passive
    {
        [Tooltip("Раз в столько секунд")] public float every = 4f;
        [Tooltip("Из луж не дальше этого от неё, м")] public float reach = 8f;
        [Tooltip("За сколько секунд лужи уходят в шипы")] public float drink = 0.3f;
        [Tooltip("Сколько секунд насаженные висят")] public float hang = 1f;

        [Header("Вид")]
        [Tooltip("Сколько пучков шипов бьёт из луж, кроме тех, что под врагами")] public int bare = 34;
        [Tooltip("Рост самого высокого пустого шипа, м. Под врагом шип такой, чтобы пройти сквозь грудь")] public float tall = 1.5f;

        public override string Name => "Шипы";
        public override bool CountsEnemies => true;
        public override string Line => $"Раз в {every:0.#} с бьют из луж крови";

        [NonSerialized] private List<Burst> bursts;
        [NonSerialized] private float wait;
        [NonSerialized] private bool ready; // первый раз после того, как взяли, ждёт полный срок

        private static readonly Func<Vector3, bool> InBlood = at => BloodFx.WetAt(at) >= BloodMap.Pool;

        internal override void Step(PlayerEffects owner, int count, float dt)
        {
            bursts ??= new List<Burst>();
            GunFx.Thorns();
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                Burst burst = bursts[i];
                if (burst.Step(dt)) continue;
                burst.End();
                bursts.RemoveAt(i);
                owner.Report(this, burst.Taken);
            }
            if (count <= 0)
            {
                ready = false;
                return;
            }
            if (!ready) wait = every;
            ready = true;
            wait -= dt;
            if (wait > 0f) return;
            Vector3 hers = owner.transform.position, here = owner.Foot(hers + Vector3.up * 0.3f, hers);
            if (owner.Nearest(here, reach, null, Pick.Any, 0f, InBlood) == null)
            {
                wait = 0.1f; // сухо или в крови никто не стоит
                return;
            }
            wait = every;
            var next = new Burst(this, owner, here, count);
            next.Step(0f); // кого искали, того и разбудили: бить в этом же кадре
            bursts.Add(next);
        }

        internal override void Clear()
        {
            ready = false;
            if (bursts == null) return;
            foreach (Burst burst in bursts) burst.End();
            bursts.Clear();
            GunFx.Thorns();
        }

        private sealed class Thorn
        {
            public Vector3 Foot, Way, Bend; // Foot привязан к куску
            public float Tall, Wide, Late, Seed;
            public bool Fine;
            public Thorn Stem; // побег: растёт из этого шипа
            public float From; // на какой доле его длины
        }

        private sealed class Stake
        {
            public EnemyBody Body;
            public Vector3 Foot; // привязан к куску
            public Quaternion Turn;
            public Transform Belly;  // этим местом он сидит на шипе
            public Vector3 Held, From, To; // где живот относительно ступней; где он был до удара и где окажется, от корня шипа
        }

        private sealed class Burst
        {
            private const float Rise = 0.075f, Melt = 0.42f; // за сколько секунд вырастает и осыпается

            private readonly Spikes rules;
            private readonly PlayerEffects owner;
            private readonly Vector3 middle; // привязан к куску
            private readonly List<Thorn> thorns = new List<Thorn>();
            private readonly List<Stake> stakes = new List<Stake>();
            private readonly HashSet<EnemyBody> hit = new HashSet<EnemyBody>();
            private float clock;
            private int left, frames;
            private bool done;

            public int Taken { get; private set; }

            public Burst(Spikes rules, PlayerEffects owner, Vector3 at, int count)
            {
                this.rules = rules;
                this.owner = owner;
                left = count;
                middle = owner.Pin(at);
                GunFx.Gush(at, rules.reach);
                // Шипы торчат по всем лужам, а не только там, где кого-то достали. Под самой героиней пусто: они бьют из крови, но её не трогают.
                var pools = new List<Vector3>();
                var taken = new List<Vector3>();
                BloodFx.Pools(at, rules.reach, pools);
                for (int i = 0; i < pools.Count && taken.Count < rules.bare; i++)
                {
                    int other = UnityEngine.Random.Range(i, pools.Count);
                    (pools[i], pools[other]) = (pools[other], pools[i]);
                    Vector2 off = UnityEngine.Random.insideUnitCircle * 0.3f;
                    var spot = new Vector3(pools[i].x + off.x, at.y, pools[i].z + off.y);
                    if ((spot - at).sqrMagnitude < 1.7f || taken.Exists(t => (t - spot).sqrMagnitude < 0.8f)) continue;
                    taken.Add(spot);
                    Vector3 floor = owner.Foot(spot + Vector3.up * 1.2f, spot);
                    if (Mathf.Abs(floor.y - at.y) < 1.6f) Bush(floor, spot - at);
                }
            }

            /// <summary>Пучок из одного места: высокий шип и пара низких вокруг. Все клонятся прочь от героини, как корона, а волна идёт от неё.</summary>
            private void Bush(Vector3 floor, Vector3 from)
            {
                from.y = 0f;
                float far = from.magnitude, late = Mathf.Max(far - 1.5f, 0f) * 0.012f;
                Vector3 away = from / Mathf.Max(far, 0.1f);
                float high = rules.tall * UnityEngine.Random.Range(0.5f, 1f);
                Grow(floor, away * UnityEngine.Random.Range(0.2f, 0.5f) + Wild(0.14f), high, 0.055f + 0.05f * high, late, 0.2f, high > 0.95f);
                int more = UnityEngine.Random.Range(1, 4);
                float first = UnityEngine.Random.Range(0f, 360f);
                for (int i = 0; i < more; i++)
                {
                    Vector3 out_ = Quaternion.Euler(0f, first + i * 360f / more + UnityEngine.Random.Range(-30f, 30f), 0f) * Vector3.forward;
                    float low = high * UnityEngine.Random.Range(0.28f, 0.55f);
                    Grow(floor + out_ * UnityEngine.Random.Range(0.09f, 0.2f), out_ * UnityEngine.Random.Range(0.35f, 0.7f) + away * 0.3f, low, 0.035f + 0.05f * low, late + UnityEngine.Random.Range(0.01f, 0.045f), 0.25f, false);
                }
            }

            private Thorn Grow(Vector3 floor, Vector3 lean, float tall, float wide, float late, float bend, bool fine)
            {
                var thorn = new Thorn
                {
                    Foot = owner.Pin(floor), Way = (lean + Vector3.up).normalized, Bend = Vector3.up * (bend * 0.6f) + Wild(bend), Tall = tall, Wide = wide, Late = late, Seed = UnityEngine.Random.value, Fine = fine,
                };
                thorns.Add(thorn);
                return thorn;
            }

            private static Vector3 Wild(float much)
            {
                Vector2 off = UnityEngine.Random.insideUnitCircle * much;
                return new Vector3(off.x, 0f, off.y);
            }

            /// <summary>Насколько вырос: выстреливает, проскакивает и встаёт.</summary>
            private static float Up(float age)
            {
                if (age <= 0f) return 0f;
                float t = Mathf.Min(age / Rise, 1f), back = Mathf.Max(age - Rise, 0f);
                return t < 1f ? 1.1f * (1f - (1f - t) * (1f - t)) : 1f + 0.1f * Mathf.Exp(-back * 20f) * Mathf.Cos(back * 48f);
            }

            /// <summary>Кадр. false — осыпались.</summary>
            public bool Step(float dt)
            {
                clock += dt;
                frames++;
                Vector3 at = owner.Unpin(middle);
                while (!done)
                {
                    if (left > 0 && (clock < 0.15f || frames < 7)) // бьют разом: кто наступил позже, тому повезло
                    {
                        if (!owner.Allow()) break;
                        EnemyBody next = owner.Nearest(at, rules.reach, hit, Pick.Any, 0f, InBlood);
                        if (next != null)
                        {
                            Impale(next);
                            continue;
                        }
                    }
                    done = true;
                    BloodFx.Drink(at, rules.reach, rules.drink);
                }
                float melt = Mathf.Clamp01((clock - rules.hang) / Melt);
                foreach (Thorn thorn in thorns)
                {
                    float age = clock + 0.03f - thorn.Late, up = Up(age), heat = Mathf.Exp(-Mathf.Max(age, 0f) * 6f);
                    Vector3 foot;
                    float gone = melt;
                    if (thorn.Stem != null)
                    {
                        // Побег сидит на изогнутой оси своего шипа, счёт тот же, что в шейдере.
                        Thorn stem = thorn.Stem;
                        float h = thorn.From * stem.Tall * Up(clock + 0.03f - stem.Late);
                        foot = owner.Unpin(stem.Foot) + stem.Way * h + stem.Bend * (h * thorn.From);
                        gone = Mathf.Min(melt * 3f, 1f);
                    }
                    else foot = owner.Unpin(thorn.Foot);
                    GunFx.Thorn(foot, thorn.Way, thorn.Bend, thorn.Tall, thorn.Wide, up, gone, heat, foot.y, thorn.Seed, thorn.Stem != null, thorn.Fine);
                }
                for (int i = stakes.Count - 1; i >= 0; i--)
                {
                    Stake stake = stakes[i];
                    if (stake.Body != null && stake.Body.Claim == this)
                    {
                        if (clock < rules.hang)
                        {
                            // Поза у него живая, поэтому ведём за живот: он всегда остаётся на шипе. Тяжёлый, понемногу сползает.
                            stake.Held = Vector3.Lerp(stake.Held, Belly(stake), 1f - Mathf.Exp(-14f * dt));
                            Vector3 on = Vector3.LerpUnclamped(stake.From, stake.To * (1f - 0.09f * Mathf.SmoothStep(0f, 1f, clock / rules.hang)), Up(clock + 0.03f));
                            stake.Body.Carry(owner.Unpin(stake.Foot) + on - stake.Turn * stake.Held, stake.Turn);
                            continue;
                        }
                        Release(stake);
                    }
                    stakes.RemoveAt(i);
                }
                return melt < 1f;
            }

            private void Impale(EnemyBody enemy)
            {
                hit.Add(enemy);
                left--;
                Taken++;
                Vector3 feet = enemy.transform.position;
                float size = enemy.transform.localScale.y;
                owner.Hurt(enemy, -enemy.transform.forward, 0f, 0f, 0f, false);
                if (enemy.IsAlive || enemy.IsGone || enemy.Claim != null) return; // крупный устоял, ледяной раскололся
                Vector3 floor = owner.Foot(feet + Vector3.up * 0.3f, feet) + Vector3.up * 0.03f; // кто ещё падает с неба, того достаёт с пола
                float above = Mathf.Max(feet.y - floor.y, 0f);
                enemy.Claim = this;
                enemy.KeepsWhole = true;
                // Навзничь его кладёт сам клип полёта, поэтому поворот здесь небольшой: иначе висит вверх ногами. Шип проходит сквозь живот и торчит над ним.
                // У самой камеры поднимает невысоко, а между камерой и героиней совсем низко: закрывать её нельзя.
                bool bars = Bars(floor, owner.transform.position);
                Quaternion turn = Quaternion.Euler(0f, enemy.transform.eulerAngles.y, 0f) * Quaternion.Euler(UnityEngine.Random.Range(-14f, 10f), 0f, UnityEngine.Random.Range(-14f, 14f));
                Vector3 away = floor - owner.Unpin(middle);
                away.y = 0f;
                Camera eye = Camera.main;
                float near = eye != null ? Mathf.InverseLerp(3f, 7f, Vector3.Distance(eye.transform.position, floor)) : 1f, high = (bars ? 0.42f : Mathf.Lerp(0.95f, UnityEngine.Random.Range(1.5f, 1.85f), near)) * size;
                high = Mathf.Max(high, Mathf.Min(above + size, 3.6f));
                Thorn thorn = Grow(floor, away.normalized * UnityEngine.Random.Range(0.1f, 0.3f) + Wild(0.12f), high + (bars ? 0.4f : UnityEngine.Random.Range(0.6f, 0.9f)) * size, 0.115f * size, 0f, 0f, true);
                for (int i = 0; i < 3; i++)
                {
                    Vector3 out_ = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
                    Thorn twig = Grow(floor, thorn.Way * 0.6f + out_ * 0.75f, UnityEngine.Random.Range(0.26f, 0.5f), 0.034f, 0.035f + 0.02f * i, 0.18f, false);
                    twig.Stem = thorn;
                    twig.From = UnityEngine.Random.Range(0.16f, 0.4f);
                }
                var bones = enemy.GetComponentInChildren<Animator>();
                var stake = new Stake { Body = enemy, Foot = owner.Pin(floor), Turn = turn, To = thorn.Way * high, Belly = bones != null && bones.isHuman ? bones.GetBoneTransform(HumanBodyBones.Spine) : null };
                stake.Held = Belly(stake);
                stake.From = enemy.transform.rotation * stake.Held + Vector3.up * above;
                GunFx.Pierce(floor + stake.To, thorn.Way, Taken - 1);
                stakes.Add(stake);
            }

            /// <summary>Стоит ли это место между камерой и героиней или рядом с этой линией.</summary>
            private static bool Bars(Vector3 at, Vector3 hers)
            {
                Camera eye = Camera.main;
                if (eye == null) return false;
                Vector3 from = eye.transform.position, line = hers - from, to = at - from;
                line.y = to.y = 0f;
                float along = Mathf.Clamp(Vector3.Dot(to, line) / Mathf.Max(line.sqrMagnitude, 0.01f), 0f, 1.1f);
                return (to - line * along).sqrMagnitude < 2f * 2f; // с запасом на ноги: от живота до ступни метр
            }

            /// <summary>Где у него живот, в его собственных осях, м.</summary>
            private static Vector3 Belly(Stake stake)
            {
                Transform body = stake.Body.transform;
                return stake.Belly != null ? Quaternion.Inverse(body.rotation) * (stake.Belly.position - body.position) : Vector3.up * body.localScale.y;
            }

            private static void Release(Stake stake)
            {
                stake.Body.Claim = null;
                stake.Body.KeepsWhole = false;
                stake.Body.transform.rotation = Quaternion.Euler(0f, stake.Turn.eulerAngles.y, 0f);
            }

            public void End()
            {
                foreach (Stake stake in stakes)
                    if (stake.Body != null && stake.Body.Claim == this) Release(stake);
                stakes.Clear();
            }
        }
    }
}
