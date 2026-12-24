using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Musou.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Musou.EditorTools
{
    /// <summary>
    /// Переводит проект на URP: создаёт ассет и рендерер, собирает профили с числами из HDRP, чинит материалы, префабы и сцены.
    /// Запускается сам, пока рядом лежит urp.pending.txt, дальше только из меню Musou/URP.
    /// </summary>
    public static class HdSetup
    {
        private const string Root = "Assets/Settings/Urp", AssetPath = Root + "/MusouUrp.asset", RendererPath = Root + "/MusouRenderer.asset", SkyPath = Root + "/MusouSky.mat", PlainPath = Root + "/MusouDefault.mat";
        private const string Pending = "Assets/Rendering/Editor/urp.pending.txt", LogPath = "Logs/UrpSetup.log";
        private const float Ev = 0.263f; // HDRP делит экспозицию ещё на 1,2
        private const float BloomShare = 0.0867f; // 2^0,12 − 1: доля свечения в HDRP

        private static readonly StringBuilder Report = new StringBuilder();

        [InitializeOnLoadMethod]
        private static void RunOnce()
        {
            if (File.Exists(Pending)) EditorApplication.update += Wait;
        }

        private static void Wait()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= Wait;
            if (!File.Exists(Pending)) return;
            AssetDatabase.DeleteAsset(Pending);
            All();
        }

        [MenuItem("Musou/URP/Настроить всё заново")]
        private static void All()
        {
            Report.Clear();
            Step("pipeline", Pipeline);
            Step("profiles", Profiles);
            Step("materials", Materials);
            Step("prefabs", Prefabs);
            Step("scenes", Scenes);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs");
            File.WriteAllText(LogPath, Report.ToString());
            Debug.Log("[URP] " + Report);
        }

        private static void Step(string name, Action work)
        {
            try
            {
                work();
                Report.AppendLine(name + " OK");
            }
            catch (Exception e)
            {
                Report.AppendLine(name + " FAILED " + e);
                Debug.LogException(e);
            }
        }

        // ───────── Ассет и рендерер ─────────

        private static void Pipeline()
        {
            Directory.CreateDirectory(Root);
            AssetDatabase.Refresh();
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(data, RendererPath);
                data.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(Root + "/MusouPostProcess.asset");
            }
            data.renderingMode = RenderingMode.ForwardPlus;
            data.depthPrimingMode = DepthPrimingMode.Auto;
            data.shadowTransparentReceive = true;

            var ao = Feature<ScreenSpaceAmbientOcclusion>(data, "Затенение в углах");
            Set(ao, "m_Settings.Mode", (int)ScreenSpaceAmbientOcclusionMode.GTAO);
            Set(ao, "m_Settings.UseComputeShader", true);
            var decals = Feature<DecalRendererFeature>(data, "Наклейки");
            Set(decals, "m_Settings.technique", 1); // DBuffer
            Set(decals, "m_Settings.maxDrawDistance", 1000f);
            Set(decals, "m_Settings.dBufferSettings.surfaceData", 2); // цвет, нормаль, глянец
            Feature<HdFeature>(data, "Свет и туман как в HDRP");
            EditorUtility.SetDirty(data);

            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetPath);
            if (asset == null)
            {
                asset = UniversalRenderPipelineAsset.Create(data);
                AssetDatabase.CreateAsset(asset, AssetPath);
            }
            Set(asset, "m_HDRColorBufferPrecision", (int)HDRColorBufferPrecision._64Bits);
            Set(asset, "m_SupportsHDR", true);
            Set(asset, "m_MSAA", 1);
            Set(asset, "m_RequireDepthTexture", true);
            Set(asset, "m_RequireOpaqueTexture", false);
            Set(asset, "m_MainLightShadowsSupported", true);
            Set(asset, "m_MainLightShadowmapResolution", 2048); // три каскада по 1024
            Set(asset, "m_AdditionalLightsRenderingMode", (int)LightRenderingMode.PerPixel);
            Set(asset, "m_AdditionalLightShadowsSupported", true);
            Set(asset, "m_AdditionalLightsShadowmapResolution", 4096);
            Set(asset, "m_AdditionalLightsShadowResolutionTierLow", 256);
            Set(asset, "m_AdditionalLightsShadowResolutionTierMedium", 512);
            Set(asset, "m_AdditionalLightsShadowResolutionTierHigh", 512);
            Set(asset, "m_ShadowDistance", 220f);
            Set(asset, "m_ShadowCascadeCount", 3);
            Set(asset, "m_Cascade3Split", new Vector2(0.09f, 0.33f));
            Set(asset, "m_CascadeBorder", 0.05f);
            Set(asset, "m_ShadowDepthBias", 0.4f);
            Set(asset, "m_ShadowNormalBias", 0.3f);
            Set(asset, "m_SoftShadowsSupported", true);
            Set(asset, "m_SoftShadowQuality", (int)SoftShadowQuality.Medium);
            Set(asset, "m_ConservativeEnclosingSphere", true);
            Set(asset, "m_SupportsLightCookies", false);
            Set(asset, "m_SupportsLightLayers", false);
            Set(asset, "m_MixedLightingSupported", false);
            Set(asset, "m_ReflectionProbeBlending", false);
            Set(asset, "m_ColorGradingMode", (int)ColorGradingMode.HighDynamicRange);
            Set(asset, "m_ColorGradingLutSize", 33);
            Set(asset, "m_EnableLODCrossFade", false);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();

            GraphicsSettings.defaultRenderPipeline = asset;
            int now = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(now, false);

            // Экспозиция URP выключена по умолчанию у перенесённых проектов.
            if (GraphicsSettings.TryGetRenderPipelineSettings(out URPExposureSettings exposure))
            {
                typeof(URPExposureSettings).GetProperty("UseExposure").GetSetMethod(true).Invoke(exposure, new object[] { true });
                Report.AppendLine("exposure " + exposure.UseExposure);
            }
            else Report.AppendLine("no exposure settings");

            Shader sky = Shader.Find("Musou/HD Sky"), lit = Shader.Find("Musou/HD Lit");
            if (AssetDatabase.LoadAssetAtPath<Material>(SkyPath) == null) AssetDatabase.CreateAsset(new Material(sky), SkyPath);
            var plain = AssetDatabase.LoadAssetAtPath<Material>(PlainPath);
            if (plain == null)
            {
                plain = new Material(lit);
                plain.SetColor("_BaseColor", new Color(0.735f, 0.735f, 0.735f)); // как DefaultHDMaterial
                AssetDatabase.CreateAsset(plain, PlainPath);
            }
        }

        private static T Feature<T>(ScriptableRendererData data, string name) where T : ScriptableRendererFeature
        {
            if (data.TryGetRendererFeature(out T found)) return found;
            var made = ScriptableObject.CreateInstance<T>();
            made.name = name;
            AssetDatabase.AddObjectToAsset(made, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(made, out string _, out long id);
            var link = new SerializedObject(data);
            SerializedProperty list = link.FindProperty("m_RendererFeatures"), map = link.FindProperty("m_RendererFeatureMap");
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = made;
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
            link.ApplyModifiedPropertiesWithoutUndo();
            return made;
        }

        private static void Set(Object target, string path, object value)
        {
            var link = new SerializedObject(target);
            SerializedProperty property = link.FindProperty(path);
            if (property == null)
            {
                Report.AppendLine("no property " + target.GetType().Name + "." + path);
                return;
            }
            switch (value)
            {
                case bool b: property.boolValue = b; break;
                case float f: property.floatValue = f; break;
                case Vector3 v: property.vector3Value = v; break;
                case int i:
                    if (property.propertyType == SerializedPropertyType.Enum) property.intValue = i;
                    else property.intValue = i;
                    break;
            }
            link.ApplyModifiedPropertiesWithoutUndo();
        }

        // ───────── Профили: числа те же, что были в HDRP ─────────

        private struct Look
        {
            public Color top, middle, bottom, tint;
            public float sky, diffusion, path, low, high, far, exposure, contrast, saturation;
        }

        private static readonly Dictionary<string, Look> Looks = new Dictionary<string, Look>
        {
            ["Assets/Levels/Shore/ShoreLook.asset"] = new Look
            {
                top = new Color(0.5f, 0.54f, 0.58f), middle = new Color(0.66f, 0.69f, 0.71f), bottom = new Color(0.46f, 0.49f, 0.51f), sky = 13.2f, diffusion = 1.2f,
                tint = new Color(0.93f, 0.97f, 1f), path = 330f, low = -22f, high = 130f, far = 3000f, exposure = 12.75f, contrast = 14f, saturation = -6f,
            },
            ["Assets/Scenes/BasaltBlockout/Settings/BasaltLook.asset"] = new Look
            {
                top = new Color(0.395881f, 0.583831f, 0.82098f), middle = new Color(0.797738f, 0.886004f, 0.977692f), bottom = new Color(0.735357f, 0.728732f, 0.715241f), sky = 13.65f, diffusion = 1.6f,
                tint = new Color(0.94f, 0.97f, 1.06f), path = 210f, low = -9f, high = 150f, far = 2500f, exposure = 14.15f, contrast = 18f, saturation = 16f,
            },
        };

        private static void Profiles()
        {
            foreach (KeyValuePair<string, Look> pair in Looks) MakeLook(AssetDatabase.LoadAssetAtPath<VolumeProfile>(pair.Key), pair.Value);

            // Пробные сцены: атмосфера, объёмный туман, глаз сам привыкает к свету.
            var test = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SkyandFogSettingsProfile.asset");
            var sky = Part<HdSky>(test);
            sky.kind.Override(HdSkyKind.Atmosphere);
            sky.ground.Override(new Color(0.1226f, 0.1044f, 0.0931f));
            sky.disk.Override(true);
            var fog = Part<HdFog>(test);
            fog.enabled.Override(true);
            fog.volumetric.Override(true);
            fog.anisotropy.Override(0.65f);
            fog.meanFreePath.Override(400f);
            var eye = Part<HdAutoExposure>(test);
            eye.enabled.Override(true);
            eye.least.Override(2f);
            eye.most.Override(14f);
            Part<ExposureVolume>(test).fixedExposure.Override(14f + Ev);
            Common(test, 0f, 0f);
            Part<Tonemapping>(test).mode.Override(TonemappingMode.ACES);
        }

        private static void MakeLook(VolumeProfile profile, Look look)
        {
            var sky = Part<HdSky>(profile);
            sky.kind.Override(HdSkyKind.Gradient);
            sky.top.Override(look.top);
            sky.middle.Override(look.middle);
            sky.bottom.Override(look.bottom);
            sky.diffusion.Override(look.diffusion);
            sky.exposure.Override(look.sky);
            var fog = Part<HdFog>(profile);
            fog.enabled.Override(true);
            fog.tint.Override(look.tint);
            fog.meanFreePath.Override(look.path);
            fog.baseHeight.Override(look.low);
            fog.maximumHeight.Override(look.high);
            fog.maxDistance.Override(look.far);
            fog.volumetric.Override(false);
            Part<ExposureVolume>(profile).fixedExposure.Override(look.exposure + Ev);
            Common(profile, look.contrast, look.saturation);
            var white = Part<WhiteBalance>(profile);
            white.temperature.Override(3f);
            white.tint.Override(4f);
            var edge = Part<Vignette>(profile);
            edge.intensity.Override(0.16f);
            edge.smoothness.Override(0.4f);
            EditorUtility.SetDirty(profile);
        }

        private static void Common(VolumeProfile profile, float contrast, float saturation)
        {
            Part<Tonemapping>(profile).mode.Override(TonemappingMode.ACES);
            var colour = Part<ColorAdjustments>(profile);
            colour.contrast.Override(contrast);
            colour.saturation.Override(saturation);
            // Свечение HDRP заменяет собой часть кадра, а в URP прибавляется. (1 − k)·(кадр + k/(1 − k)·свечение) — ровно то же самое.
            colour.postExposure.Override(Mathf.Log(1f - BloomShare, 2f));
            var bloom = Part<Bloom>(profile);
            bloom.threshold.Override(0f);
            bloom.intensity.Override(BloomShare / (1f - BloomShare));
            bloom.scatter.Override(0.65f);
            bloom.highQualityFiltering.Override(false);
            bloom.maxIterations.Override(5);
            var contact = Part<HdContactShadows>(profile);
            contact.enabled.Override(false); // на глаз не видно
            var blur = Part<MotionBlur>(profile);
            blur.active = false; // решение автора: размытия в движении нет
            blur.mode.Override(MotionBlurMode.CameraAndObjects);
            blur.intensity.Override(0.5f);
            blur.quality.Override(MotionBlurQuality.Low);
            var ao = Part<ScreenSpaceAmbientOcclusionVolumeOverride>(profile);
            ao.SetAllOverridesTo(false);
            Override(ao, "m_Mode", ScreenSpaceAmbientOcclusionMode.GTAO);
            Override(ao, "m_Intensity", 1.1f);
            Override(ao, "m_Radius", 2.5f);
            Override(ao, "m_DirectLightingStrength", 0.15f);
            Override(ao, "m_Downsample", true); // в HDRP на среднем качестве тоже половина разрешения и шесть шагов
            Override(ao, "m_StepCount", 6);
            Override(ao, "m_UseComputeShader", true); // наша копия шейдера вычислительная
            Override(ao, "m_MinimumRadiusInPixels", 80); // в нашей копии шейдера это наибольший размах: 40 точек половинного кадра, как в HDRP
            EditorUtility.SetDirty(profile);
        }

        private static void Override<T>(VolumeComponent part, string field, T value)
        {
            var parameter = (VolumeParameter<T>)part.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance).GetValue(part);
            parameter.Override(value);
            EditorUtility.SetDirty(part);
        }

        private static T Part<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T found))
            {
                EditorUtility.SetDirty(found);
                return found;
            }
            T made = profile.Add<T>(false);
            made.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            made.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(made, profile);
            EditorUtility.SetDirty(profile);
            return made;
        }

        // ───────── Материалы, префабы, сцены ─────────

        private static void Materials()
        {
            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (Material material in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>())
                {
                    if (material.shader == null || (material.hideFlags & HideFlags.NotEditable) != 0) continue;
                    if (material.shader.name == "Musou/HD Lit" || material.shader.name == "Musou/HD Unlit") HdFbxMaterials.Keys(material);
                    else if (!HdFbxMaterials.Move(material)) continue;
                    EditorUtility.SetDirty(material);
                    count++;
                }
            }
            Report.AppendLine("materials " + count);
        }

        private static void Prefabs()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject body = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    int fixedParts = Clean(body, false);
                    if (fixedParts == 0) continue;
                    PrefabUtility.SaveAsPrefabAsset(body, path);
                    Report.AppendLine(path + " " + fixedParts);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(body);
                }
            }
        }

        private static void Scenes()
        {
            string was = SceneManager.GetActiveScene().path;
            foreach (string path in new[] { "Assets/OutdoorsScene.unity", "Assets/Scenes/PlayerTest.unity", "Assets/Scenes/BasaltBlockout.unity", "Assets/Levels/Shore/Shore.unity" })
            {
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                int count = scene.GetRootGameObjects().Sum(g => Clean(g, true));
                foreach (GameObject extra in scene.GetRootGameObjects().Where(g => g.name == "StaticLightingSky")) Object.DestroyImmediate(extra);
                Light sun = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>()).FirstOrDefault(l => l.type == LightType.Directional);
                RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
                RenderSettings.sun = sun;
                RenderSettings.fog = false;
                RenderSettings.ambientMode = AmbientMode.Custom; // свет неба считает HdSkyLight
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                EditorSceneManager.MarkSceneDirty(scene);
                Report.AppendLine(path + " " + count + " saved " + EditorSceneManager.SaveScene(scene) + " sun " + (sun != null ? sun.intensity + " " + sun.color : "none"));
            }
            if (!string.IsNullOrEmpty(was)) EditorSceneManager.OpenScene(was, OpenSceneMode.Single);
        }

        /// <summary>Убирает то, что осталось от HDRP, и ставит то, что нужно URP.</summary>
        private static int Clean(GameObject root, bool scene)
        {
            int count = 0;
            foreach (Transform part in root.GetComponentsInChildren<Transform>(true))
            {
                GameObject thing = part.gameObject;
                if (scene && PrefabUtility.IsPartOfPrefabInstance(thing) && !PrefabUtility.IsAddedGameObjectOverride(thing) && GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(thing) == 0 && !thing.TryGetComponent(out Light _)) continue;
                count += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(thing);
                if (thing.TryGetComponent(out Light light) && light.type == LightType.Directional && !thing.TryGetComponent(out HdSun _))
                {
                    HdSun own = thing.AddComponent<HdSun>();
                    own.angle = 5f;
                    light.shadows = LightShadows.Soft;
                    count++;
                }
                if (thing.TryGetComponent(out Camera camera) && !thing.TryGetComponent(out UniversalAdditionalCameraData _))
                {
                    UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
                    data.renderPostProcessing = true;
                    data.antialiasing = AntialiasingMode.TemporalAntiAliasing;
                    data.taaSettings.quality = TemporalAAQuality.High;
                    data.taaSettings.contrastAdaptiveSharpening = 0.5f;
                    data.dithering = true;
                    data.volumeLayerMask = ~0;
                    camera.clearFlags = CameraClearFlags.Skybox;
                    camera.allowHDR = true;
                    count++;
                }
            }
            return count;
        }
    }
}
