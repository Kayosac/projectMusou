// Вид заражённых врагов: жёсткий контровой свет, мягкий свет сверху вниз, красные живые наросты, под ними кровь и чернота.
// Здесь только математика, без Unity: место на теле берётся из позы покоя, поэтому рисунок едет вместе с кожей и одинаков
// у ближних врагов, у дальней толпы и у отрубленных кусков. Непохожими всех делает одно личное число врага.
#ifndef MUSOU_ENEMY_FLESH_CORE
#define MUSOU_ENEMY_FLESH_CORE

#ifndef FLESH_BRANCH
#define FLESH_BRANCH
#endif

// Ручки приходят из EnemyFlesh.asset, общие на всех.
float4 _FleshRim;       // цвет контрового света, w сила
float4 _FleshRimShape;  // x толщина, м; y откуда светит слева направо, −1…1; z сколько сверху; w насколько дальше должен быть фон, м
float4 _FleshTop;       // цвет света сверху
float4 _FleshBottom;    // цвет теней внизу
float4 _FleshLight;     // x доля света по росту; y доля по наклону поверхности; z насыщенность одежды; w разброс одежды по врагам
float4 _FleshHot;       // нарост на свету
float4 _FleshMid;       // нарост в полутени
float4 _FleshDeep;      // нарост в тени
float4 _FleshBlood;     // пятна под наростами, w сила
float4 _FleshAmount;    // x сколько наростов; y размер очагов; z размер комков; w высота
float4 _FleshVeins;     // x сколько жил; y толщина; z сила черноты; w размах пульса
float4 _FleshBoil;      // нарывы: x у какой доли врагов; y радиус надувшегося, доли роста; z раз во сколько секунд надувается; w сколько секунд держится
float4 _FleshMoment;    // x секунды мира; y сколько раз в секунду меняется рисунок, 0 плавно; z во сколько раз ярче надувшийся нарыв, в прицеле больше единицы

float3 FleshHash(uint3 v)
{
    v = v * 1664525u + 1013904223u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    v = v ^ (v >> 16u);
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    return float3(v >> 8u) * (1.0 / 16777216.0);
}

// Знак личного числа не в счёт: минус значит, что нарыв уже лопнул (на кусках того, кого он разорвал).
float3 FleshLuck(float seed, uint n) { return FleshHash(uint3(uint(abs(seed) * 65535.0 + 0.5), n, 77u)); }

// Гладкий шум со своей производной: x значение −1…1, yzw наклон.
float4 FleshNoise(float3 p)
{
    float3 cell = floor(p), f = p - cell;
    float3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0), du = 30.0 * f * f * (f * (f - 2.0) + 1.0);
    uint3 c = uint3(int3(cell) + 4096);
    float a = FleshHash(c).x, b = FleshHash(c + uint3(1u, 0u, 0u)).x, d = FleshHash(c + uint3(0u, 1u, 0u)).x, e = FleshHash(c + uint3(1u, 1u, 0u)).x;
    float g = FleshHash(c + uint3(0u, 0u, 1u)).x, h = FleshHash(c + uint3(1u, 0u, 1u)).x, i = FleshHash(c + uint3(0u, 1u, 1u)).x, j = FleshHash(c + uint3(1u, 1u, 1u)).x;
    float k0 = a, k1 = b - a, k2 = d - a, k3 = g - a, k4 = a - b - d + e, k5 = a - d - g + i, k6 = a - b - g + h, k7 = -a + b + d - e + g - h - i + j;
    float value = k0 + k1 * u.x + k2 * u.y + k3 * u.z + k4 * u.x * u.y + k5 * u.y * u.z + k6 * u.z * u.x + k7 * u.x * u.y * u.z;
    float3 slope = du * float3(k1 + k4 * u.y + k6 * u.z + k7 * u.y * u.z, k2 + k5 * u.z + k4 * u.x + k7 * u.z * u.x, k3 + k6 * u.x + k5 * u.y + k7 * u.x * u.y);
    return float4(value * 2.0 - 1.0, slope * 2.0);
}

// Личное у каждого врага.
struct FleshSelf
{
    float3 shift;     // свой кусок шума
    float amount;     // насколько зарос
    float lumps;      // размер комков
    float veins;      // комки или жилы
    float3 tint;      // оттенок наростов
    float phase;
};

FleshSelf FleshOf(float seed)
{
    FleshSelf self;
    float3 a = FleshLuck(seed, 1u), b = FleshLuck(seed, 2u), c = FleshLuck(seed, 3u);
    self.shift = floor(a * 900.0) + b;
    self.amount = lerp(0.5, 1.35, c.x * c.x); // большинство тронуто слегка, немногие заросли целиком
    self.lumps = lerp(0.72, 1.45, b.y);
    self.veins = lerp(0.35, 1.5, c.y);
    self.tint = c.z < 0.5 ? lerp(float3(1.0, 1.0, 1.0), float3(1.0, 0.45, 1.6), c.z * 2.0 * 0.35) : lerp(float3(1.0, 1.0, 1.0), float3(1.05, 1.9, 0.7), (c.z - 0.5) * 2.0 * 0.4);
    self.phase = a.z * 6.2831853;
    return self;
}

