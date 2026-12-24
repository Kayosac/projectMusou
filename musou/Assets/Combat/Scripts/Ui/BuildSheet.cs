using System;

namespace Musou
{
    /// <summary>
    /// Билд так, как его видит интерфейс: четыре кнопки, у каждой до двух эффектов. Откуда он берётся, окна не знают: тот, кто его хранит,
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
            public int Count;    // сколько врагов цепляет одно нажатие
            public int Next;     // сколько будет на следующем уровне; 0 — не показывать
            public string Unit;  // «врагов за удар»; пусто — подпишем сами
        }

        public const int Buttons = 4, Slots = 2;

        private static readonly string[] names = { "ЛКМ", "ПКМ", "Shift", "Пробел" };
        private static readonly string[] deeds = { "удар", "выстрел", "перекат", "приземление" };

        /// <summary>Кнопка 0–3 (ЛКМ, ПКМ, Shift, Пробел) и место 0–1. null — место свободно.</summary>
        public static Func<int, int, Effect> Source { get; set; }

        public static Effect At(int button, int slot) => Source?.Invoke(button, slot);

        public static string NameOf(int button) => names[button];

        /// <summary>«врагов за удар»</summary>
        public static string UnitOf(int button, Effect effect) => !string.IsNullOrEmpty(effect.Unit) ? effect.Unit : Many(effect.Count, "враг", "врага", "врагов") + " за " + deeds[button];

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
                case "Лепестки": return "花";
                default: return "";
            }
        }

        private static string Many(int count, string one, string few, string many)
        {
            int last = count % 10, two = count % 100;
            return last == 1 && two != 11 ? one : last >= 2 && last <= 4 && (two < 12 || two > 14) ? few : many;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Source = null;
    }
}
