using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Musou
{
    /// <summary>
    /// Чем всё кончается: куски смыкаются в кольцо. Внизу хранилище, по бокам две стены, над головой четвёртый кусок.
    /// Все четыре сгиба целые, поэтому по кольцу можно бежать кругом: по полу, по стене, по потолку и обратно.
    /// </summary>
    public sealed class ShoreRing
    {
        public const float Steepest = 107f;

        public sealed class Slot
        {
            public ShoreDrift.Node Node;
            /// <summary>Каким краем к предыдущему в кольце и каким к следующему.</summary>
            public ShorePort In, Out;
            /// <summary>Место относительно хранилища.</summary>
            public ShorePose Pose;
            /// <summary>С какой стороны прилетает, в тех же координатах.</summary>
            public Vector3 From;
        }

        public struct Joint
        {
            public ShoreDrift.Node A, B;
            public ShorePort Exit, Entry;
            public float Bend;
        }

        /// <summary>Стена, потолок, стена. Две стены держатся за само хранилище.</summary>
        public readonly Slot[] Slots = new Slot[3];
        public readonly List<Joint> Joints = new List<Joint>();
        /// <summary>В каком порядке притягивает. Пара значит, что по одному не разойтись и летят вместе.</summary>
        public readonly List<List<Slot>> Order = new List<List<Slot>>();

        private const int East = 0, West = 2;

        /// <summary>Подбирает, кто где встанет, чтобы первый кусок не задел тех, кто ещё висит. null — так не сложить.</summary>
        public static ShoreRing Find(List<ShoreDrift.Node> nodes, Random random)
        {
            ShoreDrift.Node vault = nodes[0];
            var stands = new[] { new ShoreStand(nodes, 0f), new ShoreStand(nodes, 1f) };
            var tries = new List<ShoreRing>();
            for (int first = 1; first < 4; first++)
                for (int second = 1; second < 4; second++)
                {
                    if (first == second) continue;
                    foreach ((ShorePort @in, ShorePort @out) a in Ways(nodes[first].Piece))
                        foreach ((ShorePort @in, ShorePort @out) b in Ways(nodes[second].Piece))
                            foreach ((ShorePort @in, ShorePort @out) c in Ways(nodes[6 - first - second].Piece))
                            {
                                var ring = new ShoreRing();
                                if (ring.Close(vault, (nodes[first], a), (nodes[second], b), (nodes[6 - first - second], c)) && ring.Queue(nodes, stands)) tries.Add(ring);
                            }
                }
            if (tries.Count == 0) return null;
            // Лучше та раскладка, где каждый кусок прилетает отдельно.
            int most = 0;
            foreach (ShoreRing ring in tries) most = Mathf.Max(most, ring.Order.Count);
            tries.RemoveAll(ring => ring.Order.Count < most);
            return tries[random.Next(tries.Count)];
        }

        /// <summary>Сквозь какие два противоположных края можно пробежать кусок, туда и обратно.</summary>
        private static IEnumerable<(ShorePort, ShorePort)> Ways(ShorePiece piece)
        {
            foreach (ShorePort a in piece.Ports)
                foreach (ShorePort b in piece.Ports)
                    if (((a.Side + 2) & 3) == b.Side) yield return (a, b);
        }

        private static float Across(ShorePort a, ShorePort b) => (a.Side & 1) == 0 ? Mathf.Abs(a.At.x - b.At.x) : Mathf.Abs(a.At.y - b.At.y);

        /// <summary>Четыре стороны известной длины смыкаются в четырёхугольник многими способами. Берём тот, где самый крутой сгиб положе.</summary>
        private bool Close(ShoreDrift.Node vault, (ShoreDrift.Node node, (ShorePort @in, ShorePort @out) way) a, (ShoreDrift.Node node, (ShorePort @in, ShorePort @out) way) b, (ShoreDrift.Node node, (ShorePort @in, ShorePort @out) way) c)
        {
            ShorePort east = System.Array.Find(vault.Piece.Ports, p => p.Side == East), west = System.Array.Find(vault.Piece.Ports, p => p.Side == West);
            float floor = Across(east, west), wall = Across(a.way.@in, a.way.@out), roof = Across(b.way.@in, b.way.@out), other = Across(c.way.@in, c.way.@out), steepest = Steepest;
            float[] bends = null;
            for (float turn = 40f; turn < 125f; turn += 1f)
            {
                float rad = turn * Mathf.Deg2Rad;
                var end = new Vector2(floor + wall * Mathf.Cos(rad), wall * Mathf.Sin(rad)); // верх первой стены
                float left = end.magnitude;
                if (left > roof + other || left < Mathf.Abs(roof - other)) continue;
                float back = Mathf.Atan2(-end.y, -end.x) * Mathf.Rad2Deg, inner = Mathf.Acos(Mathf.Clamp((roof * roof + left * left - other * other) / (2f * roof * left), -1f, 1f)) * Mathf.Rad2Deg;
                float over = back - inner;
                var far = end + new Vector2(Mathf.Cos(over * Mathf.Deg2Rad), Mathf.Sin(over * Mathf.Deg2Rad)) * roof;
                float down = Mathf.Atan2(-far.y, -far.x) * Mathf.Rad2Deg;
                float[] each = { turn, Mathf.Repeat(over - turn, 360f), Mathf.Repeat(down - over, 360f), Mathf.Repeat(-down, 360f) };
                if (Mathf.Abs(each[0] + each[1] + each[2] + each[3] - 360f) > 1f) continue;
                float most = Mathf.Max(Mathf.Max(each[0], each[1]), Mathf.Max(each[2], each[3]));
                if (most >= steepest) continue;
                steepest = most;
                bends = each;
            }
            if (bends == null) return false;

            Slots[0] = new Slot { Node = a.node, In = a.way.@in, Out = a.way.@out, Pose = ShoreDrift.Hook(east, a.way.@in, bends[0], 0f), From = Slant(East, bends[0]) };
            Slots[1] = new Slot { Node = b.node, In = b.way.@in, Out = b.way.@out, Pose = Slots[0].Pose * ShoreDrift.Hook(a.way.@out, b.way.@in, bends[1], 0f), From = Vector3.up };
            // Вторую стену ставим от хранилища, а не от потолка: так у пола ни щели.
            Slots[2] = new Slot { Node = c.node, In = c.way.@in, Out = c.way.@out, Pose = ShoreDrift.Hook(west, c.way.@out, bends[3], 0f), From = Slant(West, bends[3]) };
            Vector3 seam = Slots[1].Pose.Point(Flat(b.way.@out.At)) - Slots[2].Pose.Point(Flat(c.way.@in.At));
            if (seam.magnitude > 2.5f) return false;
            Joints.Add(new Joint { A = vault, Exit = east, B = a.node, Entry = a.way.@in, Bend = bends[0] });
            Joints.Add(new Joint { A = a.node, Exit = a.way.@out, B = b.node, Entry = b.way.@in, Bend = bends[1] });
            Joints.Add(new Joint { A = b.node, Exit = b.way.@out, B = c.node, Entry = c.way.@in, Bend = bends[2] });
            Joints.Add(new Joint { A = vault, Exit = west, B = c.node, Entry = c.way.@out, Bend = bends[3] });
            return Joints.TrueForAll(joint => ShoreDrift.Suits(joint.A.Piece, joint.Exit, joint.B.Piece) && ShoreDrift.Suits(joint.B.Piece, joint.Entry, joint.A.Piece));
        }

        private static Vector3 Flat(Vector2 p) => new Vector3(p.x, 0f, p.y);

        /// <summary>Под половинным углом к краю: так стена садится на место, ни за что не цепляясь.</summary>
        private static Vector3 Slant(int side, float bend)
        {
            Vector3 way = Flat(ShoreLayout.Out(side));
            return Quaternion.AngleAxis(-bend * 0.5f, Vector3.Cross(Vector3.up, way)) * way;
        }

        /// <summary>
        /// Первым летит кусок, на котором никто не висит и которому есть куда встать, пока остальные на старых местах.
        /// Потом второй такой же. Кто не смог отдельно, летит вместе с потолком.
        /// </summary>
        private bool Queue(List<ShoreDrift.Node> nodes, ShoreStand[] stands)
        {
            var held = new Dictionary<ShoreDrift.Node, ShorePose>();
            foreach (int way in new[] { 0, 2 })
            {
                Order.Clear();
                held.Clear();
                if (!Fits(Slots[way], nodes, held)) continue;
                held[Slots[way].Node] = Slots[way].Pose;
                Order.Add(new List<Slot> { Slots[way] });
                if (Fits(Slots[2 - way], nodes, held))
                {
                    Order.Add(new List<Slot> { Slots[2 - way] });
                    Order.Add(new List<Slot> { Slots[1] });
                }
                else Order.Add(new List<Slot> { Slots[2 - way], Slots[1] });
                return true;
            }
            return false;
        }

        private static bool Fits(Slot slot, List<ShoreDrift.Node> nodes, Dictionary<ShoreDrift.Node, ShorePose> held)
        {
            foreach (ShoreDrift.Node node in nodes)
            {
                if (node.Parent != slot.Node || held.ContainsKey(node)) continue;
                return false; // на нём ещё кто-то висит
            }
            // Край хранилища, куда он встанет, должен быть свободен или занят им самим.
            int side = slot.Pose.At.x > 0f ? East : West;
            foreach (ShoreDrift.Node node in nodes)
                if (node != slot.Node && !held.ContainsKey(node) && node.Parent == nodes[0] && node.Exit.Side == side) return false;
            var with = new Dictionary<ShoreDrift.Node, ShorePose>(held) { [slot.Node] = slot.Pose };
            var mine = new ShoreBox(slot.Node.Piece, slot.Pose);
            for (int torn = 0; torn < 2; torn++)
                foreach (ShoreBox other in new ShoreStand(nodes, torn, with).Solid)
                    if (other.Node != slot.Node && other.Node != nodes[0] && ShoreBox.Meet(mine, other, 8f + other.Loose)) return false;
            return true;
        }
    }
}
