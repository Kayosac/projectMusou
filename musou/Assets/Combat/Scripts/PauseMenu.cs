using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Пауза на Esc. Катана рубит экран сверху вниз: слева на застывшем кадре меню, справа на бумаге героиня и билд, четыре кнопки по два места.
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
        private static readonly Vector2 MenuAt = new Vector2(-960f, 250f), GridAt = new Vector2(172f, 356f), SignAt = new Vector2(70f, -40f);
        private const float Step = 92f, Plate = 520f;                      // строка меню и плашка под выбранной
        private const float KeyWide = 142f, Gap = 14f;                     // подпись кнопки и просвет между местами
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

        private sealed class Button
        {
            public TextMeshProUGUI Name;
            public readonly EffectCard[] Cards = new EffectCard[BuildSheet.Slots];
            public readonly float[] Wide = new float[BuildSheet.Slots];
            public float Tall;
        }

        private readonly Line[] lines = new Line[3];
        private readonly Button[] buttons = new Button[BuildSheet.Buttons];
        private PlayerInputReader input;
        private PlayerVitals vitals;
        private PlayerRobots robots;
        private Animator body;
        private UpgradeMenu cards;
        private CutScreen cut;
        private RectTransform menu, grid, sign;
        private int on, sure = -1, over = -1; // выбранная строка; та, о которой переспросили; место под мышью, кнопка × 2 + место
        private float pace = 1f;
        private bool shutting;
        private System.Action after;          // что сделать, когда экран захлопнется
        private Vector2 resting;

        public bool IsOpen { get; private set; }

        /// <summary>Где на экране строка меню и место билда: для проверок без рук.</summary>
        public RectTransform LineAt(int place) => lines[place].Box;
        public RectTransform SlotAt(int button, int slot) => buttons[button].Cards[slot].Box;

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

            menu = Tilted("Меню", MenuAt);
            string[] names = { "Продолжить", "Новая вылазка", "Выйти" };
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i] = new Line { Name = names[i], Box = UiKit.Box(names[i], menu) };
                line.Box.anchorMin = line.Box.anchorMax = line.Box.pivot = Vector2.up;
                line.Box.sizeDelta = new Vector2(Plate, Step);
                line.Back = UiShape.Make("Плашка", line.Box, UiPalette.Cream, 15f);
                line.Back.rectTransform.anchorMin = line.Back.rectTransform.anchorMax = line.Back.rectTransform.pivot = new Vector2(0f, 0.5f);
                line.Back.rectTransform.anchoredPosition = new Vector2(-120f, 0f);
                line.Text = UiKit.Text(line.Box, 48f, UiPalette.Cream, TextAlignmentOptions.Left, true);
                UiKit.Stretch(line.Text.rectTransform);
                line.Text.rectTransform.offsetMin = new Vector2(62f, 0f);
                line.Text.text = names[i];
            }

            grid = Tilted("Билд", GridAt);
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i] = new Button { Tall = EffectCard.Tall };
                button.Name = UiKit.Text(grid, BuildSheet.NameOf(i).Length > 5 ? 37f : 46f, UiPalette.Black, TextAlignmentOptions.BaselineRight, true);
                button.Name.text = BuildSheet.NameOf(i);
                button.Name.rectTransform.anchorMin = button.Name.rectTransform.anchorMax = Vector2.up;
                button.Name.rectTransform.pivot = new Vector2(1f, 0.5f);
                button.Name.rectTransform.sizeDelta = new Vector2(300f, 0f);
                for (int slot = 0; slot < BuildSheet.Slots; slot++)
                {
                    button.Cards[slot] = new EffectCard(grid);
                    button.Wide[slot] = EffectCard.Wide;
                }
            }
            cut.Hide();
            if (vitals != null) vitals.Began += OnBegan;
        }

        /// <summary>Пустышка вдоль того же наклона, что и слово: левый верхний угол в точке at.</summary>
        private RectTransform Tilted(string title, Vector2 at)
        {
            RectTransform box = UiKit.Box(title, cut.Front);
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
            sure = over = -1;
            resting = input.Pointer;
            for (int i = 0; i < buttons.Length; i++)
                for (int slot = 0; slot < BuildSheet.Slots; slot++) buttons[i].Cards[slot].Fill(i, BuildSheet.At(i, slot));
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

            over = -1;
            for (int i = 0; i < buttons.Length * BuildSheet.Slots; i++)
            {
                EffectCard card = buttons[i / BuildSheet.Slots].Cards[i % BuildSheet.Slots];
                if (card.Effect != null && Under(card.Box)) over = i;
            }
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
            if (!shutting) cut.Mood(over >= 0 ? Tastes[buttons[over / BuildSheet.Slots].Cards[over % BuildSheet.Slots].Depth] : on == sure ? Doubts[on] : Moods[on]);
            sign.anchoredPosition = SignAt + new Vector2(500f * (1f - Come(0.05f, 0.4f)), 0f);
            Spread(soft);
        }

        /// <summary>Раскладывает билд. Общая высота и ширина всегда одни: одна карточка растёт за счёт остальных.</summary>
        private void Spread(float soft)
        {
            int row = over / BuildSheet.Slots, place = over % BuildSheet.Slots;
            float tight = (EffectCard.Tall * buttons.Length - EffectCard.TallOn) / (buttons.Length - 1), down = 0f;
            for (int i = 0; i < buttons.Length; i++)
            {
                Button button = buttons[i];
                bool mine = over >= 0 && i == row;
                button.Tall = Mathf.Lerp(button.Tall, over < 0 ? EffectCard.Tall : mine ? EffectCard.TallOn : tight, soft);
                float come = 1f - Come(0.12f + 0.035f * i, 0.24f), right = KeyWide + 1400f * come;
                for (int slot = 0; slot < BuildSheet.Slots; slot++)
                {
                    button.Wide[slot] = Mathf.Lerp(button.Wide[slot], !mine ? EffectCard.Wide : slot == place ? EffectCard.WideOn : EffectCard.Wide * BuildSheet.Slots - EffectCard.WideOn, soft);
                    button.Cards[slot].Lay(new Vector2(right, -down), button.Wide[slot], button.Tall);
                    right += button.Wide[slot] + Gap;
                }
                button.Name.rectTransform.anchoredPosition = new Vector2(KeyWide - 16f + 1400f * come, -down - button.Tall + 12f);
                button.Name.color = Color.Lerp(button.Name.color, mine ? UiPalette.Red : UiPalette.Black, soft);
                down += button.Tall + Gap;
            }
        }

        /// <summary>Насколько на месте то, что прилетает через delay секунд: от 0 до 1. На закрытии всё уходит разом.</summary>
        private float Come(float delay, float time) => shutting ? cut.Shown : UiKit.Pop(UiKit.Part(cut.Clock, delay, time), 0.6f);
    }
}
