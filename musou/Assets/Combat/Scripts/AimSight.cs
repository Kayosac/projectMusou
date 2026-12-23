using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Перекрестие: просто четыре кремовые палки, без контура, точки и смены цвета. Влетают из-за краёв кадра, по дуге сходятся
    /// к центру и дальше не спеша крутятся против часовой. От выстрела разлетаются.
    /// Ставить в сцену ничего не нужно: появляется сам там, где есть PlayerAim.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class AimSight : MonoBehaviour
    {
        // Размеры в точках экрана высотой 1080, углы в градусах, плюс — против часовой.
        private const float Gap = 20f, Length = 15f, Thick = 3f;       // собранное перекрестие: от центра до чёрточки, её длина и толщина
        private const float Fly = 0.34f, Stagger = 0.03f, Long = 190f; // сколько летит, на сколько каждая следующая позже, какой длины на лету
        private const float Swirl = 75f, Spin = 28f;                   // дуга на подлёте и медленное вращение, градусов в секунду
        private const float Leave = 0.2f, Scatter = 190f;              // уход: за сколько гаснет и как далеко разлетается

        private PlayerAim aim;
        private PlayerCombat combat;
        private CanvasGroup group;
        private readonly RectTransform[] ticks = new RectTransform[4];
        private float flown, left = 1f, turn, kick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Prepare()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Opened;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Opened;
            Opened(default, default);
        }

        private static void Opened(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            var found = FindFirstObjectByType<PlayerAim>();
            if (found == null || FindFirstObjectByType<AimSight>() != null) return;
            var sight = new GameObject("Прицел").AddComponent<AimSight>();
            sight.aim = found;
            sight.combat = found.GetComponent<PlayerCombat>();
            sight.Build();
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = group.interactable = false;

            for (int i = 0; i < 4; i++) ticks[i] = Tick();
            combat.Contacted += OnContact;
        }

        private void OnDestroy()
        {
            if (combat != null) combat.Contacted -= OnContact;
        }

        private RectTransform Tick()
        {
            var tick = new GameObject("Tick", typeof(RectTransform));
            tick.transform.SetParent(transform, false);
            var image = tick.AddComponent<Image>();
            image.color = UiPalette.Cream;
            image.raycastTarget = false;
            return (RectTransform)tick.transform;
        }

        private void OnContact(string strike, int index, int victims)
        {
            if (strike == PlayerCombat.AimShot) kick = victims > 0 ? 1f : 0.6f;
        }

        private void LateUpdate()
        {
            if (aim == null) return;
            float dt = Time.deltaTime;
            if (combat.IsAiming)
            {
                if (left > 0f) flown = turn = kick = 0f; // новый прицел, чёрточки снова за кадром
                left = 0f;
                flown += dt;
            }
            else if (left < 1f)
            {
                left = Mathf.Min(left + dt / Leave, 1f);
                if (left >= 1f) flown = 0f;
            }
            group.alpha = flown > 0f ? 1f - left * left : 0f;
            if (flown <= 0f) return;

            kick *= Mathf.Exp(-7f * dt);
            turn += (Spin + 260f * kick) * dt;

            Vector2 half = ((RectTransform)transform).rect.size * 0.5f;
            for (int i = 0; i < 4; i++)
            {
                float u = Mathf.Clamp01((flown - Stagger * i) / Fly), ease = 1f - Mathf.Pow(1f - u, 4f);
                float angle = (90f * i + turn - Swirl * (1f - ease)) * Mathf.Deg2Rad;
                var way = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle));
                // Стартует ровно из-за края: в свою сторону до рамки у каждой разное расстояние.
                float edge = Mathf.Min(half.x / Mathf.Max(Mathf.Abs(way.x), 0.001f), half.y / Mathf.Max(Mathf.Abs(way.y), 0.001f)) + Long * 0.5f;
                float bounce = 7f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((flown - Stagger * i - Fly * 0.75f) / 0.22f)); // на подлёте чуть проскакивает к центру
                float gap = Mathf.Lerp(edge, Gap, ease) - bounce + 46f * kick + Scatter * left * left;
                float length = Mathf.Lerp(Long, Length, ease) + 26f * kick;
                ticks[i].anchoredPosition = way * gap;
                ticks[i].localRotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg);
                ticks[i].sizeDelta = new Vector2(Thick, length);
            }
        }
    }
}
