using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Место под эффект на экране паузы. Занятое это карточка: знак, название, сколько врагов цепляет и уровень; навели — выросла и рассказывает целиком.
    /// Цвет по уровню, теми же тремя, что у редкости: чем темнее, тем сильнее. Свободное место это пустая рамка. Где стоит и какого размера, решает PauseMenu.
    /// </summary>
    public sealed class EffectCard
    {
        public const float Wide = 230f, WideOn = 372f, Tall = 180f, TallOn = 270f; // обычная и та, на которую навели
        private const float Pad = 20f, PadOn = 28f, Frame = 3f;
        private const float Sign = 210f;

        private static readonly Color[] Backs = { UiPalette.Red, UiPalette.DarkRed, UiPalette.Black };
        private static readonly float[] Ghosts = { 0.1f, 0.065f, 0.04f }; // как у цифр на карточках выбора: на тёмном та же доля светит сильнее
        private static readonly Color Line = Color.Lerp(UiPalette.Cream, UiPalette.Graphite, 0.3f);

        public readonly RectTransform Box;
        private readonly UiShape back, hole;
        private readonly RectTransform upper, lower, sign;
        private readonly TextMeshProUGUI ghost, name, about, count, unit;
        private readonly CanvasGroup words, story;
        private readonly UiShape[] pips = new UiShape[5];
        private float faint; // насколько виден знак, пока слова на месте

        public BuildSheet.Effect Effect { get; private set; }
        /// <summary>Насколько прокачан: 0 светло-красная, 1 тёмно-красная, 2 чёрная.</summary>
        public int Depth { get; private set; }

        public EffectCard(Transform grid)
        {
            Box = UiKit.Box("Место", grid);
            Box.anchorMin = Box.anchorMax = Box.pivot = Vector2.up;
            back = UiShape.Make("Лист", Box, UiPalette.Red);
            UiKit.Stretch(back.rectTransform);
            back.gameObject.AddComponent<Mask>();
            hole = UiShape.Make("Пусто", back.transform, UiPalette.Cream);
            UiKit.Stretch(hole.rectTransform);
            hole.rectTransform.offsetMin = Vector2.one * Frame;
            hole.rectTransform.offsetMax = Vector2.one * -Frame;

            ghost = UiKit.Text(back.transform, Sign, UiPalette.Cream, TextAlignmentOptions.Center, true);
            sign = ghost.rectTransform;
            sign.anchorMin = sign.anchorMax = new Vector2(1f, 0f);
            sign.sizeDelta = Vector2.one * Sign * 1.5f;

            RectTransform layer = UiKit.Box("Слова", back.transform);
            UiKit.Stretch(layer);
            words = layer.gameObject.AddComponent<CanvasGroup>();
            upper = Corner("Верх", layer, Vector2.up);
            lower = Corner("Низ", layer, Vector2.zero);
            name = Row(upper, 32f, true);
            count = Row(lower, 46f, true);
            RectTransform more = UiKit.Box("Рассказ", layer);
            UiKit.Stretch(more);
            story = more.gameObject.AddComponent<CanvasGroup>();
            about = UiKit.Text(more, 25f, UiPalette.Cream, TextAlignmentOptions.TopLeft);
            about.textWrappingMode = TextWrappingModes.Normal;
            about.lineSpacing = -12f;
            about.rectTransform.anchorMin = about.rectTransform.anchorMax = about.rectTransform.pivot = Vector2.up;
            about.rectTransform.sizeDelta = new Vector2(WideOn - PadOn * 2f, 80f);
            about.rectTransform.anchoredPosition = new Vector2(PadOn, -80f);
            unit = UiKit.Text(more, 22f, UiPalette.Cream, TextAlignmentOptions.BottomLeft);
            unit.lineSpacing = -8f;
            unit.rectTransform.anchorMin = unit.rectTransform.anchorMax = unit.rectTransform.pivot = Vector2.zero;
            unit.rectTransform.sizeDelta = new Vector2(260f, 80f);
            for (int i = 0; i < pips.Length; i++)
            {
                pips[i] = UiShape.Make("Уровень", layer, UiPalette.Cream);
                RectTransform pip = pips[i].rectTransform;
                pip.anchorMin = pip.anchorMax = pip.pivot = Vector2.zero;
            }
        }

        private static RectTransform Corner(string title, Transform parent, Vector2 at)
        {
            RectTransform corner = UiKit.Box(title, parent);
            corner.anchorMin = corner.anchorMax = corner.pivot = at;
            corner.sizeDelta = Vector2.zero;
            return corner;
        }

        private static TextMeshProUGUI Row(RectTransform corner, float size, bool bold)
        {
            TextMeshProUGUI text = UiKit.Text(corner, size, UiPalette.Cream, TextAlignmentOptions.BaselineLeft, bold);
            text.rectTransform.pivot = new Vector2(0f, 0.5f);
            text.rectTransform.sizeDelta = new Vector2(400f, 0f);
            return text;
        }

        public void Fill(int button, BuildSheet.Effect effect)
        {
            Effect = effect;
            bool full = effect != null;
            hole.enabled = !full;
            words.gameObject.SetActive(full);
            ghost.enabled = full;
            if (!full)
            {
                back.color = Line;
                return;
            }
            int most = Mathf.Clamp(effect.Most, 1, pips.Length), deep = effect.Level >= most ? 2 : effect.Level >= 3 ? 1 : 0;
            Depth = deep;
            back.color = Backs[deep];
            faint = Ghosts[deep];
            ghost.text = BuildSheet.SignOf(effect.Name);
            name.text = effect.Name;
            about.text = (effect.About ?? "").Replace(" и ", " и\u00A0"); // «и» в конце строки не висит
            count.text = effect.Count > 0 ? effect.Count.ToString() : "";
            unit.text = effect.Count <= 0 ? "" : BuildSheet.UnitOf(button, effect) + (effect.Next > 0 && effect.Level < most ? "\nдальше <b>" + effect.Next + "</b>" : "");
            for (int i = 0; i < pips.Length; i++)
            {
                pips[i].enabled = i < most;
                pips[i].color = UiPalette.Clear(UiPalette.Cream, i < effect.Level ? 1f : 0.12f);
            }
        }

        /// <summary>Встаёт на место: левый верхний угол и размер. Слова подстраиваются под размер сами.</summary>
        public void Lay(Vector2 at, float wide, float tall)
        {
            Box.anchoredPosition = at;
            Box.sizeDelta = new Vector2(wide, tall);
            if (Effect == null) return;
            float grown = Mathf.InverseLerp(Wide, WideOn, wide), pad = Mathf.Lerp(Pad, PadOn, grown);
            words.alpha = Mathf.InverseLerp(110f, 190f, wide); // сжатая соседка оставляет один знак
            story.alpha = Mathf.InverseLerp(0.55f, 1f, grown);

            sign.localScale = Vector3.one * Mathf.Lerp(wide * 0.62f / Sign, Mathf.Lerp(0.95f, 1.5f, Mathf.InverseLerp(Tall, TallOn, tall)), words.alpha);
            ghost.color = UiPalette.Clear(UiPalette.Cream, Mathf.Lerp(0.85f, faint, words.alpha));
            float inside = Mathf.Lerp(wide * 0.5f, 74f + 38f * grown, words.alpha);
            sign.anchoredPosition = new Vector2(-inside, Mathf.Lerp(tall * 0.5f, 66f + 40f * grown, words.alpha));

            name.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.62f, grown);
            name.rectTransform.anchoredPosition = new Vector2(pad, -Mathf.Lerp(42f, 60f, grown));
            count.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.75f, grown);
            count.rectTransform.anchoredPosition = new Vector2(pad, Mathf.Lerp(42f, 58f, grown));
            unit.rectTransform.anchoredPosition = new Vector2(PadOn + count.preferredWidth * 1.75f + 14f, 52f);
            float step = Mathf.Lerp(25f, 42f, grown);
            for (int i = 0; i < pips.Length; i++)
            {
                pips[i].Slant = Mathf.Lerp(4f, 6f, grown);
                pips[i].rectTransform.sizeDelta = new Vector2(step - 5f, Mathf.Lerp(10f, 14f, grown));
                pips[i].rectTransform.anchoredPosition = new Vector2(pad + step * i, Mathf.Lerp(18f, 24f, grown));
            }
        }
    }
}
