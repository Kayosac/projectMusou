using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace Musou
{
    /// <summary>
    /// Враги на куске, где героини сейчас нет. Ходят по тем же правилам, что и главная толпа (CrowdSteerJob), но сбегаются
    /// не к самой героине, а к месту, которое им укажут. Живых тел среди них нет, ударить их нельзя: для этого толпа
    /// должна перейти на их кусок, тогда они вливаются в неё там, где стоят (EnemyCrowd.Settle).
    /// Места считаются в осях карты куска, а не в сцене: сам кусок может висеть как угодно. Рисует их ShoreHerds.
    /// </summary>
    public sealed class EnemyCrowdHerd : IDisposable
    {
        private const float PathEvery = 0.5f, BirthsPerSecond = 5f;

        private readonly EnemyCrowd crowd;
        private readonly EnemyCrowd.Ground ground;
        private NativeArray<CrowdAgent> agents, next;
        private NativeArray<CrowdNeighbour> neighbours;
        private NativeArray<int> starts;
        private int2 size;
        private JobHandle step;
        private Random random;
        private bool stepping;
        private int frame;
        private float time, owed, sincePath = PathEvery, birthDue, tick = -1f;

        internal EnemyCrowdHerd(EnemyCrowd crowd, EnemyCrowd.Ground ground, int amount)
        {
            this.crowd = crowd;
            this.ground = ground;
            Size = amount;
            random = new Random(math.hash((float3)ground.Place.center) | 1u);
            size = math.max(1, (int2)math.ceil(new float2(ground.Place.size.x, ground.Place.size.z) / CrowdSortJob.Cell));
            starts = new NativeArray<int>(size.x * size.y + 1, Allocator.Persistent);
            Reserve(math.max(amount, 256));
            // Первые уже разбрелись по всему куску, вылезать им незачем.
            for (int i = 0; i < amount; i++) Appear(false);
        }

        public int Count { get; private set; }
        /// <summary>Сколько их тут живёт. Кто ушёл на другой кусок, вместо того вылезет новый.</summary>
        public int Size { get; set; }
        /// <summary>Читать после Finish.</summary>
        public NativeArray<CrowdAgent> Agents => agents;
        public CrowdAgent this[int index] => agents[index];

        public void Dispose()
        {
            Finish();
            agents.Dispose();
            next.Dispose();
            neighbours.Dispose();
            starts.Dispose();
        }

        /// <summary>Запускает шаг в фоне. Закончить его должен Finish в этом же кадре.</summary>
        /// <param name="target">Куда им бежать, в осях карты.</param>
        /// <param name="due">Их черёд. Вдали незачем считать каждый кадр: пропущенное время копится.</param>
        public void Step(Vector3 target, float dt, bool due)
        {
            owed += dt;
            if (!due || owed <= 0f) return;
            Finish();
            dt = owed;
            owed = 0f;
            frame++;
            time += dt;
            sincePath += dt;
            GiveBirth(dt);
            if (sincePath >= PathEvery)
            {
                ground.Field.Refresh(target, agents, Count, crowd.CrowdCost);
                sincePath = 0f;
            }
            if (Count == 0) return;

            EnemyFrames.Clock(out float from, out float to);
            if (tick >= 0f && tick <= to) from = tick;
            tick = to;
            CrowdNature nature = crowd.Nature;
            // Обступать им некого: подходят к самому месту.
            nature.stopDistance = new Vector2(0.3f, 0.8f);
            nature.playerRadius = 0f;
            EnemyCrowdField field = ground.Field;
            var sortMin = new float2(ground.Place.min.x, ground.Place.min.z);
            JobHandle sort = new CrowdSortJob { Count = Count, Min = sortMin, Size = size, Agents = agents, Starts = starts, Neighbours = neighbours }.Schedule();
            step = new CrowdSteerJob
            {
                Grid = field.Grid, Nature = nature, Haste = 1f, Player = target, DeltaTime = dt, Time = time, Frame = frame,
                SortMin = sortMin, SortSize = size, RunLength = crowd.Bake.runLength, IdleLength = crowd.Bake.idleLength, RunClipSpeed = crowd.RunClipSpeed,
                TickFrom = from, TickTo = to, Smooth = EnemyFrames.Smooth,
                Floor = field.Floor, Links = field.Links, Cost = field.Cost, Starts = starts, Neighbours = neighbours,
                RunToIdle = crowd.RunToIdle, IdleToRun = crowd.IdleToRun, Births = crowd.Births, Agents = agents, Next = next,
            }.Schedule(Count, 64, sort);
            stepping = true;
        }

        public void Finish()
        {
            if (!stepping) return;
            step.Complete();
            stepping = false;
            (agents, next) = (next, agents);
        }

        /// <summary>Добавляет врага там, где он стоит. Место уже в осях карты.</summary>
        public void Add(in CrowdAgent who)
        {
            Finish();
            Reserve(Count + 1);
            agents[Count] = next[Count] = who;
            Count++;
        }

        /// <summary>Враг пришёл с другого куска. false — рядом с этим местом стоять негде.</summary>
        public bool Accept(CrowdAgent who, Vector3 at, float radius)
        {
            if (!ground.Field.Place(ref who, at, radius)) return false;
            Add(who);
            return true;
        }

        /// <summary>На его номер переезжает последний.</summary>
        public void RemoveAt(int index)
        {
            Finish();
            Count--;
            agents[index] = agents[Count];
        }

        public void Clear()
        {
            Finish();
            Count = 0;
        }

        private void GiveBirth(float dt)
        {
            birthDue = Count < Size ? math.min(birthDue + BirthsPerSecond * dt, 4f) : 0f;
            for (; birthDue >= 1f && Count < Size; birthDue -= 1f) Appear(true);
        }

        private void Appear(bool crawling)
        {
            EnemyCrowdField field = ground.Field;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                int node = random.NextInt(field.Grid.Cells) * CrowdGrid.Layers + random.NextInt(CrowdGrid.Layers);
                if (!field.CanStand(node)) continue;
                float2 p = field.Grid.Center(field.Grid.CellOf(node));
                CrowdAgent a = crowd.Born(new float3(p.x, field.Floor[node], p.y), node, random.NextFloat(-math.PI, math.PI), ref random);
                if (crawling)
                {
                    a.Birth = (byte)(random.NextInt(crowd.Bake.groundBirths) + 1);
                    a.Phase = 0f;
                    a.Show();
                }
                Add(a);
                return;
            }
        }

        private void Reserve(int amount)
        {
            if (agents.IsCreated && agents.Length >= amount) return;
            int capacity = math.max(256, math.ceilpow2(amount));
            EnemyCrowd.Grow(ref agents, capacity);
            EnemyCrowd.Grow(ref next, capacity);
            EnemyCrowd.Grow(ref neighbours, capacity);
        }
    }
}
