using Unity.Cinemachine;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Камера на передачах бега. Чем выше передача, тем шире обзор (сколько именно, записано в передаче на Player.prefab).
    /// На последней камера прижимается к земле. На переключении камера получает толчок, а когда героиня сносит врагов телом, коротко вздрагивает и приподнимается над толпой.
    /// </summary>
    [SaveDuringPlay]
    [DisallowMultipleComponent]
    public sealed class GearCameraReaction : MonoBehaviour, ICameraReaction
    {
        [Header("Передача")]
        [SerializeField, Range(0.3f, 6f), Tooltip("Как быстро раскрывается обзор, колебаний в секунду")] private float openRate = 2f;
        [SerializeField, Range(0.3f, 6f), Tooltip("Как быстро закрывается, когда разгон сгорел")] private float closeRate = 1.1f;
        [SerializeField, Tooltip("Толчок на переключении вверх")] private CameraFrame kick = new CameraFrame { distance = 0.45f, nod = -0.8f, fov = 3.5f };
        [SerializeField, Tooltip("Во сколько раз сильнее толчок на последней передаче")] private float topKick = 1.5f;
        [SerializeField, Range(1f, 8f), Tooltip("Больше — толчок короче и жёстче")] private float kickRate = 2.4f;

        [SerializeField, Tooltip("Кадр на последней передаче: ниже и ближе к земле, чтобы пол летел навстречу")] private CameraFrame topFrame = new CameraFrame { distance = -0.6f, tilt = -5f, shift = new Vector3(0f, -0.12f, 0f) };
        [SerializeField, Tooltip("Мелкая дрожь на последней передаче, градусы")] private float rumble = 0.12f;

        [Header("Кегли")]
        [SerializeField, Tooltip("Дрожь от одного врага, градусы")] private float shakePerEnemy = 0.45f;
        [SerializeField, Tooltip("Сильнее этого не трясёт, сколько бы врагов ни снесла, градусы")] private float shakeLimit = 1.1f;
        [SerializeField, Tooltip("За сколько секунд стихает")] private float shakeTime = 0.22f;
        [SerializeField, Tooltip("Колебаний в секунду")] private float shakeRate = 19f;

        [SerializeField, Tooltip("Пока сносит, камера приподнимается над толпой: иначе влетает в неё следом и теряет героиню")] private CameraFrame above = new CameraFrame { distance = 0.4f, tilt = 9f };
        [SerializeField, Tooltip("Сколько секунд после последнего снесённого камера держится наверху")] private float aboveTime = 0.45f;
        [SerializeField, Range(0.3f, 6f), Tooltip("Как быстро поднимается")] private float riseRate = 2.2f;

        private const float KickDamping = 0.6f;

        private PlayerController player;
        private PlayerRam ram;
        private CameraFrame push, pushSpeed, rise, riseSpeed, low, lowSpeed;
        private float view, viewSpeed, shake, clock, sinceHit = 99f, buzz;

        public void React(PlayerCamera look, float dt, ref CameraFrame frame)
        {
            Listen(look.Player);
            if (player == null) return;
            if (dt < 0f)
            {
                push = pushSpeed = rise = riseSpeed = lowSpeed = new CameraFrame();
                low = player.IsBullet ? topFrame : new CameraFrame();
                sinceHit = 99f;
                view = player.GearView;
                viewSpeed = shake = 0f;
            }
            else if (dt > 0f)
            {
                float target = player.GearView;
                CameraSpring.Step(ref view, ref viewSpeed, target, target > view ? openRate : closeRate, 0.8f, dt);
                bool top = player.IsBullet;
                CameraSpring.Step(ref low, ref lowSpeed, top ? topFrame : new CameraFrame(), top ? openRate : closeRate, 0.8f, dt);
                buzz = Mathf.MoveTowards(buzz, top && !player.IsAirborne ? rumble : 0f, dt * 0.6f);
                CameraSpring.Step(ref push, ref pushSpeed, new CameraFrame(), kickRate, KickDamping, dt);
                bool plowing = (sinceHit += dt) < aboveTime;
                CameraSpring.Step(ref rise, ref riseSpeed, plowing ? above : new CameraFrame(), plowing ? riseRate : closeRate, 0.9f, dt);
                shake *= Mathf.Exp(-4f * dt / Mathf.Max(shakeTime, 0.01f));
                clock += dt * shakeRate;
            }
            frame += push + rise + low;
            frame.fov += view;
            frame.nod += Noise(3f) * (shake + buzz);
            frame.roll += Noise(11f) * (shake + buzz);
        }

        private float Noise(float seed) => Mathf.PerlinNoise(clock, seed) * 2f - 1f;

        private void OnGear(int before, int now)
        {
            if (now <= before) return;
            float power = now == player.TopGear ? topKick : 1f;
            pushSpeed += kick * (power / CameraSpring.KickPeak(kickRate, KickDamping));
        }

        private void OnHit(int victims)
        {
            sinceHit = 0f;
            shake = Mathf.Min(shake + shakePerEnemy * victims, shakeLimit);
        }

        private void Listen(PlayerController source)
        {
            if (source == player) return;
            if (player != null) player.GearChanged -= OnGear;
            if (ram != null) ram.Hit -= OnHit;
            player = source;
            ram = player != null ? player.GetComponent<PlayerRam>() : null;
            if (player != null) player.GearChanged += OnGear;
            if (ram != null) ram.Hit += OnHit;
        }

        private void OnDestroy() => Listen(null);
    }
}
