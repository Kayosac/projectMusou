using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Кегли: на «Пуле» героиня сносит базовых врагов телом. Её это не тормозит, хитстопа нет.
    /// С карточкой «Таран» то же делает перекат, на любой скорости: сбивает с ног, но не ранит.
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

        [Header("Таран: перекат с этой карточкой")]
        [SerializeField, Tooltip("По земле и вверх, м/с")] private Vector2 ram = new Vector2(7f, 5f);

        private PlayerController player;
        private PlayerCombat combat;
        private PlayerDash dash;
        private EnemyCrowd crowd;
        private Vector3 last;

        /// <summary>«Таран» взят. Ставит PlayerPerks.</summary>
        public bool Rams { get; set; }
        /// <summary>Снесла врагов в этом кадре: сколько.</summary>
        public event Action<int> Hit;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            combat = GetComponent<PlayerCombat>();
            dash = GetComponent<PlayerDash>();
        }

        private void Start()
        {
            crowd = FindFirstObjectByType<EnemyCrowd>();
            last = transform.position;
        }

        private void Update()
        {
            Vector3 from = last, to = transform.position;
            last = to;
            Vector3 run = player.PlanarVelocity;
            // Длинный скачок это перенос героини, а не бег.
            // «Сквозняк» на «Пуле» режет, а не сносит: телом она бы раскидала строй до щелчка.
            // «Сквозь» проходит через врага, а не сбивает его.
            bool bowls = player.IsBullet && !(combat != null && combat.IsAttacking) && !(dash != null && dash.IsThrough);
            bool rams = Rams && dash != null && dash.IsDashing;
            if ((!bowls && !rams) || run.sqrMagnitude < 1f || (to - from).sqrMagnitude > 25f) return;

            if (crowd != null) crowd.Wake(from, to, reach);
            run.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, run);
            int victims = 0;
            for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = EnemyBody.All[i];
                // Кто уже летит или лежит, второй раз не считается.
                if (!enemy.IsAlive || !enemy.IsOnFeet) continue;
                if (!bowls && enemy == dash.Striker) continue; // от его удара она и уходит: пусть стоит, его ждёт «Ответ»
                Vector3 at = enemy.transform.position, offset = at - Nearest(from, to, at);
                if (Mathf.Abs(offset.y) > 1.2f) continue;
                offset.y = 0f;
                if (offset.magnitude > reach) continue;

                float side = Vector3.Dot(at - from, right);
                float angle = Mathf.Lerp(spread.x, spread.y, Mathf.Abs(side) / reach) + UnityEngine.Random.Range(-8f, 8f);
                Vector3 way = Quaternion.AngleAxis(side < 0f ? -angle : angle, Vector3.up) * run;
                if (bowls) enemy.TakeHit(way, damage, push, lift, 0f, HitBy.Body);
                else enemy.TakeHit(way, 0, ram.x, ram.y, 0f, HitBy.Body);
                victims++;
            }
            if (victims > 0) Hit?.Invoke(victims);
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
