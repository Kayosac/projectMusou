using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Musou
{
    /// <summary>Простая карточка: одна вещь и одно число, без кнопки и без эффекта. Числа берёт у PlayerPerks.</summary>
    public sealed class Perk
    {
        public readonly string Name;
        /// <summary>Что она даёт, одной строкой для карточки.</summary>
        public readonly string Line;
        /// <summary>Берётся один раз и выпадает реже.</summary>
        public readonly bool Once;
        private readonly Func<int, float> number;
        private readonly Func<float, string> unit;
        private readonly Func<bool> when;
        private readonly string sign;
        private readonly bool fresh;

        /// <summary>Сколько раз её взяли. Ставит PlayerUpgrades.</summary>
        public int Level { get; internal set; }
        /// <summary>Может ли сейчас выпасть.</summary>
        public bool Drops => when == null || when();

        internal Perk(string name, string line)
        {
            Name = name;
            Line = line;
            Once = true;
        }

        /// <param name="number">Число на этом уровне. На нулевом то, что у неё есть и без карточки.</param>
        /// <param name="unit">Слово после числа.</param>
        /// <param name="sign">Плюс или минус: на карточке прибавка, а не само число.</param>
        /// <param name="fresh">Без карточки такого нет совсем: первый раз пишем одно число, без «было».</param>
        /// <param name="when">Когда выпадает. Пусто — всегда.</param>
        internal Perk(string name, string line, Func<int, float> number, Func<float, string> unit, string sign = "", bool fresh = false, Func<bool> when = null)
        {
            Name = name;
            Line = line;
            this.number = number;
            this.unit = unit;
            this.sign = sign;
            this.fresh = fresh || sign.Length > 0;
            this.when = when;
        }

        /// <summary>Число на этом уровне, словами: «+0,5», «11,5». У тех, что берут один раз, пусто.</summary>
        public string At(int level) => number == null ? "" : sign + number(level).ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');

        /// <summary>Было и стало: «+0,5 → +1 м».</summary>
        public string Change(int from, int to) => number == null ? "" : (from == 0 && fresh ? "" : At(from) + " → ") + At(to) + " <size=56%>" + unit(number(to));
    }

    /// <summary>
    /// Простые усиления. Диздок, «Усиления в забеге», «Пачка 2»: подходят любому персонажу, на каждой карточке одна вещь и одно число.
    /// Раздаёт их PlayerUpgrades между эффектами и сам ставит уровни. Здесь их слова, числа и кому какая прибавка достаётся (Spread):
    /// каждую исполняет тот, чьё это дело, свои числа при этом не трогает. Сами здесь живут только «Трофей» и «Панцирь».
    /// Новая карточка: число здесь, строка в All и строка в Spread. Все числа в инспекторе на Player.prefab.
    /// </summary>
    [DefaultExecutionOrder(-7)] // до PlayerCharges и PlayerController
    public sealed class PlayerPerks : MonoBehaviour
    {
        [Header("Сколько даёт один раз")]
        [SerializeField, Tooltip("Размах: радиус её удара, м. Катана, ноги, брошенный клинок, волны. Пуль не касается")] private float reach = 0.5f;
        [SerializeField, Tooltip("Цепкость: скольких ещё цепляет каждый эффект")] private int grip = 1;
        [SerializeField, Tooltip("Заряд: ещё столько зарядов ПКМ")] private int charge = 1;
        [SerializeField, Tooltip("Перезарядка: заряд возвращается раньше, с")] private float refill = 0.2f;
        [SerializeField, Tooltip("Трофей: раз в сколько убийств сразу даёт заряд, по уровням")] private int[] trophy = { 30, 25, 20, 15, 10 };
        [SerializeField, Tooltip("Лёгкие ноги: «Пуля» включается раньше, с")] private float earlier = 0.5f;
        [SerializeField, Tooltip("Бег: быстрее на всех передачах, м/с")] private float run = 0.5f;
        [SerializeField, Tooltip("Перекат: дальше, м")] private float roll = 0.5f;
        [SerializeField, Tooltip("Вязкий миг: после «Сквозь» мир вязнет дольше, с")] private float slow = 0.3f;
        [SerializeField, Tooltip("Живучесть: здоровья ещё на столько ударов")] private int blows = 2;
        [SerializeField, Tooltip("Плотность: материальность тает дольше, с")] private float dense = 5f;
        [SerializeField, Tooltip("Панцирь: раз в сколько секунд удар не проходит, по уровням")] private float[] shell = { 30f, 26f, 22f, 18f, 14f };
        [SerializeField, Tooltip("Опыт: каждый уровень дешевле на столько убийств")] private int study = 5;
        [SerializeField, Tooltip("Напарник: робот бьёт чаще, с")] private float partner = 0.1f;

        [Header("Панцирь: вспышка, когда он принял удар")]
        [SerializeField, Range(0f, 1f)] private float flash = 0.7f;
        [SerializeField, Tooltip("Сколько гаснет, с")] private float flashTime = 0.3f;

        private List<Perk> all;
        private Perk wide, hook, more, quick, prize, feet, pace, tumble, thick, tough, firm, cover, learn, mate, leap, ram, heavy;
        private PlayerController player;
        private PlayerCombat combat;
        private PlayerDash dash;
        private PlayerRam body;
        private PlayerCharges charges;
        private PlayerVitals vitals;
        private PlayerEffects effects;
        private PlayerUpgrades upgrades;
        private PlayerRobots robots;
        private int since;     // убийств с прошлого заряда
        private float covered; // через сколько секунд «Панцирь» снова готов

        /// <summary>Все карточки, по порядку из диздока. Последние три берут один раз.</summary>
        public IReadOnlyList<Perk> All => all ?? Make();
        /// <summary>«Панцирь» готов принять удар.</summary>
        public bool IsCovered => cover != null && cover.Level > 0 && covered <= 0f;

        private List<Perk> Make()
        {
            player = GetComponent<PlayerController>();
            combat = GetComponent<PlayerCombat>();
            dash = GetComponent<PlayerDash>();
            body = GetComponent<PlayerRam>();
            charges = GetComponent<PlayerCharges>();
            vitals = GetComponent<PlayerVitals>();
            effects = GetComponent<PlayerEffects>();
            upgrades = GetComponent<PlayerUpgrades>();
            robots = GetComponent<PlayerRobots>();
            Func<float, string> Of(string word) => _ => word;
            Func<float, string> Many(string one, string few, string many) => n => Words.Many(Mathf.RoundToInt(n), one, few, many);
            return all = new List<Perk>
            {
                (wide = new Perk("Размах", "Радиус удара больше", n => reach * n, Of("м"), "+")),
                (hook = new Perk("Цепкость", "Каждый эффект цепляет больше", n => grip * n, Many("враг", "врага", "врагов"), "+")),
                (more = new Perk("Заряд", "Больше зарядов на ПКМ", n => charges.Whole + charge * n, Many("заряд", "заряда", "зарядов"))),
                (quick = new Perk("Перезарядка", "Заряд возвращается раньше", n => charges.RefillWith(refill * n), Of("с"))),
                (prize = new Perk("Трофей", "Раз в столько убийств сразу даёт заряд", n => Step(trophy, n), Many("убийство", "убийства", "убийств"), "", true)),
                (feet = new Perk("Лёгкие ноги", "«Пуля» включается раньше", n => player.TopWith(earlier * n), Of("с"))),
                (pace = new Perk("Бег", "Бежит быстрее", n => player.BaseSpeed + run * n, Of("м/с"))),
                (tumble = new Perk("Перекат", "Катится дальше", n => roll * n, Of("м"), "+")),
                (thick = new Perk("Вязкий миг", "После «Сквозь» мир вязнет дольше", n => slow * n, Of("с"), "+")),
                (tough = new Perk("Живучесть", "Здоровья хватает на столько ударов", n => vitals.Blows + blows * n, Many("удар", "удара", "ударов"))),
                (firm = new Perk("Плотность", "Материальность тает дольше", n => dense * n, Of("с"), "+")),
                (cover = new Perk("Панцирь", "Раз в столько секунд удар не проходит", n => Step(shell, n), Of("с"), "", true)),
                (learn = new Perk("Опыт", "Каждый уровень дешевле", n => study * n, Many("убийство", "убийства", "убийств"), "−")),
                (mate = new Perk("Напарник", "Робот бьёт чаще, раз в столько секунд", n => robots.EveryWith(partner * n), Of("с"), "", false, () => robots != null && robots.Flying.Count > 0)),
                (leap = new Perk("Двойной прыжок", "Второй прыжок в воздухе")),
                (ram = new Perk("Таран", "Перекат сбивает с ног всех, кого задел")),
                (heavy = new Perk("Тяжёлая рука", "Обычный враг умирает с одного удара")),
            };
        }

        private static float Step(int[] row, int level) => row[Mathf.Clamp(level, 1, row.Length) - 1];
        private static float Step(float[] row, int level) => row[Mathf.Clamp(level, 1, row.Length) - 1];

        /// <summary>Уровни поменялись: раздаёт прибавки. Зовёт PlayerUpgrades.</summary>
        public void Spread()
        {
            if (all == null) Make();
            if (combat != null)
            {
                combat.Wider = reach * wide.Level;
                combat.IsHeavy = heavy.Level > 0;
            }
            if (effects != null) effects.Grip = grip * hook.Level;
            if (charges != null)
            {
                charges.More = charge * more.Level;
                charges.Sooner = refill * quick.Level;
            }
            player.Lighter = earlier * feet.Level;
            player.Faster = run * pace.Level;
            player.AirJumps = leap.Level;
            if (dash != null)
            {
                dash.Farther = roll * tumble.Level;
                dash.Longer = slow * thick.Level;
            }
            if (body != null) body.Rams = ram.Level > 0;
            if (vitals != null)
            {
                vitals.MoreBlows = blows * tough.Level;
                vitals.MoreFade = dense * firm.Level;
            }
            if (upgrades != null) upgrades.Cheaper = study * learn.Level;
            if (robots != null) robots.Sooner = partner * mate.Level;
            if (prize.Level == 0) since = 0;
            covered = cover.Level == 0 ? 0f : Mathf.Min(covered, Step(shell, cover.Level));
        }

        private void OnEnable() => EnemyBody.Killed += OnKill;
        private void OnDisable() => EnemyBody.Killed -= OnKill;

        private void Update() => covered = Mathf.Max(covered - Time.deltaTime, 0f);

        /// <summary>«Трофей». Снесённые телом не в счёт, как у опыта и материальности.</summary>
        private void OnKill(EnemyBody enemy)
        {
            if (prize == null || prize.Level == 0 || charges == null || enemy.KilledBy == HitBy.Body) return;
            if (++since < Step(trophy, prize.Level)) return;
            since = 0;
            charges.Return();
        }

        /// <summary>По ней бьют. true — «Панцирь» принял удар: она ничего не заметила. Зовёт PlayerController.</summary>
        public bool Covers()
        {
            if (!IsCovered) return false;
            covered = Step(shell, cover.Level);
            GunFx.Wink(transform.position + Vector3.up * 1.2f, flash, flashTime);
            return true;
        }
    }
}
