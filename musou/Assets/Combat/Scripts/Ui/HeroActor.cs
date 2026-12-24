using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Играет героиней поверх клипа: корпус, руки с оружием, лицо, глаза, волосы. Каждая часть тела на своей пружине: кисть приходит раньше корпуса, проскакивает и возвращается,
    /// поэтому между двумя позами всегда живое движение, а не склейка. Что именно играть, написано в HeroMoods.
    /// Создавать, пока модель стоит в исходной позе.
    /// </summary>
    public sealed class HeroActor
    {
        private const float Step = 1f / 120f;
        private const float EyeSide = 17f, EyeUp = 9f;       // дальше радужка уходит под веко, градусы

        private sealed class Arm
        {
            public Transform Collar, Upper, Fore, Hand, Tool;
            public Quaternion UpperRest, ForeRest, HandRest, ToolRest;
            public Vector3 Way, Hinge;                        // куда рука смотрела в исходной позе и вокруг чего сгибается локоть
            public int From;
            public float Side;                                // 1 правая
            public float Wrist, Twist, Reach;                 // насколько вывернута кисть: для подбора поз
        }

        private sealed class Lock
        {
            public Transform Bone;
            public Quaternion Rest;
            public int Depth;
            public float Phase;
        }

        private readonly Transform model, hips, spine, neck, head, chest;
        private readonly Transform[] back, eyes = new Transform[2];
        private readonly Quaternion headRest;
        private readonly Quaternion[] eyeRest = new Quaternion[2];
        private readonly Transform[] legs = new Transform[8];
        private readonly Arm[] arms;
        private readonly List<Lock> locks = new List<Lock>();
        private readonly SkinnedMeshRenderer face;
        private readonly string[] shapes;
        private readonly float[] shape, shapeWant;
        private readonly float[] now = new float[HeroMoods.Count], want = new float[HeroMoods.Count], speed = new float[HeroMoods.Count];
        private readonly Quaternion[] late = new Quaternion[4];
        private readonly Vector3[] lateSpeed = new Vector3[4];

        private HeroMoods.Scene scene, idle;
        private float clock, played, pace = 1f, spin, spinLeft, mix = 1f, away, blink = 2f, dart, still;
        private int next;
        private float gazeSide, gazeUp;
        private Vector2 asked, look, lookSpeed, eyeLook, eyeAdd, eyeFace, jump;
        private Vector2? held;
        private HeroMoods book;

        /// <summary>Докуда голова идёт за взглядом влево и вправо. Правый глаз у Цубаки под чёлкой: повернись она вправо, лица не видно, туда смотрят одни глаза.</summary>
        public Vector2 Neck { get; set; } = new Vector2(-1f, 1f);
        public HeroMoods Moods { get => book ??= HeroMoods.Book; set => book = value; }
        /// <summary>Насколько позу ведём мы, а не клип.</summary>
        public float Mix => mix;
        /// <summary>Прокрутка револьвера на пальце, обороты.</summary>
        public float Spin => spin;
        /// <summary>Сейчас идёт разовая сцена.</summary>
        public bool IsBusy => scene != idle;

        public HeroActor(Animator animator, Transform sword, Transform gun)
        {
            model = animator.transform;
            Quaternion from = Quaternion.Inverse(model.rotation);
            Quaternion Rest(Transform bone) => bone != null ? from * bone.rotation : Quaternion.identity;
            Transform Bone(HumanBodyBones which) => animator.GetBoneTransform(which);
            (hips, spine, neck, head) = (Bone(HumanBodyBones.Hips), Bone(HumanBodyBones.Spine), Bone(HumanBodyBones.Neck), Bone(HumanBodyBones.Head));
            chest = Bone(HumanBodyBones.UpperChest);
            if (chest == null) chest = Bone(HumanBodyBones.Chest);
            if (chest == null) chest = spine;
            var chain = new List<Transform>();
            for (Transform bone = chest; bone != null && bone != hips; bone = bone.parent) chain.Insert(0, bone);
            back = chain.ToArray();
            headRest = Rest(head);
            arms = new[]
            {
                new Arm { Collar = Bone(HumanBodyBones.RightShoulder), Upper = Bone(HumanBodyBones.RightUpperArm), Fore = Bone(HumanBodyBones.RightLowerArm), Hand = Bone(HumanBodyBones.RightHand), Tool = gun, From = HeroMoods.Right, Side = 1f },
                new Arm { Collar = Bone(HumanBodyBones.LeftShoulder), Upper = Bone(HumanBodyBones.LeftUpperArm), Fore = Bone(HumanBodyBones.LeftLowerArm), Hand = Bone(HumanBodyBones.LeftHand), Tool = sword, From = HeroMoods.Left, Side = -1f },
            };
            foreach (Arm arm in arms)
            {
                (arm.UpperRest, arm.ForeRest, arm.HandRest) = (Rest(arm.Upper), Rest(arm.Fore), Rest(arm.Hand));
                arm.ToolRest = arm.Tool != null ? arm.Tool.localRotation : Quaternion.identity;
                arm.Way = new Vector3(arm.Side, 0f, 0f);
                arm.Hinge = new Vector3(0f, -arm.Side, 0f); // ладони вниз: предплечье сгибается вперёд
            }
            HumanBodyBones[] all = { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes };
            for (int i = 0; i < all.Length; i++) legs[i] = Bone(all[i]);

            if (head != null)
            {
                foreach (Transform bone in head.GetComponentsInChildren<Transform>(true))
                    if (bone.name.EndsWith("LeftEye")) eyes[0] = bone;
                    else if (bone.name.EndsWith("RightEye")) eyes[1] = bone;
                for (int i = 0; i < 2; i++) eyeRest[i] = Rest(eyes[i]);
                foreach (Transform child in head) Comb(child, 0);
            }
            foreach (SkinnedMeshRenderer skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (skin.sharedMesh != null && skin.sharedMesh.GetBlendShapeIndex("Blink_L") >= 0) face = skin;
            shapes = new string[face != null ? face.sharedMesh.blendShapeCount : 0];
            for (int i = 0; i < shapes.Length; i++) shapes[i] = face.sharedMesh.GetBlendShapeName(i);
            shape = new float[shapes.Length];
            shapeWant = new float[shapes.Length];
        }

        private void Comb(Transform bone, int depth)
        {
            if (!bone.name.StartsWith("Hair_")) return;
            locks.Add(new Lock { Bone = bone, Rest = bone.localRotation, Depth = Mathf.Min(depth, late.Length - 1), Phase = locks.Count * 1.7f });
            foreach (Transform child in bone) Comb(child, depth + 1);
        }

        // ───────── Что играть ─────────

        /// <summary>Встаёт сразу, без перехода: с разовой сцены entry, если она есть, а дальше живёт настроением mood.</summary>
        public void Begin(string mood, string entry = null)
        {
            scene = idle = null;
            held = null;
            (spin, spinLeft, away, mix, pace) = (0f, 0f, 0f, 1f, 1f);
            System.Array.Clear(want, 0, want.Length);
            System.Array.Clear(shapeWant, 0, shapeWant.Length);
            eyeFace = jump = Vector2.zero;
            Mood(mood);
            if (entry != null) Play(entry);
            Act(0f);
            Snap();
        }

        /// <summary>Настроение, которым она живёт, пока ничего не происходит. Идущую сцену доиграет.</summary>
        public void Mood(string name)
        {
            if (name == null || !Moods.Scenes.TryGetValue(name, out HeroMoods.Scene found) || found == idle) return;
            bool busy = IsBusy;
            idle = found;
            if (!busy) Start(found);
        }

        /// <summary>Разовая сцена поверх настроения.</summary>
        public void Play(string name)
        {
            if (name != null && Moods.Scenes.TryGetValue(name, out HeroMoods.Scene found)) Start(found);
        }

        private void Start(HeroMoods.Scene what)
        {
            scene = what;
            (clock, next, held) = (0f, 0, null);
        }

        /// <summary>Столько секунд телом ведает клип: приём целиком, без нашей позы. Лицо остаётся нашим.</summary>
        public void Yield(float time) => away = time;

        /// <summary>Куда смотреть: вправо и вверх на картинке, от −1 до 1. Ноль — на зрителя.</summary>
        public void LookAt(Vector2 way) => asked = way;

        /// <summary>Сразу в позу и лицо, для снимков.</summary>
        public void Put(string pose, string look)
        {
            if (pose != null && Moods.Poses.TryGetValue(pose, out float[] body)) Take(body);
            if (look != null && Moods.Faces.TryGetValue(look, out HeroMoods.Face one)) Wear(one);
            Snap();
        }

        private void Snap()
        {
            want.CopyTo(now, 0);
            shapeWant.CopyTo(shape, 0);
            System.Array.Clear(speed, 0, speed.Length);
            look = Turned(held ?? asked);
            eyeLook = held ?? asked;
            eyeAdd = eyeFace;
            lookSpeed = Vector2.zero;
            still = 0f; // волосы встанут за головой, как только узнают, где она
        }

        private void Take(float[] pose)
        {
            for (int i = 0; i < want.Length; i++)
            {
                int arm = i >= HeroMoods.Left ? HeroMoods.Left : i >= HeroMoods.Right ? HeroMoods.Right : -1;
                if (arm >= 0 && i != arm && pose[arm] < 0.5f) continue; // рука возвращается клипу: пусть уходит оттуда, где была
                want[i] = pose[i];
                if (arm >= 0 && i != arm && now[arm] < 0.02f) (now[i], speed[i]) = (pose[i], 0f); // а наша начинает сразу с места
            }
        }

        private void Wear(HeroMoods.Face one)
        {
            for (int i = 0; i < shapes.Length; i++)
            {
                string name = shapes[i];
                shapeWant[i] = one.Shapes.TryGetValue(name, out float own) || ((name.EndsWith("_L") || name.EndsWith("_R")) && one.Shapes.TryGetValue(name.Substring(0, name.Length - 2), out own)) ? own : 0f;
            }
            eyeFace = one.Eyes;
        }

        private void Act(float dt)
        {
            if (scene == null) return;
            clock += dt;
            if (clock >= scene.Time && next >= scene.Steps.Count)
            {
                if (scene == idle && !scene.Loops) return;
                if (scene == idle) (clock, next) = (clock - scene.Time + scene.From, scene.First);
                else if (idle != null) Start(idle);
                else return;
            }
            while (next < scene.Steps.Count && scene.Steps[next].At <= clock)
            {
                HeroMoods.Step step = scene.Steps[next++];
                pace = step.Pace;
                if (step.Pose != null && Moods.Poses.TryGetValue(step.Pose, out float[] pose)) Take(pose);
                if (step.Face != null && Moods.Faces.TryGetValue(step.Face, out HeroMoods.Face one)) Wear(one);
                if (step.Look.HasValue) held = step.Look;
                if (step.Free) held = null;
                if (step.Shut) blink = 0f;
                spinLeft += step.Turns;
            }
        }

        // ───────── Каждый кадр ─────────

        /// <summary>Считает, где всё сейчас. Кости двигают Body и Top.</summary>
        public void Tick(float dt)
        {
            played += dt;
            Act(dt);
            away = Mathf.Max(away - dt, 0f);
            mix = Mathf.MoveTowards(mix, away > 0f ? 0f : 1f, dt / (away > 0f ? 0.05f : 0.32f));
            for (float left = dt; left > 0f; left -= Step)
            {
                float h = Mathf.Min(left, Step);
                for (int i = 0; i < now.Length; i++)
                {
                    (float hertz, float damp) = Spring(i);
                    float w = hertz * pace * Mathf.PI * 2f;
                    speed[i] += (w * w * (want[i] - now[i]) - 2f * damp * w * speed[i]) * h;
                    now[i] += speed[i] * h;
                }
            }
            if (Mathf.Abs(spinLeft) > 0.001f)
            {
                float turn = Mathf.Sign(spinLeft) * Mathf.Min(Mathf.Abs(spinLeft), dt * Mathf.Lerp(1.2f, 3.4f, Mathf.Clamp01(Mathf.Abs(spinLeft) * 1.5f)));
                spinLeft -= turn;
                spin = Mathf.Repeat(spin + turn, 1f);
                if (Mathf.Abs(spinLeft) <= 0.001f) spin = Mathf.Round(spin * 100f) >= 100f ? 0f : spin;
            }
            else spin = 0f;

            float quick = 1f - Mathf.Exp(-22f * dt);
            for (int i = 0; i < shape.Length; i++) shape[i] = Mathf.Lerp(shape[i], shapeWant[i], quick);
            // Глаза перескакивают первыми, голова их догоняет. Когда смотреть некуда, они всё равно чуть бегают.
            look = Vector2.SmoothDamp(look, Turned(held ?? asked), ref lookSpeed, 0.17f, Mathf.Infinity, Mathf.Max(dt, 0.0001f));
            eyeLook = Vector2.Lerp(eyeLook, held ?? asked, 1f - Mathf.Exp(-30f * dt));
            eyeAdd = Vector2.Lerp(eyeAdd, eyeFace, quick);
            dart -= dt;
            if (dart < 0f)
            {
                dart = Random.Range(0.5f, 2.2f);
                jump = Random.insideUnitCircle * 1.6f;
            }
            blink -= dt;
            if (blink < -0.17f) blink = Random.value < 0.15f ? 0.12f : Random.Range(1.8f, 5f); // иногда моргает дважды
        }

        private Vector2 Turned(Vector2 way) => new Vector2(Mathf.Clamp(way.x, Neck.x, Neck.y), way.y);

        private static (float, float) Spring(int i)
        {
            if (i < HeroMoods.Chest) return (1.5f, 0.75f);
            if (i < HeroMoods.Head) return (1.9f, 0.68f);
            if (i < HeroMoods.LeftFoot) return (2.5f, 0.6f);
            if (i < HeroMoods.Right) return (1.6f, 0.9f);
            int own = (i - HeroMoods.Right) % (HeroMoods.Left - HeroMoods.Right);
            if (own == HeroMoods.Own) return (2.6f, 1f);
            return own < HeroMoods.Way ? (2.4f, 0.66f) : own < HeroMoods.Elbow ? (2.9f, 0.6f) : (2f, 0.75f);
        }

        /// <summary>Тройка чисел позы. В файле «вправо» это вправо на картинке, то есть влево для неё самой.</summary>
        private Vector3 Three(int from) => new Vector3(now[from], now[from + 1], now[from + 2]);
        private Vector3 World(int from) => model.rotation * new Vector3(-now[from], now[from + 1], now[from + 2]);
        private Quaternion Lean(Vector3 turn, float share)
        {
            Quaternion own = Quaternion.Euler(turn.x * share, -turn.y * share, turn.z * share);
            return model.rotation * own * Quaternion.Inverse(model.rotation);
        }

        /// <summary>Таз, ноги, корпус и руки. Клип и поправки фигуры уже на месте.</summary>
        public void Body()
        {
            if (mix < 0.001f || hips == null || head == null) return;
            Quaternion headWas = head.rotation, neckWas = neck != null ? neck.rotation : default;

            Vector3 shift = World(HeroMoods.Hips) * mix;
            Vector3 lean = Three(HeroMoods.HipsTurn) * mix;
            if (shift.sqrMagnitude + lean.sqrMagnitude > 0.0000001f)
            {
                Quaternion spineWas = spine.rotation, left = legs[2].rotation, right = legs[6].rotation;
                Vector3 leftAt = legs[2].position + World(HeroMoods.LeftFoot) * mix, rightAt = legs[6].position + World(HeroMoods.RightFoot) * mix;
                hips.SetPositionAndRotation(hips.position + shift, Lean(lean, 1f) * hips.rotation);
                spine.rotation = spineWas;
                LimbIk.Bend(legs[0], legs[1], legs[2], legs[3], leftAt, model.right);
                LimbIk.Bend(legs[4], legs[5], legs[6], legs[7], rightAt, model.right);
                legs[2].rotation = left;
                legs[6].rotation = right;
            }

            // Дыхание чуть шире, чем в клипе: лицо и плечи крупно, и видно, что она живая.
            float air = Mathf.Sin(played * 1.9f);
            Vector3 bow = (Three(HeroMoods.Chest) + new Vector3(-0.7f * air, 0.5f * Mathf.Sin(played * 0.53f), 0.4f * Mathf.Sin(played * 0.37f))) * mix;
            for (int i = 0; i < back.Length; i++) back[i].rotation = Lean(bow, 1f / back.Length) * back[i].rotation;
            if (neck != null) neck.rotation = Quaternion.Slerp(neck.rotation, neckWas, 0.55f);
            head.rotation = headWas; // голова держится своего, корпус её не тащит
            foreach (Arm arm in arms) Bend(arm, air);
        }

        private void Bend(Arm arm, float air)
        {
            float own = Mathf.Clamp01(now[arm.From]) * mix;
            (arm.Wrist, arm.Twist, arm.Reach) = (0f, 0f, 0f);
            if (own < 0.001f || arm.Upper == null || arm.Hand == null) return;
            Quaternion collarWas = arm.Collar != null ? arm.Collar.localRotation : default, upperWas = arm.Upper.localRotation, foreWas = arm.Fore.localRotation, handWas = arm.Hand.localRotation;
            if (arm.Collar != null) arm.Collar.rotation = Quaternion.AngleAxis(arm.Side * (now[arm.From + HeroMoods.Shrug] + 0.6f * air), model.forward) * arm.Collar.rotation;

            Vector3 shoulder = arm.Upper.position, to = chest.position + World(arm.From + HeroMoods.At) - shoulder;
            float a = (arm.Fore.position - shoulder).magnitude, b = (arm.Hand.position - arm.Fore.position).magnitude;
            float far = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + 0.03f, (a + b) * 0.992f);
            arm.Reach = to.magnitude / (a + b);
            to = to.normalized;
            Vector3 aside = Vector3.ProjectOnPlane(World(arm.From + HeroMoods.Elbow), to).normalized;
            float along = (a * a - b * b + far * far) / (2f * far), bulge = Mathf.Sqrt(Mathf.Max(a * a - along * along, 0f));
            Vector3 u = (to * along + aside * bulge).normalized, f = (to * far - u * a).normalized, hinge = Vector3.Cross(u, f).normalized;
            Quaternion rest = Quaternion.Inverse(Quaternion.LookRotation(arm.Way, arm.Hinge));
            arm.Upper.rotation = Quaternion.LookRotation(u, hinge) * rest * arm.UpperRest;
            Quaternion straight = Quaternion.LookRotation(f, hinge) * rest;

            Quaternion hand = arm.Hand.rotation;
            Vector3 way = World(arm.From + HeroMoods.Way), top = World(arm.From + HeroMoods.Top);
            if (arm.Tool != null && way.sqrMagnitude > 0.0001f && Vector3.Cross(way, top).sqrMagnitude > 0.0001f) hand = Quaternion.LookRotation(way, top) * Quaternion.Inverse(arm.ToolRest);
            // Кисть выворачивается вместе с предплечьем: иначе запястье перекручено, как фантик.
            Quaternion bent = hand * Quaternion.Inverse(straight * arm.HandRest);
            bent.ToAngleAxis(out float angle, out Vector3 axis);
            var part = Vector3.Project(new Vector3(bent.x, bent.y, bent.z), f);
            var twist = new Quaternion(part.x, part.y, part.z, bent.w).normalized;
            float roll = 2f * Mathf.Atan2(Vector3.Dot(new Vector3(twist.x, twist.y, twist.z), f), twist.w) * Mathf.Rad2Deg;
            roll = Mathf.DeltaAngle(0f, roll);
            arm.Twist = roll;
            arm.Wrist = Vector3.Angle(f, hand * Quaternion.Inverse(arm.HandRest) * arm.Way);
            arm.Fore.rotation = Quaternion.AngleAxis(roll * 0.6f, f) * straight * arm.ForeRest;
            arm.Hand.rotation = hand;
            if (own > 0.999f) return;
            Quaternion upper = arm.Upper.localRotation, fore = arm.Fore.localRotation, palm = arm.Hand.localRotation;
            if (arm.Collar != null) arm.Collar.localRotation = Quaternion.Slerp(collarWas, arm.Collar.localRotation, own);
            arm.Upper.localRotation = Quaternion.Slerp(upperWas, upper, own);
            arm.Fore.localRotation = Quaternion.Slerp(foreWas, fore, own);
            arm.Hand.localRotation = Quaternion.Slerp(handWas, palm, own);
        }

        /// <summary>Голова, глаза, лицо и волосы. eye — камера, которая её снимает.</summary>
        public void Top(Transform eye, float dt)
        {
            if (head == null) return;
            // Голова: своё из позы и часть взгляда. Оси взгляда у камеры, чтобы «вправо» было вправо на картинке при любом повороте.
            Vector3 own = (Three(HeroMoods.Head) + new Vector3(0.6f * Mathf.Sin(played * 0.9f), 0.9f * Mathf.Sin(played * 0.61f + 1f), 0.7f * Mathf.Sin(played * 0.47f + 2f))) * Mathf.Lerp(0.35f, 1f, mix);
            Quaternion turn = Quaternion.AngleAxis(-26f * look.x, Vector3.up) * Quaternion.AngleAxis(-12f * look.y, eye.right * -1f) * Lean(own, 1f);
            if (neck != null) neck.rotation = Quaternion.Slerp(Quaternion.identity, turn, 0.4f) * neck.rotation;
            head.rotation = Quaternion.Slerp(Quaternion.identity, turn, neck != null ? 0.6f : 1f) * head.rotation;

            Quaternion skull = head.rotation * Quaternion.Inverse(headRest); // вперёд и вверх у него как у самой головы
            Vector3 middle = eyes[0] != null && eyes[1] != null ? (eyes[0].position + eyes[1].position) * 0.5f : head.position;
            // На зрителя: он прямо за стеклом. В сторону: на точку между ней и стеклом.
            Vector3 at = Vector3.Lerp(eye.position, middle - eye.forward * 0.9f, Mathf.Clamp01(eyeLook.magnitude * 2f)) + eye.right * (eyeLook.x * 0.95f) + eye.up * (eyeLook.y * 0.6f);
            Vector3 way = Quaternion.Inverse(skull) * (at - middle);
            float side = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg - eyeAdd.x + jump.x, up = Mathf.Atan2(way.y, new Vector2(way.x, way.z).magnitude) * Mathf.Rad2Deg + eyeAdd.y + jump.y * 0.6f;
            (gazeSide, gazeUp) = (side, up);
            Quaternion roll = skull * Quaternion.Euler(-Mathf.Clamp(up, -EyeUp, EyeUp), Mathf.Clamp(side, -EyeSide, EyeSide), 0f);
            for (int i = 0; i < 2; i++)
                if (eyes[i] != null) eyes[i].rotation = roll * eyeRest[i];

            Hair(dt);
            if (face == null) return;
            float shut = blink > 0f ? 0f : Mathf.Clamp01((1f - Mathf.Abs(-blink / 0.085f - 1f)) * 1.5f);
            float closed = 0f;
            for (int i = 0; i < shapes.Length; i++)
                if (shapes[i] == "EyeJoy_L" || shapes[i] == "Blink_L") closed = Mathf.Max(closed, shape[i] / 100f);
            shut *= 1f - closed;
            for (int i = 0; i < shapes.Length; i++)
            {
                string name = shapes[i];
                bool lid = name.StartsWith("Eye") || name.StartsWith("Lid");
                face.SetBlendShapeWeight(i, name.StartsWith("Blink") ? Mathf.Max(shape[i], shut * 100f) : lid ? shape[i] * (1f - shut) : shape[i]);
            }
        }

        /// <summary>Волосы: сквозняк и отставание. Каждое следующее звено догоняет голову позже предыдущего.</summary>
        private void Hair(float dt)
        {
            Quaternion skull = head.rotation;
            for (int i = 0; i < late.Length; i++)
            {
                if (still < 0.5f)
                {
                    (late[i], lateSpeed[i]) = (skull, Vector3.zero);
                    continue;
                }
                float w = Mathf.Lerp(3.4f, 1.9f, i / (late.Length - 1f)) * Mathf.PI * 2f;
                for (float left = dt; left > 0f; left -= Step)
                {
                    float h = Mathf.Min(left, Step);
                    lateSpeed[i] += (w * w * Between(late[i], skull) - 2f * 0.32f * w * lateSpeed[i]) * h;
                    Vector3 move = lateSpeed[i] * h;
                    late[i] = Quaternion.AngleAxis(move.magnitude, move.normalized) * late[i];
                }
            }
            still = 1f;
            foreach (Lock one in locks)
            {
                float far = 0.7f + 0.8f * one.Depth, wave = Mathf.Sin(played * 1.5f + one.Phase * 0.35f - one.Depth * 0.7f) * far;
                one.Bone.localRotation = one.Rest * Quaternion.Euler(wave * 0.6f, 0f, wave);
                Vector3 lag = Vector3.ClampMagnitude(Between(skull, late[one.Depth]), 26f);
                one.Bone.rotation = Quaternion.AngleAxis(lag.magnitude * (one.Depth == 0 ? 0.35f : 0.5f), lag.normalized) * one.Bone.rotation;
            }
        }

        /// <summary>Поворот от одного до другого: ось, а длина в градусах.</summary>
        private static Vector3 Between(Quaternion from, Quaternion to)
        {
            Quaternion turn = to * Quaternion.Inverse(from);
            if (turn.w < 0f) turn = new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w);
            turn.ToAngleAxis(out float angle, out Vector3 axis);
            return angle < 0.0001f || float.IsNaN(axis.x) || float.IsInfinity(axis.x) ? Vector3.zero : axis * angle;
        }

        /// <summary>Насколько вывернуты кисти и хватает ли рук: до 60° сгиба, до 80° скрутки и 0,99 длины выглядит естественно.</summary>
        public string Strain => $"П сгиб {arms[0].Wrist:0} скрутка {arms[0].Twist:0} длина {arms[0].Reach:0.00}; Л сгиб {arms[1].Wrist:0} скрутка {arms[1].Twist:0} длина {arms[1].Reach:0.00}; глаза {gazeSide:0} {gazeUp:0}";
    }
}
