using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou.Rendering
{
    /// <summary>Всё, что нужно проходу поверх готового кадра.</summary>
    public struct FrameContext
    {
        public CommandBuffer cmd;
        public Camera camera;
        public RenderTargetIdentifier frame; // готовый кадр
        public RenderTextureDescriptor desc; // каким он сделан
        public int width, height;
        public MaterialPropertyBlock block;

        /// <summary>Полный экран одним треугольником в текущую цель.</summary>
        public void Draw(Material material, int pass = 0) => cmd.DrawProcedural(Matrix4x4.identity, material, pass, MeshTopology.Triangles, 3, 1, block);
    }

    /// <summary>
    /// Свой рисунок поверх готового кадра, после всей постобработки. То, чем в HDRP был Custom Pass с точкой After Post Process.
    /// Создать, вызвать Add, каждый кадр ставить enabled и camera, в конце Remove. Вызывает их HdFeature.
    /// </summary>
    public abstract class FramePass
    {
        internal static readonly List<FramePass> All = new List<FramePass>();

        public bool enabled;
        public Camera camera; // только на ней
        public string name = "Frame Pass";

        private float order;

        /// <param name="order">Меньше — раньше, то есть ниже остальных.</param>
        public void Add(float order)
        {
            this.order = order;
            All.Remove(this);
            int at = All.FindIndex(p => p.order > order);
            All.Insert(at < 0 ? All.Count : at, this);
        }

        public void Remove()
        {
            if (All.Remove(this)) Cleanup();
        }

        internal bool Wants(Camera on) => enabled && camera == on;

        public abstract void Execute(in FrameContext ctx);

        protected virtual void Cleanup() { }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => All.Clear();
    }
}
