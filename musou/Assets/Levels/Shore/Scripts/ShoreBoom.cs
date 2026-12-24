using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Как видно, что куски столкнулись: пыль величиной с дом, осколки, рывок камеры, и толпу у места удара раскидывает.
    /// Пыль та же, что из-под ног (шейдер и цвета из Dust.asset), только живёт в пространстве и крутится вместе с миром.
    /// Ставит его ShoreMap.
    /// </summary>
    [DefaultExecutionOrder(1200)] // после того, как мир и камера встали
    public sealed class ShoreBoom : MonoBehaviour
    {
        private struct Puff
        {
            public Vector3 At, Speed, Way; // в пространстве
            public float Small, Large, Stretch, Age, Life, Seed;
        }

        private const int Most = 260;
        private const float Heard = 330f; // дальше этого удар камеру не трогает, м

        private static readonly int PuffsId = Shader.PropertyToID("_Puffs"), ColorId = Shader.PropertyToID("_DustColor"), DarkId = Shader.PropertyToID("_DustDark"), SunId = Shader.PropertyToID("_DustSun"),
            BeamId = Shader.PropertyToID("_DustBeam"), SkyId = Shader.PropertyToID("_DustSky"), NearId = Shader.PropertyToID("_DustNear");

        private readonly List<Puff> puffs = new List<Puff>();
        private readonly DustPuffData[] data = new DustPuffData[Most];
        private ShoreSpace space;
        private ShoreHerds herds;
        private ShoreQuake quake;
        private DustLook look;
        private Material material;
        private GraphicsBuffer buffer;
        private int shown;

        /// <summary>Сколько ударов было на этой карте и сколько из них пришлось по куску героини.</summary>
        public int Strikes { get; private set; }
        public int Own { get; private set; }

        public void Bind(ShoreSpace world, ShoreHerds others, ShoreQuake shake)
        {
            space = world;
            herds = others;
            quake = shake;
            puffs.Clear();
            Strikes = Own = 0;
            if (material != null) return;
            look = Resources.Load<DustLook>("Dust");
            if (look == null || look.shader == null) return;
            material = new Material(look.shader) { hideFlags = HideFlags.HideAndDontSave };
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Most, Marshal.SizeOf<DustPuffData>());
        }

        private void OnDestroy()
        {
            buffer?.Release();
            if (material != null) Destroy(material);
        }

        // ───────── Удар ─────────

        /// <summary>Двое столкнулись.</summary>
        public void Strike(ShoreClash.Hit hit)
        {
            Strikes++;
            float power = Mathf.Clamp(hit.Power, 0.1f, 2f), size = Mathf.Min(hit.A.Hull.Reach, 30f);
            Dust(hit.At, hit.Out, size * (0.16f + 0.1f * power), Mathf.RoundToInt(10 + 16 * power), 9f + 13f * power);
            Shake(space.World.Point(hit.At), power, hit.A.Body == space.Current || hit.B.Body == space.Current);
            Crush(hit.B.Body, hit, power);
            Crush(hit.A.Body, hit, power);
        }

        /// <summary>Кусок врезался краем в край. Всё в координатах куска.</summary>
        public void Edge(ShoreBody piece, Vector3 at, Vector3 along, Vector3 way, float reach, float power)
        {
            for (int i = -3; i <= 3; i++)
            {
                Vector3 spot = piece.Now.Point(at + along * (i / 3f * reach) + Vector3.down * 2f);
                Dust(spot, piece.Now.Turn * (Vector3.up + way * 0.3f).normalized, 5.5f * (0.4f + 0.6f * power), Mathf.RoundToInt(2 + 5 * power), 8f + 16f * power);
            }
            if (quake != null) quake.Burst(piece.Home, at, (Vector3.up + way * 0.4f).normalized, Mathf.RoundToInt(26f * power), power);
            if (piece == space.Current) Toss(piece.Home.TransformPoint(at), 14f + 22f * power, power);
            else herds.Spill(piece, at, 14f + 22f * power, Vector3.zero, Mathf.RoundToInt(50f * power));
        }

        private void Shake(Vector3 at, float power, bool own)
        {
            if (own) Own++;
            if (quake == null) return;
            float near = 1f - Vector3.Distance(at, space.Hero) / Heard;
            float strength = own ? 0.45f + 1.3f * power : 1.1f * power * near * near;
            if (near > 0f && strength > 0.08f) quake.Jolt(Mathf.Min(strength, 2.4f));
        }

        /// <summary>Осколки и толпа на том куске, в который пришёлся удар.</summary>
        private void Crush(ShoreBody body, ShoreClash.Hit hit, float power)
        {
            if (body?.Piece == null) return;
            Vector3 at = body.Now.Unpoint(hit.At), out_ = Quaternion.Inverse(body.Now.Turn) * (hit.B.Body == body ? hit.Out : -hit.Out);
            if (quake != null) quake.Burst(body.Home, at, out_, Mathf.RoundToInt(6 + 16 * power), power);
            float radius = 9f + 17f * power;
            // Ударили в борт или снизу: подбрасывает тех, кто стоит у этого края.
            at = new Vector3(Mathf.Clamp(at.x, 4f - body.Half.x, body.Half.x - 4f), 0f, Mathf.Clamp(at.z, 4f - body.Half.y, body.Half.y - 4f));
            if (body == space.Current) Toss(body.Home.TransformPoint(at), radius, power);
            else herds.Spill(body, at, radius, hit.B.Body == body ? hit.Out : -hit.Out, Mathf.RoundToInt(12 + 30 * power));
        }

        /// <summary>Подбрасывает толпу на куске героини. Урона нет, как и у волны от испытания.</summary>
        private void Toss(Vector3 middle, float radius, float power)
        {
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.CanBeHit) continue;
                Vector3 off = enemy.transform.position - middle;
                float high = off.y;
                off.y = 0f;
                float far = off.magnitude;
                if (far > radius || Mathf.Abs(high) > 6f) continue;
                float near = 1f - far / radius;
                enemy.TakeHit(far > 0.05f ? off / far : Vector3.forward, 0, Mathf.Lerp(4f, 9f + 5f * power, near), Mathf.Lerp(5f, 9f + 4f * power, near), 0f);
            }
            herds.Fling(middle, 0f, radius, 9f, Mathf.RoundToInt(30 + 60 * power));
        }

        // ───────── Пыль ─────────

        /// <summary>Клинья веером вдоль поверхности, за ними клубы. Всё в пространстве.</summary>
        private void Dust(Vector3 at, Vector3 out_, float size, int count, float push)
        {
            Vector3 side = Vector3.Cross(out_, Mathf.Abs(out_.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            float first = Random.value * 360f;
            for (int i = 0; i < count; i++)
            {
                bool spike = (i & 1) == 0;
                Vector3 round = Quaternion.AngleAxis(first + 360f * (i + Random.Range(-0.3f, 0.3f)) / count, out_) * side;
                Vector3 way = (round + out_ * Random.Range(0.12f, spike ? 0.45f : 0.9f)).normalized;
                float radius = size * Random.Range(0.6f, 1.15f) * (spike ? 0.75f : 1f), stretch = spike ? Random.Range(2.6f, 4.4f) : 1f;
                if (puffs.Count >= Most) puffs.RemoveAt(0);
                puffs.Add(new Puff
                {
                    At = at + way * (radius * (spike ? stretch * 0.6f : 0.6f)), Speed = way * (push * Random.Range(0.5f, 1.2f)), Way = way, Small = radius * 0.35f, Large = radius,
                    Stretch = stretch, Life = spike ? Random.Range(0.55f, 0.95f) : Random.Range(1.1f, 2.3f), Seed = Random.value,
                });
            }
        }

        private void LateUpdate()
        {
            if (material == null || space == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            for (int i = puffs.Count - 1; i >= 0; i--)
            {
                Puff p = puffs[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    puffs.RemoveAt(i);
                    continue;
                }
                p.Speed *= Mathf.Exp(-2.4f * dt);
                p.At += p.Speed * dt;
                puffs[i] = p;
            }
            Draw();
        }

        private void Draw()
        {
            int count = puffs.Count, total = Mathf.Max(count, shown);
            shown = count;
            if (total == 0) return;
            ShorePose world = space.World;
            for (int i = 0; i < count; i++)
            {
                Puff p = puffs[i];
                float t = p.Age / p.Life, stretch = 1f + (p.Stretch - 1f) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.75f, t))), radius = Mathf.Lerp(p.Small, p.Large, 1f - Mathf.Exp(-7f * t));
                Vector3 at = world.Point(p.At), way = world.Turn * p.Way;
                data[i] = new DustPuffData { place = new Vector4(at.x, at.y, at.z, radius), look = new Vector4(t, p.Seed, 0f, 1f), way = new Vector4(way.x, way.y, way.z, stretch) };
            }
            for (int i = count; i < total; i++) data[i] = default;
            buffer.SetData(data, 0, 0, total);
            if (count == 0) return;
            Light sun = RenderSettings.sun;
            material.SetBuffer(PuffsId, buffer);
            material.SetVector(ColorId, look.color.linear);
            material.SetVector(DarkId, look.dark.linear);
            material.SetVector(SunId, sun != null ? -sun.transform.forward : Vector3.up);
            material.SetVector(BeamId, DayLight.Beam(sun));
            material.SetVector(SkyId, DayLight.Sky());
            material.SetVector(NearId, new Vector4(3f, 9f, 0f, 0f)); // камера может оказаться внутри клуба
            var set = new RenderParams(material) { worldBounds = new Bounds(space.Hero, Vector3.one * 2400f), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderPrimitives(set, MeshTopology.Triangles, 6, count);
        }
    }
}
