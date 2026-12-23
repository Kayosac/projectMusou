#ifndef MUSOU_HERO_SHADE
#define MUSOU_HERO_SHADE

// Чернота, которая съедает героиню без материальности: от стоп, кистей и оружия к груди. Одна и та же для самого тела (FadeLitData.hlsl)
// и для контура (HeroLines.shader). Числа раз в кадр ставит PlayerFade.cs.
// Место на теле меряем по костям, а не расстоянием до груди: иначе рука, прижатая к груди на бегу, вдруг снова стала бы цветной.

#define HERO_BONES 18

float4 _HeroShade;            // x граница: всё, что дальше неё от груди, уже чёрное; y шире этого алая кайма не бывает; z сколько костей; w 1 — чернота есть
float4 _HeroRight, _HeroAhead; // стороны героини, чтобы пятна поворачивались вместе с ней
float4 _HeroFrom[HERO_BONES]; // начало кости, w — насколько она далека от груди, 0–1
float4 _HeroTo[HERO_BONES];   // конец кости, w — то же для него
float _HeroThick[HERO_BONES]; // толщина тела вокруг кости, м

float ShadeHash(float3 p)
{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return frac((p.x + p.y) * p.z);
}

float ShadeNoise(float3 p)
{
    float3 i = floor(p), f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    return lerp(
        lerp(lerp(ShadeHash(i), ShadeHash(i + float3(1, 0, 0)), f.x), lerp(ShadeHash(i + float3(0, 1, 0)), ShadeHash(i + float3(1, 1, 0)), f.x), f.y),
        lerp(lerp(ShadeHash(i + float3(0, 0, 1)), ShadeHash(i + float3(1, 0, 1)), f.x), lerp(ShadeHash(i + float3(0, 1, 1)), ShadeHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// Насколько эта точка зашла за границу: больше нуля — чёрная, чуть меньше нуля — алая кайма.
float HeroShade(float3 at, bool tool)
{
    if (_HeroShade.w < 0.5) return -1.0;
    float far = 1.0, along = 0.0, nearest = 1e6;
    float3 off = 0.0;
    int bones = (int)_HeroShade.z;
    for (int i = 0; i < bones; i++)
    {
        float3 bone = _HeroTo[i].xyz - _HeroFrom[i].xyz;
        float share = saturate(dot(at - _HeroFrom[i].xyz, bone) / max(dot(bone, bone), 1e-6));
        float3 aside = at - _HeroFrom[i].xyz - bone * share;
        float gap = length(aside) - _HeroThick[i];
        if (gap < nearest)
        {
            nearest = gap;
            far = lerp(_HeroFrom[i].w, _HeroTo[i].w, share);
            along = far * 1.7 + i * 0.13;
            off = aside;
        }
    }
    if (tool) far = 1.0; // оружие уходит первым
    float3 spot = float3(dot(off, _HeroRight.xyz), along, dot(off, _HeroAhead.xyz));
    if (tool) spot = at - _HeroTo[0].xyz;
    float rag = ShadeNoise(spot * 9.0) * 0.6 + ShadeNoise(spot * 23.0) * 0.4 - 0.5; // край рваный, а не по линейке
    return far + rag * 0.26 - _HeroShade.x;
}

#endif
