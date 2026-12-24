// Последний кадр вылазки, когда вышло время: полосы съезжают, куски скачут и уходят в два тона палитры, потом всё по кускам гаснет.
// Рисует RunGlitch. Лежит в Resources, чтобы нашёлся сам и попал в сборку.
Shader "Musou/Run Glitch"
{
    Properties
    {
        [PerRendererData] _MainTex("Texture", 2D) = "black" {}
        _Flip("Кадр снят вверх ногами", Float) = 0
        _Tear("Как сильно рвёт, такт, сколько погасло, ширина к высоте", Vector) = (0, 0, 0, 1.78)
        _Low("Тёмный тон", Color) = (0.094, 0.075, 0.078, 1)
        _High("Светлый тон", Color) = (0.976, 0.933, 0.882, 1)
        _Mark("Редкие сплошные куски", Color) = (0.635, 0.247, 0.235, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Pass
        {
            Name "RunGlitch"
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Flip;
            float4 _Tear;
            float4 _Low, _High, _Mark;

            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct Output { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };

            Output Vert(Input input)
            {
                Output output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                return output;
            }

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float4 Frag(Output input) : SV_Target
            {
                float force = _Tear.x, beat = _Tear.y, gone = _Tear.z, wide = _Tear.w;
                float2 uv = input.uv;
                float nudge = Hash(float2(beat, 3.1)); // каждый такт сетка стоит по-новому

                // Полосы: крупные, а часть из них разбита на тонкие.
                float row = floor(uv.y * 7.0 + nudge * 5.0);
                if (Hash(float2(row, beat + 0.5)) > 0.5) row = 100.0 + floor(uv.y * 38.0 + nudge * 9.0);
                float slip = (Hash(float2(row, beat + 23.0)) - 0.5) * 0.5 * force * step(1.0 - force * 0.8, Hash(float2(row, beat + 11.0)));

                // Куски едут вместе со своей полосой.
                float2 on = float2((uv.x - slip) * wide, uv.y);
                float2 cell = floor(on * 7.0 + nudge * 3.0);
                if (Hash(cell + beat * 1.7) > 0.55) cell = 60.0 + floor(on * 22.0 + nudge * 7.0);
                float broken = step(1.0 - force * 0.32, Hash(cell + beat * 3.7));
                float2 jump = (float2(Hash(cell + beat + 5.0), Hash(cell + beat + 9.0)) - 0.5) * float2(0.5, 0.3) * broken;

                float2 at = frac(uv - float2(slip, 0.0) + jump);
                if (_Flip > 0.5) at.y = 1.0 - at.y;
                float3 color = tex2Dlod(_MainTex, float4(at, 0.0, 0.0)).rgb;

                // Половина кусков теряет цвет, единицы закрашены сплошь.
                float grey = pow(saturate(dot(color, float3(0.2126, 0.7152, 0.0722))), 0.8);
                color = lerp(color, lerp(_Low.rgb, _High.rgb, grey), broken * step(0.5, Hash(cell + beat + 31.0)));
                float solid = broken * step(0.93, Hash(cell + beat + 47.0));
                color = lerp(color, Hash(cell + 53.0) > 0.5 ? _High.rgb : _Mark.rgb, solid);

                // Гаснет насовсем: кто погас, тот уже не загорается.
                float turn = Hash(float2(floor(uv.y * 12.0), 71.0)) * 0.5 + Hash(floor(float2(uv.x * wide, uv.y) * 14.0) + 90.0) * 0.5;
                color = lerp(color, _Low.rgb, step(turn, gone * 1.01));
                return float4(color, 1.0);
            }
            ENDCG
        }
    }
}
