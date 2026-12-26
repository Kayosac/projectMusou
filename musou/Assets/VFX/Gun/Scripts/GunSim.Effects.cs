using Unity.Mathematics;

namespace Musou
{
    /// <summary>Молния и бомба: эффекты на кнопках. Те же мазки, что у огня пистолета, молния своим цветом.</summary>
    public sealed partial class GunSim
    {
        private const float Near = 1.3f; // толпа плотная: разряд и вспышку соседи впереди не закрывают, м

        private const float Flare = 3.2f; // насколько изогнут раструб воронки, то же число в GunFunnel

        private float fuseDebt;

        // ───────── Молния ─────────

        /// <summary>Скачок от врага к врагу. thick — толщина в восьми метрах от камеры, rise — насколько выгнут вверх, м.</summary>
        public void Hop(float3 from, float3 to, float thick, float rise) => Arc(from, to, thick, rise, 0.2f, 1f);

        /// <summary>Ток вошёл в тело: рваная вспышка, брызги искр, холодный свет.</summary>
        public void Struck(float3 at, float size)
        {
            float s = size * Size;
            Cold(Kind.Star, at, s * 0.34f, 0.6f, 0.11f, 0.5f);
            Cold(Kind.Star, at, s * 0.2f, 1f, 0.08f, 0.7f);
            for (int i = Round(5f * Sparks); i > 0; i--) ColdSpark(at, random.NextFloat3Direction() + new float3(0f, 0.4f, 0f), random.NextFloat(3f, 9f), random.NextFloat(0.1f, 0.26f));
            Shine(at, 1.3f, 5f, 0.14f);
        }

        /// <summary>Разряд расходится по земле от этого места.</summary>
        public void Discharge(float3 floor, float radius, int arms, float thick)
        {
            float first = random.NextFloat(6.283f);
            float3 low = floor + new float3(0f, 0.12f, 0f);
            for (int i = 0; i < arms; i++)
            {
                float angle = first + (i + random.NextFloat(-0.25f, 0.25f)) / arms * 6.283f, far = radius * random.NextFloat(0.65f, 1f);
                float3 end = low + new float3(math.cos(angle), 0f, math.sin(angle)) * far;
                Arc(low, end, thick, far * 0.12f, random.NextFloat(0.16f, 0.26f), 0.6f);
            }
            Cold(Kind.Star, low + new float3(0f, 0.15f, 0f), radius * 0.3f, 1f, 0.1f, 0.4f);
            for (int i = Round(arms * 2f * Sparks); i > 0; i--)
            {
                float3 way = random.NextFloat3Direction();
                way.y = math.abs(way.y) + 0.2f;
                ColdSpark(low, way, random.NextFloat(4f, 11f), random.NextFloat(0.12f, 0.3f));
            }
            Shine(low + new float3(0f, 0.5f, 0f), 2.6f, radius * 3f + 3f, 0.18f);
        }

        /// <summary>Короткий разряд по телу, живёт пару рисунков.</summary>
        public void Crawl(float3 from, float3 to) => Arc(from, to, 0.02f, random.NextFloat(-0.08f, 0.16f), 0.09f, 0.5f);

        // ───────── Кнопка с эффектом нажата ─────────

        /// <summary>
        /// Разряд, который едет вместе с клинком, стволом или рукой. Рисуется заново каждый кадр, а ломаная меняется, как у всех, раз в рисунок.
        /// closer — на сколько метров ближе к камере: чужие тела его не закроют, героиня закроет.
        /// </summary>
        public void Wrap(float3 from, float3 to, float thick, float seed, float clock, float closer)
        {
            float3 way = to - from;
            float length = math.length(way), rise = (seed - 0.5f) * 0.12f * length;
            if (length < 0.08f || thick <= 0f) return;
            Add(new Bit { kind = Kind.Bolt, at = (from + to) * 0.5f, way = way / length, length = length * 0.5f, width = math.abs(rise) + math.min(length * 0.3f, 0.75f) + thick * 4f, heat = 1f, lit = rise, thin = thick * 0.5f, life = 0f, age = clock, seed = math.clamp(seed, 0.01f, 0.99f), bias = closer, layer = 0.6f });
        }

