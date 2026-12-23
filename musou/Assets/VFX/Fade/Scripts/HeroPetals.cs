using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Лепестки, которые слетают с героини: кружат, отстают от неё на бегу и тают. Слетев, они принадлежат миру и вязнут вместе с ним.
    /// Когда и откуда слетать, решает PlayerFade.
    /// </summary>
    public sealed class HeroPetals : IDisposable
    {
        private const int Most = 900;

        [StructLayout(LayoutKind.Sequential)]
        private struct Data
        {
            public Vector4 Place, Along, Face;
        }

        private struct Petal
        {
            public Vector3 Place, Speed, Spin;
            public Quaternion Turn;
            public float Age, Life, Size, Wide, Red, Phase;
        }

        private static readonly int PetalsId = Shader.PropertyToID("_Petals"), SunId = Shader.PropertyToID("_PetalSun"), BeamId = Shader.PropertyToID("_PetalBeam"), SkyId = Shader.PropertyToID("_PetalSky");
        private static readonly int WhiteId = Shader.PropertyToID("_PetalWhite"), WhiteDarkId = Shader.PropertyToID("_PetalWhiteDark");
        private static readonly int RedId = Shader.PropertyToID("_PetalRed"), RedDarkId = Shader.PropertyToID("_PetalRedDark"), LeastId = Shader.PropertyToID("_PetalLeast");
        private static readonly Color White = new Color(0.96f, 0.96f, 0.98f), WhiteDark = new Color(0.72f, 0.70f, 0.80f);
        private static readonly Vector3 Breeze = new Vector3(0.55f, 0.12f, 0.25f); // лёгкий ветер, м/с

        private readonly Petal[] petals = new Petal[Most];
        private readonly Data[] data = new Data[Most];
        private readonly GraphicsBuffer buffer;
        private readonly Material material;
        private readonly System.Random chance;
        private Light sun;
        private float clock;
        private int count, sunCheck, warm;

        public int Count => count;

        public HeroPetals(Shader shader, System.Random chance)
        {
            this.chance = chance;
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Most, Marshal.SizeOf<Data>());
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        public void Dispose()
        {
            buffer.Release();
            CoreUtils.Destroy(material);
        }

        public void Clear() => count = 0;

        private float Any(float from, float to) => Mathf.Lerp(from, to, (float)chance.NextDouble());

        /// <param name="away">Куда слетает: от тела наружу.</param>
        /// <param name="run">Скорость самой героини. Лепесток берёт от неё только часть и отстаёт.</param>
        public void Drop(Vector3 at, Vector3 away, Vector3 run, float size, float reds)
        {
            if (count >= Most) return;
            petals[count++] = new Petal
            {
                Place = at,
                Speed = run * Any(0.15f, 0.4f) + away * Any(0.3f, 1.1f) + new Vector3(Any(-0.3f, 0.3f), Any(0.1f, 0.8f), Any(-0.3f, 0.3f)),
                Spin = new Vector3(Any(-5f, 5f), Any(-7f, 7f), Any(-5f, 5f)) * Mathf.Rad2Deg,
                Turn = Quaternion.Euler(Any(0f, 360f), Any(0f, 360f), Any(0f, 360f)),
                Life = Any(1.3f, 2.7f),
                Size = size * Any(0.65f, 1.25f),
                Wide = Any(0.42f, 0.62f),
                Red = chance.NextDouble() < reds ? 1f : 0f,
                Phase = Any(0f, 50f)
            };
        }

        public void Tick(float dt)
        {
            if (dt <= 0f || count == 0) return;
            clock = Mathf.Repeat(clock + dt, 1000f);
            float drag = 1f - Mathf.Exp(-2.4f * dt);
            for (int i = count - 1; i >= 0; i--)
            {
                ref Petal petal = ref petals[i];
                petal.Age += dt / petal.Life;
                if (petal.Age >= 1f)
                {
                    petals[i] = petals[--count];
                    continue;
                }
                // Качается из стороны в сторону, как падающий лист, и понемногу опускается.
                float t = clock * 2.6f + petal.Phase;
                var wind = new Vector3(Mathf.Sin(t) * 0.7f, Mathf.Sin(t * 1.7f + 1f) * 0.35f - 0.28f, Mathf.Cos(t * 0.83f) * 0.7f) + Breeze;
                petal.Speed += (wind - petal.Speed) * drag;
                petal.Place += petal.Speed * dt;
                petal.Turn = petal.Turn * Quaternion.Euler(petal.Spin * dt);
            }
        }

        public void Draw(Vector3 around, float least, Color red)
        {
            if (warm < 3) warm++; // первые кадры рисуем пустой вызов: видеокарта заранее готовит шейдер
            else if (count == 0) return;
            for (int i = 0; i < count; i++)
            {
                ref Petal petal = ref petals[i];
                float grown = Mathf.Clamp01(petal.Age * petal.Life / 0.08f) * Mathf.Clamp01((1f - petal.Age) / 0.35f);
                Vector3 along = petal.Turn * Vector3.right, face = petal.Turn * Vector3.up;
                data[i].Place = new Vector4(petal.Place.x, petal.Place.y, petal.Place.z, petal.Size * grown);
                data[i].Along = new Vector4(along.x, along.y, along.z, petal.Red);
                data[i].Face = new Vector4(face.x, face.y, face.z, petal.Wide);
            }
            if (count == 0) data[0] = default;
            buffer.SetData(data, 0, 0, Mathf.Max(count, 1));

            Light light = Sun();
            material.SetBuffer(PetalsId, buffer);
            material.SetVector(SunId, light != null ? -light.transform.forward : Vector3.up);
            material.SetVector(BeamId, DayLight.Beam(light));
            material.SetVector(SkyId, DayLight.Sky());
            material.SetVector(WhiteId, White.linear);
            material.SetVector(WhiteDarkId, WhiteDark.linear);
            material.SetVector(RedId, red.linear);
            material.SetVector(RedDarkId, (red * 0.72f).linear);
            material.SetVector(LeastId, new Vector4(least, 0f, 0f, 0f));
            var set = new RenderParams(material) { worldBounds = new Bounds(around, Vector3.one * 200f), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderPrimitives(set, MeshTopology.Triangles, 12, Mathf.Max(count, 1));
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
