// Стык рисунка из EnemyFleshCore.hlsl с URP. Сам рисунок здесь не менять, только откуда берутся его входы.
// Проход говорит FLESH_PASS: 0 цвет, 1 глубина и нормали, 2 глубина, 3 тень, 4 движение, 5 обводка выделенного в редакторе.
// FLESH_ROT ставит только EnemyRot.shader: это труп, который тает в своей крови. Живым врагам эти куски не достаются.
#ifndef MUSOU_ENEMY_FLESH
#define MUSOU_ENEMY_FLESH

#include "Assets/Rendering/Shaders/HdCore.hlsl"
#if FLESH_PASS == 0
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#elif FLESH_PASS == 3
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
float3 _LightDirection, _LightPosition;
#elif FLESH_PASS == 4
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
#endif

#define FLESH_BRANCH UNITY_BRANCH
#include "EnemyFleshCore.hlsl"
#ifdef FLESH_ROT
#include "EnemyRotCore.hlsl"
#if FLESH_PASS == 0
#include "Assets/Rendering/Shaders/HdLighting.hlsl"
#endif
#endif

TEXTURE2D(_BaseColorMap);
SAMPLER(sampler_BaseColorMap);

CBUFFER_START(UnityPerMaterial)
float4 _BaseColor;
float4 _BaseColorMap_ST;
float _Seed;
float4 _Shock; // молния и бомба на этом теле: x ток, с минусом тянет воронка, y жар изнутри, z побелело, w номер рисунка. Ставит GunFx.Paint, у остальных ноль
float4 _Puff;  // бомба пухнет: x сколько догорело 0…1, y мигание, z насколько сильно; w обгорает: 0…1 чернота ползёт по телу, дальше тлеет
float4 _Spell; // x мороз ползёт от ног к голове 0…1, z мятеж расходится от груди 0…1. Ставит GunFx.Paint, у остальных ноль
#ifdef FLESH_ROT
float4 _Rot;      // x насколько растаял 0…1, y 1 — это срез, а не кожа; z насколько погас
float4 _RotBlood; // цвет крови из BloodBook, w глянец
#endif
CBUFFER_END

// Вспышки огня и молний, самые яркие. Свет сцены на врагов не действует, поэтому они приходят сюда сами из GunSystem.ShineCrowd.
#define FLESH_LAMPS 4
float4 _FleshLamps[FLESH_LAMPS]; // xyz где, w как далеко светит
float4 _FleshLampGlows[FLESH_LAMPS];
float _FleshLampCount;
float4 _FleshShockWhite, _FleshShockVolt, _FleshShockVoid, _FleshShockFire, _FleshShockBlast, _FleshShockIce, _FleshShockRiot; // те же цвета, что у огня

float4 _FleshClock; // x время мира, с; y сколько раз в секунду меняется рисунок, 0 плавно

// Личное число врага приходит тремя дорогами: ближние — в материале, дальняя толпа — в общем буфере, отрубленные куски — массивом.
#if defined(UNITY_DOTS_INSTANCING_ENABLED)
UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
    UNITY_DOTS_INSTANCED_PROP(float, _Seed)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
#define FLESH_SEED UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Seed)
#elif defined(UNITY_INSTANCING_ENABLED)
UNITY_INSTANCING_BUFFER_START(FleshPieces)
    UNITY_DEFINE_INSTANCED_PROP(float, _PieceSeed)
#ifdef FLESH_ROT
    UNITY_DEFINE_INSTANCED_PROP(float, _PieceRot)
#endif
UNITY_INSTANCING_BUFFER_END(FleshPieces)
#define FLESH_SEED UNITY_ACCESS_INSTANCED_PROP(FleshPieces, _PieceSeed)
#define FLESH_MELT UNITY_ACCESS_INSTANCED_PROP(FleshPieces, _PieceRot)
#else
#define FLESH_SEED _Seed
#define FLESH_MELT _Rot.x
#endif

