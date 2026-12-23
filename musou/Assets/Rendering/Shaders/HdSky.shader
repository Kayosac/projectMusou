// Небо в кадре: переход трёх цветов, как Gradient Sky в HDRP, или запечённая атмосфера с диском солнца.
Shader "Musou/HD Sky"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Pass
        {
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Assets/Rendering/Shaders/HdCore.hlsl"

            struct Out
            {
                float4 at : SV_POSITION;
                float3 way : TEXCOORD0;
            };

            Out Vert(float4 at : POSITION)
            {
                Out o;
                o.at = TransformObjectToHClip(at.xyz);
                o.way = at.xyz;
                return o;
            }

            float4 Frag(Out i) : SV_Target
            {
                float3 way = normalize(i.way);
                float3 colour = _HdSkyInfo.y > 0.5 ? HdSky(way, 0.0) : HdGradient(way);
                float disk = _HdSkyInfo.z > 0.0 ? smoothstep(_HdSkyInfo.w, lerp(_HdSkyInfo.w, 1.0, 0.1), dot(way, _MainLightPosition.xyz)) : 0.0;
                colour += _MainLightColor.rgb * (disk * _HdSkyInfo.z);
                return float4(min(colour * HdExposure(), 60000.0), 1.0);
            }
            ENDHLSL
        }
    }
}
