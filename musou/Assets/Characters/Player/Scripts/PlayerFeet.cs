using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Стопы ложатся на землю под героиней: на склоне, на ступеньке, на краю камня.
    /// Клипы сделаны для ровного пола. Здесь каждая стопа держит ту же высоту над настоящей землёй, что в клипе была над полом,
    /// подошва ложится по поверхности, таз опускается, если нижняя нога не достаёт.
    /// Стоя землю щупаем под каждой стопой. На бегу берём одну плоскость под героиней: иначе на ступенях ноги бы дёргались.
    /// Поднятую ногу (мах, удар ногой, шаг) не трогаем, в воздухе всё гаснет. На ровном полу клип остаётся как есть.
    /// </summary>
    [DefaultExecutionOrder(12)] // после PlayerFlight: модель уже наклонена
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerFeet : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f), Tooltip("Общая сила. 0 — как в клипе")] private float strength = 1f;
        [SerializeField] private LayerMask ground = Physics.DefaultRaycastLayers;

        [Header("Пределы, м")]
        [SerializeField, Tooltip("Насколько ниже героини может стоять стопа. Глубже — нога висит, как в клипе")] private float deepest = 0.38f;
        [SerializeField, Tooltip("Насколько выше")] private float highest = 0.35f;
        [SerializeField, Range(0f, 50f), Tooltip("Насколько подошва наклоняется, градусы")] private float ankle = 35f;
        [SerializeField, Tooltip("Стопа поднята над полом клипа: с какой высоты землю ещё держит и с какой уже нет")] private Vector2 lift = new Vector2(0.06f, 0.3f);

        [SerializeField, Range(0f, 1f), Tooltip("Насколько нижняя нога распрямляется, прежде чем просесть тазом")] private float straighten = 0.7f;

        [Header("Темп, секунды")]
        [SerializeField, Tooltip("За сколько стопа находит новую высоту")] private float footTime = 0.07f;
        [SerializeField, Tooltip("За сколько оседает таз")] private float hipsTime = 0.12f;
        [SerializeField, Tooltip("За сколько привыкает к новому склону")] private float slopeTime = 0.09f;
        [SerializeField, Tooltip("За сколько включается после приземления")] private float landTime = 0.16f;

        [Header("Стоит или бежит")]
        [SerializeField, Tooltip("Скорость, м/с: до первой щупает землю под каждой стопой, после второй бежит по общей плоскости")] private Vector2 speeds = new Vector2(1f, 4f);

        private const float ProbeAbove = 0.6f; // луч начинаем выше ступеньки, но ниже пояса
        private const float BentKnee = 35f;    // с такого сгиба в клипе колену уже можно верить, градусы
        private const float SteepestY = 0.6f;  // круче этого (около 53°) не пол, а стена

        private sealed class Leg
        {
            public Transform thigh, shin, foot, toes;
            public float ankleRest, toesRest;    // высота в исходной позе
            public float step, stepSpeed;        // насколько земля под стопой отличается от общей плоскости
            public Vector3 normal = Vector3.up;
            // за кадр
            public float height, plant, shift;
            public Vector3 place;
            public Quaternion turn;
        }

        private PlayerController player;
        private CharacterController body;
        private Transform model, hips;
        private Leg[] legs;
        private float weight, weightSpeed, stands, standsSpeed, gap, gapSpeed, sink, sinkSpeed;
        private Vector3 slope = Vector3.up;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            body = GetComponent<CharacterController>();
            var animator = GetComponentInChildren<Animator>();
            model = animator.transform;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            legs = new[]
            {
                Find(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes),
                Find(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes),
            };
            if (hips == null || legs[0] == null || legs[1] == null) enabled = false; // модель без ног: ставить нечего
        }

        private Leg Find(Animator animator, HumanBodyBones thigh, HumanBodyBones shin, HumanBodyBones foot, HumanBodyBones toes)
        {
            var leg = new Leg
            {
                thigh = animator.GetBoneTransform(thigh), shin = animator.GetBoneTransform(shin),
                foot = animator.GetBoneTransform(foot), toes = animator.GetBoneTransform(toes),
            };
            if (leg.thigh == null || leg.shin == null || leg.foot == null) return null;
            // Аниматор ещё не работал: модель стоит в исходной позе, подошвы на полу.
            leg.ankleRest = model.InverseTransformPoint(leg.foot.position).y;
            leg.toesRest = leg.toes != null ? model.InverseTransformPoint(leg.toes.position).y : 0f;
            return leg;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool air = player.IsAirborne;
            weight = Mathf.SmoothDamp(weight, air ? 0f : strength, ref weightSpeed, air ? 0.04f : landTime * 0.5f, Mathf.Infinity, dt);
            Vector3 velocity = body.velocity;
            velocity.y = 0f;
            float still = 1f - Mathf.InverseLerp(speeds.x, speeds.y, velocity.magnitude);
            stands = Mathf.SmoothDamp(stands, still, ref standsSpeed, 0.08f, Mathf.Infinity, dt);

            // Плоскость под героиней.
            Vector3 root = transform.position;
            bool floor = Probe(root, out Vector3 under, out Vector3 normal);
            slope = Vector3.Slerp(slope, floor ? normal : Vector3.up, 1f - Mathf.Exp(-dt / Mathf.Max(slopeTime, 0.001f)));
            gap = Mathf.SmoothDamp(gap, floor ? under.y - root.y : 0f, ref gapSpeed, footTime, Mathf.Infinity, dt);
            if (weight < 0.005f) return;

            float drop = 0f;
            foreach (Leg leg in legs)
            {
                Look(leg, root, dt);
                drop = Mathf.Min(drop, Lack(leg));
            }

            // Таз оседает ровно настолько, чтобы нижняя нога достала: сначала она распрямляется сама.
            sink = Mathf.SmoothDamp(sink, Mathf.Max(drop, -deepest), ref sinkSpeed, hipsTime, Mathf.Infinity, dt);
            Vector3 lower = Vector3.up * (sink * weight);
            hips.position += lower;
            foreach (Leg leg in legs) Plant(leg, lower);
        }

        /// <summary>Где стопа в клипе и на сколько её сдвинуть, чтобы над землёй она была на той же высоте.</summary>
        private void Look(Leg leg, Vector3 root, float dt)
        {
            leg.place = leg.foot.position;
            leg.turn = leg.foot.rotation;
            // Высоту берём в осях модели: наклон корпуса в повороте не должен топить внутреннюю стопу.
            leg.height = model.InverseTransformPoint(leg.place).y;
            float raised = leg.height - leg.ankleRest;
            Vector3 toes = leg.toes != null ? leg.toes.position : leg.place;
            if (leg.toes != null) raised = Mathf.Min(raised, model.InverseTransformPoint(toes).y - leg.toesRest); // на носочке это тоже опора
            leg.plant = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lift.x, lift.y, raised));

            // Землю щупаем под пяткой и под носком и встаём на то, что выше: край ступеньки не должен пройти сквозь стопу.
            float step = 0f;
            Vector3 normal = slope;
            if (stands > 0.01f && leg.plant > 0.01f)
            {
                bool heel = Feel(root, leg.place, out float under, out Vector3 heelUp), tip = Feel(root, toes, out float ahead, out Vector3 tipUp);
                if (heel || tip)
                {
                    bool byHeel = heel && (!tip || under >= ahead);
                    step = byHeel ? under : ahead;
                    normal = byHeel ? heelUp : tipUp;
                }
            }
            leg.step = Mathf.SmoothDamp(leg.step, step * stands, ref leg.stepSpeed, footTime, Mathf.Infinity, dt);
            leg.normal = Vector3.Slerp(leg.normal, Vector3.Slerp(slope, normal, stands), 1f - Mathf.Exp(-dt / Mathf.Max(footTime, 0.001f)));
            // Лодыжка держится над подошвой вдоль нормали: на склоне по вертикали это чуть больше.
            float tall = leg.height + leg.ankleRest * (1f / Mathf.Max(leg.normal.y, SteepestY) - 1f);
            leg.shift = Plane(root, leg.place) + leg.step + tall - leg.place.y;
        }

        /// <summary>Насколько земля под точкой выше или ниже общей плоскости.</summary>
        private bool Feel(Vector3 root, Vector3 at, out float step, out Vector3 up)
        {
            bool found = Probe(new Vector3(at.x, root.y, at.z), out Vector3 point, out up);
            step = found ? point.y - Plane(root, at) : 0f;
            return found;
        }

        /// <summary>На сколько опустить таз, чтобы нога достала до своей точки. Ноль, если и так достаёт.</summary>
        private float Lack(Leg leg)
        {
            Vector3 hip = leg.thigh.position, to = leg.place + Vector3.up * leg.shift - hip;
            float full = (leg.shin.position - hip).magnitude + (leg.place - leg.shin.position).magnitude, now = (leg.place - hip).magnitude;
            float reach = Mathf.Lerp(now, full, straighten), across = to.x * to.x + to.z * to.z;
            float down = reach * reach > across ? Mathf.Sqrt(reach * reach - across) : 0f;
            return Mathf.Min(to.y + down, 0f) * leg.plant;
        }

        /// <summary>Высота общей плоскости под точкой.</summary>
        private float Plane(Vector3 root, Vector3 at) =>
            root.y + gap - ((at.x - root.x) * slope.x + (at.z - root.z) * slope.z) / Mathf.Max(slope.y, SteepestY);

        private void Plant(Leg leg, Vector3 lower)
        {
            float hold = leg.plant * weight;
            if (hold < 0.005f) return;

            // Поднятая нога едет вместе с тазом, опорная идёт к земле.
            Vector3 target = Vector3.Lerp(leg.place + lower, leg.place + Vector3.up * leg.shift, hold);
            Bend(leg, target);

            // Подошва по поверхности: поворот стопы из клипа считаем от пола, а не от наклонённой модели.
            Quaternion flat = transform.rotation * (Quaternion.Inverse(model.rotation) * leg.turn);
            Quaternion laid = Quaternion.FromToRotation(Vector3.up, leg.normal) * flat;
            leg.foot.rotation = Quaternion.Slerp(leg.turn, Quaternion.RotateTowards(leg.turn, laid, ankle), hold);
        }

        /// <summary>
        /// Сгибает ногу так, чтобы лодыжка пришла в точку. Согнутое колено смотрит туда же, куда в клипе.
        /// У почти прямой ноги направление колена случайное, поэтому, сгибаясь сильнее клипа, она ведёт колено за носком.
        /// </summary>
        private void Bend(Leg leg, Vector3 target)
        {
            Vector3 hip = leg.thigh.position, knee = leg.shin.position, foot = leg.foot.position;
            float upper = (knee - hip).magnitude, under = (foot - knee).magnitude;
            float now = (foot - hip).magnitude;
            Vector3 want = target - hip;
            float reach = Mathf.Clamp(want.magnitude, Mathf.Abs(upper - under) + 0.02f, (upper + under) * 0.999f);
            if (upper < 0.01f || under < 0.01f || now < 0.01f || want.sqrMagnitude < 0.0001f) return;

            // Ось сгиба из клипа. Нога прямая как палка — берём ось так, чтобы колено ушло вперёд, а не вбок.
            Vector3 axis = Vector3.Cross(knee - hip, foot - knee);
            axis = axis.sqrMagnitude > 0.00001f * upper * under ? axis.normalized : transform.right;
            float bent = Corner(now, upper, under), wanted = Corner(reach, upper, under);
            leg.shin.rotation = Quaternion.AngleAxis((bent - wanted) * Mathf.Rad2Deg, axis) * leg.shin.rotation;
            Quaternion aim = Quaternion.FromToRotation(leg.foot.position - hip, want);
            leg.thigh.rotation = aim * leg.thigh.rotation;

            if (leg.toes == null) return;
            float straight = 1f - Mathf.Clamp01((180f - bent * Mathf.Rad2Deg) / BentKnee), extra = Mathf.Clamp01((bent - wanted) * Mathf.Rad2Deg / 25f);
            if (straight * extra < 0.01f) return;
            Vector3 along = want.normalized, side = aim * axis, forward = Vector3.Cross(leg.toes.position - leg.foot.position, along);
            side -= along * Vector3.Dot(side, along);
            forward -= along * Vector3.Dot(forward, along);
            if (side.sqrMagnitude < 0.0001f || forward.sqrMagnitude < 0.0001f) return;
            float swing = Vector3.Angle(side, forward) * Mathf.Sign(Vector3.Dot(Vector3.Cross(side, forward), along));
            leg.thigh.rotation = Quaternion.AngleAxis(swing * straight * extra, along) * leg.thigh.rotation;
        }

        /// <summary>Угол в колене, радианы, если от бедра до лодыжки столько-то.</summary>
        private static float Corner(float reach, float upper, float under) =>
            Mathf.Acos(Mathf.Clamp((upper * upper + under * under - reach * reach) / (2f * upper * under), -1f, 1f));

        /// <summary>Пол рядом с высотой героини. Стены, крутые бока и слишком далёкая земля не в счёт.</summary>
        private bool Probe(Vector3 at, out Vector3 point, out Vector3 normal)
        {
            point = at;
            normal = Vector3.up;
            Vector3 from = at + Vector3.up * ProbeAbove;
            if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, ProbeAbove + deepest, ground, QueryTriggerInteraction.Ignore)) return false;
            if (hit.collider == body || hit.normal.y < SteepestY || hit.point.y > at.y + highest) return false;
            point = hit.point;
            normal = hit.normal;
            return true;
        }
    }
}
