#ifndef MUSOU_HD_LIT_PASS
#define MUSOU_HD_LIT_PASS

// Проходы материала: свет, глубина с нормалями, тени, движение, отдельный диффузный свет кожи.
// Какой именно, говорит HD_PASS: 0 свет, 1 глубина и нормали, 2 тень, 3 движение, 4 диффузный свет кожи.
#include "HdLitInput.hlsl"
#if defined(HD_HERO)
#include "Assets/VFX/Fade/Shaders/HeroMelt.hlsl"
#include "Assets/VFX/Fade/Shaders/HeroShade.hlsl"
float4 _HeroInk;  // цвет черноты
float4 _HeroEdge; // цвет каймы
// Биты в Rendering Layer Mask.
#define HERO_STAYS 0x8000u // вещь не распадается (воткнутая катана)
#define HERO_TOOL 0x4000u  // оружие: чернеет первым
#endif

struct HdIn
{
    float4 at : POSITION;
    float3 normal : NORMAL;
    float4 tangent : TANGENT;
    float2 uv : TEXCOORD0;
#if HD_PASS == 3
    float3 before : TEXCOORD4;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct HdOut
{
    float4 clipAt : SV_POSITION;
    float3 world : TEXCOORD0;
    float2 uv : TEXCOORD1;
#if HD_PASS == 0 || HD_PASS == 1 || HD_PASS == 4
    float3 normal : TEXCOORD2;
    float4 tangent : TEXCOORD3;
#endif
#if HD_PASS == 3
    float4 now : TEXCOORD4;
    float4 past : TEXCOORD5;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

#if HD_PASS == 2 && !defined(HD_DEPTH_ONLY)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
float3 _LightDirection, _LightPosition;
#endif
#if HD_PASS == 3
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
#endif

HdOut HdVert(HdIn i)
{
    HdOut o = (HdOut)0;
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_TRANSFER_INSTANCE_ID(i, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.world = TransformObjectToWorld(i.at.xyz);
    o.uv = i.uv * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
#if HD_PASS == 2 && !defined(HD_DEPTH_ONLY)
    #if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 toLight = normalize(_LightPosition - o.world);
    #else
    float3 toLight = _LightDirection;
    #endif
    o.clipAt = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.world, TransformObjectToWorldNormal(i.normal), toLight)));
#else
    o.clipAt = TransformWorldToHClip(o.world);
#endif
#if HD_PASS == 0 || HD_PASS == 1 || HD_PASS == 4
    o.normal = TransformObjectToWorldNormal(i.normal);
    o.tangent = float4(TransformObjectToWorldDir(i.tangent.xyz), i.tangent.w * GetOddNegativeScale());
#endif
#if HD_PASS == 3
    o.now = mul(_NonJitteredViewProjMatrix, mul(UNITY_MATRIX_M, float4(i.at.xyz, 1.0)));
    o.past = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, unity_MotionVectorsParams.x == 1 ? float4(i.before, 1.0) : float4(i.at.xyz, 1.0)));
#endif
    return o;
}

// Что должно исчезнуть, исчезает во всех проходах одинаково. Возвращает свечение каймы распада.
float HdGone(HdOut i)
{
    HdCut(i.uv, i.clipAt.xy);
#if defined(HD_HERO)
    if ((asuint(unity_RenderingLayer.x) & HERO_STAYS) == 0u) return HeroMelt(i.world);
#endif
    return 0.0;
}

#if HD_PASS == 0 || HD_PASS == 1 || HD_PASS == 4
void HdNormals(HdOut i, bool front, out float3 face, out float3 normal, out float3 along)
{
    face = normalize(i.normal);
#if defined(_DOUBLESIDED_ON)
    if (!front) face = -face;
#endif
    along = normalize(i.tangent.xyz);
    normal = face;
#if defined(_NORMALMAP)
    float3 bump = UnpackNormalMapRGorAG(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uv), _NormalScale);
    normal = SafeNormalize(bump.x * along + bump.y * (cross(i.normal, i.tangent.xyz) * i.tangent.w) + bump.z * face);
#endif
}
#endif

