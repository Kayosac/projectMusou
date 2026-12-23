using System;
using UnityEngine;

namespace Musou
{
    public enum BloodStainKind
    {
        [InspectorName("Лужа")] Pool,
        [InspectorName("Удар с брызгами")] Splat,
        [InspectorName("Дорожка капель")] Trail,
    }

    /// <summary>
    /// Выброс крови. Состоит из нитей (тянутся, рвутся на капли) и отдельных капель. Летит по баллистике и красит землю там, где упало.
    /// Две формы рождения: из точки (blade = 0) или вдоль дуги клинка, тогда кровь срывается по ходу лезвия.
    /// </summary>
    [Serializable]
    public sealed class BloodSpray
    {
        public string name = "Выброс";
        [Tooltip("Нитей")] public int strands = 12;
        [Tooltip("Отдельных капель")] public int drops = 40;

        [Header("Когда")]
        [Tooltip("Через сколько секунд после удара")] public float delay;
        [Tooltip("Льёт столько секунд. 0 — одним выбросом")] public float duration;
        [Tooltip("Толчки сердца за это время. 0 — ровная струя")] public int pulses;

        [Header("Откуда")]
        [Tooltip("Место относительно раны: вправо, вверх, вперёд, м")] public Vector3 offset;
        [Tooltip("Рождается вдоль этой линии, м")] public Vector3 line;
        [Tooltip("Разброс места, м")] public float radius = 0.08f;
        [Tooltip("Радиус дуги клинка, м. 0 — обычный выброс из точки")] public float blade;
        [Tooltip("Размах дуги, градусы. Минус ведёт справа налево")] public float span = 180f;
        [Tooltip("За сколько секунд клинок проходит дугу")] public float sweep = 0.05f;
        [Range(0f, 1f), Tooltip("0 кровь летит наружу, 1 срывается вслед за лезвием")] public float whip = 0.5f;

        [Header("Куда")]
        [Tooltip("Наклон вверх (минус), поворот вправо, крен. Градусы. Крен 90 ставит дугу вертикально")] public Vector3 turn;
        [Tooltip("Веер: в стороны и по высоте, градусы в каждую сторону. 180 — вокруг")] public Vector2 spread = new Vector2(18f, 10f);
        [Tooltip("М/с, от и до")] public Vector2 speed = new Vector2(3f, 10f);

        [Header("Какая")]
        [Tooltip("Толщина нити, м, от и до")] public Vector2 thick = new Vector2(0.010f, 0.035f);
        [Tooltip("Радиус капли, м, от и до. Мелких всегда больше")] public Vector2 size = new Vector2(0.006f, 0.035f);
        public float gravity = 16f;
        [Tooltip("Насколько тормозит воздух")] public float drag = 0.7f;
        [Tooltip("Сколько крови оставляет на земле. 0 — ничего")] public float stain = 1f;
    }

    /// <summary>Пятно, которое ложится на землю само.</summary>
    [Serializable]
    public sealed class BloodStain
    {
        public string name = "Пятно";
        public BloodStainKind kind;
        public int count = 1;
        public float delay;
        [Tooltip("Шаг задержки между пятнами, секунды")] public float stagger;
        [Tooltip("Растекается столько секунд. 0 — появляется сразу")] public float grow;
        public Vector3 offset;
        [Tooltip("Пятна раскладываются по этой линии, м")] public Vector3 line;
        [Tooltip("Разброс места, м")] public float scatter;
        [Tooltip("Поворот дорожки, градусы")] public float turn;
        [Tooltip("Случайный поворот в обе стороны, градусы")] public float turnScatter = 180f;
        [Tooltip("Размер, м, от и до. У дорожки это ширина")] public Vector2 size = new Vector2(0.8f, 1.2f);
        [Tooltip("Во сколько раз длиннее, чем шире")] public float stretch = 1f;
        [Tooltip("Сколько крови. От 1 соседние пятна охотно сливаются")] public float amount = 1f;
    }

    /// <summary>
    /// Один эффект крови. Собирается из любого числа выбросов и пятен, вперёд (+Z) смотрит туда, куда летит кровь.
    /// Создать свой: правая кнопка в Project → Create → Musou → Кровь.
    /// </summary>
    [CreateAssetMenu(menuName = "Musou/Кровь", fileName = "Blood_New")]
    public sealed class BloodEffect : ScriptableObject
    {
        [TextArea(1, 3), Tooltip("Для себя: что это и где работает")] public string note;
        public BloodSpray[] sprays = Array.Empty<BloodSpray>();
        public BloodStain[] stains = Array.Empty<BloodStain>();
    }
}
