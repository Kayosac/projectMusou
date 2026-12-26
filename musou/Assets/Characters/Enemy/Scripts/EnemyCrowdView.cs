using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Musou
{
    /// <summary>Как рисовать толпу.</summary>
    [Serializable]
    public struct CrowdLook
    {
        [Range(0, 200), Tooltip("Сколько ближних врагов живые: с Animator, и по ним можно попасть. Остальные рисуются готовыми кадрами. В плотной толпе 120 это всё в радиусе 5 м")] public int puppets;
        [Tooltip("Дальше этого живых не бывает, м")] public float puppetRange;
        [Tooltip("С какого расстояния до камеры враг рисуется самым простым мешем, м")] public float simpleFrom;
        [Tooltip("Дальше этого враги не бросают тень, м")] public float shadowRange;
        [Tooltip("Враг, закрывший героиню от камеры, не рисуется, остаётся только тень. Радиус просвета, м. 0 — выключить")] public float clearView;
        [Range(0f, 30f), Tooltip("Поз в секунду у всех врагов, ближних и дальних. 12 — как в рисованной анимации, и дешевле. 0 — плавно")] public float poseRate;

        public static CrowdLook Default => new CrowdLook { puppets = 120, puppetRange = 14f, simpleFrom = 24f, shadowRange = 50f, clearView = 0.55f, poseRate = 12f };
    }

    /// <summary>Рисует толпу: ближних настоящими объектами с Animator, остальных пачками готовых мешей.</summary>
    public sealed class EnemyCrowdView : IDisposable
    {
        private sealed class Puppet
        {
            public GameObject Root;
            /// <summary>Облик, номером в запечённой толпе.</summary>
            public int Guise;
            public Animator Animator;
            /// <summary>Настоящая модель из префаба. Видна, только когда враг разрублен, или если толпа запечена без цельного врага.</summary>
            public SkinnedMeshRenderer[] Skins;
            /// <summary>Весь враг одним мешем и его тень, простым мешем. На тех же костях.</summary>
            public SkinnedMeshRenderer Single, Shade;
            /// <summary>Свои копии материалов: в них лежит личное число врага, от него наросты у всех разные. Пусто, если шейдеру оно не нужно.</summary>
            public Material[] Own;
            public EnemyVariety Variety;
            /// <summary>Целая модель. Если на Skins другая, врагу отрубили руку или голову.</summary>
            public Mesh Whole;
            /// <summary>Удары, полёт и смерть. Вне Play его нет.</summary>
            public EnemyBody Body;
            public int Agent = -1;
            public float Height;
            /// <summary>После удара приземлился чуть не там, где толпа может стоять: этот сдвиг плавно сходит на нет.</summary>
            public Vector3 Slip;
            /// <summary>Был под ударом: перед новым выходом аниматор надо сбросить.</summary>
            public bool Used;
            public Face Face;
            /// <summary>Где он стоит на экране. Пока толпа его не переставила, трогать нечего.</summary>
            public float3 Shown;
            public float ShownYaw;
            /// <summary>1 — размытие по движению врага, 0 — только по камере, -1 — ещё не выбрано.</summary>
            public int Blur = -1;
        }

        /// <summary>Чем сейчас нарисован живой враг. Shadow — закрыл героиню от камеры, от него осталась тень.</summary>
        private enum Face { None, Whole, WholeShadow, Parts, PartsShadow }

        private const int SwapsPerFrame = 8, SparePuppets = 80, MostDiving = 50;
        private static readonly int IdleId = Animator.StringToHash("Idle"), RunId = Animator.StringToHash("Run");
        private static readonly int SpeedId = Animator.StringToHash("Speed"), RunRateId = Animator.StringToHash("RunRate"), AirborneId = Animator.StringToHash("Airborne");
        private static readonly int GroundId = Animator.StringToHash("Spawn_Ground"), WallId = Animator.StringToHash("Spawn_Wall");
        private static readonly int SpawnKindId = Animator.StringToHash("SpawnKind"), SpawnRateId = Animator.StringToHash("SpawnRate");

        private static readonly ProfilerMarker PickTime = new ProfilerMarker("Musou.Crowd.Pick"), PlaceTime = new ProfilerMarker("Musou.Crowd.Place"), DrawTime = new ProfilerMarker("Musou.Crowd.Draw");

        private readonly EnemyCrowdBake bake;
        private readonly EnemyGuises guises;
        private readonly Transform parent;
        private readonly float runClipSpeed;
        private readonly CrowdBatch batch;
        private readonly List<Puppet> puppets = new List<Puppet>();

        private NativeArray<EnemyCrowdBake.Birth> births;
        private NativeArray<int> puppetOf, near, drawn;
        private NativeArray<float> edges;

        public EnemyCrowdView(EnemyCrowdBake bake, EnemyGuises guises, Transform parent, float runClipSpeed)
        {
            this.bake = bake;
            this.guises = guises;
            this.parent = parent;
            this.runClipSpeed = runClipSpeed;
            births = new NativeArray<EnemyCrowdBake.Birth>(bake.births, Allocator.Persistent);
            near = new NativeArray<int>(SwapsPerFrame + 1, Allocator.Persistent);
            drawn = new NativeArray<int>(1, Allocator.Persistent);
            edges = new NativeArray<float>(guises.Edges(), Allocator.Persistent);
            batch = guises.Batch(bake.Frames, parent.gameObject.layer);
        }

        public int LivePuppets { get; private set; }
        public int DrawnInstances { get; private set; }

        public void Dispose()
        {
            foreach (Puppet puppet in puppets)
            {
                foreach (Material material in puppet.Own) Drop(material);
                if (puppet.Root == null) continue;
                Drop(puppet.Root);
            }
            puppets.Clear();
            batch.Dispose();
            births.Dispose();
            edges.Dispose();
            near.Dispose();
            drawn.Dispose();
            if (puppetOf.IsCreated) puppetOf.Dispose();
        }

        private static void Drop(UnityEngine.Object thing)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(thing);
            else UnityEngine.Object.DestroyImmediate(thing);
        }

        /// <summary>Создаёт всех живых врагов заранее, каждого облика по его доле: если делать это на первых ударах, игра дёргается.</summary>
        public void Warm(in CrowdLook look)
        {
            for (int guise = 0; guise < edges.Length; guise++)
            {
                float share = edges[guise] - (guise > 0 ? edges[guise - 1] : 0f);
                int amount = Mathf.CeilToInt((look.puppets + SparePuppets) * share);
                foreach (Puppet puppet in puppets) if (puppet.Guise == guise) amount--;
                while (amount-- > 0) Release(Create(guise));
            }
        }

        /// <summary>Свободное тело нужного облика. Облики выпадают неровно, поэтому сверх запаса разрешено создать ещё четверть. Пусто, если и её не хватило.</summary>
        private Puppet Free(int guise, in CrowdLook look)
        {
            foreach (Puppet puppet in puppets)
                if (puppet.Agent < 0 && puppet.Guise == guise) return puppet;
            return puppets.Count < (look.puppets + SparePuppets) * 5 / 4 ? Create(guise) : null;
        }

        /// <summary>Готовит место под столько врагов. Кто был живым, им и остаётся.</summary>
        public void Reserve(int capacity)
        {
            var grown = new NativeArray<int>(capacity, Allocator.Persistent);
            for (int i = 0; i < capacity; i++) grown[i] = puppetOf.IsCreated && i < puppetOf.Length ? puppetOf[i] : -1;
            if (puppetOf.IsCreated) puppetOf.Dispose();
            puppetOf = grown;
            batch.Reserve(capacity);
        }

        /// <summary>Есть ли у врага index живое тело: тогда он в EnemyBody.All.</summary>
        public bool IsLive(int index) => puppetOf[index] >= 0;

        /// <summary>Врага index больше нет, на его место придёт новый: живое тело возвращается в запас.</summary>
        public void Forget(int index)
        {
            if (puppetOf[index] >= 0) Release(puppets[puppetOf[index]]);
            puppetOf[index] = -1;
        }

        /// <summary>Врага index убрали, на его место в массиве переехал последний.</summary>
        public void Removed(int index, int last)
        {
            Forget(index);
            int moved = puppetOf[last];
            puppetOf[last] = -1;
            if (index == last) return;
            puppetOf[index] = moved;
            if (moved >= 0) puppets[moved].Agent = index;
        }

        /// <param name="agents">Толпа после шага. Фаза живых врагов сюда возвращается из их Animator.</param>
        public void Draw(NativeArray<CrowdAgent> agents, int count, Camera camera, Vector3 player, in CrowdLook look, LayerMask ground, float dt)
        {
            using (PickTime.Auto()) PickPuppets(agents, count, player, look);
            using (PlaceTime.Auto()) MovePuppets(agents, camera, player, look, ground, dt);
            using ProfilerMarker.AutoScope drawing = DrawTime.Auto();
            new FillJob
            {
                Count = count, IdleFrames = bake.idleFrames, RunFrames = bake.runFrames, Births = births,
                Agents = agents, PuppetOf = puppetOf, Instances = batch.Fill(), Drawn = drawn,
            }.Run();
            DrawnInstances = drawn[0];
            batch.Submit(DrawnInstances, look.simpleFrom, look.shadowRange);
        }

        /// <summary>Убрать дальних с экрана: сами они не пропадут, даже если перестать звать Draw.</summary>
        public void Hide() => batch.Submit(0, 0f, 0f);

        private void PickPuppets(NativeArray<CrowdAgent> agents, int count, Vector3 player, in CrowdLook look)
        {
            var pick = new PickJob
            {
                Count = count, Limit = look.puppets, Range = look.puppetRange, Player = player,
                Agents = agents, PuppetOf = puppetOf, Near = near,
            };
            pick.Run();

            LivePuppets = 0;
            foreach (Puppet puppet in puppets)
            {
                // -2: слишком далеко, пора обратно в пачку.
                if (puppet.Agent >= 0 && puppetOf[puppet.Agent] == -2)
                {
                    puppetOf[puppet.Agent] = -1;
                    ReturnPhase(ref agents, puppet);
                    Release(puppet);
                }
                if (puppet.Agent >= 0) LivePuppets++;
            }
            for (int i = 1; i <= near[0]; i++)
            {
                Puppet free = Free(CrowdBatch.GuiseOf(edges, agents[near[i]].Seed), look);
                if (free != null) Take(free, agents, near[i]);
            }
        }

        /// <summary>Делает живыми всех, кто стоит ближе radius к отрезку from–to, и сразу ставит их на место.</summary>
        public void Wake(NativeArray<CrowdAgent> agents, int count, float3 from, float3 to, float radius, in CrowdLook look)
        {
            float3 way = to - from;
            float square = math.max(math.lengthsq(way.xz), 0.0001f);
            for (int i = 0; i < count; i++)
            {
                if (puppetOf[i] >= 0) continue;
                CrowdAgent a = agents[i];
                float3 offset = a.Pos - from;
                if (math.abs(offset.y) > 1.5f) continue;
                float along = math.saturate(math.dot(offset.xz, way.xz) / square);
                if (math.distancesq(offset.xz, way.xz * along) > radius * radius) continue;

                Puppet free = Free(CrowdBatch.GuiseOf(edges, a.Seed), look);
                if (free == null) continue;
                Take(free, agents, i);
                free.Root.transform.SetPositionAndRotation(a.ShownPos, Quaternion.Euler(0f, a.ShownYaw * Mathf.Rad2Deg, 0f));
            }
        }

        /// <summary>
        /// Летящий враг index становится живым и падает дальше сам. false — свободных живых не осталось: одновременно
        /// падающих немного, запас нужен и бою.
        /// </summary>
        public bool Dive(NativeArray<CrowdAgent> agents, int index, Vector3 speed, float down, in CrowdLook look)
        {
            int diving = 0;
            foreach (Puppet puppet in puppets)
                if (puppet.Agent >= 0 && puppet.Body != null && puppet.Body.Diving) diving++;
            if (diving >= MostDiving) return false;
            Puppet free = Free(CrowdBatch.GuiseOf(edges, agents[index].Seed), look);
            if (free == null || free.Body == null) return false;
            Take(free, agents, index);
            free.Root.transform.SetPositionAndRotation(agents[index].ShownPos, Quaternion.Euler(0f, agents[index].ShownYaw * Mathf.Rad2Deg, 0f));
            Blur(free, 0); // только что появился, прошлого места у него нет
            free.Body.Emerging = free.Body.Buried = false;
            free.Body.Dive(speed, down);
            return true;
        }

        private Puppet Create(int index)
        {
            EnemyGuiseBake guise = guises.guises[index].bake;
            GameObject root = UnityEngine.Object.Instantiate(guise.prefab, parent);
            root.name = guise.prefab.name;
            root.hideFlags = HideFlags.DontSave;
            var puppet = new Puppet { Root = root, Guise = index, Animator = root.GetComponentInChildren<Animator>(), Skins = root.GetComponentsInChildren<SkinnedMeshRenderer>() };
            if (Application.isPlaying) puppet.Body = root.GetComponent<EnemyBody>();
            // Живых мало и все рядом. С отсечением враг, вышедший из пачки, на кадр оказался бы в чужой позе.
            puppet.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            for (int i = 0; i < puppet.Skins.Length && i < guise.puppetMeshes.Length; i++)
                if (guise.puppetMeshes[i] != null) puppet.Skins[i].sharedMesh = guise.puppetMeshes[i];
            puppet.Own = Undress(puppet.Skins);
            puppet.Variety = root.GetComponent<EnemyVariety>();
            puppet.Whole = puppet.Skins[0].sharedMesh;
            if (guise.puppetWhole != null)
            {
                puppet.Single = Merged(puppet, "Тело", guise.puppetWhole);
                puppet.Single.sharedMaterials = Array.ConvertAll(guise.wholeMaterials, m => puppet.Skins[m.x].sharedMaterials[m.y]);
                puppet.Single.shadowCastingMode = ShadowCastingMode.Off;
                puppet.Shade = Merged(puppet, "Тень", guise.puppetShade);
                puppet.Shade.sharedMaterial = guise.materials[guise.details[guise.details.Length - 1].materials[0]];
                puppet.Shade.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                puppet.Shade.skinnedMotionVectors = false;
                puppet.Shade.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            }
            Show(puppet, Face.None);
            puppets.Add(puppet);
            return puppet;
        }

        /// <summary>Переодевает скины в свои копии материалов с личным числом. Одинаковые материалы остаются одной копией.</summary>
        private static Material[] Undress(SkinnedMeshRenderer[] skins)
        {
            var own = new Dictionary<Material, Material>();
            foreach (SkinnedMeshRenderer skin in skins)
            {
                Material[] worn = skin.sharedMaterials;
                for (int i = 0; i < worn.Length; i++)
                {
                    if (worn[i] == null || !worn[i].HasProperty(EnemyFlesh.SeedId)) continue;
                    if (!own.TryGetValue(worn[i], out Material copy)) own[worn[i]] = copy = new Material(worn[i]) { hideFlags = HideFlags.DontSave };
                    worn[i] = copy;
                }
                skin.sharedMaterials = worn;
            }
            var all = new Material[own.Count];
            own.Values.CopyTo(all, 0);
            return all;
        }

        /// <summary>Лежит рядом с моделью, а не внутри: разрезы и половины перебирают скины модели и лишнего не ждут.</summary>
        private SkinnedMeshRenderer Merged(Puppet puppet, string name, Mesh mesh)
        {
            SkinnedMeshRenderer like = puppet.Skins[0];
            Transform[][] bones = Array.ConvertAll(puppet.Skins, s => s.bones);
            Bounds bounds = like.localBounds;
            foreach (SkinnedMeshRenderer skin in puppet.Skins)
                if (skin.rootBone == like.rootBone) bounds.Encapsulate(skin.localBounds);
            var holder = new GameObject(name) { hideFlags = HideFlags.DontSave, layer = like.gameObject.layer };
            holder.transform.SetParent(puppet.Root.transform, false);
            var merged = holder.AddComponent<SkinnedMeshRenderer>();
            merged.sharedMesh = mesh;
            merged.bones = Array.ConvertAll(guises.guises[puppet.Guise].bake.mergedBones, b => bones[b.x][b.y]);
            merged.rootBone = like.rootBone;
            merged.localBounds = bounds;
            merged.renderingLayerMask = like.renderingLayerMask;
            merged.lightProbeUsage = like.lightProbeUsage;
            merged.reflectionProbeUsage = like.reflectionProbeUsage;
            return merged;
        }

        private static void Show(Puppet puppet, Face face)
        {
            puppet.Face = face;
            bool parts = face == Face.Parts || face == Face.PartsShadow;
            foreach (SkinnedMeshRenderer skin in puppet.Skins)
            {
                skin.enabled = parts;
                if (parts) skin.shadowCastingMode = face == Face.Parts ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            }
            if (puppet.Single == null) return;
            puppet.Single.enabled = face == Face.Whole;
            puppet.Shade.enabled = face == Face.Whole || face == Face.WholeShadow;
        }

        /// <summary>Враг выходит из пачки: живой продолжает ту же позу того же клипа, подмены не видно.</summary>
        private void Take(Puppet puppet, NativeArray<CrowdAgent> agents, int index)
        {
            CrowdAgent a = agents[index];
            puppet.Agent = index;
            foreach (Material material in puppet.Own) material.SetFloat(EnemyFlesh.SeedId, a.Seed);
            puppet.Height = a.ShownPos.y;
            puppet.Shown = float.NaN;
            puppet.Slip = Vector3.zero;
            puppet.Animator.enabled = true;
            if (puppet.Used) puppet.Animator.Rebind();
            puppet.Used = false;
            if (puppet.Body == null)
            {
                puppet.Root.transform.localScale = Vector3.one * a.Scale;
            }
            else
            {
                puppet.Body.Join(a.Health, Vector3.one * a.Scale, a.Beat);
                puppet.Body.enabled = true; // с этого момента его видят удары героини
                Expose(puppet, a);
            }
            puppet.Animator.SetBool(AirborneId, false);
            puppet.Animator.SetFloat(SpeedId, a.Running != 0 ? a.Speed + 1f : 0f);
            if (a.Birth != 0)
            {
                puppet.Animator.SetFloat(SpawnKindId, bake.births[a.Birth - 1].kind);
                puppet.Animator.SetFloat(SpawnRateId, a.BirthRate);
            }
            puppet.Animator.Play(a.Birth > bake.groundBirths ? WallId : a.Birth != 0 ? GroundId : a.Running != 0 ? RunId : IdleId, 0, a.ShownPhase);
            puppet.Animator.Update(0f);
            Show(puppet, puppet.Single != null ? Face.Whole : Face.Parts);
            if (puppet.Variety != null) puppet.Variety.enabled = true;
            puppetOf[index] = puppets.IndexOf(puppet);
            LivePuppets++;
        }

        /// <summary>Говорит бою, что враг ещё лезет и показался ли он уже.</summary>
        private static void Expose(Puppet puppet, in CrowdAgent a)
        {
            if (puppet.Body == null) return;
            puppet.Body.Emerging = a.Birth != 0;
            puppet.Body.Buried = a.Birth != 0 && a.Phase < 0.1f;
        }

        private static void Release(Puppet puppet)
        {
            puppet.Agent = -1;
            if (puppet.Body != null) puppet.Body.enabled = false;
            puppet.Animator.enabled = false;
            Show(puppet, Face.None);
            if (puppet.Variety != null) puppet.Variety.enabled = false;
        }

        /// <summary>
        /// Забирает у боя, что случилось с живыми врагами за кадр: кого снесло и куда, кто поднялся, кто погиб.
        /// Звать до шага толпы. Погибших складывает в fallen. Без карты (field пуст) складывает туда и всех, кого удар отпустил.
        /// </summary>
        public void ReadBodies(NativeArray<CrowdAgent> agents, EnemyCrowdField field, List<int> fallen)
        {
            foreach (Puppet puppet in puppets)
            {
                if (puppet.Agent < 0 || puppet.Body == null) continue;
                if (puppet.Body.IsGone)
                {
                    puppet.Used = true; // разрубленный уходит в тот же кадр, под ударом его никто не видел
                    fallen.Add(puppet.Agent);
                    continue;
                }
                CrowdAgent a = agents[puppet.Agent];
                if (!puppet.Body.IsBusy && a.Held == 0) continue;

                Vector3 at = puppet.Root.transform.position;
                puppet.Used = true;
                a.Health = (byte)math.max(puppet.Body.Health, 0);
                a.Pos = at;
                a.Yaw = puppet.Root.transform.eulerAngles.y * Mathf.Deg2Rad;
                a.Walk = a.Speed = a.Fall = 0f;
                a.Held = (byte)(puppet.Body.IsOnFeet ? 1 : 2);
                if (!puppet.Body.Diving) a.Birth = 0; // недолезшего вышибло наружу
                a.Beat = puppet.Body.Beat;
                if (!puppet.Body.IsBusy)
                {
                    // Удар отпустил: снова в строй с того места, где встал.
                    int node = field != null ? field.NearestStand(at, 3f, true) : -1;
                    if (node < 0)
                    {
                        fallen.Add(puppet.Agent);
                        continue;
                    }
                    if (!field.Grid.CellAt(a.Pos.xz).Equals(field.Grid.CellOf(node))) a.Pos.xz = field.Grid.Center(field.Grid.CellOf(node));
                    a.Pos.y = field.Floor[node];
                    a.Node = node;
                    a.Held = a.Running = 0;
                    a.Mood = CrowdMood.Wait;
                    a.Timer = 0.2f + a.Seed * 0.5f;
                    if (puppet.Body.Diving)
                    {
                        // Упал сам и цел. Поднимется клипом появления, с того места, где он уже на земле. Живым его снова возьмут на общих правах.
                        a.Show();
                        agents[puppet.Agent] = a;
                        puppetOf[puppet.Agent] = -1;
                        Release(puppet);
                        continue;
                    }
                    puppet.Slip = new Vector3(at.x - a.Pos.x, 0f, at.z - a.Pos.z);
                    puppet.Height = at.y;
                    puppet.Shown = float.NaN;
                }
                a.Show();
                agents[puppet.Agent] = a;
            }
        }

        /// <summary>Возвращает в толпу место в клипе, до которого дошёл Animator.</summary>
        private static void ReturnPhase(ref NativeArray<CrowdAgent> agents, Puppet puppet)
        {
            AnimatorStateInfo state = puppet.Animator.GetCurrentAnimatorStateInfo(0);
            CrowdAgent a = agents[puppet.Agent];
            if (a.Birth != 0) return;
            if (state.shortNameHash != (a.Running != 0 ? RunId : IdleId)) return;
            a.Phase = a.ShownPhase = Mathf.Repeat(state.normalizedTime, 1f);
            agents[puppet.Agent] = a;
        }

        private void MovePuppets(NativeArray<CrowdAgent> agents, Camera camera, Vector3 player, in CrowdLook look, LayerMask ground, float dt)
        {
            float3 eye = camera != null ? (float3)camera.transform.position : 0f, target = (float3)player + new float3(0f, 1.1f, 0f);
            bool smooth = EnemyFrames.Smooth;
            float passed = smooth ? dt : WorldTime.Pace / EnemyFrames.Rate;
            foreach (Puppet puppet in puppets)
            {
                if (puppet.Agent < 0) continue;
                CrowdAgent a = agents[puppet.Agent];
                Blur(puppet, smooth ? 2 : a.Held == 2 ? 1 : 0);
                if (a.Held != 0)
                {
                    puppet.Animator.SetFloat(SpeedId, 0f);
                    Clear(puppet, camera, eye, target, look);
                    continue;
                }
                Expose(puppet, a);
                // Переставляем в такт с позой, между тактами он стоит.
                if (!a.ShownPos.Equals(puppet.Shown) || a.ShownYaw != puppet.ShownYaw || EnemyFrames.Ticks(a.Beat)) Place(puppet, a, ground, a.Glides != 0 ? dt : passed);
                Clear(puppet, camera, eye, target, look);
            }
        }

        private void Place(Puppet puppet, in CrowdAgent a, LayerMask ground, float dt)
        {
            puppet.Shown = a.ShownPos;
            puppet.ShownYaw = a.ShownYaw;
            // Карта знает высоту пола с точностью до клетки. Вблизи это видно, поэтому живые щупают пол сами.
            float floor = a.ShownPos.y;
            if (a.Fall == 0f && Physics.Raycast((Vector3)a.ShownPos + Vector3.up * 0.9f, Vector3.down, out RaycastHit hit, 1.8f, ground, QueryTriggerInteraction.Ignore))
                floor = hit.point.y;
            puppet.Height = a.Fall == 0f ? Mathf.MoveTowards(puppet.Height, floor, (a.Glides != 0 ? a.Speed : 4f) * dt) : floor;
            puppet.Slip = Vector3.MoveTowards(puppet.Slip, Vector3.zero, 2f * dt);
            puppet.Root.transform.SetPositionAndRotation(new Vector3(a.ShownPos.x, puppet.Height, a.ShownPos.z) + puppet.Slip, Quaternion.Euler(0f, a.ShownYaw * Mathf.Rad2Deg, 0f));
            puppet.Animator.SetFloat(SpeedId, a.Running != 0 ? math.max(a.Speed, 0.2f) : 0f);
            puppet.Animator.SetFloat(RunRateId, CrowdSteerJob.RunRate(a.Speed, runClipSpeed));
            if (puppet.Body != null) puppet.Body.Going = new Vector3(math.sin(a.Yaw), 0f, math.cos(a.Yaw)) * a.Speed;
        }

        /// <summary>
        /// Поза, которая меняется рывком, не должна размываться: на один кадр в такт враг смазывался бы целиком.
        /// Летящий едет плавно, его размытие остаётся.
        /// </summary>
        private static void Blur(Puppet puppet, int blur)
        {
            if (puppet.Blur == blur) return;
            puppet.Blur = blur;
            foreach (SkinnedMeshRenderer skin in puppet.Skins) Blur(skin, blur);
            if (puppet.Single != null) Blur(puppet.Single, blur);
        }

        private static void Blur(SkinnedMeshRenderer skin, int blur)
        {
            skin.skinnedMotionVectors = blur == 2;
            skin.motionVectorGenerationMode = blur == 0 ? MotionVectorGenerationMode.Camera : MotionVectorGenerationMode.Object;
        }

        /// <summary>Врага, закрывшего героиню от камеры, прячет и оставляет от него тень. Разрубленного показывает по частям.</summary>
        private static void Clear(Puppet puppet, Camera camera, float3 eye, float3 target, in CrowdLook look)
        {
            bool lies = puppet.Body != null && puppet.Body.IsLying; // лежачий героиню не закрывает
            bool blocks = !lies && camera != null && look.clearView > 0f && Blocks(eye, target, puppet.Root.transform.position, look.clearView);
            bool whole = puppet.Single != null && (puppet.Body == null || !puppet.Body.IsBusy || puppet.Skins[0].sharedMesh == puppet.Whole);
            Face face = whole ? blocks ? Face.WholeShadow : Face.Whole : blocks ? Face.PartsShadow : Face.Parts;
            if (face != puppet.Face) Show(puppet, face);
        }

        /// <summary>Стоит ли враг на линии от камеры к героине.</summary>
        private static bool Blocks(float3 eye, float3 target, float3 feet, float radius)
        {
            float2 line = target.xz - eye.xz;
            float length = math.length(line);
            if (length < 0.01f || eye.y > feet.y + 3.2f) return false;
            float along = math.dot(feet.xz - eye.xz, line / length);
            if (along < -radius || along > length - 0.7f) return false;
            return math.distance(feet.xz, eye.xz + line / length * math.max(along, 0f)) < radius;
        }

        /// <summary>В редакторе вне Play аниматоры сами не идут. Нужно только проверкам.</summary>
        public void AdvancePuppets(float dt)
        {
            foreach (Puppet puppet in puppets)
                if (puppet.Agent >= 0) puppet.Animator.Update(dt);
        }

        /// <summary>
        /// Выбирает, кому быть живым: ближайшим к игроку, сколько позволено.
        /// Уже живой держится за место чуть крепче, иначе соседи менялись бы каждый кадр.
        /// Кто под ударом, остаётся живым всегда и чужого места не занимает.
        /// </summary>
        [BurstCompile]
        private struct PickJob : IJob
        {
            private const int Rings = 256;

            public int Count, Limit;
            public float Range;
            public float3 Player;
            [ReadOnly] public NativeArray<CrowdAgent> Agents;
            public NativeArray<int> PuppetOf, Near;

            public void Execute()
            {
                var rings = new NativeArray<int>(Rings, Allocator.Temp);
                for (int i = 0; i < Count; i++)
                {
                    if (Agents[i].Held != 0) continue;
                    int ring = Ring(i);
                    if (ring < Rings) rings[ring]++;
                }
                int edge = 0;
                for (int total = 0; edge < Rings && total + rings[edge] <= Limit; edge++) total += rings[edge];

                int found = 0;
                for (int i = 0; i < Count; i++)
                {
                    if (Agents[i].Held != 0) continue;
                    bool close = Ring(i) < edge;
                    if (PuppetOf[i] >= 0 && !close) PuppetOf[i] = -2;
                    else if (PuppetOf[i] < 0 && close && found < Near.Length - 1) Near[++found] = i;
                }
                Near[0] = found;
                rings.Dispose();
            }

            private int Ring(int i)
            {
                float distance = math.distance(Agents[i].Pos, Player) - (PuppetOf[i] >= 0 ? 0.8f : 0f);
                return math.max((int)(distance / Range * Rings), 0);
            }
        }

        /// <summary>Все, кто не живой, показывают готовый кадр. Кого из них видно, решает CrowdBatch.</summary>
        [BurstCompile]
        private struct FillJob : IJob
        {
            public int Count, IdleFrames, RunFrames;
            [ReadOnly] public NativeArray<EnemyCrowdBake.Birth> Births;
            [ReadOnly] public NativeArray<CrowdAgent> Agents;
            [ReadOnly] public NativeArray<int> PuppetOf;
            [WriteOnly] public NativeArray<CrowdInstance> Instances;
            [WriteOnly] public NativeArray<int> Drawn;

            public void Execute()
            {
                int next = 0;
                for (int i = 0; i < Count; i++)
                {
                    if (PuppetOf[i] >= 0) continue;
                    CrowdAgent a = Agents[i];
                    Instances[next++] = new CrowdInstance { Pos = a.ShownPos, Yaw = a.ShownYaw, Scale = a.Scale, Frame = Frame(a), Seed = a.Seed };
                }
                Drawn[0] = next;
            }

            private int Frame(in CrowdAgent a)
            {
                if (a.Birth == 0) return a.Running != 0 ? IdleFrames + At(a.ShownPhase, RunFrames) : At(a.ShownPhase, IdleFrames);
                EnemyCrowdBake.Birth birth = Births[a.Birth - 1];
                return birth.firstFrame + At(a.ShownPhase, birth.frames);
            }

            private static int At(float phase, int frames) => math.clamp((int)(phase * frames), 0, frames - 1);
        }
    }
}
