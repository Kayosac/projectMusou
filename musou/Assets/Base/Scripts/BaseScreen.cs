using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// База между вылазками, вид сверху. Платы, модули и жители стоят в 3D (BaseStage, модели в Base/Art), поверх плоские только цифры, кнопки и подсказка.
    /// Модуль тащат мышью в порт и обратно, выключенный включают щелчком.
    /// Считает всё BaseStore, числа и платы в BaseBook, что модули дают на вылазке — в BaseGear. Открывает и закрывает ShoreMap.
    /// Пока база открыта, игровое время стоит, здесь всё живёт по настоящему.
    /// </summary>
    [DefaultExecutionOrder(41)]
    public sealed class BaseScreen : MonoBehaviour
    {
        // Сцена, метры. Верх плат на нуле, x вправо, z вглубь.
        private const float Cell = 1.1f, Wide = 2.3f, High = 0.46f;   // модуль: малый квадратный, большой ест вдвое больше и вдвое длиннее; высота
        private const float Rim = 0.09f, Edge = 0.14f, Deep = 0.02f;  // бортик порта: толщина, высота; дно
        private const float Row = 1.36f, Gap = 0.3f;                  // насколько ряд лежащих ближе к камере, чем край плат; просвет в ряду
        private const float Lift = 0.7f;                              // на какой высоте несут
        private const float Reach = 0.85f;                            // ближе этого к середине порта модуль встаёт сам
        // Экран, точки при высоте 1080.
        private const float Side = 70f, FootY = -455f, PowerY = 462f;
        private const float Unveil = 0.35f, Veiling = 0.18f, Clearing = 0.45f; // проявилась, закрылась, рассеялась над вылазкой
        private const float Start = 8f;                               // сдвинули мышь на столько — это уже тащат, а не щёлкнули
        private const float Doubt = 0.5f, Beat = 0.35f;               // сколько горит то, что сейчас вырубит, и пауза между ними
        private const float Quick = 20f;
        private const float Wait = 0.25f;                             // столько держать мышь на модуле, чтобы он рассказал о себе
        private const float Sight = 3f;                               // столько Картограф называет один остров, с
        private const float Glow = 14000f;                            // свечение включённого, ниты

        // Свет железа: это мир, а не интерфейс, цвета свои.
        private static readonly Color Alive = new Color(0.25f, 0.95f, 0.8f), Alarm = new Color(1f, 0.25f, 0.06f), Forge = new Color(1f, 0.5f, 0.1f), Bright = new Color(0.75f, 1f, 0.95f), Dim = new Color(0.8f, 0.1f, 0.04f);
        private static readonly Color Board = new Color(0.1f, 0.3f, 0.19f), Dark = new Color(0.07f, 0.07f, 0.08f), Pins = new Color(0.8f, 0.62f, 0.32f); // для плат и модулей без модели

        private enum State { Away, Shown, Leaving, Clearing }

        private sealed class Chip
        {
            public BaseStore.Module Module;
            public Transform Box;
            public BaseStage.Shine Guide;
            public Transform Fan;
            public BaseResident Resident;
            public readonly List<BaseStage.Block> Pips = new List<BaseStage.Block>();
            public Vector3 At, Pace; // середина низа, скорость: по ней кренится в руке
            public float Lit, Kick, Until, Spin; // насколько горит, вспышка, до какого времени ещё горит после перегруза
            public Vector3 Size => new Vector3(Module.Row.large ? Wide : Cell, High, Cell);
        }

        private sealed class Socket
        {
            public string Key;
            public BaseStage.Shine Ring;
            public Vector3 At; // от середины платы
            public Vector2 Size;
        }

        private sealed class Plate
        {
            public BaseBook.Board Row;
            public Transform Box;
            public float Come, Delay; // 0 — ещё не приехала, 1 — на месте; через сколько секунд поедет
            public readonly List<(BaseBook.Track row, BaseStage.Shine shine)> Tracks = new List<(BaseBook.Track, BaseStage.Shine)>();
            public float Drop => 5f * (1f - UiKit.Out(Come)); // насколько ещё висит над местом
            public readonly List<Socket> Sockets = new List<Socket>();
            public BaseStage.Shine Heart, Ember;
            public Light Lamp, Coal;
            public Vector3 At => new Vector3(Row.at.x, 0f, Row.at.y);
        }

        private sealed class Button
        {
            public RectTransform Box;
            public UiShape Back;
            public TextMeshProUGUI Text;
            public Color Calm, Hot, Ink, Lit;
            public Func<bool> Can;
            public Action Press;
            public bool Shown = true;
            public float On;
        }

        private readonly List<Plate> plates = new List<Plate>();
        private readonly List<Chip> chips = new List<Chip>();
        private readonly List<Button> buttons = new List<Button>();
        private readonly List<UiShape> cells = new List<UiShape>(), holes = new List<UiShape>();
        private readonly List<Canvas> covered = new List<Canvas>();
        private PlayerController hero;
        private PlayerInputReader input;
        private Action depart;
        private BaseStage stage;
        private RectTransform root, tip, bar;
        private UiShape veil;
        private CanvasGroup words;
        private TextMeshProUGUI current, currentName, power, news, tipName, tipWords;
        private Button go, grow, probe;
        private readonly List<Button> probes = new List<Button>();
        private GameObject upgrades, vitals;
        private State state;
        private Chip under; // модуль под жителем, за которого взялись
        private BaseStore.Module broke; // чья прокачка сорвалась и когда
        private float brokeAt;
        private Chip held, over, asked, hushed; // держат; под мышью; о ком рассказываем; только что бросили — молчит, пока мышь не уйдёт
        private Vector2 pressed;
        private Vector3 grip;
        private bool drags, probing, byBody; // взяли не за модуль, а за самого жителя
        private bool picking;   // выбирают, кого отдать Механику
        private bool greeting;  // первое возвращение: подсвечено, с чего начать
        private float hint;     // насколько горит эта подсветка
        private Chip gift;      // принесённый модуль
        private Socket slot;    // и порт для него
        private readonly List<BaseBook.Pair> paired = new List<BaseBook.Pair>();
        private List<(string isle, int left)> isles;
        private float isleAt;
        private float clock, age, pace = 1f, told, shake, hover;

        public BaseStore Store { get; private set; }
        public bool IsOpen => state == State.Shown || state == State.Leaving;

        /// <param name="depart">Собрать новую карту и начать вылазку. Когда она готова, позвать Close.</param>
        public static BaseScreen Make(RunPurse purse, PlayerController hero, Action depart)
        {
            var made = new GameObject("База").AddComponent<BaseScreen>();
            made.Store = new BaseStore(BaseBook.Open(), purse);
            made.Store.Broke += made.OnBroke;
            made.hero = hero;
            made.input = hero.GetComponent<PlayerInputReader>();
            made.depart = depart;
            made.stage = new BaseStage(made.Store.Book);
            made.Build();
            return made;
        }

        /// <summary>Поправки от включённых модулей, в начале каждой вылазки.</summary>
        public void Equip() => BaseGear.Equip(Store, hero);

        // ───────── Для проверок без рук: где что на экране, в точках экрана ─────────

        public Vector2 ChipAt(string module)
        {
            Chip chip = chips.Find(c => c.Module.Row.id == module);
            return stage.OnScreen(chip.At + Vector3.up * High);
        }

        public Vector2 PortAt(string key)
        {
            foreach (Plate plate in plates)
                foreach (Socket socket in plate.Sockets) if (socket.Key == key) return stage.OnScreen(plate.At + socket.At);
            return Vector2.zero;
        }

        /// <summary>Где сам житель.</summary>
        public Vector2 BodyAt(string module) => stage.OnScreen(chips.Find(c => c.Module.Row.id == module).Resident.Body.center);
        public string SaysOf(string module) => chips.Find(c => c.Module.Row.id == module)?.Resident?.Says ?? "";
        /// <summary>Какие пары сейчас горят.</summary>
        public IReadOnlyList<BaseBook.Pair> Paired => paired;
        public string News => told > 0f ? news.text : "";
        public bool Picks => picking;
        /// <summary>Что подсвечено при первом возвращении: порт, «power» или ничего.</summary>
        public string Hinted => !greeting || hint <= 0f ? "" : gift != null ? slot.Key : "power";
        public string TipText => tip.gameObject.activeSelf ? tipName.text + "\n" + tipWords.text : "";
        public BaseResident.Mood ResidentOf(string module) => chips.Find(c => c.Module.Row.id == module)?.Resident?.State ?? BaseResident.Mood.Away;

        /// <summary>Пустое место мимо плат.</summary>
        public Vector2 ShelfAt => stage.OnScreen(new Vector3(Middle.x, 0f, ShelfZ));
        public Vector2 GoAt => Centre(go.Box);
        public Vector2 GrowAt => Centre(grow.Box);
        public bool Grows => grow.Shown && grow.Box.gameObject.activeSelf;
        public Vector2 ProbeAt(int index) => Centre(index < 0 ? probe.Box : probes[index].Box);

        private static Vector2 Centre(RectTransform box) => RectTransformUtility.WorldToScreenPoint(null, box.TransformPoint(box.rect.center));

        // ───────── Сборка экрана ─────────

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 80; // под листом с итогом
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            root = (RectTransform)transform;
            RectTransform layer = UiKit.Box("Цифры и кнопки", root);
            UiKit.Stretch(layer);
            words = layer.gameObject.AddComponent<CanvasGroup>();
            words.blocksRaycasts = words.interactable = false;

            current = Words(layer, 92f, UiPalette.Cream, TextAlignmentOptions.Left, true, new Vector2(0f, 1f), new Vector2(Side, -78f));
            currentName = Words(layer, 30f, UiPalette.Cream, TextAlignmentOptions.Left, false, new Vector2(0f, 1f), new Vector2(Side, -146f));
            currentName.text = "тока";
            bar = UiKit.Box("Питание", layer);
            bar.sizeDelta = Vector2.zero;
            bar.anchoredPosition = new Vector2(0f, PowerY);
            power = Words(bar, 30f, UiPalette.Cream, TextAlignmentOptions.Center, true, Vector2.one * 0.5f, new Vector2(0f, 38f));
            news = Words(layer, 28f, UiPalette.Cream, TextAlignmentOptions.Center, true, Vector2.one * 0.5f, new Vector2(0f, 332f));

            grow = Key(layer, "", new Vector2(0.5f, 0.5f), new Vector2(0f, PowerY - 72f), new Vector2(430f, 52f), 25f, UiPalette.Cream, UiPalette.Red, UiPalette.Graphite, Grow);
            grow.Can = () => Store.NextPower != null && Store.Current >= Store.NextPower.price;
            go = Key(layer, "На вылазку", new Vector2(1f, 0f), new Vector2(-Side - 180f, 540f + FootY), new Vector2(360f, 92f), 44f, UiPalette.Red, UiPalette.Cream, UiPalette.Cream, Depart);
            go.Lit = UiPalette.Black;

            if (Application.isEditor || Debug.isDebugBuild) Probes(layer);

            tip = UiKit.Box("Подсказка", layer);
            UiKit.Stretch(UiShape.Make("Фон", tip, UiPalette.Cream).rectTransform);
            tipName = UiKit.Text(tip, 32f, UiPalette.Black, TextAlignmentOptions.TopLeft, true);
            tipWords = UiKit.Text(tip, 24f, UiPalette.Graphite, TextAlignmentOptions.TopLeft);
            foreach (TextMeshProUGUI text in new[] { tipName, tipWords })
            {
                UiKit.Stretch(text.rectTransform);
                text.rectTransform.offsetMin = new Vector2(24f, 12f);
            }
            tipName.rectTransform.offsetMax = new Vector2(-24f, -16f);
            tipWords.rectTransform.offsetMax = new Vector2(-24f, -62f);
            tipWords.lineSpacing = 12f;
            tip.gameObject.SetActive(false);

            veil = UiShape.Make("Пелена", root, UiPalette.Black);
            UiKit.Stretch(veil.rectTransform);
            gameObject.SetActive(false);
        }

        /// <summary>Панель для проб. В игру не пойдёт: в обычной сборке её нет.</summary>
        private void Probes(RectTransform layer)
        {
            probe = Key(layer, "пробы", new Vector2(0f, 0f), new Vector2(Side + 60f, 540f + FootY), new Vector2(120f, 44f), 22f, UiPalette.Graphite, UiPalette.SoftGraphite, UiPalette.Cream, () => probing = !probing);
            void Add(string title, Action act)
            {
                Button key = Key(layer, title, new Vector2(0f, 0f), new Vector2(Side + 240f + 225f * probes.Count, 540f + FootY), new Vector2(210f, 44f), 22f, UiPalette.SoftGraphite, UiPalette.Red, UiPalette.Cream, act);
                key.Shown = false;
                probes.Add(key);
            }
            Add("+50 тока", () => Store.Grant(50));
            Add("все модули", () =>
            {
                foreach (BaseBook.Module row in Store.Book.modules) Store.GiveModule(row);
            });
            Add("ещё плата", () => Blow(Store.GiveBoard(Array.Find(Store.Book.boards, b => !Store.Has(b)))));
            Add("сбросить базу", Store.Reset);
            Add("закончить прокачку", Store.Hasten);
        }

        private static TextMeshProUGUI Words(RectTransform parent, float size, Color color, TextAlignmentOptions align, bool bold, Vector2 corner, Vector2 at)
        {
            TextMeshProUGUI text = UiKit.Text(parent, size, color, align, bold);
            RectTransform box = text.rectTransform;
            box.anchorMin = box.anchorMax = corner;
            box.pivot = new Vector2(align == TextAlignmentOptions.Left ? 0f : 0.5f, 0.5f);
            box.sizeDelta = new Vector2(900f, size * 1.4f);
            box.anchoredPosition = at;
            return text;
        }

        private Button Key(RectTransform layer, string title, Vector2 corner, Vector2 at, Vector2 size, float letters, Color calm, Color hot, Color ink, Action press)
        {
            var made = new Button { Box = UiKit.Box(title.Length > 0 ? title : "Кнопка", layer), Calm = calm, Hot = hot, Ink = ink, Lit = UiPalette.Cream, Press = press };
            made.Box.anchorMin = made.Box.anchorMax = corner;
            made.Box.sizeDelta = size;
            made.Box.anchoredPosition = at;
            made.Back = UiShape.Make("Плашка", made.Box, calm);
            UiKit.Stretch(made.Back.rectTransform);
            made.Text = UiKit.Text(made.Box, letters, ink, TextAlignmentOptions.Center, true);
            UiKit.Stretch(made.Text.rectTransform);
            made.Text.text = title;
            buttons.Add(made);
            return made;
        }

        private static UiShape Square(string title, Transform parent, float size, Color color)
        {
            UiShape made = UiShape.Make(title, parent, color);
            made.rectTransform.sizeDelta = Vector2.one * size;
            return made;
        }

        // ───────── Сборка болванок ─────────

        private Plate Make(BaseBook.Board row)
        {
            var plate = new Plate { Row = row, Box = new GameObject(row.title).transform };
            plate.Box.SetParent(stage.Root, false);
            if (row.model == null) Rough(plate);
            else
            {
                Transform model = stage.Put(row.model, plate.Box, Vector3.zero);
                foreach (BaseBook.Port port in row.ports)
                    plate.Sockets.Add(new Socket { Key = BaseStore.Key(row, port), At = new Vector3(port.at.x, 0f, port.at.y), Size = SizeOf(port), Ring = stage.Glow(model, "Ring " + port.name) });
                foreach (BaseBook.Track track in row.tracks) plate.Tracks.Add((track, stage.Glow(model, $"Track {track.from}-{track.to}")));
                plate.Heart = stage.Glow(model, "Alive");
                plate.Ember = stage.Glow(model, "Ember");
            }
            foreach (BaseBook.Solder solder in row.solders)
            {
                var at = new Vector3(solder.at.x, 0.55f, solder.at.y);
                if (solder.fate == BaseBook.Fate.Alive) plate.Lamp = stage.Lamp(plate.Box, at + Vector3.up * 0.35f, new Color(1f, 0.93f, 0.86f), 3.4f);
                if (solder.fate == BaseBook.Fate.Burnt) plate.Coal = stage.Lamp(plate.Box, at, Alarm, 1.6f);
            }
            return plate;
        }

        private static Vector2 SizeOf(BaseBook.Port port) => new Vector2(port.large ? Wide : Cell, Cell);

        /// <summary>Плата без модели: текстолит, гнёзда и дорожки из коробок, прямо по записи в BaseBook.</summary>
        private void Rough(Plate plate)
        {
            BaseBook.Board row = plate.Row;
            stage.Box("Текстолит", plate.Box, new Vector3(0f, -0.03f, 0f), new Vector3(row.size.x, 0.06f, row.size.y), Board, 0.7f);
            stage.Words(row.title, plate.Box, new Vector3(0f, 0.01f, row.size.y * 0.5f - 0.3f), new Vector2(row.size.x - 0.5f, 0.4f), 0.24f, new Color(0.8f, 0.8f, 0.75f), TextAlignmentOptions.Left, true);
            foreach (BaseBook.Track track in row.tracks)
            {
                BaseBook.Port a = Array.Find(row.ports, p => p.name == track.from), b = Array.Find(row.ports, p => p.name == track.to);
                if (a == null || b == null)
                {
                    Debug.LogWarning($"[Base] {row.title}: дорожка {track.from}–{track.to} ведёт в порт, которого нет");
                    continue;
                }
                Transform line = new GameObject("Дорожка").transform;
                line.SetParent(plate.Box, false);
                Vector2 from = a.at;
                foreach (Vector2 bend in track.bends) from = Wire(line, from, bend);
                Wire(line, from, b.at);
                plate.Tracks.Add((track, stage.Glow(line, "Track")));
            }
            foreach (BaseBook.Port port in row.ports)
            {
                Vector2 size = SizeOf(port);
                var at = new Vector3(port.at.x, 0f, port.at.y);
                Transform ring = new GameObject("Гнездо " + port.name).transform;
                ring.SetParent(plate.Box, false);
                stage.Box("Дно", plate.Box, at + Vector3.up * 0.01f, new Vector3(size.x, 0.02f, size.y), Pins, 0.7f);
                float x = size.x * 0.5f + 0.03f + Rim * 0.5f, z = size.y * 0.5f + 0.03f + Rim * 0.5f;
                for (int i = 0; i < 4; i++)
                {
                    bool side = i < 2;
                    float way = (i & 1) == 0 ? -1f : 1f;
                    stage.Box("Ring", ring, at + new Vector3(side ? way * x : 0f, Edge * 0.5f, side ? 0f : way * z), side ? new Vector3(Rim, Edge, z * 2f + Rim) : new Vector3(x * 2f - Rim, Edge, Rim), Dark);
                }
                plate.Sockets.Add(new Socket { Key = BaseStore.Key(row, port), At = at, Size = size, Ring = stage.Glow(ring, "Ring") });
            }
        }

        private Vector2 Wire(Transform parent, Vector2 a, Vector2 b)
        {
            Vector2 middle = (a + b) * 0.5f, way = b - a;
            Transform line = stage.Box("Track", parent, new Vector3(middle.x, 0.006f, middle.y), new Vector3(way.magnitude + 0.08f, 0.012f, 0.1f), Pins, 0.7f).Box;
            line.localRotation = Quaternion.Euler(0f, -Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg, 0f);
            return b;
        }

        private Chip Make(BaseStore.Module module)
        {
            BaseBook.Module row = module.Row;
            var chip = new Chip { Module = module, Box = new GameObject(row.title).transform };
            chip.Box.SetParent(stage.Root, false);
            Transform model;
            if (row.model != null) model = stage.Put(row.model, chip.Box, Vector3.zero);
            else
            {
                Vector3 size = chip.Size;
                model = stage.Box("Корпус", chip.Box, new Vector3(0f, 0.12f, 0f), new Vector3(size.x - 0.06f, 0.24f, size.z - 0.06f), Dark, 0.5f).Box;
                for (int side = -1; side <= 1; side += 2) stage.Box("Guide", chip.Box, new Vector3(side * (size.x * 0.5f - 0.05f), 0.15f, 0f), new Vector3(0.03f, 0.06f, 0.84f), Dark);
                stage.Words(row.title, chip.Box, new Vector3(0f, 0.25f, -0.3f), new Vector2(size.x, 0.3f), 0.17f, new Color(0.8f, 0.8f, 0.75f), TextAlignmentOptions.Center, true);
                model = chip.Box;
            }
            chip.Guide = stage.Glow(model, "Guide");
            foreach (Transform part in model.GetComponentsInChildren<Transform>()) if (part.name == "Fan") chip.Fan = part;
            if (row.resident != null) chip.Resident = new BaseResident(stage, row);
            return chip;
        }

        /// <summary>Приводит сцену к тому, что есть на базе: новые платы и модули появляются, пропавшие уходят.</summary>
        private void Sync()
        {
            for (int i = plates.Count - 1; i >= 0; i--)
                if (!Store.Has(plates[i].Row))
                {
                    Destroy(plates[i].Box.gameObject);
                    plates.RemoveAt(i);
                }
            foreach (BaseBook.Board board in Store.Boards)
                if (!plates.Exists(p => p.Row == board)) plates.Add(Make(board));
            for (int i = chips.Count - 1; i >= 0; i--)
            {
                bool lives = false;
                foreach (BaseStore.Module module in Store.Modules) lives |= module == chips[i].Module;
                if (lives) continue;
                if (held == chips[i]) held = null;
                if (over == chips[i]) over = null;
                chips[i].Resident?.Dispose();
                Destroy(chips[i].Box.gameObject);
                chips.RemoveAt(i);
            }
            foreach (BaseStore.Module module in Store.Modules)
                if (!chips.Exists(c => c.Module == module))
                {
                    Chip made = Make(module);
                    chips.Add(made);
                    made.At = Home(made) + Vector3.up * 1.5f; // падает на место
                }
        }

        // ───────── Открыть и закрыть ─────────

        public void Open()
        {
            if (IsOpen) return;
            gameObject.SetActive(true);
            state = State.Shown;
            age = told = shake = 0f;
            held = over = asked = hushed = null;
            drags = probing = picking = greeting = byBody = false;
            hint = 0f;
            gift = null;
            paired.Clear();
            isles = null;
            pace = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            if (input != null) input.Paused = true;
            Cursor.lockState = CursorLockMode.None;
            // Окно усилений здесь открывать нечем и незачем, шкалы, таймер и красные края лишние.
            upgrades = Hide(FindFirstObjectByType<UpgradeMenu>());
            vitals = Hide(FindFirstObjectByType<VitalsHud>());
            covered.Clear();
            int mine = GetComponent<Canvas>().sortingOrder;
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas.isRootCanvas && canvas.enabled && canvas.renderMode == RenderMode.ScreenSpaceOverlay && canvas.sortingOrder >= 0 && canvas.sortingOrder < mine)
                {
                    canvas.enabled = false;
                    covered.Add(canvas);
                }
            stage.Enter();
            Sync();
            foreach (Plate plate in plates) (plate.Come, plate.Delay) = (1f, 0f);
            // Первое возвращение: сначала видно одну запаянную, потом рядом встаёт рабочая. Дальше так же приезжает любая новая.
            Plate first = Store.IsMet ? null : plates.Find(p => p.Sockets.Count > 0);
            greeting = first != null;
            foreach (Plate plate in plates)
                if (plate == first || Store.Fresh.Contains(plate.Row)) (plate.Come, plate.Delay) = (0f, greeting ? 1.3f : 0.7f);
            foreach (BaseBook.Board board in Store.Fresh) Tell(board.about.Length > 0 && board.found == BaseBook.Found.Trials ? $"{board.title}: {board.about.ToLowerInvariant()}" : board.title, 1.4f);
            Store.Fresh.Clear();
            Settle();
            foreach (Chip chip in chips)
            {
                chip.Until = chip.Kick = 0f;
                chip.Lit = chip.Module.IsOn ? 1f : 0f;
                chip.At = Home(chip);
                chip.Pace = Vector3.zero;
            }
            View(1f);
            stage.Widen(Span.xMax, 1f);
            words.alpha = 1f;
            Veil(1f);
        }

        private static GameObject Hide(MonoBehaviour thing)
        {
            if (thing == null) return null;
            thing.gameObject.SetActive(false);
            return thing.gameObject;
        }

        private void Depart()
        {
            if (state != State.Shown) return;
            Store.Finish(out _); // готово в этот самый миг: на вылазку уходит уже прокачанным
            if (greeting && hint > 0f) Greeted();
            picking = false;
            state = State.Leaving; // сначала закрываемся пеленой, потом под ней собирают карту
            age = 0f;
            tip.gameObject.SetActive(false);
        }

        /// <summary>Новая карта готова: база рассеивается, время идёт. Закрывает и тогда, когда вылазку начали мимо неё.</summary>
        public void Close()
        {
            if (!IsOpen) return;
            stage.Leave();
            Time.timeScale = pace;
            if (input != null) input.Paused = false;
            Cursor.lockState = CursorLockMode.Locked;
            if (upgrades != null) upgrades.SetActive(true);
            if (vitals != null) vitals.SetActive(true);
            foreach (Canvas canvas in covered) if (canvas != null) canvas.enabled = true;
            covered.Clear();
            upgrades = vitals = null;
            tip.gameObject.SetActive(false);
            words.alpha = 0f;
            Veil(1f);
            state = State.Clearing;
            age = 0f;
        }

        private void OnDestroy()
        {
            if (Store != null) Store.Broke -= OnBroke;
            Store?.Dispose();
            foreach (Chip chip in chips) chip.Resident?.Dispose();
            stage?.Dispose();
            if (IsOpen) Time.timeScale = pace;
        }

        private void Veil(float share)
        {
            veil.enabled = share > 0f;
            veil.color = UiPalette.Clear(UiPalette.Black, share * share * (3f - 2f * share));
        }

        // ───────── Мышь ─────────

        private bool Under(RectTransform box) => RectTransformUtility.RectangleContainsScreenPoint(box, input.Pointer, null);

        private Chip Pointed()
        {
            Ray ray = stage.Ray(input.Pointer);
            Chip best = null;
            float closest = float.MaxValue;
            foreach (Chip chip in chips)
                if (chip.Box.gameObject.activeSelf && new Bounds(chip.At + Vector3.up * (High * 0.5f), chip.Size).IntersectRay(ray, out float far) && far < closest) (best, closest) = (chip, far);
            return best;
        }

        /// <summary>Житель под мышью. Он сам и есть его модуль, но таскать за него нельзя.</summary>
        private Chip PointedBody()
        {
            Ray ray = stage.Ray(input.Pointer);
            foreach (Chip chip in chips) if (chip.Resident != null && chip.Resident.IsHere && chip.Resident.Body.IntersectRay(ray)) return chip;
            return null;
        }

        private void Listen()
        {
            over = held ?? PointedBody() ?? Pointed();
            if (held != null)
            {
                if (!drags && (input.Pointer - pressed).magnitude > Start * Screen.height / 1080f)
                {
                    // Потянули за жителя: тащится то, что под ним, если там есть модуль.
                    if (byBody) held = under;
                    byBody = false;
                    if (held == null) return;
                    drags = true;
                    picking = false;
                }
                if (input.ClickHeld) return;
                Chip chip = held;
                held = null;
                hushed = chip; // иначе подсказка закрыла бы то, что сейчас вырубит
                if (drags) Put(chip);
                else Click(chip);
                drags = false;
                return;
            }
            foreach (Button button in buttons)
            {
                if (!button.Shown || !Under(button.Box)) continue;
                over = null;
                if (input.Clicked && (button.Can == null || button.Can())) button.Press();
                return;
            }
            if (!input.Clicked) return;
            if (over == null)
            {
                picking = false;
                return;
            }
            held = over;
            under = Pointed();
            byBody = PointedBody() == held && under != held;
            drags = false;
            pressed = input.Pointer;
            Chip taken = byBody && under != null ? under : held;
            grip = taken.At - stage.On(input.Pointer, taken.At.y + High);
            grip.y = 0f;
        }

        /// <summary>Щёлкнули: вырубленный включается, Механик спрашивает, кого прокачать, выбранный уходит ему в работу.</summary>
        private void Click(Chip chip)
        {
            BaseStore.Module module = chip.Module;
            if (module.IsSet && !module.IsOn)
            {
                picking = false;
                Blow(Store.TurnOn(module));
                Greeted();
                return;
            }
            if (picking && Store.Fits(module))
            {
                if (!Store.Ask(module))
                {
                    Tell($"Не хватает тока: «{module.Row.title}» стоит {Store.PriceOf(module)}");
                    return;
                }
                picking = false;
                chip.Kick = 0.6f;
                Tell($"Механик взялся за «{module.Row.title}»");
                return;
            }
            bool asks = module.Row.habit == BaseBook.Habit.Hammer && Store.CanAsk && !picking;
            picking = asks && chips.Exists(c => Store.Fits(c.Module));
            if (picking) told = 0f; // прежняя надпись мешала бы вопросу
            if (asks && !picking) Tell("Механику нечего дать: модуль должен стоять в порту и работать");
        }

        private void Tell(string text, float wait = 0f)
        {
            news.text = text;
            told = 5f + wait;
        }

        private void OnBroke(BaseStore.Module module)
        {
            broke = module;
            brokeAt = clock;
        }

        /// <summary>Прокачка кончилась сама или на вылазке, а платы успели кого-то вырубить: показать это сейчас.</summary>
        private void Settle()
        {
            if (Store.Missed.Count > 0)
            {
                Blow(new List<BaseStore.Module>(Store.Missed));
                Store.Missed.Clear();
            }
            BaseStore.Module done = Store.Finish(out List<BaseStore.Module> blown);
            if (done == null) return;
            Blow(blown);
            Chip chip = chips.Find(c => c.Module == done);
            if (chip != null) chip.Kick = 1f;
            string text = $"«{done.Row.title}» прокачан: {done.Row.Grown}";
            if (blown.Count > 0) news.text = text + ". " + news.text;
            else Tell(text);
        }

        /// <summary>Игрок сделал первый шаг, дальше без подсказок.</summary>
        private void Greeted()
        {
            if (!greeting) return;
            greeting = false;
            gift = null;
            slot = null;
            Store.Meet();
        }

        /// <summary>Отпустили: в подходящий порт — вставлен, мимо плат — вынут, по плате мимо порта — вернулся, откуда взяли.</summary>
        private void Put(Chip chip)
        {
            Socket socket = Aimed(chip, out _);
            if (socket != null)
            {
                if (socket.Key != chip.Module.Port) Blow(Store.Insert(chip.Module, socket.Key));
                Greeted();
                return;
            }
            Vector3 at = stage.On(input.Pointer, 0f);
            foreach (Plate plate in plates)
                if (Mathf.Abs(at.x - plate.At.x) < plate.Row.size.x * 0.5f && Mathf.Abs(at.z - plate.At.z) < plate.Row.size.y * 0.5f) return;
            if (!chip.Module.IsSet) return;
            Store.Remove(chip.Module);
            told = 0f;
        }

        /// <summary>Подходящий порт под мышью. Попадать точно не нужно.</summary>
        private Socket Aimed(Chip chip, out Vector3 where)
        {
            Vector3 at = stage.On(input.Pointer, 0f);
            Socket best = null;
            float closest = float.MaxValue;
            where = default;
            foreach (Plate plate in plates)
                foreach (Socket socket in plate.Sockets)
                {
                    if (plate.Come < 1f || !Store.Fits(chip.Module, socket.Key)) continue;
                    Vector3 middle = plate.At + socket.At, off = at - middle;
                    bool inside = Mathf.Abs(off.x) < socket.Size.x * 0.5f + 0.1f && Mathf.Abs(off.z) < socket.Size.y * 0.5f + 0.1f;
                    if ((!inside && off.magnitude > Reach) || off.magnitude >= closest) continue;
                    (best, closest, where) = (socket, off.magnitude, middle);
                }
            return best;
        }

        private void Grow()
        {
            if (Store.BuyPower()) told = shake = 0f;
            Greeted();
        }

        /// <summary>Перегруз уже посчитан. На экране вырубленные ещё миг горят, потом гаснут по одному.</summary>
        private void Blow(List<BaseStore.Module> blown)
        {
            foreach (Chip chip in chips) chip.Until = 0f;
            Sync();
            told = 0f; // прежняя надпись уже не про то
            if (blown.Count == 0) return;
            var names = new List<string>();
            for (int i = 0; i < blown.Count; i++)
            {
                Chip chip = chips.Find(c => c.Module == blown[i]);
                if (chip != null) chip.Until = clock + Doubt + Beat * i;
                names.Add("«" + blown[i].Row.title + "»");
            }
            news.text = "Не хватило питания: " + (names.Count > 1 ? "выключились " : "выключился ") + string.Join(", ", names);
            told = Doubt + 5f;
        }

        // ───────── Где что стоит ─────────

        /// <summary>Середина и размер всех плат, x и z.</summary>
        private Rect Span
        {
            get
            {
                var low = new Vector2(float.MaxValue, float.MaxValue);
                Vector2 high = -low;
                foreach (Plate plate in plates)
                {
                    BaseBook.Board board = plate.Row;
                    if (plate.Delay > 0f) continue; // ещё не показалась
                    low = Vector2.Min(low, board.at - board.size * 0.5f);
                    high = Vector2.Max(high, board.at + board.size * 0.5f);
                }
                return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
            }
        }

        private Vector2 Middle => Span.center;
        private float ShelfZ => Span.yMin - Row;

        /// <summary>Платы и ряд перед ними всегда в кадре, сколько бы их ни было.</summary>
        private void View(float soft)
        {
            Rect span = Span;
            float low = ShelfZ - Cell * 0.5f;
            stage.Aim(new Vector3(span.center.x, 0f, (span.yMax + low) * 0.5f), new Vector2(Mathf.Max(span.width, Shelf() + Crowded * 2f), span.yMax - low), input != null ? input.Pointer : Vector2.zero, soft);
        }

        /// <summary>Лежит столько, что ряд дотянулся бы до кнопки «На вылазку»: тогда камера отъезжает, с каждой стороны, м.</summary>
        private float Crowded => Shelf() > 8.5f ? 1.4f : 0f;

        private float Shelf()
        {
            float wide = 0f;
            foreach (Chip chip in chips) if (!chip.Module.IsSet) wide += chip.Size.x + Gap;
            return Mathf.Max(wide - Gap, 0f);
        }

        /// <summary>Где модулю стоять: в своём порту или в ряду перед платами.</summary>
        private Vector3 Home(Chip chip)
        {
            foreach (Plate plate in plates)
                foreach (Socket socket in plate.Sockets) if (socket.Key == chip.Module.Port) return plate.At + socket.At + Vector3.up * (Deep + plate.Drop);
            float left = Middle.x - Shelf() * 0.5f;
            foreach (Chip each in chips)
            {
                if (each == chip) break;
                if (!each.Module.IsSet) left += each.Size.x + Gap;
            }
            return new Vector3(left + chip.Size.x * 0.5f, BaseStage.Floor, ShelfZ);
        }

        // ───────── Каждый кадр ─────────

        private void Update()
        {
            if (state == State.Away) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f), soft = 1f - Mathf.Exp(-Quick * dt);
            clock += dt;
            age += dt;
            if (state == State.Clearing)
            {
                Veil(1f - Mathf.Clamp01(age / Clearing));
                if (age < Clearing) return;
                state = State.Away;
                gameObject.SetActive(false);
                return;
            }
            if (state == State.Leaving)
            {
                bool shut = veil.enabled && veil.color.a >= 1f;
                Veil(Mathf.Clamp01(age / Veiling));
                if (!shut && age >= Veiling) depart(); // один раз: карта собирается больше секунды, пелена её ждёт
            }
            else
            {
                Veil(1f - Mathf.Clamp01(age / Unveil));
                if (input != null)
                {
                    Listen();
                    Sync();
                    Settle();
                    if (broke != null && brokeAt >= clock - 0.2f) Lost();
                }
            }
            View(1f - Mathf.Exp(-(greeting ? 3f : 7f) * dt));
            stage.Widen(Span.xMax, 1f - Mathf.Exp(-3f * dt));
            Greet(dt);
            Boards(dt);
            Pairs();
            int wants = Store.BoardDraw;
            foreach (Chip chip in chips) wants += Move(chip, dt, soft);
            Residents(dt);
            Head(wants, dt);
            Keys(soft);
            if (state == State.Shown) Tip(dt);
        }

        /// <summary>К надписи о перегрузе добавляет, что из-за него сорвалась прокачка.</summary>
        private void Lost()
        {
            string text = $"Прокачка «{broke.Row.title}» сорвалась, ток засчитан";
            if (told > 0f && news.text.StartsWith("Не хватило")) news.text += ". " + text;
            else Tell(text);
            broke = null;
        }

        /// <summary>Первое возвращение: плата встала, Механик проснулся, и подсвечено, с чего начать. Принесла модуль — он и подходящий порт, нет — блок питания.</summary>
        private void Greet(float dt)
        {
            bool ready = greeting && state == State.Shown && plates.TrueForAll(p => p.Come >= 1f) && !chips.Exists(c => c.Module.IsOn && c.Resident != null && !c.Resident.IsHere);
            if (ready && hint <= 0f)
            {
                gift = null;
                foreach (Chip chip in chips)
                {
                    if (chip.Module.IsSet || (gift != null && gift.Module.Draw <= chip.Module.Draw)) continue; // из двух тот, что ест меньше
                    foreach (Plate plate in plates)
                    {
                        Socket free = plate.Sockets.Find(s => Store.Fits(chip.Module, s.Key) && Store.In(s.Key) == null);
                        if (free == null) continue;
                        (gift, slot) = (chip, free);
                        break;
                    }
                }
            }
            hint = Mathf.MoveTowards(hint, ready ? 1f : 0f, dt / 0.4f);
        }

        /// <summary>Какие соседи сейчас дают бонус. Новая пара зажигает дорожку и говорит, что даёт.</summary>
        private void Pairs()
        {
            for (int i = paired.Count - 1; i >= 0; i--) if (!Lights(paired[i])) paired.RemoveAt(i);
            foreach (Plate plate in plates)
                foreach ((BaseBook.Track row, BaseStage.Shine shine) in plate.Tracks)
                {
                    BaseBook.Pair pair = plate.Come < 1f || (held != null && drags) ? null : Store.PairOn(plate.Row, row);
                    shine.Set(Alive, pair != null ? 42000f * (0.7f + 0.3f * Mathf.Sin(clock * 5f)) : 0f);
                    if (pair == null || paired.Contains(pair)) continue;
                    paired.Add(pair);
                    if (age < Unveil) continue; // так и стояли, рассказывать не о чем
                    string other = string.IsNullOrEmpty(pair.b) ? Store.Task.What.Row.title : Store.Book.ModuleOf(pair.b).title;
                    Tell($"{Store.Book.ModuleOf(pair.a).title} и {other}: {pair.gives}");
                }
        }

        private bool Lights(BaseBook.Pair pair)
        {
            foreach (BaseBook.Board board in Store.Boards) foreach (BaseBook.Track track in board.tracks) if (Store.PairOn(board, track) == pair) return true;
            return false;
        }

        private void Boards(float dt)
        {
            bool drag = held != null && drags;
            Socket aimed = drag ? Aimed(held, out _) : null;
            float wave = 0.5f + 0.5f * Mathf.Sin(clock * 7f), breath = 1f + 0.3f * Mathf.Sin(clock * 1.8f);
            // Уголёк в сгоревшем модуле: тлеет неровно, иногда почти гаснет.
            float coal = Mathf.Clamp01(Mathf.PerlinNoise(clock * 1.7f, 0.3f) * 1.5f - 0.25f) * (Mathf.PerlinNoise(clock * 11f, 7f) > 0.3f ? 1f : 0.35f);
            foreach (Plate plate in plates)
            {
                plate.Delay = Mathf.Max(plate.Delay - dt, 0f);
                if (plate.Box.gameObject.activeSelf != plate.Delay <= 0f) plate.Box.gameObject.SetActive(plate.Delay <= 0f);
                if (plate.Delay <= 0f) plate.Come = Mathf.MoveTowards(plate.Come, 1f, dt / 0.7f);
                plate.Box.localPosition = plate.At + Vector3.up * plate.Drop; // опускается на стойки
                plate.Heart?.Set(new Color(1f, 0.93f, 0.86f), 24000f * breath);
                plate.Ember?.Set(Alarm, 9000f * coal);
                if (plate.Lamp != null) plate.Lamp.intensity = 9000f * breath;
                if (plate.Coal != null) plate.Coal.intensity = 2600f * coal;
                foreach (Socket socket in plate.Sockets)
                {
                    bool fits = drag && Store.Fits(held.Module, socket.Key);
                    float calls = greeting && socket == slot && gift != null ? hint : 0f;
                    socket.Ring.Set(socket == aimed ? Bright : Alive, socket == aimed ? 34000f : fits ? 5000f + 14000f * wave : calls * (6000f + 24000f * wave));
                }
            }
        }

        /// <summary>Чья плата под модулем, пока он в порту и его не несут.</summary>
        private void Residents(float dt)
        {
            Vector3 mouse = input != null ? stage.On(input.Pointer, 0.5f) : Vector3.zero;
            foreach (Chip chip in chips)
            {
                if (chip.Resident == null) continue;
                Plate home = null;
                var near = Vector2.zero;
                if (chip.Module.IsSet && !(chip == held && drags) && Seat(chip.Module.Port, out Plate mine, out Socket seat) && mine.Come >= 1f) (home, near) = (mine, new Vector2(seat.At.x, seat.At.z));
                Vector2? job = null;
                if (chip.Module.Row.habit == BaseBook.Habit.Hammer)
                {
                    chip.Resident.Says = "";
                    if (Store.Task != null && home != null && Seat(Store.Task.What.Port, out Plate there, out Socket bench))
                    {
                        Vector3 off = there.At + bench.At - home.At;
                        job = new Vector2(off.x, off.z);
                        chip.Resident.Says = Store.Task.What.Row.title + "\n" + Clock(Store.Task.Left);
                    }
                }
                if (chip.Module.Row.habit == BaseBook.Habit.Spyglass) chip.Resident.Says = Sees(dt);
                chip.Resident.Tick(home?.Box, home?.Row.walks, near, chip.Module.IsOn || chip.Until > clock, job, mouse, dt);
            }
        }

        private bool Seat(string port, out Plate plate, out Socket socket)
        {
            foreach (Plate each in plates)
                foreach (Socket one in each.Sockets)
                    if (one.Key == port)
                    {
                        (plate, socket) = (each, one);
                        return true;
                    }
            (plate, socket) = (null, null);
            return false;
        }

        private static string Clock(float seconds)
        {
            int whole = Mathf.CeilToInt(seconds);
            return $"{whole / 60}:{whole % 60:00}";
        }

        /// <summary>Картограф по очереди называет острова, где ток ещё остался.</summary>
        private string Sees(float dt)
        {
            isles ??= BaseScout.Left(Store);
            if (isles.Count == 0) return "Тока не осталось";
            isleAt = Mathf.Repeat(isleAt + dt / Sight, isles.Count);
            (string isle, int left) = isles[Mathf.Min((int)isleAt, isles.Count - 1)];
            return isle + "\nток " + left;
        }

        /// <summary>Двигает и красит модуль. Возвращает, сколько он сейчас ест на экране.</summary>
        private int Move(Chip chip, float dt, float soft)
        {
            BaseStore.Module module = chip.Module;
            bool doomed = chip.Until > clock, on = module.IsOn || doomed;
            if (chip.Until > 0f && !doomed)
            {
                chip.Until = 0f;
                chip.Kick = shake = 1f;
                stage.Sparks(chip.At + Vector3.up * 0.3f, module.Row.large ? 70 : 45);
            }
            chip.Kick = Mathf.MoveTowards(chip.Kick, 0f, dt / 0.35f);
            chip.Lit = Mathf.MoveTowards(chip.Lit, on ? 1f : 0f, dt / 0.12f);

            bool mine = chip == held && drags;
            Vector3 goal = Home(chip), was = chip.At;
            if (mine)
            {
                grip *= Mathf.Exp(-14f * dt); // середина модуля подплывает под мышь
                goal = stage.On(input.Pointer, Lift + High) + grip;
                goal.y = Lift;
                if (Aimed(chip, out Vector3 port) != null) goal = port + Vector3.up * (Edge + 0.2f); // над портом замирает
            }
            else
            {
                Vector3 off = goal - chip.At;
                off.y = 0f;
                goal.y += Mathf.Clamp01(off.magnitude) * 0.6f; // перелетает, а не едет сквозь соседей
                if (chip == over && held == null) goal.y += 0.06f;
                if (chip == gift && greeting) goal.y += hint * (0.12f + 0.08f * Mathf.Sin(clock * 3.5f));
            }
            Plate below = null;
            bool rides = !mine && module.IsSet && Seat(module.Port, out below, out _) && below.Come < 1f, waits = rides && below.Delay > 0f; // приезжает вместе с платой
            if (chip.Box.gameObject.activeSelf == waits) chip.Box.gameObject.SetActive(!waits);
            chip.At = rides ? goal : Vector3.Lerp(chip.At, goal, mine ? 1f - Mathf.Exp(-28f * dt) : soft);
            if (dt > 0f) chip.Pace = Vector3.Lerp(chip.Pace, (chip.At - was) / dt, soft);
            float jolt = chip.Kick * chip.Kick;
            chip.Box.localPosition = chip.At + new Vector3(0.05f * jolt * Mathf.Sin(clock * 80f), 0.18f * jolt, 0f);
            chip.Box.localRotation = Quaternion.Euler(Mathf.Clamp(chip.Pace.z * 1.6f, -16f, 16f), 0f, Mathf.Clamp(-chip.Pace.x * 1.6f, -16f, 16f));

            float flicker = doomed && Mathf.Sin(clock * 45f) > 0f ? 0.2f : 1f, light = chip.Lit * flicker;
            bool works = Store.Task?.What == module, called = picking && Store.Fits(module);
            float wave = 0.5f + 0.5f * Mathf.Sin(clock * 6f);
            // В работе у Механика светит тускло и по-рабочему: ест, но не действует. Кого можно ему отдать, тот мигает.
            if (works && !doomed) chip.Guide.Set(Forge, 5000f + 7000f * wave + 40000f * jolt);
            else if (called) chip.Guide.Set(Forge, chip == over ? 34000f : 6000f + 18000f * wave);
            else if (chip == gift && greeting) chip.Guide.Set(Alive, hint * (4000f + 20000f * wave));
            else chip.Guide.Set(doomed ? Alarm : Color.Lerp(Alive, Bright, jolt), Glow * light + 40000f * jolt);
            if (chip.Fan != null)
            {
                chip.Spin = Mathf.MoveTowards(chip.Spin, on ? 1100f : 0f, dt * (on ? 900f : 420f)); // выбегает не сразу
                chip.Fan.Rotate(0f, chip.Spin * dt, 0f, Space.Self);
            }
            // Сколько ест, столько огоньков на переднем краю.
            while (chip.Pips.Count < module.Draw) chip.Pips.Add(stage.Box("Огонёк", chip.Box, new Vector3(-chip.Size.x * 0.5f + 0.15f + 0.12f * chip.Pips.Count, 0.15f, -0.465f), new Vector3(0.075f, 0.035f, 0.045f), Dark));
            for (int i = 0; i < chip.Pips.Count; i++)
            {
                chip.Pips[i].Box.gameObject.SetActive(i < module.Draw);
                chip.Pips[i].Set(Color.Lerp(module.IsSet ? Dim : Dark, doomed ? Alarm : Alive, light), 26000f * light + (module.IsSet ? 5000f : 0f) * (1f - light));
            }
            return on ? module.Draw : 0;
        }

        /// <summary>Ток и питание. Занятое закрашено, свободное пустое, лишнее красное.</summary>
        private void Head(int wants, float dt)
        {
            bool builds = Store.CanBuild && plates.Exists(p => p.Sockets.Count > 0 && p.Delay <= 0f); // пока плата не показалась, видно одну запаянную
            current.text = Store.Current.ToString();
            int supply = Store.Supply, all = Mathf.Max(supply, wants);
            const float size = 38f, step = 46f;
            while (cells.Count < all)
            {
                cells.Add(Square("Питание", bar, size, UiPalette.Cream));
                holes.Add(Square("Свободно", bar, size - 8f, UiPalette.Black));
            }
            shake = Mathf.MoveTowards(shake, 0f, dt / 0.4f);
            for (int i = 0; i < cells.Count; i++)
            {
                var at = new Vector2((i - (all - 1) * 0.5f) * step + 8f * shake * Mathf.Sin(clock * 70f), -8f);
                cells[i].rectTransform.anchoredPosition = holes[i].rectTransform.anchoredPosition = at;
                cells[i].enabled = i < all;
                cells[i].color = i >= supply ? UiPalette.Red : UiPalette.Cream;
                holes[i].enabled = i < all && i >= wants;
            }
            power.text = $"Питание: занято {wants} из {supply}";
            told = Mathf.MoveTowards(told, 0f, dt);
            if (picking && !Store.CanAsk) picking = false;
            if (picking && told <= 0f) news.text = "Кого прокачать? Щёлкни модуль в порту";
            news.alpha = told > 5f ? 0f : Mathf.Max(Mathf.Clamp01(told / 0.4f), picking ? 1f : 0f);
            // Рабочей платы ещё нет: на экране только запаянная и кнопка.
            foreach (Component part in new Component[] { bar, current, currentName, news })
                if (part.gameObject.activeSelf != builds) part.gameObject.SetActive(builds);
            BaseBook.Step next = Store.NextPower;
            grow.Shown = builds;
            grow.Text.text = next == null ? "Блок питания: больше некуда" : $"Блок питания до {next.supply}: {next.price} тока";
            foreach (Button each in probes) each.Shown = probing;
        }

        private void Keys(float soft)
        {
            foreach (Button button in buttons)
            {
                if (button.Box.gameObject.activeSelf != button.Shown) button.Box.gameObject.SetActive(button.Shown);
                if (!button.Shown) continue;
                bool can = button.Can == null || button.Can();
                if (button == grow) button.Box.localScale = Vector3.one * (greeting && gift == null ? 1f + hint * (0.05f + 0.05f * Mathf.Sin(clock * 5f)) : 1f);
                button.On = Mathf.Lerp(button.On, can && held == null && state == State.Shown && Under(button.Box) ? 1f : 0f, soft);
                button.Back.color = UiPalette.Clear(Color.Lerp(button.Calm, button.Hot, button.On), can ? 1f : 0.2f);
                button.Text.color = can ? Color.Lerp(button.Ink, button.Lit, button.On) : UiPalette.Clear(UiPalette.Cream, 0.5f);
                if (button != grow || !greeting || gift != null || hint <= 0f) continue;
                // Подсказка первого возвращения видна и тогда, когда тока на неё ещё нет.
                float call = hint * (0.5f + 0.5f * Mathf.Sin(clock * 5f));
                button.Back.color = Color.Lerp(button.Back.color, UiPalette.Red, call);
                button.Text.color = Color.Lerp(button.Text.color, UiPalette.Cream, call);
            }
        }

        /// <summary>Навёл на модуль: что даёт, сколько ест, что будет после прокачки.</summary>
        private void Tip(float dt)
        {
            if (over != hushed) hushed = null;
            hover = over != null && over == asked && hushed == null && held == null ? hover + dt : 0f;
            asked = over;
            bool shown = hover > Wait;
            if (tip.gameObject.activeSelf != shown) tip.gameObject.SetActive(shown);
            if (!shown) return;
            BaseStore.Module module = over.Module;
            BaseBook.Module row = module.Row;
            tipName.text = row.title;
            string text = row.About(module.Values) + "\nПитание: " + module.Draw;
            if (module.IsSet && !module.IsOn) text += "\n<b>Выключен. Щёлкни, чтобы включить</b>";
            bool works = Store.Task?.What == module;
            if (works) text += $"\n<b>У Механика, осталось {Clock(Store.Task.Left)}. Пока не действует</b>";
            if (row.habit == BaseBook.Habit.Hammer && module.IsOn) text += Store.Task != null ? $"\n<b>Занят: {Store.Task.What.Row.title}, осталось {Clock(Store.Task.Left)}</b>" : "\n<b>Щёлкни, чтобы дать ему модуль</b>";
            if (row.habit == BaseBook.Habit.Spyglass)
            {
                isles ??= BaseScout.Left(Store);
                foreach ((string isle, int left) in isles) text += $"\n{isle}: {left}";
                if (isles.Count == 0) text += "\nТока не осталось";
            }
            if (row.Grows) text += module.IsGrown ? "\nПрокачан" : $"\n<alpha=#D0>После прокачки: {row.Grown}, питание {row.drawGrown}" + (works ? "" : $"\nМеханик возьмёт {(module.IsPaid ? "0, ток уже отдан" : Store.PriceOf(module) + " тока")}, {Store.Book.growMinutes:0} минут");
            tipWords.text = text;
            Vector2 letters = tipWords.GetPreferredValues(text);
            var size = new Vector2(Mathf.Max(letters.x, tipName.preferredWidth) + 52f, letters.y + 86f);
            tip.sizeDelta = size;
            // Всегда ниже: о вставленном под платами, о лежащем под ним самим. Порты и соседей не закрывает.
            Vector3 foot = module.IsSet ? new Vector3(over.At.x, BaseStage.Floor, Span.yMin) : new Vector3(over.At.x, BaseStage.Floor, ShelfZ - Cell * 0.5f);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, stage.OnScreen(foot), null, out Vector2 at);
            Vector2 half = root.rect.size * 0.5f;
            float side = Mathf.Max(half.x - size.x * 0.5f - 20f, 0f);
            tip.anchoredPosition = new Vector2(Mathf.Clamp(at.x, -side, side), Mathf.Max(at.y - 14f - size.y * 0.5f, 6f - half.y + size.y * 0.5f));
        }
    }
}
