using UnityEngine;

namespace Musou.EditorTools
{
    /// <summary>Своя площадка для замеров и съёмки: пол, ступень и колонны. Не зависит от того, какая сцена открыта.</summary>
    public static class BloodArena
    {
        /// <summary>Есть ли под этим местом настоящий пол сцены.</summary>
        public static bool HasFloor(Vector3 at) => Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 12f, 1) && !hit.collider.CompareTag("Player");

        /// <param name="at">Верх пола, здесь стоит героиня.</param>
        public static void Build(Transform stage, Vector3 at, Quaternion facing)
        {
            void Box(Vector3 middle, Vector3 size)
            {
                GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.hideFlags = HideFlags.DontSave;
                box.transform.SetParent(stage, false);
                box.transform.SetPositionAndRotation(at + facing * middle, facing);
                box.transform.localScale = size;
            }
            Box(new Vector3(0f, -0.5f, 0f), new Vector3(90f, 1f, 90f));
            Box(new Vector3(-5f, 0.2f, 1f), new Vector3(4f, 0.4f, 5f)); // ступень: с неё должно стекать
            Box(new Vector3(-3.5f, 1.8f, 7f), new Vector3(1.4f, 3.6f, 1.4f));
            Box(new Vector3(0f, 1.8f, 8f), new Vector3(1.8f, 3.6f, 1.6f));
            Box(new Vector3(3.6f, 1.8f, 6.5f), new Vector3(1.5f, 3.6f, 1.5f));
            Box(new Vector3(7f, 1.8f, 2f), new Vector3(1f, 3.6f, 8f));
            Physics.SyncTransforms();
        }
    }
}
