using System;
using UnityEngine;

namespace Musou
{
    /// <summary>Какая кровь на какой удар.</summary>
    [Serializable]
    public sealed class BloodMove
    {
        [Tooltip("Имя удара, как в Series у PlayerCombat")] public string name;
        [Tooltip("Номер касания в ударе, с нуля. −1 — любое")] public int blow = -1;
        [Tooltip("Один раз на удар, от героини: кровь, сорвавшаяся с клинка")] public BloodEffect swing;
        [Tooltip("Высота этой дуги над землёй, м")] public float swingHeight = 1.1f;
        [Tooltip("На каждом задетом")] public BloodEffect wound;
        [Tooltip("Высота раны, м")] public float woundHeight = 1.15f;
        [Tooltip("Куда летит кровь: 0 от героини, 90 вправо от неё, −90 влево, градусы")] public float side;
        [Tooltip("Добавка, если враг этим ударом убит. Тянется за телом")] public BloodEffect kill;
        [Range(0f, 0.6f), Tooltip("Порез на теле, в долях роста. 0 — пореза нет: пуля, пинок")] public float cut = 0.26f;
        [Range(-90f, 90f), Tooltip("Наклон пореза, градусы. 0 поперёк тела, 90 сверху вниз")] public float cutTurn = 8f;
    }

    /// <summary>Общие настройки крови. Единственный экземпляр лежит в Resources и подхватывается сам в любой сцене.</summary>
    public sealed class BloodBook : ScriptableObject
    {
        [Header("Сколько")]
        [Range(0f, 4f), Tooltip("Главная ручка: 0 выключает кровь, 1 как задумано, 2–3 безумие")] public float amount = 1.4f;
        [Range(0f, 4f), Tooltip("Насколько быстро земля превращается в море")] public float flood = 1.3f;
        [Range(0.5f, 2f), Tooltip("Размер всего сразу")] public float scale = 1f;

        [Header("Цвет")]
        [ColorUsage(false), Tooltip("Один на всё: и в воздухе, и на земле")] public Color color = new Color(0.55f, 0.00f, 0.02f);
        [Range(0.2f, 3f), Tooltip("Если кровь в воздухе светлее или темнее той, что на земле")] public float airBrightness = 1f;
        [Range(0f, 1f), Tooltip("Глянец луж. 0 — плоский цвет, 0,85 — мокрое зеркало")] public float wet;

        [Header("Кровь на земле")]
        [Tooltip("За сколько секунд высыхает вдвое. 0 — не высыхает никогда")] public float dry;
        [Tooltip("Насколько низко стекает по стенкам и ступеням, м")] public float drip = 0.9f;

        [Header("Кровь на телах и стенах")]
        [Range(0f, 3f), Tooltip("Насколько пачкаются тела, героиня и клинок. 0 — остаются чистыми")] public float onBodies = 1f;
        [Range(0f, 3f), Tooltip("Размер следов на стенах. 0 — без следов")] public float onWalls = 1f;
        [Tooltip("Сколько следов держит героиня. Новые вытесняют старые")] public int heroMarks = 44;
        [Tooltip("Сколько следов держит один враг")] public int marksPerBody = 5;
        [Tooltip("Через сколько секунд след на теле исчезает. 0 — не исчезает")] public float bodyDry;
        [Tooltip("За сколько секунд без ударов обсыхает клинок")] public float bladeSeconds = 9f;

        [Header("Пределы")]
        [Tooltip("Следов на всех телах сразу. Вместе со стенами держать до 480: больше 512 наклеек HDRP не покажет")] public int bodyMarks = 240;
        [Tooltip("Следов на стенах сразу")] public int wallMarks = 200;
        [Tooltip("Капель в воздухе одновременно")] public int maxDrops = 6000;
        [Tooltip("Нитей одновременно")] public int maxStrands = 2500;
        [Tooltip("Сколько раненых за один удар получают эффект целиком. Остальным меньше")] public int fullWounds = 6;
        [Tooltip("Сторона участка земли вокруг героини, который помнит кровь, м")] public float mapMeters = 64f;
        [Tooltip("Точность этого участка, пикселей. 4096 на 64 м — это 1,5 см на пиксель и 64 МБ видеопамяти")] public int mapPixels = 4096;

        [Header("Что на какой удар")]
        public BloodMove[] moves = Array.Empty<BloodMove>();
        [Tooltip("Для ударов, которых нет в списке")] public BloodMove other = new BloodMove();
        [Tooltip("Тело упало на землю")] public BloodEffect bodyFall;
        [Tooltip("Шаг героини по луже")] public BloodEffect step;

        [Header("Служебное")]
        public Shader strandShader;
        public Shader dropShader;
        public Shader stampShader;
        public Shader groundShader;
        public Shader markShader;
        [Tooltip("Blood_Ground и Blood_Mark. В игре не рисуются: материалы наклеек делаются на ходу, и без этих двух сборка выбросит их шейдер с инстансингом, лужи и следы пропадут")] public Material[] keep;
        [HideInInspector] public int version;

        public BloodMove Find(string move, int blow)
        {
            BloodMove any = null;
            foreach (BloodMove m in moves)
            {
                if (m.name != move) continue;
                if (m.blow == blow) return m;
                if (m.blow < 0 || any == null) any = m;
            }
            return any ?? other;
        }
    }
}
