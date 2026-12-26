using System;
using System.Collections.Generic;
using UnityEngine;

namespace Musou
{
    /// <summary>
    /// Эхо: увернулась «Сквозь», и призраки Цубаки разом повторяют её последние нажатия, каждое вместе с эффектом своей кнопки и с тем же числом врагов.
    /// Выскакивают оттуда, где она сейчас, в разные стороны, туда, где толпа гуще. В счёт идут нажатия, которые кого-то задели.
    /// Повторила — всё забыто, следующему эху нужна новая серия. Живёт в её времени: мир на «Сквозь» вязнет, а призраки нет.
    /// </summary>
    [Serializable]
    public sealed class Echo : Passive
    {
        [Tooltip("Через сколько секунд после уклонения бьют, все разом")] public float after = 0.22f;
        [Tooltip("На столько от неё выскакивает призрак, м")] public float step = 1.7f;
        [Tooltip("Повтор приземления и «Гвоздя»: на столько от неё призрак падает, м")] public float hop = 4.5f;
        [Tooltip("Дальше этого толпу не высматривает, м")] public float sight = 12f;

        [Header("Сам удар призрака. Убивает не больше, чем задело то нажатие")]
        [Tooltip("ЛКМ: на столько достаёт взмах, м. «Гвоздь» столько же вокруг")] public float blade = 4.2f;
        [Tooltip("ЛКМ: размах, градусы")] public float arc = 160f;
        [Tooltip("ПКМ: на столько пробивает толпу пуля, м, и полуширина её пути")] public Vector2 shot = new Vector2(16f, 1.15f);
        [Tooltip("Отталкивает и подбрасывает, м/с")] public Vector2 force = new Vector2(9f, 5f);

        [Header("Вид")]
        [Tooltip("Призрак и его следы, один плоский цвет. Нейтральный нарочно: эффект общий для всех персонажей")] public Color color = new Color(1.15f, 1.22f, 1.32f);

        private const float Lead = 0.3f, Tail = 0.45f; // сколько движения помним до нажатия и после, с
        private const float Spare = 0.5f;              // столько после нажатия его касания ещё считаются ему
        private const float Window = 0.14f;            // столько виден след удара
        private const int Places = 24;                 // на столько сторон делим круг, когда ищем, где гуще

        /// <summary>Нажатие, которое можно повторить.</summary>
        private sealed class Memory
        {
            public Press Press;
            public float At, Lead; // когда было, в её времени, и за сколько до этого началось движение
            public int Struck;     // скольких задело само, без эффекта
            public bool Hit, Near; // достало врага сразу; перекат и приземление: рядом кто-то был
            public HeroGhosts.Clip Clip;
        }

        /// <summary>Призрак в деле.</summary>
        private sealed class Ghost
        {
            public Memory Of;
            public Vector3 From, At, Way; // где встал, куда бьёт или падает
            public Vector3[] Path;
            public bool Thrown;           // брошенная катана рубит там, куда долетела
            public float Strikes;         // когда бьёт
            public int Left, Cuts;
            public List<(float order, EnemyBody enemy, Vector3 way)> Found;
        }

        public Echo() => counts = new[] { 2, 3, 4, 6, 8 };

        public override string Name => "Эхо";
        public override string Line => "Увернись, и призраки повторят серию";
        public override string Word(int count) => Words.Many(count, "нажатие", "нажатия", "нажатий");

        [NonSerialized] private List<Memory> past;
        [NonSerialized] private List<Ghost> ghosts;

        // ───────── Помнит ─────────

        internal override void Pressed(PlayerEffects owner, Press press)
        {
            past ??= new List<Memory>();
            var memory = new Memory { Press = press, Hit = press.First != null, At = owner.Beat, Lead = press.IsStrip ? Mathf.Clamp(press.Took, 0.1f, 0.8f) : Lead };
            if (press.IsWide) memory.Near = owner.HasNear(press, blade);
            past.Add(memory);
        }

