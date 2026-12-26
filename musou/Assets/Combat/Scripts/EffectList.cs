using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Список всех карточек для проб, F7: строка это эффект, столбец кнопка, квадрат уровень. В квадрате число врагов.
    /// Щелчок ставит уровень сразу, щелчок по стоящему его снимает. На кнопке место одно, как и в игре: новый эффект встаёт вместо прежнего. Время, пока открыт, стоит.
    /// Внизу вторые карточки: их ставят, когда эффект уже стоит. Под ними пассивные, у них один ряд квадратов: кнопки нет.
    /// Простые карточки на второй странице, туда ведёт плашка внизу.
    /// Живёт внутри UpgradeMenu. Новый эффект и новая простая карточка появляются здесь сами.
    /// </summary>
    public sealed class EffectList : MonoBehaviour
    {
        // В точках экрана высотой 1080, от его середины.
        private const float Square = 50f, Tall = 44f, Step = 54f, Column = 306f, Row = 68f, Left = -790f, First = -430f, Top = 380f;
        private const float PerkRow = 84f, PerkHalf = 850f, PerkFirst = 420f; // простые: строка, ширина половины листа и где в ней начинаются квадраты

        private sealed class Cell
        {
            public PlayerUpgrades.Upgrade Upgrade;
            public UiShape[] Squares;
            public TextMeshProUGUI[] Counts;
            public int Page;
        }

        private readonly List<Cell> cells = new List<Cell>();
        private PlayerUpgrades upgrades;
        private PlayerInputReader input;
        private readonly RectTransform[] pages = new RectTransform[2], clears = new RectTransform[2], turns = new RectTransform[2];
        private RectTransform page; // какую сейчас собираем
        private int shown;          // какая открыта: 0 эффекты, 1 простые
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

        private void Sheet(int index)
        {
            page = pages[index] = UiKit.Box("Лист", transform);
            UiKit.Stretch(page);
            UiKit.Stretch(UiShape.Make("Фон", page, UiPalette.Clear(UiPalette.Black, 0.97f)).rectTransform);
        }

        private void Build()
        {
            Sheet(0);
            for (int i = 0; i < PressKeys.All.Length; i++) Put(UiBuild.Key(page, PressKeys.All[i], 32f, 56f, 14f, 40f), First + Column * i, Top + 84f);

            var every = new List<PlayerUpgrades.Upgrade>(upgrades.All);
            every.AddRange(upgrades.Extras);
            every.AddRange(upgrades.Passives);
            int row = -1;
            foreach (PlayerUpgrades.Upgrade upgrade in every)
            {
                int column = upgrade.Passive != null ? 0 : System.Array.IndexOf(PressKeys.All, upgrade.Key);
                if (column == 0) row++;
                float down = Top - Row * row;
                if (column == 0)
                {
                    Write(upgrade.Name, 32f, true, Left, down + 4f);
                    Write(upgrade.Line, 18f, false, Left, down - 32f).color = UiPalette.Clear(UiPalette.Cream, 0.6f);
                }
                Squares(upgrade, 0, First + Column * column, down, 24f);
            }
            float under = Top - Row * (row + 1) - 14f;
            clears[0] = Button("снять всё", Left, under, 180f);
            turns[0] = Button("простые", Left + 190f, under, 160f);
            Write("Щелчок ставит уровень, по стоящему снимает. Кнопка занята, новый эффект встаёт вместо прежнего. <b>F7</b> закрывает.", 22f, false, First, under - 12f);

            Sheet(1);
            int rows = (upgrades.Perks.Count + 1) / 2;
            for (int i = 0; i < upgrades.Perks.Count; i++)
            {
                PlayerUpgrades.Upgrade upgrade = upgrades.Perks[i];
                float left = Left + PerkHalf * (i / rows), down = Top + 60f - PerkRow * (i % rows);
                Write(upgrade.Name, 32f, true, left, down + 4f);
                Write(upgrade.Line, 18f, false, left, down - 32f).color = UiPalette.Clear(UiPalette.Cream, 0.6f);
                Squares(upgrade, 1, left + PerkFirst, down, 20f);
            }
            clears[1] = Button("снять всё", Left, under, 180f);
            turns[1] = Button("эффекты", Left + 190f, under, 160f);
            Write("Щелчок ставит уровень, по стоящему снимает. <b>F7</b> закрывает.", 22f, false, First, under - 12f);
        }

        private void Squares(PlayerUpgrades.Upgrade upgrade, int on, float x, float y, float size)
        {
            int most = upgrades.MostOf(upgrade);
            var cell = new Cell { Upgrade = upgrade, Page = on, Squares = new UiShape[most], Counts = new TextMeshProUGUI[most] };
            for (int i = 0; i < most; i++)
            {
                cell.Squares[i] = UiShape.Make("Уровень", page, UiPalette.Red);
                Put(cell.Squares[i].rectTransform, x + Step * i, y);
                cell.Squares[i].rectTransform.sizeDelta = new Vector2(Square, Tall);
                cell.Counts[i] = UiKit.Text(cell.Squares[i].transform, size, UiPalette.Cream, TextAlignmentOptions.Center, true);
                UiKit.Stretch(cell.Counts[i].rectTransform);
            }
            cells.Add(cell);
        }

        private RectTransform Button(string title, float x, float y, float wide)
        {
            RectTransform button = UiShape.Make(title, page, UiPalette.Cream, 14f).rectTransform;
            Put(button, x, y);
            button.sizeDelta = new Vector2(wide, 52f);
            TextMeshProUGUI word = UiKit.Text(button, 26f, UiPalette.Black, TextAlignmentOptions.Center);
            UiKit.Stretch(word.rectTransform);
            word.text = title;
            return button;
        }

        private void Show(int index)
        {
            shown = index;
            for (int i = 0; i < pages.Length; i++) pages[i].gameObject.SetActive(IsOpen && i == index);
        }

        /// <summary>Плашка, которая ведёт на другую страницу: для проверок без рук.</summary>
        public RectTransform TurnButton => turns[shown];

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
            Show(shown);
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
            Show(shown);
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
            if (Under(turns[shown]))
            {
                Show(1 - shown);
                Paint();
                return;
            }
            if (Under(clears[shown])) // на каждой странице снимает своё
                foreach (Cell cell in cells)
                    if (cell.Page == shown) upgrades.Put(cell.Upgrade, 0);
            foreach (Cell cell in cells)
                for (int i = 0; i < cell.Squares.Length; i++)
                    if (cell.Page == shown && Under(cell.Squares[i].rectTransform)) Put(cell.Upgrade, cell.Upgrade.Level == i + 1 ? 0 : i + 1);
            Paint();
        }

        private void Put(PlayerUpgrades.Upgrade upgrade, int level)
        {
            if (upgrade.Passive == null && upgrade.Perk == null && upgrade.Main == null && upgrade.Level == 0)
                foreach (PlayerUpgrades.Upgrade other in upgrades.All)
                    if (other.Key == upgrade.Key && other.Level > 0 && upgrades.On(upgrade.Key) >= upgrades.PerKey) upgrades.Put(other, 0);
            upgrades.Put(upgrade, level);
        }

        private bool Under(RectTransform box) => RectTransformUtility.RectangleContainsScreenPoint(box, input.Pointer, null);

        private void Paint()
        {
            foreach (Cell cell in cells)
            {
                PlayerUpgrades.Upgrade main = cell.Upgrade.Main;
                bool able = main == null || main.Level > 0;
                for (int i = 0; i < cell.Squares.Length; i++)
                {
                    bool on = i < cell.Upgrade.Level;
                    cell.Squares[i].color = on ? UiPalette.Red : UiPalette.Clear(UiPalette.Cream, able ? 0.14f : 0.04f);
                    cell.Counts[i].text = cell.Upgrade.Perk != null ? cell.Upgrade.Perk.At(i + 1) : cell.Upgrade.CountAt(i + 1).ToString(); // вторая карточка поднимает и число самого эффекта
                    cell.Counts[i].color = UiPalette.Clear(UiPalette.Cream, on ? 1f : able ? 0.75f : 0.2f);
                }
            }
        }
    }
}
