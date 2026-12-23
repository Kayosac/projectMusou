Shader "Musou/Blood/Drop"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
    #include "BloodCore.hlsl"

    struct BloodDropData
    {
        float4 place; // xyz место, w радиус
        float4 way;   // xyz направление × вытянутость, w зерно
    };

    StructuredBuffer<BloodDropData> _Drops;
    float4 _Air; // цвет, уже умноженный на свет; w 1 — умножать на экспозицию

    struct Varyings
    {
        float4 position : SV_POSITION;
        float2 uv : TEXCOORD0;
        nointerpolation float2 shape : TEXCOORD1; // x вытянутость, y зерно
    };

    Varyings Vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
    {
        BloodDropData d = _Drops[id];
        uint corner = vid % 6u;
        float2 uv = float2((corner == 1u || corner == 2u || corner == 4u) ? 1.0 : -1.0, (corner == 2u || corner == 4u || corner == 5u) ? 1.0 : -1.0);
        float3 eye = _WorldSpaceCameraPos - d.place.xyz;
        float away = length(eye);
        eye /= max(away, 0.001);
        // Летит прямо на камеру: полоска не нужна, рисуем круглую.
        float full = max(length(d.way.xyz), 0.001);
        float3 along = d.way.xyz / full;
        float facing = dot(along, eye);
        float3 across = along - eye * facing;
        float seen = length(across);
        across = seen > 0.02 ? across / seen : normalize(cross(eye, float3(0.0, 1.0, 0.01)));
        float stretch = 1.0 + (max(full, 1.0) - 1.0) * seen;
        // Вдалеке не даём капле стать тоньше пикселя, иначе рябит.
        float radius = d.place.w <= 0.0 ? 0.0 : max(d.place.w, away * _ScreenSize.w * 0.55) * smoothstep(0.4, 1.4, away); // 0 — ещё не вылетела
        float3 side = cross(eye, across);
        float3 world = d.place.xyz + across * (uv.x * radius * stretch) + side * (uv.y * radius);
        Varyings o;
        o.position = mul(UNITY_MATRIX_VP, float4(GetCameraRelativePositionWS(world), 1.0));
        o.uv = uv;
        o.shape = float2(stretch, d.way.w);
        return o;
    }

    float4 Frag(Varyings i) : SV_Target0
    {
        clip(BloodDropShape(i.uv, i.shape.x, i.shape.y));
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
