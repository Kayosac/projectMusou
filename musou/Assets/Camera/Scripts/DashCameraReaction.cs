using Unity.Cinemachine;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Камера на перекате, на уклонении «Сквозь» и на пропущенном ударе. Взгляд не поворачивается, только сдвиг, отъезд и обзор.
    /// Перекат: на нырке камера отстаёт, потом приседает за героиней и подаётся к ней, а когда та упирается ногой, коротко вздрагивает.
    /// «Сквозь»: камера уходит вбок и поднимается над головами, чтобы был виден и кувырок у врага под ногами, и сам враг, который бьёт пустоту.
    /// </summary>
    [SaveDuringPlay]
    [DisallowMultipleComponent]
    public sealed class DashCameraReaction : MonoBehaviour, ICameraReaction
    {
        [Header("Перекат")]
        [SerializeField, Tooltip("Толчок на нырке")] private CameraFrame push = new CameraFrame { distance = 0.45f, fov = 6f };
        [SerializeField, Tooltip("Кадр, пока она кувыркается")] private CameraFrame roll = new CameraFrame { distance = -0.35f, shift = new Vector3(0f, -0.4f, 0f) };
        [SerializeField, Tooltip("Толчок, когда она упёрлась ногой")] private CameraFrame plant = new CameraFrame { distance = -0.15f, shift = new Vector3(0f, -0.14f, 0f), fov = -3f };
        [SerializeField, Tooltip("Дрожь на том же упоре, градусы")] private float plantShake = 0.25f;
        [SerializeField, Range(0.3f, 6f), Tooltip("Как быстро туда приходит, колебаний в секунду")] private float rollRate = 3f;
        [SerializeField, Range(1f, 8f), Tooltip("Толчки: больше — короче и жёстче")] private float kickRate = 2.4f;

        [Header("Сквозь")]
        [SerializeField, Tooltip("Толчок, когда время завязло")] private CameraFrame slip = new CameraFrame { distance = 0.4f, fov = 9f };
        [SerializeField, Tooltip("Кадр, пока мир вязнет")] private CameraFrame slowFrame = new CameraFrame { distance = 1.1f, shift = new Vector3(0.95f, 1f, 0f), fov = -3f };
        [SerializeField, Range(0.3f, 6f), Tooltip("Как быстро туда приходит, колебаний в секунду")] private float slowSpeed = 2.6f;
        [SerializeField, Range(0.3f, 6f), Tooltip("Как быстро возвращается")] private float returnRate = 1.1f;

        [Header("Пропустила удар")]
        [SerializeField] private CameraFrame struck = new CameraFrame { distance = -0.25f, shift = new Vector3(0f, -0.1f, 0f), roll = 1.2f, fov = -3f };
        [SerializeField, Tooltip("Дрожь, градусы")] private float shake = 0.6f;
        [SerializeField, Tooltip("На сколько кадр швыряет туда же, куда ударили, м")] private float throwBy = 0.22f;
        [SerializeField, Range(0f, 1f), Tooltip("Громкость, если она не пошатнулась: посреди тяжёлого приёма, на бегу, в прыжке")] private float shrug = 0.6f;

        [Header("Характер")]
        [SerializeField, Range(0f, 2f), Tooltip("Общая громкость")] private float strength = 1f;

        private const float KickDamping = 0.6f, ShakeRate = 19f, ShakeTime = 0.25f;

        private PlayerController player;
        private PlayerDash source;
        private CameraFrame place, placeSpeed, low, lowSpeed, kick, kickSpeed;
        private bool slipping, passes;
        private float shaking, clock, along, yaw;

        public void React(PlayerCamera look, float dt, ref CameraFrame frame)
        {
            Listen(look.Player, look.Dash);
            if (source == null) return;
            yaw = look.Yaw;
            if (dt < 0f)
            {
                place = placeSpeed = low = lowSpeed = kick = kickSpeed = new CameraFrame();
                slipping = false;
                shaking = 0f;
                return;
            }

            if (slipping && WorldTime.Pace > 0.6f) slipping = false;
            if (source.Leads) passes = source.IsThrough;
            // Враг закрывает героиню, только если она прокатилась сквозь него от камеры. Поперёк кадра отходить вбок незачем.
            along = !passes ? 0f : Mathf.Abs(Mathf.Cos(Mathf.DeltaAngle(look.Yaw, Mathf.Atan2(source.Way.x, source.Way.z) * Mathf.Rad2Deg) * Mathf.Deg2Rad));
            var target = new CameraFrame();
            if (slipping)
            {
                target = slowFrame * strength;
                target.shift.x *= along;
                target.shift.y *= Mathf.Lerp(0.5f, 1f, along);
            }
            CameraSpring.Step(ref place, ref placeSpeed, target, slipping ? slowSpeed : returnRate, 0.9f, dt);
            CameraSpring.Step(ref low, ref lowSpeed, source.IsDashing && !slipping ? roll * strength : new CameraFrame(), rollRate, 0.9f, dt);
            CameraSpring.Step(ref kick, ref kickSpeed, new CameraFrame(), kickRate, KickDamping, dt);
            shaking *= Mathf.Exp(-4f * dt / ShakeTime);
            clock += dt * ShakeRate;

            frame += place + low + kick;
            frame.nod += Noise(5f) * shaking;
            frame.roll += Noise(17f) * shaking;
        }

        private void OnDash() => Kick(push, 1f);

        private void OnPlant()
        {
            Kick(plant, 1f);
            shaking = Mathf.Max(shaking, plantShake * strength);
        }

        private void OnSlip(EnemyBody enemy)
        {
            slipping = true;
            Kick(slip, 1f);
        }

        private void OnStruck(Vector3 way)
        {
            // Удар слева и справа, спереди и сзади видно и по самому кадру: он кренится и едет в ту же сторону.
            Vector3 seen = Quaternion.Euler(0f, -yaw, 0f) * way;
            CameraFrame peak = struck;
            peak.shift.x += seen.x * throwBy;
            peak.distance -= seen.z * throwBy;
            peak.roll *= seen.x < 0f ? 1f : -1f;
            float power = player.IsOut ? 1f : shrug;
            Kick(peak, power);
            shaking = Mathf.Max(shaking, shake * power * strength);
        }

        private void Kick(CameraFrame peak, float power) => kickSpeed += peak * (power * strength / CameraSpring.KickPeak(kickRate, KickDamping));

        private float Noise(float seed) => Mathf.PerlinNoise(clock, seed) * 2f - 1f;

        private void Listen(PlayerController hero, PlayerDash dodge)
        {
            if (dodge == source && hero == player) return;
            if (player != null) player.Struck -= OnStruck;
            if (source != null)
            {
                source.Dashed -= OnDash;
                source.Slipped -= OnSlip;
                source.Planted -= OnPlant;
            }
            player = hero;
            source = dodge;
            if (player != null) player.Struck += OnStruck;
            if (source == null) return;
            source.Dashed += OnDash;
            source.Slipped += OnSlip;
            source.Planted += OnPlant;
        }

        private void OnDestroy() => Listen(null, null);
    }
}
