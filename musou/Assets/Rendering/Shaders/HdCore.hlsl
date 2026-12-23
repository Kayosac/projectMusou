#ifndef MUSOU_HD_CORE
#define MUSOU_HD_CORE

// Общее для всех наших шейдеров. Свет в проекте считается в настоящих единицах (люксы, канделы, ниты), как в HDRP,
// а в кадр пишется уже умноженным на экспозицию. Экспозицию держит сам URP (ExposureVolume).
#ifndef _EXPOSURE
#define _EXPOSURE 1
#endif
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonLighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ImageBasedLighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/VolumeRendering.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareExposureTexture.hlsl"

// Всё это раз в кадр ставит HdFrame.cs. Кадр лежит снизу вверх: uv (0,0) — левый нижний угол картинки.
float4x4 _HdInvViewProj; // из uv и глубины в мир
float4x4 _HdViewProj;    // и обратно
float4 _HdSize;          // размер кадра, в котором считается свет: ширина, высота, 1/ширина, 1/высота
float3 _HdEyeAt, _HdAhead; // где камера и куда смотрит
float4 _HdTime;          // x номер кадра для шума (0, если нет сглаживания по времени), y 1 — сглаживание есть

// Небо
float4 _HdSkyTop, _HdSkyMiddle, _HdSkyBottom; // цвета перехода, w у нижнего — резкость
float4 _HdSkyInfo;       // x яркость в нитах, y 0 переход, 1 атмосфера, z диск солнца, w косинус его края
float4 _HdAmbient[7];    // свет неба со всех сторон
TEXTURECUBE(_HdSkyCube); // небо, размытое под каждую шероховатость, 7 уровней
SAMPLER(sampler_HdSkyCube);

float HdExposure() { return GetPreExposureMultiplier(); }
float HdInvExposure() { return GetInvPreExposureMultiplier(); }

float3 HdWorldPos(float2 uv, float depth)
{
    float4 at = mul(_HdInvViewProj, float4(uv * 2.0 - 1.0, depth, 1.0));
    return at.xyz / at.w;
}

bool HdIsSky(float depth) { return depth == UNITY_RAW_FAR_CLIP_VALUE; }

// Место относительно камеры и обратно на экран.
float3 HdFrom(float3 world) { return world - _WorldSpaceCameraPos; }
float4 HdClip(float3 from) { return mul(UNITY_MATRIX_VP, float4(from + _WorldSpaceCameraPos, 1.0)); }

float HdFar(float3 world) { return dot(world - _HdEyeAt, _HdAhead.xyz); }

// Глубина под точкой экрана. Работает и тогда, когда кадр уже растянут до размера экрана.
float HdDepthAt(float2 uv) { return LoadSceneDepth(uint2(saturate(uv) * (_CameraDepthTexture_TexelSize.zw - 0.001))); }

float HdNoise(float2 pixel, float shift) { return InterleavedGradientNoise(pixel, (int)(_HdTime.x + shift)); }

float3 HdAmbient(float3 n)
{
    float4 v = float4(n, 1.0);
    float3 light = float3(dot(_HdAmbient[0], v), dot(_HdAmbient[1], v), dot(_HdAmbient[2], v));
    float4 b = n.xyzz * n.yzzx;
    light += float3(dot(_HdAmbient[3], b), dot(_HdAmbient[4], b), dot(_HdAmbient[5], b));
    return max(light + _HdAmbient[6].rgb * (n.x * n.x - n.y * n.y), 0.0);
}

// Яркость неба в эту сторону, ниты. mip 0 — чёткое, 6 — совсем размытое.
float3 HdSky(float3 way, float mip) { return SAMPLE_TEXTURECUBE_LOD(_HdSkyCube, sampler_HdSkyCube, way, mip).rgb; }

// Тот же переход, что Gradient Sky в HDRP. way смотрит от камеры.
float3 HdGradient(float3 way)
{
    float up = way.y * _HdSkyBottom.w;
    float3 colour = lerp(_HdSkyMiddle.rgb, _HdSkyBottom.rgb, saturate(-up));
    return lerp(colour, _HdSkyTop.rgb, saturate(up)) * _HdSkyInfo.x;
}

// 32 направления золотой спирали: ими щупаем тени и размываем кожу.
static const float2 kHdSpiral[32] =
{
    float2(1.0000, 0.0000), float2(-0.7374, 0.6755), float2(0.0874, -0.9962), float2(0.6084, 0.7936),
    float2(-0.9847, -0.1742), float2(0.8439, -0.5366), float2(-0.2597, 0.9657), float2(-0.4609, -0.8874),
    float2(0.9393, 0.3431), float2(-0.9244, 0.3814), float2(0.4239, -0.9057), float2(0.2993, 0.9542),
    float2(-0.8653, -0.5012), float2(0.9768, -0.2142), float2(-0.5751, 0.8181), float2(-0.1287, -0.9917),
    float2(0.7649, 0.6442), float2(-0.9993, 0.0364), float2(0.7088, -0.7054), float2(-0.0460, 0.9989),
    float2(-0.6410, -0.7676), float2(0.9912, 0.1323), float2(-0.8209, 0.5711), float2(0.2194, -0.9756),
    float2(0.4973, 0.8676), float2(-0.9528, -0.3036), float2(0.9079, -0.4192), float2(-0.3861, 0.9225),
    float2(-0.3385, -0.9410), float2(0.8854, 0.4648), float2(-0.9671, 0.2545), float2(0.5408, -0.8411)
};

#endif
