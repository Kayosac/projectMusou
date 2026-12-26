using System.Collections;
using System.Collections.Generic;
using Musou.Rendering;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>Как разрублен экран: вдоль, и половины расходятся вверх и вниз, или сверху вниз, и правая улетает совсем.</summary>
    public enum CutWay { Across, Down }

    /// <summary>
    /// «Разрез»: экран разрублен катаной. Застывший кадр расходится двумя половинами, под ним бумага, на ней живая героиня (HeroStage).
    /// Что лежит на бумаге, решает хозяин окна. В разрезе вдоль кладёт своё в Row, он уже наклонён; в разрезе сверху вниз — в Under (под героиню) и Front (поверх всего).
    /// Время здесь своё, игровое в окне стоит. Игровая камера, пока окно открыто, не рисует: игру целиком закрывают снимок и бумага. Просыпается, как только половины пошли навстречу.
    /// Вся раскладка в точках экрана 1920 × 1080, считая от середины. На узком экране сцена ужимается, на широком половины просто длиннее.
    /// </summary>
    [DefaultExecutionOrder(31)] // после хозяина окна
    public sealed class CutScreen : MonoBehaviour
    {
        public const float Angle = 9f;                        // под этим углом разрублено всё, градусы
        private const float Seam = 45f;                       // насколько выше середины проходит разрез
        private const float Near = 0.14f;                     // на столько за это время приближается кадр: иначе у края экрана видно, где он кончился
        private const float ShutTime = 0.13f;                 // за столько половины захлопываются
        private const float Frame = 0.034f;                   // длиннее этого шаг не бывает: первый кадр окна тяжёлый, и без предела он съел бы начало
        private const float Edge = 23f;                       // толщина красной кромки
        private static readonly Vector2 Along = Way(Angle);
        private static readonly Vector2 Calm = new Vector2(6.85f, 11.6f); // спокойный кусок айдла, через стык круга: в остальном она вскидывает револьвер и клинок ложится на кнопки

        /// <summary>Всё, чем отличаются два разреза. Места в точках от середины экрана, у героини это левый верхний угол картинки.</summary>
        private sealed class Plan
        {
            public Vector2 Through, First, Second;            // через что проходит разрез и куда уходят половины: та, что выше или левее, и другая
            public float Angle;
            public Vector2 HeroHome, HeroSize, HeroHide, WordHome;
            public float WordSize;
            public HeroStage.View View;
            public Vector2 Face;                              // где на экране её лицо
        }

        private static readonly Plan[] Plans =
        {
            new Plan
            {
                Through = new Vector2(0f, Seam), Angle = Angle, First = new Vector2(-113f, 266f), Second = new Vector2(113f, -266f),
                HeroHome = new Vector2(-1092f, 540f), HeroSize = new Vector2(1280f, 1280f), HeroHide = new Vector2(-90f, -980f), WordHome = new Vector2(-893f, -494f), WordSize = 140f,
                View = new HeroStage.View { Pose = "Idle", Span = Calm, Mood = "карточки", Entry = "влетела", Turn = 25f, Tall = 0.905f, Middle = new Vector2(-0.039f, 1.345f), Neck = new Vector2(-0.8f, 0.12f) },
                Face = new Vector2(-430f, 210f),
            },
            new Plan
            {
                Through = new Vector2(-360f, 0f), Angle = Angle + 90f, First = new Vector2(-60f, -20f), Second = new Vector2(1720f, 180f),
                HeroHome = new Vector2(-878f, 540f), HeroSize = new Vector2(1300f, 1080f), HeroHide = new Vector2(1250f, 0f), WordHome = new Vector2(-898f, -486f), WordSize = 122f,
                View = new HeroStage.View { Pose = "Idle", Span = Calm, Mood = "пауза", Turn = 25f, Tall = 1.2f, Middle = new Vector2(-0.045f, 1.25f), Neck = new Vector2(-0.6f, 0.12f) },
                Face = new Vector2(-215f, 285f),
            },
        };

        private sealed class Stroke
        {
            public UiShape Shape;
            public float Clock, Time;
        }

        private sealed class Petal
        {
            public UiShape Shape;
            public Vector2 From, Way;
            public float Clock, Time, Turn, Spin, Size;
        }

        private static readonly Vector2[] Leaf =
        {
            new Vector2(1f, 30f), new Vector2(7f, 32f), new Vector2(15f, 33f), new Vector2(24f, 27f), new Vector2(28f, 16f), new Vector2(27f, 3f), new Vector2(22f, -10f), new Vector2(14f, -22f), new Vector2(5f, -31f),
            new Vector2(-1f, -34f), new Vector2(-7f, -31f), new Vector2(-16f, -21f), new Vector2(-24f, -8f), new Vector2(-28f, 5f), new Vector2(-28f, 17f), new Vector2(-22f, 28f), new Vector2(-12f, 32f), new Vector2(-4f, 31f),
        };

        private readonly List<Canvas> hidden = new List<Canvas>();
        private readonly List<Stroke> strokes = new List<Stroke>();
        private readonly List<Petal> petals = new List<Petal>();
        private Canvas canvas;
        private RectTransform stage, over, heroBox, wordBox;
        private UiShape top, bottom, lip, paper;          // top — та половина, на которой кромка: верхняя или левая
        private RawImage hero;
        private HeroStage heroine;
        private Plan plan;
        private TextMeshProUGUI word;
        private RenderTexture shot;
        private Material look;
        private Coroutine freezing;
        private bool shutting, lit;                       // закрывается; героиня сейчас стоит у этого окна, а не у соседнего
        private int waited;
        private static Camera blank;                      // рисует пустоту в углу под окном: совсем без камер редактор пишет поверх экрана, что их нет
        private Camera asleep;                            // игровая камера, пока не рисует. Camera.main в это время null
        private float clock, shake, shakeTime;
        private float apart, dark, rise, slide;           // где сейчас: половины, цвет кадра, героиня, слово
        private Vector4 left;                             // и где они были, когда начали закрывать

        /// <summary>Полоса бумаги вдоль разреза, 2520 × 560, левый верхний угол это начало. Сюда хозяин кладёт карточки.</summary>
        public RectTransform Row { get; private set; }
        /// <summary>То же место, но поверх: для обломков.</summary>
        public RectTransform Debris { get; private set; }
        /// <summary>Вся сцена, 1920 × 1080 от середины: на бумаге под героиней и поверх всего.</summary>
        public RectTransform Under { get; private set; }
        /// <summary>В разрезе сверху вниз: поверх застывшего кадра, но за героиней.</summary>
        public RectTransform Behind { get; private set; }
        public RectTransform Front { get; private set; }
        /// <summary>Насколько окно раскрыто: от 0 до 1, на закрытии обратно. По нему хозяин убирает своё.</summary>
        public float Shown => slide;
        /// <summary>Кадр снят, окно на экране.</summary>
        public bool IsReady { get; private set; }
        /// <summary>Половины захлопнулись, можно пускать игру.</summary>
        public bool IsShut { get; private set; }
        /// <summary>Сколько прошло с открытия, а при закрытии с его начала.</summary>
        public float Clock => clock;
        /// <summary>Для замеров: нет — игра под окном рисуется, как до 25 декабря.</summary>
        public static bool Rests { get; set; } = true;
        /// <summary>Игра под окном сейчас не рисуется.</summary>
        public bool IsResting => asleep != null;
        /// <summary>Шаг времени окна в этом кадре.</summary>
        public static float Step => Mathf.Min(Time.unscaledDeltaTime, Frame);

        /// <summary>Сцена остаётся включённой, чтобы хозяин собрал на ней своё: TextMeshPro просыпается только на включённой. Потом позвать Hide.</summary>
        public static CutScreen Make(string title, Transform parent, CutWay way = CutWay.Across)
        {
            var cut = UiKit.Box(title, parent).gameObject.AddComponent<CutScreen>();
            cut.plan = Plans[(int)way];
            UiKit.Stretch((RectTransform)cut.transform);
            cut.Build();
            return cut;
        }

        private void Build()
        {
            canvas = GetComponentInParent<Canvas>(true).rootCanvas;
            var shader = Resources.Load<Shader>("CutScreen");
            if (shader != null) look = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            else Debug.LogWarning("[Cut] Нет шейдера Assets/Combat/Resources/CutScreen.shader");

            stage = Centred("Сцена", transform);
            paper = UiShape.Make("Бумага", stage, UiPalette.Cream);
            Under = Centred("Под героиней", stage);
            bool down = plan == Plans[(int)CutWay.Down];
            top = Half("Половина с кромкой");
            lip = UiShape.Make("Кромка", top.transform, UiPalette.Red);
            lip.rectTransform.anchoredPosition = plan.Through + Side(plan.Angle) * (Edge * 0.5f);
            lip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, plan.Angle);
            if (down)
            {
                bottom = Half("Вторая половина"); // улетает раньше, чем героиня встаёт на место, и её не закрывает
                Title();
                Behind = Centred("За героиней", stage);
            }

            heroBox = Centred("Героиня", stage);
            heroBox.pivot = Vector2.up;
            heroBox.sizeDelta = plan.HeroSize;
            hero = heroBox.gameObject.AddComponent<RawImage>();
            heroine = HeroStage.Get();
            if (heroine != null)
            {
                heroine.Hang(hero);
                float dot = Screen.height / 1080f; // то же, что насчитают холст и Fit
                heroine.Warm(plan.View, plan.HeroSize * (dot * Mathf.Min(1f, Screen.width / dot / 1920f)));
            }
            else hero.enabled = false;

            if (!down)
            {
                bottom = Half("Вторая половина"); // героиня встаёт из-за неё
                Title();
            }

            Row = Band("Ряд");
            Front = Centred("Поверх героини", stage);
            Debris = Band("Обломки");
            over = Centred("Поверх", transform); // не в сцене: последний взмах догорает, когда окна уже нет
        }

        private void Title()
        {
            word = UiKit.Text(stage, plan.WordSize, UiPalette.Cream, TextAlignmentOptions.BaselineLeft, true);
            wordBox = word.rectTransform;
            wordBox.pivot = new Vector2(0f, 0.5f);
            wordBox.sizeDelta = new Vector2(1600f, 0f);
            wordBox.localRotation = Quaternion.Euler(0f, 0f, Angle);
        }

        private static Vector2 Way(float angle) => new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));

        /// <summary>В какую сторону от разреза лежит половина с кромкой.</summary>
        private static Vector2 Side(float angle) => new Vector2(-Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad));

        private static RectTransform Centred(string title, Transform parent)
        {
            RectTransform box = UiKit.Box(title, parent);
            box.anchorMin = box.anchorMax = box.pivot = Vector2.one * 0.5f;
            box.sizeDelta = new Vector2(1920f, 1080f);
            return box;
        }

        private RectTransform Band(string title)
        {
            RectTransform band = Centred(title, stage);
            band.sizeDelta = new Vector2(2520f, 560f);
            band.anchoredPosition = new Vector2(0f, Seam);
            band.localRotation = Quaternion.Euler(0f, 0f, Angle);
            return band;
        }

        private UiShape Half(string title)
        {
            UiShape half = UiShape.Make(title, stage, Color.white);
            if (look != null) half.material = look;
            else half.color = UiPalette.Black;
            return half;
        }

        private void OnDisable() => Hide();

        private void OnDestroy()
        {
            if (shot != null) shot.Release();
            Destroy(shot);
            Destroy(look);
        }

        // ───────── Открыть и закрыть ─────────

        /// <summary>Снимает кадр без интерфейса и разрубает его. Окно появляется в следующем кадре.</summary>
        public void Open(string title)
        {
            Hide();
            Say(title);
            foreach (Canvas other in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!other.enabled || !other.isRootCanvas || other == canvas || other.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                other.enabled = false;
                hidden.Add(other);
            }
            foreach (Stroke stroke in strokes) stroke.Shape.enabled = false; // прошлые взмахи и лепестки на снимок не нужны
            foreach (Petal petal in petals) petal.Shape.enabled = false;
            waited = 0;
            freezing = StartCoroutine(Freeze());
        }

        public void Say(string title) => word.text = title;

        /// <summary>Захлопывает с того места, где застали.</summary>
        public void Shut()
        {
            if (shutting) return;
            left = new Vector4(apart, dark, rise, slide);
            Wake(); // к концу захлопывания сглаживание и достройка кадра успевают собраться заново
            shutting = true;
            clock = 0f;
        }

        /// <summary>Убирает сразу.</summary>
        public void Hide()
        {
            if (freezing != null) StopCoroutine(freezing);
            freezing = null;
            Wake();
            foreach (Canvas other in hidden)
                if (other != null) other.enabled = true;
            hidden.Clear();
            IsReady = IsShut = shutting = false;
            clock = apart = dark = rise = slide = shakeTime = 0f;
            if (stage != null) stage.gameObject.SetActive(false);
            if (heroine != null && lit) heroine.Live(false);
            lit = false;
        }

        private IEnumerator Freeze()
        {
            yield return new WaitForEndOfFrame();
            int wide = Screen.width, tall = Screen.height;
            if (shot == null || shot.width != wide || shot.height != tall)
            {
                if (shot != null) shot.Release();
                Destroy(shot);
                shot = new RenderTexture(wide, tall, 0) { name = "Застывший кадр", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            }
            ScreenCapture.CaptureScreenshotIntoRenderTexture(shot);
            Begin();
            Rest();
        }

        /// <summary>Снимок есть, под окном игру больше не видно: рисовать её незачем, а это самая дорогая часть кадра.</summary>
        private void Rest()
        {
            if (!Rests || asleep != null || (asleep = Camera.main) == null) return;
            asleep.enabled = false;
            if (blank == null)
            {
                blank = new GameObject("Пусто под окном").AddComponent<Camera>();
                blank.cullingMask = 0;
                blank.clearFlags = CameraClearFlags.SolidColor;
                blank.backgroundColor = Color.black;
                blank.rect = new Rect(0f, 0f, 0.01f, 0.01f);
                blank.allowHDR = blank.allowMSAA = blank.useOcclusionCulling = false;
                UniversalAdditionalCameraData own = blank.GetUniversalAdditionalCameraData();
                own.renderPostProcessing = own.renderShadows = false;
                own.volumeLayerMask = 0;
            }
            HdFeature.Blank = blank;
            blank.enabled = true;
        }

        private void Wake()
        {
            if (asleep != null) asleep.enabled = true;
            asleep = null;
            if (blank != null) blank.enabled = false;
        }

        private void Begin()
        {
            freezing = null;
            foreach (Canvas other in hidden)
                if (other != null) other.enabled = true;
            hidden.Clear();
            Fit();
            stage.gameObject.SetActive(true);
            IsReady = true;
            clock = 0f;
            if (heroine != null)
            {
                lit = true;
                heroine.Show(plan.View, plan.HeroSize * (canvas.scaleFactor * stage.localScale.x));
                hero.texture = heroine.Picture;
            }
            Pose();
            Slash(plan.Through, 2300f, plan.Angle, 0.06f, 10f);
        }

        /// <summary>Раскладывает под нынешний размер экрана.</summary>
        private void Fit()
        {
            Rect screen = ((RectTransform)canvas.transform).rect;
            float scale = Mathf.Min(1f, screen.width / 1920f);
            stage.localScale = over.localScale = Vector3.one * scale;
            float wide = screen.width / scale, tall = screen.height / scale, far = new Vector2(wide, tall).magnitude * 0.5f + 640f;
            var place = new Rect(-wide * 0.5f, -tall * 0.5f, wide, tall);
            paper.rectTransform.sizeDelta = new Vector2(wide + 40f, tall + 40f);
            Vector2 along = Way(plan.Angle) * far, aside = Side(plan.Angle) * far * 1.2f;
            top.Outline(plan.Through - along, plan.Through + along, plan.Through + along + aside, plan.Through - along + aside);
            bottom.Outline(plan.Through - along, plan.Through + along, plan.Through + along - aside, plan.Through - along - aside);
            top.Show(shot, place);
            bottom.Show(shot, place);
            lip.rectTransform.sizeDelta = new Vector2(far * 2.1f, Edge);
            if (look != null) look.SetFloat("_Flip", SystemInfo.graphicsUVStartsAtTop ? 1f : 0f);
        }

        // ───────── Движение ─────────

        private void LateUpdate()
        {
            float dt = Step;
            Fly(dt);
            if (freezing != null && ++waited > 4) // кадр не дорисовывают, например окно Game спрятано: обойдёмся без снимка
            {
                StopCoroutine(freezing);
                Begin();
            }
            if (!IsReady || IsShut) return;
            clock += dt;
            shakeTime -= dt;
            Pose();
            Glance();
            if (!shutting || clock < ShutTime) return;
            IsShut = true;
            Slash(plan.Through, 2300f, plan.Angle, 0.05f, 7f);
        }

        private void Pose()
        {
            if (shutting)
            {
                float quick = 1f - UiKit.In(UiKit.Part(clock, 0f, 0.11f));
                apart = left.x * (1f - UiKit.In(UiKit.Part(clock, 0f, ShutTime)));
                dark = left.y * (1f - UiKit.Part(clock, 0f, ShutTime));
                rise = left.z * quick;
                slide = left.w * quick;
            }
            else
            {
                apart = UiKit.Out(UiKit.Part(clock, 0.05f, 0.24f));
                dark = UiKit.Part(clock, 0.02f, 0.12f);
                rise = UiKit.Pop(UiKit.Part(clock, 0.09f, 0.26f));
                slide = UiKit.Out(UiKit.Part(clock, 0.13f, 0.22f));
            }

            // Тряска: два коротких рывка и на место.
            float jolt = shakeTime > 0f ? shake * Mathf.Sin(shakeTime * 75f) * (shakeTime / 0.11f) : 0f;
            stage.anchoredPosition = new Vector2(jolt, jolt * 0.8f);
            top.rectTransform.anchoredPosition = plan.First * apart;
            bottom.rectTransform.anchoredPosition = plan.Second * apart;
            lip.enabled = apart > 0.001f;
            heroBox.anchoredPosition = plan.HeroHome + plan.HeroHide * (1f - rise);
            wordBox.anchoredPosition = plan.WordHome - Along * (1150f * (1f - slide));
            if (look == null) return;
            look.SetFloat("_Dark", dark);
            look.SetFloat("_Zoom", 1f + Near * apart);
        }

        /// <summary>Героиня поглядывает на мышь.</summary>
        private void Glance()
        {
            if (heroine == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, Input.mousePosition, null, out Vector2 at)) return;
            Vector2 way = (at - plan.Face) / 700f;
            heroine.LookAt(new Vector2(way.x, way.y * 0.8f));
        }

        /// <summary>Настроение героини, пока ничего не происходит. Имена сцен в HeroMoods.txt.</summary>
        public void Mood(string scene)
        {
            if (heroine != null && lit) heroine.Mood(scene);
        }

        /// <summary>Ответ героини на то, что случилось: доиграет и вернётся к настроению.</summary>
        public void Play(string scene)
        {
            if (heroine != null && lit) heroine.Play(scene);
        }

        /// <summary>Рывок экрана от удара. Героиня в этот миг рубит.</summary>
        public void Shake(float strength)
        {
            if (heroine != null && lit)
            {
                heroine.Play("взяла");
            }
            shake = strength;
            shakeTime = 0.11f;
        }

        // ───────── Взмахи и лепестки ─────────

        /// <summary>Светлая линия: пролетает за time и за столько же истончается. at от середины экрана, angle против часовой.</summary>
        public void Slash(Vector2 at, float length, float angle, float time, float thick)
        {
            Stroke stroke = strokes.Find(s => !s.Shape.enabled);
            if (stroke == null)
            {
                stroke = new Stroke { Shape = UiShape.Make("Взмах", over, UiPalette.Cream) };
                stroke.Shape.rectTransform.pivot = new Vector2(0f, 0.5f);
                strokes.Add(stroke);
            }
            RectTransform box = stroke.Shape.rectTransform;
            box.sizeDelta = new Vector2(length, thick);
            box.localRotation = Quaternion.Euler(0f, 0f, angle);
            box.anchoredPosition = at - (Vector2)(box.localRotation * Vector3.right) * (length * 0.5f);
            box.localScale = new Vector3(0f, 1f, 1f);
            stroke.Clock = 0f;
            stroke.Time = time;
            stroke.Shape.enabled = true;
        }

        /// <summary>Горсть лепестков камелии, как слетают с неё в бою.</summary>
        public void Scatter(Vector2 at, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Petal petal = petals.Find(p => !p.Shape.enabled);
                if (petal == null)
                {
                    petal = new Petal { Shape = UiShape.Make("Лепесток", over, UiPalette.Red) };
                    petal.Shape.Outline(Leaf);
                    petals.Add(petal);
                }
                float angle = Random.value * Mathf.PI * 2f, far = Random.Range(160f, 580f);
                petal.From = at;
                petal.Way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.7f) * far;
                petal.Turn = angle * Mathf.Rad2Deg;
                petal.Spin = petal.Turn * 2f;
                petal.Clock = 0f;
                petal.Time = Random.Range(0.7f, 1.05f);
                petal.Size = Random.Range(0.42f, 1.15f);
                petal.Shape.color = Random.value < 0.35f ? UiPalette.Cream : UiPalette.Red;
                petal.Shape.enabled = true;
            }
        }

        private void Fly(float dt)
        {
            foreach (Stroke stroke in strokes)
            {
                if (!stroke.Shape.enabled) continue;
                stroke.Clock += dt;
                float u = stroke.Clock / stroke.Time;
                stroke.Shape.rectTransform.localScale = new Vector3(Mathf.Clamp01(u), Mathf.Clamp01(2f - u), 1f);
                if (u >= 2f) stroke.Shape.enabled = false;
            }
            foreach (Petal petal in petals)
            {
                if (!petal.Shape.enabled) continue;
                petal.Clock += dt;
                float u = petal.Clock / petal.Time, fall = Mathf.Max(u - 0.3f, 0f);
                RectTransform box = petal.Shape.rectTransform;
                box.anchoredPosition = petal.From + petal.Way * (1.2f * UiKit.Out(Mathf.Clamp01(u))) + Vector2.down * (860f * fall * fall);
                box.localRotation = Quaternion.Euler(0f, 0f, petal.Turn + petal.Spin * u);
                box.localScale = new Vector3(0.8f * Mathf.Cos(petal.Turn + 9f * u), 1.25f, 1f) * petal.Size; // кувыркается, поэтому то плоский, то ребром
                petal.Shape.color = UiPalette.Clear(petal.Shape.color, 1f - UiKit.Part(u, 0.6f, 0.4f));
                if (u >= 1f) petal.Shape.enabled = false;
            }
        }

        /// <summary>Место на сцене по точке в мире: у накладки это пиксели экрана.</summary>
        public Vector2 Where(Vector3 world) => over.InverseTransformPoint(world);
    }
}
