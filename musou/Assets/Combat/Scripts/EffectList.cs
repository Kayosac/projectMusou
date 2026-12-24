using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Список всех карточек для проб, F7: строка это эффект, столбец кнопка, квадрат уровень. В квадрате число врагов.
    /// Щелчок ставит уровень сразу, щелчок по стоящему его снимает. На кнопке не больше двух эффектов, как и в игре. Время, пока открыт, стоит.
    /// Живёт внутри UpgradeMenu. Новый эффект появляется здесь сам.
    /// </summary>
    public sealed class EffectList : MonoBehaviour
    {
        // В точках экрана высотой 1080, от его середины.
        private const float Square = 50f, Tall = 44f, Step = 54f, Column = 306f, Row = 68f, Left = -790f, First = -430f, Top = 380f;

        private sealed class Cell
        {
            public PlayerUpgrades.Upgrade Upgrade;
            public UiShape[] Squares;
            public TextMeshProUGUI[] Counts;
        }

        private readonly List<Cell> cells = new List<Cell>();
        private PlayerUpgrades upgrades;
        private PlayerInputReader input;
        private RectTransform page, clear;
        private float pace = 1f;

        public bool IsOpen { get; private set; }

        public static EffectList Make(Transform parent, PlayerUpgrades upgrades, PlayerInputReader input)
        {
            var list = UiKit.Box("Список карточек", parent).gameObject.AddComponent<EffectList>();
            UiKit.Stretch((RectTransform)list.transform);
            list.upgrades = upgrades;
            list.input = input;
            return list;
        }

        private void Build()
        {
            page = UiKit.Box("Лист", transform);
            UiKit.Stretch(page);
            UiKit.Stretch(UiShape.Make("Фон", page, UiPalette.Clear(UiPalette.Black, 0.97f)).rectTransform);
            for (int i = 0; i < PressKeys.All.Length; i++) Put(UiBuild.Key(page, PressKeys.All[i], 32f, 56f, 14f, 40f), First + Column * i, Top + 84f);

            foreach (PlayerUpgrades.Upgrade upgrade in upgrades.All)
            {
                int row = cells.Count / PressKeys.All.Length, column = System.Array.IndexOf(PressKeys.All, upgrade.Key);
                float down = Top - Row * row;
                if (column == 0)
                {
                    Write(upgrade.Effect.Name, 32f, true, Left, down + 4f);
                    Write(upgrade.Effect.Line, 18f, false, Left, down - 32f).color = UiPalette.Clear(UiPalette.Cream, 0.6f);
                }
                var cell = new Cell { Upgrade = upgrade, Squares = new UiShape[upgrades.Most], Counts = new TextMeshProUGUI[upgrades.Most] };
                for (int i = 0; i < upgrades.Most; i++)
                {
                    cell.Squares[i] = UiShape.Make("Уровень", page, UiPalette.Red);
                    Put(cell.Squares[i].rectTransform, First + Column * column + Step * i, down);
                    cell.Squares[i].rectTransform.sizeDelta = new Vector2(Square, Tall);
                    cell.Counts[i] = UiKit.Text(cell.Squares[i].transform, 24f, UiPalette.Cream, TextAlignmentOptions.Center, true);
                    UiKit.Stretch(cell.Counts[i].rectTransform);
                    cell.Counts[i].text = upgrade.CountAt(i + 1).ToString();
                }
                cells.Add(cell);
            }
            float under = Top - Row * (cells.Count / PressKeys.All.Length) - 14f;
            UiShape button = UiShape.Make("Снять всё", page, UiPalette.Cream, 14f);
            clear = button.rectTransform;
            Put(clear, Left, under);
            clear.sizeDelta = new Vector2(200f, 52f);
            TextMeshProUGUI word = UiKit.Text(clear, 26f, UiPalette.Black, TextAlignmentOptions.Center);
            UiKit.Stretch(word.rectTransform);
            word.text = "снять всё";
            Write("Щелчок ставит уровень, по стоящему снимает. На кнопке не больше двух эффектов. <b>F7</b> закрывает.", 22f, false, First, under - 12f);
        }

        private static void Put(RectTransform box, float x, float y)
        {
            box.anchorMin = box.anchorMax = Vector2.one * 0.5f;
            box.pivot = Vector2.up;
            box.anchoredPosition = new Vector2(x, y);
        }

        private TextMeshProUGUI Write(string words, float size, bool bold, float x, float y)
        {
            TextMeshProUGUI text = UiKit.Text(page, size, UiPalette.Cream, TextAlignmentOptions.TopLeft, bold);
            Put(text.rectTransform, x, y);
            text.rectTransform.sizeDelta = new Vector2(1200f, 40f);
            text.text = words;
            return text;
        }

        /// <summary>Квадрат этой карточки на этом уровне: для проверок без рук.</summary>
        public RectTransform SquareOf(PlayerUpgrades.Upgrade upgrade, int level) => cells.Find(c => c.Upgrade == upgrade).Squares[level - 1].rectTransform;

        public void Open()
        {
            if (IsOpen) return;
            if (page == null) Build();
            IsOpen = true;
            page.gameObject.SetActive(true);
            transform.SetAsLastSibling();
            pace = Time.timeScale;
            Time.timeScale = 0f;
            input.Paused = true;
            Cursor.lockState = CursorLockMode.None;
            Paint();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            page.gameObject.SetActive(false);
            Time.timeScale = pace;
            input.Paused = false;
            Cursor.lockState = CursorLockMode.Locked;
        }

        private void OnDisable() => Close();

        /// <summary>Кадр открытого списка. Зовёт UpgradeMenu.</summary>
        public void Listen()
        {
            if (input.UpgradePressed || Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }
            if (!input.Clicked) return;
            if (Under(clear))
                foreach (Cell cell in cells) upgrades.Put(cell.Upgrade, 0);
            foreach (Cell cell in cells)
                for (int i = 0; i < cell.Squares.Length; i++)
                    if (Under(cell.Squares[i].rectTransform)) upgrades.Put(cell.Upgrade, cell.Upgrade.Level == i + 1 ? 0 : i + 1);
            Paint();
        }

        private bool Under(RectTransform box) => RectTransformUtility.RectangleContainsScreenPoint(box, input.Pointer, null);

        private void Paint()
        {
            foreach (Cell cell in cells)
            {
                bool able = cell.Upgrade.Level > 0 || upgrades.On(cell.Upgrade.Key) < upgrades.PerKey;
                for (int i = 0; i < cell.Squares.Length; i++)
                {
                    bool on = i < cell.Upgrade.Level;
                    cell.Squares[i].color = on ? UiPalette.Red : UiPalette.Clear(UiPalette.Cream, able ? 0.14f : 0.04f);
                    cell.Counts[i].color = UiPalette.Clear(UiPalette.Cream, on ? 1f : able ? 0.75f : 0.2f);
                }
            }
        }
    }
}
