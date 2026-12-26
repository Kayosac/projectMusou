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

            // Насколько здесь она, если раздуть силуэт на r точек. Уменьшенный снимок сглаживает край сам, поэтому хватает немногих проб.
            float Swell(float2 uv, float2 dot1, float r, int count, float lod)
            {
                float most = 0.0;
                [loop] for (int i = 0; i < count; i++)
                {
                    float angle = 6.2831853 * i / count;
                    most = max(most, tex2Dlod(_MainTex, float4(uv + float2(cos(angle), sin(angle)) * dot1 * r, 0.0, lod)).a);
                }
                return most;
            }

            float4 Frag(Output input) : SV_Target
            {
                float2 dot1 = float2(_MainTex_TexelSize.x * _MainTex_TexelSize.w, 1.0) / _Tall; // одна точка экрана в долях картинки
                float4 seen = tex2D(_MainTex, input.uv);
                float4 paint = seen;
                // Самая мелкая копия сразу отвечает, есть ли она вообще поблизости: пустую бумагу дальше не считаем.
                if (seen.a < 0.999 && tex2Dlod(_MainTex, float4(input.uv, 0.0, 6.0)).a + tex2Dlod(_MainTex, float4(input.uv - _Shift.xy * dot1, 0.0, 6.0)).a > 0.0)
                {
                    float lod = max(log2(_MainTex_TexelSize.w / _Tall), 0.0); // пробы размером в точку экрана
                    float ring = smoothstep(0.25, 0.75, max(Swell(input.uv, dot1, _Wide.x, 22, lod), Swell(input.uv, dot1, _Wide.x * 0.45, 9, lod)));
                    float edge = ring > 0.999 ? 1.0 : max(ring, smoothstep(0.25, 0.75, Swell(input.uv, dot1, _Wide.y, 28, lod)));
                    float fall = 0.0;
                    if (edge < 0.999)
                        fall = smoothstep(0.25, 0.75, max(Swell(input.uv - _Shift.xy * dot1, dot1, _Wide.y * 0.8, 20, lod), Swell(input.uv - _Shift.xy * dot1 * 0.55, dot1, _Wide.y * 0.8, 20, lod)));
                    float4 under = float4(_Shadow.rgb, 1.0) * fall;
                    under = lerp(under, float4(_Ink.rgb, 1.0), edge);
                    under = lerp(under, float4(_Paper.rgb, 1.0), ring);
                    paint = seen + under * (1.0 - seen.a);
                }
                return float4(paint.rgb * input.color.rgb, paint.a) * input.color.a;
            }
            ENDCG
        }
    }
}
