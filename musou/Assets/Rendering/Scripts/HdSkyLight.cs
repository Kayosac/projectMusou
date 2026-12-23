using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou.Rendering
{
    /// <summary>
    /// Небо как источник света: запекает кубическую карту неба (чёткую и размытую под каждую шероховатость) и свет от него со всех сторон.
    /// Пересчитывает, только когда небо или солнце поменялись.
    /// </summary>
    internal sealed class HdSkyLight : IDisposable
    {
        private const int Side = 128, Levels = 7;

        private static readonly int FaceId = Shader.PropertyToID("_HdFace"), BlurId = Shader.PropertyToID("_HdBlur"), RawId = Shader.PropertyToID("_HdSkyRaw"), CubeId = Shader.PropertyToID("_HdSkyCube"), AmbientId = Shader.PropertyToID("_HdAmbient");
        private static readonly int TopId = Shader.PropertyToID("_HdSkyTop"), MiddleId = Shader.PropertyToID("_HdSkyMiddle"), BottomId = Shader.PropertyToID("_HdSkyBottom"), InfoId = Shader.PropertyToID("_HdSkyInfo");
        private static readonly int SunId = Shader.PropertyToID("_HdAirSun"), LightId = Shader.PropertyToID("_HdAirLight"), GroundId = Shader.PropertyToID("_HdAirGround"), MistId = Shader.PropertyToID("_HdAirMist");

        // Как грани куба лежат в памяти: столбцы — вправо по картинке, вниз по картинке, наружу.
        private static readonly Matrix4x4[] Faces =
        {
            Face(new Vector3(0, 0, -1), new Vector3(0, -1, 0), Vector3.right), Face(new Vector3(0, 0, 1), new Vector3(0, -1, 0), Vector3.left),
            Face(Vector3.right, new Vector3(0, 0, 1), Vector3.up), Face(Vector3.right, new Vector3(0, 0, -1), Vector3.down),
            Face(Vector3.right, Vector3.down, Vector3.forward), Face(Vector3.left, Vector3.down, Vector3.back),
        };

        /// <summary>Свет неба на поверхность, повёрнутую куда угодно. Общий для всех, кто считает освещение на процессоре.</summary>
        public static SphericalHarmonicsL2 Ambient { get; private set; }

        private readonly Vector4[] packed = new Vector4[7];
        private RenderTexture raw, cube;
        private int stamp;
        private bool baked;

        private struct Air
        {
            public bool on;
            public Vector3 top, middle, bottom, sun, light, ground;
            public float power, sharp, haze, glow;
        }

        /// <summary>HDR-цвет профиля уже линейный, переводить его не нужно. Так же его читает Gradient Sky в HDRP.</summary>
        private static Vector3 Raw(Color c) => new Vector3(c.r, c.g, c.b);

        public void Update(CommandBuffer cmd, HdSky sky, Light sun, Material screen)
        {
            var air = new Air { on = sky.kind.value == HdSkyKind.Atmosphere, top = Raw(sky.top.value), middle = Raw(sky.middle.value), bottom = Raw(sky.bottom.value), ground = Raw(sky.ground.value.linear) };
            air.power = Mathf.Pow(2f, sky.exposure.value) / (air.on ? 1f : 1.2f); // так EV переводит в ниты HDRP; атмосфере множитель нужен чистый
            air.sharp = sky.diffusion.value;
            air.haze = sky.haze.value;
            air.glow = sky.glow.value;
            air.sun = sun != null ? -sun.transform.forward : Vector3.up;
            Color shine = sun != null ? sun.color.linear * sun.intensity : Color.black;
            air.light = new Vector3(shine.r, shine.g, shine.b);
            float edge = 0f, disk = 0f;
            if (sky.disk.value && sun != null)
            {
                float half = (sun.TryGetComponent(out HdSun own) ? own.angle : 0.5f) * 0.5f * Mathf.Deg2Rad;
                edge = Mathf.Cos(half);
                disk = 1f / Mathf.Max(Mathf.PI * half * half, 1e-5f); // люксы в ниты
            }
            cmd.SetGlobalVector(TopId, air.top);
            cmd.SetGlobalVector(MiddleId, air.middle);
            cmd.SetGlobalVector(BottomId, new Vector4(air.bottom.x, air.bottom.y, air.bottom.z, air.sharp));
            cmd.SetGlobalVector(InfoId, new Vector4(air.power, air.on ? 1f : 0f, disk, edge));

            int now = air.on
                ? HashCode.Combine(1, Round(air.sun), air.light, air.ground, air.power, air.haze, air.glow)
                : HashCode.Combine(0, air.top, air.middle, air.bottom, air.power, air.sharp);
            if (!baked || now != stamp || raw == null || !raw.IsCreated() || !cube.IsCreated())
            {
                stamp = now;
                baked = true;
                Bake(cmd, air, screen);
                Gather(air);
            }
            cmd.SetGlobalTexture(CubeId, cube);
            cmd.SetGlobalVectorArray(AmbientId, packed);
            if (Application.isPlaying) RenderSettings.ambientProbe = Ambient; // для всего, что светится не нашими шейдерами
        }

        private void Bake(CommandBuffer cmd, in Air air, Material screen)
        {
            if (raw == null)
            {
                raw = Cube("Musou Sky Raw");
                cube = Cube("Musou Sky");
            }
            var block = new MaterialPropertyBlock();
            block.SetVector(SunId, air.sun);
            block.SetVector(LightId, air.light);
            block.SetVector(GroundId, air.ground);
            block.SetVector(MistId, new Vector4(air.haze, air.glow, air.power, 0f));
            for (int face = 0; face < 6; face++)
            {
                block.SetMatrix(FaceId, Faces[face]);
                block.SetVector(BlurId, new Vector4(0f, 1f / Side, 0f, 0f));
                cmd.SetRenderTarget(raw, 0, (CubemapFace)face);
                cmd.DrawProcedural(Matrix4x4.identity, screen, 3, MeshTopology.Triangles, 3, 1, block);
                cmd.SetRenderTarget(cube, 0, (CubemapFace)face);
                cmd.DrawProcedural(Matrix4x4.identity, screen, 3, MeshTopology.Triangles, 3, 1, block);
            }
            cmd.GenerateMips(raw);
            for (int level = 1; level < Levels; level++)
            {
                // Обратное к PerceptualRoughnessToMipmapLevel из шейдеров Unity.
                float lod = level / (Levels - 1f), rough = Mathf.Clamp01(1.7f / 1.4f - Mathf.Sqrt(2.89f / 1.96f - 2.8f / 1.96f * lod));
                for (int face = 0; face < 6; face++)
                {
                    block.SetTexture(RawId, raw);
                    block.SetMatrix(FaceId, Faces[face]);
                    block.SetVector(BlurId, new Vector4(rough, 1f / (Side >> level), 0f, 0f));
                    cmd.SetRenderTarget(cube, level, (CubemapFace)face);
                    cmd.DrawProcedural(Matrix4x4.identity, screen, 4, MeshTopology.Triangles, 3, 1, block);
                }
            }
        }

        private void Gather(in Air air)
        {
            var sum = new SphericalHarmonicsL2();
            int rows = air.on ? 16 : 48, turns = air.on ? 24 : 1;
            for (int i = 0; i < rows; i++)
            {
                float y = 1f - (i + 0.5f) * 2f / rows, flat = Mathf.Sqrt(Mathf.Max(1f - y * y, 0f));
                for (int k = 0; k < (air.on ? turns : 8); k++)
                {
                    int all = air.on ? turns : 8;
                    float a = (k + 0.5f) / all * Mathf.PI * 2f;
                    var way = new Vector3(Mathf.Cos(a) * flat, y, Mathf.Sin(a) * flat);
                    Vector3 c = air.on ? Atmosphere(way, air) : Gradient(y, air);
                    sum.AddDirectionalLight(way, new Color(c.x, c.y, c.z, 1f), 4f / (rows * all)); // 4π / проб / π
                }
            }
            Ambient = sum;
            for (int c = 0; c < 3; c++)
            {
                packed[c] = new Vector4(sum[c, 3], sum[c, 1], sum[c, 2], sum[c, 0] - sum[c, 6]);
                packed[c + 3] = new Vector4(sum[c, 4], sum[c, 5], sum[c, 6] * 3f, sum[c, 7]);
            }
            packed[6] = new Vector4(sum[0, 8], sum[1, 8], sum[2, 8], 1f);
        }

        private static Vector3 Gradient(float y, in Air air)
        {
            float up = y * air.sharp;
            return Vector3.Lerp(Vector3.Lerp(air.middle, air.bottom, Mathf.Clamp01(-up)), air.top, Mathf.Clamp01(up)) * air.power;
        }

        // То же, что Air в HdScreen.shader, только грубее.
        private static Vector3 Atmosphere(Vector3 way, in Air air)
        {
            const float earth = 6360f, top = 6460f;
            var blue = new Vector3(5.802f, 13.558f, 33.1f) * 0.001f;
            var ozone = new Vector3(0.650f, 1.881f, 0.085f) * 0.001f;
            var from = new Vector3(0f, earth + 0.05f, 0f);
            float mist = 0.003996f * air.haze;
            Vector2 sky = Ball(from, way, top), land = Ball(from, way, earth);
            bool down = land.y > 0f && land.x > 0f;
            float path = down ? land.x : sky.y, one = path / 16f, cosine = Vector3.Dot(way, air.sun), g = air.glow;
            float ray = 0.0596831f * (1f + cosine * cosine), mie = 0.0795775f * (1f - g * g) / Mathf.Pow(Mathf.Abs(1f + g * g - 2f * g * cosine), 1.5f);
            Vector3 light = Vector3.zero, passed = Vector3.zero;
            for (int i = 0; i < 16; i++)
            {
                Vector3 at = from + way * (one * (i + 0.5f));
                float high = at.magnitude - earth, d0 = Mathf.Exp(-high / 8f), d1 = Mathf.Exp(-high / 1.2f);
                Vector3 here = (blue * d0 + Vector3.one * (mist * 1.11f * d1) + ozone * Mathf.Max(0f, 1f - Mathf.Abs(high - 25f) / 15f)) * one, toSun = Vector3.zero;
                Vector2 shade = Ball(at, air.sun, earth);
                if (shade.y > 0f && shade.x > 0f) toSun = Vector3.one * 1e3f;
                else
                {
                    float step = Ball(at, air.sun, top).y / 6f;
                    for (int k = 0; k < 6; k++)
                    {
                        float h = (at + air.sun * (step * (k + 0.5f))).magnitude - earth;
                        toSun += (blue * Mathf.Exp(-h / 8f) + Vector3.one * (mist * 1.11f * Mathf.Exp(-h / 1.2f)) + ozone * Mathf.Max(0f, 1f - Mathf.Abs(h - 25f) / 15f)) * step;
                    }
                }
                light += Vector3.Scale(Open(passed + here * 0.5f + toSun), blue * (d0 * (ray + 0.02f)) + Vector3.one * (mist * d1 * (mie + 0.01f))) * one;
                passed += here;
            }
            if (down) light += Vector3.Scale(Open(passed), air.ground) * (Mathf.Clamp01(air.sun.y) / Mathf.PI * 0.8f);
            return Vector3.Scale(light, air.light) * air.power;
        }

        private static Vector3 Open(Vector3 depth) => new Vector3(Mathf.Exp(-depth.x), Mathf.Exp(-depth.y), Mathf.Exp(-depth.z));

        private static Vector2 Ball(Vector3 from, Vector3 way, float size)
        {
            float b = Vector3.Dot(from, way), c = Vector3.Dot(from, from) - size * size, d = b * b - c;
            if (d < 0f) return new Vector2(1f, -1f);
            d = Mathf.Sqrt(d);
            return new Vector2(-b - d, -b + d);
        }

        private static Vector3 Round(Vector3 v) => new Vector3(Mathf.Round(v.x * 200f), Mathf.Round(v.y * 200f), Mathf.Round(v.z * 200f));

        private static Matrix4x4 Face(Vector3 right, Vector3 below, Vector3 ahead) => new Matrix4x4(right, below, ahead, new Vector4(0f, 0f, 0f, 1f));

        private static RenderTexture Cube(string name)
        {
            var desc = new RenderTextureDescriptor(Side, Side, RenderTextureFormat.ARGBHalf, 0, Levels) { dimension = TextureDimension.Cube, useMipMap = true, autoGenerateMips = false };
            var made = new RenderTexture(desc) { name = name, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            made.Create();
            return made;
        }

        public void Dispose()
        {
            CoreUtils.Destroy(raw);
            CoreUtils.Destroy(cube);
            raw = cube = null;
            baked = false;
        }
    }
}
