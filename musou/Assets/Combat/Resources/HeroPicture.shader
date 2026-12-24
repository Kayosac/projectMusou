// Картинка живой героини в окне. Вырезана из бумаги: вокруг силуэта бумажная полоса, снаружи неё тушь, за ними сдвинутая красная тень, как у наклейки.
// Полосы считаются по прозрачности снимка, поэтому идут вокруг всего сразу: волос, оружия, пальцев.
// У снимка краска уже умножена на прозрачность, обычный материал интерфейса дал бы по краю тёмную кайму.
// Ставит HeroStage. Лежит в Resources, чтобы попал в сборку.
Shader "Musou/Hero Picture"
{
    Properties
    {
        [PerRendererData] _MainTex("Texture", 2D) = "black" {}
        _Paper("Бумажная полоса", Color) = (0.976, 0.933, 0.882, 1)
        _Ink("Тушь", Color) = (0.094, 0.075, 0.078, 1)
        _Shadow("Тень", Color) = (0.635, 0.247, 0.235, 1)
        _Wide("Полоса и тушь, точки экрана при высоте 1080", Vector) = (7, 11, 0, 0)
        _Shift("Куда сдвинута тень, те же точки", Vector) = (-20, -13, 0, 0)
        _Tall("Высота картинки, те же точки", Float) = 1260
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha
        Pass
        {
            Name "HeroPicture"
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize, _Paper, _Ink, _Shadow, _Wide, _Shift;
            float _Tall;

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

            // Есть ли она не дальше r точек отсюда.
            float Near(float2 uv, float2 dot1, float r)
            {
                float most = 0.0;
                [unroll] for (int i = 0; i < 16; i++)
                {
                    float angle = 0.39269908 * i;
                    float2 way = float2(cos(angle), sin(angle)) * dot1;
                    most = max(most, tex2Dlod(_MainTex, float4(uv + way * r, 0.0, 0.0)).a);
                }
                return most;
            }

            float4 Frag(Output input) : SV_Target
            {
                float2 dot1 = float2(_MainTex_TexelSize.x * _MainTex_TexelSize.w, 1.0) / _Tall; // одна точка экрана в долях картинки
                float4 seen = tex2D(_MainTex, input.uv);
                float4 paint = seen;
                if (seen.a < 0.999)
                {
                    float ring = max(Near(input.uv, dot1, _Wide.x * 0.5), Near(input.uv, dot1, _Wide.x));
                    float line1 = max(ring, Near(input.uv, dot1, _Wide.y));
                    float fall = 0.0;
                    [unroll] for (int i = 1; i <= 10; i++)
                    {
                        float2 at = input.uv - _Shift.xy * dot1 * (i / 10.0);
                        fall = max(fall, tex2Dlod(_MainTex, float4(at, 0.0, 0.0)).a);
                    }
                    fall = max(fall, Near(input.uv - _Shift.xy * dot1, dot1, _Wide.x));
                    float4 under = float4(_Shadow.rgb, 1.0) * fall;
                    under = lerp(under, float4(_Ink.rgb, 1.0), line1);
                    under = lerp(under, float4(_Paper.rgb, 1.0), ring);
                    paint = seen + under * (1.0 - seen.a);
                }
                return float4(paint.rgb * input.color.rgb, paint.a) * input.color.a;
            }
            ENDCG
        }
    }
}
