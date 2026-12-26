using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Musou.Rendering
{
    public enum HdUpscaler { [InspectorName("STP: быстрее")] Stp, [InspectorName("MetalFX: глаже края, но медленнее, только мак")] MetalFx }

    /// <summary>
    /// На больших экранах рисует меньше точек и достраивает остальное по прошлым кадрам.
    /// Пока точек на экране не больше разрешённого, всё честно и сглаживает обычный TAA. Настройки — в HdFeature.
    /// </summary>
    [Serializable]
    public sealed class HdResolution
    {
        private const string MetalFx = "apple.metalfx-temporal", Stp = "unity.stp", None = "unity.auto";

        [Tooltip("Экраны до стольких миллионов точек рисуются честно. 1080p — 2,07, 1440p — 3,69, 4K — 8,29. Ноль — честно всегда"), Min(0f)] public float honest = 3.7f;
        [Tooltip("На экранах крупнее рисуется столько миллионов точек, остальное достраивается. 2,08 — это 4K из 1080p, 3,7 — 4K из 1440p: чётче, но примерно на четверть медленнее"), Min(0.5f)] public float inner = 2.08f;
        [Tooltip("Меньше этой доли по каждой стороне не опускаться"), Range(0.33f, 1f)] public float least = 0.5f;
        [Tooltip("Чем достраивать")] public HdUpscaler upscaler;

        private string now;
        private RenderPipeline owner;

        /// <summary>Доля, в которой рисуется кадр сейчас.</summary>
        public static float Share { get; private set; } = 1f;

        /// <summary>Для замеров: ноль — считать самому, иначе ровно столько.</summary>
        public static float Forced { get; set; }

        internal void Before(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset asset) || !(RenderPipelineManager.currentPipeline is UniversalRenderPipeline pipeline)) return;
            if (cameras.Count == 1 && cameras[0] == HdFeature.Portrait)
            {
                asset.renderScale = 1f; // её картинка нужного размера сразу, доля кадра к ней не относится. Игровая камера вернёт свою сама
                return;
            }
            if (cameras.Count == 1 && cameras[0] == HdFeature.Blank) return;
            float most = 0f;
            foreach (Camera camera in cameras)
                if (camera.cameraType == CameraType.Game) most = Mathf.Max(most, (float)camera.pixelWidth * camera.pixelHeight);
            if (most <= 0f) return;
            float share = Forced > 0f ? Forced : honest <= 0f || most <= honest * 1e6f ? 1f : Mathf.Clamp(Mathf.Sqrt(inner * 1e6f / most), least, 1f);
            if (share > 0.95f) share = 1f;
            Share = share;
            if (!Mathf.Approximately(asset.renderScale, share)) asset.renderScale = share;
            string want = share >= 1f ? None : upscaler == HdUpscaler.Stp ? Stp : MetalFx;
            if (want == now && owner == pipeline) return;
            owner = pipeline;
            now = want;
            if (pipeline.SetUpscaler(want)) return;
            pipeline.SetUpscaler(want == MetalFx ? Stp : None);
        }

        internal void Drop()
        {
            now = null;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset asset) asset.renderScale = 1f;
        }
    }
}