// Очаги: четыре места на теле, от большого к мелким. Рост врага принят за 1, поза покоя с руками в стороны.
float4 FleshSpot(float seed, uint n)
{
    float3 a = FleshLuck(seed, 10u + n), b = FleshLuck(seed, 20u + n);
    float side = a.x < 0.5 ? -1.0 : 1.0, front = b.x < 0.5 ? -1.0 : 1.0;
    float kind = a.y;
    float3 at;
    if (kind < 0.20) at = float3(side * 0.035, lerp(0.89, 0.97, a.z), front * 0.045);                       // голова
    else if (kind < 0.42) at = float3(side * lerp(0.06, 0.12, a.z), 0.815, front * 0.03);                    // плечо и шея
    else if (kind < 0.60) at = float3(side * lerp(0.15, 0.36, a.z), 0.79, 0.0);                              // рука
    else if (kind < 0.82) at = float3(side * lerp(0.0, 0.08, b.y), lerp(0.58, 0.75, a.z), front * 0.08);     // грудь, спина, живот
    else at = float3(side * 0.06, lerp(0.16, 0.45, a.z), front * 0.03);                                      // нога
    float size = (n == 0u ? lerp(0.12, 0.18, b.z) : n == 1u ? lerp(0.06, 0.12, b.z) : lerp(0.03, 0.07, b.z));
    return float4(at, size);
}

#ifdef FLESH_ROT
static float FleshCalm = 0.0; // труп: 1 — нарыв спал и больше не надувается, стрелять по нему уже незачем
#endif

// Нарыв: у некоторых врагов один нарост время от времени надувается, и тогда по нему можно попасть из прицела.
// По этой же арифметике попадание считает EnemyBoil.cs. Менять только вместе.
// xyz середина в позе покоя, w нынешний радиус, 0 — нарыва нет или он спал, тогда враг выглядит как все. full: 0 спал, 1 надулся.
float4 FleshBoilOf(float seed, out float full)
{
    full = 0.0;
    float3 a = FleshLuck(seed, 30u);
    if (a.x >= _FleshBoil.x) return float4(0.0, 0.0, 0.0, 0.0);
    float3 b = FleshLuck(seed, 31u), c = FleshLuck(seed, 32u);
    float side = b.x < 0.5 ? -1.0 : 1.0, front = b.y < 0.8 ? 1.0 : -1.0; // толпа бежит лицом к героине, поэтому чаще спереди
    float3 at;
    if (c.x < 0.36) at = float3(side * lerp(0.075, 0.105, c.y), 0.825, front * 0.02);                       // плечо
    else if (c.x < 0.60) at = float3(side * 0.03, 0.935, front * 0.03);                                     // голова
    else at = float3(side * lerp(0.0, 0.06, c.y), lerp(0.60, 0.74, c.z), front * 0.075);                    // живот, грудь, спина
    float now = _FleshMoment.y > 0.0 ? floor(_FleshMoment.x * _FleshMoment.y + frac(abs(seed) * 91.7)) / _FleshMoment.y : _FleshMoment.x;
    float t = frac(now / _FleshBoil.z + a.y) * _FleshBoil.z;
    full = smoothstep(0.0, 0.9, t) * (1.0 - smoothstep(0.9 + _FleshBoil.w, 1.4 + _FleshBoil.w, t));
#ifdef FLESH_ROT
    full *= 1.0 - FleshCalm;
#endif
    if (seed < 0.0) full = 1.0; // лопнул: дыра остаётся навсегда
    return float4(at, _FleshBoil.y * lerp(0.85, 1.15, a.z) * full);
}

// x заражение: 1 в середине очага, 0 на краю комков, дальше в минус; y то же, но стёкшее вниз: для пятен крови.
float2 FleshReach(float3 p, float seed, FleshSelf self, float wobble)
{
    // Кровь течёт к ногам, а по руке к кисти.
    float arm = smoothstep(0.09, 0.17, abs(p.x)) * smoothstep(0.66, 0.72, p.y);
    float3 out1 = float3(p.x < 0.0 ? -1.0 : 1.0, 0.0, 0.0);
    float close = -8.0, wet = -8.0;
    for (uint n = 0u; n < 4u; n++)
    {
        float4 spot = FleshSpot(seed, n);
        float size = spot.w * _FleshAmount.y * self.amount;
        float3 q = p - spot.xyz;
        close = max(close, 1.0 - length(q) / size);
        q -= out1 * (max(dot(q, out1), 0.0) * 0.6 * arm);
        q.y += max(-q.y, 0.0) * 0.6 * (1.0 - arm);
        wet = max(wet, 1.0 - length(q) / (size * 1.5));
    }
    return float2(close + wobble * 0.34, wet + wobble * 0.22);
}

