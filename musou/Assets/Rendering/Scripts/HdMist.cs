using System.Collections.Generic;
using UnityEngine;

namespace Musou.Rendering
{
    /// <summary>Местное облако тумана: ящик или шар. Как Local Volumetric Fog в HDRP. Виден, когда включён объёмный туман.</summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class HdMist : MonoBehaviour
    {
        public static readonly List<HdMist> All = new List<HdMist>();

        public Vector3 size = new Vector3(10f, 3f, 10f);
        public bool ball;
        public Color albedo = Color.white;
        [Min(0.1f), Tooltip("Через сколько метров видно треть")] public float meanFreePath = 10f;
        [Range(0f, 0.5f), Tooltip("Мягкость краёв, доля размера")] public float edge = 0.2f;

        private void OnEnable() => All.Add(this);

        private void OnDisable() => All.Remove(this);

        private void OnDrawGizmosSelected()
        {
            Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, size);
            if (ball) Gizmos.DrawWireSphere(Vector3.zero, 0.5f);
            else Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
        }
    }
}
