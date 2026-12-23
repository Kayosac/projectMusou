using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>Коробка, повёрнутая как угодно: по ней куски расходятся в пространстве.</summary>
    public struct ShoreBox
    {
        public Vector3 Middle, X, Y, Z, Half;
        /// <summary>Чей это кусок. Пусто у бродячих.</summary>
        public ShoreDrift.Node Node;
        /// <summary>Сама земля куска, а не мачта и не столбы дуги.</summary>
        public bool Ground;
        /// <summary>Насколько его качает, м.</summary>
        public float Loose;

        public ShoreBox(ShorePose pose, Vector3 middle, Vector3 half)
        {
            Middle = pose.Point(middle);
            X = pose.Turn * Vector3.right;
            Y = pose.Turn * Vector3.up;
            Z = pose.Turn * Vector3.forward;
            Half = half;
            Node = null;
            Ground = false;
            Loose = 0f;
        }

        public ShoreBox(ShorePiece piece, ShorePose pose) : this(piece, pose, piece.Tall) { }

        /// <param name="tall">До какой высоты считать то, что стоит на куске.</param>
        public ShoreBox(ShorePiece piece, ShorePose pose, float tall)
            : this(pose, new Vector3(0f, (tall - piece.Deep) * 0.5f, 0f), new Vector3(piece.Half.x, (tall + piece.Deep) * 0.5f, piece.Half.y)) { }

        private float Reach(Vector3 axis) => Half.x * Mathf.Abs(Vector3.Dot(X, axis)) + Half.y * Mathf.Abs(Vector3.Dot(Y, axis)) + Half.z * Mathf.Abs(Vector3.Dot(Z, axis));

        private static bool Splits(in ShoreBox a, in ShoreBox b, Vector3 apart, Vector3 axis, float spare)
        {
            float size = axis.magnitude;
            if (size < 0.01f) return false;
            axis /= size;
            return Mathf.Abs(Vector3.Dot(apart, axis)) > a.Reach(axis) + b.Reach(axis) + spare;
        }

        /// <summary>Подходят ли ближе, чем на spare метров: ищем направление, в котором между ними есть просвет.</summary>
        public static bool Meet(in ShoreBox a, in ShoreBox b, float spare)
        {
            Vector3 apart = b.Middle - a.Middle;
            if (apart.magnitude > a.Half.magnitude + b.Half.magnitude + spare) return false;
            if (Splits(a, b, apart, a.X, spare) || Splits(a, b, apart, a.Y, spare) || Splits(a, b, apart, a.Z, spare)
                || Splits(a, b, apart, b.X, spare) || Splits(a, b, apart, b.Y, spare) || Splits(a, b, apart, b.Z, spare)) return false;
            return !(Splits(a, b, apart, Vector3.Cross(a.X, b.X), spare) || Splits(a, b, apart, Vector3.Cross(a.X, b.Y), spare) || Splits(a, b, apart, Vector3.Cross(a.X, b.Z), spare)
                || Splits(a, b, apart, Vector3.Cross(a.Y, b.X), spare) || Splits(a, b, apart, Vector3.Cross(a.Y, b.Y), spare) || Splits(a, b, apart, Vector3.Cross(a.Y, b.Z), spare)
                || Splits(a, b, apart, Vector3.Cross(a.Z, b.X), spare) || Splits(a, b, apart, Vector3.Cross(a.Z, b.Y), spare) || Splits(a, b, apart, Vector3.Cross(a.Z, b.Z), spare));
        }
    }

    /// <summary>Как стоят большие куски в какой-то миг, без качания: места и коробки, которые нельзя задевать.</summary>
    public sealed class ShoreStand
    {
        public readonly Dictionary<ShoreDrift.Node, ShorePose> At = new Dictionary<ShoreDrift.Node, ShorePose>();
        public readonly List<ShoreBox> Solid = new List<ShoreBox>();

        /// <param name="torn">Насколько мир растащило.</param>
        /// <param name="held">Кого уже притянуло к хранилищу и куда. Эти держатся крепко и ни на ком не висят.</param>
        public ShoreStand(List<ShoreDrift.Node> nodes, float torn, Dictionary<ShoreDrift.Node, ShorePose> held = null)
        {
            Where = node => At[node];
            foreach (ShoreDrift.Node node in nodes)
            {
                bool firm = held != null && held.ContainsKey(node);
                ShorePose pose = firm ? held[node] : node.Parent == null ? ShorePose.Identity : At[node.Parent] * node.Hung(torn);
                At[node] = pose;
                float loose = 0f;
                if (!firm)
                    for (ShoreDrift.Node n = node; n.Parent != null; n = n.Parent) loose += n.Link == ShoreDrift.Link.Arc ? 10f : 3f * torn;
                Solid.Add(new ShoreBox(node.Piece, pose) { Node = node, Ground = true, Loose = loose });
                if (node.Piece is ShoreVault) Solid.Add(new ShoreBox(pose, new Vector3(30f, 38f, 42f), new Vector3(4f, 22f, 4f)) { Node = node, Loose = loose }); // мачта
                if (firm || node.Parent == null) continue;
                for (int i = 0; i < node.Leans.Count; i++)
                    Solid.Add(new ShoreBox(At[node.Parent] * node.Stone(i, torn), new Vector3(0f, -8f, 0f), new Vector3(6f, 16f, 6f)) { Node = node, Loose = 3f });
            }
        }

        /// <summary>То же, что At, но готовым делегатом: спрашивают тысячи раз, и каждый новый стал бы мусором.</summary>
        public readonly Func<ShoreDrift.Node, ShorePose> Where;
    }
}
