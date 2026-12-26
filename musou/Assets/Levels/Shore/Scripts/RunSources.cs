using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Источники тока в вылазке: ставит их на острова, отдаёт ток за удар клинком или ногой и пускает разряд по толпе.
    /// Где они стоят и сколько в них, записано в ShoreSources, что уже вынесено — в RunPurse. Водит их ShoreRun.
    /// </summary>
    public sealed class RunSources : IDisposable
    {
        [Serializable]
        public struct Rules
        {
            [Tooltip("С какого расстояния удар достаёт до источника, м, не считая его собственной толщины")] public float reach;
            [Tooltip("Разряд, когда источник взят: докуда бьёт толпу вокруг него, м")] public float blast;
            [Tooltip("И сколько снимает. У обычного врага 2 здоровья")] public int damage;

            public static Rules Default => new Rules { reach = 2.2f, blast = 6f, damage = 2 };
        }

        /// <summary>Один источник на нынешней карте.</summary>
        public sealed class Source
        {
            public ShoreSources.Row Row;
            public Transform Home;
            /// <summary>На чём стоит, в координатах острова.</summary>
            public Vector3 At;
            /// <summary>Вынесен в одной из прошлых вылазок.</summary>
            public bool IsSpent;
            /// <summary>Взят в этой: ток у героини.</summary>
            public bool IsTaken;
            internal Renderer Core;
            /// <summary>Что горит от него и чем горит.</summary>
            internal readonly List<(Renderer lamp, Material lit)> Lamps = new List<(Renderer, Material)>();
            internal float Grown;

            public bool IsFull => !IsSpent && !IsTaken;
            /// <summary>Середина светящейся части, в сцене.</summary>
            public Vector3 Heart => Home.TransformPoint(At + Vector3.up * (Lift * Grown));
        }

        /// <summary>Разряд расходится от источника кругом.</summary>
        private sealed class Blast
        {
            public Transform Home;
            public Vector3 At;
            public float Front;
            public int Arcs;
        }

        private const float Lift = 0.85f;              // середина светящейся части над землёй, м, у самого маленького
        private const float High = 2.6f, Low = 2.6f;   // насколько выше и ниже источника героиня ещё достаёт, м
        private const float BlastSpeed = 40f;          // м/с
        private const int MostArcs = 12;               // стольким рисуем свою молнию, остальных просто бьёт током: в густой толпе они слились бы в белое пятно
        private static readonly Color Glow = new Color(0.45f, 0.68f, 1f); // свет молнии, как в Gun.asset
        private const float Bright = 26000f;           // люксы, как у огня на мачте

        // Удары клинком и ногами, которые держит рука или тело. Диск в полёте, пули и волна от вбитого врага ток не берут.
        private static readonly HashSet<string> Blows = new HashSet<string>
        {
            "Katana_1", "Katana_2", "Katana_3", "Katana_4", "Katana_Flurry", "Katana_Catch", "Katana_Reply", "Kick_1", "Kick_2", "Kick_3", Draft, "Draft_Katana",
            "Air_Launch", "Air_Launch_Run", "Air_1", "Air_2", "Air_3", "Air_Nail_Land",
        };
        private const string Draft = "Draft";

        private readonly List<Source> all = new List<Source>();
        private readonly List<Blast> blasts = new List<Blast>();
        private readonly PlayerCombat combat;
        private readonly EnemyCrowd crowd;
        private readonly RunPurse purse;
        private Material full, empty;
        private Source passed; // мимо кого пронёсся «Сквозняк»: щелчок раскрывается, когда она уже дальше
        private Rules rules = Rules.Default;

        public RunSources(PlayerCombat fighter, EnemyCrowd foes, RunPurse banked)
        {
            combat = fighter;
            crowd = foes;
            purse = banked;
        }

        public IReadOnlyList<Source> All => all;
        public Rules Settings { get => rules; set => rules = value; }
        /// <summary>Сколько тока она несёт. Домой он уйдёт только через выход.</summary>
        public int Carried { get; private set; }
        /// <summary>Источник взят.</summary>
        public event Action<Source> Took;

        /// <summary>Расставляет источники по островам новой карты.</summary>
        public void Open(IReadOnlyList<(ShorePiece piece, Transform home)> isles, ShoreKit kit)
        {
            Close();
            full = new Material(kit.Lamp) { hideFlags = HideFlags.DontSave };
            full.SetColor("_BaseColor", Glow);
            full.SetColor("_EmissiveColor", Glow.linear * Bright);
            empty = new Material(kit.Metal) { hideFlags = HideFlags.DontSave };
            Physics.SyncTransforms(); // острова только что поставлены
            Transform before = kit.Parent;
            foreach ((ShorePiece piece, Transform home) in isles)
            {
                var busy = new HashSet<Vector3>();
                foreach (ShoreSources.Row row in ShoreSources.All)
                {
                    if (row.Isle != piece.GetType()) continue;
                    var source = new Source { Row = row, Home = home, At = row.At, IsSpent = purse.IsSpent(row.Name) };
                    if (row.On != null && !Climb(home, row, busy, out source.At))
                    {
                        Debug.LogWarning($"[Run] Источнику {row.Name} не на чем стоять: на острове нет вещи «{row.On}»");
                        continue;
                    }
                    if (row.On == null) source.At = Floor(home, row.At);
                    Build(source, kit);
                    all.Add(source);
                }
            }
            kit.Parent = before;
        }

        /// <summary>Ищет крышу ближайшей вещи с нужным именем. Одну и ту же два источника не занимают.</summary>
        private static bool Climb(Transform home, ShoreSources.Row row, HashSet<Vector3> busy, out Vector3 at)
        {
            at = row.At;
            Transform best = null;
            float nearest = float.PositiveInfinity;
            foreach (Transform thing in home)
            {
                float far = Flat(thing.localPosition - row.At);
                if (thing.name != row.On || far >= nearest || busy.Contains(thing.localPosition)) continue;
                nearest = far;
                best = thing;
            }
            if (best == null) return false;
            // Вещь собрана из нескольких коробок: нужна самая высокая из них.
            Transform top = best;
            foreach (Transform thing in home)
            {
                if (thing.name != row.On || Flat(thing.localPosition - best.localPosition) > 1f) continue;
                busy.Add(thing.localPosition);
                if (Top(thing) > Top(top)) top = thing;
            }
            at = new Vector3(top.localPosition.x, Top(top), top.localPosition.z);
            return true;
        }

        /// <summary>Пол под этим местом: скалы на каждой карте разной высоты.</summary>
        private static Vector3 Floor(Transform home, Vector3 at)
        {
            const float above = 1f, below = 3f;
            return Physics.Raycast(home.TransformPoint(at + Vector3.up * above), -home.up, out RaycastHit floor, above + below, 1, QueryTriggerInteraction.Ignore)
                ? home.InverseTransformPoint(floor.point) : at;
        }

        private static float Top(Transform box) => box.localPosition.y + box.localScale.y * 0.5f;
        private static float Flat(Vector3 way) => new Vector2(way.x, way.z).magnitude;

        /// <summary>Вид простой: тёмная подставка и крышка, между ними светится. Чем больше тока, тем он крупнее.</summary>
        private void Build(Source source, ShoreKit kit)
        {
            float grown = source.Grown = Mathf.Lerp(0.8f, 1.2f, Mathf.InverseLerp(5f, 30f, source.Row.Amount));
            kit.Parent = source.Home;
            kit.Box("Источник", source.At + Vector3.up * (0.14f * grown), new Vector3(0.9f, 0.28f, 0.9f) * grown, 0f, kit.Dark, false);
            kit.Box("Источник", source.At + Vector3.up * (1.44f * grown), new Vector3(0.9f, 0.16f, 0.9f) * grown, 0f, kit.Dark, false);
            for (int i = 0; i < 4; i++)
            {
                var post = new Vector3((i & 1) == 0 ? -0.36f : 0.36f, 0.82f, i < 2 ? -0.36f : 0.36f);
                kit.Box("Источник", source.At + post * grown, new Vector3(0.09f, 1.1f, 0.09f) * grown, 0f, kit.Dark, false);
            }
            source.Core = kit.Ball("Источник, ток", source.At + Vector3.up * (Lift * grown), 0.42f * grown, full).GetComponent<Renderer>();
            if (source.Row.Feeds != null)
                foreach (Transform thing in source.Home)
                    if (thing.name == source.Row.Feeds && thing.TryGetComponent(out Renderer lamp)) source.Lamps.Add((lamp, lamp.sharedMaterial));
            Paint(source);
        }

        private void Paint(Source source)
        {
            source.Core.sharedMaterial = source.IsFull ? full : empty;
            foreach ((Renderer lamp, Material lit) in source.Lamps) lamp.sharedMaterial = source.IsFull ? lit : empty;
        }

        /// <summary>Вылазка кончилась: несённое пропало. Что было вынесено, уже лежит в RunPurse.</summary>
        public void Close()
        {
            all.Clear();
            blasts.Clear();
            passed = null;
            Carried = 0;
            CoreDestroy(full);
            CoreDestroy(empty);
            full = empty = null;
        }

        private static void CoreDestroy(Material made)
        {
            if (made != null) UnityEngine.Object.Destroy(made);
        }

        public void Dispose() => Close();

        /// <summary>Погибла: ток, который несла, пропал.</summary>
        public void Lose() => Carried = 0;

        /// <summary>Вышла: ток её, взятые источники пусты насовсем. Возвращает, сколько вынесла.</summary>
        public int Bank()
        {
            var taken = new List<string>();
            foreach (Source source in all) if (source.IsTaken) taken.Add(source.Row.Name);
            purse.Bank(Carried, taken);
            return Carried;
        }

        /// <summary>Снова наполняет все источники и обнуляет ток, для проб.</summary>
        public void Refill()
        {
            purse.Clear();
            Carried = 0;
            foreach (Source source in all)
            {
                source.IsSpent = source.IsTaken = false;
                Paint(source);
            }
        }

        // ───────── Удар ─────────

        /// <summary>Касание удара, событие PlayerCombat.Contacted. Приходит и тогда, когда рядом никого.</summary>
        public void Touch(string blow)
        {
            if (!Blows.Contains(blow)) return;
            Source near = Near(combat.transform.position);
            if (near == null && blow == Draft && passed != null && passed.IsFull) near = passed;
            if (near != null) Take(near);
        }

        /// <summary>Ближайший полный источник, до которого отсюда достаёт удар.</summary>
        private Source Near(Vector3 hero)
        {
            Source best = null;
            float nearest = float.PositiveInfinity;
            foreach (Source source in all)
            {
                if (!source.IsFull) continue;
                Vector3 off = source.Home.InverseTransformPoint(hero) - source.At;
                float far = Flat(off) - source.Row.Size;
                if (far > rules.reach || off.y > High || off.y < -Low || far >= nearest) continue;
                nearest = far;
                best = source;
            }
            return best;
        }

        private void Take(Source source)
        {
            source.IsTaken = true;
            Carried += source.Row.Amount;
            Paint(source);
            Vector3 heart = source.Heart, hero = combat.transform.position;
            GunFx.Hop(heart, hero + Vector3.up * 1.2f, 0.16f, 0.4f);
            GunFx.Hop(heart, GunFx.Blade, 0.09f, 0.25f);
            GunFx.Discharge(hero, rules.blast * 0.7f, 10, 0.09f);
            blasts.Add(new Blast { Home = source.Home, At = source.Home.InverseTransformPoint(hero) });
            Took?.Invoke(source);
        }

        /// <param name="dt">Время мира.</param>
        public void Tick(float dt)
        {
            if (!combat.RidesBlade) passed = null;
            else passed = Near(combat.transform.position) ?? passed;
            foreach (Blast blast in blasts) Roll(blast, dt);
            blasts.RemoveAll(blast => blast.Front >= rules.blast);
        }

        /// <summary>Разряд дошёл до врага: тот дёргается и получает урон, как от самой героини.</summary>
        private void Roll(Blast blast, float dt)
        {
            float before = blast.Front;
            blast.Front = Mathf.Min(before + BlastSpeed * dt, rules.blast);
            Vector3 middle = blast.Home.TransformPoint(blast.At);
            if (crowd != null) crowd.Wake(middle - Vector3.forward * 0.05f, middle + Vector3.forward * 0.05f, blast.Front);
            for (int i = EnemyBody.All.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = EnemyBody.All[i];
                if (!enemy.CanBeHit) continue;
                Vector3 off = enemy.transform.position - middle;
                float far = Flat(off);
                if (far < before || far >= blast.Front || Mathf.Abs(off.y) > 3f) continue;
                off.y = 0f;
                if (blast.Arcs++ < MostArcs) GunFx.Hop(middle + Vector3.up * 0.6f, enemy.transform.position + Vector3.up * 1.2f, 0.05f, 0.2f);
                GunFx.Shock(enemy, 0.35f);
                enemy.TakeHit(far > 0.05f ? off / far : combat.transform.forward, rules.damage, 5f, 3.5f, 0.06f);
            }
        }
    }
}
