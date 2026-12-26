using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Набор врагов: какие облики бывают на уровне и как часто встречаются. Какой набор на уровне, написано у EnemyCrowd в сцене.
    /// Число, скорость, здоровье и удар у всех общие, из Enemy.prefab: префабы обликов это его варианты с другой моделью.
    /// Уровень держит в памяти только свой набор. Поэтому запечённые модели записаны здесь, а не в общем файле толпы.
    /// Доли читаются на старте игры, перепекать толпу ради них не нужно. Новый облик или облик, у которого доля была 0, запечётся сам.
    /// </summary>
    [CreateAssetMenu(menuName = "Musou/Набор врагов", fileName = "Enemies")]
    public sealed class EnemyGuises : ScriptableObject
    {
        [Serializable]
        public struct Guise
        {
            public GameObject prefab;
            [Min(0f), Tooltip("Как часто встречается по сравнению с остальными. 0 — в толпе не бывает, но если такой враг стоит в сцене, разрубить его можно")] public float share;
            /// <summary>Тот же облик для толпы и для разрезов. Вписывает EnemyCrowdBaker.</summary>
            [HideInInspector] public EnemyGuiseBake bake;
            [HideInInspector] public EnemyGuiseCuts cuts;

            /// <summary>Доля, с которой он и правда выходит в толпу: незапечённого показать нечем.</summary>
            public float Luck => bake != null && bake.details.Length > 0 ? Mathf.Max(share, 0f) : 0f;
        }

        public Guise[] guises = Array.Empty<Guise>();

        /// <summary>Набор для сцен, где свой не назначен. Грузится, только когда понадобился.</summary>
        public static EnemyGuises Spare => Resources.Load<EnemyGuises>("EnemyGuises");

        public bool IsReady => Array.Exists(guises, g => g.Luck > 0f);

        /// <summary>До какой доли идёт каждый облик, по нарастающей, последняя 1. Для CrowdBatch.GuiseOf.</summary>
        public float[] Edges()
        {
            var edges = new float[guises.Length];
            float sum = 0f, reached = 0f;
            foreach (Guise guise in guises) sum += guise.Luck;
            for (int i = 0; i < edges.Length; i++)
            {
                reached += guises[i].Luck / Mathf.Max(sum, 0.0001f);
                edges[i] = Mathf.Min(reached, 1f);
            }
            // Из-за округления последняя доля бывает чуть меньше единицы, и кто-то редкий стал бы обликом, которого нет.
            for (int i = edges.Length - 1; i >= 0; i--)
            {
                edges[i] = 1f;
                if (guises[i].Luck > 0f) break;
            }
            return edges;
        }

        /// <summary>Готовый рисовальщик дальней толпы.</summary>
        /// <param name="frames">Сколько кадров запечено, EnemyCrowdBake.Frames.</param>
        public CrowdBatch Batch(int frames, int layer) => new CrowdBatch(
            Array.ConvertAll(guises, g => g.Luck > 0f ? Array.ConvertAll(g.bake.details, d => new CrowdBatch.Detail { Mesh = d.mesh, Materials = Array.ConvertAll(d.materials, m => g.bake.materials[m]) }) : Array.Empty<CrowdBatch.Detail>()),
            Edges(), frames, layer);
    }
}
