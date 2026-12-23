#ifndef MUSOU_HD_SHADOW
#define MUSOU_HD_SHADOW

// Тени, которых нет в URP: солнце с полутенью, растущей от предмета (PCSS), контактные тени и мягкие тени ламп.
// Алгоритмы и числа те же, что в HDRP (HDPCSS.hlsl, ContactShadows.compute).
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

float4 _HdSunSoft;  // x тангенс половины угла солнца, y дальше этого полутень не растёт, м; z запас вдоль луча, м; w наименьшее размытие, точек карты
float4 _HdSunSoft2; // x то же для наименьшего размытия, y для поиска заслонки, z сгущение проб к середине, w отступ вдоль нормали, точек карты
float4 _HdSunCount; // x проб на поиск, y проб на размытие, z 1 — мягкие, w 1 — тени вообще есть
float4 _HdSunTile;  // xy доля карты под один каскад, z каскадов

float4 _HdContact;  // x длина луча, y рост длины с расстоянием, z где кончаются, w 1/полоса затухания; x 0 — выключены
float4 _HdContact2; // x откуда начинаются, y полоса появления, z отступ от поверхности, w толщина предметов
float4 _HdContact3; // x шагов, y сила

float2 HdTurn(float2 at, float2 sc) { return float2(at.x * sc.y + at.y * sc.x, at.y * sc.y - at.x * sc.x); }

float2 HdSpin(float2 pixel)
{
    float2 sc;
    sincos(HdNoise(pixel, 0.0) * TWO_PI, sc.x, sc.y);
    return sc;
}

float HdSunShadow(float3 world, float3 normal, float2 pixel)
{
    if (_HdSunCount.w < 0.5) return 1.0;
    int cascade = _HdSunTile.z > 1.5 ? (int)ComputeCascadeIndex(world) : 0;
    if (cascade >= (int)_HdSunTile.z) return 1.0;
    float4x4 card = _MainLightWorldToShadow[cascade];
    float2 share = _HdSunTile.xy, low = float2(cascade & 1, cascade >> 1) * share, high = low + share;
    float across = length(card[0].xyz) / share.x, deep = length(card[2].xyz); // долей карты и глубины на метр
    float texel = _MainLightShadowmapSize.x / share.x;
    float3 at = mul(card, float4(world + normal * (_HdSunSoft2.w * texel / across), 1.0)).xyz;
    if (at.z <= 0.0 || at.z >= 1.0) return 1.0;
    float fade = GetMainLightShadowFade(world);
    if (_HdSunCount.z < 0.5)
        return lerp(SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, at).r, 1.0, fade);

#if UNITY_REVERSED_Z
    const float toLight = 1.0;
    float room = 1.0 - at.z;
#else
    const float toLight = -1.0;
    float room = at.z;
#endif
    float ratio = 2.0 * across / deep;
    float wide = _HdSunSoft.x * ratio, back = rcp(wide), leastBack = rcp(_HdSunSoft2.x * ratio), seekBack = rcp(_HdSunSoft2.y * ratio);
    float least = texel * _HdSunSoft.w, farthest = _HdSunSoft.y * deep;
    float2 spin = HdSpin(pixel);

    // 1. Ищем, что заслоняет, по конусу к солнцу.
    float seek = max(min(room, farthest) * wide, least), sum = 0.0, found = 0.0;
    int seeks = (int)_HdSunCount.x, i;
    for (i = 0; i < seeks; i++)
    {
        float far = PositivePow(i / (float)seeks, _HdSunSoft2.z);
        float2 to = at.xy + HdTurn(kHdSpiral[i] * far, spin) * seek * share;
        float off = seek * far;
        float edge = at.z + toLight * off * (off < least ? leastBack : seekBack);
        float blocker = SAMPLE_TEXTURE2D_LOD(_MainLightShadowmapTexture, sampler_PointClamp, to, 0.0).r;
        if (all(to >= low) && all(to <= high) && COMPARE_DEVICE_DEPTH_CLOSER(blocker, edge))
        {
            sum += blocker;
            found += 1.0;
        }
    }
    if (found < 0.5) return 1.0;

    // 2. Чем дальше заслонка, тем шире размытие. 3. Размываем.
    float gap = min(abs(sum / found - at.z) * 0.9, farthest);
    float size = gap * wide, spread = max(size, least), limit = min(_HdSunSoft.z * deep, gap * 0.25);
    int takes = (int)_HdSunCount.y;
    float lit = 0.0, all0 = 0.0;
    for (i = 0; i < takes; i++)
    {
        float far = sqrt((i + 0.5) / takes);
        float2 to = at.xy + HdTurn(kHdSpiral[i] * far, spin) * spread * share;
        if (any(to < low) || any(to > high)) continue;
        lit += SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, float3(to, at.z + toLight * min(size * far * leastBack, limit))).r;
        all0 += 1.0;
    }
    return lerp(all0 > 0.0 ? lit / all0 : 1.0, 1.0, fade);
}

