using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Облегчённый враг для толпы: каждый кадр бега и айдла лежит готовым мешем, поэтому дальним врагам
    /// не нужны ни Animator, ни скиннинг. Здесь общее для всех обликов, сами меши у каждого облика в своём файле.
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

        /// <summary>Какой версией EnemyCrowdBaker запечено. Старое он перепекает сам.</summary>
        [HideInInspector] public int version;
        /// <summary>Список обликов с долями.</summary>
        public EnemyGuises list;
        public EnemyGuiseBake[] guises;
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

        public bool IsReady => births != null && births.Length > 0 && guises != null && Array.Exists(guises, g => g != null && g.details.Length > 0);

        /// <summary>До какой доли идёт каждый облик, по нарастающей, последняя 1. Для CrowdBatch.GuiseOf.</summary>
        public float[] Edges()
        {
            var edges = new float[guises.Length];
            float sum = 0f, even = 0f;
            foreach (EnemyGuiseBake guise in guises)
            {
                if (guise.details.Length == 0) continue; // ещё не запечён, показать нечего
                sum += list.Share(guise.prefab);
                even++;
            }
            float reached = 0f;
            for (int i = 0; i < edges.Length; i++)
            {
                if (guises[i].details.Length > 0) reached += sum > 0f ? list.Share(guises[i].prefab) / sum : 1f / even;
                edges[i] = Mathf.Min(reached, 1f);
            }
            return edges;
        }

        /// <summary>Готовый рисовальщик дальней толпы.</summary>
        public CrowdBatch Batch(int layer) => new CrowdBatch(
            Array.ConvertAll(guises, g => Array.ConvertAll(g.details, d => new CrowdBatch.Detail { Mesh = d.mesh, Materials = Array.ConvertAll(d.materials, m => g.materials[m]) })),
            Edges(), Frames, layer);
    }
}
