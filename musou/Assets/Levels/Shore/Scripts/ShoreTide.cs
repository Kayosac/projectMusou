using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Random = System.Random;

namespace Musou
{
    /// <summary>
    /// Время растаскивает карту, испытания стягивают её обратно.
    /// Раз в полминуты толчок: сгибы трескаются, пролёты растут. Пройденное испытание рывком притягивает кусок к хранилищу
    /// и ненадолго отпускает разрыв. После последнего всё смыкается в кольцо (ShoreRing), и рвать больше нечего.
    /// Куски двигает ShoreSpace, здесь решается, где они должны быть. Испытанию достаточно позвать ShoreMap.PassTrial.
    /// </summary>
    public sealed class ShoreTide
    {
        [Serializable]
        public struct Pace
        {
            [Range(5f, 180f), Tooltip("Сколько секунд между толчками")] public float every;
            [Range(0, 20), Tooltip("За сколько толчков мир растаскивает до предела. 0 — не растаскивает")] public int steps;
            [Range(1, 6), Tooltip("Сколько испытаний за вылазку. После последнего мир смыкается в кольцо")] public int trials;
            [Range(3f, 12f), Tooltip("За сколько секунд кусок прилетает к хранилищу")] public float flight;
            [Range(0f, 1f), Tooltip("Какую долю разрыва стягивает назад одно испытание")] public float relief;

            public static Pace Default => new Pace { every = 35f, steps = 8, trials = 2, flight = 5.5f, relief = 0.4f };
        }

        private const float Warning = 1.6f;
        // Врезался и отскочил: с какой скоростью, м/с, как сильно тянет обратно, м/с², и какую долю скорости оставляет каждый следующий удар.
        private const float Rebound = 13f, Haul = 15f, Keep = 0.42f;
        private const int Bounces = 3;

        /// <summary>Кусок в полёте к своему месту в кольце, а потом на нём.</summary>
        private sealed class Flight
        {
            public ShoreRing.Slot Slot;
            public ShorePose From;
            public Vector3 Away, Bulge;
            public float Swing, Since, Length;
            /// <summary>Сколько раз уже стукнулся. Встал окончательно, когда отпрыгался.</summary>
            public int Knocks;
            public bool Landed;

            public ShorePose Pose(float time)
            {
                float t = Mathf.Clamp01(time / Length);
                if (t >= 1f) return Landed ? Slot.Pose : new ShorePose(Slot.Pose.At + Slot.From * Recoil(time - Length, out _), Slot.Pose.Turn);
                // Срывается нехотя, разгоняется и врезается на ходу.
                float e = Mathf.Lerp(t * t * (3f - 2f * t), Mathf.Pow(t, 2.6f), 0.5f), e2 = e * e, e3 = e2 * e;
                Vector3 at = From.At * (2f * e3 - 3f * e2 + 1f) + Slot.Pose.At * (3f * e2 - 2f * e3) + Away * (Swing * (e3 - 2f * e2 + e)) - Slot.From * (Swing * (e3 - e2)) + Bulge * Mathf.Sin(Mathf.PI * e);
                // Довернуться надо раньше, чем подлететь: последние метры идёт уже ровно.
                return new ShorePose(at, Quaternion.Slerp(From.Turn, Slot.Pose.Turn, Mathf.SmoothStep(0f, 1f, Mathf.Min(e / 0.82f, 1f))));
            }
        }

        /// <summary>На сколько метров отскочил через столько секунд после удара. knocks — сколько раз уже стукнулся, считая первый.</summary>
        private static float Recoil(float time, out int knocks)
        {
            float speed = Rebound;
            for (knocks = 1; knocks <= Bounces; knocks++)
            {
                float span = 2f * speed / Haul;
                if (time < span) return speed * time - 0.5f * Haul * time * time;
                time -= span;
                speed *= Keep;
            }
            return 0f;
        }

