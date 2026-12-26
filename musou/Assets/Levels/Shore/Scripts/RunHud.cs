using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Куда бежать и сколько осталось. У каждого испытания свой значок: кольцо, которое заполняется вместе с кругом. Вдали он висит над местом
    /// или прилипает к краю экрана, под ним расстояние. Внутри круга встаёт вверху посередине, и в нём видно, сколько осталось убить.
    /// Значок выхода появляется, когда игрок сам увидел ворота, и висит до конца вылазки. Над всем этим, вверху посередине, таймер
    /// до смертельной орды (после нуля он считает вверх), а рядом с ним ток, который она несёт: пока не взят первый источник, его нет. Под током модули, которые она несёт на базу. Слева от таймера Картограф пишет, далеко ли до полного источника.
    /// Достался модуль или плата — под таймером на пару секунд встаёт плашка с названием. Ставит ShoreRun.
    /// </summary>
    [DefaultExecutionOrder(1200)] // после камеры
    public sealed class RunHud : MonoBehaviour
    {
        // Точки экрана высотой 1080.
        private const float Size = 46f, Big = 92f, Top = 126f, PlateTall = 28f;
        private const float ClockTop = 44f, ClockSize = 44f;
        private const float CurrentAside = 84f, CurrentSize = 30f; // ток правее таймера
        private const float LootSize = 23f, LootStep = 32f;        // модули столбиком под ним
        private const float NewsTop = 205f, NewsTall = 104f, NewsTime = 3f, NewsIn = 0.16f, NewsOut = 0.25f; // плашка о находке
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
        private TextMeshProUGUI clock, current, loot, newsName, newsWords;
        private RectTransform news;
        private CanvasGroup newsGroup;
        private int shownLoot, shownFar = -1;
        private TextMeshProUGUI scout;
        private float newsAge = NewsTime;
        private int shownLeft = int.MinValue, shownCurrent;
        private float gained;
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
            current = UiKit.Text(transform, CurrentSize, UiPalette.Cream, TextAlignmentOptions.Left, true);
            current.name = "Ток";
            current.rectTransform.anchorMin = current.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            current.rectTransform.pivot = new Vector2(0f, 0.5f);
            current.rectTransform.sizeDelta = new Vector2(260f, CurrentSize * 1.4f);
            current.rectTransform.anchoredPosition = new Vector2(CurrentAside, -ClockTop);
            current.alpha = 0f;
            loot = UiKit.Text(transform, LootSize, UiPalette.Cream, TextAlignmentOptions.TopLeft);
            loot.name = "Модули";
            loot.rectTransform.anchorMin = loot.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            loot.rectTransform.pivot = new Vector2(0f, 1f);
            loot.rectTransform.sizeDelta = new Vector2(300f, 90f);
            loot.alpha = 0f;

            scout = UiKit.Text(transform, LootSize, UiPalette.Cream, TextAlignmentOptions.Right);
            scout.name = "Картограф";
            scout.rectTransform.anchorMin = scout.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            scout.rectTransform.pivot = new Vector2(1f, 0.5f);
            scout.rectTransform.sizeDelta = new Vector2(400f, LootSize * 1.4f);
            scout.rectTransform.anchoredPosition = new Vector2(-CurrentAside, -ClockTop);
            scout.alpha = 0f;

            news = UiKit.Box("Находка", transform);
            news.anchorMin = news.anchorMax = new Vector2(0.5f, 1f);
            newsGroup = news.gameObject.AddComponent<CanvasGroup>();
            newsGroup.blocksRaycasts = newsGroup.interactable = false;
            newsGroup.alpha = 0f;
            UiKit.Stretch(UiShape.Make("Фон", news, UiPalette.Cream).rectTransform);
            newsName = UiKit.Text(news, 36f, UiPalette.Black, TextAlignmentOptions.Center, true);
            newsWords = UiKit.Text(news, 23f, UiPalette.Graphite, TextAlignmentOptions.Center);
            foreach ((TextMeshProUGUI text, float y) in new[] { (newsName, 18f), (newsWords, -26f) })
            {
                text.rectTransform.anchorMin = text.rectTransform.anchorMax = Vector2.one * 0.5f;
                text.rectTransform.sizeDelta = new Vector2(1200f, 50f);
                text.rectTransform.anchoredPosition = new Vector2(0f, y);
            }
        }

        /// <summary>Достался модуль или плата для базы.</summary>
        public void Tell(string title, string words)
        {
            newsName.text = title;
            newsWords.text = words;
            news.sizeDelta = new Vector2(Mathf.Max(newsName.preferredWidth, newsWords.preferredWidth) + 72f, NewsTall);
            news.SetAsLastSibling(); // значки испытаний сделаны позже и легли бы сверху
            newsAge = 0f;
        }

        /// <summary>Время игровое: откроется окно с роботами, и плашка его дождётся.</summary>
        private void News(float dt)
        {
            newsAge = run.IsWon ? NewsTime : Mathf.Min(newsAge + dt, NewsTime);
            float come = Mathf.Clamp01(newsAge / NewsIn), left = Mathf.Clamp01((NewsTime - newsAge) / NewsOut), ease = 1f - (1f - come) * (1f - come);
            newsGroup.alpha = Mathf.Min(come, left);
            news.anchoredPosition = new Vector2(0f, -NewsTop + 30f * (1f - ease));
        }

        /// <summary>Картограф: сколько до ближайшего полного источника. Полных на карте нет — так и пишет.</summary>
        private void Scout(float dt)
        {
            bool shown = run.Scouts && !run.IsWon;
            scout.alpha = Mathf.MoveTowards(scout.alpha, shown ? 1f : 0f, dt / 0.2f);
            if (!shown) return;
            float near = float.PositiveInfinity;
            foreach (RunSources.Source source in run.Sources.All) if (source.IsFull) near = Mathf.Min(near, Vector3.Distance(run.Hero, source.Heart));
            int far = float.IsInfinity(near) ? -2 : Mathf.RoundToInt(near / 5f) * 5;
            if (far == shownFar) return;
            shownFar = far;
            scout.text = far == -2 ? "тока здесь нет" : "до тока " + far + "\u00A0м";
        }

        /// <summary>Что из модулей она несёт. Вышла или погибла — список гаснет.</summary>
        private void Haul(float dt)
        {
            int count = run.Loot != null ? run.Loot.Carried.Count : 0;
            if (count != shownLoot)
            {
                shownLoot = count;
                if (count > 0)
                {
                    var words = new System.Text.StringBuilder();
                    foreach (BaseBook.Module row in run.Loot.Carried) words.Append(words.Length > 0 ? "\n" : "").Append(row.title);
                    loot.text = words.ToString();
                }
            }
            loot.alpha = Mathf.MoveTowards(loot.alpha, count > 0 ? 1f : 0f, dt / 0.2f);
            // Тока ещё нет — встаёт на его место.
            loot.rectTransform.anchoredPosition = new Vector2(CurrentAside, -ClockTop + Mathf.Lerp(LootSize * 0.62f, -LootStep * 0.62f, current.alpha));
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
            Carry(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
            Haul(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
            News(Time.deltaTime);
            Scout(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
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
            Show(exit, eye, run.ExitAt, false, run.ExitSeen && !run.IsWon ? near : 0f, 1f, "", dt);
        }

        /// <summary>Сколько осталось до смертельной орды. Пришла — сколько игрок под ней держится: +0:12.</summary>
        private void Tick()
        {
            int left = Mathf.CeilToInt(run.TimeLeft);
            if (left == shownLeft) return;
            shownLeft = left;
            int whole = Mathf.Abs(left);
            clock.text = $"{(left > 0 ? "" : "+")}<mspace=0.6em>{whole / 60}</mspace>:<mspace=0.6em>{whole % 60:00}</mspace>"; // цифры одной ширины, иначе строка дрожит
        }

        /// <summary>Сколько тока она несёт. На каждом взятом источнике вздрагивает, а когда нести нечего, гаснет.</summary>
        private void Carry(float dt)
        {
            int carried = run.Sources.Carried;
            if (carried != shownCurrent)
            {
                if (carried > shownCurrent) gained = 1f;
                shownCurrent = carried;
                if (carried > 0) current.text = "ток\u00A0" + carried;
            }
            gained = Mathf.MoveTowards(gained, 0f, dt / 0.35f);
            current.alpha = Mathf.MoveTowards(current.alpha, carried > 0 ? 1f : 0f, dt / 0.2f);
            current.rectTransform.localScale = Vector3.one * (1f + 0.35f * gained * gained);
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
