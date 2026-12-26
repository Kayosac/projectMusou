using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Карточка усиления на бумаге разреза. Видов три.
    /// Эффект: лист рисует CardPaint, он весь в цвете эффекта, блестит, светится и вылезает за край бумаги. Редкость это тон и материал: светлый сатин, тёмная фольга, чёрный лак.
    /// Простая: слова и крупное число напечатаны прямо на бумаге, без картинки, клавиши и редкости. Выбранная заливается цветом интерфейса и из полосы не вылезает.
    /// Робот за испытание: прежний плоский лист.
    /// Прилетает справа, улетает вправо или вверх. Взятую рубит пополам CardCut. Размеры в точках экрана высотой 1080.
    /// </summary>
    public sealed class UpgradeCard
    {
        private const float Wide = 352f, Tall = 404f, Top = 78f, WideOn = 470f, TallOn = 660f, TopOn = -70f; // обычная и выбранная
        private const float WideCalm = 392f, TallCalm = 472f, TopCalm = 44f; // простая, когда выбрана
        private const float Edge = 36f, Rule = 5f;                           // поле слов у эффекта и простой; линейка над простой
        private const float Shade = 16f; // насколько тень крупной карточки вылезает вправо
        private const float Pad = 44f, Room = Wide - Pad - 22f;
        private const float Enter = 0.21f, Leave = 0.13f;
        private const int Lines = 2; // у робота две пары строк: сам и на ПКМ. У эффекта одна: что делает и число

        private static readonly Color[] Backs = { UiPalette.Red, UiPalette.DarkRed, UiPalette.Black };
        private static readonly float[] Ghosts = { 0.07f, 0.045f, 0.028f }; // цифра за словами: кадр смешивается в линейном цвете, и на тёмном та же доля светит сильнее

        public readonly RectTransform Box;
        private readonly CanvasGroup group;
        private readonly UiShape back, shadow, rule;
        private readonly CardPaint paint;
        private readonly RectTransform upper, lower, digit, key;
        private readonly TextMeshProUGUI number, name, rarity, mark; // mark — цифра в углу: какой кнопкой её взять
        private readonly TextMeshProUGUI[] whats = new TextMeshProUGUI[Lines], values = new TextMeshProUGUI[Lines];
        private readonly UiShape[] pips;
        private float clock, delay, x;
        private Vector2 away, off; // куда улетает, ноль — остаётся; и насколько сейчас в стороне от своего места
        private Vector2 was;       // где застали, когда велели улетать
        private int from, gain;
        private enum Look { Robot, Effect, Calm }
        private Look look;

        public int Kind { get; private set; }
        /// <summary>Что на карточке. У робота пусто.</summary>
        public PlayerUpgrades.Upgrade Upgrade { get; private set; }
        /// <summary>0 обычная, 1 выбранная.</summary>
        public float Grown { get; private set; }
        public float Width => Mathf.Lerp(Wide, look == Look.Calm ? WideCalm : WideOn, Grown);
        /// <summary>Сколько места справа занимает тень выросшей карточки.</summary>
        public float Side => look == Look.Calm ? 0f : Shade * Grown;
        private float High => Mathf.Lerp(Tall, look == Look.Calm ? TallCalm : TallOn, Grown);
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
            paint = CardPaint.Make("Лист эффекта", Box);
            rule = UiShape.Make("Линейка", Box, UiPalette.Graphite);
            rule.rectTransform.anchorMin = Vector2.up;
            rule.rectTransform.anchorMax = Vector2.one;
            rule.rectTransform.pivot = new Vector2(0.5f, 1f);
            rule.rectTransform.sizeDelta = new Vector2(0f, Rule);

            number = UiKit.Text(back.transform, 440f, UiPalette.Cream, TextAlignmentOptions.BaselineRight, true);
            digit = number.rectTransform;
            digit.anchorMin = digit.anchorMax = digit.pivot = new Vector2(1f, 0f);
            digit.sizeDelta = new Vector2(600f, 0f);

            upper = Corner("Верх", new Vector2(0f, 1f));
            key = UiBuild.Key(upper, PressKey.Attack, 38f, KeySmall, 13f, KeySlim);
            name = Row(upper, 46f, 74f, true);
            name.lineSpacing = -16f;
            name.fontSizeMin = 30f;
            name.fontSizeMax = 46f;
            for (int i = 0; i < Lines; i++)
            {
                whats[i] = Row(upper, 22.5f, 0f, false);
                values[i] = Row(upper, 52f, 0f, true);
            }

            mark = UiKit.Text(upper, 42f, UiPalette.Cream, TextAlignmentOptions.BaselineRight, true);
            mark.rectTransform.anchorMin = mark.rectTransform.anchorMax = Vector2.zero;
            mark.rectTransform.pivot = new Vector2(1f, 0.5f);
            mark.rectTransform.sizeDelta = new Vector2(80f, 160f);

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
            Upgrade = upgrade;
            Dress(place, (int)card.Rarity, upgrade.Name, "");
            whats[0].text = upgrade.Line;
            values[0].text = upgrade.Change(from, from + gain);
            whats[1].text = values[1].text = "";
            if (upgrade.Perk != null) LayCalm(upgrade.Perk.Once ? 1 : pips.Length);
            else
            {
                UiBuild.Name(key, upgrade.Title, KeySmall, KeySlim);
                LayEffect();
            }
        }

        // ───────── Эффект ─────────

        private const float KeyDown = 26f, KeySmall = 56f, KeySlim = 48f; // клавиша у эффекта
        private const float ValueOn = 1.136f;                             // во столько число крупнее у выбранной, сверх роста самой карточки

        /// <summary>Слова держатся наверху и мелко не дробятся: низ карточки весь под рисунком. Строка о том, что он делает, видна у выбранной.</summary>
        private void LayEffect()
        {
            Show(Look.Effect);
            paint.Dress(Upgrade.Name, Kind);
            Ink(UiPalette.Cream, UiPalette.Cream, UiPalette.Cream);
            Color sheet = EffectTone.Of(Upgrade.Name).Sheets[Kind];
            mark.color = Color.Lerp(sheet, UiPalette.Cream, 0.5f);
            Size(name, 46f, 30f, Wide - Edge - 22f);
            Size(whats[0], 22f, 15f, Wide - Edge - 22f);
            Size(values[0], 44f, 28f, (Wide - Edge - 22f) / ValueOn);
            foreach (UiShape pip in pips)
            {
                pip.enabled = true;
                pip.Slant = 4f;
                pip.rectTransform.sizeDelta = new Vector2(25f, 11f);
                pip.rectTransform.SetParent(upper, false);
            }
        }

        /// <summary>Простая: одно слово, строка и число. Ничего, что тянуло бы взгляд.</summary>
        private void LayCalm(int most)
        {
            Show(Look.Calm);
            Size(name, 42f, 28f, Wide - Edge - 62f);
            Size(whats[0], 22.5f, 22.5f, Wide - Edge - 24f);
            whats[0].textWrappingMode = TextWrappingModes.Normal;
            whats[0].enableAutoSizing = false;
            Size(values[0], 72f, 34f, Wide - Edge - 20f);
            name.rectTransform.anchoredPosition = new Vector2(Edge, -70f);
            whats[0].rectTransform.anchoredPosition = new Vector2(Edge, -106f);
            values[0].rectTransform.anchoredPosition = new Vector2(Edge - 2f, -262f);
            for (int i = 0; i < pips.Length; i++)
            {
                pips[i].enabled = i < most;
                pips[i].Slant = 4f;
                pips[i].rectTransform.sizeDelta = new Vector2(25f, 11f);
                pips[i].rectTransform.SetParent(lower, false);
                pips[i].rectTransform.anchoredPosition = new Vector2(Edge + 31f * i, 41f);
            }
        }

        private void Show(Look kind)
        {
            look = kind;
            bool effect = kind == Look.Effect, calm = kind == Look.Calm, robot = kind == Look.Robot;
            paint.gameObject.SetActive(effect);
            back.gameObject.SetActive(!effect);
            shadow.gameObject.SetActive(robot);
            rule.gameObject.SetActive(calm);
            key.gameObject.SetActive(effect);
            number.enabled = rarity.enabled = robot;
            mark.enabled = !robot;
            if (robot) Ink(UiPalette.Cream, UiPalette.Cream, UiPalette.Cream);
        }

        private void Ink(Color title, Color line, Color value)
        {
            name.color = title;
            foreach (TextMeshProUGUI what in whats) what.color = line;
            foreach (TextMeshProUGUI one in values) one.color = value;
        }

        /// <summary>В одну строку: не влезла — чуть мельче.</summary>
        private static void Size(TextMeshProUGUI text, float size, float least, float wide)
        {
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.enableAutoSizing = least < size;
            text.fontSize = text.fontSizeMax = size;
            text.fontSizeMin = least;
            text.rectTransform.sizeDelta = new Vector2(wide, 160f);
        }

        /// <summary>Эффект срабатывает на карточке: её взяли.</summary>
        public void Strike()
        {
            if (look == Look.Effect) paint.Strike();
        }

        /// <summary>Оставить половину листа: 0 верхняя, 1 нижняя, −1 вся.</summary>
        public void Slice(int half, float left = 0f, float right = 0f)
        {
            if (look == Look.Effect) paint.Slice(half, left, right);
        }

        /// <summary>Рисунок живёт и на разлетающихся половинах.</summary>
        public void Live(float dt)
        {
            if (look == Look.Effect) paint.Tick(dt, Grown);
        }

        /// <summary>Робот за испытание: его берут, а не качают.</summary>
        public void Fill(int place, PlayerRobots.Gift robot)
        {
            from = gain = 0;
            Upgrade = null;
            Dress(place, 0, robot.Name, "робот");
            whats[0].text = "Сам";
            values[0].text = robot.Alone;
            whats[1].text = "На ПКМ";
            values[1].text = robot.Volley;
            Lay();
        }

        private void Dress(int place, int kind, string title, string note)
        {
            Kind = kind;
            back.color = Backs[kind];
            shadow.color = kind == 2 ? UiPalette.Red : UiPalette.Black;
            number.text = place.ToString();
            number.color = UiPalette.Clear(UiPalette.Cream, Ghosts[kind]);
            mark.text = number.text;
            name.text = title;
            rarity.text = note;
        }

        /// <summary>У робота вместо числа слова: они мельче и в две строки.</summary>
        private void Lay()
        {
            Show(Look.Robot);
            name.enableAutoSizing = false;
            name.fontSize = 46f;
            name.textWrappingMode = TextWrappingModes.Normal;
            foreach (TextMeshProUGUI value in values)
            {
                value.enableAutoSizing = false;
                value.fontSize = 26f;
                value.textWrappingMode = TextWrappingModes.Normal;
                value.rectTransform.localScale = Vector3.one;
            }
            foreach (TextMeshProUGUI what in whats)
            {
                what.enableAutoSizing = false;
                what.fontSize = 22.5f;
                what.textWrappingMode = TextWrappingModes.NoWrap;
                what.alpha = 1f;
            }
            name.rectTransform.sizeDelta = whats[0].rectTransform.sizeDelta = values[0].rectTransform.sizeDelta = new Vector2(Room, 160f);
            name.rectTransform.anchoredPosition = new Vector2(Pad, -74f);
            float down = 33f + 47f * Height(name);
            for (int i = 0; i < Lines; i++)
            {
                whats[i].rectTransform.anchoredPosition = new Vector2(Pad, -(down + 40f));
                values[i].rectTransform.anchoredPosition = new Vector2(Pad, -(down + 71f));
                down += 48f + 31f * Height(values[i]);
            }
            foreach (UiShape pip in pips) pip.enabled = false;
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
            float tall = High;
            Box.sizeDelta = new Vector2(Width, tall);
            Box.anchoredPosition = new Vector2(x + Width * 0.5f, -Mathf.Lerp(Top, look == Look.Calm ? TopCalm : TopOn, Grown) - tall * 0.5f) + off;
            Fit();
            Live(dt);
        }

        private void Fit()
        {
            float scale = look == Look.Calm ? 1f : Mathf.Lerp(1f, WideOn / Wide, Grown);
            upper.localScale = lower.localScale = digit.localScale = Vector3.one * scale;
            digit.anchoredPosition = new Vector2(31f, -31f) * scale;
            shadow.rectTransform.anchoredPosition = new Vector2(Shade, -18f) * Grown;
            if (look == Look.Calm)
            {
                // Печать на бумаге: чёрное и красное. Выбранная это залитый лист, и слова на нём кремовые.
                back.color = Color.Lerp(UiPalette.Cream, UiPalette.Red, Grown);
                rule.color = UiPalette.Clear(UiPalette.Graphite, 1f - Grown);
                Ink(Color.Lerp(UiPalette.Graphite, UiPalette.Cream, Grown), Color.Lerp(UiPalette.SoftGraphite, UiPalette.Cream, Grown), Color.Lerp(UiPalette.Red, UiPalette.Cream, Grown));
                mark.color = UiPalette.Clear(Color.Lerp(UiPalette.Graphite, UiPalette.Cream, Grown), 0.4f);
                mark.rectTransform.anchoredPosition = new Vector2(Width - 24f, -66f);
            }
            if (look != Look.Effect) return;
            key.anchoredPosition = new Vector2(Edge, -KeyDown);
            mark.rectTransform.anchoredPosition = new Vector2(Wide - 26f, -(KeyDown + KeySmall * 0.8f));
            float title = KeyDown + KeySmall + Mathf.Lerp(48f, 52f, Grown), value = title + Mathf.Lerp(53f, 88f, Grown), low = value + Mathf.Lerp(15f, 22f, Grown);
            name.rectTransform.anchoredPosition = new Vector2(Edge, -title);
            whats[0].rectTransform.anchoredPosition = new Vector2(Edge, -title - 30f);
            whats[0].alpha = Mathf.InverseLerp(0.5f, 1f, Grown);
            values[0].rectTransform.anchoredPosition = new Vector2(Edge, -value);
            values[0].rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, ValueOn, Grown);
            for (int i = 0; i < pips.Length; i++) pips[i].rectTransform.anchoredPosition = new Vector2(Edge + 31f * i, -low - 11f);
        }

        /// <summary>Что карточка добавит, мигает. ready — уже можно брать.</summary>
        public void Paint(float age, bool taken, bool ready)
        {
            group.alpha = ready ? 1f : 0.6f;
            float beat = taken ? 1f : 0.6f + 0.3f * Mathf.Sin(age * 6f);
            Color ink = look == Look.Calm ? Color.Lerp(UiPalette.Graphite, UiPalette.Cream, Grown) : UiPalette.Cream, fresh = look == Look.Calm ? Color.Lerp(UiPalette.Red, UiPalette.Cream, Grown) : ink;
            for (int i = 0; i < pips.Length; i++) pips[i].color = i < from ? ink : i < from + gain ? UiPalette.Clear(fresh, beat) : UiPalette.Clear(ink, look == Look.Calm ? 0.18f : 0.14f);
        }

        // ───────── Двойник для разруба ─────────

        /// <summary>Кладёт карточку в середину обломка, такой же выросшей, как была.</summary>
        public void Lie(RectTransform inside, float grown)
        {
            Box.SetParent(inside, false);
            Box.anchorMin = Box.anchorMax = Box.pivot = Vector2.one * 0.5f;
            Box.anchoredPosition = Vector2.zero;
            Grown = grown;
            Box.sizeDelta = new Vector2(Width, High);
            group.alpha = 1f;
            Fit();
            Box.gameObject.SetActive(true);
        }

        public void Rest(Transform row)
        {
            Slice(-1);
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
                cards[i].Slice(i, 0.337f, 0.685f); // та же линия, что у контура половин, но по самому листу
                cards[i].Strike();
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
            foreach (UpgradeCard card in cards) card?.Live(dt);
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
