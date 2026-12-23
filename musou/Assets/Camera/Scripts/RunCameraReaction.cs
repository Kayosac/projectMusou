using Unity.Cinemachine;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Реакция камеры на бег. Работает от настоящей скорости героини, а не от кнопок:
    /// — рывок: камера ведёт себя как груз на пружине. На старте героиня вырывается вперёд, и камера её догоняет,
    ///   на остановке камера пролетает к ней по инерции и отпружинивает назад;
    /// — раскрытие: на полной скорости кадр шире, ближе и ниже;
    /// — поворот: кадр кренится внутрь дуги вместе с ней.
    /// Поправки к кадру собирает CameraReactions.
    /// </summary>
    [SaveDuringPlay]
    [DisallowMultipleComponent]
    public sealed class RunCameraReaction : MonoBehaviour, ICameraReaction
    {
        [Header("Кадр на полной скорости")]
        [SerializeField, Tooltip("С какой скорости кадр начинает раскрываться, м/с")] private float runFrom = 4f;
        [SerializeField, Tooltip("На какой скорости раскрыт полностью, м/с")] private float runFull = 10f;
        [SerializeField, Tooltip("Прибавка к углу обзора, градусы")] private float runFov = 9f;
        [SerializeField, Tooltip("Прибавка к дистанции, м (минус — ближе)")] private float runDistance = -0.4f;
        [SerializeField, Tooltip("Прибавка к высоте, м (минус — ниже)")] private float runHeight = -0.2f;

        [Header("Старт")]
        [SerializeField, Tooltip("На сколько метров героиня вырывается от камеры")] private float startPush = 0.8f;
        [SerializeField, Range(0.3f, 4f), Tooltip("Как быстро камера догоняет. Больше — резче")] private float startCatchUp = 1.3f;
        [SerializeField, Range(0.3f, 4f), Tooltip("Как быстро раскрывается кадр. Больше — резче")] private float startOpen = 1.7f;

        [Header("Остановка")]
        [SerializeField, Tooltip("На сколько метров камеру проносит вперёд")] private float stopPush = 0.7f;
        [SerializeField, Range(0.3f, 4f), Tooltip("Как быстро камера возвращается. Больше — резче")] private float stopReturn = 1.1f;
        [SerializeField, Range(0.3f, 4f), Tooltip("Как быстро закрывается кадр. Больше — резче")] private float stopClose = 1.3f;

        [Header("Повороты")]
        [SerializeField, Tooltip("Крен вслед за героиней в самой крутой дуге, градусы")] private float turnRoll = 2.2f;
        [SerializeField, Range(0.3f, 4f), Tooltip("Как быстро камера ложится в поворот. Больше — резче")] private float turnRate = 1.5f;

        [Header("Характер")]
        [SerializeField, Range(0f, 1f), Tooltip("0 — мягко, без отскока, 1 — заметно пружинит")] private float bounce = 0.5f;
        [SerializeField, Tooltip("Кивок камеры при рывке, градусы")] private float nod = 1.5f;
        [SerializeField, Tooltip("Крен при рывке вбок, градусы")] private float roll = 1.2f;

        private const float SoftLimit = 1.6f; // дальше камеру не уносит даже при развороте на полном ходу

        private bool starting;
        private float open, openSpeed, bank, bankSpeed;
        private Vector3 offset, offsetSpeed; // в мире: куда камеру отнесло от её обычного места
        private Vector3 lastVelocity;

        public void React(PlayerCamera look, float dt, ref CameraFrame frame)
        {
            if (dt < 0f) ResetTo(look.PlanarVelocity);
            else if (dt > 0f)
            {
                Step(look.PlanarVelocity, dt);
                float side = Vector3.Dot(look.Load, Quaternion.Euler(0f, look.Yaw, 0f) * Vector3.right);
                CameraSpring.Step(ref bank, ref bankSpeed, Mathf.Clamp(side, -1f, 1f), turnRate, 0.8f, dt);
            }

            float length = offset.magnitude;
            Vector3 soft = length > 0.0001f ? offset * (SoftLimit * (float)System.Math.Tanh(length / SoftLimit) / length) : Vector3.zero;
            Vector3 local = Quaternion.Euler(0f, -look.Yaw, 0f) * soft;
            float push = Mathf.Max(startPush, stopPush, 0.01f);
            frame.shift += new Vector3(local.x, runHeight * open, local.z);
            frame.distance += runDistance * open;
            frame.fov += runFov * open;
            frame.roll += roll * local.x / push - turnRoll * bank;
            frame.nod += nod * local.z / push;
        }

        private void ResetTo(Vector3 velocity)
        {
            lastVelocity = velocity;
            open = Openness(velocity);
            openSpeed = bank = bankSpeed = 0f;
            offset = offsetSpeed = Vector3.zero;
        }

        private float Openness(Vector3 velocity) => Mathf.InverseLerp(runFrom, runFull, velocity.magnitude);

        private void Step(Vector3 velocity, float dt)
        {
            Vector3 change = velocity - lastVelocity;
            // Мелкие колебания скорости за разгон и торможение не считаем.
            if (change.magnitude > 5f * dt) starting = Vector3.Dot(change, velocity + lastVelocity) > 0f;
            lastVelocity = velocity;

            float damping = Mathf.Lerp(0.95f, 0.2f, bounce);
            float rate = starting ? startCatchUp : stopReturn;
            // Толчок такой силы, чтобы разгон с нуля до полного бега дал как раз push метров.
            offsetSpeed -= change * ((starting ? startPush : stopPush) / (runFull * CameraSpring.KickPeak(rate, damping)));
            CameraSpring.Step(ref offset.x, ref offsetSpeed.x, 0f, rate, damping, dt);
            CameraSpring.Step(ref offset.z, ref offsetSpeed.z, 0f, rate, damping, dt);
            CameraSpring.Step(ref open, ref openSpeed, Openness(velocity), starting ? startOpen : stopClose, damping, dt);
        }
    }
}
