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
        private readonly StringBuilder words = new StringBuilder();

        /// <param name="left">Левый верхний угол ряда, вниз от угла родителя.</param>
        public UiBuild(RectTransform parent, PlayerUpgrades upgrades, float left, float top)
        {
            this.upgrades = upgrades;
            for (int i = 0; i < lists.Length; i++)
            {
                RectTransform key = Key(parent, PressKeys.All[i], 27f, Tall, Slant, 34f);
                key.anchoredPosition = new Vector2(left + Column * i, -top);
                lists[i] = UiKit.Text(parent, 24f, UiPalette.Cream, TextAlignmentOptions.TopLeft);
                RectTransform list = lists[i].rectTransform;
                list.anchorMin = list.anchorMax = list.pivot = Vector2.up;
                list.sizeDelta = new Vector2(Column - 8f, 70f);
                list.anchoredPosition = new Vector2(left + Column * i, -top - Tall - 9f);
            }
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

        /// <summary>Перечитать билд.</summary>
        public void Show()
        {
            for (int i = 0; i < lists.Length; i++)
            {
                words.Clear();
                foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
                    if (upgrade.Key == PressKeys.All[i] && upgrade.Level > 0)
                        words.Append(upgrade.Effect.Name).Append(" <b>").Append(upgrade.CountAt(upgrade.Level)).Append("</b>\n");
                bool empty = words.Length == 0;
                lists[i].text = empty ? "пусто" : words.ToString();
                lists[i].color = empty ? UiPalette.Clear(UiPalette.Cream, 0.4f) : UiPalette.Cream;
            }
        }
    }
}
