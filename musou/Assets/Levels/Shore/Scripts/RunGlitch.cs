using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Орда поднялась на ступень: экран на миг рвётся. Поверх живой игры скачут куски только что снятого кадра, между ними её видно,
    /// и она не останавливается. Зовёт ShoreRun. Рисунок в Resources/RunGlitch.shader, здесь только ход во времени.
    /// </summary>
    public sealed class RunGlitch : MonoBehaviour
    {
        private const float Beats = 14f; // сколько раз в секунду куски перескакивают
        private static readonly Vector2 Length = new Vector2(0.3f, 0.75f), Force = new Vector2(0.08f, 1f); // у самого слабого рывка и у самого сильного: секунды и как рвёт

        private static readonly int TearId = Shader.PropertyToID("_Tear"), FlipId = Shader.PropertyToID("_Flip");

        private RawImage sheet;
        private Material look;
        private RenderTexture shot;
        private Coroutine catching;
        private float clock, length, force;

        /// <summary>Рвёт прямо сейчас.</summary>
        public bool IsTorn => sheet.enabled;

        public static RunGlitch Make()
        {
            var glitch = new GameObject("Рывок").AddComponent<RunGlitch>();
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

        /// <param name="strength">От 0 до 1. Ноль — ничего.</param>
        public void Jerk(float strength)
        {
            Hide();
            if (strength <= 0f || look == null) return;
            length = Mathf.Lerp(Length.x, Length.y, strength);
            force = Mathf.Lerp(Force.x, Force.y, strength);
            catching = StartCoroutine(Catch());
        }

        public void Hide()
        {
            if (catching != null) StopCoroutine(catching);
            catching = null;
            sheet.enabled = false;
        }

        private IEnumerator Catch()
        {
            yield return new WaitForEndOfFrame();
            int wide = Screen.width, tall = Screen.height;
            if (shot == null || shot.width != wide || shot.height != tall)
            {
                if (shot != null) shot.Release();
                Destroy(shot);
                shot = new RenderTexture(wide, tall, 0) { name = "Кадр для рывка", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            }
            ScreenCapture.CaptureScreenshotIntoRenderTexture(shot);
            sheet.texture = shot;
            look.SetFloat(FlipId, SystemInfo.graphicsUVStartsAtTop ? 1f : 0f);
            catching = null;
            clock = 0f;
            sheet.enabled = true;
            Pose();
        }

        private void LateUpdate()
        {
            if (!sheet.enabled) return;
            clock += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (clock >= length) sheet.enabled = false;
            else Pose();
        }

        /// <summary>Сильнее всего в первый миг, дальше отпускает.</summary>
        private void Pose()
        {
            float beat = Mathf.Floor(clock * Beats), left = 1f - beat / Beats / length;
            look.SetVector(TearId, new Vector4(force * Mathf.Lerp(0.35f, 1f, left), beat, 0f, (float)Screen.width / Mathf.Max(Screen.height, 1)));
        }
    }
}
