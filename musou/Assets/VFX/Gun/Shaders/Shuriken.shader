// Сюрикен: стальная звезда о четырёх лучах с отверстием, и белый след за ней. Цвета намеренно нейтральные: эффект общий для всех персонажей.
// Меша нет: форма считается по номеру вершины. У луча ребро посередине и две грани, поэтому на вращении он переливается, как металл.
// След — лента по точкам, где сюрикен был. Что где летит, каждый кадр присылает Shurikens.cs.
Shader "Musou/Shuriken"
{
    Properties
    {
        [HideInInspector] _Trail("След", Float) = 0
        [HideInInspector] _Src("", Float) = 1
        [HideInInspector] _Dst("", Float) = 0
        [HideInInspector] _Deep("", Float) = 1
    }

    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Assets/Rendering/Shaders/HdCore.hlsl"

    struct Star // порядок полей тот же в Shurikens.cs
    {
        float4 at;   // xyz середина, w радиус, м
        float4 axis; // xyz ось, w угол, радианы
    };
    StructuredBuffer<Star> _Stars;
    StructuredBuffer<float4> _Path; // по POINTS точек на след, от сюрикена к хвосту: xyz место, w ширина, м
    float _Trail;
    float4 _Hero, _Steel, _White;

    #define POINTS 16u
    #define BLADES 4u
    #define ALONG 4u
    #define AROUND 24u

    struct Varyings
    {
        float4 clipAt : SV_POSITION;
        float3 world : TEXCOORD0;
        float3 normal : TEXCOORD1;
        float4 more : TEXCOORD2; // у звезды x близость к кромке; у следа x поперёк −1…1, y доля к хвосту, z непрозрачность
    };

    // Толпа плотная: соседи ближе этого звезду и след не закрывают. Героиня закрывает.
    float4 Before(float3 world)
    {
        float4 clip_ = HdClip(HdFrom(world)), near = HdClip(HdFrom(world + normalize(_WorldSpaceCameraPos - world) * 0.8));
        clip_.z = near.z / near.w * clip_.w;
        return clip_;
    }

    // Между камерой и героиней пусто: закрывать её нельзя. У самой камеры тоже.
    float Clear(float3 at)
    {
        float3 look_ = _Hero.xyz - _WorldSpaceCameraPos, seen = at - _WorldSpaceCameraPos;
        float open = smoothstep(1.4, 2.6, length(seen)), along = dot(seen, look_) / max(dot(look_, look_), 0.01);
        if (along > 0.0 && along < 1.0) open *= smoothstep(0.45, 0.95, length(seen - look_ * along));
        return open;
    }

    // t 0 у ступицы, 1 остриё; v −1…1 поперёк луча. Луч чуть загнут по ходу вращения.
    float3 Ray(float t, float v, float k, float side)
    {
        float a = k * 1.5707963 - 0.30 * t + 0.10, r = 0.30 + 0.70 * t, half_ = 0.30 * (1.0 - t) * (1.0 - 0.9 * t * (1.0 - t));
        float2 d = float2(cos(a), sin(a));
        return float3(d * r + float2(-d.y, d.x) * (half_ * v), side * 0.13 * (1.0 - abs(v)) * (1.0 - 0.9 * t));
    }

    float3 Hub(float a, uint q, float side)
    {
        float r = q == 0u ? 0.11 : q == 1u ? 0.19 : 0.35, h = q == 0u ? 0.0 : q == 1u ? 0.13 : 0.05;
        return float3(cos(a) * r, sin(a) * r, side * h);
    }

    Varyings StarVert(uint vid, uint id)
    {
        Star star = _Stars[id];
        uint corner = vid % 6u, quad = vid / 6u, rays = BLADES * 2u * ALONG, each_ = rays + AROUND * 2u;
        float side = quad < each_ ? 1.0 : -1.0;
        quad %= each_;
        uint u = (corner == 1u || corner == 2u || corner == 4u) ? 1u : 0u, w = (corner == 2u || corner == 4u || corner == 5u) ? 1u : 0u;
        float3 p, du, dw;
        float edge;
        if (quad < rays)
        {
            float k = quad / (2u * ALONG), v0 = (quad / ALONG) % 2u == 0u ? -1.0 : 0.0;
            float t = (quad % ALONG + u) / (float)ALONG, v = v0 + w, m = min(t, 0.9);
            p = Ray(t, v, k, side);
            du = Ray(m + 0.05, v0 + 0.5, k, side) - Ray(m - 0.05, v0 + 0.5, k, side);
            dw = Ray(m, v0 + 1.0, k, side) - Ray(m, v0, k, side);
            edge = abs(v);
        }
        else
        {
            quad -= rays;
            uint q = quad / AROUND;
            float step_ = 6.2831853 / AROUND, a = (quad % AROUND + u) * step_;
            p = Hub(a, q + w, side);
            du = Hub(a + 0.1, q + 1u, side) - Hub(a - 0.1, q + 1u, side);
            dw = Hub(a, q + 1u, side) - Hub(a, q, side);
            edge = 0.0;
        }
        float3 n = cross(du, dw);
        n = dot(n, n) > 1e-14 ? normalize(n) : float3(0.0, 0.0, 1.0);

        float3 z = star.axis.xyz, x0 = normalize(cross(float3(0.02, 1.0, 0.01), z)), y0 = cross(z, x0);
        float c = cos(star.axis.w), s = sin(star.axis.w), open = Clear(star.at.xyz);
        float3 x = x0 * c + y0 * s, y = y0 * c - x0 * s;

        Varyings o;
        o.world = star.at.xyz + (x * p.x + y * p.y + z * p.z) * (star.at.w * open);
        o.normal = x * n.x + y * n.y + z * n.z;
        o.clipAt = open > 0.02 ? Before(o.world) : float4(0.0, 0.0, -1.0, 0.0);
        o.more = float4(edge, 0.0, 0.0, 0.0);
        return o;
    }

    Varyings TrailVert(uint vid, uint id)
    {
        uint corner = vid % 6u, i = vid / 6u + ((corner == 1u || corner == 2u || corner == 4u) ? 1u : 0u), first = id * POINTS;
        float v = (corner == 2u || corner == 4u || corner == 5u) ? 1.0 : -1.0, t = i / (float)(POINTS - 1u);
        float4 here = _Path[first + i], before = _Path[first + max(i, 1u) - 1u], after_ = _Path[first + min(i + 1u, POINTS - 1u)];
        float3 way = before.xyz - after_.xyz, side = cross(way, _WorldSpaceCameraPos - here.xyz);
        side = dot(side, side) > 1e-10 ? normalize(side) : float3(0.0, 0.0, 0.0);

        // Где след гаснет перед героиней или у камеры, он ещё и сужается: иначе обрывался бы прямоугольником.
        float open = Clear(here.xyz), near = smoothstep(0.8, 4.2, length(here.xyz - _WorldSpaceCameraPos));

        Varyings o;
        o.world = here.xyz + side * (v * 0.5 * here.w * pow(1.0 - t, 0.85) * open * near);
        o.normal = float3(0.0, 1.0, 0.0);
        o.clipAt = Before(o.world);
        o.more = float4(v, t, open, 0.0);
        return o;
    }

    Varyings Vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
    {
        if (_Trail > 0.5) return TrailVert(vid, id);
        return StarVert(vid, id);
    }

    float4 Frag(Varyings i) : SV_Target0
    {
        if (_Trail > 0.5)
        {
            // Чистый белый клин: край ровный, к хвосту сходит на нет.
            float soft = saturate((1.0 - abs(i.more.x)) / max(fwidth(i.more.x), 0.0001));
            float cover = soft * i.more.z * pow(saturate(1.0 - i.more.y), 0.45);
            return float4(_White.rgb * 0.52, saturate(cover));
        }
        float3 V = normalize(_WorldSpaceCameraPos - i.world), N = normalize(i.normal);
        if (dot(N, V) < 0.0) N = -N;
        // Полированная сталь: отражает светлый верх и тёмный низ, грани сильно разного тона, на обороте луч вспыхивает.
        float3 R = reflect(-V, N), right = UNITY_MATRIX_V[0].xyz;
        float sky = smoothstep(-0.25, 0.65, R.y), across = smoothstep(-0.5, 0.6, -dot(R, right));
        float flash = smoothstep(0.80, 0.98, dot(N, normalize(V * 0.80 + float3(0.0, 0.55, 0.0) - right * 0.25)));
        float shine = 0.05 + 0.32 * sky * sky * (0.35 + 0.65 * across) + 0.5 * flash;
        return float4(_White.rgb * _Steel.rgb * shine + _White.rgb * (0.6 * smoothstep(0.80, 1.0, i.more.x)), 1.0);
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
            Blend [_Src] [_Dst]
            ZWrite [_Deep]
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