        /// <summary>Всё, что надо решить перед рывком. Считается в фоне, пока земля дрожит.</summary>
        private sealed class Plan
        {
            public List<Flight> Flights;
            public ShoreStand Before, After;
            public ShoreOrbit[] Orbits;
            public long Milliseconds;
        }

        /// <summary>Бродячий кусок: по какому пути ходит и с какого как раз переходит.</summary>
        private sealed class Stray
        {
            public ShoreBody Body;
            public ShoreOrbit Past;
            public float Since, Length;
        }

        private readonly ShoreDrift drift;
        private readonly ShoreSpace space;
        private readonly Dictionary<ShoreDrift.Node, ShoreBody> bodies;
        private readonly Dictionary<ShoreDrift.Node, Flight> held = new Dictionary<ShoreDrift.Node, Flight>();
        private readonly List<Stray> strays = new List<Stray>();
        private readonly List<(ShoreBody body, ShoreDrift.Node node, float since)> loose = new List<(ShoreBody, ShoreDrift.Node, float)>();
        private readonly int seed;
        private Pace pace = Pace.Default;
        private Task<Plan> planning;
        private float clock, untilJolt, goal, waited;
        private int jolts, groups, wanted;

        /// <summary>Насколько мир растащило, от 0 до 1.</summary>
        public float Torn { get; private set; }
        public int Passed { get; private set; }
        /// <summary>Всё сомкнулось вокруг хранилища.</summary>
        public bool IsClosed { get; private set; }
        /// <summary>Прямо сейчас какой-то кусок летит или вот-вот сорвётся.</summary>
        public bool IsPulling => planning != null || Flying;
        public Pace Settings
        {
            get => pace;
            set
            {
                pace = value;
                untilJolt = Mathf.Min(untilJolt, pace.every); // темп крутят прямо в игре, ждать старый срок незачем
            }
        }
        public int Jolts => jolts;
        /// <summary>Дрожь земли прямо сейчас, от 0 до 1: нарастает перед толчком и рывком.</summary>
        public float Rumble { get; private set; }
        /// <summary>Толчок: мир разошёлся ещё немного.</summary>
        public event Action Jolted;
        /// <summary>Кусок врезался в своё место. Стык, на котором он держится.</summary>
        public event Action<ShoreRing.Joint> Landed;
        /// <summary>Отскочил и стукнулся ещё раз. Второе число — насколько слабее первого.</summary>
        public event Action<ShoreRing.Joint, float> Knocked;
        /// <summary>Кольцо сомкнулось.</summary>
        public event Action Closed;

        public ShoreTide(ShoreDrift map, ShoreSpace world, Dictionary<ShoreDrift.Node, ShoreBody> made, int number)
        {
            drift = map;
            space = world;
            bodies = made;
            seed = number;
            untilJolt = pace.every;
        }

        private bool Flying
        {
            get
            {
                foreach (Flight flight in held.Values)
                    if (!flight.Landed) return true;
                return false;
            }
        }

        /// <summary>Кусок уже летит к хранилищу или врос на своё место: его не сдвинуть.</summary>
        public bool IsHeld(ShoreDrift.Node node) => held.ContainsKey(node);

        // ───────── Где кто ─────────

        /// <summary>Путь большого куска.</summary>
        public ShorePose Where(ShoreDrift.Node node, float time, int own)
        {
            if (node.Parent == null) return ShorePose.Identity;
            if (held.TryGetValue(node, out Flight flight)) return flight.Pose(clock - flight.Since);
            float far = (node.Link == ShoreDrift.Link.Wall ? 1f : node.Link == ShoreDrift.Link.Arc ? 3f : 0f) * (1f + 0.4f * Torn);
            var pivot = new Vector3(node.Entry.At.x, 0f, node.Entry.At.y);
            return bodies[node.Parent].Now * node.Hung(Torn) * ShoreDrift.Sway(time, own, far, ShoreDrift.Lean(node, Torn), pivot);
        }

