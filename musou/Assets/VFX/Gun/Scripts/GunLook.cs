using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Все ручки огня: выстрелы, поджиг, взрыв. Единственный экземпляр лежит в Resources и подхватывается сам в любой сцене.
    /// Меняются прямо во время игры и сохраняются.
    /// </summary>
    public sealed class GunLook : ScriptableObject
    {
        [Header("Выстрелы: по строке на удар, пустое имя — для всех остальных")]
        public GunShotLook[] shots =
        {
            new GunShotLook { strike = "", size = 1f, reach = 1.1f, petals = 3, spread = 42f, sparks = 6, trace = 0.045f, exit = 0f, light = 1f },
            new GunShotLook { strike = "Gun_0", size = 1.35f, reach = 1.2f, petals = 3, spread = 40f, sparks = 6, trace = 0.045f, exit = 0f, light = 1f },
            new GunShotLook { strike = "Gun_1", size = 1.5f, reach = 1.6f, petals = 4, spread = 32f, sparks = 12, trace = 0.06f, exit = 0f, light = 1.6f },
            new GunShotLook { strike = "Gun_2", size = 1.15f, reach = 1.25f, petals = 2, spread = 38f, sparks = 6, trace = 0.045f, exit = 0f, light = 1f },
            new GunShotLook { strike = "Gun_3", size = 1.6f, reach = 0.8f, petals = 6, spread = 72f, sparks = 12, trace = 0.08f, exit = 2.6f, light = 2.2f },
            new GunShotLook { strike = "Gun_4", size = 2.1f, reach = 1.4f, petals = 4, spread = 36f, sparks = 16, trace = 0.09f, exit = 0f, light = 2.5f },
            new GunShotLook { strike = "Gun_Nail", size = 1.3f, reach = 0.8f, petals = 5, spread = 68f, sparks = 12, trace = 0.05f, exit = 0f, light = 1.6f },
            new GunShotLook { strike = "Draft_Shot", size = 1.3f, reach = 1.3f, petals = 3, spread = 36f, sparks = 10, trace = 0.05f, exit = 0f, light = 1.3f },
            new GunShotLook { strike = "Air_Rain", size = 1f, reach = 1.25f, petals = 2, spread = 38f, sparks = 5, trace = 0.045f, exit = 0f, light = 1f },
            new GunShotLook { strike = "Robot_Gun", size = 0.42f, reach = 1.3f, petals = 2, spread = 34f, sparks = 2, trace = 0.03f, exit = 0f, light = 0.16f },
            new GunShotLook { strike = "Aim_Shot", size = 1.9f, reach = 2f, petals = 4, spread = 24f, sparks = 14, trace = 0.1f, exit = 0f, light = 2.2f },
        };

        [Header("Общее")]
        [Range(0.3f, 3f), Tooltip("Размер всего огня")] public float size = 1f;
        [Range(0.3f, 3f), Tooltip("Сколько живут клубы, искры и пламя на земле. Меньше — резче")] public float life = 1f;
        [Range(0f, 3f), Tooltip("Искры")] public float sparks = 1f;
        [Range(0f, 2f), Tooltip("Клубы взрыва")] public float smoke = 1f;
        [Range(0f, 30f), Tooltip("Сколько рисунков в секунду у клубов и пламени. 0 — плавно")] public float drawn = 16f;

        [Header("Взрыв и поджиг")]
        [Range(0.3f, 2f), Tooltip("Размер взрыва «Занавеса» относительно того, по кому он попадает")] public float blast = 1f;
        [Range(0.1f, 1.5f), Tooltip("Высота огня на стволе, м")] public float barrel = 0.55f;
        [Range(0f, 4f), Tooltip("Сколько секунд горят враги, задетые взрывом. 0 — не загораются")] public float burn = 1.3f;
        [Range(0, 30), Tooltip("Сколько врагов горит одновременно")] public int burning = 10;

        [Header("Предвестник удара врага")]
        [Range(0f, 3f), Tooltip("Размах звезды у головы врага, когда она раскрылась, м. 0 — без неё. Когда загорается, задаёт EnemyBody")] public float omen = 0.35f;

        [Header("Цвета")]
        [ColorUsage(false), Tooltip("Середина вспышки")] public Color white = Color.white;
        [ColorUsage(false), Tooltip("Весь остальной огонь: один цвет, без переходов")] public Color fire = new Color(1f, 0.36f, 0.07f);
        [ColorUsage(false), Tooltip("Молния: края разрядов и ток по телу. Середина у неё та же белая")] public Color volt = new Color(0.1f, 0.42f, 1f);
        [ColorUsage(false), Tooltip("Клубы взрыва на свету. Как у пыли из-под ног")] public Color smokeLight = Color.white;
        [ColorUsage(false), Tooltip("Клубы взрыва в тени. Как у пыли из-под ног")] public Color smokeDark = new Color(0.43f, 0.51f, 0.66f);

        [Header("Свечение")]
        [Range(0.5f, 6f), Tooltip("Яркость огня. Чем выше, тем сильнее светится через Bloom")] public float glow = 1.9f;
        [Range(0f, 6f), Tooltip("Насколько раскалённая середина ярче края: это объём. 0 — плоско")] public float depth = 2.2f;
        [Range(0f, 2f), Tooltip("Мягкий ореол вокруг огня. От Bloom не зависит")] public float halo = 1f;

        [Header("Свет на сцену")]
        [Range(0f, 4f), Tooltip("Вспышки освещают уровень и врагов по-настоящему. 0 — выключить")] public float light = 1f;
        [Tooltip("Тени от взрыва и сильных выстрелов. Самое дорогое в этом эффекте: выключить, если он роняет кадры")] public bool shadows = true;
        [ColorUsage(false)] public Color lightColor = new Color(1f, 0.55f, 0.22f);
        [ColorUsage(false), Tooltip("Свет молнии")] public Color voltLight = new Color(0.45f, 0.68f, 1f);
        [Range(0f, 3f), Tooltip("Насколько вспышки освещают толпу. Свет сцены на врагов не действует, поэтому это рисует их шейдер. 0 — не освещают")] public float crowd = 1f;

        [Header("Служебное")]
        [Tooltip("Ближе первого числа к камере дыма нет, дальше второго он целый, м")] public Vector2 near = new Vector2(0.9f, 2.3f);
        [Tooltip("Мазков одновременно")] public int maxBits = 1800;
        public Shader shader;

        public GunShotLook Find(string strike)
        {
            int spare = -1;
            for (int i = 0; i < shots.Length; i++)
            {
                if (string.IsNullOrEmpty(shots[i].strike)) spare = i;
                else if (shots[i].strike == strike) return shots[i];
            }
            return spare >= 0 ? shots[spare] : default;
        }
    }
}
