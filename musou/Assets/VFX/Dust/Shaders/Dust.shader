Shader "Musou/Dust"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
    #include "DustCore.hlsl"

    struct DustPuffData
    {
        float4 place; // xyz место, w радиус
        float4 look;  // x возраст 0…1, y зерно, z вид: 0 клуб, 1 осколок, w освещённость солнцем
        float4 way;   // xyz куда бьёт, w во сколько раз вытянуто
    };

    StructuredBuffer<DustPuffData> _Puffs;
    float4 _DustColor; // светлый тон
    float4 _DustDark;  // теневой тон
    float4 _DustSun;   // xyz где солнце, в мире
    float4 _DustBeam;  // сколько света солнце даёт ровному полу
    float4 _DustSky;  // сколько света даёт небо
    float4 _DustNear;  // x ближе этого к камере пыль выедена целиком, y дальше этого целая

    // Как светло на улице: солнце и небо вместе, как на ровном белом полу. Оба числа даёт DayLight.
    float3 DustDay(float lit) { return (_DustBeam.rgb * lit + _DustSky.rgb) * GetCurrentExposureMultiplier(); }

    struct Varyings
    {
        float4 position : SV_POSITION;
        float2 uv : TEXCOORD0;
        nointerpolation float4 look : TEXCOORD1;
        nointerpolation float4 more : TEXCOORD2; // x клин или клуб, yz свет в осях клуба, w сколько выедено камерой
        nointerpolation float3 day : TEXCOORD3;
    };

    Varyings Vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
    {
        DustPuffData d = _Puffs[id];
        uint corner = vid % 6u;
        float2 uv = float2((corner == 1u || corner == 2u || corner == 4u) ? 1.0 : -1.0, (corner == 2u || corner == 4u || corner == 5u) ? 1.0 : -1.0);
        float3 at = GetCameraRelativePositionWS(d.place.xyz);
        float3 eye = -at / max(length(at), 0.001);
        float3 side = cross(eye, d.way.xyz);
        side = dot(side, side) > 0.0001 ? normalize(side) : UNITY_MATRIX_V[0].xyz;
        // Клин виден в ракурсе, но не короче трети: бьющий прямо в камеру не должен схлопнуться.
        float3 across = d.way.xyz - eye * dot(d.way.xyz, eye);
        float seen = max(length(across), 0.001);
        float3 along = d.look.z > 0.5 ? d.way.xyz : across / seen * max(seen, 0.34);
        Varyings o;
        float3 place = at + along * (uv.x * d.place.w * d.way.w) + side * (uv.y * d.place.w);
        o.position = mul(UNITY_MATRIX_VP, float4(place, 1.0));
        o.uv = uv;
        o.look = d.look;
        float2 light = float2(dot(across / seen, _DustSun.xyz), dot(side, _DustSun.xyz));
        o.more = float4(saturate((d.way.w - 1.0) / 1.2), light / max(length(light), 0.001), 1.0 - smoothstep(_DustNear.x, _DustNear.y, dot(at, -UNITY_MATRIX_V[2].xyz)));
        o.day = DustDay(d.look.w);
        return o;
    }

    float4 Frag(Varyings i) : SV_Target0
    {
        float2 puff = i.look.z > 0.5
            ? float2(DustShard(i.uv, i.look.x, i.more.w), 1.0)
            : DustPuff(i.uv, i.look.x, i.look.y, i.more.x, i.more.yz, i.more.w);
        clip(puff.x - 0.01);
        float3 colour = lerp(_DustDark.rgb, _DustColor.rgb, puff.y * lerp(0.4, 1.0, i.look.w)) * i.day;
        return float4(colour * puff.x, puff.x);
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
            ZWrite Off
            ZTest LEqual
            Blend 0 One OneMinusSrcAlpha, One OneMinusSrcAlpha
            ColorMask 0 1
            ColorMask 0 2
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
