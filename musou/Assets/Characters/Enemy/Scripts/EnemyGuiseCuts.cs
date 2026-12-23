using System;
using UnityEngine;

namespace Musou
{
    /// <summary>Один облик врага, нарезанный на куски. Собирает его EnemyCutsBaker, руками не править. Настройки — в EnemyCuts.</summary>
    [PreferBinarySerialization]
    public sealed class EnemyGuiseCuts : ScriptableObject
    {
        public GameObject prefab;
        /// <summary>Модель врага с аниматором, из неё делаются половины.</summary>
        public Animator model;
        /// <summary>Чем покрашены мелкие куски. Последний это срез.</summary>
        public Material[] materials;
        [HideInInspector] public EnemyCuts.Cut[] cuts = Array.Empty<EnemyCuts.Cut>();
    }
}
