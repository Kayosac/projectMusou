using Unity.Cinemachine;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Камера на прыжке. Идёт не по времени, а по вертикальной скорости, как и сама «пуля» в PlayerFlight,
    /// поэтому низкий прыжок, прыжок с обрыва и прыжок на уступ сами получаются разными:
    /// — присед: камера приседает вместе с героиней;
    /// — взлёт: героиня вырывается вверх, камера остаётся внизу и смотрит на неё снизу;
    /// — верхняя точка: чуть отъезжает;
    /// — падение: поднимается над ней и смотрит вниз, видно, куда приземляться;
    /// — касание: толчок по силе удара об землю.
    /// Высоту показывает сдвигом, а не поворотом: от наклонов кадра на каждом прыжке автора укачивало.
    /// </summary>
    [SaveDuringPlay]
    [DisallowMultipleComponent]
    public sealed class JumpCameraReaction : MonoBehaviour, ICameraReaction
    {
        [Header("Кадры")]
        [SerializeField, Tooltip("Присед перед прыжком")] private CameraFrame squat = new CameraFrame { distance = -0.2f, shift = new Vector3(0f, -0.08f, 0f), fov = -1f };
        [SerializeField, Tooltip("Взлёт на полной скорости")] private CameraFrame up = new CameraFrame { tilt = -4f, shift = new Vector3(0f, -0.5f, 0f), fov = 1f };
        [SerializeField, Tooltip("Верхняя точка")] private CameraFrame top = new CameraFrame { distance = 0.4f, tilt = -1f, shift = new Vector3(0f, -0.5f, 0f), fov = 1f };
        [SerializeField, Tooltip("Падение на той же скорости, что и взлёт. Если летит быстрее, кадр уходит ещё дальше")] private CameraFrame down = new CameraFrame { distance = 0.3f, tilt = 5f, shift = new Vector3(0f, -0.1f, 0f), fov = 2f };

        [Header("Толчки")]
        [SerializeField, Tooltip("Отрыв от земли")] private CameraFrame launch = new CameraFrame { shift = new Vector3(0f, -0.2f, -0.1f), fov = 1f };
        [SerializeField, Tooltip("Приземление после обычного прыжка. После падения с высоты сильнее")] private CameraFrame landing = new CameraFrame { shift = new Vector3(0f, -0.18f, 0f), nod = 0.8f, fov = -1f };
        [SerializeField, Tooltip("Дрожь при приземлении, градусы")] private float shake = 0.12f;
        [SerializeField, Tooltip("Во сколько раз сильнее самое тяжёлое приземление")] private float hardest = 1.5f;

        [Header("Характер")]
        [SerializeField, Range(0f, 2f), Tooltip("Общая громкость")] private float strength = 1f;
        [SerializeField, Range(0.5f, 6f), Tooltip("Как быстро камера переходит между кадрами, колебаний в секунду")] private float moveRate = 2f;
        [SerializeField, Range(0.5f, 6f), Tooltip("Как быстро возвращается после приземления")] private float returnRate = 2f;
        [SerializeField, Range(1f, 8f), Tooltip("Толчки: больше — короче и жёстче")] private float kickRate = 3.2f;
        [SerializeField, Tooltip("Сошла с края без прыжка: столько секунд камера не замечает, чтобы не дёргаться на ступеньках")] private float ledge = 0.2f;

        private const float KickDamping = 0.6f, ShakeRate = 18f, ShakeTime = 0.28f, SoftLanding = 5f;

        private PlayerController player;
        private CameraFrame place, placeSpeed, kick, kickSpeed;
        private bool wasAir, wasJump;
        private float airTime, impact, shaking, clock;

        public void React(PlayerCamera look, float dt, ref CameraFrame frame)
        {
            player = look.Player;
            if (player == null) return;
            if (dt < 0f)
            {
                place = placeSpeed = kick = kickSpeed = new CameraFrame();
                wasAir = wasJump = false;
                airTime = impact = shaking = 0f;
                return;
            }

            bool air = player.IsAirborne;
            if (player.IsJumping && !wasJump) Kick(launch, 1f);
            if (wasAir && !air) Land();
            if (air) impact = Mathf.Max(-player.VerticalSpeed, 0f);
            airTime = air ? airTime + dt : 0f;
            wasAir = air;
            wasJump = player.IsJumping;

            CameraSpring.Step(ref place, ref placeSpeed, Target(air) * strength, air || player.IsCrouching ? moveRate : returnRate, 0.9f, dt);
            CameraSpring.Step(ref kick, ref kickSpeed, new CameraFrame(), kickRate, KickDamping, dt);
            shaking *= Mathf.Exp(-4f * dt / ShakeTime);
            clock += dt * ShakeRate;

            frame += place + kick;
            frame.nod += Noise(5f) * shaking;
            frame.roll += Noise(17f) * shaking;
        }

        private CameraFrame Target(bool air)
        {
            if (player.IsCrouching) return squat;
            if (!air || player.Floats) return new CameraFrame(); // висит в прицеле: кадр ведёт AimCameraReaction
            // 1 на отрыве, 0 в верхней точке, −1 перед самой землёй. Меняется равномерно, поэтому камера идёт плавной дугой.
            float n = Mathf.Clamp(player.VerticalSpeed / player.TakeoffSpeed, -1.5f, 1f);
            CameraFrame target = top + ((n > 0f ? up : down) + top * -1f) * Mathf.Abs(n);
            return player.IsJumping ? target : target * Mathf.SmoothStep(0f, 1f, (airTime - ledge) / 0.25f);
        }

        private void Land()
        {
            if (impact < SoftLanding) return; // сошла со ступеньки
            float power = Mathf.Min(impact / player.TakeoffSpeed, hardest);
            Kick(landing, power);
            shaking = Mathf.Max(shaking, shake * power * strength);
        }

        private void Kick(CameraFrame peak, float power) => kickSpeed += peak * (power * strength / CameraSpring.KickPeak(kickRate, KickDamping));

        private float Noise(float seed) => Mathf.PerlinNoise(clock, seed) * 2f - 1f;
    }
}
