using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Вес тела в поворотах. Берёт у PlayerController перегрузку и валит модель внутрь дуги, как мотоцикл,
    /// а голову и грудь доворачивает туда, куда героиня хочет: сначала взгляд, потом корпус, потом скорость.
    /// Наклон идёт на пружине, поэтому на выходе из поворота её чуть перекладывает в другую сторону.
    /// Саму модель двигает PlayerFlight. Во время ударов, остановки и разворота позу ведёт клип, тут всё гаснет.
    /// </summary>
    [DefaultExecutionOrder(5)] // после Animator, до PlayerFlight
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerLean : MonoBehaviour
    {
        [Header("Наклон на бегу, градусы")]
        [SerializeField, Range(0f, 45f), Tooltip("Внутрь поворота, в самой крутой дуге")] private float roll = 27f;
        [SerializeField, Range(0f, 25f), Tooltip("Вперёд на разгоне, назад на торможении")] private float pitch = 7f;

        [Header("Наклон в воздухе, градусы")]
        [SerializeField, Range(0f, 45f), Tooltip("В сторону, куда подруливает")] private float airRoll = 24f;

        [Header("Пружина")]
        [SerializeField, Range(0.5f, 6f), Tooltip("Колебаний в секунду. Меньше — тело тяжелее")] private float rate = 2.4f;
        [SerializeField, Range(0.2f, 0.95f), Tooltip("Насколько гасится. Меньше — сильнее перекладывает на выходе")] private float damping = 0.6f;

        [Header("Пропустила удар")]
        [SerializeField, Range(0f, 40f), Tooltip("На сколько градусов её шатает туда, куда ударили. 0 — стоит как стояла")] private float jolt = 15f;
        [SerializeField, Range(0.5f, 6f), Tooltip("Колебаний в секунду")] private float joltRate = 2.8f;

        [Header("Взгляд в поворот")]
        [SerializeField, Range(0f, 80f), Tooltip("Насколько голова опережает корпус, градусы")] private float headTurn = 40f;
        [SerializeField, Range(0f, 40f), Tooltip("Насколько грудь опережает бёдра, градусы")] private float chestTurn = 16f;
        [SerializeField, Tooltip("За сколько секунд доворачивается")] private float lookTime = 0.07f;

        private PlayerController player;
        private PlayerCombat combat;
        private PlayerDash dash;
        private PlayerFlight flight;
        private Transform chest, head;
        private float side, sideSpeed, front, frontSpeed, look, lookSpeed;
        private float reelSide, reelSideSpeed, reelFront, reelFrontSpeed;
        private const float ReelDamping = 0.45f;

        /// <summary>Наклон модели в осях героини.</summary>
        public Quaternion Tilt { get; private set; } = Quaternion.identity;
        /// <summary>На сколько градусов голова уже повёрнута в поворот, плюс вправо.</summary>
        public float Look => look;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            combat = GetComponent<PlayerCombat>();
            dash = GetComponent<PlayerDash>();
            flight = GetComponent<PlayerFlight>();
            var animator = GetComponentInChildren<Animator>();
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
        }

        private void OnEnable() => player.Struck += Reel;
        private void OnDisable() => player.Struck -= Reel;

        /// <summary>Клип «получила удар» играет, когда она стоит или бьёт. Посреди тяжёлого приёма, на бегу и в прыжке вместо него качаем всю модель.</summary>
        private void Reel(Vector3 way)
        {
            if (player.IsOut) return; // шатается или падает: всё движение уже в клипе
            Vector3 local = transform.InverseTransformDirection(way);
            float kick = jolt / CameraSpring.KickPeak(joltRate, ReelDamping);
            reelFrontSpeed = local.z * kick;
            reelSideSpeed = -local.x * kick;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool air = player.IsAirborne;
            Vector3 load = Vector3.ClampMagnitude(Quaternion.Inverse(transform.rotation) * player.Load, 1f);
            // В падении героиня летит головой вниз: чтобы голова шла внутрь поворота, наклон нужен обратный.
            float up = air && flight != null ? Mathf.Cos(flight.Pitch * Mathf.Deg2Rad) : 1f;
            float bend = load.x * (1.5f - 0.5f * Mathf.Abs(load.x)); // плавные повороты тоже должны быть видны
            CameraSpring.Step(ref side, ref sideSpeed, -bend * (air ? airRoll * up : roll), rate, damping, dt);
            CameraSpring.Step(ref front, ref frontSpeed, air ? 0f : load.z * pitch, rate, damping, dt);
            CameraSpring.Step(ref reelSide, ref reelSideSpeed, 0f, joltRate, ReelDamping, dt);
            CameraSpring.Step(ref reelFront, ref reelFrontSpeed, 0f, joltRate, ReelDamping, dt);
            Tilt = Quaternion.Euler(front + reelFront, 0f, 0f) * Quaternion.Euler(0f, 0f, side + reelSide);

            bool striking = (combat != null && combat.IsAttacking) || (dash != null && dash.Leads) || player.IsOut;
            bool looks = !air && !striking && !player.IsTurning && !player.IsSliding && player.Heading != Vector3.zero;
            float ahead = looks ? Vector3.SignedAngle(transform.forward, player.Heading, Vector3.up) : 0f;
            float limit = headTurn + chestTurn;
            look = Mathf.SmoothDamp(look, Mathf.Clamp(ahead, -limit, limit), ref lookSpeed, lookTime, Mathf.Infinity, dt);
            if (Mathf.Abs(look) < 0.1f) return;
            Turn(chest, look * chestTurn / limit);
            Turn(head, look * headTurn / limit);
        }

        private void Turn(Transform bone, float angle)
        {
            if (bone != null) bone.rotation = Quaternion.AngleAxis(angle, transform.up) * bone.rotation;
        }
    }
}
