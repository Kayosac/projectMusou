using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Житель базы: голографический чибик, часть своего модуля. Модуль включён — гуляет по плате и занимается своим, вырубило — садится и спит,
    /// вытащили — пугается, рвётся и исчезает, вставили обратно — собирается снизу вверх. Двигает части модели сам, по имени: Body, Head, ArmL, LegL и так далее.
    /// Ходит только по прямоугольникам платы (BaseBook.Board.walks). Время настоящее: водит его BaseScreen.
    /// </summary>
    public sealed class BaseResident
    {
        public enum Mood { Away, Coming, Awake, Working, Asleep, Leaving }

        private const float Pace = 0.5f, Beat = 1.9f, Turn = 420f, Come = 0.8f, Leave = 1.15f, Tall = 1.05f, Size = 1.3f, Back = 24f; // откинут назад, к камере: иначе сверху видна одна шляпа
        private static readonly int TintId = Shader.PropertyToID("_Tint"), PowerId = Shader.PropertyToID("_Power"), GlitchId = Shader.PropertyToID("_Glitch"), FromId = Shader.PropertyToID("_From"), ToId = Shader.PropertyToID("_To"),
            FootId = Shader.PropertyToID("_Foot"), TallId = Shader.PropertyToID("_Tall"), ClockId = Shader.PropertyToID("_Clock");

        private readonly BaseStage stage;
        private readonly BaseBook.Module row;
        private readonly Transform root;
        private readonly Dictionary<string, (Transform part, Vector3 at, Quaternion turn)> parts = new Dictionary<string, (Transform, Vector3, Quaternion)>();
        private readonly List<Material> paints = new List<Material>();
        private readonly Light lamp;
        private readonly TextMeshPro snore, tell;
        private readonly List<Vector2> way = new List<Vector2>();
        private readonly Transform glass;
        private readonly Material shade;
        private static readonly List<BaseResident> all = new List<BaseResident>();
        private Rect[] walks;
        private Vector2 at;
        private float yaw, clock, since, wait, step, acts, blink = 2f, power, slump, struck;
        private bool walking, toils;
        private string said;
        private float told;

        public Mood State { get; private set; } = Mood.Away;
        /// <summary>Где стоит, в координатах сцены.</summary>
        public Vector3 Place => root.localPosition + (root.parent != null ? root.parent.localPosition : Vector3.zero);

        public BaseResident(BaseStage stage, BaseBook.Module row)
        {
            this.stage = stage;
            this.row = row;
            // Своя пустышка сверху: у корня модели собственный поворот, его терять нельзя.
            root = new GameObject(row.title + ", житель").transform;
            root.SetParent(stage.Root, false);
            Transform model = stage.Put(row.resident, root, Vector3.zero);
            // В файле части лежат плоским списком, скелет собираем тут.
            foreach ((string part, string holder) in new[] { ("Tool", "ArmR"), ("EyesOpen", "Head"), ("EyesShut", "Head"), ("Tail", "Head"), ("Head", "Body"), ("ArmL", "Body"), ("ArmR", "Body") })
            {
                Transform own = model.Find(part), up = model.Find(holder);
                if (own != null && up != null) own.SetParent(up, true);
            }
            foreach (Transform part in model.GetComponentsInChildren<Transform>(true)) if (part != model) parts[part.name] = (part, part.localPosition, part.localRotation);
            foreach (Renderer look in root.GetComponentsInChildren<Renderer>(true)) paints.AddRange(look.materials);
            foreach (Material paint in paints) paint.SetColor(TintId, row.tint);
            lamp = stage.Lamp(root, new Vector3(0f, 0.75f, -0.25f), row.tint, 2.2f);
            snore = stage.Words("z", stage.Root, Vector3.zero, Vector2.one * 0.5f, 0.24f, Color.Lerp(row.tint, Color.white, 0.4f), TextAlignmentOptions.Center, true);
            tell = stage.Words("", stage.Root, Vector3.zero, new Vector2(4f, 1f), 0.3f, Color.Lerp(row.tint, Color.white, 0.55f), TextAlignmentOptions.Bottom, true);
            tell.lineSpacing = -22f;
            // Тёмное стекло под словами: плата пёстрая, без него не прочесть.
            GameObject pane = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(pane.GetComponent<Collider>());
            pane.name = "Стекло";
            pane.layer = tell.gameObject.layer;
            pane.transform.SetParent(tell.transform, false);
            glass = pane.transform;
            shade = new Material(paints[0].shader) { hideFlags = HideFlags.HideAndDontSave };
            shade.SetColor(TintId, row.tint);
            shade.SetFloat("_Tone", 0.05f);
            shade.SetFloat(FromId, -99999f); // без среза: база стоит глубоко внизу
            shade.SetFloat(ToId, 99999f);
            pane.GetComponent<MeshRenderer>().sharedMaterial = shade;
            all.Add(this);
            Hide();
        }

        /// <summary>Что написано у него над головой. Пусто — ничего.</summary>
        public string Says { get; set; }
        /// <summary>Коробка вокруг него, в сцене: по нему можно щёлкнуть.</summary>
        public Bounds Body => new Bounds(Place + new Vector3(0f, 0.68f, 0.2f), new Vector3(0.9f, 1.3f, 0.7f));
        public bool IsHere => State == Mood.Awake || State == Mood.Working || State == Mood.Asleep;

        public void Dispose()
        {
            all.Remove(this);
            Object.Destroy(shade);
            foreach (Material paint in paints) Object.Destroy(paint);
            if (root != null) Object.Destroy(root.gameObject);
            if (snore != null) Object.Destroy(snore.gameObject);
            if (tell != null) Object.Destroy(tell.gameObject);
        }

        private void Hide()
        {
            State = Mood.Away;
            root.gameObject.SetActive(false);
            snore.gameObject.SetActive(false);
            tell.gameObject.SetActive(false);
            told = 0f;
        }

        private void Enter(Mood next)
        {
            State = next;
            since = 0f;
            way.Clear();
            acts = 0f;
        }

        /// <param name="board">Плата, где стоит его модуль. Пусто — модуль вытащен.</param>
        /// <param name="near">Откуда он выходит: место модуля на плате.</param>
        /// <param name="job">Где стоит модуль, над которым он работает, от середины его платы. Пусто — свободен.</param>
        /// <param name="mouse">Куда показывает мышь, в сцене: провожает её взглядом.</param>
        public void Tick(Transform board, Rect[] where, Vector2 near, bool on, Vector2? job, Vector3 mouse, float dt)
        {
            clock += dt;
            since += dt;
            bool here = board != null && where != null && where.Length > 0;
            if (State == Mood.Away)
            {
                if (!here) return;
                walks = where;
                root.SetParent(board, false);
                at = Nearest(near);
                yaw = 0f;
                power = 0f;
                root.gameObject.SetActive(true);
                Enter(Mood.Coming);
            }
            else if (!here && State != Mood.Leaving) Enter(Mood.Leaving);
            else if (here && State != Mood.Leaving && root.parent != board) Enter(Mood.Leaving); // переставили на другую плату: там появится заново
            if (State == Mood.Leaving && since > Leave)
            {
                Hide();
                return;
            }
            if (State == Mood.Coming && since > Come) Enter(on ? Mood.Awake : Mood.Asleep);
            if ((State == Mood.Awake || State == Mood.Working) && !on) Enter(Mood.Asleep);
            if (State == Mood.Asleep && on) Enter(Mood.Awake);

            if (State == Mood.Awake && job.HasValue) Enter(Mood.Working);
            if (State == Mood.Working && !job.HasValue) Enter(Mood.Awake);

            walking = toils = false;
            if (State == Mood.Awake) Live(dt);
            if (State == Mood.Working) Toil(job.Value, dt);
            Pose(mouse, dt);
            Paint(dt);
            Tell(dt);
        }

        // ───────── Чем занят ─────────

        private void Live(float dt)
        {
            if (acts > 0f)
            {
                acts -= dt;
                return;
            }
            if (Walk(dt)) return;
            yaw = Mathf.MoveTowardsAngle(yaw, 0f, Turn * 0.35f * dt); // постоял — повернулся к нам
            wait -= dt;
            if (wait > 0f) return;
            if (row.habit != BaseBook.Habit.None && Random.value < 0.4f)
            {
                acts = 2.6f;
                wait = 0.8f;
            }
            else
            {
                Rect area = walks[Random.Range(0, walks.Length)];
                Route(new Vector2(Random.Range(area.xMin, area.xMax), Random.Range(area.yMin, area.yMax)));
            }
        }

        /// <summary>Работает: подошёл к модулю, насколько пускает плата, и стучит по нему, пока не закончит.</summary>
        private void Toil(Vector2 job, float dt)
        {
            Vector2 stand = Nearest(job);
            if (way.Count == 0 && (stand - at).magnitude > 0.03f) Route(stand);
            if (Walk(dt)) return;
            Vector2 off = job - at;
            yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(-off.x, -off.y) * Mathf.Rad2Deg, Turn * dt);
            toils = true;
            float beat = Mathf.Repeat(clock * Beat, 1f);
            if (beat < struck && parts.TryGetValue("Tool", out (Transform part, Vector3 at, Quaternion turn) tool)) stage.Sparks(stage.Root.InverseTransformPoint(tool.part.position), 7);
            struck = beat;
        }

        /// <summary>Идёт по проложенному пути. false — уже пришёл.</summary>
        private bool Walk(float dt)
        {
            if (way.Count == 0) return false;
            Vector2 off = way[0] - at;
            float far = off.magnitude, pass = Pace * dt;
            if (far <= pass)
            {
                at = way[0];
                way.RemoveAt(0);
                if (way.Count == 0) wait = Crowded ? 0f : Random.Range(0.6f, 2.2f); // встал бы прямо в другом: идёт дальше
                return true;
            }
            at += off / far * pass;
            yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(-off.x, -off.y) * Mathf.Rad2Deg, Turn * dt);
            walking = true;
            step += dt;
            return true;
        }

        private bool Crowded => all.Exists(r => r != this && r.IsHere && new Vector2(r.Place.x - Place.x, r.Place.z - Place.z).magnitude < 0.9f);

        /// <summary>Путь по перекрывающимся прямоугольникам до точки внутри них.</summary>
        private void Route(Vector2 goal)
        {
            int from = Holds(at), to = Holds(goal);
            var came = new int[walks.Length];
            for (int i = 0; i < came.Length; i++) came[i] = -1;
            came[from] = from;
            var next = new Queue<int>();
            next.Enqueue(from);
            while (next.Count > 0 && came[to] < 0)
            {
                int here = next.Dequeue();
                for (int i = 0; i < walks.Length; i++)
                    if (came[i] < 0 && walks[i].Overlaps(walks[here]))
                    {
                        came[i] = here;
                        next.Enqueue(i);
                    }
            }
            if (came[to] < 0) return;
            way.Add(goal);
            for (int i = to; i != from; i = came[i])
            {
                Rect a = walks[i], b = walks[came[i]];
                way.Insert(0, new Vector2((Mathf.Max(a.xMin, b.xMin) + Mathf.Min(a.xMax, b.xMax)) * 0.5f, (Mathf.Max(a.yMin, b.yMin) + Mathf.Min(a.yMax, b.yMax)) * 0.5f));
            }
        }

        private int Holds(Vector2 place)
        {
            int best = 0;
            float closest = float.MaxValue;
            for (int i = 0; i < walks.Length; i++)
            {
                float far = (Into(walks[i], place) - place).sqrMagnitude;
                if (far < closest) (best, closest) = (i, far);
            }
            return best;
        }

        private static Vector2 Into(Rect area, Vector2 place) => new Vector2(Mathf.Clamp(place.x, area.xMin, area.xMax), Mathf.Clamp(place.y, area.yMin, area.yMax));
        private Vector2 Nearest(Vector2 place) => Into(walks[Holds(place)], place);

        // ───────── Поза ─────────

        private void Bend(string name, Vector3 euler, Vector3 shift = default)
        {
            if (!parts.TryGetValue(name, out (Transform part, Vector3 at, Quaternion turn) rest)) return;
            rest.part.localRotation = Quaternion.Euler(euler) * rest.turn;
            rest.part.localPosition = rest.at + shift;
        }

        private void Show(string name, bool on)
        {
            if (parts.TryGetValue(name, out (Transform part, Vector3 at, Quaternion turn) rest) && rest.part.gameObject.activeSelf != on) rest.part.gameObject.SetActive(on);
        }

        /// <summary>Наклон вперёд для частей с плюсом: лицом он к −z.</summary>
        private void Pose(Vector3 mouse, float dt)
        {
            slump = Mathf.MoveTowards(slump, State == Mood.Asleep ? 1f : 0f, dt / 0.5f);
            float down = slump * slump * (3f - 2f * slump), swing = walking ? Mathf.Sin(step * 11f) : 0f, breath = Mathf.Sin(clock * (State == Mood.Asleep ? 1.6f : 2.6f));
            float lift = 0f, armL = swing * 38f, armR = -swing * 38f, armOut = 0f, lean = walking ? -5f : 0f, nod = breath * 1.5f, look = 0f, roll = 0f, wide = 1f, high = 1f;

            if (State == Mood.Awake || State == Mood.Working)
            {
                // Провожает мышь взглядом, если она рядом.
                Vector3 off = mouse - Place;
                off.y = 0f;
                if (!walking && !toils && acts <= 0f && off.magnitude < 3f && off.magnitude > 0.2f) look = Mathf.Clamp(Mathf.DeltaAngle(yaw, Mathf.Atan2(-off.x, -off.z) * Mathf.Rad2Deg), -55f, 55f);
                if (acts > 0f || toils)
                {
                    float share = toils ? 1f : Mathf.Clamp01(Mathf.Min((2.6f - acts) / 0.3f, acts / 0.3f));
                    if (row.habit == BaseBook.Habit.Hammer)
                    {
                        // Стучит ключом: замах медленный, удар резкий.
                        float beat = Mathf.Repeat(clock * Beat, 1f), hit = beat < 0.7f ? beat / 0.7f : 1f - (beat - 0.7f) / 0.3f;
                        armR = Mathf.Lerp(armR, 35f + 95f * hit, share);
                        lean = Mathf.Lerp(lean, -16f + 9f * hit, share);
                        nod = Mathf.Lerp(nod, -12f, share);
                    }
                    else
                    {
                        armR = Mathf.Lerp(armR, 112f, share);
                        look = Mathf.Lerp(look, 38f * Mathf.Sin(clock * 1.3f), share);
                        nod = Mathf.Lerp(nod, 6f, share);
                        yaw += share * 26f * Mathf.Cos(clock * 1.3f) * dt;
                    }
                }
            }
            else if (State == Mood.Leaving)
            {
                // Подпрыгнул от испуга, руки вверх, вытянулся в нитку.
                float jump = Mathf.Clamp01(since / 0.22f), gone = Mathf.Clamp01((since - 0.45f) / (Leave - 0.45f));
                lift = 0.3f * Mathf.Sin(jump * Mathf.PI * 0.5f) + 0.8f * gone * gone;
                armL = armR = 165f * jump;
                armOut = 18f * jump;
                roll = 9f * Mathf.Sin(clock * 55f) * (1f - gone);
                wide = 1f - 0.7f * gone * gone;
                high = 1f + 0.9f * gone * gone;
            }
            else if (State == Mood.Coming)
            {
                float left = 1f - Mathf.Clamp01(since / Come);
                lift = 0.35f * left * left;
                armOut = 40f * left;
            }

            root.localPosition = new Vector3(at.x, lift - 0.115f * Size * down + (walking ? 0.035f * Mathf.Abs(Mathf.Cos(step * 11f)) : 0f), at.y);
            root.localRotation = Quaternion.Euler(Back, 0f, 0f) * Quaternion.Euler(0f, yaw, 0f);
            root.localScale = new Vector3(wide, high, wide) * Size;
            Bend("Body", new Vector3(lean - 7f * down, 0f, roll + swing * 3f), new Vector3(0f, 0.006f * breath, 0f));
            Bend("Head", new Vector3(nod - 3f * down, look, -15f * down + roll * 0.6f));
            Bend("ArmL", new Vector3(Mathf.Lerp(armL, 32f, down), 0f, armOut));
            Bend("ArmR", new Vector3(Mathf.Lerp(armR, 32f, down), 0f, -armOut));
            Bend("LegL", new Vector3(Mathf.Lerp(-swing * 36f, 82f, down), 0f, 8f * down));
            Bend("LegR", new Vector3(Mathf.Lerp(swing * 36f, 82f, down), 0f, -8f * down));
            Bend("Tail", new Vector3(swing * 7f + breath * 2f, 0f, swing * 9f));

            blink -= dt;
            if (blink < -0.13f) blink = Random.Range(1.6f, 4.5f);
            bool shut = down > 0.5f || (blink < 0f && State != Mood.Leaving);
            Show("EyesOpen", !shut);
            Show("EyesShut", shut);

            bool sleeps = State == Mood.Asleep && down >= 1f;
            if (snore.gameObject.activeSelf != sleeps) snore.gameObject.SetActive(sleeps);
            if (!sleeps) return;
            float puff = Mathf.Repeat(clock * 0.45f, 1f);
            snore.transform.localPosition = Place + new Vector3(0.34f + 0.16f * puff + 0.04f * Mathf.Sin(puff * 9f), 1.05f + 0.5f * puff, 0f);
            snore.transform.rotation = stage.Facing;
            snore.transform.localScale = Vector3.one * (0.5f + 0.6f * puff);
            snore.alpha = Mathf.Sin(puff * Mathf.PI) * 0.8f;
        }

        /// <summary>Слова над головой: чем занят или что видит.</summary>
        private void Tell(float dt)
        {
            bool shown = !string.IsNullOrEmpty(Says) && (State == Mood.Awake || State == Mood.Working);
            told = Mathf.MoveTowards(told, shown ? 1f : 0f, dt / 0.25f);
            if (tell.gameObject.activeSelf != told > 0f) tell.gameObject.SetActive(told > 0f);
            if (told <= 0f) return;
            if (shown && said != Says)
            {
                tell.text = said = Says;
                Vector2 words = tell.GetPreferredValues(said);
                glass.localScale = new Vector3(words.x + 0.22f, words.y + 0.1f, 1f);
                glass.localPosition = new Vector3(0f, words.y * 0.5f - 0.5f, 0.02f);
            }
            tell.alpha = told;
            shade.SetFloat("_Solid", 0.8f * told);
            shade.SetFloat(PowerId, told);
            Quaternion facing = stage.Facing;
            // Сразу над шапкой и ближе к камере, чем всё железо: ничто не закроет.
            tell.transform.localPosition = Place + new Vector3(0f, 1.25f, 0.35f) + facing * new Vector3(0f, 0.68f, -1f);
            tell.transform.rotation = facing;
        }

        private void Paint(float dt)
        {
            float glitch = 0f, from = -1f, to = 2f, goal = State == Mood.Asleep ? 0.55f : 1f;
            if (State == Mood.Coming)
            {
                to = Mathf.Lerp(0f, 1.15f, since / Come);
                glitch = 0.35f * (1f - since / Come);
            }
            else if (State == Mood.Leaving)
            {
                from = Mathf.Lerp(-0.05f, 1.1f, (since - 0.45f) / (Leave - 0.45f));
                if (since < 0.45f) from = -1f;
                glitch = 0.25f + 0.6f * Mathf.Clamp01(since / Leave);
                goal = 1.7f;
            }
            else if (State == Mood.Asleep && since < 0.5f) glitch = 0.4f;
            else if (Mathf.Repeat(clock, 7.3f) < 0.12f) glitch = 0.18f; // изредка дёргается: всё-таки голограмма
            power = Mathf.MoveTowards(power, goal, dt / 0.35f);
            float foot = root.position.y, tall = Tall * root.localScale.y;
            foreach (Material paint in paints)
            {
                paint.SetFloat(PowerId, power);
                paint.SetFloat(GlitchId, glitch);
                paint.SetFloat(FromId, from);
                paint.SetFloat(ToId, to);
                paint.SetFloat(FootId, foot);
                paint.SetFloat(TallId, tall);
                paint.SetFloat(ClockId, clock);
            }
            lamp.intensity = 7000f * power * (State == Mood.Leaving ? Mathf.Clamp01((Leave - since) / 0.4f) * 2f : State == Mood.Coming ? Mathf.Clamp01(since / Come) : 1f) * (1f - 0.5f * glitch * Mathf.Repeat(clock * 23f, 1f));
        }
    }
}
