// Следы крови на стенах, телах и клинке. Наклейка HDRP: ложится на любую модель, чей материал принимает декали,
// развёртка, текстуры и имена костей не нужны. Все следы делят один материал, свои числа каждый везёт в uvScale и uvBias проектора.
Shader "Musou/Blood/Mark"
{
    Properties
    {
        [HideInInspector] _DrawOrder("_DrawOrder", Int) = 0
        [HideInInspector] _AffectAlbedo("_AffectAlbedo", Float) = 1
        [HideInInspector] _AffectNormal("_AffectNormal", Float) = 1
        [HideInInspector] _AffectAO("_AffectAO", Float) = 1
        [HideInInspector] _AffectMetal("_AffectMetal", Float) = 1
        [HideInInspector] _AffectSmoothness("_AffectSmoothness", Float) = 1
    }

    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
    #pragma multi_compile_instancing
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/ShaderPass/FragInputs.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/ShaderPass/ShaderPass.cs.hlsl"
    #pragma vertex Vert
    #pragma fragment Frag
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        Pass
        {
            Name "DBufferProjector"
            Tags { "LightMode" = "DBufferProjector" }
            Stencil
            {
                WriteMask 16
                Ref 16
                Comp Always
                Pass Replace
            }
            Cull Front
            ZWrite Off
            ZTest Greater
            Blend 0 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 1 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 2 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 3 Zero OneMinusSrcColor

            HLSLPROGRAM
            #pragma multi_compile_fragment DECALS_3RT DECALS_4RT
            #pragma multi_compile_fragment _ DECAL_SURFACE_GRADIENT
            #define SHADERPASS SHADERPASS_DBUFFER_PROJECTOR
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Decal/DecalProperties.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Decal/Decal.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Decal/ShaderPass/DecalSharePass.hlsl"
            #include "BloodCore.hlsl"

            float4 _Color; // w глянец
            float _Clock;  // часы крови, секунды: по ним шейдер сам знает, как далеко стекло

            void GetSurfaceData(FragInputs input, float3 V, PositionInputs posInput, float angleFadeFactor, out DecalSurfaceData surfaceData)
            {
                ZERO_INITIALIZE(DecalSurfaceData, surfaceData);
                // Место внутри коробки проектора, в метрах: x вправо, y вверх, z вглубь от середины.
                float4x4 box = GetObjectToWorldMatrix();
                float3 axisX = float3(box._m00, box._m10, box._m20), axisY = float3(box._m01, box._m11, box._m21), axisZ = float3(box._m02, box._m12, box._m22);
                float3 local = TransformWorldToObject(posInput.positionWS);
                float3 size = float3(length(axisX), length(axisZ), length(axisY));
                float3 p = float3(local.x * size.x, local.z * size.y, -local.y * size.z);

                float4x4 data = UNITY_ACCESS_INSTANCED_PROP(Decal, _NormalToWorld);
                float kind = data[3][0], seed = data[3][1], grow = data[3][2], run = data[3][3], field;
                if (kind < 3.5)
                {
                    // Здесь лежит время появления. 2,4 с ползёт, то же число в BloodMarks.cs.
                    float left = 1.0 - saturate((_Clock - grow) / 2.4);
                    grow = 1.0 - left * left;
                }
                if (kind < 0.5)
                {
                    // Коробка опущена на половину потёков, середина удара выше её центра.
                    if (axisZ.y < 0.0) p.y = -p.y;
                    p.y -= run * 0.5;
                    float3 face = cross(ddy(posInput.positionWS), ddx(posInput.positionWS));
                    if (abs(dot(face, axisY)) < 0.35 * length(face) * size.z) clip(-1.0); // торцы колонн, к удару боком
                    field = BloodOnWall(p, size.x * 0.5, seed, grow, run);
                }
                else if (kind < 3.5)
                {
                    // 1 — брызги, 2…3 — порез, дробь хранит угол. Коробка с запасом под мелкие капли и потёки.
                    field = BloodOnBody(p, size.x / 3.5, kind < 1.5 ? 0.0 : 1.0, (kind - 2.0) * 3.14159265, seed, grow, run);
                }
                else field = BloodOnBlade(p, local.x, seed, grow);

                float alpha = saturate(field / clamp(fwidth(field), 0.0001, 0.35) + 0.5) * saturate(data[0][3]);
                clip(alpha - 0.004);
                surfaceData.baseColor = float4(_Color.rgb, alpha);
                surfaceData.normalWS = float4(0.0, 0.0, 0.0, 0.0); // рельеф модели не трогаем
                surfaceData.mask = float4(0.0, 1.0, _Color.w, alpha);
                surfaceData.MAOSBlend = float2(alpha, alpha);
            }

            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/ShaderPass/ShaderPassDecal.hlsl"
            ENDHLSL
        }
    }
}
