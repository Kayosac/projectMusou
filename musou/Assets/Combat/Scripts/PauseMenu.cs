using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Пауза на Esc. Катана рубит экран сверху вниз: слева на застывшем кадре меню, справа на бумаге героиня и билд: четыре кнопки, у каждой место под один эффект, и под ними пассивные.
    /// Героиня отвечает на всё лицом и телом: на выбранную строку, на «Точно?», на карточку под мышью. Навели на карточку — та вырастает и рассказывает, что делает, соседние сжимаются.
    /// Меню слушает мышь, W и S, стрелки, Enter и Пробел. То, что обрывает вылазку, переспрашивает. Билд берёт из BuildSheet.
    /// Ставить в сцену ничего не нужно: появляется сам там, где есть PlayerInputReader.
    /// </summary>
    [DefaultExecutionOrder(29)] // раньше окна карточек: Esc закрывает и его
    public sealed class PauseMenu : MonoBehaviour
    {
        // Места в точках экрана 1920 × 1080 от середины, время настоящее.
        // Настроение героини под каждую строку и под карточку по уровню, сцены в HeroMoods.txt. Вторые — когда переспросили.
        private static readonly string[] Moods = { "пауза", "заново", "выйти" }, Doubts = { "пауза", "заново_точно", "выйти_точно" }, Tastes = { "место_1", "место_2", "место_3" };
        private static readonly Vector2 MenuAt = new Vector2(-960f, 250f), GridAt = new Vector2(192f, 356f), SignAt = new Vector2(70f, -40f);
        private const float Step = 92f, Plate = 520f;                      // строка меню и плашка под выбранной
        private const float KeyWide = 142f, Gap = 14f;                     // подпись кнопки и просвет между местами
        private const float Whole = EffectCard.Wide * 2f + Gap;            // ширина ряда: одно место кнопки или все пассивные
        private static readonly Vector2 SimpleSize = new Vector2(KeyWide + Whole, 80f); // место под простые карточки: до нижнего края экрана
        private const float Quick = 26f;                                   // как быстро карточки растут и сжимаются
        private const float Guard = 0.25f;                                 // столько не принимает выбор: Esc жмут посреди драки

        private sealed class Line
        {
            public RectTransform Box;
            public UiShape Back;
            public TextMeshProUGUI Text;
            public string Name;
            public float On;
        }

        /// <summary>Ряд билда: кнопка со своими местами или, последним, пассивные.</summary>
        private sealed class Row
        {
            public TextMeshProUGUI Name;
            public EffectCard[] Cards;
            public float[] Grown; // насколько каждая выросла под мышью
            public float Tall;
        }

        private readonly Line[] lines = new Line[3];
        private readonly Row[] rows = new Row[BuildSheet.Buttons + 1];
        private PlayerInputReader input;
        private PlayerVitals vitals;
        private PlayerRobots robots;
        private Animator body;
        private UpgradeMenu cards;
        private CutScreen cut;
        private RectTransform menu, grid, sign;
        private TextMeshProUGUI simple; // простые карточки строкой под билдом
        private int on, sure = -1;           // выбранная строка; та, о которой переспросили
        private int row = -1, place;         // место под мышью: ряд и номер в нём. Мышь мимо — ряд меньше нуля
        private float pace = 1f;
        private bool shutting, bare;         // закрывается; в билде пока ничего
        private System.Action after;          // что сделать, когда экран захлопнется
        private Vector2 resting;

        public bool IsOpen { get; private set; }

        /// <summary>Где на экране строка меню и место билда: для проверок без рук.</summary>
        public RectTransform LineAt(int place) => lines[place].Box;
        public RectTransform SlotAt(int button, int slot) => rows[button].Cards[slot].Box;
        /// <summary>То же для пассивных.</summary>
        public RectTransform AsideAt(int index) => rows[BuildSheet.Buttons].Cards[index].Box;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Prepare()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Opened;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Opened;
            Opened(default, default);
        }

        private static void Opened(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            var found = FindFirstObjectByType<PlayerInputReader>();
            if (found == null || FindFirstObjectByType<PauseMenu>() != null) return;
            var made = new GameObject("Пауза").AddComponent<PauseMenu>();
            made.input = found;
            made.vitals = found.GetComponent<PlayerVitals>();
            made.robots = found.GetComponent<PlayerRobots>();
            made.body = found.GetComponentInChildren<Animator>();
            made.Build();
        }

        // ───────── Сборка ─────────

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 61; // поверх окна карточек
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            cut = CutScreen.Make("Пауза", transform, CutWay.Down);

            // Знак её имени, 椿, еле виден на бумаге за спиной.
            TextMeshProUGUI name = UiKit.Text(cut.Under, 900f, Color.Lerp(UiPalette.Cream, UiPalette.Graphite, 0.055f), TextAlignmentOptions.Center, true);
            name.text = "椿";
            sign = name.rectTransform;
            sign.sizeDelta = Vector2.one * 1400f;

            menu = Tilted("Меню", MenuAt, cut.Behind); // героиня стоит перед ним: клинок и рукав ложатся поверх плашки
            string[] names = { "Продолжить", "Новая вылазка", "Выйти" };
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i] = new Line { Name = names[i], Box = UiKit.Box(names[i], menu) };
                line.Box.anchorMin = line.Box.anchorMax = line.Box.pivot = Vector2.up;
                line.Box.sizeDelta = new Vector2(Plate, Step);
                line.Back = UiShape.Make("Плашка", line.Box, UiPalette.Cream, 15f);
                line.Back.rectTransform.anchorMin = line.Back.rectTransform.anchorMax = line.Back.rectTransform.pivot = new Vector2(0f, 0.5f);
                line.Back.rectTransform.anchoredPosition = new Vector2(-120f, 0f);
                line.Text = UiKit.Text(line.Box, 43f, UiPalette.Cream, TextAlignmentOptions.Left, true);
                UiKit.Stretch(line.Text.rectTransform);
                line.Text.rectTransform.offsetMin = new Vector2(54f, 0f);
                line.Text.text = names[i];
            }

            grid = Tilted("Билд", GridAt, cut.Front);
            for (int i = 0; i < rows.Length; i++)
            {
                string title = i < BuildSheet.Buttons ? BuildSheet.NameOf(i) : "Пассивно";
                int places = i < BuildSheet.Buttons ? BuildSheet.Slots : BuildSheet.Asides;
                Row made = rows[i] = new Row { Tall = EffectCard.Tall, Cards = new EffectCard[places], Grown = new float[places] };
                made.Name = UiKit.Text(grid, title.Length > 6 ? 28f : title.Length > 5 ? 37f : 46f, UiPalette.Black, TextAlignmentOptions.BaselineRight, true);
                made.Name.text = title;
                made.Name.rectTransform.anchorMin = made.Name.rectTransform.anchorMax = Vector2.up;
                made.Name.rectTransform.pivot = new Vector2(1f, 0.5f);
                made.Name.rectTransform.sizeDelta = new Vector2(300f, 0f);
                for (int slot = 0; slot < places; slot++) made.Cards[slot] = new EffectCard(grid);
            }
            simple = UiKit.Text(grid, 24f, UiPalette.Black, TextAlignmentOptions.TopLeft);
            simple.textWrappingMode = TextWrappingModes.Normal;
            simple.lineSpacing = -12f;
            simple.enableAutoSizing = true; // взято много — мельче, чтобы влезло всё
            simple.fontSizeMax = 24f;
            simple.fontSizeMin = 15f;
            simple.rectTransform.anchorMin = simple.rectTransform.anchorMax = simple.rectTransform.pivot = Vector2.up;
            simple.rectTransform.sizeDelta = SimpleSize;
            cut.Hide();
            if (vitals != null) vitals.Began += OnBegan;
        }

        /// <summary>Пустышка вдоль того же наклона, что и слово: левый верхний угол в точке at.</summary>
        private static RectTransform Tilted(string title, Vector2 at, RectTransform layer)
        {
            RectTransform box = UiKit.Box(title, layer);
            box.anchorMin = box.anchorMax = Vector2.one * 0.5f;
            box.pivot = Vector2.up;
            box.sizeDelta = Vector2.zero;
            box.anchoredPosition = at;
            box.localRotation = Quaternion.Euler(0f, 0f, CutScreen.Angle);
            return box;
        }

        private void OnDestroy()
        {
            if (vitals != null) vitals.Began -= OnBegan;
            if (IsOpen) Close();
        }

        /// <summary>Новая вылазка под открытым окном: её начали не отсюда, а клавишей для проб.</summary>
        private void OnBegan()
        {
            if (!IsOpen) return;
            after = null;
            Close();
        }

        // ───────── Открыть и закрыть ─────────

        private void Update()
        {
            if (input == null) return;
            if (IsOpen)
            {
                Listen();
                return;
            }
            if (!input.PausePressed) return;
            if (cards == null) cards = FindFirstObjectByType<UpgradeMenu>();
            if (cards != null && cards.IsOpen) input.UpgradePressed = true; // Esc закрывает и выбор карточки, так же как Tab
            else if (cards != null && cards.List.IsOpen) cards.List.Close(); // и список для проб на F7
            else if (!input.Paused && (vitals == null || !vitals.IsDead) && (robots == null || !robots.Calls)) Open();
        }

        private void Open()
        {
            IsOpen = true;
            shutting = false;
            after = null;
            on = 0;
            sure = row = -1;
            resting = input.Pointer;
            bare = true;
            for (int i = 0; i < rows.Length; i++)
                for (int slot = 0; slot < rows[i].Cards.Length; slot++)
                {
                    rows[i].Cards[slot].Fill(i, i < BuildSheet.Buttons ? BuildSheet.At(i, slot) : BuildSheet.PassiveAt(slot));
                    bare &= rows[i].Cards[slot].Effect == null;
                }
            simple.text = BuildSheet.Simple?.Invoke() ?? "";
            foreach (Line line in lines) line.On = 0f;
            Write();
            pace = Time.timeScale;
            Time.timeScale = 0f;
            input.Paused = true;
            Cursor.lockState = CursorLockMode.None;
            if (cards != null) cards.enabled = false; // Tab под паузой ничего не открывает, и героине никто не включает аниматор
            cut.Open("пауза");
        }

        private void Shut(System.Action then = null)
        {
            if (shutting) return;
            shutting = true;
            after = then;
            cut.Shut();
        }

        private void Close()
        {
            IsOpen = shutting = false;
            Time.timeScale = pace;
            if (input != null) input.Paused = false;
            Cursor.lockState = CursorLockMode.Locked;
            if (body != null) body.enabled = true;
            if (cards != null) cards.enabled = true;
            if (cut != null) cut.Hide();
            System.Action then = after;
            after = null;
            then?.Invoke();
        }

        private void Again()
        {
            var shore = FindFirstObjectByType<ShoreMap>();
            if (shore != null) shore.Again();
            else if (vitals != null) vitals.Begin();
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ───────── Выбор ─────────

        private void Listen()
        {
            if (!cut.IsReady) return;
            if (shutting)
            {
                if (cut.IsShut) Close();
                return;
            }
            if (input.PausePressed)
            {
                Shut();
                return;
            }
            int was = on;
            bool moved = (input.Pointer - resting).sqrMagnitude > 4f;
            resting = input.Pointer;
            int under = -1;
            for (int i = 0; i < lines.Length; i++)
                if (Under(lines[i].Box)) under = i;
            if (moved && under >= 0) on = under;
            if (input.StepPressed != 0) on = (on + input.StepPressed + lines.Length) % lines.Length;
            if (on != was)
            {
                sure = -1;
                Write();
            }

            row = -1;
            for (int i = 0; i < rows.Length; i++)
                for (int slot = 0; slot < rows[i].Cards.Length; slot++)
                    if (rows[i].Cards[slot].Effect != null && Under(rows[i].Cards[slot].Box)) (row, place) = (i, slot);
            if (cut.Clock < Guard) return;
            if (input.ConfirmPressed || (input.Clicked && under >= 0)) Press(input.ConfirmPressed ? on : under);
        }

        private bool Under(RectTransform box) => RectTransformUtility.RectangleContainsScreenPoint(box, input.Pointer, null);

        private void Press(int line)
        {
            on = line;
            if (line == 0) Shut();
            else if (sure == line) Shut(line == 1 ? Again : (System.Action)Quit);
            else
            {
                sure = line;
                Write();
            }
        }

        private void Write()
        {
            for (int i = 0; i < lines.Length; i++) lines[i].Text.text = i == sure ? "Точно?" : lines[i].Name;
        }

        // ───────── Каждый кадр ─────────

        private void LateUpdate()
        {
            if (!IsOpen) return;
            // На стоящем времени аниматор возвращал бы голую позу клипа, без прицела и взгляда. Выключаем, когда кадр уже дорисован.
            if (body != null && body.enabled) body.enabled = false;
            if (!cut.IsReady) return;
            float dt = CutScreen.Step, soft = 1f - Mathf.Exp(-Quick * dt);
            for (int i = 0; i < lines.Length; i++)
            {
                Line line = lines[i];
                line.On = Mathf.Lerp(line.On, i == on ? 1f : 0f, soft);
                line.Box.anchoredPosition = new Vector2(-700f * (1f - Come(0.1f + 0.03f * i, 0.2f)), -Step * i);
                line.Back.rectTransform.sizeDelta = new Vector2((Plate + 120f) * line.On, Step - 6f);
                line.Back.enabled = line.On > 0.02f;
                line.Back.color = i == sure ? UiPalette.Red : UiPalette.Cream;
                line.Text.color = i == sure ? UiPalette.Cream : Color.Lerp(UiPalette.Cream, UiPalette.Black, line.On);
            }
            if (!shutting) cut.Mood(row >= 0 ? Tastes[rows[row].Cards[place].Depth] : on == sure ? Doubts[on] : on == 0 && bare ? "пусто" : Moods[on]);
            sign.anchoredPosition = SignAt + new Vector2(500f * (1f - Come(0.05f, 0.4f)), 0f);
            Spread(soft);
        }

        /// <summary>Раскладывает билд. Общая высота и ширина всегда одни: одна карточка растёт за счёт остальных.</summary>
        private void Spread(float soft)
        {
            float tight = (EffectCard.Tall * rows.Length - EffectCard.TallOn) / (rows.Length - 1), down = 0f;
            for (int i = 0; i < rows.Length; i++)
            {
                Row line = rows[i];
                bool mine = i == row;
                line.Tall = Mathf.Lerp(line.Tall, row < 0 ? EffectCard.Tall : mine ? EffectCard.TallOn : tight, soft);
                float come = 1f - Come(0.12f + 0.035f * i, 0.24f), right = KeyWide + 1400f * come;
                int many = line.Cards.Length;
                float even = (Whole - Gap * (many - 1)) / many, most = 0f;
                for (int slot = 0; slot < many; slot++)
                {
                    line.Grown[slot] = Mathf.Lerp(line.Grown[slot], mine && slot == place ? 1f : 0f, soft);
                    most += line.Grown[slot];
                }
                // Место одно — растёт только вверх. Соседки делят ряд по длине названий, а та, на которую навели, растёт за счёт остальных.
                float whole = even * many, over = 0f, tightest = (whole - EffectCard.WideOn) / Mathf.Max(many - 1, 1);
                for (int slot = 0; slot < many; slot++) over += line.Cards[slot].Wish - EffectCard.Least;
                float spare = whole - EffectCard.Least * many, part = over > spare ? spare / over : 1f, bonus = Mathf.Max(spare - over, 0f) / many;
                for (int slot = 0; slot < many; slot++)
                {
                    float rest = EffectCard.Least + (line.Cards[slot].Wish - EffectCard.Least) * part + bonus;
                    float wide = many == 1 ? even : rest + (EffectCard.WideOn - rest) * line.Grown[slot] - (rest - tightest) * (most - line.Grown[slot]);
                    line.Cards[slot].Lay(new Vector2(right, -down), wide, line.Tall, line.Grown[slot]);
                    right += wide + Gap;
                }
                line.Name.rectTransform.anchoredPosition = new Vector2(KeyWide - 16f + 1400f * come, -down - line.Tall + 12f);
                line.Name.color = Color.Lerp(line.Name.color, mine ? UiPalette.Red : UiPalette.Black, soft);
                down += line.Tall + Gap;
            }
            simple.rectTransform.anchoredPosition = new Vector2(1400f * (1f - Come(0.12f + 0.035f * rows.Length, 0.24f)), -down);
        }

        /// <summary>Насколько на месте то, что прилетает через delay секунд: от 0 до 1. На закрытии всё уходит разом.</summary>
        private float Come(float delay, float time) => shutting ? cut.Shown : UiKit.Pop(UiKit.Part(cut.Clock, delay, time), 0.6f);
    }
}