#if HD_PASS == 0 && defined(HD_UNLIT)
float4 HdFrag(HdOut i) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    HdGone(i);
    float4 colour = HdBase(i.uv);
    return float4(min(colour.rgb + _EmissiveColor.rgb * HdExposure(), 60000.0), colour.a);
}
#endif

#if (HD_PASS == 0 || HD_PASS == 4) && !defined(HD_UNLIT)
#include "HdLighting.hlsl"

#if defined(HD_SKIN)
float4 _HdSkinShape[4]; // rgb насколько глубоко светится каждый цвет (1/мм), w миллиметров в метре мира
TEXTURE2D_X(_HdSkinLight);
#endif

HdSurface HdRead(HdOut i, bool front, out float3 V)
{
    HdSurface s = (HdSurface)0;
    V = GetWorldSpaceNormalizeViewDir(i.world);
    float4 base = HdBase(i.uv);
    s.colour = base.rgb;
    s.alpha = base.a;
    s.metallic = _Metallic;
    s.smoothness = _Smoothness;
    s.occlusion = 1.0;
#if defined(_MASKMAP)
    float4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, i.uv);
    s.metallic = lerp(_MetallicRemapMin, _MetallicRemapMax, mask.r);
    s.occlusion = lerp(_AORemapMin, _AORemapMax, mask.g);
    s.smoothness = lerp(_SmoothnessRemapMin, _SmoothnessRemapMax, mask.a);
#endif
    s.coat = _CoatMask;
    float3 along;
    HdNormals(i, front, s.face, s.normal, along);
    s.emissive = _EmissiveColor.rgb;
#if defined(_EMISSIVE_COLOR_MAP)
    s.emissive *= SAMPLE_TEXTURE2D(_EmissiveColorMap, sampler_EmissiveColorMap, i.uv).rgb;
#endif
    s.emissive = lerp(s.emissive * HdInvExposure(), s.emissive, _EmissiveExposureWeight);
    s.lobe = 1.0;
#if defined(HD_SKIN)
    s.metallic = 0.0;
    s.lobe = _SkinLobe;
    s.lobeMix = _SkinLobeMix;
    float thick = _Thickness;
    #if defined(_THICKNESSMAP)
    thick *= SAMPLE_TEXTURE2D(_ThicknessMap, sampler_ThicknessMap, i.uv).r;
    #endif
    float3 sink = exp(-thick / 3.0 * _HdSkinShape[(int)_SkinProfile].rgb);
    s.through = 0.25 * (sink + 3.0 * sink * sink * sink) * _SkinTint.rgb;
    s.thick = thick * 0.001;
#endif
#if defined(HD_HAIR)
    s.metallic = 0.0;
    s.strand = _HairAcross > 0.5 ? normalize(cross(s.normal, along)) : along;
    s.tint = _HairTint.rgb;
    s.tint2 = _HairTint2.rgb * s.colour;
    s.shift = _HairShift;
    s.shift2 = _HairShift2;
    s.smoothness2 = _Smoothness2;
    s.rim = _HairRim;
#endif
    return s;
}

HdPlace HdWhere(HdOut i)
{
    HdPlace p;
    p.world = i.world;
    p.pixel = i.clipAt.xy;
    p.uv = GetNormalizedScreenSpaceUV(i.clipAt);
    p.eye = HdFar(i.world);
#if defined(_SURFACE_TYPE_TRANSPARENT)
    p.clear = true;
#else
    p.clear = false;
#endif
    return p;
}

void HdDecals(float2 pixel, inout HdSurface s)
{
#if defined(_DBUFFER) && !defined(_SURFACE_TYPE_TRANSPARENT)
    // Нормаль и цвет считаем в полной точности, URP хранит их в половинной.
    half3 colour = half3(s.colour), normal = half3(s.normal);
    half metallic = half(s.metallic), occlusion = half(s.occlusion), smooth0 = half(s.smoothness);
    ApplyDecalMetallic(float4(pixel, 0.0, 1.0), colour, normal, metallic, occlusion, smooth0);
    s.colour = colour;
    s.normal = normal;
    s.metallic = metallic;
    s.occlusion = occlusion;
    s.smoothness = smooth0;
#endif
}
#endif

