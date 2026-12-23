using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou
{
    /// <summary>
    /// Ветер скорости в игре. Ставить в сцену ничего не нужно: появляется сам там, где есть героиня.
    /// Силу берёт из передачи бега, на переключении вверх даёт порыв. Настройки: Resources/SpeedLines.
    /// Рывку, «Сквозняку» и любому резкому приёму хватит одной строки: SpeedLinesFx.Burst(1f).
    /// </summary>
    [DefaultExecutionOrder(100)] // после шага героини
    public sealed class SpeedLinesFx : MonoBehaviour
    {
        private static SpeedLinesFx instance;

        /// <summary>Сила не меньше этой, даже если героиня стоит. Ставит предпросмотр в инспекторе.</summary>
        public static float Preview;

        private SpeedLinesLook look;
        private SpeedLinesRig rig;
        private PlayerController hero;
        private Camera view;
        private Vector3 way = Vector3.forward;
        private float power, burst, flown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            instance = null;
            Preview = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Prepare()
        {
            SceneManager.sceneLoaded -= Opened;
            SceneManager.sceneLoaded += Opened;
            Opened(default, default);
        }

        private static void Opened(Scene scene, LoadSceneMode mode)
        {
            if (instance != null) return;
            var player = FindFirstObjectByType<PlayerController>();
            if (player == null) return;
            var found = Resources.Load<SpeedLinesLook>("SpeedLines");
            if (found == null || found.shader == null)
            {
                Debug.LogWarning("[Speed] Нет настроек ветра скорости: Assets/VFX/Speed/Resources/SpeedLines.asset");
                return;
            }
            instance = new GameObject("Скорость").AddComponent<SpeedLinesFx>();
            instance.Open(found, player);
        }

        /// <summary>Порыв ветра на весь кадр. Работает и без разгона. power от 0 до 1.</summary>
        public static void Burst(float power)
        {
            if (instance != null) instance.burst = Mathf.Max(instance.burst, Mathf.Clamp01(power));
        }

        private void Open(SpeedLinesLook found, PlayerController player)
        {
            look = found;
            hero = player;
            rig = new SpeedLinesRig(found);
            hero.GearChanged += OnGear;
        }

        private void OnDestroy()
        {
            if (hero != null) hero.GearChanged -= OnGear;
            rig?.Dispose();
            if (instance == this) instance = null;
        }

        private void OnGear(int before, int now)
        {
            if (now > before) Burst(now == hero.TopGear ? look.topBurst : look.burst);
        }

        private void LateUpdate()
        {
            if (hero == null)
            {
                rig?.Set(null, default, default, 0f, 0f, 0f);
                return;
            }
            float dt = Time.deltaTime;
            float goal = Mathf.Max(look.PowerAt(hero.Gear), Preview);
            power = Mathf.MoveTowards(power, goal, dt / Mathf.Max(goal > power ? look.rise : look.fall, 0.01f));
            burst = Mathf.MoveTowards(burst, 0f, dt / Mathf.Max(look.burstTime, 0.01f));

            Vector3 run = hero.PlanarVelocity;
            // Прыжок сдвигает точку схода вслед за полётом, но вполсилы: камеру это не качает, и ветер не должен.
            if (hero.IsAirborne) run.y = hero.VerticalSpeed * 0.5f;
            if (run.sqrMagnitude > 4f) way = Vector3.Slerp(way, run.normalized, 1f - Mathf.Exp(-dt * 18f));
            else if (power <= 0f && burst <= 0f) way = hero.transform.forward;

            if (view == null || !view.isActiveAndEnabled) view = Camera.main;
            float flash = burst * burst * (3f - 2f * burst); // держится, потом быстро гаснет
            // Копим пройденное, а не умножаем время на скорость: на смене передачи струи ускоряются плавно, без скачка.
            flown = Mathf.Repeat(flown + dt * SpeedLinesRig.Flow(look, power, flash), 5000f);
            rig.Set(view, hero.transform.position, way, Mathf.Max(power, flash * 0.8f) * look.amount, flash * look.amount, flown);
        }
    }
}
