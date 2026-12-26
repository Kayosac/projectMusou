// Кладёт отпечатки в карту крови. R — сколько крови, G — высота пола, умноженная на R.
Shader "Hidden/Musou/Blood/Stamp"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl" // отсюда UNITY_UV_STARTS_AT_TOP
    #include "BloodCore.hlsl"

    struct BloodStampData
    {
        float4 place; // xy центр, z поворот, w вид
        float4 size;  // xy полуразмер, z сколько, w высота
        float4 seed;
    };

    StructuredBuffer<BloodStampData> _Stamps;
    float _First;
    float _Keep;

    struct Varyings
    {
        float4 position : SV_POSITION;
        float2 uv : TEXCOORD0;
        nointerpolation float4 how : TEXCOORD1; // вид, зерно, сколько, высота
    };

    float2 Corner(uint vid)
    {
        uint c = vid % 6u;
        return float2((c == 1u || c == 2u || c == 4u) ? 1.0 : -1.0, (c == 2u || c == 4u || c == 5u) ? 1.0 : -1.0);
    }

    float4 ToClip(float2 map)
    {
        float2 p = map * 2.0 - 1.0;
        #if UNITY_UV_STARTS_AT_TOP // в DirectX строки текстуры идут сверху вниз
        p.y = -p.y;
        #endif
        return float4(p, 0.5, 1.0);
    }

    Varyings Vert(uint vid : SV_VertexID)
    {
        BloodStampData d = _Stamps[uint(_First + 0.5) + vid / 6u];
        float2 uv = Corner(vid);
        float s = sin(d.place.z), c = cos(d.place.z);
        float2 off = uv * d.size.xy;
        Varyings o;
        o.position = ToClip(d.place.xy + float2(off.x * c - off.y * s, off.x * s + off.y * c));
        o.uv = uv;
        o.how = float4(d.place.w, d.seed.x, d.size.z, d.size.w);
        return o;
    }

    Varyings VertAll(uint vid : SV_VertexID)
    {
        Varyings o;
        o.uv = Corner(vid);
        o.position = float4(o.uv, 0.5, 1.0);
        o.how = float4(0.0, 0.0, 0.0, 0.0);
        return o;
    }

    float4 Frag(Varyings i) : SV_Target0
    {
        float k = BloodStamp(i.uv, i.how.x, i.how.y) * i.how.z;
        return float4(k, k * i.how.w, 0.0, 0.0);
    }

    float4 FragWipe(Varyings i) : SV_Target0 { return float4(0.0, 0.0, 0.0, 0.0); }
    // Лужи уходят: в середине остаётся how.z от того, что было, край рваный, чтобы посреди моря крови не осталось ровного круга.
    float4 FragDrink(Varyings i) : SV_Target0
    {
        float far = length(i.uv) + (BNoise(i.uv * 6.0 + 40.0 + i.how.y * 50.0, 0.0) - 0.5) * 0.28;
        float k = lerp(i.how.z, 1.0, smoothstep(0.70, 0.84, far));
        return float4(k, k, k, k);
    }
    float4 FragKeep(Varyings i) : SV_Target0 { return float4(_Keep, _Keep, _Keep, _Keep); }
    ENDHLSL

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always
        Pass // 0 добавить
        {
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
        Pass // 1 стереть кусок
        {
            Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragWipe
            ENDHLSL
        }
        Pass // 2 подсушить всё
        {
            Blend Zero SrcColor
            HLSLPROGRAM
            #pragma vertex VertAll
            #pragma fragment FragKeep
            ENDHLSL
        }
        Pass // 3 лужи уходят
        {
            Blend Zero SrcColor
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDrink
            ENDHLSL
        }
    }
}
