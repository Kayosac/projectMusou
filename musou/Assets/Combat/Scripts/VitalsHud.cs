using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Три тонкие шкалы в левом верхнем углу, просто прямоугольники одной толщины: кремовая материальность на треть экрана, под ней короче красное здоровье,
    /// под ним кремовые заряды ПКМ, каждый своим куском. Подложки нет: что потеряно, того не видно. Потраченный заряд растёт заново.
    /// F3 выключает урон и таяние, чтобы спокойно гонять тестовый уровень: шкалы тогда бледные.
    /// Ставить в сцену ничего не нужно: появляется сам там, где есть PlayerVitals.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class VitalsHud : MonoBehaviour
    {
        // Длина материальности — доля ширины экрана, здоровья — доля материальности, зарядов — доля здоровья.
        private const float Matter = 1f / 3f, Health = 0.7f, Charges = 0.8f;
        // Остальное в точках экрана высотой 1080: отступ от угла, толщина каждой шкалы, просвет между ними и между зарядами.
        private const float Corner = 36f, Thick = 6f, Gap = 6f, Split = 6f;
        private const float Quick = 24f;     // как быстро шкала догоняет число, больше — резче
        private const float Unready = 0.45f; // заряд, который ещё возвращается, бледнее готового
        private static readonly Color MatterColor = UiPalette.Cream, HealthColor = UiPalette.Red, ChargeColor = UiPalette.Cream;
        private static readonly Color HurtColor = UiPalette.Cream; // здоровье, пока края экрана горят красным: красная шкала на них не видна

        private PlayerVitals vitals;
        private PlayerCharges charges;
        private CanvasGroup group;
        private RectTransform frame, matter, health;
        private Image blood;
        private Image[] rounds;
        private AudioSource voice;
        private AudioClip click;
        private float matterShown = 1f, healthShown = 1f, roundsShown, shake;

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
            if (found == null || FindFirstObjectByType<VitalsHud>() != null) return;
            var hud = new GameObject("Материальность, здоровье, заряды").AddComponent<VitalsHud>();
            hud.vitals = found;
            hud.charges = found.GetComponent<PlayerCharges>();
            hud.Build();
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            group = gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            frame = (RectTransform)transform;

            matter = Bar("Материальность", MatterColor).rectTransform;
            blood = Bar("Здоровье", HealthColor);
            health = blood.rectTransform;
            if (charges == null) return;

            Load();
            roundsShown = charges.Left;
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
            click = Click();
            charges.Dry += OnDry;
        }

        /// <summary>По куску на заряд. Модуль базы прибавил зарядов — куски становятся мельче, а вся шкала остаётся той же длины.</summary>
        private void Load()
        {
            if (rounds != null) foreach (Image old in rounds) Destroy(old.gameObject);
            rounds = new Image[charges.Most];
            for (int i = 0; i < rounds.Length; i++) rounds[i] = Bar("Заряд", ChargeColor);
        }

        private void OnDestroy()
        {
            if (charges != null) charges.Dry -= OnDry;
            Destroy(click);
        }

        /// <summary>Прямоугольник, прижатый к левому верхнему углу: левый край стоит, убывает правый.</summary>
        private Image Bar(string name, Color color)
        {
            var bar = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            RectTransform box = bar.rectTransform;
            box.SetParent(transform, false);
            box.anchorMin = box.anchorMax = box.pivot = Vector2.up;
            bar.color = color;
            bar.raycastTarget = false;
            return bar;
        }

        private static void Place(RectTransform bar, float left, float top, float wide)
        {
            bar.anchoredPosition = new Vector2(left, -top);
            bar.sizeDelta = new Vector2(wide, Thick);
        }

        /// <summary>Боёк по пустой гильзе. Других звуков в игре пока нет, поэтому и этот делаем кодом.</summary>
        private static AudioClip Click()
        {
            const int rate = 44100;
            var samples = new float[rate * 6 / 100];
            var random = new System.Random(5);
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate, second = t - 0.021f; // взвёлся и ударил
                float tick = Mathf.Exp(-t * 420f) * 0.5f, tock = second > 0f ? Mathf.Exp(-second * 260f) : 0f;
                float ring = Mathf.Sin(t * 2f * Mathf.PI * 2350f) * 0.45f + Mathf.Sin(t * 2f * Mathf.PI * 3900f) * 0.2f;
                samples[i] = ((float)random.NextDouble() * 2f - 1f) * 0.35f * (tick + tock) + ring * (tick * 0.6f + tock);
            }
            var clip = AudioClip.Create("Сухой щелчок", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDry()
        {
            shake = 1f;
            voice.PlayOneShot(click, 0.5f);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F3)) vitals.Mortal = !vitals.Mortal;
        }

        private void LateUpdate()
        {
            if (vitals == null) return;
            float dt = Time.deltaTime, near = 1f - Mathf.Exp(-Quick * dt);
            group.alpha = Mathf.MoveTowards(group.alpha, vitals.IsDead ? 0f : vitals.Mortal ? 1f : 0.3f, dt / 0.4f);
            matterShown = Mathf.Lerp(matterShown, vitals.Materiality, near);
            healthShown = Mathf.Lerp(healthShown, vitals.Health, near);

            float wide = frame.rect.width * Matter, top = Corner;
            Place(matter, Corner, top, wide * matterShown);
            top += Thick + Gap;
            wide *= Health;
            Place(health, Corner, top, wide * healthShown);
            blood.color = Color.Lerp(HealthColor, HurtColor, Mathf.Sqrt(HurtEdges.Glow));
            if (rounds == null) return;
            if (rounds.Length != charges.Most) Load();

            top += Thick + Gap;
            wide *= Charges;
            shake = Mathf.MoveTowards(shake, 0f, dt / 0.22f);
            float left = Corner + 5f * shake * Mathf.Sin(Time.time * 75f), one = (wide - Split * (rounds.Length - 1)) / rounds.Length;
            roundsShown = Mathf.Lerp(roundsShown, charges.Left + charges.Filling, near);
            for (int i = 0; i < rounds.Length; i++)
            {
                // Первым уходит дальний от угла, он же возвращается последним.
                Place(rounds[i].rectTransform, left + (one + Split) * i, top, one * Mathf.Clamp01(roundsShown - i));
                Color color = ChargeColor;
                if (i >= charges.Left) color.a = Unready;
                rounds[i].color = color;
            }
        }
    }
}
