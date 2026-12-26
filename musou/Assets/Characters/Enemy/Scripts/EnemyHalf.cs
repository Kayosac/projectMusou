using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Половина разрубленного врага. Та же модель с тем же аниматором, только второй половины у неё нет.
    /// Начинает с той позы, в которой врага разрубили, и дальше живёт на его обычных клипах: Air и Fall или Death.
    /// </summary>
    internal sealed class EnemyHalf
    {
        public enum Way
        {
            /// <summary>Летит и падает на спину.</summary>
            Fly,
            /// <summary>Стоит и подкашивается.</summary>
            Drop,
            /// <summary>Валится набок, как спиленное дерево.</summary>
            Topple,
        }

        private enum Phase { Free, Hold, Slide, Go, Lie }

        private const float Gravity = 28f, SlideSeconds = 0.24f, SlidePull = 11f;
        private static readonly int AirId = Animator.StringToHash("Air"), DeathId = Animator.StringToHash("Death");
        private static readonly int AirborneId = Animator.StringToHash("Airborne"), DeadId = Animator.StringToHash("Dead");
        private static readonly int TumbleKindId = Animator.StringToHash("TumbleKind"), DeathKindId = Animator.StringToHash("DeathKind");

        public readonly Transform Root;
        public readonly SkinnedMeshRenderer[] Skins;
        private readonly Animator animator;
        private readonly EnemyFrames frames;
        private readonly Transform model, hips;
        private readonly Vector3 modelRest;
        private readonly Transform[] bones;
        private readonly Quaternion[] pose;
        private Material[][] own;
        private Vector3 hipsPose;

        private Phase phase;
        private Way way;
        private Vector3 velocity, slide, pivot, start, sideways, axis;
        private Quaternion facing;
        private bool acts; // играет клип, а не стоит в чужой позе
        private float timer, blend, blendSeconds, shake, angle, spin, size, yawRate, dip, tempo = 1f;

        public bool IsFree => phase == Phase.Free;
        /// <summary>Упала и замерла: дальше она труп, и ведёт её EnemyCorpses.</summary>
        public bool IsStill => phase == Phase.Lie && !acts && dip >= 0f;
        public bool IsDown => phase == Phase.Lie;
        /// <summary>Земля под ней. Поваленная набок лежит на плече, корень у неё выше пола.</summary>
        public float Floor => way == Way.Topple ? start.y : Root.position.y;
        public int BoneCount => bones.Length;
        /// <summary>Какие голова, руки и ноги остались на ней: номера в EnemyPieces.</summary>
        public int[] Limbs { get; set; }
        public Transform Bone(HumanBodyBones bone) => animator.GetBoneTransform(bone);

        public EnemyHalf(Animator source, Transform parent)
        {
            var root = new GameObject("Половина врага") { hideFlags = HideFlags.DontSave };
            Root = root.transform;
            Root.SetParent(parent, false);
            animator = Object.Instantiate(source, Root, false);
            model = animator.transform;
            modelRest = model.localPosition;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;
            frames = new EnemyFrames(animator);
            Skins = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            bones = model.GetComponentsInChildren<Transform>(true);
            pose = new Quaternion[bones.Length];
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            animator.enabled = false;
            Show(false);
        }

        private void Show(bool on)
        {
            foreach (SkinnedMeshRenderer skin in Skins) skin.enabled = on;
        }

        /// <summary>
        /// Одежда половин с личным числом разрубленного. Копии свои: его живое тело скоро достанется другому врагу, и материалы вместе с ним.
        /// </summary>
        public Material[][] Wear(Material[][] worn)
        {
            if (own == null)
            {
                own = new Material[worn.Length][];
                for (int i = 0; i < own.Length; i++) own[i] = System.Array.ConvertAll(worn[i], m => m.HasProperty(EnemyFlesh.SeedId) ? new Material(m) { hideFlags = HideFlags.DontSave } : m);
            }
            for (int i = 0; i < own.Length; i++)
                for (int k = 0; k < own[i].Length; k++)
                    // Во льду, ядром и мятежником он одет в чужой материал, личного числа в нём нет.
                    if (own[i][k] != worn[i][k] && worn[i][k].HasProperty(EnemyFlesh.SeedId) && own[i][k].HasProperty(EnemyFlesh.SeedId)) own[i][k].SetFloat(EnemyFlesh.SeedId, worn[i][k].GetFloat(EnemyFlesh.SeedId));
            return own;
        }

        /// <summary>Чужих материалов не трогает, убирает только свои копии.</summary>
        public void Undress()
        {
            if (own == null) return;
            foreach (Material[] skin in own)
                foreach (Material material in skin)
                    if ((material.hideFlags & HideFlags.DontSave) != 0) Object.Destroy(material);
            own = null;
        }

        /// <param name="from">Кости живого врага, в том же порядке.</param>
        /// <param name="freeze">Хитстоп: столько стоит и дрожит вместе со всеми.</param>
        /// <param name="doubt">Сколько ещё после этого стоит как целый.</param>
        /// <param name="along">Куда съезжает по срезу. Ноль, если просто отлетает.</param>
        public void Begin(Way kind, Transform enemy, Transform[] from, Transform fromHips, Mesh[] meshes, Material[][] materials,
            Vector3 push, float freeze, float doubt, Vector3 along)
        {
            way = kind;
            size = enemy.localScale.y;
            Root.SetPositionAndRotation(enemy.position, enemy.rotation);
            Root.localScale = enemy.localScale;
            model.localPosition = modelRest;
            for (int i = 1; i < bones.Length; i++) bones[i].localRotation = pose[i] = from[i].localRotation;
            hips.localPosition = hipsPose = fromHips.localPosition;
            for (int i = 0; i < Skins.Length; i++)
            {
                Skins[i].sharedMesh = meshes[i];
                Skins[i].sharedMaterials = materials[i];
            }
            Show(true);
            acts = animator.enabled = false;
            velocity = push;
            slide = along;
            shake = freeze;
            timer = freeze + doubt;
            facing = Root.rotation;
            start = Root.position;
            yawRate = way == Way.Fly ? Random.Range(-160f, 160f) : 0f;
            dip = 0f;
            phase = Phase.Hold;
        }

        /// <param name="side">В какую сторону от среза валиться, длина 1.</param>
        public void Aside(Vector3 side)
        {
            sideways = side;
            axis = Vector3.Cross(Vector3.up, side).normalized; // вокруг неё верх уходит в сторону side
        }

        public void Step(float dt)
        {
            if (acts) frames.Begin(dt * tempo);
            Move(dt);
            if (acts) frames.End();
            else if (animator.enabled) animator.enabled = false;
        }

        private void Move(float dt)
        {
            switch (phase)
            {
                case Phase.Hold:
                    shake -= dt;
                    model.localPosition = shake > 0f ? modelRest + new Vector3(Random.Range(-0.04f, 0.04f), 0f, Random.Range(-0.04f, 0.04f)) : modelRest;
                    if ((timer -= dt) > 0f) return;
                    model.localPosition = modelRest;
                    timer = 0f;
                    if (slide.sqrMagnitude > 0f) phase = Phase.Slide;
                    else Go();
                    break;
                case Phase.Slide:
                    // Верх съезжает по срезу, поза ещё та же.
                    float before = timer;
                    timer += dt;
                    Vector3 move = slide * (0.5f * SlidePull * (timer * timer - before * before));
                    Root.position += move;
                    dip = Mathf.Min(dip + move.y, 0f);
                    if (timer < SlideSeconds) return;
                    velocity += slide * (SlidePull * SlideSeconds);
                    Go();
                    break;
                case Phase.Go:
                    Level(dt);
                    if (way == Way.Fly) Fly(dt);
                    else if (way == Way.Topple) Topple(dt);
                    else Skid(7f, dt);
                    blend = Mathf.Max(0f, blend - dt);
                    timer += dt;
                    if (way == Way.Drop && timer * tempo > 2.1f) Lie(0f); // клип Death доиграл
                    break;
                case Phase.Lie:
                    Level(dt);
                    if (acts)
                    {
                        Skid(6f, dt);
                        blend = Mathf.Max(0f, blend - dt);
                        if ((timer -= dt) <= 0f) acts = false; // улёгся: дальше ничего не стоит
                    }
                    break;
            }
        }

        /// <summary>После аниматора: поза плавно уходит от той, в которой застал удар.</summary>
        public void Pose()
        {
            if (!animator.enabled || blend <= 0f) return; // между тактами кости стоят, где их оставили
            float part = blend / blendSeconds, share = part * part * (3f - 2f * part);
            for (int i = 1; i < bones.Length; i++) bones[i].localRotation = Quaternion.Slerp(bones[i].localRotation, pose[i], share);
            hips.localPosition = Vector3.Lerp(hips.localPosition, hipsPose, share);
        }

        private void Go()
        {
            phase = Phase.Go;
            timer = 0f;
            if (way == Way.Topple)
            {
                angle = 2f;
                spin = 45f;
                pivot = start + sideways * (0.12f * size);
                return;
            }
            acts = animator.enabled = true;
            tempo = way == Way.Drop ? Random.Range(1f, 1.35f) : 1f;
            frames.Reset(Random.value);
            frames.Snap(true);
            animator.SetBool(DeadId, true);
            animator.SetBool(AirborneId, way == Way.Fly);
            animator.SetFloat(TumbleKindId, Random.Range(0, 6));
            animator.SetFloat(DeathKindId, Random.Range(0, 6));
            animator.Play(way == Way.Fly ? AirId : DeathId, 0, 0f);
            // Без подброса верх просто роняет: поза доходит до лежачей за время падения.
            blend = blendSeconds = way == Way.Fly && velocity.y < 1f ? 0.3f : 0.2f;
            if (way == Way.Fly && dip < 0f)
            {
                // Съехал ниже пола: корень возвращаем на пол, а модель догоняет плавно.
                Root.position -= Vector3.up * dip;
                model.localPosition = modelRest + Vector3.up * (dip / size);
            }
        }

        /// <summary>После съезда по срезу модель плавно возвращается на высоту корня.</summary>
        private void Level(float dt)
        {
            if (dip >= 0f) return;
            dip = Mathf.MoveTowards(dip, 0f, 1.4f * dt);
            model.localPosition = modelRest + Vector3.up * (dip / size);
        }

        private void Fly(float dt)
        {
            Vector3 before = velocity;
            velocity.y -= Gravity * dt;
            Vector3 move = (before + velocity) * (0.5f * dt);
            var along = new Vector3(move.x, 0f, move.z);
            if (EnemyPieces.Blocked(Root.position + Vector3.up * 0.8f, along, EnemyBody.Radius))
            {
                along = Vector3.zero;
                velocity.x = velocity.z = 0f;
            }
            Root.rotation = Quaternion.AngleAxis(yawRate * dt, Vector3.up) * Root.rotation;
            Vector3 next = Root.position + along + Vector3.up * move.y;
            if (velocity.y <= 0f && EnemyPieces.Ground(next, out float floor) && next.y <= floor)
            {
                next.y = floor;
                Root.position = next;
                BloodFx.Fall(next, velocity, true);
                animator.SetBool(AirborneId, false);
                frames.Snap(true);
                Lie(1.35f); // Fall доигрывает лёжа
                return;
            }
            Root.position = next;
            if (next.y < start.y - 40f || timer > 6f) Free(); // улетел за край уровня
        }

        private void Topple(float dt)
        {
            spin += Mathf.Sin(angle * Mathf.Deg2Rad) * 620f * dt;
            angle += spin * dt;
            velocity *= Mathf.Exp(-4f * dt);
            var step = new Vector3(velocity.x, 0f, velocity.z) * dt;
            if (!EnemyPieces.Blocked(start + Vector3.up * 0.8f, step, EnemyBody.Radius))
            {
                start += step;
                pivot += step;
            }
            bool down = angle >= 90f;
            if (down)
            {
                angle = 90f;
                spin *= -0.18f;
            }
            Quaternion turn = Quaternion.AngleAxis(angle, axis);
            float raise = Mathf.Sin(angle * Mathf.Deg2Rad) * 0.17f * size; // лежит на плече, а не в полу
            Root.SetPositionAndRotation(pivot + turn * (start - pivot) + Vector3.up * raise, turn * facing);
            if (!down) return;
            if (timer < 100f) BloodFx.Fall(pivot + sideways * (0.9f * size), velocity, true);
            timer = 100f; // лужа одна, даже если подскочит
            if (Mathf.Abs(spin) < 40f) Lie(0f);
        }

        private void Skid(float friction, float dt)
        {
            velocity.y = 0f;
            velocity *= Mathf.Exp(-friction * dt);
            if (velocity.sqrMagnitude < 0.01f) return;
            Vector3 move = velocity * dt;
            if (EnemyPieces.Blocked(Root.position + Vector3.up * 0.8f, move, EnemyBody.Radius)) return;
            Vector3 next = Root.position + move;
            if (!EnemyPieces.Ground(next, out float floor) || Mathf.Abs(floor - next.y) > 0.6f) return;
            next.y = floor;
            Root.position = next;
        }

        private void Lie(float settles)
        {
            phase = Phase.Lie;
            timer = settles;
        }

        public void Free()
        {
            phase = Phase.Free;
            acts = animator.enabled = false;
            Show(false);
        }
    }
}
