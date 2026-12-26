// Труп, который тает в своей крови. Рисует его тот же EnemyFlesh.hlsl, что и живых врагов, только контур и наросты гаснут, а сквозь тело проступает кровь.
// Где и когда она проступает, лежит в EnemyRotCore.hlsl, ведёт EnemyCorpses.cs. Лежит в Resources, чтобы попасть в сборку.
// Свет у крови сценовый, поэтому набор ключевых слов в первом проходе такой же, как у Musou/HD Lit. Меняется вместе с ним.
Shader "Musou/Enemy Rot"
{
    Properties
    {
        [MainColor] _BaseColor("Цвет одежды", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseColorMap("Текстура", 2D) = "white" {}
        _Seed("Личное число врага", Range(0, 1)) = 0.37
        [HideInInspector] _Shock("Ток и жар", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Puff("Набухание", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Spell("Лёд и мятеж", Vector) = (0, 0, 0, 0)
        _Rot("x насколько растаял, y срез, z погас", Vector) = (0, 0, 0, 0)
        _RotBlood("Кровь, w глянец", Vector) = (0.26, 0, 0.0015, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "UniversalMaterialType" = "Unlit" "Queue" = "Geometry" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FleshVert
            #pragma fragment FleshFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #define FLESH_ROT
            #define FLESH_PASS 0
            #include "Assets/Characters/Enemy/Flesh/EnemyFlesh.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FleshVert
            #pragma fragment FleshFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #define FLESH_ROT
            #define FLESH_PASS 1
            #include "Assets/Characters/Enemy/Flesh/EnemyFlesh.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Back
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FleshVert
            #pragma fragment FleshFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #define FLESH_ROT
            #define FLESH_PASS 2
            #include "Assets/Characters/Enemy/Flesh/EnemyFlesh.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Back
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FleshVert
            #pragma fragment FleshFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define FLESH_ROT
            #define FLESH_PASS 3
            #include "Assets/Characters/Enemy/Flesh/EnemyFlesh.hlsl"
            ENDHLSL
        }
    }
}
