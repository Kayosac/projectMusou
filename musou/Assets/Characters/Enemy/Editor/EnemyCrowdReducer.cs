using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>
    /// Упрощает меш схлопыванием рёбер. Новых вершин не создаёт, только выбирает из старых,
    /// поэтому один и тот же результат годится для любой позы и сохраняет веса костей.
    /// Ошибку меряет сразу по нескольким позам: иначе в T-позе пропали бы кольца на локтях и коленях.
    /// </summary>
    public static class EnemyCrowdReducer
    {
        public sealed class Result
        {
            /// <summary>Номера исходных вершин, по три на треугольник.</summary>
            public int[] Corners;
            /// <summary>Группа каждого треугольника: какой это был сабмеш.</summary>
            public int[] Groups;
        }

        private const double Bend = 4.0; // во сколько раз помятое дороже просто сдвинутого

        private struct Edge : IComparable<Edge>
        {
            public double Cost;
            public int From, To, Stamp;

            public int CompareTo(Edge other)
            {
                int byCost = Cost.CompareTo(other.Cost);
                return byCost != 0 ? byCost : From.CompareTo(other.From);
            }
        }

        /// <param name="poses">Одни и те же вершины в разных позах.</param>
        /// <param name="uvs">Развёртка. Тогда шов сползает только вдоль самого шва, иначе рисунок потянется с чужого куска. Пусто, если текстур нет.</param>
        /// <param name="targets">Сколько треугольников оставить, по убыванию. На каждое число свой результат.</param>
        /// <param name="crumbs">Для каждого числа: отдельные детали мельче этого, м, не оставлять совсем. Схлопнуть пуговицу до нуля нельзя,
        /// и сотня пуговиц, карандашей и ключей съела бы все треугольники, предназначенные голове. На таких уровнях разрешено ещё и мять мелочь:
        /// кудри и витой шнур по правилам не упрощаются совсем. Пусто — оставлять всё и ничего не мять.</param>
        public static Result[] Reduce(Vector3[][] poses, Vector3[] normals, Vector2[] uvs, int[] corners, int[] groups, int[] targets, float[] crumbs = null)
        {
            // Вершины на швах повторяются. Схлопывать их надо вместе, поэтому сначала склеиваем по месту.
            int[] point = Weld(poses, out int points);
            var place = new Vector3[poses.Length][];
            for (int p = 0; p < poses.Length; p++)
            {
                place[p] = new Vector3[points];
                for (int v = 0; v < point.Length; v++) place[p][point[v]] = poses[p][v];
            }

            corners = (int[])corners.Clone();
            int faces = corners.Length / 3, alive = 0;
            var dead = new bool[faces];
            var around = new List<int>[points];
            var twins = new List<int>[points];
            for (int i = 0; i < points; i++)
            {
                around[i] = new List<int>(8);
                twins[i] = new List<int>(2);
            }
            for (int v = 0; v < point.Length; v++) twins[point[v]].Add(v);
            for (int f = 0; f < faces; f++)
            {
                int a = point[corners[f * 3]], b = point[corners[f * 3 + 1]], c = point[corners[f * 3 + 2]];
                dead[f] = a == b || b == c || c == a;
                if (dead[f]) continue;
                alive++;
                around[a].Add(f);
                around[b].Add(f);
                around[c].Add(f);
            }

            var quadrics = new double[poses.Length][];
            for (int p = 0; p < poses.Length; p++) quadrics[p] = Quadrics(place[p], point, corners, dead, points, crumbs != null ? 16f : 4f);

            var stamps = new int[points];
            var heap = new Heap(points * 2);
            var ring = new HashSet<int>();
            var other = new HashSet<int>();
            var moves = new Dictionary<int, int>();
            bool loose = uvs == null; // швы развёртки уже можно рвать
            bool rough = false; // можно выворачивать треугольники, но дорого: по площади вывернутого
            for (int i = 0; i < points; i++) Offer(i);

            float[] sizes = crumbs != null ? Sizes(place[place.Length - 1], point, corners, dead) : null; // размер детали, которой принадлежит треугольник
            var results = new Result[targets.Length];
            int done = 0, swept = 0;
            while (done < targets.Length)
            {
                if (crumbs != null && swept == done)
                {
                    if (!rough && crumbs[done] > 0f)
                    {
                        rough = true;
                        for (int i = 0; i < points; i++) Offer(i);
                    }
                    Sweep(crumbs[swept++]);
                }
                if (heap.Count == 0 && alive > targets[done] && !loose)
                {
                    loose = true;
                    for (int i = 0; i < points; i++) Offer(i);
                    continue;
                }
                if (alive <= targets[done] || heap.Count == 0)
                {
                    results[done++] = Snapshot(corners, groups, dead, alive);
                    continue;
                }
                Edge best = heap.Pop();
                if (best.Stamp != stamps[best.From]) continue;
                Collapse(best.From, best.To);
            }
            return results;

            void Sweep(float least)
            {
                for (int f = 0; f < faces; f++)
                {
                    if (dead[f] || sizes[f] >= least) continue;
                    dead[f] = true;
                    alive--;
                    for (int k = 0; k < 3; k++)
                    {
                        int q = point[corners[f * 3 + k]];
                        around[q].Remove(f);
                        stamps[q]++;
                    }
                }
            }

            void Offer(int from)
            {
                stamps[from]++;
                if (around[from].Count == 0) return;
                Ring(from, ring);
                var best = new Edge { Cost = double.MaxValue, From = from, To = -1, Stamp = stamps[from] };
                foreach (int to in ring)
                {
                    double cost = Cost(from, to);
                    if (cost < best.Cost && CanCollapse(from, to, ref cost) && cost < best.Cost)
                    {
                        best.Cost = cost;
                        best.To = to;
                    }
                }
                if (best.To >= 0) heap.Push(best);
            }

            void Ring(int center, HashSet<int> into)
            {
                into.Clear();
                foreach (int f in around[center])
                    for (int k = 0; k < 3; k++)
                    {
                        int q = point[corners[f * 3 + k]];
                        if (q != center) into.Add(q);
                    }
            }

            double Cost(int from, int to)
            {
                double sum = 0;
                for (int p = 0; p < place.Length; p++)
                {
                    Vector3 at = place[p][to];
                    sum += Error(quadrics[p], from, at) + Error(quadrics[p], to, at);
                    sum += (place[p][from] - at).sqrMagnitude * 1e-6;
                }
                return sum;
            }

            bool CanCollapse(int from, int to, ref double cost)
            {
                // Общих соседей ровно столько, сколько общих треугольников, иначе поверхность склеится сама с собой.
                Ring(to, other);
                int shared = 0, common = 0;
                foreach (int q in ring)
                    if (other.Contains(q)) common++;
                foreach (int f in around[from])
                    if (Has(f, to)) shared++;
                double bent = 0; // помятая площадь
                if (common != shared)
                {
                    if (!rough) return false;
                    bent += (place[0][from] - place[0][to]).sqrMagnitude;
                }
                if (!loose)
                    foreach (int f in around[from])
                        if (!Has(f, to) && Follow(Corner(f, from), from, to) < 0) return false;

                foreach (int f in around[from])
                {
                    if (Has(f, to)) continue;
                    int a = point[corners[f * 3]], b = point[corners[f * 3 + 1]], c = point[corners[f * 3 + 2]];
                    for (int p = 0; p < place.Length; p++)
                    {
                        Vector3[] at = place[p];
                        Vector3 cross = Vector3.Cross(at[b] - at[a], at[c] - at[a]), before = Direction(cross);
                        Vector3 a2 = a == from ? at[to] : at[a], b2 = b == from ? at[to] : at[b], c2 = c == from ? at[to] : at[c];
                        Vector3 after = Direction(Vector3.Cross(b2 - a2, c2 - a2));
                        if (Vector3.Dot(before, after) >= 0.25f) continue;
                        if (!rough) return false;
                        bent += cross.magnitude;
                    }
                }
                cost += bent * (place[0][from] - place[0][to]).sqrMagnitude * Bend;
                return true;
            }

            bool Has(int f, int q) => point[corners[f * 3]] == q || point[corners[f * 3 + 1]] == q || point[corners[f * 3 + 2]] == q;

            int Corner(int f, int q) => point[corners[f * 3]] == q ? corners[f * 3] : point[corners[f * 3 + 1]] == q ? corners[f * 3 + 1] : corners[f * 3 + 2];

            // Куда уезжает угол old, если точку from стянуть в to: на том же куске развёртки. -1, если этот кусок до to не доходит.
            int Follow(int old, int from, int to)
            {
                foreach (int f in around[from])
                {
                    if (!Has(f, to) || (uvs[Corner(f, from)] - uvs[old]).sqrMagnitude > 1e-10f) continue;
                    Vector2 goal = uvs[Corner(f, to)];
                    int best = -1;
                    float closest = float.MinValue;
                    foreach (int v in twins[to])
                    {
                        if ((uvs[v] - goal).sqrMagnitude > 1e-10f) continue;
                        float same = Vector3.Dot(normals[v], normals[old]);
                        if (same <= closest) continue;
                        closest = same;
                        best = v;
                    }
                    return best;
                }
                return -1;
            }

            void Collapse(int from, int to)
            {
                Ring(from, ring);
                var touched = new List<int>(ring);
                moves.Clear();
                foreach (int f in around[from])
                {
                    int old = Corner(f, from);
                    if (Has(f, to) || moves.ContainsKey(old)) continue;
                    int next = uvs != null ? Follow(old, from, to) : -1;
                    moves[old] = next >= 0 ? next : Twin(old, to);
                }
                foreach (int f in around[from])
                {
                    if (dead[f]) continue;
                    if (Has(f, to))
                    {
                        dead[f] = true;
                        alive--;
                        for (int k = 0; k < 3; k++)
                        {
                            int q = point[corners[f * 3 + k]];
                            if (q != from) around[q].Remove(f);
                        }
                        continue;
                    }
                    for (int k = 0; k < 3; k++)
                        if (point[corners[f * 3 + k]] == from) corners[f * 3 + k] = moves[corners[f * 3 + k]];
                    around[to].Add(f);
                }
                around[from].Clear();
                stamps[from]++;
                for (int p = 0; p < quadrics.Length; p++)
                    for (int k = 0; k < 10; k++) quadrics[p][to * 10 + k] += quadrics[p][from * 10 + k];
                foreach (int q in touched) Offer(q);
            }

            // Из двойников на шве берём того, кто смотрит в ту же сторону: так не ломается сглаживание. С развёрткой — ещё и ближнего на ней.
            int Twin(int old, int to)
            {
                int best = twins[to][0];
                float closest = float.MinValue;
                foreach (int v in twins[to])
                {
                    float same = Vector3.Dot(normals[v], normals[old]);
                    if (uvs != null) same -= (uvs[v] - uvs[old]).magnitude * 100f;
                    if (same <= closest) continue;
                    closest = same;
                    best = v;
                }
                return best;
            }
        }

        /// <summary>Для каждого треугольника: наибольший размер цельной детали, в которую он входит.</summary>
        private static float[] Sizes(Vector3[] place, int[] point, int[] corners, bool[] dead)
        {
            var root = new int[place.Length];
            for (int i = 0; i < root.Length; i++) root[i] = i;
            int Find(int i)
            {
                while (root[i] != i) i = root[i] = root[root[i]];
                return i;
            }
            for (int f = 0; f < dead.Length; f++)
            {
                if (dead[f]) continue;
                int a = Find(point[corners[f * 3]]);
                root[Find(point[corners[f * 3 + 1]])] = a;
                root[Find(point[corners[f * 3 + 2]])] = a;
            }
            var boxes = new Dictionary<int, Bounds>();
            for (int i = 0; i < place.Length; i++)
            {
                int part = Find(i);
                if (!boxes.TryGetValue(part, out Bounds box)) box = new Bounds(place[i], Vector3.zero);
                box.Encapsulate(place[i]);
                boxes[part] = box;
            }
            var sizes = new float[dead.Length];
            for (int f = 0; f < sizes.Length; f++)
            {
                Vector3 size = boxes[Find(point[corners[f * 3]])].size;
                sizes[f] = Math.Max(size.x, Math.Max(size.y, size.z));
            }
            return sizes;
        }

        /// <summary>Vector3.normalized короткие векторы обнуляет, а у мелких треугольников они все такие.</summary>
        private static Vector3 Direction(Vector3 v)
        {
            double length = Math.Sqrt((double)v.x * v.x + (double)v.y * v.y + (double)v.z * v.z);
            return length > 1e-20 ? new Vector3((float)(v.x / length), (float)(v.y / length), (float)(v.z / length)) : Vector3.zero;
        }

        private static int[] Weld(Vector3[][] poses, out int count)
        {
            var seen = new Dictionary<(int, int, int, int, int, int), int>();
            var point = new int[poses[0].Length];
            Vector3[] first = poses[0], last = poses[poses.Length - 1];
            for (int v = 0; v < point.Length; v++)
            {
                var key = (Round(first[v].x), Round(first[v].y), Round(first[v].z), Round(last[v].x), Round(last[v].y), Round(last[v].z));
                if (!seen.TryGetValue(key, out int id))
                {
                    id = seen.Count;
                    seen.Add(key, id);
                }
                point[v] = id;
            }
            count = seen.Count;
            return point;

            int Round(float x) => (int)Math.Round(x * 20000f);
        }

        /// <summary>Для каждой точки сумма квадратов расстояний до плоскостей её треугольников, с весом по площади. edge — насколько крепко держать открытые края.</summary>
        private static double[] Quadrics(Vector3[] place, int[] point, int[] corners, bool[] dead, int points, float edge)
        {
            var q = new double[points * 10];
            var edges = new Dictionary<(int, int), int>();
            for (int f = 0; f < dead.Length; f++)
            {
                if (dead[f]) continue;
                int a = point[corners[f * 3]], b = point[corners[f * 3 + 1]], c = point[corners[f * 3 + 2]];
                Vector3 cross = Vector3.Cross(place[b] - place[a], place[c] - place[a]);
                float area = cross.magnitude;
                if (area < 1e-12f) continue;
                Vector3 n = cross / area;
                Add(a, n, place[a], area);
                Add(b, n, place[a], area);
                Add(c, n, place[a], area);
                Count(a, b);
                Count(b, c);
                Count(c, a);
            }
            // Открытый край держим плоскостью поперёк, иначе он съедается первым.
            for (int f = 0; f < dead.Length; f++)
            {
                if (dead[f]) continue;
                for (int k = 0; k < 3; k++)
                {
                    int a = point[corners[f * 3 + k]], b = point[corners[f * 3 + (k + 1) % 3]], c = point[corners[f * 3 + (k + 2) % 3]];
                    if (edges[a < b ? (a, b) : (b, a)] != 1) continue;
                    Vector3 along = place[b] - place[a];
                    Vector3 n = Direction(Vector3.Cross(along, Vector3.Cross(along, place[c] - place[a])));
                    Add(a, n, place[a], along.sqrMagnitude * edge);
                    Add(b, n, place[a], along.sqrMagnitude * edge);
                }
            }
            return q;

            void Count(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                edges.TryGetValue(key, out int n);
                edges[key] = n + 1;
            }

            void Add(int i, Vector3 n, Vector3 on, float weight)
            {
                double x = n.x, y = n.y, z = n.z, d = -(x * on.x + y * on.y + z * on.z);
                int o = i * 10;
                q[o] += weight * x * x;
                q[o + 1] += weight * x * y;
                q[o + 2] += weight * x * z;
                q[o + 3] += weight * x * d;
                q[o + 4] += weight * y * y;
                q[o + 5] += weight * y * z;
                q[o + 6] += weight * y * d;
                q[o + 7] += weight * z * z;
                q[o + 8] += weight * z * d;
                q[o + 9] += weight * d * d;
            }
        }

        private static double Error(double[] q, int i, Vector3 at)
        {
            int o = i * 10;
            double x = at.x, y = at.y, z = at.z;
            return Math.Max(0.0, q[o] * x * x + 2 * q[o + 1] * x * y + 2 * q[o + 2] * x * z + 2 * q[o + 3] * x
                + q[o + 4] * y * y + 2 * q[o + 5] * y * z + 2 * q[o + 6] * y + q[o + 7] * z * z + 2 * q[o + 8] * z + q[o + 9]);
        }

        private static Result Snapshot(int[] corners, int[] groups, bool[] dead, int alive)
        {
            var result = new Result { Corners = new int[alive * 3], Groups = new int[alive] };
            int n = 0;
            for (int f = 0; f < dead.Length; f++)
            {
                if (dead[f]) continue;
                result.Groups[n] = groups[f];
                for (int k = 0; k < 3; k++) result.Corners[n * 3 + k] = corners[f * 3 + k];
                n++;
            }
            return result;
        }

        private sealed class Heap
        {
            private readonly List<Edge> items;

            public Heap(int capacity) => items = new List<Edge>(capacity);
            public int Count => items.Count;

            public void Push(Edge edge)
            {
                items.Add(edge);
                int i = items.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (items[parent].CompareTo(edge) <= 0) break;
                    items[i] = items[parent];
                    i = parent;
                }
                items[i] = edge;
            }

            public Edge Pop()
            {
                Edge top = items[0], last = items[items.Count - 1];
                items.RemoveAt(items.Count - 1);
                if (items.Count == 0) return top;
                int i = 0;
                while (true)
                {
                    int child = i * 2 + 1;
                    if (child >= items.Count) break;
                    if (child + 1 < items.Count && items[child + 1].CompareTo(items[child]) < 0) child++;
                    if (items[child].CompareTo(last) >= 0) break;
                    items[i] = items[child];
                    i = child;
                }
                items[i] = last;
                return top;
            }
        }
    }
}
