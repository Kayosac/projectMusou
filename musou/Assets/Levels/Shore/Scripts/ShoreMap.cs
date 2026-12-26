using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Musou
{
    /// <summary>
    /// Прототип базальтового берега: на старте собирает карту из хранилища и ещё трёх островов, ставит героиню и отдаёт карту толпе.
    /// Когда вылазка кончилась, открывает базу (BaseScreen), а с неё начинается новая на новой карте. R — новая карта сразу, мимо базы, T — живое пространство или ровное, для сравнения. Число карты видно на экране, его же можно вписать в Seed.
    /// Форма кусков в ShorePieces, столбы в ShoreSlab, материалы и детали в ShoreKit. Раскладка ровного мира в ShoreLayout, живого в ShoreDrift.
    /// Дрейф и гравитация живого в ShoreSpace. Испытания, выход и экран в конце ведёт ShoreRun.
    /// </summary>
    [DefaultExecutionOrder(-500)] // карта должна стоять раньше, чем проснутся камера и толпа
    public sealed class ShoreMap : MonoBehaviour
    {
        [SerializeField, Tooltip("Число карты. Одно и то же число всегда даёт одну и ту же карту")] private int seed = 1;
        [SerializeField, Tooltip("Остров, над которым сейчас работаем: он есть на каждой карте, и вылазка начинается с него")] private ShoreIsle focus = ShoreIsle.Seabed;
        [SerializeField, Tooltip("Куски дрейфуют, стоят под углом друг к другу, и у каждого своя гравитация")] private bool living = true;
        [SerializeField, Tooltip("Как живёт пространство. Можно крутить прямо в игре")] private ShoreSpace.Feel feel = ShoreSpace.Feel.Default;
        [SerializeField, Tooltip("Толпа на соседних кусках. Можно крутить прямо в игре")] private ShoreHerds.Life life = ShoreHerds.Life.Default;
        [SerializeField, Range(0, 4), Tooltip("Сколько бродячих кусков ходит вокруг. Меняется с новой картой")] private int strays = 4;
        [SerializeField, Range(0f, 3f), Tooltip("Во сколько раз быстрее они ходят. 0 — стоят где застало")] private float cruise = 1f;
        [SerializeField, Tooltip("Время растаскивает мир, испытания стягивают")] private ShoreTide.Pace pace = ShoreTide.Pace.Default;
        [SerializeField, Tooltip("Как бьются друг об друга летучие куски. Можно крутить прямо в игре")] private ShoreClash.Feel clash = ShoreClash.Feel.Default;
        [SerializeField, Tooltip("Удержание, напор толпы и волна. Можно крутить прямо в игре")] private ShoreRun.Rules runRules = ShoreRun.Rules.Default;
        [SerializeField, Tooltip("Источники тока: откуда достаёт удар и какой от них разряд. Где стоят и сколько в них — в ShoreSources")] private RunSources.Rules sources = RunSources.Rules.Default;
        [SerializeField, Tooltip("Ступени орды по минутам. Можно крутить прямо в игре")] private RunHorde.Stage[] horde = RunHorde.Default;
        [SerializeField, Range(-70f, 0f), Tooltip("Насколько высоко можно задрать взгляд, градусы: соседние куски висят над головой")] private float lookUp = -42f;
        [SerializeField, Tooltip("Любой материал HDRP/Lit, от него делаются все остальные")] private Material source;
        [SerializeField] private EnemyCrowd crowd;
        [SerializeField, Tooltip("По одной на кусок: отсюда толпа узнаёт, где ей можно ходить")] private Transform[] marks = new Transform[0];
        [SerializeField] private Font font;

        /// <summary>Безопасное место у края: сюда выбрасывает упавшую.</summary>
        public struct Refuge
        {
            public Vector3 At;
            /// <summary>В сторону пустоты, по земле.</summary>
            public Vector3 Out;
            /// <summary>Кусок, которому принадлежит место. At и Out в списке записаны в его координатах.</summary>
            public Transform Home;
        }

        private readonly List<Refuge> refuges = new List<Refuge>();
        private readonly List<ShoreArena> arenas = new List<ShoreArena>();
        private readonly List<(ShorePiece piece, Transform home)> isles = new List<(ShorePiece, Transform)>(); // все острова карты
        private PlayerController player;
        private PlayerCamera eye;
        private PlayerVitals vitals;
        private bool over, departs; // вылазка кончилась, пора на базу; с базы пора на новую карту
        private bool ready;         // игра началась с базы: карта под ней уже собрана, и на ней ещё не играли
        private ShoreFall fall;
        private ShoreKit kit;
        private Transform root;
        private Bounds bounds;
        private ShoreQuake quake;
        private ShoreBoom boom;
        private readonly List<ShoreHull> hulls = new List<ShoreHull>(); // чью форму ещё не посчитали
        private float flow;

        /// <summary>Раскладка ровного мира. В живом её нет.</summary>
        public ShoreLayout Layout { get; private set; }
        /// <summary>Живое пространство. В ровном мире его нет.</summary>
        public ShoreSpace Space { get; private set; }
        public ShoreDrift Drift { get; private set; }
        public ShoreHerds Herds { get; private set; }
        /// <summary>Столкновения летучих кусков.</summary>
        public ShoreClash Clash { get; private set; }
        /// <summary>Рвёт и стягивает живое пространство.</summary>
        public ShoreTide Tide { get; private set; }
        /// <summary>Испытания, выход и итог вылазки.</summary>
        public ShoreRun Run { get; private set; }
        /// <summary>База между вылазками.</summary>
        public BaseScreen Base { get; private set; }
        public bool Living => living;
        public int Seed => seed;
        public Font Font => font;

        private void Awake()
        {
            player = FindFirstObjectByType<PlayerController>();
            eye = FindFirstObjectByType<PlayerCamera>();
            var reactions = FindFirstObjectByType<CameraReactions>();
            if (reactions != null) quake = reactions.gameObject.AddComponent<ShoreQuake>(); // раньше, чем камера соберёт список реакций
            if (player != null && player.TryGetComponent(out vitals)) vitals.Ended += OnEnded;
            if (player != null)
            {
                Run = gameObject.AddComponent<ShoreRun>();
                Run.Bind(this, player, crowd);
                Base = BaseScreen.Make(Run.Purse, player, () => departs = true);
            }
            Build();
        }

        private void Start()
        {
            WakeCrowd();
            // Рабочая плата уже есть — игра начинается с базы. Открываем её в первом кадре, когда проснулись и шкалы, и окна.
            ready = over = Base != null && !BaseStore.Off && Base.Store.CanBuild;
            if (!ready) StartRun();
        }

        /// <summary>Расставляет испытания. Звать, когда карта и толпа готовы.</summary>
        private void StartRun()
        {
            if (Run == null) return;
            Run.Settings = runRules;
            Run.Horde.Stages = horde;
            Run.Sources.Settings = sources;
            Base.Equip();
            Run.Open(arenas, living ? Drift.Start.Piece : Layout.Start.Piece, pace.trials, seed, isles, kit);
            Base.Close();
            if (fall != null) fall.enabled = true;
        }

        /// <summary>Толпа снимает карту с готовых кусков. Это самая долгая часть загрузки, поэтому время пишем в консоль.</summary>
        private void WakeCrowd()
        {
            if (crowd == null) return;
            float started = Time.realtimeSinceStartup;
            crowd.Begin();
            if (living)
            {
                Herds.Settings = life;
                Herds.Open(Space, crowd);
                crowd.Settle(Space.Current.Ground, -Space.Current.Surveyed);
            }
            Debug.Log($"[Shore] Толпа: карта проходимости за {(crowd.Field != null ? crowd.Field.BuildMilliseconds : 0f):0} мс, всё вместе {(Time.realtimeSinceStartup - started) * 1000f:0} мс");
        }

        private void Update()
        {
            if (over)
            {
                over = false;
                if (BaseStore.Off)
                {
                    Next();
                    if (TryGetComponent(out ShoreFall veil)) veil.Cover();
                }
                else GoHome();
            }
            if (Base != null && !BaseStore.Off) Base.Store.Tick(Time.unscaledDeltaTime); // прокачка идёт и на вылазке, и в паузе
            if (departs)
            {
                departs = false;
                if (ready) Depart();
                else Next();
            }
            if (Input.GetKeyDown(KeyCode.R)) Next();
            if (Input.GetKeyDown(KeyCode.T)) Toggle();
            if (Input.GetKeyDown(KeyCode.G) && Run != null) Run.Skip(); // для проб: ближайшее испытание сразу пройдено
            if (Input.GetKeyDown(KeyCode.F6) && Run != null) Run.Hurry(5f); // для проб: до следующей ступени орды пять секунд
            if (Input.GetKeyDown(KeyCode.F12) && Run != null) Run.Sources.Refill(); // для проб: все источники снова полные, тока ноль
            if (Run != null)
            {
                Run.Settings = runRules;
                Run.Sources.Settings = sources;
                Run.Horde.Stages = horde;
            }
            if (eye != null) eye.Skyward = living ? lookUp : 0f;
            if (living)
            {
                Space.Settings = feel;
                Space.Cruise = cruise;
                Tide.Settings = pace;
                Clash.Settings = clash;
                Herds.Settings = life;
            }
            flow = Mathf.Repeat(flow + Time.deltaTime * 0.55f, 1f);
            kit.Foam.SetTextureOffset("_BaseColorMap", new Vector2(0f, flow));
        }

        private void OnEnded() => over = true;

        /// <summary>Вылазка кончилась. Что несла и не вынесла, пропало, дальше база, а новая карта собирается уже с неё.</summary>
        private void GoHome()
        {
            Run.Close();
            if (TryGetComponent(out fall)) fall.enabled = false; // его туман рисуется поверх всего и на стоящем времени не рассеялся бы
            Base.Open();
        }

        /// <summary>Вылазка кончилась, на базу. Делается в начале следующего кадра.</summary>
        public void Again() => over = true;

        /// <summary>Встряхнуть кадр. 1 — как от толчка, когда мир расходится.</summary>
        public void Shake(float strength)
        {
            if (quake != null) quake.Jolt(strength);
        }

        /// <summary>Испытание пройдено: мир стягивается к хранилищу. Зовёт ShoreRun, когда испытание закончилось.</summary>
        public void PassTrial()
        {
            if (living) Tide.Pass();
        }

        private void OnDestroy()
        {
            if (vitals != null) vitals.Ended -= OnEnded;
            kit?.Dispose();
        }

        public void Next()
        {
            seed++;
            Rebuild();
        }

        public void Toggle()
        {
            living = !living;
            Rebuild();
        }

        /// <summary>С базы, открытой при запуске: карта уже стоит, собирать новую незачем.</summary>
        private void Depart()
        {
            ready = false;
            StartRun();
            if (eye != null) eye.Snap();
        }

        private void Rebuild()
        {
            ready = false;
            if (Run != null) Run.Close();
            if (vitals != null) vitals.Begin(); // раньше, чем уйдёт толпа: оборванный удар ещё может кого-то задеть
            crowd.End();
            if (Space != null) Space.Close();
            EnemyPieces.Clear();
            root.gameObject.SetActive(false); // Destroy сработает только в конце кадра, а физике старая карта мешает уже сейчас
            Destroy(root.gameObject);
            kit.Dispose();
            Build();
            WakeCrowd();
            StartRun();
            if (eye != null) eye.Snap();
        }

        private void Build()
        {
            float started = Time.realtimeSinceStartup;
            kit = new ShoreKit(source);
            refuges.Clear();
            arenas.Clear();
            isles.Clear();
            root = new GameObject("Берег " + seed).transform;
            root.SetParent(transform, false);
            if (living) BuildLiving();
            else BuildFlat();
            Debug.Log($"[Shore] Карта {seed}: {Describe()}. Собрана за {(Time.realtimeSinceStartup - started) * 1000f:0} мс");
        }

        // ───────── Живой мир ─────────

        private void BuildLiving()
        {
            Layout = null;
            Drift = new ShoreDrift(seed, focus);
            if (Space == null)
            {
                Space = GetComponent<ShoreSpace>();
                if (Space == null) Space = gameObject.AddComponent<ShoreSpace>();
            }
            if (Herds == null)
            {
                Herds = GetComponent<ShoreHerds>();
                if (Herds == null) Herds = gameObject.AddComponent<ShoreHerds>();
            }
            if (boom == null) boom = gameObject.AddComponent<ShoreBoom>();

            var body = player.GetComponent<CharacterController>();
            body.enabled = false; // чтобы карта толпы не приняла героиню за столб
            body.slopeLimit = 60f; // у сгиба земля на миг становится крутой
            var made = new Dictionary<ShoreDrift.Node, ShoreBody>();
            Tide = new ShoreTide(Drift, Space, made, seed) { Settings = pace };
            bounds = new Bounds(Vector3.zero, Vector3.zero);
            for (int i = 0; i < Drift.Nodes.Count; i++)
            {
                ShoreDrift.Node node = Drift.Nodes[i];
                ShoreBody piece = Settled(node.Piece, i);
                int own = seed * 37 + i;
                piece.Path = time => Tide.Where(node, time, own);
                made[node] = piece;
                Space.Bodies.Add(piece);
                if (node.Link == ShoreDrift.Link.Fold && node.Parent != null)
                {
                    ShoreCrease crease = ShoreCrease.Join(made[node.Parent], piece, node.Exit, node.Entry, node.Bend);
                    crease.Node = node;
                    Space.Creases.Add(crease);
                }
                var around = new Bounds(node.Rest.At, Vector3.one * (node.Piece.Half.magnitude * 2f));
                if (i == 0) bounds = around;
                else bounds.Encapsulate(around);
            }
            for (int i = 0; i < Mathf.Min(strays, Drift.Strays.Count); i++)
            {
                ShoreBody stray = Settled(Drift.Strays[i].Piece, Drift.Nodes.Count + i);
                stray.Orbit = Drift.Strays[i];
                stray.Reach = 20f;
                stray.Near = 6.5f;
                stray.Share = 0.17f;
                if (stray.Ground != null) stray.Ground.Most = 260;
                stray.Path = _ => Tide.Wander(stray);
                Tide.Add(stray);
                Space.Bodies.Add(stray);
            }
            foreach (ShoreDrift.Node node in Drift.Nodes)
                for (int i = 0; i < node.Leans.Count; i++) Stepping(node, i);

            Clash = new ShoreClash(bounds.center) { Settings = clash };
            foreach (ShoreBody each in Space.Bodies) Tie(each);
            Orbits();
            System.Threading.Tasks.Parallel.ForEach(hulls, hull => hull.Cook());
            hulls.Clear();
            Sea();
            if (quake != null)
            {
                quake.Tide = Tide;
                quake.Stock(kit, root);
            }
            Tide.Jolted += OnJolt;
            Tide.Landed += OnLanded;
            Tide.Knocked += OnKnocked;
            Tide.Closed += () => Clash.Closer = 0.62f;
            Clash.Struck += OnStruck;
            boom.Bind(Space, Herds, quake);
            Space.Settings = feel;
            Space.Tide = Tide;
            Space.Open(player, eye, crowd, Herds, made[Drift.Start]);
            Space.Clash = Clash;
            Clash.Scatter(new Random(seed * 13 + 7));
            body.enabled = true;
            ShoreDrift.Node first = Drift.Start, next = Drift.Nodes.Find(n => n.Parent == first);
            ShorePort ahead = first.Parent != null ? first.Entry : next.Exit;
            Vector2 look = first.Piece.Face ?? ahead.At;
            Land(new Vector3(first.Piece.Start.x, 0f, first.Piece.Start.y), new Vector3(look.x, 0f, look.y));
        }

        /// <summary>Мир разошёлся ещё немного: трясёт, с краёв сыплется.</summary>
        private void OnJolt()
        {
            Clash.Shove(Space.Bodies[0].Now.At, 11f, 520f);
            foreach (ShoreDrift.Node node in Drift.Nodes)
            {
                if (node.Parent == null || Tide.IsHeld(node)) continue;
                // Кусок отбрасывает от соседа, дальний край подкидывает.
                ShoreBody mine = Space.Bodies[Drift.Nodes.IndexOf(node)];
                Vector2 flat = ShoreLayout.Out(node.Entry.Side);
                Vector3 back = mine.Now.Turn * new Vector3(-flat.x, 0f, -flat.y), hinge = mine.Now.Turn * new Vector3(-flat.y, 0f, flat.x);
                mine.Lump.Kick(back * 2.6f, hinge * ((Tide.Jolts & 1) == 0 ? 0.075f : -0.075f));
            }
            if (quake == null) return;
            quake.Jolt(1f);
            foreach (ShoreDrift.Node node in Drift.Nodes)
            {
                if (node.Parent == null) continue;
                quake.Shed(Space.Bodies[Drift.Nodes.IndexOf(node.Parent)].Home, node.Exit, 9, 26f);
                quake.Shed(Space.Bodies[Drift.Nodes.IndexOf(node)].Home, node.Entry, 9, 26f);
            }
        }

        /// <summary>Кусок врезался в своё место.</summary>
        private void OnLanded(ShoreRing.Joint joint)
        {
            if (quake == null) return;
            quake.Jolt(2.2f);
            ShoreBody a = Space.Bodies[Drift.Nodes.IndexOf(joint.A)];
            Knock(joint, 1f);
            quake.Shed(a.Home, joint.Exit, 30, 34f);
            if (a != Space.Current && Space.Bodies[Drift.Nodes.IndexOf(joint.B)] != Space.Current) return;
            Vector2 flat = ShoreLayout.Out(joint.Exit.Side);
            var along = new Vector3(-flat.y, 0f, flat.x);
            for (int i = -4; i <= 4; i++) DustFx.Ring(a.Home.TransformPoint(new Vector3(joint.Exit.At.x, 0.2f, joint.Exit.At.y) + along * (i * 6f)), Vector3.zero, 1.6f);
        }

        /// <summary>Отскочил и стукнулся снова, уже слабее.</summary>
        private void OnKnocked(ShoreRing.Joint joint, float share)
        {
            if (quake != null) quake.Jolt(1.5f * share);
            Knock(joint, share);
        }

        /// <summary>Удар по всему стыку: пыль, осколки, толпу у края подбрасывает, обломки вокруг сносит.</summary>
        private void Knock(ShoreRing.Joint joint, float share)
        {
            ShoreBody a = Space.Bodies[Drift.Nodes.IndexOf(joint.A)];
            Vector2 flat = ShoreLayout.Out(joint.Exit.Side);
            var edge = new Vector3(joint.Exit.At.x, 0f, joint.Exit.At.y);
            Clash.Shove(a.Now.Point(edge), 16f * share, 260f);
            boom.Edge(a, edge, new Vector3(-flat.y, 0f, flat.x), new Vector3(flat.x, 0f, flat.y), 42f, share);
        }

        private void OnStruck(ShoreClash.Hit hit) => boom.Strike(hit);

        /// <summary>Чем кусок держится за своё место: от этого зависит, как он качнётся от удара.</summary>
        private void Tie(ShoreBody body)
        {
            ShoreLump lump = body.Lump;
            lump.Body = body;
            if (body.Orbit != null)
            {
                lump.Held = ShoreLump.Hold.Hung;
                lump.Pivot = new Vector3(0f, -8f, 0f);
                (lump.Spring, lump.Damp, lump.Most, lump.MostLean) = (0.6f, 0.4f, 42f, 32f);
            }
            else if (body.Piece == null)
            {
                lump.Held = ShoreLump.Hold.Hung;
                lump.Pivot = new Vector3(0f, -8f, 0f);
                (lump.Spring, lump.Damp, lump.Most, lump.MostLean) = (2.4f, 0.2f, 4.5f, 24f);
            }
            else if (body == Space.Bodies[0]) lump.Held = ShoreLump.Hold.Firm; // на хранилище держится всё остальное
            else
            {
                ShoreDrift.Node node = Drift.Nodes[Space.Bodies.IndexOf(body)];
                Vector2 flat = ShoreLayout.Out(node.Entry.Side);
                lump.Held = node.Link == ShoreDrift.Link.Fold ? ShoreLump.Hold.Hinged : ShoreLump.Hold.Hung;
                lump.Axis = new Vector3(-flat.y, 0f, flat.x);
                lump.Pivot = node.Link == ShoreDrift.Link.Arc ? new Vector3(0f, -8f, 0f) : new Vector3(node.Entry.At.x, 0f, node.Entry.At.y);
                (lump.Spring, lump.Damp, lump.Most, lump.MostLean) = node.Link == ShoreDrift.Link.Arc ? (1.3f, 0.16f, 6f, 7f) : (1.6f, 0.16f, 3f, 5f);
            }
            Clash.Add(lump);
        }

        private ShoreHull Hull(ShoreSlab slab, Func<int, int, float> roof, int coarse, int skin)
        {
            var hull = new ShoreHull(slab, roof, coarse, skin);
            hulls.Add(hull);
            return hull;
        }

        /// <summary>Что сейчас с миром, для подписи на экране.</summary>
        public string Fate()
        {
            if (!living) return "";
            string text = Tide.IsClosed ? "Мир сомкнулся вокруг хранилища" : $"Мир рвётся: {Tide.Jolts} из {pace.steps}";
            return $"{text}   Испытания: {Tide.Passed} из {pace.trials}" + (Tide.Passed < pace.trials ? "   G: пройти (проба)" : "");
        }

        /// <summary>Собирает кусок и снимает с него карту толпы, пока он стоит ровно и далеко от остальных.</summary>
        private ShoreBody Settled(ShorePiece piece, int number)
        {
            var spot = new ShoreLayout.Spot { Piece = piece, Center = new Vector3(number * 900f, 0f, 0f) };
            ShoreSlab slab = Place(spot);
            FindRefuges(spot, slab);
            FindArena(spot, slab);
            Vector2 half = piece.Half;
            var box = new Bounds(spot.Center + Vector3.up * 9f, new Vector3(half.x * 2f + 4f, 28f, half.y * 2f + 4f));
            var body = new ShoreBody
            {
                Name = piece.Name, Home = Home(spot), Piece = piece, Half = half, Surveyed = spot.Center, Reach = 26f, Near = 8f,
                Ground = crowd != null ? crowd.Survey(box, spot.World(piece.Start)) : null,
            };
            Rigid(body.Home);
            // Крыши и скалы тоже твёрдые: щупаем лучами сверху, пока кусок стоит ровно.
            Transform home = body.Home;
            float Roof(int x, int z) => Physics.Raycast(home.TransformPoint(slab.Center(x, z) + Vector3.up * 40f), Vector3.down, out RaycastHit hit, 44f, 1, QueryTriggerInteraction.Ignore) ? 40f - hit.distance + slab.Height(x, z) : slab.Height(x, z);
            bool small = piece is ShoreStray;
            body.Lump = new ShoreLump(Hull(slab, Roof, small ? 1 : 2, small ? 110 : 0));
            return body;
        }

        /// <summary>Кто из бродячих сейчас стоит у края и у чьего.</summary>
        public string Moored()
        {
            if (!living) return "";
            var text = new System.Text.StringBuilder();
            foreach (ShoreBody body in Space.Bodies)
            {
                if (body.Orbit == null || body.Orbit.IsGone) continue;
                ShoreOrbit.Stop stop = body.Orbit.Last(Space.Voyage, out _, out float since, out _);
                if (since < ShoreOrbit.Stay) text.Append(text.Length > 0 ? ",   " : "Причалили:   ").Append(body.Name).Append(" → ").Append(stop.At.Piece.Name);
            }
            return text.ToString();
        }

        private Transform Home(ShoreLayout.Spot spot) => root.GetChild(root.childCount - 1);

        private static void Rigid(Transform home)
        {
            var body = home.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
        }

        /// <summary>Висящий столб дуги. Где ему быть, решает ShoreTide.</summary>
        private void Stepping(ShoreDrift.Node node, int i)
        {
            Transform home = Loose("Висящий столб", new Vector3(-900f - i * 40f, 0f, 0f), Quaternion.identity);
            ShoreSlab slab = StoneSlab(seed * 17 + i);
            Pour(slab, home, true);
            Rigid(home);
            int own = seed * 53 + i;
            var stone = new ShoreBody { Name = "Столб " + (i + 1), Home = home, Half = new Vector2(3f, 3f), Reach = 10f, Near = 6.5f, Arc = node, Lump = new ShoreLump(Hull(slab, null, 1, 30)) };
            stone.Path = time => Tide.Stone(node, i, stone) * ShoreDrift.Sway(time * 1.6f, own, 0.5f, new Vector3(5f, 3f, 5f), Vector3.zero);
            Space.Bodies.Add(stone);
        }

        /// <summary>Обломки летают вокруг кусков и бьются обо всё, что встретят. До них не добраться.</summary>
        private void Orbits()
        {
            var random = new Random(seed * 13);
            float Between(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            float reach = Mathf.Max(bounds.extents.x, bounds.extents.z);
            for (int i = 0; i < 26; i++)
            {
                int own = seed * 29 + i, size = random.Next(4, i < 6 ? 17 : 10);
                Transform home = Loose("Обломок", Vector3.zero, Quaternion.identity);
                ShoreSlab slab = ShardSlab(own, size);
                Pour(slab, home, false);
                if (random.NextDouble() < 0.35) kit.Car(new Vector3(0f, 3f, 0f), Between(0f, 360f), i);
                var lump = new ShoreLump(Hull(slab, null, 1, 30 + size * 3)) { Held = ShoreLump.Hold.Free, Orbit = Between(0.5f, 1.05f) * reach, Cruise = Between(8f, 19f) };
                Clash.Add(lump);
                Space.Scenery.Add((home, _ => lump.Now));
            }
        }

        // ───────── Ровный мир ─────────

        private void BuildFlat()
        {
            Drift = null;
            Layout = new ShoreLayout(seed, focus);
            bool any = false;
            for (int i = 0; i < Layout.Spots.Count; i++)
            {
                ShoreLayout.Spot spot = Layout.Spots[i];
                ShoreSlab slab = Place(spot);
                FindRefuges(spot, slab);
                FindArena(spot, slab);
                Vector2 half = spot.WorldHalf;
                var box = new Bounds(spot.Center + Vector3.up * 9f, new Vector3(half.x * 2f + 4f, 28f, half.y * 2f + 4f));
                if (any) bounds.Encapsulate(box);
                else bounds = box;
                any = true;
                if (i < marks.Length) marks[i].position = spot.World(spot.Piece.Start, 0.5f);
            }
            foreach (ShoreLayout.Bridge bridge in Layout.Bridges) Join(bridge);
            Shards();
            Sea();
            Physics.SyncTransforms();
            if (crowd != null) crowd.Area = bounds;
            Land(Layout.Start.World(Layout.Start.Piece.Start), Layout.Bridges[0].From);
        }

        public string Describe()
        {
            if (living)
            {
                var chain = new System.Text.StringBuilder(Drift.Nodes[0].Piece.Name);
                for (int i = 1; i < Drift.Nodes.Count; i++)
                    chain.Append(Drift.Nodes[i].Link == ShoreDrift.Link.Fold ? " + сгиб: " : Drift.Nodes[i].Link == ShoreDrift.Link.Wall ? " + стена: " : " + дуга: ").Append(Drift.Nodes[i].Piece.Name);
                return chain.ToString();
            }
            var text = new System.Text.StringBuilder(Layout.Spots[0].Piece.Name);
            for (int i = 1; i < Layout.Spots.Count; i++)
            {
                ShoreLink link = Layout.Bridges[i - 1].Link;
                text.Append(link == ShoreLink.Splice ? " + склейка: " : link == ShoreLink.Stones ? " + столбы: " : " + трубы: ").Append(Layout.Spots[i].Piece.Name);
            }
            return text.ToString();
        }

        private ShoreSlab Place(ShoreLayout.Spot spot)
        {
            var home = new GameObject(spot.Piece.Name).transform;
            home.SetParent(root, false);
            home.SetPositionAndRotation(spot.Center, spot.Rotation);
            kit.Parent = home;
            ShoreSlab slab = spot.Piece.Build();
            Pour(slab, home, true);
            spot.Piece.Dress(kit);
            isles.Add((spot.Piece, home));
            return slab;
        }

        private void Pour(ShoreSlab slab, Transform home, bool solid) => kit.Pour(slab, home, solid);

        /// <summary>Перекидывает между кусками столбы или трубы.</summary>
        private void Join(ShoreLayout.Bridge bridge)
        {
            var aside = new Vector3(bridge.Way.z, 0f, -bridge.Way.x);
            if (bridge.Link == ShoreLink.Stones)
            {
                int number = 0;
                foreach (Vector3 at in ShoreLayout.Stones(bridge, seed))
                {
                    Transform stone = Loose("Висящий столб", at, Quaternion.LookRotation(bridge.Way));
                    Pour(StoneSlab(seed * 17 + number++), stone, true);
                }
            }
            else if (bridge.Link == ShoreLink.Pipes)
            {
                kit.Parent = root;
                const float apothem = 2f, above = 1.3f; // выше шага толпы: сама она на трубу не взойдёт
                for (int i = -1; i <= 1; i += 2)
                {
                    Vector3 shift = aside * (i * 3.1f) + Vector3.up * (above - apothem);
                    kit.Prism("Труба", bridge.From - bridge.Way * 9f + shift, bridge.To + bridge.Way * 9f + shift, apothem, kit.Metal, true);
                }
                for (float along = 4f; along < bridge.Gap; along += 10f)
                    kit.Beam("Стяжка", Vector3.Lerp(bridge.From, bridge.To, along / bridge.Gap) + aside * -3.1f + Vector3.up * (above - apothem),
                        Vector3.Lerp(bridge.From, bridge.To, along / bridge.Gap) + aside * 3.1f + Vector3.up * (above - apothem), 0.5f, kit.Dark);
            }
        }

        /// <summary>Два на два столба, рядом ещё пара пониже: стоять можно и на них.</summary>
        private static ShoreSlab StoneSlab(int own) => new ShoreSlab(4, 4, (x, z) =>
        {
            if (x > 0 && x < 3 && z > 0 && z < 3) return 0.1f * ShoreNoise.Hash(x, z, own);
            bool corner = (x == 0 || x == 3) && (z == 0 || z == 3);
            return !corner && ShoreNoise.Hash(x, z, own + 9) > 0.78f ? -0.9f - 2f * ShoreNoise.Hash(x, z, own + 3) : ShoreSlab.Void;
        }, own, 26f);

        private static ShoreSlab ShardSlab(int own, int size) => new ShoreSlab(size, size, (x, z) =>
        {
            float off = new Vector2(x - size * 0.5f + 0.5f, z - size * 0.5f + 0.5f).magnitude / (size * 0.5f);
            return off > 0.65f + 0.4f * ShoreNoise.Hash(x, z, own) ? ShoreSlab.Void : 3f * ShoreNoise.Soft(x / 2.5f, z / 2.5f, own);
        }, own, 30f);

        private Transform Loose(string name, Vector3 at, Quaternion rotation)
        {
            Transform thing = new GameObject(name).transform;
            thing.SetParent(root, false);
            thing.SetPositionAndRotation(at, rotation);
            return thing;
        }

        /// <summary>Обломки в пустоте вокруг: просто вид, до них не добраться.</summary>
        private void Shards()
        {
            var random = new Random(seed * 13);
            float reach = Mathf.Max(bounds.extents.x, bounds.extents.z);
            for (int i = 0, made = 0; i < 90 && made < 18; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f, far = Mathf.Lerp(0.25f, 1.25f, (float)random.NextDouble()) * reach;
                var at = new Vector3(bounds.center.x + Mathf.Cos(angle) * far, 0f, bounds.center.z + Mathf.Sin(angle) * far);
                bool above = random.NextDouble() < 0.4;
                at.y = above ? Mathf.Lerp(46f, 95f, (float)random.NextDouble()) : Mathf.Lerp(-46f, 14f, (float)random.NextDouble());
                bool free = above;
                if (!above)
                {
                    free = true;
                    foreach (ShoreLayout.Spot spot in Layout.Spots)
                    {
                        Vector2 half = spot.WorldHalf;
                        if (Mathf.Abs(at.x - spot.Center.x) < half.x + 24f && Mathf.Abs(at.z - spot.Center.z) < half.y + 24f) free = false;
                    }
                    foreach (ShoreLayout.Bridge bridge in Layout.Bridges)
                        if (Vector3.Distance(new Vector3(at.x, 0f, at.z), Vector3.Scale(Vector3.Lerp(bridge.From, bridge.To, 0.5f), new Vector3(1f, 0f, 1f))) < 60f) free = false;
                }
                if (!free) continue;
                int own = seed * 29 + i, size = random.Next(5, 13);
                var tilt = Quaternion.Euler(Mathf.Lerp(-28f, 28f, (float)random.NextDouble()), (float)random.NextDouble() * 360f, Mathf.Lerp(-28f, 28f, (float)random.NextDouble()));
                Pour(ShardSlab(own, size), Loose("Обломок", at, tilt), false);
                made++;
            }
        }

        /// <summary>Море вокруг стекает в разрыв, посреди которого висят куски.</summary>
        private void Sea()
        {
            const int sides = 160;
            const float deep = 170f, level = -9f, lip = 7f;
            var water = new ShoreMesh();
            var falls = new ShoreMesh();
            Vector3 middle = new Vector3(bounds.center.x, level, bounds.center.z);
            Vector3 Edge(int i, float shift)
            {
                float angle = i % sides * Mathf.PI * 2f / sides;
                // Замкнутая рваная линия: шум берём по кругу.
                float rag = ShoreNoise.Soft(20f + Mathf.Cos(angle) * 4f, 20f + Mathf.Sin(angle) * 4f, seed + 80) * 90f + ShoreNoise.Soft(60f + Mathf.Cos(angle) * 15f, 60f + Mathf.Sin(angle) * 15f, seed + 81) * 22f;
                return middle + new Vector3(Mathf.Cos(angle) * (bounds.extents.x + 95f + rag + shift), 0f, Mathf.Sin(angle) * (bounds.extents.z + 95f + rag + shift));
            }
            float around = 0f;
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = Edge(i, 0f), b = Edge(i + 1, 0f), farA = Edge(i, 2400f), farB = Edge(i + 1, 2400f);
                water.Quad(a, b, farB, farA, 0.5f, 0.5f, 0.5f);
                float u = around / 22f, next = (around + Vector3.Distance(a, b)) / 22f;
                around += Vector3.Distance(a, b);
                Vector3 lipA = Edge(i, -lip) + Vector3.down * 9f, lipB = Edge(i + 1, -lip) + Vector3.down * 9f;
                Vector3 lowA = Edge(i, -lip - 12f) + Vector3.down * deep, lowB = Edge(i + 1, -lip - 12f) + Vector3.down * deep;
                falls.Quad(lipA, lipB, b, a, new Vector2(u, -0.5f), new Vector2(next, -0.5f), new Vector2(next, 0f), new Vector2(u, 0f));
                falls.Quad(lowA, lowB, lipB, lipA, new Vector2(u, -deep / 24f), new Vector2(next, -deep / 24f), new Vector2(next, -0.5f), new Vector2(u, -0.5f));
            }
            kit.Parent = Loose("Море вокруг", Vector3.zero, Quaternion.identity);
            kit.Shape("Море", water, kit.Water, false);
            kit.Shape("Море стекает в разрыв", falls, kit.Foam, false);
            if (!living) return;
            // Горизонт медленно плывёт и кренится: видно, что качаются не только куски.
            Transform home = kit.Parent;
            Vector3 around_ = bounds.center;
            Space.Scenery.Add((home, time =>
            {
                Quaternion turn = Quaternion.Euler(10f * Mathf.Sin(time * 0.045f), time * 0.8f, 9f * Mathf.Sin(time * 0.037f + 1f));
                return new ShorePose(around_ - turn * around_, turn);
            }));
        }

        // ───────── Героиня ─────────

        /// <summary>Ставит её на первый кусок лицом к дороге дальше.</summary>
        private void Land(Vector3 at, Vector3 ahead)
        {
            if (player == null) return;
            Vector3 to = ahead - at;
            if (Physics.Raycast(at + Vector3.up * 8f, Vector3.down, out RaycastHit hit, 30f, 1, QueryTriggerInteraction.Ignore)) at = hit.point;
            to.y = 0f;
            Move(at + Vector3.up * 0.05f, Quaternion.LookRotation(to));
        }

        public void Move(Vector3 to, Quaternion facing)
        {
            var body = player.GetComponent<CharacterController>();
            body.enabled = false; // иначе он вернёт её обратно
            player.transform.SetPositionAndRotation(to, facing);
            body.enabled = true;
        }

        /// <summary>Места в нескольких метрах от края, где вокруг ровно и пусто.</summary>
        private void FindRefuges(ShoreLayout.Spot spot, ShoreSlab slab)
        {
            Physics.SyncTransforms();
            Transform home = Home(spot);
            for (int z = 0; z < slab.Depth; z += 2)
                for (int x = 0; x < slab.Width; x += 2)
                {
                    if (!Even(slab, x, z)) continue;
                    Vector2 toVoid = Vector2.zero;
                    for (int dz = -4; dz <= 4; dz++)
                        for (int dx = -4; dx <= 4; dx++)
                            if (!slab.Solid(x + dx, z + dz)) toVoid += new Vector2(dx, dz).normalized;
                    if (toVoid.magnitude < 6f) continue; // край далеко
                    Vector3 local = slab.Center(x, z), at = home.TransformPoint(local);
                    if (Physics.CheckSphere(at + Vector3.up * 1.6f, 1.3f, 1, QueryTriggerInteraction.Ignore)) continue; // занято машиной или стеной
                    refuges.Add(new Refuge { At = local, Out = new Vector3(toVoid.x, 0f, toVoid.y).normalized, Home = home });
                }
        }

        /// <summary>Место под испытание. На бродячих кусках испытаний нет: круг там не поместится.</summary>
        private void FindArena(ShoreLayout.Spot spot, ShoreSlab slab)
        {
            if (!(spot.Piece is ShoreStray)) arenas.Add(ShoreArena.Find(spot.Piece, slab, Home(spot), runRules.radius, seed));
        }

        private static bool Even(ShoreSlab slab, int x, int z)
        {
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (!slab.Solid(x + dx, z + dz) || Mathf.Abs(slab.Height(x + dx, z + dz)) > 0.35f) return false;
            return true;
        }

        /// <summary>Ближайшее место, куда можно выбросить упавшую. Место и направление сразу в сцене.</summary>
        public Refuge NearestRefuge(Vector3 from)
        {
            Refuge best = refuges[0];
            float closest = float.MaxValue;
            foreach (Refuge refuge in refuges)
            {
                Vector3 at = refuge.Home.TransformPoint(refuge.At);
                // В ровном мире важна только дорога по земле, в живом соседний кусок может быть и над головой.
                float far = living ? (at - from).sqrMagnitude : new Vector2(at.x - from.x, at.z - from.z).sqrMagnitude;
                if (far >= closest) continue;
                closest = far;
                best = refuge;
            }
            return InScene(best);
        }

        /// <summary>То же место в координатах сцены. После поворота мира спросить заново.</summary>
        public static Refuge InScene(Refuge refuge)
        {
            refuge.At = refuge.Home.TransformPoint(refuge.At);
            refuge.Out = refuge.Home.TransformDirection(refuge.Out);
            return refuge;
        }
    }
}
