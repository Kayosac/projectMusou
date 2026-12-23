// Размытие в движении, как в HDRP: мажет вдоль самого быстрого движения рядом и смотрит на глубину, поэтому летящий тянется шлейфом
// поверх фона, а то, что стоит, остаётся резким. Подменяет CameraMotionBlur из URP (UniversalRenderPipelineGlobalSettings, cameraMotionBlurPS),
// номера проходов те же. Плитки движения готовит HdFeature.
Shader "Hidden/Musou/HD Motion Blur"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma editor_sync_compilation
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

    TEXTURE2D_X(_MotionVectorTexture);
    TEXTURE2D(_HdMotionTiles);
    float4 _HdMotionLook; // x сила, y предел длины, z длина в точках на единицу длины в долях экрана; ставит HdFeature
    float4 _HdMotionTileInfo; // xy сколько плиток, zw обратные

    static const float kLeast = 2.0; // короче стольких точек не мажем

    float2 Speed(float2 uv)
    {
        float2 way = SAMPLE_TEXTURE2D_X_LOD(_MotionVectorTexture, sampler_PointClamp, uv, 0).xy * _HdMotionLook.x;
        float far = length(way);
        return far > 0.0001 ? way * (min(far, _HdMotionLook.y) / far) : 0.0;
    }

    float Depth(float2 uv) { return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams); }
    float3 Frame(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, uv, 0).rgb; }

    float4 Tap(float2 uv, float2 way, float offset, float share, float2 self, float depth, float own, float scale)
    {
        uv = saturate(uv + way * (offset * share));
        float2 speed = Speed(uv);
        float far = length(speed) * _HdMotionLook.z, there = Depth(uv);
        // Кто ближе, тот и закрывает: дальнее видно сквозь след этой точки, ближнее накрывает её своим.
        float2 order = saturate(0.5 + float2(1.0, -1.0) * (there - depth));
        float2 reach = saturate(scale * float2(own, far) - max(abs(offset) - 1.0, 0.0));
        reach.y *= own > 0.0 && far > 0.3 ? saturate(abs(dot(speed, way) / dot(way, way))) : 1.0;
        float weight = dot(order, reach);
        return float4(Frame(uv) * weight, weight);
    }

    float4 Blur(Varyings input, int most)
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        float2 uv = input.texcoord, pixel = input.positionCS.xy;
        float3 middle = Frame(uv);
        float dice = InterleavedGradientNoise(pixel, 0);
        // Плитку чуть качаем: иначе на стыке плиток была бы видна сетка.
        float4 tile = SAMPLE_TEXTURE2D_LOD(_HdMotionTiles, sampler_PointClamp, uv + (dice - 0.5) * 0.5 * _HdMotionTileInfo.zw, 0);
        float longest = tile.w * _HdMotionLook.z, shortest = tile.z * _HdMotionLook.z;
        UNITY_BRANCH if (longest <= kLeast) return float4(middle, 1.0);

        int count = clamp((int(longest) + 1) & ~1, 2, most), pairs = count / 2;
        float share = rcp((float)count);
        float2 way = 0.5 * tile.xy;
        // Всё вокруг едет одинаково, обычно это поворот камеры: веса не нужны.
        UNITY_BRANCH if (longest < 0.333 * _HdMotionLook.z && shortest > 0.25 * longest)
        {
            float3 sum = 0.0;
            for (int i = 0; i < pairs; i++)
            {
                sum += Frame(saturate(uv - way * ((i + 0.5 - (dice - 0.5)) * share)));
                sum += Frame(saturate(uv + way * ((i + 0.5 + (dice - 0.5)) * share)));
            }
            return float4(sum * share, 1.0);
        }

        float2 self = Speed(uv);
        float own = length(self) * _HdMotionLook.z, depth = Depth(uv), scale = pairs / longest;
        float4 all = 0.0;
        for (int k = 0; k < pairs; k++)
        {
            all += Tap(uv, way, -(k + 0.5 - (dice - 0.5)), share, self, depth, own, scale);
            all += Tap(uv, way, k + 0.5 + (dice - 0.5), share, self, depth, own, scale);
        }
        float3 top = all.w < 0.0001 ? middle : all.rgb / all.w;
        return float4(lerp(lerp(middle, top, all.w * share), top, saturate(own / longest)), 1.0);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZTest Always
        ZWrite Off
        Cull Off

        UsePass "Hidden/Universal Render Pipeline/CameraMotionBlur/CAMERA MOTION BLUR - LOW QUALITY"
        UsePass "Hidden/Universal Render Pipeline/CameraMotionBlur/CAMERA MOTION BLUR - MEDIUM QUALITY"
        UsePass "Hidden/Universal Render Pipeline/CameraMotionBlur/CAMERA MOTION BLUR - HIGH QUALITY"

        Pass
        {
            Name "Musou Motion Blur - Low"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings input) : SV_Target { return Blur(input, 4); }
            ENDHLSL
        }

        Pass
        {
            Name "Musou Motion Blur - Medium"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings input) : SV_Target { return Blur(input, 8); }
            ENDHLSL
        }

        Pass
        {
            Name "Musou Motion Blur - High"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings input) : SV_Target { return Blur(input, 12); }
            ENDHLSL
        }
    }
}
