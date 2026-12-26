using System;

namespace Musou
{
    /// <summary>
    /// Билд так, как его видит интерфейс: четыре кнопки, у каждой место под один эффект, и пассивные. Откуда он берётся, окна не знают: тот, кто его хранит,
    /// один раз ставит Source. Пусто или ничего не поставлено — места просто пустые.
    /// </summary>
    public static class BuildSheet
    {
        /// <summary>Эффект, который стоит на кнопке.</summary>
        public sealed class Effect
        {
            public string Name;  // «Молния»
            public string About; // одна строка о том, что он делает
            public int Level = 1, Most = 5;
            public int Count;    // сколько врагов цепляет одно нажатие; у эха сколько нажатий повторяет, у минирования сколько бомб
            public int Next;     // сколько будет на следующем уровне; 0 — не показывать
            public string Unit;  // «врагов за удар»; пусто — подпишем сами
        }

        public const int Buttons = 4, Slots = 1;
        /// <summary>Сколько мест под пассивные. Появится четвёртый, прибавить здесь.</summary>
        public const int Asides = 3;

        private static readonly string[] names = { "ЛКМ", "ПКМ", "Shift", "Пробел" };
        private static readonly string[] deeds = { "удар", "выстрел", "перекат", "приземление" };

        /// <summary>Кнопка 0–3 (ЛКМ, ПКМ, Shift, Пробел) и место, сейчас только 0. null — место свободно.</summary>
        public static Func<int, int, Effect> Source { get; set; }

        /// <summary>Взятый пассивный эффект номер 0, 1, …: на кнопке он не стоит. null — больше нет.</summary>
        public static Func<int, Effect> Passive { get; set; }

        /// <summary>Взятые простые карточки одной строкой. Пусто — не взято ни одной.</summary>
        public static Func<string> Simple { get; set; }

        public static Effect At(int button, int slot) => Source?.Invoke(button, slot);

        public static Effect PassiveAt(int index) => Passive?.Invoke(index);

        public static string NameOf(int button) => names[button];

        /// <summary>«врагов за удар»</summary>
        public static string UnitOf(int button, Effect effect) => !string.IsNullOrEmpty(effect.Unit) ? effect.Unit : Words.Many(effect.Count, "враг", "врага", "врагов") + " за " + deeds[button];

        /// <summary>Знак эффекта, крупно за словами карточки: по нему её узнают раньше, чем прочтут.</summary>
        public static string SignOf(string name)
        {
            switch (name)
            {
                case "Молния": return "雷";
                case "Огонь": return "炎";
                case "Воронка": return "渦";
                case "Бомба": return "爆";
                case "Эхо": return "影";
                case "Лёд": return "氷";
                case "Ядро": return "砲";
                case "Мятеж": return "乱";
                case "Шипы": return "棘";
                case "Сюрикены": return "刃";
                case "Минирование": return "屍"; // труп
                default: return "";
            }
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Source = null;
            Passive = null;
            Simple = null;
        }
    }
}
