using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Все ручки пыли из-под ног. Единственный экземпляр лежит в Resources и подхватывается сам в любой сцене.
    /// Меняются прямо во время игры и сохраняются.
    /// </summary>
    public sealed class DustLook : ScriptableObject
    {
        [Header("Сколько")]
        [Range(0f, 3f), Tooltip("Главная ручка: 0 выключает пыль, 1 как задумано")] public float amount = 1f;
        [Range(0f, 3f), Tooltip("Из-под каждого шага. Чем быстрее бежит, тем больше")] public float steps = 1f;
        [Range(0f, 3f), Tooltip("На остановке с бега и на развороте, пока ноги едут по земле")] public float skids = 1f;
        [Range(0f, 3f), Tooltip("Кольцо от прыжка и приземления. Чем выше падала, тем сильнее")] public float jumps = 1f;
        [Range(0f, 3f), Tooltip("Клуб на старте с места и на смене передачи")] public float kicks = 1f;

        [Header("Рисунок")]
        [ColorUsage(false), Tooltip("Светлый тон. Свет берёт от солнца сцены")] public Color color = Color.white;
        [ColorUsage(false), Tooltip("Теневой тон. На белом уровне форму держит он")] public Color dark = new Color(0.43f, 0.51f, 0.66f);
        [Range(0.3f, 3f), Tooltip("Размер")] public float size = 1.25f;
        [Range(0.3f, 3f), Tooltip("Сколько живёт. Меньше — резче")] public float life = 1f;
        [Range(0f, 2f), Tooltip("Насколько вытянуты клинья: 0 одни круглые клубы, 1 как задумано, 2 шипы")] public float sharp = 1f;
        [Range(0f, 3f), Tooltip("Сколько тонких осколков хлещет вдоль земли на скорости")] public float shards = 1f;

        [Header("Камера и земля")]
        [Tooltip("Камера бежит сквозь пыль. Ближе первого числа её нет, дальше второго она целая, м")] public Vector2 near = new Vector2(0.9f, 2.3f);
        [Tooltip("На луже крови пыли нет")] public bool dryOnly = true;

        [Header("Служебное")]
        [Tooltip("Облачков одновременно")] public int maxPuffs = 400;
        public Shader shader;
    }
}
