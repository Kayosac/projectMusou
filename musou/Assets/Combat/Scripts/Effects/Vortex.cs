using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Воронка: стягивает врагов в кучу, а у переката в полосу вдоль пути. Едут по земле, не падают, потом ещё стоят оглушённые. Сама не убивает.
    /// Тянет всех, даже занятых другими эффектами: те в число не входят.
    /// </summary>
    [Serializable]
    public sealed class Vortex : Effect
    {
        [Tooltip("С какого расстояния тянет, м")] public float reach = 8f;
        [Tooltip("Сколько секунд тянет")] public float seconds = 0.5f;
        [Tooltip("Ширина кучи, м")] public float width = 2f;
        [Tooltip("Сколько секунд потом стоят оглушённые")] public float stun = 0.5f;
        [Tooltip("На сколько градусов заворачивает по дороге")] public float twist = 65f;

        [Header("Вид")]
        public Color color = new Color(0.85f, 0.22f, 1.9f);
        [Tooltip("Толщина рукавов, м")] public float arm = 0.34f;

        public override string Name => "Воронка";
        public override string Line => "Стягивает толпу в кучу";
        public override float Share => 2f;

        internal override Run Make(PlayerEffects owner, Press press, int count) => new Whirl(this, owner, press, count);

        private sealed class Rider
        {
            public EnemyBody Body;
            public Vector3 From, To;
            public float Since;
        }

        private sealed class Whirl : Run
        {
            private readonly Vortex rules;
            private readonly List<Rider> riders = new List<Rider>();
            private readonly HashSet<EnemyBody> seen = new HashSet<EnemyBody>();
            private float clock;
            private bool full;

            public Whirl(Vortex rules, PlayerEffects owner, Press press, int count) : base(owner, press, count) => this.rules = rules;

            public override void Begin()
            {
                foreach (EnemyBody enemy in EnemyBody.All)
                {
                    if (enemy.Claim == null || enemy.IsGone || enemy.IsBig) continue;
                    Vector3 to = enemy.transform.position - Press.Closest(enemy.transform.position);
                    if (Mathf.Abs(to.y) < 3f && to.sqrMagnitude < rules.reach * rules.reach) Ride(enemy);
                }
            }

            private void Ride(EnemyBody enemy)
            {
                seen.Add(enemy);
                Vector3 from = enemy.transform.position, to = Press.Closest(from);
                // Куча: каждый следующий чуть дальше от середины и по кругу, поэтому стоят плотно, но не друг в друге.
                int place = riders.Count + 1;
                float far = rules.width * 0.5f * Mathf.Min(Mathf.Sqrt(place / 18f), 1.4f), angle = place * 2.39996f;
                if (Press.Key == PressKey.Jump) far = Mathf.Max(far, 0.85f); // в середине стоит она сама
                var aside = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * far;
                if (Press.IsStrip) aside = Vector3.Cross(Vector3.up, Press.Way) * (Vector3.Dot(aside, Vector3.right) * 0.6f);
                riders.Add(new Rider { Body = enemy, From = from, To = to + aside, Since = clock });
            }

            public override bool Step(float dt)
            {
                // Ближние первыми. Кто уже стоит в куче, того тянуть незачем.
                while (!full && Left > 0 && clock < rules.seconds * 0.5f)
                {
                    if (!Owner.Allow()) break;
                    EnemyBody next = Next(rules.reach, seen, Pick.Standing, rules.width * 0.5f + 0.2f);
                    if (next == null) full = true;
                    else if (Owner.Walled(Chest(next), Press.Closest(next.transform.position) + Vector3.up)) seen.Add(next);
                    else
                    {
                        Grab();
                        Ride(next);
                    }
                }
                if (riders.Count == 0) return false;
                clock += dt;
                bool last = clock >= rules.seconds;
                foreach (Rider rider in riders)
                {
                    if (rider.Body.IsGone || !rider.Body.isActiveAndEnabled) continue;
                    float u = Mathf.Clamp01((clock - rider.Since) / Mathf.Max(rules.seconds - rider.Since, 0.05f)), gone = u * u * (3f - 2f * u);
                    Vector3 way = Quaternion.AngleAxis(Press.IsStrip ? 0f : rules.twist * gone, Vector3.up) * (rider.From - rider.To) * (1f - gone);
                    rider.Body.Pull(rider.To + way, last ? rules.stun : 0.15f);
                    if (way.sqrMagnitude < 0.3f) continue;
                    Vector3 tail = Quaternion.AngleAxis(Press.IsStrip ? 0f : -30f, Vector3.up) * way;
                    Owner.View.Streak(rules.color, Chest(rider.Body) + tail.normalized * Mathf.Min(way.magnitude, 1.8f), Chest(rider.Body), 0.16f);
                }
                Show(Mathf.Clamp01(clock / rules.seconds));
                return !last;
            }

            private void Show(float u)
            {
                int places = Press.IsStrip ? 3 : 1;
                for (int p = 0; p < places; p++)
                {
                    Vector3 at = (Press.IsStrip ? Press.Spot(p, places) : Press.At) + Vector3.up * 2.05f;
                    float wide = (Press.IsStrip ? 2.6f : 4.2f) * Mathf.Lerp(1f, 0.25f, u * u);
                    for (int i = 0; i < 4; i++)
                        Owner.View.Arc(rules.color, at, wide, i * 90f + 520f * u, 125f, rules.arm * Mathf.Lerp(0.5f, 1f, u), 0.85f);
                }
            }
        }
    }
}
