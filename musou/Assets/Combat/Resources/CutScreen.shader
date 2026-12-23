// Застывший кадр игры на половинах разрубленного экрана: темнеет до двух тонов палитры и чуть приближается. Рисует CutScreen.
// Лежит в Resources, чтобы нашёлся сам и попал в сборку.
Shader "Musou/Cut Screen"
{
    Properties
    {
        [PerRendererData] _MainTex("Texture", 2D) = "black" {}
        _Dark("Насколько ушёл в два тона", Range(0, 1)) = 0
        _Zoom("Приближение", Float) = 1
        _Flip("Кадр снят вверх ногами", Float) = 0
        _Low("Тёмный тон", Vector) = (0.094, 0.075, 0.078, 1)
        _High("Светлый тон", Vector) = (0.478, 0.42, 0.408, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Name "CutScreen"
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Dark, _Zoom, _Flip;
            float4 _Low, _High; // как на глаз, в гамме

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

            float4 Frag(Output input) : SV_Target
            {
                float2 at = (input.uv - 0.5) / _Zoom + 0.5;
                if (_Flip > 0.5) at.y = 1.0 - at.y;
                float3 seen = tex2D(_MainTex, at).rgb;
                float grey = pow(saturate(dot(seen, float3(0.2126, 0.7152, 0.0722))), 1.0 / 2.2);
                float3 tone = GammaToLinearSpace(lerp(_Low.rgb, _High.rgb, grey));
                return float4(lerp(seen, tone, _Dark), input.color.a);
            }
            ENDCG
        }
    }
}
