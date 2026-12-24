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
    /// Карточка ставит эффект на кнопку, та же карточка поднимает его уровень. Любой эффект встаёт на любую кнопку, на одной их не больше двух.
    /// Что эффект делает, живёт в нём самом (Effect), запускает его PlayerEffects. Новый эффект появляется в карточках сам, здесь менять нечего.
    /// </summary>
    public sealed class PlayerUpgrades : MonoBehaviour
    {
        /// <summary>Эффект на кнопке. Нулевой уровень — ещё не стоит.</summary>
        public sealed class Upgrade
        {
            private readonly PlayerEffects effects;

            public readonly PressKey Key;
            public readonly Effect Effect;
            public int Level { get; internal set; }

            internal Upgrade(PlayerEffects effects, PressKey key, Effect effect)
            {
                this.effects = effects;
                Key = key;
                Effect = effect;
            }

            /// <summary>Сколько врагов цепляет одно нажатие на этом уровне.</summary>
            public int CountAt(int level) => effects.Count(Effect, Key, level);
            public override string ToString() => Key.Title() + ": " + Effect.Name.ToLowerInvariant();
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
        [SerializeField, Tooltip("Сколько разных эффектов помещается на одну кнопку")] private int perKey = 2;
        [SerializeField, Tooltip("Сколько раз за вылазку можно сменить все карточки")] private int rerolls = 3;
        [SerializeField, Tooltip("Шанс редкой и легендарной карточки")] private Vector2 rarity = new Vector2(0.25f, 0.05f);

        private readonly List<Upgrade> all = new List<Upgrade>();
        private readonly List<Card> offer = new List<Card>();
        private PlayerVitals vitals;
        private int kills; // с прошлого уровня

        public IReadOnlyList<Upgrade> All => all;
        public int Most => most;
        public int PerKey => perKey;
        /// <summary>Сколько уровней набрано за вылазку.</summary>
        public int Level { get; private set; }
        /// <summary>Сколько из них ещё не потрачено.</summary>
        public int Pending { get; private set; }
        /// <summary>Сколько убийств стоит следующий.</summary>
        public int Cost => Mathf.Max(firstCost + costStep * Level, 1);
        /// <summary>Какая его доля уже набрана, от 0 до 1.</summary>
        public float Share => (float)kills / Cost;
        /// <summary>Качать больше нечего: непотраченных уровней уже хватает на всё, что осталось.</summary>
        public bool IsFull => Pending >= Room();
        /// <summary>Сколько перебросов осталось на вылазку.</summary>
        public int Rerolls { get; private set; }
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
        }

        private void OnEnable()
        {
            EnemyBody.Killed += OnKill;
            if (vitals != null) vitals.Began += Forget;
            BuildSheet.Source = Sheet;
        }

        private void OnDisable()
        {
            EnemyBody.Killed -= OnKill;
            if (vitals != null) vitals.Began -= Forget;
            if (BuildSheet.Source == Sheet) BuildSheet.Source = null;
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
        /// Пока не стоит ничего, все карточки на разные кнопки и с разными эффектами. Дальше хотя бы одна поднимает то, что уже стоит.
        /// </summary>
        private void Draw(List<Upgrade> past)
        {
            List<Upgrade> able = Able();
            Shuffle(able);
            var standing = able.FindAll(u => u.Level > 0);
            for (; past != null && past.Count > 0 && able.Count > choices; past.RemoveAt(past.Count - 1)) able.Remove(past[past.Count - 1]);

            var picked = new List<Upgrade>();
            if (all.Exists(u => u.Level > 0))
            {
                Upgrade raised = able.Find(u => u.Level > 0) ?? (standing.Count > 0 ? standing[0] : null);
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

        /// <summary>Что ещё можно предложить: не докачано, а для нового эффекта на кнопке есть место.</summary>
        private List<Upgrade> Able()
        {
            var able = new List<Upgrade>();
            foreach (Upgrade upgrade in all)
                if (upgrade.Level < most && (upgrade.Level > 0 || On(upgrade.Key) < perKey)) able.Add(upgrade);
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
            card.Upgrade.Level = Mathf.Min(card.Upgrade.Level + card.Gain, most);
            offer.Clear();
            Pending = Mathf.Min(Pending - 1, Room()); // редкие карточки заполняют билд быстрее, чем копятся уровни
        }

        // ───────── Билд ─────────

        /// <summary>Сколько эффектов уже стоит на кнопке.</summary>
        public int On(PressKey key)
        {
            int count = 0;
            foreach (Upgrade upgrade in all)
                if (upgrade.Key == key && upgrade.Level > 0) count++;
            return count;
        }

        /// <summary>Что стоит на кнопке на этом месте: для экрана паузы.</summary>
        private BuildSheet.Effect Sheet(int button, int slot)
        {
            foreach (Upgrade upgrade in all)
            {
                if ((int)upgrade.Key != button || upgrade.Level == 0 || slot-- > 0) continue;
                return new BuildSheet.Effect
                {
                    Name = upgrade.Effect.Name, About = upgrade.Effect.Line, Level = upgrade.Level, Most = most,
                    Count = upgrade.CountAt(upgrade.Level), Next = upgrade.Level < most ? upgrade.CountAt(upgrade.Level + 1) : 0,
                };
            }
            return null;
        }

        /// <summary>Ставит уровень сразу, для проб: в игре это список на F7. false — на кнопке уже нет места.</summary>
        public bool Put(Upgrade upgrade, int level)
        {
            if (level > 0 && upgrade.Level == 0 && On(upgrade.Key) >= perKey) return false;
            upgrade.Level = Mathf.Clamp(level, 0, most);
            offer.Clear();
            Pending = Mathf.Min(Pending, Room());
            return true;
        }

        /// <summary>Новая вылазка: всё сначала.</summary>
        private void Forget()
        {
            foreach (Upgrade upgrade in all) upgrade.Level = 0;
            offer.Clear();
            kills = Level = Pending = 0;
            Rerolls = rerolls;
        }

        /// <summary>Сколько уровней ещё можно вложить.</summary>
        private int Room()
        {
            int room = 0;
            foreach (PressKey key in PressKeys.All)
            {
                int free = perKey, fresh = 0;
                foreach (Upgrade upgrade in all)
                {
                    if (upgrade.Key != key) continue;
                    if (upgrade.Level == 0)
                    {
                        fresh++;
                        continue;
                    }
                    free--;
                    room += most - upgrade.Level;
                }
                room += Mathf.Clamp(free, 0, fresh) * most;
            }
            return room;
        }
    }
}
