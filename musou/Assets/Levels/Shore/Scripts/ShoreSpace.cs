using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace Musou
{
    /// <summary>Место и поворот, без масштаба.</summary>
    public struct ShorePose
    {
        public Vector3 At;
        public Quaternion Turn;

        public ShorePose(Vector3 at, Quaternion turn)
        {
            At = at;
            Turn = turn;
        }

        public static ShorePose Identity => new ShorePose(Vector3.zero, Quaternion.identity);
        public Vector3 Point(Vector3 p) => At + Turn * p;
        public Vector3 Unpoint(Vector3 p) => Quaternion.Inverse(Turn) * (p - At);
        public ShorePose Inverse => new ShorePose(Quaternion.Inverse(Turn) * -At, Quaternion.Inverse(Turn));
        public static ShorePose operator *(ShorePose a, ShorePose b) => new ShorePose(a.Point(b.At), a.Turn * b.Turn);
        public static ShorePose Blend(ShorePose a, ShorePose b, float t) => new ShorePose(Vector3.Lerp(a.At, b.At, t), Quaternion.Slerp(a.Turn, b.Turn, t));
    }

    /// <summary>Летучее тело со своей гравитацией: кусок берега или висящий столб. Низ всегда там, где низ у него самого.</summary>
    public sealed class ShoreBody
    {
        public string Name;
        public Transform Home;
        /// <summary>Пусто у висящего столба.</summary>
        public ShorePiece Piece;
        /// <summary>Есть только у бродячего куска.</summary>
        public ShoreOrbit Orbit;
        public Vector2 Half;
        /// <summary>До какой высоты над собой тянет и насколько дотягивается за край, м.</summary>
        public float Reach, Near;
        /// <summary>Где оно в пространстве в такую секунду. Тела стоят в списке так, что соседи, от которых оно зависит, уже посчитаны.</summary>
        public Func<float, ShorePose> Path;
        public ShorePose Now;
        public EnemyCrowd.Ground Ground;
        /// <summary>Где кусок стоял, когда с него снимали карту для толпы.</summary>
        public Vector3 Surveyed;
        /// <summary>Из координат куска в оси карты толпы.</summary>
        public Vector3 Offset => Ground != null ? Surveyed + Ground.At : Surveyed;

        /// <summary>Где кусок стоит в сцене. Обновляет ShoreHerds перед тем, как перебирать врагов на нём.</summary>
        public ShorePose Pose;

        /// <summary>Есть только у висящего столба: к какому куску ведёт его дуга.</summary>
        public ShoreDrift.Node Arc;
        /// <summary>Как это тело бьётся о другие.</summary>
        public ShoreLump Lump;
        /// <summary>Какую долю обычного населения держит кусок: на маленьком всем не поместиться.</summary>
        public float Share = 1f;

        // Дела ShoreHerds: скольким ещё прыгать следом за героиней и сколько прыжков накопилось.
        public int Chasing;
        public float Due;
    }

    /// <summary>Сгиб: два куска сошлись краями под углом. Гравитация перетекает с одного на другой, пока героиня его перебегает.</summary>
    public sealed class ShoreCrease
    {
        public ShoreBody A, B;
        /// <summary>Середина общего края и направление наружу, в координатах каждого куска.</summary>
        public Vector3 AtA, OutA, AtB, OutB;
        public float HalfWidth;
        /// <summary>На сколько градусов ломается земля. Плюс — вверх.</summary>
        public float Bend;
        /// <summary>Чей это стык, пока мир не начал смыкаться. Пусто, если стык уже навсегда.</summary>
        public ShoreDrift.Node Node;
        /// <summary>Края разошлись, ногами больше не перейти.</summary>
        public bool Broken;

        /// <summary>Сшивает два куска краями.</summary>
        public static ShoreCrease Join(ShoreBody a, ShoreBody b, ShorePort exit, ShorePort entry, float bend)
        {
            Vector2 outA = ShoreLayout.Out(exit.Side), outB = ShoreLayout.Out(entry.Side);
            // Рваный край ровен только возле самого выхода.
            float Room(ShoreBody body, ShorePort port) => body.Piece.Straight[port.Side] ? (port.Side & 1) == 0 ? body.Half.y - Mathf.Abs(port.At.y) : body.Half.x - Mathf.Abs(port.At.x) : 20f;
            return new ShoreCrease
            {
                A = a, B = b, Bend = bend, HalfWidth = Mathf.Min(Room(a, exit), Room(b, entry)),
                AtA = new Vector3(exit.At.x, 0f, exit.At.y), OutA = new Vector3(outA.x, 0f, outA.y),
                AtB = new Vector3(entry.At.x, 0f, entry.At.y), OutB = new Vector3(outB.x, 0f, outB.y),
            };
        }

        public Vector3 At(ShoreBody body) => body == A ? AtA : AtB;
        public Vector3 Out(ShoreBody body) => body == A ? OutA : OutB;
    }

    /// <summary>
    /// Живое пространство: куски дрейфуют и наклонены друг к другу, у каждого своя гравитация.
    /// Главная хитрость: кусок, на котором стоит героиня, в сцене неподвижен и всегда ровный, а кружится вокруг него всё остальное.
    /// Поэтому бег, бой, камера и толпа ничего об этом не знают. Когда героиню перехватывает другой кусок,
    /// мир поворачивается вокруг неё, пока тот не станет полом.
    /// </summary>
    [DefaultExecutionOrder(-400)] // мир двигается раньше героини
    public sealed class ShoreSpace : MonoBehaviour
    {
        [Serializable]
        public struct Feel
        {
            [Tooltip("Поворот мира: столько секунд уходит на любой, даже маленький")] public float turnBase;
            [Tooltip("И ещё столько на каждые 90 градусов")] public float turnPer90;
            [Range(0f, 3f), Tooltip("Во сколько раз сильнее дрейфуют куски. 0 — висят неподвижно")] public float drift;
            [Range(0f, 3f), Tooltip("Во сколько раз быстрее кружатся обломки и море")] public float orbit;
            [Tooltip("Сгиб: за сколько метров до края гравитация начинает перетекать и через сколько после заканчивает")] public Vector2 crease;

            public static Feel Default => new Feel { turnBase = 0.32f, turnPer90 = 0.34f, drift = 1f, orbit = 1f, crease = new Vector2(4f, 8f) };
        }

        public readonly List<ShoreBody> Bodies = new List<ShoreBody>();
        public readonly List<ShoreCrease> Creases = new List<ShoreCrease>();
        /// <summary>Просто вид: обломки и море. Путь тоже в пространстве.</summary>
        public readonly List<(Transform home, Func<float, ShorePose> path)> Scenery = new List<(Transform, Func<float, ShorePose>)>();

        private PlayerController player;
        private PlayerCamera eye;
        private EnemyCrowd crowd;
        private ShoreHerds herds;
        private ShorePose frame = ShorePose.Identity; // где в сцене стоит нынешний кусок
        private Feel feel = Feel.Default;
        private float time, spun, rest;

        // Поворот, который идёт сейчас.
        private bool turning, lured;
        private ShoreBody left;
        private ShoreCrease crease;
        private Quaternion swing;
        private float twist, done, length;

        public ShoreBody Current { get; private set; }
        /// <summary>Мир ещё поворачивается.</summary>
        public bool IsTurning => turning;
        public bool IsCrossingCrease => turning && crease != null;
        /// <summary>Из пространства в сцену.</summary>
        public ShorePose World { get; private set; } = ShorePose.Identity;
        public Vector3 Hero => player.transform.position;
        public Feel Settings { get => feel; set => feel = value; }
        /// <summary>Во сколько раз быстрее ходят бродячие куски и сколько секунд они уже в пути.</summary>
        public float Cruise { get; set; } = 1f;
        public float Voyage { get; private set; }
        /// <summary>Рвёт и стягивает мир. Двигается раньше, чем куски встанут по местам.</summary>
        public ShoreTide Tide { get; set; }
        /// <summary>Столкновения: кого сбило с пути и куда летят обломки.</summary>
        public ShoreClash Clash { get; set; }
        /// <summary>Гравитация сменилась: с какого тела и на какое.</summary>
        public event Action<ShoreBody, ShoreBody> Caught;

        public void Open(PlayerController hero, PlayerCamera camera, EnemyCrowd foes, ShoreHerds others, ShoreBody start)
        {
            player = hero;
            eye = camera;
            crowd = foes;
            herds = others;
            Current = start;
            frame = ShorePose.Identity;
            turning = lured = false;
            time = spun = rest = Voyage = 0f;
            enabled = true;
            Place();
        }

        public void Close()
        {
            enabled = false;
            Bodies.Clear();
            Creases.Clear();
            Scenery.Clear();
            Tide = null;
            Clash = null;
            Current = null;
            player.FloorHold = 0f;
            if (herds != null) herds.Close();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (Current == null || dt <= 0f) return;
            Tide?.Step(dt);
            Clash?.Step(dt, feel.orbit, World.Unpoint(player.transform.position));
            time += dt * feel.drift;
            spun += dt * feel.orbit;
            Voyage += dt * Cruise;
            rest -= dt;
            if (turning) Turn(dt);
            else if (rest <= 0f) Feelers();
            if (lured) Lure(dt);
            Place();
        }

        /// <summary>Расставляет всё вокруг нынешнего куска.</summary>
        private void Place()
        {
            foreach (ShoreBody body in Bodies) body.Now = body.Lump != null ? body.Lump.Push(body.Path(time)) : body.Path(time);
            World = frame * Current.Now.Inverse;
            foreach (ShoreBody body in Bodies)
            {
                ShorePose pose = body == Current ? frame : World * body.Now;
                body.Home.SetPositionAndRotation(pose.At, pose.Turn);
            }
            foreach ((Transform home, Func<float, ShorePose> path) in Scenery)
            {
                ShorePose pose = World * path(spun);
                home.SetPositionAndRotation(pose.At, pose.Turn);
            }
            Physics.SyncTransforms();
        }

        // ───────── Кто тянет ─────────

        private void Feelers()
        {
            Vector3 at = player.transform.position;
            foreach (ShoreCrease each in Creases)
            {
                if (each.Broken || each.A != Current && each.B != Current) continue;
                Vector3 local = Current.Home.InverseTransformPoint(at), out_ = each.Out(Current), to = each.At(Current) - local;
                float inside = Vector3.Dot(to, out_), aside = Mathf.Abs(Vector3.Dot(to, Vector3.Cross(Vector3.up, out_)));
                if (inside > Lead(each) || inside < -3f || local.y > 4f || local.y < -3f || aside > each.HalfWidth) continue;
                if (inside > 0f && Vector3.Dot(player.PlanarVelocity, Current.Home.TransformDirection(out_)) < 2f) continue;
                Begin(each.A == Current ? each.B : each.A, each);
                return;
            }

            if (!player.IsAirborne) return;
            at += (player.PlanarVelocity + Vector3.up * player.VerticalSpeed) * 0.08f; // чуть наперёд, иначе на «Пуле» не успеть
            Vector3 mine = Current.Home.InverseTransformPoint(at);
            float own = Mathf.Max(mine.y, 0f) + Outside(Current, mine) * 1.6f + Mathf.Max(-mine.y - 2f, 0f) * 1.6f, best = own - 1.2f;
            ShoreBody chosen = null;
            foreach (ShoreBody body in Bodies)
            {
                if (body == Current) continue;
                Vector3 local = body.Home.InverseTransformPoint(at);
                float outside = Outside(body, local);
                if (local.y < -3f || local.y > body.Reach || outside > body.Near) continue;
                float pull = Mathf.Max(local.y, 0f) + outside * 1.6f;
                if (pull >= best) continue;
                best = pull;
                chosen = body;
            }
            if (chosen != null) Begin(chosen, null);
        }

        /// <summary>За сколько метров до сгиба пол начинает заваливаться. У крутого раньше: иначе она упрётся в стену, а не взбежит на неё.</summary>
        private float Lead(ShoreCrease each) => Mathf.Lerp(feel.crease.x, feel.crease.y, Mathf.InverseLerp(50f, 90f, each.Bend));

        private static float Outside(ShoreBody body, Vector3 local)
        {
            float x = Mathf.Max(Mathf.Abs(local.x) - body.Half.x, 0f), z = Mathf.Max(Mathf.Abs(local.z) - body.Half.y, 0f);
            return Mathf.Sqrt(x * x + z * z);
        }

        // ───────── Поворот мира ─────────

        private void Begin(ShoreBody to, ShoreCrease over)
        {
            left = Current;
            Leave(over != null);
            // Новый кусок становится точкой отсчёта сразу, вместе с тем наклоном, с которым он сейчас виден.
            frame = new ShorePose(to.Home.position, to.Home.rotation);
            Current = to;
            crease = over;
            lured = over == null;
            turning = true;
            done = 0f;
            Vector3 up = frame.Turn * Vector3.up;
            float angle = Vector3.Angle(up, Vector3.up);
            Vector3 right = eye != null ? Quaternion.Euler(0f, eye.Yaw, 0f) * Vector3.right : player.transform.right;
            swing = angle > 176f ? Quaternion.AngleAxis(180f, right) : Quaternion.FromToRotation(up, Vector3.up);
            // Карта толпы лежит по осям куска. Доворот вокруг вертикали незаметен: вместе с миром крутятся и героиня, и камера.
            Vector3 ahead = swing * frame.Turn * Vector3.forward;
            twist = -Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
            length = feel.turnBase + feel.turnPer90 * angle / 90f;
            Caught?.Invoke(left, to);
        }

        private void Turn(float dt)
        {
            float next;
            // Сорвалась у самого сгиба и летит вниз мимо обоих кусков: сгиб ей больше не указ, просто доворачиваем.
            if (crease != null && (crease.Broken || Below(left) && Below(Current))) crease = null;
            if (crease == null)
            {
                next = Mathf.Min(done + dt / length, 1f);
            }
            else
            {
                float along = Along();
                float lead = Lead(crease), share = Mathf.InverseLerp(lead, -feel.crease.y, along);
                // Не быстрее, чем за четверть секунды, даже на «Пуле».
                next = Mathf.MoveTowards(done, share, dt * 4f);
                if (along > lead + 0.4f && next < 0.02f)
                {
                    Back();
                    return;
                }
            }
            Swing(Ease(done), Ease(next));
            done = next;
            // Пол под ней сейчас покатый. Прижимаем сильнее, иначе с разбега она слетит с него в воздух.
            player.FloorHold = crease == null ? 0f : player.PlanarVelocity.magnitude * Mathf.Tan(Mathf.Min(Vector3.Angle((Along() > 0f ? left : Current).Home.up, Vector3.up), 60f) * Mathf.Deg2Rad);
            if (done >= 1f) Finish();
        }

        private bool Below(ShoreBody body) => body.Home.InverseTransformPoint(player.transform.position).y < -5f;

        /// <summary>
        /// Перехватил — значит, поймает. Считаем, куда она приземлится, и если мимо, на лету подвигаем под неё весь мир.
        /// На экране это выглядит так, будто её притянуло.
        /// </summary>
        private void Lure(float dt)
        {
            if (!player.IsAirborne) { lured = false; return; }
            // Мир крутится вокруг неё, поэтому в координатах куска она от поворота не сдвигается. Скорость же к концу поворота довернётся вместе с камерой.
            Vector3 at = Current.Home.InverseTransformPoint(player.transform.position), speed = Quaternion.Euler(0f, turning ? twist * (1f - Ease(done)) : 0f, 0f) * player.PlanarVelocity;
            float up = player.VerticalSpeed * (turning ? Ease(done) : 1f), fall = player.Gravity, margin = Current.Piece == null ? 1.1f : 4f;
            float peak = at.y + (up > 0f ? up * up / (2f * fall) : 0f), lift = Mathf.Max(0.5f - peak, 0f);
            float land = (up + Mathf.Sqrt(Mathf.Max(up * up + 2f * fall * (at.y + lift), 0f))) / fall;
            // Над краем она должна пройти выше края, иначе ударится в бок столба.
            float edge = Mathf.Max(Enter(at.x, speed.x, Current.Half.x), Enter(at.z, speed.z, Current.Half.y));
            if (edge < land) lift = Mathf.Max(lift, 0.4f - (at.y + up * edge - 0.5f * fall * edge * edge));
            else if (edge < 3f) lift = Mathf.Max(lift, 0.4f - at.y - up * land + 0.5f * fall * land * land);

            Vector3 there = at + speed * land;
            var need = new Vector3(Mathf.Clamp(there.x, margin - Current.Half.x, Current.Half.x - margin) - there.x, 0f, Mathf.Clamp(there.z, margin - Current.Half.y, Current.Half.y - margin) - there.z);
            if (need.magnitude > 10f || lift > 12f) { lured = false; return; }
            Vector3 step = Vector3.ClampMagnitude(need / Mathf.Max(land, 0.12f), 12f);
            step.y = Mathf.Min(lift / Mathf.Clamp(Mathf.Min(edge, land), 0.08f, 0.5f), 18f);
            frame.At -= frame.Turn * step * dt;
        }

        /// <summary>Через сколько секунд она окажется над телом по этой оси.</summary>
        private static float Enter(float at, float speed, float half)
        {
            if (Mathf.Abs(at) <= half) return 0f;
            return at * speed >= 0f ? 99f : (Mathf.Abs(at) - half) / Mathf.Abs(speed);
        }

        private float Ease(float t) => t * t * (3f - 2f * t);

        /// <summary>Сколько метров до сгиба: плюс — ещё на старом куске, минус — уже на новом.</summary>
        private float Along()
        {
            Vector3 at = player.transform.position, a = left.Home.InverseTransformPoint(at), b = Current.Home.InverseTransformPoint(at);
            float insideA = Vector3.Dot(crease.At(left) - a, crease.Out(left)), insideB = Vector3.Dot(crease.At(Current) - b, crease.Out(Current));
            return a.y <= b.y && insideA > 0f ? insideA : -Mathf.Max(insideB, 0f);
        }

        /// <summary>Поворачивает мир вокруг героини на долю от from до to.</summary>
        private void Swing(float from, float to)
        {
            Quaternion step = Share(to) * Quaternion.Inverse(Share(from));
            Vector3 pivot = player.transform.position;
            frame = new ShorePose(pivot + step * (frame.At - pivot), step * frame.Turn);

            float yaw = twist * (to - from);
            if (Mathf.Abs(yaw) < 0.0001f) return;
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            player.transform.rotation = turn * player.transform.rotation;
            player.Carry(turn * player.PlanarVelocity);
            if (eye != null) eye.Yaw = Mathf.Repeat(eye.Yaw + yaw, 360f);
        }

        private Quaternion Share(float t) => Quaternion.Euler(0f, twist * t, 0f) * Quaternion.Slerp(Quaternion.identity, swing, t);

        private void Finish()
        {
            player.FloorHold = 0f;
            Level();
            turning = false;
            crease = null;
            rest = 0.12f;
            Settle();
        }

        /// <summary>Передумала у самого сгиба: старый кусок снова пол.</summary>
        private void Back()
        {
            player.FloorHold = 0f;
            Swing(Ease(done), 0f);
            Place();
            Current = left;
            frame = new ShorePose(left.Home.position, left.Home.rotation);
            Level();
            turning = false;
            crease = null;
            rest = 0.12f;
            Settle();
        }

        /// <summary>Погрешность накопилась в доли градуса, а толпе нужен ровный пол.</summary>
        private void Level()
        {
            Vector3 pivot = player.transform.position;
            Quaternion fix = Quaternion.Inverse(frame.Turn);
            frame = new ShorePose(pivot + fix * (frame.At - pivot), Quaternion.identity);
        }

        /// <summary>Ставит героиню в это место куска сразу, без поворота на глазах. Звать, пока экран закрыт.</summary>
        public void Jump(ShoreBody to)
        {
            if (to != Current)
            {
                left = Current;
                Leave(false);
                Current = to;
            }
            player.FloorHold = 0f;
            turning = lured = false;
            crease = null;
            rest = 0.3f;
            frame = new ShorePose(frame.At, Quaternion.identity);
            Place();
            Settle();
        }

        /// <summary>
        /// С каждым поворотом пол оказывается чуть выше или ниже прежнего. Чтобы высота не уползала от нуля, где туман и где
        /// пропадают улетевшие враги, изредка сдвигаем всё сразу: мир, героиню и камеру. На экране этого не видно.
        /// </summary>
        private void Recenter()
        {
            if (Mathf.Abs(frame.At.y) < 12f) return;
            Vector3 shift = Vector3.down * frame.At.y;
            frame.At += shift;
            var body = player.GetComponent<CharacterController>();
            body.enabled = false;
            player.transform.position += shift;
            body.enabled = true;
            if (eye != null) CinemachineCore.OnTargetObjectWarped(eye.Pivot, shift);
        }

        // ───────── Толпа ─────────

        /// <summary>Старая толпа остаётся жить на своём куске, часть прыгает следом.</summary>
        private void Leave(bool overCrease)
        {
            if (crowd != null) crowd.Settle(null, Vector3.zero);
            if (herds != null) herds.Follow(left, overCrease);
        }

        private void Settle()
        {
            Recenter();
            Place();
            if (crowd != null) crowd.Settle(Current.Ground, frame.At - Current.Surveyed);
            EnemyPieces.Clear();
            BloodSystem blood = BloodFx.Live;
            if (blood == null) return;
            blood.Map.Clear();
            blood.Marks.ClearWalls();
        }
    }
}
