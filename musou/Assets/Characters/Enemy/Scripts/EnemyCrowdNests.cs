using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace Musou
{
    /// <summary>Как враги появляются. Все цифры крутятся в инспекторе прямо во время игры.</summary>
    [Serializable]
    public struct CrowdBirth
    {
        [Tooltip("Сколько врагов в секунду начинают вылезать, пока толпа не полная")] public float perSecond;
        [Range(0f, 1f), Tooltip("Какая доля вылезает вокруг игрока. Остальные появляются у точек появления и приходят издалека")] public float nearPlayer;
        [Tooltip("На каком расстоянии от игрока вылезают ближние: от и до, м")] public Vector2 ring;
        [Range(0f, 1f), Tooltip("Какая доля лезет из стен, если рядом есть подходящая стена. Остальные из земли")] public float walls;
        [Tooltip("Сколько врагов лезет из одного места разом: от и до")] public Vector2Int pack;

        public static CrowdBirth Default => new CrowdBirth
        {
            perSecond = 80f, nearPlayer = 0.6f, ring = new Vector2(8f, 24f), walls = 0.4f, pack = new Vector2Int(8, 26),
        };
    }

    /// <summary>
    /// Выбирает, откуда вылезет следующий враг. Лезут пачками: место выбирается одно на несколько врагов,
    /// поэтому земля вскипает пятнами, а не равномерно.
    /// </summary>
    public sealed class EnemyCrowdNests
    {
        public struct Place
        {
            public float3 Pos;
            public float Yaw;
            public int Node;
            public bool Wall;
        }

        // Так сделаны клипы Spawn_Wall: враг стоит в метре от стены, до начала целиком спрятан в ней.
        private const float WallGap = 1f, WallHeight = 1.85f, WallDepth = 1.25f, BodySide = 0.4f, Rough = 0.4f;
        private const float WallReach = 6f;

        private readonly EnemyCrowdField field;
        private readonly LayerMask ground;
        private readonly List<Place> walls = new List<Place>();
        private readonly List<Place> doors = new List<Place>();
        private float3 centre;
        private float spread, wallDebt;
        private int left, point;

        /// <summary>Сколько на уровне мест, где можно вылезти из стены.</summary>
        public int WallPlaces => walls.Count;

        public EnemyCrowdNests(EnemyCrowdField field, LayerMask ground)
        {
            this.field = field;
            this.ground = ground;
            FindWalls();
        }

        /// <summary>Местность переехала целиком, без поворота.</summary>
        public void Shift(float3 by)
        {
            for (int i = 0; i < walls.Count; i++)
            {
                Place place = walls[i];
                place.Pos += by;
                walls[i] = place;
            }
            doors.Clear();
            left = 0;
        }

        /// <param name="free">Не занято ли место другим врагом.</param>
        /// <returns>false — сейчас места не нашлось, попробовать в следующем кадре.</returns>
        public bool Next(Vector3 player, Vector3 view, Transform[] points, in CrowdBirth birth, Func<float2, bool> free, ref Random random, out Place place)
        {
            place = default;
            if (left <= 0 && !Open(player, view, points, birth, ref random)) return false;
            for (int turn = 0; turn < 10; turn++)
            {
                if (doors.Count > 0) place = doors[random.NextInt(doors.Count)];
                else if (!Ground(centre + Flat(random.NextFloat2Direction() * (spread * math.sqrt(random.NextFloat()))), out place)) continue;
                if (!free(place.Pos.xz)) continue;
                if (!place.Wall)
                {
                    // Из земли лезут примерно лицом к игроку, но вразнобой.
                    float2 to = ((float3)player).xz - place.Pos.xz;
                    place.Yaw = math.atan2(to.x, to.y) + random.NextFloat(-1.1f, 1.1f);
                }
                left--;
                // У стены помещается меньше, чем на земле, поэтому доля считается по врагам, а не по пачкам.
                wallDebt = math.clamp(wallDebt + birth.walls - (place.Wall ? 1f : 0f), -20f, 20f);
                return true;
            }
            left = 0; // тут уже тесно
            if (doors.Count > 0) wallDebt -= 5f; // следующие пусть лезут из земли
            return false;
        }

        /// <summary>Выбирает новое место для пачки.</summary>
        private bool Open(Vector3 player, Vector3 view, Transform[] points, in CrowdBirth birth, ref Random random)
        {
            doors.Clear();
            bool near = points.Length == 0 || random.NextFloat() < birth.nearPlayer;
            if (birth.walls > 0f && wallDebt >= 0f)
            {
                float3 around = near ? (float3)player : (float3)Point(points).position;
                float from = near ? birth.ring.x : 0f, to = near ? birth.ring.y + 6f : 25f;
                float2 ahead = math.normalizesafe(((float3)view).xz);
                float total = 0f;
                Place chosen = default;
                foreach (Place wall in walls)
                {
                    float distance = math.distance(wall.Pos, around);
                    if (distance < from || distance > to || math.distance(wall.Pos, player) < birth.ring.x) continue;
                    if (field.Cost[wall.Node] >= EnemyCrowdField.Far) continue;
                    // Стены, куда игрок смотрит, выпадают чаще.
                    float weight = math.dot(math.normalizesafe(wall.Pos.xz - ((float3)player).xz), ahead) > 0.5f ? 4f : 1f;
                    total += weight;
                    if (random.NextFloat() * total < weight) chosen = wall;
                }
                if (total > 0f)
                    foreach (Place other in walls)
                        if (math.distancesq(other.Pos, chosen.Pos) < WallReach * WallReach && math.distance(other.Pos, player) >= birth.ring.x) doors.Add(other);
            }
            left = random.NextInt(math.max(birth.pack.x, 1), math.max(birth.pack.y, birth.pack.x) + 1);
            if (doors.Count > 0)
            {
                left = math.min(left, doors.Count);
                return true;
            }

            spread = 1.2f + math.sqrt(left) * 0.75f;
            for (int turn = 0; turn < 16; turn++)
            {
                float3 at;
                if (near)
                {
                    float2 way = random.NextFloat2Direction();
                    // Чаще там, куда игрок смотрит: иначе самое интересное происходит за спиной.
                    if (math.dot(way, math.normalizesafe(((float3)view).xz)) < 0.2f && random.NextFloat() < 0.55f) continue;
                    at = (float3)player + Flat(way * random.NextFloat(birth.ring.x, math.max(birth.ring.y, birth.ring.x)));
                }
                else
                {
                    at = (float3)Point(points).position + Flat(random.NextFloat2Direction() * random.NextFloat(6f));
                    if (math.distance(at.xz, ((float3)player).xz) < birth.ring.x) continue;
                }
                if (!Ground(at, out Place place) || field.Cost[place.Node] >= EnemyCrowdField.Far) continue;
                centre = place.Pos;
                return true;
            }
            left = 0;
            return false;
        }

        private Transform Point(Transform[] points)
        {
            for (int i = 0; i < points.Length; i++)
            {
                Transform next = points[point++ % points.Length];
                if (next != null) return next;
            }
            return points[0];
        }

        /// <summary>Годится ли место, чтобы вылезти из земли: ровно, просторно и снизу не видно ног.</summary>
        private bool Ground(float3 at, out Place place)
        {
            place = default;
            CrowdGrid grid = field.Grid;
            int2 cell = grid.CellAt(at.xz);
            int first = grid.First(cell), node = -1;
            for (int i = first; i < first + CrowdGrid.Layers; i++)
                if (field.CanStand(i) && math.abs(field.Floor[i] - at.y) < 6f && (node < 0 || math.abs(field.Floor[i] - at.y) < math.abs(field.Floor[node] - at.y))) node = i;
            if (node < 0) return false;
            float floor = field.Floor[node];
            for (int side = 0; side < 8; side += 2)
            {
                int beside = grid.Next(node, side, field.Links);
                if (beside < 0 || math.abs(field.Floor[beside] - floor) > 0.3f) return false;
            }
            for (int i = node + 1; i < first + CrowdGrid.Layers; i++)
                if (field.Floor[i] > CrowdGrid.NoFloor && floor - field.Floor[i] < 3f) return false; // это мост, ноги торчали бы снизу
            float2 p = grid.Center(cell);
            place = new Place { Pos = new float3(p.x, floor, p.y), Node = node };
            return true;
        }

        /// <summary>Обходит края карты и ищет ровные стены, в которых враг помещается целиком.</summary>
        private void FindWalls()
        {
            const int Ways = 16, Probes = 9;
            CrowdGrid grid = field.Grid;
            var query = new QueryParameters(ground, false, QueryTriggerInteraction.Ignore);

            var edges = new List<int>();
            for (int node = 0; node < grid.Nodes; node++)
            {
                if (!field.CanStand(node)) continue;
                for (int side = 0; side < 8; side += 2)
                    if (grid.Next(node, side, field.Links) < 0)
                    {
                        edges.Add(node);
                        break;
                    }
            }
            if (edges.Count == 0) return;

            var found = new List<Place>();
            var normals = new List<float2>();
            var rays = new NativeArray<RaycastCommand>(edges.Count * Ways, Allocator.TempJob);
            var hits = new NativeArray<RaycastHit>(edges.Count * Ways, Allocator.TempJob);
            for (int i = 0; i < rays.Length; i++)
            {
                float2 p = grid.Center(grid.CellOf(edges[i / Ways]));
                math.sincos(i % Ways * (2f * math.PI / Ways), out float s, out float c);
                rays[i] = new RaycastCommand(new Vector3(p.x, field.Floor[edges[i / Ways]] + 1f, p.y), new Vector3(s, 0f, c), query, 1.9f);
            }
            RaycastCommand.ScheduleBatch(rays, hits, 256).Complete();
            var seen = new HashSet<int2>();
            for (int e = 0; e < edges.Count; e++)
            {
                int best = -1;
                for (int i = e * Ways; i < (e + 1) * Ways; i++)
                    if (hits[i].colliderEntityId != EntityId.None && math.abs(hits[i].normal.y) < 0.25f && (best < 0 || hits[i].distance < hits[best].distance)) best = i;
                if (best < 0) continue;
                float2 normal = math.normalizesafe(((float3)hits[best].normal).xz);
                float2 p = ((float3)hits[best].point).xz + normal * WallGap;
                float floor = field.Floor[edges[e]];
                int node = grid.NodeUnder(new float3(p.x, floor, p.y), field.Floor);
                if (!field.CanStand(node) || math.abs(field.Floor[node] - floor) > 0.4f || !seen.Add((int2)math.round(p / 0.8f))) continue;
                found.Add(new Place { Pos = new float3(p.x, field.Floor[node], p.y), Yaw = math.atan2(normal.x, normal.y), Node = node, Wall = true });
                normals.Add(normal);
            }
            rays.Dispose();
            hits.Dispose();
            if (found.Count == 0) return;

            // Девять лучей по силуэту. Врага ставим по самой глубокой точке стены: тогда в начале он весь в камне.
            // Выступы не мешают, он вылезает сквозь них, лишь бы не накрыли его в конце.
            rays = new NativeArray<RaycastCommand>(found.Count * Probes, Allocator.TempJob);
            hits = new NativeArray<RaycastHit>(found.Count * Probes, Allocator.TempJob);
            for (int i = 0; i < rays.Length; i++)
            {
                Place place = found[i / Probes];
                float2 normal = normals[i / Probes], aside = new float2(-normal.y, normal.x) * ((i % 3 - 1) * BodySide);
                float height = i % Probes / 3 == 0 ? 0.25f : i % Probes / 3 == 1 ? 0.95f : WallHeight;
                rays[i] = new RaycastCommand(place.Pos + new float3(aside.x, height, aside.y), new Vector3(-normal.x, 0f, -normal.y), query, WallGap + Rough);
            }
            RaycastCommand.ScheduleBatch(rays, hits, 256).Complete();
            for (int f = 0; f < found.Count; f++)
            {
                float close = float.MaxValue, deep = 0f;
                for (int i = f * Probes; i < (f + 1) * Probes; i++)
                {
                    float distance = hits[i].colliderEntityId != EntityId.None ? hits[i].distance : float.MaxValue;
                    close = math.min(close, distance);
                    deep = math.max(deep, distance);
                }
                if (deep > WallGap + Rough || deep - close > Rough) continue;
                Place place = found[f];
                place.Pos.xz -= normals[f] * (deep - WallGap);
                place.Node = grid.NodeUnder(place.Pos, field.Floor);
                if (!field.CanStand(place.Node) || math.abs(field.Floor[place.Node] - place.Pos.y) > 0.3f) continue;
                place.Pos.y = field.Floor[place.Node];
                if (Solid(place, normals[f])) walls.Add(place);
            }
            rays.Dispose();
            hits.Dispose();
        }

        /// <summary>Есть ли за поверхностью толща. Из тонкой стенки враг торчал бы с другой стороны.</summary>
        private bool Solid(in Place place, float2 normal)
        {
            CrowdGrid grid = field.Grid;
            for (float depth = 0.4f; depth <= WallDepth + 0.3f; depth += 0.4f)
            {
                int2 cell = grid.CellAt(place.Pos.xz - normal * (WallGap + depth));
                int first = grid.First(cell);
                // Верхний пол в этой точке это верх скалы. Он должен быть выше врага.
                if (field.Floor[first] > CrowdGrid.NoFloor && field.Floor[first] < place.Pos.y + WallHeight) return false;
                for (int i = first; i < first + CrowdGrid.Layers; i++)
                    if (field.Floor[i] > CrowdGrid.NoFloor && math.abs(field.Floor[i] - place.Pos.y) < 1.5f) return false;
            }
            return true;
        }

        private static float3 Flat(float2 v) => new float3(v.x, 0f, v.y);
    }
}
