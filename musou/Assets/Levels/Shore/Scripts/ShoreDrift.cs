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
            /// <summary>Место в пространстве, пока ничего не дрейфует и мир ещё цел.</summary>
            public ShorePose Rest;
            public float Bend;
            /// <summary>Столбы дуги: насколько каждый накренился.</summary>
            public readonly List<float> Leans = new List<float>();

            /// <summary>Зазор до родителя. torn — насколько мир растащило, от 0 до 1.</summary>
            public float Gap(float torn) => Link == Link.Fold ? FoldTorn * torn : Mathf.Lerp(WallGap, WallTorn, torn);

            /// <summary>Место относительно родителя.</summary>
            public ShorePose Hung(float torn) => Link == Link.Arc ? Arch(torn, Leans.Count) : Hook(Exit, Entry, Bend, Gap(torn));

            /// <summary>Место столба дуги, тоже относительно родителя.</summary>
            public ShorePose Stone(int number, float torn) => Arch(torn, number);

            /// <summary>Столбы идут по кругу. Номер за последним столбом — сам кусок.</summary>
            private ShorePose Arch(float torn, int number)
            {
                Vector3 way = Flat(ShoreLayout.Out(Exit.Side)), right = Vector3.Cross(Vector3.up, way), at = Flat(Exit.At);
                float step = Bend / (Leans.Count + 1), wide = Mathf.Lerp(1f, ArcTorn, torn);
                for (int i = 0; i <= number; i++) // каждый пролёт это хорда дуги
                    at += Quaternion.AngleAxis(-step * (i + 0.5f), right) * way * ((i == 0 || i == Leans.Count ? FirstStone : StoneStep) * wide);
                if (number < Leans.Count) return new ShorePose(at, Quaternion.AngleAxis(Leans[number], way) * Quaternion.AngleAxis(-step * (number + 1), right) * Quaternion.LookRotation(way));
                Quaternion turn = Quaternion.AngleAxis(-Bend, right) * Facing(Exit, Entry);
                return new ShorePose(at - turn * Flat(Entry.At), turn);
            }
        }

        // Коробка, в которую помещается кусок со всем, что на нём стоит: от нижних концов столбов до крыш.
        private const float Bottom = -30f, Top = 22f;
        private const float WallGap = 8.5f, FirstStone = 10f, StoneStep = 13f;
        // Когда мир растащило до предела. Обычным бегом такое уже не перепрыгнуть, на «Разгоне» ещё можно.
        private const float FoldTorn = 16f, WallTorn = 11f, ArcTorn = 1.2f;

        /// <summary>Первое всегда хранилище, остальные висят на нём. Родитель в списке раньше ребёнка.</summary>
        public readonly List<Node> Nodes = new List<Node>();
        /// <summary>Откуда начинается вылазка.</summary>
        public Node Start { get; private set; }
        /// <summary>Как всё сомкнётся в конце.</summary>
        public ShoreRing Ring { get; private set; }
        /// <summary>Бродячие куски: плавают вокруг больших и по очереди к ним пристают.</summary>
        public readonly List<ShoreOrbit> Strays = new List<ShoreOrbit>();

        private readonly ShoreIsle focus;

        public ShoreDrift(int seed, ShoreIsle focus = ShoreIsle.Any)
        {
            this.focus = focus;
            // Раскладка, вокруг которой бродячим негде ходить, не годится. Но бесконечно тоже не перебираем.
            for (int attempt = 0, made = 0; attempt < 3000; attempt++)
            {
                if (!Try(new Random(seed * 6151 + attempt), seed)) continue;
                Root();
                Ring = ShoreRing.Find(Nodes, new Random(seed * 911 + attempt));
                if (Ring == null) continue;
                List<ShoreOrbit> strays = ShoreOrbit.Chart(Nodes, new[] { new ShoreStand(Nodes, 0f), new ShoreStand(Nodes, 1f) }, Start, seed);
                if (strays.Count < 3 && ++made < 8) continue;
                Strays.AddRange(strays);
                // Выходы со временем меняют соседей, поэтому край у каждого целый и пустой с самого начала.
                foreach (Node node in Nodes)
                    foreach (ShorePort port in node.Piece.Ports)
                        if (!node.Piece.Used.Exists(used => used.Side == port.Side)) node.Piece.Used.Add(port);
                return;
            }
            throw new InvalidOperationException("Живой берег не сложился, число " + seed);
        }

        private bool Try(Random random, int seed)
        {
            Nodes.Clear();
            List<ShorePiece> pieces = ShoreIsles.Draw(random, focus, seed);
            var links = new List<Link> { Link.Fold, Link.Wall, Link.Arc };
            ShoreLayout.Shuffle(links, random);
            if (pieces[0].Lead >= 0 && links[0] == Link.Arc) (links[0], links[1]) = (links[1], links[0]); // первым к нему встаёт сосед, до которого допрыгивают
            int low = pieces.FindIndex(1, piece => piece.Low);
            if (pieces[0].Lead >= 0 && low > 1) (pieces[1], pieces[low]) = (pieces[low], pieces[1]);
            Nodes.Add(new Node { Piece = pieces[0], Rest = ShorePose.Identity });
            Start = Nodes[0];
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
            // У кого есть главный выход, тот соседом занимает сначала его. Дуга для этого не годится: до её столбов оттуда не достать.
            if (link != Link.Arc)
            {
                if (from.Piece.Lead >= 0 && !from.Piece.Used.Exists(used => used.Side == from.Piece.Lead)) exit = Array.Find(from.Piece.Ports, port => port.Side == from.Piece.Lead);
                if (piece.Lead >= 0) entry = Array.Find(piece.Ports, port => port.Side == piece.Lead);
            }
            else if (exit.Side == from.Piece.Lead || entry.Side == piece.Lead) return false;
            if (!Suits(from.Piece, exit, piece) || !Suits(piece, entry, from.Piece)) return false;
            foreach (ShorePort used in from.Piece.Used)
                if (used.Side == exit.Side) return false;

            float Between(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            var node = new Node { Piece = piece, Parent = from, Link = link, Exit = exit, Entry = entry };
            node.Bend = link == Link.Fold ? (random.NextDouble() < 0.7 ? Between(32f, 54f) : Between(-48f, -30f)) : link == Link.Wall ? Between(58f, 96f) : Between(112f, 160f);

            if (link == Link.Arc)
                for (int i = Mathf.RoundToInt(node.Bend / 29f); i > 0; i--) node.Leans.Add(12f * ((float)random.NextDouble() - 0.5f));
            node.Rest = from.Rest * node.Hung(0f);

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

        /// <summary>Можно ли к этому выходу поставить такого соседа.</summary>
        public static bool Suits(ShorePiece piece, ShorePort port, ShorePiece neighbour) => port.Side != piece.Lead || neighbour.Low;

        private static Vector3 Flat(Vector2 p) => new Vector3(p.x, 0f, p.y);

        /// <summary>Поворот по 90°, чтобы вход смотрел навстречу выходу.</summary>
        private static Quaternion Facing(ShorePort exit, ShorePort entry)
        {
            Vector3 way = Flat(ShoreLayout.Out(exit.Side));
            int quarter = 0;
            while (Vector3.Dot(ShoreLayout.Spin(ShoreLayout.Out(entry.Side), quarter), way) > -0.9f) quarter++;
            return Quaternion.Euler(0f, quarter * 90f, 0f);
        }

        /// <summary>
        /// Приставляет кусок входом к выходу другого: дальний край задран на bend градусов, между краями зазор.
        /// Зазор идёт под половинным углом: так прыгать одинаково и туда, и обратно.
        /// </summary>
        public static ShorePose Hook(ShorePort exit, ShorePort entry, float bend, float gap)
        {
            Vector3 way = Flat(ShoreLayout.Out(exit.Side)), right = Vector3.Cross(Vector3.up, way);
            Quaternion turn = Quaternion.AngleAxis(-bend, right) * Facing(exit, entry);
            return new ShorePose(Flat(exit.At) + Quaternion.AngleAxis(-bend * 0.5f, right) * way * gap - turn * Flat(entry.At), turn);
        }

        /// <summary>Перевешивает всё на хранилище: в конце мир смыкается вокруг него. Само расположение от этого не меняется.</summary>
        private void Root()
        {
            Node vault = Nodes.Find(n => n.Piece is ShoreVault), below = vault;
            (Link link, ShorePort exit, ShorePort entry, float bend, List<float> leans) = (vault.Link, vault.Exit, vault.Entry, vault.Bend, new List<float>(vault.Leans));
            for (Node node = vault.Parent; node != null;)
            {
                Node above = node.Parent;
                (Link, ShorePort, ShorePort, float, List<float>) next = (node.Link, node.Exit, node.Entry, node.Bend, new List<float>(node.Leans));
                node.Parent = below;
                node.Link = link;
                node.Exit = entry;
                node.Entry = exit;
                node.Bend = bend;
                node.Leans.Clear();
                leans.Reverse();
                node.Leans.AddRange(leans);
                (link, exit, entry, bend, leans) = next;
                below = node;
                node = above;
            }
            vault.Parent = null;
            vault.Leans.Clear();
            var rest = new List<Node>(Nodes);
            Nodes.Clear();
            Nodes.Add(vault);
            vault.Rest = ShorePose.Identity;
            for (int i = 0; i < Nodes.Count; i++)
                foreach (Node node in rest)
                    if (node.Parent == Nodes[i])
                    {
                        node.Rest = Nodes[i].Rest * node.Hung(0f);
                        Nodes.Add(node);
                    }
        }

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
        /// <param name="torn">Разошедшийся сгиб тоже начинает покачиваться.</param>
        public static Vector3 Lean(Node node, float torn)
        {
            if (node.Link == Link.Fold) return ((node.Entry.Side & 1) == 0 ? new Vector3(0.8f, 0.8f, 4f) : new Vector3(4f, 0.8f, 0.8f)) * torn;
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
