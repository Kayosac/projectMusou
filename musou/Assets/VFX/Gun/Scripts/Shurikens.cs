using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Рисует стальные сюрикены и белые следы за ними. Эффект каждый кадр мира заново говорит, где они летят. Мир стоит (пауза) — на экране остаются прежние.
    /// Форму считает шейдер Musou/Shuriken.
    /// </summary>
    public sealed class Shurikens : IDisposable
    {
        /// <summary>Точек в следе, вместе с самим сюрикеном. Столько же в шейдере.</summary>
        public const int Points = 16;
        private const int Most = 160, StarCorners = (4 * 2 * 4 + 24 * 2) * 2 * 6, TrailCorners = (Points - 1) * 6;

        [StructLayout(LayoutKind.Sequential)]
        private struct Star
        {
            public Vector4 At, Axis;
        }

        private static readonly int StarsId = Shader.PropertyToID("_Stars"), PathId = Shader.PropertyToID("_Path"), HeroId = Shader.PropertyToID("_Hero"), SteelId = Shader.PropertyToID("_Steel"), WhiteId = Shader.PropertyToID("_White");
        private static readonly int TrailId = Shader.PropertyToID("_Trail"), SrcId = Shader.PropertyToID("_Src"), DstId = Shader.PropertyToID("_Dst"), DeepId = Shader.PropertyToID("_Deep");

        private readonly GunLook look;
        private readonly Material steel, trail;
        private readonly GraphicsBuffer stars, path;
        private readonly Star[] data = new Star[Most];
        private readonly Vector4[] ways = new Vector4[Most * Points];
        private int count, tails, frame = -1;

        public Shurikens(GunLook look)
        {
            this.look = look;
            if (look.shuriken == null)
            {
                Debug.LogWarning("[Gun] Нет шейдера сюрикенов в Resources/Gun: их не будет видно");
                return;
            }
            steel = new Material(look.shuriken) { hideFlags = HideFlags.HideAndDontSave };
            trail = new Material(look.shuriken) { hideFlags = HideFlags.HideAndDontSave, renderQueue = steel.renderQueue + 1 }; // след под звездой не закрывает её: звезда пишет глубину
            trail.SetFloat(TrailId, 1f);
            trail.SetFloat(SrcId, (float)BlendMode.SrcAlpha);
            trail.SetFloat(DstId, (float)BlendMode.OneMinusSrcAlpha);
            trail.SetFloat(DeepId, 0f);
            stars = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Most, Marshal.SizeOf<Star>());
            path = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Most * Points, 16);
        }

        public void Dispose()
        {
            stars?.Dispose();
            path?.Dispose();
            CoreUtils.Destroy(steel);
            CoreUtils.Destroy(trail);
        }

        /// <param name="way">Где он сейчас и где был, от настоящего к прошлому, Points точек.</param>
        /// <param name="axis">Ось вращения, единичная.</param>
        /// <param name="spin">Угол, радианы.</param>
        /// <param name="radius">Радиус, м.</param>
        /// <param name="wide">Ширина следа у самого сюрикена, м.</param>
        public void Add(Vector3[] way, Vector3 axis, float spin, float radius, float wide)
        {
            Fresh();
            if (steel == null || count >= Most || radius < 0.01f) return;
            for (int i = 0; i < Points; i++) ways[count * Points + i] = new Vector4(way[i].x, way[i].y, way[i].z, wide);
            data[count++] = new Star { At = new Vector4(way[0].x, way[0].y, way[0].z, radius), Axis = new Vector4(axis.x, axis.y, axis.z, spin) };
        }

        /// <summary>Один белый след, без сюрикена: тянется за чем угодно. way — от настоящего к прошлому, w — ширина в этом месте, м.</summary>
        public void Tail(Vector4[] way)
        {
            Fresh();
            if (steel == null || count >= Most) return;
            for (int i = 0; i < Points; i++) ways[count * Points + i] = way[i];
            data[count++] = new Star { At = new Vector4(way[0].x, way[0].y, way[0].z, 0f), Axis = new Vector4(0f, 0f, 1f, 0f) };
            tails++;
        }

        private void Fresh()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            count = tails = 0;
        }

        public int Draw(Vector3 hero, Vector3 eye)
        {
            if (WorldTime.DeltaTime > 0f) Fresh(); // мир идёт, а их никто не прислал: больше нет
            if (steel == null || count == 0) return 0;
            stars.SetData(data, 0, 0, count);
            path.SetData(ways, 0, 0, count * Points);
            Pass(trail, TrailCorners, hero, eye);
            Pass(steel, StarCorners, hero, eye);
            return count - tails;
        }

        private void Pass(Material material, int corners, Vector3 hero, Vector3 eye)
        {
            material.SetBuffer(StarsId, stars);
            material.SetBuffer(PathId, path);
            material.SetVector(HeroId, hero);
            material.SetVector(SteelId, look.steel.linear);
            material.SetVector(WhiteId, look.white.linear * (look.glow * 1.6f));
            var set = new RenderParams(material) { worldBounds = new Bounds(eye, Vector3.one * 200f), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderPrimitives(set, MeshTopology.Triangles, corners, count);
        }
    }
}
