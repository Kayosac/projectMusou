using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Musou
{
    /// <summary>
    /// Следы крови на стенах, телах и клинке. Каждый след — маленький проектор HDRP, который едет за костью.
    /// Сама модель ничего о крови не знает: новой нужен только материал с включённым Receive Decals (Musou/HD Lit принимает их всегда).
    /// Проекторы берутся из запаса и ходят по кругу, поэтому их число не растёт.
    /// </summary>
    public sealed class BloodMarks
    {
        // Виды следа, их же читает BloodMark.shader. У пореза дробь хранит угол.
        private const float OnWall = 0f, Splash = 1f, Cut = 2f, OnBlade = 4f;
        private const float Room = 3.5f;       // коробка на теле во столько раз больше полуразмера пятна, то же число в BloodMark.shader

        private sealed class Mark
        {
            public Transform place;
            public DecalProjector projector;
            public Transform bone;
            public Vector3 local; // от кости, уже в метрах
            public Quaternion turn;
            public Body body;
            public float kind, seed, run, half, since, sent; // since — время появления: сколько стекло, по нему считает сам шейдер
            public bool used;
            public Vector3 boneAt;
            public Quaternion boneTurn;
        }

        private sealed class Body
        {
            public BloodSkin skin;
            public readonly List<Mark> marks = new List<Mark>(6);
            public Mark blade;
            public float onBlade;
            public Vector3 last;
            public bool isHero;
        }

        private readonly BloodBook book;
        private readonly Material material;
        private readonly Transform host;
        private readonly bool hidden;
        private readonly Mark[] walls, skins;
        private readonly Dictionary<Transform, Body> bodies = new Dictionary<Transform, Body>();
        private readonly List<Transform> gone = new List<Transform>();
        private readonly List<Mark> left = new List<Mark>(); // следы на трупах: лежат там же, где труп
        private int nextSkin, sweep;
        private float clock; // часы крови, стоят вместе с миром
        // Следы на стенах считает BloodWallJob, проектор с тем же номером лежит в walls.
        private NativeArray<BloodWallSpot> spots;
        private NativeArray<int> wallState;
        private NativeList<BloodWallHit> wallHits;
        private NativeList<int> changed;

        internal NativeList<BloodWallHit> WallHits => wallHits;
        public int WallCount => wallState[1];
        public int BodyCount { get; private set; }

        public BloodMarks(BloodBook book, bool hidden)
        {
            this.book = book;
            this.hidden = hidden;
            // Без инстансинга HDRP не рисует наклейки, а роняет весь кадр в чёрный.
            material = new Material(book.markShader) { hideFlags = HideFlags.HideAndDontSave, enableInstancing = true };
            host = new GameObject("Следы крови") { hideFlags = Flags }.transform;
            walls = new Mark[Mathf.Clamp(book.wallMarks, 0, 400)];
            skins = new Mark[Mathf.Clamp(book.bodyMarks, 0, 400)];
            spots = new NativeArray<BloodWallSpot>(walls.Length, Allocator.Persistent);
            wallState = new NativeArray<int>(3, Allocator.Persistent);
            wallHits = new NativeList<BloodWallHit>(256, Allocator.Persistent);
            changed = new NativeList<int>(256, Allocator.Persistent);
        }

        /// <summary>Создать весь запас заранее, на загрузке, чтобы первый удар не дёргал игру.</summary>
        public void Fill()
        {
            for (int i = 0; i < walls.Length; i++) walls[i] ??= Make();
            for (int i = 0; i < skins.Length; i++) skins[i] ??= Make();
        }

        /// <summary>Один невидимый след на пару кадров: видеокарта заранее готовит шейдер. Второй вызов его убирает.</summary>
        public void Warm(Vector3 at, bool on)
        {
            if (skins.Length == 0) return;
            Mark m = skins[skins.Length - 1] ??= Make();
            if (m.used) return;
            m.place.position = at;
            m.projector.size = Vector3.one * 0.001f;
            m.projector.enabled = on;
        }

        private HideFlags Flags => BloodMap.Flags(hidden);

        public void Dispose()
        {
            spots.Dispose();
            wallState.Dispose();
            wallHits.Dispose();
            changed.Dispose();
            if (Application.isPlaying)
            {
                Object.Destroy(material);
                if (host != null) Object.Destroy(host.gameObject);
            }
            else
            {
                Object.DestroyImmediate(material);
                if (host != null) Object.DestroyImmediate(host.gameObject);
            }
        }

        public void Clear()
        {
            ClearWalls();
            foreach (Body b in bodies.Values) Wash(b);
            bodies.Clear();
            foreach (Mark m in left) Free(m);
            left.Clear();
        }

        /// <summary>Живое тело вернулось в запас, а на его месте остался труп: следы остаются на трупе.</summary>
        public void Leave(Transform from, Transform corpse)
        {
            if (!bodies.TryGetValue(from, out Body b)) return;
            foreach (Mark m in b.marks)
            {
                m.body = null;
                m.bone = corpse;
                left.Add(m);
            }
            b.marks.Clear();
        }

        /// <summary>Труп тает, и следы на нём бледнеют вместе с ним. seen 0 — следов больше нет.</summary>
        public void Fade(Transform corpse, float seen)
        {
            for (int i = left.Count - 1; i >= 0; i--)
            {
                if (left[i].bone != corpse) continue;
                if (seen > 0f)
                {
                    left[i].projector.fadeFactor = seen;
                    continue;
                }
                Free(left[i]);
                left.RemoveAt(i);
            }
        }

        /// <summary>Только со стен: уровень под ними сменился, а героиня остаётся в крови.</summary>
        public void ClearWalls()
        {
            foreach (Mark m in walls) Free(m);
            for (int i = 0; i < spots.Length; i++) spots[i] = default;
            wallHits.Clear();
            wallState[1] = 0;
        }

        // ───────── Тела ─────────

        /// <summary>Чья кровь не считается по общему лимиту и на чьём клинке она остаётся.</summary>
        public void SetHero(Transform hero)
        {
            Body b = Of(hero);
            if (b != null) b.isHero = true;
        }

        /// <summary>Заранее разобрать скелет, пока драка не началась. Второй раз ничего не стоит.</summary>
        /// <returns>Истина, если тело новое.</returns>
        public bool Meet(Transform root)
        {
            if (book.onBodies <= 0f || bodies.ContainsKey(root)) return false;
            Of(root);
            return true;
        }

        private Body Of(Transform root)
        {
            if (root == null) return null;
            if (bodies.TryGetValue(root, out Body b) && !b.skin.IsStale) return b;
            bool wasHero = b != null && b.isHero;
            if (b != null) Wash(b);
            b = new Body { skin = new BloodSkin(root), last = root.position, isHero = wasHero };
            bodies[root] = b;
            return b;
        }

        /// <summary>Порез от клинка: щель на том месте, куда пришёл удар, и брызги вокруг неё.</summary>
        /// <param name="from">Откуда бьют: след ложится на эту сторону тела.</param>
        /// <param name="length">Длина пореза в долях роста. 0 — пореза нет, только брызги.</param>
        /// <param name="roll">Наклон пореза, градусы. 0 поперёк тела, 90 сверху вниз.</param>
        public void Wound(Transform root, Vector3 at, Vector3 from, float length, float roll, int splashes)
        {
            Body b = Of(root);
            if (b == null || book.onBodies <= 0f || skins.Length == 0 || b.skin.Hint != null && !b.skin.Hint.stains) return;
            float tall = b.skin.Height * b.skin.Size;
            if (length > 0f && b.skin.Nearest(at, out BloodSkin.Part part, out Vector3 place))
                Stick(b, part, place, from - place, Cut + Mathf.Repeat(roll / 180f, 0.999f), length * tall * 0.5f, 0.10f * tall);
            for (int i = 0; i < Round(splashes * book.onBodies); i++) Splatter(b, from);
        }

        /// <summary>Брызнуло на того, кто рядом. Кому сколько достанется, решает расстояние.</summary>
        public void SplashOn(Transform root, Vector3 from, float chance)
        {
            if (root == null || Random.value > chance * book.onBodies) return;
            Body b = Of(root);
            if (b == null || skins.Length == 0 || b.skin.Hint != null && !b.skin.Hint.stains) return;
            Splatter(b, from);
        }

        private void Splatter(Body b, Vector3 from)
        {
            if (!b.skin.Any(out BloodSkin.Part part, out Vector3 place)) return;
            float big = Random.value;
            Vector3 way = from - place + Random.insideUnitSphere * ((from - place).magnitude * 0.6f);
            Stick(b, part, place, way, Splash, b.skin.Height * b.skin.Size * Mathf.Lerp(0.030f, 0.085f, big * big), b.skin.Height * Random.Range(0.02f, 0.09f));
        }

        private void Stick(Body b, BloodSkin.Part part, Vector3 place, Vector3 way, float kind, float half, float run)
        {
            // Вдоль кости кровь прилететь не может: берём направление поперёк неё.
            Vector3 along = part.to != null ? part.to.position - part.from.position : Vector3.zero;
            if (along.sqrMagnitude > 0.00001f) way -= Vector3.Project(way, along) * 0.85f;
            if (way.sqrMagnitude < 0.0001f) way = Vector3.forward;
            way.Normalize();
            // У куска без скелета метим в разные места, а не всегда в середину.
            if (part.reach > 0f && kind < Cut) place += Vector3.ProjectOnPlane(Random.insideUnitSphere, way) * (part.reach * 0.55f);

            int limit = b.isHero ? book.heroMarks : book.marksPerBody;
            if (b.skin.Hint != null && b.skin.Hint.limit > 0) limit = b.skin.Hint.limit;
            Mark m;
            if (b.marks.Count >= Mathf.Max(1, limit))
            {
                m = b.marks[0];
                b.marks.RemoveAt(0);
            }
            else m = Take(skins, ref nextSkin);
            if (m == null) return;

            // Коробка идёт от кости наружу. Где там поверхность, знать не нужно: пятно ляжет на то, что внутри, хоть на пышную юбку.
            float deep = Mathf.Max(b.skin.Height * b.skin.Size * 0.20f, part.reach * 1.25f);
            Vector3 centre = place + way * (deep * 0.42f);
            Vector3 up = Mathf.Abs(way.y) > 0.95f ? Vector3.forward : Vector3.up;
            Quaternion turn = Quaternion.LookRotation(-way, up);
            // Выключенный проектор принимает числа даром, а включённый на каждое пересобирает данные HDRP.
            m.projector.enabled = false;
            m.body = b;
            m.bone = part.from;
            Quaternion back = Quaternion.Inverse(part.from.rotation);
            m.local = back * (centre - part.from.position);
            m.turn = back * turn;
            m.boneAt = Vector3.positiveInfinity;
            // Вокруг пятна запас под мелкие капли, вниз — под потёки. Лишнего не берём: за каждый пиксель коробки платит видеокарта.
            m.projector.size = new Vector3(half * Room, Mathf.Max(half * Room, 2f * (half * (kind < Cut ? 0.42f : 0.95f) + run)), deep);
            Start(m, kind, run, half);
            m.place.SetPositionAndRotation(centre, turn);
            if (b.marks.Count == 0) b.last = b.skin.Root.position;
            b.marks.Add(m);
        }

        /// <summary>Удар попал: клинок в крови. Сам обсыхает за bladeSeconds.</summary>
        public void Bloody(Transform root, float amount)
        {
            Body b = Of(root);
            if (b == null || b.skin.Blade == null || book.onBodies <= 0f) return;
            b.onBlade = Mathf.Min(1f, b.onBlade + amount);
            if (b.blade != null) return;
            if (!Measure(b.skin.Blade, out Bounds box)) return;
            Mark m = Make();
            // Самая длинная сторона — лезвие, самая тонкая — куда светим. Рукоять оставляем чистой.
            Vector3 size = box.size;
            int longest = size.x > size.y && size.x > size.z ? 0 : size.y > size.z ? 1 : 2;
            int thinnest = size.x < size.y && size.x < size.z ? 0 : size.y < size.z ? 1 : 2;
            if (thinnest == longest) thinnest = (longest + 1) % 3;
            float low = box.min[longest], high = box.max[longest];
            bool tipHigh = Mathf.Abs(high) >= Mathf.Abs(low);
            float grip = Mathf.Lerp(low, high, tipHigh ? 0.28f : 0.72f);
            if (tipHigh) low = grip;
            else high = grip;
            Vector3 centre = box.center, right = Vector3.zero, face = Vector3.zero;
            centre[longest] = (low + high) * 0.5f;
            right[longest] = tipHigh ? 1f : -1f;
            face[thinnest] = 1f;
            m.bone = b.skin.Blade;
            m.local = Vector3.Scale(centre, b.skin.Blade.lossyScale);
            m.boneAt = Vector3.positiveInfinity;
            m.turn = Quaternion.LookRotation(face, Vector3.Cross(face, right));
            float grow = b.skin.Blade.lossyScale.x;
            m.projector.size = new Vector3((high - low) * grow, (size[3 - longest - thinnest] + 0.02f) * grow, (size[thinnest] + 0.02f) * grow);
            m.body = b;
            b.blade = m;
            Start(m, OnBlade, 0f, 0f);
        }

        /// <summary>Размер клинка в его собственных координатах. Меряем меши, поэтому модель может быть любой.</summary>
        private static bool Measure(Transform blade, out Bounds box)
        {
            box = default;
            bool any = false;
            foreach (MeshRenderer part in blade.GetComponentsInChildren<MeshRenderer>())
            {
                Bounds b = part.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    corner = blade.InverseTransformPoint(part.transform.TransformPoint(corner));
                    if (!any) box = new Bounds(corner, Vector3.zero);
                    any = true;
                    box.Encapsulate(corner);
                }
            }
            return any;
        }

        /// <summary>Отмыть одно тело: вернулась на базу, стряхнула кровь, враг пошёл по второму кругу.</summary>
        public void Wash(Transform root)
        {
            if (root != null && bodies.TryGetValue(root, out Body b)) Wash(b);
        }

        private void Wash(Body b)
        {
            foreach (Mark m in b.marks) Free(m);
            b.marks.Clear();
            b.onBlade = 0f;
            if (b.blade != null) Remove(b.blade);
            b.blade = null;
        }

        // ───────── Стены ─────────

        internal JobHandle GrowWalls(uint seed, JobHandle after)
        {
            if (spots.Length == 0 || book.onWalls <= 0f) return after;
            return new BloodWallJob { hits = wallHits, spots = spots, changed = changed, state = wallState, scale = book.onWalls, clock = clock, seed = seed }.Schedule(after);
        }

        /// <summary>Обновляет проекторы тех следов на стенах, которые заметно изменились.</summary>
        public void ShowWalls()
        {
            if (spots.Length == 0 || book.onWalls <= 0f)
            {
                wallHits.Clear();
                return;
            }
            for (int i = 0; i < changed.Length; i++)
            {
                int index = changed[i];
                BloodWallSpot s = spots[index];
                Mark m = walls[index] ??= Make();
                if (s.born != 0)
                {
                    m.projector.enabled = false; // выключенный принимает числа даром
                    m.seed = Random.value;
                    m.projector.fadeFactor = 1f;
                    m.projector.uvScale = new Vector2(OnWall, m.seed);
                }
                if (s.born != 0 || s.grown != 0)
                {
                    Vector3 flat = s.normal, up = Vector3.ProjectOnPlane(Vector3.up, flat).normalized;
                    m.projector.size = new Vector3(s.half * 2f, s.half * 2f + s.run, 0.34f);
                    m.place.SetPositionAndRotation((Vector3)s.at - up * (s.run * 0.5f), Quaternion.LookRotation(-flat, up));
                }
                m.projector.uvBias = new Vector2(s.since, s.run);
                m.used = true;
                if (s.born != 0) m.projector.enabled = true;
                s.born = s.grown = 0;
                spots[index] = s;
            }
            changed.Clear();
        }

        // ───────── Общее ─────────

        private Mark Take(Mark[] pool, ref int next)
        {
            if (pool.Length == 0) return null;
            // Сначала свободные, если таких нет — самый старый по кругу.
            for (int i = 0; i < pool.Length; i++)
            {
                int slot = (next + i) % pool.Length;
                if (pool[slot] != null && pool[slot].used) continue;
                next = (slot + 1) % pool.Length;
                return pool[slot] ?? (pool[slot] = Make());
            }
            for (int i = 0; i < pool.Length; i++)
            {
                Mark m = pool[next];
                next = (next + 1) % pool.Length;
                if (m.body != null && m.body.isHero) continue; // героиню чужая кровь не отмывает
                if (m.body != null) m.body.marks.Remove(m);
                else left.Remove(m);
                Free(m);
                return m;
            }
            return null;
        }

        private Mark Make()
        {
            var made = new GameObject("След") { hideFlags = Flags };
            made.transform.SetParent(host, false);
            var projector = made.AddComponent<DecalProjector>();
            projector.enabled = false;
            projector.material = material;
            projector.pivot = Vector3.zero;
            projector.drawDistance = 60f;
            projector.fadeScale = 0.9f;
            return new Mark { place = made.transform, projector = projector };
        }

        private void Start(Mark m, float kind, float run, float half)
        {
            m.kind = kind;
            m.run = run;
            m.half = half;
            m.seed = Random.value;
            m.since = clock;
            m.used = true;
            m.projector.fadeFactor = 1f;
            m.projector.uvScale = new Vector2(m.kind, m.seed);
            m.sent = kind >= OnBlade ? m.body.onBlade : clock;
            m.projector.uvBias = new Vector2(m.sent, run);
            m.projector.enabled = true;
        }

        private static void Free(Mark m)
        {
            if (m == null || !m.used) return;
            m.used = false;
            m.body = null;
            m.bone = null;
            if (m.projector != null) m.projector.enabled = false;
        }

        private static void Remove(Mark m)
        {
            if (m.place == null) return;
            if (Application.isPlaying) Object.Destroy(m.place.gameObject);
            else Object.DestroyImmediate(m.place.gameObject);
        }

        /// <summary>Следы едут за костями, клинок сохнет.</summary>
        public void TickBodies(float dt)
        {
            clock += dt;
            BodyCount = 0;
            gone.Clear();
            bool sweeping = ++sweep % 64 == 0; // исчезнувших без крови ищем изредка
            foreach (KeyValuePair<Transform, Body> pair in bodies)
            {
                Body b = pair.Value;
                bool clean = b.marks.Count == 0 && b.blade == null;
                if (clean && !sweeping) continue; // чистый: следить не за чем
                if (pair.Key == null)
                {
                    Wash(b);
                    gone.Add(pair.Key);
                    continue;
                }
                if (clean) continue;
                // Тело спрятали в запас или оно возникло в другом месте: это уже другой враг, он чистый.
                Vector3 now = pair.Key.position;
                bool jumped = !b.isHero && (now - b.last).sqrMagnitude > 9f;
                b.last = now;
                if (b.skin.IsStale || jumped || !b.skin.IsShown)
                {
                    if (b.marks.Count > 0 || b.blade != null) Wash(b);
                    if (b.skin.IsStale && !b.isHero) gone.Add(pair.Key);
                    continue;
                }
                for (int i = b.marks.Count - 1; i >= 0; i--)
                {
                    Mark m = b.marks[i];
                    float age = clock - m.since;
                    if (m.bone == null || book.bodyDry > 0f && age > book.bodyDry)
                    {
                        b.marks.RemoveAt(i);
                        Free(m);
                        continue;
                    }
                    if (book.bodyDry > 0f && age > book.bodyDry * 0.85f) m.projector.fadeFactor = Mathf.Clamp01((book.bodyDry - age) / (book.bodyDry * 0.15f));
                    Ride(m);
                    BodyCount++;
                }
                if (b.blade == null) continue;
                if (b.blade.bone == null)
                {
                    Remove(b.blade);
                    b.blade = null;
                    continue;
                }
                b.onBlade = Mathf.Max(0f, b.onBlade - dt / Mathf.Max(0.5f, book.bladeSeconds));
                bool wet = b.onBlade > 0.02f;
                if (b.blade.projector.enabled != wet) b.blade.projector.enabled = wet;
                if (!wet) continue;
                // Каждая запись в проектор заставляет HDRP пересобрать его данные, поэтому шлём только заметную глазу разницу.
                if (Mathf.Abs(b.onBlade - b.blade.sent) > 0.02f)
                {
                    b.blade.sent = b.onBlade;
                    b.blade.projector.uvBias = new Vector2(b.onBlade, 0f);
                }
                Ride(b.blade);
            }
            foreach (Transform t in gone) bodies.Remove(t);
            for (int i = left.Count - 1; i >= 0; i--)
            {
                float age = clock - left[i].since;
                if (book.bodyDry <= 0f || age <= book.bodyDry * 0.85f) continue;
                if (age <= book.bodyDry) left[i].projector.fadeFactor = Mathf.Clamp01((book.bodyDry - age) / (book.bodyDry * 0.15f));
                else
                {
                    Free(left[i]);
                    left.RemoveAt(i);
                }
            }
        }

        /// <summary>След едет за костью. Лежачие и замершие стоят даром: пока кость на месте, ничего не пишем.</summary>
        private static void Ride(Mark m)
        {
            m.bone.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
            if ((at - m.boneAt).sqrMagnitude < 0.00000025f && Mathf.Abs(Quaternion.Dot(turn, m.boneTurn)) > 0.9999995f) return;
            m.boneAt = at;
            m.boneTurn = turn;
            m.place.SetPositionAndRotation(at + turn * m.local, turn * m.turn);
        }

        private static int Round(float value) => (int)value + (Random.value < value - Mathf.Floor(value) ? 1 : 0);

        /// <summary>Цвет общий с остальной кровью.</summary>
        public void Dress()
        {
            Color c = book.color.linear;
            material.SetVector("_Color", new Vector4(c.r, c.g, c.b, book.wet));
            material.SetFloat("_Clock", clock);
        }
    }
}
