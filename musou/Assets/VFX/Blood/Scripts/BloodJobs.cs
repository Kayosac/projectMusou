using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace Musou
{
    // Полёт крови, посчитанный Burst. Ведёт всё BloodSystem, порядок на каждый кадр такой:
    // родить новую (Birth) → сдвинуть и найти тех, кто долетел (Move) → проверить их лучами (физика Unity) → решить, кто где лёг (Answer)
    // → уложить пятна на карту земли (Lay), нарастить следы на стенах (Wall), убрать лишних и собрать данные для видеокарты (Pack).
    // Всё после лучей считается в фоне, пока главный поток возит следы на телах.

    /// <summary>Нить для BloodStrand.shader, расшифровка в BloodCore.hlsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BloodStrandData
    {
        public float4 from, to, pull, push, how;
    }

    /// <summary>Капля для BloodDrop.shader.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BloodDropData
    {
        public float4 place; // xyz место, w радиус
        public float4 way;   // xyz направление, длина = вытянутость; w зерно
    }

    internal struct BloodStrandState
    {
        public float3 from, to, pull, push;
        public float width, seed, gravity, drag, stain, floor, hold, wait, time, life, beads;
        public int wall;  // −1 — стены в эту сторону нет
        public byte dead;
    }

    internal struct BloodDropState
    {
        public float3 at, velocity;
        public float size, gravity, drag, stain, floor, hold, wait, time, seed;
        public int wall;
        public byte dead;
    }

    /// <summary>Стена, до которой кровь может долететь. Считаем её плоскостью, а точное место проверяем лучом уже при ударе.</summary>
    internal struct BloodSide
    {
        public float3 point, normal; // normal ноль — в эту сторону стены нет
    }

    /// <summary>Заказ на рождение: сколько и откуда. Числа выброса уже умножены на общие ручки.</summary>
    internal struct BloodOrder
    {
        public float3 at, offset, line, turn;
        public quaternion facing;
        public float2 spread, speed, thick, size;
        public float radius, blade, span, sweep, whip, gravity, drag, stain, floor, hold, force, scale, dt;
        public int drops, strands, walls;
    }

    /// <summary>Кто-то долетел до пола или стены: просим луч.</summary>
    internal struct BloodAsk
    {
        public float3 at, velocity;
        public float size, stain;
        public int index;
        public byte strand, wall;
    }

    /// <summary>Пятно, которому пора на карту земли. Растущее живёт в списке, пока не дорастёт.</summary>
    internal struct BloodDab
    {
        public float3 at;
        public float floor; // запасная высота, если луч вниз никого не нашёл
        public float turn, kind, half, stretch, amount, seed, time, left;
        public float slice, owed; // slice — сколько секунд роста ждёт следующего слоя
    }

    /// <summary>Капля попала в стену.</summary>
    internal struct BloodWallHit
    {
        public float3 at, normal;
        public float size;
    }

    /// <summary>След на стене. Проектор HDRP с тем же номером трогаем, только когда здесь что-то заметно изменилось.</summary>
    internal struct BloodWallSpot
    {
        public float3 at, normal;
        public float half, run, age, sent;
        public byte used, born, grown;
    }

    internal static class BloodMath
    {
        public const int Sectors = 12;       // во столько сторон щупаем стены вокруг раны
        public const float HoldAt = 0.034f;  // хитстоп ловит кровь через два кадра после удара, уже в полёте

        /// <summary>Общие часы: сначала ждёт своей очереди на дуге, потом летит, через два кадра замирает на хитстоп.</summary>
        public static bool Wait(ref float wait, ref float time, ref float hold, float dt)
        {
            if (wait > 0f)
            {
                wait -= dt;
                if (wait > 0f) return false;
                dt = -wait;
            }
            if (time >= HoldAt && hold > 0f) hold -= dt;
            else time += dt;
            return true;
        }

        public static float3 InSphere(ref Random r) => r.NextFloat3Direction() * math.pow(r.NextFloat(), 1f / 3f);

        /// <summary>Вперёд, повёрнутое на наклон и поворот в градусах. То же, что Quaternion.Euler(x, y, 0) * forward.</summary>
        public static float3 Forward(float x, float y)
        {
            math.sincos(math.radians(x), out float sx, out float cx);
            math.sincos(math.radians(y), out float sy, out float cy);
            return new float3(sy * cx, -sx, cy * cx);
        }
    }

    [BurstCompile]
    internal struct BloodBirthJob : IJob
    {
        [ReadOnly] public NativeArray<BloodOrder> orders;
        [ReadOnly] public NativeArray<BloodSide> sides;
        public NativeArray<BloodDropState> drops;
        public NativeArray<BloodStrandState> strands;
        public NativeArray<int> counts; // 0 капель, 1 нитей
        public int orderCount;
        public uint seed;

        public void Execute()
        {
            var r = new Random(seed);
            int dropCount = counts[0], strandCount = counts[1];
            for (int o = 0; o < orderCount; o++)
            {
                BloodOrder e = orders[o];
                bool swung = e.blade > 0f;
                quaternion aim = math.mul(e.facing, quaternion.Euler(math.radians(e.turn)));
                for (int i = 0; i < e.drops; i++)
                {
                    float part = r.NextFloat();
                    Birth(e, aim, part, ref r, out float3 at, out float3 way);
                    float big = r.NextFloat();
                    big = big * big * big; // много мелких, мало крупных
                    // Крупные летят медленнее: густая голова и длинный мелкий хвост.
                    float speed = math.lerp(e.speed.x, e.speed.y, r.NextFloat()) * (1.1f - 0.35f * big) * e.force;
                    int slot = dropCount < drops.Length ? dropCount++ : r.NextInt(drops.Length);
                    drops[slot] = new BloodDropState
                    {
                        at = at + way * (speed * e.dt * r.NextFloat()), velocity = way * speed,
                        size = math.lerp(e.size.x, e.size.y, big) * e.scale, gravity = e.gravity, drag = e.drag,
                        stain = e.stain, floor = e.floor, hold = e.hold, wait = swung ? part * e.sweep : 0f, seed = r.NextFloat(), wall = SideOf(e.walls, way),
                    };
                }
                for (int i = 0; i < e.strands; i++)
                {
                    float part = r.NextFloat();
                    Birth(e, aim, part, ref r, out float3 at, out float3 way);
                    float3 other = at, otherWay = way;
                    // С клинка кровь сходит лентой вдоль дуги, из раны — жгутом: хвост ещё в теле, голова уже летит.
                    bool ribbon = swung && r.NextFloat() < 0.6f;
                    if (ribbon) Birth(e, aim, math.min(1f, part + r.NextFloat(14f, 38f) / math.max(math.abs(e.span), 1f)), ref r, out other, out otherWay);
                    float speed = math.lerp(e.speed.x, e.speed.y, r.NextFloat()) * e.force;
                    float slow = speed * (ribbon ? r.NextFloat(0.8f, 1.05f) : r.NextFloat(0.35f, 0.8f));
                    float3 pull = way * slow, push = math.lerp(way, otherWay, ribbon ? 0.5f : 0f) * speed + BloodMath.InSphere(ref r) * (speed * 0.07f);
                    float width = math.lerp(e.thick.x, e.thick.y, r.NextFloat() * r.NextFloat()) * e.scale;
                    float length = math.length(other - at) + math.length(push - pull) * 0.25f;
                    int slot = strandCount < strands.Length ? strandCount++ : r.NextInt(strands.Length);
                    strands[slot] = new BloodStrandState
                    {
                        from = at, to = other + push * (e.dt * 0.5f), pull = pull, push = push, width = width, seed = r.NextFloat(),
                        gravity = e.gravity, drag = e.drag, stain = e.stain, floor = e.floor, hold = e.hold,
                        wait = swung ? part * e.sweep : 0f, life = r.NextFloat(0.45f, 0.85f), beads = math.clamp(length / (width * 5f), 4f, 26f), wall = SideOf(e.walls, way),
                    };
                }
            }
            counts[0] = dropCount;
            counts[1] = strandCount;
        }

        /// <summary>Место и направление рождения. part — где на дуге клинка, 0…1.</summary>
        private static void Birth(in BloodOrder e, in quaternion aim, float part, ref Random r, out float3 at, out float3 way)
        {
            float side = r.NextFloat(-1f, 1f) * e.spread.x, rise = r.NextFloat(-1f, 1f) * e.spread.y;
            // По дуге место идёт вместе с клинком, поэтому line превращает виток в спираль.
            float3 place = e.offset + e.line * (e.blade > 0f ? part : r.NextFloat());
            at = e.at + (math.rotate(e.facing, place) + BloodMath.InSphere(ref r) * e.radius) * e.scale;
            if (e.blade <= 0f)
            {
                // Веер в стороны крутим вокруг вертикали: 180 при любом наклоне даёт кольцо, а не колесо.
                way = math.rotate(e.facing, BloodMath.Forward(e.turn.x + rise, e.turn.y + side));
                return;
            }
            math.sincos(math.radians((part - 0.5f) * e.span), out float s, out float c);
            var outward = new float3(s, 0f, c);
            float3 after = new float3(c, 0f, -s) * (e.span < 0f ? -1f : 1f); // куда идёт лезвие
            at += math.rotate(aim, outward) * (e.blade * e.scale);
            quaternion look = quaternion.LookRotationSafe(outward * (1f - e.whip) + after * e.whip, math.up());
            way = math.rotate(aim, math.rotate(look, BloodMath.Forward(rise, side)));
        }

        private int SideOf(int walls, float3 way)
        {
            if (walls < 0) return -1;
            float turn = math.frac(math.atan2(way.x, way.z) / (2f * math.PI) + 1f);
            int i = walls + math.min(BloodMath.Sectors - 1, (int)(turn * BloodMath.Sectors));
            return math.all(sides[i].normal == 0f) ? -1 : i;
        }
    }

    [BurstCompile]
    internal struct BloodMoveJob : IJob
    {
        [ReadOnly] public NativeArray<BloodSide> sides;
        public NativeArray<BloodDropState> drops;
        public NativeArray<BloodStrandState> strands;
        public NativeList<BloodAsk> asks;
        public NativeList<BloodDab> fresh;
        [ReadOnly] public NativeList<BloodDab> falls; // пятна эффектов, которым нужен пол
        [WriteOnly] public NativeArray<RaycastCommand> rays;
        public NativeArray<int> counts; // 0 капель, 1 нитей, 2 лучей
        public PhysicsScene scene;
        public int maxFloor, maxWall;
        public float dt, flood;
        public uint seed;

        public void Execute()
        {
            int dropCount = counts[0], strandCount = counts[1];
            var r = new Random(seed);
            int floors = 0, walls = 0;
            for (int i = 0; i < strandCount; i++)
            {
                BloodStrandState s = strands[i];
                if (BloodMath.Wait(ref s.wait, ref s.time, ref s.hold, dt))
                {
                    float fly = (1f - math.exp(-s.drag * s.time)) / math.max(s.drag, 0.001f), fall = 0.5f * s.gravity * s.time * s.time;
                    float3 middle = (s.from + s.to) * 0.5f + (s.pull + s.push) * (0.5f * fly);
                    middle.y -= fall;
                    if (s.stain > 0f && middle.y < s.floor)
                    {
                        // Легла на землю дорожкой капель, повёрнутой как летела.
                        float3 lies = s.to - s.from + (s.push - s.pull) * fly;
                        float length = math.clamp(math.length(lies.xz), 0.2f, 2.5f), half = math.max(0.05f, s.width * 3f);
                        fresh.Add(new BloodDab { at = new float3(middle.x, s.floor, middle.z), kind = (float)BloodStainKind.Trail, turn = math.atan2(lies.z, lies.x), half = half, stretch = length * 0.5f / half, amount = s.stain * flood, seed = r.NextFloat() });
                        s.stain = 0f;
                    }
                    float lowest = math.max(s.from.y + s.pull.y * fly, s.to.y + s.push.y * fly) - fall;
                    if (s.time > 4f || lowest < s.floor - 0.1f) s.dead = 1;
                    else if (Behind(s.wall, middle)) AskWall(ref s.wall, ref s.dead, middle, (s.pull + s.push) * 0.5f, s.width * 1.6f, s.stain, i, 1, ref walls);
                }
                strands[i] = s;
            }
            for (int i = 0; i < dropCount; i++)
            {
                BloodDropState d = drops[i];
                float before = d.time;
                BloodMath.Wait(ref d.wait, ref d.time, ref d.hold, dt);
                float step = d.time - before;
                if (step > 0f)
                {
                    d.velocity *= math.exp(-d.drag * step);
                    d.velocity.y -= d.gravity * step;
                    d.at += d.velocity * step;
                    if (d.time > 5f) d.dead = 1;
                    else if (Behind(d.wall, d.at)) AskWall(ref d.wall, ref d.dead, d.at, d.velocity, d.size, d.size > 0.008f ? d.stain : 0f, i, 0, ref walls);
                    else if (d.at.y <= d.floor && d.velocity.y < 0f)
                    {
                        // Пыль следа не оставляет, луч на неё не тратим.
                        if (d.stain <= 0f) d.dead = 1;
                        else
                        {
                            // Лучей на кадр не хватило — ложится на тот пол, который знает с рождения.
                            byte known = (byte)(floors++ < maxFloor ? 0 : 2);
                            asks.Add(new BloodAsk { at = d.at, velocity = d.velocity, size = d.size, stain = d.stain, index = i, wall = known });
                        }
                    }
                }
                drops[i] = d;
            }
            Aim();
        }

        /// <summary>Лучи для всех, кто спросил, по порядку: сначала кровь в полёте, потом пятна.</summary>
        private void Aim()
        {
            var filter = new QueryParameters(1, false, QueryTriggerInteraction.Ignore, false);
            var down = new float3(0f, -1f, 0f);
            int count = 0;
            for (int i = 0; i < asks.Length; i++)
            {
                BloodAsk a = asks[i];
                if (a.wall == 2) continue;
                float3 way = a.wall == 1 ? math.normalize(a.velocity) : down;
                rays[count++] = a.wall == 1 ? new RaycastCommand(scene, a.at - way * 0.6f, way, filter, 1.3f) : new RaycastCommand(scene, a.at - down, way, filter, 30f);
            }
            for (int i = 0; i < falls.Length; i++) rays[count++] = new RaycastCommand(scene, falls[i].at - down * 0.6f, down, filter, 30f);
            counts[2] = count;
        }

        private bool Behind(int wall, float3 at) => wall >= 0 && math.dot(at - sides[wall].point, sides[wall].normal) <= 0.03f;

        private void AskWall(ref int wall, ref byte dead, float3 at, float3 velocity, float size, float stain, int index, byte strand, ref int walls)
        {
            wall = -1;
            if (walls >= maxWall || math.lengthsq(velocity) < 0.01f)
            {
                dead = 1; // лучей на этот кадр больше нет: просто гасим, сквозь стену не пускаем
                return;
            }
            walls++;
            asks.Add(new BloodAsk { at = at, velocity = velocity, size = size, stain = stain, index = index, strand = strand, wall = 1 });
        }
    }

    /// <summary>Лучи вернулись: кто лёг, кто полетел дальше.</summary>
    [BurstCompile]
    internal struct BloodAnswerJob : IJob
    {
        [ReadOnly] public NativeList<BloodAsk> asks;
        [ReadOnly] public NativeList<BloodDab> falls;
        [ReadOnly] public NativeArray<RaycastHit> hits;
        [ReadOnly] public NativeArray<int> hero; // коллайдеры героини: кровь пролетает сквозь них
        public NativeArray<BloodDropState> drops;
        public NativeArray<BloodStrandState> strands;
        public NativeList<BloodDab> fresh;
        public NativeList<BloodWallHit> wallHits;
        public float flood;
        public uint seed;

        public void Execute()
        {
            var r = new Random(seed);
            int count = 0;
            for (int i = 0; i < asks.Length; i++)
            {
                BloodAsk a = asks[i];
                if (a.wall == 2)
                {
                    Land(a, drops[a.index].floor, ref r);
                    continue;
                }
                RaycastHit hit = hits[count++];
                bool found = hit.colliderInstanceID != 0, player = found && IsHero(hit.colliderInstanceID);
                if (a.wall == 1)
                {
                    // На месте плоскости оказалась щель: летит дальше.
                    float3 normal = hit.normal;
                    if (!found || player || math.abs(normal.y) > 0.6f) continue;
                    if (a.stain > 0f) wallHits.Add(new BloodWallHit { at = hit.point, normal = normal, size = a.size });
                    if (a.strand != 0)
                    {
                        BloodStrandState s = strands[a.index];
                        s.dead = 1;
                        strands[a.index] = s;
                    }
                    else Kill(a.index);
                    continue;
                }
                BloodDropState d = drops[a.index];
                if (!found) d.floor = -10000f; // за краем уровня
                else if (!player) d.floor = hit.point.y;
                drops[a.index] = d;
                if (found && a.at.y <= d.floor + 0.12f) Land(a, d.floor, ref r); // иначе ступенька вниз, летим дальше
            }
            for (int i = 0; i < falls.Length; i++)
            {
                BloodDab d = falls[i];
                RaycastHit hit = hits[count++];
                d.at.y = hit.colliderInstanceID != 0 && !IsHero(hit.colliderInstanceID) ? hit.point.y : d.floor;
                fresh.Add(d);
            }
        }

        private bool IsHero(int id)
        {
            for (int i = 0; i < hero.Length; i++) if (hero[i] == id) return true;
            return false;
        }

        private void Kill(int index)
        {
            BloodDropState d = drops[index];
            d.dead = 1;
            drops[index] = d;
        }

        private void Land(in BloodAsk a, float floor, ref Random r)
        {
            Kill(a.index);
            // Чем острее угол падения, тем длиннее овал: так падают настоящие капли.
            float slant = math.clamp(math.length(a.velocity) / math.max(-a.velocity.y, 0.5f), 1f, 3.2f);
            bool splash = a.size > 0.022f;
            fresh.Add(new BloodDab
            {
                at = new float3(a.at.x, floor, a.at.z), kind = (float)(splash ? BloodStainKind.Splat : BloodStainKind.Pool), turn = math.atan2(a.velocity.z, a.velocity.x),
                half = math.max(0.028f, a.size * (splash ? 7f : 2.6f) * (0.7f + 0.6f * drops[a.index].seed)), stretch = slant, amount = a.stain * flood, seed = r.NextFloat(),
            });
        }
    }

    /// <summary>Готовит всё, что в этом кадре впечатается в карту земли: новые пятна и очередные слои растущих луж.</summary>
    [BurstCompile]
    internal struct BloodLayJob : IJob
    {
        public const int Coarse = 96;             // грубая копия карты для вопроса «под ногами мокро?»
        public const float LayerSeconds = 0.05f;  // растущая лужа кладёт слой раз в столько, а не каждый кадр

        public NativeList<BloodDab> fresh, growing;
        public NativeList<BloodMap.Stamp> stamps;
        public NativeArray<float> coarse;
        public float2 middle;
        public float side, height, dt;
        public int max;

        public void Execute()
        {
            for (int i = 0; i < fresh.Length; i++)
            {
                BloodDab d = fresh[i];
                if (d.amount <= 0f) continue;
                if (d.time <= 0f) Put(d, d.amount, 1f);
                else if (growing.Length < 512)
                {
                    d.left = d.time;
                    d.owed = d.seed * LayerSeconds * 0.9f - LayerSeconds; // лужи обновляются вразнобой
                    growing.Add(d);
                }
            }
            fresh.Clear();
            for (int i = growing.Length - 1; i >= 0; i--)
            {
                BloodDab g = growing[i];
                g.slice += math.min(dt, g.left);
                g.left -= dt;
                g.owed += dt;
                if (g.owed < 0f && g.left > 0f)
                {
                    growing[i] = g;
                    continue;
                }
                float slice = g.slice;
                g.owed -= LayerSeconds;
                g.slice = 0f;
                float done = 1f - math.max(g.left, 0f) / g.time;
                // Сначала быстро, потом медленнее: так лужа выглядит живой.
                Put(g, g.amount * slice / g.time * 1.6f, 0.35f + 0.65f * math.sqrt(done));
                if (g.left <= 0f) growing.RemoveAtSwapBack(i);
                else growing[i] = g;
            }
        }

        private void Put(in BloodDab g, float amount, float size)
        {
            if (stamps.Length + 4 > max) return;
            float2 from = math.abs(g.at.xz - middle);
            if (math.max(from.x, from.y) > side * 0.5f - 1f) return;
            float2 place = math.frac(g.at.xz / side), half = new float2(g.half * g.stretch * size, g.half * size) / side;
            // Карта закольцована: пятно на шве рисуем с обеих сторон.
            float reach = math.max(half.x, half.y) * 1.42f;
            int dx = place.x < reach ? 1 : place.x > 1f - reach ? -1 : 0, dy = place.y < reach ? 1 : place.y > 1f - reach ? -1 : 0;
            Add(g, amount, place, half);
            if (dx != 0) Add(g, amount, place + new float2(dx, 0f), half);
            if (dy != 0) Add(g, amount, place + new float2(0f, dy), half);
            if (dx != 0 && dy != 0) Add(g, amount, place + new float2(dx, dy), half);

            float cell = side / Coarse, area = g.half * g.half * g.stretch * size * size;
            coarse[Index(place)] += amount * math.min(1f, area / (cell * cell) * 1.6f);
        }

        private void Add(in BloodDab g, float amount, float2 place, float2 half)
        {
            stamps.Add(new BloodMap.Stamp
            {
                place = new float4(place.x, place.y, g.turn, g.kind), size = new float4(half.x, half.y, amount, g.at.y - height), seed = new float4(g.seed, 0f, 0f, 0f),
            });
        }

        public static int Index(float2 place) => math.min(Coarse - 1, (int)(place.y * Coarse)) * Coarse + math.min(Coarse - 1, (int)(place.x * Coarse));
    }

    /// <summary>Капли, попавшие в стены: рядом со старым следом растёт он, на чистом месте появляется новый.</summary>
    [BurstCompile]
    internal struct BloodWallJob : IJob
    {
        public NativeList<BloodWallHit> hits;
        public NativeArray<BloodWallSpot> spots;
        public NativeList<int> changed; // чьи проекторы пора обновить
        public NativeArray<int> state;  // 0 следующий по кругу, 1 сколько занято, 2 номер кадра
        public float scale, dt, seconds;
        public uint seed;

        public void Execute()
        {
            changed.Clear();
            var r = new Random(seed);
            for (int i = 0; i < hits.Length; i++) Hit(hits[i], ref r);
            hits.Clear();
            int used = 0, frame = state[2]++;
            for (int i = 0; i < spots.Length; i++)
            {
                BloodWallSpot s = spots[i];
                if (s.used == 0) continue;
                used++;
                if (s.age < seconds) s.age += dt;
                float t = math.saturate(s.age / seconds), now = 1f - (1f - t) * (1f - t);
                bool step = now - s.sent > 0.03f || t >= 1f && s.sent < 1f;
                // Под струёй след растёт каждый кадр, но глазу хватает каждого четвёртого.
                if (s.born != 0 || (s.grown != 0 || step) && (frame + i) % 4 == 0)
                {
                    s.sent = now;
                    changed.Add(i);
                }
                spots[i] = s;
            }
            state[1] = used;
        }

        private void Hit(in BloodWallHit h, ref Random r)
        {
            int free = -1, next = state[0];
            for (int i = 0; i < spots.Length; i++)
            {
                BloodWallSpot s = spots[i];
                if (s.used == 0) continue;
                if (math.dot(s.normal, h.normal) < 0.85f) continue;
                float reach = math.max(0.28f, s.half * 0.8f);
                if (math.distancesq(s.at, h.at) > reach * reach) continue;
                if (s.half > 0.7f * scale) return;
                s.half += (0.012f + h.size * 0.35f) * scale;
                s.run = math.min(1.3f, s.run + 0.03f);
                s.grown = 1;
                spots[i] = s;
                return;
            }
            // Сначала свободный, если таких нет — самый старый по кругу.
            for (int i = 0; i < spots.Length && free < 0; i++) if (spots[(next + i) % spots.Length].used == 0) free = (next + i) % spots.Length;
            if (free < 0) free = next % spots.Length;
            state[0] = (free + 1) % spots.Length;
            spots[free] = new BloodWallSpot
            {
                at = h.at, normal = h.normal, half = math.clamp(h.size * 6f, 0.10f, 0.32f) * r.NextFloat(0.8f, 1.25f) * scale, run = r.NextFloat(0.12f, 0.45f), used = 1, born = 1,
            };
        }
    }

    /// <summary>Убирает долетевших и пишет то, что увидит видеокарта. Хвост прошлого кадра зануляет.</summary>
    [BurstCompile]
    internal struct BloodPackJob : IJob
    {
        public NativeArray<BloodDropState> drops;
        public NativeArray<BloodStrandState> strands;
        [WriteOnly] public NativeArray<BloodDropData> dropData;
        [WriteOnly] public NativeArray<BloodStrandData> strandData;
        public NativeArray<int> counts;
        public int dropsShown, strandsShown;

        public void Execute()
        {
            int dropCount = counts[0], strandCount = counts[1];
            for (int i = 0; i < strandCount; i++)
            {
                BloodStrandState s = strands[i];
                if (s.dead != 0)
                {
                    strands[i--] = strands[--strandCount];
                    continue;
                }
                strandData[i] = new BloodStrandData
                {
                    from = new float4(s.from, s.wait > 0f ? 0f : s.width), to = new float4(s.to, s.seed), pull = new float4(s.pull, s.time),
                    push = new float4(s.push, math.saturate(s.time / s.life)), how = new float4(s.gravity, s.drag, s.floor, s.beads),
                };
            }
            for (int i = 0; i < dropCount; i++)
            {
                BloodDropState d = drops[i];
                if (d.dead != 0)
                {
                    drops[i--] = drops[--dropCount];
                    continue;
                }
                float speed = math.length(d.velocity);
                float3 way = speed > 0.01f ? d.velocity / speed : math.up();
                float longer = 1f + math.min(speed * 0.10f * (0.6f + 0.8f * d.seed), 2.2f);
                dropData[i] = new BloodDropData { place = new float4(d.at, d.wait > 0f ? 0f : d.size), way = new float4(way * longer, d.seed) };
            }
            for (int i = strandCount; i < strandsShown; i++) strandData[i] = default;
            for (int i = dropCount; i < dropsShown; i++) dropData[i] = default;
            counts[0] = dropCount;
            counts[1] = strandCount;
        }
    }
}
