using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Здоровье одной тонкой полоской внизу и заряды ПКМ точками рядом: гаснут по одной. Материальности здесь нет, она видна по самой героине.
    /// F3 выключает урон и таяние, чтобы спокойно гонять тестовый уровень: полоска тогда бледная.
    /// Ставить в сцену ничего не нужно: появляется сам там, где есть PlayerVitals.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class VitalsHud : MonoBehaviour
    {
        // Размеры в точках экрана высотой 1080.
        private const float Wide = 420f, Thick = 4f, Low = 46f;   // полоска: длина, толщина, высота над краем
        private const float Dot = 9f, Gap = 16f, Aside = 24f;     // точка, шаг между ними, отступ от полоски
        private const float LagWait = 0.35f, LagRate = 0.5f;      // потерянное здоровье висит красным и сходит, доля в секунду
        private static readonly Color Lost = new Color(0.8f, 0.05f, 0.12f), Under = new Color(0f, 0f, 0f, 0.38f); // подложка: белое должно читаться и на белом уровне

        private PlayerVitals vitals;
        private PlayerCharges charges;
        private CanvasGroup group;
        private RectTransform fill, lag, row;
        private Image[] dots;
        private Texture2D round;
        private Sprite disc;
        private AudioSource voice;
        private AudioClip click;
        private float lagging = 1f, before = 1f, wait, shake;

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
            var hud = new GameObject("Здоровье и заряды").AddComponent<VitalsHud>();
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

            RectTransform under = Bar("Подложка", Under);
            under.sizeDelta = new Vector2(Wide + 2f, Thick + 2f);
            under.anchoredPosition += Vector2.left;
            lag = Bar("Потеряно", Lost);
            fill = Bar("Здоровье", Color.white);
            if (charges == null) return;

            round = Disc(32);
            disc = Sprite.Create(round, new Rect(0f, 0f, round.width, round.height), Vector2.one * 0.5f);
            row = Box("Заряды", transform);
            dots = new Image[charges.Most];
            for (int i = 0; i < dots.Length; i++)
            {
                var at = new Vector2(Wide * 0.5f + Aside + Gap * i, 0f);
                Round(at, Dot + 2f, Under);
                dots[i] = Round(at, Dot, Color.white);
            }
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
            click = Click();
            charges.Dry += OnDry;
        }

        private void OnDestroy()
        {
            if (charges != null) charges.Dry -= OnDry;
            Destroy(disc);
            Destroy(round);
            Destroy(click);
        }

        private static RectTransform Box(string name, Transform parent)
        {
            var box = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            box.SetParent(parent, false);
            bool top = parent.GetComponent<Canvas>() != null;
            box.anchorMin = box.anchorMax = new Vector2(0.5f, top ? 0f : 0.5f);
            box.anchoredPosition = new Vector2(0f, top ? Low : 0f);
            return box;
        }

        private RectTransform Bar(string name, Color color)
        {
            RectTransform bar = Box(name, transform);
            bar.pivot = new Vector2(0f, 0.5f);
            bar.anchoredPosition = new Vector2(-Wide * 0.5f, Low);
            bar.sizeDelta = new Vector2(Wide, Thick);
            var image = bar.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return bar;
        }

        private Image Round(Vector2 at, float size, Color color)
        {
            RectTransform dot = Box("Заряд", row);
            dot.anchoredPosition = at;
            dot.sizeDelta = Vector2.one * size;
            var image = dot.gameObject.AddComponent<Image>();
            image.sprite = disc;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Texture2D Disc(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float far = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f).magnitude;
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(size * 0.5f - 0.5f - far)));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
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
            float dt = Time.deltaTime, health = vitals.Health;
            group.alpha = Mathf.MoveTowards(group.alpha, vitals.IsDead ? 0f : vitals.Mortal ? 1f : 0.3f, dt / 0.4f);

            if (health < before) wait = LagWait;
            before = health;
            wait -= dt;
            if (lagging < health) lagging = health;
            else if (wait <= 0f) lagging = Mathf.MoveTowards(lagging, health, LagRate * dt);
            fill.sizeDelta = new Vector2(Wide * health, Thick);
            lag.sizeDelta = new Vector2(Wide * lagging, Thick);

            if (dots == null) return;
            for (int i = 0; i < dots.Length; i++) dots[i].color = new Color(1f, 1f, 1f, Mathf.Lerp(dots[i].color.a, i < charges.Left ? 1f : 0f, 1f - Mathf.Exp(-22f * dt)));
            shake = Mathf.MoveTowards(shake, 0f, dt / 0.22f);
            row.anchoredPosition = new Vector2(5f * shake * Mathf.Sin(Time.time * 75f), Low);
        }
    }
}
