using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace Musou
{
    /// <summary>
    /// Толпа базовых врагов: вылезают из земли и стен и всей массой идут за игроком.
    /// Ни у кого из них нет ни коллайдера, ни своего скрипта, вся толпа считается разом в фоновых потоках.
    /// Как они себя ведут, написано в CrowdSteerJob, откуда вылезают — в EnemyCrowdNests, как находят дорогу — в EnemyCrowdField,
    /// как рисуются — в EnemyCrowdView.
    /// </summary>
    [DefaultExecutionOrder(1000)] // шаг после игрока, картинка после камеры
    public sealed class EnemyCrowd : MonoBehaviour
    {
        private const float PathEvery = 0.1f, BodyHeight = 1.7f;

        /// <summary>Местность одного куска: где по нему ходят и откуда вылезают. Снимается один раз, потом только переезжает вместе с куском.</summary>
        public sealed class Ground
        {
            internal EnemyCrowdField Field;
            internal EnemyCrowdNests Nests;
            internal Bounds Place;
            internal Vector3 At;
            /// <summary>Больше стольких здесь не поместится. 0 — сколько угодно.</summary>
            public int Most;
            /// <summary>Кто живёт здесь, пока толпа на другом куске. Пусто, если кусок не заселяли.</summary>
            public EnemyCrowdHerd Herd { get; internal set; }
        }

        /// <summary>
        /// Враги, которых ведёт не толпа, а уровень: живут на соседних кусках, летят. Бой о них не знает и спрашивает толпу,
        /// а она передаёт вопрос дальше.
        /// </summary>
        public interface IBeyond
        {
            /// <summary>Сейчас по этому отрезку ударят: кто рядом, пусть станет настоящим (Dive). Отрезок на высоте стоп.</summary>
            void Wake(Vector3 from, Vector3 to, float radius);
            /// <summary>Сейчас сюда прилетит прицельная пуля: кто на линии, пусть станет настоящим.</summary>
            void Wake(Vector3 from, Vector3 way, float reach, float wide);
            /// <summary>То же, что Sight у толпы.</summary>
            bool Sight(Vector3 from, Vector3 way, float reach, float wide, out float distance);
        }

        private static readonly ProfilerMarker ReadTime = new ProfilerMarker("Musou.Crowd.Read"), BirthTime = new ProfilerMarker("Musou.Crowd.Birth"), PathTime = new ProfilerMarker("Musou.Crowd.Path"), WaitTime = new ProfilerMarker("Musou.Crowd.Wait");

        [Header("Сколько и откуда")]
        [SerializeField, Range(0, 8000), Tooltip("До скольких растёт толпа. Можно менять прямо во время игры")] private int count = 1000;
        [SerializeField, Tooltip("Дальние места появления. Пусто — все вылезают вокруг игрока")] private Transform[] spawnPoints = new Transform[0];
        [SerializeField] private CrowdBirth birth = CrowdBirth.Default;
        [SerializeField, Tooltip("Враги, расставленные в сцене руками, тоже оживают и вливаются в толпу")] private bool wakePlaced = true;
        [SerializeField, Tooltip("На место погибших вылезают новые, и толпа не кончается")] private bool refill = true;

        [Header("Характер")]
        [SerializeField] private CrowdNature nature = CrowdNature.Default;

        [Header("Картинка")]
        [SerializeField] private CrowdLook look = CrowdLook.Default;
        [SerializeField, Tooltip("Кто живёт на этом уровне. Пусто — тестовый набор, Resources/EnemyGuises")] private EnemyGuises guises;
        [SerializeField, Tooltip("Общий префаб: от него берутся здоровье и аниматор. Как враги выглядят, решает набор")] private GameObject enemyPrefab;
        [SerializeField] private EnemyCrowdBake bake;
        [SerializeField, Tooltip("Под какую скорость сделан клип Run, м/с")] private float runClipSpeed = 2.05f;

        [Header("Местность")]
        [SerializeField, Tooltip("Где толпа может ходить. Нулевой размер — посчитать по коллайдерам вокруг игрока")] private Bounds area;
        [SerializeField] private LayerMask ground = 1;
        [SerializeField, Tooltip("Клетка карты, м")] private float cell = 0.5f;
        [SerializeField, Tooltip("На такую ступеньку просто шагают, м")] private float stepHeight = 0.55f;
        [SerializeField, Tooltip("С такой высоты спрыгивают, если так ближе, м")] private float maxDrop = 5f;
        [SerializeField, Tooltip("Уровень из кусков над пустотой. Когда игрок перебрался на другой кусок, оставшиеся тупо идут к нему, валятся с края и вылезают уже рядом с ним")] private bool abyss;
        [SerializeField, Tooltip("Насколько толпа избегает заторов и ищет обход. Одна клетка пути это 10")] private int crowdCost = 4;

        private readonly List<Ground> grounds = new List<Ground>();
        private readonly List<int> fallen = new List<int>();
        private readonly List<float2> justBorn = new List<float2>();
        private EnemyGuises spare;
        private PlayerController player;
        private Ground here;
        private EnemyCrowdField field;
        private EnemyCrowdView view;
        private EnemyCrowdNests nests;
        private System.Func<float2, bool> isFree;
        private NativeArray<CrowdAgent> agents, next;
        private NativeArray<CrowdNeighbour> neighbours;
        private NativeArray<int> sortStarts;
        private NativeArray<float> runToIdle, idleToRun;
        private NativeArray<EnemyCrowdBake.Birth> births;
        private JobHandle step;
        private float2 sortMin;
        private int2 sortSize;
        private bool stepping;
        private int frame, nextId;
        private int crest; // до скольких толпа доросла под напором
        private float time, sincePath, birthDue;
        private byte health = 1;

        /// <summary>Сколько врагов в толпе сейчас.</summary>
        public int Count { get; private set; }
        public EnemyCrowdField Field => field;
        /// <summary>Где толпа может ходить. Задавать до Begin: уровень, который собирается на ходу, знает это сам.</summary>
        public Bounds Area
        {
            get => area;
            set => area = value;
        }
        public EnemyCrowdView View => view;
        public EnemyCrowdNests Nests => nests;
        public EnemyCrowdBake Bake => bake;
        /// <summary>Набор врагов этого уровня.</summary>
        public EnemyGuises Guises => guises != null ? guises : spare != null ? spare : spare = EnemyGuises.Spare;
        /// <summary>Рисовальщик для врагов, которых ведёт не сама толпа.</summary>
        public CrowdBatch Batch() => Guises.Batch(bake.Frames, gameObject.layer);
        /// <summary>На каком куске толпа сейчас. Пусто, если уровень не из кусков или она ни на каком.</summary>
        public Ground Here => here;
        /// <summary>Столько мест толпа бережёт для тех, кто придёт с других кусков. Остальные вылезают из земли.</summary>
        public int Spare { get; set; }
        public IBeyond Beyond { get; set; }
        public CrowdLook Look => look;
        internal CrowdNature Nature => nature.Hurried(Haste);
        internal int CrowdCost => crowdCost;
        internal float RunClipSpeed => runClipSpeed;
        internal NativeArray<float> RunToIdle => runToIdle;
        internal NativeArray<float> IdleToRun => idleToRun;
        internal NativeArray<EnemyCrowdBake.Birth> Births => births;
        /// <summary>Сколько миллисекунд главный поток ждал шага толпы в прошлом кадре.</summary>
        public float WaitMilliseconds { get; private set; }

        /// <summary>Желаемый размер толпы: лишние исчезнут, недостающие вылезут.</summary>
        public int Target
        {
            get => count;
            set
            {
                count = math.clamp(value, 0, 8000);
                crest = 0;
            }
        }

        /// <summary>Напор: во сколько раз толпа гуще обычного и быстрее лезет. Спал — лишние не исчезают, просто новые не вылезут, пока не убавится. Ставит уровень.</summary>
        public float Press { get; set; } = 1f;
        /// <summary>Во сколько раз чаще вылезают новые. 0 — передышка, никто не лезет.</summary>
        public float Flow { get; set; } = 1f;

        /// <summary>Во сколько раз враги быстрее обычного, вместе с теми, кто на соседних кусках. Ставит уровень.</summary>
        public float Haste { get; set; } = 1f;
        /// <summary>Обычная скорость, м/с: та, что в инспекторе.</summary>
        public float BaseSpeed => nature.speed;

        /// <summary>То же, но с поправкой на тесноту: на маленьком куске всем не поместиться.</summary>
        public int Room => RoomOn(here);
        public int RoomOn(Ground place)
        {
            int all = (int)(count * Press);
            return place != null && place.Most > 0 ? math.min(all, place.Most) : all;
        }

        /// <summary>Враг по номеру. Номера держатся до ближайшего RemoveAt.</summary>
        public CrowdAgent this[int index]
        {
            get
            {
                FinishStep();
                return agents[index];
            }
        }

        private void Start() => Begin();

        private void Update()
        {
            if (field == null)
            {
                if (Count > 0) Drift();
                return;
            }
            EnemyFrames.Rate = look.poseRate;
            crest = math.max(Room, math.min(crest, Count));
            while (Count > crest) Drop(Count - 1);
            BeginStep(math.min(Time.deltaTime, 0.05f) * WorldTime.Pace);
        }

        private void LateUpdate()
        {
            if (field == null && Count == 0)
            {
                view?.Hide();
                return;
            }
            FinishStep();
            Draw(Camera.main, WorldTime.DeltaTime);
        }

        private void OnDisable() => view?.Hide();
        private void OnDestroy() => End();

        /// <summary>Снимает карту и выпускает толпу.</summary>
        public void Begin()
        {
            if (view != null) return;
            player = FindFirstObjectByType<PlayerController>();
            if (player == null || bake == null || !bake.IsReady || Guises == null || !Guises.IsReady || enemyPrefab == null)
            {
                Debug.LogWarning(player == null ? "[Crowd] В сцене нет игрока, толпе некого преследовать"
                    : "[Crowd] Толпа не запечена: меню Musou → Enemy → Запечь толпу", this);
                enabled = false;
                return;
            }

            isFree = IsFree;
            if (grounds.Count == 0)
            {
                Bounds place = area.size.x > 1f ? area : MeasureArea(player.transform.position);
                var body = player.GetComponent<CharacterController>();
                // Игрок стоит на том же слое, что и земля. Чтобы карта не приняла его за столб, на миг убираем его из физики.
                bool solid = body != null && body.enabled;
                if (solid) body.enabled = false;
                field = new EnemyCrowdField(place, cell, stepHeight, maxDrop, nature.radius * 0.9f, BodyHeight, ground);
                foreach (Transform point in spawnPoints)
                    if (point != null) field.MarkReachable(field.NearestStand(point.position, 4f, false));
                field.MarkReachable(field.NearestStand(player.transform.position, 4f, false));
                nests = new EnemyCrowdNests(field, ground);
                if (solid) body.enabled = true;
                Spread(place);
            }

            var fighter = enemyPrefab.GetComponent<EnemyBody>();
            if (fighter != null) health = (byte)math.clamp(fighter.MaxHealth, 1, 255);
            view = new EnemyCrowdView(bake, Guises, transform, runClipSpeed);
            runToIdle = new NativeArray<float>(bake.runToIdle, Allocator.Persistent);
            idleToRun = new NativeArray<float>(bake.idleToRun, Allocator.Persistent);
            births = new NativeArray<EnemyCrowdBake.Birth>(bake.births, Allocator.Persistent);
            Reserve(math.max(count, 256));
            if (wakePlaced && field != null && Application.isPlaying) WakePlaced();
            if (Application.isPlaying) view.Warm(look); // только после WakePlaced, иначе он примет запас за расставленных врагов
            if (field != null) field.Refresh(player.transform.position, agents, Count, crowdCost);
        }

        /// <summary>Раскладка соседей по клеткам считается под нынешнюю местность.</summary>
        private void Spread(Bounds place)
        {
            sortMin = new float2(place.min.x, place.min.z);
            sortSize = math.max(1, (int2)math.ceil(new float2(place.size.x, place.size.z) / CrowdSortJob.Cell));
            if (sortStarts.IsCreated) sortStarts.Dispose();
            sortStarts = new NativeArray<int>(sortSize.x * sortSize.y + 1, Allocator.Persistent);
        }

        /// <summary>
        /// Снимает карту одного куска заранее, пока он стоит ровно. Звать до Begin: тогда толпа не снимает карту сама,
        /// а ждёт, на какой кусок её поставят через Settle. Игрока на это время убрать из физики.
        /// </summary>
        /// <param name="from">Место, откуда можно обойти весь кусок.</param>
        public Ground Survey(Bounds place, Vector3 from)
        {
            var survey = new Ground { Place = place, Field = new EnemyCrowdField(place, cell, stepHeight, maxDrop, nature.radius * 0.9f, BodyHeight, ground) };
            survey.Field.MarkReachable(survey.Field.NearestStand(from, 6f, false));
            survey.Nests = new EnemyCrowdNests(survey.Field, ground);
            grounds.Add(survey);
            return survey;
        }

        /// <summary>Заселяет кусок: пока толпа на другом, здесь живёт столько своих врагов. Звать после Begin.</summary>
        public void Populate(Ground place, int amount)
        {
            if (view != null && place.Herd == null) place.Herd = new EnemyCrowdHerd(this, place, amount);
        }

        /// <summary>
        /// Переводит толпу на другой кусок. Прежние враги остаются жить на своём, а живущие на новом становятся толпой.
        /// Если кусок не заселяли, на нём все просто исчезают. null — толпы пока нет.
        /// </summary>
        /// <param name="at">На сколько кусок сдвинут от того места, где его снимали. Повёрнут он быть не должен.</param>
        public void Settle(Ground next, Vector3 at)
        {
            FinishStep();
            // Пока толпы нет, в ней бывают только сбитые в полёте: они просто падают дальше.
            bool falling = here == null;
            if (here?.Herd != null)
                for (int i = 0; i < Count; i++)
                    if (agents[i].Held == 0 && field.Floor[agents[i].Node] > CrowdGrid.NoFloor) here.Herd.Add(agents[i]); // сорвавшиеся с края не в счёт
            while (Count > 0 && !falling) Drop(Count - 1);
            here = next;
            fallen.Clear();
            justBorn.Clear();
            birthDue = 0f;
            field = next?.Field;
            nests = next?.Nests;
            if (next == null) return;
            next.Herd?.Finish();
            Vector3 by = at - next.At;
            next.Field.Shift(by);
            next.Nests.Shift(by);
            next.Place.center += by;
            next.At = at;
            area = next.Place;
            Spread(area);
            sincePath = 0f;
            for (int i = 0; i < Count; i++)
            {
                CrowdAgent a = agents[i];
                a.Node = NodeAt(a.Pos);
                agents[i] = this.next[i] = a;
            }
            if (next.Herd != null) Recall(next.Herd, by);
            field.Refresh(player.transform.position, agents, Count, crowdCost);
        }

        /// <summary>Живущие на куске становятся толпой, каждый там, где стоит.</summary>
        private void Recall(EnemyCrowdHerd herd, float3 by)
        {
            int amount = math.min(herd.Count, Room - Count);
            Reserve(Count + amount);
            for (int i = 0; i < amount; i++)
            {
                CrowdAgent a = herd[i];
                a.Pos += by;
                a.Show();
                agents[Count] = next[Count] = a;
                Count++;
            }
            herd.Clear();
        }

        /// <summary>
        /// Летящий враг становится настоящим: с этого мига его можно сбить. Не сбили — приземлится и вольётся в толпу,
        /// поднимаясь клипом who.Birth с места who.Phase. false — свободных живых врагов сейчас нет.
        /// </summary>
        /// <param name="down">Ускорение вниз, м/с².</param>
        public bool Dive(CrowdAgent who, Vector3 at, Vector3 speed, float down)
        {
            if (view == null) return false;
            FinishStep();
            if (Count >= Room && !MakeRoom()) return false;
            who.Pos = at;
            who.Node = field != null ? NodeAt(at) : 0;
            who.Held = 2;
            who.Show();
            Reserve(Count + 1);
            agents[Count] = next[Count] = who;
            if (!view.Dive(agents, Count, speed, down, look)) return false;
            Count++;
            return true;
        }

        /// <summary>
        /// Забирает из толпы тех, кто стоит между from и to метрами от этого места и живого тела не имеет: дальше их ведёт уровень.
        /// Живых не трогает, они есть в EnemyBody.All.
        /// </summary>
        public void Lift(Vector3 middle, float from, float to, int most, List<CrowdAgent> into)
        {
            into.Clear();
            if (field == null || Count == 0) return;
            FinishStep();
            for (int i = Count - 1; i >= 0 && into.Count < most; i--)
            {
                CrowdAgent a = agents[i];
                if (a.Held != 0 || view.IsLive(i) || (a.Birth != 0 && a.Phase < 0.1f) || math.abs(a.Pos.y - middle.y) > 5f) continue;
                float far = math.distance(a.Pos.xz, new float2(middle.x, middle.z));
                if (far < from || far >= to) continue;
                into.Add(a);
                Drop(i);
            }
        }

        /// <summary>Любой узел под этим местом: летящему он нужен, только чтобы числиться в какой-то клетке.</summary>
        private int NodeAt(float3 at) => field.Grid.First(field.Grid.CellAt(at.xz));

        /// <summary>Толпа полна, а место нужно тому, кто на виду: уходит кто-нибудь из дальних.</summary>
        private bool MakeRoom()
        {
            int farthest = -1;
            float best = 25f * 25f;
            for (int i = 0; i < Count; i++)
            {
                float far = math.distancesq(agents[i].Pos, player.transform.position);
                if (agents[i].Held != 0 || far <= best) continue;
                best = far;
                farthest = i;
            }
            if (farthest < 0) return false;
            Drop(farthest);
            return true;
        }

        /// <summary>Героиня на висящем столбе, толпы вокруг неё нет, но сбитые в полёте ещё падают.</summary>
        private void Drift()
        {
            FinishStep();
            view.ReadBodies(agents, null, fallen);
            if (fallen.Count > 0) Bury();
        }

        /// <summary>Враг пришёл или свалился с другого куска. false — толпа полна или рядом с этим местом стоять негде.</summary>
        public bool Accept(CrowdAgent who, Vector3 at, float radius)
        {
            if (field == null || Count >= Room || !field.Place(ref who, at, radius)) return false;
            FinishStep();
            Reserve(Count + 1);
            agents[Count] = next[Count] = who;
            Count++;
            return true;
        }

        public void End()
        {
            FinishStep();
            view?.Dispose();
            if (grounds.Count == 0) field?.Dispose();
            foreach (Ground each in grounds)
            {
                each.Herd?.Dispose(); // раньше карты: его шаг её читает
                each.Field.Dispose();
            }
            grounds.Clear();
            here = null;
            view = null;
            field = null;
            nests = null;
            Count = 0;
            if (!agents.IsCreated) return;
            agents.Dispose();
            next.Dispose();
            neighbours.Dispose();
            if (sortStarts.IsCreated) sortStarts.Dispose();
            runToIdle.Dispose();
            idleToRun.Dispose();
            births.Dispose();
        }

        /// <summary>Запускает шаг толпы в фоне. Закончить его должен FinishStep в этом же кадре.</summary>
        public void BeginStep(float dt)
        {
            FinishStep();
            if (dt <= 0f) return;
            using (ReadTime.Auto()) view.ReadBodies(agents, field, fallen);
            if (abyss) FindLost();
            if (fallen.Count > 0) Bury();
            using (BirthTime.Auto()) GiveBirth(dt);
            time += dt;
            sincePath += dt;
            frame++;
            Vector3 feet = player.transform.position;
            if (sincePath >= PathEvery)
            {
                using (PathTime.Auto()) field.Refresh(feet, agents, Count, crowdCost);
                sincePath = 0f;
            }
            if (Count == 0) return;

            EnemyFrames.Clock(out float tickFrom, out float tickTo);
            JobHandle sort = new CrowdSortJob { Count = Count, Min = sortMin, Size = sortSize, Agents = agents, Starts = sortStarts, Neighbours = neighbours }.Schedule();
            step = new CrowdSteerJob
            {
                Grid = field.Grid, Nature = Nature, Haste = Haste, PlayerGoing = new float2(player.PlanarVelocity.x, player.PlanarVelocity.z), Abyss = abyss, Player = feet, DeltaTime = dt, Time = time, Frame = frame,
                SortMin = sortMin, SortSize = sortSize, RunLength = bake.runLength, IdleLength = bake.idleLength, RunClipSpeed = runClipSpeed,
                TickFrom = tickFrom, TickTo = tickTo, Smooth = EnemyFrames.Smooth,
                Floor = field.Floor, Links = field.Links, Cost = field.Cost, Starts = sortStarts, Neighbours = neighbours,
                RunToIdle = runToIdle, IdleToRun = idleToRun, Births = births, Agents = agents, Next = next,
            }.Schedule(Count, 64, sort);
            JobHandle.ScheduleBatchedJobs();
            stepping = true;
        }

        public void FinishStep()
        {
            if (!stepping) return;
            float started = Time.realtimeSinceStartup;
            using (WaitTime.Auto()) step.Complete();
            WaitMilliseconds = (Time.realtimeSinceStartup - started) * 1000f;
            stepping = false;
            (agents, next) = (next, agents);
        }

        public void Draw(Camera camera, float dt)
        {
            view.Draw(agents, Count, camera, player.transform.position, look, ground, dt);
        }

        /// <summary>
        /// Героиня сносит толпу телом: враги на отрезке пути оживают сразу, иначе на большой скорости
        /// она добежит до них раньше, чем очередь. После вызова они есть в EnemyBody.All.
        /// </summary>
        public void Wake(Vector3 from, Vector3 to, float radius)
        {
            Beyond?.Wake(from, to, radius);
            if (field == null || Count == 0) return;
            FinishStep();
            view.Wake(agents, Count, from, to, radius, look);
        }

        /// <summary>То же для прицельной пули: оживают только те, кого она задевает.</summary>
        public void Wake(Vector3 from, Vector3 way, float reach, float wide)
        {
            const float Piece = 9f;
            Beyond?.Wake(from, way, reach, wide);
            if (field == null || Count == 0) return;
            FinishStep();
            for (float at = 0f; at < reach; at += Piece)
            {
                // Высоту меряем от начала отрезка, а пуля может лететь в гору. Поэтому кусками, и ближние первыми.
                Vector3 a = from + way * at, b = from + way * Mathf.Min(at + Piece, reach);
                a.y = b.y = (a.y + b.y) * 0.5f - 0.9f;
                view.Wake(agents, Count, a, b, wide + 0.2f, look);
            }
        }

        /// <summary>Упирается ли взгляд в кого-нибудь из толпы. Для прицела: никого при этом не оживляет. distance — до ближайшего.</summary>
        public bool Sight(Vector3 from, Vector3 way, float reach, float wide, out float distance)
        {
            distance = reach;
            bool found = Beyond != null && Beyond.Sight(from, way, reach, wide, out distance);
            if (field == null || Count == 0) return found;
            FinishStep();
            for (int i = 0; i < Count; i++)
            {
                CrowdAgent a = agents[i];
                // Кем управляет удар, у того есть EnemyBody, его проверят там. Вылезающих тоже не трогаем.
                if (a.Held != 0 || a.Birth != 0 || !PlayerAim.Crosses(from, way, distance, a.Pos, 1f, wide, out float near)) continue;
                distance = near;
                found = true;
            }
            return found;
        }

        /// <summary>Свалившиеся в пустоту уходят так же, как погибшие.</summary>
        private void FindLost()
        {
            float bottom = area.min.y - 30f;
            for (int i = 0; i < Count; i++)
                if (agents[i].Held == 0 && agents[i].Pos.y < bottom && !fallen.Contains(i)) fallen.Add(i);
        }

        /// <summary>Погибшие уходят из толпы. Если их надо заменить, новых вылезет столько же.</summary>
        private void Bury()
        {
            fallen.Sort();
            for (int i = fallen.Count - 1; i >= 0; i--)
            {
                if (refill) Drop(fallen[i]);
                else RemoveAt(fallen[i]);
            }
            fallen.Clear();
        }

        /// <summary>Убирает врага насовсем. На его номер переезжает последний, поэтому список на удаление обходить с конца.</summary>
        public void RemoveAt(int index)
        {
            Drop(index);
            count = math.max(count - 1, 0);
        }

        private void Drop(int index)
        {
            FinishStep();
            int last = --Count;
            view.Removed(index, last);
            agents[index] = agents[last];
            next[index] = next[last];
        }

        /// <summary>Пока толпа не полная, из земли и стен лезут новые.</summary>
        private void GiveBirth(float dt)
        {
            justBorn.Clear();
            int most = Room - Spare;
            if (Count >= most)
            {
                birthDue = 0f;
                return;
            }
            birthDue = math.min(birthDue + birth.perSecond * Press * Flow * dt, 40f);
            var random = Random.CreateFromIndex((uint)(frame * 31 + nextId));
            Camera eye = Camera.main;
            Vector3 ahead = eye != null ? eye.transform.forward : player.transform.forward;
            while (birthDue >= 1f && Count < most)
            {
                birthDue -= 1f;
                if (!nests.Next(player.transform.position, ahead, spawnPoints, birth, isFree, ref random, out EnemyCrowdNests.Place place)) continue;
                // Из земли и из стены клипы свои, вариант выпадает случайно.
                int clip = place.Wall ? random.NextInt(bake.groundBirths, bake.births.Length) : random.NextInt(bake.groundBirths);
                CrowdAgent a = Born(place.Pos, place.Node, place.Yaw, ref random);
                a.Birth = (byte)(clip + 1);
                a.Phase = 0f;
                a.Show();
                Reserve(Count + 1);
                agents[Count] = next[Count] = a;
                Count++;
                justBorn.Add(place.Pos.xz);
            }
        }

        /// <summary>Свободно ли место. Соседей берёт из раскладки прошлого шага.</summary>
        private bool IsFree(float2 p)
        {
            const float room = 0.95f;
            foreach (float2 other in justBorn)
                if (math.distancesq(other, p) < room * room) return false;
            int2 centre = CrowdSortJob.CellAt(p, sortMin, sortSize), low = math.max(centre - 1, 0), high = math.min(centre + 1, sortSize - 1);
            for (int z = low.y; z <= high.y; z++)
                for (int i = sortStarts[z * sortSize.x + low.x], end = sortStarts[z * sortSize.x + high.x + 1]; i < end; i++)
                    if (math.distancesq(neighbours[i].Pos.xz, p) < room * room) return false;
            return true;
        }

        private void Add(float3 position, int node, float yaw, ref Random random)
        {
            agents[Count] = next[Count] = Born(position, node, yaw, ref random);
            Count++;
        }

        internal CrowdAgent Born(float3 position, int node, float yaw, ref Random random)
        {
            float seed = random.NextFloat();
            var a = new CrowdAgent
            {
                Pos = position, Yaw = yaw, Node = node, Id = nextId++, Seed = seed, Phase = random.NextFloat(),
                Mood = CrowdMood.Wait, Timer = random.NextFloat(0f, 1.2f), Health = health, Beat = random.NextFloat(),
            };
            a.Show();
            return a;
        }

        /// <summary>
        /// Расставленные руками враги становятся частью толпы. Те, кто крупнее обычного или стоит там,
        /// откуда не спуститься (капитан, стрелки на балконах), остаются на месте: это другие враги.
        /// </summary>
        private void WakePlaced()
        {
            RuntimeAnimatorController mine = enemyPrefab.GetComponentInChildren<Animator>().runtimeAnimatorController;
            var random = Random.CreateFromIndex(77);
            foreach (Animator animator in FindObjectsByType<Animator>(FindObjectsSortMode.None))
            {
                if (animator.runtimeAnimatorController != mine || animator.transform.parent == null) continue;
                Transform enemy = animator.transform.parent;
                if (!enemy.TryGetComponent(out EnemyBody _)) continue; // это заготовка под разрубленных, она с тем же аниматором
                if (Mathf.Abs(enemy.lossyScale.y - 1f) > 0.1f) continue;
                int node = field.NearestStand(enemy.position, 1f, true);
                if (node < 0 || Mathf.Abs(field.Floor[node] - enemy.position.y) > 0.8f) continue;
                Reserve(Count + 1);
                float2 p = field.Grid.Center(field.Grid.CellOf(node));
                Add(new float3(p.x, field.Floor[node], p.y), node, math.radians(enemy.eulerAngles.y), ref random);
                enemy.gameObject.SetActive(false);
            }
            count = math.max(count, Count);
        }

        private void Reserve(int amount)
        {
            if (agents.IsCreated && agents.Length >= amount) return;
            int capacity = math.max(256, math.ceilpow2(amount));
            Grow(ref agents, capacity);
            Grow(ref next, capacity);
            Grow(ref neighbours, capacity);
            view.Reserve(capacity);
        }

        internal static void Grow<T>(ref NativeArray<T> array, int capacity) where T : struct
        {
            var grown = new NativeArray<T>(capacity, Allocator.Persistent);
            if (array.IsCreated)
            {
                NativeArray<T>.Copy(array, grown, array.Length);
                array.Dispose();
            }
            array = grown;
        }

        /// <summary>Границы уровня вокруг игрока. Далёкие декорации и огромные плоскости не считаются.</summary>
        public static Bounds MeasureArea(Vector3 center)
        {
            var result = new Bounds(center, new Vector3(20f, 4f, 20f));
            foreach (Collider collider in FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                Bounds b = collider.bounds;
                if (collider.isTrigger || Mathf.Max(b.size.x, b.size.z) > 150f) continue;
                if (Vector3.Distance(b.center, center) < 130f) result.Encapsulate(b);
            }
            result.Expand(1f);
            return result;
        }

        private void OnDrawGizmosSelected()
        {
            if (area.size.x > 1f) Gizmos.DrawWireCube(area.center, area.size);
        }
    }
}
