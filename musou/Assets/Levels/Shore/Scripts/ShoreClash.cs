using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Musou
{
    /// <summary>
    /// Летучее тело в столкновениях. Обломки летают сами. Остальных ведёт их путь, а здесь живёт отклонение от него:
    /// удар сбивает тело с пути, и оно, качаясь, возвращается.
    /// </summary>
    public sealed class ShoreLump
    {
        /// <summary>Как закреплено. Free — никак. Hung — висит на пути и отклоняется куда угодно. Hinged — сошлось краем с соседом и может только качнуться на этом крае. Firm — не сдвинуть.</summary>
        public enum Hold { Free, Hung, Hinged, Firm }

        public const float Fastest = 55f, Dizziest = 1.4f; // быстрее обломок не летит, м/с, и не крутится, рад/с

        public readonly ShoreHull Hull;
        /// <summary>Пусто у обломка.</summary>
        public ShoreBody Body;
        public Hold Held;
        /// <summary>Вокруг чего качается и по какой оси, если на крае. В координатах тела.</summary>
        public Vector3 Pivot, Axis;
        /// <summary>Как быстро возвращается, насколько вязко, и дальше чего не уходит: метры и градусы.</summary>
        public float Spring = 1f, Damp = 0.25f, Most = 4f, MostLean = 5f;
        /// <summary>Обломок: как далеко от середины мира ходит и с какой скоростью.</summary>
        public float Orbit, Cruise;

        // Отклонение от пути: сдвиг, м, и наклон, радианы, в координатах пути.
        private Vector3 off, offSpeed, lean, leanSpeed;
        private ShorePose now = ShorePose.Identity, was;
        private bool known;

        /// <summary>Скорость середины и вращение, рад/с. В пространстве.</summary>
        public Vector3 Speed, Spin;
        public float Mass { get; private set; }
        /// <summary>Сколько секунд ещё не шуметь: одно касание это один удар, а не десять.</summary>
        public float Quiet;

        public ShoreLump(ShoreHull hull) => Hull = hull;

        public ShorePose Now => Body != null ? Body.Now : now;
        public Vector3 Middle => Now.Point(Hull.Middle);
        public float Offset => off.magnitude;
        public float Lean => lean.magnitude * Mathf.Rad2Deg;
        private float Turning => Mass * 0.2f * Hull.Reach * Hull.Reach;

        /// <summary>Масса растёт медленнее объёма: по-честному большой кусок обломка бы и не заметил.</summary>
        public void Weigh() => Mass = Mathf.Pow(Mathf.Max(Hull.Volume, 1f) / 1000f, 0.6f);

        /// <summary>Ставит обломок.</summary>
        public void Set(ShorePose pose, Vector3 speed, Vector3 spin)
        {
            now = pose;
            Speed = speed;
            Spin = spin;
        }

        /// <summary>Сбивает с пути. Скорость и вращение в пространстве.</summary>
        public void Kick(Vector3 speed, Vector3 spin)
        {
            if (Held == Hold.Free)
            {
                Speed = Vector3.ClampMagnitude(Speed + speed, Fastest);
                Spin = Vector3.ClampMagnitude(Spin + spin, Dizziest);
                return;
            }
            Quaternion back = Quaternion.Inverse(Now.Turn * Quaternion.Inverse(Turn));
            if (Held == Hold.Hung)
            {
                offSpeed += back * speed;
                leanSpeed += back * spin;
            }
            else if (Held == Hold.Hinged) leanSpeed += Axis * Vector3.Dot(back * spin, Axis);
        }

        private Quaternion Turn
        {
            get
            {
                float angle = lean.magnitude;
                return angle < 0.00001f ? Quaternion.identity : Quaternion.AngleAxis(angle * Mathf.Rad2Deg, lean / angle);
            }
        }

        /// <summary>Где тело на самом деле, если путь ведёт его сюда.</summary>
        public ShorePose Push(ShorePose path)
        {
            if (Held == Hold.Firm)
            {
                off = offSpeed = lean = leanSpeed = Vector3.zero;
                return path;
            }
            Quaternion turn = Turn;
            return path * new ShorePose(Pivot + off - turn * Pivot, turn);
        }

        /// <summary>Как быстро тело движется на самом деле: и по пути, и от удара.</summary>
        public void Measure(float dt)
        {
            if (Body == null) return;
            ShorePose pose = Body.Now;
            if (known && dt > 0f)
            {
                Speed = (pose.Point(Hull.Middle) - was.Point(Hull.Middle)) / dt;
                Quaternion step = pose.Turn * Quaternion.Inverse(was.Turn);
                Spin = new Vector3(step.x, step.y, step.z) * ((step.w < 0f ? -2f : 2f) / dt);
            }
            was = pose;
            known = true;
        }

        /// <summary>Летит обломок или возвращается на путь сбитый.</summary>
        public void Drift(float dt)
        {
            Quiet -= dt;
            if (Held == Hold.Firm) return;
            if (Held == Hold.Free)
            {
                Vector3 middle = Middle + Speed * dt;
                float turn = Spin.magnitude;
                Quaternion lie = turn > 0.0001f ? Quaternion.AngleAxis(turn * dt * Mathf.Rad2Deg, Spin / turn) * now.Turn : now.Turn;
                float size = Mathf.Sqrt(lie.x * lie.x + lie.y * lie.y + lie.z * lie.z + lie.w * lie.w);
                lie = new Quaternion(lie.x / size, lie.y / size, lie.z / size, lie.w / size);
                now = new ShorePose(middle - lie * Hull.Middle, lie);
                return;
            }
            float pull = Spring * Spring, brake = 2f * Damp * Spring;
            offSpeed -= (off * pull + offSpeed * brake) * dt;
            leanSpeed -= (lean * pull + leanSpeed * brake) * dt;
            off += offSpeed * dt;
            lean += leanSpeed * dt;
            Stop(ref off, ref offSpeed, Most);
            Stop(ref lean, ref leanSpeed, MostLean * Mathf.Deg2Rad);
        }

        /// <summary>Дальше предела не уходит: упирается и отходит назад.</summary>
        private static void Stop(ref Vector3 far, ref Vector3 speed, float most)
        {
            float size = far.magnitude;
            if (size <= most) return;
            Vector3 way = far / size;
            far = way * most;
            float outward = Vector3.Dot(speed, way);
            if (outward > 0f) speed -= way * (outward * 1.3f);
        }

        // ───────── Удар ─────────

        private Vector3 Anchor => Held == Hold.Free ? Middle : Now.Point(Pivot);
        public Vector3 SpeedAt(Vector3 at) => Speed + Vector3.Cross(Spin, at - Middle);

        /// <summary>Насколько охотно точка поддаётся удару в эту сторону: ноль — стена.</summary>
        public float Give(Vector3 at, Vector3 way)
        {
            if (Held == Hold.Firm) return 0f;
            Vector3 arm = Vector3.Cross(at - Anchor, way);
            if (Held == Hold.Hinged)
            {
                float along = Vector3.Dot(arm, Now.Turn * Axis);
                return along * along / Swinging;
            }
            return 1f / Mass + arm.sqrMagnitude / Swinging;
        }

        /// <summary>Закреплённые качаются впятеро охотнее, чем по-честному: иначе удара по большому куску не видно.</summary>
        private float Swinging => Held == Hold.Free ? Turning : (Turning + Mass * (Pivot - Hull.Middle).sqrMagnitude) * 0.2f;

        public void Hit(Vector3 at, Vector3 impulse)
        {
            if (Held == Hold.Firm) return;
            Vector3 anchor = Anchor, spin = Vector3.Cross(at - anchor, impulse) / Swinging, speed = impulse / Mass;
            if (Held == Hold.Hinged)
            {
                Vector3 axis = Now.Turn * Axis;
                spin = axis * Vector3.Dot(spin, axis);
                speed = Vector3.zero;
            }
            Kick(speed, spin);
            if (Held == Hold.Free) return;
            // Пока тело не переставили, скорость поправляем сами: в этом же кадре его может задеть ещё кто-то.
            Spin += spin;
            Speed += speed + Vector3.Cross(spin, Middle - anchor);
        }

        /// <summary>Раздвигает тех, кто уже въехал друг в друга.</summary>
        public void Part(Vector3 step)
        {
            if (Held == Hold.Free) now.At += step;
            else if (Held == Hold.Hung) off += Quaternion.Inverse(Now.Turn * Quaternion.Inverse(Turn)) * step;
        }
    }

    /// <summary>
    /// Столкновения летучих тел: обломки, бродячие и большие куски бьются друг об друга, отлетают и крутятся.
    /// Считается в пространстве, где хранилище стоит на месте, поэтому героине всё равно, на каком она куске.
    /// </summary>
    public sealed class ShoreClash
    {
        [Serializable]
        public struct Feel
        {
            [Range(0f, 1f), Tooltip("Упругость: 0 — врезались и встали, 1 — отлетели с той же скоростью")] public float bounce;
            [Range(0f, 4f), Tooltip("Во сколько раз сильнее удары, чем по-честному")] public float punch;
            [Range(0f, 3f), Tooltip("Во сколько раз быстрее летают обломки")] public float pace;
            [Range(0f, 60f), Tooltip("Ближе этого обломки к героине не подлетают, м")] public float clear;

            public static Feel Default => new Feel { bounce = 0.65f, punch = 1.6f, pace = 1f, clear = 14f };
        }

        public struct Hit
        {
            /// <summary>Кто врезался и в кого. Второй всегда не легче первого.</summary>
            public ShoreLump A, B;
            /// <summary>Где и в какую сторону отлетает первый, в пространстве.</summary>
            public Vector3 At, Out;
            /// <summary>С какой скоростью сошлись, м/с.</summary>
            public float Speed;
            /// <summary>Насколько это мощно: 1 — большой обломок на полном ходу.</summary>
            public float Power;
        }

        private const float Loud = 2.5f, Grip = 0.35f, Strong = 260f;

        public readonly List<ShoreLump> Lumps = new List<ShoreLump>();
        private readonly Vector3 middle;
        private float last;

        public Feel Settings { get; set; } = Feel.Default;
        /// <summary>Во сколько раз ближе к середине ходят обломки. Когда мир сомкнулся, иначе они бы кружили в пустоте.</summary>
        public float Closer { get; set; } = 1f;
        public event Action<Hit> Struck;

        public ShoreClash(Vector3 center) => middle = center;

        public void Add(ShoreLump lump) => Lumps.Add(lump);

        /// <summary>Расставляет обломки по орбитам так, чтобы никто ни в ком не сидел. Звать, когда куски уже на местах.</summary>
        public void Scatter(Random random)
        {
            float Between(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
            foreach (ShoreLump lump in Lumps) lump.Weigh();
            var placed = new List<ShoreLump>();
            foreach (ShoreLump lump in Lumps)
                if (lump.Held != ShoreLump.Hold.Free) placed.Add(lump);
            foreach (ShoreLump lump in Lumps)
            {
                if (lump.Held != ShoreLump.Hold.Free) continue;
                for (int attempt = 0; attempt < 60; attempt++)
                {
                    Quaternion plane = Quaternion.Euler(Between(-75f, 75f), Between(0f, 360f), 0f), lie = Quaternion.Euler(Between(0f, 360f), Between(0f, 360f), 0f);
                    Vector3 way = plane * Quaternion.Euler(0f, Between(0f, 360f), 0f) * Vector3.forward, at = middle + way * lump.Orbit;
                    float side = random.NextDouble() < 0.5 ? -1f : 1f, spin = Between(-0.16f, 0.16f);
                    lump.Set(new ShorePose(at - lie * lump.Hull.Middle, lie), Vector3.Cross(plane * Vector3.up, way) * (side * lump.Cruise), lie * Vector3.up * spin);
                    if (!placed.Exists(other => Near(lump, other, 12f))) break;
                    if (attempt % 10 == 9) lump.Orbit *= 1.12f;
                }
                placed.Add(lump);
            }
        }

        private static bool Near(ShoreLump a, ShoreLump b, float spare)
        {
            Vector3 at = a.Middle;
            return (at - b.Middle).magnitude < a.Hull.Reach + b.Hull.Reach + spare && b.Hull.Far(b.Now.Unpoint(at)) < a.Hull.Reach + spare;
        }

        /// <summary>Толчок во все стороны от этого места: ближних обломков сносит, дальних качает.</summary>
        public void Shove(Vector3 from, float speed, float reach)
        {
            foreach (ShoreLump lump in Lumps)
            {
                if (lump.Held != ShoreLump.Hold.Free && lump.Body?.Orbit == null) continue;
                Vector3 off = lump.Middle - from;
                float far = off.magnitude, share = 1f - far / reach;
                if (share <= 0f || far < 1f) continue;
                lump.Kick(off * (speed * share * (lump.Held == ShoreLump.Hold.Free ? 1f : 0.4f) / far), Vector3.zero);
            }
        }

        /// <summary>Зовёт ShoreSpace каждый кадр перед тем, как расставить куски.</summary>
        /// <param name="hero">Где героиня, в пространстве.</param>
        public void Step(float dt, float pace, Vector3 hero)
        {
            foreach (ShoreLump lump in Lumps) lump.Measure(last);
            last = dt;
            dt = Mathf.Min(dt, 0.05f);
            for (int i = 0; i < Lumps.Count; i++)
                if (Lumps[i].Held == ShoreLump.Hold.Free) Steer(Lumps[i], dt, pace * Settings.pace, hero);
            for (int i = 0; i < Lumps.Count; i++)
                for (int j = 0; j < i; j++)
                    if (Meets(Lumps[i], Lumps[j])) Collide(Lumps[i], Lumps[j]);
            foreach (ShoreLump lump in Lumps) lump.Drift(dt);
        }

        /// <summary>Большие куски друг с другом не сводим: их места и так разведены. Остальные бьются со всеми.</summary>
        private static bool Meets(ShoreLump a, ShoreLump b)
        {
            bool Loose(ShoreLump lump) => lump.Held == ShoreLump.Hold.Free || lump.Body.Orbit != null;
            if (!Loose(a) && !Loose(b)) return false;
            if (a.Held != ShoreLump.Hold.Free && b.Held != ShoreLump.Hold.Free && (a.Body.Piece == null || b.Body.Piece == null)) return false; // путь бродячего и так обходит столбы
            float reach = a.Hull.Reach + b.Hull.Reach;
            return (a.Middle - b.Middle).sqrMagnitude < reach * reach;
        }

        /// <summary>Обломок летит туда, куда его отправил последний удар, и сам держится на своём расстоянии от середины.</summary>
        private void Steer(ShoreLump lump, float dt, float pace, Vector3 hero)
        {
            Vector3 off = lump.Middle - middle;
            float far = Mathf.Max(off.magnitude, 1f);
            Vector3 up = off / far, along = lump.Speed - up * Vector3.Dot(lump.Speed, up);
            if (along.sqrMagnitude < 0.01f) along = Vector3.Cross(up, lump.Now.Turn * Vector3.forward);
            Vector3 wish = along.normalized * (lump.Cruise * pace) + up * Mathf.Clamp((lump.Orbit * Closer - far) * 0.06f, -8f, 8f);
            lump.Speed += (wish - lump.Speed) * (1f - Mathf.Exp(-0.2f * dt));
            lump.Spin *= Mathf.Exp(-0.06f * dt);

            // Не наезжать на героиню: чем ближе, тем сильнее его отжимает.
            Vector3 from = lump.Middle - hero;
            float gap = from.magnitude - lump.Hull.Reach, clear = Settings.clear;
            if (gap < clear && clear > 0f)
            {
                float share = 1f - Mathf.Max(gap, 0f) / clear;
                Vector3 away = from.normalized;
                float inward = Mathf.Min(Vector3.Dot(lump.Speed, away), 0f);
                lump.Speed += away * (90f * share * share * dt - inward * Mathf.Min(6f * share * dt, 1f));
            }
            lump.Kick(Vector3.zero, Vector3.zero); // предел скорости тот же, что и от удара
        }

        private void Collide(ShoreLump a, ShoreLump b)
        {
            // Точками щупает тот, кто меньше.
            if (a.Hull.Reach > b.Hull.Reach) (a, b) = (b, a);
            Vector3 sum = Vector3.zero;
            float all = 0f, deepest = 0f;
            if (b.Hull.Far(b.Now.Unpoint(a.Middle)) > a.Hull.Reach) return;
            Probe(a, b, ref sum, ref all, ref deepest);
            if (b.Hull.Reach < a.Hull.Reach * 2.5f) Probe(b, a, ref sum, ref all, ref deepest);
            if (all <= 0f) return;

            Vector3 at = sum / all, out_ = b.Now.Turn * b.Hull.Out(b.Now.Unpoint(at));
            // Тонкий край может отправить не в ту сторону: наружу это всё-таки туда, где середина первого.
            if (Vector3.Dot(out_, a.Middle - at) < 0f) out_ = (a.Middle - at).normalized;
            Vector3 relative = a.SpeedAt(at) - b.SpeedAt(at);
            float closing = -Vector3.Dot(relative, out_), give = a.Give(at, out_) + b.Give(at, out_);
            if (give <= 0f) return;
            if (closing > 0f)
            {
                float back = closing > 1.5f ? Mathf.Max(closing * Settings.bounce, Mathf.Min(closing, 3f)) : 0f, push = (closing + back) / give;
                Vector3 slide = relative + out_ * closing;
                float sliding = slide.magnitude;
                Vector3 impulse = out_ * push;
                if (sliding > 0.1f)
                {
                    slide /= sliding;
                    impulse -= slide * Mathf.Min(Grip * push, sliding / (a.Give(at, slide) + b.Give(at, slide)));
                }
                a.Hit(at, impulse);
                b.Hit(at, -impulse * (b.Held == ShoreLump.Hold.Free ? 1f : Settings.punch));
                if (closing > Loud && a.Quiet <= 0f)
                {
                    a.Quiet = 0.5f;
                    float energy = 0.5f * closing * closing / give;
                    Struck?.Invoke(new Hit { A = a, B = b, At = at, Out = out_, Speed = closing, Power = Mathf.Sqrt(energy / Strong) });
                }
            }
            float deep = deepest - 0.15f;
            if (deep <= 0f) return;
            // Обломок зажало между двумя кусками: крошится, а новый прилетит издалека.
            if (deep > 4.5f && a.Held == ShoreLump.Hold.Free)
            {
                Struck?.Invoke(new Hit { A = a, B = b, At = at, Out = out_, Speed = Mathf.Max(closing, 0f), Power = 1f });
                Return(a);
                return;
            }
            float shareA = a.Held == ShoreLump.Hold.Firm || a.Held == ShoreLump.Hold.Hinged ? 0f : 1f / a.Mass, shareB = b.Held == ShoreLump.Hold.Firm || b.Held == ShoreLump.Hold.Hinged ? 0f : 1f / b.Mass;
            if (shareA + shareB <= 0f) return;
            Vector3 part = out_ * (deep * 0.5f / (shareA + shareB));
            a.Part(part * shareA);
            b.Part(part * -shareB);
        }

        /// <summary>Прячет обломок в туман, откуда он снова потянется к середине.</summary>
        private void Return(ShoreLump lump)
        {
            Vector3 way = lump.Middle - middle;
            way = Quaternion.AngleAxis(130f, lump.Now.Turn * Vector3.up) * (way.sqrMagnitude > 1f ? way.normalized : Vector3.forward);
            lump.Set(new ShorePose(middle + way * Mathf.Max(lump.Orbit * 2.4f, 650f), lump.Now.Turn), Vector3.Cross(way, lump.Now.Turn * Vector3.right) * lump.Cruise, lump.Spin);
        }

        /// <summary>Какие точки первого уже внутри второго.</summary>
        private static void Probe(ShoreLump a, ShoreLump b, ref Vector3 sum, ref float all, ref float deepest)
        {
            ShorePose mine = a.Now, other = b.Now;
            Quaternion back = Quaternion.Inverse(other.Turn);
            foreach (Vector3 point in a.Hull.Skin)
            {
                Vector3 at = mine.Point(point);
                float deep = -b.Hull.Far(back * (at - other.At));
                if (deep <= 0f) continue;
                sum += at * deep;
                all += deep;
                deepest = Mathf.Max(deepest, deep);
            }
        }
    }
}