// Комки: шары в сетке. Возвращает высоту (доли клетки) и наклон, crease — близко ли второй комок: там чёрная складка.
float4 FleshBalls(float3 p, float reach, float density, uint salt, float beat, float phase, out float crease, out float luck, out float dome)
{
    float3 q = p - 0.5, cell = floor(q), f = q - cell;
    float best = 0.0, second = 0.0;
    float3 slope = float3(0.0, 0.0, 0.0);
    luck = 0.0; dome = 0.0;
    uint3 c = uint3(int3(cell) + 4096);
    for (uint i = 0u; i < 8u; i++)
    {
        uint3 corner = uint3(i & 1u, (i >> 1u) & 1u, (i >> 2u) & 1u);
        float3 r = FleshHash(c + corner + uint3(salt * 131u, 0u, 0u));
        float3 d = f - float3(corner) - (r - 0.5) * 0.5;
        float size = saturate(reach * 1.5 + density - r.y * 0.9);
        size = (0.30 + 0.45 * r.z) * sqrt(size) * (1.0 + beat * sin(phase + r.x * 6.2831853 + r.z * 9.0));
        size = min(size, 0.75);
        float left = size * size - dot(d, d);
        if (left <= 0.0) continue;
        float high = sqrt(left);
        if (high > best) { second = best; best = high; slope = -d / max(high, size * 0.35); luck = r.z; dome = left / (size * size); }
        else second = max(second, high);
    }
    crease = best > 0.0 ? smoothstep(0.16, 0.0, best - second) * step(0.0001, second) : 0.0;
    return float4(best, slope);
}

struct FleshSkin
{
    float height;   // насколько выпирает, доли роста
    float3 slope;   // наклон этой высоты по месту на теле
    float lump;     // 1 на наросте
    float vein;     // 1 на жиле
    float blood;    // 0…1 мягкое пятно
    float dark;     // 0…1 чернота у корней и в складках
    float glow;     // биение
    float tone;     // случайный тон комка
    float dome;     // 1 на макушке комка, 0 у его края
    float boil;     // 1 на надувшемся нарыве, вид у него тот же, но в прицеле он ярче
    float4 stain;   // кровь от ударов: цвет, уже умноженный на плотность, и плотность
};

// Сами наросты и жилы. Вершинам хватает крупных комков, мелочь считают только пиксели (fine).
void FleshGrow(inout FleshSkin skin, FleshSelf self, float4 wide, float2 reach, float3 p, float time, bool fine)
{
    float phase = time * 5.2 + self.phase;
    float crease, luck, dome, dome2;
    float scale = 13.0 / (self.lumps * _FleshAmount.z);
    float4 big = FleshBalls(p * scale + self.shift + wide.yzw * 0.02, reach.x, 0.1, 1u, _FleshVeins.w, phase, crease, luck, dome);
    skin.height = big.x * sqrt(dome) / scale; skin.slope = big.yzw; skin.dome = dome;
    skin.lump = big.x > 0.0 ? 1.0 : 0.0;
    skin.dark = crease; skin.tone = luck;
    if (!fine) return;

    // Мелкие пузыри: вокруг очага и поверх больших.
    float small = scale * 2.7, crease2, luck2;
    float4 tiny = FleshBalls(p * small + self.shift * 1.7, reach.x * 0.8 - 0.05, 0.22, 2u, _FleshVeins.w, phase * 1.3, crease2, luck2, dome2);
    if (tiny.x > 0.0)
    {
        skin.slope = big.x > 0.0 ? big.yzw * 0.75 + tiny.yzw * 0.6 : tiny.yzw;
        skin.height += tiny.x / small * 0.7;
        skin.lump = 1.0;
        skin.dome = big.x > 0.0 ? saturate(dome * 0.75 + dome2 * 0.4) : dome2;
        skin.dark = max(skin.dark, crease2 * 0.8);
        skin.tone = lerp(skin.tone, luck2, 0.6);
    }
    // Чёрный корень: полоса вокруг каждого комка.
    float gap = smoothstep(-0.35, 0.55, reach.x);
    skin.dark = max(skin.dark, gap * (1.0 - skin.lump));

    // Жилы: расползаются дальше комков, к концам тоньше и рвутся, чтобы не вышло ровных петель.
    float4 warp = FleshNoise(p * 24.0 + self.shift.yzx);
    float4 line1 = FleshNoise(p * 11.0 + self.shift.zxy + warp.yzw * 0.045);
    float4 line2 = FleshNoise(p * 26.0 + self.shift.yxz + warp.zwy * 0.05);
    float grip = saturate(reach.x * 0.8 + 0.95);
    float width1 = _FleshVeins.y * self.veins * grip * smoothstep(-0.35, 0.35, warp.x + grip - 0.5);
    float width2 = _FleshVeins.y * 0.75 * self.veins * smoothstep(0.35, 1.0, grip) * smoothstep(-0.2, 0.4, line1.x);
    float off1 = abs(line1.x) / max(length(line1.yzw), 0.03), off2 = abs(line2.x) / max(length(line2.yzw), 0.03);
    // Там, где шум почти плоский, линия расплылась бы в пятно.
    float thin1 = smoothstep(0.20, 0.08, abs(line1.x)), thin2 = smoothstep(0.20, 0.08, abs(line2.x));
    float vein = max(smoothstep(width1, width1 * 0.6, off1) * step(0.004, width1) * thin1, smoothstep(width2, width2 * 0.6, off2) * step(0.004, width2) * thin2);
    float shade = max(smoothstep(width1 * 3.2, width1 * 0.8, off1) * thin1 * smoothstep(0.002, 0.02, width1), smoothstep(width2 * 3.0, width2 * 0.8, off2) * thin2 * smoothstep(0.002, 0.02, width2));
    skin.vein = (1.0 - skin.lump) * vein * _FleshVeins.x;
    skin.dark = max(skin.dark, (1.0 - skin.lump) * shade * 0.8 * grip);
    skin.glow = 0.5 + 0.5 * sin(phase - reach.x * 7.0);
}

