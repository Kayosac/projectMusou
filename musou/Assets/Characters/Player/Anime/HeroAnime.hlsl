// Connects the drawing from HeroAnimeCore.hlsl to URP. Do not change the drawing here, only where its inputs come from.
// ANIME_PASS tells which pass it is: 0 color, 1 depth and normals, 2 depth, 3 shadow, 4 motion, 5 editor selection, 6 dark outline, 7 light outer stroke.
#ifndef MUSOU_HERO_ANIME
#define MUSOU_HERO_ANIME

#include "Assets/Rendering/Shaders/HdCore.hlsl"
#if ANIME_PASS == 0
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
TEXTURE2D_X_FLOAT(_CameraNormalsTexture);
#elif ANIME_PASS == 3
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
float3 _LightDirection, _LightPosition;
#elif ANIME_PASS == 4
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"
#endif
#include "HeroAnimeCore.hlsl"
#include "Assets/VFX/Fade/Shaders/HeroMelt.hlsl"
#include "Assets/VFX/Fade/Shaders/HeroShade.hlsl"

// Blackening and dissolve on lost materiality, values are set by PlayerFade. Rendering Layer Mask bits are the same as in HdLitPass.hlsl.
float4 _HeroInk, _HeroEdge;
#define HERO_STAYS 0x8000u
#define HERO_TOOL 0x4000u

float4 _AnimeLine;   // dark outline: x width, m; y minimum width, pixels at 1080p; z how much thicker on the shadow side; w how much of the outlined color it takes
float4 _AnimeInk;    // its color
float4 _AnimeFringe; // light stroke outside the outline, w width, pixels at 1080p
float4 _AnimeEdge;   // rim light: x width, m; yz direction on screen; w how far behind the background must be, m
float4 _AnimeFall;   // cast shadows of bangs and clothes: x length, m; y strength; z how visible the blood on the character is

TEXTURE2D(_BaseColorMap); SAMPLER(sampler_BaseColorMap);
TEXTURE2D(_MaskMap);      SAMPLER(sampler_MaskMap);
TEXTURE2D(_NormalMap);    SAMPLER(sampler_NormalMap);
TEXTURE2D_FLOAT(_FormMap); // model form baked by HeroAnimeBaker: three texels per vertex

CBUFFER_START(UnityPerMaterial)
float4 _BaseColor, _BaseColorMap_ST, _FormInfo; // _FormInfo: x baked vertex count, 0 when not baked; y 1 in object axes (props), 0 in tangent axes (skinned)
float _Metallic, _Smoothness, _SmoothnessRemapMin, _SmoothnessRemapMax, _MetallicRemapMin, _MetallicRemapMax, _AORemapMin, _AORemapMax;
float _NormalScale, _AlphaCutoff, _RoughShift, _Kind, _LineShare, _RimShare;
CBUFFER_END

#define FORM_WIDE 512u