        /// <summary>Разряд, который остаётся в воздухе за движением. Живёт во времени героини.</summary>
        public void Cling(float3 from, float3 to, float thick, float life)
        {
            float3 way = to - from;
            float length = math.length(way), rise = random.NextFloat(-0.06f, 0.06f) * length;
            if (length < 0.08f) return;
            Add(new Bit { kind = Kind.Bolt, at = (from + to) * 0.5f, way = way / length, length = length * 0.5f, width = math.abs(rise) + math.min(length * 0.3f, 0.75f) + thick * 4f, heat = 1f, lit = rise, thin = thick * 0.5f, life = life, bias = 1.1f, layer = 0.6f });
        }

        /// <summary>Холодные искры во все стороны.</summary>
        public void Prick(float3 at, int many, float speed)
        {
            for (int i = Round(many * Sparks); i > 0; i--) ColdSpark(at, random.NextFloat3Direction() + new float3(0f, 0.25f, 0f), speed * random.NextFloat(0.4f, 1.2f), random.NextFloat(0.08f, 0.2f));
        }

        /// <summary>Раскалённый прут: клинок или ствол. Рисуется заново каждый кадр.</summary>
        public void Rod(float3 from, float3 to, float thick, float power, int tone = 0)
        {
            float3 way = to - from;
            float length = math.length(way);
            if (length < 0.02f || power <= 0f) return;
            way /= length;
            Add(new Bit { kind = Kind.Line, at = (from + to) * 0.5f, way = way, length = length * 0.56f, width = thick * power, heat = 0.6f, seed = 0.5f, tone = tone, bias = 0.06f, layer = 0.3f });
            Add(new Bit { kind = Kind.Line, at = (from + to) * 0.5f, way = way, length = length * 0.5f, width = thick * 0.38f * power, heat = 1f, seed = 0.5f, tone = tone, bias = 0.08f, layer = 0.35f });
        }

        /// <summary>Искра, сорвавшаяся с раскалённого.</summary>
        public void Shed(float3 at, float3 way, float speed) =>
            Spark(at, math.normalizesafe(way + random.NextFloat3Direction() * 0.6f, new float3(0f, 1f, 0f)), speed * random.NextFloat(0.5f, 1.3f), random.NextFloat(0.1f, 0.3f), false);

        /// <summary>Короткий язык огня из этой точки.</summary>
        public void Lick(float3 at, float3 way, float size)
        {
            way = math.normalizesafe(way, new float3(0f, 1f, 0f));
            float half = size * random.NextFloat(0.4f, 0.65f) * Size;
            Add(new Bit { kind = Kind.Tongue, at = at + way * half, way = way, length = new float2(half * 0.8f, half * 1.2f), width = new float2(half * 0.36f, half * 0.2f), heat = 0.6f, life = random.NextFloat(0.09f, 0.16f), velocity = way * 1.5f, bias = 0.9f, layer = 0.3f });
        }

        /// <summary>Жар бьёт по земле в стороны от этого места.</summary>
        public void Scorch(float3 floor, float radius)
        {
            float r = radius * Size, first = random.NextFloat(6.283f);
            float3 low = floor + new float3(0f, 0.1f, 0f);
            const int Tongues = 13;
            for (int i = 0; i < Tongues; i++)
            {
                float angle = first + (i + random.NextFloat(-0.3f, 0.3f)) / Tongues * 6.283f, half = r * random.NextFloat(0.14f, 0.27f);
                float3 way = math.normalize(new float3(math.cos(angle), random.NextFloat(0.04f, 0.3f), math.sin(angle)));
                Add(new Bit { kind = Kind.Tongue, at = low + way * (r * 0.12f + half), way = way, length = new float2(half * 0.8f, half * 1.2f), width = new float2(half * 0.34f, half * 0.16f), heat = i % 4 == 0 ? 1f : 0.6f, life = random.NextFloat(0.13f, 0.24f), velocity = way * (r * 3.4f), drag = 8f, bias = 0.5f, layer = 0.4f, world = true });
            }
            for (int i = Round(r * 9f * Sparks); i > 0; i--)
            {
                float3 way = random.NextFloat3Direction();
                way.y = math.abs(way.y) * 0.8f + 0.15f;
                Spark(low, math.normalize(way), random.NextFloat(4f, 11f), random.NextFloat(0.15f, 0.4f), true);
            }
            Light(low + new float3(0f, 0.5f, 0f), 2.4f, r * 3f + 3f, 0.2f, 0, false);
        }

