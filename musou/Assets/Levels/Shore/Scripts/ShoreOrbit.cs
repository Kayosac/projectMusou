using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Musou
{
    /// <summary>
    /// Путь бродячего куска. Он ходит по кругу: по очереди пристаёт к свободным выходам больших кусков, немного стоит у края,
    /// чтобы на него успели запрыгнуть, и плывёт к следующему. Стоит всегда в координатах того куска, к которому пристал, поэтому
    /// зазор держится ровный, как бы тот ни качался.
    /// Круг у всех одной длины: так заранее видно, что бродячие нигде не встретятся.
    /// </summary>
    public sealed class ShoreOrbit
    {
        /// <summary>Сколько длится круг и сколько стоит у каждого края, с.</summary>
        public const float Round = 112f, Stay = 14f;
        private const float Gap = 6.5f, Slide = 3.5f, Fastest = 17f;
        private const int Samples = 288, Hop = 97; // взаимно просты: так столкновение находится с первых проб

        public sealed class Stop
        {
            public ShoreDrift.Node At;
            public ShorePort Port;
            /// <summary>Место относительно большого куска посреди стоянки.</summary>
            public ShorePose Local;
            /// <summary>Вдоль края и наружу от него, в тех же координатах.</summary>
            public Vector3 Along, Out;
            /// <summary>На какой секунде круга пристаёт.</summary>
            public float From;
        }

        public ShorePiece Piece { get; private set; }
        public readonly List<Stop> Stops = new List<Stop>();

        /// <param name="where">Где сейчас большой кусок.</param>
        public ShorePose Pose(float time, Func<ShoreDrift.Node, ShorePose> where)
        {
            Stop from = Last(time, out Stop to, out float since, out float sail);
            if (since < Stay) return where(from.At) * Moored(from, -Mathf.Cos(Mathf.PI * since / Stay));

            ShorePose nearA = where(from.At), nearB = where(to.At), a = nearA * Moored(from, 1f), b = nearB * Moored(to, -1f);
            float t = Ease((since - Stay) / sail), t2 = t * t, t3 = t2 * t;
            // Отходит и подходит по прямой от края, поэтому никого не цепляет.
            float swing = Mathf.Clamp(Vector3.Distance(a.At, b.At) * 1.15f, 90f, 420f);
            Vector3 at = a.At * (2f * t3 - 3f * t2 + 1f) + b.At * (3f * t2 - 2f * t3) + nearA.Turn * from.Out * (swing * (t3 - 2f * t2 + t)) - nearB.Turn * to.Out * (swing * (t3 - t2));
            return new ShorePose(at, Quaternion.Slerp(a.Turn, b.Turn, t));
        }

        /// <summary>У чьего края стоит сейчас или последним стоял. since — сколько прошло с тех пор, как пристал, sail — сколько плыть до следующего.</summary>
        public Stop Last(float time, out Stop next, out float since, out float sail)
        {
            time = Mathf.Repeat(time, Round);
            int last = Stops.Count - 1;
            for (int i = 0; i < Stops.Count; i++)
                if (Stops[i].From <= time) last = i;
            if (time < Stops[0].From) last = Stops.Count - 1;
            next = Stops[(last + 1) % Stops.Count];
            since = Mathf.Repeat(time - Stops[last].From, Round);
            sail = Mathf.Repeat(next.From - Stops[last].From, Round) - Stay;
            return Stops[last];
        }

        /// <summary>Стоя у края, он медленно ползёт вдоль него.</summary>
        private static ShorePose Moored(Stop stop, float slide) => new ShorePose(stop.Local.At + stop.Along * (Slide * slide), stop.Local.Turn);

        /// <summary>Трогается и тормозит мягко: у края скорость ноль.</summary>
        private static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        // ───────── Прокладка ─────────

        /// <summary>Пускает бродячие куски вокруг готовой раскладки. Кому не нашлось пути, того на этой карте не будет.</summary>
        public static List<ShoreOrbit> Chart(List<ShoreDrift.Node> nodes, int seed)
        {
            var random = new Random(seed * 3571 + 5);
            var strays = new List<ShorePiece> { new ShoreBeacon(), new ShoreScrap(), new ShoreOrgan(), new ShoreDepot() };
            ShoreLayout.Shuffle(strays, random);
            var free = new List<(ShoreDrift.Node node, ShorePort port)>();
            foreach (ShoreDrift.Node node in nodes)
                foreach (ShorePort port in node.Piece.Ports)
                    if (!node.Piece.Used.Exists(used => used.Side == port.Side)) free.Add((node, port));
            List<(ShoreDrift.Node node, ShorePort port)> home = free.FindAll(f => f.node == nodes[0]);
            var solid = new List<Box>();
            foreach (ShoreDrift.Node node in nodes) Fill(node, solid);

            var charted = new List<ShoreOrbit>();
            for (int i = 0; i < strays.Count; i++)
            {
                strays[i].Seed = seed * 101 + 31 * (i + 1);
                ShoreOrbit found = null;
                // Сначала ищем круг с тремя стоянками, не вышло — с двумя. Самый первый начинает со стартового куска, чтобы его увидели сразу.
                for (int attempt = 0; attempt < 1600 && found == null; attempt++)
                    found = Try(strays[i], attempt < 1100 ? 3 : 2, charted.Count == 0 && attempt < 1400 && home.Count > 0 ? home : free, free, nodes, solid, charted, random);
                if (found != null) charted.Add(found);
            }
            // Там, куда пристают, край должен быть целым и пустым.
            foreach (ShoreOrbit orbit in charted)
                foreach (Stop stop in orbit.Stops)
                    if (!stop.At.Piece.Used.Exists(used => used.Side == stop.Port.Side)) stop.At.Piece.Used.Add(stop.Port);
            return charted;
        }

        private static ShoreOrbit Try(ShorePiece stray, int count, List<(ShoreDrift.Node node, ShorePort port)> first, List<(ShoreDrift.Node node, ShorePort port)> free, List<ShoreDrift.Node> nodes, List<Box> solid, List<ShoreOrbit> others, Random random)
        {
            float Between(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            var orbit = new ShoreOrbit { Piece = stray };
            for (int i = 0; i < count; i++)
            {
                List<(ShoreDrift.Node node, ShorePort port)> from = i == 0 ? first : free;
                (ShoreDrift.Node node, ShorePort port) = from[random.Next(from.Count)];
                if (orbit.Stops.Exists(s => s.At == node && s.Port.Side == port.Side)) return null;
                Stop stop = Moor(stray, node, port, Between(10f, 82f), random.Next(4));
                if (Hits(stray, node.Rest * stop.Local, solid, node, 12f, true)) return null;
                orbit.Stops.Add(stop);
            }
            if (orbit.Stops.TrueForAll(s => s.At == orbit.Stops[0].At)) return null; // возил бы от края к краю одного и того же куска

            // Двум стоянкам, которые недалеко друг от друга, хватает половины круга: успеет дважды.
            if (count == 2 && Way(orbit.Stops[0], orbit.Stops[1]) < Fastest * (Round * 0.5f - Stay * 2f) * 0.5f)
                for (int i = 0; i < 2; i++)
                    orbit.Stops.Add(new Stop { At = orbit.Stops[i].At, Port = orbit.Stops[i].Port, Local = orbit.Stops[i].Local, Along = orbit.Stops[i].Along, Out = orbit.Stops[i].Out });
            count = orbit.Stops.Count;

            // Время в пути делим по длине.
            float whole = 0f, sailing = Round - Stay * count, at = first != free ? Between(9f, 14f) : Between(0f, Round);
            for (int i = 0; i < count; i++) whole += Way(orbit.Stops[i], orbit.Stops[(i + 1) % count]);
            if (whole / sailing > Fastest) return null;
            for (int i = 0; i < count; i++)
            {
                orbit.Stops[i].From = Mathf.Repeat(at, Round);
                at += Stay + sailing * Way(orbit.Stops[i], orbit.Stops[(i + 1) % count]) / whole;
            }
            orbit.Stops.Sort((a, b) => a.From.CompareTo(b.From));

            for (int i = 0; i < Samples; i++)
            {
                float time = Round * (i * Hop % Samples) / Samples;
                ShorePose pose = orbit.Pose(time, Rest);
                Stop last = orbit.Last(time, out Stop next, out float since, out float sail);
                bool leaves = since < Stay + sail * 0.4f, comes = since > Stay + sail * 0.6f;
                if (Hits(stray, pose, solid, leaves ? last.At : comes ? next.At : null, 12f, false)) return null;
                foreach (ShoreOrbit other in others)
                    if (Box.Meet(new Box(stray, pose), new Box(other.Piece, other.Pose(time, Rest)), 16f)) return null;
            }
            return orbit;
        }

        private static ShorePose Rest(ShoreDrift.Node node) => node.Rest;
        /// <summary>Примерная длина пути между стоянками, м.</summary>
        private static float Way(Stop a, Stop b) => Vector3.Distance((a.At.Rest * a.Local).At, (b.At.Rest * b.Local).At) * 1.2f + 60f;

        /// <summary>Ставит бродячий кусок у выхода, дальний край задран на bend градусов. Зазор идёт под половинным углом: так прыгать одинаково и туда, и обратно.</summary>
        private static Stop Moor(ShorePiece stray, ShoreDrift.Node node, ShorePort port, float bend, int entry)
        {
            Vector2 flat = ShoreLayout.Out(port.Side);
            Vector3 way = new Vector3(flat.x, 0f, flat.y), right = Vector3.Cross(Vector3.up, way);
            int quarter = 0;
            while (Vector3.Dot(ShoreLayout.Spin(ShoreLayout.Out(stray.Ports[entry].Side), quarter), way) > -0.9f) quarter++;
            Quaternion turn = Quaternion.AngleAxis(-bend, right) * Quaternion.Euler(0f, quarter * 90f, 0f);
            Vector3 edge = new Vector3(port.At.x, 0f, port.At.y) + Quaternion.AngleAxis(-bend * 0.5f, right) * way * Gap, mine = new Vector3(stray.Ports[entry].At.x, 0f, stray.Ports[entry].At.y);
            return new Stop { At = node, Port = port, Along = right, Out = way, Local = new ShorePose(edge - turn * mine, turn) };
        }

        /// <summary>Задевает ли он большие куски. У своего края с хозяином сходится почти вплотную, там зазор уже выбран.</summary>
        private static bool Hits(ShorePiece stray, ShorePose pose, List<Box> solid, ShoreDrift.Node host, float spare, bool still)
        {
            Box mine = new Box(stray, pose), low = new Box(stray, pose, 2f);
            foreach (Box other in solid)
            {
                if (other.Node == host)
                {
                    // Маяк может нависать над берегом, лишь бы сама земля не задевала землю.
                    if (!still && other.Ground && Box.Meet(low, new Box(host.Piece, host.Rest, 2f), 1f)) return true;
                    if (other.Ground) continue;
                }
                // За дугой кусок качается сильнее всех.
                if (Box.Meet(mine, other, other.Node == host ? 2f : spare + other.Loose)) return true;
            }
            return false;
        }

        private static void Fill(ShoreDrift.Node node, List<Box> into)
        {
            float loose = 0f;
            for (ShoreDrift.Node n = node; n != null; n = n.Parent) loose += n.Link == ShoreDrift.Link.Arc && n.Parent != null ? 9f : 0f;
            into.Add(new Box(node.Piece, node.Rest) { Node = node, Ground = true, Loose = loose });
            if (node.Piece is ShoreVault) into.Add(new Box(node.Rest, new Vector3(30f, 38f, 42f), new Vector3(4f, 22f, 4f)) { Node = node, Loose = loose }); // мачта
            if (node.Parent == null) return;
            foreach (ShorePose stone in node.Stones)
                into.Add(new Box(node.Parent.Rest * stone, new Vector3(0f, -8f, 0f), new Vector3(6f, 16f, 6f)) { Node = node, Loose = 3f });
        }

        /// <summary>Коробка, повёрнутая как угодно.</summary>
        private struct Box
        {
            public Vector3 Middle, X, Y, Z, Half;
            public ShoreDrift.Node Node;
            public bool Ground;
            public float Loose;

            public Box(ShorePose pose, Vector3 middle, Vector3 half)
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

            public Box(ShorePiece piece, ShorePose pose) : this(piece, pose, piece.Tall) { }
            public Box(ShorePiece piece, ShorePose pose, float tall) : this(pose, new Vector3(0f, (tall - piece.Deep) * 0.5f, 0f), new Vector3(piece.Half.x, (tall + piece.Deep) * 0.5f, piece.Half.y)) { }

            private float Reach(Vector3 axis) => Half.x * Mathf.Abs(Vector3.Dot(X, axis)) + Half.y * Mathf.Abs(Vector3.Dot(Y, axis)) + Half.z * Mathf.Abs(Vector3.Dot(Z, axis));

            private static bool Splits(in Box a, in Box b, Vector3 apart, Vector3 axis, float spare)
            {
                float size = axis.magnitude;
                if (size < 0.01f) return false;
                axis /= size;
                return Mathf.Abs(Vector3.Dot(apart, axis)) > a.Reach(axis) + b.Reach(axis) + spare;
            }

            /// <summary>Подходят ли ближе, чем на spare метров: ищем направление, в котором между ними есть просвет.</summary>
            public static bool Meet(in Box a, in Box b, float spare)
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
    }
}