// Надувшийся нарыв: те же комки, что и у обычного нароста, только большие и растянутые на шаре. Рисунок и цвета общие.
void FleshSwell(inout FleshSkin skin, FleshSelf self, float4 boil, float full, float3 p, float time, bool fine)
{
    float beat = time * 9.0 + self.phase, size = boil.w * (1.0 + _FleshVeins.w * 0.55 * full * sin(beat));
    float3 q = p - boil.xyz;
    float near = 1.0 - dot(q, q) / (size * size);
    if (near <= 0.0)
    {
        // Вокруг шара чёрный корень и кровь.
        float root = smoothstep(-0.9, 0.0, near) * full;
        skin.dark = max(skin.dark, root * root * (1.0 - skin.lump));
        skin.blood = max(skin.blood, smoothstep(-3.0, 0.0, near) * full);
        return;
    }
    float high = sqrt(near), scale = 1.45 / size;
    float crease, luck, dome, crease2 = 0.0, luck2 = 0.5, dome2 = 0.0, on = 0.0;
    float4 big = FleshBalls(q * scale + self.shift, 1.0, 0.45, 1u, _FleshVeins.w, beat, crease, luck, dome);
    float4 tiny = float4(0.0, 0.0, 0.0, 0.0);
    if (fine)
    {
        tiny = FleshBalls(q * scale * 2.6 + self.shift * 1.7, 0.45, 0.15, 2u, _FleshVeins.w, beat * 1.3, crease2, luck2, dome2);
        on = tiny.x > 0.0 ? 1.0 : 0.0;
    }
    skin.height = max(skin.height * (1.0 - near), size * high * (0.95 * smoothstep(0.0, 0.35, near + 0.12) + 0.30 * big.x));
    skin.slope = -0.55 * q / (size * max(high, 0.3)) + big.yzw * 0.8 + tiny.yzw * (0.5 * on);
    // Между комками не дыра до одежды, а мясо самого шара: темнее, но живое.
    float bare = big.x > 0.0 || on > 0.0 ? 0.0 : 1.0;
    skin.lump = 1.0;
    skin.dome = max(saturate(dome * 0.85 + dome2 * 0.35 * on), 0.45 * near);
    skin.tone = lerp(luck, luck2, 0.5 * on);
    skin.dark = max(max(crease, crease2 * 0.7 * on), max(0.6 * bare, smoothstep(0.16, 0.0, near)));
    skin.vein = 0.0;
    skin.boil = full;
    skin.glow = 0.5 + 0.5 * sin(beat);
}

