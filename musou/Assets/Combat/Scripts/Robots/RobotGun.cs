using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Musou
{
    /// <summary>
    /// Пулемёт. Висит у левого плеча и сам косит очередями тех, до кого не достаёт клинок: дальних и тех, кто за спиной.
    /// Кто за спиной уже замахнулся, тот первый. На ПКМ вся очередь идёт туда, куда выстрелила героиня.
    /// </summary>
    public sealed class RobotGun : Robot
    {
        [Serializable]
        public struct Rules
        {
            [Tooltip("Где висит относительно героини, м: вправо, вверх, вперёд. Стороны по камере, а не по ней: в ударах она крутится")] public Vector3 seat;
            [Tooltip("За сколько секунд догоняет её")] public float follow;
            [Tooltip("Докуда стреляет сам, м. «Размах» удлиняет")] public float range;
            [Tooltip("Охотнее всего берёт тех, кто на таком расстоянии от героини, м")] public float likes;
            [Tooltip("Пуль в своей очереди. Урона в ней ровно на одного базового врага, сколько бы их ни было")] public int rounds;
            [Tooltip("Секунд между пулями")] public float beat;
            [Tooltip("Пуль в очереди на ПКМ")] public int volley;
            [Tooltip("За сколько секунд она вылетает")] public float volleyTime;
            [Tooltip("Урон каждой пули на ПКМ")] public int volleyDamage;
            [Tooltip("Цель упала, а очередь не кончилась: ищет следующую не дальше стольких метров от неё")] public float spill;
            [Tooltip("Отталкивает, м/с")] public float push;

            public static Rules Default => new Rules
            {
                seat = new Vector3(-1.15f, 2.05f, -0.1f), follow = 0.13f, range = 16f, likes = 8f, rounds = 6, beat = 0.055f,
                volley = 12, volleyTime = 0.45f, volleyDamage = 1, spill = 3f, push = 2.5f,
            };
        }

        private const string Look = "Robot_Gun", Wound = "Gun_Shot"; // вид выстрела в Resources/Gun и рана в книге крови
        private const float Lag = 1.7f;          // дальше этого от своего места не отстаёт, м
        private const float TurnRate = 1100f;    // °/с
        private const float Juggle = 4.5f;       // того, кто в воздухе, пуля подкидывает, как и пули героини, м/с
        private const float Behind = 110f;       // за спиной, градусы от взгляда героини
        private const int Tries = 4;             // стольких проверяет на стену, прежде чем отложить выстрел
        private const int BaseHealth = 2;        // здоровье базового врага

        private sealed class Burst
        {
            public EnemyBody Mark; // пусто, пока враг нарисованный
            public Vector3 At;     // его грудь
            public int Total, Fired, Harm;
            public float Beat, Due;
            public bool IsVolley, Sparked; // эффекты этой очереди уже пошли
        }

        private readonly List<Burst> bursts = new List<Burst>();
        private readonly Transform barrel, muzzle;
        private readonly Vector3 barrelRest;
        // Лучшие цели по очереди: место на земле, живое тело, если оно есть, и насколько хочется.
        private readonly Vector3[] spots = new Vector3[Tries];
        private readonly EnemyBody[] bodies = new EnemyBody[Tries];
        private readonly float[] scores = new float[Tries];
        private Vector3 speed, aim, hero, ahead, gaze; // три последних снимаем раз за выбор цели: врагов в нём до тысячи
        private float blade, far;
        private float rest = 0.6f, recoil, bob, sinceShot = 9f;
        private int found;

        public RobotGun(PlayerRobots owner, Transform body) : base(owner, RobotKind.Gun, body)
        {
            barrel = RobotShape.Find(body, RobotShape.Barrel);
            muzzle = RobotShape.Find(body, RobotShape.Muzzle);
            if (muzzle == null) muzzle = body;
            if (barrel != null) barrelRest = barrel.localPosition;
            aim = owner.Ahead;
        }

        private Rules R => Owner.Gun;

        public override void Tick(float dt, bool fights)
        {
            Fly(dt);
            rest -= dt;
            sinceShot += dt;
            if (!fights) bursts.Clear();
            if (fights && bursts.Count == 0 && rest <= 0f)
            {
                if (!Pick(out EnemyBody mark, out Vector3 at)) rest = 0.15f; // некого: оглядится чуть позже
                else
                {
                    rest = Mathf.Max(rest, -0.1f) + Every;
                    int rounds = Mathf.Max(R.rounds, 1);
                    // Успевает довернуться, а на высокой прокачке не наезжает на следующую очередь.
                    bursts.Add(new Burst { Mark = mark, At = at, Total = rounds, Harm = BaseHealth, Beat = Mathf.Min(R.beat, Every * 0.7f / rounds), Due = 0.1f });
                }
            }
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                Burst burst = bursts[i];
                if (Holds(burst.Mark, burst.At)) burst.At = Chest(burst.Mark);
                else burst.Mark = null;
                burst.Due -= dt;
                while (burst.Fired < burst.Total && burst.Due <= 0f)
                {
                    burst.Due += burst.Beat;
                    Shoot(burst);
                }
                if (burst.Fired >= burst.Total) bursts.RemoveAt(i);
            }
            Turn(dt);
        }

        public override void Volley(EnemyBody mark, Vector3 at)
        {
            int rounds = Mathf.Max(R.volley, 1);
            var burst = new Burst { Mark = mark, At = at, Total = rounds, Harm = rounds * R.volleyDamage, Beat = R.volleyTime / rounds, Due = 0.03f, IsVolley = true };
            bursts.Add(burst);
            aim = at - Body.position;
        }

        // ───────── Полёт ─────────

        private void Fly(float dt)
        {
            bob += dt;
            Vector3 head = Owner.Feet + Vector3.up * 1.5f, seat = Owner.Feet + Owner.View * R.seat + Vector3.up * (0.07f * Mathf.Sin(bob * 2.3f));
            // Стена рядом: жмётся к героине, а не прячется в камне.
            Vector3 to = seat - head;
            if (Physics.Raycast(head, to.normalized, out RaycastHit wall, to.magnitude + 0.3f, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player"))
                seat = head + to.normalized * Mathf.Max(wall.distance - 0.3f, 0.2f);
            Vector3 at = Vector3.SmoothDamp(Body.position, seat, ref speed, Mathf.Max(R.follow, 0.01f), Mathf.Infinity, dt);
            Vector3 off = at - seat;
            if (off.magnitude > Lag && Owner.Settled(Kind)) at = seat + off.normalized * Lag;
            Body.position = at;
        }

        private void Turn(float dt)
        {
            Burst burst = bursts.Count > 0 ? bursts[bursts.Count - 1] : null;
            if (burst != null) aim = burst.At - Body.position;
            else if (sinceShot > 0.5f) aim = Owner.View * Vector3.forward;
            if (aim.sqrMagnitude > 0.01f)
            {
                // На ходу клонится вперёд, как всё, что летит на тяге.
                Vector3 tilt = Vector3.ClampMagnitude(speed * 0.02f, 0.35f);
                Body.rotation = Quaternion.RotateTowards(Body.rotation, Quaternion.LookRotation(aim, Vector3.up + tilt), TurnRate * dt);
            }
            recoil = Mathf.MoveTowards(recoil, 0f, dt / 0.07f);
            if (barrel != null) barrel.localPosition = barrelRest + Vector3.back * (0.09f * recoil);
        }

        public override void Shift(Vector3 by)
        {
            base.Shift(by);
            foreach (Burst burst in bursts) burst.At += by;
        }

        // ───────── Выстрел ─────────

        private void Shoot(Burst burst)
        {
            // Урон размазан по очереди: первые пули трясут врага, а падает он к концу.
            int harm = burst.Harm * (burst.Fired + 1) / burst.Total - burst.Harm * burst.Fired / burst.Total;
            burst.Fired++;
            // Цель упала или ещё нарисована: берёт ближайшего к этому месту.
            if (burst.Mark == null || !burst.Mark.IsAlive) burst.Mark = Owner.Nearest(burst.At + Vector3.down * 1.2f, R.spill, false);
            if (burst.Mark != null) burst.At = Chest(burst.Mark);
            if (burst.Fired == 1) Body.rotation = Quaternion.LookRotation(burst.At - Body.position); // первая пуля уже летит точно
            Vector3 from = muzzle.position, end = burst.At + Random.insideUnitSphere * (burst.Mark != null ? 0.16f : 0.45f), way = end - from;
            GunFx.Fire(Look, muzzle, Vector3.zero, end);
            recoil = 1f;
            sinceShot = 0f;
            if (burst.Mark == null || way.sqrMagnitude < 0.01f || Owner.Walled(from, end)) return;
            way.y = 0f;
            way = way.sqrMagnitude > 0.0001f ? way.normalized : Owner.Ahead;
            Hit(burst.Mark, way, harm, R.push, burst.Mark.IsAloft ? Juggle : 0f, Wound, false, burst.IsVolley, !burst.IsVolley && !burst.Sparked);
            burst.Sparked = true;
        }

        // ───────── Кого ─────────

        /// <summary>
        /// Кого косить самому. Не трогает тех, кто в воздухе: их подкинула героиня, и они ждут её следующего удара.
        /// Дальняя толпа живёт без EnemyBody, поэтому смотрим и на неё.
        /// </summary>
        private bool Pick(out EnemyBody mark, out Vector3 at)
        {
            mark = null;
            at = default;
            found = 0;
            hero = Owner.Feet;
            ahead = Owner.Ahead;
            gaze = Owner.View * Vector3.forward;
            blade = Owner.Blade;
            far = R.range;
            for (int i = 0; i < EnemyBody.All.Count; i++)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (enemy.IsAlive && enemy.IsOnFeet) Weigh(enemy.transform.position, enemy, enemy.IsSwinging);
            }
            EnemyCrowd crowd = Owner.Crowd;
            for (int i = 0; crowd != null && crowd.View != null && i < crowd.Count; i++)
                if (Owner.IsDrawn(i, out Vector3 feet)) Weigh(feet, null, false);
            for (int i = 0; i < found; i++)
            {
                mark = bodies[i];
                at = mark != null ? Chest(mark) : spots[i] + Vector3.up * 1.2f;
                if (!Owner.Walled(Body.position, at)) return true;
            }
            return false;
        }

        private void Weigh(Vector3 feet, EnemyBody enemy, bool swings)
        {
            Vector3 to = feet - hero;
            if (Mathf.Abs(to.y) > 6f) return;
            to.y = 0f;
            float distance = to.magnitude;
            if (distance > far) return;
            bool behind = Vector3.Angle(ahead, to) > Behind;
            if (distance <= blade && !behind) return; // этого она достанет сама
            // Немного случайности, чтобы очереди гуляли по толпе. Того, кто в кадре, берёт охотнее: иначе его работы не видно.
            float score = Mathf.Abs(distance - R.likes) * 0.4f + Random.value * 5f - (Vector3.Dot(gaze, to) > distance * 0.6f ? 3f : 0f);
            if (behind && swings) score -= 40f;
            int place = found < Tries ? found : Tries - 1;
            if (found == Tries && scores[place] <= score) return;
            if (found < Tries) found++;
            for (; place > 0 && scores[place - 1] > score; place--)
            {
                scores[place] = scores[place - 1];
                spots[place] = spots[place - 1];
                bodies[place] = bodies[place - 1];
            }
            scores[place] = score;
            spots[place] = feet;
            bodies[place] = enemy;
        }
    }
}
