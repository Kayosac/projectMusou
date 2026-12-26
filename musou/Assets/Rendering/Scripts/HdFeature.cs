using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.Universal;

namespace Musou.Rendering
{
    /// <summary>
    /// Всё, чего нет в URP и что было в HDRP: небо как источник света, тени солнца с растущей полутенью, контактные тени, туман по высоте и объёмный,
    /// светящиеся поверхности с тенями, рассеивание в коже, автоэкспозиция, размытие вблизи и проходы поверх готового кадра (FramePass).
    /// Настройки — в профиле (Volume), группа Musou, и на самих источниках: HdSun, HdLamp, HdAreaLight, HdMist.
    /// </summary>
    [DisallowMultipleRendererFeature("Musou HD")]
    public sealed class HdFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader screenShader;
        [SerializeField] private ComputeShader fogShader, eyeShader, motionShader;

        [SerializeField, Tooltip("Как не тянуть все точки большого экрана")] private HdResolution resolution = new HdResolution();

        [Header("Тень солнца"), SerializeField, Range(1, 32), Tooltip("Сколько проб ищут заслонку")] private int sunSeekSamples = 8;
        [SerializeField, Range(1, 32), Tooltip("Сколько проб размывают край. Больше 6 на глаз не видно, а каждая стоит времени на каждом пикселе")] private int sunBlurSamples = 6;

        public HdResolution Resolution => resolution;

