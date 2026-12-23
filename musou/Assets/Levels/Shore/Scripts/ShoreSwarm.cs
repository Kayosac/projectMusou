using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Musou
{
    /// <summary>
    /// Враги, которые летят через пустоту: сорвались со своего куска и падают на тот, где героиня. Долетел — шлёпнулся и встал уже
    /// обычным врагом. Пока она на висящем столбе, приземляться некуда, и они кружат роем вокруг.
    /// Вдали это только картинка. Перед самой землёй или под выстрелом враг становится настоящим (EnemyCrowd.Dive), и его можно сбить.
    /// Кого и когда сбросить, решает ShoreHerds, он же их рисует.
    /// </summary>
    public sealed class ShoreSwarm
    {
        private const float Fastest = 27f, Pull = 17f, Pace = 24f, Slam = 22f, Straighten = 0.45f, Patience = 14f;
        private const float RealFor = 0.85f, RealNear = 30f; // за сколько секунд до земли и как близко к героине становится настоящим
        public const float Weight = 28f; // так же падают все, кого подбросило ударом
        public const float Middle = 0.9f; // от стоп до середины тела, м

        private struct Flier
        {
            public CrowdAgent Who;
            // Всё в пространстве, а не в сцене: мир может повернуться, пока он летит.
            public Vector3 At, Speed, From, Push, Axis, Aim;
            public Quaternion Turn;
            /// <summary>Куда падает и где именно, в координатах куска. Пусто — кружит.</summary>
            public ShoreBody To;
            public Vector3 Spot;
            public float Yaw, Spin, Since, Span, Age;
            /// <summary>Не ближе этого к героине ему падать, м. 0 — где придётся.</summary>
            public float Clear;
            public bool Landed;
        }

        private readonly List<Flier> fliers = new List<Flier>();
        private ShoreSpace space;
        private EnemyCrowd crowd;
        private EnemyCrowdBake bake;
        private float quiet;

        public int Count => fliers.Count;
        /// <summary>Сколько уже долетело.</summary>
        public int Arrived { get; private set; }

        public void Bind(ShoreSpace world, EnemyCrowd source)
        {
            space = world;
            crowd = source;
            bake = source.Bake;
            Clear();
        }

        public void Clear() => fliers.Clear();

        /// <summary>Срывает врага с места. Место и скорость в пространстве.</summary>
        /// <param name="clear">Не ближе стольких метров к героине ему падать: его отбросило, а не он прыгнул.</param>
        public void Throw(CrowdAgent who, Vector3 at, Quaternion turn, Vector3 speed, float clear = 0f)
        {
            Prepare(ref who, bake);
            var f = new Flier { Who = who, At = at, Turn = turn, Speed = speed, Axis = Random.onUnitSphere, Aim = Random.insideUnitSphere, Spin = Random.Range(40f, 230f), Age = Random.Range(0f, 3f), Clear = clear };
            Dive(ref f, space.Current);
            fliers.Add(f);
        }

        /// <summary>Из чего он будет вставать, решаем сразу: перед самой землёй он уже должен быть в этой позе.</summary>
        public static void Prepare(ref CrowdAgent who, EnemyCrowdBake bake)
        {
            who.Birth = (byte)(Random.Range(0, bake.groundBirths) + 1);
            who.Phase = Landing(bake.births[who.Birth - 1].length);
            who.Walk = who.Speed = who.Fall = 0f;
            who.Running = 0;
        }

        /// <summary>
        /// С какого места клип появления похож на приземление. Клипы узнаём по длине: в коротком враг вылетает пробкой
        /// и падает на ноги, в среднем стоит на четвереньках, в длинном сидит на заду.
        /// </summary>
        private static float Landing(float length) => length < 4f ? 0.56f : length < 4.65f ? 0.69f : 0.645f;

        /// <summary>Выбирает место на этом куске. Нет места — пока кружит.</summary>
        private void Dive(ref Flier f, ShoreBody to)
        {
            f.To = null;
            if (to?.Ground == null) return;
            if (!FindSpot(to, f.At, f.Clear, out f.Spot, out f.Yaw))
            {
                f.Clear = f.Clear > 4f ? f.Clear * 0.7f : 0f; // так далеко стоять негде, в следующий раз поищем поближе
                return;
            }
            f.To = to;
            f.From = f.At;
            f.Push = f.Speed;
            f.Since = 0f;
            f.Span = Mathf.Clamp(Vector3.Distance(f.At, to.Now.Point(f.Spot)) / Pace, 1.1f, 5f) * Random.Range(0.9f, 1.15f);
        }

        /// <summary>Место рядом с героиней, чаще там, куда она смотрит.</summary>
        /// <param name="clear">Больше нуля — его отбросило: ищем в той стороне, где он сейчас, и не ближе стольких метров.</param>
        private bool FindSpot(ShoreBody to, Vector3 from, float clear, out Vector3 spot, out float yaw)
        {
            Vector3 hero = to.Home.InverseTransformPoint(space.Hero), shift = to.Offset;
            hero.x = Mathf.Clamp(hero.x, 4f - to.Half.x, to.Half.x - 4f);
            hero.z = Mathf.Clamp(hero.z, 4f - to.Half.y, to.Half.y - 4f);
            Vector3 ahead = to.Home.InverseTransformDirection(Camera.main != null ? Camera.main.transform.forward : Vector3.forward);
            EnemyCrowdField field = to.Ground.Field;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                float side = Mathf.Atan2(ahead.x, ahead.z) + (Random.value < 0.65f ? Random.Range(-1.1f, 1.1f) : Random.Range(-Mathf.PI, Mathf.PI)), far = Random.value < 0.3f ? Random.Range(2.5f, 6f) : Random.Range(6f, 26f);
                if (clear > 0f)
                {
                    Vector3 off = to.Now.Unpoint(from) - hero;
                    side = Mathf.Atan2(off.x, off.z) + Random.Range(-0.5f, 0.5f);
                    far = Random.Range(clear, clear + 16f);
                }
                Vector3 at = hero + new Vector3(Mathf.Sin(side) * far, 0f, Mathf.Cos(side) * far);
                int node = field.NearestStand(at + shift, 2.5f, true);
                if (node < 0) continue;
                float2 p = field.Grid.Center(field.Grid.CellOf(node));
                spot = new Vector3(p.x, field.Floor[node], p.y) - shift;
                yaw = Mathf.Atan2(hero.x - spot.x, hero.z - spot.z) + Random.Range(-0.6f, 0.6f);
                return true;
            }
            spot = default;
            yaw = 0f;
            return false;
        }

        public void Fly(float dt)
        {
            for (int i = fliers.Count - 1; i >= 0; i--)
            {
                Flier f = fliers[i];
                f.Age += dt;
                if (f.To != space.Current && space.Current.Piece != null) Dive(ref f, space.Current); // пока летел, она уже перебралась на другой кусок
                else if (f.To == null && f.Age > Patience) Dive(ref f, Closest(f.At)); // надоело кружить
                if (f.To == null) Roam(ref f, dt);
                else Fall(ref f, dt);
                if (Closes(f)) fliers.RemoveAt(i);
                else fliers[i] = f;
            }
        }

        /// <summary>Вот-вот упадёт рядом с героиней: дальше летит настоящий враг. Метит туда же и долетит за то же время.</summary>
        private bool Closes(in Flier f)
        {
            float left = f.Span - f.Since;
            if (f.To == null || left > RealFor || left < 0.12f || space.IsTurning || crowd.Here != f.To.Ground) return false;
            Vector3 at = space.World.Point(f.At), end = f.To.Home.TransformPoint(f.Spot);
            if ((end - space.Hero).sqrMagnitude > RealNear * RealNear) return false;
            Vector3 speed = space.World.Turn * f.Speed;
            speed = new Vector3((end.x - at.x) / left, speed.y, (end.z - at.z) / left);
            CrowdAgent who = f.Who;
            who.Yaw = f.Yaw;
            return crowd.Dive(who, at, speed, 2f * (at.y + speed.y * left - end.y) / (left * left));
        }

        /// <summary>По отрезку сейчас ударят: все, кто рядом с ним, становятся настоящими. Отрезок на высоте середины тела.</summary>
        public void Wake(Vector3 from, Vector3 to, float radius)
        {
            // Дальше десяти метров бьёт только выстрел навскидку. Если на линии никого, пуля сама находит ближайшего летящего в той стороне.
            bool seeks = (to - from).sqrMagnitude > 100f;
            int best = -1;
            float closest = Mathf.Min((to - from).magnitude, 18f);
            Vector3 way = (to - from).normalized;
            for (int i = fliers.Count - 1; i >= 0; i--)
            {
                Vector3 middle = MiddleOf(fliers[i]);
                if (ShoreHerds.Beside(middle, from, to) <= radius + 0.55f)
                {
                    seeks = false;
                    if (Real(fliers[i], middle)) fliers.RemoveAt(i);
                    continue;
                }
                if (!seeks) continue;
                Vector3 off = middle - from;
                if (off.magnitude >= closest || Mathf.Abs(off.y) > 6f || Vector3.Angle(way, new Vector3(off.x, 0f, off.z)) > 55f) continue;
                closest = off.magnitude;
                best = i;
            }
            if (seeks && best >= 0 && Real(fliers[best], MiddleOf(fliers[best]))) fliers.RemoveAt(best);
        }

        /// <summary>Прицельная пуля: только те, кого она задевает.</summary>
        public void Wake(Vector3 from, Vector3 way, float reach, float wide)
        {
            for (int i = fliers.Count - 1; i >= 0; i--)
                if (Hit(fliers[i], from, way, reach, wide, out _, out Vector3 spot) && Real(fliers[i], spot)) fliers.RemoveAt(i);
        }

        public bool Sight(Vector3 from, Vector3 way, ref float distance, float wide)
        {
            bool found = false;
            foreach (Flier f in fliers)
            {
                if (!Hit(f, from, way, distance, wide, out float near, out _)) continue;
                distance = near;
                found = true;
            }
            return found;
        }

        private bool Hit(in Flier f, Vector3 from, Vector3 way, float reach, float wide, out float distance, out Vector3 spot)
        {
            Vector3 up = space.World.Turn * f.Turn * Vector3.up;
            return ShoreHerds.OnLine(MiddleOf(f) - up * Middle, up, from, way, reach, wide, out distance, out spot);
        }

        private Vector3 MiddleOf(in Flier f) => space.World.Point(f.At + (f.To != null ? f.To.Now.Turn * Vector3.up : Vector3.up) * Middle);

        /// <summary>Сбит на лету: дальше падает на героинин пол, куда придётся.</summary>
        private bool Real(in Flier f, Vector3 middle)
        {
            CrowdAgent who = f.Who;
            Vector3 speed = space.World.Turn * f.Speed;
            who.Yaw = Mathf.Atan2(-speed.x, -speed.z);
            return crowd.Dive(who, middle + Vector3.down * Middle, speed, Weight);
        }

        private ShoreBody Closest(Vector3 at)
        {
            ShoreBody best = null;
            foreach (ShoreBody body in space.Bodies)
                if (body.Ground != null && (best == null || (body.Now.At - at).sqrMagnitude < (best.Now.At - at).sqrMagnitude)) best = body;
            return best;
        }

        /// <summary>По дуге: сначала туда, куда толкнулся, в конце отвесно вниз.</summary>
        private void Fall(ref Flier f, float dt)
        {
            ShorePose to = f.To.Now;
            Vector3 up = to.Turn * Vector3.up, end = to.Point(f.Spot), before = f.At;
            f.Since += dt;
            float s = Mathf.Min(f.Since / f.Span, 1f), s2 = s * s, s3 = s2 * s;
            f.At = f.From * (2f * s3 - 3f * s2 + 1f) + f.Push * (f.Span * (s3 - 2f * s2 + s)) + end * (3f * s2 - 2f * s3) + up * (-Slam * f.Span * (s3 - s2));
            if (dt > 0f) f.Speed = (f.At - before) / dt;
            if (f.Span - f.Since > Straighten) f.Turn = Quaternion.AngleAxis(f.Spin * dt, f.Axis) * f.Turn;
            else f.Turn = Quaternion.Slerp(f.Turn, to.Turn * Quaternion.Euler(0f, f.Yaw * Mathf.Rad2Deg, 0f), 1f - Mathf.Exp(-14f * dt));
            f.Landed = s >= 1f;
        }

        /// <summary>Широким роем вокруг столба, на котором она стоит.</summary>
        private void Roam(ref Flier f, float dt)
        {
            Vector3 aim = space.Current.Now.Point(f.Aim * 34f + new Vector3(0f, 6f, 0f));
            f.Speed = Vector3.ClampMagnitude(f.Speed + (aim - f.At).normalized * (Pull * dt), Fastest);
            f.At += f.Speed * dt;
            f.Turn = Quaternion.AngleAxis(f.Spin * dt, f.Axis) * f.Turn;
        }

        /// <summary>Долетевшие становятся обычными врагами. Звать после отрисовки, иначе на кадр пропадут.</summary>
        public void Land()
        {
            quiet -= Time.deltaTime;
            for (int i = fliers.Count - 1; i >= 0; i--)
            {
                Flier f = fliers[i];
                if (!f.Landed) continue;
                fliers.RemoveAt(i);
                f.Who.Yaw = f.Yaw;
                Vector3 at = f.Spot + f.To.Offset;
                // Мир ещё доворачивается, и толпа на кусок не перешла: ждать её будет вместе с местными.
                bool here = crowd.Here == f.To.Ground;
                if (!(here ? crowd.Accept(f.Who, at, 2f) : f.To.Ground.Herd != null && f.To.Ground.Herd.Accept(f.Who, at, 2f))) continue;
                Arrived++;
                if (!here || quiet > 0f) continue;
                Vector3 seen = f.To.Home.TransformPoint(f.Spot);
                if ((seen - space.Hero).sqrMagnitude > 30f * 30f) continue;
                DustFx.Ring(seen, Vector3.zero, 0.55f);
                quiet = 0.05f;
            }
        }

        public void Fill(NativeArray<CrowdInstance> into, ref int count)
        {
            ShorePose world = space.World;
            float tick = Mathf.Floor(Time.time * 12f) / 12f; // тот же рисованный темп, что у всей толпы
            foreach (Flier f in fliers)
            {
                float seed = f.Who.Seed;
                int frame;
                if (f.To != null && f.Span - f.Since < Straighten)
                {
                    EnemyCrowdBake.Birth birth = bake.births[f.Who.Birth - 1];
                    frame = birth.firstFrame + Mathf.Min((int)(f.Who.Phase * birth.frames), birth.frames - 1);
                }
                else frame = bake.idleFrames + (int)(Mathf.Repeat(tick * (0.9f + seed) + seed * 7f, 1f) * bake.runFrames) % bake.runFrames; // бежит по воздуху
                // Крутится вокруг живота, а не вокруг пяток. К земле это сходит на нет.
                float belly = f.To == null ? 0.9f : 0.9f * Mathf.Clamp01((f.Span - f.Since) / Straighten);
                Vector3 up = f.To != null ? f.To.Now.Turn * Vector3.up : Vector3.up;
                into[count++] = new CrowdInstance
                {
                    Pos = world.Point(f.At + (up - f.Turn * Vector3.up) * belly), Tilt = world.Turn * f.Turn, Scale = f.Who.Scale, Frame = frame, Seed = seed,
                };
            }
        }
    }
}
