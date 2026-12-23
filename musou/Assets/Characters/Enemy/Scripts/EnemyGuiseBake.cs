using System;
using UnityEngine;

namespace Musou
{
    /// <summary>Один облик врага, приготовленный для толпы. Собирает его EnemyCrowdBaker, руками не править.</summary>
    [PreferBinarySerialization]
    public sealed class EnemyGuiseBake : ScriptableObject
    {
        [Serializable]
        public sealed class Detail
        {
            public int triangles;
            /// <summary>
            /// Все кадры в одном меше, треугольники у них общие. Сабмеш это кадр и материал: кадр * materials.Length + материал.
            /// Порядок кадров: Idle, Run, потом клипы появления.
            /// </summary>
            public Mesh mesh;
            /// <summary>Номера материалов.</summary>
            public int[] materials;
        }

        public GameObject prefab;
        public Material[] materials;
        /// <summary>От подробного к простому. Пусто, если доля облика 0: в толпе его нет, запечён он только ради разрезов.</summary>
        public Detail[] details = Array.Empty<Detail>();
        /// <summary>Облегчённые меши для ближних врагов, по порядку SkinnedMeshRenderer в префабе.</summary>
        public Mesh[] puppetMeshes;
        /// <summary>Те же меши одним: пока враг цел, рисуется он, процессору это заметно дешевле. По частям враг нужен, только когда его разрубили.</summary>
        public Mesh puppetWhole;
        /// <summary>Чем он покрашен: x — номер SkinnedMeshRenderer в префабе, y — номер материала на нём.</summary>
        public Vector2Int[] wholeMaterials;
        /// <summary>Тень ближнего врага: весь он одним простым мешем на тех же костях. Рисуется втрое дешевле, чем тень от настоящей модели.</summary>
        public Mesh puppetShade;
        /// <summary>Кости обоих мешей: x — номер SkinnedMeshRenderer в префабе, y — номер кости в нём.</summary>
        public Vector2Int[] mergedBones;
    }
}
