// Одна наклейка HDRP на весь участок вокруг героини: показывает карту крови на полу, ступенях и стенках.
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
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/ShaderPass/FragInputs.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/ShaderPass/ShaderPass.cs.hlsl"
    #pragma vertex Vert
    #pragma fragment Frag
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "DBufferProjector"
            Tags { "LightMode" = "DBufferProjector" }
            Stencil
            {
                WriteMask 16
                Ref 16
                Comp Always
                Pass Replace
            }
            Cull Front
            ZWrite Off
            ZTest Greater
            Blend 0 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 1 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 2 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 3 Zero OneMinusSrcColor

            HLSLPROGRAM
            #pragma multi_compile_fragment DECALS_3RT DECALS_4RT
            #pragma multi_compile_fragment _ DECAL_SURFACE_GRADIENT
            #define SHADERPASS SHADERPASS_DBUFFER_PROJECTOR
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Decal/DecalProperties.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Decal/Decal.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Decal/ShaderPass/DecalSharePass.hlsl"
            #include "BloodCore.hlsl"

            TEXTURE2D(_BloodMap);
            SAMPLER(sampler_BloodMap);
            float4 _BloodMapInfo; // x 1/сторона, y 1/пиксели, z нулевая высота, w длина потёков
            float4 _Color; // w глянец

            float FieldAt(float3 at)
            {
                float2 map = SAMPLE_TEXTURE2D_LOD(_BloodMap, sampler_BloodMap, at.xz * _BloodMapInfo.x, 0).xy;
                return BloodField(map, at, _BloodMapInfo.z, _BloodMapInfo.w);
            }

            void GetSurfaceData(FragInputs input, float3 V, PositionInputs posInput, float angleFadeFactor, out DecalSurfaceData surfaceData)
            {
                ZERO_INITIALIZE(DecalSurfaceData, surfaceData);
                float3 at = GetAbsolutePositionWS(posInput.positionWS);
                // Нормаль грани из глубины: декалям без слоёв HDRP её не даёт.
                float3 face = cross(ddy(posInput.positionWS), ddx(posInput.positionWS));
                face /= max(length(face), 1e-9);
                if (dot(face, V) < 0.0) face = -face;

                float field = FieldAt(at);
                float alpha = saturate((field - 0.5) / clamp(fwidth(field), 0.0001, 0.35) + 0.5);
                clip(alpha - 0.004);
                float level = smoothstep(0.85, 0.96, face.y);

                surfaceData.baseColor = float4(_Color.rgb, alpha);
                // Лужа разглаживает пол под собой. На стенках нормаль остаётся своя.
                #ifdef DECAL_SURFACE_GRADIENT
                surfaceData.normalWS = float4(0.0, 0.0, 0.0, alpha * level);
                #else
                surfaceData.normalWS = float4(0.0, 1.0, 0.0, alpha * level);
                #endif
                // x металл, y затенение, z глянец, w непрозрачность
                surfaceData.mask = float4(0.0, 1.0, _Color.w, alpha);
                surfaceData.MAOSBlend = float2(alpha, alpha);
            }

            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/ShaderPass/ShaderPassDecal.hlsl"
            ENDHLSL
        }
    }
}
