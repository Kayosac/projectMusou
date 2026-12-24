using UnityEngine;

namespace Musou
{
    /// <summary>Сгибает ногу или руку так, чтобы лодыжка или кисть пришла в точку. Общее для PlayerFit и PlayerFeet.</summary>
    internal static class LimbIk
    {
        private const float BentKnee = 35f; // с такого сгиба в клипе колену уже можно верить, градусы

        /// <summary>
        /// Согнутое колено смотрит туда же, куда в клипе.
        /// У почти прямой ноги направление колена случайное, поэтому, сгибаясь сильнее клипа, она ведёт колено за носком.
        /// </summary>
        public static void Bend(Transform thigh, Transform shin, Transform foot, Transform toes, Vector3 target, Vector3 right)
        {
            Vector3 hip = thigh.position, knee = shin.position, ankle = foot.position;
            float upper = (knee - hip).magnitude, under = (ankle - knee).magnitude;
            float now = (ankle - hip).magnitude;
            Vector3 want = target - hip;
            float reach = Mathf.Clamp(want.magnitude, Mathf.Abs(upper - under) + 0.02f, (upper + under) * 0.999f);
            if (upper < 0.01f || under < 0.01f || now < 0.01f || want.sqrMagnitude < 0.0001f) return;

            // Ось сгиба из клипа. Нога прямая как палка — берём ось так, чтобы колено ушло вперёд, а не вбок.
            Vector3 axis = Vector3.Cross(knee - hip, ankle - knee);
            axis = axis.sqrMagnitude > 0.00001f * upper * under ? axis.normalized : right;
            float bent = Corner(now, upper, under), wanted = Corner(reach, upper, under);
            shin.rotation = Quaternion.AngleAxis((bent - wanted) * Mathf.Rad2Deg, axis) * shin.rotation;
            Quaternion aim = Quaternion.FromToRotation(foot.position - hip, want);
            thigh.rotation = aim * thigh.rotation;

            if (toes == null) return;
            float straight = 1f - Mathf.Clamp01((180f - bent * Mathf.Rad2Deg) / BentKnee), extra = Mathf.Clamp01((bent - wanted) * Mathf.Rad2Deg / 25f);
            if (straight * extra < 0.01f) return;
            Vector3 along = want.normalized, side = aim * axis, forward = Vector3.Cross(toes.position - foot.position, along);
            side -= along * Vector3.Dot(side, along);
            forward -= along * Vector3.Dot(forward, along);
            if (side.sqrMagnitude < 0.0001f || forward.sqrMagnitude < 0.0001f) return;
            float swing = Vector3.Angle(side, forward) * Mathf.Sign(Vector3.Dot(Vector3.Cross(side, forward), along));
            thigh.rotation = Quaternion.AngleAxis(swing * straight * extra, along) * thigh.rotation;
        }

        /// <summary>Угол в колене, радианы, если от бедра до лодыжки столько-то.</summary>
        private static float Corner(float reach, float upper, float under) =>
            Mathf.Acos(Mathf.Clamp((upper * upper + under * under - reach * reach) / (2f * upper * under), -1f, 1f));
    }
}
