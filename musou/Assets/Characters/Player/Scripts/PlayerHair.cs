using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Волосы на пружинах. Пряди — кости Hair_… внутри головы, клипы их не трогают.
    /// Каждая тянется к своей форме и отстаёт от головы: дёрнулась голова — пряди догоняют. На бегу их прижимает встречный ветер,
    /// вниз головой они свисают. Стоя прямо и без движения лежат ровно так, как сделаны на модели.
    /// </summary>
    [DefaultExecutionOrder(40)] // после всех, кто двигает голову, до PlayerFade
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerHair : MonoBehaviour
    {
        [SerializeField, Tooltip("Насколько упрямо прядь держит форму: у корня и дальше")] private Vector2 stiffness = new Vector2(520f, 330f);
        [SerializeField, Tooltip("Как быстро гаснет качание: у корня и дальше")] private Vector2 damping = new Vector2(26f, 19f);
        [SerializeField, Tooltip("Насколько прядь может отклониться, градусы: у корня и дальше")] private Vector2 limit = new Vector2(34f, 42f);
        [SerializeField, Tooltip("Встречный ветер: ускорение на каждый метр в секунду")] private float wind = 0.5f;
        [SerializeField, Range(0f, 1f), Tooltip("Насколько ветер неровный")] private float gusts = 0.6f;
        [SerializeField, Range(0f, 1f), Tooltip("Насколько волосы отстают на рывках и остановках")] private float inertia = 0.25f;
        [SerializeField, Range(0f, 1f), Tooltip("Насколько свисают, когда голова наклонена")] private float gravity = 0.5f;

        private const string Prefix = "Hair_";
        private const float Step = 1f / 240f, Fastest = 9f, Jump = 60f; // м/с: быстрее пряди не летают; быстрее героиня не бегает, её перенесло

        private sealed class Lock
        {
            public Transform bone;
            public Lock parent;
            public int depth;
            public Vector3 at;           // место и поворот в осях головы или предыдущей кости
            public Quaternion turn;
            public float length, clear, phase;
            public Vector3 tip, speed;   // относительно корня героини, в осях мира
            public Vector3 place;        // за шаг
            public Quaternion pose;
        }

        private readonly List<Lock> locks = new List<Lock>(); // сначала корни, потом то, что на них
        private Transform head;
        private Vector3 crown, upright, lastHead, lastRoot, lastRun;
        private Quaternion lastTurn;
        private float clock;
        private bool fresh = true;

        private void Awake()
        {
            var animator = GetComponentInChildren<Animator>();
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) { enabled = false; return; }
            upright = head.InverseTransformDirection(Vector3.down);
            crown = head.InverseTransformPoint(head.position + Vector3.up * 0.1f); // середина черепа
            foreach (Transform child in head)
                if (child.name.StartsWith(Prefix)) Add(child, null);
            if (locks.Count == 0) enabled = false;
        }

        private void Add(Transform bone, Lock parent)
        {
            Transform next = null;
            foreach (Transform child in bone)
                if (child.name.StartsWith(Prefix)) next = child;
            var made = new Lock
            {
                bone = bone, parent = parent, depth = parent != null ? parent.depth + 1 : 0, at = bone.localPosition, turn = bone.localRotation,
                length = next != null ? next.localPosition.magnitude : parent != null ? parent.length : 0.03f, phase = locks.Count * 1.7f,
            };
            made.clear = Vector3.Distance(head.TransformPoint(crown), bone.position + bone.up * made.length) * 0.98f;
            locks.Add(made);
            if (next != null) Add(next, made);
        }

        private void OnEnable() => fresh = true;

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 root = transform.position, at = head.position - root;
            Quaternion turn = head.rotation;
            Vector3 run = (root - lastRoot) / dt;
            if (fresh || run.sqrMagnitude > Jump * Jump) run = lastRun = Vector3.zero;
            if (fresh)
            {
                fresh = false;
                (lastHead, lastTurn) = (at, turn);
                foreach (Lock l in locks)
                {
                    Rest(l, at, turn);
                    l.tip = l.place + l.pose * Vector3.up * l.length;
                    l.speed = Vector3.zero;
                }
            }

            // Рывок корня пряди чувствуют один раз за кадр, а не как силу: на 30 и на 144 кадрах он одинаковый.
            Vector3 kick = Vector3.ClampMagnitude(run - lastRun, 12f) * inertia;
            foreach (Lock l in locks) l.speed -= kick;

            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / Step), 1, 12);
            float h = Mathf.Min(dt, 0.05f) / steps;
            for (int s = 1; s <= steps; s++)
            {
                float t = (float)s / steps;
                clock += h;
                Move(Vector3.Lerp(lastHead, at, t), Quaternion.Slerp(lastTurn, turn, t), run, h);
            }
            foreach (Lock l in locks) l.bone.rotation = l.pose; // родители идут раньше, поэтому поворот в мире не сбивается
            (lastHead, lastTurn, lastRoot, lastRun) = (at, turn, root, run);
        }

        /// <summary>Где прядь была бы, если бы не качалась.</summary>
        private static void Rest(Lock l, Vector3 at, Quaternion turn)
        {
            Vector3 from = l.parent != null ? l.parent.place : at;
            Quaternion of = l.parent != null ? l.parent.pose : turn;
            l.place = from + of * l.at;
            l.pose = of * l.turn;
        }

        private void Move(Vector3 at, Quaternion turn, Vector3 run, float h)
        {
            Vector3 middle = at + turn * crown, falls = (Vector3.down - turn * upright) * (9.81f * gravity);
            foreach (Lock l in locks)
            {
                Rest(l, at, turn);
                bool first = l.depth == 0;
                Vector3 way = l.pose * Vector3.up, goal = l.place + way * l.length;
                float gust = 1f + gusts * Mathf.Sin(clock * 31f + l.phase) * Mathf.Sin(clock * 11.3f + l.phase * 0.6f);
                Vector3 push = (goal - l.tip) * (first ? stiffness.x : stiffness.y) - l.speed * (first ? damping.x : damping.y) + falls - run * (wind * gust);
                l.speed = Vector3.ClampMagnitude(l.speed + push * h, Fastest);
                Vector3 tip = l.tip + l.speed * h;

                Vector3 apart = tip - middle; // сквозь череп и лицо не проходит
                if (apart.sqrMagnitude < l.clear * l.clear) tip = middle + apart.normalized * l.clear;

                Vector3 to = (tip - l.place).normalized;
                float most = first ? limit.x : limit.y, off = Vector3.Angle(way, to);
                if (off > most)
                {
                    to = Vector3.RotateTowards(way, to, most * Mathf.Deg2Rad, 0f);
                    l.speed *= 0.55f;
                }
                l.tip = l.place + to * l.length;
                l.pose = Quaternion.FromToRotation(way, to) * l.pose;
            }
        }
    }
}
