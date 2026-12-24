using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Musou
{
    /// <summary>
    /// Вылазка целиком: испытания в любом порядке, потом выход у хранилища, потом экран с итогом и новая карта. Диздок, раздел «Первый рабочий луп».
    /// Сверху её режет таймер (Limit): время вышло — кончается сразу и тоже удачно, сколько бы испытаний ни осталось.
    /// Сколько испытаний на карте, решает ShoreTide.Pace.trials: по этому же числу мир смыкается в кольцо.
    /// За пройденное здесь дают треть здоровья. Остальную награду (роботов, выбор усиления) вешать на событие Passed.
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
            [Tooltip("Во сколько раз она гуще, когда открылся выход")] public float rush;
            [Tooltip("Волна в конце испытания: докуда достаёт, м")] public float wave;
            [Tooltip("Сколько секунд после волны никто новый не лезет")] public float lull;

            public static Rules Default => new Rules { need = 700, needStep = 300, radius = 15f, empties = 180f, countsRam = true, press = new Vector2(1.4f, 2f), rush = 2f, wave = 34f, lull = 2.5f };
        }

        private const float WaveFrom = 14f, WaveTo = 46f; // с какой скоростью расходится: в начале и в конце, м/с
        private const float Clear = 20f;                  // не ближе этого к героине падают те, кого она раскидала, м
        private const int MostFlung = 260;                // больше разом не взлетает
        // Ворота хранилища, в координатах куска. Стоят на лицевой стороне крыльца, см. ShoreVault.Dress.
        public static readonly Vector3 Gate = new Vector3(0f, 0f, 7.82f);
        public static readonly Vector2 GateSize = new Vector2(9f, 2.6f);
        private const float GateDeep = 2.6f; // за сколько метров до ворот её уже забирает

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
        private Transform vault;
        private Rules rules = Rules.Default;
        private float lull, opened;
        private int flung;
        private bool runs;

        public IReadOnlyList<ShoreTrial> Trials => trials;
        public Rules Settings { get => rules; set => rules = value; }
        /// <summary>Сколько убито за вылазку, чем угодно.</summary>
        public int Kills { get; private set; }
        /// <summary>Сколько секунд она идёт. Пока открыто окно, время стоит.</summary>
        public float Seconds { get; private set; }
        /// <summary>Все испытания закончились, ворота хранилища открыты.</summary>
        public bool IsOpen { get; private set; }
        /// <summary>Вылазка удалась: добежала до выхода или вышло время. Дальше экран с итогом и новая карта.</summary>
        public bool IsWon { get; private set; }
        /// <summary>Кончилась по таймеру, а не у выхода.</summary>
        public bool ByTime { get; private set; }
        /// <summary>Жёсткий предел вылазки, с. 0 — без предела.</summary>
        public float Limit { get; set; }
        /// <summary>Сколько секунд осталось. Пока открыто окно, стоит вместе со всем.</summary>
        public float TimeLeft => Mathf.Max(Limit - Seconds, 0f);
        /// <summary>Куда бежать к выходу, в сцене.</summary>
        public Vector3 ExitAt => vault != null ? vault.TransformPoint(Gate + Vector3.up * (GateSize.y * 0.5f)) : Vector3.zero;
        public Vector3 Hero => player.transform.position;
        /// <summary>Испытание, внутри которого она сейчас. Пусто, если ни в одном.</summary>
        public ShoreTrial Inside { get; private set; }
        /// <summary>Скольких подняла в воздух последняя волна.</summary>
        public int Flung => flung;

        /// <summary>Испытание пройдено. Сюда вешать награду.</summary>
        public event Action<ShoreTrial> Passed;
        /// <summary>Открылся выход.</summary>
        public event Action Opened;
        /// <summary>Вылазка удалась, см. IsWon.</summary>
        public event Action Won;

        public void Bind(ShoreMap shore, PlayerController hero, EnemyCrowd foes)
        {
            map = shore;
            player = hero;
            crowd = foes;
            vitals = hero.GetComponent<PlayerVitals>();
            lights = new RunLights();
            hud = RunHud.Make(this);
            end = RunEnd.Make(this, hero, map.Again);
        }

        private void OnEnable() => EnemyBody.Killed += OnKill;
        private void OnDisable() => EnemyBody.Killed -= OnKill;
        private void OnDestroy() => lights?.Dispose();

        /// <summary>Новая вылазка на готовой карте.</summary>
        /// <param name="start">Кусок, с которого она начинается: испытаний на нём не будет, пока есть куда поставить ещё.</param>
        public void Open(IReadOnlyList<ShoreArena> arenas, ShorePiece start, int amount, int seed)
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
            runs = true;
        }

        public void Close()
        {
            trials.Clear();
            waves.Clear();
            paid.Clear();
            vault = null;
            Inside = null;
            Kills = flung = 0;
            Seconds = lull = opened = 0f;
            runs = IsOpen = IsWon = ByTime = false;
            if (crowd != null) crowd.Press = crowd.Flow = 1f;
        }

        private void OnKill(EnemyBody enemy)
        {
            if (!runs || IsWon) return;
            Kills++;
            foreach (ShoreTrial trial in trials) trial.OnKill(enemy);
        }

        /// <summary>Пройти ближайшее испытание, для проб.</summary>
        public void Skip()
        {
            ShoreTrial best = null;
            foreach (ShoreTrial trial in trials)
                if (!trial.IsOver && (best == null || (trial.Middle - Hero).sqrMagnitude < (best.Middle - Hero).sqrMagnitude)) best = trial;
            best?.Skip();
        }

        /// <summary>Перемотать таймер, для проб: останется столько секунд.</summary>
        public void Hurry(float left)
        {
            if (runs && Limit > 0f) Seconds = Mathf.Max(Seconds, Limit - left);
        }

        // ───────── Ход вылазки ─────────

        private void Update()
        {
            float dt = Time.deltaTime;
            if (!runs || dt <= 0f || IsWon) return;
            bool alive = vitals == null || !vitals.IsDead;
            if (alive) Seconds += dt;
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
            if (!IsOpen && alive && trials.Count > 0 && paid.Count == trials.Count) OpenExit();
            Drive(alive, dt);
            if (IsOpen) opened += dt;
            if (!alive) return;
            if (IsOpen && AtGate(Hero)) Win(false);
            else if (Limit > 0f && Seconds >= Limit) Win(true);
        }

        /// <summary>Испытание закончилось: награда, волна, рывок мира.</summary>
        private void Settle(ShoreTrial trial)
        {
            if (trial.HasPassed)
            {
                if (vitals != null) vitals.PassTrial();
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

        private void OpenExit()
        {
            IsOpen = true;
            opened = 0f;
            Transform gate = vault != null ? vault.Find("Ворота") : null;
            if (gate != null) gate.gameObject.SetActive(false); // вместо них свет, см. RunLights
            Opened?.Invoke();
        }

        private bool AtGate(Vector3 place)
        {
            if (vault == null) return false;
            Vector3 off = vault.InverseTransformPoint(place) - Gate;
            return Mathf.Abs(off.x) < GateSize.x * 0.5f && off.z > -GateDeep && off.z < 0.5f && off.y > -1f && off.y < GateSize.y + 0.6f;
        }

        private void Win(bool byTime)
        {
            IsWon = true;
            ByTime = byTime;
            Won?.Invoke();
            int passed = 0;
            foreach (ShoreTrial trial in trials) if (trial.HasPassed) passed++;
            end.Show(Kills, Seconds, passed, trials.Count, byTime);
        }

        /// <summary>Насколько густо лезет толпа.</summary>
        private void Drive(bool alive, float dt)
        {
            if (crowd == null) return;
            lull = Mathf.MoveTowards(lull, 0f, dt);
            float press = IsOpen ? rules.rush : 1f;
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
            if (IsOpen && vault != null) lights.Gate(vault, opened);
        }
    }
}
