using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Красные края экрана. На последней трети здоровья держится слабая красная рамка, и чем ближе смерть, тем она гуще.
    /// Поверх неё каждая потеря вспыхивает, и чем ближе смерть, тем глубже и плотнее вспышка.
    /// Вспышка даётся за каждые 5% здоровья: это один удар обычного врага или секунда таяния на нулевой материальности.
    /// Ставить в сцену ничего не нужно: появляется сам там, где есть PlayerVitals.
    /// </summary>
    [DefaultExecutionOrder(31)]
    public sealed class HurtEdges : MonoBehaviour
    {
        private const float Third = 1f / 3f, Step = 0.05f;    // с какого здоровья и за какую потерю
        private const float Rise = 0.04f, Hold = 0.07f;       // загорается и держится, с
        private static readonly Vector2 Fade = new Vector2(0.45f, 0.9f);     // гаснет, с: на трети и у самой смерти
        private static readonly Vector2 Inner = new Vector2(0.80f, 0.16f);   // где от середины к рамке начинается краснота
        private static readonly Vector2 Outer = new Vector2(1.18f, 0.86f);   // где она уже полная
        private static readonly Vector2 Dense = new Vector2(0.60f, 0.94f);   // плотность на полной
        // Рамка, которая держится, пока здоровья мало: те же три числа, на трети и у самой смерти.
        private static readonly Vector2 StayInner = new Vector2(0.88f, 0.50f), StayOuter = new Vector2(1.25f, 1.08f), StayDense = new Vector2(0.20f, 0.46f);
        private const float Settle = 0.6f;   // за сколько рамка появляется, густеет и уходит, с
        private const float Drift = 0.12f;   // как быстро плывёт её край
        private static readonly Color Red = new Color(0.70f, 0.02f, 0.07f);

        private static readonly int HurtId = Shader.PropertyToID("_Hurt"), StayId = Shader.PropertyToID("_Stay");

        /// <summary>Насколько сейчас горят края, 0–1. По нему шкала здоровья светлеет, иначе красная на красном пропадает.</summary>
        public static float Glow { get; private set; }

        private PlayerVitals vitals;
        private Material material;
        private RawImage sheet;
        private float before = 1f, lost, age = 100f, near, power, grain, stay, stayNear;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Prepare()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Opened;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Opened;
            Opened(default, default);
        }

        private static void Opened(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            var found = FindFirstObjectByType<PlayerVitals>();
            if (found == null || FindFirstObjectByType<HurtEdges>() != null) return;
            var shader = Resources.Load<Shader>("HurtEdges");
            if (shader == null)
            {
                Debug.LogWarning("[Hurt] Нет шейдера Assets/Combat/Resources/HurtEdges.shader");
                return;
            }
            var edges = new GameObject("Красные края").AddComponent<HurtEdges>();
            edges.vitals = found;
            edges.Build(shader);
        }

        private void Build(Shader shader)
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30; // под шкалами: здоровье должно читаться и сквозь красное
            sheet = new GameObject("Края", typeof(RectTransform)).AddComponent<RawImage>();
            sheet.rectTransform.SetParent(transform, false);
            sheet.rectTransform.anchorMin = Vector2.zero;
            sheet.rectTransform.anchorMax = Vector2.one;
            sheet.rectTransform.offsetMin = sheet.rectTransform.offsetMax = Vector2.zero;
            sheet.raycastTarget = false;
            sheet.color = Red;
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            sheet.material = material;
            sheet.enabled = false;
            before = vitals.Health;
        }

        private void OnDestroy()
        {
            Glow = 0f;
            Destroy(material);
        }

        private void LateUpdate()
        {
            if (vitals == null) return;
            float health = vitals.Health;
            if (health > before) lost = 0f; // подлечилась или началась новая вылазка
            else lost += before - health;
            before = health;
            if (health > Third + 0.001f) lost = Mathf.Min(lost, Step); // копится только то, что потеряно на последней трети
            else if (lost >= Step - 0.0005f)
            {
                power = Mathf.Clamp01(0.85f + 0.05f * lost / Step); // удар крупного врага чуть ярче
                near = 1f - Mathf.Clamp01(health / Third);
                grain = Random.Range(0f, 40f);
                // Если прошлая ещё горит, новая начинается с той же яркости, без провала.
                age = age < Rise + Hold + 0.15f ? Rise : 0f;
                lost = 0f;
            }

            age += Time.deltaTime;
            float gone = Mathf.InverseLerp(Rise + Hold, Rise + Hold + Mathf.Lerp(Fade.x, Fade.y, near), age);
            float glow = power * Mathf.Clamp01(age / Rise) * (1f - gone) * (1f - gone);

            // Рамка. На смерти уходит: там героиня осыпается лепестками, красное ей только мешает.
            bool low = health <= Third + 0.001f && !vitals.IsDead;
            stay = Mathf.MoveTowards(stay, low ? 1f : 0f, Time.deltaTime / Settle);
            if (low) stayNear = Mathf.Lerp(stayNear, 1f - Mathf.Clamp01(health / Third), stay <= 0.05f ? 1f : 1f - Mathf.Exp(-Time.deltaTime * 3f / Settle));
            float frame = stay * Mathf.Lerp(StayDense.x, StayDense.y, stayNear);

            sheet.enabled = glow > 0.004f || frame > 0.004f;
            Glow = sheet.enabled ? 1f - (1f - glow) * (1f - frame) : 0f;
            if (!sheet.enabled) return;
            // Вспышка гаснет, отступая к рамке экрана.
            float back = gone * 0.22f;
            material.SetVector(HurtId, new Vector4(Mathf.Lerp(Inner.x, Inner.y, near) + back, Mathf.Lerp(Outer.x, Outer.y, near) + back, Mathf.Lerp(Dense.x, Dense.y, near) * glow, grain));
            material.SetVector(StayId, new Vector4(Mathf.Lerp(StayInner.x, StayInner.y, stayNear), Mathf.Lerp(StayOuter.x, StayOuter.y, stayNear), frame, Time.time * Drift));
        }
    }
}
