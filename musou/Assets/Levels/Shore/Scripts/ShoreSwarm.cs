using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>
    /// Толпа, сорвавшаяся со старого куска: болтает ногами и летит через пустоту вслед за героиней.
    /// Только вид. Долетевшие исчезают в толще нового куска, а вылезает оттуда уже обычная толпа.
    /// </summary>
    [DefaultExecutionOrder(1100)] // рисуется после камеры
    public sealed class ShoreSwarm : MonoBehaviour
    {
        private const float Life = 13f, Pull = 17f, Fastest = 27f;

        private struct Flier
        {
            // В пространстве, а не в сцене: мир может повернуться, пока он летит.
            public Vector3 At, Speed, Axis, Aim;
            public Quaternion Turn;
            public float Spin, Wait, Age, Seed, Scale;
        }

        private readonly List<CrowdAgent> agents = new List<CrowdAgent>();
        private readonly List<Flier> fliers = new List<Flier>();
        private ShoreSpace space;
        private ShoreBody from;
        private EnemyCrowd crowd;
        private NativeArray<EnemyCrowdView.Instance> instances;
        private int[] counts, starts, bucketOf;

        public int Count => fliers.Count;

        public void Bind(EnemyCrowd source) => crowd = source;
        public void Clear() => fliers.Clear();

        private void OnDestroy()
        {
            if (instances.IsCreated) instances.Dispose();
        }

        /// <summary>Забирает толпу такой, какой она стоит сейчас.</summary>
        public void Take(ShoreSpace world, ShoreBody old, ShoreBody to)
        {
            space = world;
            if (crowd == null || crowd.Field == null) return;
            crowd.CopyTo(agents);
            if (agents.Count == 0) return;
            from = old;
            ShorePose back = world.World.Inverse;
            Vector3 up = old.Now.Turn * Vector3.up, hero = world.Hero;
            foreach (CrowdAgent a in agents)
            {
                if (a.Birth != 0) continue; // недолезшие остаются в земле
                Vector3 at = a.ShownPos;
                float far = Vector3.Distance(at, hero);
                fliers.Add(new Flier
                {
                    At = back.Point(at), Turn = back.Turn * Quaternion.Euler(0f, a.ShownYaw * Mathf.Rad2Deg, 0f), Seed = a.Seed, Scale = a.Scale,
                    Speed = up * Random.Range(3f, 7.5f) + Random.insideUnitSphere * 1.5f,
                    Axis = Random.onUnitSphere, Spin = Random.Range(40f, 230f), Aim = Random.insideUnitSphere,
                    // Срываются волной: сначала ближние.
                    Wait = far * 0.022f + Random.Range(0f, 0.45f),
                });
            }
        }

        private void LateUpdate()
        {
            if (space == null || space.Current == null || fliers.Count == 0) return;
            Fly(WorldTime.DeltaTime);
            Draw(Camera.main);
        }

        private void Fly(float dt)
        {
            ShoreBody to = space.Current;
            bool stone = to.Piece == null;
            for (int i = fliers.Count - 1; i >= 0; i--)
            {
                Flier f = fliers[i];
                f.Age += dt;
                if (f.Age > Life + f.Seed * 3f || (to == from && f.Wait > 0f))
                {
                    Remove(i);
                    continue;
                }
                if ((f.Wait -= dt) > 0f)
                {
                    fliers[i] = f;
                    continue;
                }
                // К столбу летят мимо, широким роем. В кусок врезаются снизу и с боков.
                Vector3 aim = stone
                    ? to.Now.Point(f.Aim * 34f + new Vector3(0f, 6f, 0f))
                    : to.Now.Point(new Vector3(f.Aim.x * to.Half.x * 0.8f, -9f, f.Aim.z * to.Half.y * 0.8f));
                Vector3 way = aim - f.At;
                f.Speed = Vector3.ClampMagnitude(f.Speed + way.normalized * (Pull * dt), Fastest);
                f.At += f.Speed * dt;
                f.Turn = Quaternion.AngleAxis(f.Spin * dt, f.Axis) * f.Turn;
                if (!stone)
                {
                    Vector3 local = to.Now.Unpoint(f.At);
                    if (local.y < 0.3f && Mathf.Abs(local.x) < to.Half.x && Mathf.Abs(local.z) < to.Half.y)
                    {
                        Remove(i);
                        continue;
                    }
                }
                fliers[i] = f;
            }
        }

        private void Remove(int i)
        {
            fliers[i] = fliers[fliers.Count - 1];
            fliers.RemoveAt(fliers.Count - 1);
        }

        private void Draw(Camera camera)
        {
            EnemyCrowdBake bake = crowd.Bake;
            if (camera == null || fliers.Count == 0) return;
            int frames = bake.Frames, details = bake.details.Length, buckets = frames * details, count = fliers.Count;
            if (counts == null || counts.Length != buckets)
            {
                counts = new int[buckets];
                starts = new int[buckets];
            }
            if (bucketOf == null || bucketOf.Length < count) bucketOf = new int[Mathf.NextPowerOfTwo(count)];
            if (!instances.IsCreated || instances.Length < count)
            {
                if (instances.IsCreated) instances.Dispose();
                instances = new NativeArray<EnemyCrowdView.Instance>(Mathf.NextPowerOfTwo(count), Allocator.Persistent);
            }

            System.Array.Clear(counts, 0, buckets);
            Vector3 eye = camera.transform.position;
            float tick = Mathf.Floor(Time.time * 12f) / 12f; // тот же рисованный темп, что у всей толпы
            ShorePose world = space.World;
            for (int i = 0; i < count; i++)
            {
                Flier f = fliers[i];
                int detail = Vector3.Distance(world.Point(f.At), eye) < 26f ? 0 : details - 1;
                // Бегут по воздуху, каждый в своём темпе.
                int pose = bake.idleFrames + (int)(Mathf.Repeat(tick * (0.9f + f.Seed) + f.Seed * 7f, 1f) * bake.runFrames) % bake.runFrames;
                bucketOf[i] = detail * frames + pose;
                counts[bucketOf[i]]++;
            }
            for (int bucket = 0, start = 0; bucket < buckets; bucket++)
            {
                starts[bucket] = start;
                start += counts[bucket];
                counts[bucket] = 0;
            }
            for (int i = 0; i < count; i++)
            {
                Flier f = fliers[i];
                // Крутится вокруг живота, а не вокруг пяток.
                Quaternion turn = world.Turn * f.Turn;
                Vector3 at = world.Point(f.At) + (f.Wait > 0f ? Vector3.zero : world.Turn * f.Turn * Vector3.up * -0.9f + world.Turn * (from != null ? from.Now.Turn : Quaternion.identity) * Vector3.up * 0.9f);
                Matrix4x4 matrix = Matrix4x4.TRS(at, turn, Vector3.one * f.Scale);
                int bucket = bucketOf[i];
                instances[starts[bucket] + counts[bucket]++] = new EnemyCrowdView.Instance { objectToWorld = matrix, prevObjectToWorld = matrix };
            }

            var box = new Bounds(eye, Vector3.one * 2000f);
            for (int bucket = 0; bucket < buckets; bucket++)
            {
                if (counts[bucket] == 0) continue;
                EnemyCrowdBake.Detail detail = bake.details[bucket / frames];
                int parts = detail.materials.Length;
                for (int part = 0; part < parts; part++)
                {
                    var draw = new RenderParams(bake.materials[detail.materials[part]])
                    {
                        worldBounds = box, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off, motionVectorMode = MotionVectorGenerationMode.Camera,
                    };
                    Graphics.RenderMeshInstanced(draw, detail.mesh, bucket % frames * parts + part, instances, Mathf.Min(counts[bucket], 1000), starts[bucket]);
                }
            }
        }
    }
}
