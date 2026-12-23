using UnityEngine;
using UnityEngine.SceneManagement;

namespace Musou
{
    /// <summary>
    /// Пыль из-под ног героини. Ставить в сцену ничего не нужно: появляется сама там, где есть PlayerController.
    /// Шаги, остановка с заносом, разворот, старт с места, смена передачи, прыжок и приземление. Настройки: Resources/Dust.
    /// Рывку и любому резкому приёму хватит одной строки: DustFx.Kick(где, скорость, сила) или DustFx.Ring(где, скорость, сила).
    /// </summary>
    [DefaultExecutionOrder(100)] // после PlayerFeet: стопы уже стоят на настоящей земле
    public sealed class DustFx : MonoBehaviour
    {
        private const float StepFrom = 2f;  // медленнее этого пыль не поднять, м/с
        private const float SoftLanding = 4f; // спуск со ступеньки не считается приземлением, м/с

        private static DustFx instance;

        private DustSystem system;
        private DustSteps steps;
        private PlayerController hero;
        private PlayerCombat combat;
        private bool wasAir, wasRest = true;
        private float fall;
        private int warm;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() => instance = null;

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
            var found = Resources.Load<DustLook>("Dust");
            if (found == null || found.shader == null)
            {
                Debug.LogWarning("[Dust] Нет настроек пыли: Assets/VFX/Dust/Resources/Dust.asset");
                return;
            }
            instance = new GameObject("Пыль").AddComponent<DustFx>();
            instance.Open(found, player);
        }

        /// <summary>Клуб назад от направления движения. power от 0 до 1.</summary>
        public static void Kick(Vector3 at, Vector3 run, float power)
        {
            if (instance != null) instance.system.Kick(at, run, power);
        }

        /// <summary>Кольцо по земле. power от 0 до 1, можно больше.</summary>
        public static void Ring(Vector3 at, Vector3 run, float power)
        {
            if (instance != null) instance.system.Ring(at, run, power);
        }

        private void Open(DustLook look, PlayerController player)
        {
            hero = player;
            combat = player.GetComponent<PlayerCombat>();
            steps = new DustSteps(player.transform, player.GetComponentInChildren<Animator>());
            system = new DustSystem(look) { Wet = at => look.dryOnly && BloodFx.WetAt(at) > 0.5f };
            hero.GearChanged += OnGear;
        }

        private void OnDestroy()
        {
            if (hero != null) hero.GearChanged -= OnGear;
            system?.Dispose();
            if (instance == this) instance = null;
        }

        private void OnGear(int before, int now)
        {
            if (now > before && !hero.IsAirborne) system.Kick(hero.transform.position, hero.PlanarVelocity, (float)now / Mathf.Max(hero.TopGear, 1));
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (hero != null && dt > 0f) Watch(dt);
            system.Tick(dt);
            system.Draw(hero != null ? hero.transform.position : transform.position, warm < 3);
            if (warm < 3) warm++;
        }

        private void Watch(float dt)
        {
            Vector3 at = hero.transform.position, run = hero.PlanarVelocity;
            float speed = run.magnitude;
            bool air = hero.IsAirborne;
            if (air)
            {
                if (!wasAir)
                {
                    fall = 0f;
                    if (hero.IsJumping) system.Ring(at, run, 0.45f);
                }
                fall = Mathf.Max(fall * 0.9f, -hero.VerticalSpeed); // на касании скорость уже погашена, помним последнюю
                wasAir = true;
                return;
            }
            if (wasAir)
            {
                wasAir = false;
                steps.Reset();
                if (fall > SoftLanding) system.Ring(at, run, Mathf.InverseLerp(SoftLanding, 17f, fall) * 1.1f);
            }

            // «Сквозняк» — тоже занос: она скользит сквозь строй на голени.
            if (hero.IsSliding || hero.IsTurning || combat != null && combat.IsDrafting)
            {
                system.Skid(steps.Place(0), run, 0.5f, dt);
                system.Skid(steps.Place(1), run, 0.5f, dt);
                steps.Reset();
                wasRest = false;
                return;
            }

            if (speed < 1f) wasRest = true;
            else if (wasRest && speed > 6f)
            {
                wasRest = false;
                system.Kick(at, run, 0.2f);
            }
            float power = Mathf.InverseLerp(6f, 20f, speed);
            for (int i = 0; i < 2; i++)
                if (steps.Lands(i, speed, dt) && speed > StepFrom) system.Step(steps.Place(i), run, power);
        }
    }
}
