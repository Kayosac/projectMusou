// Лепестки, которые слетают с героини. Плоские, двух тонов, как пыль из-под ног. Рисует HeroPetals.
Shader "Musou/Hero Petals"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    struct PetalData
    {
        float4 place; // xyz место, w половина длины
        float4 along; // xyz куда смотрит кончик, w 1 — алый, 0 — белый
        float4 face;  // xyz куда смотрит лицевая сторона, w ширина в долях длины
    };

    StructuredBuffer<PetalData> _Petals;
    float4 _PetalWhite, _PetalWhiteDark, _PetalRed, _PetalRedDark;
    float4 _PetalSun;  // xyz где солнце
    float4 _PetalBeam; // сколько света даёт солнце ровному полу
    float4 _PetalSky;  // сколько света даёт небо
    float4 _PetalLeast; // x меньше этого лепесток на экране не становится, пикселей

    struct Varyings
    {
        float4 position : SV_POSITION;
        float2 uv : TEXCOORD0;
        nointerpolation float3 colour : TEXCOORD1;
    };

    // Две половинки, сложенные по серединной жилке: у каждой свой наклон, поэтому свой тон.
    Varyings Vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
    {
        PetalData d = _Petals[id];
        uint corner = vid % 6u;
        float half0 = vid < 6u ? -1.0 : 1.0;
        float2 uv = float2((corner == 1u || corner == 2u || corner == 4u) ? 1.0 : -1.0, (corner == 2u || corner == 4u || corner == 5u) ? half0 : 0.0);
        float3 at = GetCameraRelativePositionWS(d.place.xyz);
        float size = d.place.w;
        // Издалека лепесток не мельчает до мерцающей точки.
        float pixel = max(dot(at, -UNITY_MATRIX_V[2].xyz), 0.1) * 2.0 / (UNITY_MATRIX_P._m11 * _ScreenSize.y);
        size = size > 0.0 ? max(size, abs(pixel) * _PetalLeast.x) : 0.0;
        float3 side = cross(d.face.xyz, d.along.xyz);
        float3 wing = normalize(side * half0 + d.face.xyz * 0.55); // половинка приподнята
        Varyings o;
        o.position = mul(UNITY_MATRIX_VP, float4(at + (d.along.xyz * uv.x + wing * abs(uv.y) * d.face.w) * size, 1.0));
        o.uv = uv;
        float3 normal = normalize(cross(d.along.xyz, wing) * half0);
        normal *= dot(normal, at) > 0.0 ? -1.0 : 1.0; // к нам всегда повёрнута какая-то сторона
        bool lit = dot(normal, normalize(_PetalSun.xyz + float3(0.0, 0.35, 0.0))) > 0.0;
        float3 white = lit ? _PetalWhite.rgb : _PetalWhiteDark.rgb, red = lit ? _PetalRed.rgb : _PetalRedDark.rgb;
        o.colour = lerp(white, red, d.along.w) * (_PetalBeam.rgb + _PetalSky.rgb) * GetCurrentExposureMultiplier();
        return o;
    }

    float4 Frag(Varyings i) : SV_Target0
    {
        // Капля: острая у ножки, широкая к концу.
        float x = i.uv.x * 0.5 + 0.5;
        float wide = pow(saturate(x), 0.62) * sqrt(saturate((1.0 - x) * 2.6)) * 1.12;
        float body = min(wide, 1.0) - abs(i.uv.y);
        float alpha = saturate(body / max(fwidth(body), 1e-4) + 0.5);
        clip(alpha - 0.01);
        return float4(i.colour * alpha, alpha);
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
