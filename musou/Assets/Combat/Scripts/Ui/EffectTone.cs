using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Цвета эффектов в интерфейсе: карточки, билд в паузе, полоски под кнопками. Те же, что у эффектов в бою (VFX/Gun/Resources/Gun.asset): запоминать игроку нечего.
    /// От палитры персонажа (UiPalette) не зависят: сменится персонаж — молния останется синей.
    /// Красим по названию, как и знак в BuildSheet.SignOf. Новому эффекту дописать строку в Of.
    /// </summary>
    public sealed class EffectTone
    {
        /// <summary>Светлый, средний, тёмный, почти чёрный, раскалённый, свечение. Числа как в sRGB, так их и ждёт CardPaint.shader.</summary>
        public readonly Vector4[] Ink = new Vector4[6];
        /// <summary>Лист по редкости: обычный светлый, редкий тёмный, легендарный почти чёрный.</summary>
        public readonly Color[] Sheets = new Color[3];
        public readonly Color Light, Glow;
        /// <summary>Для шейдера: то же, что Ink, но слова и клавиша остаются в палитре интерфейса, а средний уже приглушён.</summary>
        public readonly Vector4[] Paper = new Vector4[6];

        private EffectTone(uint light, uint middle, uint dark, uint black, uint glow)
        {
            Color[] inks = { From(light), From(middle), From(dark), From(black), Color.white, From(glow) };
            for (int i = 0; i < inks.Length; i++) Paper[i] = Ink[i] = inks[i];
            Light = inks[0];
            Glow = inks[5];
            // Кремовые слова должны читаться и на голубом, и на янтарном: обычный лист темнеет ровно настолько, насколько нужно.
            Color sheet = inks[1];
            for (float t = 0f; t < 1f && Contrast(UiPalette.Cream, sheet) < 3.9f; t += 0.04f) sheet = Color.Lerp(inks[1], inks[2], t);
            Sheets[0] = sheet;
            Sheets[1] = inks[2];
            Sheets[2] = inks[3];
            Paper[0] = UiPalette.Cream;
            Paper[1] = sheet;
        }

        private static Color From(uint hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);

        private static float Contrast(Color a, Color b) => (Bright(a) + 0.05f) / (Bright(b) + 0.05f);

        private static float Bright(Color c)
        {
            c = c.linear;
            return 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
        }

        private static readonly EffectTone
            volt = new EffectTone(0xE6F1FF, 0x2E74F2, 0x14307E, 0x0C0F1E, 0x4C97FF),
            frost = new EffectTone(0xE8F8FE, 0x58AFD6, 0x1F5876, 0x0E1C27, 0x8ADCFF),
            fire = new EffectTone(0xFFF0E0, 0xF0520F, 0x702004, 0x1A0A05, 0xFF8A2E),
            blast = new EffectTone(0xFFF6DC, 0xF5A51E, 0x6E4206, 0x1A1206, 0xFFC640), // взрывы: бомба и минирование
            wind = new EffectTone(0xF1E8FF, 0x8A45FF, 0x3A1480, 0x100A1E, 0xA873FF),
            riot = new EffectTone(0xE6FFEE, 0x1FB85C, 0x0C4F28, 0x07160D, 0x45F58A),
            blood = new EffectTone(0xFFE6DE, 0xC4141F, 0x5A0911, 0x160406, 0xFF2F2A),
            steel = new EffectTone(0xF4F8FB, 0x8C9FB0, 0x39444F, 0x101418, 0xD6E6F4); // нейтральный: эти эффекты общие для всех персонажей

        public static EffectTone Of(string name)
        {
            switch (name)
            {
                case "Молния": return volt;
                case "Лёд": return frost;
                case "Огонь": return fire;
                case "Бомба":
                case "Минирование": return blast;
                case "Воронка": return wind;
                case "Мятеж": return riot;
                case "Шипы": return blood;
                default: return steel; // сюрикены, ядро с канонадой, эхо
            }
        }
    }
}
