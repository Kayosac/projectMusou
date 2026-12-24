using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Куда бежать и сколько осталось. У каждого испытания свой значок: кольцо, которое заполняется вместе с кругом. Вдали он висит над местом
    /// или прилипает к краю экрана, под ним расстояние. Внутри круга встаёт вверху посередине, и в нём видно, сколько осталось убить.
    /// Когда открылся выход, остаётся один его значок. Над всем этим, вверху посередине, таймер вылазки. Ставит ShoreRun.
    /// </summary>
    [DefaultExecutionOrder(1200)] // после камеры
    public sealed class RunHud : MonoBehaviour
    {
        // Точки экрана высотой 1080.
        private const float Size = 46f, Big = 92f, Top = 126f, PlateTall = 28f;
        private const float ClockTop = 44f, ClockSize = 44f;
        private static readonly Vector4 Edges = new Vector4(70f, 70f, 104f, 215f); // поля слева, справа, сверху и снизу: внизу плашка уровней
        private static readonly Color Disc = UiPalette.Clear(UiPalette.Graphite, 0.72f), Track = UiPalette.Clear(UiPalette.Cream, 0.22f);

        private sealed class Mark
        {
            public RectTransform Box, Plate;
            public CanvasGroup Group;
            public Image Fill;
            public TextMeshProUGUI Far, Left;
            public float Grown, Beat;
            public int Told = -1;
            public string Said;
        }

        private readonly List<Mark> marks = new List<Mark>();
        private ShoreRun run;
        private Mark exit;
        private TextMeshProUGUI clock;
        private int shownLeft = -1;
        private RectTransform sheet;
        private Texture2D disc, ring;
        private Sprite discLook, ringLook;

        public static RunHud Make(ShoreRun run)
        {
            var hud = new GameObject("Значки испытаний").AddComponent<RunHud>();
            hud.run = run;
            hud.Build();
            return hud;
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 35; // под шкалами и окном выбора
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            sheet = (RectTransform)transform;
            discLook = Round(0f, out disc);
            ringLook = Round(0.76f, out ring);
            exit = Make("Выход", UiPalette.Cream, UiPalette.Graphite);
            clock = UiKit.Text(transform, ClockSize, UiPalette.Cream, TextAlignmentOptions.Center, true);
            clock.name = "Таймер";
            clock.rectTransform.anchorMin = clock.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            clock.rectTransform.sizeDelta = new Vector2(300f, ClockSize * 1.4f);
            clock.rectTransform.anchoredPosition = new Vector2(0f, -ClockTop);
        }

        private void OnDestroy()
        {
            Destroy(discLook);
            Destroy(ringLook);
            Destroy(disc);
            Destroy(ring);
        }

        /// <summary>Круг или кольцо с мягким краем. hole — радиус дырки в долях всего радиуса.</summary>
        private static Sprite Round(float hole, out Texture2D map)
        {
            const int size = 192;
            map = new Texture2D(size, size, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            const float full = size * 0.5f - 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float far = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f).magnitude;
                    float a = Mathf.Clamp01(full - far + 0.5f) * (hole > 0f ? Mathf.Clamp01(far - full * hole + 0.5f) : 1f);
                    map.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            map.Apply(true, true);
            return Sprite.Create(map, new Rect(0f, 0f, size, size), Vector2.one * 0.5f);
        }

        private Mark Make(string title, Color color, Color words)
        {
            var box = new GameObject(title, typeof(RectTransform));
            box.transform.SetParent(transform, false);
            var mark = new Mark { Box = (RectTransform)box.transform, Group = box.AddComponent<CanvasGroup>() };
            mark.Box.sizeDelta = Vector2.one * Size;
            mark.Group.blocksRaycasts = mark.Group.interactable = false;
            mark.Group.alpha = 0f;
            Picture("Фон", mark.Box, discLook, Disc);
            Picture("Кольцо", mark.Box, ringLook, Track);
            mark.Fill = Picture("Сделано", mark.Box, ringLook, color);
            mark.Fill.type = Image.Type.Filled;
            mark.Fill.fillMethod = Image.FillMethod.Radial360;
            mark.Fill.fillOrigin = (int)Image.Origin360.Top;
            mark.Left = Text(mark.Box, 25f, UiPalette.Cream);
            Image plate = Picture("Плашка", mark.Box, null, color);
            mark.Plate = plate.rectTransform;
            mark.Plate.anchorMin = mark.Plate.anchorMax = new Vector2(0.5f, 0f);
            mark.Plate.pivot = new Vector2(0.5f, 1f);
            mark.Plate.anchoredPosition = new Vector2(0f, -6f);
            mark.Far = Text(mark.Plate, 18f, words);
            return mark;
        }

        private static Image Picture(string title, RectTransform parent, Sprite look, Color color)
        {
            var box = new GameObject(title, typeof(RectTransform));
            box.transform.SetParent(parent, false);
            var image = box.AddComponent<Image>();
            image.sprite = look;
            image.color = color;
            image.raycastTarget = false;
            Stretch(image.rectTransform);
            return image;
        }

        private static TextMeshProUGUI Text(RectTransform parent, float size, Color color)
        {
            var box = new GameObject("Текст", typeof(RectTransform));
            box.transform.SetParent(parent, false);
            var text = box.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.fontStyle = FontStyles.Bold;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            Stretch(text.rectTransform);
            return text;
        }

        private static void Stretch(RectTransform box)
        {
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;
            box.offsetMin = box.offsetMax = Vector2.zero;
        }

        private void LateUpdate()
        {
            if (run == null) return;
            Tick();
            Camera eye = Camera.main;
            if (eye == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            while (marks.Count < run.Trials.Count) marks.Add(Make("Испытание", UiPalette.Cream, UiPalette.Graphite));
            for (int i = 0; i < marks.Count; i++)
            {
                ShoreTrial trial = i < run.Trials.Count ? run.Trials[i] : null;
                bool here = trial != null && trial == run.Inside;
                // Пока она внутри одного, остальные не отвлекают.
                float shown = trial == null || trial.IsOver || run.IsWon || (run.Inside != null && !here) ? 0f : 1f;
                Show(marks[i], eye, trial != null ? trial.Middle + trial.Home.up * 4f : Vector3.zero, here, shown, trial?.Share ?? 0f, here ? trial.Left : "", dt);
            }
            // Вблизи ворота видно и так, а значок закрывал бы их.
            float near = Mathf.InverseLerp(10f, 22f, Vector3.Distance(run.Hero, run.ExitAt));
            Show(exit, eye, run.ExitAt, false, run.IsOpen && !run.IsWon ? near : 0f, 1f, "", dt);
        }

        /// <summary>Сколько осталось до конца вылазки. Ноль появляется ровно тогда, когда она кончилась.</summary>
        private void Tick()
        {
            clock.enabled = run.Limit > 0f;
            int left = Mathf.CeilToInt(run.TimeLeft);
            if (left == shownLeft) return;
            shownLeft = left;
            clock.text = $"<mspace=0.6em>{left / 60}</mspace>:<mspace=0.6em>{left % 60:00}</mspace>"; // цифры одной ширины, иначе строка дрожит
        }

        private void Show(Mark mark, Camera eye, Vector3 at, bool here, float shown, float share, string left, float dt)
        {
            mark.Group.alpha = Mathf.MoveTowards(mark.Group.alpha, shown, dt / 0.25f);
            if (shown <= 0f)
            {
                mark.Grown = 0f;
                return;
            }
            mark.Fill.fillAmount = share;
            if (left != mark.Said)
            {
                if (here && !string.IsNullOrEmpty(mark.Said)) mark.Beat = 1f;
                mark.Said = left;
                mark.Left.text = left;
            }
            mark.Beat = Mathf.MoveTowards(mark.Beat, 0f, dt / 0.16f);
            mark.Grown = Mathf.MoveTowards(mark.Grown, here ? 1f : 0f, dt / 0.3f);
            float grown = Mathf.SmoothStep(0f, 1f, mark.Grown), size = Mathf.Lerp(Size, Big, grown);
            Vector2 half = sheet.rect.size * 0.5f, away = Aim(eye, at, half);
            mark.Box.anchoredPosition = Vector2.Lerp(away, new Vector2(0f, half.y - Top), grown);
            mark.Box.sizeDelta = Vector2.one * size;
            mark.Box.localScale = Vector3.one * (1f + 0.07f * mark.Beat);
            mark.Left.fontSize = 34f * grown;

            mark.Plate.gameObject.SetActive(grown < 0.5f);
            int far = Mathf.RoundToInt(Vector3.Distance(run.Hero, at) / 5f) * 5; // мельче пяти метров цифра только рябит
            if (far == mark.Told) return;
            mark.Told = far;
            mark.Far.text = far + "\u00A0м";
            mark.Plate.sizeDelta = new Vector2(mark.Far.preferredWidth + 18f, PlateTall);
        }

        /// <summary>Где на листе это место. Не видно — у того края, в сторону которого повернуть.</summary>
        private static Vector2 Aim(Camera eye, Vector3 at, Vector2 half)
        {
            Vector3 seen = eye.WorldToViewportPoint(at);
            var place = new Vector2((seen.x - 0.5f) * 2f * half.x, (seen.y - 0.5f) * 2f * half.y);
            bool behind = seen.z <= 0f;
            if (behind) place = -place;
            var low = new Vector2(Edges.x - half.x, Edges.w - half.y);
            var high = new Vector2(half.x - Edges.y, half.y - Edges.z);
            if (!behind && place.x > low.x && place.x < high.x && place.y > low.y && place.y < high.y) return place;
            if (place.sqrMagnitude < 1f) place = Vector2.down;
            float across = place.x > 0f ? high.x / place.x : place.x < 0f ? low.x / place.x : float.MaxValue, along = place.y > 0f ? high.y / place.y : place.y < 0f ? low.y / place.y : float.MaxValue;
            return place * Mathf.Min(across, along);
        }
    }
}
