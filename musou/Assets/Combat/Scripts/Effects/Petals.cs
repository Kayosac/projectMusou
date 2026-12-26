using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Сюрикены (в диздоке это «Лепестки», класс зовётся по-старому, чтобы не потерять числа в префабе): каждое нажатие добавляет их столько, сколько на карточке. Кружат вокруг героини, один срезает одного врага и пропадает.
    /// Разом не больше most. Кнопку не жали idle секунд — её сюрикены разлетелись.
    /// Рисует их GunFx: Shurikens. Вид нейтральный нарочно: эффект общий для всех персонажей.
    /// </summary>
    [Serializable]
    public sealed class Petals : Effect
    {
        [Tooltip("На таком расстоянии от неё, м")] public float orbit = 2.5f;
        [Tooltip("Оборотов в секунду")] public float turns = 1f;
        [Tooltip("Одновременно не больше стольких")] public int most = 60;
        [Tooltip("Столько секунд не жала кнопку, и разлетелись")] public float idle = 4f;
        [Tooltip("На столько от своего пути достаёт, м")] public float touch = 0.6f;
        [Tooltip("За сколько секунд новые вылетают на кольцо")] public float rise = 0.3f;
        [Tooltip("Срезанного отталкивает и подбрасывает, м/с")] public Vector2 force = new Vector2(6f, 4f);

        [Header("Вид")]
        [Tooltip("Поперечник сюрикена, м: пока их мало и когда их полсотни")] public Vector2 wide = new Vector2(0.4f, 0.3f);
        [Tooltip("Оборотов вокруг своей оси в секунду")] public float spin = 2.4f;
        [Tooltip("Сколько секунд пути видно в белом следе: пока их мало и когда их полсотни")] public Vector2 trail = new Vector2(0.15f, 0.07f);

        public override string Name => "Сюрикены";
        public override UseGlow Glow => UseGlow.Steel;
        public override string Line => "Кружат вокруг и режут всех рядом";

        [NonSerialized] private List<Wreath> all;
        [NonSerialized] private int given;
        [NonSerialized] private List<Vector4> steps; // где стояла героиня в последние мгновения: xyz и время. След идёт по настоящему пути, и на бегу тоже
        [NonSerialized] private Vector3[] path;

        private List<Wreath> All => all ??= new List<Wreath>();

        internal override Run Make(PlayerEffects owner, Press press, int count) => new Wreath(this, owner, press, count);

        private void Remember(float now, Vector3 feet)
        {
            steps ??= new List<Vector4>();
            if (steps.Count > 0 && steps[steps.Count - 1].w >= now) return;
            steps.Add(new Vector4(feet.x, feet.y, feet.z, now));
            while (steps.Count > 2 && steps[1].w < now - 0.4f) steps.RemoveAt(0);
        }

        private Vector3 Feet(float when)
        {
            for (int i = steps.Count - 1; i > 0; i--)
                if (steps[i - 1].w <= when) return Vector3.Lerp(steps[i - 1], steps[i], Mathf.InverseLerp(steps[i - 1].w, steps[i].w, when));
            return steps[0];
        }

        private struct Petal
        {
            public float Angle, High, Far, Seed;
        }

        private sealed class Wreath : Run
        {
            private readonly Petals rules;
            private readonly List<Petal> petals = new List<Petal>();
            private const float Away = 0.4f; // за столько секунд сорвавшиеся гаснут
            private readonly List<Petal> loose = new List<Petal>();
            private float quiet, age, gone, let;
            private Vector3 letFeet;

            public Wreath(Petals rules, PlayerEffects owner, Press press, int count) : base(owner, press, count) => this.rules = rules;

            public override bool Handed => true;

            public override void Begin()
            {
                int spare = rules.most;
                foreach (Wreath other in rules.All)
                {
                    spare -= other.petals.Count;
                    if (other.Press.Key == Press.Key) other.quiet = 0f; // снова нажала ту же кнопку
                }
                // Мест не хватает: самые старые уступают.
                for (int i = 0; i < rules.All.Count && spare < Left; i++)
                {
                    int gives = Mathf.Min(Left - spare, rules.All[i].petals.Count);
                    rules.All[i].petals.RemoveRange(0, gives);
                    spare += gives;
                }
                for (int i = 0; i < Left && i < rules.most; i++)
                    petals.Add(new Petal { Angle = rules.given++ * 137.508f % 360f, High = rules.given % 2 == 0 ? 1.28f : 1.6f, Far = rules.given % 2 == 0 ? 0.08f : -0.08f, Seed = UnityEngine.Random.value });
                rules.All.Add(this);
            }

            public override bool Step(float dt)
            {
                quiet += dt;
                age += dt;
                Vector3 feet = Owner.transform.position;
                float turn = Owner.Clock * 360f * rules.turns;
                rules.Remember(Owner.Clock, feet);
                int many = 0;
                foreach (Wreath other in rules.All) many += other.petals.Count;
                float crowd = Mathf.InverseLerp(10f, 50f, many); // полсотни больших с длинными следами слились бы в сплошное кольцо
                if (quiet >= rules.idle)
                {
                    if (petals.Count > 0)
                    {
                        let = Owner.Clock;
                        letFeet = feet;
                    }
                    loose.AddRange(petals);
                    petals.Clear();
                }
                if (loose.Count > 0)
                {
                    // Срываются с кольца по прямой, туда, куда летели, и тают.
                    gone += dt / Away;
                    foreach (Petal petal in loose) Show(petal, true, 1f - gone, 0f);
                    if (gone >= 1f) loose.Clear();
                }
                if (petals.Count == 0) return loose.Count > 0;
                // Раскручиваются из-под рук наружу. Режут, когда уже на кольце.
                if (Grown(age) >= 0.98f) Cut(feet, turn);
                foreach (Petal petal in petals) Show(petal, false, 0.4f + 0.6f * Grown(age), crowd);
                return petals.Count > 0 || loose.Count > 0;
            }

            private float Grown(float old)
            {
                float left = 1f - Mathf.Clamp01(old / Mathf.Max(rules.rise, 0.01f));
                return 1f - left * left;
            }

            /// <summary>Где он был столько секунд назад.</summary>
            private Vector3 Where(in Petal petal, bool free, float back)
            {
                if (free)
                {
                    float flown = gone - back / Away;
                    if (flown <= 0f) return Place(petal, letFeet, (let + flown * Away) * 360f * rules.turns, out _);
                    Vector3 from = Place(petal, letFeet, let * 360f * rules.turns, out Vector3 along);
                    return from + along * (rules.orbit * rules.turns * 6.283f * Away * flown * (1.4f - 0.4f * flown));
                }
                float when = Owner.Clock - back, grown = Grown(Mathf.Max(age - back, 0f));
                Vector3 feet = rules.Feet(when);
                return Vector3.Lerp(feet + Vector3.up * 1.1f, Place(petal, feet, when * 360f * rules.turns - 140f * (1f - grown), out _), Mathf.Lerp(0.3f, 1f, grown));
            }

            /// <summary>Крутится вокруг оси, повёрнутой к камере: плашмя его видно только ребром, а так всегда читается звезда.</summary>
            private void Show(in Petal petal, bool free, float share, float crowd)
            {
                Vector3[] path = rules.path ??= new Vector3[Shurikens.Points];
                float tail = Mathf.Lerp(rules.trail.x, rules.trail.y, crowd);
                for (int i = 0; i < path.Length; i++) path[i] = Where(petal, free, tail * i / (path.Length - 1));
                Camera eye = Camera.main;
                Vector3 look = eye != null ? (eye.transform.position - path[0]).normalized : Vector3.back;
                Vector3 axis = (look * 0.85f + Vector3.up * 0.5f + new Vector3(Mathf.Sin(petal.Seed * 40f), 0f, Mathf.Cos(petal.Seed * 40f)) * 0.18f).normalized;
                float size = Mathf.Lerp(rules.wide.x, rules.wide.y, crowd) * share;
                GunFx.Shuriken(path, axis, (Owner.Clock * rules.spin + petal.Seed) * -6.283f, size * 0.5f, size * 0.24f);
            }

            private Vector3 Place(in Petal petal, Vector3 feet, float turn, out Vector3 along)
            {
                float angle = (petal.Angle + turn) * Mathf.Deg2Rad;
                var out_ = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                along = new Vector3(out_.z, 0f, -out_.x);
                return feet + out_ * (rules.orbit + petal.Far) + Vector3.up * (petal.High + 0.05f * Mathf.Sin(turn * 0.03f + petal.Angle));
            }

            private void Cut(Vector3 feet, float turn)
            {
                float slack = Mathf.Rad2Deg * rules.touch / rules.orbit;
                for (int i = EnemyBody.All.Count - 1; i >= 0 && petals.Count > 0; i--)
                {
                    EnemyBody enemy = EnemyBody.All[i];
                    Vector3 to = enemy.transform.position - feet;
                    float far = to.x * to.x + to.z * to.z, near = rules.orbit - rules.touch - 0.3f, edge = rules.orbit + rules.touch + 0.3f;
                    if (far < near * near || far > edge * edge || Mathf.Abs(to.y) > 1.9f || !enemy.IsAlive || enemy.Claim != null) continue;
                    float angle = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                    int found = petals.FindIndex(p => Mathf.Abs(Mathf.DeltaAngle(p.Angle + turn, angle)) < slack);
                    if (found < 0) continue;
                    if (!Owner.Allow()) return;
                    Vector3 way = to.normalized, chest = Chest(enemy);
                    way.y = 0f;
                    petals.RemoveAt(found);
                    Kill(enemy, (way + new Vector3(way.z, 0f, -way.x)).normalized, rules.force.x, rules.force.y, 0f, false);
                    if (!enemy.IsAlive) EnemyPieces.Cut(enemy, KatanaFlight.Move, 0, way, rules.force.x, rules.force.y, 0f);
                    GunFx.Slice(chest, new Vector3(way.z, 0f, -way.x));
                }
            }

            public override void End()
            {
                petals.Clear();
                loose.Clear();
                rules.All.Remove(this);
                if (rules.All.Count == 0) rules.steps?.Clear(); // другой кусок, новая вылазка: след не тянется через всю карту
            }
        }
    }
}
