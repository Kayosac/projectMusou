using System;
using System.Runtime.InteropServices;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Пыль в сцене: ищет под событием землю и солнце, ведёт DustSim и рисует все облачка одним вызовом.
    /// Одинаково работает в игре (его ведёт DustFx) и в редакторе (съёмка ролика).
    /// </summary>
    public sealed class DustSystem : IDisposable
    {
        private static readonly int PuffsId = Shader.PropertyToID("_Puffs");
        private static readonly int ColorId = Shader.PropertyToID("_DustColor");
        private static readonly int SunId = Shader.PropertyToID("_DustSun");
        private static readonly int DarkId = Shader.PropertyToID("_DustDark"), NearId = Shader.PropertyToID("_DustNear"), BeamId = Shader.PropertyToID("_DustBeam"), SkyId = Shader.PropertyToID("_DustSky");

        private readonly DustLook look;
        private readonly DustSim sim;
        private readonly DustPuffData[] data;
        private readonly GraphicsBuffer buffer;
        private readonly Material material;
        private Light sun;
        private int shown, sunCheck;

        /// <summary>Мокро ли в этой точке: там пыли нет. Пусто — везде сухо.</summary>
        public Func<Vector3, bool> Wet;

        public int Count => sim.Count;

        /// <summary>
        /// Съёмка в редакторе. Без запуска игры вызовы отрисовки копятся, пока не прошёл игровой цикл,
        /// поэтому вызов делается один на цикл и сразу на все места, а меняется только содержимое буфера.
        /// </summary>
        public bool Filming;
        private int filmed = -1;

        public DustSystem(DustLook look)
        {
            this.look = look;
            int most = Mathf.Clamp(look.maxPuffs, 16, 4000);
            sim = new DustSim(most, (uint)UnityEngine.Random.Range(1, int.MaxValue));
            data = new DustPuffData[most];
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, most, Marshal.SizeOf<DustPuffData>());
            material = new Material(look.shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        public void Dispose()
        {
            buffer.Release();
            CoreUtils.Destroy(material);
        }

        /// <param name="run">Скорость героини по земле, м/с.</param>
        public void Step(Vector3 at, Vector3 run, float power)
        {
            float many = look.amount * look.steps;
            if (many > 0f && Land(ref at, out float lit)) sim.Step(at, run, power, many, lit);
        }

        public void Skid(Vector3 at, Vector3 run, float share, float dt)
        {
            float many = look.amount * look.skids * share;
            if (many > 0f && Land(ref at, out float lit)) sim.Skid(at, run, many, lit, dt);
        }

        public void Ring(Vector3 at, Vector3 run, float power)
        {
            float many = look.amount * look.jumps;
            if (many > 0f && Land(ref at, out float lit)) sim.Ring(at, run, power, many, lit);
        }

        public void Kick(Vector3 at, Vector3 run, float power)
        {
            float many = look.amount * look.kicks;
            if (many > 0f && Land(ref at, out float lit)) sim.Kick(at, run, power, many, lit);
        }

        /// <summary>Ставит точку на землю и смотрит, светит ли туда солнце.</summary>
        private bool Land(ref Vector3 at, out float lit)
        {
            lit = 1f;
            if (!Physics.Raycast(at + Vector3.up * 0.7f, Vector3.down, out RaycastHit hit, 1.6f, 1, QueryTriggerInteraction.Ignore) || hit.collider.CompareTag("Player")) return false;
            at = hit.point;
            if (Wet != null && Wet(at)) return false;
            Light light = Sun();
            if (light != null && Physics.Raycast(at + hit.normal * 0.15f, -light.transform.forward, out RaycastHit cover, 120f, 1, QueryTriggerInteraction.Ignore) && !cover.collider.CompareTag("Player")) lit = 0f;
            return true;
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            sim.Size = look.size;
            sim.Life = look.life;
            sim.Sharp = look.sharp;
            sim.Shards = look.shards;
            sim.Tick(Mathf.Min(dt, 0.05f));
        }

        /// <param name="warm">Рисовать пустой вызов, даже если пыли нет: видеокарта заранее готовит шейдер.</param>
        public void Draw(Vector3 around, bool warm = false)
        {
            sim.Pack(data);
            int count = sim.Count;
            for (int i = count; i < shown; i++) data[i] = default; // хвост прошлого кадра не должен остаться на экране
            int total = Filming ? data.Length : Mathf.Max(count, shown, warm ? 1 : 0);
            shown = count;
            if (total == 0) return;
            buffer.SetData(data, 0, 0, total);
            if (count == 0 && !warm) return;

            Light light = Sun();
            bool lit = light != null;
            Vector3 way = lit ? -light.transform.forward : Vector3.up;
            material.SetBuffer(PuffsId, buffer);
            material.SetVector(ColorId, look.color.linear);
            material.SetVector(DarkId, look.dark.linear);
            material.SetVector(SunId, way);
            material.SetVector(BeamId, DayLight.Beam(light));
            material.SetVector(SkyId, DayLight.Sky());
            material.SetVector(NearId, new Vector4(look.near.x, Mathf.Max(look.near.y, look.near.x + 0.01f), 0f, 0f));
            if (Filming)
            {
                if (filmed == Time.renderedFrameCount) return;
                filmed = Time.renderedFrameCount;
            }
            var set = new RenderParams(material) { worldBounds = new Bounds(around, Vector3.one * (Filming ? 2000f : 200f)), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderPrimitives(set, MeshTopology.Triangles, 6, Filming ? data.Length : Mathf.Max(count, 1));
        }

        private Light Sun()
        {
            if (sun != null && sun.isActiveAndEnabled) return sun;
            if (--sunCheck > 0) return null;
            sunCheck = 120;
            sun = RenderSettings.sun;
            if (sun != null && sun.isActiveAndEnabled) return sun;
            sun = null;
            foreach (Light light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional && light.isActiveAndEnabled && (sun == null || light.intensity > sun.intensity)) sun = light;
            return sun;
        }
    }
}
