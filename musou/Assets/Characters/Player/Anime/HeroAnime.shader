// Anime shader for all player skins: unlit, all the light is painted. The drawing itself is in HeroAnimeCore.hlsl,
// the settings are in Resources/HeroAnime.asset. Property names match Musou/HD Lit, so a material can be switched back and forth.
Shader "Musou/Hero Anime"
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
        _LineShare("Outline Width", Range(0,2)) = 1
        _RimShare("Rim Light", Range(0,1)) = 1
        _Kind("Fallback Surface Type", Float) = 0
        [Toggle(_ALPHATEST_ON)] _AlphaCutoffEnable("Alpha Clipping", Float) = 0
        _AlphaCutoff("Alpha Cutoff", Range(0,1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode("Cull", Float) = 2
        [HideInInspector] _FormMap("_FormMap", 2D) = "black" {}
        [HideInInspector] _FormInfo("_FormInfo", Vector) = (0,0,0,0)
    }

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
            Stencil { Ref 4 WriteMask 4 Pass Replace } // marks the pixels of the character itself: the outer stroke never goes there

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _MASKMAP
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
            #pragma target 4.5
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _MASKMAP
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
            #pragma target 4.5
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #define ANIME_PASS 2
            #include "Assets/Characters/Player/Anime/HeroAnime.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull [_CullMode]
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define ANIME_PASS 3
            #include "Assets/Characters/Player/Anime/HeroAnime.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            Cull [_CullMode]
            ColorMask RG

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #define ANIME_PASS 4
            #include "Assets/Characters/Player/Anime/HeroAnime.hlsl"
            ENDHLSL
        }

        // These two passes are drawn by HeroAnimePass after the fog: the outline has no depth of its own in the frame, and the sky fog would paint over it.
        Pass
        {
            Name "Ink"
            Tags { "LightMode" = "MusouHeroInk" }
            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #define ANIME_PASS 6
            #include "Assets/Characters/Player/Anime/HeroAnime.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "Fringe"
            Tags { "LightMode" = "MusouHeroFringe" }
            Cull Front
            ZWrite On
            ZTest LEqual
            Stencil { Ref 4 ReadMask 4 Comp NotEqual }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #define ANIME_PASS 7
            #include "Assets/Characters/Player/Anime/HeroAnime.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "SceneSelectionPass"
            Tags { "LightMode" = "SceneSelectionPass" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex AnimeVert
            #pragma fragment AnimeFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma editor_sync_compilation
            #define ANIME_PASS 5
            #include "Assets/Characters/Player/Anime/HeroAnime.hlsl"
            ENDHLSL
        }
    }

    CustomEditor "Musou.EditorTools.HeroAnimeGUI"
}
