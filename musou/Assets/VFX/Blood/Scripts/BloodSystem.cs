using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Musou
{
    /// <summary>
    /// Считает и рисует всю кровь: нити, капли и карту земли. Одинаково работает в игре (его ведёт BloodFx)
    /// и в редакторе (кнопка в инспекторе эффекта). Все нити уходят одним вызовом отрисовки, все капли другим.
    /// Сам полёт считает Burst (BloodJobs.cs), здесь только то, чему нужен Unity: выбросы, лучи, пятна и отрисовка.
    /// </summary>
    public sealed class BloodSystem
    {
        private const int Bends = 20; // кусков в ленте, то же число в BloodStrand.shader
        private const int MaxGroundRays = 300, MaxWallRays = 120, MaxStains = 256;
        private const int Sectors = BloodMath.Sectors;
        private const float WallReach = 7f;

        private struct Emitter
        {
            public BloodSpray spec;
            public Vector3 at, tied;
            public Quaternion facing;
            public Transform follow;
            public float delay, hold, time, owedDrops, owedStrands, power, floor;
            public int walls; // первая из Sectors стен вокруг, −1 — рядом пусто
        }

        private struct Late
        {
            public BloodStain spec;
            public Vector3 at;
            public float left, turn, half, amount, floor;
        }

        private static readonly int StrandsId = Shader.PropertyToID("_Strands");
        private static readonly int DropsId = Shader.PropertyToID("_Drops");
        private static readonly int AirId = Shader.PropertyToID("_Air");

        private readonly BloodBook book;
        private readonly Material strandMaterial, dropMaterial;
        private readonly GraphicsBuffer strandBuffer, dropBuffer, strandIndices;
        private NativeArray<BloodStrandState> strands;
        private NativeArray<BloodDropState> drops;
        private NativeArray<BloodStrandData> strandData;
        private NativeArray<BloodDropData> dropData;
        private NativeArray<BloodSide> sides;
        private NativeArray<BloodOrder> orders;
        private NativeArray<int> counts; // 0 капель, 1 нитей, 2 лучей
        private NativeArray<EntityId> heroColliders;
        private NativeArray<RaycastCommand> rays;
        private NativeArray<RaycastHit> hits;
        private NativeList<BloodAsk> asks;
        private NativeList<BloodDab> falls; // пятна, которым в этом кадре пора лечь
        private readonly List<Emitter> emitters = new List<Emitter>(64);
        private readonly List<Late> late = new List<Late>(128); // пятна ждут своей задержки
        private JobHandle flight; // рождение и полёт этого кадра, считаются в фоне между Begin и Finish
        private bool moved;
        private float flightTime;
        private int orderCount, strandsShown, dropsShown, nextSides;
        private readonly Vector4[] probes = new Vector4[16]; // xyz где щупали, w что нашли
        private int probeCount;
        private Light sun;
        private float sunCheck;

        public BloodMap Map { get; }
        public BloodMarks Marks { get; }
        public int DropCount
        {
            get
            {
                flight.Complete();
                return counts[0];
            }
        }
        public int StrandCount
        {
            get
            {
                flight.Complete();
                return counts[1];
            }
        }
        public NativeArray<BloodStrandData> StrandsOnScreen => strandData;
        public NativeArray<BloodDropData> DropsOnScreen => dropData;
        public bool IsBusy => DropCount > 0 || StrandCount > 0 || emitters.Count > 0 || late.Count > 0;

        public BloodSystem(BloodBook book, Vector3 at, bool hidden = false)
        {
            this.book = book;
            int maxDrops = Mathf.Clamp(book.maxDrops, 64, 50000), maxStrands = Mathf.Clamp(book.maxStrands, 64, 20000);
            drops = Fixed<BloodDropState>(maxDrops);
            dropData = Fixed<BloodDropData>(maxDrops);
            strands = Fixed<BloodStrandState>(maxStrands);
            strandData = Fixed<BloodStrandData>(maxStrands);
            sides = Fixed<BloodSide>(Sectors * 64);
            orders = Fixed<BloodOrder>(256);
            counts = Fixed<int>(3);
            rays = Fixed<RaycastCommand>(MaxGroundRays + MaxWallRays + MaxStains);
            hits = Fixed<RaycastHit>(rays.Length);
            heroColliders = Heroes();
            asks = new NativeList<BloodAsk>(1024, Allocator.Persistent);
            falls = new NativeList<BloodDab>(MaxStains, Allocator.Persistent);
            strandMaterial = new Material(book.strandShader) { hideFlags = HideFlags.HideAndDontSave };
            dropMaterial = new Material(book.dropShader) { hideFlags = HideFlags.HideAndDontSave };
            strandBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, strandData.Length, Marshal.SizeOf<BloodStrandData>());
            dropBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, dropData.Length, Marshal.SizeOf<BloodDropData>());
            strandIndices = Ribbon();
            Map = new BloodMap(book, at, hidden) { Settle = Settle };
            Marks = new BloodMarks(book, hidden);
        }

        private static NativeArray<T> Fixed<T>(int length) where T : struct => new NativeArray<T>(length, Allocator.Persistent);

        private static NativeArray<EntityId> Heroes()
        {
            var ids = new List<EntityId>();
            foreach (GameObject one in GameObject.FindGameObjectsWithTag("Player"))
                foreach (Collider c in one.GetComponentsInChildren<Collider>(true)) ids.Add(c.GetEntityId());
            var made = Fixed<EntityId>(Mathf.Max(1, ids.Count));
            for (int i = 0; i < ids.Count; i++) made[i] = ids[i];
            return made;
        }

        /// <summary>Лента из общих вершин: видеокарта считает изгиб нити один раз на вершину, а не на каждый угол треугольника.</summary>
        private static GraphicsBuffer Ribbon()
        {
            var order = new int[Bends * 6];
            for (int i = 0; i < Bends; i++)
            {
                int a = i * 2, n = i * 6;
                order[n] = a;
                order[n + 1] = order[n + 3] = a + 2;
                order[n + 2] = order[n + 5] = a + 1;
                order[n + 4] = a + 3;
            }
            var made = new GraphicsBuffer(GraphicsBuffer.Target.Index, order.Length, sizeof(int));
            made.SetData(order);
            return made;
        }

        public void Dispose()
        {
            if (!drops.IsCreated) return;
            flight.Complete();
            drops.Dispose();
            dropData.Dispose();
            strands.Dispose();
            strandData.Dispose();
            sides.Dispose();
            orders.Dispose();
            counts.Dispose();
            rays.Dispose();
            hits.Dispose();
            asks.Dispose();
            falls.Dispose();
            heroColliders.Dispose();
            strandBuffer.Release();
            dropBuffer.Release();
            strandIndices.Release();
            if (Application.isPlaying)
            {
                Object.Destroy(strandMaterial);
                Object.Destroy(dropMaterial);
            }
            else
            {
                Object.DestroyImmediate(strandMaterial);
                Object.DestroyImmediate(dropMaterial);
            }
            Map.Dispose();
            Marks.Dispose();
        }

        /// <summary>Весь запас и пробный прогон без картинки: зовём на загрузке, чтобы первый удар не дёргал игру.</summary>
        /// <param name="hero">На ком пробуем следы. Они тут же стираются.</param>
        public void Prepare(Vector3 at, Transform hero)
        {
            Marks.Fill();
            if (hero != null)
            {
                Marks.Wound(hero, at + Vector3.up, at + new Vector3(0f, 1f, 1f), 0.2f, 10f, 3);
                Marks.SplashOn(hero, at + Vector3.up, 1f);
                Marks.Bloody(hero, 0.3f);
            }
            Play(book.other.wound, at + Vector3.up, Quaternion.identity);
            for (int i = 0; i < 40; i++) Tick(0.03f);
            Clear();
        }

        public void Clear()
        {
            Dry();
            Marks.Clear();
        }

        /// <summary>Пол и стены чистые, и то, что ещё летело, тоже пропало. Следы на телах остаются.</summary>
        public void Dry()
        {
            flight.Complete();
            moved = false;
            asks.Clear();
            falls.Clear();
            emitters.Clear();
            late.Clear();
            orderCount = 0;
            counts[0] = counts[1] = 0;
            Map.Clear();
            Marks.ClearWalls();
        }

        /// <param name="facing">Вперёд (+Z) летит кровь.</param>
        /// <param name="follow">За кем тянется струя: тело в полёте.</param>
        /// <param name="hold">Хитстоп: кровь вылетает и замирает вместе с телами на столько секунд.</param>
        /// <param name="power">Сколько крови, 1 как в эффекте.</param>
        public void Play(BloodEffect effect, Vector3 at, Quaternion facing, Transform follow = null, float hold = 0f, float power = 1f)
        {
            if (effect == null || book.amount <= 0f) return;
            float floor = FindFloor(at, at.y - 1.2f);
            int walls = FindWalls(at);
            foreach (BloodSpray spec in effect.sprays)
            {
                emitters.Add(new Emitter
                {
                    spec = spec, at = at, facing = facing, follow = follow, floor = floor, walls = walls,
                    tied = follow != null ? at - follow.position : Vector3.zero,
                    delay = spec.delay > 0f ? spec.delay + hold : 0f,
                    hold = spec.delay > 0f ? 0f : hold,
                    power = power * book.amount,
                });
            }

            if (book.flood <= 0f) return;
            Vector3 forward = facing * Vector3.forward;
            float yaw = Mathf.Atan2(forward.z, forward.x) * Mathf.Rad2Deg;
            foreach (BloodStain spec in effect.stains)
            for (int i = 0; i < spec.count; i++)
            {
                float along = spec.count > 1 ? i / (spec.count - 1f) : 0f;
                Vector2 off = Random.insideUnitCircle * spec.scatter;
                Vector3 place = at + (facing * (spec.offset + spec.line * along) + new Vector3(off.x, 0f, off.y)) * book.scale;
                float turn = yaw - spec.turn + Random.Range(-spec.turnScatter, spec.turnScatter);
                // Дорожки без своего направления расходятся лучами от середины.
                if (spec.kind == BloodStainKind.Trail && spec.turnScatter >= 180f && off.sqrMagnitude > 0.05f)
                    turn = Mathf.Atan2(off.y, off.x) * Mathf.Rad2Deg + Random.Range(-14f, 14f);
                late.Add(new Late
                {
                    spec = spec, at = place,
                    left = spec.delay + spec.stagger * i + (spec.delay > 0f ? hold : 0f),
                    turn = turn,
                    half = Random.Range(spec.size.x, spec.size.y) * 0.5f * book.scale,
                    amount = spec.amount * book.flood * Mathf.Min(power, 1f), floor = floor,
                });
            }
        }

        private static float FindFloor(Vector3 at, float otherwise)
        {
            return Physics.Raycast(at + Vector3.up * 0.6f, Vector3.down, out RaycastHit hit, 30f, 1, QueryTriggerInteraction.Ignore)
                && !hit.collider.CompareTag("Player") ? hit.point.y : otherwise;
        }

        /// <summary>Стены вокруг раны, по одной на сторону. Соседние раны того же кадра берут готовый ответ.</summary>
        private int FindWalls(Vector3 at)
        {
            if (book.onWalls <= 0f || book.wallMarks <= 0) return -1;
            for (int i = 0; i < probeCount; i++) if (((Vector3)probes[i] - at).sqrMagnitude < 0.8f * 0.8f) return (int)probes[i].w;
            flight.Complete(); // полёт сейчас может читать стены
            int first = nextSides * Sectors;
            bool any = false;
            for (int i = 0; i < Sectors; i++)
            {
                float angle = (i + 0.5f) / Sectors * 2f * Mathf.PI;
                var way = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                bool found = Physics.Raycast(at, way, out RaycastHit hit, WallReach, 1, QueryTriggerInteraction.Ignore)
                    && !hit.collider.CompareTag("Player") && Mathf.Abs(hit.normal.y) < 0.6f;
                sides[first + i] = new BloodSide { point = hit.point, normal = found ? hit.normal : Vector3.zero };
                any |= found;
            }
            if (any) nextSides = (nextSides + 1) % (sides.Length / Sectors);
            int walls = any ? first : -1;
            if (probeCount < probes.Length) probes[probeCount++] = new Vector4(at.x, at.y, at.z, walls);
            return walls;
        }

        /// <summary>Удар по врагу целиком: рана, порез на теле, добивание и брызги на всех, кто рядом.</summary>
        /// <param name="way">Куда сносит врага, по земле.</param>
        public void Wound(BloodMove move, Transform body, Vector3 way, bool killed, float freeze, float power)
        {
            Vector3 at = body.position + Vector3.up * move.woundHeight;
            Vector3 aim = Quaternion.AngleAxis(move.side, Vector3.up) * way;
            Quaternion facing = Quaternion.LookRotation(aim.sqrMagnitude > 0.0001f ? aim : Vector3.forward);
            Play(move.wound, at, facing, body, freeze, power);
            if (killed) Play(move.kill, at, facing, body, freeze, power);
            Marks.Wound(body, at, at - way * 2f, move.cut, move.cutTurn, killed ? 2 : 1);
        }

        /// <summary>Весь шаг сразу, для редактора. Игра зовёт Begin и Finish порознь, чтобы полёт считался, пока Unity занята анимацией.</summary>
        public void Tick(float dt)
        {
            Begin(dt);
            Finish();
        }

        private void Settle() => flight.Complete();

        /// <summary>Первая половина шага: новая кровь рождается, старая летит. Всё в фоне.</summary>
        public void Begin(float dt)
        {
            if (moved) Finish();
            flight.Complete();
            flightTime = Mathf.Min(dt, 0.05f);
            if (dt <= 0f) return;
            using (Prepared.Auto())
            {
                TickEmitters(flightTime);
                TickLate(flightTime);
                probeCount = 0;
                if (orderCount == 0 && falls.Length == 0 && counts[0] == 0 && counts[1] == 0) return;
                moved = true;
                JobHandle born = orderCount > 0 ? Births().Schedule() : default;
                orderCount = 0;
                asks.Clear();
                flight = new BloodMoveJob
                {
                    sides = sides, drops = drops, strands = strands, asks = asks, fresh = Map.Fresh, falls = falls, rays = rays, counts = counts,
                    scene = Physics.defaultPhysicsScene, maxFloor = MaxGroundRays, maxWall = MaxWallRays, dt = flightTime, flood = book.flood, seed = Seed(),
                }.Schedule(born);
                JobHandle.ScheduleBatchedJobs();
            }
        }

        /// <summary>Вторая половина: кто долетел, пятна, следы. После неё можно рисовать.</summary>
        public void Finish()
        {
            float dt = flightTime;
            flightTime = 0f;
            if (dt <= 0f)
            {
                moved = false;
                Marks.TickBodies(0f); // мир замер, а героиня нет: следы на ней едут дальше
                return;
            }
            JobHandle work;
            using (Flying.Auto()) work = Land(dt);
            try
            {
                using (Bodies.Auto()) Marks.TickBodies(dt);
            }
            finally
            {
                using (Waiting.Auto()) work.Complete(); // что бы ни случилось выше, фон надо дождаться
            }
            using (Painting.Auto())
            {
                Map.Paint(dt);
                Marks.ShowWalls();
            }
        }

        // Куда уходит время, видно в Profiler.
        private static readonly ProfilerMarker Prepared = new ProfilerMarker("Musou.Blood.Emit"), Flying = new ProfilerMarker("Musou.Blood.Fly"),
            Bodies = new ProfilerMarker("Musou.Blood.Bodies"), Waiting = new ProfilerMarker("Musou.Blood.Wait"), Painting = new ProfilerMarker("Musou.Blood.Paint"),
            Drawing = new ProfilerMarker("Musou.Blood.Draw");

        private void TickLate(float dt)
        {
            falls.Clear();
            for (int i = late.Count - 1; i >= 0; i--)
            {
                Late l = late[i];
                l.left -= dt;
                if (l.left > 0f || falls.Length >= MaxStains)
                {
                    late[i] = l;
                    continue;
                }
                falls.Add(new BloodDab
                {
                    at = l.at, floor = l.floor, turn = l.turn * Mathf.Deg2Rad, kind = (float)l.spec.kind, half = l.half, stretch = l.spec.stretch,
                    amount = l.amount, seed = Random.value, time = l.spec.grow,
                });
                late[i] = late[late.Count - 1];
                late.RemoveAt(late.Count - 1);
            }
        }

        /// <summary>Лучи для долетевших и всё, что после них.</summary>
        private JobHandle Land(float dt)
        {
            JobHandle work = default;
            if (moved)
            {
                flight.Complete();
                moved = false;
                int count = counts[2];
                if (count > 0) work = RaycastCommand.ScheduleBatch(rays.GetSubArray(0, count), hits.GetSubArray(0, count), 32);
                work = new BloodAnswerJob
                {
                    asks = asks, falls = falls, hits = hits, hero = heroColliders, drops = drops, strands = strands, fresh = Map.Fresh, wallHits = Marks.WallHits,
                    flood = book.flood, seed = Seed(),
                }.Schedule(work);
            }
            JobHandle pack = new BloodPackJob
            {
                drops = drops, strands = strands, dropData = dropData, strandData = strandData, counts = counts, dropsShown = dropsShown, strandsShown = strandsShown,
            }.Schedule(work);
            work = JobHandle.CombineDependencies(pack, Map.Lay(dt, work), Marks.GrowWalls(Seed(), work));
            JobHandle.ScheduleBatchedJobs();
            return work;
        }

        private static uint Seed() => (uint)Random.Range(1, int.MaxValue);

        private void TickEmitters(float dt)
        {
            for (int i = emitters.Count - 1; i >= 0; i--)
            {
                Emitter e = emitters[i];
                BloodSpray spec = e.spec;
                if (e.delay > 0f)
                {
                    e.delay -= dt;
                    emitters[i] = e;
                    if (e.delay > 0f) continue;
                }
                if (spec.duration <= 0f)
                {
                    Emit(e, Round(spec.drops * e.power), Round(spec.strands * e.power), 1f, dt);
                    Drop(i);
                    continue;
                }
                if (e.time >= BloodMath.HoldAt && e.hold > 0f)
                {
                    e.hold -= dt;
                    emitters[i] = e;
                    continue;
                }
                float part = e.time / spec.duration, beat = 1f;
                if (spec.pulses > 0)
                {
                    float wave = Mathf.Sin(part * spec.pulses * Mathf.PI);
                    beat = wave * wave * 2f;
                }
                float share = e.power * beat * dt / spec.duration * (1.35f - 0.7f * part);
                e.owedDrops += spec.drops * share;
                e.owedStrands += spec.strands * share;
                int newDrops = (int)e.owedDrops, newStrands = (int)e.owedStrands;
                e.owedDrops -= newDrops;
                e.owedStrands -= newStrands;
                if (e.follow != null)
                {
                    Vector3 to = e.follow.position + e.tied;
                    // Тело исчезло и вернулось в другом месте: кран закрываем.
                    if ((to - e.at).sqrMagnitude > 4f || e.follow.localScale.x < 0.01f)
                    {
                        Drop(i);
                        continue;
                    }
                    e.at = to;
                }
                float force = (1f - 0.5f * part) * (spec.pulses > 0 ? 0.55f + 0.45f * Mathf.Min(beat, 1f) : 1f);
                Emit(e, newDrops, newStrands, force, dt);
                e.time += dt;
                if (e.time >= spec.duration) Drop(i);
                else emitters[i] = e;
            }
        }

        /// <summary>Порядок струй не важен, поэтому на место убранной встаёт последняя.</summary>
        private void Drop(int i)
        {
            emitters[i] = emitters[emitters.Count - 1];
            emitters.RemoveAt(emitters.Count - 1);
        }

        private static int Round(float value) => (int)value + (Random.value < value - Mathf.Floor(value) ? 1 : 0);

        private void Emit(in Emitter e, int newDrops, int newStrands, float force, float dt)
        {
            if (newDrops <= 0 && newStrands <= 0) return;
            BloodSpray spec = e.spec;
            if (orderCount == orders.Length)
            {
                Births().Run(); // заказов больше, чем помещается: рожаем в два приёма
                orderCount = 0;
            }
            orders[orderCount++] = new BloodOrder
            {
                at = e.at, facing = e.facing, offset = spec.offset, line = spec.line, turn = spec.turn, spread = spec.spread, speed = spec.speed,
                thick = spec.thick, size = spec.size, radius = spec.radius, blade = spec.blade, span = spec.span, sweep = spec.sweep, whip = spec.whip,
                gravity = spec.gravity, drag = spec.drag, stain = spec.stain, floor = e.floor, hold = spec.duration > 0f ? 0f : e.hold,
                force = force, scale = book.scale, dt = dt, drops = newDrops, strands = newStrands, walls = e.walls,
            };
        }

        private BloodBirthJob Births() => new BloodBirthJob
        {
            orders = orders, sides = sides, drops = drops, strands = strands, counts = counts, orderCount = orderCount, seed = Seed(),
        };

        /// <param name="warm">Рисовать пустой вызов, даже если крови нет: видеокарта заранее готовит шейдеры.</param>
        public void Draw(Vector3 around, bool warm = false)
        {
            using var _ = Drawing.Auto();
            Map.Dress();
            Marks.Dress();
            Vector4 air = AirColor();
            var bounds = new Bounds(around, Vector3.one * 400f);
            // Хвост прошлого кадра обнулён: редактор без запуска игры может показать старый вызов ещё раз.
            int strandCount = StrandCount, dropCount = DropCount;
            if (warm)
            {
                strandCount = Mathf.Max(1, strandCount);
                dropCount = Mathf.Max(1, dropCount);
            }
            if (Upload(strandBuffer, strandData, strandCount, ref strandsShown))
            {
                strandMaterial.SetBuffer(StrandsId, strandBuffer);
                strandMaterial.SetVector(AirId, air);
                Graphics.RenderPrimitivesIndexed(Params(strandMaterial, bounds), MeshTopology.Triangles, strandIndices, Bends * 6, 0, strandCount);
            }
            if (Upload(dropBuffer, dropData, dropCount, ref dropsShown))
            {
                dropMaterial.SetBuffer(DropsId, dropBuffer);
                dropMaterial.SetVector(AirId, air);
                Graphics.RenderPrimitives(Params(dropMaterial, bounds), MeshTopology.Triangles, 6, dropCount);
            }
        }

        private static bool Upload<T>(GraphicsBuffer buffer, NativeArray<T> data, int count, ref int shown) where T : struct
        {
            int total = Mathf.Max(shown, count);
            if (total > 0) buffer.SetData(data, 0, 0, total);
            shown = count;
            return count > 0;
        }

        private static RenderParams Params(Material material, Bounds bounds) => new RenderParams(material)
        {
            worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
        };

        /// <summary>
        /// Кровь в воздухе плоская, без светотени, но яркость берёт от солнца сцены: иначе в полёте она одного цвета, а на земле другого.
        /// Без солнца цвет идёт на экран как есть.
        /// </summary>
        private Vector4 AirColor()
        {
            if (sun == null && (sunCheck -= 1f) <= 0f)
            {
                sunCheck = 120f;
                sun = RenderSettings.sun;
                if (sun == null)
                {
                    foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                    {
                        if (light.type == LightType.Directional && (sun == null || light.intensity > sun.intensity)) sun = light;
                    }
                }
            }
            Color c = book.color.linear;
            float power = book.airBrightness;
            bool lit = sun != null && sun.isActiveAndEnabled;
            // Как ровный пол под этим солнцем: люксы × косинус / π, плюс треть от неба.
            if (lit) power *= sun.intensity * (Mathf.Clamp01(-sun.transform.forward.y) + 0.3f) / Mathf.PI;
            return new Vector4(c.r * power, c.g * power, c.b * power, lit ? 1f : 0f);
        }
    }
}