// Место на теле в позе покоя запекает EnemyCrowdBaker.Marks в цвет вершины. Рост врага принят за 1. Меняется только вместе с ним.
#define FLESH_TALL 1.75
float3 FleshPlace(float4 mark) { return float3((mark.r - 0.5) / 0.85, (mark.g - 0.05) / 0.9, (mark.b - 0.5) * 0.5); }
// Меш без метки (модель прямо из файла): Unity даёт белый цвет.
bool FleshMarked(float4 mark) { return mark.r < 0.999; }

float FleshNow(float seed)
{
    if (_FleshClock.y <= 0.0) return _FleshClock.x;
    return floor(_FleshClock.x * _FleshClock.y + frac(seed * 91.7)) / _FleshClock.y;
}

struct FleshIn
{
    float4 at : POSITION;
    float3 normal : NORMAL;
    float4 mark : COLOR;
    float2 uv : TEXCOORD0;
#if FLESH_PASS == 4
    float3 before : TEXCOORD4;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct FleshOut
{
    float4 clipAt : SV_POSITION;
#if FLESH_PASS == 0
    float3 world : TEXCOORD0;
    float2 uv : TEXCOORD1;
    float4 mark : TEXCOORD3;
#endif
#if FLESH_PASS == 0 || FLESH_PASS == 1
    float3 normal : TEXCOORD2;
#endif
#if FLESH_PASS == 4
    float4 now : TEXCOORD4;
    float4 past : TEXCOORD5;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

// Насколько нарост поднимает кожу в этой вершине.
float3 FleshBulge(FleshIn i)
{
    FLESH_BRANCH if (!FleshMarked(i.mark)) return 0.0;
    float seed = FLESH_SEED;
#ifdef FLESH_ROT
    FleshCalm = _Rot.z;
#endif
    FleshSkin skin = FleshAt(FleshPlace(i.mark), seed, FleshNow(seed), false);
    float high = skin.height * _FleshAmount.w;
    FLESH_BRANCH if (_Puff.x > 0.0) high += FleshPuffAt(FleshPlace(i.mark), seed, _Puff).height;
    FLESH_BRANCH if (_Spell.x > 0.0) high += FleshIceAt(FleshPlace(i.mark), seed, _Spell.x, saturate(-TransformObjectToWorldNormal(i.normal).y)).height;
    // У среза вес метки ноль: край кожи обязан остаться на крае среза.
    return i.normal * (high * FLESH_TALL * i.mark.a);
}

FleshOut FleshVert(FleshIn i)
{
    FleshOut o = (FleshOut)0;
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_TRANSFER_INSTANCE_ID(i, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
#if FLESH_PASS == 3
    float3 world = TransformObjectToWorld(i.at.xyz);
    #if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 toLight = normalize(_LightPosition - world);
    #else
    float3 toLight = _LightDirection;
    #endif
    o.clipAt = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(i.normal), toLight)));
#else
    float3 bulge = FleshBulge(i), world = TransformObjectToWorld(i.at.xyz + bulge);
    o.clipAt = TransformWorldToHClip(world);
#endif
#if FLESH_PASS == 0
    o.world = world;
    o.uv = i.uv * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
    o.mark = i.mark;
#endif
#if FLESH_PASS == 0 || FLESH_PASS == 1
    o.normal = TransformObjectToWorldNormal(i.normal);
#endif
#if FLESH_PASS == 4
    o.now = mul(_NonJitteredViewProjMatrix, mul(UNITY_MATRIX_M, float4(i.at.xyz + bulge, 1.0)));
    o.past = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, float4((unity_MotionVectorsParams.x == 1 ? i.before : i.at.xyz) + bulge, 1.0)));
#endif
    return o;
}

#if FLESH_PASS == 0
// Жёсткий контровой свет: смотрим по экрану чуть дальше края. Если там намного глубже, это край. Толще всего полоса там, где край
// повёрнут к свету, к тени она сходит на нет. from — откуда светит на экране, поэтому свет всегда сверху и с одного бока.
float FleshEdge(float3 world, float3 normal, float3 V, float depth, float2 from)
{
    float3 along = normal - V * dot(normal, V);
    along /= max(length(along), 0.0001);
    float facing = smoothstep(-0.1, 0.75, dot(float2(dot(along, UNITY_MATRIX_V[0].xyz), dot(along, UNITY_MATRIX_V[1].xyz)), from));
    float pixel = depth * 2.0 / (abs(UNITY_MATRIX_P._m11) * _HdSize.y); // метров в одном пикселе на этой глубине
    float width = max(_FleshRimShape.x * facing, pixel * 1.3);
    float4 there = mul(_HdViewProj, float4(world + along * width, 1.0));
    return step(_FleshRimShape.w, LinearEyeDepth(HdDepthAt(there.xy / there.w * 0.5 + 0.5), _ZBufferParams) - depth) * step(0.02, facing);
}

