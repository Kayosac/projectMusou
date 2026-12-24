#ifndef MUSOU_HD_LIGHTING
#define MUSOU_HD_LIGHTING

// Свет на поверхности по формулам HDRP Lit: рассеянный по Диснею, блик GGX с добором энергии, небо через готовые интегралы.
// Умеет ещё кожу (HD_SKIN) и волосы (HD_HAIR). Диффузный свет возвращается отдельно: у кожи он потом размывается.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "HdShadow.hlsl"
#include "HdArea.hlsl"

float _HdSunOnScreen; // 1 — тень солнца лежит готовой в _ScreenSpaceShadowmapTexture, ставит HdFeature

TEXTURE2D(_HdFgd);      // интегралы блика и рассеянного света
float4 _HdLampInfo[MAX_VISIBLE_LIGHTS]; // x размер лампы, м; y 1 — контактная тень; z 1 — светит на поверхности; w сила в тумане
float4 _HdSunLook;      // x наименьшая шероховатость под солнцем: у диска есть размер

struct HdSurface
{
    float3 colour;
    float metallic, smoothness, occlusion, coat, alpha;
    float3 emissive;
    float3 normal, face; // с картой нормалей и без неё
    // кожа
    float3 through;      // сколько света проходит насквозь
    float thick, lobe, lobeMix;
    // волосы
    float3 strand, tint, tint2;
    float shift, shift2, smoothness2, rim;
};

struct HdEye
{
    float3 V, N, albedo, f0, glow, glowFgd;
    float NdotV, perceptual, rough, rough2, diffuseFgd, boost, coat, coatF, skyRough;
    float3x3 basis;
};

HdEye HdLook(HdSurface s, float3 V)
{
    HdEye e = (HdEye)0;
    e.V = V;
    e.N = s.normal;
    e.albedo = s.colour * (1.0 - s.metallic);
    e.f0 = lerp(0.04, s.colour, s.metallic);
#if defined(HD_SKIN)
    e.f0 = 0.028;
    e.albedo = s.colour;
#elif defined(HD_HAIR)
    e.f0 = 0.0465; // показатель преломления 1,55
    e.albedo = s.colour;
#endif
    float NdotV = dot(e.N, V);
    e.NdotV = ClampNdotV(NdotV);
    e.perceptual = PerceptualSmoothnessToPerceptualRoughness(s.smoothness);
    e.rough = max(PerceptualRoughnessToRoughness(e.perceptual), 0.001);
    e.rough2 = max(PerceptualRoughnessToRoughness(PerceptualSmoothnessToPerceptualRoughness(saturate(s.smoothness * s.lobe))), 0.001);
    e.skyRough = e.perceptual;
#if defined(HD_HAIR)
    e.skyRough = PerceptualSmoothnessToPerceptualRoughness(s.smoothness2) * 0.4;
#endif
    float2 uv = Remap01ToHalfTexelCoord(float2(sqrt(e.NdotV), e.skyRough), 64);
    float3 fgd = SAMPLE_TEXTURE2D_LOD(_HdFgd, sampler_LinearClamp, uv, 0).xyz;
    e.glowFgd = lerp(fgd.xxx, fgd.yyy, e.f0);
    e.diffuseFgd = fgd.z + 0.5;
    e.boost = 1.0 / max(fgd.y, 0.001) - 1.0;
#if defined(HD_HAIR)
    e.diffuseFgd = 1.0;
    e.boost = 0.0;
#endif
    e.coat = s.coat;
    e.coatF = F_Schlick(0.04, e.NdotV) * s.coat;
    e.basis = GetOrthoBasisViewNormal(V, e.N, NdotV);
    return e;
}

