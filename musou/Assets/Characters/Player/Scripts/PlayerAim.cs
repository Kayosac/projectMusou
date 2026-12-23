using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Прицел: находит, во что смотрит середина экрана, и доворачивает туда корпус с обеими руками.
    /// Поворот кладётся поверх клипа и берётся поясницей и грудью, поэтому клинок остаётся под рукой, как в стойке.
    /// Когда целиться и когда стрелять, решает PlayerCombat.
    /// </summary>
    [DefaultExecutionOrder(13)] // после PlayerFeet: таз уже на месте
    [RequireComponent(typeof(PlayerCombat), typeof(PlayerWeapons))]
    public sealed class PlayerAim : MonoBehaviour
    {
        [SerializeField, Tooltip("За сколько секунд руки приходят на цель")] private float raise = 0.18f;
        [SerializeField, Tooltip("За сколько секунд отпускает после выстрела")] private float lower = 0.12f;
        [SerializeField, Tooltip("Как быстро руки догоняют взгляд. Больше — жёстче")] private float follow = 26f;
        [SerializeField, Range(10f, 90f), Tooltip("Дальше этого корпус не гнётся, градусы")] private float limit = 62f;
        [SerializeField, Tooltip("Насколько широким прицел считает врага, м от середины")] private float width = 0.4f;

        private const float Tall = 1.85f;

        private static readonly HumanBodyBones[] Spine = { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest };

        private readonly List<Transform> bones = new List<Transform>();
        private PlayerCombat combat;
        private PlayerWeapons weapons;
        private EnemyCrowd crowd;
        private Vector3 sight;
        private Quaternion held = Quaternion.identity; // поворот корпуса на последнем кадре прицела, относительно неё самой

        /// <summary>Куда попадёт пуля, если выстрелить сейчас.</summary>
        public Vector3 Point { get; private set; }
        /// <summary>Откуда начинается взгляд (сразу за героиней) и докуда видно, пока не упрётся в стену. Врагов не считает.</summary>
        public Vector3 From { get; private set; }
        public float Far { get; private set; }
        /// <summary>Куда смотрит камера.</summary>
        public Vector3 Way { get; private set; } = Vector3.forward;
        /// <summary>В прицеле враг.</summary>
        public bool OnEnemy { get; private set; }
        /// <summary>Насколько руки уже подняты, от 0 до 1.</summary>
        public float Raised { get; private set; }

        private void Awake()
        {
            combat = GetComponent<PlayerCombat>();
            weapons = GetComponent<PlayerWeapons>();
            var animator = GetComponentInChildren<Animator>();
            foreach (HumanBodyBones bone in Spine)
            {
                Transform found = animator.GetBoneTransform(bone);
                if (found != null) bones.Add(found);
            }
        }

        private void Start() => crowd = FindFirstObjectByType<EnemyCrowd>();

        /// <summary>Находит цель по середине экрана. reach — как далеко видно.</summary>
        public void Look(float reach)
        {
            Camera eye = Camera.main;
            Vector3 chest = transform.position + Vector3.up * 1.4f, from = eye != null ? eye.transform.position : chest;
            Way = eye != null ? eye.transform.forward : transform.forward;
            // Всё, что между камерой и героиней, прицелу не мешает.
            from += Way * (Mathf.Max(Vector3.Dot(chest - from, Way), 0f) + 0.35f);
            float far = reach;
            if (Physics.Raycast(from, Way, out RaycastHit wall, reach, 1, QueryTriggerInteraction.Ignore) && !wall.collider.CompareTag("Player")) far = wall.distance;
            From = from;
            Far = far;
            OnEnemy = false;
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.CanBeHit || !Crosses(from, Way, far, enemy.transform.position, enemy.transform.localScale.y, width, out float distance)) continue;
                far = distance;
                OnEnemy = true;
            }
            // Дальняя толпа живёт без EnemyBody, спрашиваем у неё самой.
            if (crowd != null && crowd.Sight(from, Way, far, width, out float seen))
            {
                far = seen;
                OnEnemy = true;
            }
            Point = from + Way * far;
        }

        /// <summary>Все живые враги на пути пули. Дальних перед этим оживляет.</summary>
        public void Pierce(Vector3 from, Vector3 way, float reach, List<EnemyBody> into)
        {
            into.Clear();
            if (crowd != null) crowd.Wake(from, way, reach, width);
            foreach (EnemyBody enemy in EnemyBody.All)
                if (enemy.CanBeHit && Crosses(from, way, reach, enemy.transform.position, enemy.transform.localScale.y, width, out _)) into.Add(enemy);
        }

        /// <summary>Задевает ли луч стоящее тело: столбик ростом с врага. distance — до ближнего края.</summary>
        public static bool Crosses(Vector3 from, Vector3 way, float reach, Vector3 feet, float size, float wide, out float distance)
        {
            distance = 0f;
            float x = from.x - feet.x, z = from.z - feet.z, r = wide * size;
            float a = way.x * way.x + way.z * way.z, b = x * way.x + z * way.z, c = x * x + z * z - r * r;
            float enter = 0f, exit = reach;
            if (a > 0.0001f)
            {
                float d = b * b - a * c;
                if (d < 0f) return false;
                d = Mathf.Sqrt(d);
                enter = Mathf.Max((-b - d) / a, 0f);
                exit = Mathf.Min((-b + d) / a, reach);
            }
            else if (c > 0f) return false;
            if (enter > exit) return false;
            float low = from.y + way.y * enter, high = from.y + way.y * exit;
            if (Mathf.Max(low, high) < feet.y - 0.05f || Mathf.Min(low, high) > feet.y + Tall * size) return false;
            distance = enter;
            return true;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return; // пауза: аниматор героини выключен (UpgradeMenu), и наклон накапливался бы с каждым кадром
            bool aims = combat.IsAiming;
            Raised = Mathf.MoveTowards(Raised, aims ? 1f : 0f, dt / Mathf.Max(aims ? raise : lower, 0.01f));
            EnemyFlesh.Aimed = Raised; // в прицеле нарывы разгораются
            if (Raised <= 0f || bones.Count == 0)
            {
                sight = Vector3.zero;
                return;
            }

            Transform gun = weapons.Gun;
            float weight = Mathf.SmoothStep(0f, 1f, Raised);
            if (!aims)
            {
                // Отдача вскидывает ствол. Догонять его поясницей нельзя, она сложилась бы пополам: поворот замирает и плавно отпускает.
                Bend(transform.rotation * held * Quaternion.Inverse(transform.rotation), weight);
                return;
            }
            Quaternion whole = Quaternion.identity;
            for (int pass = 0; pass < 2; pass++) // вместе с грудью сдвигается и ствол, поэтому второй раз уточняем
            {
                Vector3 to = Point - (gun.position + gun.rotation * PlayerCombat.Muzzle);
                // Враг вплотную, ближе ствола: целимся просто вперёд.
                to = to.sqrMagnitude > 0.5f && Vector3.Dot(to, Way) > 0f ? to.normalized : Way;
                if (pass == 0) sight = sight == Vector3.zero ? to : Vector3.Slerp(sight, to, 1f - Mathf.Exp(-follow * dt)).normalized;
                Quaternion turn = Quaternion.FromToRotation(gun.forward, sight);
                float angle = Quaternion.Angle(Quaternion.identity, turn);
                // На втором проходе остаток маленький, и он весь идёт в дело.
                float share = (pass == 0 ? weight : weight > 0.99f ? 1f : 0f) * (angle > limit ? limit / angle : 1f);
                if (share <= 0f) break;
                Bend(turn, share);
                whole = Quaternion.Slerp(Quaternion.identity, turn, share) * whole;
            }
            held = Quaternion.Inverse(transform.rotation) * whole * transform.rotation;
        }

        /// <summary>Поворачивает корпус, поровну каждым позвонком.</summary>
        private void Bend(Quaternion turn, float share)
        {
            Quaternion part = Quaternion.Slerp(Quaternion.identity, turn, share / bones.Count);
            foreach (Transform bone in bones) bone.rotation = part * bone.rotation;
        }
    }
}
