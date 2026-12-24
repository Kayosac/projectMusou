// The heroine inside menus. Same model, forms and passes as Musou/Hero Anime, painted by HeroAnimeUi.hlsl with the interface palette.
// HeroStage puts it on its own copy of the model at runtime, so nothing in the project refers to it: it lives in Resources, and the material keywords are multi_compile, otherwise the build would strip them.
Shader "Musou/Hero Anime UI"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1,1,1,1)
        [MainTexture] _BaseColorMap("Base Map", 2D) = "white" {}
        [NoScaleOffset] _MaskMap("Mask Map: R metallic, G occlusion, A smoothness", 2D) = "white" {}
        _RoughShift("Roughness Offset", Range(-1,1)) = 0
        _Metallic("Metallic", Range(0,1)) = 0
        _Smoothness("Smoothness", Range(0,1)) = 0.5
        _SmoothnessRemapMin("Smoothness Min", Float) = 0
        _SmoothnessRemapMax("Smoothness Max", Float) = 1
        _MetallicRemapMin("Metallic Min", Float) = 0
        _MetallicRemapMax("Metallic Max", Float) = 1
        _AORemapMin("Occlusion Min", Float) = 0
        _AORemapMax("Occlusion Max", Float) = 1
        [NoScaleOffset] _NormalMap("Normal Map", 2D) = "bump" {}
        _NormalScale("Normal Scale", Range(0,8)) = 1
        _LineShare("Outline Width", Range(0,3)) = 1
        _RimShare("Rim Light", Range(0,1)) = 1
        _Kind("Fallback Surface Type", Float) = 0
        _AlphaCutoff("Alpha Cutoff", Range(0,1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode("Cull", Float) = 2
        [HideInInspector] _FormMap("_FormMap", 2D) = "black" {}
        [HideInInspector] _FormInfo("_FormInfo", Vector) = (0,0,0,0)
    }

    HLSLINCLUDE
    #pragma target 4.5
    #include "Assets/Characters/Player/Anime/HeroAnimeUi.hlsl"
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "UniversalMaterialType" = "Unlit" "Queue" = "Geometry" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_CullMode]
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_local _ _ALPHATEST_ON
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile_local_fragment _ _MASKMAP
            #define ANIME_PASS 0
            #include "Assets/Characters/Player/Anime/HeroAnime.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull [_CullMode]
            ZWrite On

            HLSLPROGRAM
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_local _ _ALPHATEST_ON
            #pragma multi_compile_local _ _NORMALMAP
            #pragma multi_compile_local_fragment _ _MASKMAP
            #define ANIME_PASS 1
            #include "Assets/Characters/Player/Anime/HeroAnime.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull [_CullMode]
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_local _ _ALPHATEST_ON
            #define ANIME_PASS 2
            #include "Assets/Characters/Player/Anime/HeroAnime.hlsl"
            ENDHLSL
        }

        // No outer stroke here: the picture gets its own cut-out border in HeroPicture.shader.
        Pass
        {
            Name "Ink"
            Tags { "LightMode" = "MusouHeroInk" }
            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_local _ _ALPHATEST_ON
            #define ANIME_PASS 6
            #include "Assets/Characters/Player/Anime/HeroAnime.hlsl"
            ENDHLSL
        }
    }
}
