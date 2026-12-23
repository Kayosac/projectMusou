using Unity.Cinemachine;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Взгляд игрока: держит точку слежения (Pivot) на героине и поворачивает её мышью.
    /// Саму камеру ведёт Cinemachine: дистанция, запаздывание и столкновения настраиваются на CM_Base,
    /// в компоненте Cinemachine Third Person Follow.
    /// Новые камеры (прицел, босс) смотрят на тот же Pivot, поэтому при переходе между ними взгляд не прыгает.
    /// </summary>
    [SaveDuringPlay]
    [DefaultExecutionOrder(20)] // после PlayerController, до CinemachineBrain (он работает в LateUpdate)
    public sealed class PlayerCamera : MonoBehaviour
    {
        [SerializeField, Tooltip("Пусто: найдёт игрока в сцене сам")] private PlayerController player;
        [SerializeField] private Transform pivot;

        [Header("Точка слежения")]
        [SerializeField, Tooltip("Высота над стопами, м")] private float height = 1.35f;

        [Header("Взгляд")]
        [SerializeField] private float sensitivity = 2.5f;
        [SerializeField, Tooltip("Наклон вниз и вверх, градусы: минус — смотрим снизу")] private Vector2 pitchLimits = new Vector2(-15f, 65f);
        [SerializeField, Range(0.1f, 1f), Tooltip("Прицел: во сколько раз медленнее поворачивается взгляд")] private float aimSensitivity = 0.55f;
        [SerializeField, Range(-60f, 0f), Tooltip("Прицел: как высоко можно задрать взгляд, градусы. Обычный предел выше для этого слишком тесный")] private float aimUp = -38f;
        [SerializeField, Tooltip("Наклон на старте, градусы")] private float startPitch = 8f;

        private PlayerInputReader input;
        private CharacterController body;

        public Transform Pivot => pivot;
        public PlayerController Player => player;
        public PlayerCombat Combat { get; private set; }
        public PlayerDash Dash { get; private set; }
        public float Yaw { get; set; }
        public float Pitch { get; set; }
        /// <summary>Насколько высоко можно задрать взгляд, градусы, минус это вверх. Ставит уровень, где над головой есть на что смотреть. 0 — обычный предел.</summary>
        public float Skyward { get; set; }
        /// <summary>
        /// С какой скоростью героиня движется по земле на самом деле, м/с. Упёрлась в стену — будет ноль,
        /// даже если игрок всё ещё жмёт вперёд. В бою приглушена: от каждого выпада камера дёргаться не должна.
        /// </summary>
        public Vector3 PlanarVelocity { get; private set; }
        /// <summary>Перегрузка героини в поворотах, в мире. См. PlayerController.Load.</summary>
        public Vector3 Load => player != null ? player.Load : Vector3.zero;

        private void Awake()
        {
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (player == null)
            {
                Debug.LogWarning("[Camera] В сцене нет игрока, камере не за кем следить", this);
                enabled = false;
                return;
            }
            input = player.GetComponent<PlayerInputReader>();
            body = player.GetComponent<CharacterController>();
            Combat = player.GetComponent<PlayerCombat>();
            Dash = player.GetComponent<PlayerDash>();
            Snap();
        }

        private void Update()
        {
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (Input.GetMouseButtonDown(0) && !input.Paused) Cursor.lockState = CursorLockMode.Locked; // в окне выбора мышь свободна
            if (Input.GetKeyDown(KeyCode.Escape)) Cursor.lockState = CursorLockMode.None;
            bool aims = Combat != null && Combat.IsAiming;
            float up = Mathf.Min(pitchLimits.x, Skyward);
            if (aims) up = Mathf.Min(aimUp, up);
            if (locked)
            {
                float pace = sensitivity * (aims ? aimSensitivity : 1f);
                Yaw = Mathf.Repeat(Yaw + input.Look.x * pace, 360f);
                Pitch = Mathf.Clamp(Pitch - input.Look.y * pace, Mathf.Min(up, Pitch), pitchLimits.y);
            }
            // После прицела вверх взгляд возвращается в обычные пределы сам, без рывка.
            if (Pitch < up) Pitch = Mathf.MoveTowards(Pitch, up, (12f + 5f * (up - Pitch)) * Time.deltaTime);
            // «Сквозняк» для камеры продолжение бега: рывок и остановку внутри него она не повторяет, иначе кадр мотало бы туда-сюда.
            if (Dash != null && Dash.Leads)
            {
                // Перекат для неё не разгон с торможением, а плавная смена скорости: с какой бежала на ту, с какой побежит дальше.
                PlanarVelocity = Vector3.Lerp(PlanarVelocity, Dash.Exit, 1f - Mathf.Exp(-15f * Time.deltaTime));
            }
            else if (Time.deltaTime > 0f && !(Combat != null && Combat.IsDrafting))
            {
                float share = (Combat != null && Combat.IsAttacking) || player.IsOut ? 0.2f : 1f;
                PlanarVelocity = new Vector3(body.velocity.x, 0f, body.velocity.z) * share;
            }
            Place();
        }

        /// <summary>Ставит взгляд за спину героини.</summary>
        public void Snap()
        {
            Yaw = player.transform.eulerAngles.y;
            Pitch = startPitch;
            Place();
        }

        private void Place()
        {
            pivot.SetPositionAndRotation(player.transform.position + Vector3.up * height, Quaternion.Euler(Pitch, Yaw, 0f));
        }
    }
}
