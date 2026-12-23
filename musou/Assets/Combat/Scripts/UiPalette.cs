using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Палитра интерфейса. Все цвета окон, шкал и значков берутся отсюда, своих нигде не заводить: поменял здесь — поменялось везде.
    /// В бою красное только здоровье. Кровь, свет испытаний, пыль и ветер это мир, а не интерфейс: у них цвета свои.
    /// </summary>
    public static class UiPalette
    {
        /// <summary>Шкалы, значки, плашки, перекрестие, слова на цветных карточках, фон окон.</summary>
        public static readonly Color Cream = new Color32(0xF9, 0xEE, 0xE1, 0xFF);

        /// <summary>Слова на кремовом, плашки в окнах, подложка значков.</summary>
        public static readonly Color Graphite = new Color32(0x2F, 0x29, 0x2A, 0xFF);

        /// <summary>Второстепенные слова на кремовом.</summary>
        public static readonly Color SoftGraphite = new Color32(0x4A, 0x42, 0x46, 0xFF);

        /// <summary>Здоровье и обычная карточка.</summary>
        public static readonly Color Red = new Color32(0xA2, 0x3F, 0x3C, 0xFF);

        /// <summary>Редкая карточка.</summary>
        public static readonly Color DarkRed = new Color32(0x5C, 0x1C, 0x20, 0xFF);

        /// <summary>Легендарная карточка.</summary>
        public static readonly Color Black = new Color32(0x18, 0x13, 0x14, 0xFF);

        public static Color Clear(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
