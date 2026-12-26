using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Musou
{
    /// <summary>
    /// Вылазка целиком: собирает ток с островов и уходит через ворота хранилища, когда захочет. Диздок, разделы «Первый рабочий луп» и «Ток, выход и орда».
    /// Выход открыт с самого начала, испытания не обязательны. Вышла — ток её, погибла — потеряла всё, что несла.
    /// Толпа злеет ступенями (RunHorde). Ноль на таймере — это приход последней, смертельной; вылазка на нём не кончается.
    /// Сколько испытаний на карте, решает ShoreTide.Pace.trials: по этому же числу мир смыкается в кольцо.
    /// За пройденное здесь дают треть здоровья и модуль для базы (BaseLoot). Остальную награду (роботов, выбор усиления) вешать на событие Passed.
    /// У ворот хранилища лежит рабочая плата, пока её не забрали (BaseFind).
    /// Ставит его ShoreMap. Картинка в RunLights, значки в RunHud, экран в конце в RunEnd.
    /// </summary>
    [DefaultExecutionOrder(900)] // после героини и врагов, до шага толпы
    public sealed class ShoreRun : MonoBehaviour
    {
        [Serializable]
        public struct Rules
        {
            [Tooltip("Удержание: сколько убийств внутри круга заполняют первый. В плотной толпе она убивает 16–24 в секунду")] public int need;
            [Tooltip("На сколько больше нужно каждому следующему: к нему она приходит уже прокачанной")] public int needStep;
            [Tooltip("Радиус круга, м. Новый радиус ищет себе место только на новой карте")] public float radius;
            [Tooltip("За сколько секунд полный круг пустеет сам, если никого не убивать")] public float empties;
            [Tooltip("Считать и снесённых телом на «Пуле»")] public bool countsRam;
            [Tooltip("Во сколько раз гуще толпа: на трёх четвертях круга и у самого конца")] public Vector2 press;
            [Tooltip("Волна в конце испытания: докуда достаёт, м")] public float wave;
            [Tooltip("Сколько секунд после волны никто новый не лезет")] public float lull;

            public static Rules Default => new Rules { need = 700, needStep = 300, radius = 15f, empties = 180f, countsRam = true, press = new Vector2(1.4f, 2f), wave = 34f, lull = 2.5f };
        }

        private const float WaveFrom = 14f, WaveTo = 46f; // с какой скоростью расходится: в начале и в конце, м/с
        private const float Clear = 20f;                  // не ближе этого к героине падают те, кого она раскидала, м
        private const int MostFlung = 260;                // больше разом не взлетает
        // Ворота хранилища, в координатах куска. Стоят на лицевой стороне крыльца, см. ShoreVault.Dress.
        public static readonly Vector3 Gate = new Vector3(0f, 0f, 7.82f);
        public static readonly Vector2 GateSize = new Vector2(9f, 2.6f);
        private const float GateDeep = 2.6f; // за сколько метров до ворот её уже забирает
        private const float SeenFrom = 120f; // с какого расстояния ворота уже можно разглядеть, м
        private const float SeenFor = 0.3f;  // столько они должны быть на виду, с: мелькнувшее на повороте не считается

        private sealed class Wave
        {
            public Transform Home;
            public Vector3 At;
            public float Front, Age;
        }

        private readonly List<ShoreTrial> trials = new List<ShoreTrial>();
        private readonly List<Wave> waves = new List<Wave>();
        private readonly List<ShoreTrial> paid = new List<ShoreTrial>();
        private ShoreMap map;
        private PlayerController player;
        private PlayerVitals vitals;
        private EnemyCrowd crowd;
        private RunLights lights;
        private RunHud hud;
        private RunEnd end;
        private RunGlitch glitch;
        private Transform vault;
        private Rules rules = Rules.Default;
        private float lull, seen;
        private int flung;
        private bool runs;
        private PlayerCombat combat;
        private BaseFind find;

        public IReadOnlyList<ShoreTrial> Trials => trials;
        public Rules Settings { get => rules; set => rules = value; }
        /// <summary>Сколько убито за вылазку, чем угодно.</summary>
        public int Kills { get; private set; }
        /// <summary>Сколько секунд она идёт. Пока открыто окно, время стоит.</summary>
        public float Seconds { get; private set; }
        /// <summary>Игрок сам увидел ворота: с этого мига и до конца вылазки на них висит метка.</summary>
        public bool ExitSeen { get; private set; }
        /// <summary>Источники тока на островах и сколько она несёт.</summary>
        public RunSources Sources { get; private set; }
        /// <summary>Ток, вынесенный за все вылазки.</summary>
        public RunPurse Purse { get; private set; }
        /// <summary>Модули для базы, которые она несёт.</summary>
        public BaseLoot Loot { get; private set; }
        /// <summary>Плата, которая ждёт у ворот. Пусто — на этой карте её нет.</summary>
        public BaseFind Find => find;
        /// <summary>Картограф в деле: на экране видно, далеко ли до ближайшего полного источника.</summary>
        public bool Scouts { get; private set; }
        /// <summary>Вылазка удалась: добежала до выхода. Дальше экран с итогом и новая карта.</summary>
        public bool IsWon { get; private set; }
        /// <summary>Ступени толпы.</summary>
        public RunHorde Horde { get; private set; }
        /// <summary>Сколько секунд до смертельной орды. Меньше нуля — она уже здесь. Пока открыто окно, стоит вместе со всем.</summary>
        public float TimeLeft => Horde.Deadline - Seconds;
        /// <summary>Экран рвёт прямо сейчас: орда поднялась на ступень.</summary>
        public bool IsTorn => glitch != null && glitch.IsTorn;
        /// <summary>Куда бежать к выходу, в сцене.</summary>
        public Vector3 ExitAt => vault != null ? vault.TransformPoint(Gate + Vector3.up * (GateSize.y * 0.5f)) : Vector3.zero;
        public Vector3 Hero => player.transform.position;
        /// <summary>Испытание, внутри которого она сейчас. Пусто, если ни в одном.</summary>
        public ShoreTrial Inside { get; private set; }
        /// <summary>Скольких подняла в воздух последняя волна.</summary>
        public int Flung => flung;

        /// <summary>Испытание пройдено. Сюда вешать награду.</summary>
        public event Action<ShoreTrial> Passed;
        /// <summary>Вылазка удалась, см. IsWon.</summary>
        public event Action Won;

        public void Bind(ShoreMap shore, PlayerController hero, EnemyCrowd foes)
        {
            map = shore;
            player = hero;
            crowd = foes;
            vitals = hero.GetComponent<PlayerVitals>();
            combat = hero.GetComponent<PlayerCombat>();
            Purse = new RunPurse();
            Sources = new RunSources(combat, foes, Purse);
            Horde = new RunHorde(foes, vitals);
            combat.Contacted += OnContact;
            if (vitals != null) vitals.Rose += OnRose;
            lights = new RunLights();
            hud = RunHud.Make(this);
            glitch = RunGlitch.Make();
            end = RunEnd.Make(this, hero, map.Again);
        }

        private void OnEnable() => EnemyBody.Killed += OnKill;
        private void OnDisable() => EnemyBody.Killed -= OnKill;

        private void OnDestroy()
        {
            if (combat != null) combat.Contacted -= OnContact;
            if (vitals != null) vitals.Rose -= OnRose;
            Sources?.Dispose();
            find?.Dispose();
            Horde?.Calm();
            lights?.Dispose();
        }

        /// <summary>Новая вылазка на готовой карте.</summary>
        /// <param name="start">Кусок, с которого она начинается: испытаний на нём не будет, пока есть куда поставить ещё.</param>
        /// <param name="isles">Все острова карты, большие и бродячие: на них встают источники.</param>
        public void Open(IReadOnlyList<ShoreArena> arenas, ShorePiece start, int amount, int seed, IReadOnlyList<(ShorePiece piece, Transform home)> isles, ShoreKit kit)
        {
            Close();
            var free = new List<ShoreArena>();
            foreach (ShoreArena arena in arenas)
            {
                if (arena.Piece is ShoreVault) vault = arena.Home;
                else free.Add(arena);
            }
            ShoreLayout.Shuffle(free, new Random(seed * 577));
            free.Sort((a, b) => (a.Piece == start).CompareTo(b.Piece == start));
            for (int i = 0; i < Mathf.Min(amount, free.Count); i++) trials.Add(new HoldTrial(free[i].Home, free[i].At, rules));
            Transform door = vault != null ? vault.Find("Ворота") : null;
            if (door != null) door.gameObject.SetActive(false); // вместо них свет, см. RunLights
            Sources.Open(isles, kit);
            Loot ??= Looted();
            Scouts = !BaseStore.Off && map.Base.Store.Working("mapper") != null;
            BaseBook.Board board = BaseStore.Off || vault == null ? null : Array.Find(map.Base.Store.Book.boards, b => b.found == BaseBook.Found.Gate && !map.Base.Store.Has(b));
            if (board != null) find = new BaseFind(board, vault);
            runs = true;
        }

        private BaseLoot Looted()
        {
            var loot = new BaseLoot(map.Base.Store);
            loot.Found += hud.Tell;
            return loot;
        }

        public void Close()
        {
            Loot?.Drop();
            find?.Dispose();
            find = null;
            trials.Clear();
            waves.Clear();
            paid.Clear();
            vault = null;
            Inside = null;
            Kills = flung = 0;
            Seconds = lull = seen = 0f;
            runs = ExitSeen = IsWon = false;
            Sources?.Close();
            Horde?.Calm();
            if (glitch != null) glitch.Hide();
            if (crowd != null) crowd.Press = crowd.Flow = 1f;
        }

        private void OnKill(EnemyBody enemy)
        {
            if (!runs || IsWon) return;
            Kills++;
            foreach (ShoreTrial trial in trials) trial.OnKill(enemy);
        }

        private void OnContact(string blow, int touch, int victims)
        {
            if (runs && !IsWon && (vitals == null || !vitals.IsDead)) Sources.Touch(blow);
        }

        /// <summary>Пройти ближайшее испытание, для проб.</summary>
        public void Skip()
        {
            ShoreTrial best = null;
            foreach (ShoreTrial trial in trials)
                if (!trial.IsOver && (best == null || (trial.Middle - Hero).sqrMagnitude < (best.Middle - Hero).sqrMagnitude)) best = trial;
            best?.Skip();
        }

        /// <summary>Перемотать к следующей ступени орды, для проб: до неё останется столько секунд. Материальность тает уже по новому времени, мир не рвётся.</summary>
        public void Hurry(float left)
        {
            if (!runs || IsWon || Horde.Next < 0f) return;
            Seconds = Mathf.Max(Seconds, Horde.Next - left);
            if (vitals != null) vitals.Hurry(Seconds);
        }

        // ───────── Ход вылазки ─────────

        private void Update()
        {
            float dt = Time.deltaTime;
            if (!runs || dt <= 0f || IsWon) return;
            bool alive = vitals == null || !vitals.IsDead;
            if (alive)
            {
                Seconds += dt;
                if (Horde.Tick(Seconds)) Rise();
            }
            float slow = WorldTime.DeltaTime;
            Inside = null;
            foreach (ShoreTrial trial in trials)
            {
                if (alive) trial.Tick(slow);
                if (!trial.IsOver && trial.Covers(Hero)) Inside = trial;
                if (!trial.IsOver || paid.Contains(trial)) continue;
                paid.Add(trial);
                Settle(trial);
                foreach (ShoreTrial other in trials) if (!other.IsOver) other.Raise(paid.Count);
            }
            foreach (Wave wave in waves) Roll(wave, slow);
            waves.RemoveAll(wave => wave.Front >= rules.wave);
            Sources.Tick(slow);
            Drive(alive, dt);
            if (!alive)
            {
                Sources.Lose();
                Loot.Drop();
                return;
            }
            if (find != null)
            {
                find.Tick(dt);
                if (find.Touches(Hero))
                {
                    Loot.Take(find.Board);
                    find.Dispose();
                    find = null;
                }
            }
            if (!ExitSeen) Look(dt);
            if (AtGate(Hero)) Win();
        }

        /// <summary>Орда поднялась на ступень: экран рвёт, земля вздрагивает. Игра при этом не останавливается.</summary>
        private void Rise()
        {
            glitch.Jerk(Horde.Jerk);
            map.Shake(Mathf.Lerp(0.6f, 3f, Horde.Jerk));
        }

        /// <summary>Испытание закончилось: награда, волна, рывок мира.</summary>
        private void Settle(ShoreTrial trial)
        {
            if (trial.HasPassed)
            {
                if (vitals != null) vitals.PassTrial();
                Loot.Draw();
                // Волна идёт от неё самой. Дострелила круг снаружи — от его середины.
                Vector3 from = trial.Covers(Hero) ? trial.Home.InverseTransformPoint(Hero) : trial.At;
                waves.Add(new Wave { Home = trial.Home, At = new Vector3(from.x, trial.At.y, from.z) });
                flung = 0;
                lull = rules.lull;
                if (WorldTime.Pace >= 1f) WorldTime.Slow(0.12f, 0.16f, 0.3f); // миг тишины перед волной
                map.Shake(1.8f);
                DustFx.Ring(trial.Home.TransformPoint(waves[waves.Count - 1].At), Vector3.zero, 2.4f);
                Passed?.Invoke(trial);
            }
            map.PassTrial();
        }

        /// <summary>Видит ли игрок ворота прямо сейчас: они в кадре, повёрнуты к нему лицом, недалеко, и ничего их не закрывает.</summary>
        private void Look(float dt)
        {
            Camera eye = Camera.main;
            if (vault == null || eye == null) return;
            Vector3 from = eye.transform.position, gate = ExitAt - vault.forward * 1.2f, way = gate - from, place = eye.WorldToViewportPoint(gate);
            bool shown = place.z > 0f && place.x > 0.05f && place.x < 0.95f && place.y > 0.05f && place.y < 0.95f
                && way.magnitude < SeenFrom && Vector3.Dot(way.normalized, vault.forward) > 0.2f && IsClear(from, way);
            seen = shown ? seen + dt : 0f;
            ExitSeen = seen >= SeenFor;
        }

        /// <summary>Камера висит за спиной героини, поэтому саму её за преграду не считаем.</summary>
        private static bool IsClear(Vector3 from, Vector3 way)
        {
            foreach (RaycastHit hit in Physics.RaycastAll(from, way.normalized, way.magnitude, 1, QueryTriggerInteraction.Ignore))
                if (!hit.collider.CompareTag("Player")) return false;
            return true;
        }

        private bool AtGate(Vector3 place)
        {
            if (vault == null) return false;
            Vector3 off = vault.InverseTransformPoint(place) - Gate;
            return Mathf.Abs(off.x) < GateSize.x * 0.5f && off.z > -GateDeep && off.z < 0.5f && off.y > -1f && off.y < GateSize.y + 0.6f;
        }

        private void Win()
        {
            IsWon = true;
            Won?.Invoke();
            int passed = 0;
            foreach (ShoreTrial trial in trials) if (trial.HasPassed) passed++;
            Loot.Bank(trials.Count > 0 && passed == trials.Count);
            end.Show(Kills, Seconds, passed, trials.Count, Sources.Bank(), map.Base.Store.Current); // всего без потраченного на базе: то же число, что она увидит там
        }

        /// <summary>Встала вместо смерти: та же волна, что в конце испытания, только от неё самой.</summary>
        private void OnRose()
        {
            if (!runs) return;
            Transform home = map.Living ? map.Space.Current.Home : map.transform;
            waves.Add(new Wave { Home = home, At = home.InverseTransformPoint(Hero) });
            flung = 0;
            lull = rules.lull;
            if (WorldTime.Pace >= 1f) WorldTime.Slow(0.12f, 0.16f, 0.3f);
            map.Shake(1.8f);
            DustFx.Ring(Hero, Vector3.zero, 2.4f);
        }

        /// <summary>Насколько густо лезет толпа.</summary>
        private void Drive(bool alive, float dt)
        {
            if (crowd == null) return;
            lull = Mathf.MoveTowards(lull, 0f, dt);
            float press = 1f;
            foreach (ShoreTrial trial in trials)
                if (!trial.IsOver && trial.Covers(Hero, 12f)) press = Mathf.Max(press, trial.Press);
            crowd.Press = Mathf.MoveTowards(crowd.Press, alive ? press : 1f, 0.7f * dt);
            crowd.Flow = lull > 0f ? 0f : 1f;
        }

        // ───────── Волна ─────────

        /// <summary>Расходится от героини и подбрасывает всех, до кого дошла. Никого не убивает.</summary>
        private void Roll(Wave wave, float dt)
        {
            float before = wave.Front;
            wave.Age += dt;
            wave.Front = Mathf.Min(before + Mathf.Lerp(WaveFrom, WaveTo, wave.Age / 0.35f) * dt, rules.wave);
            Vector3 middle = wave.Home.TransformPoint(wave.At);
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.CanBeHit) continue;
                Vector3 off = enemy.transform.position - middle;
                float high = off.y;
                off.y = 0f;
                float far = off.magnitude;
                if (far < before || far >= wave.Front || Mathf.Abs(high) > 6f) continue;
                float near = 1f - far / Mathf.Max(rules.wave, 1f);
                enemy.TakeHit(far > 0.05f ? off / far : player.transform.forward, 0, Mathf.Lerp(7f, 15f, near), Mathf.Lerp(6f, 11f, near), 0f);
                flung++;
            }
            if (map.Living && map.Herds != null && flung < MostFlung) flung += map.Herds.Fling(middle, before, wave.Front, Clear, MostFlung - flung);
        }

        // ───────── Картинка ─────────

        private void LateUpdate()
        {
            if (!runs) return;
            lights.Begin();
            foreach (ShoreTrial trial in trials) lights.Circle(trial, trial == Inside, Time.deltaTime);
            foreach (Wave wave in waves) lights.Wave(wave.Home, wave.At, wave.Front, rules.wave);
            foreach (RunSources.Source source in Sources.All) if (source.IsFull) lights.Source(source);
            if (vault != null) lights.Gate(vault, Seconds, ExitSeen, Time.deltaTime);
        }
    }
}
