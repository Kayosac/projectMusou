#ifndef MUSOU_DUST_CORE
#define MUSOU_DUST_CORE

// Рисованная пыль: чёткий край, два плоских тона. О Unity ничего не знает.
// Молодое облачко — острый клин, вытянутый туда, куда бьёт пыль. Потом вспухает в клуб с круглыми буграми,
// и его выедает изнутри: остаются тонкие серпы, как в рисованной анимации.

float DustHash(float2 p)
{
    float3 q = frac(p.xyx * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

// Край клуба из круглых бугров разного размера. Возвращает радиус в эту сторону.
float DustEdge(float angle, float seed)
{
    float turn = angle / 6.2831853 + 1.0;
    float count = 6.0 + floor(seed * 3.0);
    float x = turn * count + seed * 7.0, id = floor(x), f = x - id - 0.5;
    float big = DustHash(float2(fmod(id - floor(seed * 7.0) + count * 4.0, count), seed * 91.0));
    return 0.70 + 0.10 * big + 0.24 * sqrt(max(0.25 - f * f, 0.0)) * (0.7 + 0.6 * big);
}

// uv −1…1: x вдоль удара (+1 остриё), y поперёк. spike 1 клин, 0 клуб. light куда свет в тех же осях.
// Возвращает: x есть ли пыль, y светлый тон или теневой. Обе с краем в один пиксель.
float2 DustPuff(float2 uv, float age, float seed, float spike, float2 light, float gone)
{
    float2 p = uv;
    // Клин: к острию сужается, у ноги круглый.
    float taper = lerp(1.0, max(pow(saturate((1.0 - p.x) * 0.52), 0.85), 0.02) * 0.95, spike);
    p.y /= taper;
    p.x = lerp(p.x, p.x * 0.98, spike);
    float r = length(p), angle = atan2(p.y, p.x);
    float edge = lerp(DustEdge(angle, seed), 0.98, spike * 0.8);
    float inside = (edge - r) * lerp(1.0, taper, 0.7);

    // Выедает: дыра растёт от теневой стороны, вторая мельче сбоку.
    float eat = smoothstep(0.30, 1.0, age + gone);
    float2 bite = -light * 0.42 + float2(cos(seed * 40.0), sin(seed * 40.0)) * 0.22;
    float hole = length(uv - bite) - eat * 1.55;
    float side = seed * 17.0;
    hole = min(hole, length(uv - float2(cos(side), sin(side)) * 0.55) - smoothstep(0.45, 1.0, age + gone) * 0.8);
    float shape = min(inside, hole);

    // Второй тон: тот же клуб, сдвинутый к свету.
    float2 q = float2(uv.x, uv.y / taper) - light * 0.27;
    float tone = DustEdge(atan2(q.y, q.x), seed + 0.13) * 0.97 - length(q);

    float2 soft = max(float2(fwidth(shape), fwidth(tone)), 0.0005);
    return saturate(float2(shape, tone) / soft + 0.5);
}

// Осколок: тонкая игла вдоль земли, к концу жизни утончается в ничто.
float DustShard(float2 uv, float age, float gone)
{
    float thick = (1.0 - uv.x * uv.x) * (1.0 - smoothstep(0.35, 1.0, age + gone));
    float shape = thick * lerp(1.0, 0.35, uv.x * 0.5 + 0.5) - abs(uv.y);
    return saturate(shape / max(fwidth(shape), 0.0005) + 0.5) * step(0.02, thick);
}

#endif
