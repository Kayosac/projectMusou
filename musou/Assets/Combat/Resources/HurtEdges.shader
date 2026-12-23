// Красные края экрана от удара. Рисует HurtEdges поверх кадра, под шкалами. Лежит в Resources, чтобы нашёлся сам и попал в сборку.
Shader "Musou/Hurt Edges"
{
    Properties
    {
        [PerRendererData] _MainTex("Texture", 2D) = "white" {}
        _Hurt("Вспышка: где начинается краснота, где она уже полная, плотность, зерно", Vector) = (0.8, 1.1, 0, 0)
        _Stay("Рамка, которая держится: то же самое", Vector) = (0.8, 1.1, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha
        Pass
        {
            Name "HurtEdges"
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _Hurt; // x где от середины к рамке начинается краснота, y где уже полная, z плотность, w зерно этой вспышки
            float4 _Stay; // слабая рамка, пока здоровья мало: то же самое, зерно медленно плывёт

            struct Input { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Output { float4 position : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

            Output Vert(Input input)
            {
                Output output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = p - i;
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            // Край живой, а не по линейке: языки тянутся к середине, у каждой вспышки свои.
            float Edge(float far, float2 way, float4 look)
            {
                float rag = Noise(way * 3.1 + look.w) * 0.65 + Noise(way * 8.3 - look.w * 1.7) * 0.35 - 0.5;
                return smoothstep(look.x, look.y, far + rag * 0.26) * look.z;
            }

            float4 Frag(Output input) : SV_Target
            {
                // Меряем до рамки, а не до круга: кайма одинаковая по всем сторонам, углы скруглены.
                float2 at = input.uv * 2.0 - 1.0, q = at * at;
                float far = sqrt(sqrt(dot(q, q)));
                float2 way = at / max(length(at), 0.001);
                float cover = 1.0 - (1.0 - Edge(far, way, _Hurt)) * (1.0 - Edge(far, way, _Stay)); // вспышка ложится поверх рамки
                // Кадр смешивается в линейном цвете, и на светлом небе обычная прозрачность даёт розовую муть.
                // Поэтому то, что под красным, гасим сильнее, чем кладём красного: выходит густой красный и на небе, и на асфальте.
                float dense = saturate(input.color.a * cover);
                return float4(input.color.rgb * dense, 1.0 - pow(1.0 - dense, 2.2));
            }
            ENDCG
        }
    }
}
