// Следы крови на стенах, телах и клинке. Наклейка: ложится на любую модель, чей материал принимает декали,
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
    #pragma vertex BloodVert
    #pragma fragment BloodFrag
    #include "BloodDecal.hlsl"
    #include "BloodCore.hlsl"
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "DBufferProjector"
            Tags { "LightMode" = "DBufferProjector" }
            Cull Front
            ZWrite Off
            ZTest Greater
            Blend 0 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 1 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 2 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma multi_compile_fragment _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3

            float4 _Color; // w глянец
            float _Clock;  // часы крови, секунды: по ним шейдер сам знает, как далеко стекло

            void Blood(float3 at, float3 V, float4x4 data, inout BloodPaint paint)
            {
                // Место внутри коробки проектора, в метрах: x вправо, y вверх, z вглубь от середины.
                float4x4 box = GetObjectToWorldMatrix();
                float3 axisX = float3(box._m00, box._m10, box._m20), axisY = float3(box._m01, box._m11, box._m21), axisZ = float3(box._m02, box._m12, box._m22);
                float3 local = TransformWorldToObject(at);
                float3 size = float3(length(axisX), length(axisZ), length(axisY));
                float3 p = float3(local.x * size.x, local.z * size.y, -local.y * size.z);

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
                    float3 face = cross(ddy(at), ddx(at));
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
                paint.colour = float4(_Color.rgb, alpha);
                paint.normal = 0.0; // рельеф модели не трогаем
                paint.gloss = _Color.w;
            }

            BLOOD_DECAL
            ENDHLSL
        }
    }
}
