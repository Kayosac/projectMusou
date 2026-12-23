using UnityEngine;

namespace Musou
{
    /// <summary>Простая камера за спиной для проверки анимаций. Поворот мышью, Esc отпускает курсор.</summary>
    public sealed class ThirdPersonCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private float distance = 4f;
        [SerializeField] private float height = 1.25f;
        [SerializeField] private float sensitivity = 2.5f;
        [SerializeField] private Vector2 pitchLimits = new Vector2(-15f, 65f);

        private float yaw = 200f; // старт почти спереди: видно айдл
        private float pitch = 8f;

        public Transform Target { get => target; set => target = value; }

        private void LateUpdate()
        {
            if (target == null) return;
            if (Input.GetMouseButtonDown(0)) Cursor.lockState = CursorLockMode.Locked;
            if (Input.GetKeyDown(KeyCode.Escape)) Cursor.lockState = CursorLockMode.None;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                yaw += Input.GetAxis("Mouse X") * sensitivity;
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * sensitivity, pitchLimits.x, pitchLimits.y);
            }
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 focus = target.position + Vector3.up * height;
            transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
        }
    }
}
