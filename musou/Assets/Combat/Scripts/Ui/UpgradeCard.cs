using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Карточка усиления на бумаге разреза: клавиша, эффект, что он делает и сколько врагов цепляет. Цвет это редкость, размер это выбор: та, на которую навели, вырастает и вылезает за край бумаги.
    /// Прилетает справа, улетает вправо или вверх. Взятую рубит пополам CardCut. Размеры в точках экрана высотой 1080.
    /// </summary>
    public sealed class UpgradeCard
    {
        private const float Wide = 352f, Tall = 404f, Top = 78f, WideOn = 470f, TallOn = 660f, TopOn = -70f; // обычная и выбранная
        public const float Shade = 16f; // насколько тень крупной карточки вылезает вправо
        private const float Pad = 44f, Room = Wide - Pad - 22f;
        private const float KeyTop = 34f, KeyTall = 62f, KeyPad = 46f; // клавиша наверху карточки
        private const float Enter = 0.21f, Leave = 0.13f;
        private const int Lines = 2; // у робота две пары строк: сам и на ПКМ. У эффекта одна: что делает и число

        private static readonly Color[] Backs = { UiPalette.Red, UiPalette.DarkRed, UiPalette.Black };
        private static readonly float[] Ghosts = { 0.07f, 0.045f, 0.028f }; // цифра за словами: кадр смешивается в линейном цвете, и на тёмном та же доля светит сильнее
        private static readonly string[] Rarities = { "", "редкая", "легендарная" };

        public readonly RectTransform Box;
        private readonly CanvasGroup group;
        private readonly UiShape back, shadow;
        private readonly RectTransform upper, lower, digit, key;
        private readonly TextMeshProUGUI number, name, rarity;
        private readonly TextMeshProUGUI[] whats = new TextMeshProUGUI[Lines], values = new TextMeshProUGUI[Lines];
        private readonly UiShape[] pips;
        private float clock, delay, x;
        private Vector2 away, off; // куда улетает, ноль — остаётся; и насколько сейчас в стороне от своего места
        private Vector2 was;       // где застали, когда велели улетать
        private int from, gain;

        public int Kind { get; private set; }
        /// <summary>0 обычная, 1 выбранная.</summary>
        public float Grown { get; private set; }
        public float Width => Mathf.Lerp(Wide, WideOn, Grown);
        public bool IsGone => away != Vector2.zero && clock >= delay + Leave;

        public UpgradeCard(Transform row, int most)
        {
            Box = UiKit.Box("Карточка", row);
            group = Box.gameObject.AddComponent<CanvasGroup>();
            shadow = UiShape.Make("Тень", Box, UiPalette.Black);
            UiKit.Stretch(shadow.rectTransform);
            back = UiShape.Make("Лист", Box, UiPalette.Red);
            UiKit.Stretch(back.rectTransform);
            back.gameObject.AddComponent<Mask>(); // цифра уходит за край листа

            number = UiKit.Text(back.transform, 440f, UiPalette.Cream, TextAlignmentOptions.BaselineRight, true);
            digit = number.rectTransform;
            digit.anchorMin = digit.anchorMax = digit.pivot = new Vector2(1f, 0f);
            digit.sizeDelta = new Vector2(600f, 0f);

            upper = Corner("Верх", new Vector2(0f, 1f));
            key = UiBuild.Key(upper, PressKey.Attack, 42f, KeyTall, 14f, KeyPad);
            key.anchoredPosition = new Vector2(Pad, -KeyTop);
            name = Row(upper, 46f, 74f, true);
            name.textWrappingMode = TextWrappingModes.Normal;
            name.lineSpacing = -16f;
            for (int i = 0; i < Lines; i++)
            {
                whats[i] = Row(upper, 22.5f, 0f, false);
                values[i] = Row(upper, 52f, 0f, true);
            }

            lower = Corner("Низ", Vector2.zero);
            rarity = Row(lower, 26.5f, -34f, true);
            pips = new UiShape[most];
            for (int i = 0; i < most; i++)
            {
                pips[i] = UiShape.Make("Уровень", lower, UiPalette.Cream, 6.5f);
                RectTransform pip = pips[i].rectTransform;
                pip.anchorMin = pip.anchorMax = pip.pivot = Vector2.zero;
                pip.sizeDelta = new Vector2(30f, 16f);
            }
            Rest(row); // сразу к левому верхнему углу ряда: иначе первая раздача уезжала за экран
        }

        /// <summary>Пустышка, прижатая к углу: растёт вместе с карточкой, а раскладка внутри прежняя.</summary>
        private RectTransform Corner(string title, Vector2 at)
        {
            RectTransform corner = UiKit.Box(title, Box);
            corner.anchorMin = corner.anchorMax = corner.pivot = at;
            corner.sizeDelta = Vector2.zero;
            return corner;
        }

        /// <summary>Строка, у которой задана линия, на которой стоят буквы: down вниз от угла.</summary>
        private static TextMeshProUGUI Row(RectTransform corner, float size, float down, bool bold)
        {
            TextMeshProUGUI text = UiKit.Text(corner, size, UiPalette.Cream, TextAlignmentOptions.BaselineLeft, bold);
            RectTransform box = text.rectTransform;
            box.anchorMin = box.anchorMax = Vector2.zero;
            box.pivot = new Vector2(0f, 0.5f);
            box.sizeDelta = new Vector2(Room, 160f); // линия идёт посередине, а запас по высоте нужен, чтобы строка ужималась только по ширине
            box.anchoredPosition = new Vector2(Pad, -down);
            return text;
        }

        // ───────── Что написано ─────────

        public void Fill(int place, PlayerUpgrades.Card card)
        {
            PlayerUpgrades.Upgrade upgrade = card.Upgrade;
            from = upgrade.Level;
            gain = card.Gain;
            Dress(place, (int)card.Rarity, upgrade.Effect.Name, Rarities[(int)card.Rarity]);
            UiBuild.Name(key, upgrade.Key.Title(), KeyTall, KeyPad);
            int then = upgrade.CountAt(from + gain);
            whats[0].text = upgrade.Effect.Line;
            values[0].text = upgrade.CountAt(from) + " → " + then + " <size=56%>" + Foes(then);
            whats[1].text = values[1].text = "";
            Lay(false);
        }

        /// <summary>Робот за испытание: его берут, а не качают.</summary>
        public void Fill(int place, PlayerRobots.Gift robot)
        {
            from = gain = 0;
            Dress(place, 0, robot.Name, "робот");
            whats[0].text = "Сам";
            values[0].text = robot.Alone;
            whats[1].text = "На ПКМ";
            values[1].text = robot.Volley;
            Lay(true);
        }

        private void Dress(int place, int kind, string title, string note)
        {
            Kind = kind;
            back.color = Backs[kind];
            shadow.color = kind == 2 ? UiPalette.Red : UiPalette.Black;
            number.text = place.ToString();
            number.color = UiPalette.Clear(UiPalette.Cream, Ghosts[kind]);
            name.text = title;
            rarity.text = note;
        }

        /// <summary>3 врага, 5 врагов, 21 враг.</summary>
        private static string Foes(int count)
        {
            int tens = count % 100, ones = count % 10;
            return tens > 10 && tens < 20 || ones == 0 || ones > 4 ? "врагов" : ones == 1 ? "враг" : "врага";
        }

        /// <summary>У робота вместо числа слова: они мельче и в две строки. Длинное число не переносим, а чуть ужимаем.</summary>
        private void Lay(bool robot)
        {
            key.gameObject.SetActive(!robot);
            foreach (TextMeshProUGUI value in values)
            {
                value.fontSize = value.fontSizeMax = robot ? 26f : 54f;
                value.fontSizeMin = robot ? 26f : 30f;
                value.enableAutoSizing = !robot;
                value.textWrappingMode = robot ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            }
            foreach (TextMeshProUGUI what in whats)
            {
                what.fontSize = robot ? 22.5f : 24f;
                what.textWrappingMode = robot ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
            }
            if (robot)
            {
                name.rectTransform.anchoredPosition = new Vector2(Pad, -74f);
                float down = 33f + 47f * Height(name);
                for (int i = 0; i < Lines; i++)
                {
                    whats[i].rectTransform.anchoredPosition = new Vector2(Pad, -(down + 40f));
                    values[i].rectTransform.anchoredPosition = new Vector2(Pad, -(down + 71f));
                    down += 48f + 31f * Height(values[i]);
                }
            }
            else
            {
                // Места постоянные: на соседних карточках всё стоит на одной линии.
                name.rectTransform.anchoredPosition = new Vector2(Pad, -(KeyTop + KeyTall + 53f));
                whats[0].rectTransform.anchoredPosition = new Vector2(Pad, -(KeyTop + KeyTall + 87f));
                values[0].rectTransform.anchoredPosition = new Vector2(Pad, -(KeyTop + KeyTall + 178f));
            }
            float rise = rarity.text.Length > 0 ? 81f : 37f;
            for (int i = 0; i < pips.Length; i++)
            {
                pips[i].rectTransform.anchoredPosition = new Vector2(Pad + 39f * i, rise);
                pips[i].enabled = !robot;
            }
        }

        private static int Height(TextMeshProUGUI text)
        {
            text.ForceMeshUpdate(true, true);
            return Mathf.Max(text.textInfo.lineCount, 1);
        }

        // ───────── Движение ─────────

        /// <summary>Прилетает справа через wait секунд.</summary>
        public void Come(float wait)
        {
            clock = 0f;
            delay = wait;
            away = Vector2.zero;
            off = new Vector2(1300f, 0f);
            Grown = 0f;
            group.alpha = 1f;
            Box.gameObject.SetActive(true);
        }

        /// <summary>Улетает: вправо, когда выбрали не её, или вверх, когда всё меняют.</summary>
        public void Go(bool up, float wait)
        {
            if (away != Vector2.zero) return;
            clock = 0f;
            delay = wait;
            was = off;
            away = up ? new Vector2(0f, 950f) : new Vector2(1450f, 0f);
        }

        public void Step(float dt, float left, bool on)
        {
            clock += dt;
            if (away == Vector2.zero)
            {
                x = left;
                Grown = Mathf.Abs((on ? 1f : 0f) - Grown) < 0.004f ? (on ? 1f : 0f) : Mathf.Lerp(Grown, on ? 1f : 0f, 1f - Mathf.Exp(-30f * dt));
            }
            off = away == Vector2.zero ? new Vector2(1300f * (1f - UiKit.Pop(UiKit.Part(clock, delay, Enter), 0.7f)), 0f) : was + away * UiKit.In(UiKit.Part(clock, delay, Leave));
            float tall = Mathf.Lerp(Tall, TallOn, Grown);
            Box.sizeDelta = new Vector2(Width, tall);
            Box.anchoredPosition = new Vector2(x + Width * 0.5f, -Mathf.Lerp(Top, TopOn, Grown) - tall * 0.5f) + off;
            Fit();
        }

        private void Fit()
        {
            float scale = Mathf.Lerp(1f, WideOn / Wide, Grown);
            upper.localScale = lower.localScale = digit.localScale = Vector3.one * scale;
            digit.anchoredPosition = new Vector2(31f, -31f) * scale;
            shadow.rectTransform.anchoredPosition = new Vector2(Shade, -18f) * Grown;
        }

        /// <summary>Что карточка добавит, мигает. ready — уже можно брать.</summary>
        public void Paint(float age, bool taken, bool ready)
        {
            group.alpha = ready ? 1f : 0.6f;
            float beat = taken ? 1f : 0.6f + 0.3f * Mathf.Sin(age * 6f);
            for (int i = 0; i < pips.Length; i++) pips[i].color = UiPalette.Clear(UiPalette.Cream, i < from ? 1f : i < from + gain ? beat : 0.1f);
        }

        // ───────── Двойник для разруба ─────────

        /// <summary>Кладёт карточку в середину обломка, такой же выросшей, как была.</summary>
        public void Lie(RectTransform inside, float grown)
        {
            Box.SetParent(inside, false);
            Box.anchorMin = Box.anchorMax = Box.pivot = Vector2.one * 0.5f;
            Box.anchoredPosition = Vector2.zero;
            Grown = grown;
            Box.sizeDelta = new Vector2(Width, Mathf.Lerp(Tall, TallOn, grown));
            group.alpha = 1f;
            Fit();
            Box.gameObject.SetActive(true);
        }

        public void Rest(Transform row)
        {
            Box.gameObject.SetActive(false);
            Box.SetParent(row, false);
            Box.anchorMin = Box.anchorMax = Vector2.up;
            Box.pivot = Vector2.one * 0.5f;
        }
    }

    /// <summary>Взятая карточка, разрубленная пополам: две половины одного листа разлетаются и гаснут.</summary>
    public sealed class CardCut
    {
        private const float Time = 0.33f;

        private readonly RectTransform[] halves = new RectTransform[2];
        private readonly UiShape[] shapes = new UiShape[2];
        private readonly CanvasGroup[] groups = new CanvasGroup[2];
        private readonly UpgradeCard[] cards = new UpgradeCard[2];
        private Vector2 home;
        private float clock = Time;

        public bool IsBusy => clock < Time;

        public CardCut(Transform debris)
        {
            for (int i = 0; i < 2; i++)
            {
                shapes[i] = UiShape.Make("Половина", debris, Color.white);
                halves[i] = shapes[i].rectTransform;
                halves[i].anchorMin = halves[i].anchorMax = Vector2.up;
                groups[i] = halves[i].gameObject.AddComponent<CanvasGroup>();
                halves[i].gameObject.AddComponent<Mask>().showMaskGraphic = false;
                halves[i].gameObject.SetActive(false);
            }
        }

        /// <summary>twin — вторая такая же карточка: половин две, и листов нужно два.</summary>
        public void Begin(UpgradeCard card, UpgradeCard twin)
        {
            home = card.Box.anchoredPosition;
            Vector2 size = card.Box.sizeDelta;
            float grown = card.Grown;
            shapes[0].Outline(At(size, -0.1f, -0.1f), At(size, 1.1f, -0.1f), At(size, 1.1f, 0.72f), At(size, -0.1f, 0.3f));
            shapes[1].Outline(At(size, -0.1f, 0.3f), At(size, 1.1f, 0.72f), At(size, 1.1f, 1.1f), At(size, -0.1f, 1.1f));
            cards[0] = card;
            cards[1] = twin;
            clock = 0f;
            for (int i = 0; i < 2; i++)
            {
                halves[i].sizeDelta = size;
                halves[i].gameObject.SetActive(true);
                cards[i].Lie(halves[i], grown);
                cards[i].Paint(0f, true, true);
            }
            Step(0f);
        }

        /// <summary>Точка листа в долях: вправо и вниз от левого верхнего угла.</summary>
        private static Vector2 At(Vector2 size, float across, float down) => new Vector2((across - 0.5f) * size.x, (0.5f - down) * size.y);

        /// <summary>true — разлетелись, карточки можно забирать.</summary>
        public bool Step(float dt)
        {
            clock += dt;
            float u = Mathf.Clamp01(clock / Time), far = UiKit.Out(u) * 0.6f + u * 0.4f, seen = 1f - UiKit.Part(u, 0.7f, 0.3f);
            Move(0, new Vector2(54f, 90f) * far, -5f * far, seen);
            Move(1, new Vector2(-70f, -190f) * far, 8f * far, seen);
            return u >= 1f;
        }

        private void Move(int half, Vector2 off, float turn, float seen)
        {
            halves[half].anchoredPosition = home + off;
            halves[half].localRotation = Quaternion.Euler(0f, 0f, turn);
            groups[half].alpha = seen;
        }

        public void End(System.Action<UpgradeCard> back)
        {
            clock = Time;
            for (int i = 0; i < 2; i++)
            {
                if (cards[i] != null) back(cards[i]);
                cards[i] = null;
                halves[i].gameObject.SetActive(false);
            }
        }
    }
}