        /// <summary>Разряд бежит по земле кольцом.</summary>
        public void Rim(float3 floor, float radius, float thick)
        {
            float first = random.NextFloat(6.283f);
            const int Legs = 9;
            float3 last = default;
            for (int i = 0; i <= Legs; i++)
            {
                float angle = first + i * 6.283f / Legs;
                float3 next = floor + new float3(math.cos(angle) * radius, 0.12f, math.sin(angle) * radius);
                if (i > 0) Arc(last, next, thick, random.NextFloat(0f, 0.12f), random.NextFloat(0.16f, 0.24f), 0.6f);
                last = next;
            }
        }

        // ───────── Воронка ─────────

        /// <summary>
        /// Воронка на земле: узкая ножка от пола, выше голов раскрывается раструбом, у пола маленькое тёмное ядро, раскалённое с одного бока. at — горло, seconds — сколько тянет, под конец всё стягивается.
        /// dust — сколько пыли: часть закручивается вниз по стенкам, часть слетается к горлу по земле, между ног.
        /// </summary>
        public void Well(float3 at, float radius, float wide, float tall, int dust, float seconds)
        {
            float w = wide * Size, h = tall * Size;
            Add(new Bit { kind = Kind.Funnel, at = at + new float3(0f, h * 0.5f, 0f), way = new float3(0f, 1f, 0f), length = h * 0.5f, width = w * 1.03f, heat = 1f, life = seconds, tone = Void, bias = 1.4f, layer = 0.5f, world = true });
            Gather(at, w * 2.2f, -0.1f, 0.35f, Round(dust * 0.45f), seconds * 0.95f, true);
            for (int i = Round(dust * 0.55f * Sparks); i > 0; i--)
            {
                float angle = random.NextFloat(6.283f), far = w * random.NextFloat(0.3f, 1.2f), wait = seconds * 0.6f * random.NextFloat();
                float3 off = new float3(math.cos(angle) * far, h * math.min(math.pow(far / w, 1f / Flare), 1.12f) + random.NextFloat(-0.1f, 0.1f), math.sin(angle) * far);
                Draw(at + off, at, (seconds * 0.95f - wait) * random.NextFloat(0.75f, 1f), wait, true, random.NextFloat(4.5f, 7f), 1f / Flare);
            }
            float r = radius * Size / 0.42f; // провал занимает 0,42 мазка, остальное свечение
            Add(new Bit { kind = Kind.Well, at = at, way = new float3(0f, 1f, 0f), length = r, width = r, heat = 1f, life = seconds, tone = Void, bias = 1.4f, layer = 0.8f, world = true });
            Light(at + new float3(0f, 0.7f, 0f), 1.6f, wide * 2f + 1f, seconds * 1.15f, Void, false); // над полом: ложится пятном и подсвечивает ноги
        }

        /// <summary>Мелкая пыль отовсюду слетается в точку по дуге, чем ближе, тем быстрее. Вся долетает за seconds. low и high — на какой высоте от точки рождается.</summary>
        public void Gather(float3 at, float radius, float low, float high, int many, float seconds, bool world)
        {
            for (int i = Round(many * Sparks); i > 0; i--)
            {
                float angle = random.NextFloat(6.283f), far = radius * math.sqrt(random.NextFloat(0.12f, 1f)), wait = seconds * 0.55f * random.NextFloat();
                Draw(at + new float3(math.cos(angle) * far, random.NextFloat(low, high), math.sin(angle) * far), at, (seconds - wait) * random.NextFloat(0.75f, 1f), wait, world);
            }
        }