// Весь рисунок в одной точке.
FleshSkin FleshAt(float3 p, float seed, float time, bool fine)
{
    FleshSkin skin;
    skin.height = 0.0; skin.slope = float3(0.0, 0.0, 0.0); skin.stain = float4(0.0, 0.0, 0.0, 0.0);
    skin.lump = 0.0; skin.vein = 0.0; skin.dark = 0.0; skin.glow = 0.0; skin.tone = 0.0; skin.dome = 0.0; skin.boil = 0.0;
    FleshSelf self = FleshOf(seed);
    float4 wide = FleshNoise(p * 9.0 + self.shift);
    float2 reach = FleshReach(p, seed, self, wide.x) + (_FleshAmount.x - 1.0) * 0.6;
    skin.blood = smoothstep(-0.10, 0.80, reach.y);
    FLESH_BRANCH if (reach.x > -1.6) FleshGrow(skin, self, wide, reach, p, time, fine);
    float full;
    float4 boil = FleshBoilOf(seed, full);
    FLESH_BRANCH if (boil.w > 0.004)
    {
        if (seed >= 0.0) FleshSwell(skin, self, boil, full, p, time, fine);
        else
        {
            // Лопнул: на его месте чёрная дыра в крови.
            float hole = length(p - boil.xyz) / _FleshBoil.y;
            skin.blood = max(skin.blood, smoothstep(2.2, 0.9, hole));
            skin.dark = max(skin.dark, smoothstep(1.1, 0.6, hole));
            skin.lump *= smoothstep(0.8, 1.1, hole);
        }
    }
    return skin;
}

// Цвет без контрового света. normal уже с рельефом наростов, up — куда вверх.
float3 FleshColor(float3 cloth, FleshSkin skin, float3 p, float seed, float rise, float facing, float toRim)
{
    float3 own = FleshLuck(seed, 5u);
    FleshSelf self = FleshOf(seed);
    // Свет сверху вниз: по росту и по наклону поверхности, без границ. К ступням уходит в черноту.
    float tall = smoothstep(0.02, 1.02, p.y), tilt = smoothstep(0.0, 1.0, saturate(rise * 0.5 + 0.5));
    float light = saturate(lerp(1.0, tall, _FleshLight.x) * lerp(1.0, tilt, _FleshLight.y));
    float3 lit = lerp(_FleshBottom.rgb, _FleshTop.rgb, light * lerp(light, 1.0, 0.35));

    float grey = dot(cloth, float3(0.2126, 0.7152, 0.0722));
    float3 body = lerp(float3(grey, grey, grey), cloth, _FleshLight.z);
    body *= 1.0 + (own.x - 0.5) * _FleshLight.w;
    body = lerp(body, body * (0.75 + 0.5 * own), _FleshLight.w * 0.6);
    body *= lit;

    float soak = skin.blood * _FleshBlood.w;
    body = lerp(body, _FleshBlood.rgb * (0.25 + 0.75 * light), saturate(soak));
    body *= 1.0 - saturate(skin.dark) * _FleshVeins.z;

    // Кровь от ударов лежит на одежде и на наростах, свет у неё общий с телом, но в черноту она не уходит.
    float3 fresh = skin.stain.rgb * (0.35 + 0.65 * light);
    body = body * (1.0 - skin.stain.w) + fresh;

    // Наросты: свой свет, ярче одежды. Макушка горит, края и складки уходят в черноту.
    float shine = (0.35 + 0.65 * tilt) * (0.6 + 0.4 * tall) * lerp(0.25, 1.0, smoothstep(0.0, 0.95, skin.dome)) * lerp(0.35, 1.0, smoothstep(0.05, 0.75, facing));
    shine = saturate(shine * (0.85 + 0.3 * skin.tone) * (0.9 + _FleshVeins.w * 2.0 * (skin.glow - 0.5)));
    float3 meat = lerp(_FleshDeep.rgb, _FleshMid.rgb, smoothstep(0.06, 0.52, shine));
    meat = lerp(meat, _FleshHot.rgb, smoothstep(0.55, 1.10, shine)) * self.tint;
    // На каждом комке свой жёсткий серп с той же стороны, что и контровой свет.
    float crescent = smoothstep(0.50, 0.44, facing) * smoothstep(0.05, 0.12, toRim) * (1.0 - skin.dark);
    meat = lerp(meat, lerp(_FleshHot.rgb, _FleshRim.rgb, 0.35), crescent * _FleshRim.w * 0.9);
    // Пока героиня целится, надувшийся нарыв разгорается: видно, куда стрелять. В остальное время он такой же, как все наросты.
    float lamp = max(_FleshMoment.z - 1.0, 0.0) * skin.boil * (0.8 + 0.4 * skin.glow);
    meat += (meat + _FleshHot.rgb * (0.6 * smoothstep(0.1, 0.9, facing) * lerp(0.3, 1.0, skin.dome))) * lamp;

    float3 color = lerp(body, meat * (1.0 - skin.dark * 0.92), skin.lump);
    color = lerp(color, color * (1.0 - skin.stain.w) + fresh, skin.lump * 0.8);
    return lerp(color, lerp(_FleshMid.rgb, _FleshHot.rgb, 0.35 * skin.glow) * self.tint * (0.35 + 0.65 * light), saturate(skin.vein) * (1.0 - skin.lump));
}

