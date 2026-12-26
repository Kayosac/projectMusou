using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Musou
{
    /// <summary>
    /// Лист карточки эффекта: материал по редкости (сатин, фольга, чёрный лак), рисунок, который освещает сам эффект, и свечение. Рисует CardPaint.shader, здесь его часы, свет и разряды.
    /// Живёт только выбранная карточка, остальные замерли, но блик по ним ходит вслед за мышью. Время настоящее: игровое в окне стоит.
    /// Рисунок это слои из Resources/Cards. Нет слоёв — вместо рисунка большой знак эффекта.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CardPaint : MaskableGraphic
    {
        private const float Wide = 470f;                                      // ширина карточки в точках шейдера
        private const float PadLeft = 70f, PadDown = 50f, PadRight = 70f, PadUp = 60f; // рисунок и ореол вылезают за край
        private const int Most = 56;                                          // отрезков у разряда, столько же в шейдере
        private const float Storm = 2.4f, Thorns = 4f, Blast = 3.4f, Fuse = 4.6f, Salvo = 3.8f, Swing = 3f; // разряд бьёт сериями; шипы раз в 4 с, как в бою; дальше взрыв, трупы, залп и взмах призраков

        private static readonly int
            LayerAId = Shader.PropertyToID("_LayerA"), LayerBId = Shader.PropertyToID("_LayerB"), LayerCId = Shader.PropertyToID("_LayerC"), SignsId = Shader.PropertyToID("_Signs"),
            ClockId = Shader.PropertyToID("_Clock"), OnId = Shader.PropertyToID("_On"), HighId = Shader.PropertyToID("_High"), FlashId = Shader.PropertyToID("_Flash"), PulseId = Shader.PropertyToID("_Pulse"),
            KindId = Shader.PropertyToID("_Kind"), SegsId = Shader.PropertyToID("_Segs"), TearsId = Shader.PropertyToID("_Tears"), HandId = Shader.PropertyToID("_Hand"), CellId = Shader.PropertyToID("_Cell"),
            SliceId = Shader.PropertyToID("_Slice"), BaseId = Shader.PropertyToID("_Base"), ToneId = Shader.PropertyToID("_Tone"), SegId = Shader.PropertyToID("_Seg"), WideId = Shader.PropertyToID("_Wide"),
            LampId = Shader.PropertyToID("_Lamp"), TearId = Shader.PropertyToID("_Tear");

        private enum Look { Plain, Lightning, Ice, Spikes, Fire, Bomb, Mines, Vortex, Riot, Ball, Volley, Stars, Echo }

        private static readonly string[] Keywords = { "FX_PLAIN", "FX_LIGHTNING", "FX_ICE", "FX_SPIKES", "FX_FIRE", "FX_BOMB", "FX_MINES", "FX_VORTEX", "FX_RIOT", "FX_BALL", "FX_VOLLEY", "FX_STARS", "FX_ECHO" };
        private static readonly string[] Drawn = { null, "Lightning", "Ice", "Spikes", "Fire", "Bomb", "Mines", "Vortex", "Riot", "Ball", "Volley", "Stars", "Echo" };

        /// <summary>Имя карточки в том же порядке, что и Look.</summary>
        private static readonly string[] Named = { null, "Молния", "Лёд", "Шипы", "Огонь", "Бомба", "Минирование", "Воронка", "Мятеж", "Ядро", "Канонада", "Сюрикены", "Эхо" };

        /// <summary>В каком порядке знаки лежат на листе Resources/Cards/Signs: по четыре в ряд, сверху вниз.</summary>
        private const string Signs = "雷氷炎爆渦乱刃砲棘影屍椿";

        private static readonly Dictionary<string, Texture2D> layers = new Dictionary<string, Texture2D>();

        // Разряд: сквозь кого идёт, насколько глубоко (больше 0,55 — за спинами) и какой толщины.
        private static readonly Vector2[] way = { new Vector2(526f, 336f), new Vector2(466f, 251f), new Vector2(366f, 170f), new Vector2(291f, 152f), new Vector2(213f, 193f), new Vector2(133f, 138f), new Vector2(52f, 112f), new Vector2(-57f, 99f) };
        private static readonly float[] deep = { 0.1f, 0.6f, 0.6f, 0.2f, 0.2f, 0.1f, 0.1f }, thick = { 7.5f, 6.2f, 5f, 5.4f, 4.8f, 4.4f, 3.6f };
        private static readonly Vector4[] tears = { new Vector4(526f, 336f, 470f, 252f), new Vector4(470f, 252f, 436f, 262f), new Vector4(436f, 262f, 392f, 214f), new Vector4(-66f, 92f, -8f, 141f), new Vector4(-8f, 141f, 30f, 126f), new Vector4(30f, 126f, 82f, 158f), Vector4.zero, Vector4.zero };

        private static readonly float[] swells = { 0.25f, 0.95f, 1.5f, 1.92f, 2.22f };

        private readonly Vector4[] segs = new Vector4[Most], wides = new Vector4[Most], lamps = new Vector4[5];
        private readonly Vector2[] bend = new Vector2[5];
        private Material paint;
        private Look look;
        private int count;
        private uint dice;
        private float clock, hit, grown;
        private Vector2 hand;
        private bool aimed;

        private static Vector2 pointer;
        private static float moved = -100f;

        /// <summary>Куда смотрит мышь. Когда она лежит, свет бродит сам.</summary>
        public static void Aim(Vector2 screen)
        {
            if ((screen - pointer).sqrMagnitude > 1f) moved = Time.unscaledTime;
            pointer = screen;
        }

        /// <summary>Подгружает рисунки и готовит шейдеры заранее, чтобы окно открылось без рывка. Звать при загрузке сцены.</summary>
        public static void Warm()
        {
            Layer("Signs");
            foreach (string name in Drawn)
                if (name != null)
                    foreach (string part in new[] { "_A", "_B", "_C" }) Layer(name + part);
#if UNITY_EDITOR
            // Редактор собирает варианты шейдера при первом показе, и карточка успевает мигнуть голубым. Собираем заранее; готовые берутся из кэша.
            foreach (string key in Keywords)
            {
                var trial = new Material(Resources.Load<Shader>("CardPaint"));
                foreach (string other in Keywords)
                    if (other != key) trial.DisableKeyword(other);
                trial.EnableKeyword(key);
                UnityEditor.ShaderUtil.CompilePass(trial, 0, true);
                Destroy(trial);
            }
#endif
            Rehearse();
        }

        /// <summary>
        /// Каждый вид карточки рисуется один раз за краем экрана: видеокарта собирает его при первом показе, это до 70 мс на вид, и рывок пришёлся бы на открытие окна.
        /// Холст свой и ниже всех, чтобы его не погасили ни база, ни окна.
        /// </summary>
        private static void Rehearse()
        {
            var canvas = new GameObject("Проба карточек").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -100;
            CardPaint last = null;
            for (int i = 0; i < Named.Length; i++)
            {
                last = Make("Проба", canvas.transform);
                last.rectTransform.anchorMin = last.rectTransform.anchorMax = Vector2.zero;
                last.rectTransform.sizeDelta = new Vector2(47f, 66f);
                last.rectTransform.anchoredPosition = new Vector2(-400f, 0f);
                last.Dress(Named[i] ?? "", 0);
            }
            last.StartCoroutine(last.Leave(canvas.gameObject));
        }

        private System.Collections.IEnumerator Leave(GameObject stand)
        {
            for (int i = 0; i < 3; i++) yield return null;
            Destroy(stand);
        }

        private static Texture2D Layer(string name)
        {
            if (!layers.TryGetValue(name, out Texture2D layer)) layers[name] = layer = Resources.Load<Texture2D>("Cards/" + name);
            return layer;
        }

        public static CardPaint Make(string title, Transform parent)
        {
            var made = new GameObject(title, typeof(RectTransform)).AddComponent<CardPaint>();
            made.rectTransform.SetParent(parent, false);
            made.raycastTarget = false;
            made.maskable = false; // разруб режет сам шейдер: рисунок шире листа, и маска половины срезала бы его по краю
            UiKit.Stretch(made.rectTransform);
            return made;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (paint != null) Destroy(paint);
        }

        public void Dress(string name, int kind)
        {
            if (paint == null) material = paint = new Material(Resources.Load<Shader>("CardPaint")) { hideFlags = HideFlags.HideAndDontSave };
            EffectTone tone = EffectTone.Of(name);
            look = (Look)Mathf.Max(System.Array.IndexOf(Named, name), 0);
            string drawn = Drawn[(int)look];
            if (drawn != null && Layer(drawn + "_A") == null) look = Look.Plain;
            for (int i = 0; i < Keywords.Length; i++)
                if (i == (int)look) paint.EnableKeyword(Keywords[i]);
                else paint.DisableKeyword(Keywords[i]);
            if (look != Look.Plain)
            {
                paint.SetTexture(LayerAId, Layer(drawn + "_A"));
                paint.SetTexture(LayerBId, Layer(drawn + "_B"));
                Texture2D own = Layer(drawn + "_C");
                if (own != null) paint.SetTexture(LayerCId, own);
            }
            paint.SetTexture(SignsId, Layer("Signs"));
            string sign = BuildSheet.SignOf(name == "Канонада" ? "Ядро" : name);
            int cell = Mathf.Max(sign.Length > 0 ? Signs.IndexOf(sign, System.StringComparison.Ordinal) : 0, 0);
            paint.SetVector(CellId, new Vector4(cell % 4 / 4f, 1f - (cell / 4 + 1) / 3f, 1f / 4f, 1f / 3f));
            paint.SetFloat(KindId, kind);
            paint.SetVectorArray(BaseId, tone.Paper);
            paint.SetVectorArray(ToneId, tone.Ink);
            paint.SetVectorArray(TearId, tears);
            paint.SetFloat(TearsId, 6f);
            paint.SetVector(SliceId, Vector4.zero);
            clock = 20f + 7f * cell;
            hit = 9f;
            aimed = false;
            Tick(0f, 0f);
        }

        /// <summary>Эффект срабатывает прямо сейчас: карточку взяли.</summary>
        public void Strike() => hit = look == Look.Mines ? 2.46f : look == Look.Echo ? 0.66f : 0f; // у трупов и призраков начало долгое, а взятую карточку видно полсекунды

        /// <summary>Оставить одну половину: 0 верхняя, 1 нижняя, иначе вся. Доли листа вниз от верха, слева и справа.</summary>
        public void Slice(int half, float left = 0f, float right = 0f)
        {
            if (paint == null) return;
            float high = High;
            Vector2 a = new Vector2(0f, high * (1f - left)), b = new Vector2(Wide, high * (1f - right)), along = (b - a).normalized;
            Vector2 up = new Vector2(-along.y, along.x) * (half == 0 ? 1f : -1f);
            paint.SetVector(SliceId, half < 0 ? Vector4.zero : new Vector4(up.x, up.y, Vector2.Dot(up, a), 1f));
        }

        private float High
        {
            get
            {
                Rect box = rectTransform.rect;
                return box.width > 1f ? box.height * Wide / box.width : 660f;
            }
        }

        public void Tick(float dt, float on)
        {
            if (paint == null) return;
            if (on > 0.5f && grown <= 0.5f) hit = 0f; // выросла — и сразу удар
            grown = on;
            bool live = on > 0.5f;
            if (live)
            {
                clock += dt;
                hit += dt;
            }
            float high = High;
            Follow(dt, high);

            float flash = 0f, pulse = 9f;
            count = 0;
            switch (look)
            {
                case Look.Lightning:
                    flash = Discharge(live);
                    lamps[4] = new Vector4(hand.x, hand.y, 170f, 0.42f);
                    break;
                case Look.Ice:
                    flash = live ? Mathf.Exp(-hit * 2.2f) : 0f;
                    lamps[0] = new Vector4(-40f, 350f, 200f, 1.35f);
                    lamps[1] = new Vector4(hand.x, hand.y, 180f, 0.75f);
                    lamps[2] = new Vector4(250f, 150f, -140f, 0.8f);
                    lamps[3] = new Vector4(560f, 240f, 90f, 0.75f);
                    lamps[4] = Vector4.zero;
                    break;
                case Look.Spikes:
                    pulse = live ? hit % Thorns : 9f;
                    flash = live ? Mathf.Exp(-pulse * 2.6f) : 0f;
                    lamps[0] = new Vector4(70f, 380f, 220f, 2.1f);
                    lamps[1] = new Vector4(hand.x, hand.y, 170f, 0.7f);
                    lamps[2] = new Vector4(250f, 0f, 90f, 0.8f + 0.8f * flash);
                    lamps[3] = new Vector4(560f, 250f, 80f, 1.15f);
                    lamps[4] = new Vector4(-80f, 200f, 80f, 1f);
                    break;
                case Look.Fire:
                    float lick = 1f + 0.1f * Mathf.Sin(clock * 9f) * Mathf.Sin(clock * 5.3f);
                    pulse = live ? hit : 9f;
                    flash = live ? Mathf.Exp(-hit * 2.2f) : 0f;
                    lamps[0] = new Vector4(-30f, 70f, 70f, 1.15f * lick);
                    lamps[1] = new Vector4(500f, 60f, 70f, 1.15f * lick);
                    lamps[2] = new Vector4(235f, -50f, 60f, lick);
                    lamps[3] = new Vector4(hand.x, hand.y, 170f, 0.35f);
                    lamps[4] = new Vector4(235f, 330f, 30f, 0.7f);
                    break;
                case Look.Bomb:
                    pulse = live ? hit % Blast : 9f;
                    flash = live ? Mathf.Exp(-pulse * 3.2f) * Again(Blast) : 0.15f;
                    lamps[0] = new Vector4(239f, 175f, -46f, 2.5f * (0.8f + 0.7f * flash));
                    lamps[1] = new Vector4(hand.x, hand.y, 180f, 0.45f);
                    lamps[2] = new Vector4(239f, 175f, 40f, 0.7f);
                    lamps[3] = lamps[4] = Vector4.zero;
                    break;
                case Look.Mines:
                    pulse = live ? hit % Fuse : 9f;
                    float swell = live ? Swell(pulse) : 0.55f, one = live ? After(pulse - 2.5f) : 0f, two = live ? After(pulse - 2.82f) : 0f;
                    flash = 0.35f * Mathf.Max(one, two);
                    lamps[0] = new Vector4(172f, 74f, 40f, 0.55f + 0.75f * swell);
                    lamps[1] = new Vector4(128f, 112f, 34f, 0.35f + 0.35f * swell + 2f * one);
                    lamps[2] = new Vector4(392f, 150f, 34f, 0.35f + 0.35f * swell + 2f * two);
                    lamps[3] = new Vector4(hand.x, hand.y, 180f, 0.42f);
                    lamps[4] = new Vector4(235f, 340f, 60f, 0.3f);
                    break;
                case Look.Vortex:
                    flash = live ? Mathf.Exp(-hit * 2.4f) : 0f;
                    lamps[0] = new Vector4(235f, 34f, 30f, 1.25f + 0.5f * flash);
                    lamps[1] = new Vector4(235f, 300f, 24f, 1.2f);
                    lamps[2] = new Vector4(235f, 170f, 60f, 0.6f);
                    lamps[3] = new Vector4(hand.x, hand.y, 180f, 0.45f);
                    lamps[4] = Vector4.zero;
                    break;
                case Look.Riot:
                    float turn = Mathf.Repeat(clock * 0.85f, 1f), second = (turn - 0.22f) / 0.06f;
                    float heart = live ? Mathf.Exp(-turn * 5f) + 0.6f * Mathf.Exp(-second * second) : 0.45f;
                    flash = live ? Mathf.Exp(-hit * 2.4f) : 0f;
                    lamps[0] = new Vector4(60f, 200f, 60f, 0.85f + 0.45f * heart);
                    lamps[1] = new Vector4(440f, 175f, 60f, 0.8f + 0.4f * heart);
                    lamps[2] = new Vector4(235f, 340f, -50f, 0.9f);
                    lamps[3] = new Vector4(hand.x, hand.y, 180f, 0.5f);
                    lamps[4] = new Vector4(235f, -30f, 60f, 0.45f);
                    break;
                case Look.Ball:
                    flash = live ? Mathf.Exp(-hit * 2.4f) : 0f;
                    lamps[0] = new Vector4(430f, 230f, 70f, 1.15f + 0.5f * flash);
                    lamps[1] = new Vector4(170f, 118f, 50f, 0.9f);
                    lamps[2] = new Vector4(560f, 90f, 60f, 0.8f);
                    lamps[3] = new Vector4(hand.x, hand.y, 180f, 0.4f);
                    lamps[4] = Vector4.zero;
                    break;
                case Look.Volley:
                    pulse = live ? hit % Salvo : 9f;
                    flash = live ? Mathf.Exp(-pulse * 2.6f) * Again(Salvo) : 0f;
                    lamps[0] = new Vector4(240f, 210f, 30f, 1.5f + 0.8f * flash);
                    lamps[1] = new Vector4(70f, 130f, 90f, 0.75f);
                    lamps[2] = new Vector4(430f, 160f, 90f, 0.75f);
                    lamps[3] = new Vector4(hand.x, hand.y, 180f, 0.4f);
                    lamps[4] = Vector4.zero;
                    break;
                case Look.Stars:
                    pulse = live ? hit : 9f;
                    flash = live ? Mathf.Exp(-hit * 2.4f) : 0f;
                    lamps[0] = new Vector4(70f, 70f, 110f, 1f);
                    lamps[1] = new Vector4(430f, 170f, 100f, 1.1f);
                    lamps[2] = new Vector4(235f, 340f, 60f, 0.7f);
                    lamps[3] = new Vector4(hand.x, hand.y, 180f, 0.6f);
                    lamps[4] = Vector4.zero;
                    break;
                case Look.Echo:
                    pulse = live ? hit % Swing : 9f;
                    flash = live ? Mathf.Exp(-Mathf.Abs(pulse - 0.96f) * 5f) * Again(Swing) : 0f;
                    lamps[0] = new Vector4(430f, 200f, 70f, 1.3f);
                    lamps[1] = new Vector4(110f, 260f, 110f, 1.2f);
                    lamps[2] = new Vector4(235f, -30f, 80f, 0.5f);
                    lamps[3] = new Vector4(hand.x, hand.y, 180f, 0.55f);
                    lamps[4] = Vector4.zero;
                    break;
                default:
                    flash = live ? Mathf.Exp(-hit * 2.4f) : 0f;
                    break;
            }
            paint.SetFloat(ClockId, clock);
            paint.SetFloat(OnId, on);
            paint.SetFloat(HighId, high);
            paint.SetFloat(FlashId, flash);
            paint.SetFloat(PulseId, pulse);
            paint.SetVector(HandId, hand);
            paint.SetVectorArray(LampId, lamps);
            paint.SetFloat(SegsId, count);
            if (count > 0)
            {
                paint.SetVectorArray(SegId, segs);
                paint.SetVectorArray(WideId, wides);
            }
        }

        /// <summary>Первый удар светит в полную силу, повторы вполсилы: рядом с ними читают описание.</summary>
        private float Again(float every) => hit < every ? 1f : 0.45f;

        private static float After(float u) => u < 0f ? 0f : Mathf.Exp(-u * 3f);

        /// <summary>Как набухает заряд в трупе: удары всё чаще, на 2,5 с соседние трупы рвёт. Времена те же, что в Beat шейдера.</summary>
        private static float Swell(float u)
        {
            float most = 0f;
            foreach (float at in swells) most = Mathf.Max(most, Mathf.Exp(-(u - at) * (u - at) / 0.0169f));
            return most;
        }

        /// <summary>Свет идёт за мышью, а без неё сам бродит.</summary>
        private void Follow(float dt, float high)
        {
            float now = Time.unscaledTime;
            var want = new Vector2(235f + 250f * Mathf.Sin(now * 0.55f), high * 0.58f + 170f * Mathf.Cos(now * 0.41f));
            Rect box = rectTransform.rect;
            if (now - moved < 2.6f && box.width > 1f && RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, pointer, null, out Vector2 at))
                want = (at - box.min) * Wide / box.width;
            hand = aimed ? Vector2.Lerp(hand, want, 1f - Mathf.Exp(-7f * dt)) : want;
            aimed = true;
        }

        // ───────── Разряд ─────────

        private float Dice()
        {
            dice ^= dice << 13;
            dice ^= dice >> 17;
            dice ^= dice << 5;
            return dice / 4294967296f;
        }

        private static float Beat(float u) => u < 0f ? 0f : Mathf.Exp(-u * 3.4f) + 0.75f * Mathf.Exp(-Mathf.Abs(u - 0.17f) * 22f) + 0.55f * Mathf.Exp(-Mathf.Abs(u - 0.52f) * 16f);

        /// <summary>Ломаная от врага к врагу, новая 14 раз в секунду. Возвращает яркость вспышки.</summary>
        private float Discharge(bool live)
        {
            dice = (uint)((int)(clock * 14f) + 11) * 2654435761u | 1u;
            for (int i = 0; i < 4; i++) Dice();
            float after = hit % Storm;
            for (int i = 0; i < way.Length - 1; i++)
            {
                float power = live ? Mathf.Max(0.3f + 0.16f * Dice(), Mathf.Min(1f, Beat(after - i * 0.045f))) : 0.55f;
                bend[0] = way[i];
                bend[4] = way[i + 1];
                bend[2] = Kink(bend[0], bend[4], 0.62f);
                bend[1] = Kink(bend[0], bend[2], 0.62f);
                bend[3] = Kink(bend[2], bend[4], 0.62f);
                for (int j = 0; j < 4; j++)
                {
                    float fat = i == 0 ? Mathf.Min(1f, j * 0.48f) * 1.8f - 0.85f : i == way.Length - 2 ? Mathf.Min(1f, (3 - j) * 0.48f) * 1.8f - 0.85f : Mathf.Sin((j + 1) * 0.628f);
                    Put(bend[j], bend[j + 1], thick[i] * (0.55f + 0.75f * power) * (0.55f + 0.6f * fat) * (0.8f + 0.4f * Dice()), deep[i]);
                }
            }
            for (int i = 0; i < way.Length - 1; i++)
                for (int b = Dice() < 0.6f ? 2 : 1; b > 0; b--)
                {
                    Vector2 from = way[Mathf.Min(i + 1, way.Length - 2)];
                    float angle = Dice() * 6.283f, far = 45f + Dice() * 85f;
                    Vector2 to = from + new Vector2(Mathf.Cos(angle) * far * 1.2f, Mathf.Sin(angle) * far - 10f), mid = Kink(from, to, 0.9f);
                    float where = Dice() < 0.4f ? 0.6f : 0.1f;
                    Put(from, mid, 1.7f, where);
                    Put(mid, to, 0.98f, where);
                }
            lamps[0] = new Vector4(462f, 262f, 95f, 1.35f * Lamp(live, after));
            lamps[1] = new Vector4(312f, 190f, 20f, 1.05f * Lamp(live, after - 0.1f));
            lamps[2] = new Vector4(205f, 225f, 105f, 1.3f * Lamp(live, after - 0.15f));
            lamps[3] = new Vector4(60f, 150f, 95f, 1.15f * Lamp(live, after - 0.25f));
            return live ? Mathf.Min(1f, Beat(after)) : 0.35f;
        }

        private float Lamp(bool live, float after) => live ? 0.55f + 0.75f * Mathf.Min(1f, Beat(after)) + 0.12f * (Dice() - 0.5f) : 0.82f;

        private Vector2 Kink(Vector2 a, Vector2 b, float wild)
        {
            Vector2 d = b - a;
            float t = 0.35f + 0.3f * Dice(), side = (Dice() - 0.5f) * wild;
            return a + d * t + new Vector2(-d.y, d.x) * side;
        }

        private void Put(Vector2 a, Vector2 b, float wide, float where)
        {
            if (count >= Most) return;
            segs[count] = new Vector4(a.x, a.y, b.x, b.y);
            wides[count++] = new Vector4(wide, where, 0f, 0f);
        }

        // ───────── Сетка ─────────

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect box = rectTransform.rect;
            float one = box.width / Wide, high = High;
            if (one <= 0f) return;
            Color32 ink = color;
            Vector2 low = new Vector2(-PadLeft, -PadDown), top = new Vector2(Wide + PadRight, high + PadUp);
            for (int i = 0; i < 4; i++)
            {
                var at = new Vector2(i == 1 || i == 2 ? top.x : low.x, i >= 2 ? top.y : low.y);
                mesh.AddVert(box.min + at * one, ink, at);
            }
            mesh.AddTriangle(0, 2, 1);
            mesh.AddTriangle(0, 3, 2);
        }
    }
}
