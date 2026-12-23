// Обычный LitData из HDRP, а поверх него потеря материальности: чернота от стоп и кистей к груди (HeroShade.hlsl)
// и распад на смерти (HeroMelt.hlsl). Делаем это в самом материале, поэтому сглаживание, размытие в движении, пыль и огонь
// ложатся на чёрное тело так же, как на обычное. Числа раз в кадр ставит PlayerFade.cs.

#define GetSurfaceAndBuiltinData LitSurfaceAndBuiltinData
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/LitData.hlsl"
#undef GetSurfaceAndBuiltinData

#include "Assets/VFX/Fade/Shaders/HeroMelt.hlsl"
#include "Assets/VFX/Fade/Shaders/HeroShade.hlsl"

float4 _HeroInk;  // цвет черноты
float4 _HeroEdge; // цвет каймы

// Биты в Rendering Layer Mask.
#define HERO_STAYS 0x8000u // вещь не распадается (воткнутая катана)
#define HERO_TOOL 0x4000u  // оружие: чернеет первым

void GetSurfaceAndBuiltinData(FragInputs input, float3 V, inout PositionInputs posInput, out SurfaceData surfaceData, out BuiltinData builtinData)
{
    float3 at = GetAbsolutePositionWS(input.positionRWS);
    uint bits = asuint(unity_RenderingLayer.x);
    float glow = 0.0;
    if ((bits & HERO_STAYS) == 0u) glow = HeroMelt(at);
    LitSurfaceAndBuiltinData(input, V, posInput, surfaceData, builtinData);

#if SHADERPASS == SHADERPASS_GBUFFER || SHADERPASS == SHADERPASS_FORWARD
    float past = HeroShade(at, (bits & HERO_TOOL) != 0u);
    if (past > -min(fwidth(past) * 1.8, _HeroShade.y)) // кайма везде одной толщины на экране, около двух точек, но не шире заданного
    {
        // Плоская краска: ни блика, ни отражения, кровь и рисунок под ней пропадают.
        bool ink = past > 0.0;
        surfaceData.baseColor = ink ? _HeroInk.rgb : _HeroEdge.rgb;
        surfaceData.perceptualSmoothness = 0.0;
        surfaceData.metallic = 0.0;
        surfaceData.coatMask = 0.0;
        surfaceData.specularOcclusion = 0.0;
        builtinData.emissiveColor = ink ? 0.0 : _HeroEdge.rgb * 0.45 * GetInverseCurrentExposureMultiplier();
    }
#endif
    builtinData.emissiveColor += glow * GetInverseCurrentExposureMultiplier();
}
