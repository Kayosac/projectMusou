using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Уровни на экране. Тонкая линия по нижнему краю это опыт до следующего уровня. Есть что потратить — над ней появляется плашка с кнопкой.
    /// Tab разрубает экран (CutScreen) и открывает выбор: время стоит, материальность не тает. Выбирают мышью или цифрой, снова Tab закрывает, уровень остаётся.
    /// Крупная карточка это та, которую возьмёт щелчок: сперва самая редкая, а как только мышь двинулась, та, на которую навели. Взятую рубит пополам.
    /// 4 или мышь по плашке под карточками это переброс: все карточки меняются на новые. Там же четыре кнопки и что на них уже стоит (UiBuild).
    /// Первые мгновения выбор не принимается, чтобы серия ударов не взяла случайную карточку. В это время окно как раз раскрывается.
    /// Тем же окном выбирают робота за испытание: оно открывается само, когда волна всех раскидала. Закрыл не выбрав — плашка напомнит.
    /// Для проб: F4 даёт уровень сразу, F5 награду за испытание, F7 открывает список всех карточек (EffectList). Ставить в сцену ничего не нужно: появляется сам там, где есть PlayerUpgrades.
    /// </summary>
    [DefaultExecutionOrder(30)]
    public sealed class UpgradeMenu : MonoBehaviour
    {
        // Размеры в точках экрана высотой 1080, время в настоящих секундах: игровое в окне стоит.
        private const float Line = 9f, PlateLow = 200f, PlateTall = 54f; // плашка под ногами героини: туда игрок и так смотрит
        private const float First = 992f, Band = 1222f, Between = 16f;   // где на бумаге начинается ряд карточек, сколько под него места и просвет
        private const float TagLeft = 1470f, TagTop = 602f, TagTall = 52f, Slant = 16f; // плашки под бумагой: ниже самой крупной карточки и правее слова
        private const float BuildTop = 676f;                 // под ними кнопки с эффектами
        private const float Guard = 0.45f, GuardNext = 0.2f; // столько не принимает выбор: сразу после открытия и между карточками подряд
        private const float GuardGift = 0.8f;                // окно с роботами открылось само, посреди боя: не слушаем дольше
        private const float Strike = 0.05f;                  // столько взятая ещё дорастает, потом её рубит
        private const float Farewell = 0.22f;                // через столько после выбора новая раздача или конец
        private const float Stagger = 0.032f;                // каждая следующая карточка прилетает чуть позже
        private const float NewsTime = 3f;                   // столько плашка говорит, что прилетел новый робот

        private readonly List<UpgradeCard> cards = new List<UpgradeCard>(), gone = new List<UpgradeCard>(); // на столе и улетающие
        private readonly Stack<UpgradeCard> spare = new Stack<UpgradeCard>();
        private readonly CardCut[] cuts = new CardCut[2]; // две: следующую берут, пока половины прежней ещё летят
        private IReadOnlyList<PlayerUpgrades.Card> offer;
        private readonly List<PlayerRobots.Gift> gifts = new List<PlayerRobots.Gift>();
        private UiBuild build;
        private EffectList list;
        private PlayerUpgrades upgrades;
        private PlayerVitals vitals;
        private PlayerInputReader input;
        private Animator body;
        private CutScreen cut;
        private CanvasGroup hud, tags;
        private RectTransform plate;
        private UiShape line, strip, block, swap, later; // линия опыта; плашка и счётчик на ней; переброс и «потом»
        private TextMeshProUGUI plateText, countText, swapText, laterText;
        private UpgradeCard twin; // вторая половина взятой карточки
        private float shown, pop, age, guard, leaving, pace = 1f;
        private int on, taken = -1, told = -1;
        private Vector2 resting; // где была мышь, когда разложили карточки
        private bool moved, overSwap, shutting, struck;
        private PlayerRobots robots;
        private bool gift, asked; // сейчас выбирают робота; окно открыл сам игрок
        private float news;
        private string newsText;

        public bool IsOpen { get; private set; }

        /// <summary>Где на экране карточка и плашка переброса: для проверок без рук.</summary>
        public RectTransform CardAt(int place) => cards[place].Box;
        public RectTransform Swap => swap.rectTransform;
        /// <summary>Список всех карточек на F7.</summary>
        public EffectList List => list;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Prepare()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Opened;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Opened;
            Opened(default, default);
        }

        private static void Opened(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            var found = FindFirstObjectByType<PlayerUpgrades>();
            if (found == null || FindFirstObjectByType<UpgradeMenu>() != null) return;
            var menu = new GameObject("Уровни и усиления").AddComponent<UpgradeMenu>();
            menu.upgrades = found;
            menu.vitals = found.GetComponent<PlayerVitals>();
            menu.input = found.GetComponent<PlayerInputReader>();
            menu.body = found.GetComponentInChildren<Animator>();
            menu.robots = found.GetComponent<PlayerRobots>();
            menu.Build();
        }

        // ───────── Сборка ─────────

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60; // поверх шкал и прицела
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            RectTransform layer = UiKit.Box("Опыт", transform);
            UiKit.Stretch(layer);
            hud = Quiet(layer);
            line = UiShape.Make("Линия", layer, UiPalette.Cream, Line);
            line.rectTransform.anchorMin = line.rectTransform.anchorMax = line.rectTransform.pivot = Vector2.zero;
            plate = UiKit.Box("Плашка", layer);
            plate.anchorMin = plate.anchorMax = plate.pivot = new Vector2(0.5f, 0f);
            plate.anchoredPosition = new Vector2(0f, PlateLow);
            plate.sizeDelta = new Vector2(0f, PlateTall);
            strip = Tag(plate, "Что ждёт", UiPalette.Cream, UiPalette.Black, 26f, out plateText);
            block = Tag(plate, "Сколько", UiPalette.Black, UiPalette.Cream, 48f, out countText);
            countText.fontStyle = FontStyles.Bold;

            cut = CutScreen.Make("Выбор", transform);
            RectTransform under = UiKit.Box("Плашки", cut.Row);
            under.anchorMin = under.anchorMax = under.pivot = Vector2.up;
            under.sizeDelta = Vector2.zero;
            tags = Quiet(under);
            swap = Tag(under, "Переброс", UiPalette.Cream, UiPalette.Black, 27f, out swapText);
            later = Tag(under, "Потом", UiPalette.Black, UiPalette.Cream, 27f, out laterText);
            laterText.text = "<b>Tab</b>  потом";
            build = new UiBuild(under, upgrades, TagLeft, BuildTop);
            list = EffectList.Make(transform, upgrades, input);
            for (int i = 0; i < cuts.Length; i++) cuts[i] = new CardCut(cut.Debris);
            for (int i = 0; i < 7; i++) spare.Push(new UpgradeCard(cut.Row, upgrades.Most)); // заранее, чтобы окно открылось без рывка
            CardPaint.Warm();
            cut.Hide();

            shown = upgrades.Level + upgrades.Share;
            upgrades.Gained += OnGained;
            if (vitals != null) vitals.Began += OnBegan;
            if (robots != null) robots.Joined += OnJoined;
        }

        private static CanvasGroup Quiet(RectTransform layer)
        {
            var group = layer.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false; // мышь читаем сами, система событий тут не нужна
            return group;
        }

        /// <summary>Плашка со словами посередине. Опорная точка в середине.</summary>
        private static UiShape Tag(RectTransform parent, string title, Color back, Color ink, float size, out TextMeshProUGUI text)
        {
            UiShape tag = UiShape.Make(title, parent, back);
            text = UiKit.Text(tag.transform, size, ink, TextAlignmentOptions.Center);
            UiKit.Stretch(text.rectTransform);
            return tag;
        }

        private void OnDestroy()
        {
            if (upgrades != null) upgrades.Gained -= OnGained;
            if (vitals != null) vitals.Began -= OnBegan;
            if (robots != null) robots.Joined -= OnJoined;
            if (!IsOpen) return;
            Close();
            if (body != null) body.enabled = true;
        }

        // ───────── Окно ─────────

        private void OnGained() => pop = 1f;

        /// <summary>Последний робот прилетает без выбора: скажем о нём плашкой.</summary>
        private void OnJoined(PlayerRobots.Gift robot, bool alone)
        {
            if (!alone) return;
            news = NewsTime;
            newsText = "Новый робот: <b>" + robot.Name.ToLowerInvariant() + "</b>";
            pop = 1f;
            told = -1;
        }

        private void OnBegan()
        {
            if (IsOpen) Close();
            list.Close();
            shown = pop = news = 0f;
            told = -1;
        }

        /// <summary>Есть награда за испытание, из которой ещё не выбрали.</summary>
        private bool HasGift => robots != null && robots.Choice.Count > 0;

        private void Update()
        {
            if (upgrades == null || input == null) return;
            if (Input.GetKeyDown(KeyCode.F4)) upgrades.Gain();
            if (Input.GetKeyDown(KeyCode.F5) && robots != null) robots.Earn();
            if (IsOpen)
            {
                Choose();
                return;
            }
            if (Input.GetKeyDown(KeyCode.F7))
            {
                if (list.IsOpen) list.Close();
                else list.Open();
                return;
            }
            if (list.IsOpen) list.Listen();
            else if (vitals != null && vitals.IsDead) return;
            else if (input.UpgradePressed && (upgrades.Pending > 0 || HasGift)) Open(true);
            else if (robots != null && robots.Calls) Open(false);
        }

        private void Open(bool byPlayer)
        {
            IsOpen = true;
            asked = byPlayer;
            shutting = false;
            if (robots != null) robots.Answer();
            pace = Time.timeScale;
            Time.timeScale = 0f;
            input.Paused = true;
            Cursor.lockState = CursorLockMode.None;
            hud.alpha = 0f; // на снимке застывшего боя интерфейсу делать нечего
            cut.Open("");
            Deal(byPlayer ? Guard : GuardGift, 0.1f);
        }

        /// <summary>Захлопывает разрез. Игра пойдёт, когда половины сойдутся: до этого под ними стоит ровно тот же кадр.</summary>
        private void Shut()
        {
            shutting = true;
            foreach (UpgradeCard card in cards) card.Go(false, 0f);
            gone.AddRange(cards);
            cards.Clear();
            cut.Shut();
        }

        private void Close()
        {
            IsOpen = shutting = false;
            Time.timeScale = pace;
            if (input != null) input.Paused = false;
            Cursor.lockState = CursorLockMode.Locked;
            if (cut == null) return;
            cut.Hide();
            foreach (CardCut half in cuts) half.End(Return);
            if (twin != null) Return(twin);
            twin = null;
            foreach (UpgradeCard card in cards) Return(card);
            foreach (UpgradeCard card in gone) Return(card);
            cards.Clear();
            gone.Clear();
        }

        private UpgradeCard Rent() => spare.Count > 0 ? spare.Pop() : new UpgradeCard(cut.Row, upgrades.Most);

        private void Return(UpgradeCard card)
        {
            card.Rest(cut.Row);
            spare.Push(card);
        }

        /// <summary>Раскладывает карточки за очередной уровень. lag — через сколько прилетит первая.</summary>
        private void Deal(float wait, float lag)
        {
            gift = HasGift;
            gifts.Clear();
            if (gift) gifts.AddRange(robots.Choice);
            offer = upgrades.Offer();
            age = leaving = 0f;
            guard = wait;
            taken = -1;
            struck = moved = false;
            resting = input.Pointer;
            on = 0;
            int count = gift ? gifts.Count : offer.Count;
            for (int i = 0; i < count; i++)
            {
                UpgradeCard card = Rent();
                Fill(card, i);
                card.Come(lag + Stagger * i);
                cards.Add(card);
                if (card.Kind > cards[on].Kind) on = i;
            }
            build.Show();
            Label();
        }

        private void Fill(UpgradeCard card, int index)
        {
            if (gift) card.Fill(index + 1, gifts[index]);
            else card.Fill(index + 1, offer[index]);
        }

        private void Label()
        {
            int left = gift ? 0 : upgrades.Pending - 1;
            cut.Say((gift ? "робот" : "усиление") + (left > 0 ? "<size=52%><space=18><color=#" + ColorUtility.ToHtmlStringRGB(UiPalette.Red) + ">ещё " + left : ""));
            swap.gameObject.SetActive(!gift);
            swapText.text = "<b>4</b>  переброс  <b>×" + upgrades.Rerolls + "</b>";
            float from = TagLeft;
            if (!gift) from = Put(swap, swapText, from) + 6f;
            Put(later, laterText, from);
        }

        /// <summary>Ставит плашку под бумагой, возвращает, где она кончилась.</summary>
        private static float Put(UiShape tag, TextMeshProUGUI text, float from)
        {
            float wide = text.preferredWidth + 56f;
            tag.Slant = Slant;
            tag.rectTransform.sizeDelta = new Vector2(wide, TagTall);
            tag.rectTransform.anchoredPosition = new Vector2(from + wide * 0.5f, -TagTop - TagTall * 0.5f);
            return from + wide;
        }

        private void Choose()
        {
            if (!cut.IsReady) return;
            float dt = CutScreen.Step;
            if (shutting)
            {
                if (cut.IsShut) Close();
                else Draw(dt);
                return;
            }

            age += dt;
            if (taken >= 0)
            {
                leaving += dt;
                if (!struck && leaving >= Strike) Cut();
                if (leaving >= Farewell)
                {
                    // Открылось само ради робота: уровни не навязываем, их игрок берёт, когда захочет.
                    if (HasGift || (asked && upgrades.Pending > 0)) Deal(GuardNext, 0f);
                    else Shut();
                }
            }
            else if (input.UpgradePressed) Shut();
            else Listen();
            if (!shutting) Feel();
            Draw(dt);
        }

        private static readonly string[] Tastes = { "карточки", "редкая", "легендарная" };

        /// <summary>Героиня отвечает на крупную карточку, чем реже, тем сильнее. Сцены в Resources/HeroMoods.txt.</summary>
        private void Feel() =>
            cut.Mood(taken >= 0 || cards.Count == 0 || age < guard ? "карточки" : overSwap ? "думает" : Tastes[Mathf.Clamp(cards[on].Kind, 0, Tastes.Length - 1)]);

        private void Listen()
        {
            if ((input.Pointer - resting).sqrMagnitude > 9f) moved = true;
            int over = -1;
            for (int i = 0; i < cards.Count; i++)
                if (Under(cards[i].Box) && (over < 0 || i == on)) over = i;
            overSwap = !gift && Under(swap.rectTransform);
            if (age < guard) return;
            if (moved && over >= 0) on = over;

            if (!gift && (input.NumberPressed == 4 || (input.Clicked && overSwap)) && upgrades.Reroll())
            {
                for (int i = 0; i < cards.Count; i++) cards[i].Go(true, 0.018f * i);
                gone.AddRange(cards);
                cards.Clear();
                Deal(GuardNext, 0.07f);
                cut.Play("переброс");
                return;
            }
            if (input.Clicked && Under(later.rectTransform))
            {
                Shut();
                return;
            }
            // Мышь ещё не трогали — щелчок берёт крупную, она для того и крупная.
            int pick = input.NumberPressed > 0 ? input.NumberPressed - 1 : input.Clicked && !overSwap ? (moved ? over : on) : -1;
            if (pick >= 0 && pick < cards.Count) Take(pick);
        }

        private bool Under(RectTransform box) => RectTransformUtility.RectangleContainsScreenPoint(box, input.Pointer, null);

        private void Take(int pick)
        {
            taken = on = pick;
            twin = Rent();
            Fill(twin, pick); // до того, как уровень вырос: на половинах те же числа
            if (gift) robots.Take(gifts[pick]);
            else upgrades.Take(offer[pick]); // список после этого пуст, всё нужное карточки держат сами
            build.Show();
        }

        /// <summary>Взмах: взятую пополам, остальные прочь.</summary>
        private void Cut()
        {
            struck = true;
            UpgradeCard card = cards[taken];
            cards.RemoveAt(taken);
            foreach (UpgradeCard other in cards) other.Go(false, 0.02f);
            gone.AddRange(cards);
            cards.Clear();

            Vector2 at = cut.Where(card.Box.position);
            CardCut half = cuts[0].IsBusy ? cuts[1] : cuts[0];
            half.End(Return);
            half.Begin(card, twin);
            twin = null;
            cut.Slash(at, 980f, -24f, 0.055f, 10f);
            cut.Scatter(at, 14);
            cut.Shake(10f);
        }

        private void Draw(float dt)
        {
            CardPaint.Aim(input.Pointer);
            build.Hint(cards.Count > 0 && on < cards.Count ? cards[on].Upgrade : null);
            float wide = Between * Mathf.Max(cards.Count - 1, 0);
            for (int i = 0; i < cards.Count; i++) wide += cards[i].Width + (i < cards.Count - 1 ? cards[i].Side : 0f);
            float from = First + Mathf.Max(Band - wide, 0f) * 0.5f * (cards.Count < 3 ? 1f : 0f); // двоих роботов ставим посередине
            for (int i = 0; i < cards.Count; i++)
            {
                cards[i].Step(dt, from, i == on);
                cards[i].Paint(age, i == taken, age >= guard || guard < GuardGift);
                from += cards[i].Width + Between + cards[i].Side; // у крупной справа тень, соседке нужно место
                if (i == on) cards[i].Box.SetAsLastSibling();
            }
            for (int i = gone.Count - 1; i >= 0; i--)
            {
                gone[i].Step(dt, 0f, false);
                if (!gone[i].IsGone) continue;
                Return(gone[i]);
                gone.RemoveAt(i);
            }
            foreach (CardCut half in cuts)
                if (half.IsBusy && half.Step(dt)) half.End(Return);

            tags.alpha = shutting ? 0f : UiKit.Part(cut.Clock, 0.26f, 0.05f);
            ((RectTransform)tags.transform).anchoredPosition = new Vector2(200f * (1f - UiKit.Out(UiKit.Part(cut.Clock, 0.26f, 0.16f))), 0f); // выезжают следом за карточками
            bool able = upgrades.CanReroll; // кончились перебросы — плашка остаётся, но погасла
            swap.color = !able ? UiPalette.SoftGraphite : overSwap ? UiPalette.Red : UiPalette.Cream;
            swapText.color = !able ? UiPalette.Clear(UiPalette.Cream, 0.5f) : overSwap ? UiPalette.Cream : UiPalette.Black;
        }

        // ───────── Линия опыта и плашка ─────────

        private void LateUpdate()
        {
            if (upgrades == null) return;
            // На паузе аниматор каждый кадр возвращал бы голую позу клипа, без взгляда, стоп и прицела: те на стоящем времени молчат.
            // Поэтому выключаем его, когда кадр уже дорисован: героиня стоит ровно в той позе, в которой её застали.
            bool still = IsOpen || list.IsOpen;
            if (body != null && body.enabled == still) body.enabled = !still;
            float dt = Time.unscaledDeltaTime;
            bool dead = vitals != null && vitals.IsDead;
            hud.alpha = IsOpen ? 0f : Mathf.MoveTowards(hud.alpha, dead ? 0f : 1f, dt / 0.15f);

            // Уровень и доля одним числом: на новом уровне линия добегает до края и начинается заново.
            float total = upgrades.Level + upgrades.Share;
            shown = total - shown < 0.003f ? total : Mathf.Lerp(shown, total, 1f - Mathf.Exp(-12f * dt));
            float wide = ((RectTransform)transform).rect.width;
            line.rectTransform.sizeDelta = new Vector2(upgrades.IsFull ? 0f : wide * (shown - Mathf.Floor(shown)), Line);

            if (news > 0f && !IsOpen && (news -= dt) <= 0f) told = -1;
            int pending = upgrades.Pending + (HasGift ? 1000 : 0);
            if (pending != told)
            {
                told = pending;
                plate.gameObject.SetActive(pending > 0 || news > 0f);
                plateText.text = news > 0f ? newsText : HasGift ? "<b>Tab</b>  робот за испытание" : "<b>Tab</b>  усиление";
                countText.text = news <= 0f && !HasGift && pending > 1 ? "×" + pending : "";
                bool many = countText.text.Length > 0;
                float words = plateText.preferredWidth + 48f + (many ? 0f : Slant * 0.5f), count = many ? countText.preferredWidth + 54f : 0f;
                Set(strip, -(words + count) * 0.5f, words, many ? 0f : Slant);
                Set(block, (words - count) * 0.5f, count, Slant);
                block.gameObject.SetActive(many);
            }
            pop = Mathf.MoveTowards(pop, 0f, dt / 0.35f);
            plate.localScale = Vector3.one * (1f + 0.35f * pop * pop);
        }

        private static void Set(UiShape part, float from, float wide, float slant)
        {
            part.Slant = slant;
            part.rectTransform.sizeDelta = new Vector2(wide, PlateTall);
            part.rectTransform.anchoredPosition = new Vector2(from + wide * 0.5f, 0f);
        }
    }
}
