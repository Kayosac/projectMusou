#ifndef MUSOU_BLOOD_DECAL
#define MUSOU_BLOOD_DECAL

// Обвязка наклейки URP (DBuffer): коробка проектора, место под ней в мире, запись в три картинки. Сама кровь — в функции Blood(...) шейдера.
#include "Assets/Rendering/Shaders/HdCore.hlsl"

// Сюда URP кладёт uvScale (в четвёртой строке x, y), uvBias (z и w) и fadeFactor (первая строка, четвёртый столбец).
UNITY_INSTANCING_BUFFER_START(Decal)
    UNITY_DEFINE_INSTANCED_PROP(float4x4, _NormalToWorld)
    UNITY_DEFINE_INSTANCED_PROP(float, _DecalLayerMaskFromDecal)
UNITY_INSTANCING_BUFFER_END(Decal)

struct BloodPaint
{
    float4 colour; // w непрозрачность
    float4 normal; // w насколько она ложится поверх своей
    float gloss;
};

struct BloodIn
{
    float3 at : POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct BloodOut
{
    float4 at : SV_POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

BloodOut BloodVert(BloodIn i)
{
    BloodOut o;
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_TRANSFER_INSTANCE_ID(i, o);
    o.at = TransformObjectToHClip(i.at);
    return o;
}

struct BloodTargets
{
    float4 colour : SV_Target0;
#if defined(_DBUFFER_MRT2) || defined(_DBUFFER_MRT3)
    float4 normal : SV_Target1;
#endif
#if defined(_DBUFFER_MRT3)
    float4 mask : SV_Target2; // металл, затенение, глянец, непрозрачность
#endif
};

#define BLOOD_DECAL \
    BloodTargets BloodFrag(BloodOut i) \
    { \
        UNITY_SETUP_INSTANCE_ID(i); \
        float depth = LoadSceneDepth(uint2(i.at.xy)); \
        float3 world = HdWorldPos(i.at.xy * _HdSize.zw, depth), box = TransformWorldToObject(world); \
        clip(0.5 - Max3(abs(box.x), abs(box.y), abs(box.z))); \
        BloodPaint paint = (BloodPaint)0; \
        Blood(world, normalize(_HdEyeAt - world), UNITY_ACCESS_INSTANCED_PROP(Decal, _NormalToWorld), paint); \
        return BloodOutput(paint); \
    }

BloodTargets BloodOutput(BloodPaint paint)
{
    BloodTargets o;
    o.colour = paint.colour;
#if defined(_DBUFFER_MRT2) || defined(_DBUFFER_MRT3)
    o.normal = float4(paint.normal.xyz * 0.5 + 0.5, paint.normal.w);
#endif
#if defined(_DBUFFER_MRT3)
    o.mask = float4(0.0, 1.0, paint.gloss, paint.colour.w);
#endif
    return o;
}

#endif
