// Обычный LitData из HDRP, а перед ним отсев пикселей: чем меньше материальности, тем больше их пропущено.
// Тело при этом остаётся непрозрачным для движка, поэтому свет, тени и кровь на нём работают как раньше,
// а в ровную прозрачность пропуски сводит сглаживание камеры (TAA).
// Числа раз в кадр ставит PlayerFade.cs.

#define GetSurfaceAndBuiltinData LitSurfaceAndBuiltinData
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/LitData.hlsl"
#undef GetSurfaceAndBuiltinData

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

float4 _HeroFade;  // сколько потеряно, 0–1; сколько остаётся от края и от середины призрака; ширина перехода
float4 _HeroHeart; // середина тела, в мире; w — единица на размах: что дальше, тает раньше
float4 _HeroMelt;  // распад перед смертью: сколько уже растаяло, 0–1; ширина светлой каймы; её яркость
float4 _HeroHead;  // лицо, распадается последним; w — единица на рост
float4 _HeroHand;  // правая кисть тает первой; w — единица на радиус

#define HERO_STAYS 0x8000u // бит в Rendering Layer Mask: эта вещь не распадается (воткнутая катана)

float FadeHash(float3 p)
{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return frac((p.x + p.y) * p.z);
}

float FadeNoise(float3 p)
{
    float3 i = floor(p), f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    return lerp(
        lerp(lerp(FadeHash(i), FadeHash(i + float3(1, 0, 0)), f.x), lerp(FadeHash(i + float3(0, 1, 0)), FadeHash(i + float3(1, 1, 0)), f.x), f.y),
        lerp(lerp(FadeHash(i + float3(0, 0, 1)), FadeHash(i + float3(1, 0, 1)), f.x), lerp(FadeHash(i + float3(0, 1, 1)), FadeHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// Отбрасывает пиксели, которых уже нет. Возвращает свечение каймы там, где тело распадается.
float HeroFade(FragInputs input, float3 V)
{
    float3 at = GetAbsolutePositionWS(input.positionRWS);
    float glow = 0.0;

    if (_HeroMelt.x > 0.0 && (asuint(unity_RenderingLayer.x) & HERO_STAYS) == 0u)
    {
        float far = saturate(distance(at, _HeroHead.xyz) * _HeroHead.w - 0.1);
        float hand = saturate(1.0 - distance(at, _HeroHand.xyz) * _HeroHand.w);
        float order = 1.0 - max(far, hand); // 0 тает первым, 1 последним
        order = order * 0.85 + 0.15 * FadeNoise((at - _HeroHead.xyz) * 26.0);
        float left = order - _HeroMelt.x * 1.01;
        clip(left);
        glow = saturate(1.0 - left / _HeroMelt.y) * _HeroMelt.z;
    }

    if (_HeroFade.x > 0.0)
    {
        float facing = saturate(abs(dot(normalize(input.tangentToWorld[2]), V)));
        float inner = 1.0 - saturate(distance(at, _HeroHeart.xyz) * _HeroHeart.w);
        // Голова держится наравне с туловищем: она круглая и далеко от середины, без этого со спины героиня выглядит безголовой.
        float face = saturate(1.0 - distance(at, _HeroHead.xyz) / 0.45);
        facing = lerp(facing, 1.0, face * 0.5);
        inner = max(inner, face);
        float order = lerp(facing, inner, 0.4); // край силуэта и концы (пальцы, пряди) раньше, середина последней
        float gone = saturate((_HeroFade.x * (1.0 + _HeroFade.w) - order) / _HeroFade.w);
        gone = gone * gone * (3.0 - 2.0 * gone);
        float solid = 1.0 - gone * (1.0 - lerp(_HeroFade.y, _HeroFade.z, order));
#if SHADERPASS == SHADERPASS_SHADOWS
        int tick = 0; // тень размывается сама, мельтешить ей незачем
#else
        int tick = (int)_TaaFrameInfo.z;
#endif
        clip(solid - 0.999 * InterleavedGradientNoise(input.positionSS.xy, tick) - 0.0005);
    }
    return glow;
}

void GetSurfaceAndBuiltinData(FragInputs input, float3 V, inout PositionInputs posInput, out SurfaceData surfaceData, out BuiltinData builtinData)
{
    float glow = HeroFade(input, V);
    LitSurfaceAndBuiltinData(input, V, posInput, surfaceData, builtinData);
    builtinData.emissiveColor += glow * GetInverseCurrentExposureMultiplier();
}
