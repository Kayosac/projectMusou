using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Размеры сетки и работа с её номерами. В клетке до трёх этажей, поэтому толпа проходит и под мостом, и по мосту.
    /// Узел это клетка и этаж вместе: клетка * Layers + этаж, этаж 0 самый верхний.
    /// </summary>
    public struct CrowdGrid
    {
        public const int Layers = 3;
        public const float NoFloor = -100000f;

        public float2 Min;
        public int2 Size;
        public float Cell;
        /// <summary>На такую ступеньку враг просто шагает, м.</summary>
        public float Step;

        public int Cells => Size.x * Size.y;
        public int Nodes => Cells * Layers;

        public int2 CellAt(float2 p) => math.clamp((int2)math.floor((p - Min) / Cell), 0, Size - 1);
        public int2 CellOf(int node) => new int2(node / Layers % Size.x, node / Layers / Size.x);
        public float2 Center(int2 cell) => Min + ((float2)cell + 0.5f) * Cell;
        public bool Inside(int2 cell) => cell.x >= 0 && cell.y >= 0 && cell.x < Size.x && cell.y < Size.y;
        public int First(int2 cell) => (cell.y * Size.x + cell.x) * Layers;

        /// <summary>Восемь сторон по кругу, противоположная стоит через четыре.</summary>
        public static int2 Offset(int side)
        {
            switch (side)
            {
                case 0: return new int2(1, 0);
                case 1: return new int2(1, 1);
                case 2: return new int2(0, 1);
                case 3: return new int2(-1, 1);
                case 4: return new int2(-1, 0);
                case 5: return new int2(-1, -1);
                case 6: return new int2(0, -1);
                default: return new int2(1, -1);
            }
        }

        public static int Side(int2 offset)
        {
            if (offset.x > 0) return offset.y > 0 ? 1 : offset.y < 0 ? 7 : 0;
            if (offset.x < 0) return offset.y > 0 ? 3 : offset.y < 0 ? 5 : 4;
            return offset.y > 0 ? 2 : 6;
        }

        /// <summary>Куда ведёт сторона side из узла. -1, если туда не пройти.</summary>
        public int Next(int node, int side, in NativeArray<ushort> links)
        {
            int layer = links[node] >> (side * 2) & 3;
            return layer == 0 ? -1 : First(CellOf(node) + Offset(side)) + layer - 1;
        }

        /// <summary>Этаж под ногами: самый высокий из тех, что не выше стоп. -1, если пола нет.</summary>
        public int NodeUnder(float3 feet, in NativeArray<float> floor)
        {
            int first = First(CellAt(feet.xz));
            for (int i = first; i < first + Layers; i++)
                if (floor[i] > NoFloor && floor[i] <= feet.y + Step + 0.1f) return i;
            return -1;
        }
    }

    /// <summary>
    /// Карта, по которой ходит толпа, и путь к игроку. Путь один на всех: волна расходится от игрока по карте,
    /// каждый враг просто идёт туда, где число меньше. Поэтому тысяча врагов ищет дорогу за ту же цену, что и один.
    /// </summary>
    public sealed class EnemyCrowdField : IDisposable
    {
        public const int Far = 1 << 28;

        private const byte Walk = 1, Tight = 2;

        public CrowdGrid Grid;
        public NativeArray<float> Floor;
        public NativeArray<ushort> Links;
        /// <summary>Куда толпа вообще может дойти от своих точек появления.</summary>
        public NativeArray<byte> Reach;
        /// <summary>Длина пути до игрока, готовая для чтения. Одна клетка это 10.</summary>
        public NativeArray<int> Cost;

        private NativeArray<byte> kind;
        private NativeArray<int> nextCost, queue;
        private NativeArray<byte> queued;
        private NativeArray<int2> seeds;
        private NativeArray<ushort> density;
        private JobHandle path;
        private bool searching;

        public float BuildMilliseconds { get; private set; }

        /// <summary>Снимает карту с коллайдеров сцены. Игрока на это время надо убрать из физики.</summary>
        public EnemyCrowdField(Bounds area, float cell, float step, float maxDrop, float bodyRadius, float bodyHeight, LayerMask ground)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Grid = new CrowdGrid
            {
                Min = new float2(area.min.x, area.min.z),
                Size = math.max(1, (int2)math.ceil(new float2(area.size.x, area.size.z) / cell)),
                Cell = cell,
                Step = step,
            };
            int nodes = Grid.Nodes;
            Floor = new NativeArray<float>(nodes, Allocator.Persistent);
            Links = new NativeArray<ushort>(nodes, Allocator.Persistent);
            Reach = new NativeArray<byte>(nodes, Allocator.Persistent);
            Cost = new NativeArray<int>(nodes, Allocator.Persistent);
            kind = new NativeArray<byte>(nodes, Allocator.Persistent);
            nextCost = new NativeArray<int>(nodes, Allocator.Persistent);
            queue = new NativeArray<int>(nodes + 1, Allocator.Persistent);
            queued = new NativeArray<byte>(nodes, Allocator.Persistent);
            seeds = new NativeArray<int2>(256, Allocator.Persistent);
            density = new NativeArray<ushort>(Grid.Cells, Allocator.Persistent);
            for (int i = 0; i < nodes; i++) Cost[i] = Far;

            Physics.SyncTransforms();
            FindFloors(area, ground);
            FindWalls(bodyRadius, bodyHeight, ground);
            new LinkJob { Grid = Grid, MaxDrop = maxDrop, Floor = Floor, Kind = kind, Links = Links }.Schedule(nodes, 1024).Complete();
            BuildMilliseconds = (float)watch.Elapsed.TotalMilliseconds;
        }

        public void Dispose()
        {
            path.Complete();
            Floor.Dispose();
            Links.Dispose();
            Reach.Dispose();
            Cost.Dispose();
            kind.Dispose();
            nextCost.Dispose();
            queue.Dispose();
            queued.Dispose();
            seeds.Dispose();
            density.Dispose();
        }

        /// <summary>Местность переехала целиком, без поворота: карта едет вместе с ней.</summary>
        public void Shift(float3 by)
        {
            path.Complete();
            Grid.Min += by.xz;
            if (by.y != 0f) new RaiseJob { By = by.y, Floor = Floor }.Run();
        }

        [BurstCompile]
        private struct RaiseJob : IJob
        {
            public float By;
            public NativeArray<float> Floor;

            public void Execute()
            {
                for (int i = 0; i < Floor.Length; i++)
                    if (Floor[i] > CrowdGrid.NoFloor) Floor[i] += By;
            }
        }

        /// <summary>Лучи сверху вниз, этаж за этажом.</summary>
        private void FindFloors(Bounds area, LayerMask ground)
        {
            int cells = Grid.Cells;
            float bottom = area.min.y;
            var query = new QueryParameters(ground, false, QueryTriggerInteraction.Ignore);
            var from = new NativeArray<float>(cells, Allocator.TempJob);
            var rays = new NativeArray<RaycastCommand>(cells, Allocator.TempJob);
            var hits = new NativeArray<RaycastHit>(cells, Allocator.TempJob);
            for (int i = 0; i < cells; i++) from[i] = area.max.y;

            for (int layer = 0; layer < CrowdGrid.Layers; layer++)
            {
                for (int i = 0; i < cells; i++)
                    rays[i] = new RaycastCommand(Point(i, from[i]), Vector3.down, query, math.max(from[i] - bottom, 0.001f));
                RaycastCommand.ScheduleBatch(rays, hits, 256).Complete();
                for (int i = 0; i < cells; i++)
                {
                    bool found = from[i] > bottom && hits[i].colliderEntityId != EntityId.None;
                    // Слишком крутой склон полом не считаем.
                    Floor[i * CrowdGrid.Layers + layer] = found && hits[i].normal.y > 0.6f ? hits[i].point.y : CrowdGrid.NoFloor;
                    from[i] = found ? hits[i].point.y - 0.05f : bottom;
                }
                if (layer == 0) continue;

                // Пол под чем-то настоящий, только если над ним видно низ этого «чего-то»: под мостом видно, внутри скалы нет.
                for (int i = 0; i < cells; i++)
                {
                    float floor = Floor[i * CrowdGrid.Layers + layer];
                    rays[i] = new RaycastCommand(Point(i, floor + 0.05f), Vector3.up, query, floor > CrowdGrid.NoFloor ? area.max.y - floor : 0.001f);
                }
                RaycastCommand.ScheduleBatch(rays, hits, 256).Complete();
                for (int i = 0; i < cells; i++)
                    if (hits[i].colliderEntityId == EntityId.None) Floor[i * CrowdGrid.Layers + layer] = CrowdGrid.NoFloor;
            }
            from.Dispose();
            rays.Dispose();
            hits.Dispose();
        }

        /// <summary>Примеряет тело к каждому узлу. Где тесно, туда толпа не ходит, только падает.</summary>
        private void FindWalls(float radius, float height, LayerMask ground)
        {
            int nodes = Grid.Nodes, count = 0;
            var query = new QueryParameters(ground, false, QueryTriggerInteraction.Ignore);
            var owner = new NativeArray<int>(nodes, Allocator.TempJob);
            var bodies = new NativeArray<OverlapCapsuleCommand>(nodes, Allocator.TempJob);
            for (int i = 0; i < nodes; i++)
            {
                if (Floor[i] <= CrowdGrid.NoFloor) continue;
                Vector3 low = Point(i / CrowdGrid.Layers, Floor[i] + Grid.Step + radius);
                Vector3 high = Point(i / CrowdGrid.Layers, Floor[i] + math.max(height - radius, Grid.Step + radius + 0.01f));
                bodies[count] = new OverlapCapsuleCommand(low, high, radius, query);
                owner[count++] = i;
            }
            if (count > 0)
            {
                var hits = new NativeArray<ColliderHit>(count, Allocator.TempJob);
                OverlapCapsuleCommand.ScheduleBatch(bodies.GetSubArray(0, count), hits, 256, 1).Complete();
                for (int i = 0; i < count; i++) kind[owner[i]] = hits[i].entityId == EntityId.None ? Walk : Tight;
                hits.Dispose();
            }
            owner.Dispose();
            bodies.Dispose();
        }

        private Vector3 Point(int cell, float y)
        {
            float2 p = Grid.Center(new int2(cell % Grid.Size.x, cell / Grid.Size.x));
            return new Vector3(p.x, y, p.y);
        }

        /// <summary>Может ли враг стоять в этом узле и дойти сюда своими ногами.</summary>
        public bool CanStand(int node) => node >= 0 && kind[node] == Walk && Reach[node] != 0;

        /// <summary>Ближайший к точке узел, где враг может стоять. -1, если рядом такого нет.</summary>
        public int NearestStand(Vector3 position, float radius, bool reachable)
        {
            int2 center = Grid.CellAt(((float3)position).xz);
            int range = (int)math.ceil(radius / Grid.Cell), best = -1;
            float bestScore = float.MaxValue;
            for (int z = -range; z <= range; z++)
                for (int x = -range; x <= range; x++)
                {
                    int2 cell = center + new int2(x, z);
                    if (!Grid.Inside(cell)) continue;
                    float flat = math.distance(Grid.Center(cell), ((float3)position).xz);
                    if (flat > radius) continue;
                    for (int i = Grid.First(cell), end = i + CrowdGrid.Layers; i < end; i++)
                    {
                        if (kind[i] != Walk || (reachable && Reach[i] == 0)) continue;
                        float score = flat + math.abs(Floor[i] - position.y);
                        if (score >= bestScore) continue;
                        bestScore = score;
                        best = i;
                    }
                }
            return best;
        }

        /// <summary>Ставит врага на ближайшее к точке место. false — рядом стоять негде.</summary>
        public bool Place(ref CrowdAgent who, Vector3 at, float radius)
        {
            int node = NearestStand(at, radius, true);
            if (node < 0) return false;
            float2 p = ((float3)at).xz;
            if (!Grid.CellAt(p).Equals(Grid.CellOf(node))) p = Grid.Center(Grid.CellOf(node));
            who.Pos = new float3(p.x, Floor[node], p.y);
            who.Node = node;
            who.Fall = 0f;
            who.Held = 0;
            who.Show();
            return true;
        }

        /// <summary>Отмечает всё, куда можно дойти из этого узла. Зовётся для каждой точки появления.</summary>
        public void MarkReachable(int start)
        {
            if (start < 0 || Reach[start] != 0) return;
            path.Complete();
            new ReachJob { Grid = Grid, Links = Links, Start = start, Reach = Reach, Queue = queue }.Run();
        }

        /// <summary>
        /// Запускает новую волну от игрока, если прошлая уже дошла. Считается в фоне и кадр не держит:
        /// пока она идёт, толпа живёт по прошлой.
        /// </summary>
        /// <returns>true, если Cost обновился. Никакие задачи не должны его в этот момент читать.</returns>
        public bool Refresh(Vector3 player, NativeArray<CrowdAgent> agents, int count, int crowdCost, bool wait = false)
        {
            bool ready = false;
            if (searching)
            {
                if (!path.IsCompleted && !wait) return false;
                path.Complete();
                (Cost, nextCost) = (nextCost, Cost);
                searching = false;
                ready = true;
            }

            int seedCount = FindSeeds(player);
            if (seedCount == 0) return ready;
            new DensityJob { Agents = agents, Count = count, Density = density }.Run();
            path = new PathJob
            {
                Grid = Grid, Floor = Floor, Links = Links, Reach = Reach, Density = density, CrowdCost = crowdCost,
                Seeds = seeds, SeedCount = seedCount, Cost = nextCost, Queue = queue, Queued = queued,
            }.Schedule();
            JobHandle.ScheduleBatchedJobs();
            searching = true;
            return ready;
        }

        /// <summary>
        /// Откуда пускать волну. Обычно это место игрока. Если он там, куда толпе не залезть,
        /// берём ближайшие к нему доступные места: враги соберутся внизу.
        /// </summary>
        private int FindSeeds(Vector3 player)
        {
            int under = Grid.NodeUnder(player, Floor);
            if (under >= 0 && kind[under] == Walk && Reach[under] != 0)
            {
                seeds[0] = new int2(under, 0);
                return 1;
            }

            int nearest = NearestStand(player, 14f, true);
            if (nearest < 0) return 0;
            float2 flat = ((float3)player).xz;
            float closest = math.distance(Grid.Center(Grid.CellOf(nearest)), flat), limit = closest + 0.8f;
            int2 center = Grid.CellAt(flat);
            int range = (int)math.ceil(limit / Grid.Cell), count = 0;
            for (int z = -range; z <= range; z++)
                for (int x = -range; x <= range; x++)
                {
                    int2 cell = center + new int2(x, z);
                    if (!Grid.Inside(cell)) continue;
                    float distance = math.distance(Grid.Center(cell), flat);
                    if (distance > limit) continue;
                    for (int i = Grid.First(cell), end = i + CrowdGrid.Layers; i < end && count < seeds.Length; i++)
                        if (kind[i] == Walk && Reach[i] != 0 && math.abs(Floor[i] - Floor[nearest]) < 2f)
                            seeds[count++] = new int2(i, (int)(math.max(distance - closest, 0f) / Grid.Cell * 10f));
                }
            return count;
        }

        /// <summary>Решает, из какого узла в какой можно шагнуть или спрыгнуть.</summary>
        [BurstCompile]
        private struct LinkJob : IJobParallelFor
        {
            public CrowdGrid Grid;
            public float MaxDrop;
            [ReadOnly] public NativeArray<float> Floor;
            [ReadOnly] public NativeArray<byte> Kind;
            [WriteOnly] public NativeArray<ushort> Links;

            public void Execute(int node)
            {
                if (Kind[node] == 0) return;
                int2 cell = Grid.CellOf(node);
                int links = 0, steps = 0;
                for (int side = 0; side < 8; side += 2)
                {
                    int layer = Level(node, cell + CrowdGrid.Offset(side));
                    if (layer >= 0) steps |= 1 << side;
                    else layer = Drop(node, cell + CrowdGrid.Offset(side));
                    links |= (layer + 1) << (side * 2);
                }
                // Наискосок только там, где свободны обе стороны угла: иначе враг срежет через стену.
                for (int side = 1; side < 8; side += 2)
                {
                    if ((steps >> (side - 1) & 1) == 0 || (steps >> ((side + 1) & 7) & 1) == 0) continue;
                    links |= (Level(node, cell + CrowdGrid.Offset(side)) + 1) << (side * 2);
                }
                Links[node] = (ushort)links;
            }

            private int Level(int node, int2 cell)
            {
                if (!Grid.Inside(cell)) return -1;
                int first = Grid.First(cell), best = -1;
                float closest = Grid.Step;
                for (int i = 0; i < CrowdGrid.Layers; i++)
                {
                    // В тесноту своим ходом не заходим, а упавшие туда могут выйти.
                    if (Kind[first + i] == 0 || (Kind[first + i] == Tight && Kind[node] == Walk)) continue;
                    float height = math.abs(Floor[first + i] - Floor[node]);
                    if (height > closest) continue;
                    closest = height;
                    best = i;
                }
                return best;
            }

            private int Drop(int node, int2 cell)
            {
                if (!Grid.Inside(cell)) return -1;
                int first = Grid.First(cell);
                for (int i = 0; i < CrowdGrid.Layers; i++)
                {
                    float drop = Floor[node] - Floor[first + i];
                    if (Kind[first + i] == 0 || drop < 0f) continue;
                    return drop > Grid.Step && drop <= MaxDrop ? i : -1;
                }
                return -1;
            }
        }

        /// <summary>Сколько врагов в каждой клетке. По густым местам путь дороже, и толпа сама ищет обход.</summary>
        [BurstCompile]
        private struct DensityJob : IJob
        {
            public int Count;
            [ReadOnly] public NativeArray<CrowdAgent> Agents;
            public NativeArray<ushort> Density;

            public void Execute()
            {
                for (int i = 0; i < Density.Length; i++) Density[i] = 0;
                for (int i = 0; i < Count; i++) Density[Agents[i].Node / CrowdGrid.Layers]++;
            }
        }

        [BurstCompile]
        private struct ReachJob : IJob
        {
            public CrowdGrid Grid;
            public int Start;
            [ReadOnly] public NativeArray<ushort> Links;
            public NativeArray<byte> Reach;
            public NativeArray<int> Queue;

            public void Execute()
            {
                int read = 0, write = 0;
                Queue[write++] = Start;
                Reach[Start] = 1;
                while (read < write)
                {
                    int node = Queue[read++];
                    for (int side = 0; side < 8; side++)
                    {
                        int next = Grid.Next(node, side, Links);
                        if (next < 0 || Reach[next] != 0) continue;
                        Reach[next] = 1;
                        Queue[write++] = next;
                    }
                }
            }
        }

        /// <summary>Волна от игрока: в каждом узле остаётся длина самого короткого пути до него.</summary>
        [BurstCompile]
        private struct PathJob : IJob
        {
            public CrowdGrid Grid;
            public int CrowdCost, SeedCount;
            [ReadOnly] public NativeArray<float> Floor;
            [ReadOnly] public NativeArray<ushort> Links;
            [ReadOnly] public NativeArray<byte> Reach;
            [ReadOnly] public NativeArray<ushort> Density;
            [ReadOnly] public NativeArray<int2> Seeds;
            public NativeArray<int> Cost, Queue;
            public NativeArray<byte> Queued;

            public void Execute()
            {
                for (int i = 0; i < Cost.Length; i++) Cost[i] = Far;
                int size = Queue.Length, read = 0, count = 0;
                for (int i = 0; i < SeedCount; i++)
                {
                    Cost[Seeds[i].x] = Seeds[i].y;
                    Queue[count++] = Seeds[i].x;
                    Queued[Seeds[i].x] = 1;
                }

                while (count > 0)
                {
                    int node = Queue[read];
                    if (++read == size) read = 0;
                    count--;
                    Queued[node] = 0;
                    int cost = Cost[node], layer = node % CrowdGrid.Layers + 1;
                    int2 cell = Grid.CellOf(node);
                    for (int side = 0; side < 8; side++)
                    {
                        int2 from = cell + CrowdGrid.Offset(side);
                        if (!Grid.Inside(from)) continue;
                        // Волна идёт навстречу врагам, поэтому смотрим, может ли сосед шагнуть к нам.
                        int back = (side + 4 & 7) * 2;
                        for (int i = Grid.First(from), end = i + CrowdGrid.Layers; i < end; i++)
                        {
                            if ((Links[i] >> back & 3) != layer || Reach[i] == 0) continue;
                            int next = cost + ((side & 1) == 0 ? 10 : 14) + math.min((int)Density[i / CrowdGrid.Layers], 3) * CrowdCost;
                            if (Floor[i] - Floor[node] > Grid.Step) next += 20;
                            if (next >= Cost[i]) continue;
                            Cost[i] = next;
                            if (Queued[i] != 0) continue;
                            Queued[i] = 1;
                            // Короткие пути вперёд очереди: так узлы реже пересчитываются.
                            if (count > 0 && next < Cost[Queue[read]])
                            {
                                if (--read < 0) read = size - 1;
                                Queue[read] = i;
                            }
                            else
                            {
                                int tail = read + count;
                                Queue[tail >= size ? tail - size : tail] = i;
                            }
                            count++;
                        }
                    }
                }
            }
        }
    }
}
