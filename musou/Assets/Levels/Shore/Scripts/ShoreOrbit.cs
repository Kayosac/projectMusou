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
        /// <summary>Какой дугой обходить всех, когда переходит на этот путь с прежнего, м.</summary>
        public Vector3 Detour { get; private set; }
        public readonly List<Stop> Stops = new List<Stop>();

        /// <summary>Плыть некуда, причалил насовсем.</summary>
        public bool IsMoored => Stops.Count == 1;
        /// <summary>Не нашлось и причала: ушёл в туман и висит там.</summary>
        public bool IsGone => Stops.Count == 0;
        private ShorePose haven;

        /// <param name="where">Где сейчас большой кусок.</param>
        public ShorePose Pose(float time, Func<ShoreDrift.Node, ShorePose> where)
        {
            if (IsGone) return haven;
            Stop from = Last(time, out Stop to, out float since, out float sail);
            if (IsMoored) return where(from.At) * Moored(from, -Mathf.Cos(Mathf.PI * time / Stay));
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
            if (IsMoored)
            {
                next = Stops[0];
                since = 0f;
                sail = Round;
                return next;
            }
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
        public static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        // ───────── Прокладка ─────────

        /// <summary>Пускает бродячие куски вокруг готовой раскладки. Кому не нашлось пути, того на этой карте не будет.</summary>
        /// <param name="stands">Мир целый и растащенный до предела: путь должен годиться для обоих.</param>
        public static List<ShoreOrbit> Chart(List<ShoreDrift.Node> nodes, ShoreStand[] stands, ShoreDrift.Node start, int seed)
        {
            var random = new Random(seed * 3571 + 5);
            var strays = new List<ShorePiece> { new ShoreBeacon(), new ShoreScrap(), new ShoreOrgan(), new ShoreDepot() };
            ShoreLayout.Shuffle(strays, random);
            var free = new List<(ShoreDrift.Node node, ShorePort port)>();
            foreach (ShoreDrift.Node node in nodes)
                foreach (ShorePort port in node.Piece.Ports)
                    if (!node.Piece.Used.Exists(used => used.Side == port.Side)) free.Add((node, port));
            List<(ShoreDrift.Node node, ShorePort port)> home = free.FindAll(f => f.node == start);

            var charted = new List<ShoreOrbit>();
            for (int i = 0; i < strays.Count; i++)
            {
                strays[i].Seed = seed * 101 + 31 * (i + 1);
                // Самый первый начинает со стартового куска, чтобы его увидели сразу.
                ShoreOrbit found = charted.Count == 0 && home.Count > 0 ? Search(strays[i], home, free, stands, charted, null, random, 1400) : null;
                found ??= Search(strays[i], free, free, stands, charted, null, random, 1600);
                if (found != null) charted.Add(found);
            }
            return charted;
        }

        /// <summary>
        /// Мир перестраивается: старые пути больше не годятся. Прокладывает новые и следит, чтобы по дороге со старого на новый никто никого не задел.
        /// Не зависит от сцены, можно звать в фоне.
        /// </summary>
        public static ShoreOrbit[] Recharted(List<ShoreOrbit> old, List<(ShoreDrift.Node node, ShorePort port)> free, ShoreStand[] stands, Shift shift, int seed)
        {
            var random = new Random(seed);
            var fresh = new ShoreOrbit[old.Count];
            var charted = new List<ShoreOrbit>();
            shift?.Moves.Clear();
            for (int i = 0; i < old.Count; i++)
            {
                if (old[i].IsGone)
                {
                    fresh[i] = old[i];
                    continue;
                }
                old[i].Detour = Vector3.zero;
                if (shift != null) shift.Old = old[i];
                // Может, его прежний путь и сейчас ничему не мешает.
                bool open = old[i].Stops.TrueForAll(s => free.Exists(f => f.node == s.At && f.port.Side == s.Port.Side));
                if (open && old[i].Holds(stands, charted) && (shift == null || Slips(old[i], stands[0], shift))) fresh[i] = old[i];
                else fresh[i] = Search(old[i].Piece, free, free, stands, charted, shift, random, 6000) ?? Moor(old[i].Piece, free, stands, charted, shift, random);
                fresh[i] ??= Flee(old[i].Piece, stands, shift, random);
                charted.Add(fresh[i]);
                shift?.Moves.Add((old[i], fresh[i]));
            }
            return fresh;
        }

        /// <summary>Переход со старых путей на новые, пока большие куски летят к хранилищу.</summary>
        public sealed class Shift
        {
            /// <summary>На какой секунде круга всё началось, во сколько раз ускорены бродячие и сколько длится переход.</summary>
            public float Since, Pace, Length;
            /// <summary>Где большой кусок через столько-то секунд, и коробки всех больших в тот же миг.</summary>
            public Func<ShoreDrift.Node, float, ShorePose> Where;
            public Func<float, List<ShoreBox>> Around;
            public ShoreOrbit Old;
            private float moment;
            private Func<ShoreDrift.Node, ShorePose> then; // один на все пробы, чтобы не сорить
            public readonly List<(ShoreOrbit old, ShoreOrbit fresh)> Moves = new List<(ShoreOrbit, ShoreOrbit)>();

            public ShorePose Pose(ShoreOrbit old, ShoreOrbit fresh, ShoreStand after, float time)
            {
                float at = Since + time * Pace, share = Ease(time / Length);
                moment = time;
                then ??= node => Where(node, moment);
                return Cross(old.Pose(at, then), fresh.Pose(at, after.Where), fresh.Detour, share);
            }

            public static ShorePose Cross(ShorePose from, ShorePose to, Vector3 detour, float share)
            {
                ShorePose pose = ShorePose.Blend(from, to, share);
                pose.At += detour * Mathf.Sin(Mathf.PI * share);
                return pose;
            }
        }

        /// <summary>Круга не нашлось: пусть причалит где-нибудь и там останется.</summary>
        private static ShoreOrbit Moor(ShorePiece stray, List<(ShoreDrift.Node node, ShorePort port)> free, ShoreStand[] stands, List<ShoreOrbit> others, Shift shift, Random random)
        {
            for (int attempt = 0; attempt < 600; attempt++)
            {
                ShoreOrbit found = Try(stray, 1, free, free, stands, others, shift, random);
                if (found != null) return found;
            }
            return null;
        }

        private static ShoreOrbit Flee(ShorePiece stray, ShoreStand[] stands, Shift shift, Random random)
        {
            float Between(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            ShoreOrbit orbit = null;
            for (int attempt = 0; attempt < 300; attempt++)
            {
                Quaternion side = Quaternion.Euler(Between(-60f, 60f), Between(0f, 360f), 0f);
                orbit = new ShoreOrbit { Piece = stray, haven = new ShorePose(side * Vector3.forward * 1000f, side * Quaternion.Euler(20f, 0f, 30f)) };
                orbit.Detour = new Vector3(Between(-1f, 1f), Between(-1f, 1f), Between(-1f, 1f)) * attempt;
                if (shift == null || Slips(orbit, stands[0], shift)) break;
            }
            return orbit;
        }

        private static ShoreOrbit Search(ShorePiece stray, List<(ShoreDrift.Node node, ShorePort port)> first, List<(ShoreDrift.Node node, ShorePort port)> free, ShoreStand[] stands, List<ShoreOrbit> others, Shift shift, Random random, int tries)
        {
            if (free.Count < 2) return null;
            // Сначала ищем круг с тремя стоянками, не вышло — с двумя.
            for (int attempt = 0; attempt < tries; attempt++)
            {
                ShoreOrbit found = Try(stray, attempt < tries * 2 / 3 ? 3 : 2, first, free, stands, others, shift, random);
                if (found != null) return found;
            }
            return null;
        }

        private static ShoreOrbit Try(ShorePiece stray, int count, List<(ShoreDrift.Node node, ShorePort port)> first, List<(ShoreDrift.Node node, ShorePort port)> free, ShoreStand[] stands, List<ShoreOrbit> others, Shift shift, Random random)
        {
            float Between(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            var orbit = new ShoreOrbit { Piece = stray };
            for (int i = 0; i < count; i++)
            {
                List<(ShoreDrift.Node node, ShorePort port)> from = i == 0 ? first : free;
                (ShoreDrift.Node node, ShorePort port) = from[random.Next(from.Count)];
                if (orbit.Stops.Exists(s => s.At == node && s.Port.Side == port.Side)) return null;
                Stop stop = Moor(stray, node, port, Between(10f, 82f), random.Next(4));
                foreach (ShoreStand stand in stands)
                    if (Hits(stray, stand.At[node] * stop.Local, stand, node, 12f, true)) return null;
                orbit.Stops.Add(stop);
            }
            if (count > 1 && orbit.Stops.TrueForAll(s => s.At == orbit.Stops[0].At)) return null; // возил бы от края к краю одного и того же куска

            // Двум стоянкам, которые недалеко друг от друга, хватает половины круга: успеет дважды.
            if (count == 2 && Way(orbit.Stops[0], orbit.Stops[1], stands[0]) < Fastest * (Round * 0.5f - Stay * 2f) * 0.5f)
                for (int i = 0; i < 2; i++)
                    orbit.Stops.Add(new Stop { At = orbit.Stops[i].At, Port = orbit.Stops[i].Port, Local = orbit.Stops[i].Local, Along = orbit.Stops[i].Along, Out = orbit.Stops[i].Out });
            count = orbit.Stops.Count;

            // Время в пути делим по длине.
            float whole = 0f, sailing = Round - Stay * count, at = first != free ? Between(9f, 14f) : Between(0f, Round);
            for (int i = 0; i < count; i++) whole += Way(orbit.Stops[i], orbit.Stops[(i + 1) % count], stands[0]);
            if (count > 1 && whole / sailing > Fastest) return null;
            for (int i = 0; i < count; i++)
            {
                orbit.Stops[i].From = Mathf.Repeat(at, Round);
                at += Stay + sailing * Way(orbit.Stops[i], orbit.Stops[(i + 1) % count], stands[0]) / whole;
            }
            orbit.Stops.Sort((a, b) => a.From.CompareTo(b.From));
            if (!orbit.Holds(stands, others)) return null;
            if (shift == null) return orbit;
            // Напрямик обычно мешает сам хозяин, от которого он отходит. Пробуем разные дуги.
            for (int attempt = 0; attempt < 60; attempt++)
            {
                orbit.Detour = new Vector3(Between(-1f, 1f), Between(-1f, 1f), Between(-1f, 1f)) * (attempt * 7f);
                if (Slips(orbit, stands[0], shift)) return orbit;
            }
            return null;
        }

        /// <summary>Проходит ли весь круг, никого не задевая.</summary>
        private bool Holds(ShoreStand[] stands, List<ShoreOrbit> others)
        {
            for (int i = 0; i < Samples; i++)
            {
                float time = Round * (i * Hop % Samples) / Samples;
                Stop last = Last(time, out Stop next, out float since, out float sail);
                bool leaves = since < Stay + sail * 0.4f, comes = since > Stay + sail * 0.6f;
                foreach (ShoreStand stand in stands)
                {
                    ShorePose pose = Pose(time, stand.Where);
                    if (Hits(Piece, pose, stand, leaves ? last.At : comes ? next.At : null, 12f, false)) return false;
                    foreach (ShoreOrbit other in others)
                        if (ShoreBox.Meet(new ShoreBox(Piece, pose), new ShoreBox(other.Piece, other.Pose(time, stand.Where)), 16f)) return false;
                }
            }
            return true;
        }

        /// <summary>Проскользнёт ли со старого пути на новый, пока всё вокруг летит.</summary>
        private static bool Slips(ShoreOrbit orbit, ShoreStand after, Shift shift)
        {
            const int steps = 38;
            for (int i = 1; i <= steps; i++)
            {
                float time = shift.Length * i / steps;
                ShorePose pose = shift.Pose(shift.Old, orbit, after, time);
                var mine = new ShoreBox(orbit.Piece, pose, 4f);
                foreach (ShoreBox other in shift.Around(time))
                    if (ShoreBox.Meet(mine, other, 0f)) return false;
                foreach ((ShoreOrbit old, ShoreOrbit fresh) in shift.Moves)
                    if (ShoreBox.Meet(mine, new ShoreBox(fresh.Piece, shift.Pose(old, fresh, after, time)), 6f)) return false;
            }
            return true;
        }

        /// <summary>Примерная длина пути между стоянками, м.</summary>
        private static float Way(Stop a, Stop b, ShoreStand stand) => Vector3.Distance((stand.At[a.At] * a.Local).At, (stand.At[b.At] * b.Local).At) * 1.2f + 60f;

        /// <summary>Ставит бродячий кусок у выхода, дальний край задран на bend градусов.</summary>
        private static Stop Moor(ShorePiece stray, ShoreDrift.Node node, ShorePort port, float bend, int entry)
        {
            Vector2 flat = ShoreLayout.Out(port.Side);
            var way = new Vector3(flat.x, 0f, flat.y);
            return new Stop { At = node, Port = port, Along = Vector3.Cross(Vector3.up, way), Out = way, Local = ShoreDrift.Hook(port, stray.Ports[entry], bend, Gap) };
        }

        /// <summary>Задевает ли он большие куски. У своего края с хозяином сходится почти вплотную, там зазор уже выбран.</summary>
        private static bool Hits(ShorePiece stray, ShorePose pose, ShoreStand stand, ShoreDrift.Node host, float spare, bool still)
        {
            ShoreBox mine = new ShoreBox(stray, pose), low = new ShoreBox(stray, pose, 2f);
            foreach (ShoreBox other in stand.Solid)
            {
                if (other.Node == host && other.Ground)
                {
                    // Маяк может нависать над берегом, лишь бы сама земля не задевала землю.
                    if (!still && ShoreBox.Meet(low, new ShoreBox(host.Piece, stand.At[host], 2f), 1f)) return true;
                    continue;
                }
                // За дугой кусок качается сильнее всех.
                if (ShoreBox.Meet(mine, other, other.Node == host ? 2f : spare + other.Loose)) return true;
            }
            return false;
        }
    }
}