        /// <summary>Путь висящего столба. Держится сразу за оба куска, поэтому дуга гнётся вместе с ними. Когда один улетел, остаётся при другом, а потом осыпается.</summary>
        public ShorePose Stone(ShoreDrift.Node node, int number, ShoreBody self)
        {
            ShorePose stone = node.Stone(number, Torn), onA = bodies[node.Parent].Now * stone;
            float share = (number + 1f) / (node.Leans.Count + 1f);
            foreach ((ShoreBody body, ShoreDrift.Node _, float since) in loose)
            {
                if (body != self) continue;
                float gone = clock - since, drop = Mathf.Max(gone - 1.2f - number * 0.35f, 0f);
                return new ShorePose(onA.At - onA.Turn * Vector3.up * (5f * drop * drop), onA.Turn * Quaternion.Euler(9f * drop * drop, 0f, 6f * drop * drop));
            }
            return ShorePose.Blend(onA, bodies[node].Now * node.Hung(Torn).Inverse * stone, share);
        }

        public void Add(ShoreBody stray) => strays.Add(new Stray { Body = stray });

        /// <summary>Путь бродячего куска.</summary>
        public ShorePose Wander(ShoreBody body)
        {
            Stray stray = strays.Find(s => s.Body == body);
            ShorePose Live(ShoreDrift.Node node) => bodies[node].Now;
            float at = space.Voyage;
            if (stray?.Past == null) return body.Orbit.Pose(at, Live);
            // Кто сам летит, тот для нового пути уже на своём месте. Со старого бродячий отчаливает прямо на ходу.
            ShorePose Later(ShoreDrift.Node node) => held.TryGetValue(node, out Flight flight) ? flight.Slot.Pose : Live(node);
            float share = ShoreOrbit.Ease((clock - stray.Since) / stray.Length);
            ShorePose past = stray.Past.Pose(at, Live);
            return ShoreOrbit.Shift.Cross(past, body.Orbit.Pose(at, Later), body.Orbit.Detour, share);
        }

        // ───────── Ход времени ─────────

        /// <summary>Зовёт ShoreSpace каждый кадр, раньше чем расставить куски.</summary>
        public void Step(float dt)
        {
            clock += dt;
            float shake = 0f;
            if (planning != null)
            {
                waited += dt;
                shake = Mathf.Clamp01(waited / Warning);
                if (waited >= Warning && planning.IsCompleted) Launch();
            }
            else if (!IsClosed && !Flying && pace.steps > 0 && jolts < pace.steps)
            {
                untilJolt -= dt;
                shake = 0.55f * Mathf.Clamp01(1f - untilJolt / Warning);
                if (untilJolt <= 0f) Jolt();
            }
            foreach (Flight flight in held.Values)
                if (!flight.Landed) shake = Mathf.Max(shake, 0.35f);
            Rumble = Mathf.MoveTowards(Rumble, shake, dt * 2.5f);
            Torn += (goal - Torn) * (1f - Mathf.Exp(-5f * dt));

            Land();
            foreach (Stray stray in strays)
            {
                if (stray.Past != null && clock - stray.Since >= stray.Length) stray.Past = null;
                if (stray.Body.Orbit.IsGone) continue;
                // У края держится крепче: на него как раз прыгают.
                stray.Body.Orbit.Last(space.Voyage, out _, out float moored, out _);
                stray.Body.Lump.Spring = moored < ShoreOrbit.Stay ? 1.4f : 0.6f;
            }
            Crumble();
            foreach (ShoreCrease crease in space.Creases)
                if (crease.Node != null) crease.Broken = held.ContainsKey(crease.Node) || crease.Node.Gap(Torn) > 0.7f;
            if (wanted > 0 && planning == null && !Flying && !strays.Exists(s => s.Past != null)) Begin();
        }

        private void Jolt()
        {
            jolts++;
            untilJolt = pace.every;
            goal = Mathf.Clamp01(jolts / (float)pace.steps);
            Jolted?.Invoke();
        }

        /// <summary>Испытание пройдено.</summary>
        public void Pass()
        {
            if (Passed >= pace.trials) return;
            Passed++;
            wanted++;
        }

