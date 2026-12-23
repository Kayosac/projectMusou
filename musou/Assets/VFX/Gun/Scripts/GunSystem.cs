using System;
using System.Runtime.InteropServices;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Musou
{
    /// <summary>
    /// Огонь в сцене: ищет солнце, ведёт GunSim, рисует все мазки одним вызовом и зажигает настоящие источники света.
    /// Одинаково работает в игре (его ведёт GunFx) и в редакторе (съёмка ролика).
    /// </summary>
    public sealed class GunSystem : IDisposable
    {
        private const int Lamps = 6;
        private const float LampReach = 2.2f; // сила 1 на полутора метрах светит как солнце

        private static readonly int BitsId = Shader.PropertyToID("_Bits"), SunId = Shader.PropertyToID("_GunSun"), NearId = Shader.PropertyToID("_GunNear"), BeamId = Shader.PropertyToID("_GunBeam"), SkyId = Shader.PropertyToID("_GunSky"), ShapeId = Shader.PropertyToID("_GunShape");
        private static readonly int WhiteId = Shader.PropertyToID("_GunWhite"), FireId = Shader.PropertyToID("_GunFire");
        private static readonly int SmokeLightId = Shader.PropertyToID("_GunSmokeLight"), SmokeDarkId = Shader.PropertyToID("_GunSmokeDark");

        private readonly GunLook look;
        private readonly GunBitData[] data;
        private readonly GraphicsBuffer buffer;
        private readonly Material material;
        private readonly Light[] lamps = new Light[Lamps];
        private readonly GunSim.Flash[] best = new GunSim.Flash[Lamps];
        private Light sun;
        private int sunCheck, shown, filmed = -1;

        public readonly GunSim Sim;

        /// <summary>Съёмка в редакторе, см. DustSystem.Filming.</summary>
        public bool Filming;

        public GunSystem(GunLook look, Transform parent)
        {
            this.look = look;
            int most = Mathf.Clamp(look.maxBits, 64, 4000);
            Sim = new GunSim(most, (uint)UnityEngine.Random.Range(1, int.MaxValue));
            data = new GunBitData[most];
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, most, Marshal.SizeOf<GunBitData>());
            material = new Material(look.shader) { hideFlags = HideFlags.HideAndDontSave };
            for (int i = 0; i < Lamps; i++)
            {
                var holder = new GameObject("Вспышка " + i);
                if (parent != null) holder.transform.SetParent(parent, false);
                else holder.hideFlags = HideFlags.HideAndDontSave;
                HDAdditionalLightData extra = holder.AddHDLight(LightType.Point);
                extra.affectsVolumetric = true; // в тумане вокруг огня встаёт ореол
                extra.SetShadowResolutionOverride(true);
                extra.SetShadowResolution(512);
                extra.shapeRadius = 0.25f;
                lamps[i] = holder.GetComponent<Light>();
                lamps[i].shadows = LightShadows.None;
                lamps[i].enabled = false;
            }
        }

        public void Dispose()
        {
            buffer.Release();
            CoreUtils.Destroy(material);
            foreach (Light lamp in lamps) if (lamp != null) CoreUtils.Destroy(lamp.gameObject);
        }

        /// <summary>Светит ли сюда солнце: в тени дым тёмный.</summary>
        public float Lit(Vector3 at)
        {
            Light light = Sun();
            return light != null && Physics.Raycast(at, -light.transform.forward, out RaycastHit cover, 120f, 1, QueryTriggerInteraction.Ignore) && !cover.collider.CompareTag("Player") ? 0f : 1f;
        }

        /// <param name="dt">Время героини.</param>
        /// <param name="slow">Время мира.</param>
        public void Tick(float dt, float slow)
        {
            Sim.Size = look.size;
            Sim.Life = look.life;
            Sim.Sparks = look.sparks;
            Sim.Smoke = look.smoke;
            Sim.Drawn = look.drawn;
            if (dt > 0f) Sim.Tick(Mathf.Min(dt, 0.05f), Mathf.Min(slow, 0.05f));
            Sim.Begin();
        }

        /// <param name="warm">Рисовать пустой вызов, даже если огня нет: видеокарта заранее готовит шейдер.</param>
        public void Draw(Vector3 eye, bool warm = false)
        {
            Light light = Sun();
            bool lit = light != null;
            Vector4 beam = DayLight.Beam(light), sky = DayLight.Sky();
            Shine(Mathf.Max((beam.y + sky.y) * Mathf.PI, 1000f));

            int count = Sim.Pack(data, eye);
            for (int i = count; i < shown; i++) data[i] = default;
            int total = Filming ? data.Length : Mathf.Max(count, shown, warm ? 1 : 0);
            shown = count;
            if (total == 0) return;
            buffer.SetData(data, 0, 0, total);
            if (count == 0 && !warm && !Filming) return;

            Vector3 way = lit ? -light.transform.forward : Vector3.up;
            material.SetBuffer(BitsId, buffer);
            material.SetVector(WhiteId, look.white.linear * (look.glow * 2f));
            material.SetVector(FireId, look.fire.linear * look.glow);
            material.SetVector(SmokeLightId, look.smokeLight.linear);
            material.SetVector(SmokeDarkId, look.smokeDark.linear);
            material.SetVector(ShapeId, new Vector4(look.depth, look.halo, 0f, 0f));
            material.SetVector(SunId, way);
            material.SetVector(BeamId, beam);
            material.SetVector(SkyId, sky);
            material.SetVector(NearId, new Vector4(look.near.x, Mathf.Max(look.near.y, look.near.x + 0.01f), 0f, 0f));
            if (Filming)
            {
                if (filmed == Time.renderedFrameCount) return;
                filmed = Time.renderedFrameCount;
            }
            var set = new RenderParams(material) { worldBounds = new Bounds(eye, Vector3.one * (Filming ? 2000f : 200f)), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderPrimitives(set, MeshTopology.Triangles, 6, Filming ? data.Length : Mathf.Max(count, 1));
        }

        /// <summary>Самые яркие вспышки достаются настоящим источникам. Сила берётся от света дня, чтобы их было видно и в полдень.</summary>
        private void Shine(float day)
        {
            int count = 0;
            if (look.light > 0f)
            {
                foreach (GunSim.Flash flash in Sim.Flashes)
                {
                    if (flash.life <= 0f) continue;
                    float left = 1f - flash.age / flash.life;
                    count = Offer(count, flash, flash.power * left * left);
                }
                for (int i = 0; i < Sim.HeldCount; i++) count = Offer(count, Sim.Held[i], Sim.Held[i].power);
            }
            bool shaded = false;
            for (int i = 0; i < Lamps; i++)
            {
                Light light = lamps[i];
                bool on = i < count && best[i].power > 0.001f;
                if (light.enabled != on) light.enabled = on;
                if (!on) continue;
                light.transform.position = best[i].at;
                light.color = look.lightColor;
                light.range = best[i].range;
                light.intensity = best[i].power * look.light * day * LampReach; // кандел
                // Тени только у одной, самой яркой из сильных: шесть граней карты теней стоят дорого.
                bool casts = look.shadows && !shaded && best[i].shade;
                shaded |= casts;
                LightShadows kind = casts ? LightShadows.Soft : LightShadows.None;
                if (light.shadows != kind) light.shadows = kind;
            }
        }

        /// <summary>Держит best упорядоченным: самые яркие впереди, лишние выпадают.</summary>
        private int Offer(int count, GunSim.Flash flash, float power)
        {
            flash.power = power;
            int at = count;
            while (at > 0 && best[at - 1].power < power) at--;
            if (at >= Lamps) return count;
            count = Mathf.Min(count + 1, Lamps);
            for (int i = count - 1; i > at; i--) best[i] = best[i - 1];
            best[at] = flash;
            return count;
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
