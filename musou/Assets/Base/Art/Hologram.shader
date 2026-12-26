// Голографический житель базы: полупрозрачное свечение, строки, кайма по краю, сбои. Цвет сразу на экран, без света и без экспозиции.
// Прорисовка идёт по высоте от ступней: _From и _To, доли роста. Водит BaseResident.
Shader "Musou/Hologram"
{
    Properties
    {
        [HDR] _Tint("Цвет", Color) = (0.3, 0.8, 1, 1)
        _Tone("Светлота части", Range(0, 1.5)) = 0.7
        _Solid("Плотность", Range(0, 1)) = 0.72
        _Power("Яркость", Range(0, 3)) = 1
        _Glitch("Сбой", Range(0, 1)) = 0
        _From("Видна выше", Float) = -1
        _To("Видна ниже", Float) = 2
        _Foot("Высота ступней, м", Float) = 0
        _Tall("Рост, м", Float) = 1
        _Clock("Время", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
        float4 _Tint;
        float _Tone, _Solid, _Power, _Glitch, _From, _To, _Foot, _Tall, _Clock;
        CBUFFER_END

        struct In { float3 at : POSITION; float3 normal : NORMAL; };
        struct Mid { float4 clipAt : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; };

        float Hash(float n) { return frac(sin(n * 127.1) * 43758.5453); }

        Mid Vert(In i)
        {
            Mid o;
            o.world = TransformObjectToWorld(i.at);
            // Сбой: полосы тела рвёт вбок рывками.
            float band = floor((o.world.y - _Foot) / _Tall * 14.0), beat = floor(_Clock * 18.0);
            float jump = (Hash(band + beat * 7.0) - 0.5) * step(1.0 - _Glitch, Hash(band * 3.0 + beat)) * 0.5 * _Tall;
            o.world += UNITY_MATRIX_V[0].xyz * jump;
            o.normal = TransformObjectToWorldNormal(i.normal);
            o.clipAt = TransformWorldToHClip(o.world);
            return o;
        }

        float Rise(Mid i) { return (i.world.y - _Foot) / _Tall; }
        ENDHLSL

        Pass
        {
            // Сначала глубина: рука не просвечивает сквозь тело.
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ColorMask 0
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Mid i) : SV_Target
            {
                float rise = Rise(i);
                clip(min(rise - _From, _To - rise));
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Mid i) : SV_Target
            {
                float rise = Rise(i), edge = min(rise - _From, _To - rise);
                clip(edge);
                float3 n = normalize(i.normal), v = normalize(GetCameraPositionWS() - i.world), up = normalize(float3(-0.35, 0.8, -0.5));
                float rim = pow(1.0 - saturate(dot(n, v)), 2.6), form = 0.45 + 0.55 * saturate(dot(n, up) * 0.6 + 0.4);
                float lines = 0.86 + 0.14 * sin((i.world.y - _Foot) * 330.0 / _Tall - _Clock * 5.0), sweep = pow(saturate(1.0 - abs(frac(rise * 0.7 - _Clock * 0.16) - 0.5) * 14.0), 2.0);
                float noise = 1.0 - 0.6 * _Glitch * step(0.5, Hash(floor(_Clock * 30.0) + floor(rise * 40.0)));
                // Светлое уходит к белому, тёмное остаётся густым: иначе лицо и волосы сливаются.
                float3 body = lerp(_Tint.rgb, 1.0, 0.45 * smoothstep(0.5, 1.0, _Tone));
                float3 colour = body * (_Tone * form * lines + 0.12 * sweep * saturate(_Tone * 4.0)) + _Tint.rgb * rim * 0.7;
                colour += lerp(_Tint.rgb, 1.0, 0.6) * 3.0 * exp(-max(edge, 0.0) * 34.0) * (_From > -0.9 || _To < 1.9 ? 1.0 : 0.0); // срез горит
                colour *= _Power * noise;
                return float4(colour, _Solid * saturate(0.25 + _Power));
            }
            ENDHLSL
        }
    }
}
