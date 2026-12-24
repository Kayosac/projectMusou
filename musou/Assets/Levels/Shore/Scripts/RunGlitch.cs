using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Время вылазки вышло: кадр застывает вместе со всем интерфейсом, рвётся на куски и по кускам гаснет. Зовёт RunEnd, его лист появляется уже на тёмном.
    /// Рисунок в Resources/RunGlitch.shader, здесь только ход во времени.
    /// </summary>
    public sealed class RunGlitch : MonoBehaviour
    {
        // Время настоящее: игровое стоит.
        private const float Tear = 1.1f, Dark = 0.3f; // рвётся и гаснет, потом стоит тёмным, с
        private const float Beats = 14f;              // сколько раз в секунду куски перескакивают
        private const float First = 0.1f, Calm = 0.28f, Fading = 0.42f; // доли Tear: первый рывок, затишье после него, с какой гаснет

        private static readonly int TearId = Shader.PropertyToID("_Tear"), FlipId = Shader.PropertyToID("_Flip");

        private RawImage sheet;
        private Material look;
        private RenderTexture shot;
        private Coroutine freezing;
        private float clock;
        private int waited;

        /// <summary>Кадр снят и закрыл собой экран: под ним можно убирать что угодно.</summary>
        public bool IsCaught { get; private set; }
        /// <summary>Погасло и постояло тёмным.</summary>
        public bool IsOver => IsCaught && clock >= Tear + Dark;

        public static RunGlitch Make()
        {
            var glitch = new GameObject("Обрыв").AddComponent<RunGlitch>();
            glitch.Build();
            return glitch;
        }

        private void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 85; // поверх всего, кроме листа с итогом
            sheet = UiKit.Box("Кадр", transform).gameObject.AddComponent<RawImage>();
            UiKit.Stretch(sheet.rectTransform);
            sheet.raycastTarget = false;
            sheet.enabled = false;
            var shader = Resources.Load<Shader>("RunGlitch");
            if (shader == null)
            {
                Debug.LogWarning("[Run] Нет шейдера Assets/Levels/Shore/Resources/RunGlitch.shader");
                return;
            }
            look = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            look.SetColor("_Low", UiPalette.Black);
            look.SetColor("_High", UiPalette.Cream);
            look.SetColor("_Mark", UiPalette.Red);
            sheet.material = look;
        }

        private void OnDestroy()
        {
            if (shot != null) shot.Release();
            Destroy(shot);
            Destroy(look);
        }

        public void Play()
        {
            Hide();
            freezing = StartCoroutine(Freeze());
        }

        public void Hide()
        {
            if (freezing != null) StopCoroutine(freezing);
            freezing = null;
            waited = 0;
            clock = 0f;
            IsCaught = sheet.enabled = false;
        }

        private IEnumerator Freeze()
        {
            yield return new WaitForEndOfFrame();
            int wide = Screen.width, tall = Screen.height;
            if (shot == null || shot.width != wide || shot.height != tall)
            {
                if (shot != null) shot.Release();
                Destroy(shot);
                shot = new RenderTexture(wide, tall, 0) { name = "Последний кадр", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            }
            ScreenCapture.CaptureScreenshotIntoRenderTexture(shot);
            sheet.texture = shot;
            Begin();
        }

        private void Begin()
        {
            freezing = null;
            IsCaught = sheet.enabled = true;
            if (look != null) look.SetFloat(FlipId, SystemInfo.graphicsUVStartsAtTop ? 1f : 0f);
            else sheet.color = UiPalette.Black; // без шейдера просто гаснет
            Pose();
        }

        private void LateUpdate()
        {
            if (freezing != null && ++waited > 4) // кадр не дорисовывают, например окно Game спрятано: обойдёмся без снимка
            {
                StopCoroutine(freezing);
                Begin();
            }
            if (!IsCaught) return;
            clock += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Pose();
        }

        private void Pose()
        {
            if (look == null) return;
            float beat = Mathf.Floor(clock * Beats), at = Mathf.Clamp01(beat / Beats / Tear);
            // Первый рывок, короткое затишье, и дальше рвёт всё сильнее.
            float force = at < First ? 0.55f : at < Calm ? 0.12f : Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(Calm, 0.8f, at));
            float gone = clock >= Tear ? 1f : Mathf.InverseLerp(Fading, 1f, at);
            look.SetVector(TearId, new Vector4(force, beat, gone, (float)Screen.width / Mathf.Max(Screen.height, 1)));
        }
    }
}
