using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace Musou
{
    public enum CrowdMood : byte
    {
        /// <summary>Идёт к игроку.</summary>
        Chase,
        /// <summary>Впереди затор: топает в обход.</summary>
        Sidle,
        /// <summary>Стоит и ждёт места.</summary>
        Wait,
    }

    /// <summary>Один враг толпы. Объекта в сцене у него нет, это просто запись в массиве.</summary>
    public struct CrowdAgent
    {
        /// <summary>Стопы, в мире.</summary>
        public float3 Pos;
        /// <summary>Куда смотрит, радианы, как у transform.eulerAngles.y.</summary>
        public float Yaw;
        /// <summary>С какой скоростью он движется на самом деле, м/с. По ней идут ноги.</summary>
        public float Speed;
        /// <summary>С какой скоростью он пытается идти, м/с.</summary>
        public float Walk;
        /// <summary>Вертикальная скорость, когда сорвался с края. На земле ноль.</summary>
        public float Fall;
        /// <summary>Личное число от 0 до 1: из него рост, скорость, привычка заходить сбоку, раскачка.</summary>
        public float Seed;
        /// <summary>Сколько секунд ещё держится нынешнее настроение.</summary>
        public float Timer;
        /// <summary>Место в клипе, от 0 до 1.</summary>
        public float Phase;
        public int Node;
        public int Id;
        public CrowdMood Mood;
        /// <summary>1 — играет Run, 0 — Idle.</summary>
        public byte Running;
        /// <summary>1 — между ним и игроком ровное место, можно идти напрямик.</summary>
        public byte Direct;
        /// <summary>1 — пришёл, куда мог: до игрока рукой подать или впереди стоят такие же.</summary>
        public byte Settled;
        public sbyte Side;
        /// <summary>1 — бежит быстрее, чем умеют ноги клипа: тело едет плавно, по тактам меняется только поза.</summary>
        public byte Glides;
        /// <summary>Вылезает: номер клипа появления плюс один. 0 — уже вылез. Phase в это время идёт по этому клипу.</summary>
        public byte Birth;
        /// <summary>Сколько здоровья осталось.</summary>
        public byte Health;
        /// <summary>Врагом сейчас управляет удар, а не толпа. 1 — ещё на ногах, 2 — летит или лежит, об него не спотыкаются.</summary>
        public byte Held;
        /// <summary>Где, как повёрнут и на каком месте клипа его сейчас рисуют. Меняется раз в такт, вместе: стопы не едут.</summary>
        public float3 ShownPos;
        public float ShownYaw, ShownPhase;
        /// <summary>Сдвиг такта от 0 до 1, у каждого свой.</summary>
        public float Beat;

        /// <summary>Показать его таким, какой он сейчас есть.</summary>
        public void Show()
        {
            ShownPos = Pos;
            ShownYaw = Yaw;
            ShownPhase = Phase;
        }

        /// <summary>Свой темп появления, чтобы пачка не лезла строем.</summary>
        public float BirthRate => 0.85f + math.frac(Seed * 5.31f) * 0.4f;
        public float Scale => 0.94f + math.frac(Seed * 7.13f) * 0.14f;
    }

    /// <summary>Характер базового врага. Все цифры крутятся в инспекторе прямо во время игры.</summary>
    [Serializable]
    public struct CrowdNature
    {
        [Tooltip("Средняя скорость, м/с. Клип бега сделан под 2,05 м/с, выше ноги просто перебирают чаще")] public float speed;
        [Range(0f, 0.6f), Tooltip("Насколько враги разные по скорости: 0,25 это от −25% до +25%")] public float speedSpread;
        [Tooltip("Во сколько раз быстрее догоняют издалека")] public float rush;
        [Tooltip("С какого расстояния начинают спешить, м")] public float rushFrom;
        [Tooltip("Разгон, м/с за секунду: меньше — тяжелее")] public float acceleration;
        [Tooltip("Поворот, градусов в секунду: меньше — неуклюжее")] public float turnSpeed;
        [Tooltip("Через сколько секунд доходит, что игрок ушёл: от и до")] public Vector2 reaction;
        [Range(0f, 80f), Tooltip("Насколько широко расходятся, заходя с боков, градусы")] public float fan;
        [Range(0f, 40f), Tooltip("Насколько их мотает на ходу, градусы")] public float sway;
        [Tooltip("На каком расстоянии от игрока останавливаются первые ряды: от и до, м")] public Vector2 stopDistance;
        [Tooltip("Радиус тела в толкотне, м")] public float radius;
        [Tooltip("Ближе этого игрок их расталкивает, м")] public float playerRadius;

        public static CrowdNature Default => new CrowdNature
        {
            speed = 2.9f, speedSpread = 0.25f, rush = 1.5f, rushFrom = 24f, acceleration = 5f, turnSpeed = 200f,
            reaction = new Vector2(0.1f, 0.7f), fan = 50f, sway = 11f, stopDistance = new Vector2(1.25f, 1.9f), radius = 0.42f, playerRadius = 0.8f,
        };

        /// <summary>
        /// Тот же характер, но толпа в times раз быстрее. Разгон, поворот и сообразительность растут вместе со скоростью, иначе враги
        /// нарезали бы круги вокруг цели. Разброс и спешка издалека в м/с остаются прежними: никто не вырывается далеко вперёд остальных.
        /// </summary>
        public CrowdNature Hurried(float times)
        {
            CrowdNature quick = this;
            if (times == 1f) return quick;
            quick.speed *= times;
            quick.acceleration *= times;
            quick.turnSpeed *= times;
            quick.speedSpread /= times;
            quick.rush = 1f + (rush - 1f) / times;
            quick.reaction /= times;
            return quick;
        }
    }

    /// <summary>Раскладывает толпу по клеткам, чтобы каждый искал соседей только рядом с собой.</summary>
    [BurstCompile]
    public struct CrowdSortJob : IJob
    {
        public const float Cell = 1.25f;

        public int Count;
        public float2 Min;
        public int2 Size;
        [ReadOnly] public NativeArray<CrowdAgent> Agents;
        /// <summary>Начало клетки в Neighbours, на одну запись длиннее числа клеток.</summary>
        public NativeArray<int> Starts;
        /// <summary>Место и номер врага, рядом лежат те, кто рядом стоит.</summary>
        [WriteOnly] public NativeArray<CrowdNeighbour> Neighbours;

        public static int2 CellAt(float2 p, float2 min, int2 size) => math.clamp((int2)math.floor((p - min) / Cell), 0, size - 1);

        public void Execute()
        {
            for (int i = 0; i < Starts.Length; i++) Starts[i] = 0;
            for (int i = 0; i < Count; i++) Starts[Index(i) + 1]++;
            for (int i = 1; i < Starts.Length; i++) Starts[i] += Starts[i - 1];
            for (int i = Count - 1; i >= 0; i--)
            {
                // Счётчик следующей клетки пятится к своему началу и в конце стоит ровно на нём.
                int cell = Index(i), slot = --Starts[cell + 1];
                CrowdAgent a = Agents[i];
                Neighbours[slot] = new CrowdNeighbour { Pos = a.Pos, Going = new float2(math.sin(a.Yaw), math.cos(a.Yaw)) * a.Walk, Index = i, Settled = a.Settled, Down = a.Held > 1 ? 1 : 0 };
            }
            // Теперь Starts[c + 1] это начало клетки c: сдвигаем, чтобы было просто Starts[c].
            for (int i = 0; i < Starts.Length - 1; i++) Starts[i] = Starts[i + 1];
            Starts[Starts.Length - 1] = Count;
        }

        private int Index(int agent)
        {
            int2 cell = CellAt(Agents[agent].Pos.xz, Min, Size);
            return cell.y * Size.x + cell.x;
        }
    }

    public struct CrowdNeighbour
    {
        public float3 Pos;
        /// <summary>Куда и как быстро он сейчас идёт, м/с.</summary>
        public float2 Going;
        public int Index;
        public int Settled, Down;
    }

    /// <summary>
    /// Один шаг толпы. Каждый решает сам за себя: дорогу берёт из общей карты, соседей видит только вплотную.
    /// Кольцо вокруг игрока, заторы и обход с боков получаются из этих простых правил.
    /// </summary>
    [BurstCompile]
    public struct CrowdSteerJob : IJobParallelFor
    {
        private const float Sight = 1.15f, Gravity = 25f;
        private const float Stride = 0.4f; // длиннее этого шаг делится на части, м: клетка карты 0,5, и через угол проскакивать нельзя
        private const int MostStrides = 4;
        public const float MostRunRate = 2.6f; // быстрее клип бега не крутим: ноги начинают мельтешить

        public CrowdGrid Grid;
        public CrowdNature Nature;
        /// <summary>Под уровнем пустота, и в неё можно свалиться.</summary>
        public bool Abyss;
        public float3 Player;
        /// <summary>Во сколько раз толпа сейчас быстрее обычного и куда бежит игрок, м/с. Второе нужно только разогнанной толпе.</summary>
        public float Haste;
        public float2 PlayerGoing;
        public float DeltaTime, Time;
        public int Frame;
        public float2 SortMin;
        public int2 SortSize;
        public float RunLength, IdleLength, RunClipSpeed;
        /// <summary>Такты поз до этого кадра и сейчас, см. EnemyFrames.</summary>
        public float TickFrom, TickTo;
        public bool Smooth;

        [ReadOnly] public NativeArray<float> Floor;
        [ReadOnly] public NativeArray<ushort> Links;
        [ReadOnly] public NativeArray<int> Cost;
        [ReadOnly] public NativeArray<int> Starts;
        [ReadOnly] public NativeArray<CrowdNeighbour> Neighbours;
        /// <summary>С какого места продолжить другой клип, чтобы поза не прыгнула.</summary>
        [ReadOnly] public NativeArray<float> RunToIdle, IdleToRun;
        [ReadOnly] public NativeArray<EnemyCrowdBake.Birth> Births;
        [ReadOnly] public NativeArray<CrowdAgent> Agents;
        [WriteOnly] public NativeArray<CrowdAgent> Next;

        public void Execute(int index)
        {
            CrowdAgent a = Agents[index];
            if (a.Held != 0)
            {
                Next[index] = a;
                return;
            }
            byte birth = a.Birth, running = a.Running;
            if (a.Birth != 0)
            {
                Emerge(ref a);
                if (Smooth || birth != a.Birth || Ticks(a.Beat)) a.Show();
                Next[index] = a;
                return;
            }
            var random = Random.CreateFromIndex((uint)(a.Id * 7919 + Frame));
            float2 p = a.Pos.xz, toPlayer = Player.xz - p;
            float distance = math.length(toPlayer);
            float2 straight = distance > 0.001f ? toPlayer / distance : new float2(0f, 1f);

            // Дорогу напрямик проверяем по очереди, раз в восемь кадров: чаще незачем.
            if ((index + Frame & 7) == 0) a.Direct = (byte)(distance < 32f && CanWalkStraight(a.Node, p) ? 1 : 0);
            float2 way = Way(a, straight, distance, out bool nearest);

            float2 push = Look(index, a, p, way, out bool queueAhead, out float pace, out float crowdSide);
            float stop = math.lerp(Nature.stopDistance.x, Nature.stopDistance.y, a.Seed);
            bool nowhereCloser = nearest && (Cost[a.Node] < EnemyCrowdField.Far || (!Abyss && a.Speed < 0.3f));
            // Разогнанная толпа за убегающим не встаёт: иначе, догнав, она каждый раз отставала бы снова.
            float flees = Haste > 1f ? math.max(math.dot(PlayerGoing, straight), 0f) : 0f;
            a.Settled = (byte)((flees < 2f && distance < stop + (a.Settled != 0 ? 0.45f : 0f)) || nowhereCloser || (queueAhead && distance < 30f) ? 1 : 0);

            Decide(ref a, ref random, distance, stop, crowdSide);
            // Тормозить начинает заранее, чтобы на такой скорости не влететь в игрока.
            if (Haste > 1f && a.Direct != 0) pace = math.min(pace, flees + 1f + math.sqrt(4f * Nature.acceleration * math.max(distance - stop, 0f)));
            float2 heading = Steer(ref a, way, straight, distance, pace);

            float2 before = p;
            float2 step = heading * (a.Walk * DeltaTime) + Shove(a, push, straight, distance);
            float length = math.length(step);
            int strides = math.clamp((int)math.ceil(length / Stride), 1, MostStrides);
            if (length > Stride * strides) step *= Stride * strides / length;
            for (int i = 0; i < strides; i++) Move(ref a, ref p, step / strides);
            a.Pos.xz = p;
            Stand(ref a, p);

            a.Speed = math.lerp(a.Speed, math.distance(before, p) / DeltaTime, 1f - math.exp(-10f * DeltaTime));
            Animate(ref a);
            a.Glides = (byte)(a.Running != 0 && a.Speed > RunClipSpeed * MostRunRate ? 1 : 0);
            if (Smooth || running != a.Running || Ticks(a.Beat)) a.Show(); // другой клип показываем сразу: место в старом ему не подходит
            else if (a.Glides != 0)
            {
                // За такт пробегает почти метр: рывками это рябит.
                a.ShownPos = a.Pos;
                a.ShownYaw = a.Yaw;
            }
            Next[index] = a;
        }

        private bool Ticks(float beat) => math.floor(TickTo + beat) != math.floor(TickFrom + beat);

        /// <summary>Пока лезет, никуда не идёт. Вылез — оглядывается и вливается в толпу.</summary>
        private void Emerge(ref CrowdAgent a)
        {
            EnemyCrowdBake.Birth birth = Births[a.Birth - 1];
            a.Phase += DeltaTime * a.BirthRate / birth.length;
            if (a.Phase < 0.94f) return;
            a.Birth = 0;
            a.Phase = birth.toIdle;
            a.Mood = CrowdMood.Wait;
            a.Timer = a.Seed * 0.5f;
        }

        /// <summary>
        /// Куда хочется идти: напрямик веером или по карте вокруг препятствий.
        /// nearest: ближе к игроку уже не подойти, он на скале или за стеной.
        /// </summary>
        private float2 Way(in CrowdAgent a, float2 straight, float distance, out bool nearest)
        {
            nearest = false;
            float lean = a.Seed * 2f - 1f;
            float sway = math.radians(Nature.sway) * math.sin(Time * (0.8f + a.Seed) + a.Seed * 40f) * math.saturate(distance * 0.2f);
            if (a.Direct == 0) return Rotate(DownThePath(a.Node, straight, out nearest), sway);

            // Издалека каждый забирает в свою сторону, вблизи все сходятся: толпа не вытягивается в колонну, а обхватывает.
            float fan = math.radians(Nature.fan) * lean * math.smoothstep(2.5f, 14f, distance);
            float2 way = Rotate(straight, fan + sway);
            int2 cell = Grid.CellOf(a.Node), ahead = Grid.CellAt(a.Pos.xz + way * Grid.Cell * 1.5f);
            bool open = ahead.Equals(cell) || Grid.Next(a.Node, CrowdGrid.Side(ahead - cell), Links) >= 0;
            return open ? way : straight;
        }

        private float2 DownThePath(int node, float2 straight, out bool nearest)
        {
            int cost = Cost[node];
            nearest = true;
            if (cost >= EnemyCrowdField.Far) return straight;
            float2 sum = 0f, best = straight;
            int lowest = cost;
            for (int side = 0; side < 8; side++)
            {
                int next = Grid.Next(node, side, Links);
                if (next < 0 || Cost[next] >= cost) continue;
                nearest = false;
                float2 direction = math.normalize((float2)CrowdGrid.Offset(side));
                sum += direction * ((cost - Cost[next]) / ((side & 1) == 0 ? 10f : 14f));
                if (Cost[next] >= lowest) continue;
                lowest = Cost[next];
                best = direction;
            }
            return math.lengthsq(sum) > 0.01f ? math.normalize(sum) : best;
        }

        private bool CanWalkStraight(int node, float2 from)
        {
            float2 to = Player.xz - from;
            int steps = (int)(math.length(to) / (Grid.Cell * 0.9f)) + 1;
            int2 cell = Grid.CellOf(node);
            for (int i = 1; i <= steps; i++)
            {
                int2 next = Grid.CellAt(from + to * ((float)i / steps));
                if (next.Equals(cell)) continue;
                int moved = Grid.Next(node, CrowdGrid.Side(next - cell), Links);
                if (moved < 0 || math.abs(Floor[moved] - Floor[node]) > Grid.Step) return false;
                node = moved;
                cell = next;
            }
            return math.abs(Floor[node] - Player.y) < 6f;
        }

        /// <summary>
        /// Соседи вплотную: на сколько вытолкнуть из них, стоит ли кто-то впереди
        /// и с какой скоростью можно идти, чтобы не упереться в чужую спину.
        /// </summary>
        private float2 Look(int index, in CrowdAgent a, float2 p, float2 way, out bool queueAhead, out float pace, out float crowdSide)
        {
            float2 push = 0f, nose = new float2(math.sin(a.Yaw), math.cos(a.Yaw));
            queueAhead = false;
            pace = 100f;
            crowdSide = 0f;
            float body = Nature.radius * 2f;
            int2 center = CrowdSortJob.CellAt(p, SortMin, SortSize);
            int2 low = math.max(center - 1, 0), high = math.min(center + 1, SortSize - 1);
            for (int z = low.y; z <= high.y; z++)
            {
                // Клетки одного ряда лежат подряд, поэтому три клетки читаются одним куском.
                int row = z * SortSize.x;
                for (int i = Starts[row + low.x], end = Starts[row + high.x + 1]; i < end; i++)
                {
                    CrowdNeighbour other = Neighbours[i];
                    float2 offset = p - other.Pos.xz;
                    float square = math.lengthsq(offset);
                    if (square > CrowdSortJob.Cell * CrowdSortJob.Cell || other.Index == index || other.Down != 0 || math.abs(other.Pos.y - a.Pos.y) > 1.4f) continue;
                    float distance = math.sqrt(square);
                    float2 away = distance > 0.001f ? offset / distance : Rotate(new float2(0f, 1f), index);
                    if (distance < body) push += away * (body - distance);
                    float ahead = -math.dot(away, way);
                    if (ahead > 0.6f && distance < Sight && other.Settled != 0) queueAhead = true;
                    if (-math.dot(away, nose) > 0.75f)
                    {
                        // Идущего впереди подпирает, до стоящего не доходит.
                        float gap = distance - body * (other.Settled != 0 ? 1f : 0.85f);
                        pace = math.min(pace, math.max(math.dot(other.Going, nose), other.Settled != 0 ? 0f : 0.8f) + math.max(gap, 0f) * 8f);
                    }
                    if (ahead > -0.3f) crowdSide += math.sign(way.x * away.y - way.y * away.x);
                }
            }
            return push;
        }

        private void Decide(ref CrowdAgent a, ref Random random, float distance, float stop, float crowdSide)
        {
            a.Timer -= DeltaTime;
            bool settled = a.Settled != 0;
            switch (a.Mood)
            {
                case CrowdMood.Chase:
                    if (!settled) break;
                    // Упёрся в чужие спины: часть топает в обход, остальные тупо ждут.
                    if (distance > stop + 0.8f && random.NextFloat() < 0.55f) Sidle(ref a, ref random, crowdSide);
                    else Wait(ref a, ref random);
                    break;
                case CrowdMood.Sidle:
                    if (!settled) a.Mood = CrowdMood.Chase;
                    else if (a.Timer < 0f) Wait(ref a, ref random);
                    break;
                default:
                    if (settled)
                    {
                        if (a.Timer < 0f && distance > stop + 0.8f && random.NextFloat() < 0.35f) Sidle(ref a, ref random, crowdSide);
                        else if (a.Timer < 0f) Wait(ref a, ref random);
                    }
                    else
                    {
                        // Место освободилось, но доходит это не сразу.
                        float reaction = math.lerp(Nature.reaction.x, Nature.reaction.y, a.Seed);
                        if (a.Timer > reaction) a.Timer = reaction * random.NextFloat(0.5f, 1f);
                        if (a.Timer < 0f) a.Mood = CrowdMood.Chase;
                    }
                    break;
            }
        }

        private static void Wait(ref CrowdAgent a, ref Random random)
        {
            a.Mood = CrowdMood.Wait;
            a.Timer = random.NextFloat(0.8f, 2.6f);
        }

        private static void Sidle(ref CrowdAgent a, ref Random random, float crowdSide)
        {
            a.Mood = CrowdMood.Sidle;
            a.Timer = random.NextFloat(0.7f, 1.8f);
            // Туда, где соседей меньше; поровну — в свою любимую сторону.
            a.Side = (sbyte)(crowdSide > 0.5f ? 1 : crowdSide < -0.5f ? -1 : a.Seed > 0.5f ? 1 : -1);
        }

        /// <summary>Поворачивает тело и меняет скорость. Идёт он только туда, куда смотрит.</summary>
        private float2 Steer(ref CrowdAgent a, float2 way, float2 straight, float distance, float pace)
        {
            float wanted = 0f, turn = math.radians(Nature.turnSpeed);
            float own = Nature.speed * (1f + (math.frac(a.Seed * 3.77f) * 2f - 1f) * Nature.speedSpread);
            float2 look = way;
            if (a.Mood == CrowdMood.Chase)
            {
                wanted = own * math.lerp(1f, Nature.rush, math.smoothstep(Nature.rushFrom, Nature.rushFrom + 10f, distance));
            }
            else if (a.Mood == CrowdMood.Sidle)
            {
                wanted = own * 0.6f;
                look = math.normalizesafe(new float2(-way.y, way.x) * a.Side + way * 0.12f, way);
            }
            else
            {
                look = a.Direct != 0 ? straight : way;
                turn *= 0.6f;
            }

            float off = Delta(a.Yaw, math.atan2(look.x, look.y));
            // Стоя на месте, за каждым шагом игрока не крутится: ждёт, пока не придётся всерьёз.
            if (a.Mood != CrowdMood.Wait || math.abs(off) > 0.35f || a.Walk > 0.3f)
                a.Yaw = Wrap(a.Yaw + math.clamp(off, -turn * DeltaTime, turn * DeltaTime));
            wanted *= math.max(0.2f, math.cos(math.min(math.abs(off), 1.5f)));
            wanted = math.min(wanted, pace);
            float rate = wanted > a.Walk ? Nature.acceleration : Nature.acceleration * 2f;
            a.Walk += math.clamp(wanted - a.Walk, -rate * DeltaTime, rate * DeltaTime);
            return new float2(math.sin(a.Yaw), math.cos(a.Yaw));
        }

        /// <summary>Толкотня: соседи расходятся мягко, игрок расталкивает сразу.</summary>
        private float2 Shove(in CrowdAgent a, float2 push, float2 straight, float distance)
        {
            // Стоящий терпит лёгкое касание, иначе плотная толпа всё время дрожит.
            float weight = math.length(push), patience = a.Mood == CrowdMood.Wait ? 0.06f : 0.01f;
            float2 shove = weight > patience ? push * ((weight - patience) / weight) * 0.5f * (1f - math.exp(-20f * DeltaTime)) : 0f;
            float most = 3f * DeltaTime, length = math.length(shove);
            if (length > most) shove *= most / length;

            float overlap = Nature.playerRadius - distance;
            if (overlap > 0f && math.abs(Player.y - a.Pos.y) < 1.7f) shove -= straight * math.min(overlap, 10f * DeltaTime);
            return shove;
        }

        private void Move(ref CrowdAgent a, ref float2 p, float2 step)
        {
            float2 to = p + step;
            if (TryEnter(ref a, to)) p = to;
            else if (TryEnter(ref a, new float2(to.x, p.y))) p.x = to.x; // вдоль стены
            else if (TryEnter(ref a, new float2(p.x, to.y))) p.y = to.y;
        }

        private bool TryEnter(ref CrowdAgent a, float2 to)
        {
            int2 cell = Grid.CellOf(a.Node), next = Grid.CellAt(to);
            if (next.Equals(cell)) return true;
            int node = Grid.Next(a.Node, CrowdGrid.Side(next - cell), Links);
            if (node < 0) return Abyss && StepOff(ref a, next);
            // С края прыгает, только если внизу до игрока ближе. Столкнуть его туда соседи не могут.
            if (Floor[a.Node] - Floor[node] > Grid.Step && Cost[node] >= Cost[a.Node]) return false;
            a.Node = node;
            return true;
        }

        /// <summary>До игрока дороги нет, он на другом куске, а впереди пустота: шагает прямо в неё.</summary>
        private bool StepOff(ref CrowdAgent a, int2 next)
        {
            if (Cost[a.Node] < EnemyCrowdField.Far) return false;
            int first = Grid.First(next);
            for (int i = first; i < first + CrowdGrid.Layers; i++)
                if (Floor[i] > CrowdGrid.NoFloor) return false;
            a.Node = first;
            return true;
        }

        /// <summary>Держит стопы на полу, а сорвавшегося роняет.</summary>
        private void Stand(ref CrowdAgent a, float2 p)
        {
            float floor = SmoothFloor(a.Node, p);
            if (a.Pos.y > floor + Grid.Step || a.Fall < 0f)
            {
                a.Fall -= Gravity * DeltaTime;
                a.Pos.y += a.Fall * DeltaTime;
                if (a.Pos.y > floor) return;
                a.Pos.y = floor;
                a.Fall = 0f;
                a.Walk = 0f; // приземлился и на миг застыл
                return;
            }
            a.Pos.y = math.lerp(a.Pos.y, floor, 1f - math.exp(-16f * DeltaTime));
        }

        private float SmoothFloor(int node, float2 p)
        {
            float2 offset = (p - Grid.Center(Grid.CellOf(node))) / Grid.Cell;
            float here = Floor[node];
            float x = Beside(node, offset.x > 0f ? 0 : 4, here), z = Beside(node, offset.y > 0f ? 2 : 6, here);
            float2 t = math.saturate(math.abs(offset));
            return here + (x - here) * t.x + (z - here) * t.y;
        }

        private float Beside(int node, int side, float here)
        {
            int next = Grid.Next(node, side, Links);
            return next >= 0 && math.abs(Floor[next] - here) <= Grid.Step ? Floor[next] : here;
        }

        private void Animate(ref CrowdAgent a)
        {
            bool moving = a.Running != 0 ? a.Speed > 0.35f || a.Walk > 0.35f : a.Speed > 0.6f || a.Walk > 0.6f;
            if (moving != (a.Running != 0))
            {
                NativeArray<float> match = moving ? IdleToRun : RunToIdle;
                a.Phase = match[math.min((int)(a.Phase * match.Length), match.Length - 1)];
                a.Running = (byte)(moving ? 1 : 0);
            }
            float rate = moving ? RunRate(a.Speed, RunClipSpeed) / RunLength : (0.85f + a.Seed * 0.3f) / IdleLength;
            a.Phase = math.frac(a.Phase + rate * DeltaTime);
        }

        /// <summary>Темп клипа бега под настоящую скорость, чтобы стопы не скользили.</summary>
        public static float RunRate(float speed, float clipSpeed) => math.clamp(speed / clipSpeed, 0.45f, MostRunRate);

        private static float2 Rotate(float2 v, float angle)
        {
            math.sincos(angle, out float s, out float c);
            return new float2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        private static float Wrap(float angle) => angle - math.floor((angle + math.PI) / (2f * math.PI)) * 2f * math.PI;
        private static float Delta(float from, float to) => Wrap(to - from);
    }
}
