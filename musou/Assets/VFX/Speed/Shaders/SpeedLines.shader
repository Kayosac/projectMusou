Shader "Musou/SpeedLines"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Assets/Rendering/Shaders/HdFrame.hlsl"

    TEXTURE2D(_SpeedScene); // копия готового кадра
    float4 _SpeedHero;      // xyz стопы героини в мире, w радиус, внутри которого линии проходят за ней

    float2 SpeedFrame(float2 uv) { return clamp(uv, _FrameSize.zw, 1.0 - _FrameSize.zw); }

    float3 SpeedScene(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_SpeedScene, sampler_LinearClamp, SpeedFrame(uv), 0).rgb; }

    // Героиню узнаём по глубине: всё, что ближе радиуса к ней и выше пола у её ног.
    float SpeedFree(float2 uv)
    {
        uv = SpeedFrame(uv);
        float depth = HdDepthAt(uv);
        if (HdIsSky(depth)) return 1.0;
        float3 off = HdWorldPos(uv, depth) - _SpeedHero.xyz;
        float body = smoothstep(0.03, 0.09, off.y) * step(distance(off, float3(0.0, 0.95, 0.0)), _SpeedHero.w);
        return 1.0 - body;
    }

    #define SPEED_SCENE(uv) SpeedScene(uv)
    #define SPEED_FREE(uv) SpeedFree(uv)
    #include "SpeedLinesCore.hlsl"

    float4 Frag(FrameOut i) : SV_Target
    {
        float2 uv = i.positionCS.xy * _FrameSize.zw;
        float3 scene = LOAD_TEXTURE2D_LOD(_SpeedScene, uint2(i.positionCS.xy), 0).rgb;
        return float4(SpeedLines(uv, scene, SpeedFree(uv)), 1.0);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "SpeedLines"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off
            HLSLPROGRAM
            #pragma vertex FrameVert
            #pragma fragment Frag
            ENDHLSL
        }
    }
    Fallback Off
}