        internal override void Touched(PlayerEffects owner, int victims)
        {
            if (past == null || past.Count == 0 || victims <= 0) return;
            Memory last = past[past.Count - 1];
            if (owner.Beat - last.At > Spare || last.Press.IsStrip || last.Press.Key == PressKey.Jump) return;
            // Пули бьют каждая своего, а клинок за один удар проходит по тем же врагам дважды.
            last.Struck = last.Press.Key == PressKey.Shot ? last.Struck + victims : Mathf.Max(last.Struck, victims);
        }

        /// <summary>Нажатие кого-то задело. Перекат и приземление сами никого не бьют, поэтому без эффекта на кнопке повторять в них нечего.</summary>
        private static bool Counts(PlayerEffects owner, Memory memory) => memory.Hit || memory.Struck > 0 || (memory.Near && owner.IsSet(memory.Press.Key));

        internal override void Step(PlayerEffects owner, int count, float dt)
        {
            if (ghosts != null)
                for (int i = 0; i < ghosts.Count;)
                    if (Play(owner, ghosts[i])) i++;
                    else ghosts.RemoveAt(i);
            if (past == null) return;
            float now = owner.Beat;
            for (int i = 0; i < past.Count;)
            {
                Memory memory = past[i];
                bool stale = count <= 0 || (now - memory.At > Spare && !Counts(owner, memory));
                if (stale || past.Count > counts[counts.Length - 1] + 4) // с запасом: из самых свежих часть ещё может не засчитаться
                {
                    if (memory.Clip != null) owner.Ghosts.Drop(memory.Clip);
                    past.RemoveAt(i);
                    continue;
                }
                if (memory.Clip == null && now - memory.At >= Tail) memory.Clip = Cut(owner, memory);
                i++;
            }
        }

        private static HeroGhosts.Clip Cut(PlayerEffects owner, Memory memory) => owner.Ghosts?.Cut(memory.At - memory.Lead, memory.At + Tail);

        internal override void Clear()
        {
            past?.Clear();
            ghosts?.Clear();
        }

        // ───────── Повторяет ─────────

        internal override void Slipped(PlayerEffects owner, int count)
        {
            if (past == null || count <= 0) return;
            var chosen = new List<Memory>(); // последние первыми
            for (int i = past.Count - 1; i >= 0; i--)
                if (chosen.Count < count && Counts(owner, past[i])) chosen.Add(past[i]);
                else if (past[i].Clip != null) owner.Ghosts.Drop(past[i].Clip);
            past.Clear();
            if (chosen.Count == 0) return;
            ghosts ??= new List<Ghost>();
            Vector3 here = owner.Foot(owner.transform.position + Vector3.up * 0.3f, owner.transform.position);
            List<Vector3> ways = Ways(owner, here, chosen.Count);
            for (int i = 0; i < chosen.Count; i++) ghosts.Add(Send(owner, chosen[i], here, ways[i]));
            owner.Report(this, chosen.Count);
        }

        /// <summary>Стороны для призраков: самые густые, но не ближе друг к другу, чем позволяет их число.</summary>
        private List<Vector3> Ways(PlayerEffects owner, Vector3 here, int amount)
        {
            var spots = new List<Vector3>();
            owner.Around(here, sight, spots);
            var crowd = new float[Places];
            foreach (Vector3 spot in spots)
            {
                Vector3 to = Flat(spot - here);
                float far = to.magnitude;
                if (far < 0.1f) continue;
                float at = Mathf.Atan2(to.x, to.z) / (2f * Mathf.PI) * Places, worth = 1f - 0.6f * far / sight;
                for (int side = -1; side <= 1; side++) crowd[((Mathf.RoundToInt(at) + side) % Places + Places) % Places] += side == 0 ? worth : worth * 0.5f;
            }
            var taken = new List<int>();
            for (float apart = Mathf.Min(Places * 0.85f / amount, Places / 6f); taken.Count < amount; apart *= 0.5f)
                while (taken.Count < amount)
                {
                    int best = -1;
                    for (int i = 0; i < Places; i++)
                    {
                        if (best >= 0 && crowd[i] <= crowd[best]) continue;
                        if (!taken.Exists(t => Mathf.Min(Mathf.Abs(t - i), Places - Mathf.Abs(t - i)) < apart)) best = i;
                    }
                    if (best < 0) break;
                    taken.Add(best);
                }
            return taken.ConvertAll(t => Quaternion.Euler(0f, 360f * t / Places, 0f) * Vector3.forward);
        }

