using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Musou
{
    /// <summary>
    /// Anime look of the heroine: light, shadows, highlights, outline and outer stroke. One set of settings for all skins, stored in Resources/HeroAnime.asset.
    /// Changes show up right away, both in the editor and in Play. The same sliders are in the inspector of any material with the Musou/Hero Anime shader
    /// and in the menu Musou/Player/Hero Look.
    /// </summary>
    [CreateAssetMenu(menuName = "Musou/Hero Look", fileName = "HeroAnime")]
    public sealed class HeroAnime : ScriptableObject
    {
        [Header("Key Light (follows the camera, so the character is always lit from a flattering side)")]
        [Range(-1f, 1f), Tooltip("-1 left, 1 right. Keep the rim light on the opposite side")] public float side = -0.55f;
        [Range(0f, 1f), Tooltip("How much it comes from above")] public float above = 0.7f;
        [Range(-1f, 1f), Tooltip("How much it comes from the camera. Below zero: from behind the character")] public float front = 0.62f;
        [Range(0f, 1f), Tooltip("Where the light ends. Higher means more shadow")] public float border = 0.47f;

        [Header("Light and Shadow Gradient (Top = head, Low = feet)")]
        public Color top = new Color(1f, 0.98f, 0.964f);
        public Color low = new Color(0.926f, 0.84f, 0.968f);
        [Range(0.5f, 2f), Tooltip("Light brightness")] public float power = 1.18f;
        public Color shadeTop = new Color(0.915f, 0.768f, 0.835f);
        public Color shadeLow = new Color(0.675f, 0.64f, 0.922f);
        [Range(0f, 1f), Tooltip("How much more saturated the shadow is than the base color. 0: just darker")] public float rich = 0.75f;
        [Range(0f, 0.3f), Tooltip("Lilac fill on black clothes, keeps them apart from the black enemies")] public float lift = 0.058f;

        [Header("Shadow Edge")]
        [Range(0.002f, 0.3f), Tooltip("Edge softness. Lower is harder, like a hand-painted cel")] public float softness = 0.03f;
        [Range(0f, 0.6f), Tooltip("Soft gradient inside the lit area")] public float inner = 0.2f;
        [Range(0f, 1f), Tooltip("How much folds and seams fall into shadow (occlusion from the mask map)")] public float folds = 0.4f;
        [Range(0f, 1f), Tooltip("Second, deeper shadow tone")] public float deep = 0.8f;
        [Tooltip("Warm band between light and shadow")] public Color glow = new Color(1f, 0.584f, 0.437f);
        [Range(0f, 1f)] public float glowPower = 0.22f;

        [Header("Cast Shadows (bangs on the face, collar, jacket, sleeves)")]
        [Range(0f, 0.15f), Tooltip("Length in meters. Three times shorter on the face")] public float fallLength = 0.055f;
        [Range(0f, 1f)] public float fallPower = 1f;

        [Header("Highlights (driven by roughness)")]
        [Range(0f, 2f)] public float shine = 1f;
        [Range(0f, 1f), Tooltip("How far the highlight stretches along the body. 1: a stripe on the boot, 0: a round spot")] public float stretch = 0.8f;
        [Range(0.2f, 4f), Tooltip("Edge sharpness")] public float crisp = 1f;
        [Range(0f, 3f), Tooltip("Painted studio reflection on glossy surfaces")] public float mirror = 1f;

        [Header("Hair Halo")]
        public Color halo = new Color(1f, 0.986f, 0.991f);
        [Range(0f, 1f)] public float haloPower = 0.75f;
        [Range(-0.6f, 0.6f), Tooltip("Higher or lower")] public float haloHeight = 0.02f;
        [Range(0.01f, 0.4f)] public float haloWidth = 0.1f;
        [Range(0f, 1.5f), Tooltip("How jagged it is along the strands")] public float haloTeeth = 0.35f;

        [Header("Rim Light")]
        public Color rim = new Color(1f, 0.968f, 0.935f);
        [Range(0f, 1f), Tooltip("Strength. 0 turns it off")] public float rimPower = 0.9f;
        [Range(0.1f, 3f), Tooltip("Width at the brightest spot, cm")] public float rimWidth = 0.45f;
        [Range(-1f, 1f), Tooltip("Which side it comes from: -1 left, 1 right. On the enemies it is on the right")] public float rimSide = 0.6f;
        [Range(0f, 1f)] public float rimAbove = 0.55f;
        [Range(0.02f, 1f), Tooltip("How far behind the edge the background must be, in meters. Lower gives more rim light inside the body")] public float rimGap = 0.12f;

        [Header("Outline")]
        public Color ink = new Color(0.206f, 0.115f, 0.19f);
        [Range(0f, 1f), Tooltip("How much of the outlined color goes into the line. 0: one color everywhere")] public float inkOwn = 0.8f;
        [Range(0f, 1f), Tooltip("Width up close, cm")] public float line = 0.22f;
        [Range(0f, 5f), Tooltip("Minimum width, pixels at 1080p")] public float linePixels = 1.8f;
        [Range(0f, 0.9f), Tooltip("Pen pressure: thicker on the shadow side, thinner on the lit side")] public float press = 0.3f;

        [Header("Outer Stroke (light line outside the outline, separates the character from the crowd)")]
        public Color fringe = new Color(1f, 0.968f, 0.935f);
        [Range(0f, 6f), Tooltip("Width, pixels at 1080p. 0 turns it off")] public float fringePixels = 1.6f;

        [Header("Blood on the Character")]
        [Range(0f, 1f), Tooltip("How visible it is. Lower keeps the character cleaner and easier to spot in the crowd")] public float blood = 0.45f;

        [Header("On-Screen Color")]
        [Tooltip("Colors reach the screen as painted: ACES tonemapping, contrast and saturation of the frame do not change them")] public bool pure = true;
        [Range(0.6f, 0.94f), Tooltip("The brightest value allowed. Higher glows more in Bloom")] public float brightest = 0.93f;

        private static readonly int KeyId = Id("_AnimeKey"), SoftId = Id("_AnimeSoft"), TopId = Id("_AnimeTop"), LowId = Id("_AnimeLow"), ShadeTopId = Id("_AnimeShadeTop"), ShadeLowId = Id("_AnimeShadeLow"),
            GlowId = Id("_AnimeGlow"), ShineId = Id("_AnimeShine"), HaloId = Id("_AnimeHalo"), HaloShapeId = Id("_AnimeHaloShape"), RimId = Id("_AnimeRim"), EdgeId = Id("_AnimeEdge"), FallId = Id("_AnimeFall"),
            LineId = Id("_AnimeLine"), InkId = Id("_AnimeInk"), FringeId = Id("_AnimeFringe");
        internal static readonly int ToneId = Id("_AnimeTone"), VividId = Id("_AnimeVivid");

        private static HeroAnime book, spare;
        private static HeroAnimeSetup setup;
        private static HeroAnimeLines lines;

        private static int Id(string name) => Shader.PropertyToID(name);

        public static HeroAnime Book
        {
            get
            {
                if (book != null) return book;
                book = Resources.Load<HeroAnime>("HeroAnime");
                if (book != null) return book;
                if (spare == null) spare = CreateInstance<HeroAnime>(); // no asset yet: use the defaults until it appears
                return spare;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        private static void Begin()
        {
            RenderPipelineManager.beginContextRendering -= Push;
            RenderPipelineManager.beginContextRendering += Push;
            RenderPipelineManager.beginCameraRendering -= Queue;
            RenderPipelineManager.beginCameraRendering += Queue;
            Shader.SetGlobalVector(ToneId, new Vector4(0f, 1f, 1f, 1f));
        }

#if UNITY_EDITOR
        /// <summary>A slider moved: repaint the Scene and Game views even outside Play.</summary>
        private void OnValidate() => UnityEditor.EditorApplication.delayCall += UnityEditorInternal.InternalEditorUtility.RepaintAllViews;
#endif

        /// <summary>The outline and the outer stroke have their own pass. It queues itself, nothing has to be added to the renderer.</summary>
        private static void Queue(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType == CameraType.Preview || camera.cameraType == CameraType.Reflection || !(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset asset)) return;
            ScriptableRenderer renderer = asset.scriptableRenderer;
            if (renderer == null) return;
            setup ??= new HeroAnimeSetup();
            lines ??= new HeroAnimeLines();
            renderer.EnqueuePass(setup);
            renderer.EnqueuePass(lines);
        }

        private static void Push(ScriptableRenderContext context, List<Camera> cameras)
        {
            HeroAnime b = Book;
            Shader.SetGlobalVector(KeyId, new Vector4(b.side, b.above, b.front, b.border));
            Shader.SetGlobalVector(SoftId, new Vector4(b.softness, b.inner, b.folds, b.deep));
            Shader.SetGlobalVector(TopId, Linear(b.top, b.power));
            Shader.SetGlobalVector(LowId, Linear(b.low, 0f));
            Shader.SetGlobalVector(ShadeTopId, Linear(b.shadeTop, b.rich));
            Shader.SetGlobalVector(ShadeLowId, Linear(b.shadeLow, b.lift));
            Shader.SetGlobalVector(GlowId, Linear(b.glow, b.glowPower));
            Shader.SetGlobalVector(ShineId, new Vector4(b.shine, b.stretch, b.mirror, b.crisp));
            Shader.SetGlobalVector(HaloId, Linear(b.halo, b.haloPower));
            Shader.SetGlobalVector(HaloShapeId, new Vector4(b.haloHeight, b.haloWidth, b.haloTeeth));
            Shader.SetGlobalVector(RimId, Linear(b.rim, b.rimPower));
            Shader.SetGlobalVector(EdgeId, new Vector4(b.rimWidth * 0.01f, b.rimSide, b.rimAbove, b.rimGap));
            Shader.SetGlobalVector(FallId, new Vector4(b.fallLength, b.fallPower, b.blood));
            Shader.SetGlobalVector(LineId, new Vector4(b.line * 0.01f, b.linePixels, b.press, b.inkOwn));
            Shader.SetGlobalVector(InkId, Linear(b.ink, 1f));
            Shader.SetGlobalVector(FringeId, Linear(b.fringe, b.fringePixels));
        }

        private static Vector4 Linear(Color color, float w)
        {
            Color c = color.linear;
            return new Vector4(c.r, c.g, c.b, w);
        }
    }
}
