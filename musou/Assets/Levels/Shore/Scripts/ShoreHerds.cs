using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Musou
{
    /// <summary>
    /// Толпа на всех кусках сразу. На соседних живут свои враги: бегают по ним, как по земле, хотя для героини это стены и потолок,
    /// и сбегаются туда, откуда до неё ближе всего. Через сгиб переходят ногами, с остальных срываются и падают на неё.
    /// Настоящая толпа, с которой можно драться, всегда одна: на куске под ногами героини (EnemyCrowd).
    /// </summary>
    [DefaultExecutionOrder(1100)] // после толпы и камеры
    public sealed class ShoreHerds : MonoBehaviour, EnemyCrowd.IBeyond
    {
        [Serializable]
        public struct Life
        {
            [Range(0, 1500), Tooltip("Сколько врагов живёт на каждом куске, пока героини на нём нет")] public int dwellers;
            [Range(0f, 60f), Tooltip("Сколько врагов в секунду срывается к героине с соседнего куска, если он совсем рядом. С далёких до трёх раз меньше")] public float rain;
            [Range(0f, 1f), Tooltip("Какая доля толпы сразу прыгает следом, когда героиня меняет кусок")] public float follow;
            [Range(0f, 1f), Tooltip("Какую долю толпы набирать из тех, кто прибежал и свалился сверху. Остальные вылезают из земли")] public float comers;

            public static Life Default => new Life { dwellers = 260, rain = 14f, follow = 0.45f, comers = 0.35f };
        }

        private const float Far = 240f, BurstPerSecond = 130f;
        private const int MostFliers = 320;

        private readonly ShoreSwarm swarm = new ShoreSwarm();
        private readonly List<CrowdAgent> flung = new List<CrowdAgent>();
        private ShoreSpace space;
        private EnemyCrowd crowd;
        private CrowdBatch batch;

        public Life Settings { get; set; } = Life.Default;
        /// <summary>Сколько сейчас летит и сколько долетело с начала карты.</summary>
        public int Flying => swarm.Count;
        public int Arrived => swarm.Arrived;
        /// <summary>Сколько перешло через сгибы своими ногами.</summary>
        public int Crossed { get; private set; }
        /// <summary>Сколько сбито прямо со стен.</summary>
        public int ShotDown { get; private set; }

        /// <summary>Заселяет куски. Звать, когда толпа уже проснулась.</summary>
        public void Open(ShoreSpace world, EnemyCrowd source)
        {
            space = world;
            crowd = source;
            Crossed = ShotDown = 0;
            swarm.Bind(world, source);
            source.Beyond = this;
            foreach (ShoreBody body in world.Bodies)
                if (body.Ground != null) source.Populate(body.Ground, Crew(body));
            batch ??= source.Bake.Batch(source.gameObject.layer);
            enabled = true;
        }

        public void Close()
        {
            enabled = false;
            swarm.Clear();
            batch?.Submit(0, 0f, 0f);
            if (crowd == null) return;
            crowd.Spare = 0;
            crowd.Beyond = null;
        }

        private void OnDestroy() => batch?.Dispose();

        /// <summary>Героиня ушла с куска. Толпа на нём осталась, часть прыгает следом. Ногами догонять проще, поэтому через сгиб прыгают немногие.</summary>
        public void Follow(ShoreBody left, bool overCrease)
        {
            if (left?.Ground?.Herd == null) return;
            left.Chasing = (int)(left.Ground.Herd.Count * Settings.follow * (overCrease ? 0.3f : 1f));
        }

        /// <summary>Сколько врагов живёт на куске, пока героини на нём нет.</summary>
        private int Crew(ShoreBody body) => Mathf.CeilToInt(Settings.dwellers * body.Share);

        private bool Ready => space != null && space.Current != null && crowd != null && batch != null;

        private void Update()
        {
            if (!Ready) return;
            crowd.Spare = (int)(crowd.Room * Settings.comers);
            float dt = Mathf.Min(Time.deltaTime, 0.05f) * WorldTime.Pace;
            for (int i = 0; i < space.Bodies.Count; i++)
            {
                ShoreBody body = space.Bodies[i];
                EnemyCrowdHerd herd = Away(body);
                if (herd == null) continue;
                herd.Size = Crew(body);
                herd.Step(Target(body) + body.Offset, dt, (Time.frameCount + i & 1) == 0);
            }
        }

        private void LateUpdate()
        {
            if (!Ready) return;
            foreach (ShoreBody body in space.Bodies) Away(body)?.Finish();
            float dt = WorldTime.DeltaTime;
            Launch(dt);
            swarm.Fly(dt);
            Draw();
            swarm.Land();
            Cross();
        }

        /// <summary>Кто живёт на куске, пока толпа не на нём.</summary>
        private EnemyCrowdHerd Away(ShoreBody body) => body.Ground != null && body.Ground != crowd.Here ? body.Ground.Herd : null;

        /// <summary>Сгиб между этим куском и тем, что держит героиню.</summary>
        private ShoreCrease Joint(ShoreBody body)
        {
            foreach (ShoreCrease crease in space.Creases)
                if (!crease.Broken && (crease.A == body && crease.B == space.Current || crease.B == body && crease.A == space.Current)) return crease;
            return null;
        }

        /// <summary>
        /// Куда им бежать, в координатах куска. Соседи по сгибу — за край, к героине. Остальные — под ней, если она прямо над ними,
        /// иначе к ближайшему к ней краю.
        /// </summary>
        private Vector3 Target(ShoreBody body)
        {
            Vector3 hero = body.Home.InverseTransformPoint(space.Hero), at;
            ShoreCrease joint = Joint(body);
            if (joint != null)
            {
                Vector3 out_ = joint.Out(body), along = Vector3.Cross(Vector3.up, out_), middle = joint.At(body);
                float room = Mathf.Max(joint.HalfWidth - 3f, 0f);
                at = middle + out_ * 6f + along * Mathf.Clamp(Vector3.Dot(hero - middle, along), -room, room);
            }
            else at = new Vector3(Mathf.Clamp(hero.x, 5f - body.Half.x, body.Half.x - 5f), 0f, Mathf.Clamp(hero.z, 5f - body.Half.y, body.Half.y - 5f));
            EnemyCrowdField field = body.Ground.Field;
            int node = field.Grid.NodeUnder(at + body.Offset + Vector3.up * 200f, field.Floor);
            at.y = node >= 0 ? field.Floor[node] - body.Offset.y : 0f;
            return at;
        }

        // ───────── Прыжок ─────────

        private void Launch(float dt)
        {
            if (dt <= 0f) return;
            ShoreBody to = space.Current;
            int waiting = crowd.Here != null ? crowd.Count : to.Ground?.Herd != null ? to.Ground.Herd.Count : 0;
            int room = Mathf.Min((to.Ground != null ? crowd.RoomOn(to.Ground) : crowd.Target) - waiting, MostFliers) - swarm.Count;
            foreach (ShoreBody body in space.Bodies)
            {
                EnemyCrowdHerd herd = Away(body);
                if (herd == null || body == to || herd.Count == 0) continue;
                Vector3 target = Target(body);
                float rate = 0f;
                bool chase = body.Chasing > 0;
                if (chase) rate = BurstPerSecond;
                else if (to.Piece != null && !space.IsTurning && Joint(body) == null)
                {
                    float far = Vector3.Distance(body.Home.TransformPoint(target), space.Hero) / Far;
                    // Лишние, оставшиеся от прежней толпы, уходят быстрее.
                    rate = Settings.rain * crowd.Press * crowd.Flow * body.Share * Mathf.Lerp(1f, 0.3f, far) * Mathf.Max(1f, herd.Count / Mathf.Max(herd.Size, 1f));
                }
                body.Due = Mathf.Min(body.Due + rate * dt, 6f);
                for (; body.Due >= 1f; body.Due -= 1f)
                {
                    if (chase) body.Chasing--;
                    if (room <= 0) continue;
                    int who = Nearest(herd, target + body.Offset, chase ? 1000f : 55f);
                    if (who < 0) continue;
                    Leap(body, herd, who);
                    room--;
                }
            }
        }

        /// <summary>Из дюжины случайных тот, кто ближе всех к цели. Прыгают в основном из самой гущи, но не строем.</summary>
        private static int Nearest(EnemyCrowdHerd herd, Vector3 target, float reach)
        {
            int best = -1;
            float closest = reach * reach;
            for (int i = 0; i < 12; i++)
            {
                int index = Random.Range(0, herd.Count);
                CrowdAgent a = herd[index];
                float far = math.distancesq(a.Pos.xz, new float2(target.x, target.z));
                if (a.Birth != 0 || far >= closest) continue;
                closest = far;
                best = index;
            }
            return best;
        }

        private void Leap(ShoreBody body, EnemyCrowdHerd herd, int index)
        {
            CrowdAgent who = herd[index];
            herd.RemoveAt(index);
            ShorePose pose = body.Now;
            Quaternion turn = pose.Turn * Quaternion.Euler(0f, who.Yaw * Mathf.Rad2Deg, 0f);
            Vector3 speed = pose.Turn * Vector3.up * Random.Range(5f, 9f) + turn * Vector3.forward * Random.Range(2f, 5f) + Random.insideUnitSphere * 1.5f;
            swarm.Throw(who, pose.Point((Vector3)who.Pos - body.Offset), turn, speed);
        }

        /// <summary>
        /// Волна от пройденного испытания: кто из дальней толпы стоял между from и to метрами от середины, взлетает и падает
        /// не ближе clear метров от героини. Живых врагов не трогает, их подбрасывает сама волна. Середина в сцене.
        /// </summary>
        /// <returns>Скольких подняла.</returns>
        public int Fling(Vector3 middle, float from, float to, float clear, int most)
        {
            if (!Ready || space.IsTurning || most <= 0) return 0;
            crowd.Lift(middle, from, to, most, flung);
            Quaternion back = Quaternion.Inverse(space.World.Turn);
            foreach (CrowdAgent who in flung)
            {
                Vector3 off = (Vector3)who.Pos - middle;
                off.y = 0f;
                Vector3 way = off.sqrMagnitude > 0.01f ? off.normalized : Vector3.forward, speed = way * Random.Range(9f, 17f) + Vector3.up * Random.Range(12f, 22f);
                swarm.Throw(who, space.World.Unpoint(who.Pos), back * Quaternion.Euler(0f, who.Yaw * Mathf.Rad2Deg, 0f), back * speed, clear);
            }
            return flung.Count;
        }

        /// <summary>В кусок врезались: кто бегал рядом с этим местом, того стряхивает. Место в координатах куска.</summary>
        /// <returns>Скольких стряхнуло.</returns>
        public int Spill(ShoreBody body, Vector3 at, float radius, Vector3 away, int most)
        {
            EnemyCrowdHerd herd = Ready ? Away(body) : null;
            if (herd == null || herd.Count == 0) return 0;
            herd.Finish();
            most = Mathf.Min(most, MostFliers - swarm.Count);
            int done = 0;
            for (int i = herd.Count - 1; i >= 0 && done < most; i--)
            {
                CrowdAgent who = herd[i];
                Vector3 local = (Vector3)who.Pos - body.Offset, off = local - at;
                if (who.Birth != 0 || off.x * off.x + off.z * off.z > radius * radius) continue;
                herd.RemoveAt(i);
                off.y = 0f;
                ShorePose pose = body.Now;
                Vector3 speed = pose.Turn * (off.normalized * Random.Range(4f, 11f) + Vector3.up * Random.Range(10f, 20f)) + away * Random.Range(2f, 6f);
                swarm.Throw(who, pose.Point(local), pose.Turn * Quaternion.Euler(0f, who.Yaw * Mathf.Rad2Deg, 0f), speed);
                done++;
            }
            return done;
        }

        // ───────── Через сгиб ─────────

        /// <summary>Добежавшие до сгиба переходят на кусок героини.</summary>
        private void Cross()
        {
            ShoreBody to = space.Current;
            if (space.IsTurning || crowd.Here == null || crowd.Here != to.Ground) return;
            foreach (ShoreCrease crease in space.Creases)
            {
                if (crease.Broken || crease.A != to && crease.B != to) continue;
                ShoreBody from = crease.A == to ? crease.B : crease.A;
                EnemyCrowdHerd herd = Away(from);
                if (herd == null) continue;
                Vector3 edge = crease.At(from) + from.Offset, out_ = crease.Out(from), along = Vector3.Cross(Vector3.up, out_);
                for (int i = herd.Count - 1; i >= 0; i--)
                {
                    CrowdAgent who = herd[i];
                    Vector3 to_ = edge - (Vector3)who.Pos;
                    if (who.Birth != 0 || Vector3.Dot(to_, out_) > 1.3f || Mathf.Abs(Vector3.Dot(to_, along)) > crease.HalfWidth) continue;
                    Vector3 seen = from.Home.TransformPoint((Vector3)who.Pos - from.Offset), way = from.Home.TransformDirection(new Vector3(Mathf.Sin(who.Yaw), 0f, Mathf.Cos(who.Yaw)));
                    who.Yaw = Mathf.Atan2(way.x, way.z);
                    if (!crowd.Accept(who, seen - to.Home.TransformDirection(crease.Out(to)) * 0.6f, 3f)) continue;
                    herd.RemoveAt(i);
                    Crossed++;
                }
            }
        }

        // ───────── Под ударом ─────────

        void EnemyCrowd.IBeyond.Wake(Vector3 from, Vector3 to, float radius)
        {
            if (!Ready) return;
            from.y += ShoreSwarm.Middle;
            to.y += ShoreSwarm.Middle;
            swarm.Wake(from, to, radius);
            foreach (ShoreBody body in space.Bodies)
            {
                if (!Passes(body, from, to, out EnemyCrowdHerd herd)) continue;
                for (int i = herd.Count - 1; i >= 0; i--)
                {
                    Stance(body, herd[i], out Vector3 feet, out Vector3 up);
                    Vector3 middle = feet + up * ShoreSwarm.Middle;
                    if (herd[i].Birth == 0 && Beside(middle, from, to) <= radius + 0.55f && !Shed(body, herd, i, middle, up)) return;
                }
            }
        }

        void EnemyCrowd.IBeyond.Wake(Vector3 from, Vector3 way, float reach, float wide)
        {
            if (!Ready) return;
            swarm.Wake(from, way, reach, wide);
            foreach (ShoreBody body in space.Bodies)
            {
                if (!Passes(body, from, from + way * reach, out EnemyCrowdHerd herd)) continue;
                for (int i = herd.Count - 1; i >= 0; i--)
                {
                    Stance(body, herd[i], out Vector3 feet, out Vector3 up);
                    if (herd[i].Birth == 0 && OnLine(feet, up, from, way, reach, wide, out _, out Vector3 spot) && !Shed(body, herd, i, spot, up)) return;
                }
            }
        }

        bool EnemyCrowd.IBeyond.Sight(Vector3 from, Vector3 way, float reach, float wide, out float distance)
        {
            distance = reach;
            if (!Ready) return false;
            bool found = swarm.Sight(from, way, ref distance, wide);
            foreach (ShoreBody body in space.Bodies)
            {
                if (!Passes(body, from, from + way * distance, out EnemyCrowdHerd herd)) continue;
                for (int i = 0; i < herd.Count; i++)
                {
                    Stance(body, herd[i], out Vector3 feet, out Vector3 up);
                    if (herd[i].Birth != 0 || !OnLine(feet, up, from, way, distance, wide, out float near, out _)) continue;
                    distance = near;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>Сбит со стены: отлетает от неё и падает уже к героине. spot — та точка тела, в которую метят.</summary>
        private bool Shed(ShoreBody body, EnemyCrowdHerd herd, int index, Vector3 spot, Vector3 up)
        {
            CrowdAgent who = herd[index];
            Vector3 way = body.Home.TransformDirection(new Vector3(Mathf.Sin(who.Yaw), 0f, Mathf.Cos(who.Yaw)));
            who.Yaw = Mathf.Atan2(way.x, way.z);
            ShoreSwarm.Prepare(ref who, crowd.Bake);
            if (!crowd.Dive(who, spot + Vector3.down * ShoreSwarm.Middle, up * 4f, ShoreSwarm.Weight)) return false;
            herd.RemoveAt(index);
            ShotDown++;
            return true;
        }

        /// <summary>Где враг с чужого куска стоит в сцене и куда у него верх.</summary>
        private static void Stance(ShoreBody body, in CrowdAgent who, out Vector3 feet, out Vector3 up)
        {
            Quaternion turn = body.Pose.Turn;
            feet = body.Pose.At + turn * ((Vector3)who.Pos - body.Offset);
            up = turn * Vector3.up;
        }

        /// <summary>Может ли отрезок задеть кого-то на этом куске.</summary>
        private bool Passes(ShoreBody body, Vector3 from, Vector3 to, out EnemyCrowdHerd herd)
        {
            const float tall = 20f, spare = 3f;
            herd = Away(body);
            if (herd == null || herd.Count == 0) return false;
            body.Pose = new ShorePose(body.Home.position, body.Home.rotation);
            Vector3 a = body.Pose.Unpoint(from), b = body.Pose.Unpoint(to);
            if (Mathf.Min(a.y, b.y) > tall || Mathf.Max(a.y, b.y) < -spare
                || Mathf.Min(a.x, b.x) > body.Half.x + spare || Mathf.Max(a.x, b.x) < -body.Half.x - spare
                || Mathf.Min(a.z, b.z) > body.Half.y + spare || Mathf.Max(a.z, b.z) < -body.Half.y - spare) return false;
            herd.Finish();
            return true;
        }

        /// <summary>Расстояние от точки до отрезка.</summary>
        public static float Beside(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector3 way = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(point - a, way) / Mathf.Max(way.sqrMagnitude, 0.0001f));
            return Vector3.Distance(point, a + way * t);
        }

        /// <summary>
        /// Задевает ли луч тело, как бы оно ни было повёрнуто. spot — в какое место тела. Настоящим враг станет так, чтобы
        /// его середина пришлась на это место: тогда и бой посчитает, что пуля попала.
        /// </summary>
        public static bool OnLine(Vector3 feet, Vector3 up, Vector3 from, Vector3 way, float reach, float wide, out float distance, out Vector3 spot)
        {
            const float tall = 1.75f;
            Vector3 off = feet - from;
            float lean = Vector3.Dot(up, way), along = Vector3.Dot(off, way), rise = Vector3.Dot(off, up), straight = 1f - lean * lean;
            float height = Mathf.Clamp(straight > 0.001f ? (lean * along - rise) / straight : 0f, 0f, tall);
            spot = feet + up * height;
            distance = Vector3.Dot(spot - from, way);
            return distance > 0f && distance < reach && (from + way * distance - spot).sqrMagnitude < wide * wide;
        }

        // ───────── Картинка ─────────

        private void Draw()
        {
            int most = swarm.Count;
            foreach (ShoreBody body in space.Bodies) most += Away(body)?.Count ?? 0;
            batch.Reserve(Mathf.NextPowerOfTwo(Mathf.Max(most, 1024)));
            NativeArray<CrowdInstance> into = batch.Fill();
            int count = 0;
            foreach (ShoreBody body in space.Bodies)
            {
                EnemyCrowdHerd herd = Away(body);
                if (herd == null || herd.Count == 0) continue;
                ShoreCrease joint = Joint(body);
                new FillJob
                {
                    Count = herd.Count, First = count, IdleFrames = crowd.Bake.idleFrames, RunFrames = crowd.Bake.runFrames, Births = crowd.Births, Agents = herd.Agents,
                    Offset = body.Offset, At = body.Home.position, Turn = body.Home.rotation, Upright = space.Current.Home.rotation,
                    Bends = joint != null, Edge = joint != null ? (float3)joint.At(body) : 0f, Out = joint != null ? (float3)joint.Out(body) : 0f, Into = into,
                }.Run();
                count += herd.Count;
            }
            swarm.Fill(into, ref count);
            CrowdLook look = crowd.Look;
            batch.Submit(count, look.simpleFrom, look.shadowRange);
        }

        /// <summary>Ставит врагов вместе с их куском. У сгиба каждый заранее выпрямляется под соседний кусок, чтобы не переломиться на самом краю.</summary>
        [BurstCompile]
        private struct FillJob : IJob
        {
            public int Count, First, IdleFrames, RunFrames;
            public bool Bends;
            public float3 Offset, At, Edge, Out;
            public quaternion Turn, Upright;
            [ReadOnly] public NativeArray<EnemyCrowdBake.Birth> Births;
            [ReadOnly] public NativeArray<CrowdAgent> Agents;
            public NativeArray<CrowdInstance> Into;

            public void Execute()
            {
                for (int i = 0; i < Count; i++)
                {
                    CrowdAgent a = Agents[i];
                    float3 local = a.ShownPos - Offset;
                    quaternion tilt = Turn;
                    if (Bends) tilt = math.slerp(Upright, Turn, math.smoothstep(1.3f, 6f, math.dot(Edge - local, Out)));
                    Into[First + i] = new CrowdInstance { Pos = At + math.mul(Turn, local), Tilt = tilt, Yaw = a.ShownYaw, Scale = a.Scale, Frame = Frame(a), Seed = a.Seed };
                }
            }

            private int Frame(in CrowdAgent a)
            {
                if (a.Birth == 0) return a.Running != 0 ? IdleFrames + Of(a.ShownPhase, RunFrames) : Of(a.ShownPhase, IdleFrames);
                EnemyCrowdBake.Birth birth = Births[a.Birth - 1];
                return birth.firstFrame + Of(a.ShownPhase, birth.frames);
            }

            private static int Of(float phase, int frames) => math.clamp((int)(phase * frames), 0, frames - 1);
        }
    }
}