        private Ghost Send(PlayerEffects owner, Memory memory, Vector3 here, Vector3 way)
        {
            Press press = memory.Press;
            Quaternion turn = Quaternion.AngleAxis(Vector3.SignedAngle(press.Way, way, Vector3.up), Vector3.up);
            var ghost = new Ghost { Of = memory, Way = way, Strikes = owner.Beat + after, Left = Mathf.Max(memory.Struck, memory.Hit ? 1 : 0) };
            ghost.From = Reach(owner, here, way, step);
            Vector3 pivot = press.From, to = ghost.From;
            if (press.IsStrip)
            {
                pivot = press.Path[0];
                to = ghost.From = here;
                ghost.Path = Array.ConvertAll(press.Path, p => here + turn * (p - pivot));
                ghost.At = ghost.Path[ghost.Path.Length - 1];
            }
            else if (press.IsWide)
            {
                pivot = press.At;
                to = ghost.At = Reach(owner, here, way, hop);
            }
            else
            {
                float far = Flat(press.At - press.From).magnitude;
                ghost.Thrown = press.Key == PressKey.Attack && far > blade;
                ghost.At = ghost.Thrown ? Reach(owner, here, way, far) : ghost.From;
            }
            HeroGhosts.Clip clip = memory.Clip ?? Cut(owner, memory); // нажала только что: сколько успела, столько и повторит
            // Перекат призрак начинает сразу, остальные в миг удара приходят в ту же позу, в которой была она.
            float at = press.IsStrip ? memory.At - memory.Lead : memory.At, when = press.IsStrip ? owner.Beat : ghost.Strikes;
            if (clip != null) owner.Ghosts.Play(clip, owner.Beat, at, when, pivot, to, turn);
            return ghost;
        }

        /// <summary>Место на земле в этой стороне. Стена или обрыв — ближе.</summary>
        private static Vector3 Reach(PlayerEffects owner, Vector3 here, Vector3 way, float far)
        {
            for (; far > 0.3f; far *= 0.5f)
            {
                Vector3 to = here + way * far, floor = owner.Foot(to + Vector3.up, Vector3.positiveInfinity);
                if (!float.IsInfinity(floor.x) && Mathf.Abs(floor.y - here.y) < 2f && !owner.Walled(here + Vector3.up, floor + Vector3.up)) return floor;
            }
            return here;
        }

        /// <summary>Кадр призрака. false — отработал.</summary>
        private bool Play(PlayerEffects owner, Ghost ghost)
        {
            float since = owner.Beat - ghost.Strikes;
            if (since < 0f) return true;
            if (ghost.Found == null) Strike(owner, ghost);
            for (; ghost.Left > 0 && ghost.Found.Count > 0; ghost.Found.RemoveAt(0))
            {
                (float _, EnemyBody enemy, Vector3 way) = ghost.Found[0];
                if (enemy == null || !enemy.IsAlive || enemy.Claim != null) continue; // забрал эффект или другой призрак
                if (!owner.Allow()) break;
                ghost.Left--;
                owner.Hurt(enemy, way, force.x, force.y, 0f, false);
                if (!enemy.IsAlive && !enemy.IsGone && ghost.Of.Press.Key != PressKey.Shot && ghost.Cuts++ < 8) EnemyPieces.Cut(enemy, KatanaFlight.Move, 0, way, force.x, force.y, 0f);
            }
            if (since < Window) Show(owner, ghost, since);
            return since < Window || (ghost.Left > 0 && ghost.Found.Count > 0 && since < 1f);
        }

