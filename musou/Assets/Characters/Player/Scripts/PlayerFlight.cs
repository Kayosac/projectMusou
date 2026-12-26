using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Баллистика «пули». Клип Jump_Air держит только позу, а этот компонент:
    /// наклоняет тело по вертикальной скорости (взлёт — носом вверх, верхняя точка — параллельно земле,
    /// падение — лицом вниз), крутит его вокруг своей оси и перед самой землёй кувырком ставит на ноги.
    /// Поверх кладёт наклон от PlayerLean: он один двигает модель, поэтому и на земле это делает он.
    /// </summary>
    [DefaultExecutionOrder(10)]
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerFlight : MonoBehaviour
    {
        [SerializeField, Tooltip("Объект с Animator: поворачиваем его, а не капсулу")] private Transform model;

        [Header("Наклон, градусы: 0 — стоя, 90 — параллельно земле, 180 — головой вниз")]
        [SerializeField, Range(0f, 90f)] private float noseUp = 16f;
        [SerializeField, Range(90f, 180f)] private float noseDown = 152f;
        [SerializeField, Tooltip("Центр вращения над стопами, м")] private float pivotHeight = 1.05f;

        [Header("Закрутка вокруг своей оси")]
        [SerializeField, Tooltip("Оборотов в секунду")] private float spinRate = 3.2f;
        [SerializeField, Tooltip("За сколько секунд раскручивается")] private float spinUpTime = 0.14f;

        [Header("Выход на ноги")]
        [SerializeField, Tooltip("За сколько секунд до земли начинать кувырок (под клип Jump_Flip)")] private float flipTime = 0.3f;
        [SerializeField, Tooltip("Падения короче этого, без прыжка, остаются без «пули»")] private float shortFall = 0.3f;

        private const float Upright = 0.065f;

        private static readonly int LandingId = Animator.StringToHash("Landing");

        private PlayerController player;
        private PlayerLean lean;
        private PlayerCombat combat;
        private float leanHeight;
        private Animator animator;
        private float pitch, spin, airTime;
        private bool landing;
        private float landingTime, landingLength, fromPitch, toPitch, fromSpin, toSpin;
        private bool floated;
        private float before; // с какого наклона начала этот взлёт: у второго прыжка в воздухе она уже летит боком
        private float pitchRate, spinRateBack; // как быстро приём в воздухе ставит её прямо

        public float Pitch => pitch;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            lean = GetComponent<PlayerLean>();
            combat = GetComponent<PlayerCombat>();
            animator = GetComponentInChildren<Animator>();
        }

        private void OnEnable() => player.LeaptAgain += Restart;
        private void OnDisable() => player.LeaptAgain -= Restart;

        /// <summary>Прыгнула ещё раз, не касаясь земли: снова носом вверх, а начатый кувырок отменён.</summary>
        private void Restart()
        {
            landing = false;
            animator.SetBool(LandingId, false);
            airTime = 0f;
            before = Mathf.DeltaAngle(0f, pitch);
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (!player.IsAirborne || player.Floats) Settle(dt); // приём в воздухе или прицел: вся поза внутри клипа, модель стоит прямо
            else if (landing) Flip(dt);
            else Fly(dt);

            floated = player.Floats;

            Quaternion tilt = Quaternion.AngleAxis(pitch, Vector3.right) * Quaternion.AngleAxis(spin, Vector3.up);
            Vector3 pivot = Vector3.up * pivotHeight;
            Vector3 position = pivot - tilt * pivot;
            if (lean != null)
            {
                // На земле валимся вокруг стоп, в воздухе вокруг центра тела.
                leanHeight = Mathf.MoveTowards(leanHeight, player.IsAirborne ? pivotHeight : 0f, pivotHeight / 0.25f * dt);
                Vector3 axis = Vector3.up * leanHeight;
                position = axis + lean.Tilt * (position - axis);
                tilt = lean.Tilt * tilt;
            }
            model.localRotation = tilt;
            model.localPosition = position;
        }

        private void Fly(float dt)
        {
            airTime += dt;
            float active = player.IsJumping ? airTime : airTime - shortFall;
            if (active <= 0f) return;

            // Вертикальная скорость меняется равномерно, поэтому и наклон идёт плавной дугой.
            float n = Mathf.Clamp(player.VerticalSpeed / player.TakeoffSpeed, -1f, 1f);
            float target = n > 0f ? Mathf.Lerp(90f, noseUp, n) : Mathf.Lerp(90f, noseDown, -n);
            pitch = Mathf.Lerp(before, target, Mathf.SmoothStep(0f, 1f, active / 0.16f));
            spin += spinRate * 360f * dt * Mathf.SmoothStep(0f, 1f, active / spinUpTime);

            if (player.VerticalSpeed < 0f && player.TimeToGround <= flipTime) BeginFlip();
        }

        private void BeginFlip()
        {
            landing = true;
            landingTime = 0f;
            landingLength = Mathf.Max(player.TimeToGround, 0.05f);
            fromPitch = pitch;
            toPitch = pitch > 60f ? 360f : 0f; // докручиваем вперёд, а не откатываемся назад
            fromSpin = spin;
            toSpin = Mathf.Ceil((spin + 40f) / 360f) * 360f;
            animator.SetBool(LandingId, true);
        }

        private void Flip(float dt)
        {
            landingTime += dt;
            float u = landingTime / landingLength;
            pitch = Mathf.Lerp(fromPitch, toPitch, Mathf.SmoothStep(0f, 1f, u));
            spin = Mathf.Lerp(fromSpin, toSpin, Mathf.SmoothStep(0f, 1f, u * 1.7f));
        }

        private void Settle(float dt)
        {
            if (landing)
            {
                landing = false;
                animator.SetBool(LandingId, false);
            }
            airTime = before = 0f;
            if (player.Floats && !floated)
            {
                // Все сальто и обороты внутри клипа приёма, а он ждёт прямую модель: за 0,065 с, откуда бы ни крутилась.
                pitchRate = Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(0f, pitch)) / Upright, 1400f);
                spinRateBack = Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(0f, spin)) / Upright, 1400f);
            }
            else if (!player.Floats) pitchRate = spinRateBack = 1400f;
            // Обычно тут уже целое число оборотов. Остаток бывает, если земля оказалась ближе, чем ждали.
            pitch = Mathf.MoveTowards(Mathf.DeltaAngle(0f, pitch), player.Floats ? combat.Pitch : 0f, pitchRate * dt);
            spin = Mathf.MoveTowards(Mathf.DeltaAngle(0f, spin), 0f, spinRateBack * dt);
        }
    }
}
