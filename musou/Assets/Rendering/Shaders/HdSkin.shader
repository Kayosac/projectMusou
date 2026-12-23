// Кожа: свет проникает внутрь и расходится, уши просвечивают, два блика.
Shader "Musou/HD Skin"
{
    Properties
    {
        _BaseColor("Цвет", Color) = (1,1,1,1)
        [MainTexture] _BaseColorMap("Рисунок", 2D) = "white" {}
        _Metallic("Металл", Range(0,1)) = 0
        _Smoothness("Гладкость", Range(0,1)) = 0.5
        [NoScaleOffset] _MaskMap("Маска: металл, затенение, —, гладкость", 2D) = "white" {}
        _SmoothnessRemapMin("Гладкость от", Float) = 0
        _SmoothnessRemapMax("Гладкость до", Float) = 1
        _MetallicRemapMin("Металл от", Float) = 0
        _MetallicRemapMax("Металл до", Float) = 1
        _AORemapMin("Затенение от", Float) = 0
        _AORemapMax("Затенение до", Float) = 1
        [NoScaleOffset] _NormalMap("Рельеф", 2D) = "bump" {}
        _NormalScale("Сила рельефа", Range(0,8)) = 1
        _CoatMask("Лак", Range(0,1)) = 0
        [HDR] _EmissiveColor("Свечение, ниты", Color) = (0,0,0,1)
        [NoScaleOffset] _EmissiveColorMap("Рисунок свечения", 2D) = "white" {}
        _EmissiveExposureWeight("Свечение зависит от экспозиции", Range(0,1)) = 1
        [Toggle(_ALPHATEST_ON)] _AlphaCutoffEnable("Дырки по альфе", Float) = 0
        _AlphaCutoff("Порог дырок", Range(0,1)) = 0.5
        [Toggle(_DOUBLESIDED_ON)] _DoubleSidedEnable("Две стороны", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode("Отсекать", Float) = 2
        [HideInInspector] _SurfaceType("_SurfaceType", Float) = 0
        [HideInInspector] _SrcBlend("_SrcBlend", Float) = 1
        [HideInInspector] _DstBlend("_DstBlend", Float) = 0
        [HideInInspector] _ZWrite("_ZWrite", Float) = 1
        _SkinProfile("Профиль рассеивания, 0–3", Float) = 0
        _SkinTint("Цвет света насквозь", Color) = (1,0.4,0.3,1)
        _Thickness("Толщина, мм", Float) = 8
        [NoScaleOffset] _ThicknessMap("Карта толщины", 2D) = "white" {}
        _SkinLobe("Второй блик: гладкость ×", Range(0,2)) = 0.7
        _SkinLobeMix("Доля второго блика", Range(0,1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "UniversalMaterialType" = "Lit" "Queue" = "Geometry" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_CullMode]
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha
            ZWrite [_ZWrite]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex HdVert
            #pragma fragment HdFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _DOUBLESIDED_ON
            #pragma shader_feature_local_fragment _EMISSIVE_COLOR_MAP
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _THICKNESSMAP
            #define HD_SKIN 1
            #define HD_PASS 0
            #include "Assets/Rendering/Shaders/HdLitPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "Skin Light"
            Tags { "LightMode" = "HdSkinLight" }
            Cull [_CullMode]
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex HdVert
            #pragma fragment HdFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _DOUBLESIDED_ON
            #pragma shader_feature_local_fragment _EMISSIVE_COLOR_MAP
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _THICKNESSMAP
            #define HD_SKIN 1
            #define HD_PASS 4
            #include "Assets/Rendering/Shaders/HdLitPass.hlsl"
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
            #pragma vertex HdVert
            #pragma fragment HdFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _DOUBLESIDED_ON
            #define HD_SKIN 1
            #define HD_PASS 1
            #include "Assets/Rendering/Shaders/HdLitPass.hlsl"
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
            #pragma vertex HdVert
            #pragma fragment HdFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #define HD_DEPTH_ONLY 1
            #define HD_SKIN 1
            #define HD_PASS 2
            #include "Assets/Rendering/Shaders/HdLitPass.hlsl"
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
            #pragma vertex HdVert
            #pragma fragment HdFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define HD_SKIN 1
            #define HD_PASS 2
            #include "Assets/Rendering/Shaders/HdLitPass.hlsl"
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
            #pragma vertex HdVert
            #pragma fragment HdFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma shader_feature_local _ALPHATEST_ON
            #define HD_SKIN 1
            #define HD_PASS 3
            #include "Assets/Rendering/Shaders/HdLitPass.hlsl"
            ENDHLSL
        }
    }
}