        // ───────── Рывок ─────────

        private void Begin()
        {
            wanted--;
            int all = drift.Ring.Order.Count, done = Passed - wanted;
            int until = done >= pace.trials ? all : Mathf.Min(all - 1, all * done / Mathf.Max(pace.trials, 1));
            var slots = new List<ShoreRing.Slot>();
            for (; groups < until; groups++) slots.AddRange(drift.Ring.Order[groups]);
            jolts = Mathf.Max(jolts - Mathf.RoundToInt(pace.steps * pace.relief), 0);
            goal = pace.steps > 0 ? Mathf.Clamp01(jolts / (float)pace.steps) : 0f;
            untilJolt = pace.every;
            if (slots.Count == 0) return;

            // Фоновой задаче нужно всё своё: пока она считает, мир живёт дальше.
            var firm = new Dictionary<ShoreDrift.Node, ShorePose>();
            foreach (Flight flight in held.Values) firm[flight.Slot.Node] = flight.Slot.Pose;
            float torn = Torn, later = goal, since = Mathf.Repeat(space.Voyage + Warning * space.Cruise, ShoreOrbit.Round), cruise = space.Cruise, length = pace.flight;
            // Первым ищем путь тому, на ком она едет.
            strays.Sort((a, b) => (b.Body == space.Current).CompareTo(a.Body == space.Current));
            var orbits = new List<ShoreOrbit>();
            foreach (Stray stray in strays) orbits.Add(stray.Body.Orbit);
            int own = seed * 31 + groups;
            waited = 0f;
            planning = Task.Run(() => Think(slots, firm, torn, later, orbits, since, cruise, length, own));
        }

        private Plan Think(List<ShoreRing.Slot> slots, Dictionary<ShoreDrift.Node, ShorePose> firm, float torn, float later, List<ShoreOrbit> orbits, float since, float cruise, float length, int own)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var random = new Random(own);
            var plan = new Plan { Before = new ShoreStand(drift.Nodes, torn, firm) };
            var after = new Dictionary<ShoreDrift.Node, ShorePose>(firm);
            foreach (ShoreRing.Slot slot in slots) after[slot.Node] = slot.Pose;
            plan.After = new ShoreStand(drift.Nodes, later, after);
            plan.Flights = Route(slots, plan.Before, after, length, random);

            bool closes = after.Count == drift.Ring.Slots.Length;
            // Проб тысячи, а мгновения в них одни и те же: коробки считаем по разу, иначе мусора на десятки мегабайт и игра спотыкается как раз на рывке.
            var known = new Dictionary<float, List<ShoreBox>>();
            List<ShoreBox> around(float time) => known.TryGetValue(time, out List<ShoreBox> solid) ? solid : known[time] = Around(plan, time);
            var stands = closes ? new[] { plan.After } : new[] { plan.After, new ShoreStand(drift.Nodes, 1f, after) };
            var shift = new ShoreOrbit.Shift { Since = since, Pace = cruise, Length = length, Where = (node, time) => Aloft(plan, node, time), Around = around };
            plan.Orbits = ShoreOrbit.Recharted(orbits, Free(after, closes), stands, shift, own);
            plan.Milliseconds = watch.ElapsedMilliseconds;
            return plan;
        }

