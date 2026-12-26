using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Кости сгиба в бёдрах (LeftHip, RightHip): стоят посередине между тазом и бедром, без них шорты на сгибе сминаются.
    /// В клипах их нет, потому что ноги после клипа ещё двигают PlayerFeet и позы для окон. Создавать, пока модель стоит в исходной позе.
    /// У персонажа без таких костей ничего не делает.
    /// </summary>
    public sealed class HeroCreases
    {
        private readonly Transform hips;
        private readonly Transform[] thighs, folds;
        private readonly Quaternion hipsRest;
        private readonly Quaternion[] thighsRest, foldsRest;

        public HeroCreases(Animator animator)
        {
            Quaternion model = Quaternion.Inverse(animator.transform.rotation);
            Quaternion Rest(Transform bone) => bone != null ? model * bone.rotation : Quaternion.identity;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            thighs = new[] { animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg), animator.GetBoneTransform(HumanBodyBones.RightUpperLeg) };
            folds = hips != null ? new[] { hips.Find("LeftHip"), hips.Find("RightHip") } : new Transform[2];
            hipsRest = Rest(hips);
            thighsRest = new[] { Rest(thighs[0]), Rest(thighs[1]) };
            foldsRest = new[] { Rest(folds[0]), Rest(folds[1]) };
        }

        /// <summary>Звать последним, когда таз и ноги уже на своих местах.</summary>
        public void Fold()
        {
            for (int i = 0; i < 2; i++)
                if (folds[i] != null) folds[i].rotation = Quaternion.Slerp(Turn(hips, hipsRest), Turn(thighs[i], thighsRest[i]), 0.5f) * foldsRest[i];
        }

        /// <summary>Поворот кости от исходной позы.</summary>
        private static Quaternion Turn(Transform bone, Quaternion rest) => bone.rotation * Quaternion.Inverse(rest);
    }
}
