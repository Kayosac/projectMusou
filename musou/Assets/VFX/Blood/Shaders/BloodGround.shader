// Одна наклейка на весь участок вокруг героини: показывает карту крови на полу, ступенях и стенках.
// Цвет один и плоский. Тени сцены на кровь ложатся, глянец по умолчанию выключен (ручка wet в книге крови).
Shader "Musou/Blood/Ground"
{
    Properties
    {
        [HideInInspector] _DrawOrder("_DrawOrder", Int) = 0
        [HideInInspector] _AffectAlbedo("_AffectAlbedo", Float) = 1
        [HideInInspector] _AffectNormal("_AffectNormal", Float) = 1
        [HideInInspector] _AffectAO("_AffectAO", Float) = 1
        [HideInInspector] _AffectMetal("_AffectMetal", Float) = 1
        [HideInInspector] _AffectSmoothness("_AffectSmoothness", Float) = 1
    }

    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #pragma multi_compile_instancing
    #pragma vertex BloodVert
    #pragma fragment BloodFrag
    #include "BloodDecal.hlsl"
    #include "BloodCore.hlsl"
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "DBufferProjector"
            Tags { "LightMode" = "DBufferProjector" }
            Cull Front
            ZWrite Off
            ZTest Greater
            Blend 0 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 1 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 2 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma multi_compile_fragment _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3

            TEXTURE2D(_BloodMap);
            SAMPLER(sampler_BloodMap);
            float4 _BloodMapInfo; // x 1/сторона, y 1/пиксели, z нулевая высота, w длина потёков
            float4 _Color; // w глянец

            float FieldAt(float3 at)
            {
                float2 map = SAMPLE_TEXTURE2D_LOD(_BloodMap, sampler_BloodMap, at.xz * _BloodMapInfo.x, 0).xy;
                return BloodField(map, at, _BloodMapInfo.z, _BloodMapInfo.w);
            }

            void Blood(float3 at, float3 V, float4x4 data, inout BloodPaint paint)
            {
                // Нормаль грани из глубины.
                float3 face = cross(ddy(at), ddx(at));
                face /= max(length(face), 1e-9);
                if (dot(face, V) < 0.0) face = -face;

                float field = FieldAt(at);
                float alpha = saturate((field - 0.5) / clamp(fwidth(field), 0.0001, 0.35) + 0.5);
                clip(alpha - 0.004);
                float level = smoothstep(0.85, 0.96, face.y);

                paint.colour = float4(_Color.rgb, alpha);
                // Лужа разглаживает пол под собой. На стенках нормаль остаётся своя.
                paint.normal = float4(0.0, 1.0, 0.0, alpha * level);
                paint.gloss = _Color.w;
            }

            BLOOD_DECAL
            ENDHLSL
        }
    }
}
