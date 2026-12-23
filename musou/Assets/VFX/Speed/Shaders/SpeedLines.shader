Shader "Musou/SpeedLines"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"

    TEXTURE2D_X(_SpeedScene); // копия готового кадра
    float4 _SpeedHero;        // xyz стопы героини в мире, w радиус, внутри которого линии проходят за ней

    // Здесь uv снизу вверх, а кадр HDRP лежит сверху вниз.
    float2 SpeedFrame(float2 uv)
    {
        uv.y = 1.0 - uv.y;
        return clamp(uv, _ScreenSize.zw, 1.0 - _ScreenSize.zw);
    }

    float3 SpeedScene(float2 uv)
    {
        return SAMPLE_TEXTURE2D_X_LOD(_SpeedScene, s_linear_clamp_sampler, SpeedFrame(uv) * _RTHandleScale.xy, 0).rgb;
    }

    // Героиню узнаём по глубине: всё, что ближе радиуса к ней и выше пола у её ног.
    float SpeedFree(float2 uv)
    {
        float2 pixel = floor(SpeedFrame(uv) * _ScreenSize.xy) + 0.5;
        float depth = CustomPassLoadCameraDepth(uint2(pixel));
        if (depth == UNITY_RAW_FAR_CLIP_VALUE) return 1.0;
        PositionInputs at = GetPositionInput(pixel, _ScreenSize.zw, depth, UNITY_MATRIX_I_VP, UNITY_MATRIX_V);
        float3 off = GetAbsolutePositionWS(at.positionWS) - _SpeedHero.xyz;
        float body = smoothstep(0.03, 0.09, off.y) * step(distance(off, float3(0.0, 0.95, 0.0)), _SpeedHero.w);
        return 1.0 - body;
    }

    #define SPEED_SCENE(uv) SpeedScene(uv)
    #define SPEED_FREE(uv) SpeedFree(uv)
    #include "SpeedLinesCore.hlsl"

    float4 Frag(Varyings varyings) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varyings);
        float2 uv = varyings.positionCS.xy * _ScreenSize.zw;
        uv.y = 1.0 - uv.y;
        float3 scene = LOAD_TEXTURE2D_X_LOD(_SpeedScene, uint2(varyings.positionCS.xy), 0).rgb;
        return float4(SpeedLines(uv, scene, SpeedFree(uv)), 1.0);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Pass
        {
            Name "SpeedLines"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
    Fallback Off
}
