using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Все ручки ветра скорости. Единственный экземпляр лежит в Resources и подхватывается сам в любой сцене.
    /// Меняются прямо во время игры и сохраняются.
    /// </summary>
    public sealed class SpeedLinesLook : ScriptableObject
    {
        [Header("Сила")]
        [Range(0f, 1f), Tooltip("Главная ручка: 0 выключает эффект, 1 как задумано")] public float amount = 1f;
        [Tooltip("Сила на каждой передаче: обычный бег, «Разгон», «Пуля». 0 — ветра нет, 1 — полный кадр")] public float[] gears = { 0f, 0.55f, 1f };
        [Tooltip("За сколько секунд ветер набирает силу")] public float rise = 0.35f;
        [Tooltip("За сколько секунд гаснут, когда разгон сгорел")] public float fall = 0.45f;

        [Header("Всплеск на переключении")]
        [Range(0f, 1f), Tooltip("На обычной передаче")] public float burst = 0.55f;
        [Range(0f, 1f), Tooltip("На последней, когда начинается «Пуля»")] public float topBurst = 1f;
        [Tooltip("Сколько секунд длится")] public float burstTime = 0.7f;

        [Header("Ветер")]
        [Range(0f, 10f), Tooltip("Как быстро струи проносятся мимо. Плывут непрерывно, в слоумо замедляются вместе с игрой")] public float flow = 4.5f;
        [Range(0.2f, 2.5f), Tooltip("Сколько струй")] public float density = 1f;
        [Range(0.2f, 3f), Tooltip("Толщина струй")] public float thickness = 1f;
        [Range(0.3f, 3f), Tooltip("Длина струй")] public float length = 1f;
        [Range(0.3f, 1f), Tooltip("Откуда начинается ветер на полной силе: 0,3 почти от середины, 1 у самой рамки. Ближе к середине он не заходит никогда")] public float clear = 0.74f;
        [Range(0.05f, 1f), Tooltip("Насколько мягко ветер проявляется к рамке")] public float fade = 0.34f;
        [Range(0f, 1f), Tooltip("Насколько картинка у краёв вытягивается вдоль бега")] public float smear = 0.16f;

        [Header("Цвет")]
        [Tooltip("Прозрачность в альфе")] public Color white = new Color(1f, 1f, 1f, 0.72f);
        [Range(0f, 0.6f), Tooltip("Насколько мягко притушены края кадра, чтобы белое читалось на светлом. 0 — не трогать")] public float shade = 0.18f;

        [Header("Героиня")]
        [Range(0f, 3f), Tooltip("Ближе этого ветер проходит за ней, а не поверх, м. Должно хватать на вытянутую катану")] public float guard = 1.7f;

        [Header("Служебное")]
        public Shader shader;

        public float PowerAt(int gear) => gears == null || gears.Length == 0 ? 0f : gears[Mathf.Clamp(gear, 0, gears.Length - 1)];
    }
}
