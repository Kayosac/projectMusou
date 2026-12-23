using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Кегли: на «Пуле» героиня сносит базовых врагов телом. Её это не тормозит, хитстопа нет.
    /// Считает по всему пути за кадр, поэтому на большой скорости никто не проскакивает и частота кадров ничего не меняет.
    /// </summary>
    [DefaultExecutionOrder(1)] // сразу после шага героини, до врагов и толпы
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerRam : MonoBehaviour
    {
        [SerializeField, Tooltip("Насколько близко к её центру должен оказаться враг, м")] private float reach = 0.85f;
        [SerializeField, Tooltip("Обычный удар снимает 1, у базового врага 2")] private int damage = 1;

        [Header("Разлёт")]
        [SerializeField, Tooltip("По земле, м/с")] private float push = 10f;
        [SerializeField, Tooltip("Вверх, м/с")] private float lift = 5f;
        [SerializeField, Tooltip("В сторону от линии бега, градусы: кого задела серединой и кого краем")] private Vector2 spread = new Vector2(30f, 70f);

        [Header("Карточка «Кегли»: сбитый валит следующего")]
        [SerializeField, Tooltip("Как близко должен пролететь, м")] private float chainReach = 2.6f;
        [SerializeField, Tooltip("Секунды мира: сколько летит до следующего самое меньшее и после скольких уже никого не собьёт")] private Vector2 chainTime = new Vector2(0.06f, 0.6f);

        private sealed class Link
        {
            public readonly HashSet<EnemyBody> Hit = new HashSet<EnemyBody>();
            public EnemyBody Body;
            public Vector3 Last, Way;
            public int Left;
            public float Age;
        }

        private readonly List<Link> links = new List<Link>();
        private PlayerUpgrades upgrades;
        private PlayerController player;
        private PlayerCombat combat;
        private PlayerDash dash;
        private EnemyCrowd crowd;
        private Vector3 last;

        /// <summary>Снесла врагов в этом кадре: сколько.</summary>
        public event Action<int> Hit;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            combat = GetComponent<PlayerCombat>();
            dash = GetComponent<PlayerDash>();
            upgrades = GetComponent<PlayerUpgrades>();
        }

        private void Start()
        {
            crowd = FindFirstObjectByType<EnemyCrowd>();
            last = transform.position;
        }

        private void Update()
        {
            Topple(WorldTime.DeltaTime);
            Vector3 from = last, to = transform.position;
            last = to;
            Vector3 run = player.PlanarVelocity;
            // Длинный скачок это перенос героини, а не бег.
            // «Сквозняк» на «Пуле» режет, а не сносит: телом она бы раскидала строй до щелчка.
            // «Сквозь» проходит через врага, а не сбивает его.
            if (!player.IsBullet || (combat != null && combat.IsAttacking) || (dash != null && dash.IsThrough) || run.sqrMagnitude < 1f || (to - from).sqrMagnitude > 25f) return;

            if (crowd != null) crowd.Wake(from, to, reach);
            run.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, run);
            int victims = 0;
            for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = EnemyBody.All[i];
                // Кто уже летит или лежит, второй раз не считается.
                if (!enemy.IsAlive || !enemy.IsOnFeet) continue;
                Vector3 at = enemy.transform.position, offset = at - Nearest(from, to, at);
                if (Mathf.Abs(offset.y) > 1.2f) continue;
                offset.y = 0f;
                if (offset.magnitude > reach) continue;

                float side = Vector3.Dot(at - from, right);
                float angle = Mathf.Lerp(spread.x, spread.y, Mathf.Abs(side) / reach) + UnityEngine.Random.Range(-8f, 8f);
                Vector3 way = Quaternion.AngleAxis(side < 0f ? -angle : angle, Vector3.up) * run;
                enemy.TakeHit(way, damage, push, lift, 0f, HitBy.Body);
                Chain(enemy, way);
                victims++;
            }
            if (victims > 0) Hit?.Invoke(victims);
        }

        /// <summary>Сбитый телом полетел: собьёт того, на кого налетит, тот следующего, и так сколько даёт карточка.</summary>
        private void Chain(EnemyBody enemy, Vector3 way)
        {
            int count = upgrades != null ? upgrades.Chain : 0;
            if (count <= 0) return;
            var link = new Link { Body = enemy, Last = enemy.transform.position, Way = way, Left = count };
            link.Hit.Add(enemy);
            links.Add(link);
            if (crowd != null) crowd.Wake(link.Last, link.Last + way * 2f, chainReach);
        }

        private void Topple(float dt)
        {
            if (dt <= 0f) return;
            for (int i = links.Count - 1; i >= 0; i--)
            {
                Link link = links[i];
                link.Age += dt;
                Vector3 at = link.Body.transform.position, moved = at - link.Last;
                moved.y = 0f;
                if (moved.sqrMagnitude > 0.0001f) link.Way = moved.normalized;
                link.Last = at;
                EnemyBody next = link.Age >= chainTime.x ? Neighbour(link, at) : null;
                if (next == null)
                {
                    if (link.Age > chainTime.y) links.RemoveAt(i);
                    continue;
                }
                next.TakeHit(link.Way, damage, push, lift, 0f, HitBy.Pin);
                link.Hit.Add(next);
                link.Body = next;
                link.Last = next.transform.position;
                link.Age = 0f;
                if (--link.Left <= 0) links.RemoveAt(i);
                else if (crowd != null) crowd.Wake(link.Last, link.Last + link.Way * 2f, chainReach);
            }
        }

        /// <summary>Ближайший, кто ещё на ногах и стоит не позади летящего.</summary>
        private EnemyBody Neighbour(Link link, Vector3 at)
        {
            EnemyBody best = null;
            float nearest = chainReach;
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.IsAlive || !enemy.IsOnFeet || link.Hit.Contains(enemy)) continue;
                Vector3 to = enemy.transform.position - at;
                if (Mathf.Abs(to.y) > 2f) continue;
                to.y = 0f;
                float distance = to.magnitude;
                if (distance >= nearest || Vector3.Dot(to, link.Way) < -0.3f) continue;
                nearest = distance;
                best = enemy;
            }
            return best;
        }

        /// <summary>Ближайшая к точке at точка отрезка, если смотреть сверху.</summary>
        private static Vector3 Nearest(Vector3 from, Vector3 to, Vector3 at)
        {
            Vector3 way = to - from, offset = at - from;
            way.y = offset.y = 0f;
            float length = way.sqrMagnitude;
            return length < 0.000001f ? to : Vector3.Lerp(from, to, Vector3.Dot(offset, way) / length);
        }
    }
}
