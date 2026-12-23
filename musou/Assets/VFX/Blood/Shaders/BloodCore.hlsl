// Форма крови: нить, капля, отпечаток на земле, лужа. Цвет один, поэтому здесь только силуэты.
// Ничего от HDRP тут нет: файл читают все шейдеры крови.
#ifndef MUSOU_BLOOD_CORE
#define MUSOU_BLOOD_CORE

// Нить крови: оба конца летят сами по себе, между ними жидкость тянется, перетягивается и рвётся на капли.
struct BloodStrandData
{
    float4 from;   // xyz начало, w полуширина
    float4 to;     // xyz конец, w зерно
    float4 pull;   // xyz скорость начала, w секунды
    float4 push;   // xyz скорость конца, w доля жизни
    float4 how;    // x гравитация, y торможение, z пол, w перетяжек
};

float BHash(float p) { p = frac(p * 0.1031); p *= p + 33.33; p *= p + p; return frac(p); }
float BHash2(float2 p) { float3 q = frac(float3(p.x, p.y, p.x) * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
float BWrap(float k, float period) { return period > 0.5 ? k - period * floor(k / max(period, 1.0)) : k; }

float BNoise(float2 p, float period)
{
    float2 c = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float x0 = BWrap(c.x, period), x1 = BWrap(c.x + 1.0, period);
    return lerp(lerp(BHash2(float2(x0, c.y)), BHash2(float2(x1, c.y)), f.x),
                lerp(BHash2(float2(x0, c.y + 1.0)), BHash2(float2(x1, c.y + 1.0)), f.x), f.y);
}

float3 BloodStrandCentre(BloodStrandData b, float u)
{
    float sec = b.pull.w, seed = b.to.w;
    float fly = (1.0 - exp(-b.how.y * sec)) / max(b.how.y, 0.001);
    float3 v = lerp(b.pull.xyz, b.push.xyz, u);
    float3 p = lerp(b.from.xyz, b.to.xyz, u) + v * fly;
    p.y -= 0.5 * b.how.x * sec * sec;
    // Нить не бывает прямой: гнётся тем сильнее, чем дольше летит.
    float sway = sec * (0.25 + 0.05 * length(b.push.xyz)) + b.from.w * 2.0;
    p += (float3(BNoise(float2(u * 3.0 + seed * 50.0, 1.0), 0.0), BNoise(float2(u * 3.0 + seed * 50.0, 7.0), 0.0), BNoise(float2(u * 3.0 + seed * 50.0, 13.0), 0.0)) - 0.5) * sway;
    return p;
}

// uv.x вдоль нити 0..1, uv.y поперёк −1..1
float3 BloodStrandPoint(BloodStrandData b, float2 uv, float3 eye)
{
    float3 before = BloodStrandCentre(b, uv.x - 0.02), after = BloodStrandCentre(b, uv.x + 0.02);
    float3 p = (before + after) * 0.5, along = after - before;
    float3 side = cross(along, eye - p);
    side /= max(length(side), 0.00001);
    return p + side * (uv.y * b.from.w * 1.6);
}

// >0 кровь есть
float BloodStrandShape(BloodStrandData b, float2 uv)
{
    float age = b.push.w, seed = b.to.w, u = uv.x, beads = b.how.w;
    float ends = pow(saturate(u * 7.0), 0.5) * pow(saturate((1.0 - u) * 4.5), 0.6);
    float wide = BNoise(float2(u * beads + seed * 90.0, 3.0), 0.0);
    float fine = BNoise(float2(u * beads * 2.7 + seed * 40.0, 9.0), 0.0);
    float tear = smoothstep(0.03, 0.50, age);
    float w = lerp(0.40 + 0.55 * wide, (wide * 0.8 + fine * 0.5) * 2.6 - 1.45, tear) * ends;
    w = min(w, 1.0) * (1.0 - 0.30 * age);
    float lean = (BNoise(float2(u * beads * 0.8 + seed * 70.0, 21.0), 0.0) - 0.5) * 0.35;
    return w - abs(uv.y * 1.6 - lean * w) ;
}

// Капля: p.x вдоль полёта −1..1, stretch во сколько раз длиннее, чем шире.
float BloodDropShape(float2 p, float stretch, float seed)
{
    float a = atan2(p.y, p.x);
    float lump = 0.90 + 0.06 * sin(a * 2.0 + seed * 40.0) + 0.04 * sin(a * 3.0 + seed * 90.0);
    // Быстрая чуть толще спереди и сужается назад.
    float thin = 1.0 - saturate(stretch - 1.0) * 0.45 * saturate(-p.x + 0.2);
    return lump - length(float2(p.x, p.y / thin));
}

// Сколько крови кладёт отпечаток. p −1..1, x вдоль полёта. kind 0 лужа, 1 удар капли с брызгами, 2 дорожка сорвавшихся капель.
float BloodStamp(float2 p, float kind, float seed)
{
    float r = length(p), a = atan2(p.y, p.x) / 6.2831853 + 0.5;
    float field = 0.0;
    if (kind < 0.5)
    {
        float edge = 0.78 + 0.14 * BNoise(float2(a * 5.0, seed * 20.0), 5.0) + 0.08 * BNoise(float2(a * 11.0, seed * 37.0), 11.0);
        float k = saturate(1.0 - (r * r) / (edge * edge));
        field = k * k * 1.3;
    }
    else if (kind < 1.5)
    {
        // Рваная середина, вокруг неё мелкие капли: чем дальше, тем мельче и реже, вытянуты от центра.
        float core = 0.22 + 0.13 * BNoise(float2(a * 7.0, seed * 20.0), 7.0) + 0.09 * BNoise(float2(a * 19.0, seed * 31.0), 19.0);
        float thorn = BNoise(float2(a * 31.0, seed * 47.0), 31.0);
        core += 0.20 * pow(thorn, 6.0);
        field = saturate((core - r) * 9.0 + 0.5);
        for (int ring = 0; ring < 5; ring++)
        {
            float n = 11.0 + float(ring) * 6.0, s = a * n, cell = floor(s);
            for (int j = -1; j <= 1; j++)
            {
                float c = BWrap(cell + float(j), n);
                float h = BHash(c + seed * 97.0 + float(ring) * 41.0), g = BHash(c * 1.7 + seed * 53.0 + float(ring) * 13.0), e = BHash(c * 3.1 + seed * 19.0 + float(ring) * 7.0);
                if (e < 0.30 + 0.09 * float(ring)) continue;
                float at = 0.30 + 0.12 * float(ring) + 0.14 * g;
                float across = (s - (cell + float(j)) - 0.5 - (h - 0.5) * 1.1) / n * 6.2831853 * max(r, 0.05);
                float size = (0.010 + 0.050 * g * g * h) * (1.25 - at * 0.6);
                field = max(field, saturate(1.5 - length(float2(across, (r - at) / (1.0 + 2.2 * h))) / size));
            }
        }
        field *= 1.1;
    }
    else
    {
        // Цепочка овалов: крупные в начале, к концу мельче и реже.
        float u = p.x * 0.5 + 0.5;
        for (int i = 0; i < 9; i++)
        {
            float k = float(i), h = BHash(k + seed * 71.0), g = BHash(k * 2.3 + seed * 29.0);
            float at = (k + 0.5 + (h - 0.5) * 0.7) / 9.0;
            float size = lerp(1.0, 0.35, at) * (0.45 + 0.75 * g);
            float2 d = float2((u - at) * 9.0 / (0.95 * size), (p.y - (h - 0.5) * 0.9) / (0.42 * size));
            field = max(field, saturate(1.5 - length(d)));
        }
        field *= 1.1;
    }
    return field;
}

// Сколько крови видно в точке мира. map: x количество, y количество × высота пола. drip: насколько низко стекает.
float BloodField(float2 map, float3 at, float baseHeight, float drip)
{
    float f = map.x;
    // Сухо: дальше считать нечего. Край пятна проходит по 0,5, до него ещё далеко.
    if (f < 0.08) return f;
    float over = at.y - baseHeight - map.y / max(f, 0.0001);
    // Выше пола крови нет: иначе лужа полезла бы по ногам и колоннам.
    f *= saturate((0.20 - over) * 9.0);
    float under = -over - 0.07;
    if (under > 0.0)
    {
        // Со ступеней стекает потёками разной длины.
        float n = BNoise(at.xz * 6.0, 0.0) * 0.7 + BNoise(at.xz * 15.0, 0.0) * 0.3;
        f *= saturate(1.5 - 1.5 * under / max(drip * (0.10 + 1.3 * n * n), 0.02));
    }
    return f;
}

// ───────── Следы на стенах и телах. Всё в метрах, ни развёртки, ни текстур не нужно ─────────

float BHash3(float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }

float BNoise3(float3 p)
{
    float3 c = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float4 a = float4(BHash3(c), BHash3(c + float3(1.0, 0.0, 0.0)), BHash3(c + float3(0.0, 1.0, 0.0)), BHash3(c + float3(1.0, 1.0, 0.0)));
    c.z += 1.0;
    float4 b = float4(BHash3(c), BHash3(c + float3(1.0, 0.0, 0.0)), BHash3(c + float3(0.0, 1.0, 0.0)), BHash3(c + float3(1.0, 1.0, 0.0)));
    a = lerp(a, b, f.z);
    return lerp(lerp(a.x, a.y, f.x), lerp(a.z, a.w, f.x), f.y);
}

// Капли-спутники: шарики в объёме, поэтому на любой поверхности остаются кружками.
float BloodSpecks(float3 p, float cell, float chance)
{
    float3 g = p / cell, c = floor(g);
    float h = BHash3(c + 7.0);
    float3 o = float3(BHash3(c + 1.3), BHash3(c + 2.7), BHash3(c + 5.1)) * 0.4 + 0.3;
    return h < chance ? (0.10 + 0.20 * h / max(chance, 0.01)) - length(frac(g) - o) : -1.0;
}

// Потёки вниз: p от середины пятна, y вверх. run — длина самого длинного.
float BloodRuns(float2 p, float wide, float seed, float run, float cell, float rare)
{
    float g = p.x / cell + seed * 17.0, c = floor(g);
    float h = BHash(c + seed * 53.0), k = BHash(c * 1.9 + seed * 11.0);
    if (h < rare || run < 0.005) return -1.0;
    float centre = (c + 0.5 + (k - 0.5) * 0.4 - seed * 17.0) * cell;
    float reach = saturate(1.0 - (centre * centre) / (wide * wide));
    float t = -p.y / max(wide * 0.6 + run * reach * (0.12 + 0.88 * k), 0.001);
    if (reach <= 0.0 || t < -0.3 || t > 1.0) return -1.0;
    float bulb = smoothstep(0.75, 0.93, t) * sqrt(saturate((1.0 - t) * 14.0));
    float w = 0.13 + 0.10 * k + 0.10 * bulb - 0.05 * t;
    w *= saturate((1.0 - t) * 14.0);
    float dx = (p.x - centre) / cell + (BNoise(float2(p.y * 9.0, c + seed * 5.0), 0.0) - 0.5) * 0.22;
    return w - abs(dx);
}

// Стена. p.xy по стене от середины удара, radius — радиус, run — длина потёков.
float BloodOnWall(float3 p, float radius, float seed, float grow, float run)
{
    float runs = BloodRuns(p.xy, radius * 0.50, seed, run * grow, 0.055, 0.22);
    // Ниже и выше самого пятна бывают только потёки.
    if (dot(p.xy, p.xy) > radius * radius * 1.6) return max(runs, -0.6);
    float f = BloodStamp(p.xy / radius, 1.0, seed) - 0.5;
    float body = (BNoise3(p * (2.2 / radius) + seed * 40.0) * 0.6 + BNoise3(p * (6.5 / radius) + seed * 20.0) * 0.35) + 0.02 - length(p.xy) / radius;
    return max(max(f, body), runs);
}

// Тело. p.z вглубь. Пятно объёмное: ложится на любую форму, хоть на складки одежды.
// cut 0 — брызги, 1 — порез под углом angle. Потёки всегда вниз, как бы ни шёл порез.
float BloodOnBody(float3 p, float extent, float cut, float angle, float seed, float grow, float run)
{
    float c = 1.0, s = 0.0, start = 0.0, rare = 0.30, wide = extent * 0.7, r = length(p.xy) / extent;
    float2 q = float2(0.0, 0.0);
    if (cut > 0.5)
    {
        s = sin(angle);
        c = cos(angle);
        q = float2(p.x * c + p.y * s, p.y * c - p.x * s) / float2(extent, extent * 0.20);
        r = length(q * float2(1.0, 0.35));
        start = clamp(p.x * s / max(abs(c), 0.05) * (c < 0.0 ? -1.0 : 1.0), -extent * abs(s), extent * abs(s));
        rare = 0.55;
        wide = extent * max(abs(c), 0.12);
    }
    float f = BloodRuns(float2(p.x, p.y - start), wide, seed, run * grow, 0.030, rare);
    // Дальше этого круга нет ни пятна, ни капель. Шум дорогой, а таких пикселей в коробке много.
    if (r > 1.75) return max(f, -0.6);

    float3 at = p + seed * 13.7;
    float n = BNoise3(at * 16.0) * 0.6 + BNoise3(at * 41.0) * 0.4, spot;
    if (cut > 0.5) spot = (1.0 - q.x * q.x) * (0.25 + 0.9 * n) - abs(q.y + (BNoise3(at * 9.0) - 0.5) * 0.5) * 1.1; // тонкая рваная щель
    else spot = 0.02 + 1.35 * (BNoise3(at * 11.0) * 0.45 + n * 0.55) - r * 1.05;
    spot = max(spot, BloodSpecks(at, 0.036, 0.75 * saturate(1.55 - r)));
    spot = max(spot, BloodSpecks(at + 3.0, 0.017, 0.55 * saturate(1.75 - r)));
    return max(f, spot);
}

// Клинок. p.x вдоль лезвия −0.5..0.5 от рукояти к кончику, amount — сколько на нём крови.
float BloodOnBlade(float3 p, float along, float seed, float amount)
{
    float n = BNoise3(p * float3(17.0, 55.0, 55.0) + seed * 30.0) * 0.65 + BNoise3(p * float3(45.0, 120.0, 120.0) + seed * 9.0) * 0.35;
    return amount * 1.35 - n - 0.35 * (0.5 - along);
}
#endif
