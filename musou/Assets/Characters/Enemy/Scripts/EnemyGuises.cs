using System;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Облики обычного врага: какие бывают и как часто встречаются. Число, скорость, здоровье и удар у всех общие, из Enemy.prefab:
    /// префабы обликов это его варианты с другой моделью.
    /// Доли читаются на старте игры, перепекать толпу ради них не нужно. Новый облик или облик, у которого доля была 0, запечётся сам.
    /// </summary>
    public sealed class EnemyGuises : ScriptableObject
    {
        [Serializable]
        public struct Guise
        {
            public GameObject prefab;
            [Min(0f), Tooltip("Как часто встречается по сравнению с остальными. 0 — в толпе не бывает, но если такой враг стоит в сцене, разрубить его можно")] public float share;
        }

        public Guise[] guises = Array.Empty<Guise>();

        public float Share(GameObject prefab)
        {
            foreach (Guise guise in guises) if (guise.prefab == prefab) return Mathf.Max(guise.share, 0f);
            return 0f;
        }
    }
}