// Один источник. light — люксы на поверхность, повёрнутую прямо к нему, уже с тенью.
void HdDirect(HdSurface s, HdEye e, float3 L, float3 light, float3 behind, float leastRough, inout float3 diffuse, inout float3 glow)
{
    float NdotL = dot(e.N, L), LdotV = dot(L, e.V);
    float inv = rsqrt(max(2.0 * LdotV + 2.0, FLT_EPS));
    float LdotH = saturate(inv * LdotV + inv);
#if defined(HD_HAIR)
    // Кадзия-Кей, два блика со сдвигом вдоль пряди и просвет на просвет.
    float3 H = (L + e.V) * inv;
    float open = saturate(NdotL), faceV = dot(s.face, e.V);
    float power1 = PerceptualRoughnessToRoughness(e.perceptual), power2 = PerceptualRoughnessToRoughness(PerceptualSmoothnessToPerceptualRoughness(s.smoothness2));
    float3 one = s.tint * D_KajiyaKay(ShiftTangent(s.strand, e.N, s.shift), H, 2.0 / Sq(max(power1, 0.05)) - 2.0 + 0.01);
    float3 two = s.tint2 * D_KajiyaKay(ShiftTangent(s.strand, e.N, s.shift2), H, 2.0 / Sq(max(power2, 0.05)) - 2.0 + 0.01);
    diffuse += light * INV_PI * open;
    glow += light * 0.25 * F_Schlick(e.f0, LdotH) * (one + two) * open * saturate(faceV * FLT_MAX);
    float scatter = pow(saturate(-LdotV), 9.0) * pow(saturate(1.0 - faceV * faceV), 12.0) + s.rim * PositivePow(saturate(1.0 - faceV), 20.0);
    glow += behind * scatter * e.albedo * INV_PI;
    return;
#endif
#if defined(HD_SKIN)
    diffuse += behind * s.through * INV_PI * saturate(-NdotL); // свет, прошедший сквозь тонкое место
#endif
    if (NdotL <= 0.0) return;
    float NdotH = saturate((NdotL + e.NdotV) * inv);
    diffuse += light * NdotL * DisneyDiffuse(e.NdotV, NdotL, LdotV, e.perceptual);
    float rough = max(e.rough, leastRough);
    float lobe = DV_SmithJointGGX(NdotH, NdotL, e.NdotV, rough);
#if defined(HD_SKIN)
    lobe = lerp(lobe, DV_SmithJointGGX(NdotH, NdotL, e.NdotV, max(e.rough2, leastRough)), s.lobeMix);
#endif
    float3 mirror = F_Schlick(e.f0, LdotH) * lobe;
    if (e.coat > 0.0)
    {
        float coatF = F_Schlick(0.04, LdotH) * e.coat, coatRough = max(0.0001, leastRough);
        mirror = mirror * Sq(1.0 - coatF) + coatF * DV_SmithJointGGX(NdotH, NdotL, e.NdotV, coatRough);
    }
    glow += light * NdotL * mirror;
}

struct HdPlace
{
    float3 world;
    float2 pixel, uv;
    float eye;
    bool clear; // прозрачное: теней по экрану для него нет
};

