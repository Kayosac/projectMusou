using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Голова подворачивается туда, куда смотрит камера: с задержкой, не спеша и не дальше, чем позволяет шея.
    /// Поворот кладётся поверх клипа, поэтому характер позы остаётся. Если камера смотрит героине в лицо
    /// или из-за спины не видно, куда глядеть, голова возвращается прямо, а не прыгает с плеча на плечо.
    /// В ударах, в воздухе, на остановке и развороте взгляд ведёт клип, тут всё гаснет.
    /// </summary>
    [DefaultExecutionOrder(14)] // после PlayerLean, PlayerFlight и PlayerFeet
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerGaze : MonoBehaviour
    {
        [Header("Пределы, градусы")]
        [SerializeField, Range(0f, 80f), Tooltip("В сторону. К краю подходит мягко, до самого предела почти не доворачивает")] private float side = 60f;
        [SerializeField, Range(0f, 40f), Tooltip("Вверх")] private float up = 16f;
        [SerializeField, Range(0f, 40f), Tooltip("Вниз")] private float down = 20f;
        [SerializeField, Tooltip("Камера ушла от лица на столько градусов: голова начинает возвращаться прямо и возвращается совсем")] private Vector2 giveUp = new Vector2(110f, 155f);
        [SerializeField, Range(40f, 90f), Tooltip("Предел шеи вместе с поворотом, который уже есть в клипе")] private float neckLimit = 72f;

        [SerializeField, Range(5f, 60f), Tooltip("С какого поворота взгляд полностью перебивает то, куда голова смотрит в клипе")] private float takeOver = 25f;

        [Header("Темп, секунды")]
        [SerializeField, Tooltip("Задержка: сколько не замечает, что камера повернулась")] private float delay = 0.25f;
        [SerializeField, Tooltip("За сколько доворачивается")] private float time = 0.45f;
        [SerializeField, Tooltip("Быстрее этого не крутит, °/с")] private float fastest = 100f;
        [SerializeField, Tooltip("За сколько взгляд возвращается после удара, прыжка, остановки")] private float wake = 0.6f;

        [Header("Сила")]
        [SerializeField, Range(0f, 1f), Tooltip("Стоя")] private float standing = 1f;
        [SerializeField, Range(0f, 1f), Tooltip("На бегу")] private float running = 0.6f;
        [SerializeField, Range(0f, 1f), Tooltip("На «Пуле»")] private float bullet = 0.3f;

        [Header("Кто сколько берёт на себя")]
        [SerializeField, Range(0f, 0.4f), Tooltip("Грудь")] private float chestShare = 0.12f;
        [SerializeField, Range(0f, 0.6f), Tooltip("Шея, остальное голова")] private float neckShare = 0.38f;

        private const float LevelPitch = 8f; // обычный наклон камеры за спиной: при нём она смотрит ровно вперёд

        private PlayerController player;
        private PlayerCombat combat;
        private PlayerDash dash;
        private PlayerLean lean;
        private PlayerCamera view;
        private Transform chest, neck, head;
        private Vector3 face; // куда смотрит лицо, в осях кости головы
        private float weight, weightSpeed, aimYaw, aimPitch, yaw, yawSpeed, pitch, pitchSpeed, over, overSpeed;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            combat = GetComponent<PlayerCombat>();
            dash = GetComponent<PlayerDash>();
            lean = GetComponent<PlayerLean>();
            var animator = GetComponentInChildren<Animator>();
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            // Аниматор ещё не работал, модель стоит в исходной позе и смотрит ровно вперёд.
            if (head != null) face = Quaternion.Inverse(head.rotation) * transform.forward;
        }

        private void Start() => view = FindFirstObjectByType<PlayerCamera>();

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (view == null || head == null || dt <= 0f) return;

            bool busy = player.IsAirborne || player.IsTurning || player.IsSliding || (combat != null && combat.IsAttacking) || (dash != null && dash.Leads) || player.IsOut || player.IsHurt || (combat != null && combat.IsFlaunting); // в клипе удара она смотрит на обидчика
            bool runs = player.Heading != Vector3.zero;
            float want = busy ? 0f : player.IsBullet ? bullet : runs ? running : standing;
            weight = Mathf.SmoothDamp(weight, want, ref weightSpeed, busy ? 0.08f : wake * 0.5f, Mathf.Infinity, dt);

            // Сначала замечает, потом поворачивается: два сглаживания подряд дают задержку без рывка на старте.
            float off = Mathf.DeltaAngle(transform.eulerAngles.y, view.Yaw), far = Mathf.Abs(off);
            float care = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(giveUp.x, giveUp.y, far));
            float notice = 1f - Mathf.Exp(-dt / Mathf.Max(delay, 0.001f));
            aimYaw += (Mathf.Sign(off) * Soft(far, side) * care - aimYaw) * notice;
            float tip = view.Pitch - LevelPitch;
            aimPitch += ((tip > 0f ? Soft(tip * 0.6f, down) : -Soft(-tip * 0.8f, up)) * care - aimPitch) * notice;
            yaw = Mathf.SmoothDamp(yaw, aimYaw, ref yawSpeed, time, fastest, dt);
            pitch = Mathf.SmoothDamp(pitch, aimPitch, ref pitchSpeed, time, fastest, dt);
            over = Mathf.SmoothDamp(over, Mathf.Clamp01(Mathf.Abs(aimYaw) / takeOver), ref overSpeed, time, Mathf.Infinity, dt);
            if (weight < 0.005f) return;

            // В поворот на бегу голову уже увёл PlayerLean, и он важнее. Чем сильнее он повернул, тем меньше добавляем.
            float led = lean != null ? lean.Look : 0f;
            float share = weight * (1f - Mathf.Clamp01(Mathf.Abs(led) / 45f));
            float nod = pitch * share;

            // В стойке она сама поглядывает по сторонам. Пока камера за спиной, это остаётся,
            // а чем дальше камера ушла вбок, тем слабее клип: иначе он тянул бы голову в другую сторону.
            Vector3 looks = Quaternion.Inverse(transform.rotation) * (head.rotation * face);
            float already = looks.x * looks.x + looks.z * looks.z > 0.05f ? Mathf.Atan2(looks.x, looks.z) * Mathf.Rad2Deg : 0f;
            float turn = (yaw - already * over) * share;
            // Вместе с тем, что уже есть в клипе, не выходим за предел шеи.
            turn = turn > 0f ? Mathf.Min(turn, Mathf.Max(neckLimit - already, 0f)) : Mathf.Max(turn, Mathf.Min(-neckLimit - already, 0f));

            Vector3 axis = Quaternion.AngleAxis(turn, transform.up) * transform.right;
            float neckPart = neck != null ? neckShare : 0f, chestPart = chest != null ? chestShare : 0f;
            Turn(chest, turn * chestPart, 0f, axis);
            Turn(neck, turn * neckPart, nod * neckPart, axis);
            Turn(head, turn * (1f - neckPart - chestPart), nod * (1f - neckPart), axis);
        }

        private void Turn(Transform bone, float around, float over, Vector3 axis)
        {
            if (bone != null) bone.rotation = Quaternion.AngleAxis(over, axis) * Quaternion.AngleAxis(around, transform.up) * bone.rotation;
        }

        /// <summary>Мягкий предел: малые углы почти как есть, большие упираются постепенно. Остальное доделали бы глаза.</summary>
        private static float Soft(float angle, float limit) => limit <= 0f ? 0f : limit * (1f - Mathf.Exp(-angle / limit));
    }
}
