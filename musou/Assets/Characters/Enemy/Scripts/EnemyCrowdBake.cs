using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Облегчённый враг для толпы: каждый кадр бега и айдла лежит готовым мешем, поэтому дальним врагам
    /// не нужны ни Animator, ни скиннинг. Собирает его EnemyCrowdBaker из Enemy.prefab, руками не править.
    /// </summary>
    [PreferBinarySerialization]
    public sealed class EnemyCrowdBake : ScriptableObject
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

        [Serializable]
        public struct Birth
        {
            public int firstFrame, frames;
            public float length;
            /// <summary>С какого места продолжить Idle, когда вылез.</summary>
            public float toIdle;
            /// <summary>Номер варианта для параметра SpawnKind в аниматоре.</summary>
            public int kind;
        }

        public Material[] materials;
        /// <summary>От подробного к простому.</summary>
        public Detail[] details;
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
        public int idleFrames, runFrames;
        /// <summary>Клипы появления: сначала все из земли, потом все из стены.</summary>
        public Birth[] births;
        /// <summary>Сколько из них из земли.</summary>
        public int groundBirths;
        public float idleLength, runLength;
        /// <summary>Самая похожая поза другого клипа для каждого кадра: с неё он и продолжается.</summary>
        public float[] runToIdle, idleToRun;

        public int Frames
        {
            get
            {
                int frames = idleFrames + runFrames;
                foreach (Birth birth in births) frames += birth.frames;
                return frames;
            }
        }
    }
}
