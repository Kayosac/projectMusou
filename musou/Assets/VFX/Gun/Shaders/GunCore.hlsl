#ifndef MUSOU_GUN_CORE
#define MUSOU_GUN_CORE

// Рисованный огонь: чёткий край, один цвет на фигуру, без обводок. Белая фигура или огненная, решает жар.
// Объём даёт яркость: середина раскалена, к краю плавно темнее. Полос и ступенек нет.
// Клубы взрыва те же, что у пыли из-под ног: два тона, выедаются серпами.
// О Unity ничего не знает. Каждая фигура возвращает x есть ли она здесь (расстояние до края), y жар, z у огня насколько глубоко внутри (0…1), у клуба светлый ли тон.

float GunHash(float2 p)
{
    float3 q = frac(p.xyx * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

// Плавная случайная линия, −1…1.
float GunWave(float x, float seed)
{
    float i = floor(x), f = x - i;
    f = f * f * (3.0 - 2.0 * f);
    return lerp(GunHash(float2(i, seed * 91.0)), GunHash(float2(i + 1.0, seed * 91.0)), f) * 2.0 - 1.0;
}

// Край клуба из круглых бугров разного размера.
float GunEdge(float angle, float seed)
{
    float count = 6.0 + floor(seed * 3.0);
    float x = (angle / 6.2831853 + 1.0) * count + seed * 7.0, id = floor(x), f = x - id - 0.5;
    float big = GunHash(float2(fmod(id - floor(seed * 7.0) + count * 4.0, count), seed * 91.0));
    return 0.70 + 0.10 * big + 0.24 * sqrt(max(0.25 - f * f, 0.0)) * (0.7 + 0.6 * big);
}

// Язык огня: от ствола (x −1) к острию (x +1). Край рвут зазубрины, с возрастом он отрывается от ствола и раздваивается.
float3 GunTongue(float2 uv, float age, float seed, float heat)
{
    float x = uv.x * 0.5 + 0.5, side = uv.y > 0.0 ? 1.0 : 0.0;
    float s = frac(x * (3.0 + floor(seed * 3.0)) + seed * 5.0 + side * 0.43);
    float tooth = s < 0.82 ? s / 0.82 : (1.0 - s) / 0.18;
    float body = pow(saturate(x * 5.0), 0.55) * pow(saturate(1.0 - x), 0.8);
    float width = body * lerp(0.62, 1.0, tooth);
    float from = smoothstep(0.2, 1.0, age);
    float cleft = x - from * (1.05 - 0.75 * abs(uv.y) / max(body, 0.08));
    float shape = min(width - abs(uv.y), age > 0.2 ? cleft * 0.6 : 1.0);
    float deep = saturate((width - abs(uv.y)) / max(width, 0.05)) * pow(saturate(1.0 - x), 0.7);
    return float3(shape, heat, deep);
}

// Рваная звезда лицом к камере. Гаснет, сжимаясь в точку: это делает её размер.
float3 GunStar(float2 uv, float age, float seed, float heat)
{
    float r = length(uv), count = 9.0 + floor(seed * 4.0);
    float x = (atan2(uv.y, uv.x) / 6.2831853 + 1.0) * count + seed * 9.0, id = floor(x), f = 1.0 - abs(x - id - 0.5) * 2.0;
    float big = GunHash(float2(fmod(id - floor(seed * 9.0) + count * 4.0, count), seed * 57.0));
    float edge = lerp(0.36, 0.26, age) + (0.18 + 0.46 * big) * pow(max(f, 0.0), lerp(1.7, 2.6, age));
    return float3(edge - r, heat, saturate(1.0 - r * 1.5));
}

// Клуб: внутри раскалённое пятно со своим бугристым краем. Остывает снаружи внутрь, становится дымом, дым выедают серпы.
float3 GunPuff(float2 uv, float age, float seed, float heat, float2 light, float gone)
{
    float r = length(uv), edge = GunEdge(atan2(uv.y, uv.x), seed);
    float eat = smoothstep(0.42, 1.0, age + gone), side = seed * 17.0;
    float hole = length(uv + light * 0.42 - float2(cos(seed * 40.0), sin(seed * 40.0)) * 0.22) - eat * 1.55;
    hole = min(hole, length(uv - float2(cos(side), sin(side)) * 0.55) - smoothstep(0.55, 1.0, age + gone) * 0.8);
    // Жар снизу, под коркой: остывает сверху, со стороны света, и держится дольше всего в складках у самого края.
    float2 q = uv + light * (0.10 + 0.42 * smoothstep(0.9, 0.0, heat));
    float core = GunEdge(atan2(q.y, q.x), frac(seed + 0.31)) - length(q);
    float fold = GunWave(uv.x * 2.7 + seed * 19.0, seed) * GunWave(uv.y * 2.7 + seed * 7.0, frac(seed + 0.5));
    float2 p = uv - light * 0.50;
    float tone = GunEdge(atan2(p.y, p.x), frac(seed + 0.13)) * 1.02 - length(p);
    return float3(min(edge - r, eat > 0.0 ? hole : 1.0), heat + (core - 0.42) * 0.55 + fold * 0.22 - dot(uv, light) * 0.24, tone);
}

// Пламя: основание внизу (x −1), языки вверх. picture — номер рисунка, фигура меняется вместе с ним.
float3 GunFlame(float2 uv, float age, float seed, float heat, float picture)
{
    float x = uv.x * 0.5 + 0.5, best = -1.0;
    for (int i = 0; i < 3; i++)
    {
        float k = seed * 13.0 + i * 5.3, tall = (i == 0 ? 1.0 : 0.62) * (0.80 + 0.20 * GunWave(picture * 0.9, frac(k)));
        float t = x / tall, bend = (GunWave(x * 2.6 - picture * 0.55 + k, frac(k * 0.7))) * 0.34 * x;
        float y = uv.y - bend - (i == 0 ? 0.0 : (i == 1 ? -0.42 : 0.44)) * (0.25 + x);
        float width = (i == 0 ? 0.52 : 0.30) * sqrt(saturate(t * 4.0 * (1.0 - t * 0.6))) * pow(saturate(1.0 - t), 0.85);
        best = max(best, t < 1.0 ? width - abs(y) : -1.0);
    }
    float lift = smoothstep(0.55, 1.0, age);
    float2 heart = float2((x - 0.24) * 1.5, uv.y * 1.7);
    return float3(min(best, lift > 0.0 ? x - lift * 1.05 : 1.0), heat, saturate(1.0 - length(heart)));
}

// Черта: искра или след пули. К голове толще. seed 1 — след: хвост догоняет голову.
float3 GunLine(float2 uv, float age, float seed, float heat)
{
    float x = uv.x * 0.5 + 0.5, from = seed > 0.9999 ? smoothstep(0.1, 1.0, age) : 0.0;
    float t = saturate((x - from) / max(1.0 - from, 0.02));
    float width = pow(t, 0.55) * pow(1.0 - t, 0.35) * 1.35;
    float shape = min(width, 1.0) - abs(uv.y);
    return float3(x > from ? shape : -1.0, heat, 0.75);
}

// Ореол: мягкое пятно света вокруг огня. Ни края, ни формы.
float GunGlow(float2 uv, float age)
{
    float r = saturate(1.0 - length(uv));
    return r * r * (0.35 + 0.65 * r * r) * (1.0 - age);
}

float GunBand(float value, float from) { return saturate((value - from) / max(fwidth(value), 0.0005) + 0.5); }

// kind: 0 язык, 1 звезда, 2 клуб, 3 черта, 4 пламя. Ореол (5) и блик (6) рисуются отдельно, см. GunGlow и GunGlint.
float3 GunShape(float kind, float2 uv, float age, float seed, float heat, float picture, float2 light, float gone)
{
    float3 shape = 0.0;
    if (kind < 0.5) shape = GunTongue(uv, age, seed, heat);
    else if (kind < 1.5) shape = GunStar(uv, age, seed, heat);
    else if (kind < 2.5) shape = GunPuff(uv, age, seed, heat, light, gone);
    else if (kind < 3.5) shape = GunLine(uv, age, seed, heat);
    else shape = GunFlame(uv, age, seed, heat, picture);
    return shape;
}

// Блик-предвестник: четыре тонких луча и крошечная искра посередине. span — длина лучей вверх и вбок, thick — половина толщины у корня.
// На каждом рисунке лучи чуть разной длины, поэтому он мерцает, а не стоит картинкой. Слегка наклонён, у каждого врага по-своему.
// Умирая, лучи истончаются до волоска, боковые втягиваются первыми.
// x есть ли здесь луч, y насколько далеко от середины (0 добела, 1 огненный кончик), z свечение, которое жмётся к лучам.
float3 GunGlint(float2 uv, float age, float seed, float picture, float2 span, float thick)
{
    float cover = 0.0, tip = 0.0, near = 0.0, pixel = max(fwidth(uv.x), fwidth(uv.y)), fine = pow(saturate(1.0 - age), 1.6);
    float turn = (frac(seed * 7.31) - 0.5) * 0.7, c = cos(turn), s = sin(turn);
    uv = float2(uv.x * c - uv.y * s, uv.x * s + uv.y * c);
    for (int i = 0; i < 4; i++)
    {
        float2 p = i < 2 ? uv : uv.yx;
        if (i & 1) p.x = -p.x;
        float reach = (i < 2 ? span.x : span.y * (1.0 - 0.75 * age)) * (0.74 + 0.26 * GunHash(float2(picture + i * 17.0, seed * 91.0)));
        float x = saturate(p.x / max(reach, 0.001)), wide = thick * pow(saturate(1.0 - x), 1.35) * fine;
        float here = p.x > 0.0 && x < 1.0 ? saturate((wide - abs(p.y)) / pixel + 0.5) * saturate(wide * 2.0 / pixel) : 0.0;
        if (here > cover) { cover = here; tip = x; }
        // Свечение считается от самого луча, поэтому повторяет его форму, а не лежит кругом.
        near = max(near, exp(-length(float2(p.x - x * reach, p.y)) / (thick * 2.0)) * pow(saturate(1.0 - x), 2.0));
    }
    float r = length(uv), core = thick * 1.7 * fine;
    float dot_ = saturate((core - r) / pixel + 0.5) * saturate(core * 2.0 / pixel);
    if (dot_ > cover) { cover = dot_; tip = 0.0; }
    return float3(cover, tip, near * fine * saturate((1.0 - r) * 3.0));
}

#endif
