#ifndef MUSOU_HD_LIT_INPUT
#define MUSOU_HD_LIT_INPUT

// Свойства материала. Имена те же, что у HDRP/Lit: старые материалы и код проекта подходят без правок.
#include "HdCore.hlsl"

#if defined(HD_UNLIT)
// Как HDRP/Unlit: цвет сразу на экран, без света и без экспозиции.
#define _BaseColorMap _UnlitColorMap
#define _BaseColorMap_ST _UnlitColorMap_ST
#define _BaseColor _UnlitColor
#define sampler_BaseColorMap sampler_UnlitColorMap
#endif

TEXTURE2D(_BaseColorMap);     SAMPLER(sampler_BaseColorMap);
#if !defined(HD_UNLIT)
TEXTURE2D(_MaskMap);          SAMPLER(sampler_MaskMap);
TEXTURE2D(_NormalMap);        SAMPLER(sampler_NormalMap);
TEXTURE2D(_EmissiveColorMap); SAMPLER(sampler_EmissiveColorMap);
#endif
#if defined(HD_SKIN)
TEXTURE2D(_ThicknessMap);     SAMPLER(sampler_ThicknessMap);
#endif

CBUFFER_START(UnityPerMaterial)
float4 _BaseColor, _BaseColorMap_ST, _EmissiveColor;
#if defined(HD_UNLIT)
float _AlphaCutoff;
#else
float _Metallic, _Smoothness, _SmoothnessRemapMin, _SmoothnessRemapMax, _MetallicRemapMin, _MetallicRemapMax, _AORemapMin, _AORemapMax;
float _NormalScale, _AlphaCutoff, _EmissiveExposureWeight, _CoatMask;
#endif
#if defined(HD_SKIN)
float4 _SkinTint;
float _SkinProfile, _Thickness, _SkinLobe, _SkinLobeMix;
#endif
#if defined(HD_HAIR)
float4 _HairTint, _HairTint2;
float _HairShift, _HairShift2, _Smoothness2, _HairRim, _HairAcross;
#endif
CBUFFER_END

float4 HdBase(float2 uv) { return SAMPLE_TEXTURE2D(_BaseColorMap, sampler_BaseColorMap, uv) * _BaseColor; }

void HdCut(float2 uv, float2 pixel)
{
#if defined(_ALPHATEST_ON)
    float alpha = HdBase(uv).a;
    #if defined(HD_HAIR)
    clip(alpha - lerp(0.02, _AlphaCutoff * 2.0, HdNoise(pixel, 5.0))); // мягкий край прядей: сглаживание по времени собирает его из точек
    #else
    clip(alpha - _AlphaCutoff);
    #endif
#endif
}

#endif