// Бомба пухнет. Сначала шаром надувается живот, потом по всему телу один за другим выскакивают волдыри: рывком, с перелётом, и дрожат.
struct FleshPuff
{
    float height;  // насколько выпирает, доли роста
    float3 slope;  // наклон этой высоты по месту на теле
    float dome;    // 1 на макушке волдыря, 0 на краю и вне его
    float edge;    // 1 в складке вокруг волдыря
    float lamp;    // сила накала этого волдыря, у каждого своя
};

static const float4 FleshSores[10] = // xyz место в позе покоя, w радиус
{
    float4(0.050, 0.625, 0.080, 0.085), float4(-0.065, 0.735, 0.060, 0.062), float4(0.110, 0.815, 0.000, 0.066), float4(-0.045, 0.640, -0.085, 0.080), float4(0.060, 0.755, -0.060, 0.060),
    float4(-0.165, 0.790, 0.000, 0.052), float4(0.030, 0.930, 0.030, 0.055), float4(-0.070, 0.440, 0.035, 0.062), float4(0.075, 0.330, 0.020, 0.052), float4(0.260, 0.790, 0.000, 0.042)
};

FleshPuff FleshPuffAt(float3 p, float seed, float4 puff)
{
    FleshPuff o;
    o.dome = 0.0; o.edge = 0.0; o.lamp = 0.0;
    float ripe = puff.x, flip = FleshLuck(seed, 60u).x < 0.5 ? -1.0 : 1.0;
    // Живот.
    float3 wide = float3(1.0, 0.85, 1.0), q = (p - float3(0.0, 0.64, 0.0)) * wide;
    float in_ = saturate(1.0 - dot(q, q) / 0.0441), full = 0.068 * smoothstep(0.0, 0.85, ripe) * (0.92 + 0.16 * puff.y);
    o.height = full * in_ * in_ * (3.0 - 2.0 * in_);
    o.slope = q * wide * (-full * 6.0 * in_ * (1.0 - in_) * 2.0 / 0.0441);
    // Волдыри.
    float best = 0.0, second = 0.0;
    float3 lean = float3(0.0, 0.0, 0.0);
    for (int i = 0; i < 10; i++)
    {
        float3 luck = FleshLuck(seed, 61u + uint(i));
        float t = saturate((ripe - 0.06 - 0.066 * float(i)) / 0.26);
        float size = FleshSores[i].w * (0.75 + 0.5 * luck.x) * (1.0 - exp(-6.0 * t) * cos(10.0 * t)) * (1.0 + 0.10 * (puff.y - 0.5) * (luck.y < 0.5 ? -1.0 : 1.0));
        if (t <= 0.0 || size < 0.002) continue;
        float3 d = p - FleshSores[i].xyz * float3(flip, 1.0, 1.0) - (luck - 0.5) * 0.03;
        float near = 1.0 - dot(d, d) / (size * size);
        o.edge = max(o.edge, smoothstep(-0.35, 0.0, near) * (1.0 - smoothstep(0.0, 0.18, near)));
        if (near <= 0.0) continue;
        float high = size * sqrt(near) * 0.85;
        if (high > best)
        {
            second = best;
            best = high;
            lean = d * (-0.7225 / max(high, size * 0.35));
            o.dome = near;
            o.lamp = 0.55 + 0.45 * (luck.y < 0.5 ? puff.y : 1.0 - puff.y);
        }
        else second = max(second, high);
    }
    o.edge = max(o.edge, second > 0.0 ? smoothstep(0.012, 0.0, best - second) : 0.0);
    o.height = (o.height + best) * puff.z;
    o.slope = (o.slope + lean) * puff.z;
    return o;
}

// Ток и жар на теле. shock: x ток, y жар изнутри, z побелело, w номер рисунка.
// Ток: тело темнеет до силуэта, горит только край, на каждом рисунке с другой силой. Сами разряды по телу рисует GunSim.
// Жар: идёт из груди и расползается к рукам и ногам. Середина накалена, к краям тела остывает, поэтому видно, что светит изнутри.
float3 FleshShock(float3 color, float4 shock, FleshPuff puff, float3 p, float seed, float facing, float3 white, float3 volt, float3 fire)
{
    float edge = 1.0 - saturate(facing);
    FLESH_BRANCH if (shock.x > 0.0)
    {
        float power = shock.x * (0.55 + 0.45 * FleshLuck(seed, uint(shock.w) + 40u).x);
        color = lerp(color, color * 0.35 + volt * 0.10, power);
        color += (volt * (0.9 * edge * edge) + white * (0.35 * pow(edge, 5.0))) * power;
    }
    FLESH_BRANCH if (shock.y > 0.0)
    {
        float far = length((p - float3(0.0, 0.70, 0.0)) * float3(1.0, 0.8, 1.0));
        float heat = shock.y * smoothstep(1.0, 0.0, far / lerp(0.18, 0.95, shock.y)), core = heat * saturate(facing);
        color = color * (1.0 - 0.75 * heat) + fire * (heat * (0.14 + 0.85 * core) * (0.55 + 0.75 * shock.y * shock.y)) + white * (0.07 * core * core * core);
        // Волдырь просвечивает: макушка тонкая и горит, к краю темнеет, вокруг тонкая тёмно-красная складка.
        color = lerp(color, fire * (0.10 + 1.7 * puff.lamp * puff.dome * puff.dome * (0.35 + 0.65 * saturate(facing))) + white * (0.22 * pow(puff.dome, 6.0) * puff.lamp), smoothstep(0.0, 0.12, puff.dome));
        color = lerp(color, fire * 0.05, 0.7 * puff.edge);
        color = lerp(color, white * 0.8, shock.z);
    }
    return color;
}

