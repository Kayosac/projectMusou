using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Поправки позы под фигуру героини. Клипы записаны на манекене X Bot: у него жёсткие детали и босые ступни.
    /// Живой таз не сгибается так сильно, а каблук уже держит стопу вытянутой, и ещё раз вытягивать её нельзя.
    /// Одни и те же поправки применяют PlayerFit в игре и PlayerFitting в редакторе, когда считает кривые: поменял числа здесь — пересобрать клипы.
    /// Создавать, пока модель стоит в исходной позе.
    /// </summary>
    public sealed class HeroFigure
    {
        // Лодыжка, градусы от стойки на каблуках: с какого угла начинает упираться и дальше какого не идёт.
        private static readonly Vector2 Point = new Vector2(14f, 44f), Flex = new Vector2(32f, 56f); // носок вниз и носок к голени
        private static readonly Vector2 ToesUp = new Vector2(22f, 45f), ToesDown = new Vector2(3f, 10f);

        private sealed class Leg
        {
            public Transform thigh, shin, foot, toes, fold;
            public Quaternion thighRest, shinRest, footRest, toesRest, foldRest;
        }

        private readonly Transform hips, spine, chest, upper;
        private readonly Transform[] arm;
        private readonly Leg[] legs;
        private readonly Quaternion hipsRest;

        /// <summary>Все нужные кости на месте.</summary>
        public bool IsWhole { get; }

        public HeroFigure(Animator animator)
        {
            Quaternion model = Quaternion.Inverse(animator.transform.rotation);
            Quaternion Rest(Transform bone) => bone != null ? model * bone.rotation : Quaternion.identity;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            upper = animator.GetBoneTransform(HumanBodyBones.UpperChest);
            arm = new[] { animator.GetBoneTransform(HumanBodyBones.LeftUpperArm), animator.GetBoneTransform(HumanBodyBones.LeftLowerArm), animator.GetBoneTransform(HumanBodyBones.LeftHand) };
            hipsRest = Rest(hips);
            Leg Make(HumanBodyBones a, HumanBodyBones b, HumanBodyBones c, HumanBodyBones d, string fold)
            {
                var leg = new Leg { thigh = animator.GetBoneTransform(a), shin = animator.GetBoneTransform(b), foot = animator.GetBoneTransform(c), toes = animator.GetBoneTransform(d), fold = hips != null ? hips.Find(fold) : null };
                (leg.thighRest, leg.shinRest, leg.footRest, leg.toesRest, leg.foldRest) = (Rest(leg.thigh), Rest(leg.shin), Rest(leg.foot), Rest(leg.toes), Rest(leg.fold));
                return leg;
            }
            legs = new[]
            {
                Make(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, "LeftHip"),
                Make(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes, "RightHip"),
            };
            IsWhole = hips != null && spine != null && arm[2] != null && legs[0].foot != null && legs[1].foot != null;
        }

        /// <summary>Поворот кости от исходной позы: вперёд, вверх и вправо у него как у самой героини.</summary>
        private static Quaternion Turn(Transform bone, Quaternion rest) => bone.rotation * Quaternion.Inverse(rest);

        /// <summary>Наклон вокруг поперечной оси, плюс — носом вниз.</summary>
        private static float Pitch(Quaternion turn)
        {
            Vector3 ahead = turn * Vector3.forward;
            return Mathf.Atan2(-ahead.y, ahead.z) * Mathf.Rad2Deg;
        }

        /// <summary>До from как есть, дальше упирается всё сильнее и до to не доходит.</summary>
        private static float Soft(float angle, Vector2 limit) => angle <= limit.x ? angle : limit.x + (limit.y - limit.x) * (1f - Mathf.Exp((limit.x - angle) / (limit.y - limit.x)));

        /// <summary>Насколько бедро подтянуто к животу, градусы: 0 стоит, 90 сидит. Больше из двух ног.</summary>
        public float Fold()
        {
            float most = -180f;
            foreach (Leg leg in legs)
            {
                Vector3 way = Quaternion.Inverse(Turn(hips, hipsRest)) * (leg.shin.position - leg.thigh.position);
                float angle = Mathf.Atan2(way.z, -way.y) * Mathf.Rad2Deg;
                most = Mathf.Max(most, angle < -100f ? angle + 360f : angle);
            }
            return most;
        }

        /// <summary>Подворачивает таз под себя. Ноги и грудь смотрят туда же, куда смотрели, изгиб забирает поясница.</summary>
        public void Tuck(float degrees)
        {
            if (Mathf.Abs(degrees) < 0.05f) return;
            Quaternion spin = Quaternion.AngleAxis(-degrees, Turn(hips, hipsRest) * Vector3.right);
            Quaternion low = spine.rotation, mid = chest != null ? chest.rotation : default, high = upper != null ? upper.rotation : default, left = legs[0].thigh.rotation, right = legs[1].thigh.rotation;
            Vector3 joint = (legs[0].thigh.position + legs[1].thigh.position) * 0.5f;
            hips.SetPositionAndRotation(joint + spin * (hips.position - joint), spin * hips.rotation);
            spine.rotation = Quaternion.Slerp(Quaternion.identity, spin, upper != null ? 0.55f : 0.4f) * low;
            if (chest != null) chest.rotation = upper != null ? Quaternion.Slerp(Quaternion.identity, spin, 0.22f) * mid : mid;
            if (upper != null) upper.rotation = high;
            legs[0].thigh.rotation = left;
            legs[1].thigh.rotation = right;
        }

        /// <summary>Каблук: лодыжка вытягивается и поджимается меньше, чем у босой ступни, подошва в носке гнётся меньше.</summary>
        public void Heels()
        {
            foreach (Leg leg in legs)
            {
                Quaternion shin = Turn(leg.shin, leg.shinRest), foot = Turn(leg.foot, leg.footRest), toes = leg.toes != null ? leg.toes.rotation : default;
                float bend = Pitch(Quaternion.Inverse(shin) * foot), kept = bend >= 0f ? Soft(bend, Point) : -Soft(-bend, Flex);
                leg.foot.rotation = Quaternion.AngleAxis(kept - bend, foot * Vector3.right) * leg.foot.rotation;
                if (leg.toes == null) continue;
                // Носок остаётся лежать, как лежал, пока хватает гибкости подошвы.
                leg.toes.rotation = toes;
                foot = Turn(leg.foot, leg.footRest);
                bend = Pitch(Quaternion.Inverse(foot) * Turn(leg.toes, leg.toesRest));
                kept = bend >= 0f ? Soft(bend, ToesDown) : -Soft(-bend, ToesUp);
                leg.toes.rotation = Quaternion.AngleAxis(kept - bend, foot * Vector3.right) * leg.toes.rotation;
            }
        }

        /// <summary>Таз едет на body вдоль up, лодыжки приходят на свои места плюс a и b. Стопы не поворачиваются.</summary>
        public void Stand(Vector3 up, Vector3 side, float body, float a, float b)
        {
            Vector3 leftAt = legs[0].foot.position + up * a, rightAt = legs[1].foot.position + up * b;
            hips.position += up * body;
            Put(legs[0], leftAt, side);
            Put(legs[1], rightAt, side);
        }

        private static void Put(Leg leg, Vector3 at, Vector3 side)
        {
            Quaternion turn = leg.foot.rotation;
            LimbIk.Bend(leg.thigh, leg.shin, leg.foot, leg.toes, at, side);
            leg.foot.rotation = turn;
        }

        /// <summary>Отводит левую кисть вместе с тем, что в ней. Поворот кисти прежний.</summary>
        public void Reach(Vector3 way, Vector3 side)
        {
            Quaternion turn = arm[2].rotation;
            LimbIk.Bend(arm[0], arm[1], arm[2], null, arm[2].position + way, side);
            arm[2].rotation = turn;
        }

        /// <summary>Кости сгиба в бёдрах (LeftHip, RightHip) встают посередине между тазом и бедром: без них шорты на сгибе сминаются. Звать последним.</summary>
        public void Creases()
        {
            Quaternion pelvis = Turn(hips, hipsRest);
            foreach (Leg leg in legs)
                if (leg.fold != null) leg.fold.rotation = Quaternion.Slerp(pelvis, Turn(leg.thigh, leg.thighRest), 0.5f) * leg.foldRest;
        }
    }
}