struct AnimeIn
{
    float4 at : POSITION;
    float3 normal : NORMAL;
    float4 tangent : TANGENT;
    float2 uv : TEXCOORD0;
#if ANIME_PASS == 4
    float3 before : TEXCOORD4;
#endif
    uint id : SV_VertexID;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct AnimeOut
{
    float4 clipAt : SV_POSITION;
    float3 world : TEXCOORD0;
    float2 uv : TEXCOORD1;
#if ANIME_PASS == 0 || ANIME_PASS == 1
    float4 normal : TEXCOORD2;  // w surface type: 0 body, 1 face, 2 hair, 3 prop
    float4 tangent : TEXCOORD3;
#endif
#if ANIME_PASS == 0
    float4 calm : TEXCOORD4;    // w position by height
    float3 crown : TEXCOORD5;
#endif
#if ANIME_PASS == 4
    float4 now : TEXCOORD4;
    float4 past : TEXCOORD5;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

struct AnimeForm
{
    float3 soft, calm, crown;
    float line0, tall, kind;
};

// The form is stored in vertex axes (tangent, bitangent, normal), so it turns with the bones by itself.
AnimeForm FormOf(AnimeIn i, float3 N, float4 T)
{
    AnimeForm f;
    f.soft = f.calm = N;
    f.crown = float3(0.0, 1.0, 0.0);
    f.line0 = 1.0;
    f.tall = 0.6;
    f.kind = _Kind;
    if (_FormInfo.x > 0.5 && i.id < (uint)_FormInfo.x)
    {
        uint cell = i.id * 3u;
        float4 a = LOAD_TEXTURE2D_LOD(_FormMap, uint2(cell % FORM_WIDE, cell / FORM_WIDE), 0); cell++;
        float4 b = LOAD_TEXTURE2D_LOD(_FormMap, uint2(cell % FORM_WIDE, cell / FORM_WIDE), 0); cell++;
        float4 c = LOAD_TEXTURE2D_LOD(_FormMap, uint2(cell % FORM_WIDE, cell / FORM_WIDE), 0);
        if (_FormInfo.y > 0.5)
        {
            f.soft = TransformObjectToWorldDir(a.xyz);
            f.calm = TransformObjectToWorldDir(b.xyz);
        }
        else
        {
            float3 S = cross(N, T.xyz) * T.w;
            f.soft = SafeNormalize(a.x * T.xyz + a.y * S + a.z * N);
            f.calm = SafeNormalize(b.x * T.xyz + b.y * S + b.z * N);
            f.crown = SafeNormalize(c.x * T.xyz + c.y * S + c.z * N);
        }
        f.line0 = a.w;
        f.tall = b.w;
        f.kind = c.w;
    }
    return f;
}

float3 AnimeBack()
{
    float3 back = float3(UNITY_MATRIX_V[2].x, 0.0, UNITY_MATRIX_V[2].z);
    return normalize(back + UNITY_MATRIX_V[1].xyz * 0.0001);
}

// Outline width at this vertex, m. Measured in meters up close and in pixels far away. Thicker on the shadow side, like pen pressure.
float LineAt(AnimeForm f, float eye)
{
    float pixel = eye * 2.0 / (abs(UNITY_MATRIX_P._m11) * 1080.0);
    float press = lerp(1.0 + _AnimeLine.z, 1.0 - _AnimeLine.z, dot(f.soft, AnimeKey(UNITY_MATRIX_V[0].xyz, float3(0.0, 1.0, 0.0), AnimeBack())) * 0.5 + 0.5);
    return min(max(_AnimeLine.x, _AnimeLine.y * pixel), 0.012) * press * f.line0 * _LineShare;
}

float FringeAt(AnimeForm f, float eye)
{
    float pixel = eye * 2.0 / (abs(UNITY_MATRIX_P._m11) * 1080.0);
    return min(_AnimeFringe.w * pixel, 0.02) * f.line0;
}

AnimeOut AnimeVert(AnimeIn i)
{
    AnimeOut o = (AnimeOut)0;
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_TRANSFER_INSTANCE_ID(i, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.world = TransformObjectToWorld(i.at.xyz);
    o.uv = i.uv * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
    float3 N = TransformObjectToWorldNormal(i.normal);
    float4 T = float4(TransformObjectToWorldDir(i.tangent.xyz), i.tangent.w * GetOddNegativeScale());
#if ANIME_PASS == 3
    #if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 toLight = normalize(_LightPosition - o.world);
    #else
    float3 toLight = _LightDirection;
    #endif
    o.clipAt = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.world, N, toLight)));
#else
    o.clipAt = TransformWorldToHClip(o.world);
#endif
#if ANIME_PASS == 0 || ANIME_PASS == 1
    AnimeForm f = FormOf(i, N, T);
    o.normal = float4(N, f.kind);
    o.tangent = T;
#endif
#if ANIME_PASS == 0
    o.calm = float4(f.calm, f.tall);
    o.crown = f.crown;
#endif
#if ANIME_PASS == 6 || ANIME_PASS == 7
    AnimeForm f = FormOf(i, N, T);
    float grow = LineAt(f, o.clipAt.w);
    #if ANIME_PASS == 7
    grow += FringeAt(f, o.clipAt.w);
    #endif
    float3 swollen = o.world + f.soft * grow;
    o.clipAt = TransformWorldToHClip(swollen);
    #if ANIME_PASS == 7
    // The outer stroke only shows over the background. The stencil protects the character, this protects the dark outline: the stroke sits slightly behind it.
    float4 deeper = TransformWorldToHClip(swollen - GetWorldSpaceNormalizeViewDir(swollen) * 0.02);
    o.clipAt.z = deeper.z / deeper.w * o.clipAt.w;
    #endif
#endif
#if ANIME_PASS == 4
    // Motion is written under the outline too: otherwise temporal anti-aliasing would smear it like the background.
    AnimeForm f = FormOf(i, N, T);
    float3 extra = f.soft * (LineAt(f, o.clipAt.w) + FringeAt(f, o.clipAt.w));
    o.clipAt = TransformWorldToHClip(o.world + extra);
    o.now = mul(_NonJitteredViewProjMatrix, float4(mul(UNITY_MATRIX_M, float4(i.at.xyz, 1.0)).xyz + extra, 1.0));
    o.past = mul(_PrevViewProjMatrix, float4(mul(UNITY_PREV_MATRIX_M, float4(unity_MotionVectorsParams.x == 1 ? i.before : i.at.xyz, 1.0)).xyz + extra, 1.0));
#endif
    return o;
}

