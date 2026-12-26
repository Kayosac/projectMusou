// Тело-ядро: раскалено добела, но руки и ноги читаются. Два тона, как у пыли из-под ног: белый и сине-серый в тени, край самый яркий.
// Свет сцены не нужен: оно светит само. Глубину, тень и скорость берёт у плоского Musou/HD Unlit.
Shader "Musou/Hot Body"
{
    Properties
    {
        _UnlitColor("Цвет", Color) = (1,1,1,1)
        [MainTexture] _UnlitColorMap("Рисунок", 2D) = "white" {}
        [HDR] _EmissiveColor("Свечение, ниты", Color) = (0,0,0,1)
        _Shade("Тень: оттенок и насколько темнее", Color) = (0.11,0.15,0.24,1)
        _AlphaCutoff("Порог дырок", Range(0,1)) = 0.5
        [HideInInspector] _CullMode("Отсекать", Float) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "UniversalMaterialType" = "Unlit" "Queue" = "Geometry" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_CullMode]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Assets/Rendering/Shaders/HdCore.hlsl"

            float4 _UnlitColor, _Shade;

            struct Attributes { float3 at : POSITION; float3 normal : NORMAL; };
            struct Varyings { float4 clipAt : SV_POSITION; float3 world : TEXCOORD0; float3 normal : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world = mul(UNITY_MATRIX_M, float4(v.at, 1.0)).xyz;
                o.normal = mul((float3x3)UNITY_MATRIX_M, v.normal); // рост у врагов одинаков по осям
                o.clipAt = HdClip(HdFrom(o.world));
                return o;
            }

            float4 Frag(Varyings i) : SV_Target0
            {
                float3 V = normalize(_WorldSpaceCameraPos - i.world), N = normalize(i.normal);
                float facing = saturate(dot(N, V));
                // Тень снизу и на том, что повёрнуто к камере боком от света; переход мягкий, но короткий: объём есть, пятен нет.
                float lit = smoothstep(-0.10, 0.75, dot(N, normalize(float3(0.0, 0.9, 0.0) + V * 0.45 - UNITY_MATRIX_V[0].xyz * 0.35)));
                float rim = smoothstep(0.42, 0.10, facing);
                float3 color = _UnlitColor.rgb * lerp(_Shade.rgb, 0.74, lit) + _UnlitColor.rgb * rim;
                return float4(color, 1.0);
            }
            ENDHLSL
        }

        UsePass "Musou/HD Unlit/DEPTHNORMALS"
        UsePass "Musou/HD Unlit/DEPTHONLY"
        UsePass "Musou/HD Unlit/SHADOWCASTER"
        UsePass "Musou/HD Unlit/MOTIONVECTORS"
    }
}
