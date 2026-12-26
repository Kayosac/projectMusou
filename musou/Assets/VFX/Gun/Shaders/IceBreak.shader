// Замёрзший враг, который ломается на куски. Куски готовит IceBreaker.cs: это его же меш, поделённый на части, у каждой есть толщина и сколы.
// Поза одна на всю жизнь куска, та, в которой его разбили. Полёт, отскок от пола и вращение считаются здесь же из возраста, процессор их не ведёт.
Shader "Musou/Ice Break"
{
    Properties
    {
        _BaseColorMap("Текстура", 2D) = "white" {}
    }

    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Assets/Rendering/Shaders/HdCore.hlsl"
    #include "Assets/Characters/Enemy/Flesh/EnemyFleshCore.hlsl"

    struct IceVertex
    {
        float4 place;  // xyz место в меше, w глубина: 0 кожа, 1 нутро куска
        float4 normal; // xyz, w 1 — это скол
        float4 rest;   // xyz место на теле в позе покоя, w номер куска
        float4 uv;     // xy
        float4 weights;
        uint4 bones;
    };
    struct IceChunk
    {
        float4 place;  // xyz середина в меше, w размер, м
        float4 luck;   // xyz случайные, w четвёртое
        float4 weights;
        uint4 bones;
    };
    struct IceBroken
    {
        float4 where;  // xyz ступни, w пол
        float4 time;   // x сколько секунд назад, y личное число, z место в _Bones, w рост
        float4 push;   // xyz куда сносит, w во сколько раз быстрее тает
    };

    StructuredBuffer<IceVertex> _Vertices;
    StructuredBuffer<IceChunk> _Chunks;
    StructuredBuffer<IceBroken> _Broken;
    StructuredBuffer<float4> _Bones;
    float _First, _BonesEach;
    float4 _Hero;
    TEXTURE2D(_BaseColorMap);
    SAMPLER(sampler_BaseColorMap);

    #define FLESH_LAMPS 4
    float4 _FleshLamps[FLESH_LAMPS], _FleshLampGlows[FLESH_LAMPS];
    float _FleshLampCount;
    float4 _FleshShockWhite, _FleshShockIce;

    struct Varyings
    {
        float4 clipAt : SV_POSITION;
        float3 world : TEXCOORD0;
        float3 still : TEXCOORD1;   // где это место было до разлёта: в этих осях лежат трещины
        float3 normal : TEXCOORD2;  // в тех же осях
        float4 uv : TEXCOORD3;      // xy текстура, z глубина, w скол
        float3 rest : TEXCOORD4;
        nointerpolation float4 turn : TEXCOORD5; // поворот куска
        nointerpolation float4 more : TEXCOORD6; // x личное число, y сколько летит, z случайное, w сколько секунд назад разбит
        nointerpolation float3 foot : TEXCOORD7;
        nointerpolation float plain : TEXCOORD8; // дальний: спокойный цвет вместо бликов, иначе сотня кусков рябит
    };

    float3 Skin(float3 at, float4 weights, uint4 bones, uint from, float w)
    {
        float3 sum = 0.0;
        for (uint i = 0u; i < 4u; i++)
        {
            uint row = from + bones[i] * 3u;
            float4 p = float4(at, w);
            sum += float3(dot(_Bones[row], p), dot(_Bones[row + 1u], p), dot(_Bones[row + 2u], p)) * weights[i];
        }
        return sum;
    }

    float3 Turn(float3 v, float4 q) { return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v); }

    Varyings Vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
    {
        const float G = 15.0;
        IceVertex v = _Vertices[vid];
        IceChunk c = _Chunks[(uint)(v.rest.w + 0.5)];
        IceBroken b = _Broken[id + (uint)(_First + 0.5)];
        uint from = (uint)(b.time.z * _BonesEach * 3.0 + 0.5);
        float tall = b.time.w, floor_ = b.where.w + c.place.w * 0.30 * tall;
        float3 middle = Skin(c.place.xyz, c.weights, c.bones, from, 1.0), at = Skin(v.place.xyz, v.weights, v.bones, from, 1.0), normal = Skin(v.normal.xyz, v.weights, v.bones, from, 0.0);
        normal = normalize(normal + float3(0.0, 0.00001, 0.0));
        // Лёд на куске той же толщины, что был на теле.
        FleshFrost frost = FleshIceAt(v.rest.xyz, b.time.y, 1.0, saturate(-normal.y));
        at += normal * (frost.height * 1.75 * tall * (1.0 - v.place.w));

        float4 luck = frac(c.luck + b.time.y * float4(7.13, 3.77, 5.31, 9.17));
        float3 out_ = middle - float3(b.where.x, middle.y, b.where.z);
        out_ /= max(length(out_), 0.12);
        // Сперва по всему телу разом раскрываются щели, через миг оно рушится: верх чуть раньше низа.
        float high01 = saturate((middle.y - b.where.y) / (1.75 * tall)), t = max(b.time.x - 0.045 - 0.05 * (1.0 - high01) - 0.02 * luck.w, 0.0);
        float3 v0 = out_ * (0.5 + 0.9 * luck.x) + b.push.xyz * (0.5 + 1.9 * high01 * (0.5 + 0.5 * luck.y)) + float3(luck.z - 0.5, 0.0, luck.w - 0.5) * 0.8;
        v0.y = 0.2 + 1.7 * high01 * luck.z;
        // Падает по параболе, один раз отскакивает и докатывается.
        float high = max(middle.y - floor_, 0.0), hit = (v0.y + sqrt(v0.y * v0.y + 2.0 * G * high)) / G, after = max(t - hit, 0.0), fly = min(t, hit);
        float jump = 0.24 * (G * hit - v0.y), hop = min(after, 2.0 * jump / G);
        const float Drag = 0.8, Slide = 6.0;
        float gone = (1.0 - exp(-Drag * fly)) / Drag, slid = exp(-Drag * hit) * (1.0 - exp(-Slide * after)) / Slide;
        float3 now = middle + v0 * float3(1.0, 0.0, 1.0) * (gone + slid) + (middle - b.where.xyz - float3(0.0, 0.95 * tall, 0.0)) * (0.05 * saturate(b.time.x / 0.04));
        now.y += (after > 0.0 ? floor_ - middle.y + (middle.y < floor_ ? middle.y - floor_ : 0.0) + jump * hop - 0.5 * G * hop * hop : v0.y * fly - 0.5 * G * fly * fly);
        float angle = (1.2 + 4.2 * luck.w) * (fly + (1.0 - exp(-Slide * after)) / Slide);
        float3 axis = normalize(cross(float3(0.0, 1.0, 0.0), v0) + (luck.xyz - 0.5) * 1.2);
        float4 turn = float4(axis * sin(angle * 0.5), cos(angle * 0.5));
        float left = 1.0 - smoothstep(0.62 + 0.16 * luck.x, 0.86 + 0.16 * luck.x, b.time.x * b.push.w); // тает на полу
        // Между камерой и героиней пусто: закрывать её нельзя.
        float3 look_ = _Hero.xyz - _WorldSpaceCameraPos, seen = now - _WorldSpaceCameraPos;
        float along = dot(seen, look_) / max(dot(look_, look_), 0.01);
        if (along > 0.0 && along < 1.05) left *= smoothstep(0.45, 0.75, length(seen - look_ * along));

        Varyings o;
        o.still = at;
        o.world = now + Turn((at - middle) * left, turn);
        o.clipAt = HdClip(HdFrom(o.world));
        if (left <= 0.0) o.clipAt = float4(0.0, 0.0, -1.0, 0.0);
        o.normal = normal;
        o.uv = float4(v.uv.xy, v.place.w, v.normal.w);
        o.rest = v.rest.xyz;
        o.turn = turn;
        o.more = float4(b.time.y, t, luck.x, b.time.x);
        o.foot = b.where.xyz;
        o.plain = 0.8 * smoothstep(4.5, 11.0, length(now - _WorldSpaceCameraPos));
        return o;
    }

    float4 Frag(Varyings i) : SV_Target0
    {
        float3 V = normalize(_WorldSpaceCameraPos - i.world), white = _FleshShockWhite.rgb, ice = _FleshShockIce.rgb;
        float4 back = float4(-i.turn.xyz, i.turn.w);
        float3 Vin = Turn(V, back), Nin, q = i.still - i.foot, color, N;
        float meat = 0.0;
        if (i.uv.w > 0.5)
        {
            // Скол: здесь грани настоящие. Лёд у края светлый и мутный, глубже мёрзлое мясо.
            Nin = normalize(cross(ddy(i.still), ddx(i.still)) + 0.0000001);
            if (dot(Nin, Vin) < 0.0) Nin = -Nin;
            N = Turn(Nin, i.turn);
            float rag = FleshNoise(q * 26.0).x, up = N.y * 0.5 + 0.5;
            meat = smoothstep(0.30, 0.42, i.uv.z + 0.12 * rag);
            float glint = pow(saturate(dot(N, normalize(V + float3(0.35, 0.95, 0.15)))), 22.0);
            float2 inside = IceInside(q, Nin, Vin);
            float3 pale = ice * (0.07 + 0.26 * up * up) + white * (0.02 + 0.06 * up) + (ice * 0.2 + white * 0.1) * inside.x;
            color = lerp(pale, float3(0.20, 0.008, 0.014) * (0.35 + 0.9 * up) * (0.8 + 0.4 * rag) + white * 0.02 * inside.x, meat);
            color += white * ((0.16 - 0.08 * meat) * glint) + (white * 0.16 + ice * 0.4) * exp(-i.more.w * 16.0); // в миг разлома щели вспыхивают
        }
        else
        {
            Nin = normalize(i.normal);
            N = Turn(Nin, i.turn);
            float3 cloth = SAMPLE_TEXTURE2D(_BaseColorMap, sampler_BaseColorMap, i.uv.xy).rgb;
            float snow = smoothstep(0.62, 0.95, Nin.y + 0.28 * FleshNoise(i.rest * 26.0 + FleshLuck(i.more.x, 71u) * 50.0).x) * 0.75;
            color = IceOver(cloth * (0.22 + 0.45 * saturate(i.rest.y)), N, V, q, Nin, Vin, snow, white, ice);
        }
        float top = N.y * 0.5 + 0.5;
        color = lerp(color, ice * (0.05 + 0.15 * top * top) + white * 0.02 * top, i.plain * (1.0 - meat));
        for (int n = 0; n < (int)_FleshLampCount; n++)
        {
            float far = length(_FleshLamps[n].xyz - i.world), fall = saturate(1.0 - far / _FleshLamps[n].w);
            color += _FleshLampGlows[n].rgb * (0.16 * fall * fall);
        }
        return float4(min(color, 60000.0), 1.0);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-10" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
