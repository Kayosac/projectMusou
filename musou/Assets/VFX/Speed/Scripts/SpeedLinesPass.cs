using UnityEngine;
using UnityEngine.Rendering;
using Musou.Rendering;

namespace Musou
{
    /// <summary>
    /// Рисует ветер скорости поверх готового кадра, после всей постобработки.
    /// Что рисовать, каждый кадр говорит SpeedLinesRig.
    /// </summary>
    public sealed class SpeedLinesPass : FramePass
    {
        private static readonly int SceneId = Shader.PropertyToID("_SpeedScene");
        private static readonly int HeroId = Shader.PropertyToID("_SpeedHero");
        private static readonly int AxisId = Shader.PropertyToID("_SpeedAxis");
        private static readonly int ViewId = Shader.PropertyToID("_SpeedView");
        private static readonly int ClearId = Shader.PropertyToID("_SpeedClear");
        private static readonly int ShapeId = Shader.PropertyToID("_SpeedShape");
        private static readonly int WhiteId = Shader.PropertyToID("_SpeedWhite");
        private static readonly int ShadeId = Shader.PropertyToID("_SpeedShade");
        private static readonly int LengthId = Shader.PropertyToID("_SpeedLength");

        internal SpeedLinesLook Look;
        internal Vector3 Hero, Way;
        internal float Power, Burst, Clock;

        private static readonly int SizeId = Shader.PropertyToID("_FrameSize"), CopyId = Shader.PropertyToID("_SpeedCopy");

        private Material material;

        public override void Execute(in FrameContext ctx)
        {
            if (Look == null || Look.shader == null) return;
            if (material == null) material = CoreUtils.CreateEngineMaterial(Look.shader);
            ctx.cmd.GetTemporaryRT(CopyId, ctx.desc, FilterMode.Bilinear);
            ctx.cmd.CopyTexture(ctx.frame, CopyId);

            Camera camera = ctx.camera;
            Matrix4x4 lens = camera.projectionMatrix;
            // В шейдере: x вправо, y вверх, z вглубь кадра.
            Vector3 axis = camera.transform.InverseTransformDirection(Way).normalized;
            if (axis.sqrMagnitude < 0.0001f) axis = Vector3.forward;

            MaterialPropertyBlock set = ctx.block;
            ctx.cmd.SetGlobalTexture(SceneId, CopyId);
            ctx.cmd.SetGlobalVector(SizeId, new Vector4(ctx.width, ctx.height, 1f / ctx.width, 1f / ctx.height));
            set.SetVector(HeroId, new Vector4(Hero.x, Hero.y, Hero.z, Look.guard));
            set.SetVector(AxisId, new Vector4(axis.x, axis.y, axis.z, Clock));
            set.SetVector(ViewId, new Vector4(1f / lens.m00, 1f / lens.m11, ctx.height, lens.m11 / lens.m00));
            // Слабый ветер едва выглядывает из-за рамки, с силой заходит до Look.clear и не дальше.
            set.SetVector(ClearId, new Vector4(Mathf.Lerp(0.95f, Look.clear, Power), Mathf.Max(Look.fade, 0.05f), 0f, 0f));
            set.SetVector(ShapeId, new Vector4(Mathf.Clamp01(Power + 0.3f * Burst), Look.density * (1f + 0.4f * Burst), Look.thickness * (1f + 0.2f * Burst), Look.smear * Power * (1f + 0.6f * Burst)));
            set.SetFloat(LengthId, Mathf.Max(Look.length, 0.1f));
            set.SetVector(WhiteId, Look.white.linear);
            set.SetFloat(ShadeId, Look.shade);

            ctx.cmd.SetRenderTarget(ctx.frame, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
            ctx.Draw(material);
            ctx.cmd.ReleaseTemporaryRT(CopyId);
        }

        protected override void Cleanup()
        {
            CoreUtils.Destroy(material);
            material = null;
        }
    }
}