#ifdef FLESH_ROT
// Кровь, освещённая сценой ровно так же, как лужи на земле и срезы: иначе тело в луже было бы видно до самого конца.
float3 FleshPool(FleshOut i, float3 normal, float3 V)
{
    HdSurface s = (HdSurface)0;
    s.colour = _RotBlood.rgb;
    s.smoothness = _RotBlood.w;
    s.occlusion = s.lobe = s.alpha = 1.0;
    s.normal = s.face = normal;
    HdPlace p;
    p.world = i.world;
    p.pixel = i.clipAt.xy;
    p.uv = GetNormalizedScreenSpaceUV(i.clipAt);
    p.eye = HdFar(i.world);
    p.clear = false;
    HdEye e;
    float3 diffuse, glow;
    HdShade(s, p, V, e, diffuse, glow);
    return (diffuse * e.albedo + glow) * HdExposure();
}
#endif

float4 FleshFrag(FleshOut i) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
#ifdef FLESH_ROT
    FleshCalm = _Rot.z;
#endif
    float3 V = GetWorldSpaceNormalizeViewDir(i.world);
    float3 cloth = SAMPLE_TEXTURE2D(_BaseColorMap, sampler_BaseColorMap, i.uv).rgb * _BaseColor.rgb;
    float seed = FLESH_SEED;
    float3 normal = normalize(i.normal);

    FleshSkin skin = (FleshSkin)0;
    float3 place = float3(0.0, 0.8, 0.0);
    float3 bumped = normal;
    FleshPuff puff = (FleshPuff)0;
    FleshFrost frost = (FleshFrost)0;
    if (FleshMarked(i.mark))
    {
        place = FleshPlace(i.mark);
        skin = FleshAt(place, seed, FleshNow(seed), true);
        FLESH_BRANCH if (_Puff.x > 0.0)
        {
            puff = FleshPuffAt(place, seed, _Puff);
            skin.slope += puff.slope;
        }
        FLESH_BRANCH if (_Spell.x > 0.0)
        {
            frost = FleshIceAt(place, seed, _Spell.x, 0.0);
            skin.slope = skin.slope * (1.0 - 0.75 * frost.on) + frost.slope; // лёд сглаживает всё, что под ним
        }
        // Наклон наростов посчитан в осях позы покоя. В мир он переходит через соседние пиксели, матрицы костей не нужны.
        float3 from0 = HdFrom(i.world);
        float3 px = ddx(from0), py = ddy(from0), sx = ddx(i.mark.rgb), sy = ddy(i.mark.rgb);
        float3 stretch = float3(1.0 / 0.85, 1.0 / 0.9, 0.5) * FLESH_TALL;
        float hx = dot(skin.slope, sx * stretch), hy = dot(skin.slope, sy * stretch);
        float3 a = cross(py, normal), b = cross(normal, px);
        float area = dot(px, a);
        float3 lean = abs(area) * normal - sign(area) * (hx * a + hy * b);
        bumped = normalize(lean + normal * 0.0000000001);
    }

#if defined(_DBUFFER)
    // Следы крови от ударов приходят обычными наклейками. Здесь им дано лечь и на неосвещённый материал.
    float4 stain = LOAD_TEXTURE2D_X(_DBufferTexture0, uint2(i.clipAt.xy));
    skin.stain = float4(stain.rgb, 1.0 - stain.a);
