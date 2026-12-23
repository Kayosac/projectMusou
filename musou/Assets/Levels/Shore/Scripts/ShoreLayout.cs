using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Musou
{
    /// <summary>Как соседние куски связаны.</summary>
    public enum ShoreLink
    {
        /// <summary>Склеены вплотную: одно место обрывается, и сразу начинается другое.</summary>
        Splice,
        /// <summary>Пустота, через неё висят столбы.</summary>
        Stones,
        /// <summary>Пустота, через неё переброшены две трубы.</summary>
        Pipes,
    }

    /// <summary>
    /// Раскладывает куски по карте. Один ставит первым, каждый следующий пристыковывает к свободному выходу любого из уже стоящих.
    /// Одно и то же число всегда даёт одну и ту же карту.
    /// </summary>
    public sealed class ShoreLayout
    {
        public sealed class Spot
        {
            public ShorePiece Piece;
            public Vector3 Center;
            /// <summary>Повороты по 90° по часовой стрелке.</summary>
            public int Turn;
            public Quaternion Rotation => Quaternion.Euler(0f, Turn * 90f, 0f);
            public Vector3 World(Vector2 p, float y = 0f) => Center + Spin(p, Turn) + Vector3.up * y;
            public Vector2 WorldHalf => (Turn & 1) == 0 ? Piece.Half : new Vector2(Piece.Half.y, Piece.Half.x);
        }

        public struct Bridge
        {
            public ShoreLink Link;
            public Vector3 From, To;
            /// <summary>Куда идти, по земле.</summary>
            public Vector3 Way;
            public float Gap;
        }

        public readonly List<Spot> Spots = new List<Spot>();
        public readonly List<Bridge> Bridges = new List<Bridge>();
        public Spot Start => Spots[0];

        private const float Apart = 26f, StoneStep = 13f, LastStep = 7f;

        private static ShorePiece[] Pieces() => new ShorePiece[] { new ShoreVault(), new ShorePlateau(), new ShoreGorge(), new ShoreRoad() };

        public ShoreLayout(int seed)
        {
            for (int attempt = 0; attempt < 400; attempt++)
                if (Try(new Random(seed * 7919 + attempt), seed)) return;
            throw new InvalidOperationException("Берег не сложился, число " + seed);
        }

        private bool Try(Random random, int seed)
        {
            Spots.Clear();
            Bridges.Clear();
            var pieces = new List<ShorePiece>(Pieces());
            var links = new List<ShoreLink> { ShoreLink.Splice, ShoreLink.Stones, ShoreLink.Pipes };
            Shuffle(pieces, random);
            Shuffle(links, random);
            for (int i = 0; i < pieces.Count; i++) pieces[i].Seed = seed * 101 + pieces[i].Name.Length * 7;
            Spots.Add(new Spot { Piece = pieces[0], Turn = random.Next(4) });
            for (int i = 1; i < pieces.Count; i++)
            {
                bool placed = false;
                for (int turn = 0; turn < 30 && !placed; turn++) placed = Attach(pieces[i], links[i - 1], random);
                if (!placed) return false;
            }
            return true;
        }

        private bool Attach(ShorePiece piece, ShoreLink link, Random random)
        {
            Spot from = Spots[random.Next(Spots.Count)];
            ShorePort exit = from.Piece.Ports[random.Next(from.Piece.Ports.Length)], entry = piece.Ports[random.Next(piece.Ports.Length)];
            foreach (ShorePort used in from.Piece.Used)
                if (used.Side == exit.Side) return false;

            Vector3 way = Spin(Out(exit.Side), from.Turn);
            var spot = new Spot { Piece = piece };
            while (Vector3.Dot(Spin(Out(entry.Side), spot.Turn), way) > -0.9f) spot.Turn++;

            float gap = link == ShoreLink.Splice ? 0f : link == ShoreLink.Pipes ? 38f : StoneStep * random.Next(3, 5) + LastStep;
            float rise = link == ShoreLink.Splice ? 0f : Mathf.Lerp(-3.5f, 3.5f, (float)random.NextDouble());
            Vector3 edge = from.World(exit.At);
            spot.Center = edge + way * gap + Vector3.up * rise - Spin(entry.At, spot.Turn);
            foreach (Spot other in Spots)
            {
                Vector2 room = spot.WorldHalf + other.WorldHalf;
                // С тем, к кому пристыкован, зазор уже выбран. Остальные не должны мешать.
                float apart = other == from ? -0.5f : Apart;
                if (Mathf.Abs(spot.Center.x - other.Center.x) < room.x + apart && Mathf.Abs(spot.Center.z - other.Center.z) < room.y + apart) return false;
            }

            from.Piece.Used.Add(exit);
            piece.Used.Add(entry);
            if (link == ShoreLink.Splice) from.Piece.Straight[exit.Side] = piece.Straight[entry.Side] = true;
            Spots.Add(spot);
            Bridges.Add(new Bridge { Link = link, From = edge, To = spot.World(entry.At), Way = way, Gap = gap });
            return true;
        }

        /// <summary>Где висят столбы: между краями по прямой, чуть вразнобой.</summary>
        public static IEnumerable<Vector3> Stones(Bridge bridge, int seed)
        {
            int count = Mathf.RoundToInt((bridge.Gap - LastStep) / StoneStep);
            var aside = new Vector3(bridge.Way.z, 0f, -bridge.Way.x);
            for (int i = 0; i < count; i++)
            {
                float along = 10f + i * StoneStep;
                Vector3 at = Vector3.Lerp(bridge.From, bridge.To, along / bridge.Gap);
                yield return at + aside * ((ShoreNoise.Hash(i, 61, seed) - 0.5f) * 5f) + Vector3.up * ((ShoreNoise.Hash(i, 62, seed) - 0.5f) * 1.2f);
            }
        }

        /// <summary>Поворот по часовой стрелке, как у transform.eulerAngles.y.</summary>
        public static Vector3 Spin(Vector2 p, int turn)
        {
            switch (turn & 3)
            {
                case 0: return new Vector3(p.x, 0f, p.y);
                case 1: return new Vector3(p.y, 0f, -p.x);
                case 2: return new Vector3(-p.x, 0f, -p.y);
                default: return new Vector3(-p.y, 0f, p.x);
            }
        }

        public static Vector2 Out(int side) => side == 0 ? Vector2.right : side == 1 ? Vector2.up : side == 2 ? Vector2.left : Vector2.down;

        public static void Shuffle<T>(List<T> list, Random random)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
