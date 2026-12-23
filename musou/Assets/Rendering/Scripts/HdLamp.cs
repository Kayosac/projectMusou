using UnityEngine;

namespace Musou.Rendering
{
    /// <summary>То же для обычной лампы: размер, контактная тень, сила в тумане. Без него лампа точечная.</summary>
    [RequireComponent(typeof(Light)), DisallowMultipleComponent]
    public sealed class HdLamp : MonoBehaviour
    {
        [Min(0f), Tooltip("Размер источника, м. Больше — мягче тень и шире блик")] public float radius = 0.025f;
        public bool contact;
        [Range(0f, 16f), Tooltip("Сила в объёмном тумане")] public float fog = 1f;
    }
}
