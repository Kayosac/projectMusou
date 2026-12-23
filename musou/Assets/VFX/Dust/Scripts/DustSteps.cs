using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Ловит момент, когда стопа пришла на землю. Смотрит на сами кости после всех поправок, а не на время в клипе,
    /// поэтому новый бег, новая модель и любой темп подхватываются без настройки.
    /// Шаг — это когда стопа заметно опустилась и перестала опускаться.
    /// </summary>
    public sealed class DustSteps
    {
        private const float Drop = 0.09f; // меньше этого не шаг, а дрожь, м

        private sealed class Foot
        {
            public Transform ankle, toes;
            public float top = float.MinValue, last;
            public Vector3 Place => toes != null ? (ankle.position + toes.position) * 0.5f : ankle.position;
        }

        private readonly Transform root;
        private readonly Foot[] feet;
        private float walked;
        private int side;

        public DustSteps(Transform root, Animator animator)
        {
            this.root = root;
            if (animator == null || !animator.isHuman) return;
            Foot left = Find(animator, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes), right = Find(animator, HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
            if (left != null && right != null) feet = new[] { left, right };
        }

        private static Foot Find(Animator animator, HumanBodyBones ankle, HumanBodyBones toes)
        {
            Transform bone = animator.GetBoneTransform(ankle);
            return bone != null ? new Foot { ankle = bone, toes = animator.GetBoneTransform(toes) } : null;
        }

        /// <summary>Где сейчас стопа. У модели без скелета — рядом с серединой.</summary>
        public Vector3 Place(int foot) => feet != null ? feet[foot].Place : root.position + root.right * (foot == 0 ? -0.15f : 0.15f);

        /// <summary>Забыть, что было: после полёта и заноса стопы начинают заново.</summary>
        public void Reset()
        {
            walked = 0f;
            if (feet != null) foreach (Foot foot in feet) foot.top = float.MinValue;
        }

        /// <summary>Встала ли эта стопа на землю в этом кадре. Звать каждый кадр для обеих, пока героиня на земле.</summary>
        public bool Lands(int index, float speed, float dt)
        {
            if (feet == null)
            {
                // Без скелета считаем шаги по пройденному пути.
                if (index != side) return false;
                walked += speed * dt;
                if (walked < 2.6f) return false;
                walked = 0f;
                side = 1 - side;
                return true;
            }

            Foot foot = feet[index];
            float height = foot.ankle.position.y;
            if (foot.toes != null) height = Mathf.Min(height, foot.toes.position.y);
            height -= root.position.y;
            if (foot.top == float.MinValue)
            {
                foot.top = foot.last = height;
                return false;
            }
            foot.top = Mathf.Max(foot.top, height);
            bool lands = foot.top - height > Drop && height > foot.last - 0.006f * Mathf.Max(dt * 60f, 1f);
            foot.last = height;
            if (lands) foot.top = height;
            return lands;
        }
    }
}