        /// <summary>Чем достраивать кадр, сразу во всех рендерерах.</summary>
        public static void SetUpscaler(HdUpscaler one)
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset asset)) return;
            foreach (ScriptableRendererData data in asset.rendererDataList)
                foreach (ScriptableRendererFeature feature in data.rendererFeatures)
                    if (feature is HdFeature own) own.resolution.upscaler = one;
        }

        /// <summary>Камера, которая рисует одну героиню для окон (HeroStage). Ей не нужны ни небо, ни тени, ни туман, а общие с игрой экспозицию и небо она бы сбивала.</summary>
        public static Camera Portrait { get; set; }

        /// <summary>Камера, которая рисует пустоту, пока игру закрывает окно (CutScreen). Не считает ничего и ничего не сбивает: ни экспозицию, ни долю кадра.</summary>
        public static Camera Blank { get; set; }

        /// <summary>Свет неба со всех сторон, люксы на π.</summary>
        public static SphericalHarmonicsL2 Ambient => HdSkyLight.Ambient;

        internal Material screen;
        internal readonly HdSkyLight sky = new HdSkyLight();
        internal ComputeShader Fog => fogShader;
        internal ComputeShader Eye => eyeShader;
        internal ComputeShader Motion => motionShader;

        private SetupPass setup;
        private PortraitPass portrait;
        private AreaShadowPass areas;
        private SunShadowPass sun;
        private SunShadowEndPass sunEnd;
        private SkinPass skin;
        private FogPass fog;
        private NearBlurPass near;
        private EyePass eye;
        private MotionPass motion;
        private AfterPass after;

        public override void Create()
        {
#if UNITY_EDITOR
            if (screenShader == null) screenShader = Shader.Find("Hidden/Musou/HD Screen");
            if (fogShader == null) fogShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Rendering/Shaders/HdFog.compute");
            if (eyeShader == null) eyeShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Rendering/Shaders/HdEye.compute");
            if (motionShader == null) motionShader = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Rendering/Shaders/HdMotion.compute");
#endif
            if (screenShader == null) return;
            if (screen == null) screen = CoreUtils.CreateEngineMaterial(screenShader);
            Drop();
            RenderPipelineManager.beginContextRendering += resolution.Before;
            setup = new SetupPass(this) { renderPassEvent = RenderPassEvent.BeforeRendering };
            portrait = new PortraitPass { renderPassEvent = RenderPassEvent.BeforeRendering };
            areas = new AreaShadowPass { renderPassEvent = RenderPassEvent.BeforeRenderingShadows };
            sun = new SunShadowPass(this) { renderPassEvent = RenderPassEvent.AfterRenderingPrePasses + 1 };
            sunEnd = new SunShadowEndPass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
            skin = new SkinPass(this) { renderPassEvent = RenderPassEvent.AfterRenderingPrePasses + 3 };
            fog = new FogPass(this) { renderPassEvent = RenderPassEvent.AfterRenderingSkybox };
            near = new NearBlurPass(this) { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
            eye = new EyePass(this) { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing + 1 };
            motion = new MotionPass(this) { renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing + 2 };
            after = new AfterPass { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            Camera camera = renderingData.cameraData.camera;
            CameraType kind = renderingData.cameraData.cameraType;
            if (screen == null || setup == null || kind == CameraType.Preview || renderingData.cameraData.renderType == CameraRenderType.Overlay) return;
            if (camera == Blank) return;
            if (camera == Portrait)
            {
                renderer.EnqueuePass(portrait);
                return;
            }
            VolumeStack stack = VolumeManager.instance.stack;
            // Свечение широкое: на экранах больше 1440p его можно начинать с четверти кадра, выходит столько же точек, сколько в 1080p.
            stack.GetComponent<Bloom>().downscale.value = (float)camera.pixelWidth * camera.pixelHeight > 4.5e6f ? BloomDownscaleMode.Quarter : BloomDownscaleMode.Half;
            renderer.EnqueuePass(setup);
            if (HdAreaLight.All.Count > 0) renderer.EnqueuePass(areas);
            if (renderingData.shadowData.supportsMainLightShadows && renderingData.lightData.mainLightIndex != -1)
            {
                sun.ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
                renderer.EnqueuePass(sun);
                renderer.EnqueuePass(sunEnd);
            }
            if (stack.GetComponent<HdSkin>().enabled.value)
            {
                skin.ConfigureInput(ScriptableRenderPassInput.Depth);
                renderer.EnqueuePass(skin);
            }
            if (stack.GetComponent<HdFog>().enabled.value && kind != CameraType.Reflection)
            {
                fog.ConfigureInput(ScriptableRenderPassInput.Depth);
                renderer.EnqueuePass(fog);
            }
            if (kind != CameraType.Game) return;
            if (stack.GetComponent<HdNearBlur>().blur.value > 0.05f)
            {
                near.ConfigureInput(ScriptableRenderPassInput.Depth);
                renderer.EnqueuePass(near);
            }
            if (stack.GetComponent<HdAutoExposure>().enabled.value && eyeShader != null) renderer.EnqueuePass(eye);
            if (motionShader != null && Application.isPlaying && stack.GetComponent<MotionBlur>().IsActive())
            {
                motion.ConfigureInput(ScriptableRenderPassInput.Motion | ScriptableRenderPassInput.Depth);
                renderer.EnqueuePass(motion);
            }
            bool wanted = false;
            foreach (FramePass pass in FramePass.All) wanted |= pass.Wants(camera);
            if (!wanted) return;
            after.requiresIntermediateTexture = true;
            after.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(after);
        }

        protected override void Dispose(bool disposing)
        {
            Drop();
            CoreUtils.Destroy(screen);
            screen = null;
        }

        private void Drop()
        {
            RenderPipelineManager.beginContextRendering -= resolution.Before;
            resolution.Drop();
            setup?.Dispose();
            areas?.Dispose();
            fog?.Dispose();
            eye?.Dispose();
            sky.Dispose();
        }

        internal static readonly int SizeId = Shader.PropertyToID("_HdSize");

        internal static Vector4 Size(float width, float height) => new Vector4(width, height, 1f / width, 1f / height);

        internal static bool Steady(UniversalCameraData camera) => camera.antialiasing == AntialiasingMode.TemporalAntiAliasing;

        internal static Light Sun(UniversalLightData lights) => lights.mainLightIndex < 0 ? null : lights.visibleLights[lights.mainLightIndex].light;

        // ───────── Числа кадра: камера, небо, туман, солнце, лампы ─────────

        private sealed class SetupPass : ScriptableRenderPass
        {
            private static readonly int InvId = Shader.PropertyToID("_HdInvViewProj"), ProjId = Shader.PropertyToID("_HdViewProj"), TimeId = Shader.PropertyToID("_HdTime"), EyeId = Shader.PropertyToID("_HdEyeAt"), AheadId = Shader.PropertyToID("_HdAhead");
            private static readonly int FgdId = Shader.PropertyToID("_HdFgd"), LtcId = Shader.PropertyToID("_HdLtc"), LampId = Shader.PropertyToID("_HdLampInfo"), SunLookId = Shader.PropertyToID("_HdSunLook");
            private static readonly int SoftId = Shader.PropertyToID("_HdSunSoft"), Soft2Id = Shader.PropertyToID("_HdSunSoft2"), CountId = Shader.PropertyToID("_HdSunCount"), TileId = Shader.PropertyToID("_HdSunTile");
            private static readonly int ContactId = Shader.PropertyToID("_HdContact"), Contact2Id = Shader.PropertyToID("_HdContact2"), Contact3Id = Shader.PropertyToID("_HdContact3");
            private static readonly int TintId = Shader.PropertyToID("_HdFogTint"), FarId = Shader.PropertyToID("_HdFogFar"), HeightId = Shader.PropertyToID("_HdFogHeight"), AlbedoId = Shader.PropertyToID("_HdFogAlbedo");
            private static readonly int SkinId = Shader.PropertyToID("_HdSkinShape"), AreaCountId = Shader.PropertyToID("_HdAreaCount"), AreaMapId = Shader.PropertyToID("_HdAreaShadows");

            private readonly HdFeature owner;
            private readonly Vector4[] lamps = new Vector4[256], skins = new Vector4[4];
            private RenderTexture fgd;

            private class Data
            {
                public SetupPass pass;
                public UniversalCameraData camera;
                public UniversalLightData lights;
                public UniversalShadowData shadows;
            }

            public SetupPass(HdFeature owner)
            {
                this.owner = owner;
                profilingSampler = new ProfilingSampler("Musou Setup");
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                using var builder = graph.AddUnsafePass<Data>("Musou Setup", out Data data, profilingSampler);
                data.pass = this;
                data.camera = frame.Get<UniversalCameraData>();
                data.lights = frame.Get<UniversalLightData>();
                data.shadows = frame.Get<UniversalShadowData>();
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) => d.pass.Run(CommandBufferHelpers.GetNativeCommandBuffer(context.cmd), d));
            }

            private void Run(CommandBuffer cmd, Data d)
            {
                VolumeStack stack = VolumeManager.instance.stack;
                Eye(cmd, d.camera);

                if (fgd == null || !fgd.IsCreated())
                {
                    CoreUtils.Destroy(fgd);
                    fgd = new RenderTexture(64, 64, 0, GraphicsFormat.R16G16B16A16_SFloat) { name = "Musou FGD", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                    fgd.Create();
                    cmd.SetRenderTarget(fgd);
                    cmd.DrawProcedural(Matrix4x4.identity, owner.screen, 2, MeshTopology.Triangles, 3);
                }
                cmd.SetGlobalTexture(FgdId, fgd);
                cmd.SetGlobalTexture(LtcId, HdLtc.Get());

                Light sun = Sun(d.lights);
                HdSun own = null;
                if (sun != null) sun.TryGetComponent(out own);
                owner.sky.Update(cmd, stack.GetComponent<HdSky>(), sun, owner.screen);
                SunNumbers(cmd, d, sun, own);
                Contact(cmd, stack.GetComponent<HdContactShadows>(), own);
                FogNumbers(cmd, stack.GetComponent<HdFog>());
                Lamps(cmd, d.lights);

                var skin = stack.GetComponent<HdSkin>();
                skins[0] = Shape(skin.first.value, skin.metres.value);
                skins[1] = Shape(skin.second.value, skin.metres.value);
                skins[2] = Shape(skin.third.value, skin.metres.value);
                skins[3] = Shape(skin.fourth.value, skin.metres.value);
                cmd.SetGlobalVectorArray(SkinId, skins);
                if (!skin.enabled.value) cmd.SetGlobalTexture(SkinPass.LightId, Texture2D.blackTexture);
                if (HdAreaLight.All.Count == 0)
                {
                    cmd.SetGlobalFloat(AreaCountId, 0f);
                    cmd.SetGlobalTexture(AreaMapId, Texture2D.blackTexture);
                }
            }

            /// <summary>Откуда смотрит камера.</summary>
            public static void Eye(CommandBuffer cmd, UniversalCameraData camera)
            {
                Matrix4x4 view = camera.GetViewMatrix(), all = GL.GetGPUProjectionMatrix(camera.GetProjectionMatrix(), false) * view;
                Vector3 at = camera.worldSpaceCameraPos, ahead = -view.GetRow(2);
                bool steady = Steady(camera);
                cmd.SetGlobalMatrix(ProjId, all);
                cmd.SetGlobalMatrix(InvId, all.inverse);
                cmd.SetGlobalVector(SizeId, Size(camera.scaledWidth, camera.scaledHeight));
                cmd.SetGlobalVector(TimeId, new Vector4(steady ? Time.frameCount % 64 : 0, steady ? 1f : 0f, 0f, 0f));
                cmd.SetGlobalVector(EyeId, at);
                cmd.SetGlobalVector(AheadId, ahead);
            }

            /// <summary>Из «как далеко уходит цвет, мм» в крутизну затухания Бёрли.</summary>
            private static Vector4 Shape(Vector3 far, float metres) => new Vector4(1f / Mathf.Max(far.x, 0.01f), 1f / Mathf.Max(far.y, 0.01f), 1f / Mathf.Max(far.z, 0.01f), 1000f * metres);

            private void SunNumbers(CommandBuffer cmd, Data d, Light sun, HdSun own)
            {
                bool shadows = sun != null && d.shadows.supportsMainLightShadows && sun.shadows != LightShadows.None;
                float angle = own != null ? own.angle : 0.5f, half = Mathf.Tan(0.5f * Mathf.Deg2Rad * Mathf.Max(angle, 0.01f));
                float seek = own != null ? own.seekAngle : 12f, least = own != null ? own.minAngle : 10f;
                cmd.SetGlobalVector(SoftId, new Vector4(half, (own != null ? own.maxPenumbra : 0.56f) / (2f * half), own != null ? own.maxSampling : 0.5f, own != null ? own.minTexels : 1.5f));
                cmd.SetGlobalVector(Soft2Id, new Vector4(Tan(Mathf.Max(Mathf.Max(seek, least), angle)), Tan(Mathf.Max(seek, angle)), 0.5f * (own != null ? own.clump : 2f), own != null ? own.normalBias : 0.75f));
                cmd.SetGlobalVector(CountId, new Vector4(owner.sunSeekSamples, owner.sunBlurSamples, own == null || own.soft ? 1f : 0f, shadows ? 1f : 0f));
                int cascades = d.shadows.mainLightShadowCascadesCount;
                cmd.SetGlobalVector(TileId, new Vector4(cascades > 1 ? 0.5f : 1f, cascades > 2 ? 0.5f : 1f, cascades, 0f));
                // Диск солнца не даёт блику стать острее самого себя. Подгонка та же, что в HDRP.
                float sharp = Mathf.Clamp01(1.35f / (1f + Mathf.Pow(1.15f * (0.0315f * angle + 0.4f), 2f)) - 0.11f);
                cmd.SetGlobalVector(SunLookId, new Vector4((1f - sharp) * (1f - sharp), 0f, 0f, 0f));
            }

            private static float Tan(float angle) => Mathf.Tan(0.5f * Mathf.Deg2Rad * angle);

            private static void Contact(CommandBuffer cmd, HdContactShadows set, HdSun own)
            {
                bool on = set.enabled.value && (own == null || own.contact);
                float end = set.maxDistance.value, fade = Mathf.Clamp(set.fadeDistance.value, 0.001f, Mathf.Max(end, 0.001f));
                cmd.SetGlobalVector(ContactId, new Vector4(on ? set.length.value : 0f, set.distanceScale.value, end, 1f / fade));
                cmd.SetGlobalVector(Contact2Id, new Vector4(Mathf.Min(set.minDistance.value, end), Mathf.Clamp(set.fadeInDistance.value, 1e-6f, Mathf.Max(end, 1e-6f)), set.bias.value * 0.01f, set.thickness.value * 10f));
                cmd.SetGlobalVector(Contact3Id, new Vector4(set.samples.value, set.opacity.value, 0f, 0f));
            }

            private static void FogNumbers(CommandBuffer cmd, HdFog set)
            {
                Color tint = set.tint.value, albedo = set.albedo.value;
                float high = Mathf.Max(0.01f, set.maximumHeight.value - set.baseHeight.value) * 0.144765f; // на этой высоте остаётся тысячная доля
                cmd.SetGlobalVector(TintId, new Vector4(tint.r, tint.g, tint.b, set.skyColour.value ? 1f : 0f));
                cmd.SetGlobalVector(FarId, new Vector4(set.skyNear.value, set.skyFar.value, set.skyBlur.value, set.maxDistance.value));
                cmd.SetGlobalVector(HeightId, new Vector4(set.enabled.value ? 1f / set.meanFreePath.value : 0f, set.baseHeight.value, 1f / high, high));
                cmd.SetGlobalVector(AlbedoId, new Vector4(albedo.r, albedo.g, albedo.b, set.anisotropy.value));
            }

            private void Lamps(CommandBuffer cmd, UniversalLightData lights)
            {
                int next = 0;
                for (int i = 0; i < lights.visibleLights.Length && next < lamps.Length; i++)
                {
                    if (i == lights.mainLightIndex) continue;
                    Light light = lights.visibleLights[i].light;
                    HdLamp own = null;
                    if (light != null) light.TryGetComponent(out own);
                    lamps[next++] = own != null ? new Vector4(own.radius, own.contact ? 1f : 0f, 1f, own.fog) : new Vector4(0.025f, 0f, 1f, 1f);
                }
                cmd.SetGlobalVectorArray(LampId, lamps);
            }

            public void Dispose()
            {
                CoreUtils.Destroy(fgd);
                fgd = null;
                HdLtc.Drop();
            }
        }

        /// <summary>Всё, что нужно аниме-шейдеру от кадра, в котором больше никого нет.</summary>
        private sealed class PortraitPass : ScriptableRenderPass
        {
            private class Data
            {
                public UniversalCameraData camera;
            }

            public PortraitPass() => profilingSampler = new ProfilingSampler("Musou Portrait");

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                using var builder = graph.AddUnsafePass<Data>("Musou Portrait", out Data data, profilingSampler);
                data.camera = frame.Get<UniversalCameraData>();
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) => SetupPass.Eye(CommandBufferHelpers.GetNativeCommandBuffer(context.cmd), d.camera));
            }
        }

        // ───────── Тени больших поверхностей ─────────

        private sealed class AreaShadowPass : ScriptableRenderPass
        {
            private const int Most = 8, Tiles = 2, Side = 1024;

            private static readonly int CountId = Shader.PropertyToID("_HdAreaCount"), AtId = Shader.PropertyToID("_HdAreaAt"), RightId = Shader.PropertyToID("_HdAreaRight"), UpId = Shader.PropertyToID("_HdAreaUp"), AheadId = Shader.PropertyToID("_HdAreaAhead");
            private static readonly int ColourId = Shader.PropertyToID("_HdAreaColour"), CardId = Shader.PropertyToID("_HdAreaCard"), MapInfoId = Shader.PropertyToID("_HdAreaMap"), MapId = Shader.PropertyToID("_HdAreaShadows");
            private static readonly ShaderTagId Tag = new ShaderTagId("DepthOnly");
            private const float Near = 0.05f, Wide = 130f; // угол карты: поверхность светит почти во все стороны перед собой

            private readonly Vector4[] at = new Vector4[Most], right = new Vector4[Most], up = new Vector4[Most], ahead = new Vector4[Most], colour = new Vector4[Most];
            private readonly Matrix4x4[] card = new Matrix4x4[Most];
            private Camera eye;

            private class Data
            {
                public AreaShadowPass pass;
                public int count;
                public readonly RendererListHandle[] lists = new RendererListHandle[Tiles * Tiles];
                public readonly Matrix4x4[] views = new Matrix4x4[Tiles * Tiles];
                public Matrix4x4 lens, view, proj;
                public int slices;
                public TextureHandle map;
            }

            public AreaShadowPass() => profilingSampler = new ProfilingSampler("Musou Area Shadows");

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var camera = frame.Get<UniversalCameraData>();
                var cull = frame.Get<CullContextData>();
                using var builder = graph.AddUnsafePass<Data>("Musou Area Shadows", out Data data, profilingSampler);
                data.pass = this;
                data.count = data.slices = 0;
                data.view = camera.GetViewMatrix();
                data.proj = camera.GetProjectionMatrix();
                data.lens = Matrix4x4.Perspective(Wide, 1f, Near, 100f);
                Vector3 from = camera.worldSpaceCameraPos;
                foreach (HdAreaLight light in HdAreaLight.All)
                {
                    if (data.count >= Most) break;
                    if (light.lumens <= 0f || (light.transform.position - from).sqrMagnitude > 200f * 200f) continue;
                    Transform t = light.transform;
                    bool tube = light.shape == HdAreaLight.Shape.Tube;
                    int i = data.count++, slice = -1;
                    if (light.shadows && !tube && data.slices < Tiles * Tiles)
                    {
                        if (eye == null)
                        {
                            eye = new GameObject("Musou Area Eye") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Camera>();
                            eye.enabled = false;
                        }
                        eye.transform.SetPositionAndRotation(t.position, t.rotation);
                        eye.fieldOfView = Wide;
                        eye.aspect = 1f;
                        eye.nearClipPlane = Near;
                        eye.farClipPlane = Mathf.Max(light.range, 1f);
                        eye.cullingMask = light.casts;
                        if (eye.TryGetCullingParameters(out ScriptableCullingParameters set))
                        {
                            set.cullingOptions = CullingOptions.None;
                            CullingResults seen = cull.Cull(ref set);
                            slice = data.slices++;
                            data.lists[slice] = graph.CreateRendererList(new RendererListDesc(Tag, seen, eye) { renderQueueRange = RenderQueueRange.opaque, sortingCriteria = SortingCriteria.CommonOpaque });
                            builder.UseRendererList(data.lists[slice]);
                            data.views[slice] = eye.worldToCameraMatrix;
                        }
                    }
                    Vector2 half = light.size * 0.5f;
                    at[i] = new Vector4(t.position.x, t.position.y, t.position.z, tube ? 1f : 0f);
                    right[i] = With(t.right, half.x);
                    up[i] = With(t.up, tube ? 0f : half.y);
                    ahead[i] = With(t.forward, slice);
                    colour[i] = light.Luminance;
                    if (slice < 0) continue;
                    Matrix4x4 clip = GL.GetGPUProjectionMatrix(data.lens, false) * data.views[slice]; // из −1…1 в 0…1 вширь и ввысь, глубину не трогаем
                    card[i] = Matrix4x4.TRS(new Vector3(0.5f, 0.5f, 0f), Quaternion.identity, new Vector3(0.5f, 0.5f, 1f)) * clip;
                }
                var desc = new TextureDesc(Side * Tiles, Side * Tiles) { name = "Musou Area Shadows", format = GraphicsFormat.D32_SFloat, clearBuffer = true, filterMode = FilterMode.Bilinear, isShadowMap = true };
                data.map = graph.CreateTexture(desc);
                builder.UseTexture(data.map, AccessFlags.WriteAll);
                builder.SetGlobalTextureAfterPass(data.map, MapId);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) => d.pass.Run(CommandBufferHelpers.GetNativeCommandBuffer(context.cmd), d));
            }

            private static Vector4 With(Vector3 v, float w) => new Vector4(v.x, v.y, v.z, w);

            private void Run(CommandBuffer cmd, Data d)
            {
                cmd.SetRenderTarget(d.map);
                cmd.ClearRenderTarget(true, false, Color.clear);
                cmd.SetGlobalDepthBias(1f, 2f);
                for (int i = 0; i < d.slices; i++)
                {
                    cmd.SetViewport(new Rect(i % Tiles * Side, i / Tiles * Side, Side, Side));
                    cmd.SetViewProjectionMatrices(d.views[i], d.lens);
                    cmd.DrawRendererList(d.lists[i]);
                }
                cmd.SetGlobalDepthBias(0f, 0f);
                cmd.SetViewProjectionMatrices(d.view, d.proj);
                cmd.SetGlobalFloat(CountId, d.count);
                cmd.SetGlobalVectorArray(AtId, at);
                cmd.SetGlobalVectorArray(RightId, right);
                cmd.SetGlobalVectorArray(UpId, up);
                cmd.SetGlobalVectorArray(AheadId, ahead);
                cmd.SetGlobalVectorArray(ColourId, colour);
                cmd.SetGlobalMatrixArray(CardId, card);
                cmd.SetGlobalVector(MapInfoId, new Vector4(1f / (Side * Tiles), 1f / Tiles, Near, 0f));
            }

            public void Dispose()
            {
                if (eye != null) CoreUtils.Destroy(eye.gameObject);
                eye = null;
            }
        }

        // ───────── Тень солнца по экрану ─────────

        /// <summary>
        /// 1 — тень солнца уже посчитана по экрану. Именно число, а не слово шейдера: вариант _MAIN_LIGHT_SHADOWS_SCREEN сборка выбрасывает,
        /// раз в рендерере нет родного Screen Space Shadows, и в собранной игре тень по экрану считалась бы, но никем не читалась.
        /// </summary>
        private static readonly int OnScreenId = Shader.PropertyToID("_HdSunOnScreen");

        private sealed class SunShadowPass : ScriptableRenderPass
        {
            private static readonly int ShadowId = Shader.PropertyToID("_ScreenSpaceShadowmapTexture");

            private readonly HdFeature owner;

            private class Data
            {
                public Material screen;
                public TextureHandle target;
            }

            public SunShadowPass(HdFeature owner)
            {
                this.owner = owner;
                profilingSampler = new ProfilingSampler("Musou Sun Shadow");
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var camera = frame.Get<UniversalCameraData>();
                var resources = frame.Get<UniversalResourceData>();
                var desc = new TextureDesc(camera.scaledWidth, camera.scaledHeight) { name = "_ScreenSpaceShadowmapTexture", format = GraphicsFormat.R8_UNorm, filterMode = FilterMode.Point };
                using var builder = graph.AddUnsafePass<Data>("Musou Sun Shadow", out Data data, profilingSampler);
                data.screen = owner.screen;
                data.target = graph.CreateTexture(desc);
                builder.UseTexture(data.target, AccessFlags.WriteAll);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.UseTexture(resources.cameraNormalsTexture);
                if (resources.mainShadowsTexture.IsValid()) builder.UseTexture(resources.mainShadowsTexture);
                builder.SetGlobalTextureAfterPass(data.target, ShadowId);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) =>
                {
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    cmd.SetRenderTarget(d.target, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
                    cmd.DrawProcedural(Matrix4x4.identity, d.screen, 0, MeshTopology.Triangles, 3);
                    cmd.SetGlobalFloat(OnScreenId, 1f);
                });
            }
        }

        /// <summary>Прозрачное тени по экрану взять не может: возвращаем ему карту.</summary>
        private sealed class SunShadowEndPass : ScriptableRenderPass
        {
            private class Data { }

            public SunShadowEndPass() => profilingSampler = new ProfilingSampler("Musou Sun Shadow End");

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                using var builder = graph.AddUnsafePass<Data>("Musou Sun Shadow End", out Data _, profilingSampler);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) =>
                {
                    context.cmd.SetGlobalFloat(OnScreenId, 0f);
                });
            }
        }

        // ───────── Кожа ─────────

        private sealed class SkinPass : ScriptableRenderPass
        {
            public static readonly int LightId = Shader.PropertyToID("_HdSkinLight");
            private static readonly int RawId = Shader.PropertyToID("_HdSkinRaw"), LookId = Shader.PropertyToID("_HdSkinLook");
            private static readonly ShaderTagId Tag = new ShaderTagId("HdSkinLight");

            private readonly HdFeature owner;

            private class Data
            {
                public Material screen;
                public TextureHandle raw, depth, target;
                public RendererListHandle list;
                public Vector4 look;
            }

            public SkinPass(HdFeature owner)
            {
                this.owner = owner;
                profilingSampler = new ProfilingSampler("Musou Skin");
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var camera = frame.Get<UniversalCameraData>();
                var resources = frame.Get<UniversalResourceData>();
                var rendering = frame.Get<UniversalRenderingData>();
                var set = VolumeManager.instance.stack.GetComponent<HdSkin>();
                var desc = new TextureDesc(camera.scaledWidth, camera.scaledHeight) { name = "Musou Skin Raw", format = GraphicsFormat.R16G16B16A16_SFloat, clearBuffer = true, clearColor = Color.clear, filterMode = FilterMode.Point };
                using var builder = graph.AddUnsafePass<Data>("Musou Skin", out Data data, profilingSampler);
                data.screen = owner.screen;
                data.raw = graph.CreateTexture(desc);
                desc.name = "_HdSkinLight";
                data.target = graph.CreateTexture(desc);
                data.depth = graph.CreateTexture(new TextureDesc(camera.scaledWidth, camera.scaledHeight) { name = "Musou Skin Depth", format = GraphicsFormat.D32_SFloat, clearBuffer = true });
                data.list = graph.CreateRendererList(new RendererListDesc(Tag, rendering.cullResults, camera.camera) { renderQueueRange = RenderQueueRange.opaque, sortingCriteria = SortingCriteria.CommonOpaque });
                data.look = new Vector4(2f / camera.GetProjectionMatrix().m11, set.samples.value, 0f, 0f);
                builder.UseTexture(data.raw, AccessFlags.ReadWrite);
                builder.UseTexture(data.depth, AccessFlags.WriteAll);
                builder.UseTexture(data.target, AccessFlags.WriteAll);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.UseRendererList(data.list);
                builder.UseAllGlobalTextures(true);
                builder.SetGlobalTextureAfterPass(data.target, LightId);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) =>
                {
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    cmd.SetRenderTarget(d.raw, d.depth);
                    cmd.ClearRenderTarget(true, true, Color.clear);
                    cmd.DrawRendererList(d.list);
                    cmd.SetGlobalTexture(RawId, d.raw);
                    cmd.SetGlobalVector(LookId, d.look);
                    cmd.SetRenderTarget(d.target);
                    cmd.ClearRenderTarget(false, true, Color.clear);
                    cmd.DrawProcedural(Matrix4x4.identity, d.screen, 5, MeshTopology.Triangles, 3);
                });
            }
        }

        // ───────── Туман ─────────

        private sealed class FogPass : ScriptableRenderPass
        {
            private static readonly int BoxId = Shader.PropertyToID("_HdFogBox"), GridId = Shader.PropertyToID("_HdFogGrid"), VolumeId = Shader.PropertyToID("_HdFogVolume"), OutId = Shader.PropertyToID("_FogOut"), InId = Shader.PropertyToID("_FogIn"), PastId = Shader.PropertyToID("_FogPast");
            private static readonly int PastProjId = Shader.PropertyToID("_FogPastViewProj"), PastEyeId = Shader.PropertyToID("_FogPastEye"), PastAheadId = Shader.PropertyToID("_FogPastAhead"), ShiftId = Shader.PropertyToID("_FogShift"), SunId = Shader.PropertyToID("_FogSun");
            private static readonly int MistCountId = Shader.PropertyToID("_FogMistCount"), MistBoxId = Shader.PropertyToID("_FogMistBox"), MistLookId = Shader.PropertyToID("_FogMistLook"), MistEdgeId = Shader.PropertyToID("_FogMistEdge");
            private const int Mists = 16;

            private readonly HdFeature owner;
            private readonly Dictionary<Camera, Memory> kept = new Dictionary<Camera, Memory>();
            private readonly Matrix4x4[] boxes = new Matrix4x4[Mists];
            private readonly Vector4[] looks = new Vector4[Mists], edges = new Vector4[Mists];

            /// <summary>Что камера помнит о прошлом кадре: от этого туман ровный, а не зернистый.</summary>
            private sealed class Memory
            {
                public RenderTexture now, before, sum;
                public Matrix4x4 proj;
                public Vector3 at, ahead;
                public int frame = -10;

                public void Drop()
                {
                    CoreUtils.Destroy(now);
                    CoreUtils.Destroy(before);
                    CoreUtils.Destroy(sum);
                }
            }

            private class Data
            {
                public FogPass pass;
                public UniversalCameraData camera;
                public UniversalLightData lights;
                public TextureHandle colour;
            }

            public FogPass(HdFeature owner)
            {
                this.owner = owner;
                profilingSampler = new ProfilingSampler("Musou Fog");
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                using var builder = graph.AddUnsafePass<Data>("Musou Fog", out Data data, profilingSampler);
                data.pass = this;
                data.camera = frame.Get<UniversalCameraData>();
                data.lights = frame.Get<UniversalLightData>();
                data.colour = resources.activeColorTexture;
                builder.UseTexture(data.colour, AccessFlags.ReadWrite);
                builder.UseTexture(resources.cameraDepthTexture);
                if (resources.mainShadowsTexture.IsValid()) builder.UseTexture(resources.mainShadowsTexture);
                if (resources.additionalShadowsTexture.IsValid()) builder.UseTexture(resources.additionalShadowsTexture);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) => d.pass.Run(CommandBufferHelpers.GetNativeCommandBuffer(context.cmd), d));
            }

            private void Run(CommandBuffer cmd, Data d)
            {
                var set = VolumeManager.instance.stack.GetComponent<HdFog>();
                bool deep = set.volumetric.value && owner.Fog != null && SystemInfo.supportsComputeShaders;
                if (deep) Volume(cmd, d, set);
                else
                {
                    cmd.SetGlobalVector(BoxId, new Vector4(0f, set.depth.value, 2f, set.slices.value));
                    cmd.SetGlobalTexture(VolumeId, CoreUtils.blackVolumeTexture);
                }
                cmd.SetRenderTarget(d.colour, RenderBufferLoadAction.Load, RenderBufferStoreAction.Store);
                cmd.DrawProcedural(Matrix4x4.identity, owner.screen, 1, MeshTopology.Triangles, 3);
            }

            private void Volume(CommandBuffer cmd, Data d, HdFog set)
            {
                UniversalCameraData camera = d.camera;
                int wide = Mathf.CeilToInt((float)camera.scaledWidth / set.cell.value), high = Mathf.CeilToInt((float)camera.scaledHeight / set.cell.value), slices = set.slices.value;
                if (!kept.TryGetValue(camera.camera, out Memory past)) kept[camera.camera] = past = new Memory();
                if (past.now == null || past.now.width != wide || past.now.height != high || past.now.volumeDepth != slices)
                {
                    past.Drop();
                    past.now = Volume(wide, high, slices, "Musou Fog Now");
                    past.before = Volume(wide, high, slices, "Musou Fog Before");
                    past.sum = Volume(wide, high, slices, "Musou Fog");
                    past.frame = -10;
                }
                (past.now, past.before) = (past.before, past.now);
                bool follow = Time.frameCount - past.frame <= 2 && set.smooth.value > 0f;
                Matrix4x4 view = camera.GetViewMatrix(), proj = GL.GetGPUProjectionMatrix(camera.camera.nonJitteredProjectionMatrix, false) * view;

                cmd.SetGlobalVector(BoxId, new Vector4(1f, set.depth.value, 2f, slices));
                cmd.SetGlobalVector(GridId, HdFeature.Size(wide, high));
                Light sun = Sun(d.lights);
                float sunPower = sun == null ? 0f : sun.TryGetComponent(out HdSun own) ? own.fog : 1f;
                ComputeShader fog = owner.Fog;
                cmd.SetComputeVectorParam(fog, SunId, new Vector4(sunPower, set.lamps.value ? 1f : 0f, 0f, 0f));
                int f = Time.frameCount % 1024;
                cmd.SetComputeVectorParam(fog, ShiftId, follow ? new Vector4(Halton(f, 2) - 0.5f, Halton(f, 3) - 0.5f, Halton(f, 5) - 0.5f, 0f) : Vector4.zero);
                cmd.SetComputeMatrixParam(fog, PastProjId, past.proj);
                cmd.SetComputeVectorParam(fog, PastEyeId, new Vector4(past.at.x, past.at.y, past.at.z, follow ? set.smooth.value : 0f));
                cmd.SetComputeVectorParam(fog, PastAheadId, past.ahead);

                int mists = 0;
                foreach (HdMist mist in HdMist.All)
                {
                    if (mists == Mists) break;
                    Transform t = mist.transform;
                    boxes[mists] = Matrix4x4.TRS(t.position, t.rotation, Vector3.Max(mist.size, Vector3.one * 0.01f)).inverse;
                    looks[mists] = new Vector4(mist.albedo.r, mist.albedo.g, mist.albedo.b, 1f / Mathf.Max(mist.meanFreePath, 0.1f));
                    edges[mists++] = new Vector4(mist.edge, mist.edge, mist.edge, mist.ball ? 1f : 0f);
                }
                cmd.SetComputeFloatParam(fog, MistCountId, mists);
                cmd.SetComputeMatrixArrayParam(fog, MistBoxId, boxes);
                cmd.SetComputeVectorArrayParam(fog, MistLookId, looks);
                cmd.SetComputeVectorArrayParam(fog, MistEdgeId, edges);

                int light = fog.FindKernel("Scatter"), sum = fog.FindKernel("Gather");
                cmd.SetComputeTextureParam(fog, light, OutId, past.now);
                cmd.SetComputeTextureParam(fog, light, PastId, past.before);
                cmd.DispatchCompute(fog, light, (wide + 7) / 8, (high + 7) / 8, slices);
                cmd.SetComputeTextureParam(fog, sum, InId, past.now);
                cmd.SetComputeTextureParam(fog, sum, OutId, past.sum);
                cmd.DispatchCompute(fog, sum, (wide + 7) / 8, (high + 7) / 8, 1);
                cmd.SetGlobalTexture(VolumeId, past.sum);

                past.proj = proj;
                past.at = camera.worldSpaceCameraPos;
                past.ahead = -view.GetRow(2);
                past.frame = Time.frameCount;
            }

            private static float Halton(int i, int b)
            {
                float f = 1f, r = 0f;
                for (i++; i > 0; i /= b)
                {
                    f /= b;
                    r += f * (i % b);
                }
                return r;
            }

            private static RenderTexture Volume(int wide, int high, int deep, string name)
            {
                var made = new RenderTexture(wide, high, 0, GraphicsFormat.R16G16B16A16_SFloat) { name = name, dimension = TextureDimension.Tex3D, volumeDepth = deep, enableRandomWrite = true, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                made.Create();
                return made;
            }

            public void Dispose()
            {
                foreach (Memory past in kept.Values) past.Drop();
                kept.Clear();
            }
        }

        // ───────── Размытие вблизи ─────────

        private sealed class NearBlurPass : ScriptableRenderPass
        {
            private static readonly int FrameId = Shader.PropertyToID("_HdFrame"), NearId = Shader.PropertyToID("_HdNear");

            private readonly HdFeature owner;

            private class Data
            {
                public Material screen;
                public TextureHandle from, to;
                public Vector4 look;
            }

            public NearBlurPass(HdFeature owner)
            {
                this.owner = owner;
                profilingSampler = new ProfilingSampler("Musou Near Blur");
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                var set = VolumeManager.instance.stack.GetComponent<HdNearBlur>();
                TextureDesc desc = graph.GetTextureDesc(resources.activeColorTexture);
                desc.name = "Musou Near Blur";
                desc.clearBuffer = false;
                using var builder = graph.AddUnsafePass<Data>("Musou Near Blur", out Data data, profilingSampler);
                data.screen = owner.screen;
                data.from = resources.activeColorTexture;
                data.to = graph.CreateTexture(desc);
                data.look = new Vector4(set.from.value, set.to.value, set.blur.value, set.samples.value);
                builder.UseTexture(data.from);
                builder.UseTexture(data.to, AccessFlags.WriteAll);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) =>
                {
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    cmd.SetGlobalTexture(FrameId, d.from);
                    cmd.SetGlobalVector(NearId, d.look);
                    cmd.SetRenderTarget(d.to);
                    cmd.DrawProcedural(Matrix4x4.identity, d.screen, 6, MeshTopology.Triangles, 3);
                });
                resources.cameraColor = data.to;
            }
        }

        // ───────── Автоэкспозиция ─────────

        private sealed class EyePass : ScriptableRenderPass
        {
            private const int Bins = 128;
            private const float Lowest = -9f, Span = 32f; // EV, которые вообще различаем

            private static readonly int FrameId = Shader.PropertyToID("_EyeFrame"), BinsId = Shader.PropertyToID("_EyeBins"), InfoId = Shader.PropertyToID("_EyeInfo");

            private readonly HdFeature owner;
            private GraphicsBuffer bins;
            private Volume volume;
            private ExposureVolume exposure;
            private float seen = float.NaN, now = float.NaN;
            private bool waiting;
            private Vector2 part; // запоминаем в кадре: ответ видеокарты приходит и тогда, когда громкостей сцены уже нет

            private class Data
            {
                public EyePass pass;
                public TextureHandle frame;
                public Vector4 info;
            }

            public EyePass(HdFeature owner)
            {
                this.owner = owner;
                profilingSampler = new ProfilingSampler("Musou Eye");
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                var camera = frame.Get<UniversalCameraData>();
                var set = VolumeManager.instance.stack.GetComponent<HdAutoExposure>();
                part = set.part.value * 0.01f;
                Adapt(set);
                using var builder = graph.AddUnsafePass<Data>("Musou Eye", out Data data, profilingSampler);
                data.pass = this;
                data.frame = resources.activeColorTexture;
                data.info = new Vector4(camera.scaledWidth / 2, camera.scaledHeight / 2, Lowest, Bins / Span);
                builder.UseTexture(data.frame);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) => d.pass.Run(CommandBufferHelpers.GetNativeCommandBuffer(context.cmd), d));
            }

            private void Run(CommandBuffer cmd, Data d)
            {
                bins ??= new GraphicsBuffer(GraphicsBuffer.Target.Structured, Bins, 4);
                if (waiting) return;
                ComputeShader eye = owner.Eye;
                int clear = eye.FindKernel("Clear"), count = eye.FindKernel("Count");
                cmd.SetComputeVectorParam(eye, InfoId, d.info);
                cmd.SetComputeBufferParam(eye, clear, BinsId, bins);
                cmd.DispatchCompute(eye, clear, 1, 1, 1);
                cmd.SetComputeBufferParam(eye, count, BinsId, bins);
                cmd.SetComputeTextureParam(eye, count, FrameId, d.frame);
                cmd.DispatchCompute(eye, count, ((int)d.info.x + 7) / 8, ((int)d.info.y + 7) / 8, 1);
                waiting = true;
                cmd.RequestAsyncReadback(bins, Read);
            }

            /// <summary>Средняя яркость, если отбросить самое тёмное и самое светлое.</summary>
            private void Read(AsyncGPUReadbackRequest request)
            {
                waiting = false;
                if (request.hasError) return;
                var got = request.GetData<uint>();
                double all = 0, sum = 0, weight = 0, passed = 0;
                for (int i = 0; i < Bins; i++) all += got[i];
                if (all < 1) return;
                for (int i = 0; i < Bins; i++)
                {
                    double from = System.Math.Max(passed, all * part.x), to = System.Math.Min(passed + got[i], all * part.y);
                    passed += got[i];
                    if (to <= from) continue;
                    sum += (to - from) * (Lowest + (i + 0.5f) * Span / Bins);
                    weight += to - from;
                }
                if (weight > 0) seen = (float)(sum / weight);
            }

            private void Adapt(HdAutoExposure set)
            {
                if (float.IsNaN(seen)) return;
                float aim = Mathf.Clamp(seen, set.least.value, set.most.value) - set.compensation.value;
                if (float.IsNaN(now)) now = aim;
                float speed = aim > now ? set.toLight.value : set.toDark.value;
                now = aim + (now - aim) * Mathf.Exp(-speed * Time.deltaTime);
                if (volume == null)
                {
                    volume = new GameObject("Musou Eye") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Volume>();
                    volume.isGlobal = true;
                    volume.priority = 1000f;
                    exposure = volume.profile.Add<ExposureVolume>(true);
                }
                exposure.fixedExposure.value = now + 0.263f; // делитель 1,2 из формулы HDRP
            }

            public void Dispose()
            {
                bins?.Dispose();
                bins = null;
                if (volume != null) CoreUtils.Destroy(volume.gameObject);
                volume = null;
            }
        }

        // ───────── Плитки движения для HdMotionBlur.shader ─────────

        private sealed class MotionPass : ScriptableRenderPass
        {
            private const float Longest = 200f; // точек, предел следа, как в HDRP

            private static readonly int FromId = Shader.PropertyToID("_MotionFrom"), TilesFromId = Shader.PropertyToID("_TilesFrom"), TilesToId = Shader.PropertyToID("_TilesTo");
            private static readonly int MotionSizeId = Shader.PropertyToID("_MotionSize"), InfoId = Shader.PropertyToID("_TileInfo"), LookId = Shader.PropertyToID("_MotionLook");
            private static readonly int TilesId = Shader.PropertyToID("_HdMotionTiles"), HdLookId = Shader.PropertyToID("_HdMotionLook"), HdInfoId = Shader.PropertyToID("_HdMotionTileInfo");

            private readonly HdFeature owner;

            private class Data
            {
                public ComputeShader shader;
                public TextureHandle motion, tiles, around;
                public Vector4 size, info, look;
            }

            public MotionPass(HdFeature owner)
            {
                this.owner = owner;
                profilingSampler = new ProfilingSampler("Musou Motion Tiles");
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var camera = frame.Get<UniversalCameraData>();
                var resources = frame.Get<UniversalResourceData>();
                if (!resources.motionVectorColor.IsValid()) return;
                // Плитка около сороковой доли высоты: такой след и видно, и поймать его хватает соседей.
                float side = Mathf.Max(16f, Mathf.Ceil(camera.scaledHeight / 27f));
                int wide = Mathf.CeilToInt(camera.scaledWidth / side), high = Mathf.CeilToInt(camera.scaledHeight / side);
                float across = new Vector2(camera.camera.pixelWidth, camera.camera.pixelHeight).magnitude;
                var desc = new TextureDesc(wide, high) { name = "Musou Motion Tiles", format = GraphicsFormat.R16G16B16A16_SFloat, enableRandomWrite = true, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                using var builder = graph.AddUnsafePass<Data>("Musou Motion Tiles", out Data data, profilingSampler);
                data.shader = owner.Motion;
                data.motion = resources.motionVectorColor;
                data.tiles = builder.CreateTransientTexture(desc);
                data.around = graph.CreateTexture(desc);
                data.size = Size(camera.scaledWidth, camera.scaledHeight);
                data.info = new Vector4(wide, high, side, 0f);
                data.look = new Vector4(VolumeManager.instance.stack.GetComponent<MotionBlur>().intensity.value, Longest / across, across, 0f);
                builder.UseTexture(data.motion);
                builder.UseTexture(data.around, AccessFlags.WriteAll);
                builder.SetGlobalTextureAfterPass(data.around, TilesId);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) =>
                {
                    CommandBuffer cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
                    int tiles = d.shader.FindKernel("Tiles"), around = d.shader.FindKernel("Around");
                    cmd.SetComputeVectorParam(d.shader, MotionSizeId, d.size);
                    cmd.SetComputeVectorParam(d.shader, InfoId, d.info);
                    cmd.SetComputeVectorParam(d.shader, LookId, d.look);
                    cmd.SetComputeTextureParam(d.shader, tiles, FromId, d.motion);
                    cmd.SetComputeTextureParam(d.shader, tiles, TilesToId, d.tiles);
                    cmd.DispatchCompute(d.shader, tiles, (int)d.info.x, (int)d.info.y, 1);
                    cmd.SetComputeTextureParam(d.shader, around, TilesFromId, d.tiles);
                    cmd.SetComputeTextureParam(d.shader, around, TilesToId, d.around);
                    cmd.DispatchCompute(d.shader, around, ((int)d.info.x + 7) / 8, ((int)d.info.y + 7) / 8, 1);
                    cmd.SetGlobalVector(HdLookId, d.look);
                    cmd.SetGlobalVector(HdInfoId, new Vector4(d.info.x, d.info.y, 1f / d.info.x, 1f / d.info.y));
                });
            }
        }

        // ───────── Поверх готового кадра ─────────

        private sealed class AfterPass : ScriptableRenderPass
        {
            private class Data
            {
                public Camera camera;
                public TextureHandle frame;
                public RenderTextureDescriptor desc;
                public int width, height;
                public MaterialPropertyBlock block;
            }

            private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

            public AfterPass() => profilingSampler = new ProfilingSampler("Musou After Post");

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                var camera = frame.Get<UniversalCameraData>();
                TextureDesc desc = graph.GetTextureDesc(resources.activeColorTexture);
                using var builder = graph.AddUnsafePass<Data>("Musou After Post", out Data data, profilingSampler);
                data.camera = camera.camera;
                data.frame = resources.activeColorTexture;
                data.width = desc.width;
                data.height = desc.height;
                data.desc = new RenderTextureDescriptor(desc.width, desc.height, desc.format, 0);
                data.block = block;
                builder.UseTexture(data.frame, AccessFlags.ReadWrite);
                if (resources.cameraDepthTexture.IsValid()) builder.UseTexture(resources.cameraDepthTexture);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) =>
                {
                    foreach (FramePass pass in FramePass.All)
                    {
                        if (!pass.Wants(d.camera)) continue;
                        d.block.Clear();
                        pass.Execute(new FrameContext { cmd = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd), camera = d.camera, frame = d.frame, desc = d.desc, width = d.width, height = d.height, block = d.block });
                    }
                });
            }
        }
    }
}
