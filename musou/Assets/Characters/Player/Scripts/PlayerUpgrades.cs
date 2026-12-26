using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Musou
{
    public enum UpgradeRarity { Common, Rare, Legendary }

    /// <summary>
    /// Уровни за убийства и билд на одну вылазку. Диздок, «Усиления в забеге».
    /// Уровни копятся, тратит их игрок сам: окно с выбором показывает UpgradeMenu.
    /// Карточка ставит эффект на кнопку, та же карточка поднимает его уровень. Любой эффект встаёт на любую кнопку, место на кнопке одно: занята — другие для неё не выпадают.
    /// Что эффект делает, живёт в нём самом (Effect), запускает его PlayerEffects. Новый эффект появляется в карточках сам, здесь менять нечего.
    /// Пассивные (Passive) на кнопку не ставятся: одна карточка на всех, места не занимает.
    /// У эффекта бывает вторая карточка (Effect.Extra): выпадает, пока он стоит на кнопке, качается отдельно и места на кнопке не занимает.
    /// Эффекты выпадают раз в несколько уровней (effectEvery), между ними простые карточки (Perk). Их слова и числа в PlayerPerks.
    /// </summary>
    public sealed class PlayerUpgrades : MonoBehaviour
    {
        /// <summary>Эффект на кнопке, его вторая карточка или пассивный. Нулевой уровень — ещё не стоит.</summary>
        public sealed class Upgrade
        {
            private readonly PlayerEffects effects;

            /// <summary>У пассивного ничего не значит.</summary>
            public readonly PressKey Key;
            public readonly Effect Effect;
            /// <summary>Это вторая карточка, и вот чья. У самого эффекта пусто.</summary>
            public readonly Upgrade Main;
            /// <summary>Вторая карточка этого эффекта. Пусто — её нет.</summary>
            public readonly Upgrade Extra;
            public int Level { get; internal set; }

            internal Upgrade(PlayerEffects effects, PressKey key, Effect effect, Upgrade main = null)
            {
                this.effects = effects;
                Key = key;
                Effect = effect;
                Main = main;
                if (main == null && effect.Extra != null) Extra = new Upgrade(effects, key, effect, this);
            }

            /// <summary>Пассивный: кнопки и эффекта у него нет. У остальных пусто.</summary>
            public readonly Passive Passive;

            internal Upgrade(PlayerEffects effects, Passive passive)
            {
                this.effects = effects;
                Passive = passive;
            }

            /// <summary>Простая карточка: ни кнопки, ни эффекта. У остальных пусто.</summary>
            public readonly Perk Perk;

            internal Upgrade(Perk perk) => Perk = perk;

            /// <summary>Что написано на клавише карточки. У простой клавиши нет.</summary>
            public string Title => Perk != null ? "" : Passive != null ? "Пассивно" : Key.Title();
            public string Name => Perk != null ? Perk.Name : Passive != null ? Passive.Name : Main != null ? Effect.Extra.Name : Effect.Name;
            public string Line => Perk != null ? Perk.Line : Passive != null ? Passive.Line : Main != null ? Effect.Extra.Line : Effect.Line;

            /// <summary>Число на карточке: сколько врагов цепляет одно нажатие на этом уровне, а у второй карточки сколько снарядов.</summary>
            public int CountAt(int level) => Perk != null ? level : Passive != null ? Passive.Count(level) + (level > 0 && Passive.CountsEnemies ? effects.Grip : 0) : Main != null ? Effect.Extra.Many(Key, level) : effects.Count(Effect, Key, Key, level, level > 0 && Extra != null ? Extra.Level : 0);

            /// <summary>Слово после числа: «врагов», «ядра», «нажатия».</summary>
            public string Word(int count)
            {
                if (Passive != null) return Passive.Word(count);
                return Main != null ? Effect.Extra.Word(count) : Words.Many(count, "враг", "врага", "врагов");
            }

            /// <summary>Было и стало, как на карточке: «3 → 5 врагов», «+0,5 → +1 м». Пусто — числа у неё нет.</summary>
            public string Change(int from, int to) => Perk != null ? Perk.Change(from, to) : CountAt(from) + " → " + CountAt(to) + " <size=56%>" + Word(CountAt(to));

            public override string ToString() => (Perk != null ? "" : Title + ": ") + Name.ToLowerInvariant();
        }

        /// <summary>То, что лежит перед игроком: усиление и сколько уровней оно даст сразу.</summary>
        public sealed class Card
        {
            public readonly Upgrade Upgrade;
            public readonly UpgradeRarity Rarity;
            public int Gain => 1 + (int)Rarity;

            internal Card(Upgrade upgrade, UpgradeRarity rarity)
            {
                Upgrade = upgrade;
                Rarity = rarity;
            }
        }

        [Header("Уровни, в убийствах")]
        [SerializeField, Tooltip("Сколько стоит первый")] private int firstCost = 100;
        [SerializeField, Tooltip("На сколько дороже каждый следующий")] private int costStep = 25;
        [SerializeField, Tooltip("Считать и снесённых телом на «Пуле». Выключено по той же причине, что и у материальности: иначе лучшей тактикой станет бег кругами")] private bool countsRam;

        [Header("Карточки")]
        [SerializeField, Tooltip("До какого уровня качается каждая")] private int most = 5;
        [SerializeField, Tooltip("Из скольких выбирает игрок")] private int choices = 3;
        [SerializeField, Tooltip("Сколько разных эффектов помещается на одну кнопку")] private int perKey = 1;
        [SerializeField, Tooltip("Сколько раз за вылазку можно сменить все карточки")] private int rerolls = 3;
        [SerializeField, Tooltip("Шанс редкой и легендарной карточки. Простых не касается: они всегда дают один раз")] private Vector2 rarity = new Vector2(0.25f, 0.05f);
        [SerializeField, Tooltip("Эффекты выпадают раз в столько уровней, начиная с первого, а между ними простые карточки. 1 — всегда эффекты")] private int effectEvery = 4;
        [SerializeField, Range(0f, 1f), Tooltip("Простая карточка, которую берут один раз, выпадает реже остальных: какая доля от обычного")] private float onceShare = 0.35f;

        private readonly List<Upgrade> all = new List<Upgrade>(), extras = new List<Upgrade>(), passives = new List<Upgrade>(), perks = new List<Upgrade>();
        private readonly List<Card> offer = new List<Card>();
        private PlayerVitals vitals;
        private PlayerPerks simple;
        private int kills; // с прошлого уровня
        private int spent; // сколько выборов уже сделано
        private int extraRerolls;

        /// <summary>Эффекты на кнопках, без вторых карточек.</summary>
        public IReadOnlyList<Upgrade> All => all;
        /// <summary>Вторые карточки.</summary>
        public IReadOnlyList<Upgrade> Extras => extras;
        /// <summary>Пассивные.</summary>
        public IReadOnlyList<Upgrade> Passives => passives;
        /// <summary>Простые карточки.</summary>
        public IReadOnlyList<Upgrade> Perks => perks;
        public int Most => most;
        /// <summary>До какого уровня качается эта.</summary>
        public int MostOf(Upgrade upgrade) => upgrade.Perk != null && upgrade.Perk.Once ? 1 : most;
        /// <summary>Сейчас очередь эффектов, а не простых карточек.</summary>
        public bool IsEffectTurn => effectEvery <= 1 || spent % effectEvery == 0;
        public int PerKey => perKey;
        /// <summary>Сколько уровней набрано за вылазку.</summary>
        public int Level { get; private set; }
        /// <summary>Сколько из них ещё не потрачено.</summary>
        public int Pending { get; private set; }
        /// <summary>Сколько убийств стоит следующий.</summary>
        public int Cost => Mathf.Max(firstCost + costStep * Level - Cheaper, 1);
        /// <summary>«Опыт»: каждый уровень дешевле на столько убийств. Ставит PlayerPerks.</summary>
        public int Cheaper { get; set; }
        /// <summary>Какая его доля уже набрана, от 0 до 1.</summary>
        public float Share => (float)kills / Cost;
        /// <summary>Качать больше нечего: непотраченных уровней уже хватает на всё, что осталось.</summary>
        public bool IsFull => Pending >= Room();
        /// <summary>Сколько перебросов осталось на вылазку.</summary>
        public int Rerolls { get; private set; }
        /// <summary>Сколько их на вылазку без прибавки.</summary>
        public int OwnRerolls => rerolls;
        /// <summary>Прибавка к ним. Ставит модуль базы, см. BaseGear.</summary>
        public int ExtraRerolls
        {
            get => extraRerolls;
            set
            {
                Rerolls = Mathf.Max(Rerolls + value - extraRerolls, 0);
                extraRerolls = value;
            }
        }
        /// <summary>Есть и переброс, и на что менять.</summary>
        public bool CanReroll => Rerolls > 0 && Pending > 0 && Able().Count > choices;

        /// <summary>Стало одним уровнем больше.</summary>
        public event Action Gained;

        private void Awake()
        {
            vitals = GetComponent<PlayerVitals>();
            Rerolls = rerolls;
            var effects = GetComponent<PlayerEffects>();
            foreach (Effect effect in effects.All)
                foreach (PressKey key in PressKeys.All) all.Add(new Upgrade(effects, key, effect));
            foreach (Upgrade upgrade in all)
                if (upgrade.Extra != null) extras.Add(upgrade.Extra);
            foreach (Passive passive in effects.Passives) passives.Add(new Upgrade(effects, passive));
            simple = GetComponent<PlayerPerks>();
            if (simple == null) return;
            foreach (Perk perk in simple.All) perks.Add(new Upgrade(perk));
        }

        private void OnEnable()
        {
            EnemyBody.Killed += OnKill;
            if (vitals != null) vitals.Began += Forget;
            BuildSheet.Source = Sheet;
            BuildSheet.Passive = Passively;
            BuildSheet.Simple = Simply;
        }

        private void OnDisable()
        {
            EnemyBody.Killed -= OnKill;
            if (vitals != null) vitals.Began -= Forget;
            if (BuildSheet.Source == Sheet) BuildSheet.Source = null;
            if (BuildSheet.Passive == Passively) BuildSheet.Passive = null;
            if (BuildSheet.Simple == Simply) BuildSheet.Simple = null;
        }

        private void OnKill(EnemyBody enemy)
        {
            if (IsFull || (enemy.KilledBy == HitBy.Body && !countsRam)) return;
            if (++kills >= Cost) Gain();
        }

        /// <summary>Набран уровень. Для проб зовут и просто так, без убийств: в игре это F4.</summary>
        public void Gain()
        {
            if (IsFull) return;
            kills = 0;
            Level++;
            Pending++;
            Gained?.Invoke();
        }

        // ───────── Раздача ─────────

        /// <summary>Из чего выбирать за один уровень. Пока не выбрали, карточки те же: закрыть и открыть окно ничего не перетасует.</summary>
        public IReadOnlyList<Card> Offer()
        {
            if (Pending > 0 && offer.Count == 0) Draw(null);
            return offer;
        }

        /// <summary>Меняет все карточки на новые. Прежние не вернутся, пока есть из чего выбирать.</summary>
        public bool Reroll()
        {
            if (!CanReroll) return false;
            Rerolls--;
            var past = new List<Upgrade>();
            foreach (Card card in offer) past.Add(card.Upgrade);
            offer.Clear();
            Draw(past);
            return true;
        }

        /// <summary>
        /// Пока не стоит ничего, все карточки на разные кнопки и с разными эффектами. Дальше хотя бы одна поднимает то, что уже стоит на кнопках:
        /// сам эффект или его вторую карточку. Там всё докачано — пассивный. На первый выбор пассивные не выпадают: он весь про кнопки.
        /// </summary>
        private void Draw(List<Upgrade> past)
        {
            List<Upgrade> able = Able();
            if (able.Count > 0 && able[0].Perk != null)
            {
                DrawSimple(able, past);
                return;
            }
            bool first = !able.Exists(Raises) && !all.Exists(u => u.Level > 0);
            if (first) able.RemoveAll(u => u.Passive != null);
            // Карточка у пассивного одна, а у эффекта их столько, сколько свободных кнопок. Кладём столько же, чтобы выпадал не реже.
            int copies = Mathf.Max(Array.FindAll(PressKeys.All, key => On(key) < perKey).Length, 1);
            if (!first)
                foreach (Upgrade passive in passives)
                    for (int i = 1; i < copies && able.Contains(passive); i++) able.Insert(0, passive);
            Shuffle(able);
            var standing = able.FindAll(Raises);
            int kinds = able.Count - (first ? 0 : passives.FindAll(able.Contains).Count * (copies - 1));
            for (; past != null && past.Count > 0 && kinds > choices; past.RemoveAt(past.Count - 1))
            {
                Upgrade old = past[past.Count - 1];
                if (able.RemoveAll(u => u == old) > 0) kinds--;
            }

            var picked = new List<Upgrade>();
            if (!first)
            {
                Upgrade raised = able.Find(OnKey) ?? standing.Find(OnKey) ?? able.Find(Raises) ?? (standing.Count > 0 ? standing[0] : null);
                if (raised != null) picked.Add(raised);
            }
            else
            {
                Fill(able, picked, u => !picked.Exists(p => p.Key == u.Key || p.Effect == u.Effect));
                Fill(able, picked, u => !picked.Exists(p => p.Key == u.Key)); // эффектов меньше трёх
            }
            Fill(able, picked, u => true);
            Shuffle(picked);
            foreach (Upgrade upgrade in picked) offer.Add(new Card(upgrade, Roll(most - upgrade.Level)));
        }

        /// <summary>Простые: три любые разные. Прежние после переброса не возвращаются, пока есть из чего выбирать.</summary>
        private void DrawSimple(List<Upgrade> able, List<Upgrade> past)
        {
            for (; past != null && past.Count > 0 && able.Count > choices; past.RemoveAt(past.Count - 1)) able.Remove(past[past.Count - 1]);
            while (offer.Count < choices && able.Count > 0)
            {
                float whole = 0f;
                foreach (Upgrade upgrade in able) whole += Weight(upgrade);
                float at = Random.value * whole;
                int pick = 0;
                while (pick < able.Count - 1 && (at -= Weight(able[pick])) >= 0f) pick++;
                offer.Add(new Card(able[pick], UpgradeRarity.Common));
                able.RemoveAt(pick);
            }
        }

        private float Weight(Upgrade upgrade) => upgrade.Perk.Once ? Mathf.Max(onceShare, 0.001f) : 1f;

        /// <summary>Поднимает то, что уже стоит.</summary>
        private static bool Raises(Upgrade upgrade) => upgrade.Level > 0 || upgrade.Main != null;
        private static bool OnKey(Upgrade upgrade) => upgrade.Passive == null && Raises(upgrade);

        private void Fill(List<Upgrade> from, List<Upgrade> picked, Predicate<Upgrade> fits)
        {
            foreach (Upgrade upgrade in from)
            {
                if (picked.Count >= choices) return;
                if (!picked.Contains(upgrade) && fits(upgrade)) picked.Add(upgrade);
            }
        }

        private static void Shuffle(List<Upgrade> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int other = Random.Range(0, i + 1);
                (list[i], list[other]) = (list[other], list[i]);
            }
        }

        /// <summary>Что можно предложить на этом уровне: эффекты или простые, чья сейчас очередь. Своих не осталось — берём других, чтобы уровень не пропал.</summary>
        private List<Upgrade> Able()
        {
            List<Upgrade> own = IsEffectTurn ? AbleEffects() : AblePerks();
            return own.Count > 0 ? own : IsEffectTurn ? AblePerks() : AbleEffects();
        }

        private List<Upgrade> AblePerks() => perks.FindAll(u => u.Level < MostOf(u) && u.Perk.Drops);

        /// <summary>Эффекты: не докачано, для нового на кнопке есть место, а для второй карточки уже стоит её эффект.</summary>
        private List<Upgrade> AbleEffects()
        {
            var able = new List<Upgrade>();
            foreach (Upgrade upgrade in all)
                if (upgrade.Level < most && (upgrade.Level > 0 || On(upgrade.Key) < perKey)) able.Add(upgrade);
            foreach (Upgrade extra in extras)
                if (extra.Level < most && extra.Main.Level > 0) able.Add(extra);
            foreach (Upgrade passive in passives)
                if (passive.Level < most) able.Add(passive);
            return able;
        }

        /// <summary>Редкость. room — сколько уровней осталось до потолка: легендарную ради одного уровня не предлагаем.</summary>
        private UpgradeRarity Roll(int room)
        {
            float chance = Random.value;
            var rolled = chance < rarity.y ? UpgradeRarity.Legendary : chance < rarity.y + rarity.x ? UpgradeRarity.Rare : UpgradeRarity.Common;
            return (UpgradeRarity)Mathf.Min((int)rolled, room - 1);
        }

        /// <summary>Потратить уровень на одну из предложенных.</summary>
        public void Take(Card card)
        {
            if (Pending <= 0 || !offer.Contains(card)) return;
            card.Upgrade.Level = Mathf.Min(card.Upgrade.Level + card.Gain, MostOf(card.Upgrade));
            spent++;
            Tell();
            offer.Clear();
            Pending = Mathf.Min(Pending - 1, Room()); // редкие карточки заполняют билд быстрее, чем копятся уровни
        }

        /// <summary>Уровни простых карточек поменялись: прибавки доходят до тех, кто их исполняет.</summary>
        private void Tell()
        {
            if (simple == null) return;
            foreach (Upgrade upgrade in perks) upgrade.Perk.Level = upgrade.Level;
            simple.Spread();
        }

        // ───────── Билд ─────────

        /// <summary>Взятые простые карточки одной строкой: для экрана паузы. Число — сколько раз взята.</summary>
        private string Simply()
        {
            var words = new System.Text.StringBuilder();
            foreach (Upgrade upgrade in perks)
            {
                if (upgrade.Level == 0) continue;
                words.Append(words.Length == 0 ? "" : "    ").Append(upgrade.Name.Replace(' ', '\u00A0'));
                if (!upgrade.Perk.Once) words.Append("\u00A0<b>").Append(upgrade.Level).Append("</b>");
            }
            return words.ToString();
        }

        /// <summary>Сколько эффектов уже стоит на кнопке.</summary>
        public int On(PressKey key)
        {
            int count = 0;
            foreach (Upgrade upgrade in all)
                if (upgrade.Key == key && upgrade.Level > 0) count++;
            return count;
        }

        /// <summary>Взятый пассивный номер slot: для экрана паузы.</summary>
        private BuildSheet.Effect Passively(int slot)
        {
            foreach (Upgrade upgrade in passives)
            {
                if (upgrade.Level == 0 || slot-- > 0) continue;
                int count = upgrade.CountAt(upgrade.Level);
                return new BuildSheet.Effect { Name = upgrade.Name, About = upgrade.Passive.Note(upgrade.Level), Level = upgrade.Level, Most = most, Count = count, Unit = upgrade.Word(count), Next = upgrade.Level < most ? upgrade.CountAt(upgrade.Level + 1) : 0 };
            }
            return null;
        }

        /// <summary>Что стоит на кнопке на этом месте: для экрана паузы.</summary>
        private BuildSheet.Effect Sheet(int button, int slot)
        {
            foreach (Upgrade upgrade in all)
            {
                if ((int)upgrade.Key != button || upgrade.Level == 0 || slot-- > 0) continue;
                var effect = new BuildSheet.Effect
                {
                    Name = upgrade.Name, About = upgrade.Line, Level = upgrade.Level, Most = most,
                    Count = upgrade.CountAt(upgrade.Level), Next = upgrade.Level < most ? upgrade.CountAt(upgrade.Level + 1) : 0,
                };
                Upgrade extra = upgrade.Extra;
                if (extra != null && extra.Level > 0) effect.Unit = BuildSheet.UnitOf(button, effect) + "\n<b>" + extra.CountAt(extra.Level) + "</b> " + extra.Word(extra.CountAt(extra.Level));
                return effect;
            }
            return null;
        }

        /// <summary>Ставит уровень сразу, для проб: в игре это список на F7. false — на кнопке уже нет места, а для второй карточки ещё нет её эффекта.</summary>
        public bool Put(Upgrade upgrade, int level)
        {
            if (level > 0 && upgrade.Passive == null && upgrade.Perk == null && (upgrade.Main != null ? upgrade.Main.Level == 0 : upgrade.Level == 0 && On(upgrade.Key) >= perKey)) return false;
            upgrade.Level = Mathf.Clamp(level, 0, MostOf(upgrade));
            if (upgrade.Perk != null) Tell();
            if (level <= 0 && upgrade.Extra != null) upgrade.Extra.Level = 0;
            offer.Clear();
            Pending = Mathf.Min(Pending, Room());
            return true;
        }

        /// <summary>Новая вылазка: всё сначала.</summary>
        private void Forget()
        {
            foreach (Upgrade upgrade in all) upgrade.Level = 0;
            foreach (Upgrade extra in extras) extra.Level = 0;
            foreach (Upgrade passive in passives) passive.Level = 0;
            foreach (Upgrade perk in perks) perk.Level = 0;
            Tell();
            offer.Clear();
            kills = Level = Pending = spent = 0;
            Rerolls = rerolls + extraRerolls;
        }

        /// <summary>Сколько уровней ещё можно вложить.</summary>
        private int Room()
        {
            int room = 0;
            foreach (Upgrade passive in passives) room += most - passive.Level;
            foreach (Upgrade perk in perks)
                if (perk.Perk.Drops) room += MostOf(perk) - perk.Level;
            foreach (PressKey key in PressKeys.All)
            {
                int free = perKey, fresh = 0, second = 0; // second — у скольких из ещё не стоящих есть вторая карточка
                foreach (Upgrade upgrade in all)
                {
                    if (upgrade.Key != key) continue;
                    if (upgrade.Level == 0)
                    {
                        fresh++;
                        if (upgrade.Extra != null) second++;
                        continue;
                    }
                    free--;
                    room += most - upgrade.Level;
                    if (upgrade.Extra != null) room += most - upgrade.Extra.Level;
                }
                room += (Mathf.Clamp(free, 0, fresh) + Mathf.Clamp(free, 0, second)) * most;
            }
            return room;
        }
    }
}
