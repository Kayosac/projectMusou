using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Рисует в 4K на любом экране и показывает честную скорость. F9 — размер кадра, F10 — ограничение по экрану, F11 — спрятать строку.
    /// Врагов оставляет одних, синих заготовок, как в URP-копии: так сборки можно сравнивать.
    /// Включается только в сборке из меню «Musou → Собрать под Windows 4K», в обычной игре и редакторе не работает.
    /// </summary>
    public sealed class Screen4K : MonoBehaviour
    {
        private static readonly Vector2Int[] Sizes = { new Vector2Int(3840, 2160), new Vector2Int(2560, 1440), new Vector2Int(1920, 1080) };

        private readonly Queue<float> times = new Queue<float>();
        private int size;
        private RenderTexture frame;
        private RawImage picture;
        private bool sync, hidden;
        private string line = "";
        private float next, sum;
        private static EnemyGuises guises; // держим, чтобы доли не сбросились вместе со сценой

        /// <summary>Доли меняются только в памяти сборки, до того как проснётся толпа.</summary>
#if MUSOU_4K
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#endif
        private static void OnlyBlue()
        {
            if (Application.isEditor) return;
            guises = Resources.Load<EnemyCuts>("EnemyCuts").list;
            for (int i = 0; i < guises.guises.Length; i++)
                guises.guises[i].share = guises.guises[i].prefab != null && guises.guises[i].prefab.name == "Enemy" ? 1f : 0f;
        }

#if MUSOU_4K
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
#endif
        private static void Boot()
        {
            if (Application.isEditor) return;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var canvas = new GameObject("Кадр 4K").AddComponent<Canvas>();
            DontDestroyOnLoad(canvas.gameObject);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1000;
            var own = canvas.gameObject.AddComponent<Screen4K>();
            own.picture = new GameObject("Кадр").AddComponent<RawImage>();
            own.picture.transform.SetParent(canvas.transform, false);
            own.picture.raycastTarget = false;
            RectTransform rect = own.picture.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
        }

        /// <summary>Экран может быть меньше 4K, поэтому камера рисует в картинку нужного размера, а на экран она уже ложится целиком.</summary>
        private void LateUpdate()
        {
            Camera camera = Camera.main;
            Vector2Int want = Sizes[size];
            if (Screen.width == want.x && Screen.height == want.y)
            {
                if (camera != null && camera.targetTexture == frame) camera.targetTexture = null;
                picture.enabled = false;
                return;
            }
            // Стороны как у экрана, точек столько же, сколько в выбранном размере.
            float wide = Screen.width / (float)Mathf.Max(1, Screen.height);
            int high = Mathf.RoundToInt(Mathf.Sqrt(want.x * (float)want.y / wide) / 2f) * 2, across = Mathf.RoundToInt(high * wide / 2f) * 2;
            if (frame == null || frame.width != across || frame.height != high)
            {
                if (camera != null) camera.targetTexture = null;
                if (frame != null) frame.Release();
                frame = new RenderTexture(across, high, 32, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { filterMode = FilterMode.Bilinear };
                frame.Create();
            }
            if (camera != null && camera.targetTexture != frame) camera.targetTexture = frame;
            picture.texture = frame;
            picture.enabled = true;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9))
            {
                size = (size + 1) % Sizes.Length;
                times.Clear();
                sum = 0f;
            }
            if (Input.GetKeyDown(KeyCode.F10)) QualitySettings.vSyncCount = (sync = !sync) ? 1 : 0;
            if (Input.GetKeyDown(KeyCode.F11)) hidden = !hidden;
            float now = Time.unscaledDeltaTime;
            times.Enqueue(now);
            sum += now;
            while (sum > 5f && times.Count > 2) sum -= times.Dequeue();
            if (Time.unscaledTime < next || times.Count < 3) return;
            next = Time.unscaledTime + 0.5f;
            float[] sorted = times.OrderByDescending(t => t).ToArray();
            float worst = sorted[Mathf.Min(sorted.Length - 1, sorted.Length / 100)];
            string drawn = frame != null && picture.enabled ? frame.width + "×" + frame.height : Screen.width + "×" + Screen.height;
            line = $"HDRP, кадр {drawn}, экран {Screen.width}×{Screen.height}   {times.Count / sum:0} к/с ({sum / times.Count * 1000f:0.0} мс), худший процент {1f / worst:0} к/с\n{SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}   F9 размер, F10 vsync {(sync ? "вкл" : "выкл")}, F11 спрятать, Alt+F4 выход";
        }

        private void OnGUI()
        {
            if (hidden) return;
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 70), alignment = TextAnchor.LowerRight };
            style.normal.textColor = Color.white;
            var place = new Rect(0f, 0f, Screen.width - 12f, Screen.height - 8f);
            GUI.color = Color.black;
            GUI.Label(new Rect(1f, 1f, place.width, place.height), line, style);
            GUI.color = Color.white;
            GUI.Label(place, line, style);
        }
    }
}
