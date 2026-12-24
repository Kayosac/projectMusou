// Всё, что считается по экрану или запекается: тени, туман, небо, кожа, размытие вблизи. Проходы вызывает HdFeature.cs.
Shader "Hidden/Musou/HD Screen"
{
    HLSLINCLUDE
    #pragma target 4.5
    #include "Assets/Rendering/Shaders/HdCore.hlsl"

    struct Out
    {
        float4 at : SV_POSITION;
        float2 uv : TEXCOORD0; // снизу вверх, как лежит кадр
    };

    Out Vert(uint id : SV_VertexID)
    {
        Out o;
        o.at = GetFullScreenTriangleVertexPosition(id);
        o.uv = GetFullScreenTriangleTexCoord(id);
        return o;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass // 0
        {
            Name "Sun Shadow"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma editor_sync_compilation
            #include "Assets/Rendering/Shaders/HdShadow.hlsl"
            TEXTURE2D_X_FLOAT(_CameraNormalsTexture);

            float4 Frag(Out i) : SV_Target
            {
                float depth = LoadSceneDepth(uint2(i.at.xy));
                if (HdIsSky(depth)) return 1.0;
                float4 seen = LOAD_TEXTURE2D_X(_CameraNormalsTexture, uint2(i.at.xy));
                if (seen.a < -0.5) return 1.0; // этот пиксель светом сцены не освещён (EnemyFlesh.hlsl), тень на нём никто не прочтёт
                float3 world = HdWorldPos(i.at.xy * _HdSize.zw, depth), sun = _MainLightPosition.xyz;
                float3 normal = seen.xyz;
                float away = length(normal);
                normal = away > 0.1 ? normal / away : float3(0.0, 1.0, 0.0);
                if (dot(normal, sun) < -0.1) return 0.0; // отвёрнуто от солнца: света там всё равно нет
                float open = HdSunShadow(world, normal, i.at.xy);
                if (open > 0.0) open = min(open, 1.0 - HdContactShadow(world, sun, i.at.xy, HdFar(world)));
                return open;
            }
            ENDHLSL
        }

        Pass // 1
        {
            Name "Fog"
            Blend One OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma editor_sync_compilation
            #include "Assets/Rendering/Shaders/HdFog.hlsl"

            float4 Frag(Out i) : SV_Target
            {
                float depth = LoadSceneDepth(uint2(i.at.xy));
                float2 uv = i.at.xy * _HdSize.zw;
                float3 to = HdWorldPos(uv, HdIsSky(depth) ? 0.5 * (UNITY_NEAR_CLIP_VALUE + UNITY_RAW_FAR_CLIP_VALUE) : depth) - _HdEyeAt;
                float away = length(to);
                float3 way = to / away;
                float slant = dot(way, _HdAhead.xyz);
                float far = HdIsSky(depth) ? _HdFogFar.w : away;
                float4 fog = HdFog(way, far, far * slant, uv);
                fog.rgb += fog.rgb * ((HdNoise(i.at.xy, 11.0) - 0.5) / 128.0); // от полос на плавном переходе
                return fog;
            }
            ENDHLSL
        }

        Pass // 2
        {
            Name "Bake FGD"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma editor_sync_compilation

            float4 Frag(Out i) : SV_Target
            {
                float2 at = RemapHalfTexelCoordTo01(i.at.xy / 64.0, 64);
                float NdotV = max(at.x * at.x, 0.001);
                float4 fgd = IntegrateGGXAndDisneyDiffuseFGD(NdotV, PerceptualRoughnessToRoughness(at.y), 2048);
                return float4(fgd.xyz - float3(0.0, 0.0, 0.5), 1.0);
            }
            ENDHLSL
        }

        Pass // 3
        {
            Name "Bake Sky"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma editor_sync_compilation
            float4x4 _HdFace; // из точки грани в направление
            float4 _HdBlur; // y 1/сторона грани
            float4 _HdAirSun, _HdAirLight, _HdAirGround, _HdAirMist; // к солнцу; его сила; цвет земли; дымка: густота, направленность, множитель

            // Одно рассеяние в воздухе и дымке. То же самое на процессоре считает HdSkyLight.cs.
            float2 Ball(float3 from, float3 way, float size)
            {
                float b = dot(from, way), c = dot(from, from) - size * size, d = b * b - c;
                return d < 0.0 ? float2(1.0, -1.0) : float2(-b - sqrt(d), -b + sqrt(d));
            }

            float3 Air(float3 way)
            {
                const float earth = 6360.0, top = 6460.0;
                const float3 blue = float3(5.802, 13.558, 33.1) * 0.001, ozone = float3(0.650, 1.881, 0.085) * 0.001;
                float3 from = float3(0.0, earth + 0.05, 0.0);
                float mist = 0.003996 * _HdAirMist.x;
                float2 sky = Ball(from, way, top), land = Ball(from, way, earth);
                bool down = land.y > 0.0 && land.x > 0.0;
                float path = down ? land.x : sky.y, one = path / 32.0, cosine = dot(way, _HdAirSun.xyz), g = _HdAirMist.y;
                float ray = 0.0596831 * (1.0 + cosine * cosine), mie = 0.0795775 * (1.0 - g * g) / pow(abs(1.0 + g * g - 2.0 * g * cosine), 1.5);
                float3 light = 0.0, passed = 0.0;
                for (int i = 0; i < 32; i++)
                {
                    float3 at = from + way * (one * (i + 0.5));
                    float high = length(at) - earth;
                    float2 dense = exp(-high / float2(8.0, 1.2));
                    float third = max(0.0, 1.0 - abs(high - 25.0) / 15.0);
                    float3 here = (blue * dense.x + mist * 1.11 * dense.y + ozone * third) * one;
                    float3 toSun = 0.0;
                    if (Ball(at, _HdAirSun.xyz, earth).y > 0.0 && Ball(at, _HdAirSun.xyz, earth).x > 0.0) toSun = 1e3;
                    else
                    {
                        float step1 = Ball(at, _HdAirSun.xyz, top).y / 8.0;
                        for (int k = 0; k < 8; k++)
                        {
                            float high1 = length(at + _HdAirSun.xyz * (step1 * (k + 0.5))) - earth;
                            float2 dense1 = exp(-high1 / float2(8.0, 1.2));
                            toSun += (blue * dense1.x + mist * 1.11 * dense1.y + ozone * max(0.0, 1.0 - abs(high1 - 25.0) / 15.0)) * step1;
                        }
                    }
                    float3 open = exp(-(passed + here * 0.5 + toSun));
                    light += open * (blue * dense.x * (ray + 0.02) + mist * dense.y * (mie + 0.01)) * one;
                    passed += here;
                }
                if (down) light += exp(-passed) * _HdAirGround.rgb * saturate(_HdAirSun.y) * INV_PI * 0.8;
                return light * _HdAirLight.rgb * _HdAirMist.z;
            }

            float4 Frag(Out i) : SV_Target
            {
                float3 way = normalize(mul((float3x3)_HdFace, float3(i.at.xy * _HdBlur.y * 2.0 - 1.0, 1.0)));
                return float4(min(_HdSkyInfo.y > 0.5 ? Air(way) : HdGradient(way), 65000.0), 1.0);
            }
            ENDHLSL
        }

        Pass // 4
        {
            Name "Blur Sky"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma editor_sync_compilation
            float4x4 _HdFace;
            float4 _HdBlur; // x шероховатость уровня, y 1/сторона грани
            TEXTURECUBE(_HdSkyRaw);
            SAMPLER(sampler_HdSkyRaw);

            // Блик GGX, проинтегрированный по небу: то, что шероховатая поверхность видит в этой стороне.
            float4 Frag(Out i) : SV_Target
            {
                float3 N = normalize(mul((float3x3)_HdFace, float3(i.at.xy * _HdBlur.y * 2.0 - 1.0, 1.0)));
                float rough = max(_HdBlur.x * _HdBlur.x, 0.0001);
                float3x3 basis = GetLocalFrame(N);
                float3 sum = 0.0;
                float weight = 0.0;
                for (uint k = 0; k < 256; k++)
                {
                    float2 u = Hammersley2d(k, 256);
                    float3 H;
                    float cosine = sqrt((1.0 - u.y) / (1.0 + (rough * rough - 1.0) * u.y));
                    H = mul(SphericalToCartesian(TWO_PI * u.x, cosine), basis);
                    float3 L = 2.0 * dot(N, H) * H - N;
                    float NdotL = dot(N, L);
                    if (NdotL <= 0.0) continue;
                    float pdf = D_GGXNoPI(cosine, rough) * INV_PI * 0.25;
                    float mip = 0.5 * log2(6.0 * 128.0 * 128.0 / (256.0 * max(pdf, 1e-4) * FOUR_PI)) + 0.5;
                    sum += SAMPLE_TEXTURECUBE_LOD(_HdSkyRaw, sampler_HdSkyRaw, L, clamp(mip, 0.0, 6.0)).rgb * NdotL;
                    weight += NdotL;
                }
                return float4(sum / max(weight, 0.001), 1.0);
            }
            ENDHLSL
        }

        Pass // 5
        {
            Name "Skin"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma editor_sync_compilation
            TEXTURE2D_X(_HdSkinRaw);
            float4 _HdSkinShape[4];
            float4 _HdSkinLook; // x метров на единицу глубины экрана (по высоте), y проб

            // Рассеивание Бёрли (Christensen — Burley), как SSS в HDRP.
            float4 Frag(Out i) : SV_Target
            {
                uint2 pixel = uint2(i.at.xy);
                float4 own = LOAD_TEXTURE2D_X(_HdSkinRaw, pixel);
                if (own.a <= 0.0) discard;
                float4 shape = _HdSkinShape[(int)(own.a * 4.0 - 0.5)];
                float eye = LinearEyeDepth(LoadSceneDepth(pixel), _ZBufferParams);
                float perPixel = eye * _HdSkinLook.x * _HdSize.w * shape.w; // миллиметров кожи в точке экрана
                float slow = min(shape.x, min(shape.y, shape.z)); // самый далёкий цвет, обычно красный
                float reach = 6.0 / slow;
                if (reach < perPixel) return own;
                float2 spin;
                sincos(HdNoise(i.at.xy, 7.0) * TWO_PI, spin.x, spin.y);
                float3 sum = 0.0, weight = 0.0;
                int count = (int)_HdSkinLook.y;
                for (int k = 0; k < count; k++)
                {
                    // Распределяем пробы по тому же закону, по которому гаснет свет.
                    float u = (k + 0.5) / count, r = 0.0, x = 1.0 - u;
                    float g = 1.0 + 4.0 * x * (2.0 * x + sqrt(1.0 + 4.0 * x * x));
                    float n = exp2(log2(g) * (-1.0 / 3.0)), p = g * n * n, c = 1.0 + p + n;
                    r = 3.0 * log(c / (4.0 * max(x, 1e-4))) / slow;
                    float2 off = float2(kHdSpiral[k % 32].x * spin.y + kHdSpiral[k % 32].y * spin.x, kHdSpiral[k % 32].y * spin.y - kHdSpiral[k % 32].x * spin.x) * r / perPixel;
                    int2 to = clamp(int2(i.at.xy + off), 0, int2(_HdSize.xy) - 1);
                    float4 there = LOAD_TEXTURE2D_X(_HdSkinRaw, to);
                    if (abs(there.a - own.a) > 0.01) continue;
                    float deep = (LinearEyeDepth(LoadSceneDepth(to), _ZBufferParams) - eye) * shape.w;
                    float away = sqrt(r * r + deep * deep);
                    float3 a = exp(-away * shape.rgb / 3.0);
                    float main1 = exp(-r * slow / 3.0);
                    float3 w = shape.rgb * (a * a * a + a) / max(slow * (main1 * main1 * main1 + main1), 1e-6);
                    sum += there.rgb * w;
                    weight += w;
                }
                return float4(any(weight <= 0.0) ? own.rgb : sum / max(weight, 1e-5), own.a);
            }
            ENDHLSL
        }

        Pass // 6
        {
            Name "Near Blur"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma editor_sync_compilation
            TEXTURE2D_X(_HdFrame);
            float4 _HdNear; // x ближе этого размыто целиком, y дальше этого резко, z радиус в точках при 1080, w проб

            float Wide(float2 uv) { return saturate((_HdNear.y - LinearEyeDepth(HdDepthAt(uv), _ZBufferParams)) / max(_HdNear.y - _HdNear.x, 0.001)); }

            float4 Frag(Out i) : SV_Target
            {
                float2 uv = i.at.xy * _HdSize.zw;
                float most = _HdNear.z * _HdSize.y / 1080.0;
                float2 spin;
                sincos(HdNoise(i.at.xy, 9.0) * TWO_PI, spin.x, spin.y);
                float4 own = LOAD_TEXTURE2D_X(_HdFrame, uint2(i.at.xy));
                float4 sum = own;
                float weight = 1.0, cover = Wide(uv);
                int count = (int)_HdNear.w;
                float open = cover;
                for (int k = 0; k < count; k++)
                {
                    float far = sqrt((k + 0.5) / count) * most;
                    float2 d = kHdSpiral[k % 32];
                    float2 to = uv + float2(d.x * spin.y + d.y * spin.x, d.y * spin.y - d.x * spin.x) * far * _HdSize.zw;
                    float wide = Wide(to) * most;           // чужое пятно дотягивается сюда, если само достаточно широкое
                    float w = saturate(max(wide, cover * most) - far + 1.0) * (wide > 0.5 || cover > 0.0 ? 1.0 : 0.0);
                    sum += SAMPLE_TEXTURE2D_X_LOD(_HdFrame, sampler_LinearClamp, to, 0) * w;
                    weight += w;
                }
                return sum / weight;
            }
            ENDHLSL
        }
    }
}
