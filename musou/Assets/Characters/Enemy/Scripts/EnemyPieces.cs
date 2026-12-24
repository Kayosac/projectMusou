using System.Collections.Generic;
using Unity.Collections;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Musou
{
    /// <summary>
    /// Разваливает убитых катаной. Ставить в сцену ничего не нужно, появляется само там, где есть чем рубить.
    /// Мелкие куски летят по простой дуге, без физики Unity, и рисуются одной пачкой. Половины это та же модель врага на его же клипах.
    /// Настройки и нарезанная модель: Resources/EnemyCuts.
    /// </summary>
    [DefaultExecutionOrder(1001)] // после толпы: она уже забрала павших, и цельные меши можно возвращать
    public sealed class EnemyPieces : MonoBehaviour
    {
        /// <summary>Нарезанный облик и запас половин для него.</summary>
        private sealed class Guise
        {
            public Animator Model;
            public readonly List<EnemyCuts.Cut> Halves = new List<EnemyCuts.Cut>();
            public readonly List<(EnemyHalf rest, EnemyHalf off)> Pairs = new List<(EnemyHalf, EnemyHalf)>();
        }

        /// <summary>Голова, рука или нога одного из обликов.</summary>
        private struct Limb
        {
            public Guise Of;
            public EnemyCuts.Cut Cut;
            public Material[] Materials;
            /// <summary>Личные числа тех, чьи это куски, по порядку отрисовки. Пусто, если шейдеру они не нужны.</summary>
            public float[] Seeds;
            public MaterialPropertyBlock Block;
        }

        /// <summary>Живой враг: что на нём надето целиком и где его кости.</summary>
        private sealed class Rig
        {
            public Guise Guise;
            public SkinnedMeshRenderer[] Skins;
            public Transform[] Bones;
            public Transform Hips, Neck;
            public Animator Animator;
            public Mesh[] Whole;
            public Material[][] Dress;
            public bool Cut;
        }

        private struct Piece
        {
            public EnemyCuts.Cut Cut;
            public Vector3 At, Velocity, SpinAxis;
            public Quaternion Turn;
            public Matrix4x4 Before, Now;
            public float Size, Spin, Wait, Sink, Rest;
            /// <summary>Личное число врага: наросты на куске те же, что были на нём.</summary>
            public float Seed;
            /// <summary>Номер в limbs.</summary>
            public int Limb;
            /// <summary>Still: улёгся, считать для него больше нечего.</summary>
            public bool Landed, Still;
        }

        public struct Instance
        {
            // Имена полей ждёт Graphics.RenderMeshInstanced.
            public Matrix4x4 objectToWorld, prevObjectToWorld;
        }

        private const float Gravity = 20f, SinkSeconds = 0.8f;
        private const int SparePairs = 8, LeastPairs = 4, SpillsPerFrame = 4;
        private const float PairLuck = 1.7f; // облики под удар попадают неровно, запас каждого берём больше его доли

        // Видны в Profiler под этими именами.
        private static readonly ProfilerMarker CutTime = new ProfilerMarker("Musou.Pieces.Cut"), StepTime = new ProfilerMarker("Musou.Pieces.Step"), DrawTime = new ProfilerMarker("Musou.Pieces.Draw");

        private static EnemyPieces instance;
        private static bool missing;

        private EnemyCuts book;
        private Material flesh;
        private readonly List<Guise> guises = new List<Guise>();
        private readonly Dictionary<EnemyBody, Rig> rigs = new Dictionary<EnemyBody, Rig>();
        private readonly List<EnemyBody> maimed = new List<EnemyBody>();
        private readonly List<(EnemyHalf rest, EnemyHalf off)> lying = new List<(EnemyHalf, EnemyHalf)>();
        private readonly List<EnemyHalf> strangers = new List<EnemyHalf>(); // на кого ещё не научились ложиться следы крови
        private Piece[] pieces; // от старых к новым
        private int pieceCount;
        private int[] limbOf, seen, firstOf, counted;
        private Bounds[] boxes;
        private readonly List<Limb> limbs = new List<Limb>();
        private NativeArray<Instance> instances;
        private readonly Plane[] frustum = new Plane[6];
        private int met, spills, bleeds, bleedsFrame;

        /// <summary>Сколько мелких кусков и сколько разрубленных пополам сейчас есть.</summary>
        public static int PieceCount => instance != null ? instance.pieceCount : 0;
        public static int HalfCount => instance != null ? instance.lying.Count : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            instance = null;
            missing = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Prepare()
        {
            SceneManager.sceneLoaded -= Opened;
            SceneManager.sceneLoaded += Opened;
            Opened(default, default);
        }

        private static void Opened(Scene scene, LoadSceneMode mode)
        {
            if (FindFirstObjectByType<PlayerCombat>() != null) Get();
        }

        private static bool Get()
        {
            if (instance != null) return true;
            if (missing || !Application.isPlaying) return false;
            var found = Resources.Load<EnemyCuts>("EnemyCuts");
            if (found == null || !System.Array.Exists(found.guises, g => g != null && g.model != null && g.cuts.Length > 0))
            {
                missing = true;
                Debug.LogWarning("[Cuts] Враг не нарезан. Меню Musou → Enemy → Нарезать врага");
                return false;
            }
            instance = new GameObject("Куски врагов").AddComponent<EnemyPieces>();
            instance.Open(found);
            return true;
        }

        private void Open(EnemyCuts found)
        {
            book = found;
            flesh = new Material(book.flesh);
            BloodBook blood = BloodFx.Book;
            if (blood != null) flesh.SetColor("_BaseColor", blood.color);
            float sum = 0f;
            foreach (EnemyGuiseCuts source in book.guises) sum += Share(source);
            int most = book.maxPieces + 128;
            foreach (EnemyGuiseCuts source in book.guises)
            {
                if (source == null || source.model == null || source.cuts.Length == 0) continue;
                var guise = new Guise { Model = source.model };
                var materials = (Material[])source.materials.Clone();
                materials[materials.Length - 1] = flesh;
                bool seeded = System.Array.Exists(materials, m => m.HasProperty(EnemyFlesh.SeedId));
                foreach (EnemyCuts.Cut cut in source.cuts)
                {
                    if (cut.kind == EnemyCuts.Kind.Half) guise.Halves.Add(cut);
                    else limbs.Add(new Limb { Of = guise, Cut = cut, Materials = materials, Seeds = seeded ? new float[most] : null, Block = seeded ? new MaterialPropertyBlock() : null });
                    // Меши уходят в видеопамять сейчас, а не на первом ударе.
                    foreach (Mesh mesh in cut.rest) mesh.UploadMeshData(false);
                    foreach (Mesh mesh in cut.off) mesh.UploadMeshData(false);
                    if (cut.piece != null) cut.piece.UploadMeshData(false);
                }
                int all = book.maxHalves + SparePairs;
                int amount = Mathf.Clamp(Mathf.CeilToInt(all * PairLuck * Share(source) / Mathf.Max(sum, 0.0001f)), LeastPairs, all);
                for (int i = 0; i < amount; i++)
                {
                    var pair = (rest: new EnemyHalf(source.model, transform), off: new EnemyHalf(source.model, transform));
                    guise.Pairs.Add(pair);
                    strangers.Add(pair.rest);
                }
                guises.Add(guise);
            }
            instances = new NativeArray<Instance>(most, Allocator.Persistent);
            pieces = new Piece[instances.Length + 1];
            limbOf = new int[pieces.Length];
            seen = new int[limbs.Count];
            firstOf = new int[limbs.Count];
            counted = new int[limbs.Count];
            boxes = new Bounds[limbs.Count];
        }

        private float Share(EnemyGuiseCuts source) => source != null && book.list != null ? book.list.Share(source.prefab) : 0f;

        private void OnDestroy()
        {
            if (instances.IsCreated) instances.Dispose();
            if (flesh != null) Destroy(flesh);
            foreach (Guise guise in guises)
                foreach ((EnemyHalf rest, EnemyHalf off) in guise.Pairs) rest.Undress();
            if (instance == this) instance = null;
        }

        /// <summary>Убрать все куски сразу: новая вылазка, возвращение на базу.</summary>
        public static void Clear()
        {
            if (instance == null) return;
            instance.pieceCount = 0;
            foreach ((EnemyHalf rest, EnemyHalf off) in instance.lying)
            {
                rest.Free();
                off.Free();
            }
            instance.lying.Clear();
        }

        // ───────── Удар ─────────

        /// <summary>
        /// Разваливает убитого. Звать сразу после TakeHit: враг уже развёрнут к героине.
        /// Кровь добивания пускает сама, из среза.
        /// </summary>
        /// <param name="move">Имя удара. Если его нет в списке EnemyCuts, враг падает целым.</param>
        /// <param name="way">Куда сносит, по земле, длина 1.</param>
        /// <returns>На чём теперь рана и следы крови. Пусто, если враг остался цел.</returns>
        public static Transform Cut(EnemyBody enemy, string move, int blow, Vector3 way, float push, float lift, float freeze)
        {
            if (enemy.KeepsWhole || !Get() || !instance.book.on || !instance.book.Find(move, out EnemyCuts.Strike strike)) return null;
            using ProfilerMarker.AutoScope time = CutTime.Auto();
            Rig rig = instance.Of(enemy);
            if (rig == null || rig.Cut) return null;
            BloodMove blood = BloodFx.Book != null ? BloodFx.Book.Find(move, blow) : null;
            Transform halved = strike.heavy ? instance.Halve(enemy, rig, strike, blood, way, push, lift, freeze) : null;
            return halved != null ? halved : instance.Maim(enemy, rig, blood, way, freeze);
        }

        /// <summary>Знакомится с врагом. Пусто, если такую модель не нарезали.</summary>
        private Rig Of(EnemyBody enemy)
        {
            if (rigs.TryGetValue(enemy, out Rig rig)) return rig;
            var animator = enemy.GetComponentInChildren<Animator>();
            Guise guise = guises.Find(g => g.Model.avatar == animator.avatar);
            if (guise == null) return rigs[enemy] = null;
            rig = new Rig
            {
                Guise = guise, Animator = animator, Skins = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true), Bones = animator.GetComponentsInChildren<Transform>(true),
                Hips = animator.GetBoneTransform(HumanBodyBones.Hips), Neck = animator.GetBoneTransform(HumanBodyBones.Neck),
            };
            int count = rig.Skins.Length;
            if (count != guise.Halves[0].rest.Length || rig.Bones.Length != guise.Pairs[0].rest.BoneCount) rig = null;
            else
            {
                rig.Whole = new Mesh[count];
                rig.Dress = new Material[count][];
                for (int i = 0; i < count; i++) rig.Dress[i] = rig.Skins[i].sharedMaterials;
            }
            rigs[enemy] = rig;
            return rig;
        }

        /// <summary>Материалы врага плюс срез.</summary>
        private Material[] WithFlesh(Material[] dress)
        {
            var all = new Material[dress.Length + 1];
            dress.CopyTo(all, 0);
            all[dress.Length] = flesh;
            return all;
        }

        private readonly Dictionary<Material, Material[]> dressed = new Dictionary<Material, Material[]>();

        private Material[] Dress(Rig rig, int skin)
        {
            Material[] own = rig.Dress[skin];
            if (own.Length != 1) return WithFlesh(own);
            if (!dressed.TryGetValue(own[0], out Material[] all)) dressed[own[0]] = all = WithFlesh(own);
            return all;
        }

        private static bool Stands(EnemyBody enemy, Rig rig)
        {
            Vector3 spine = rig.Neck.position - rig.Hips.position;
            float height = rig.Hips.position.y - enemy.transform.position.y;
            return spine.normalized.y > 0.55f && height > 0.55f * enemy.transform.localScale.y
                && Ground(enemy.transform.position, out float floor) && enemy.transform.position.y - floor < 0.2f;
        }

        // ───────── Пополам ─────────

        private Transform Halve(EnemyBody enemy, Rig rig, in EnemyCuts.Strike strike, BloodMove blood, Vector3 way, float push, float lift, float freeze)
        {
            List<(EnemyHalf rest, EnemyHalf off)> pairs = rig.Guise.Pairs;
            int free = -1;
            for (int i = 0; i < pairs.Count && free < 0; i++) if (pairs[i].rest.IsFree && pairs[i].off.IsFree) free = i;
            if (free < 0) return null; // все заняты: этому снесёт голову или руку
            (EnemyHalf rest, EnemyHalf off) = pairs[free];

            EnemyCuts.Cut cut = Closest(rig.Guise.Halves, blood != null ? blood.cutTurn : 0f);
            Transform bone = rig.Animator.GetBoneTransform(cut.bone);
            float size = enemy.transform.localScale.y;
            Vector3 stump = bone.position + bone.rotation * cut.stump * size, away = bone.rotation * cut.away;
            bool stands = Stands(enemy, rig), split = cut.turn > 75f;
            float doubt = strike.slow ? Random.Range(book.doubt.x, book.doubt.y) : 0f, force = book.halves;

            var materials = new Material[rig.Skins.Length][];
            for (int i = 0; i < materials.Length; i++) materials[i] = Dress(rig, i);
            materials = rest.Wear(materials);

            if (split)
            {
                // Разваливается в стороны от клинка. Стоячий валится, летящего разрывает на лету.
                Vector3 side = Flat(away, enemy.transform.right);
                EnemyHalf.Way kind = stands ? EnemyHalf.Way.Topple : EnemyHalf.Way.Fly;
                Vector3 common = stands ? way * (push * 0.35f) : way * Mathf.Max(push, 4f) + Vector3.up * Mathf.Max(lift, 3f);
                float apart = (stands ? 1.1f : 2.6f) * force;
                rest.Aside(-side);
                off.Aside(side);
                rest.Begin(kind, enemy.transform, rig.Bones, rig.Hips, cut.rest, materials, common - side * apart, freeze, doubt, Vector3.zero);
                off.Begin(kind, enemy.transform, rig.Bones, rig.Hips, cut.off, materials, common + side * apart, freeze, doubt, Vector3.zero);
            }
            else
            {
                Vector3 slide = Vector3.zero, fling;
                if (strike.slow && stands)
                {
                    slide = Vector3.down - away * Vector3.Dot(Vector3.down, away); // куда по срезу вниз
                    slide = slide.sqrMagnitude > 0.0001f ? slide.normalized : way;
                    fling = way * (0.8f * force);
                }
                else fling = (way * Mathf.Max(push, 5f) + Vector3.up * Mathf.Max(lift, 3.5f) + Flat(away, Vector3.zero) * 1.5f) * force;
                Vector3 stay = stands ? way * (strike.slow ? 0.3f : 1.8f) : way * Mathf.Max(push, 4f) * 0.6f + Vector3.up * 3f;
                rest.Begin(stands ? EnemyHalf.Way.Drop : EnemyHalf.Way.Fly, enemy.transform, rig.Bones, rig.Hips, cut.rest, materials, stay, freeze, doubt, Vector3.zero);
                off.Begin(EnemyHalf.Way.Fly, enemy.transform, rig.Bones, rig.Hips, cut.off, materials, fling, freeze, doubt, slide);
            }

            pairs.RemoveAt(free);
            pairs.Add((rest, off));
            lying.Add((rest, off));
            for (int i = 0, extra = lying.Count - book.maxHalves; i < lying.Count && extra > 0; i++)
            {
                if (lying[i].rest.IsSinking || lying[i].off.IsSinking) { extra--; continue; }
                lying[i].rest.Sink();
                lying[i].off.Sink();
                extra--;
            }
            enemy.Shatter();
            Bleed(blood, stump, way, rest.Root, freeze + doubt);
            return rest.Root;
        }

        /// <summary>Разрез, который ближе всего к наклону удара.</summary>
        private static EnemyCuts.Cut Closest(List<EnemyCuts.Cut> halves, float turn)
        {
            EnemyCuts.Cut best = halves[0];
            float least = float.MaxValue;
            foreach (EnemyCuts.Cut cut in halves)
            {
                float difference = Mathf.Abs(Mathf.DeltaAngle(turn * 2f, cut.turn * 2f)) + Random.Range(0f, 24f); // 90 и −90 это один и тот же разрез
                if (difference >= least) continue;
                least = difference;
                best = cut;
            }
            return best;
        }

        // ───────── Голова, рука, нога ─────────

        private Transform Maim(EnemyBody enemy, Rig rig, BloodMove blood, Vector3 way, float freeze)
        {
            int limb = Find(rig.Guise, Choose(blood));
            if (limb < 0) return null;
            EnemyCuts.Cut cut = limbs[limb].Cut;
            for (int i = 0; i < rig.Skins.Length; i++)
            {
                rig.Whole[i] = rig.Skins[i].sharedMesh;
                rig.Skins[i].sharedMesh = cut.rest[i];
                rig.Skins[i].sharedMaterials = Dress(rig, i);
            }
            rig.Cut = true;
            maimed.Add(enemy);

            Transform bone = rig.Animator.GetBoneTransform(cut.bone);
            float size = enemy.transform.localScale.y;
            Quaternion turn = bone.rotation;
            Vector3 away = turn * cut.away, at = bone.position + turn * cut.middle * size;
            bool head = cut.kind == EnemyCuts.Kind.Head;
            Throw(new Piece
            {
                Cut = cut, Limb = limb, At = at, Turn = turn, Size = size, Wait = freeze, Seed = SeedOf(rig),
                Velocity = way * (Random.Range(book.fling.x, book.fling.y) * (head ? 0.7f : 1f)) + Vector3.up * (Random.Range(book.toss.x, book.toss.y) * (head ? 1.15f : 1f)) + away * 1.2f,
                SpinAxis = Random.onUnitSphere, Spin = Random.Range(book.spin.x, book.spin.y),
                Now = Matrix4x4.TRS(at, turn, Vector3.one * size), Before = Matrix4x4.TRS(at, turn, Vector3.one * size),
            });
            Bleed(blood, bone.position + turn * cut.stump * size, way, enemy.transform, freeze);
            return enemy.transform;
        }

        /// <summary>
        /// Разрывает врага изнутри: голова, руки и ноги летят от точки взрыва, от туловища остаётся только кровь.
        /// Наросты на кусках те же, а нарыва на них уже нет.
        /// </summary>
        /// <param name="from">Середина взрыва.</param>
        /// <param name="speed">С какой скоростью разлетается, м/с.</param>
        /// <returns>false — такого врага не нарезали или он уже без руки или головы. Тогда он остаётся как был.</returns>
        public static bool Burst(EnemyBody enemy, Vector3 from, float speed)
        {
            if (!Get() || !instance.book.on) return false;
            using ProfilerMarker.AutoScope time = CutTime.Auto();
            Rig rig = instance.Of(enemy);
            if (rig == null || rig.Cut) return false;
            float size = enemy.transform.localScale.y, seed = -Mathf.Max(SeedOf(rig), 0.000001f); // минус: нарыв лопнул
            for (int limb = 0; limb < instance.limbs.Count; limb++)
            {
                if (instance.limbs[limb].Of != rig.Guise) continue;
                EnemyCuts.Cut cut = instance.limbs[limb].Cut;
                Transform bone = rig.Animator.GetBoneTransform(cut.bone);
                Quaternion turn = bone.rotation;
                Vector3 at = bone.position + turn * cut.middle * size, away = (at - from).normalized + turn * cut.away * 0.5f + Random.insideUnitSphere * 0.35f;
                away.y = Mathf.Max(away.y, -0.1f) + 0.45f;
                instance.Throw(new Piece
                {
                    Cut = cut, Limb = limb, At = at, Turn = turn, Size = size, Seed = seed, Velocity = away.normalized * (speed * Random.Range(0.75f, 1.35f)),
                    SpinAxis = Random.onUnitSphere, Spin = Random.Range(instance.book.spin.x, instance.book.spin.y),
                    Now = Matrix4x4.TRS(at, turn, Vector3.one * size), Before = Matrix4x4.TRS(at, turn, Vector3.one * size),
                });
            }
            enemy.Shatter();
            return true;
        }

        private static float SeedOf(Rig rig)
        {
            foreach (Material[] skin in rig.Dress)
                foreach (Material material in skin)
                    if (material.HasProperty(EnemyFlesh.SeedId)) return material.GetFloat(EnemyFlesh.SeedId);
            return 0f;
        }

        private static EnemyCuts.Kind Choose(BloodMove blood)
        {
            float turn = blood != null ? blood.cutTurn : 0f, height = blood != null ? blood.woundHeight : 1.2f, luck = Random.value;
            bool left = turn > 0f; // клинок поднимается вправо от героини, а справа от неё левая рука врага
            if (height < 0.7f) return Random.value < 0.5f ? EnemyCuts.Kind.LeftLeg : EnemyCuts.Kind.RightLeg;
            if (Mathf.Abs(turn) < 35f)
            {
                if (luck < 0.6f) return EnemyCuts.Kind.Head;
                return Random.value < 0.5f ? EnemyCuts.Kind.LeftArm : EnemyCuts.Kind.RightArm;
            }
            if (luck < 0.25f) return EnemyCuts.Kind.Head;
            if (luck < 0.85f) return left == Random.value < 0.75f ? EnemyCuts.Kind.LeftArm : EnemyCuts.Kind.RightArm;
            return left ? EnemyCuts.Kind.RightLeg : EnemyCuts.Kind.LeftLeg;
        }

        private int Find(Guise guise, EnemyCuts.Kind kind) => limbs.FindIndex(l => l.Of == guise && l.Cut.kind == kind);

        private void Throw(in Piece piece)
        {
            pieces[pieceCount++] = piece;
            int extra = pieceCount - book.maxPieces;
            for (int i = 0; i < pieceCount && extra > 0; i++, extra--)
                if (pieces[i].Sink <= 0f) pieces[i].Sink = 0.0001f;
            if (pieceCount > instances.Length) Remove(0);
        }

        private void Remove(int index)
        {
            pieceCount--;
            System.Array.Copy(pieces, index + 1, pieces, index, pieceCount - index);
        }

        /// <summary>Кровь добивания бьёт из среза, а не из середины тела. В большой свалке хватает первых.</summary>
        private void Bleed(BloodMove blood, Vector3 stump, Vector3 way, Transform follow, float freeze)
        {
            if (bleedsFrame != Time.frameCount)
            {
                bleedsFrame = Time.frameCount;
                bleeds = 0;
            }
            if (blood == null || blood.kill == null || bleeds++ >= BloodFx.Book.fullWounds) return;
            BloodFx.Play(blood.kill, stump - Vector3.up * 0.2f, way, follow, freeze);
        }

        // ───────── Каждый кадр ─────────

        private void Update()
        {
            using ProfilerMarker.AutoScope time = StepTime.Auto();
            // Павший ушёл: тело снова целое, оно скоро понадобится толпе.
            for (int i = maimed.Count - 1; i >= 0; i--)
            {
                EnemyBody enemy = maimed[i];
                if (enemy != null && !enemy.IsGone && !enemy.IsAlive) continue;
                maimed.RemoveAt(i);
                if (enemy == null) continue;
                Rig rig = rigs[enemy];
                rig.Cut = false;
                for (int s = 0; s < rig.Skins.Length; s++)
                {
                    rig.Skins[s].sharedMesh = rig.Whole[s];
                    rig.Skins[s].sharedMaterials = rig.Dress[s];
                }
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f) * WorldTime.Pace; // после «Сквозь» куски вязнут вместе с врагами
            if (dt <= 0f) return;
            spills = 0;
            for (int i = lying.Count - 1; i >= 0; i--)
            {
                (EnemyHalf rest, EnemyHalf off) = lying[i];
                rest.Step(dt);
                off.Step(dt);
                if (rest.IsFree && off.IsFree) lying.RemoveAt(i);
            }
            Fly(dt);
            Meet();
        }

        private void LateUpdate()
        {
            using ProfilerMarker.AutoScope time = DrawTime.Auto();
            foreach ((EnemyHalf rest, EnemyHalf off) in lying)
            {
                rest.Pose();
                off.Pose();
            }
            Draw(Camera.main);
        }

        /// <summary>Разбираем скелеты по одному за кадр, чтобы удар по толпе не делал этого двадцать раз сразу.</summary>
        private void Meet()
        {
            if (strangers.Count > 0 && BloodFx.Live != null)
            {
                BloodFx.Live.Marks.Meet(strangers[strangers.Count - 1].Root); // на него ложатся следы крови
                strangers.RemoveAt(strangers.Count - 1);
                return;
            }
            int count = EnemyBody.All.Count;
            for (int i = 0; i < 8 && i < count; i++)
            {
                EnemyBody next = EnemyBody.All[met++ % count];
                if (next == null || rigs.ContainsKey(next)) continue;
                Of(next);
                return;
            }
        }

        private void Fly(float dt)
        {
            for (int i = pieceCount - 1; i >= 0; i--)
            {
                ref Piece p = ref pieces[i];
                if (p.Still && p.Sink <= 0f) continue;
                p.Before = p.Now;
                if (p.Sink > 0f)
                {
                    p.Sink += dt;
                    p.At += Vector3.down * ((p.Cut.thick * 2f + 0.1f) * p.Size / SinkSeconds * dt);
                    if (p.Sink >= SinkSeconds)
                    {
                        Remove(i);
                        continue;
                    }
                }
                else if (p.Wait > 0f) p.Wait -= dt;
                else if (p.Rest >= 0.4f) p.Still = true;
                else if (!Move(ref p, dt))
                {
                    Remove(i);
                    continue;
                }
                if (!p.Still || p.Sink > 0f) p.Now = Matrix4x4.TRS(p.At, p.Turn, Vector3.one * p.Size);
            }
        }

        /// <returns>false — улетел за край уровня.</returns>
        private bool Move(ref Piece p, float dt)
        {
            p.Velocity.y -= Gravity * dt;
            Vector3 move = p.Velocity * dt;
            Vector3 along = new Vector3(move.x, 0f, move.z);
            float wide = p.Cut.thick * p.Size;
            if (along.sqrMagnitude > 0.0000001f && Physics.Raycast(p.At, along.normalized, out RaycastHit wall, along.magnitude + wide, 1, QueryTriggerInteraction.Ignore)
                && !wall.collider.CompareTag("Player"))
            {
                Vector3 off = Vector3.Reflect(p.Velocity, wall.normal);
                p.Velocity = new Vector3(off.x * 0.35f, p.Velocity.y, off.z * 0.35f);
                move.x = move.z = 0f;
            }
            p.At += move;
            p.Turn = Quaternion.AngleAxis(p.Spin * dt, p.SpinAxis) * p.Turn;

            // Длинный кусок торчком касается земли раньше, чем плашмя.
            Vector3 axis = p.Turn * p.Cut.along;
            float reach = (Mathf.Abs(axis.y) * Mathf.Max(p.Cut.half - p.Cut.thick, 0f) + p.Cut.thick) * p.Size;
            if (p.Velocity.y > 0f || !Physics.Raycast(p.At + Vector3.up * 0.6f, Vector3.down, out RaycastHit hit, 30f, 1, QueryTriggerInteraction.Ignore)
                || hit.collider.CompareTag("Player")) return p.At.y > -200f;
            if (p.At.y - reach > hit.point.y) return true;

            p.At.y = hit.point.y + reach;
            float fall = -p.Velocity.y;
            if (!p.Landed)
            {
                p.Landed = true;
                if (book.pieceFall != null && spills++ < SpillsPerFrame) BloodFx.Play(book.pieceFall, hit.point + Vector3.up * 0.05f, p.Velocity);
            }
            p.Velocity = new Vector3(p.Velocity.x * 0.55f, fall > 2.5f ? fall * 0.32f : 0f, p.Velocity.z * 0.55f);
            p.Spin *= fall > 2.5f ? 0.55f : Mathf.Exp(-14f * dt);
            if (fall > 2.5f) return true;
            // Улёгся: доворачиваем плашмя и больше не трогаем.
            Vector3 flat = Vector3.ProjectOnPlane(axis, hit.normal);
            if (flat.sqrMagnitude > 0.001f) p.Turn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(axis, flat.normalized), 1f - Mathf.Exp(-16f * dt)) * p.Turn;
            p.Velocity = Vector3.Lerp(p.Velocity, Vector3.zero, 1f - Mathf.Exp(-8f * dt));
            p.Rest += dt;
            return true;
        }

        private void Draw(Camera eye)
        {
            if (pieceCount == 0 || eye == null) return;
            GeometryUtility.CalculateFrustumPlanes(eye, frustum);
            Vector3 from = eye.transform.position;
            System.Array.Clear(seen, 0, seen.Length);
            for (int i = 0; i < pieceCount; i++)
            {
                ref Piece p = ref pieces[i];
                float round = p.Cut.half * p.Size + 0.1f, distance = (p.At - from).sqrMagnitude;
                // Вблизи рисуем и за краем кадра: оттуда падает тень.
                bool shown = distance <= 12f * 12f || Sees(p.At, round);
                limbOf[i] = shown ? p.Limb : -1;
                if (!shown) continue;
                var box = new Bounds(p.At, Vector3.one * (round * 2f));
                if (seen[p.Limb]++ == 0) boxes[p.Limb] = box;
                else boxes[p.Limb].Encapsulate(box);
            }
            for (int limb = 0, first = 0; limb < seen.Length; first += seen[limb++]) firstOf[limb] = first;
            System.Array.Clear(counted, 0, counted.Length);
            for (int i = 0; i < pieceCount; i++)
            {
                int limb = limbOf[i];
                if (limb < 0) continue;
                float[] seeds = limbs[limb].Seeds;
                if (seeds != null) seeds[counted[limb]] = pieces[i].Seed;
                counted[limb]++;
                instances[firstOf[limb]++] = new Instance { objectToWorld = pieces[i].Now, prevObjectToWorld = pieces[i].Before };
            }

            for (int limb = 0; limb < seen.Length; limb++)
            {
                if (seen[limb] == 0) continue;
                EnemyCuts.Cut cut = limbs[limb].Cut;
                if (limbs[limb].Seeds != null) limbs[limb].Block.SetFloatArray(EnemyFlesh.PieceSeedId, limbs[limb].Seeds);
                for (int part = 0; part < cut.pieceParts.Length; part++)
                {
                    var draw = new RenderParams(limbs[limb].Materials[cut.pieceParts[part]])
                    {
                        worldBounds = boxes[limb], receiveShadows = true, shadowCastingMode = ShadowCastingMode.On, motionVectorMode = MotionVectorGenerationMode.Object,
                        matProps = limbs[limb].Block,
                    };
                    Graphics.RenderMeshInstanced(draw, cut.piece, part, instances, seen[limb], firstOf[limb] - seen[limb]);
                }
            }
        }

        private bool Sees(Vector3 at, float round)
        {
            for (int i = 0; i < 6; i++) if (frustum[i].GetDistanceToPoint(at) < -round) return false;
            return true;
        }

        // ───────── Общее ─────────

        private static Vector3 Flat(Vector3 v, Vector3 otherwise)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : otherwise;
        }

        internal static bool Blocked(Vector3 at, Vector3 move, float radius)
        {
            float length = move.magnitude;
            if (length < 0.00001f) return false;
            return Physics.Raycast(at, move / length, out RaycastHit hit, length + radius, 1, QueryTriggerInteraction.Ignore) && !hit.collider.CompareTag("Player");
        }

        internal static bool Ground(Vector3 at, out float floor)
        {
            bool found = Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 12f, 1, QueryTriggerInteraction.Ignore);
            floor = found ? hit.point.y : 0f;
            return found && !hit.collider.CompareTag("Player");
        }
    }
}
