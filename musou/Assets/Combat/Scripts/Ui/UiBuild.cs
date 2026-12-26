using System.Text;
using TMPro;
using UnityEngine;

namespace Musou
{
    /// <summary>Четыре кнопки и что на них стоит: ряд под карточками. Число рядом с эффектом то же, что на карточке, — сколько врагов он цепляет.</summary>
    public sealed class UiBuild
    {
        private const float Column = 162f, Tall = 46f, Slant = 12f;

        private readonly PlayerUpgrades upgrades;
        private readonly TextMeshProUGUI[] lists = new TextMeshProUGUI[PressKeys.All.Length];
        private readonly TextMeshProUGUI aside; // пассивные: кнопки у них нет
        private readonly UiShape[] stripes = new UiShape[PressKeys.All.Length]; // цвет эффекта под его кнопкой
        private readonly Color[] taken = new Color[PressKeys.All.Length];
        private readonly StringBuilder words = new StringBuilder();

        /// <param name="left">Левый верхний угол ряда, вниз от угла родителя.</param>
        public UiBuild(RectTransform parent, PlayerUpgrades upgrades, float left, float top)
        {
            this.upgrades = upgrades;
            for (int i = 0; i < lists.Length; i++)
            {
                RectTransform key = Key(parent, PressKeys.All[i], 27f, Tall, Slant, 34f);
                key.anchoredPosition = new Vector2(left + Column * i, -top);
                stripes[i] = UiShape.Make("Цвет", parent, Color.clear);
                RectTransform stripe = stripes[i].rectTransform;
                stripe.anchorMin = stripe.anchorMax = stripe.pivot = Vector2.up;
                stripe.sizeDelta = new Vector2(key.sizeDelta.x - Slant, 5f);
                stripe.anchoredPosition = new Vector2(left + Column * i, -top - Tall);
                lists[i] = UiKit.Text(parent, 24f, UiPalette.Cream, TextAlignmentOptions.TopLeft);
                RectTransform list = lists[i].rectTransform;
                list.anchorMin = list.anchorMax = list.pivot = Vector2.up;
                list.sizeDelta = new Vector2(Column - 16f, 70f);
                lists[i].textWrappingMode = TextWrappingModes.NoWrap; // длинное название с числом чуть мельче, а не поверх соседнего
                lists[i].enableAutoSizing = true;
                lists[i].fontSizeMax = 24f;
                lists[i].fontSizeMin = 17f;
                list.anchoredPosition = new Vector2(left + Column * i, -top - Tall - 12f);
            }
            // Пассивные одной строкой под всеми кнопками: наверху, справа от плашек, три уже не помещались.
            aside = UiKit.Text(parent, 24f, UiPalette.Cream, TextAlignmentOptions.TopLeft);
            aside.textWrappingMode = TextWrappingModes.NoWrap;
            aside.rectTransform.anchorMin = aside.rectTransform.anchorMax = aside.rectTransform.pivot = Vector2.up;
            aside.rectTransform.sizeDelta = new Vector2(Column * lists.Length, 40f);
            aside.rectTransform.anchoredPosition = new Vector2(left, -top - Tall - 9f - 74f);
        }

        /// <summary>Кремовая клавиша с названием. Опорная точка в левом верхнем углу, ширина по слову.</summary>
        public static RectTransform Key(RectTransform parent, PressKey key, float size, float tall, float slant, float pad)
        {
            UiShape plate = UiShape.Make("Клавиша", parent, UiPalette.Cream, slant);
            TextMeshProUGUI title = UiKit.Text(plate.transform, size, UiPalette.Black, TextAlignmentOptions.Center, true);
            UiKit.Stretch(title.rectTransform);
            RectTransform box = plate.rectTransform;
            box.anchorMin = box.anchorMax = box.pivot = Vector2.up;
            Name(box, key.Title(), tall, pad);
            return box;
        }

        /// <summary>Меняет слово на клавише и подгоняет её ширину.</summary>
        public static void Name(RectTransform key, string title, float tall, float pad)
        {
            var text = key.GetComponentInChildren<TextMeshProUGUI>(true);
            text.text = title;
            key.sizeDelta = new Vector2(text.preferredWidth + pad, tall);
        }

        private void Write(PlayerUpgrades.Upgrade upgrade) => words.Append(upgrade.Name).Append(" <b>").Append(upgrade.CountAt(upgrade.Level)).Append("</b>\n");

        /// <summary>Под какую кнопку встанет эта карточка: полоска там загорается её цветом. Пусто или без кнопки — ничего.</summary>
        public void Hint(PlayerUpgrades.Upgrade card)
        {
            for (int i = 0; i < stripes.Length; i++)
                stripes[i].color = card != null && card.Perk == null && card.Passive == null && card.Key == PressKeys.All[i] ? EffectTone.Of(card.Name).Glow : taken[i];
        }

        /// <summary>Перечитать билд.</summary>
        public void Show()
        {
            words.Clear();
            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.Passives)
                if (upgrade.Level > 0) words.Append(words.Length == 0 ? "" : "   ").Append(upgrade.Name).Append(" <b>").Append(upgrade.CountAt(upgrade.Level)).Append("</b>");
            aside.text = words.ToString();
            for (int i = 0; i < lists.Length; i++)
            {
                words.Clear();
                taken[i] = Color.clear;
                foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
                {
                    if (upgrade.Key != PressKeys.All[i] || upgrade.Level == 0) continue;
                    Write(upgrade);
                    taken[i] = EffectTone.Of(upgrade.Name).Glow;
                    if (upgrade.Extra != null && upgrade.Extra.Level > 0) Write(upgrade.Extra);
                }
                bool empty = words.Length == 0;
                lists[i].text = empty ? "пусто" : words.ToString();
                lists[i].color = empty ? UiPalette.Clear(UiPalette.Cream, 0.4f) : UiPalette.Cream;
            }
        }
    }
}
