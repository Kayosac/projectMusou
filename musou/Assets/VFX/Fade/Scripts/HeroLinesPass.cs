using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Musou
{
    /// <summary>
    /// Контур чёрного силуэта поверх готового кадра, после всей постобработки. Сначала рисует героиню в свою картинку
    /// (где чёрная, как далеко, не закрыта ли), потом обводит по ней края. Что рисовать, каждый кадр говорит PlayerFade.
    /// </summary>
    public sealed class HeroLinesPass : CustomPass
    {
        private const float Tall = 1.75f; // рост героини, м

        private static readonly int BodyId = Shader.PropertyToID("_LinesBody"), PartId = Shader.PropertyToID("_LinesPart"), FineId = Shader.PropertyToID("_LinesFine"), WayId = Shader.PropertyToID("_LinesWay");
        private static readonly int WhiteId = Shader.PropertyToID("_LinesWhite"), RedId = Shader.PropertyToID("_LinesRed");
        private static readonly Vector2 Light = new Vector2(-0.62f, -0.78f); // свет на рисунке всегда слева сверху, как в комиксе. Ось y вниз

        internal Shader Shader;
        internal List<Renderer> Parts;
        internal uint Stays, Tool; // биты Rendering Layer Mask: не распадается с героиней; оружие
        internal Vector3 Middle;   // середина тела, в мире
        internal float Thick;      // толщина белой линии, доля роста
        internal Color White, Red;

        private readonly List<Material> slots = new List<Material>();
        private Material material;
        private RTHandle body, depth;
        private float fine;

        protected override bool executeInSceneView => false;

        protected override void Execute(CustomPassContext ctx)
        {
            if (Shader == null || Parts == null) return;
            if (material == null) material = CoreUtils.CreateEngineMaterial(Shader);
            // Вдвое мельче кадра, на больших экранах меньше: там ступеньки и так мелкие, а память дорога.
            float high = ctx.hdCamera.actualHeight, sharp = high <= 1200f ? 2f : high <= 1600f ? 1.5f : 1f;
            if (body == null || !Mathf.Approximately(sharp, fine))
            {
                Cleanup(false);
                fine = sharp;
                body = RTHandles.Alloc(Vector2.one * fine, TextureXR.slices, dimension: TextureXR.dimension, colorFormat: GraphicsFormat.R16G16_SFloat, useDynamicScale: true, name: "Hero Lines Body");
                depth = RTHandles.Alloc(Vector2.one * fine, TextureXR.slices, dimension: TextureXR.dimension, depthBufferBits: DepthBits.Depth32, useDynamicScale: true, name: "Hero Lines Depth");
            }

            CoreUtils.SetRenderTarget(ctx.cmd, body, depth, ClearFlag.All, Color.clear);
            ctx.cmd.SetGlobalVector(FineId, new Vector4(fine, 1f / fine, 0f, 0f));
            foreach (Renderer part in Parts)
            {
                if (part == null || !part.enabled || part.forceRenderingOff || !part.gameObject.activeInHierarchy) continue;
                ctx.cmd.SetGlobalVector(PartId, new Vector4((part.renderingLayerMask & Stays) != 0u ? 1f : 0f, (part.renderingLayerMask & Tool) != 0u ? 1f : 0f, 0f, 0f));
                part.GetSharedMaterials(slots);
                for (int i = 0; i < slots.Count; i++) ctx.cmd.DrawRenderer(part, material, i, 0);
            }

            // Линия меряется ростом героини на экране: вдали она тоньше, у плеча в прицеле толще.
            Camera camera = ctx.hdCamera.camera;
            float away = Mathf.Max(camera.WorldToViewportPoint(Middle, Camera.MonoOrStereoscopicEye.Mono).z, 0.3f);
            float tall = Tall / away * camera.projectionMatrix.m11 * 0.5f * high;
            float thick = Mathf.Clamp(tall * Thick, 1.2f, high * 0.006f) * fine, thin = Mathf.Max(thick * 0.4f, 0.8f * fine);

            MaterialPropertyBlock set = ctx.propertyBlock;
            set.SetTexture(BodyId, body);
            set.SetVector(WayId, new Vector4(Light.x * thick, Light.y * thick, -Light.x * thin, -Light.y * thin));
            set.SetVector(WhiteId, White.linear);
            set.SetVector(RedId, Red.linear);
            CoreUtils.SetRenderTarget(ctx.cmd, ctx.cameraColorBuffer);
            CoreUtils.DrawFullScreen(ctx.cmd, material, set, 1);
        }

        protected override void Cleanup() => Cleanup(true);

        private void Cleanup(bool all)
        {
            if (all)
            {
                CoreUtils.Destroy(material);
                material = null;
            }
            body?.Release();
            depth?.Release();
            body = depth = null;
        }
    }
}
