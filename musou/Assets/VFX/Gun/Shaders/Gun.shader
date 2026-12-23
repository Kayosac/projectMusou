Shader "Musou/Gun"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
    #include "GunCore.hlsl"

    struct GunBitData
    {
        float4 place; // xyz середина, w половина ширины
        float4 look;  // x возраст 0…1, y зерно, z вид: 0 язык, 1 звезда, 2 клуб, 3 черта, 4 пламя, 5 ореол, 6 блик-предвестник; w освещённость солнцем
        float4 way;   // xyz куда вытянут, w половина длины
        float4 heat;  // x жар, y номер рисунка, z у блика длина лучей вверх (вбок в look.w), w их толщина
    };

    StructuredBuffer<GunBitData> _Bits;
    float4 _GunWhite, _GunFire; // два цвета огня, уже с яркостью. От экспозиции не зависят: огонь светится сам
    float4 _GunSmokeLight, _GunSmokeDark;          // тона клубов, свет на них считает GunDay
    float4 _GunSun;  // xyz где солнце, в мире
    float4 _GunBeam; // сколько света солнце даёт ровному полу
    float4 _GunSky;  // сколько света даёт небо
    float4 _GunShape; // x насколько ярче раскалённая середина, y сила ореола
    float4 _GunNear; // x ближе этого к камере дым выеден целиком, y дальше этого целый

    // Как светло на улице: солнце и небо вместе, как на ровном белом полу. Оба числа даёт DayLight.
    float3 GunDay(float lit) { return (_GunBeam.rgb * lit + _GunSky.rgb) * GetCurrentExposureMultiplier(); }

    struct Varyings
    {
        float4 position : SV_POSITION;
        float2 uv : TEXCOORD0;
        nointerpolation float4 look : TEXCOORD1;
        nointerpolation float4 heat : TEXCOORD2;
        nointerpolation float4 more : TEXCOORD3; // xy свет в осях мазка, z сколько выедено камерой
        nointerpolation float3 day : TEXCOORD4;
    };

    Varyings Vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
    {
        GunBitData d = _Bits[id];
        uint corner = vid % 6u;
        float2 uv = float2((corner == 1u || corner == 2u || corner == 4u) ? 1.0 : -1.0, (corner == 2u || corner == 4u || corner == 5u) ? 1.0 : -1.0);
        float3 at = GetCameraRelativePositionWS(d.place.xyz);
        float3 eye = -at / max(length(at), 0.001), along = d.way.xyz, side;
        if ((d.look.z > 0.5 && d.look.z < 2.5) || d.look.z > 4.5) // звезда, клуб и ореол смотрят в камеру
        {
            side = cross(float3(0.0, 1.0, 0.0), eye);
            side = dot(side, side) > 0.0001 ? normalize(side) : UNITY_MATRIX_V[0].xyz;
            along = cross(eye, side);
        }
        else
        {
            side = cross(eye, along);
            side = dot(side, side) > 0.0001 ? normalize(side) : UNITY_MATRIX_V[0].xyz;
            if (d.look.z < 0.5) // язык виден в ракурсе, но не короче 0,4: бьющий прямо от камеры не должен схлопнуться
            {
                float3 across = along - eye * dot(along, eye);
                float seen = max(length(across), 0.001);
                along = across / seen * max(seen, 0.4);
            }
        }
        Varyings o;
        float3 place = at + along * (uv.x * d.way.w) + side * (uv.y * d.place.w);
        o.position = mul(UNITY_MATRIX_VP, float4(place, 1.0));
        if (d.look.z > 5.5)
        {
            // Предвестник удара обязан быть виден: чужие плечи и головы ближе двух метров перед ним его не закрывают.
            float far = length(at);
            float4 nearer = mul(UNITY_MATRIX_VP, float4(place * (1.0 - min(2.0, far * 0.6) / max(far, 0.01)), 1.0));
            o.position.z = nearer.z / nearer.w * o.position.w;
        }
        o.uv = uv;
        o.look = d.look;
        o.heat = d.heat;
        float2 light = float2(dot(along, _GunSun.xyz), dot(side, _GunSun.xyz));
        o.more = float4(light / max(length(light), 0.001), 1.0 - smoothstep(_GunNear.x, _GunNear.y, dot(at, -UNITY_MATRIX_V[2].xyz)), 0.0);
        o.day = d.look.z > 1.5 && d.look.z < 2.5 ? GunDay(d.look.w) : 0.0;
        return o;
    }

    float4 Frag(Varyings i) : SV_Target0
    {
        if (i.look.z > 5.5)
        {
            float3 glint = GunGlint(i.uv, i.look.x, i.look.y, i.heat.y, float2(i.heat.z, i.look.w), i.heat.w);
            float3 ray = lerp(_GunWhite.rgb * 2.2, _GunFire.rgb * 2.0, smoothstep(0.25, 0.8, glint.y));
            return float4((ray * glint.x + _GunFire.rgb * (glint.z * (1.0 - glint.x) * _GunShape.y * 1.5)) * i.heat.x, glint.x);
        }
        if (i.look.z > 4.5)
        {
            // Прибавляется к картинке и ничего не закрывает. У пола и тел гаснет плавно, чтобы не резаться о них по прямой.
            float behind = LinearEyeDepth(LoadCameraDepth(i.position.xy), _ZBufferParams) - i.position.w;
            return float4(_GunFire.rgb * (GunGlow(i.uv, i.look.x) * i.heat.x * _GunShape.y * saturate(behind / 0.6 + 0.15)), 0.0);
        }
        float3 shape = GunShape(i.look.z, i.uv, i.look.x, i.look.y, i.heat.x, i.heat.y, i.more.xy, i.more.z);
        float cover = GunBand(shape.x, 0.0), flame = 1.0;
        float3 colour = (i.look.z < 1.5 || i.look.z > 2.5) && i.heat.x > 0.99 ? _GunWhite.rgb : _GunFire.rgb;
        float deep = shape.z;
        bool puff = i.look.z > 1.5 && i.look.z < 2.5;
        if (puff) deep = saturate((shape.y - 0.04) * 1.5);
        colour *= 0.72 + _GunShape.x * deep * deep;
        float3 smoke = lerp(_GunSmokeDark.rgb, _GunSmokeLight.rgb, GunBand(shape.z, 0.0) * lerp(0.4, 1.0, i.look.w)) * i.day;
        if (puff)
        {
            flame = GunBand(shape.y, 0.04);
            smoke *= lerp(0.84, 1.08, saturate(shape.z * 1.6 + 0.35)); // круглится
            smoke += _GunFire.rgb * (0.55 * exp(min(shape.y, 0.0) * 5.0)); // огонь изнутри подсвечивает клуб
        }
        clip(cover - 0.01);
        return float4(lerp(smoke, colour, flame) * cover, cover);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "HDUnlitShader" "Queue" = "Transparent+1" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend 0 One OneMinusSrcAlpha, One OneMinusSrcAlpha
            ColorMask 0 1
            ColorMask 0 2
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
