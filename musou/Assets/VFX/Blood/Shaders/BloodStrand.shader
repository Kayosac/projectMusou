Shader "Musou/Blood/Strand"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
    #include "BloodCore.hlsl"

    StructuredBuffer<BloodStrandData> _Strands;
    float4 _Air; // цвет, уже умноженный на свет; w 1 — умножать на экспозицию

    struct Varyings
    {
        float4 position : SV_POSITION;
        float3 uv : TEXCOORD0; // z высота над полом
        nointerpolation uint id : TEXCOORD1;
    };

    Varyings Vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
    {
        // Лента из 20 кусков с общими вершинами, то же число и порядок в BloodSystem.Ribbon.
        float x = float(vid / 2u) / 20.0;
        float y = (vid & 1u) ? 1.0 : -1.0;
        BloodStrandData b = _Strands[id];
        float3 world = BloodStrandPoint(b, float2(x, y), _WorldSpaceCameraPos);
        Varyings o;
        o.uv = float3(x, y, world.y - b.how.z);
        o.id = id;
        o.position = mul(UNITY_MATRIX_VP, float4(GetCameraRelativePositionWS(world), 1.0));
        return o;
    }

    float4 Frag(Varyings i) : SV_Target0
    {
        clip(min(BloodStrandShape(_Strands[i.id], i.uv.xy), i.uv.z));
        return float4(_Air.rgb * lerp(1.0, GetCurrentExposureMultiplier(), _Air.w), 1.0);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "HDUnlitShader" "Queue" = "Transparent" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Cull Off
            ZWrite On
            ZTest LEqual
            Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
