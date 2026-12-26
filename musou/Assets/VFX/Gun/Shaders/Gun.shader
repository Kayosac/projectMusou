Shader "Musou/Gun"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Assets/Rendering/Shaders/HdCore.hlsl"
    #include "GunCore.hlsl"

    struct GunBitData
    {
        float4 place; // xyz середина, w половина ширины
        float4 look;  // x возраст 0…1, y зерно, z вид: 0 язык, 1 звезда, 2 клуб, 3 черта, 4 пламя, 5 ореол, 6 блик-предвестник, 7 разряд, 8 пылинка, 9 ядро воронки, 10 её стенки; w освещённость солнцем, у разряда насколько выгнут вверх, м
        float4 way;   // xyz куда вытянут, w половина длины
        float4 heat;  // x жар, y номер рисунка, z у блика длина лучей вверх (вбок в look.w), w их толщина; у остальных z насколько ближе к камере, м, w цвет: 0 огонь, 1 молния, 2 воронка, 3 лёд, 4 мятеж, у разряда половина толщины, м
    };

    StructuredBuffer<GunBitData> _Bits;
    float4 _GunVolt, _GunVoid, _GunIce, _GunRiot, _GunBlood, _GunSteel, _GunBlast; // цвета молнии, воронки, льда, мятежа, шипов, сюрикенов и бомбы с минами
    float4 _GunWhite, _GunFire; // два цвета огня, уже с яркостью. От экспозиции не зависят: огонь светится сам
    float4 _GunSmokeLight, _GunSmokeDark;          // тона клубов, свет на них считает GunDay
    float4 _GunSun;  // xyz где солнце, в мире
    float4 _GunBeam; // сколько света солнце даёт ровному полу
    float4 _GunSky;  // сколько света даёт небо
    float4 _GunShape; // x насколько ярче раскалённая середина, y сила ореола
    float4 _GunNear; // x ближе этого к камере дым выеден целиком, y дальше этого целый, z сколько до героини: ближе неё ничего не сдвигается

    float3 GunTint(float tone) { return tone < 0.5 ? _GunFire.rgb : tone < 1.5 ? _GunVolt.rgb : tone < 2.5 ? _GunVoid.rgb : tone < 3.5 ? _GunIce.rgb : tone < 4.5 ? _GunRiot.rgb : tone < 5.5 ? _GunBlood.rgb : tone < 6.5 ? _GunSteel.rgb : _GunBlast.rgb; }

    // Как светло на улице: солнце и небо вместе, как на ровном белом полу. Оба числа даёт DayLight.
    float3 GunDay(float lit) { return (_GunBeam.rgb * lit + _GunSky.rgb) * HdExposure(); }

    struct Varyings
    {
        float4 position : SV_POSITION;
        float2 uv : TEXCOORD0;
        nointerpolation float4 look : TEXCOORD1;
        nointerpolation float4 heat : TEXCOORD2;
        nointerpolation float4 more : TEXCOORD3; // xy свет в осях мазка, z сколько выедено камерой; у разряда xy половины длины и ширины, z куда вверх
        nointerpolation float3 day : TEXCOORD4;
    };

    Varyings Vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
    {
        GunBitData d = _Bits[id];
        uint corner = vid % 6u;
        float2 uv = float2((corner == 1u || corner == 2u || corner == 4u) ? 1.0 : -1.0, (corner == 2u || corner == 4u || corner == 5u) ? 1.0 : -1.0);
        float3 at = HdFrom(d.place.xyz);
        float3 eye = -at / max(length(at), 0.001), along = d.way.xyz, side;
        if ((d.look.z > 0.5 && d.look.z < 2.5) || (d.look.z > 4.5 && d.look.z < 6.5) || (d.look.z > 8.5 && d.look.z < 9.5)) // звезда, клуб, ореол и ядро смотрят в камеру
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
        if (d.look.z > 7.5 && d.look.z < 8.5) // пылинка вдали не тоньше пары точек экрана, иначе мигает
        {
            // И у самой камеры не крупнее, иначе одна пылинка закрывает пол-лица.
            float far = length(at), least = far * 0.0032;
            float most = d.heat.w > 3.5 ? 2.2 : 1.0; // зов мятежа крупнее пыли
            d.place.w = clamp(d.place.w, least, far * 0.0065 * most);
            d.way.w = clamp(d.way.w, least, far * 0.012 * most * most);
        }
        bool bolt = d.look.z > 6.5 && d.look.z < 7.5;
        float spare = bolt ? d.heat.w * 6.0 * max(length(at) / 8.0, 0.55) : 0.0; // место под свечение за концами разряда
        Varyings o;
        d.way.w += spare;
        float3 place = at + along * (uv.x * d.way.w) + side * (uv.y * d.place.w);
        o.position = HdClip(place);
        if (d.look.z > 5.5 && d.look.z < 6.5)
        {
            // Предвестник удара обязан быть виден: чужие плечи и головы ближе двух метров перед ним его не закрывают.
            float far = length(at);
            float4 nearer = HdClip(place * (1.0 - min(2.0, far * 0.6) / max(far, 0.01)));
            o.position.z = nearer.z / nearer.w * o.position.w;
        }
        else if (d.heat.z > 0.0)
        {
            // Молнию и взрыв плотная толпа впереди не закрывает, а героиня закрывает.
            float far = length(place), shift = min(d.heat.z, far * 0.6);
            if (far > _GunNear.z) shift = min(shift, max(far - _GunNear.z - 0.5, 0.0));
            float4 nearer = HdClip(place * (1.0 - shift / max(far, 0.01)));
            o.position.z = nearer.z / nearer.w * o.position.w;
        }
        o.uv = uv;
        o.look = d.look;
        o.heat = d.heat;
        float2 light = float2(dot(along, _GunSun.xyz), dot(side, _GunSun.xyz));
        o.more = float4(light / max(length(light), 0.001), 1.0 - smoothstep(_GunNear.x, _GunNear.y, dot(at, -UNITY_MATRIX_V[2].xyz)), 0.0);
        if (bolt) o.more = float4(d.way.w, d.place.w, side.y < 0.0 ? -1.0 : 1.0, d.way.w - spare);
        if (d.look.z > 9.5) o.more = float4(d.place.w, d.way.w, eye.y, 0.0);
        o.day = d.look.z > 1.5 && d.look.z < 2.5 ? GunDay(d.look.w) : 0.0;
        return o;
    }

    float4 Frag(Varyings i) : SV_Target0
    {
        if (i.look.z > 9.5)
        {
            float2 veil;
            float4 wall = GunFunnel(float2(i.uv.y * i.more.x, (i.uv.x + 1.0) * i.more.y), i.more.z, i.more.x * 0.97, i.more.y * 2.0, i.look.x, i.look.y, veil);
            // Сзади вперёд: дальняя стенка, ближняя. Сама стенка чуть темнит то, что за ней, рукава светятся.
            float4 back = float4(_GunVoid.rgb * (0.05 * veil.y) + lerp(_GunVoid.rgb * 0.8, _GunWhite.rgb * 0.7, wall.w) * (wall.z * 0.28), 1.0 - (1.0 - 0.13 * veil.y) * (1.0 - 0.28 * wall.z));
            float4 front = float4(_GunVoid.rgb * (0.05 * veil.x) + lerp(_GunVoid.rgb * 1.2, _GunWhite.rgb, wall.y) * (wall.x * 0.75), 1.0 - (1.0 - 0.13 * veil.x) * (1.0 - 0.75 * wall.x));
            return back * (1.0 - front.a) + front;
        }
        if (i.look.z > 8.5)
        {
            float3 well = GunWell(i.uv, i.look.x, i.look.y);
            float3 hot = lerp(_GunVoid.rgb * 1.3, _GunWhite.rgb * 1.4, well.y * well.y) * well.y;
            return float4(_GunVoid.rgb * (0.03 * well.x) + hot + _GunVoid.rgb * well.z, well.x * 0.92);
        }
        if (i.look.z > 7.5)
        {
            float2 mote = GunMote(i.uv);
            float3 own = GunTint(i.heat.w), dust = i.heat.w > 3.5 ? own * 1.6 + _GunWhite.rgb * 0.25 : frac(i.look.y * 7.3) < 0.4 ? own * 2.2 : _GunWhite.rgb * 1.3; // часть пыли цветная целиком
            return float4((dust * mote.x + own * (0.8 * mote.y * (1.0 - mote.x))) * i.heat.x, mote.x * i.heat.x);
        }
        if (i.look.z > 6.5)
        {
            float thick = i.heat.w * max(i.position.w / 8.0, 0.55);
            float3 bolt = GunBolt(i.uv * i.more.xy, i.more.w, i.look.w * i.more.z, thick, i.look.x, i.look.y, i.heat.y);
            float edge = smoothstep(0.0, 0.12, 1.0 - abs(i.uv.y)); // свечение не обрезается краем мазка
            float3 hot = lerp(_GunWhite.rgb * 1.5, _GunVolt.rgb * 2.2, smoothstep(0.35, 0.95, bolt.y));
            return float4(hot * bolt.x + _GunVolt.rgb * (bolt.z * edge * (1.0 - bolt.x) * _GunShape.y * 0.9), bolt.x);
        }
        float3 fire = i.look.z > 5.5 ? _GunFire.rgb : GunTint(i.heat.w);
        if (i.look.z > 5.5)
        {
            float3 glint = GunGlint(i.uv, i.look.x, i.look.y, i.heat.y, float2(i.heat.z, i.look.w), i.heat.w);
            float3 ray = lerp(_GunWhite.rgb * 2.2, _GunFire.rgb * 2.0, smoothstep(0.25, 0.8, glint.y));
            return float4((ray * glint.x + _GunFire.rgb * (glint.z * (1.0 - glint.x) * _GunShape.y * 1.5)) * i.heat.x, glint.x);
        }
        if (i.look.z > 4.5)
        {
            // Прибавляется к картинке и ничего не закрывает. У пола и тел гаснет плавно, чтобы не резаться о них по прямой.
            float behind = LinearEyeDepth(LoadSceneDepth(uint2(i.position.xy)), _ZBufferParams) - i.position.w;
            return float4(fire * (GunGlow(i.uv, i.look.x) * i.heat.x * _GunShape.y * saturate(behind / 0.6 + 0.15)), 0.0);
        }
        float3 shape = GunShape(i.look.z, i.uv, i.look.x, i.look.y, i.heat.x, i.heat.y, i.more.xy, i.more.z);
        float cover = GunBand(shape.x, 0.0), flame = 1.0;
        float3 colour = (i.look.z < 1.5 || i.look.z > 2.5) && i.heat.x > 0.99 ? _GunWhite.rgb : fire;
        float deep = shape.z;
        bool puff = i.look.z > 1.5 && i.look.z < 2.5;
        if (puff) deep = saturate((shape.y - 0.04) * 1.5);
        colour *= 0.72 + _GunShape.x * deep * deep * (i.heat.w > 6.5 ? 0.6 : i.heat.w > 4.5 ? 0.1 : i.heat.w > 1.5 ? i.heat.w > 2.5 ? 0.6 : 0.35 : 1.0); // фиолетовый от яркости уходит в розовый
        float3 smoke = lerp(_GunSmokeDark.rgb, _GunSmokeLight.rgb, GunBand(shape.z, 0.0) * lerp(0.4, 1.0, i.look.w)) * i.day;
        if (puff)
        {
            flame = GunBand(shape.y, 0.04);
            smoke *= lerp(0.84, 1.08, saturate(shape.z * 1.6 + 0.35)); // круглится
            smoke += fire * (0.55 * exp(min(shape.y, 0.0) * 5.0)); // огонь изнутри подсвечивает клуб
        }
        clip(cover - 0.01);
        return float4(lerp(smoke, colour, flame) * cover, cover);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+1" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