        /// <summary>Подбирает пути, на которых летящие никого не заденут. Если чистого нет, берёт тот, где задевает меньше.</summary>
        private static List<Flight> Route(List<ShoreRing.Slot> slots, ShoreStand before, Dictionary<ShoreDrift.Node, ShorePose> after, float length, Random random)
        {
            const int steps = 36;
            // Тех, кто сейчас сорвётся, стоящими не считаем.
            List<ShoreBox> still = before.Solid.FindAll(box => !slots.Exists(slot => slot.Node == box.Node));
            List<Flight> best = null;
            int least = int.MaxValue;
            // Дольше не ищем: всё это время земля дрожит, а куски ждут. Мелкое касание по дороге не страшно, они просто оттолкнутся.
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int attempt = 0; attempt < 600 && least > 0 && watch.ElapsedMilliseconds < 700; attempt++)
            {
                var flights = new List<Flight>();
                foreach (ShoreRing.Slot slot in slots)
                {
                    ShoreDrift.Node node = slot.Node;
                    ShorePose from = before.At[node];
                    Vector2 into = -ShoreLayout.Out(node.Entry.Side);
                    float far = Vector3.Distance(from.At, slot.Pose.At), wild = Mathf.Min(attempt / 60f, 1f);
                    var bulge = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * (2f * wild * Mathf.Max(far, 260f));
                    flights.Add(new Flight
                    {
                        Slot = slot, From = from, Away = from.Turn * new Vector3(into.x, 0f, into.y), Bulge = bulge, Length = length,
                        Swing = Mathf.Clamp(far, 160f, 600f) * Mathf.Lerp(0.7f, 1.8f, (float)random.NextDouble()),
                    });
                }
                int hits = 0;
                for (int i = 1; i <= steps && hits < least; i++)
                {
                    float share = i / (float)steps, time = share * length;
                    for (int f = 0; f < flights.Count; f++)
                    {
                        Flight mine = flights[f];
                        ShorePose pose = mine.Pose(time);
                        // У самого места и у самого начала смотрим только на землю: крыши и скалы там могут нависать.
                        bool close = share < 0.3f || share > 0.7f;
                        ShoreBox box = new ShoreBox(mine.Slot.Node.Piece, pose), low = new ShoreBox(mine.Slot.Node.Piece, pose, 2f);
                        foreach (ShoreBox other in still)
                        {
                            if (close && other.Ground ? ShoreBox.Meet(low, new ShoreBox(other.Node.Piece, before.At[other.Node], 2f), -1.5f) : ShoreBox.Meet(box, other, close ? 0f : 4f + 0.5f * other.Loose)) hits++;
                        }
                        for (int g = 0; g < f; g++)
                            if (ShoreBox.Meet(low, new ShoreBox(flights[g].Slot.Node.Piece, flights[g].Pose(time), 2f), close ? -1.5f : 4f)) hits++;
                    }
                }
                if (hits >= least) continue;
                least = hits;
                best = flights;
            }
            return best;
        }

        private static ShorePose Aloft(Plan plan, ShoreDrift.Node node, float time)
        {
            foreach (Flight flight in plan.Flights)
                if (flight.Slot.Node == node) return flight.Pose(time);
            return plan.Before.At[node];
        }

        private static List<ShoreBox> Around(Plan plan, float time)
        {
            var solid = new List<ShoreBox>();
            foreach (ShoreBox box in plan.Before.Solid)
                if (!plan.Flights.Exists(f => f.Slot.Node == box.Node)) solid.Add(box);
            foreach (Flight flight in plan.Flights) solid.Add(new ShoreBox(flight.Slot.Node.Piece, flight.Pose(time)) { Node = flight.Slot.Node, Ground = true });
            return solid;
        }

        /// <summary>Выходы, к которым ничего не подведено.</summary>
        private List<(ShoreDrift.Node node, ShorePort port)> Free(Dictionary<ShoreDrift.Node, ShorePose> firm, bool closes)
        {
            var free = new List<(ShoreDrift.Node node, ShorePort port)>();
            foreach (ShoreDrift.Node node in drift.Nodes)
                foreach (ShorePort port in node.Piece.Ports)
                {
                    bool taken = false;
                    foreach (ShoreDrift.Node child in drift.Nodes)
                        if (child.Parent != null && !firm.ContainsKey(child)) taken |= child.Parent == node && child.Exit.Side == port.Side || child == node && child.Entry.Side == port.Side;
                    foreach (ShoreRing.Joint joint in drift.Ring.Joints)
                        taken |= joint.A == node && joint.Exit.Side == port.Side && (closes || firm.ContainsKey(joint.B)) || joint.B == node && joint.Entry.Side == port.Side && (closes || firm.ContainsKey(node));
                    if (!taken) free.Add((node, port));
                }
            return free;
        }

        private void Launch()
        {
            Plan plan;
            try { plan = planning.Result; }
            catch (Exception e)
            {
                Debug.LogException(e);
                planning = null;
                return;
            }
            planning = null;
            Debug.Log($"[Shore] Рывок: пути посчитаны в фоне за {plan.Milliseconds} мс");
            foreach (Flight flight in plan.Flights)
            {
                ShoreDrift.Node node = flight.Slot.Node;
                flight.From = bodies[node].Now;
                flight.Since = clock;
                plan.Before.At[node] = flight.From;
                held[node] = flight;
                bodies[node].Lump.Held = ShoreLump.Hold.Firm;
                foreach (ShoreBody body in space.Bodies)
                    if (body.Arc == node) loose.Add((body, node, clock));
            }
            int next = 0;
            foreach (Stray stray in strays)
            {
                ShoreOrbit fresh = plan.Orbits[next++];
                if (fresh == stray.Body.Orbit) continue; // прежний путь ничему не мешает
                stray.Past = stray.Body.Orbit;
                stray.Since = clock;
                stray.Length = pace.flight;
                stray.Body.Orbit = fresh;
            }
        }

        /// <summary>Долетевшие бьются о своё место, отскакивают и врастают: на стыке теперь сгиб, через него можно бежать.</summary>
        private void Land()
        {
            bool settled = false;
            foreach (Flight flight in held.Values)
            {
                float over = clock - flight.Since - flight.Length;
                if (flight.Landed || over < 0f) continue;
                Recoil(over, out int knocks);
                if (knocks > flight.Knocks) Knock(flight, knocks);
                if (knocks > Bounces) flight.Landed = settled = true;
            }
            if (!settled) return;
            foreach (ShoreRing.Joint joint in drift.Ring.Joints)
            {
                if (!Firm(joint.A) || !Firm(joint.B) || space.Creases.Exists(c => c.Node == null && c.A == bodies[joint.A] && c.B == bodies[joint.B])) continue;
                space.Creases.Add(ShoreCrease.Join(bodies[joint.A], bodies[joint.B], joint.Exit, joint.Entry, joint.Bend));
            }
            if (IsClosed || held.Count < drift.Ring.Slots.Length || Flying) return;
            IsClosed = true;
            Closed?.Invoke();
        }

        /// <summary>Кусок стукнулся обо всех, с кем он сошёлся краями.</summary>
        private void Knock(Flight flight, int knocks)
        {
            flight.Knocks = knocks;
            if (knocks > Bounces) return; // последний удар уже неслышный
            foreach (ShoreRing.Joint joint in drift.Ring.Joints)
            {
                if (joint.A != flight.Slot.Node && joint.B != flight.Slot.Node || !There(joint.A) || !There(joint.B)) continue;
                if (knocks == 1) Landed?.Invoke(joint);
                else Knocked?.Invoke(joint, Mathf.Pow(Keep, knocks - 1));
            }
        }

        private bool There(ShoreDrift.Node node) => node.Parent == null || held.TryGetValue(node, out Flight flight) && clock - flight.Since >= flight.Length;

        private bool Firm(ShoreDrift.Node node) => node.Parent == null || held.TryGetValue(node, out Flight flight) && flight.Landed;

        /// <summary>Столбы, которые больше ни к чему не ведут, осыпаются в пустоту. Тот, на котором она стоит, ждёт.</summary>
        private void Crumble()
        {
            for (int i = loose.Count - 1; i >= 0; i--)
            {
                (ShoreBody body, ShoreDrift.Node node, float since) = loose[i];
                if (body == space.Current) loose[i] = (body, node, Mathf.Max(since, clock - 1f));
                else if (clock - since > 9f)
                {
                    loose.RemoveAt(i);
                    space.Bodies.Remove(body);
                    body.Home.gameObject.SetActive(false);
                }
            }
        }
    }
}