        /// <summary>Одна пылинка летит отсюда туда. wait — через сколько появится, orbit — на сколько завернёт, cone — показатель стенки, по которой скатывается, 0 летит напрямую.</summary>
        public void Draw(float3 from, float3 to, float life, float wait, bool world, float orbit = 0f, float cone = 0f)
        {
            float3 off = from - to;
            float big = random.NextFloat(0.6f, 1.3f);
            if (random.NextFloat() < 0.12f) big *= 1.7f;
            Add(new Bit { kind = Kind.Mote, at = from, heart = to, off = off, orbit = orbit > 0f ? orbit : random.NextFloat(1.1f, 2.1f), extra = cone, way = math.normalizesafe(-off, new float3(0f, 1f, 0f)), width = 0.034f * big, length = 0.034f * big, thin = 0.034f * big, life = math.max(life, 0.05f), age = -wait, heat = 0f, tone = Void, bias = 1.5f, layer = 1f, world = world });
        }

        private static void Fall(ref Bit b, float step)
        {
            float u = math.saturate(b.age / b.life), f = math.pow(u, 1.55f), left = 1f - f, turn = -b.orbit * f, c = math.cos(turn), s = math.sin(turn);
            float3 next = b.heart + new float3((b.off.x * c - b.off.z * s) * left, b.off.y * (b.extra > 0f ? math.pow(left, b.extra) : 1f - f * f), (b.off.x * s + b.off.z * c) * left);
            float3 way = next - b.at;
            float speed = step > 0.0001f ? math.length(way) / step : 0f;
            if (speed > 0.01f) b.way = math.normalize(way);
            b.at = next;
            b.length = math.clamp(speed * 0.005f, b.thin * 1.15f, math.max(0.07f, b.thin * 5f));
            b.heat = math.saturate(u * 5f) * math.saturate((1f - u) * 9f); // проступает и тонет, а не выскакивает
        }

        /// <summary>Ядро схлопнулось: короткая вспышка и свет.</summary>
        public void Snap(float3 at, float size)
        {
            float s = size * Size;
            Add(new Bit { kind = Kind.Star, at = at, way = new float3(0f, 1f, 0f), length = new float2(s, 0.02f), width = new float2(s, 0.02f), heat = 1f, life = 0.09f, tone = Void, bias = Near, layer = 0.7f, world = true });
            Light(at, 2.4f, s * 8f + 3f, 0.14f, Void, false);
        }

        // ───────── Огонь ─────────

        /// <summary>
        /// Пламя, которое держится на вещи или теле: рисуется заново каждый кадр. Дешевле Burn: ни зарева, ни света, поэтому гореть могут десятки.
        /// move — скорость: языки сносит назад.
        /// </summary>
        public void Torch(float3 at, float3 move, float height, float clock, float seed, float closer)
        {
            float h = height * Size;
            if (h <= 0.02f) return;
            float3 up = math.normalize(new float3(0f, 1f, 0f) - math.clamp(move * 0.13f, -1.7f, 1.7f));
            for (int i = 0; i < 2; i++)
            {
                float half = h * (i == 0 ? 0.5f : 0.34f), sway = math.sin(clock * 11f + seed * 17f + i * 2.6f) * 0.2f;
                float3 way = math.normalize(up + new float3(sway, 0f, math.cos(clock * 9f + seed * 9f + i) * 0.2f));
                Add(new Bit { kind = Kind.Flame, at = at + way * (half * 0.86f) + new float3(i == 0 ? 0f : sway, 0f, 0f) * h, way = way, length = half, width = half * 0.6f, heat = i == 0 ? 0.75f : 0.9f, life = 0f, seed = math.frac(seed + i * 0.37f), layer = 0.1f * i, age = clock, bias = closer });
            }
        }

        /// <summary>Огонь перекинулся с одного на другого: язык тянется через промежуток, новый вспыхивает.</summary>
        public void Leap(float3 from, float3 to)
        {
            float3 way = to - from;
            float length = math.length(way);
            if (length > 0.3f && length < 6f)
            {
                way = math.normalize(way / length + new float3(0f, 0.25f, 0f));
                float half = length * 0.5f;
                Add(new Bit { kind = Kind.Tongue, at = from + way * half, way = way, length = new float2(half * 0.8f, half * 1.15f), width = new float2(half * 0.3f, half * 0.16f), heat = 0.6f, life = 0.15f, velocity = way * 2f, bias = 0.9f, layer = 0.3f, world = true });
            }
            Kindle(to, 0.36f);
        }

