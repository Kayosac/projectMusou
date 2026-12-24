using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Экран в конце удачной вылазки: сколько убила, сколько продержалась и сколько испытаний прошла. Мир замирает в тот миг, когда она коснулась света,
    /// и кадр заливает кремовым. Если вышло время, кадр сначала рвётся и гаснет (RunGlitch), и лист появляется на тёмном.
    /// ЛКМ, Пробел или Enter — сразу новая вылазка. Первые мгновения нажатия не считаются, чтобы серия ударов его не проскочила. Ставит ShoreRun.
    /// </summary>
    [DefaultExecutionOrder(40)] // после окна усилений: в этом кадре хозяин аниматора я
    public sealed class RunEnd : MonoBehaviour
    {
        // Время настоящее: игровое стоит.
        private const float Flood = 0.35f, Count = 0.7f, Guard = 0.9f, Clearing = 0.6f; // заливает, досчитывает, не слушает кнопок, рассеивается
        private static readonly Color Paper = UiPalette.Cream, Ink = UiPalette.Graphite, Quiet = UiPalette.SoftGraphite;

        private enum State { Away, Torn, Shown, Leaving }

        private ShoreRun run;
        private Action again;
        private PlayerInputReader input;
        private Animator body;
        private CanvasGroup sheet, words;
        private TextMeshProUGUI kills, time, trials, hint;
        private RunGlitch glitch;
        private GameObject upgrades, vitals;
        private State state;
        private float age, pace = 1f, seconds;
        private int killed;

        public bool IsShown => state == State.Shown;

        /// <param name="again">Начать новую вылазку.</param>
        public static RunEnd Make(ShoreRun run, PlayerController hero, Action again)
        {
            var end = new GameObject("Итог вылазки").AddComponent<RunEnd>();
            end.run = run;
            end.again = again;
            end.input = hero.GetComponent<PlayerInputReader>();
            end.body = hero.GetComponentInChildren<Animator>();
            end.Build();
            return end;
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90; // поверх всего
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            sheet = gameObject.AddComponent<CanvasGroup>();
            sheet.blocksRaycasts = sheet.interactable = false;
            sheet.alpha = 0f;
            var paper = new GameObject("Лист", typeof(RectTransform)).AddComponent<Image>();
            paper.color = Paper;
            paper.raycastTarget = false;
            Stretch(paper.rectTransform, transform);

            var layer = new GameObject("Слова", typeof(RectTransform));
            Stretch((RectTransform)layer.transform, transform);
            words = layer.AddComponent<CanvasGroup>();
            kills = Text(190f, new Vector2(-330f, 40f), true, Ink);
            time = Text(190f, new Vector2(330f, 40f), true, Ink);
            Text(34f, new Vector2(-330f, -96f), false, Quiet).text = "убито";
            Text(34f, new Vector2(330f, -96f), false, Quiet).text = "продержалась";
            trials = Text(34f, new Vector2(0f, -210f), false, Quiet);
            hint = Text(24f, new Vector2(0f, -400f), false, Quiet);
            hint.text = "<b>ЛКМ</b> или <b>Пробел</b>: новая вылазка";
            glitch = RunGlitch.Make();
        }

        private static void Stretch(RectTransform box, Transform parent)
        {
            box.SetParent(parent, false);
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;
            box.offsetMin = box.offsetMax = Vector2.zero;
        }

        private TextMeshProUGUI Text(float size, Vector2 at, bool bold, Color color)
        {
            var text = new GameObject("Текст", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.rectTransform.SetParent(words.transform, false);
            text.rectTransform.sizeDelta = new Vector2(900f, size * 1.4f);
            text.rectTransform.anchoredPosition = at;
            text.fontSize = size;
            text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal; // жирный у шрифта проекта это его Black
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            return text;
        }

        /// <param name="passed">Сколько испытаний пройдено из всех, что были на карте.</param>
        /// <param name="byTime">Вышло время: сначала кадр рвётся и гаснет.</param>
        public void Show(int amount, float lasted, int passed, int all, bool byTime)
        {
            trials.text = $"испытаний пройдено: <b>{passed}</b> из <b>{all}</b>";
            killed = amount;
            seconds = lasted;
            age = 0f;
            state = byTime ? State.Torn : State.Shown;
            pace = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            if (input != null) input.Paused = true;
            if (byTime) glitch.Play();
            else Clear();
        }

        /// <summary>Окно усилений в это время открывать нечем и незачем, шкалы на белом листе лишние.</summary>
        private void Clear()
        {
            upgrades = Away(FindFirstObjectByType<UpgradeMenu>());
            vitals = Away(FindFirstObjectByType<VitalsHud>());
        }

        private static GameObject Away(MonoBehaviour thing)
        {
            if (thing == null) return null;
            thing.gameObject.SetActive(false);
            return thing.gameObject;
        }

        private void Leave()
        {
            state = State.Leaving;
            age = 0f;
            Time.timeScale = pace;
            if (input != null) input.Paused = false;
            if (body != null) body.enabled = true;
            if (upgrades != null) upgrades.SetActive(true);
            if (vitals != null) vitals.SetActive(true);
            upgrades = vitals = null;
            again();
        }

        private void OnDestroy()
        {
            if (state != State.Shown && state != State.Torn) return;
            Time.timeScale = pace;
        }

        private void Update()
        {
            if (state == State.Away) return;
            if (state == State.Torn)
            {
                if (glitch.IsCaught && vitals == null) Clear(); // на снимке шкалы уже есть, под ним они не нужны
                if (glitch.IsOver) state = State.Shown;
                return;
            }
            age += Mathf.Min(Time.unscaledDeltaTime, 0.05f); // новая карта собирается больше секунды, лист её ждёт
            if (state == State.Leaving)
            {
                // Пока под ним собирают карту, лист стоит.
                float left = run.IsWon ? 1f : 1f - Mathf.Clamp01(age / Clearing);
                if (run.IsWon) age = 0f;
                sheet.alpha = left * left * (3f - 2f * left);
                words.alpha = Mathf.MoveTowards(words.alpha, 0f, Time.unscaledDeltaTime / 0.15f);
                if (left <= 0f) state = State.Away;
                return;
            }
            sheet.alpha = Mathf.Clamp01(age / Flood);
            if (sheet.alpha >= 1f && glitch.IsCaught) glitch.Hide();
            words.alpha = Mathf.Clamp01((age - Flood * 0.6f) / 0.2f);
            float share = Mathf.Clamp01((age - Flood * 0.6f) / Count), ease = 1f - Mathf.Pow(1f - share, 3f);
            kills.text = Mathf.RoundToInt(killed * ease).ToString("#,0", Spaced);
            int whole = Mathf.FloorToInt(seconds * ease);
            time.text = $"{whole / 60}:{whole % 60:00}";
            hint.alpha = Mathf.Clamp01((age - Guard) / 0.25f);
            if (age >= Guard && input != null && (input.Clicked || input.ConfirmPressed)) Leave();
        }

        private static readonly NumberFormatInfo Spaced = new NumberFormatInfo { NumberGroupSeparator = "\u00A0", NumberGroupSizes = new[] { 3 } };

        private void LateUpdate()
        {
            // На стоящем времени аниматор возвращал бы голую позу клипа. Выключаем, когда кадр уже дорисован: она замирает ровно такой, какой добежала.
            if ((state == State.Shown || state == State.Torn) && body != null && body.enabled) body.enabled = false;
        }
    }
}
