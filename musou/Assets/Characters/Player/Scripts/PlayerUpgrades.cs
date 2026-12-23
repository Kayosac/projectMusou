using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Musou
{
    public enum UpgradeKind
    {
        // Приёмы Цубаки.
        Glance, Carousel, Toss, Guillotine, Draft, Pins,
        // Числа, общие для неё и роботов.
        Reach, Refill, Bond, Double, Luck,
        // Роботы.
        RobotGun, RobotSaw,
    }

    public enum UpgradeRarity { Common, Rare, Legendary }

    /// <summary>
    /// Уровни за убийства и билд на одну вылазку. Диздок, раздел «Карточки уровней».
    /// Уровни копятся, тратит их игрок сам: окно с выбором показывает UpgradeMenu.
    /// Карточки трёх видов. Приём качает конкретный удар героини. Число действует на всё сразу, и мест под числа только четыре.
    /// Робот попадает в карточки, только когда его уже дали за испытание (PlayerRobots).
    /// Само усиление применяет тот, кого оно касается, и берёт отсюда готовое значение: PlayerCombat, KatanaFlight, SwordTrail, PlayerRam,
    /// PlayerCharges, PlayerVitals. «Двойной удар» живёт в EnemyBody.TakeHit, поэтому сработает и у роботов.
    /// Новая карточка: значение в UpgradeKind, строка в Awake и свойство рядом с остальными.
    /// </summary>
    public sealed class PlayerUpgrades : MonoBehaviour
    {
        /// <summary>Строчка на карточке: что меняется и сколько это на каждом уровне.</summary>
        public sealed class Stat
        {
            public readonly string What;
            public readonly Func<int, string> At;

            internal Stat(string what, Func<int, string> at)
            {
                What = what;
                At = at;
            }
        }

        public sealed class Upgrade
        {
            public readonly UpgradeKind Kind;
            public readonly string Name;
            /// <summary>Число, а не приём: занимает одно из четырёх мест.</summary>
            public readonly bool IsNumber;
            public readonly Stat[] Stats;
            /// <summary>Есть только у робота: что он делает, сам и на ПКМ. Это показывает окно, когда робота выбирают за испытание.</summary>
            public readonly string[] About;
            public bool IsRobot => About != null;
            /// <summary>Робот уже летает рядом. Приёмы и числа есть всегда.</summary>
            public bool IsFound { get; internal set; }
            public int Level { get; internal set; }

            internal Upgrade(UpgradeKind kind, string name, bool isNumber, Stat[] stats, string[] about = null)
            {
                About = about;
                IsFound = about == null;
                Kind = kind;
                Name = name;
                IsNumber = isNumber;
                Stats = stats;
            }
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
        [SerializeField, Tooltip("Считать и снесённых телом на «Пуле». Выключено по той же причине, что и у материальности: иначе лучшей тактикой станет бег кругами. Сбитых ими по цепочке считает всегда")] private bool countsRam;

        [Header("Карточки")]
        [SerializeField, Tooltip("До какого уровня качается каждая")] private int most = 5;
        [SerializeField, Tooltip("Из скольких выбирает игрок")] private int choices = 3;
        [SerializeField, Tooltip("Сколько разных чисел помещается в билд")] private int numberSlots = 4;
        [SerializeField, Tooltip("Сколько раз за вылазку можно сменить все карточки")] private int rerolls = 3;
        [SerializeField, Tooltip("Шанс редкой и легендарной карточки без «Удачи»")] private Vector2 rarity = new Vector2(0.25f, 0.05f);

        [Header("Приёмы: прибавка за уровень. Отскоки, призрачные катаны и цепочка кеглей растут по одному")]
        [SerializeField, Tooltip("«Карусель»: пуль")] private int carouselBullets = 2;
        [SerializeField, Tooltip("«Карусель»: круг шире, доля")] private float carouselWide = 0.15f;
        [SerializeField, Tooltip("«Гильотина»: волна, м")] private float wave = 3f;
        [SerializeField, Tooltip("«Сквозняк»: полоса шире и длиннее, доли")] private Vector2 draft = new Vector2(0.2f, 0.1f);

        [Header("Числа: прибавка за уровень, доля")]
        [SerializeField, Tooltip("«Размах»: клинок, взрывы и круги достают дальше")] private float reach = 0.1f;
        [SerializeField, Tooltip("«Быстрые руки»: заряды возвращаются быстрее")] private float refill = 0.25f;
        [SerializeField, Tooltip("«Крепкая связь»: убийство даёт больше материальности")] private float bond = 0.2f;
        [SerializeField, Tooltip("«Двойной удар»: шанс")] private float twice = 0.1f;
        [SerializeField, Tooltip("«Удача»: к шансу редкой и легендарной карточки")] private Vector2 luck = new Vector2(0.05f, 0.02f);

        [Header("Роботы: прибавка за уровень, доля")]
        [SerializeField, Tooltip("Робот делает всё быстрее")] private float robot = 0.25f;

        private readonly List<Upgrade> all = new List<Upgrade>();
        private readonly List<Card> offer = new List<Card>();
        private PlayerVitals vitals;
        private PlayerCharges charges;
        private int kills; // с прошлого уровня

        public IReadOnlyList<Upgrade> All => all;
        public int Most => most;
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

        // ───────── Что получилось. Проценты складываются, а не перемножаются ─────────

        /// <summary>«Не глядя»: сколько раз пуля отскакивает.</summary>
        public int Bounces => LevelOf(UpgradeKind.Glance);
        /// <summary>«Карусель»: сколько пуль сверх обычных и во сколько раз шире круг.</summary>
        public int CarouselBullets => carouselBullets * LevelOf(UpgradeKind.Carousel);
        public float CarouselWide => 1f + carouselWide * LevelOf(UpgradeKind.Carousel) + reach * LevelOf(UpgradeKind.Reach);
        /// <summary>«Бросок»: сколько призрачных катан летит рядом.</summary>
        public int Ghosts => LevelOf(UpgradeKind.Toss);
        /// <summary>«Гильотина»: длина волны, м.</summary>
        public float Wave => wave * LevelOf(UpgradeKind.Guillotine);
        /// <summary>«Сквозняк»: во сколько раз шире и длиннее.</summary>
        public float DraftWide => 1f + draft.x * LevelOf(UpgradeKind.Draft) + reach * LevelOf(UpgradeKind.Reach);
        public float DraftLong => 1f + draft.y * LevelOf(UpgradeKind.Draft);
        /// <summary>Кегли: сколько ещё врагов по цепочке валит один сбитый.</summary>
        public int Chain => LevelOf(UpgradeKind.Pins);
        /// <summary>«Размах»: во сколько раз дальше достают клинок, взрывы, круги и роботы.</summary>
        public float Reach => 1f + reach * LevelOf(UpgradeKind.Reach);
        /// <summary>«Быстрые руки»: во сколько раз быстрее возвращаются заряды.</summary>
        public float Refill => 1f + refill * LevelOf(UpgradeKind.Refill);
        /// <summary>«Крепкая связь»: во сколько раз больше материальности даёт убийство.</summary>
        public float Bond => 1f + bond * LevelOf(UpgradeKind.Bond);
        /// <summary>Робот: во сколько раз он быстрее только что полученного.</summary>
        public float RobotSpeed(UpgradeKind kind) => 1f + robot * LevelOf(kind);

        /// <summary>Стало одним уровнем больше.</summary>
        public event Action Gained;

        private void Awake()
        {
            vitals = GetComponent<PlayerVitals>();
            charges = GetComponent<PlayerCharges>();
            Rerolls = rerolls;

            Move(UpgradeKind.Glance, "Не глядя", new Stat("Отскоков у пули", Count(1)));
            Move(UpgradeKind.Carousel, "Карусель", new Stat("Пуль в круге", level => (6 + carouselBullets * level).ToString()), new Stat("Круг шире", Percent(carouselWide)));
            Move(UpgradeKind.Toss, "Бросок", new Stat("Призрачных катан", Count(1)));
            Move(UpgradeKind.Guillotine, "Гильотина", new Stat("Волна вперёд", level => Number(wave * level) + "\u00A0м"));
            Move(UpgradeKind.Draft, "Сквозняк", new Stat("Полоса шире", Percent(draft.x)), new Stat("Полоса длиннее", Percent(draft.y)));
            Move(UpgradeKind.Pins, "Кегли", new Stat("Сбитый валит ещё", Count(1)));

            Sum(UpgradeKind.Reach, "Размах", new Stat("Клинок, взрывы, круги, роботы", Percent(reach)));
            if (charges != null) Sum(UpgradeKind.Refill, "Быстрые руки", new Stat("Заряд возвращается за", level => Number(charges.RefillTime / (1f + refill * level)) + "\u00A0с"));
            if (vitals != null) Sum(UpgradeKind.Bond, "Крепкая связь", new Stat("Материальность за убийство", Percent(bond)));
            Sum(UpgradeKind.Double, "Двойной удар", new Stat("Шанс двойного урона", level => Number(100f * twice * level) + "%"));
            Sum(UpgradeKind.Luck, "Удача", new Stat("Редкая карточка", level => Number(100f * (rarity.x + luck.x * level)) + "%"), new Stat("Легендарная", level => Number(100f * (rarity.y + luck.y * level)) + "%"));

            Robot(UpgradeKind.RobotGun, "Пулемёт", "Косит дальних очередями", "Вся очередь в твою цель", new Stat("Стреляет чаще", Percent(robot)));
            Robot(UpgradeKind.RobotSaw, "Пила", "Кружит чуть дальше клинка", "Летит вперёд и возвращается", new Stat("Пилит чаще", Percent(robot)));
        }

        private void Move(UpgradeKind kind, string title, params Stat[] stats) => all.Add(new Upgrade(kind, title, false, stats));
        private void Sum(UpgradeKind kind, string title, params Stat[] stats) => all.Add(new Upgrade(kind, title, true, stats));
        private void Robot(UpgradeKind kind, string title, string alone, string volley, params Stat[] stats) => all.Add(new Upgrade(kind, title, false, stats, new[] { alone, volley }));

        /// <summary>Робота дали: с этого мига его карточки выпадают наравне с остальными.</summary>
        public void Find(UpgradeKind kind)
        {
            foreach (Upgrade upgrade in all)
                if (upgrade.Kind == kind) upgrade.IsFound = true;
        }

        private void OnEnable()
        {
            EnemyBody.Killed += OnKill;
            if (vitals != null) vitals.Began += Forget;
            Apply();
        }

        private void OnDisable()
        {
            EnemyBody.Killed -= OnKill;
            if (vitals != null) vitals.Began -= Forget;
            EnemyBody.DoubleChance = 0f;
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

        private void Draw(List<Upgrade> past)
        {
            List<Upgrade> able = Able();
            for (; past != null && past.Count > 0 && able.Count > choices; past.RemoveAt(past.Count - 1)) able.Remove(past[past.Count - 1]);
            while (able.Count > choices) able.RemoveAt(Random.Range(0, able.Count));
            foreach (Upgrade upgrade in able) offer.Add(new Card(upgrade, Roll(most - upgrade.Level)));
        }

        /// <summary>Что ещё можно предложить: не докачано, а для чисел есть место.</summary>
        private List<Upgrade> Able()
        {
            var able = new List<Upgrade>();
            int free = numberSlots - Numbers();
            foreach (Upgrade upgrade in all)
                if (upgrade.IsFound && upgrade.Level < most && (!upgrade.IsNumber || upgrade.Level > 0 || free > 0)) able.Add(upgrade);
            return able;
        }

        /// <summary>Редкость. room — сколько уровней осталось до потолка: легендарную ради одного уровня не предлагаем.</summary>
        private UpgradeRarity Roll(int room)
        {
            int lucky = LevelOf(UpgradeKind.Luck);
            float chance = Random.value, legendary = rarity.y + luck.y * lucky, rare = rarity.x + luck.x * lucky;
            var rolled = chance < legendary ? UpgradeRarity.Legendary : chance < legendary + rare ? UpgradeRarity.Rare : UpgradeRarity.Common;
            return (UpgradeRarity)Mathf.Min((int)rolled, room - 1);
        }

        /// <summary>Потратить уровень на одну из предложенных.</summary>
        public void Take(Card card)
        {
            if (Pending <= 0 || !offer.Contains(card)) return;
            card.Upgrade.Level = Mathf.Min(card.Upgrade.Level + card.Gain, most);
            offer.Clear();
            Pending = Mathf.Min(Pending - 1, Room()); // редкие карточки заполняют билд быстрее, чем копятся уровни
            Apply();
        }

        /// <summary>Новая вылазка: всё сначала.</summary>
        private void Forget()
        {
            foreach (Upgrade upgrade in all)
            {
                upgrade.Level = 0;
                upgrade.IsFound = !upgrade.IsRobot;
            }
            offer.Clear();
            kills = Level = Pending = 0;
            Rerolls = rerolls;
            Apply();
        }

        private void Apply() => EnemyBody.DoubleChance = twice * LevelOf(UpgradeKind.Double);

        public int LevelOf(UpgradeKind kind)
        {
            foreach (Upgrade upgrade in all)
                if (upgrade.Kind == kind) return upgrade.Level;
            return 0;
        }

        /// <summary>Сколько мест под числа уже занято.</summary>
        private int Numbers()
        {
            int taken = 0;
            foreach (Upgrade upgrade in all)
                if (upgrade.IsNumber && upgrade.Level > 0) taken++;
            return taken;
        }

        /// <summary>Сколько уровней ещё можно вложить.</summary>
        private int Room()
        {
            int room = 0, free = numberSlots - Numbers();
            foreach (Upgrade upgrade in all)
                if (upgrade.IsFound && (!upgrade.IsNumber || upgrade.Level > 0 || free-- > 0)) room += most - upgrade.Level;
            return room;
        }

        private static Func<int, string> Count(int step) => level => (step * level).ToString();
        private static Func<int, string> Percent(float step) => level => (level > 0 ? "+" : "") + Number(100f * step * level) + "%";
        private static string Number(float value) => value.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');
    }
}