        /// <summary>Вспыхнуло: белая искра на один миг, языки вверх, искры. Вспышка живёт во времени героини: в замедлении звёзды не висят.</summary>
        public void Kindle(float3 at, float size)
        {
            float s = size * Size;
            Add(new Bit { kind = Kind.Star, at = at, way = new float3(0f, 1f, 0f), length = new float2(s * 0.7f, s * 0.1f), width = new float2(s * 0.7f, s * 0.1f), heat = 1f, life = 0.07f, bias = 0.9f, layer = 0.35f });
            for (int i = 0; i < 3; i++) Lick(at + random.NextFloat3Direction() * (s * 0.3f), new float3(random.NextFloat(-0.6f, 0.6f), 1f, random.NextFloat(-0.6f, 0.6f)), s * 1.2f);
            for (int i = Round(5f * Sparks); i > 0; i--) Spark(at, math.normalize(random.NextFloat3Direction() + new float3(0f, 0.8f, 0f)), random.NextFloat(2f, 6f), random.NextFloat(0.2f, 0.4f), true);
        }

        /// <summary>Искры поднимаются с горящего.</summary>
        public void Cinder(float3 at, float3 move) => Ember(at + random.NextFloat3Direction() * 0.3f, new float3(0f, random.NextFloat(0.8f, 2.4f), 0f) + move * 0.25f + random.NextFloat3Direction() * 0.6f, random.NextFloat(0.3f, 0.7f));

        /// <summary>Свет, который едет вместе с вещью. Звать каждый кадр.</summary>
        public void Hold(float3 at, float power, float range, int tone)
        {
            if (HeldCount < Held.Length) Held[HeldCount++] = new Flash { at = at, power = power, range = range, tone = tone };
        }

        private void Arc(float3 from, float3 to, float thick, float rise, float life, float bias)
        {
            float3 way = to - from;
            float length = math.length(way);
            if (length < 0.08f) return;
            Add(new Bit { kind = Kind.Bolt, at = (from + to) * 0.5f, way = way / length, length = length * 0.5f, width = math.abs(rise) + math.min(length * 0.3f, 0.75f) + thick * 4f, heat = 1f, lit = rise, thin = thick * 0.5f, life = life, bias = bias * Near, layer = 0.6f, world = true });
        }

        private void Cold(Kind kind, float3 at, float half, float heat, float life, float layer) =>
            Add(new Bit { kind = kind, at = at, way = new float3(0f, 1f, 0f), length = new float2(half, half * 0.15f), width = new float2(half, half * 0.15f), heat = heat, life = life, tone = Volt, bias = Near, layer = layer, world = true });

        private void ColdSpark(float3 at, float3 way, float speed, float life)
        {
            way = math.normalizesafe(way, new float3(0f, 1f, 0f));
            Add(new Bit { kind = Kind.Line, at = at, way = way, velocity = way * speed, length = new float2(0.012f * speed + 0.03f, 0.02f), width = new float2(0.011f, 0.005f), heat = 0.6f, life = life, drag = 4f, fall = 10f, rides = true, floor = float.NegativeInfinity, tone = Volt, bias = 0.6f, layer = 0.25f, world = true });
        }

        private void Shine(float3 at, float power, float range, float life) => Light(at, power, range, life, Volt, false);

        // ───────── Бомба ─────────

        /// <summary>
        /// Тело раскаляется изнутри. Рисуется заново каждый кадр, само свечение тела рисует шейдер врага.
        /// ripe 0…1 — сколько догорело, pulse 0…1 — мигание этого кадра.
        /// </summary>
        public void Fuse(float3 chest, float ripe, float pulse, float dt)
        {
            Tone = Amber;
            float hot = ripe * ripe;
            Add(new Bit { kind = Kind.Glow, at = chest, way = new float3(0f, 1f, 0f), length = 0.7f + 0.9f * ripe, width = 0.7f + 0.9f * ripe, heat = (0.08f + 0.25f * hot) * (0.4f + 0.6f * pulse), life = 0f, bias = 0.5f, layer = -0.4f });
            fuseDebt += dt * (14f + 60f * hot) * Sparks;
            for (; fuseDebt >= 1f; fuseDebt -= 1f)
            {
                float3 way = math.normalize(random.NextFloat3Direction() + new float3(0f, 0.5f, 0f));
                Spark(chest + way * 0.25f, way, random.NextFloat(2f, 5f + 5f * ripe), random.NextFloat(0.12f, 0.3f), true);
            }
            // Под конец из него бьёт огонь: шкура уже не держит.
            if (ripe > 0.45f && random.NextFloat() < dt * 34f * ripe)
            {
                float3 way = math.normalize(random.NextFloat3Direction() + new float3(0f, 0.25f, 0f));
                Lick(chest + way * 0.3f, way, 0.3f + 0.35f * ripe);
            }
            if (HeldCount < Held.Length) Held[HeldCount++] = new Flash { at = chest, power = (0.15f + 1.6f * hot) * (0.45f + 0.55f * pulse), range = 4f + 2f * ripe, tone = Amber };
            Tone = 0;
        }