// Просвет сквозь тонкое (уши, волосы): мягкая проба карты с отступом к солнцу на толщину.
float HdSunThrough(float3 world, float3 toSun, float thick, float2 pixel)
{
    if (_HdSunCount.w < 0.5) return 1.0;
    int cascade = _HdSunTile.z > 1.5 ? (int)ComputeCascadeIndex(world) : 0;
    if (cascade >= (int)_HdSunTile.z) return 1.0;
    float4x4 card = _MainLightWorldToShadow[cascade];
    float3 at = mul(card, float4(world + toSun * thick, 1.0)).xyz;
    if (at.z <= 0.0 || at.z >= 1.0) return 1.0;
    float2 share = _HdSunTile.xy, low = float2(cascade & 1, cascade >> 1) * share, high = low + share, spin = HdSpin(pixel);
    float wide = max(length(card[0].xyz) * thick, 3.0 * _MainLightShadowmapSize.x), lit = 0.0; // свет внутри расходится примерно на толщину
    for (int i = 0; i < 12; i++)
    {
        float2 to = clamp(at.xy + HdTurn(kHdSpiral[i] * sqrt((i + 0.5) / 12.0), spin) * wide, low, high);
        lit += SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, float3(to, at.z)).r;
    }
    return lit / 12.0;
}

// Контактная тень: короткий луч к свету прямо по глубине кадра. 0 — не заслонено.
float HdContactShadow(float3 world, float3 toLight, float2 pixel, float eye)
{
    if (_HdContact.x <= 0.0 || eye > _HdContact.z || eye < _HdContact2.x) return 0.0;
    float reach = _HdContact.x * max(0.5, eye * _HdContact.y);
    float3 from = world - (world - _HdEyeAt) * _HdContact2.z;
    float4 a = mul(_HdViewProj, float4(from, 1.0)), b = mul(_HdViewProj, float4(from + toLight * reach, 1.0));
    float4 straight = mul(_HdViewProj, float4(from - _HdAhead.xyz * reach, 1.0));
    float3 start = a.xyz / a.w, way = b.xyz / b.w - start;
    int steps = (int)_HdContact3.x;
    float one = rcp((float)steps), t = one * (HdNoise(pixel, 3.0) - 0.5) + one;
    float thick = abs(straight.z / straight.w - start.z) * _HdContact2.w * max(0.07, one);
    float hit = 0.0;
    [loop] for (int i = 0; i < steps; i++, t += one)
    {
        float3 at = start + way * t;
        float2 uv = at.xy * 0.5 + 0.5;
        if (any(uv < 0.0) || any(uv > 1.0) || at.z <= 0.0) break;
        float over = LoadSceneDepth(uint2(min(uv * _HdSize.xy, _HdSize.xy - 1.0))) - at.z;
        if (over > 0.0 && abs(thick - over) < thick)
        {
            hit = 1.0;
            break;
        }
    }
    float2 rim = max(6.0 * abs(start.xy + way.xy * t) - 5.0, 0.0);
    hit *= saturate(1.0 - dot(rim, rim)) * saturate((eye - _HdContact2.x) / _HdContact2.y) * saturate((_HdContact.z - eye) * _HdContact.w);
    return hit * _HdContact3.y;
}

// Мягкая тень от обычных ламп. radius — размер источника, м. Чем дальше заслонка, тем шире.
float HdLampShadow(int light, float3 world, float3 toLight, float radius, float2 pixel)
{
#if defined(_ADDITIONAL_LIGHT_SHADOWS)
    float4 info = _AdditionalShadowParams[light];
    int slice = (int)info.w;
    if (slice < 0) return 1.0;
    if (info.z > 0.5) slice += CubeMapFaceID(-toLight);
    float4x4 card = _AdditionalLightsWorldToShadow[slice];
    float4 at = mul(card, float4(world, 1.0));
    float eye = at.w;
    at.xyz /= at.w;
    float3 ahead = normalize(card[3].xyz);
    float focus = length(card[0].xyz - ahead * dot(card[0].xyz, ahead)) / length(card[3].xyz); // доля карты на единицу наклона
    float2 middle = float2(dot(card[0].xyz, ahead), dot(card[1].xyz, ahead)) / length(card[3].xyz);
    float2 spin = HdSpin(pixel);
    float least = 1.5 * _AdditionalShadowmapSize.x, seek = clamp(focus * radius / max(eye, 0.1), least, focus * 0.25), sum = 0.0, found = 0.0;
    float bound = info.z > 0.5 ? focus * 0.98 : 1.0;
    int i;
    for (i = 0; i < 12; i++)
    {
        float2 to = clamp(at.xy + HdTurn(kHdSpiral[i] * sqrt((i + 0.5) / 12.0), spin) * seek, middle - bound, middle + bound);
        float blocker = SAMPLE_TEXTURE2D_LOD(_AdditionalLightsShadowmapTexture, sampler_PointClamp, to, 0.0).r;
        if (COMPARE_DEVICE_DEPTH_CLOSER(blocker, at.z))
        {
            sum += blocker;
            found += 1.0;
        }
    }
    if (found < 0.5) return 1.0;
    float gap = saturate(sum / found / max(at.z, 1e-6) - 1.0); // глубина обратная, поэтому отношение и есть расстояние
    float spread = clamp(focus * radius * gap / max(eye, 0.1), least, focus * 0.25), lit = 0.0;
    for (i = 0; i < 16; i++)
    {
        float2 to = clamp(at.xy + HdTurn(kHdSpiral[i] * sqrt((i + 0.5) / 16.0), spin) * spread, middle - bound, middle + bound);
        lit += SAMPLE_TEXTURE2D_SHADOW(_AdditionalLightsShadowmapTexture, sampler_LinearClampCompare, float3(to, at.z)).r;
    }
    return lerp(lerp(1.0, lit / 16.0, info.x), 1.0, GetAdditionalLightShadowFade(world));
#else
    return 1.0;
#endif
}

#endif
