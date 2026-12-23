#ifndef MUSOU_HERO_MELT
#define MUSOU_HERO_MELT

// Распад героини на свет перед смертью: от правой кисти и стоп к лицу. Один и тот же для самого тела (FadeLitData.hlsl)
// и для маски помех (HeroGlitch.shader). Числа раз в кадр ставит PlayerFade.cs.

float4 _HeroMelt;  // сколько уже растаяло, 0–1; ширина светлой каймы; её яркость
float4 _HeroHead;  // лицо, распадается последним; w — единица на рост
float4 _HeroHand;  // правая кисть тает первой; w — единица на радиус

float MeltHash(float3 p)
{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return frac((p.x + p.y) * p.z);
}

float MeltNoise(float3 p)
{
    float3 i = floor(p), f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    return lerp(
        lerp(lerp(MeltHash(i), MeltHash(i + float3(1, 0, 0)), f.x), lerp(MeltHash(i + float3(0, 1, 0)), MeltHash(i + float3(1, 1, 0)), f.x), f.y),
        lerp(lerp(MeltHash(i + float3(0, 0, 1)), MeltHash(i + float3(1, 0, 1)), f.x), lerp(MeltHash(i + float3(0, 1, 1)), MeltHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// Отбрасывает пиксели, которых уже нет. Возвращает свечение каймы там, где тело распадается.
float HeroMelt(float3 at)
{
    if (_HeroMelt.x <= 0.0) return 0.0;
    float far = saturate(distance(at, _HeroHead.xyz) * _HeroHead.w - 0.1);
    float hand = saturate(1.0 - distance(at, _HeroHand.xyz) * _HeroHand.w);
    float order = 1.0 - max(far, hand); // 0 тает первым, 1 последним
    order = order * 0.85 + 0.15 * MeltNoise((at - _HeroHead.xyz) * 26.0);
    float left = order - _HeroMelt.x * 1.01;
    clip(left);
    return saturate(1.0 - left / _HeroMelt.y) * _HeroMelt.z;
}

#endif
