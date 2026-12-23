using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Режет меш на две части и закрывает срез крышкой. Где резать, задаёт число у каждой вершины:
    /// граница проходит там, где оно меняет знак. Поэтому разрез может огибать руки и ноги, а не только идти по плоскости.
    /// </summary>
    internal static class EnemyCutsSlicer
    {
        /// <summary>Вершина куска: точка на ребре между двумя вершинами исходного меша. У нетронутых a = b.</summary>
        public struct Point
        {
            public int a, b;
            public float t;
            public bool cap;
        }

        public sealed class Side
        {
            public readonly List<Point> Points = new List<Point>();
            /// <summary>Треугольники по группам, последняя группа это крышка.</summary>
            public List<int>[] Triangles;
            public List<int> Cap => Triangles[Triangles.Length - 1];
            public int Count
            {
                get
                {
                    int count = 0;
                    foreach (List<int> part in Triangles) count += part.Count;
                    return count / 3;
                }
            }

            private readonly Dictionary<int, int> whole = new Dictionary<int, int>();
            private readonly Dictionary<(int, int), int> cut = new Dictionary<(int, int), int>();

            public int Whole(int v)
            {
                if (whole.TryGetValue(v, out int index)) return index;
                whole[v] = index = Points.Count;
                Points.Add(new Point { a = v, b = v });
                return index;
            }

            public int Edge(int a, int b, float t)
            {
                if (a > b) (a, b, t) = (b, a, 1f - t);
                if (cut.TryGetValue((a, b), out int index)) return index;
                cut[(a, b)] = index = Points.Count;
                Points.Add(new Point { a = a, b = b, t = t });
                return index;
            }
        }

        private struct Seam
        {
            public (int, int) from, to;
            public Point start, end;
        }

        /// <param name="at">Вершины в исходной позе.</param>
        /// <param name="corners">Треугольники, по три номера.</param>
        /// <param name="groups">Группа каждого треугольника.</param>
        /// <param name="field">Число у каждой вершины: ниже нуля остаётся, выше отрезается.</param>
        /// <param name="normal">Куда смотрит разрез: от остающейся части к отрезанной.</param>
        public static void Slice(Vector3[] at, int[] corners, int[] groups, int groupCount, float[] field, Vector3 normal, out Side below, out Side above)
        {
            below = new Side { Triangles = Lists(groupCount + 1) };
            above = new Side { Triangles = Lists(groupCount + 1) };
            int[] same = Weld(at);
            var seams = new List<Seam>();
            for (int t = 0; t < groups.Length; t++)
            {
                int a = corners[t * 3], b = corners[t * 3 + 1], c = corners[t * 3 + 2];
                bool upA = Up(field[a]), upB = Up(field[b]), upC = Up(field[c]);
                if (upA == upB && upB == upC)
                {
                    Side side = upA ? above : below;
                    side.Triangles[groups[t]].AddRange(new[] { side.Whole(a), side.Whole(b), side.Whole(c) });
                    continue;
                }
                // Поворачиваем так, чтобы одинокая вершина стала первой.
                while (upB != upC)
                {
                    (a, b, c) = (b, c, a);
                    (upA, upB, upC) = (upB, upC, upA);
                }
                float toB = Share(field[a], field[b]), toC = Share(field[a], field[c]);
                Side lone = upA ? above : below, rest = upA ? below : above;
                lone.Triangles[groups[t]].AddRange(new[] { lone.Whole(a), lone.Edge(a, b, toB), lone.Edge(a, c, toC) });
                int p = rest.Edge(a, b, toB), q = rest.Edge(a, c, toC), m = rest.Whole(b), n = rest.Whole(c);
                rest.Triangles[groups[t]].AddRange(new[] { p, m, n, p, n, q });

                // Края одинаковых вершин из разных кусков развёртки должны сойтись.
                var first = new Point { a = a, b = b, t = toB, cap = true };
                var second = new Point { a = a, b = c, t = toC, cap = true };
                (int, int) keyFirst = Key(same[a], same[b]), keySecond = Key(same[a], same[c]);
                if (keyFirst == keySecond) continue;
                seams.Add(upA
                    ? new Seam { from = keySecond, to = keyFirst, start = second, end = first }
                    : new Seam { from = keyFirst, to = keySecond, start = first, end = second });
            }
            foreach (List<Point> loop in Loops(at, seams)) Close(at, loop, normal, below, above);
        }

        private static List<int>[] Lists(int count)
        {
            var lists = new List<int>[count];
            for (int i = 0; i < count; i++) lists[i] = new List<int>();
            return lists;
        }

        private static bool Up(float f) => f > 0f;

        private static float Share(float from, float to) => Mathf.Clamp(from / (from - to), 0.001f, 0.999f);

        private static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);

        public static Vector3 Place(Vector3[] at, Point p) => at[p.a] + (at[p.b] - at[p.a]) * p.t;

        /// <summary>Вершины в одной точке, разделённые швами развёртки или нормалей, получают общий номер.</summary>
        private static int[] Weld(Vector3[] at)
        {
            var seen = new Dictionary<(int, int, int), int>();
            var same = new int[at.Length];
            for (int i = 0; i < at.Length; i++)
            {
                var cell = ((int)Math.Round(at[i].x * 20000.0), (int)Math.Round(at[i].y * 20000.0), (int)Math.Round(at[i].z * 20000.0));
                if (!seen.TryGetValue(cell, out same[i])) seen[cell] = same[i] = i;
            }
            return same;
        }

        /// <summary>Собирает отрезки разреза в замкнутые контуры. Где в модели дыра, контур замыкается напрямик.</summary>
        private static List<List<Point>> Loops(Vector3[] at, List<Seam> seams)
        {
            var from = new Dictionary<(int, int), List<int>>();
            var entered = new Dictionary<(int, int), int>();
            for (int i = 0; i < seams.Count; i++)
            {
                if (!from.TryGetValue(seams[i].from, out List<int> list)) from[seams[i].from] = list = new List<int>();
                list.Add(i);
                entered.TryGetValue(seams[i].to, out int count);
                entered[seams[i].to] = count + 1;
            }
            var used = new bool[seams.Count];
            var loops = new List<List<Point>>();
            var open = new List<List<Point>>();

            void Walk(int first)
            {
                var chain = new List<Point> { seams[first].start };
                int now = first;
                while (now >= 0)
                {
                    used[now] = true;
                    if (seams[now].to == seams[first].from)
                    {
                        loops.Add(chain);
                        return;
                    }
                    chain.Add(seams[now].end);
                    int next = -1;
                    if (from.TryGetValue(seams[now].to, out List<int> list))
                        foreach (int candidate in list)
                            if (!used[candidate]) { next = candidate; break; }
                    now = next;
                }
                open.Add(chain);
            }

            // Сначала незамкнутые цепочки, с их начала. Потом всё, что осталось, это кольца.
            for (int i = 0; i < seams.Count; i++) if (!used[i] && !entered.ContainsKey(seams[i].from)) Walk(i);
            for (int i = 0; i < seams.Count; i++) if (!used[i]) Walk(i);

            while (open.Count > 0)
            {
                List<Point> chain = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                while (true)
                {
                    Vector3 end = Place(at, chain[chain.Count - 1]);
                    float nearest = (Place(at, chain[0]) - end).sqrMagnitude;
                    int best = -1;
                    for (int i = 0; i < open.Count; i++)
                    {
                        float distance = (Place(at, open[i][0]) - end).sqrMagnitude;
                        if (distance >= nearest) continue;
                        nearest = distance;
                        best = i;
                    }
                    if (best < 0) break;
                    chain.AddRange(open[best]);
                    open.RemoveAt(best);
                }
                loops.Add(chain);
            }
            return loops;
        }

        /// <summary>Закрывает контур с обеих сторон.</summary>
        private static void Close(Vector3[] at, List<Point> loop, Vector3 normal, Side below, Side above)
        {
            if (loop.Count < 3) return;
            Vector3 right = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.forward).normalized, up = Vector3.Cross(right, normal);
            var flat = new List<Vector2>(loop.Count);
            foreach (Point p in loop)
            {
                Vector3 place = Place(at, p);
                flat.Add(new Vector2(Vector3.Dot(place, right), Vector3.Dot(place, up)));
            }
            List<int> triangles = Triangulate(flat);
            if (triangles.Count == 0) return;
            // Обходим контур против часовой в осях right-up, их векторное произведение смотрит против normal: такая крышка у отрезанной части.
            Add(above, loop, triangles, false);
            Add(below, loop, triangles, true);
        }

        private static void Add(Side side, List<Point> loop, List<int> triangles, bool flip)
        {
            int first = side.Points.Count;
            side.Points.AddRange(loop);
            for (int i = 0; i < triangles.Count; i += 3)
            {
                side.Cap.Add(first + triangles[i]);
                side.Cap.Add(first + triangles[flip ? i + 2 : i + 1]);
                side.Cap.Add(first + triangles[flip ? i + 1 : i + 2]);
            }
        }

        /// <summary>Режет многоугольник на треугольники, отщипывая уши. Результат всегда против часовой.</summary>
        private static List<int> Triangulate(List<Vector2> points)
        {
            var result = new List<int>();
            float area = 0f;
            for (int i = 0; i < points.Count; i++) area += Turn(new Vector2(0f, 0f), points[i], points[(i + 1) % points.Count]);
            if (Mathf.Abs(area) < 0.00002f) return result;
            var left = new List<int>();
            for (int i = 0; i < points.Count; i++) left.Add(area > 0f ? i : points.Count - 1 - i);
            while (left.Count > 3)
            {
                int best = -1;
                float bestShape = 0f;
                for (int i = 0; i < left.Count; i++)
                {
                    int a = left[(i + left.Count - 1) % left.Count], b = left[i], c = left[(i + 1) % left.Count];
                    float turn = Turn(points[a], points[b], points[c]);
                    if (turn <= 0f) continue;
                    bool free = true;
                    foreach (int other in left)
                        if (other != a && other != b && other != c && Inside(points[other], points[a], points[b], points[c])) { free = false; break; }
                    if (!free) continue;
                    float shape = turn / (0.000001f + Long(points[a], points[c]) + Long(points[a], points[b]) + Long(points[b], points[c]));
                    if (shape <= bestShape) continue;
                    bestShape = shape;
                    best = i;
                }
                // Контур сам себя пересёк или выродился: убираем самую плоскую вершину и идём дальше.
                bool ear = best >= 0;
                if (!ear)
                {
                    float flattest = float.MaxValue;
                    for (int i = 0; i < left.Count; i++)
                    {
                        float turn = Mathf.Abs(Turn(points[left[(i + left.Count - 1) % left.Count]], points[left[i]], points[left[(i + 1) % left.Count]]));
                        if (turn >= flattest) continue;
                        flattest = turn;
                        best = i;
                    }
                }
                if (ear)
                {
                    result.Add(left[(best + left.Count - 1) % left.Count]);
                    result.Add(left[best]);
                    result.Add(left[(best + 1) % left.Count]);
                }
                left.RemoveAt(best);
            }
            if (Turn(points[left[0]], points[left[1]], points[left[2]]) > 0f) result.AddRange(left);
            return result;
        }

        private static float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        private static float Long(Vector2 a, Vector2 b) => (a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y);

        private static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c) => Turn(a, b, p) >= 0f && Turn(b, c, p) >= 0f && Turn(c, a, p) >= 0f;
    }
}
