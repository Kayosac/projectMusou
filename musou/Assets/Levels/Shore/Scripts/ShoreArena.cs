using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Musou
{
    /// <summary>Большой кусок карты и место на нём под испытание: ровное, без дыр и построек, в стороне от выходов.</summary>
    public sealed class ShoreArena
    {
        private const float Steps = 1.7f;      // такие перепады высоты бою не мешают, м
        private const float FromPorts = 8f;    // от края круга до выхода с куска, м
        private const float FromStart = 25f;   // и до места, где начинается вылазка
        private const float Slack = 0.05f;     // места, которые хуже лучшего не больше чем на столько, считаем такими же

        public ShorePiece Piece;
        public Transform Home;
        /// <summary>Середина места, в координатах куска.</summary>
        public Vector3 At;
        /// <summary>Какая доля круга ровная и свободная, от 0 до 1.</summary>
        public float Open;

        /// <summary>Звать, когда кусок уже собран и его коллайдеры на месте. Одно и то же число всегда даёт одно и то же место.</summary>
        public static ShoreArena Find(ShorePiece piece, ShoreSlab slab, Transform home, float radius, int seed)
        {
            var arena = new ShoreArena { Piece = piece, Home = home };
            int width = slab.Width, reach = Mathf.CeilToInt(radius / ShoreSlab.Pitch);
            var free = new bool[width * slab.Depth];
            for (int z = 0; z < slab.Depth; z++)
                for (int x = 0; x < width; x++)
                    free[z * width + x] = slab.Solid(x, z) && Mathf.Abs(slab.Height(x, z)) < Steps
                        && !Physics.CheckSphere(home.TransformPoint(slab.Center(x, z) + Vector3.up * 1.6f), 1f, 1, QueryTriggerInteraction.Ignore);

            var places = new List<(Vector3 at, float open)>();
            for (int z = 0; z < slab.Depth; z++)
                for (int x = 0; x < width; x++)
                {
                    if (!free[z * width + x]) continue;
                    Vector3 at = slab.Center(x, z);
                    var flat = new Vector2(at.x, at.z);
                    if (Vector2.Distance(flat, piece.Start) < radius + FromStart || piece.Used.Exists(port => Vector2.Distance(flat, port.At) < radius + FromPorts)) continue;
                    int all = 0, good = 0;
                    for (int dz = -reach; dz <= reach; dz++)
                        for (int dx = -reach; dx <= reach; dx++)
                        {
                            if (new Vector2(dx, dz).magnitude * ShoreSlab.Pitch > radius) continue;
                            all++;
                            int nx = x + dx, nz = z + dz;
                            if (nx >= 0 && nz >= 0 && nx < width && nz < slab.Depth && free[nz * width + nx]) good++;
                        }
                    float open = good / (float)all;
                    arena.Open = Mathf.Max(arena.Open, open);
                    places.Add((at, open));
                }
            if (places.Count == 0)
            {
                arena.At = new Vector3(piece.Start.x, 0f, piece.Start.y);
                return arena;
            }
            places.RemoveAll(place => place.open < arena.Open - Slack);
            (arena.At, arena.Open) = places[new Random(seed * 131 + piece.Name.Length).Next(places.Count)];
            return arena;
        }
    }
}