        /// <summary>Миг удара. Эффект кнопки запускается до урона, как и у неё самой, и только если есть кого бить.</summary>
        private void Strike(PlayerEffects owner, Ghost ghost)
        {
            Press press = ghost.Of.Press;
            ghost.Found = new List<(float, EnemyBody, Vector3)>();
            if (ghost.Left > 0) Find(owner, ghost);
            if (press.IsStrip)
            {
                owner.Repeat(new Press(ghost.Path, ghost.Way) { From = ghost.From, Took = press.Took });
                return;
            }
            EnemyBody first = press.IsWide || ghost.Found.Count == 0 ? null : ghost.Found[0].enemy;
            if (press.IsWide) DustFx.Ring(ghost.At, Vector3.zero, 1.5f);
            else if (first == null) return;
            owner.Repeat(new Press(press.Key, first != null ? first.transform.position : ghost.At, ghost.Way, first) { From = ghost.From });
        }

        /// <summary>Кого достаёт, ближние первыми.</summary>
        private void Find(PlayerEffects owner, Ghost ghost)
        {
            bool shoots = ghost.Of.Press.Key == PressKey.Shot, round = ghost.Thrown || ghost.Of.Press.IsWide;
            Vector3 from = ghost.From, way = ghost.Way, middle = shoots ? from : ghost.At;
            float reach = ghost.Thrown ? blade * 0.7f : blade;
            if (shoots) owner.WakeLine(from, from + way * shot.x, shot.y);
            else owner.Wake(middle, reach);
            foreach (EnemyBody enemy in EnemyBody.All)
            {
                if (!enemy.IsAlive || enemy.Claim != null) continue;
                Vector3 feet = enemy.transform.position, to = Flat(feet - middle);
                float far = to.magnitude;
                if (shoots)
                {
                    float along = Vector3.Dot(to, way);
                    if (along < 0f || along > shot.x || Mathf.Abs(feet.y - from.y) > 4f || (to - way * along).magnitude > shot.y) continue;
                    ghost.Found.Add((along, enemy, way));
                }
                else if (far <= reach && Mathf.Abs(feet.y - middle.y) <= 2.5f && (round || far < 0.5f || Vector3.Angle(way, to) <= arc * 0.5f))
                    ghost.Found.Add((far, enemy, far > 0.05f ? to / far : way));
            }
            ghost.Found.Sort((a, b) => a.order.CompareTo(b.order));
        }

        private static Vector3 Flat(Vector3 way) => new Vector3(way.x, 0f, way.z);

        private void Show(PlayerEffects owner, Ghost ghost, float since)
        {
            float fade = 1f - Mathf.Clamp01(since / Window);
            Press press = ghost.Of.Press;
            if (press.Key == PressKey.Shot)
            {
                Vector3 muzzle = ghost.From + Vector3.up * 1.35f + ghost.Way * 0.7f;
                float far = ghost.Found.Count > 0 ? shot.x * 0.6f : shot.x;
                owner.View.Streak(color, muzzle + ghost.Way * far, muzzle, 0.42f * fade);
            }
            else if (press.Key == PressKey.Attack)
            {
                float ahead = Mathf.Atan2(ghost.Way.z, ghost.Way.x) * Mathf.Rad2Deg, sweep = ghost.Thrown ? 340f : arc;
                owner.View.Arc(color, ghost.At + Vector3.up * 1.2f, ghost.Thrown ? 1.8f : 2.7f, ahead + sweep * 0.5f, -sweep, 0.5f * fade, 0f);
            }
            else if (!press.IsStrip)
                for (int i = 0; i < 9; i++)
                {
                    Vector3 way = Quaternion.Euler(0f, i * 40f, 0f) * ghost.Way;
                    owner.View.Streak(color, ghost.At + way * (3.4f - 2f * fade) + Vector3.up * 0.9f, ghost.At + way * 0.8f + Vector3.up * 0.3f, 0.3f * fade);
                }
            else
                for (int i = -1; i <= 1; i++)
                {
                    Vector3 aside = Vector3.Cross(Vector3.up, ghost.Way) * (0.45f * i) + Vector3.up * (1.1f + 0.35f * (i + 1));
                    owner.View.Streak(color, ghost.Path[0] + aside, ghost.At + aside, 0.14f * fade);
                }
        }
    }
}