// Whatever has to vanish does so in every pass alike. Returns the glow of the dissolve edge.
float AnimeGone(AnimeOut i)
{
#if defined(_ALPHATEST_ON)
    clip(SAMPLE_TEXTURE2D(_BaseColorMap, sampler_BaseColorMap, i.uv).a * _BaseColor.a - _AlphaCutoff);
#endif
    if ((asuint(unity_RenderingLayer.x) & HERO_STAYS) == 0u) return HeroMelt(i.world);
    return 0.0;
}

// metallic, openness, smoothness
float3 AnimeMask(float2 uv)
{
    float3 m = float3(_Metallic, 1.0, _Smoothness);
#if defined(_MASKMAP)
    float4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
    m = float3(lerp(_MetallicRemapMin, _MetallicRemapMax, mask.r), lerp(_AORemapMin, _AORemapMax, mask.g), lerp(_SmoothnessRemapMin, _SmoothnessRemapMax, mask.a));
#endif
    m.z = saturate(m.z - _RoughShift);
    return m;
}

#if ANIME_PASS == 0 || ANIME_PASS == 1
float3 AnimeBump(AnimeOut i, float3 N)
{
#if defined(_NORMALMAP)
    float3 bump = UnpackNormalMapRGorAG(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uv), _NormalScale);
    return SafeNormalize(bump.x * i.tangent.xyz + bump.y * (cross(N, i.tangent.xyz) * i.tangent.w) + bump.z * N);
#else
    return N;
#endif
}
#endif

#if ANIME_PASS == 0
// What the frame shows where this world point is seen: x distance, y 0 for the face of the character, above zero for everything else.
float2 AnimeSeen(float3 world)
{
    float4 there = mul(_HdViewProj, float4(world, 1.0));
    uint2 pixel = uint2(saturate(there.xy / there.w * 0.5 + 0.5) * (_CameraDepthTexture_TexelSize.zw - 0.001));
    return float2(LinearEyeDepth(LoadSceneDepth(pixel), _ZBufferParams), LOAD_TEXTURE2D_X(_CameraNormalsTexture, pixel).a);
}

float4 AnimeFrag(AnimeOut i, bool front : SV_IsFrontFace) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float melt = AnimeGone(i);
    float3 V = GetWorldSpaceNormalizeViewDir(i.world), right = UNITY_MATRIX_V[0].xyz, above = UNITY_MATRIX_V[1].xyz, up = float3(0.0, 1.0, 0.0), back = AnimeBack();
    float3 N = normalize(i.normal.xyz);
    if (!front) N = -N;

    AnimeSkin s;
    s.colour = SAMPLE_TEXTURE2D(_BaseColorMap, sampler_BaseColorMap, i.uv).rgb * _BaseColor.rgb;
    float3 mask = AnimeMask(i.uv);
    s.metal = mask.x;
    s.open = mask.y;
    s.smoothness = mask.z;
    s.normal = AnimeBump(i, N);
    s.calm = normalize(i.calm.xyz);
    s.crown = normalize(i.crown);
    s.tall = i.calm.w;
    s.face = step(abs(i.normal.w - 1.0), 0.5);
    s.hair = step(abs(i.normal.w - 2.0), 0.5);

#if defined(_DBUFFER)
    // Blood from hits comes as regular decals and becomes part of the drawing: flat, no highlight, lit and shaded like the character.
    float4 stain = LOAD_TEXTURE2D_X(_DBufferTexture0, uint2(i.clipAt.xy));
    float wet = (1.0 - stain.a) * _AnimeFall.z;
    s.colour = lerp(s.colour, stain.rgb / max(1.0 - stain.a, 0.001), wet);
    s.smoothness *= 1.0 - wet;
    s.metal *= 1.0 - wet;
