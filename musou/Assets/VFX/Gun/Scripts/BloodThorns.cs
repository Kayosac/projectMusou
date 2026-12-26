using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Рисует шипы из крови. Сам ничего не помнит о том, кто и когда ударил: эффект каждый кадр мира заново говорит, какие шипы стоят.
    /// На паузе эффект молчит, и на экране остаются прежние. Форму считает шейдер Musou/Blood Thorn.
    /// </summary>
    public sealed class BloodThorns : IDisposable
    {
        private const int MostBig = 200, MostSmall = 500;

        [StructLayout(LayoutKind.Sequential)]
        private struct Data
        {
            public Vector4 Foot, Way, Bend, Time;
        }

        private static readonly int ThornsId = Shader.PropertyToID("_Thorns"), FirstId = Shader.PropertyToID("_First"), SidesId = Shader.PropertyToID("_Sides"), RingsId = Shader.PropertyToID("_Rings");
        private static readonly int HeroId = Shader.PropertyToID("_Hero"), BloodId = Shader.PropertyToID("_Blood"), HotId = Shader.PropertyToID("_Hot"), ClockId = Shader.PropertyToID("_Clock");

        private readonly GunLook look;
        private readonly Material material;
        private readonly GraphicsBuffer buffer;
        private readonly MaterialPropertyBlock bigPaint, smallPaint;
        private readonly Data[] data = new Data[MostBig + MostSmall];
        private int big, small;
        private float clock;

        public BloodThorns(GunLook look)
        {
            this.look = look;
            if (look.thorn == null)
            {
                Debug.LogWarning("[Gun] Нет шейдера шипов в Resources/Gun: шипов не будет видно");
                return;
            }
            material = new Material(look.thorn) { hideFlags = HideFlags.HideAndDontSave };
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, data.Length, Marshal.SizeOf<Data>());
            bigPaint = new MaterialPropertyBlock();
            smallPaint = new MaterialPropertyBlock();
        }

        public void Dispose()
        {
            buffer?.Dispose();
            CoreUtils.Destroy(material);
        }

        /// <summary>Прежние шипы забыть: сейчас придут новые.</summary>
        public void Begin() => big = small = 0;

        /// <param name="way">Куда растёт, единичный.</param>
        /// <param name="bend">Насколько острие отведено в сторону, доли длины.</param>
        /// <param name="wide">Радиус у корня, м.</param>
        /// <param name="grown">0…1, на вылете бывает больше.</param>
        /// <param name="seed">0…1.</param>
        /// <param name="twig">Побег: растёт из другого шипа, а не из лужи.</param>
        /// <param name="fine">Крупный, ему нужна гладкая форма.</param>
        public void Add(Vector3 foot, Vector3 way, Vector3 bend, float tall, float wide, float grown, float melt, float heat, float floor, float seed, bool twig, bool fine)
        {
            if (material == null || grown <= 0.02f || melt >= 1f || (fine ? big >= MostBig : small >= MostSmall)) return;
            seed = Mathf.Clamp(seed, 0.01f, 0.99f);
            data[fine ? big++ : MostBig + small++] = new Data
            {
                Foot = new Vector4(foot.x, foot.y, foot.z, wide), Way = new Vector4(way.x, way.y, way.z, tall),
                Bend = new Vector4(bend.x, bend.y, bend.z, floor), Time = new Vector4(grown, melt, heat, twig ? -seed : seed),
            };
        }

        public void Draw(float dt, Vector3 hero, Vector3 eye)
        {
            clock += dt;
            if (material == null || big + small == 0) return;
            if (big > 0) buffer.SetData(data, 0, 0, big);
            if (small > 0) buffer.SetData(data, MostBig, MostBig, small);
            material.SetBuffer(ThornsId, buffer);
            material.SetVector(HeroId, hero);
            material.SetVector(BloodId, look.blood.linear);
            material.SetVector(HotId, look.bloodHot.linear * look.glow);
            material.SetFloat(ClockId, clock);
            Pass(bigPaint, 0, big, 12, 15, eye);
            Pass(smallPaint, MostBig, small, 8, 8, eye);
        }

        private void Pass(MaterialPropertyBlock paint, int first, int count, int sides, int rings, Vector3 eye)
        {
            if (count == 0) return;
            paint.SetFloat(FirstId, first);
            paint.SetFloat(SidesId, sides);
            paint.SetFloat(RingsId, rings);
            var set = new RenderParams(material) { worldBounds = new Bounds(eye, Vector3.one * 200f), matProps = paint, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderPrimitives(set, MeshTopology.Triangles, sides * rings * 6, count);
        }
    }
}
