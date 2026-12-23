// Стык рисунка из EnemyFleshCore.hlsl с HDRP. Сам рисунок здесь не менять, только откуда берутся его входы.
#ifndef MUSOU_ENEMY_FLESH
#define MUSOU_ENEMY_FLESH

#define FLESH_BRANCH UNITY_BRANCH
#include "EnemyFleshCore.hlsl"

TEXTURE2D(_BaseColorMap);
SAMPLER(sampler_BaseColorMap);

CBUFFER_START(UnityPerMaterial)
float4 _BaseColor;
float4 _BaseColorMap_ST;
float4 _BaseColorMap_TexelSize;
float _Seed;
UNITY_TEXTURE_STREAMING_DEBUG_VARS;
CBUFFER_END

float4 _FleshClock; // x время мира, с; y сколько раз в секунду меняется рисунок, 0 плавно

int _ObjectId, _PassValue; // ставит редактор, для обводки выделенного

// Личное число врага приходит тремя дорогами: ближние — в материале, дальняя толпа — в общем буфере, отрубленные куски — массивом.
#if defined(UNITY_DOTS_INSTANCING_ENABLED)
UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
    UNITY_DOTS_INSTANCED_PROP(float, _Seed)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
#define FLESH_SEED UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Seed)
#elif defined(UNITY_INSTANCING_ENABLED)
UNITY_INSTANCING_BUFFER_START(FleshPieces)
    UNITY_DEFINE_INSTANCED_PROP(float, _PieceSeed)
UNITY_INSTANCING_BUFFER_END(FleshPieces)
#define FLESH_SEED UNITY_ACCESS_INSTANCED_PROP(FleshPieces, _PieceSeed)
#else
#define FLESH_SEED _Seed
#endif

// Место на теле в позе покоя запекает EnemyFleshMarks.cs в цвет вершины. Рост врага принят за 1. Меняется только вместе с ним.
#define FLESH_TALL 1.75
float3 FleshPlace(float4 mark) { return float3((mark.r - 0.5) / 0.85, (mark.g - 0.05) / 0.9, (mark.b - 0.5) * 0.5); }
// Меш без метки (модель прямо из файла): Unity даёт белый цвет.
bool FleshMarked(float4 mark) { return mark.r < 0.999; }

float FleshNow(float seed)
{
    if (_FleshClock.y <= 0.0) return _FleshClock.x;
    return floor(_FleshClock.x * _FleshClock.y + frac(seed * 91.7)) / _FleshClock.y;
}

#if defined(FLESH_BULGE)
#define HAVE_MESH_MODIFICATION
AttributesMesh ApplyMeshModification(AttributesMesh input, float3 timeParameters)
{
    FLESH_BRANCH if (FleshMarked(input.color))
    {
        float seed = FLESH_SEED;
        FleshSkin skin = FleshAt(FleshPlace(input.color), seed, FleshNow(seed), false);
        // У среза вес метки ноль: край кожи обязан остаться на крае среза.
        input.positionOS += input.normalOS * (skin.height * FLESH_TALL * _FleshAmount.w * input.color.a);
    }
    return input;
}
#endif

#if SHADERPASS == SHADERPASS_FORWARD_UNLIT
// Жёсткий контровой свет: смотрим по экрану чуть дальше края. Если там намного глубже, это край. Толще всего полоса там, где край
// повёрнут к свету, к тени она сходит на нет. from — откуда светит на экране, поэтому свет всегда сверху и с одного бока.
float FleshEdge(float3 positionRWS, float3 normalWS, float3 V, float depth, float2 from)
{
    float3 along = normalWS - V * dot(normalWS, V);
    along /= max(length(along), 0.0001);
    float facing = smoothstep(-0.1, 0.75, dot(float2(dot(along, UNITY_MATRIX_V[0].xyz), dot(along, UNITY_MATRIX_V[1].xyz)), from));
    float pixel = depth * 2.0 / (abs(UNITY_MATRIX_P._m11) * _ScreenSize.y); // метров в одном пикселе на этой глубине
    float width = max(_FleshRimShape.x * facing, pixel * 1.3);
    float2 there = ComputeNormalizedDeviceCoordinates(positionRWS + along * width, UNITY_MATRIX_VP);
    uint2 spot = uint2(clamp(there * _ScreenSize.xy, 0.0, _ScreenSize.xy - 1.0));
    return step(_FleshRimShape.w, LinearEyeDepth(LoadCameraDepth(spot), _ZBufferParams) - depth) * step(0.02, facing);
}
#endif

void GetSurfaceAndBuiltinData(FragInputs input, float3 V, inout PositionInputs posInput, out SurfaceData surfaceData, out BuiltinData builtinData)
{
    ZERO_INITIALIZE(SurfaceData, surfaceData);
    ZERO_BUILTIN_INITIALIZE(builtinData);
    builtinData.opacity = 1.0;

#if SHADERPASS == SHADERPASS_FORWARD_UNLIT
    float2 uv = TRANSFORM_TEX(input.texCoord0.xy, _BaseColorMap);
    float3 cloth = SAMPLE_TEXTURE2D(_BaseColorMap, sampler_BaseColorMap, uv).rgb * _BaseColor.rgb;
    float seed = FLESH_SEED;
    float3 normal = normalize(input.tangentToWorld[2]);

    FleshSkin skin = (FleshSkin)0;
    float3 place = float3(0.0, 0.8, 0.0);
    float3 bumped = normal;
    if (FleshMarked(input.color))
    {
        place = FleshPlace(input.color);
        skin = FleshAt(place, seed, FleshNow(seed), true);
        // Наклон наростов посчитан в осях позы покоя. В мир он переходит через соседние пиксели, матрицы костей не нужны.
        float3 px = ddx(input.positionRWS), py = ddy(input.positionRWS), sx = ddx(input.color.rgb), sy = ddy(input.color.rgb);
        float3 stretch = float3(1.0 / 0.85, 1.0 / 0.9, 0.5) * FLESH_TALL;
        float hx = dot(skin.slope, sx * stretch), hy = dot(skin.slope, sy * stretch);
        float3 a = cross(py, normal), b = cross(normal, px);
        float area = dot(px, a);
        float3 lean = abs(area) * normal - sign(area) * (hx * a + hy * b);
        bumped = normalize(lean + normal * 0.0000000001);
    }

#if defined(DECALS_3RT) || defined(DECALS_4RT)
    // Следы крови от ударов приходят обычными наклейками HDRP. Здесь им дано лечь и на неосвещённый материал.
    float4 stain = LOAD_TEXTURE2D_X(_DBufferTexture0, posInput.positionSS);
    skin.stain = float4(stain.rgb, 1.0 - stain.a);
#endif

    float2 from = normalize(_FleshRimShape.yz + 0.0001);
    float2 lean2 = float2(dot(bumped, UNITY_MATRIX_V[0].xyz), dot(bumped, UNITY_MATRIX_V[1].xyz));
    float toRim = dot(lean2 / max(length(lean2), 0.0001), from);
    float3 color = FleshColor(cloth, skin, place, seed, bumped.y, dot(bumped, V), toRim);
    color = lerp(color, _FleshRim.rgb, FleshEdge(input.positionRWS, normal, V, posInput.linearDepth, from) * _FleshRim.w);
    surfaceData.color = color;
    surfaceData.normalWS = bumped;
#endif

#if defined(DEBUG_DISPLAY)
    builtinData.renderingLayers = GetMeshRenderingLayerMask();
    ApplyDebugToBuiltinData(builtinData);
#endif
}
#endif