#if HD_PASS == 0 && !defined(HD_UNLIT)
float4 HdFrag(HdOut i, bool front : SV_IsFrontFace) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float melt = HdGone(i);
    float3 V;
    HdSurface s = HdRead(i, front, V);
    HdDecals(i.clipAt.xy, s);
#if defined(HD_HERO)
    float past = HeroShade(i.world, (asuint(unity_RenderingLayer.x) & HERO_TOOL) != 0u);
    if (past > -min(fwidth(past) * 1.8, _HeroShade.y)) // кайма везде одной толщины на экране, около двух точек, но не шире заданного
    {
        // Плоская краска: ни блика, ни отражения, кровь и рисунок под ней пропадают.
        bool ink = past > 0.0;
        s.colour = ink ? _HeroInk.rgb : _HeroEdge.rgb;
        s.smoothness = s.metallic = s.coat = 0.0;
        s.emissive = ink ? 0.0 : _HeroEdge.rgb * 0.45 * HdInvExposure();
    }
    s.emissive += melt * HdInvExposure();
#endif
    HdPlace p = HdWhere(i);
    HdEye e;
    float3 diffuse, glow;
    HdShade(s, p, V, e, diffuse, glow);
#if defined(HD_SKIN)
    // Размытый свет кожи уже готов. Он хранится умноженным на экспозицию.
    float4 soft = LOAD_TEXTURE2D_X(_HdSkinLight, uint2(i.clipAt.xy));
    if (soft.a > 0.0) diffuse = soft.rgb * HdInvExposure();
#endif
#if defined(HD_HERO)
    if (past > 0.0) glow = 0.0;
#endif
    float3 colour = diffuse * e.albedo * (1.0 - e.coatF);
#if defined(_SURFACE_TYPE_TRANSPARENT)
    colour *= s.alpha; // блик прозрачного стекла не гаснет вместе с ним
#endif
    colour += glow + s.emissive;
    return float4(min(colour * HdExposure(), 60000.0), s.alpha);
}
#endif

#if HD_PASS == 4
// Один диффузный свет кожи без её цвета: его размоет проход «Кожа». В альфе номер профиля.
float4 HdFrag(HdOut i, bool front : SV_IsFrontFace) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    #if UNITY_REVERSED_Z
    if (LoadSceneDepth(uint2(i.clipAt.xy)) > i.clipAt.z * 1.0005) discard; // закрыто чем-то другим
    #else
    if (LoadSceneDepth(uint2(i.clipAt.xy)) < i.clipAt.z * 0.9995) discard;
    #endif
    HdGone(i);
    float3 V;
    HdSurface s = HdRead(i, front, V);
    HdDecals(i.clipAt.xy, s);
    HdEye e;
    float3 diffuse, glow;
    HdShade(s, HdWhere(i), V, e, diffuse, glow);
    float profile = 0.0;
    #if defined(HD_SKIN)
    profile = (_SkinProfile + 1.0) * 0.25;
    #endif
    return float4(min(diffuse * HdExposure(), 60000.0), profile);
}
#endif

#if HD_PASS == 1
float4 HdFrag(HdOut i, bool front : SV_IsFrontFace) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    HdGone(i);
    float3 face, normal, along;
    HdNormals(i, front, face, normal, along);
    #if defined(HD_UNLIT)
    float smooth0 = 0.0;
    #else
    float smooth0 = _Smoothness;
    #endif
    #if defined(_MASKMAP)
    smooth0 = lerp(_SmoothnessRemapMin, _SmoothnessRemapMax, SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, i.uv).a);
    #endif
    return float4(normal, smooth0);
}
#endif

#if HD_PASS == 2
float4 HdFrag(HdOut i) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    HdGone(i);
    return 0.0;
}
#endif

#if HD_PASS == 3
float4 HdFrag(HdOut i) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    HdGone(i);
    return float4(CalcNdcMotionVectorFromCsPositions(i.now, i.past), 0.0, 0.0);
}
#endif

#endif
