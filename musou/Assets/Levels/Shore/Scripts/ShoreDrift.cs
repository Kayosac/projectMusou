using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Musou
{
    /// <summary>
    /// Раскладка для живого пространства: куски цепляются друг к другу выходами, но под углом.
    /// Сгиб — сошлись краями, земля ломается. Стена — сосед стоит перед тобой почти вертикально. Дуга — столбы ведут по кругу вверх, сосед висит над головой.
    /// </summary>
    public sealed class ShoreDrift
    {
        public enum Link { Fold, Wall, Arc }

        public sealed class Node
        {
            public ShorePiece Piece;
            public Node Parent;
            public Link Link;
            public ShorePort Exit, Entry;
            /// <summary>Место относительно родителя и в пространстве, пока ничего не дрейфует.</summary>
            public ShorePose Local, Rest;
            public float Bend;
            /// <summary>Столбы дуги, относительно родителя.</summary>
            public readonly List<ShorePose> Stones = new List<ShorePose>();
        }

        // Коробка, в которую помещается кусок со всем, что на нём стоит: от нижних концов столбов до крыш.
        private const float Bottom = -30f, Top = 22f;
        private const float WallGap = 8.5f, FirstStone = 10f, StoneStep = 13f;

        public readonly List<Node> Nodes = new List<Node>();
        /// <summary>Бродячие куски: плавают вокруг больших и по очереди к ним пристают.</summary>
        public readonly List<ShoreOrbit> Strays = new List<ShoreOrbit>();

        public ShoreDrift(int seed)
        {
            // Раскладка, вокруг которой бродячим негде ходить, не годится. Но бесконечно тоже не перебираем.
            for (int attempt = 0, made = 0; attempt < 3000; attempt++)
            {
                if (!Try(new Random(seed * 6151 + attempt), seed)) continue;
                List<ShoreOrbit> strays = ShoreOrbit.Chart(Nodes, seed);
                if (strays.Count < 3 && ++made < 8) continue;
                Strays.AddRange(strays);
                return;
            }
            throw new InvalidOperationException("Живой берег не сложился, число " + seed);
        }

        private bool Try(Random random, int seed)
        {
            Nodes.Clear();
            var pieces = new List<ShorePiece> { new ShoreVault(), new ShorePlateau(), new ShoreGorge(), new ShoreRoad() };
            var links = new List<Link> { Link.Fold, Link.Wall, Link.Arc };
            ShoreLayout.Shuffle(pieces, random);
            ShoreLayout.Shuffle(links, random);
            for (int i = 0; i < pieces.Count; i++) pieces[i].Seed = seed * 101 + pieces[i].Name.Length * 7;
            Nodes.Add(new Node { Piece = pieces[0], Local = ShorePose.Identity, Rest = ShorePose.Identity });
            for (int i = 1; i < pieces.Count; i++)
            {
                bool placed = false;
                for (int turn = 0; turn < 24 && !placed; turn++) placed = Attach(pieces[i], links[i - 1], random);
                if (!placed) return false;
            }
            return true;
        }

        private bool Attach(ShorePiece piece, Link link, Random random)
        {
            Node from = Nodes[random.Next(Nodes.Count)];
            ShorePort exit = from.Piece.Ports[random.Next(from.Piece.Ports.Length)], entry = piece.Ports[random.Next(piece.Ports.Length)];
            if (link == Link.Arc && (piece is ShoreVault || from.Piece is ShoreVault)) return false; // мачта воткнулась бы в кусок над головой
            foreach (ShorePort used in from.Piece.Used)
                if (used.Side == exit.Side) return false;

            float Between(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            var node = new Node { Piece = piece, Parent = from, Link = link, Exit = exit, Entry = entry };
            node.Bend = link == Link.Fold ? (random.NextDouble() < 0.7 ? Between(32f, 54f) : Between(-48f, -30f)) : link == Link.Wall ? Between(58f, 96f) : Between(112f, 160f);

            // Поворот по 90°, чтобы вход смотрел навстречу выходу.
            Vector3 way = Flat(ShoreLayout.Out(exit.Side));
            int quarter = 0;
            while (Vector3.Dot(ShoreLayout.Spin(ShoreLayout.Out(entry.Side), quarter), way) > -0.9f) quarter++;
            Quaternion facing = Quaternion.Euler(0f, quarter * 90f, 0f);

            Vector3 right = Vector3.Cross(Vector3.up, way), at = Flat(exit.At);
            Quaternion Bent(float angle) => Quaternion.AngleAxis(-angle, right);
            if (link == Link.Wall)
            {
                at += Bent(node.Bend * 0.5f) * way * WallGap; // под половинным углом: так прыгать одинаково и туда, и обратно
            }
            else if (link == Link.Arc)
            {
                int stones = Mathf.RoundToInt(node.Bend / 29f);
                float step = node.Bend / (stones + 1);
                for (int i = 0; i <= stones; i++)
                {
                    // Каждый пролёт это хорда дуги.
                    at += Bent(step * (i + 0.5f)) * way * (i == 0 || i == stones ? FirstStone : StoneStep);
                    if (i == stones) break;
                    float lean = 12f * ((float)random.NextDouble() - 0.5f);
                    node.Stones.Add(new ShorePose(at, Quaternion.AngleAxis(lean, way) * Bent(step * (i + 1)) * Quaternion.LookRotation(way)));
                }
            }
            Quaternion turn = Bent(node.Bend) * facing;
            node.Local = new ShorePose(at - turn * Flat(entry.At), turn);
            node.Rest = from.Rest * node.Local;

            foreach (Node other in Nodes)
            {
                if (other == from && link != Link.Arc) continue; // с этим зазор уже выбран
                if (Clash(node, other, other == from ? 14f : 34f)) return false; // с запасом: дальний край качается на добрых двадцать метров
            }
            from.Piece.Used.Add(exit);
            piece.Used.Add(entry);
            if (link == Link.Fold) from.Piece.Straight[exit.Side] = piece.Straight[entry.Side] = true;
            Nodes.Add(node);
            return true;
        }

        private static Vector3 Flat(Vector2 p) => new Vector3(p.x, 0f, p.y);

        /// <summary>Пересекаются ли коробки кусков. Ищем направление, в котором между ними есть просвет.</summary>
        public static bool Clash(Node a, Node b, float spare)
        {
            var axesA = new[] { a.Rest.Turn * Vector3.right, a.Rest.Turn * Vector3.up, a.Rest.Turn * Vector3.forward };
            var axesB = new[] { b.Rest.Turn * Vector3.right, b.Rest.Turn * Vector3.up, b.Rest.Turn * Vector3.forward };
            Vector3 apart = Middle(b) - Middle(a);
            for (int i = 0; i < 15; i++)
            {
                Vector3 axis = i < 3 ? axesA[i] : i < 6 ? axesB[i - 3] : Vector3.Cross(axesA[(i - 6) / 3], axesB[(i - 6) % 3]);
                if (axis.magnitude < 0.01f) continue;
                axis = axis.normalized;
                if (Mathf.Abs(Vector3.Dot(apart, axis)) > Radius(a, axesA, axis) + Radius(b, axesB, axis) + spare) return false;
            }
            return true;
        }

        private static Vector3 Middle(Node n) => n.Rest.Point(new Vector3(0f, (Bottom + Top) * 0.5f, 0f));

        private static float Radius(Node n, Vector3[] axes, Vector3 axis) => n.Piece.Half.x * Mathf.Abs(Vector3.Dot(axes[0], axis))
            + (Top - Bottom) * 0.5f * Mathf.Abs(Vector3.Dot(axes[1], axis)) + n.Piece.Half.y * Mathf.Abs(Vector3.Dot(axes[2], axis));

        /// <summary>Как сильно куску можно качаться, градусы. Кивать от соседа и к соседу можно смело, а вот крениться вдоль края нельзя: угол заденет соседа.</summary>
        public static Vector3 Lean(Node node)
        {
            if (node.Link == Link.Fold) return Vector3.zero;
            if (node.Link == Link.Arc) return new Vector3(6f, 4f, 6f);
            return (node.Entry.Side & 1) == 0 ? new Vector3(1.1f, 1.1f, 7f) : new Vector3(7f, 1.1f, 1.1f);
        }

        /// <summary>Медленное покачивание вокруг точки, у каждого своё.</summary>
        public static ShorePose Sway(float time, int own, float far, Vector3 lean, Vector3 pivot)
        {
            float Wave(int k, float speed) => Mathf.Sin(time * speed + ShoreNoise.Hash(own, k, 91) * 20f);
            var turn = Quaternion.Euler(Wave(1, 0.26f) * lean.x, Wave(2, 0.17f) * lean.y, Wave(3, 0.22f) * lean.z);
            var shift = new Vector3(Wave(4, 0.31f), Wave(5, 0.24f), Wave(6, 0.28f)) * far;
            return new ShorePose(pivot + shift - turn * pivot, turn);
        }
    }
}
