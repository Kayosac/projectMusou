using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Кусок земли из восьмигранных столбов: таблица высот, по ней строятся картинка и коллайдер.
    /// Картинка с фасками и сколом под край, коллайдер простой, из квадратных столбов: по нему и бегут, и ищут дорогу враги.
    /// </summary>
    public sealed class ShoreSlab
    {
        /// <summary>Шаг столбов, м.</summary>
        public const float Pitch = 3f;
        public const float Void = float.NaN;

        private const float Bevel = 0.11f, Belly = 12f;
        private const int Block = 16;

        public readonly int Width, Depth;
        private readonly float[] height, bottom, tone;

        public ShoreSlab(int width, int depth, Func<int, int, float> heights, int seed, float deepest = 34f)
        {
            Width = width;
            Depth = depth;
            height = new float[width * depth];
            bottom = new float[width * depth];
            tone = new float[width * depth];
            float low = float.MaxValue;
            for (int z = 0; z < depth; z++)
                for (int x = 0; x < width; x++)
                {
                    float h = heights(x, z);
                    height[z * width + x] = h;
                    if (!float.IsNaN(h)) low = Math.Min(low, h);
                }
            for (int z = 0; z < depth; z++)
                for (int x = 0; x < width; x++)
                {
                    int i = z * width + x;
                    tone[i] = 0.08f + 0.84f * ShoreNoise.Hash(x, z, seed);
                    bottom[i] = low - (OnEdge(x, z) ? Mathf.Lerp(Belly + 1f, deepest, Mathf.Pow(ShoreNoise.Hash(x, z, seed + 5), 1.6f)) : Belly);
                }
        }

        public bool Solid(int x, int z) => x >= 0 && z >= 0 && x < Width && z < Depth && !float.IsNaN(height[z * Width + x]);
        public float Height(int x, int z) => Solid(x, z) ? height[z * Width + x] : Void;
        /// <summary>Середина столба относительно середины куска.</summary>
        public Vector3 Center(int x, int z) => new Vector3((x + 0.5f - Width * 0.5f) * Pitch, Solid(x, z) ? height[z * Width + x] : 0f, (z + 0.5f - Depth * 0.5f) * Pitch);
        private float Tone(int x, int z) => tone[z * Width + x];
        /// <summary>Где столб кончается снизу.</summary>
        public float Bottom(int x, int z) => bottom[z * Width + x];

        private bool OnEdge(int x, int z)
        {
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (!Solid(x + dx, z + dz)) return true;
            return false;
        }

        // ───────── Картинка ─────────

        public IEnumerable<ShoreMesh> Look()
        {
            for (int bz = 0; bz < Depth; bz += Block)
                for (int bx = 0; bx < Width; bx += Block)
                {
                    var mesh = new ShoreMesh();
                    for (int z = bz; z < Math.Min(bz + Block, Depth); z++)
                        for (int x = bx; x < Math.Min(bx + Block, Width); x++)
                        {
                            if (Solid(x, z)) Column(mesh, x, z);
                            Filler(mesh, x, z);
                        }
                    if (mesh.Triangles.Count > 0) yield return mesh;
                }
        }

        private static readonly int[] StepX = { 1, 1, 0, -1, -1, -1, 0, 1 }, StepZ = { 0, 1, 1, 1, 0, -1, -1, -1 };

        /// <summary>Угол k восьмигранника с такой апофемой. Грань k смотрит в сторону StepX, StepZ и лежит между углами k и k + 1.</summary>
        private static Vector3 Corner(int k, float apothem)
        {
            float angle = (k * 45f - 22.5f) * Mathf.Deg2Rad, radius = apothem / Mathf.Cos(22.5f * Mathf.Deg2Rad);
            return new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
        }

        private void Column(ShoreMesh mesh, int x, int z)
        {
            Vector3 c = Center(x, z);
            float h = c.y, own = Tone(x, z), deep = Bottom(x, z), rim = h - Bevel * 0.85f;
            c.y = 0f;
            for (int k = 0; k < 8; k++)
            {
                Vector3 a = c + Corner(k, Pitch * 0.5f), b = c + Corner(k + 1, Pitch * 0.5f);
                Vector3 innerA = c + Corner(k, Pitch * 0.5f - Bevel) + Vector3.up * h, innerB = c + Corner(k + 1, Pitch * 0.5f - Bevel) + Vector3.up * h;
                mesh.Triangle(c + Vector3.up * h, innerB, innerA, own, ShoreMesh.Top);
                mesh.Quad(At(a, rim), innerA, innerB, At(b, rim), own, ShoreMesh.Edge, ShoreMesh.Edge);

                int nx = x + StepX[k], nz = z + StepZ[k];
                bool diagonal = (k & 1) == 1;
                float to;
                if (diagonal) to = Fill(Math.Min(x, nx), Math.Min(z, nz), out float filler) ? filler : deep;
                else to = Solid(nx, nz) ? Height(nx, nz) - Bevel * 0.85f : deep;
                if (to < rim - 0.001f) Wall(mesh, a, b, rim, to, h, own);
                // Соседний столб может кончаться выше: снизу между ними тоже видна грань.
                if (!diagonal && Solid(nx, nz) && Bottom(nx, nz) > deep + 0.01f) Wall(mesh, a, b, Bottom(nx, nz), deep, h, own);
            }
            if (OnEdge(x, z))
                for (int k = 0; k < 8; k++) mesh.Triangle(At(c, deep), At(c + Corner(k, Pitch * 0.5f), deep), At(c + Corner(k + 1, Pitch * 0.5f), deep), own, 0.02f);
            else
            {
                const float half = Pitch * 0.5f;
                mesh.Quad(At(c + new Vector3(-half, 0f, -half), deep), At(c + new Vector3(half, 0f, -half), deep), At(c + new Vector3(half, 0f, half), deep), At(c + new Vector3(-half, 0f, half), deep), own, 0.02f, 0.02f);
            }
        }

        /// <summary>Грань вниз. Чем глубже под верхом столба, тем темнее.</summary>
        private static void Wall(ShoreMesh mesh, Vector3 a, Vector3 b, float from, float to, float top, float tone)
        {
            mesh.Quad(At(a, to), At(a, from), At(b, from), At(b, to), tone, Shade(top - to), Shade(top - from));
        }

        private static float Shade(float below) => Mathf.Lerp(ShoreMesh.Side, 0.02f, Mathf.Clamp01(below / 26f));
        private static Vector3 At(Vector3 p, float y) => new Vector3(p.x, y, p.z);

        /// <summary>Между четырьмя восьмигранниками остаётся ромб. Его закрывает тонкий столбик чуть ниже соседей.</summary>
        private bool Fill(int x, int z, out float top)
        {
            top = 0f;
            if (!Solid(x, z) || !Solid(x + 1, z) || !Solid(x, z + 1) || !Solid(x + 1, z + 1)) return false;
            top = Mathf.Min(Mathf.Min(Height(x, z), Height(x + 1, z)), Mathf.Min(Height(x, z + 1), Height(x + 1, z + 1))) - 0.04f - 0.05f * Tone(x, z);
            return true;
        }

        private void Filler(ShoreMesh mesh, int x, int z)
        {
            if (!Fill(x, z, out float top)) return;
            Vector3 c = Center(x, z) + new Vector3(Pitch * 0.5f, 0f, Pitch * 0.5f);
            float r = Pitch * 0.5f * (1f - Mathf.Tan(22.5f * Mathf.Deg2Rad));
            mesh.Quad(At(c + new Vector3(-r, 0f, 0f), top), At(c + new Vector3(0f, 0f, r), top), At(c + new Vector3(r, 0f, 0f), top), At(c + new Vector3(0f, 0f, -r), top), Tone(x, z), 0.56f, 0.56f);
        }

        // ───────── Коллайдер ─────────

        public ShoreMesh Body()
        {
            var mesh = new ShoreMesh();
            const float half = Pitch * 0.5f;
            for (int z = 0; z < Depth; z++)
                for (int x = 0; x < Width; x++)
                {
                    if (!Solid(x, z)) continue;
                    Vector3 c = Center(x, z);
                    float h = c.y;
                    Vector3 sw = c + new Vector3(-half, 0f, -half), se = c + new Vector3(half, 0f, -half), ne = c + new Vector3(half, 0f, half), nw = c + new Vector3(-half, 0f, half);
                    mesh.Quad(sw, nw, ne, se, 0f, 0f, 0f);
                    Side(mesh, se, ne, h, x + 1, z, x, z);
                    Side(mesh, ne, nw, h, x, z + 1, x, z);
                    Side(mesh, nw, sw, h, x - 1, z, x, z);
                    Side(mesh, sw, se, h, x, z - 1, x, z);
                }
            return mesh;
        }

        private void Side(ShoreMesh mesh, Vector3 a, Vector3 b, float h, int nx, int nz, int x, int z)
        {
            float to = Solid(nx, nz) ? Height(nx, nz) : Bottom(x, z);
            if (to < h - 0.001f) mesh.Quad(At(a, to), At(a, h), At(b, h), At(b, to), 0f, 0f, 0f);
        }
    }

    /// <summary>Меш в работе: у каждой грани свои вершины, поэтому всё гранёное.</summary>
    public sealed class ShoreMesh
    {
        // Места в текстуре тонов по вертикали, см. ShoreKit.Tones.
        public const float Side = 0.5f, Edge = 0.66f, Top = 0.88f;

        public readonly List<Vector3> Points = new List<Vector3>(), Normals = new List<Vector3>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<int> Triangles = new List<int>();

        /// <summary>По часовой стрелке, если смотреть снаружи.</summary>
        public void Triangle(Vector3 a, Vector3 b, Vector3 c, float u, float v)
        {
            int first = Points.Count;
            Points.Add(a); Points.Add(b); Points.Add(c);
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            for (int i = 0; i < 3; i++)
            {
                Normals.Add(normal);
                Uvs.Add(new Vector2(u, v));
                Triangles.Add(first + i);
            }
        }

        /// <param name="outer">Место в текстуре у первой и последней точки.</param>
        /// <param name="inner">У двух средних.</param>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u, float outer, float inner)
        {
            Quad(a, b, c, d, new Vector2(u, outer), new Vector2(u, inner), new Vector2(u, inner), new Vector2(u, outer));
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int first = Points.Count;
            Points.Add(a); Points.Add(b); Points.Add(c); Points.Add(d);
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            for (int i = 0; i < 4; i++) Normals.Add(normal);
            Uvs.Add(ua); Uvs.Add(ub); Uvs.Add(uc); Uvs.Add(ud);
            Triangles.Add(first); Triangles.Add(first + 1); Triangles.Add(first + 2);
            Triangles.Add(first); Triangles.Add(first + 2); Triangles.Add(first + 3);
        }
    }

    public static class ShoreNoise
    {
        /// <summary>Случайное число от 0 до 1, одно и то же для одной клетки.</summary>
        public static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>Плавный шум от 0 до 1.</summary>
        public static float Soft(float x, float y, int seed)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(ix, iy, seed), Hash(ix + 1, iy, seed), fx), Mathf.Lerp(Hash(ix, iy + 1, seed), Hash(ix + 1, iy + 1, seed), fx), fy);
        }
    }
}
