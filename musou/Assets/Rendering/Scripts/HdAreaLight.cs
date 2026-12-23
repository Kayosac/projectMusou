using System.Collections.Generic;
using UnityEngine;

namespace Musou.Rendering
{
    /// <summary>
    /// Светящаяся поверхность или трубка, как Area Light в HDRP. Светит туда, куда смотрит вперёд; размеры берёт свои, масштаб объекта не нужен.
    /// Unity такие источники в реальном времени не считает, поэтому это не Light, а свой компонент.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class HdAreaLight : MonoBehaviour
    {
        public enum Shape
        {
            Rectangle,
            Tube,
        }

        public static readonly List<HdAreaLight> All = new List<HdAreaLight>();

        public Shape shape = Shape.Rectangle;
        [Tooltip("Ширина и высота, м. У трубки только длина")] public Vector2 size = new Vector2(1f, 0.5f);
        public Color colour = Color.white;
        [Min(0f), Tooltip("Световой поток, люмен")] public float lumens = 10000f;
        [Min(0.1f), Tooltip("Дальше не светит, м")] public float range = 15f;
        public bool shadows = true;
        public LayerMask casts = ~0;

        /// <summary>Яркость самой поверхности, ниты.</summary>
        public Vector4 Luminance
        {
            get
            {
                float share = shape == Shape.Rectangle ? size.x * size.y * Mathf.PI : 4f * Mathf.PI * size.x;
                Color c = colour.linear * (lumens / Mathf.Max(share, 1e-4f));
                return new Vector4(c.r, c.g, c.b, range);
            }
        }

        private void OnEnable() => All.Add(this);

        private void OnDisable() => All.Remove(this);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = colour;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(size.x, shape == Shape.Tube ? 0f : size.y, 0f));
            Gizmos.DrawLine(Vector3.zero, Vector3.forward * 0.5f);
        }
    }
}
