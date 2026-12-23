// Свет вылазки: стена круга, волна, луч над местом и открытые ворота. Фигуры строит вершинный шейдер, мешей нет. Рисует RunLights.
// Лежит в Resources, чтобы нашёлся сам и попал в сборку.
Shader "Musou/Run Light"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    #define RUN_SEGMENTS 192.0

    float4 _RunAt;    // xyz середина, w вид: 0 стена, 1 луч, 2 ворота
    float4 _RunSide;  // xyz вправо, w радиус или половина ширины
    float4 _RunUp;    // xyz вверх, w высота
    float4 _RunAhead; // xyz вперёд, w на сколько стена уходит под землю
    float4 _RunColor; // rgb свет, a плотность
    float4 _RunFill;  // x доля круга, y высота незаполненной части, z вспышка, w плотность незаполненной части

    struct Varyings
    {
        float4 position : SV_POSITION;
        float2 uv : TEXCOORD0; // стена: доля круга и метры от земли; луч и ворота: от середины и метры
        float depth : TEXCOORD1;
    };

    Varyings Vert(uint vid : SV_VertexID)
    {
        uint corner = vid % 6u;
        float a = (corner == 1u || corner == 2u || corner == 4u) ? 1.0 : 0.0, b = (corner == 2u || corner == 4u || corner == 5u) ? 1.0 : 0.0;
        float3 at = GetCameraRelativePositionWS(_RunAt.xyz);
        Varyings o;
        if (_RunAt.w < 0.5)
        {
            float share = (float(vid / 6u) + a) / RUN_SEGMENTS, s, c;
            sincos(share * TWO_PI, s, c);
            float high = lerp(-_RunAhead.w, _RunUp.w, b);
            at += (_RunSide.xyz * s + _RunAhead.xyz * c) * _RunSide.w + _RunUp.xyz * high;
            o.uv = float2(share, high);
        }
        else if (_RunAt.w < 1.5)
        {
            at += _RunUp.xyz * (_RunUp.w * b);
            // Издалека луч не тоньше пары пикселей, иначе он мерцает.
            float pixel = max(dot(at, -UNITY_MATRIX_V[2].xyz), 0.1) * 2.0 / (abs(UNITY_MATRIX_P._m11) * _ScreenSize.y);
            float3 side = cross(_RunUp.xyz, at);
            at += side / max(length(side), 0.001) * ((a * 2.0 - 1.0) * max(_RunSide.w, pixel * 1.6));
            o.uv = float2(a * 2.0 - 1.0, b);
        }
        else
        {
            const float around = 1.4; // свет чуть шире самих ворот
            float2 off = float2((a * 2.0 - 1.0) * (_RunSide.w + around), lerp(-0.1, _RunUp.w + around, b));
            at += _RunSide.xyz * off.x + _RunUp.xyz * off.y;
            o.uv = off;
        }
        o.position = mul(UNITY_MATRIX_VP, float4(at, 1.0));
        o.depth = length(at);
        return o;
    }

    float4 Frag(Varyings i) : SV_Target0
    {
        float alpha, bright = 1.0;
        if (_RunAt.w < 0.5)
        {
            float gone = i.uv.x - _RunFill.x, soft = max(fwidth(i.uv.x), 1e-5);
            // На стыке начала и конца круга соседние пиксели прыгают с нуля на единицу.
            soft = soft > 0.5 ? 1e-5 : soft;
            float lit = _RunFill.x >= 0.9999 ? 1.0 : saturate(0.5 - gone / soft);
            float metres = i.uv.y, tall = lerp(_RunFill.y, _RunUp.w, lit);
            float up = saturate(1.0 - metres / max(tall, 0.01));
            float foot = smoothstep(0.42, 0.3, metres); // плотная кромка по земле
            alpha = lerp(_RunFill.w, 1.0, lit) * max(up * up * 0.62, foot * 0.92);
            // Край, до которого дошло, горит ярче.
            float edge = _RunFill.x > 0.001 && _RunFill.x < 0.999 ? exp(-abs(gone) * TWO_PI * _RunSide.w * 4.5) : 0.0;
            alpha = max(alpha, edge * saturate(1.6 * (1.0 - metres / _RunUp.w)));
            bright += lit * _RunFill.z * 0.9 + edge * 1.4;
            alpha *= saturate((i.depth - 0.7) / 2.2); // вплотную к камере не закрывает кадр
        }
        else if (_RunAt.w < 1.5)
        {
            float core = 1.0 - abs(i.uv.x);
            alpha = core * sqrt(core) * pow(saturate(1.0 - i.uv.y), 1.3);
        }
        else
        {
            float2 out_ = max(float2(abs(i.uv.x) - _RunSide.w, i.uv.y - _RunUp.w), 0.0);
            float far = length(out_);
            alpha = far <= 0.0 ? 1.0 : 0.55 * exp(-far * 3.2) * saturate((1.4 - far) * 3.0);
        }
        alpha = saturate(alpha * _RunColor.a);
        clip(alpha - 0.003);
        return float4(_RunColor.rgb * (bright * alpha * GetCurrentExposureMultiplier()), alpha);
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
