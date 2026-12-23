#ifndef MUSOU_SPEED_LINES_CORE
#define MUSOU_SPEED_LINES_CORE

// Ветер вокруг бега. О Unity ничего не знает: кадр и маску героини даёт тот, кто подключает, через SPEED_SCENE(uv) и SPEED_FREE(uv).
//
// Струи лежат на «трубе» вокруг направления бега. Бежит от камеры — расходятся из точки, бежит вбок — становятся параллельными.
// Они непрерывно плывут навстречу бегу. Живут только у рамки экрана, середина кадра всегда чистая.

float4 _SpeedAxis;   // xyz куда бежит, в осях камеры (x вправо, y вверх, z вглубь); w сколько ветра уже пролетело
float4 _SpeedView;   // xy тангенсы половин угла обзора, z высота кадра в пикселях, w соотношение сторон
float2 _SpeedClear;  // x где от середины к рамке начинается ветер (0 середина, 1 рамка), y на каком расстоянии набирает полную силу
float4 _SpeedShape;  // x сила 0…1, y густота, z толщина, w мазки: насколько тянут картинку
float4 _SpeedWhite;  // rgb цвет, a непрозрачность
float _SpeedLength;  // длина струи
float _SpeedShade;   // насколько притушены края кадра, чтобы белое читалось на светлом

float4 SpeedHash(float2 p)
{
    float4 q = frac(p.xyxy * float4(0.1031, 0.1030, 0.0973, 0.1099));
    q += dot(q, q.wzxy + 33.33);
    return frac((q.xxyz + q.yzzw) * q.zywx);
}

// Один слой струй. turn место по кругу 0…1, along место вдоль трубы, rho удалённость от точки схода (0 в ней, 1 сбоку).
float SpeedWind(float turn, float along, float rho, float aa, float cells, float seed, float density, float width)
{
    float x = turn * cells, id = floor(x), f = x - id - 0.5;
    float4 own = SpeedHash(float2(id, seed));
    float period = 3.2 * _SpeedLength;
    float flow = (along + _SpeedAxis.w * lerp(0.75, 1.3, own.x)) / period + own.y * 17.0;
    float part = floor(flow), t = flow - part; // t вдоль одной струи
    float4 h = SpeedHash(float2(id + 0.37 * cells, part + seed * 3.0));

    // Струя рождается и тает на ходу: быстро набирает, долго сходит на нет.
    float body = smoothstep(0.0, 0.30, t) * (1.0 - smoothstep(0.35, 0.95, t));
    body *= saturate((density - h.x) * 5.0);

    float off = f - (h.w - 0.5) * 0.20;
    float thick = lerp(0.028, 0.058, h.z * h.z) * width * (0.45 + 0.55 * body) * lerp(1.0, 0.5, smoothstep(0.7, 1.0, rho));
    float pixel = aa * cells;
    float soft = max(thick, pixel);
    // Одна кромка чуть чётче, другая расплывается, поэтому видно, что это поток, а не черта.
    off /= soft * (off * (h.y - 0.5) > 0.0 ? 2.4 : 1.0);
    return exp(-off * off) * body * (thick / soft) * smoothstep(0.06, 0.30, rho);
}

// uv 0…1, ноль внизу слева. scene цвет под этой точкой, free 0 на героине и 1 вокруг.
float3 SpeedLines(float2 uv, float3 scene, float free)
{
    float2 ndc = uv * 2.0 - 1.0;
    float power = _SpeedShape.x;
    // Расстояние меряется до рамки, а не до круга: кайма одинаково тонкая по всем сторонам, углы скруглены.
    float2 q = ndc * ndc;
    float edge = sqrt(sqrt(dot(q, q)));
    float rim = smoothstep(_SpeedClear.x, _SpeedClear.x + _SpeedClear.y, edge);

    float3 axis = _SpeedAxis.xyz;
    float3 ray = normalize(float3(ndc * _SpeedView.xy, 1.0));
    float3 side = normalize(cross(abs(axis.y) < 0.95 ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0), axis));
    float3 up = cross(axis, side);
    float2 ring = float2(dot(ray, side), dot(ray, up));
    float rho = max(length(ring), 0.0005);
    float turn = frac(atan2(ring.y, ring.x) / 6.2831853 + 0.5);
    float along = dot(ray, axis) / rho;
    float aa = 2.0 * _SpeedView.y / _SpeedView.z * ray.z / (rho * 6.2831853);

    // У краёв картинка сама мягко вытягивается вдоль бега.
    float3 colour = scene;
    float reach = rim * _SpeedShape.w * free;
    if (reach > 0.001)
    {
        float3 toward = axis * (axis.z < 0.0 ? -1.0 : 1.0); // к точке схода, которая перед камерой
        float slide = reach * min(rho, 0.4) / 8.0;
        // Сдвиг проб у каждого пикселя свой: вместо ступенек ровная дымка.
        float grain = frac(52.9829189 * frac(dot(uv * float2(_SpeedView.z * _SpeedView.w, _SpeedView.z), float2(0.06711056, 0.00583715)))) - 0.5;
        float weight = 1.0;
        for (int i = 1; i <= 8; i++)
        {
            float3 r = ray + toward * (slide * (i + grain));
            float2 to = r.xy / max(r.z, 0.05) / _SpeedView.xy * 0.5 + 0.5;
            float ok = SPEED_FREE(to); // саму героиню по кадру не размазываем
            colour += SPEED_SCENE(to) * ok;
            weight += ok;
        }
        colour /= weight;
    }
    colour *= 1.0 - _SpeedShade * power * rim * free;

    float dense = _SpeedShape.y * power, wide = _SpeedShape.z;
    float wind = SpeedWind(turn, along, rho, aa, 30.0, 31.0, 0.60 * dense, wide * 1.15) * rim;
    wind += SpeedWind(turn, along, rho, aa, 67.0, 47.0, 0.38 * dense, wide * 1.1) * rim;
    return lerp(colour, _SpeedWhite.rgb, saturate(wind) * _SpeedWhite.a * free);
}

#endif
