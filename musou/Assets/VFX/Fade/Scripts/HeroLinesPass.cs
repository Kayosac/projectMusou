using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Musou.Rendering;

namespace Musou
{
    /// <summary>
    /// Контур чёрного силуэта поверх готового кадра, после всей постобработки. Сначала рисует героиню в свою картинку
    /// (где чёрная, как далеко, не закрыта ли), потом обводит по ней края. Что рисовать, каждый кадр говорит PlayerFade.
    /// </summary>
    public sealed class HeroLinesPass : FramePass
    {
        private const float Tall = 1.75f; // рост героини, м

        private static readonly int BodyId = Shader.PropertyToID("_LinesBody"), PartId = Shader.PropertyToID("_LinesPart"), FineId = Shader.PropertyToID("_LinesFine"), WayId = Shader.PropertyToID("_LinesWay");
        private static readonly int WhiteId = Shader.PropertyToID("_LinesWhite"), RedId = Shader.PropertyToID("_LinesRed"), SizeId = Shader.PropertyToID("_FrameSize"), DepthId = Shader.PropertyToID("_LinesDepth");
        private static readonly Vector2 Light = new Vector2(-0.62f, 0.78f); // свет на рисунке всегда слева сверху, как в комиксе. Ось y вверх

        internal Shader Shader;
        internal List<Renderer> Parts;
        internal uint Stays, Tool; // биты Rendering Layer Mask: не распадается с героиней; оружие
        internal Vector3 Middle;   // середина тела, в мире
        internal float Thick;      // толщина белой линии, доля роста
        internal Color White, Red;

        private readonly List<Material> slots = new List<Material>();
        private Material material;

        public override void Execute(in FrameContext ctx)
        {
            if (Shader == null || Parts == null) return;
            if (material == null) material = CoreUtils.CreateEngineMaterial(Shader);
            // Вдвое мельче кадра, на больших экранах меньше: там ступеньки и так мелкие, а память дорога.
            float high = ctx.height, fine = high <= 1200f ? 2f : high <= 1600f ? 1.5f : 1f;
            int wide = Mathf.RoundToInt(ctx.width * fine), tallSide = Mathf.RoundToInt(high * fine);
            ctx.cmd.GetTemporaryRT(BodyId, new RenderTextureDescriptor(wide, tallSide, RenderTextureFormat.RGFloat, 0), FilterMode.Point);
            ctx.cmd.GetTemporaryRT(DepthId, wide, tallSide, 32, FilterMode.Point, RenderTextureFormat.Depth);
            ctx.cmd.SetRenderTarget(new RenderTargetIdentifier(BodyId), new RenderTargetIdentifier(DepthId));
            ctx.cmd.ClearRenderTarget(true, true, Color.clear);
            ctx.cmd.SetViewProjectionMatrices(ctx.camera.worldToCameraMatrix, ctx.camera.nonJitteredProjectionMatrix);
            ctx.cmd.SetGlobalVector(SizeId, new Vector4(ctx.width, ctx.height, 1f / ctx.width, 1f / ctx.height));
            ctx.cmd.SetGlobalVector(FineId, new Vector4(fine, 1f / fine, 0f, 0f));
            foreach (Renderer part in Parts)
            {
                if (part == null || !part.enabled || part.forceRenderingOff || !part.gameObject.activeInHierarchy) continue;
                ctx.cmd.SetGlobalVector(PartId, new Vector4((part.renderingLayerMask & Stays) != 0u ? 1f : 0f, (part.renderingLayerMask & Tool) != 0u ? 1f : 0f, 0f, 0f));
                part.GetSharedMaterials(slots);
                for (int i = 0; i < slots.Count; i++) ctx.cmd.DrawRenderer(part, material, i, 0);
            }

            // Линия меряется ростом героини на экране: вдали она тоньше, у плеча в прицеле толще.
            Camera camera = ctx.camera;
            float away = Mathf.Max(camera.WorldToViewportPoint(Middle, Camera.MonoOrStereoscopicEye.Mono).z, 0.3f);
            float tall = Tall / away * camera.projectionMatrix.m11 * 0.5f * high;
            float thick = Mathf.Clamp(tall * Thick, 1.2f, high * 0.006f) * fine, thin = Mathf.Max(thick * 0.4f, 0.8f * fine);

            MaterialPropertyBlock set = ctx.block;
            set.SetVector(WayId, new Vector4(Light.x * thick, Light.y * thick, -Light.x * thin, -Light.y * thin));
            set.SetVector(WhiteId, White.linear);
            set.SetVector(RedId, Red.linear);
            ctx.cmd.SetRenderTarget(ctx.frame, RenderBufferLoadAction.Load, RenderBufferStoreAction.Store);
            ctx.Draw(material, 1);
            ctx.cmd.ReleaseTemporaryRT(BodyId);
            ctx.cmd.ReleaseTemporaryRT(DepthId);
        }

        protected override void Cleanup()
        {
            CoreUtils.Destroy(material);
            material = null;
        }
    }
}