#endif

    float2 from = normalize(_FleshRimShape.yz + 0.0001);
    float2 lean2 = float2(dot(bumped, UNITY_MATRIX_V[0].xyz), dot(bumped, UNITY_MATRIX_V[1].xyz));
    float toRim = dot(lean2 / max(length(lean2), 0.0001), from);
    float3 color = FleshColor(cloth, skin, place, seed, bumped.y, dot(bumped, V), toRim);
#ifdef FLESH_ROT
    float melt = FLESH_MELT, cold = max(_Rot.z, smoothstep(0.0, 0.3, melt)); // мёртвый гаснет: ни контура, ни ярких наростов
    color *= 1.0 - 0.55 * cold * skin.lump;
    float rim = _FleshRim.w * (1.0 - cold);
#else
    float rim = _FleshRim.w;
#endif
    float3 rimColor = _FleshRim.rgb;
    FLESH_BRANCH if (_Spell.z > 0.0)
    {
        float turned;
        color = FleshTurn(color, skin, place, seed, _Spell.z, dot(bumped, V), _FleshShockWhite.rgb, _FleshShockRiot.rgb, turned);
        rimColor = lerp(rimColor, _FleshShockRiot.rgb * 0.9 + 0.1, turned); // свой светится своим цветом и по краю: в толпе видно сразу
    }
    FLESH_BRANCH if (_Spell.x > 0.0) color = FleshIced(color, frost, place, seed, bumped, V, i.world - UNITY_MATRIX_M._m03_m13_m23, _FleshShockWhite.rgb, _FleshShockIce.rgb);
    color = lerp(color, rimColor, FleshEdge(i.world, normal, V, i.clipAt.w, from) * rim);
    UNITY_LOOP for (int n = 0; n < (int)_FleshLampCount; n++)
    {
        float3 to = _FleshLamps[n].xyz - i.world;
        float far = length(to), fall = saturate(1.0 - far / _FleshLamps[n].w);
        color += _FleshLampGlows[n].rgb * (cloth + 0.06) * (fall * fall * saturate(dot(bumped, to / max(far, 0.01)) * 0.75 + 0.25));
    }
    FLESH_BRANCH if (_Puff.w > 0.0) color = FleshChar(color, _Puff.w, place, seed, _Shock.w, dot(bumped, V), _FleshShockWhite.rgb, _FleshShockFire.rgb);
    FLESH_BRANCH if (abs(_Shock.x) + _Shock.y > 0.0) color = FleshShock(color, float4(abs(_Shock.x), _Shock.yzw), puff, place, seed, dot(bumped, V), _FleshShockWhite.rgb, _Shock.x < 0.0 ? _FleshShockVoid.rgb : _FleshShockVolt.rgb, _FleshShockBlast.rgb);
#ifdef FLESH_ROT
    // Последней: кровь проступает поверх всего, и на обгоревшем тоже.
    float wet = max(FleshSoaked(place, bumped, seed, melt), _Rot.y);
    FLESH_BRANCH if (wet > 0.0) color = lerp(color, FleshPool(i, normalize(lerp(normal, float3(0.0, 1.0, 0.0), smoothstep(0.0, 0.6, melt))), V), wet);
#endif
    return float4(min(color, 60000.0), 1.0);
}
#elif FLESH_PASS == 1
// −1 в четвёртом числе: врага сцена не освещает, поэтому тень солнца и затенение в углах для его пикселей не считаются (HdScreen.shader, HdGtao.compute).
// Кровь на тающем трупе освещена, ему нужно и то и другое.
#ifdef FLESH_ROT
#define FLESH_LIT 0.0
#else
#define FLESH_LIT -1.0
#endif
float4 FleshFrag(FleshOut i) : SV_Target0 { return float4(normalize(i.normal), FLESH_LIT); }
#elif FLESH_PASS == 4
float4 FleshFrag(FleshOut i) : SV_Target0 { return float4(CalcNdcMotionVectorFromCsPositions(i.now, i.past), 0.0, 0.0); }
#elif FLESH_PASS == 5
int _ObjectId, _PassValue; // ставит редактор
float4 FleshFrag(FleshOut i) : SV_Target0 { return float4(_ObjectId, _PassValue, 1.0, 1.0); }
#else
float4 FleshFrag(FleshOut i) : SV_Target0 { return 0.0; }
#endif

#endif
