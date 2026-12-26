// Шейдер врагов толпы: без освещения сцены, весь свет нарисован. Что он рисует, лежит в EnemyFleshCore.hlsl, ручки в Resources/EnemyFlesh.asset.
// Проходы такие же, как у Musou/HD Unlit.
Shader "Musou/Enemy Flesh"
{
    Properties
    {
        [MainColor] _BaseColor("Цвет одежды", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseColorMap("Текстура", 2D) = "white" {}
        _Seed("Личное число врага", Range(0, 1)) = 0.37
        [HideInInspector] _Shock("Ток и жар: ставит GunFx", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Puff("Набухание: ставит GunFx", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Spell("Лёд и мятеж: ставит GunFx", Vector) = (0, 0, 0, 0)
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #define FLESH_PASS 3 // тень без наростов: на земле их не видно, а вершин в ней больше всего
            #include "Assets/Characters/Enemy/Flesh/EnemyFlesh.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            Cull Back
            ColorMask RG

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FleshVert
            #pragma fragment FleshFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #define FLESH_PASS 4
            #include "Assets/Characters/Enemy/Flesh/EnemyFlesh.hlsl"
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
            #pragma vertex FleshVert
            #pragma fragment FleshFrag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma editor_sync_compilation
            #define FLESH_PASS 5
            #include "Assets/Characters/Enemy/Flesh/EnemyFlesh.hlsl"
            ENDHLSL
        }
    }

    CustomEditor "Musou.EditorTools.EnemyFleshGUI"
}