// Обгорает. Огонь начинает с груди и ползёт к рукам, ногам и голове: впереди раскалённая кромка, за ней чёрное, и в чёрном тлеют пятна.
// burn: 0…1 чернота ползёт, дальше тело чёрное, а пятна тлеют и к тройке почти гаснут.
float3 FleshChar(float3 color, float burn, float3 p, float seed, float picture, float facing, float3 white, float3 fire)
{
    float3 shift = FleshLuck(seed, 45u) * 60.0;
    float4 rag = FleshNoise(p * 14.0 + shift);
    float far = length((p - float3(0.0, 0.72, 0.03)) * float3(1.0, 0.8, 1.0)) + rag.x * 0.05;
    float front = burn * 0.85 - 0.04 - far; // больше нуля — уже прошло
    float eaten = smoothstep(0.0, 0.05, front), lip = smoothstep(-0.05, 0.0, front) * smoothstep(0.05, 0.0, front);
    // Тлеющие пятна дышат: на каждом рисунке чуть другие.
    float ember = FleshNoise(p * 21.0 + shift.zxy + picture * 0.13).x * 0.65 + rag.x * 0.35;
    float glow = smoothstep(0.18, 0.55, ember) * eaten * lerp(1.0, 0.22, smoothstep(1.2, 3.0, burn));
    color = lerp(color, color * 0.07 + fire * 0.012, eaten);
    color += fire * (glow * 1.1 * (0.4 + 0.6 * saturate(facing))) + fire * (0.9 * lip);
    return color;
}

// Лёд. Гладкая толстая глазурь: наплывы, у ступней намёрзло, с рук и подбородка висят сосульки. Граней на теле нет нарочно: форма гладкая, и свет это выдаёт.
// Настоящие сколы появляются, только когда он разбивается, см. IceBreak.shader.
struct FleshFrost
{
    float height; // толщина льда, доли роста
    float3 slope; // наклон этой толщины по месту на теле
    float on;     // 1 — здесь уже лёд
    float lip;    // только что схватилось
};

// down — насколько поверхность смотрит вниз: там висят сосульки.
FleshFrost FleshIceAt(float3 p, float seed, float cold, float down)
{
    FleshFrost o;
    float3 shift = FleshLuck(seed, 70u) * 90.0;
    float4 wave = FleshNoise(p * 8.0 + shift), drip = FleshNoise(p * float3(30.0, 9.0, 30.0) + shift.zxy);
    float front = cold * 1.30 - p.y - 0.10 * (0.5 + 0.5 * wave.x), grown = smoothstep(0.0, 0.16, front); // от ног к голове
    o.on = smoothstep(0.0, 0.03, front);
    o.lip = o.on * smoothstep(0.14, 0.02, front);
    float hang = saturate(drip.x * 1.5 - 0.15) * down;
    o.height = (0.011 + 0.006 * wave.x + 0.055 * hang * hang + 0.022 * smoothstep(0.10, 0.0, p.y)) * grown;
    o.slope = wave.yzw * (8.0 * 0.006 * grown);
    return o;
}

// Что видно внутри льда. Луч преломляется на поверхности и идёт вглубь, по дороге встречает изогнутые трещины: это поверхности, на которых шум равен нулю.
// Поэтому у них есть настоящая глубина: они сдвигаются относительно тела, когда смотришь сбоку, и вспыхивают, когда поймают свет.
// q — место в метрах, едет вместе с телом. x трещины, y муть.
float2 IceInside(float3 q, float3 N, float3 V)
{
    float3 ray = refract(-V, N, 0.76), half_ = normalize(V + float3(0.25, 0.9, 0.1));
    float4 last = FleshNoise(q * 8.0);
    float veil = 0.0, milk = 0.0;
    for (int i = 1; i <= 5; i++)
    {
        float t = 0.034 * float(i);
        float4 next = FleshNoise((q + ray * t) * 8.0);
        if (last.x * next.x < 0.0)
        {
            float u = last.x / (last.x - next.x), deep = t - 0.034 * (1.0 - u);
            float3 side = normalize(lerp(last.yzw, next.yzw, u) + 0.0001);
            float edge = 1.0 - abs(dot(side, ray)), patch_ = smoothstep(-0.25, 0.35, FleshNoise((q + ray * deep) * 5.0 + 31.7).x);
            veil += (0.10 + 0.9 * edge * edge + 1.1 * pow(abs(dot(side, half_)), 14.0)) * patch_ * exp(-deep * 9.0) * (1.0 - saturate(veil));
        }
        milk += saturate(next.x * 0.9 + 0.1) * exp(-t * 14.0);
        last = next;
    }
    return float2(veil, milk * 0.3);
}

