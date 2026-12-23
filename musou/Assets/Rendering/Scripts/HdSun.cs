using UnityEngine;

namespace Musou.Rendering
{
    /// <summary>То, чего у солнца нет в URP: размер диска, от него полутень, и контактные тени. Числа как у Directional Light в HDRP.</summary>
    [RequireComponent(typeof(Light)), DisallowMultipleComponent]
    public sealed class HdSun : MonoBehaviour
    {
        [Range(0f, 90f), Tooltip("Размер диска, градусов. Больше — мягче тени и шире блики")] public float angle = 0.5f;
        [Tooltip("Полутень шире вдали от предмета")] public bool soft = true;
        [Range(1, 32)] public int blockerSamples = 24;
        [Range(1, 32)] public int filterSamples = 16;
        [Tooltip("Шире этого полутень не бывает, м")] public float maxPenumbra = 0.56f;
        [Tooltip("Запас вдоль луча от теней на себе, м")] public float maxSampling = 0.5f;
        [Tooltip("Наименьшее размытие, точек карты")] public float minTexels = 1.5f;
        [Tooltip("Угол, до которого наименьшее размытие не даёт теней на себе")] public float minAngle = 10f;
        [Tooltip("Угол, под которым ищется заслонка")] public float seekAngle = 12f;
        [Range(1f, 6f), Tooltip("Пробы гуще к середине")] public float clump = 2f;
        [Range(0f, 5f), Tooltip("Отступ вдоль нормали, точек карты")] public float normalBias = 0.75f;
        public bool contact = true;
        [Range(0f, 16f), Tooltip("Сила в объёмном тумане")] public float fog = 1f;
    }
}