        /// <summary>Тело рвануло. Короче и чище «Занавеса»: таких взрывов много, и земля после них не горит.</summary>
        public void Burst(float3 chest, float3 floor, float radius, float3 push, float lit)
        {
            Tone = Amber;
            float r = radius * Size;
            float3 up = new float3(0f, 1f, 0f);
            Add(new Bit { kind = Kind.Star, at = chest, way = up, length = new float2(r * 0.95f, r * 0.2f), width = new float2(r * 0.95f, r * 0.2f), heat = 0.6f, life = 0.15f, bias = r * 0.5f, layer = 0.8f, world = true });
            Add(new Bit { kind = Kind.Star, at = chest, way = up, length = new float2(r * 0.68f, r * 0.05f), width = new float2(r * 0.68f, r * 0.05f), heat = 1f, life = 0.11f, bias = r * 0.55f, layer = 1.2f, world = true });

            const int Spikes = 16;
            float first = random.NextFloat(6.283f);
            for (int i = 0; i < Spikes; i++)
            {
                float angle = first + i * 2.399963f, lift = math.lerp(-0.25f, 0.95f, (i + 0.5f) / Spikes), flat = math.sqrt(1f - lift * lift);
                float3 way = math.normalize(new float3(math.cos(angle) * flat, lift, math.sin(angle) * flat) + push * 0.2f);
                float half = r * random.NextFloat(0.22f, 0.44f);
                Add(new Bit { kind = Kind.Tongue, at = chest + way * (r * 0.16f + half), way = way, length = new float2(half * 0.8f, half * 1.25f), width = new float2(half * 0.3f, half * 0.14f), heat = i % 4 == 0 ? 1f : 0.6f, life = random.NextFloat(0.12f, 0.24f), velocity = way * (r * 4.6f), drag = 9f, bias = r * 0.4f, layer = 0.5f, world = true });
            }

            int puffs = Round(11f * math.lerp(0.5f, 1f, math.saturate(Smoke)));
            for (int i = 0; i < puffs; i++)
            {
                float angle = first + i * 2.399963f, out_ = random.NextFloat(0.55f, 1f);
                float3 way = new float3(math.cos(angle) * out_, random.NextFloat(-0.1f, 0.75f), math.sin(angle) * out_);
                if (i % 5 == 0) way = new float3(way.x * 0.3f, 1.05f, way.z * 0.3f);
                Puff(chest + way * (r * 0.14f), (way + push * 0.2f) * (r * random.NextFloat(2.6f, 4.2f)) + up * 0.6f, new float2(0.12f, random.NextFloat(0.13f, 0.26f)) * r, random.NextFloat(0.34f, 0.58f), new float2(random.NextFloat(0.98f, 1.2f), -1f), random.NextFloat(0f, 0.04f), lit, true, 5.6f, floor.y);
            }

            for (int i = Round(30f * Sparks); i > 0; i--) Spark(chest, math.normalize(random.NextFloat3Direction() + up * 0.35f), random.NextFloat(6f, 20f), random.NextFloat(0.25f, 0.65f), true);
            Halo(chest, r * 2.1f, 1f, 0.26f, true);
            Light(chest + up * 0.4f, 14f, r * 6f, 0.3f, 0, false);
            Light(floor + up * 0.8f, 2.4f, r * 4f, 0.7f, 0, false);
            Tone = 0;
        }
    }
}