// Лёд поверх color. N — его поверхность, V — на камеру; Nin и Vin — то же в осях, в которых задано q (у куска они повёрнуты вместе с ним).
float3 IceOver(float3 color, float3 N, float3 V, float3 q, float3 Nin, float3 Vin, float snow, float3 white, float3 ice)
{
    float facing = saturate(dot(N, V)), up = N.y * 0.5 + 0.5;
    float path = min(0.045 / max(facing, 0.12), 0.24); // сквозь сколько льда смотрим, м: у края тела намного больше
    float2 inside = IceInside(q, Nin, Vin);
    float3 through = exp(-float3(15.0, 4.2, 1.7) * path);
    float3 body = color * 0.62 * through + ice * ((1.0 - exp(-path * 7.0)) * (0.05 + 0.16 * up * up) + 0.10 * inside.y * up);
    body += (ice * 0.22 + white * 0.13) * inside.x * (0.35 + 0.65 * up);
    // Небо отражается сильнее у края, а верхний свет ложится чётким мокрым бликом.
    float3 mirror = reflect(-V, N);
    float fresnel = 0.03 + 0.97 * pow(1.0 - facing, 4.0), gloss = smoothstep(0.86, 0.90, dot(mirror, normalize(float3(0.35, 0.92, 0.10))));
    body = lerp(body, ice * 0.10 + white * (0.02 + 0.17 * smoothstep(-0.2, 0.8, mirror.y)), fresnel * 0.8);
    body += white * (0.20 * gloss);
    // Иней лежит сверху: матовый, внутрь сквозь него не видно.
    return lerp(body, ice * 0.10 + white * (0.05 + 0.13 * up), snow);
}

float3 FleshIced(float3 color, FleshFrost frost, float3 p, float seed, float3 N, float3 V, float3 q, float3 white, float3 ice)
{
    float grain = FleshNoise(p * 26.0 + FleshLuck(seed, 71u) * 50.0).x;
    float snow = smoothstep(0.62, 0.95, N.y + 0.28 * grain) * 0.75;
    return lerp(color, IceOver(color, N, V, q, N, V, snow, white, ice) + (white * 0.06 + ice * 0.25) * frost.lip, frost.on);
}

// Мятеж. От груди расходится другой цвет: одежда гаснет, а всё, что на нём наросло, загорается цветом мятежа вместо красного.
float3 FleshTurn(float3 color, FleshSkin skin, float3 p, float seed, float turn, float facing, float3 white, float3 riot, out float turned)
{
    float rag = FleshNoise(p * 14.0 + FleshLuck(seed, 47u) * 60.0).x;
    float front = turn * 0.90 - 0.04 - length((p - float3(0.0, 0.72, 0.03)) * float3(1.0, 0.8, 1.0)) - rag * 0.05;
    turned = smoothstep(0.0, 0.05, front);
    float lip = smoothstep(-0.05, 0.0, front) * smoothstep(0.08, 0.0, front) * step(turn, 0.999), edge = 1.0 - saturate(facing);
    float grey = dot(color, float3(0.30, 0.55, 0.15)), grown = saturate(max(skin.lump, skin.vein));
    // Тело гаснет почти до силуэта, а в груди горит: заросших слегка видно не хуже, чем заросших целиком.
    float3 q = (p - float3(0.0, 0.70, 0.02)) * float3(1.0, 0.75, 1.0);
    float heart = exp(-dot(q, q) * 130.0) * saturate(facing) * (0.75 + 0.25 * skin.glow) * (0.65 + 0.7 * smoothstep(-0.35, 0.45, rag));
    float3 body = lerp(float3(grey, grey, grey), color, 0.4) * 0.12 + riot * (0.004 + 0.22 * edge * edge * edge * edge + 0.42 * heart * heart) + white * (0.04 * heart * heart);
    float3 meat = riot * (0.12 + 1.7 * saturate(grey * 1.7) * (0.45 + 0.55 * skin.dome)) + white * (0.12 * pow(saturate(skin.dome), 5.0) * saturate(facing));
    return lerp(color, lerp(body, meat * (1.0 - 0.85 * skin.dark), grown), turned) + (riot * 0.9 + white * 0.12) * lip;
}
#endif
