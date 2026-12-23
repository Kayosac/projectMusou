// Контур чёрного силуэта: белая линия с одной стороны, тонкая алая с другой. Без него чёрная героиня терялась бы на чёрном асфальте.
// Рисует HeroLinesPass поверх готового кадра. Лежит в Resources, чтобы нашёлся сам и попал в сборку.
Shader "Musou/Hero Lines"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        // Что где у героини: x расстояние до камеры, 0 — здесь её нет; y 1 — чёрное, 2 — её никто не закрыл, 3 — и то и другое.
        // Рисуется крупнее кадра, чтобы было из чего сгладить линию.
        Pass
        {
            Name "Body"
            Cull Off
            ZWrite On
            ZTest LEqual
            Blend Off
            HLSLPROGRAM
            #pragma vertex BodyVert
            #pragma fragment BodyFrag
            #include "Assets/VFX/Fade/Shaders/HeroMelt.hlsl"
            #include "Assets/VFX/Fade/Shaders/HeroShade.hlsl"

            float2 _LinesFine; // во сколько раз эта картинка мельче кадра и наоборот
            float4 _LinesPart; // x 1 — вещь не распадается вместе с героиней (воткнутая катана), y 1 — это оружие

            struct BodyIn
            {
                float3 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct BodyOut
            {
                float4 positionCS : SV_POSITION;
                float3 positionRWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            BodyOut BodyVert(BodyIn input)
            {
                BodyOut output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionRWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionRWS);
                return output;
            }

            float2 BodyFrag(BodyOut input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 at = GetAbsolutePositionWS(input.positionRWS);
                if (_LinesPart.x < 0.5) HeroMelt(at);
                // Глубина кадра дрожит вместе со сглаживанием, а этот рисунок нет, поэтому сравниваем с запасом.
                float scene = LinearEyeDepth(CustomPassLoadCameraDepth(uint2(input.positionCS.xy * _LinesFine.y)), _ZBufferParams), own = input.positionCS.w;
                return float2(own, (HeroShade(at, _LinesPart.y > 0.5) > 0.0 ? 1.0 : 0.0) + (scene + 0.08 > own ? 2.0 : 0.0));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Lines"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D_X(_LinesBody);
            float2 _LinesFine;
            float4 _LinesWay;   // xy откуда падает свет, в точках картинки: на столько и толщина белой линии; zw то же для алой, с другой стороны
            float4 _LinesWhite, _LinesRed;

            float2 Body(float2 at)
            {
                return LOAD_TEXTURE2D_X(_LinesBody, uint2(clamp(at, 0.0, _ScreenSize.xy * _LinesFine.x - 1.0))).xy;
            }

            // Край: рядом её уже нет или там другая её часть, заметно дальше. Поэтому рука поверх туловища тоже обведена.
            float Edge(float own, float2 at)
            {
                float next = Body(at).x;
                return next <= 0.0 || next - own > 0.05 + own * 0.008 ? 1.0 : 0.0;
            }

            float4 Frag(Varyings varyings) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varyings);
                float2 middle = varyings.positionCS.xy * _LinesFine.x;
                float2 far = 1.5 * _LinesFine.xx;
                // Вдали от героини делать нечего.
                if (Body(middle).x + Body(middle + far).x + Body(middle - far).x + Body(middle + float2(far.x, -far.y)).x + Body(middle + float2(-far.x, far.y)).x <= 0.0) discard;
                float white = 0.0, red = 0.0;
                for (int y = -2; y < 2; y++) // шестнадцать проб на пиксель, к краям слабее: линия ровная, без ступенек
                    for (int x = -2; x < 2; x++)
                    {
                        float2 off = float2(x, y) + 0.5, at = middle + off * _LinesFine.x * 0.5;
                        float2 own = Body(at);
                        if (own.y < 2.5) continue;
                        float share = (abs(off.x) < 1.0 ? 0.375 : 0.125) * (abs(off.y) < 1.0 ? 0.375 : 0.125);
                        float lit = Edge(own.x, at + _LinesWay.xy);
                        white += lit * share;
                        red += (1.0 - lit) * Edge(own.x, at + _LinesWay.zw) * share;
                    }
                white *= _LinesWhite.a;
                red *= _LinesRed.a;
                float all = white + red;
                clip(all - 0.003);
                return float4((_LinesWhite.rgb * white + _LinesRed.rgb * red) / all, saturate(all));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
