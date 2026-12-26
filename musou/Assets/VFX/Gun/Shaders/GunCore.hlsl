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

// Пламя: основание внизу (x −1), три острых языка вверх и оторвавшийся кончик. picture — номер рисунка, фигура меняется вместе с ним.
float3 GunFlame(float2 uv, float age, float seed, float heat, float picture)
{
    const float4 roots = float4(0.0, -0.52, 0.46, 0.10), talls = float4(1.0, 0.58, 0.70, 0.24), fat = float4(0.62, 0.39, 0.36, 0.20);
    float x = uv.x * 0.5 + 0.5, best = -1.0, soft = 0.0;
    for (int i = 0; i < 4; i++)
    {
        float k = seed * 13.0 + i * 5.3, tall = talls[i] * (0.80 + 0.20 * GunWave(picture * 0.9, frac(k)));
        float start = i < 3 ? 0.0 : 0.66 + 0.1 * GunWave(picture * 0.7, frac(k * 0.3)), t = (x - start) / tall;
        float curl = (sin(x * 5.2 - picture * 0.9 + k) * 0.26 + GunWave(picture * 0.35, frac(k * 0.7)) * 0.22) * pow(saturate(x), 1.3);
        float y = uv.y - curl - roots[i] * (0.24 + 0.92 * x), at = saturate(t);
        float deep = t > 0.0 && t < 1.0 ? fat[i] * pow(at * 3.4 / (1.0 + 2.4 * at), 0.62) * pow(1.0 - at, 1.05) - abs(y) : -1.0;
        best = max(best, deep);
        if (i < 3) soft += exp(deep * 14.0);
    }
    float lift = smoothstep(0.55, 1.0, age);
    float core = smoothstep(0.0, 0.36, log(soft + 0.000001) / 14.0 - 0.28 * x + 0.05) * smoothstep(0.0, 0.18, x);
    return float3(min(best, lift > 0.0 ? x - lift * 1.05 : 1.0), heat, core);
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

// Излом разряда номер i из count: xy место в метрах, z толщина здесь. Изломы стоят неровно и чаще всего через один в разные стороны.
float3 GunKnee(float i, float count, float long_, float rise, float sway, float seed)
{
    float a = GunHash(float2(i, seed * 91.0)), b = GunHash(float2(i + 31.0, seed * 53.0)), c = GunHash(float2(i + 67.0, seed * 17.0));
    bool end = i < 0.5 || i > count - 0.5;
    float u = end ? i / count : (i + (a - 0.5) * 0.8) / count, side = frac(i * 0.5) < 0.25 ? 1.0 : -1.0;
    if (c > 0.8) side = -side;
    return float3(u * long_, rise * 4.0 * u * (1.0 - u) + (end ? 0.0 : side * (0.25 + 0.75 * b) * sway), 0.45 + 0.85 * c);
}

// Отрезок с разной толщиной на концах: x насколько глубоко внутри, y сколько до середины, z толщина в этом месте.
float3 GunLeg(float2 p, float3 a, float3 b)
{
    float2 way = float2(b.x - a.x, b.y - a.y), to = float2(p.x - a.x, p.y - a.y);
    float t = saturate((to.x * way.x + to.y * way.y) / max(way.x * way.x + way.y * way.y, 0.000001));
    float2 off = float2(to.x - way.x * t, to.y - way.y * t);
    float away = sqrt(off.x * off.x + off.y * off.y), wide = lerp(a.z, b.z, t);
    return float3(wide - away, away, wide);
}

// Разряд. Всё в метрах: p место на мазке, half_ половина длины, rise насколько выгнут, thick половина толщины.
// Голова пробегает путь за первую пятую жизни. Каждый рисунок — новая ломаная. Умирая, рвётся на истончающиеся куски, а не тускнеет.
// x есть ли он здесь, y сколько от середины до края (0 добела, 1 цвет молнии), z свечение, которое жмётся к линии.
float3 GunBolt(float2 p, float half_, float rise, float thick, float age, float seed, float picture)
{
    float long_ = half_ * 2.0, draw = frac(seed * 7.31 + picture * 0.377), sway = min(long_ * 0.13, 0.30);
    float count = clamp(floor(long_ / 0.27 + 0.5), 5.0, 12.0), head = saturate(age * 5.0 + 0.4), torn = smoothstep(0.35, 1.0, age);
    float pixel = max(fwidth(p.x), fwidth(p.y)), cover = 0.0, tone = 1.0, near = 0.0;
    float2 q = float2(p.x + half_, p.y);
    float3 last = GunKnee(0.0, count, long_, rise, sway, draw);
    last.z *= thick * 0.7;
    for (int i = 1; i <= 12; i++)
    {
        float n = float(i);
        if (n > count || (n - 1.0) / count > head) break;
        float3 next = GunKnee(n, count, long_, rise, sway, draw);
        // Рвётся кусками: у каждого колена своё время, когда оно исчезнет.
        float left = saturate(1.0 - torn * (0.55 + 1.1 * GunHash(float2(n, draw * 23.0))));
        next.z *= thick * left * (n > count - 0.5 ? 0.25 : 1.0);
        float3 leg = GunLeg(q, last, next);
        float here = saturate(leg.x / pixel + 0.5) * saturate(leg.z * 2.0 / pixel);
        cover = max(cover, here);
        if (here > 0.0) tone = min(tone, leg.y / max(leg.z, 0.0001));
        near = max(near, exp(-leg.y / (thick * 3.0)) * saturate(leg.z / thick * 1.6));
        // От иных колен отходит веточка из двух кусков: вперёд и туда, куда смотрит излом.
        float twig = GunHash(float2(n, draw * 71.0));
        if (n < count - 0.5 && twig > 0.7)
        {
            float u = next.x / long_, side = next.y > rise * 4.0 * u * (1.0 - u) ? 1.0 : -1.0, far = min(long_ * 0.2, 0.55) * (0.6 + twig);
            float3 mid = float3(next.x + far * 0.45, next.y + side * far * (0.55 - 0.5 * frac(twig * 13.0)), next.z * 0.5);
            float3 tip = float3(mid.x + far * 0.5, mid.y + side * far * (0.1 + 0.6 * frac(twig * 29.0)), 0.0);
            float3 one = GunLeg(q, float3(next.x, next.y, next.z * 0.6), mid), two = GunLeg(q, mid, tip);
            if (two.x > one.x) one = two;
            here = saturate(one.x / pixel + 0.5) * saturate(one.z * 2.0 / pixel);
            if (here > cover) { cover = here; tone = max(one.y / max(one.z, 0.0001), 0.45); }
            near = max(near, 0.7 * exp(-one.y / (thick * 2.0)) * saturate(one.z / thick * 2.0));
        }
        last = next;
    }
    return float3(cover, tone, near * near);
}

// Пылинка: капля светом вперёд (x +1) с коротким хвостом. x сама капля, y свечение вокруг.
float2 GunMote(float2 uv)
{
    float x = uv.x * 0.5 + 0.5, wide = 0.42 * pow(saturate(x * 1.05), 1.6) * sqrt(saturate((1.0 - x) * 5.0));
    float body = smoothstep(0.0, 0.16, wide - abs(uv.y)), fall = saturate(1.0 - length(float2((uv.x - 0.45) * (uv.x > 0.45 ? 1.8 : 0.7), uv.y)));
    return float2(body, fall * fall);
}

// Стенки воронки. Мазок плоский, а конус настоящий: для каждой точки ищем, где взгляд входит в него и где выходит. p в метрах, y вверх от горла, tilt — синус взгляда сверху.
// Показатель раструба 3,2 тот же, что у пыли в GunSim.Well: до голов узкая ножка, изгиб и раскалённая шейка видны над толпой.
// Рукавов всего три, широких и мягких: впереди край плотнее, сзади тает. Видны только в раструбе, а ножка гладкая: с витками она выходит косичкой и рябит. Тонких росчерков здесь нет нарочно: от них рябило.
// xy передняя стенка: сколько цвета и насколько раскалена, zw задняя. veil сколько самой стенки, к краям конуса больше.
float4 GunFunnel(float2 p, float tilt, float wide, float tall, float age, float seed, out float2 veil)
{
    float level = sqrt(max(1.0 - tilt * tilt, 0.05)), size = smoothstep(0.0, 0.2, age) * (1.0 - smoothstep(0.8, 1.0, age)), run = age * (1.0 + 0.5 * age);
    float2 found[2];
    veil = 0.0;
    for (int i = 0; i < 2; i++)
    {
        float side = i == 0 ? 1.0 : -1.0, h = p.y, far = 0.0, r = 0.0;
        for (int k = 0; k < 5; k++)
        {
            r = wide * size * (0.055 + 0.945 * pow(saturate(h / tall), 3.2));
            far = sqrt(max(r * r - p.x * p.x, 0.0));
            h = p.y + side * far * tilt / level;
        }
        float up = h / tall, there = smoothstep(0.0, 0.16 * r + 0.001, r - abs(p.x)) * step(0.0, up) * step(up, 1.0);
        float turn = atan2(side * far, p.x) / 6.2831853;
        float s = frac(3.0 * turn + 4.6 * log(saturate(up) + 0.5) - run * 4.2 + seed);
        float fade = smoothstep(1.0, 0.75, up) * smoothstep(0.0, 0.05, up) * there, rim = 1.0 - far / max(r, 0.001);
        float arm = saturate(pow(s, 2.0) * smoothstep(0.0, 0.13, 1.0 - s) * 1.25), stem = i == 0 ? 0.6 * pow(max(1.0 - rim, 0.0), 0.7) : 0.0;
        arm = lerp(stem, arm, smoothstep(0.3, 0.68, up)) * fade;
        veil[i] = fade * (0.25 + 0.75 * rim * rim);
        found[i] = float2(arm, smoothstep(0.95, 0.5, up) * arm);
    }
    return float4(found[0], found[1]);
}

// Ядро воронки: тёмный провал, у которого раскалён один бок, и этот бок бежит по кругу. Обводки нет: с другой стороны край просто тает.
// x есть ли провал, y насколько раскалено здесь, z свечение снаружи.
float3 GunWell(float2 uv, float age, float seed)
{
    float size = smoothstep(0.0, 0.35, age) * (1.0 - smoothstep(0.86, 1.0, age));
    if (size < 0.02) return 0.0;
    float r = length(uv) / size, angle = atan2(uv.y, uv.x), run = angle - age * 15.0 - seed * 44.0;
    float lit = pow(0.5 + 0.5 * cos(run), 1.4), edge = 0.42 + 0.016 * sin(angle * 3.0 + age * 21.0 + seed * 9.0) + 0.010 * sin(angle * 5.0 - age * 33.0);
    float inside = saturate((edge - r) / max(fwidth(r), 0.001) + 0.5);
    float hot = smoothstep(edge - 0.02 - 0.19 * lit, edge, r) * inside * smoothstep(0.02, 0.3, lit);
    float glow = exp(-max(r - edge, 0.0) * 7.0) * (1.0 - inside) * saturate((1.0 - r * size) * 3.0) * (0.3 + 0.7 * lit);
    return float3(inside, hot, glow);
}

#endif
