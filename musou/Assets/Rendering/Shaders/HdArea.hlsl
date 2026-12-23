#ifndef MUSOU_HD_AREA
#define MUSOU_HD_AREA

// Большие светящиеся поверхности и трубки с тенями. Свет считается по LTC, как в HDRP. Данные даёт HdAreaLight.cs.
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/AreaLighting.hlsl"

#define HD_AREAS 8
float _HdAreaCount;
float4 _HdAreaAt[HD_AREAS];     // xyz середина, w 1 — трубка
float4 _HdAreaRight[HD_AREAS];  // xyz вправо, w половина ширины
float4 _HdAreaUp[HD_AREAS];     // xyz вверх, w половина высоты
float4 _HdAreaAhead[HD_AREAS];  // xyz куда светит, w место в карте теней, −1 — без тени
float4 _HdAreaColour[HD_AREAS]; // яркость поверхности, ниты; w дальность, м
float4x4 _HdAreaCard[HD_AREAS]; // из мира в её карту теней
float4 _HdAreaMap;              // x 1/сторона атласа, y доля атласа под одну лампу, z ближняя граница
TEXTURE2D_SHADOW(_HdAreaShadows);
TEXTURE2D_ARRAY(_HdLtc);        // 0 блик, 1 рассеянный свет

float3x3 HdLtcMatrix(float perceptual, float NdotV, uint kind)
{
    float2 uv = Remap01ToHalfTexelCoord(float2(perceptual, sqrt(1.0 - NdotV)), 64);
    float3x3 m = 0;
    m._m22 = 1.0;
    m._m00_m02_m11_m20 = SAMPLE_TEXTURE2D_ARRAY_LOD(_HdLtc, sampler_LinearClamp, uv, kind, 0);
    return transpose(m);
}

float HdPillow(float3 toLight, int i)
{
    float range = _HdAreaColour[i].w, halfWide = _HdAreaRight[i].w, halfHigh = _HdAreaUp[i].w;
    float3 off = float3(dot(toLight, _HdAreaRight[i].xyz), dot(toLight, _HdAreaUp[i].xyz), 0.0);
    float left = dot(toLight, toLight) - off.x * off.x - off.y * off.y;
    off.xy = max(abs(off.xy) - float2(halfWide, halfHigh), 0.0);
    float share = (dot(off.xy, off.xy) + max(left, 0.0)) / (range * range);
    return Sq(saturate(1.0 - share * share));
}

float HdLtcShape(int i, float3 middle, float3 right, float3 up, float3x3 m)
{
    float wide = _HdAreaRight[i].w, high = _HdAreaUp[i].w;
    float3 ortho = cross(middle, right);
    float orthoSq = dot(ortho, ortho);
    if (orthoSq == 0.0 || middle.z + wide * abs(right.z) + high * abs(up.z) <= 0.0) return 0.0;
    float3 C = mul(m, middle), A = mul(m, right), B = mul(m, up);
    if (C.z + wide * abs(A.z) + high * abs(B.z) <= 0.0) return 0.0;
    if (_HdAreaAt[i].w > 0.5) return I_diffuse_line(C, A, wide) * ComputeLineWidthFactor(m, ortho, orthoSq);
    float4x3 corners;
    corners[0] = C - wide * A - high * B;
    corners[1] = corners[0] + 2.0 * high * B;
    corners[2] = corners[1] + 2.0 * wide * A;
    corners[3] = corners[2] - 2.0 * high * B;
    float3 unused;
    return PolygonIrradiance(corners, unused);
}

float HdAreaShadow(int i, float3 world, float3 normal, float2 pixel)
{
    int slice = (int)_HdAreaAhead[i].w;
    if (slice < 0) return 1.0;
    float4x4 card = _HdAreaCard[i];
    float4 at = mul(card, float4(world + normal * 0.02, 1.0));
    if (at.w <= _HdAreaMap.z) return 1.0;
    float eye = at.w, share = _HdAreaMap.y;
    at.xyz /= at.w;
    if (any(at.xy < 0.0) || any(at.xy > 1.0) || at.z <= 0.0) return 1.0;
    float2 low = float2(slice & 1, (slice >> 1) & 1) * share, high = low + share;
    float focus = length(cross(card[0].xyz, normalize(card[3].xyz))) / length(card[3].xyz);
    float2 size = float2(_HdAreaRight[i].w, max(_HdAreaUp[i].w, 0.05)) * focus / max(eye, 0.1), least = 1.5 * _HdAreaMap.xx / share, spin = HdSpin(pixel);
    float sum = 0.0, found = 0.0;
    float2 seek = clamp(size, least, 0.2);
    int k;
    for (k = 0; k < 16; k++)
    {
        float2 to = clamp(low + (at.xy + HdTurn(kHdSpiral[k] * sqrt((k + 0.5) / 16.0), spin) * seek) * share, low, high);
        float blocker = SAMPLE_TEXTURE2D_LOD(_HdAreaShadows, sampler_PointClamp, to, 0.0).r;
        if (COMPARE_DEVICE_DEPTH_CLOSER(blocker, at.z * 1.002))
        {
            sum += blocker;
            found += 1.0;
        }
    }
    if (found < 0.5) return 1.0;
    float gap = saturate(sum / found / max(at.z, 1e-6) - 1.0), lit = 0.0;
    float2 spread = clamp(size * gap, least, 0.2);
    for (k = 0; k < 24; k++)
    {
        float2 to = clamp(low + (at.xy + HdTurn(kHdSpiral[k] * sqrt((k + 0.5) / 24.0), spin) * spread) * share, low, high);
        lit += SAMPLE_TEXTURE2D_SHADOW(_HdAreaShadows, sampler_LinearClampCompare, float3(to, at.z * 1.002)).r;
    }
    return lit / 24.0;
}

#endif
