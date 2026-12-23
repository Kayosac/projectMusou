// Плоский цвет без света и без экспозиции, как HDRP/Unlit.
Shader "Musou/HD Unlit"
{
    Properties
    {
        _UnlitColor("Цвет", Color) = (1,1,1,1)
        [MainTexture] _UnlitColorMap("Рисунок", 2D) = "white" {}
        [HDR] _EmissiveColor("Свечение, ниты", Color) = (0,0,0,1)
        [Toggle(_ALPHATEST_ON)] _AlphaCutoffEnable("Дырки по альфе", Float) = 0
        _AlphaCutoff("Порог дырок", Range(0,1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode("Отсекать", Float) = 2
        [HideInInspector] _SurfaceType("_SurfaceType", Float) = 0
        [HideInInspector] _SrcBlend("_SrcBlend", Float) = 1
        [HideInInspector] _DstBlend("_DstBlend", Float) = 0
        [HideInInspector] _ZWrite("_ZWrite", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "UniversalMaterialType" = "Unlit" "Queue" = "Geometry" }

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
            #pragma shader_feature_local _ALPHATEST_ON
            #define HD_UNLIT 1
            #define HD_PASS 0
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
            #define HD_UNLIT 1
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
            #define HD_UNLIT 1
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
            #define HD_UNLIT 1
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
            #define HD_UNLIT 1
            #define HD_PASS 3
            #include "Assets/Rendering/Shaders/HdLitPass.hlsl"
            ENDHLSL
        }
    }
}