#endif

    float eye = i.clipAt.w, pixel = eye * 2.0 / (abs(UNITY_MATRIX_P._m11) * _HdSize.y);

    // Rim light: look slightly past the edge on screen. If it is much deeper there, this is an edge. Same as on the enemies, only thinner.
    float3 along = N - V * dot(N, V);
    along /= max(length(along), 0.0001);
    float2 from = normalize(_AnimeEdge.yz + 0.0001);
    float facing = smoothstep(-0.05, 0.7, dot(float2(dot(along, right), dot(along, above)), from));
    float width = max(_AnimeEdge.x * facing, pixel * 1.3);
    s.rim = step(_AnimeEdge.w, AnimeSeen(i.world + along * width).x - eye) * step(0.03, facing) * _RimShare;

    // Cast shadows: probe the frame towards the light. If something there is closer to the camera, its silhouette falls here, like bangs on a face in anime.
    float3 L = AnimeKey(right, up, back);
    float3 way = normalize(right * dot(L, right) + above * dot(L, above)) * 0.8 + L * 0.35;
    float reach = _AnimeFall.x * lerp(1.0, 0.3, s.face), fall = 0.0;
    for (int n = 1; n <= 3; n++)
    {
        float3 there = i.world + way * (reach * (s.face > 0.5 ? 3.0 : n) / 3.0);
        float2 seen = AnimeSeen(there);
        float gap = HdFar(there) - seen.x;
        // The nose and cheeks cast no shadow on the face, only hair and collar do.
        fall = max(fall, s.face > 0.5 ? step(0.002, gap) * step(gap, 0.14) * step(0.06, seen.y) : step(0.014, gap) * step(gap, 0.25));
    }
    s.fall = fall * (1.0 - s.hair) * _AnimeFall.y;

    float3 colour = AnimeColour(s, V, right, up, back);

    // The black that eats the character as she loses materiality. The edge is as wide as in HdLitPass.hlsl.
    float past = HeroShade(i.world, (asuint(unity_RenderingLayer.x) & HERO_TOOL) != 0u);
    if (past > -min(fwidth(past) * 1.8, _HeroShade.y)) colour = past > 0.0 ? _HeroInk.rgb : _HeroEdge.rgb;
    return float4(min(AnimeTone(colour) + melt, 60000.0), 1.0);
}
#elif ANIME_PASS == 1
float4 AnimeFrag(AnimeOut i, bool front : SV_IsFrontFace) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    AnimeGone(i);
    float3 N = normalize(i.normal.xyz);
    if (!front) N = -N;
    // Alpha holds smoothness. Zero marks the face: this is how it tells shadows falling on it from its own shape.
    return float4(AnimeBump(i, N), abs(i.normal.w - 1.0) < 0.5 ? 0.0 : max(AnimeMask(i.uv).z, 0.25));
}
#elif ANIME_PASS == 4
float4 AnimeFrag(AnimeOut i) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    AnimeGone(i);
    return float4(CalcNdcMotionVectorFromCsPositions(i.now, i.past), 0.0, 0.0);
}
#elif ANIME_PASS == 5
int _ObjectId, _PassValue; // set by the editor
float4 AnimeFrag(AnimeOut i) : SV_Target0 { return float4(_ObjectId, _PassValue, 1.0, 1.0); }
#elif ANIME_PASS == 6
float4 AnimeFrag(AnimeOut i) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    AnimeGone(i);
    float3 own = SAMPLE_TEXTURE2D(_BaseColorMap, sampler_BaseColorMap, i.uv).rgb * _BaseColor.rgb;
    if (HeroShade(i.world, (asuint(unity_RenderingLayer.x) & HERO_TOOL) != 0u) > 0.0) own = 0.0;
    return float4(AnimeTone(AnimeInk(own, _AnimeInk.rgb, _AnimeLine.w)), 1.0);
}
#elif ANIME_PASS == 7
float4 AnimeFrag(AnimeOut i) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    AnimeGone(i);
    // Where she is already black, HeroLines draws the contour, a second light line is not needed there.
    clip(-HeroShade(i.world, (asuint(unity_RenderingLayer.x) & HERO_TOOL) != 0u));
    return float4(AnimeTone(_AnimeFringe.rgb), 1.0);
}
#else
float4 AnimeFrag(AnimeOut i) : SV_Target0
{
    UNITY_SETUP_INSTANCE_ID(i);
    AnimeGone(i);
    return 0.0;
}
#endif

#endif
