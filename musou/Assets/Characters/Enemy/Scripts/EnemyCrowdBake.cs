using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Облегчённый враг для толпы: каждый кадр бега и айдла лежит готовым мешем, поэтому дальним врагам
    /// не нужны ни Animator, ни скиннинг. Здесь общее для всех обликов, сами меши у каждого облика в своём файле, а ссылки на них в наборах уровней, EnemyGuises.
    /// Собирает его EnemyCrowdBaker, руками не править.
    /// </summary>
    [PreferBinarySerialization]
    public sealed class EnemyCrowdBake : ScriptableObject
    {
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

        [Serializable]
        public struct Look
        {
            public string name, print;
        }

        /// <summary>Какой версией EnemyCrowdBaker запечено. Старое он перепекает сам.</summary>
        [HideInInspector] public int version;
        /// <summary>С чего запечён каждый облик. По этому видно, кого пора перепечь: остальных не трогаем.</summary>
        [HideInInspector] public Look[] looks = Array.Empty<Look>();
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

        public bool IsReady => births != null && births.Length > 0 && runToIdle != null && runToIdle.Length > 0;
    }
}
