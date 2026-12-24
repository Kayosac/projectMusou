using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.Universal;

namespace Musou
{
    /// <summary>At the start of the frame reads which tonemapping and grading it will go through. The character is drawn with a correction for them, so on-screen colors match the texture.</summary>
    internal sealed class HeroAnimeSetup : ScriptableRenderPass
    {
        private class Data
        {
            public Vector4 tone;
            public float vivid;
        }

        public HeroAnimeSetup()
        {
            renderPassEvent = RenderPassEvent.BeforeRendering;
            profilingSampler = new ProfilingSampler("Musou Hero Setup");
            ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal); // used to find the rim edge and the cast shadows
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            HeroAnime book = HeroAnime.Book;
            var camera = frame.Get<UniversalCameraData>();
            VolumeStack stack = VolumeManager.instance.stack;
            bool post = camera.postProcessEnabled && stack != null, curved = post && book.pure && stack.GetComponent<Tonemapping>().mode.value == TonemappingMode.ACES;
            ColorAdjustments grade = curved ? stack.GetComponent<ColorAdjustments>() : null;
            using var builder = graph.AddUnsafePass<Data>("Musou Hero Setup", out Data data, profilingSampler);
            data.tone = curved ? new Vector4(1f, Mathf.Pow(2f, -grade.postExposure.value), book.brightest, 1f + grade.contrast.value * 0.01f) : new Vector4(0f, 1f, 1f, 1f);
            data.vivid = curved ? 1f + grade.saturation.value * 0.01f : 1f;
            builder.AllowPassCulling(false);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) =>
            {
                context.cmd.SetGlobalVector(HeroAnime.ToneId, d.tone);
                context.cmd.SetGlobalFloat(HeroAnime.VividId, d.vivid);
            });
        }
    }

    /// <summary>
    /// Dark outline and light outer stroke: the model turned inside out and slightly inflated. Drawn after the fog and before transparents:
    /// the outline has no depth of its own in the frame, and the sky fog would paint over it. Blood, dust and fire go on top.
    /// </summary>
    internal sealed class HeroAnimeLines : ScriptableRenderPass
    {
        private static readonly ShaderTagId Ink = new ShaderTagId("MusouHeroInk"), Fringe = new ShaderTagId("MusouHeroFringe");

        private class Data
        {
            public RendererListHandle ink, fringe;
        }

        public HeroAnimeLines()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingSkybox + 10;
            profilingSampler = new ProfilingSampler("Musou Hero Lines");
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var camera = frame.Get<UniversalCameraData>();
            var rendering = frame.Get<UniversalRenderingData>();
            var resources = frame.Get<UniversalResourceData>();
            HeroAnime book = HeroAnime.Book;
            bool ink = book.line > 0f || book.linePixels > 0f, fringe = book.fringePixels > 0f;
            if (!ink && !fringe) return;
            using var builder = graph.AddRasterRenderPass<Data>("Musou Hero Lines", out Data data, profilingSampler);
            data.ink = List(graph, rendering, camera.camera, Ink);
            data.fringe = List(graph, rendering, camera.camera, Fringe);
            if (ink) builder.UseRendererList(data.ink);
            if (fringe) builder.UseRendererList(data.fringe);
            builder.SetRenderAttachment(resources.activeColorTexture, 0);
            builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.ReadWrite);
            builder.UseAllGlobalTextures(true);
            if (ink && fringe) builder.SetRenderFunc(static (Data d, RasterGraphContext context) =>
            {
                context.cmd.DrawRendererList(d.ink);
                context.cmd.DrawRendererList(d.fringe);
            });
            else if (ink) builder.SetRenderFunc(static (Data d, RasterGraphContext context) => context.cmd.DrawRendererList(d.ink));
            else builder.SetRenderFunc(static (Data d, RasterGraphContext context) => context.cmd.DrawRendererList(d.fringe));
        }

        private static RendererListHandle List(RenderGraph graph, UniversalRenderingData rendering, Camera camera, ShaderTagId tag) =>
            graph.CreateRendererList(new RendererListDesc(tag, rendering.cullResults, camera) { renderQueueRange = RenderQueueRange.opaque, sortingCriteria = SortingCriteria.CommonOpaque });
    }
}
