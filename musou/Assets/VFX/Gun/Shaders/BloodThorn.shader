// Шип из крови: его вытягивает прямо из лужи, он застывает, а потом снова становится жидким и осыпается каплями.
// Меша нет: форма считается здесь по номеру вершины, одна и та же функция даёт и объём, и наклон поверхности, поэтому свет всегда совпадает с формой.
// Какие шипы стоят сейчас и насколько выросли, каждый кадр присылает BloodThorns.cs.
Shader "Musou/Blood Thorn"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #include "Assets/Rendering/Shaders/HdCore.hlsl"
    #include "Assets/Characters/Enemy/Flesh/EnemyFleshCore.hlsl"

    struct Thorn // порядок полей тот же в BloodThorns.cs
    {
        float4 foot; // xyz откуда растёт, w радиус у корня, м
        float4 way;  // xyz куда, w длина, м
        float4 bend; // xyz куда гнётся, w пол
        float4 time; // x насколько вырос, y насколько растаял, z жар, w личное число: у побега со знаком минус, он растёт из шипа, а не из лужи
    };
    StructuredBuffer<Thorn> _Thorns;
    float _First, _Sides, _Rings, _Clock;
    float4 _Hero, _Blood, _Hot;

    #define FLESH_LAMPS 4
    float4 _FleshLamps[FLESH_LAMPS], _FleshLampGlows[FLESH_LAMPS];
    float _FleshLampCount;
    float4 _FleshShockWhite;

    struct Varyings
    {
        float4 clipAt : SV_POSITION;
        float3 world : TEXCOORD0;
        float3 normal : TEXCOORD1;
        float4 more : TEXCOORD2; // x толщина здесь, м, y высота от корня, м, z жар, w личное число
        float2 up : TEXCOORD3;   // x доля длины, y лежит ли корень в луже
    };

    // Точка поверхности: s доля длины, a угол вокруг.
    float3 Surface(Thorn t, float3 side, float3 fore, float s, float a, out float thick)
    {
        float seed = abs(t.time.w) * 40.0, grown = t.time.x, melt = saturate(t.time.y * 1.8 - (1.0 - s) * 0.8); // тает с острия
        float h = s * t.way.w * grown, wide = t.foot.w * lerp(0.55, 1.0, saturate(grown));
        thick = wide * pow(max(1.0 - s, 0.0), 0.82);
        // Жилы вдоль шипа закручены, как у вытянутой струи, и чуть припухают.
        float twist = a + s * (2.6 + frac(seed) * 2.0) + seed;
        thick *= 1.0 + saturate(h * 5.0) * (0.17 * sin(twist * 3.0) + 0.06 * sin(twist * 5.0 - s * 6.0)) + 0.10 * sin(h * 13.0 + seed) * saturate(1.0 - s);
        if (t.time.w > 0.0) thick += wide * 0.95 * exp(-h / 0.045) * (1.0 + 0.40 * sin(a * 2.0 + seed * 3.0) + 0.16 * sin(a * 5.0 + seed)); // лужу тянет следом
        // Тает: перетяжки рвут шип на капли.
        thick *= saturate(1.0 - melt * 1.3 + 0.75 * melt * sin(h * 15.0 + seed * 2.0));
        float3 at = t.foot.xyz + t.way.xyz * h + t.bend.xyz * (h * s);
        at.y = max(at.y - 1.5 * melt * melt, min(at.y, t.bend.w + thick * 0.5));
        return at + (side * cos(a) + fore * sin(a)) * thick;
    }

    Varyings Vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
    {
        Thorn t = _Thorns[id + (uint)(_First + 0.5)];
        uint corner = vid % 6u, cell = vid / 6u, sides = (uint)(_Sides + 0.5), ring = cell / sides, turn = cell % sides;
        ring += (corner == 1u || corner == 2u || corner == 4u) ? 1u : 0u;
        turn += (corner == 2u || corner == 4u || corner == 5u) ? 1u : 0u;
        float s = pow(ring / _Rings, 1.35), a = turn * (6.2831853 / sides); // у корня колец больше: там изгиб
        float3 side = normalize(cross(t.way.xyz, float3(0.31, 0.12, 0.94))), fore = cross(side, t.way.xyz);

        // Между камерой и героиней пусто: закрывать её нельзя. Перед самой камерой тоже.
        float3 look_ = _Hero.xyz - _WorldSpaceCameraPos, seen = t.foot.xyz + t.way.xyz * (t.way.w * 0.5) - _WorldSpaceCameraPos;
        float along = dot(seen, look_) / max(dot(look_, look_), 0.01), clear_ = smoothstep(1.2, 2.6, length(seen));
        if (along > 0.0 && along < 1.05) clear_ *= smoothstep(0.5, 0.95, length(seen - look_ * along));
        t.foot.w *= clear_;
        t.time.x *= clear_;

        float thick, skip;
        float3 at = Surface(t, side, fore, s, a, thick), low = Surface(t, side, fore, min(s, 0.97) - 0.02, a, skip), high = Surface(t, side, fore, min(s, 0.97) + 0.02, a, skip);
        float3 left = Surface(t, side, fore, min(s, 0.985), a - 0.13, skip), right = Surface(t, side, fore, min(s, 0.985), a + 0.13, skip);
        float3 normal = cross(high - low, right - left), out_ = side * cos(a) + fore * sin(a);
        normal = dot(normal, normal) > 1e-14 ? normalize(normal) : out_;
        if (dot(normal, out_) < 0.0) normal = -normal;

        Varyings o;
        o.world = at;
        o.normal = normal;
        o.clipAt = HdClip(HdFrom(at));
        if (t.time.x < 0.02) o.clipAt = float4(0.0, 0.0, -1.0, 0.0);
        o.more = float4(thick, s * t.way.w * t.time.x, t.time.z, abs(t.time.w));
        o.up = float2(s, t.time.w > 0.0 ? 1.0 : 0.0);
        return o;
    }

    float4 Frag(Varyings i) : SV_Target0
    {
        float3 V = normalize(_WorldSpaceCameraPos - i.world), N = normalize(i.normal), white = _FleshShockWhite.rgb;
        // Мелкая рябь тянется вверх вместе с кровью.
        float4 wave = FleshNoise(float3(N.xz * 2.2 + i.more.w * 30.0, i.more.y * 5.0 - _Clock * 3.0));
        N = normalize(N + float3(wave.y, 0.0, wave.z) * 0.035);
        float facing = saturate(dot(N, V)), up = N.y * 0.5 + 0.5;
        // Глубина: чем больше крови на пути взгляда, тем чернее. Края и острие просвечивают красным.
        float clear_ = exp(-i.more.x * facing * 34.0) * (0.75 + 0.25 * wave.x);
        float3 color = _Blood.rgb * (0.02 + 0.8 * clear_ * (0.45 + 0.55 * up) + 0.07 * up * up);
        // Внутри на разной глубине закручены светлые струи: взгляд идёт сквозь толщу и проходит их по очереди.
        float3 into = refract(-V, N, 0.72);
        float strands = 0.0;
        for (int k = 1; k <= 3; k++)
        {
            float3 p = N + into * (0.42 * k);
            float swirl = i.more.y * 2.2 + i.more.w * 40.0, c = cos(swirl), z = sin(swirl);
            float n = FleshNoise(float3(p.x * c - p.z * z, i.more.y * 1.1 - _Clock * 0.7, p.x * z + p.z * c) * 1.7 + i.more.w * 17.0 + k * 3.1).x;
            float line_ = saturate(1.0 - abs(n) * 3.2);
            strands += line_ * line_ * exp(-0.75 * k);
        }
        color += _Blood.rgb * (0.30 * strands * saturate(i.more.y * 4.0));
        // Мокрая: небо скользит по краю, узкий блик сверху.
        float edge = 1.0 - facing;
        color += white * (0.035 * edge * edge * edge * up);
        float shine = saturate(dot(N, normalize(V + float3(0.35, 0.95, 0.15))));
        color += white * (0.34 * pow(shine, 90.0) + 0.02 * pow(shine, 12.0));
        float side = saturate(dot(N, normalize(V + UNITY_MATRIX_V[0].xyz * 0.95 + float3(0.0, 0.25, 0.0))));
        color += white * (0.10 * pow(side, 60.0) * saturate(0.6 + 0.8 * wave.x)); // длинный мокрый блик вдоль шипа
        // Удар: жар идёт изнутри от корня к острию и гаснет.
        color += _Hot.rgb * (i.more.z * (0.02 + 0.5 * clear_ + 0.6 * strands));
        for (int n = 0; n < (int)_FleshLampCount; n++)
        {
            float far = length(_FleshLamps[n].xyz - i.world), fall = saturate(1.0 - far / _FleshLamps[n].w);
            color += _FleshLampGlows[n].rgb * (float3(0.16, 0.05, 0.05) * fall * fall);
        }
        // Корень того же цвета, что лужа, из которой вышел.
        color = lerp(color, _Blood.rgb * 0.16, i.up.y * exp(-i.more.y * 22.0) * 0.8);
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
