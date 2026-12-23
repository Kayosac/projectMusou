using TMPro;
using UnityEngine;

namespace Musou
{
    /// <summary>Мелочи, общие для окон: пустышка, строка текста, плавности.</summary>
    public static class UiKit
    {
        public static RectTransform Box(string title, Transform parent)
        {
            var box = (RectTransform)new GameObject(title, typeof(RectTransform)).transform;
            box.SetParent(parent, false);
            return box;
        }

        public static void Stretch(RectTransform box)
        {
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;
            box.offsetMin = box.offsetMax = Vector2.zero;
        }

        /// <summary>Шрифт не задаём: у TextMeshPro по умолчанию стоит шрифт проекта, а жирный это его Black.</summary>
        public static TextMeshProUGUI Text(Transform parent, float size, Color color, TextAlignmentOptions align, bool bold = false)
        {
            var text = Box("Текст", parent).gameObject.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            text.color = color;
            text.alignment = align;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            return text;
        }

        /// <summary>Какая часть отрезка прошла: сам он начинается через delay и длится time.</summary>
        public static float Part(float clock, float delay, float time) => Mathf.Clamp01((clock - delay) / Mathf.Max(time, 0.0001f));

        /// <summary>Резко стартует и мягко встаёт.</summary>
        public static float Out(float u) => 1f - (1f - u) * (1f - u) * (1f - u) * (1f - u);

        /// <summary>Разгоняется.</summary>
        public static float In(float u) => u * u;

        /// <summary>Как Out, но чуть проскакивает и возвращается.</summary>
        public static float Pop(float u, float over = 1f)
        {
            float back = u - 1f;
            return 1f + (over + 1f) * back * back * back + over * back * back;
        }
    }
}