// Весь свет. diffuse ещё без цвета поверхности.
void HdShade(HdSurface s, HdPlace p, float3 V, out HdEye e, out float3 diffuse, out float3 glow)
{
    e = HdLook(s, V);
    diffuse = glow = 0.0;

    // Затенение в углах. Цветное, как в HDRP: на светлом слабее.
    float2 near = float2(1.0, 1.0);
    if (!p.clear && _SCREEN_SPACE_OCCLUSION)
    {
        near.x = saturate(SampleAmbientOcclusion(p.uv) + 1.0 - _AmbientOcclusionParam.x);
        near.y = lerp(1.0, near.x, _AmbientOcclusionParam.w);
    }
    float around = min(near.x, s.occlusion);
    float3 diffuseOpen = GTAOMultiBounce(around, e.albedo);
    float glowOpen = GetSpecularOcclusionFromAmbientOcclusion(e.NdotV, around, e.rough);

    // Небо
#if defined(_SCREEN_SPACE_IRRADIANCE)
    float3 sky = p.clear ? HdAmbient(s.normal) : SampleScreenSpaceGI(p.pixel, HdInvExposure());
#else
    float3 sky = HdAmbient(s.normal);
#endif
#if defined(HD_SKIN)
    sky += HdAmbient(-s.normal) * s.through;
#endif
    diffuse += sky * e.diffuseFgd * diffuseOpen;
    float3 R = reflect(-V, e.N);
#if defined(HD_HAIR)
    float3 way = GetSpecularDominantDir(e.N, R, e.skyRough, e.NdotV);
#else
    float3 way = GetSpecularDominantDir(e.N, R, e.skyRough, e.NdotV);
#endif
    float3 mirror = HdSky(way, PerceptualRoughnessToMipmapLevel(e.skyRough));
#if defined(_SCREEN_SPACE_REFLECTION)
    if (!p.clear)
    {
        float4 seen = GetScreenSpaceReflection(p.uv, p.world, e.skyRough);
        mirror = lerp(mirror, seen.rgb * HdInvExposure(), seen.a);
    }
#endif
    float3 skyGlow = mirror * e.glowFgd * GTAOMultiBounce(glowOpen, e.f0);
    if (e.coat > 0.0) skyGlow = skyGlow * Sq(1.0 - e.coatF) + HdSky(R, 0.6) * e.coatF * glowOpen;

    // Солнце
    float3 lamps = 0.0, lampsGlow = 0.0;
    Light sun = GetMainLight();
    float shade = 1.0;
    if (_HdSunOnScreen > 0.5 && !p.clear) shade = SampleScreenSpaceShadowmap(float4(p.uv, 0.0, 1.0));
    else shade = HdSunThrough(p.world + s.face * 0.03, sun.direction, 0.0, p.pixel);
    float3 through = 0.0, sunLight = sun.color; // люксы: силу света в проекте не делим на π
#if defined(HD_SKIN) || defined(HD_HAIR)
    through = sunLight * HdSunThrough(p.world, sun.direction, max(s.thick * 1.5, 0.02), p.pixel);
#endif
    HdDirect(s, e, sun.direction, sunLight * shade, through, _HdSunLook.x, lamps, lampsGlow);

    // Лампы
#if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
    InputData inputData = (InputData)0;
    inputData.positionWS = p.world;
    inputData.normalizedScreenSpaceUV = p.uv;
    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint far = 0; far < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); far++)
    {
        Light light = GetAdditionalPerObjectLight(far, p.world);
        HdDirect(s, e, light.direction, light.color * light.distanceAttenuation, 0.0, _HdSunLook.x, lamps, lampsGlow);
    }
    #endif
    uint count = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
        Light light = GetAdditionalPerObjectLight(lightIndex, p.world);
        float3 power = light.color * light.distanceAttenuation;
        if (any(power > 0.0))
        {
            float4 info = _HdLampInfo[lightIndex];
            float open = HdLampShadow(lightIndex, p.world + s.face * 0.01, light.direction, max(info.x, 0.02), p.pixel);
            if (info.y > 0.5 && !p.clear && open > 0.0) open *= 1.0 - HdContactShadow(p.world, light.direction, p.pixel, p.eye);
            float least = Sq(1.0 - saturate(1.1725 / (1.01 + Sq(info.x + 0.1)) - 0.15));
            HdDirect(s, e, light.direction, power * open, power * open, least, lamps, lampsGlow);
        }
    LIGHT_LOOP_END
#endif

    // Большие поверхности
    int areas = (int)_HdAreaCount;
    if (areas > 0)
    {
        float3x3 soft = HdLtcMatrix(e.perceptual, e.NdotV, 1), sharp = HdLtcMatrix(e.perceptual, e.NdotV, 0);
        [loop] for (int i = 0; i < areas; i++)
        {
            float3 to = _HdAreaAt[i].xyz - p.world;
            float power = HdPillow(to, i);
            if (power <= 0.0 || (_HdAreaAt[i].w < 0.5 && dot(to, _HdAreaAhead[i].xyz) >= 0.0)) continue;
            power *= HdAreaShadow(i, p.world, s.face, p.pixel);
            if (power <= 0.0) continue;
            float3 middle = mul(e.basis, to), right = mul(e.basis, _HdAreaRight[i].xyz), up = mul(e.basis, _HdAreaUp[i].xyz);
            float3 light = _HdAreaColour[i].rgb * power;
            lamps += light * e.diffuseFgd * HdLtcShape(i, middle, right, up, soft);
            lampsGlow += light * e.glowFgd * HdLtcShape(i, middle, right, up, sharp);
        }
    }

    diffuse += lamps * GTAOMultiBounce(min(near.y, 1.0), e.albedo);
    glow = skyGlow + lampsGlow * lerp(1.0, glowOpen, _AmbientOcclusionParam.w * (_SCREEN_SPACE_OCCLUSION ? 1.0 : 0.0));
    glow *= 1.0 + e.f0 * e.boost; // энергия, потерянная в шероховатости
}

#endif
