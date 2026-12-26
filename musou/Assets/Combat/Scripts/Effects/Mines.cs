using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Минирование: кнопка ему не нужна. Раз в несколько секунд делает бомбы из трупов вокруг героини. Они три раза мигают, на третий белеют и рвутся очередью.
    /// Каждый взрыв убивает ближайших, пока не кончится число, остальных в радиусе раскидывает. Героиню не трогает, нарывы от него не лопаются.
    /// Подходящих трупов нет или вокруг них никого — ждёт заряженным. Сами трупы ведёт EnemyCorpses: взятый не тает и не пропадает.
    /// </summary>
    [Serializable]
    public sealed class Mines : Passive
    {
        [Tooltip("Раз в столько секунд, по уровням")] public float[] every = { 5f, 4.5f, 4f, 3.5f, 3f };
        [Tooltip("Трупы не дальше этого от неё, м")] public float reach = 12f;
        [Tooltip("Сколько секунд от первого мигания до взрыва")] public float fuse = 1.2f;
        [Tooltip("Взрывы идут очередью с таким шагом, с")] public float gap = 0.1f;

        [Header("Взрыв")]
        [Tooltip("Радиус, м")] public float blast = 3f;
        [Tooltip("Скольких ближайших убивает. Остальных в радиусе раскидывает")] public int kills = 6;
        [Tooltip("Отталкивает и подбрасывает у самого взрыва, м/с")] public Vector2 force = new Vector2(14f, 8f);
        [Range(0f, 1f), Tooltip("Сколько от силы остаётся на краю")] public float edge = 0.5f;
        [Tooltip("С какой скоростью волна расходится, м/с")] public float speed = 24f;

        [Header("Вид")]
        [Range(0f, 1.6f), Tooltip("Насколько сильно труп пухнет: живот и волдыри, как у живой бомбы")] public float bloat = 0.8f;

        private static readonly float[] Blinks = { 0f, 0.45f, 0.78f, 1f }; // когда начинается каждое мигание, доли всего срока: одно короче другого

        public Mines() => counts = new[] { 2, 3, 4, 6, 8 };

        public override string Name => "Минирование";
        public override string Line => "Трупы мигают и взрываются";
        public override string Word(int count) => Words.Many(count, "бомба", "бомбы", "бомб");
        public override string Note(int level) => $"{Line}. Раз в {Every(level).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',')} с";

        /// <summary>Перезарядка на этом уровне, с.</summary>
        public float Every(int level) => every[Mathf.Clamp(level, 1, every.Length) - 1];

        [NonSerialized] private List<Wave> waves;
        [NonSerialized] private List<EnemyCorpses.Corpse> corpses, chosen;
        [NonSerialized] private List<Vector3> living, left;
        [NonSerialized] private float wait;
        [NonSerialized] private bool ready; // первый раз после того, как взяли, ждёт полный срок

        internal override void Step(PlayerEffects owner, int count, float dt)
        {
            waves ??= new List<Wave>();
            for (int i = waves.Count - 1; i >= 0; i--)
            {
                Wave wave = waves[i];
                if (wave.Step(dt)) continue;
                waves.RemoveAt(i);
                owner.Report(this, wave.Taken);
            }
            if (count <= 0)
            {
                ready = false;
                return;
            }
            float often = Every(Level);
            wait = ready ? Mathf.Min(wait, often) - dt : often;
            ready = true;
            if (wait > 0f) return;
            Vector3 hers = owner.transform.position, here = owner.Foot(hers + Vector3.up * 0.3f, hers);
            if (!Choose(owner, here, count))
            {
                wait = 0.1f; // нечего минировать или некого взрывать: смотрит снова, пока не ляжет подходящий
                return;
            }
            wait = often;
            waves.Add(new Wave(this, owner, chosen, here));
        }

        internal override void Clear()
        {
            ready = false;
            if (waves == null) return;
            foreach (Wave wave in waves) wave.End();
            waves.Clear();
        }

        // ───────── Кого взять ─────────

        /// <summary>
        /// По одному, сначала тех, вокруг кого живых больше. Кого убьёт уже выбранная бомба, следующей не засчитываем: иначе все легли бы в одну кучу.
        /// Свежих больше нет, а бомбы ещё остались — берёт тех, рядом с кем есть хоть кто-то.
        /// </summary>
        private bool Choose(PlayerEffects owner, Vector3 here, int count)
        {
            corpses ??= new List<EnemyCorpses.Corpse>();
            chosen ??= new List<EnemyCorpses.Corpse>();
            living ??= new List<Vector3>();
            left ??= new List<Vector3>();
            corpses.Clear();
            chosen.Clear();
            living.Clear();
            EnemyCorpses.Around(here, reach, corpses);
            if (corpses.Count == 0) return false;
            owner.Around(here, reach + blast + 1f, living);
            if (living.Count == 0) return false;
            corpses.Sort((a, b) => (a.Middle - here).sqrMagnitude.CompareTo((b.Middle - here).sqrMagnitude)); // поровну — ближний к ней
            left.Clear();
            left.AddRange(living);
            bool fresh = true;
            while (chosen.Count < count)
            {
                int best = -1, most = 0;
                for (int i = 0; i < corpses.Count; i++)
                {
                    int near = 0;
                    foreach (Vector3 at in fresh ? left : living)
                        if (Reaches(corpses[i].Middle, at) >= 0f) near++;
                    if (near <= most) continue;
                    most = near;
                    best = i;
                }
                if (best < 0)
                {
                    if (!fresh) break;
                    fresh = false;
                    continue;
                }
                chosen.Add(corpses[best]);
                if (fresh) Spend(corpses[best].Middle);
                corpses.RemoveAt(best);
            }
            return chosen.Count > 0;
        }

        private void Spend(Vector3 bomb)
        {
            for (int n = 0; n < kills; n++)
            {
                int nearest = -1;
                float least = float.PositiveInfinity;
                for (int i = 0; i < left.Count; i++)
                {
                    float far = Reaches(bomb, left[i]);
                    if (far < 0f || far >= least) continue;
                    least = far;
                    nearest = i;
                }
                if (nearest < 0) return;
                left.RemoveAt(nearest);
            }
        }

        /// <summary>Сколько метров по земле от бомбы до врага. Меньше нуля — не достаёт.</summary>
        private float Reaches(Vector3 bomb, Vector3 enemy)
        {
            Vector3 to = enemy - bomb;
            if (Mathf.Abs(to.y) > 3f) return -1f;
            to.y = 0f;
            float far = to.magnitude;
            return far - EnemyBody.Radius <= blast ? far : -1f;
        }

        // ───────── Бомбы ─────────

        private sealed class Mine
        {
            public EnemyCorpses.Corpse Body;
            public Vector3 Feet;
            public float Clock, Front; // Clock меньше нуля — ещё ждёт своей очереди, после взрыва идёт с нуля
            public int Blink, Left;
            public bool Blown, Owes; // Owes — в этом кадре дотянулась не до всех
            public readonly HashSet<EnemyBody> Hit = new HashSet<EnemyBody>();
        }

        /// <summary>Все бомбы одного раза.</summary>
        private sealed class Wave
        {
            private const float Lag = 0.4f; // дольше этого взрыв никого уже не догоняет, с

            private readonly Mines rules;
            private readonly PlayerEffects owner;
            private readonly List<Mine> mines = new List<Mine>();
            private readonly List<(float far, EnemyBody enemy, Vector3 way)> reached = new List<(float, EnemyBody, Vector3)>();

            /// <summary>Скольких убили.</summary>
            public int Taken { get; private set; }

            public Wave(Mines rules, PlayerEffects owner, List<EnemyCorpses.Corpse> bodies, Vector3 here)
            {
                this.rules = rules;
                this.owner = owner;
                bodies.Sort((a, b) => (a.Middle - here).sqrMagnitude.CompareTo((b.Middle - here).sqrMagnitude)); // очередь бежит от неё наружу
                for (int i = 0; i < bodies.Count; i++)
                {
                    bodies[i].Claim = this;
                    mines.Add(new Mine { Body = bodies[i], Feet = bodies[i].Middle, Clock = -rules.gap * i, Left = rules.kills });
                }
            }

            /// <summary>Кадр. false — всё взорвалось.</summary>
            public bool Step(float dt)
            {
                for (int i = 0; i < mines.Count; i++)
                    if (!Step(mines[i], dt)) mines.RemoveAt(i--);
                // За кадр можно тронуть немногих, поэтому сначала убитые всех взрывов, а раскидывает на то, что осталось.
                foreach (Mine mine in mines)
                    if (mine.Blown) Reach(mine, true);
                foreach (Mine mine in mines)
                    if (mine.Blown) Reach(mine, false);
                return mines.Count > 0;
            }

            private bool Step(Mine mine, float dt)
            {
                if (mine.Blown)
                {
                    if (mine.Front >= rules.blast && (!mine.Owes || mine.Clock > Lag)) return false;
                    mine.Clock += dt;
                    mine.Front = Mathf.Min(mine.Front + rules.speed * dt, rules.blast);
                    return true;
                }
                if (mine.Body.Claim != this) return false; // труп убрали вместе с остальными
                mine.Clock += dt;
                if (mine.Clock < 0f) return true;
                float ripe = mine.Clock / Mathf.Max(rules.fuse, 0.05f);
                if (ripe < 1f) Glow(mine, ripe);
                else Blow(mine);
                return true;
            }

            /// <summary>Два раза вспыхивает и гаснет, на третий разгорается добела.</summary>
            private void Glow(Mine mine, float ripe)
            {
                int blink = ripe < Blinks[1] ? 0 : ripe < Blinks[2] ? 1 : 2;
                float part = Mathf.InverseLerp(Blinks[blink], Blinks[blink + 1], ripe);
                if (mine.Blink == blink)
                {
                    mine.Blink++;
                    GunFx.Wink(mine.Feet + Vector3.up * 0.3f, 0.35f + 0.3f * blink, (Blinks[blink + 1] - Blinks[blink]) * rules.fuse, true);
                }
                float pulse = blink == 2 ? Mathf.Clamp01(part / 0.35f) : part < 0.12f ? part / 0.12f : part < 0.35f ? 1f : Mathf.Pow(1f - (part - 0.35f) / 0.65f, 2f);
                float heat = Mathf.Lerp(0.3f * ripe, 1f, pulse), white = blink == 2 ? Mathf.InverseLerp(0.3f, 0.75f, part) : 0f;
                mine.Body.Heat(heat, white, ripe, pulse, rules.bloat);
            }

            private void Blow(Mine mine)
            {
                mine.Blown = true;
                mine.Clock = 0f;
                Vector3 chest = mine.Feet + Vector3.up * 0.5f, way = mine.Feet - owner.transform.position;
                way.y = 0f;
                EnemyCorpses.Burst(mine.Body, mine.Feet - Vector3.up * 0.2f, rules.force.x * 0.6f);
                GunFx.Burst(chest, mine.Feet, rules.blast * 0.85f, Vector3.up);
                DustFx.Ring(mine.Feet, Vector3.zero, 1.6f);
                EnemyFlesh look = EnemyFlesh.Book;
                if (look != null && look.burst != null) BloodFx.Play(look.burst, chest, way.sqrMagnitude > 0.01f ? way.normalized : Vector3.forward);
            }

            /// <summary>Кого волна уже накрыла: ближних убивает, пока не кончится число, остальных раскидывает.</summary>
            private void Reach(Mine mine, bool killing)
            {
                if (killing)
                {
                    mine.Owes = false;
                    owner.Wake(mine.Feet, mine.Front); // каждый кадр: дальних толпа забирает обратно
                    if (mine.Left <= 0) return;
                }
                reached.Clear();
                for (int i = 0; i < EnemyBody.All.Count; i++)
                {
                    EnemyBody enemy = EnemyBody.All[i];
                    if (!enemy.IsAlive || enemy.Claim != null || mine.Hit.Contains(enemy)) continue;
                    Vector3 to = enemy.transform.position - mine.Feet;
                    if (Mathf.Abs(to.y) > 3f) continue;
                    to.y = 0f;
                    float far = to.magnitude;
                    if (far - EnemyBody.Radius <= mine.Front) reached.Add((far, enemy, far > 0.05f ? to / far : owner.transform.forward));
                }
                reached.Sort((a, b) => a.far.CompareTo(b.far));
                foreach ((float far, EnemyBody enemy, Vector3 way) in reached)
                {
                    if (killing && mine.Left <= 0) return;
                    if (!owner.Allow())
                    {
                        mine.Owes = true; // остальных в следующем кадре
                        return;
                    }
                    mine.Hit.Add(enemy);
                    float power = Mathf.Lerp(1f, rules.edge, far / Mathf.Max(rules.blast, 0.1f));
                    if (killing)
                    {
                        mine.Left--;
                        Taken++;
                        owner.Hurt(enemy, way, rules.force.x * power, rules.force.y * power, 0f, false);
                    }
                    else enemy.TakeHit(way, 0, rules.force.x * power * 0.6f, rules.force.y * power * 0.7f, 0f);
                }
            }

            /// <summary>Отпускает трупы: дальше они тают как все.</summary>
            public void End()
            {
                foreach (Mine mine in mines)
                    if (!mine.Blown && mine.Body.Claim == this) mine.Body.Calm();
                mines.Clear();
            }
        }
    }
}
