using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Форма летучего тела для столкновений: на сколько метров любая точка отстоит от его поверхности, внутри с минусом.
    /// Снимается со столбов один раз при сборке карты. Дальше спросить расстояние ничего не стоит, какой бы рваной ни была форма.
    /// </summary>
    public sealed class ShoreHull
    {
        private const int Rim = 2; // пустые клетки вокруг, чтобы направление наружу было видно и у самого края
        private const float Endless = 1e12f;

        private readonly int wide, tall, deep; // клеток по x, y и z
        private readonly float cell;
        private readonly Vector3 corner; // середина самой первой клетки
        private readonly bool[] full;
        private readonly int points;
        private float[] far;

        /// <summary>Середина тяжести, в координатах тела.</summary>
        public Vector3 Middle { get; private set; }
        /// <summary>Дальше этого от середины ничего нет, м.</summary>
        public float Reach { get; private set; }
        /// <summary>Объём, м³.</summary>
        public float Volume { get; private set; }
        /// <summary>Точки на поверхности: ими тело задевает другие. Пусто у больших кусков, об них бьются.</summary>
        public Vector3[] Skin { get; private set; } = Array.Empty<Vector3>();

        /// <param name="roof">До какой высоты занят столб вместе с тем, что на нём стоит. Пусто — только сам столб.</param>
        /// <param name="coarse">Во сколько столбов клетка. Большим кускам хватает двух.</param>
        /// <param name="skin">Сколько точек положить на поверхность.</param>
        public ShoreHull(ShoreSlab slab, Func<int, int, float> roof, int coarse, int skin)
        {
            points = skin;
            cell = ShoreSlab.Pitch * coarse;
            float low = float.MaxValue, high = float.MinValue;
            var top = new float[slab.Width * slab.Depth];
            for (int z = 0; z < slab.Depth; z++)
                for (int x = 0; x < slab.Width; x++)
                {
                    if (!slab.Solid(x, z)) continue;
                    float h = slab.Height(x, z);
                    top[z * slab.Width + x] = h = roof != null ? Mathf.Max(h, roof(x, z)) : h;
                    high = Mathf.Max(high, h);
                    low = Mathf.Min(low, slab.Bottom(x, z));
                }
            wide = (slab.Width + coarse - 1) / coarse + Rim * 2;
            deep = (slab.Depth + coarse - 1) / coarse + Rim * 2;
            tall = Mathf.Max(1, Mathf.CeilToInt((high - low) / cell)) + Rim * 2;
            corner = new Vector3(-slab.Width * ShoreSlab.Pitch * 0.5f, low, -slab.Depth * ShoreSlab.Pitch * 0.5f) + Vector3.one * (cell * (0.5f - Rim));
            full = new bool[wide * tall * deep];
            var count = new byte[full.Length];
            for (int z = 0; z < slab.Depth; z++)
                for (int x = 0; x < slab.Width; x++)
                {
                    if (!slab.Solid(x, z)) continue;
                    float bottom = slab.Bottom(x, z), roofed = top[z * slab.Width + x];
                    for (int y = Rim; y < tall - Rim; y++)
                    {
                        float at = corner.y + y * cell;
                        if (at < bottom || at > roofed) continue;
                        int i = At(x / coarse + Rim, y, z / coarse + Rim);
                        if (++count[i] * 2 >= coarse * coarse) full[i] = true;
                    }
                }
        }

        private int At(int x, int y, int z) => (z * tall + y) * wide + x;

        /// <summary>Долгая часть, около миллисекунды на кусок. Сцены не касается, можно звать в фоне.</summary>
        public void Cook()
        {
            var inside = new float[full.Length];
            far = new float[full.Length];
            for (int i = 0; i < full.Length; i++)
            {
                far[i] = full[i] ? 0f : Endless;
                inside[i] = full[i] ? Endless : 0f;
            }
            Spread(far);
            Spread(inside);
            for (int i = 0; i < full.Length; i++) far[i] = (full[i] ? 0.5f - Mathf.Sqrt(inside[i]) : Mathf.Sqrt(far[i]) - 0.5f) * cell;
            Weigh();
            Peel();
        }

        private void Weigh()
        {
            Vector3 sum = Vector3.zero;
            int all = 0;
            for (int z = 0, i = 0; z < deep; z++)
                for (int y = 0; y < tall; y++)
                    for (int x = 0; x < wide; x++, i++)
                    {
                        if (!full[i]) continue;
                        sum += new Vector3(x, y, z);
                        all++;
                    }
            Volume = all * cell * cell * cell;
            Middle = corner + sum * (cell / Mathf.Max(all, 1));
            float reach = 0f;
            for (int z = 0, i = 0; z < deep; z++)
                for (int y = 0; y < tall; y++)
                    for (int x = 0; x < wide; x++, i++)
                        if (full[i]) reach = Mathf.Max(reach, (corner + new Vector3(x, y, z) * cell - Middle).sqrMagnitude);
            Reach = Mathf.Sqrt(reach) + cell * 0.5f;
        }

        /// <summary>Пускает лучи из середины во все стороны: где самый дальний из них выходит наружу, там и поверхность.</summary>
        private void Peel()
        {
            var skin = new System.Collections.Generic.List<Vector3>(points);
            for (int i = 0; i < points; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / points, round = Mathf.Sqrt(1f - y * y), angle = i * 2.399963f;
                var way = new Vector3(Mathf.Cos(angle) * round, y, Mathf.Sin(angle) * round);
                for (float t = Reach; t > 0f; t -= cell * 0.2f)
                {
                    if (Far(Middle + way * t) > 0f) continue;
                    skin.Add(Middle + way * t);
                    break;
                }
            }
            Skin = skin.ToArray();
        }

        /// <summary>Сколько метров от этой точки до поверхности. Внутри минус. Точка в координатах тела.</summary>
        public float Far(Vector3 p)
        {
            Vector3 q = (p - corner) / cell;
            float x = Mathf.Clamp(q.x, 0f, wide - 1.001f), y = Mathf.Clamp(q.y, 0f, tall - 1.001f), z = Mathf.Clamp(q.z, 0f, deep - 1.001f);
            int ix = (int)x, iy = (int)y, iz = (int)z, i = At(ix, iy, iz), up = wide, on = wide * tall;
            float fx = x - ix, fy = y - iy, fz = z - iz;
            float a = far[i] + (far[i + 1] - far[i]) * fx, b = far[i + up] + (far[i + up + 1] - far[i + up]) * fx;
            float c = far[i + on] + (far[i + on + 1] - far[i + on]) * fx, d = far[i + on + up] + (far[i + on + up + 1] - far[i + on + up]) * fx;
            a += (b - a) * fy;
            c += (d - c) * fy;
            return a + (c - a) * fz + new Vector3(q.x - x, q.y - y, q.z - z).magnitude * cell;
        }

        /// <summary>В какую сторону отсюда ближе всего наружу.</summary>
        public Vector3 Out(Vector3 p)
        {
            float e = cell * 0.75f;
            var way = new Vector3(Far(p + Vector3.right * e) - Far(p - Vector3.right * e), Far(p + Vector3.up * e) - Far(p - Vector3.up * e), Far(p + Vector3.forward * e) - Far(p - Vector3.forward * e));
            return way.sqrMagnitude > 0.0001f ? way.normalized : (p - Middle).normalized;
        }

        // ───────── Расстояния: проход по каждой оси, дешевле не бывает ─────────

        private void Spread(float[] grid)
        {
            int most = Mathf.Max(wide, Mathf.Max(tall, deep));
            float[] line = new float[most], done = new float[most], edge = new float[most + 1];
            var peak = new int[most];
            for (int z = 0; z < deep; z++)
                for (int y = 0; y < tall; y++) Pass(grid, At(0, y, z), 1, wide, line, done, edge, peak);
            for (int z = 0; z < deep; z++)
                for (int x = 0; x < wide; x++) Pass(grid, At(x, 0, z), wide, tall, line, done, edge, peak);
            for (int y = 0; y < tall; y++)
                for (int x = 0; x < wide; x++) Pass(grid, At(x, y, 0), wide * tall, deep, line, done, edge, peak);
        }

        private static void Pass(float[] grid, int first, int step, int count, float[] line, float[] done, float[] edge, int[] peak)
        {
            for (int i = 0; i < count; i++) line[i] = grid[first + i * step];
            int k = 0;
            peak[0] = 0;
            edge[0] = float.NegativeInfinity;
            edge[1] = float.PositiveInfinity;
            for (int q = 1; q < count; q++)
            {
                float s;
                do
                {
                    int p = peak[k];
                    s = (line[q] - line[p] + (float)(q * q - p * p)) / (2 * (q - p));
                }
                while (s <= edge[k] && --k >= 0);
                k++;
                peak[k] = q;
                edge[k] = s;
                edge[k + 1] = float.PositiveInfinity;
            }
            k = 0;
            for (int q = 0; q < count; q++)
            {
                while (edge[k + 1] < q) k++;
                done[q] = (q - peak[k]) * (q - peak[k]) + line[peak[k]];
            }
            for (int i = 0; i < count; i++) grid[first + i * step] = done[i];
        }
    }
}
