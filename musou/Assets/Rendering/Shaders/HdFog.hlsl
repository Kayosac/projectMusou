#ifndef MUSOU_HD_FOG
#define MUSOU_HD_FOG

// Туман HDRP: по высоте (формула точная) и объёмный вблизи камеры, с лучами солнца и светом ламп.
float4 _HdFogTint;   // rgb оттенок или сам цвет, w 1 — цвет берётся у неба
float4 _HdFogFar;    // x откуда небо в тумане размывается, y докуда, z насколько, w дальше этого тумана не прибавляется
float4 _HdFogHeight; // x густота, 1/м; y пол тумана, z 1/высота спада, w высота спада; густота 0 — тумана нет
float4 _HdFogAlbedo; // rgb сколько света рассеивается, w вперёд или во все стороны
float4 _HdFogBox;    // x 1 — объёмный включён, y его дальность, z кривая слоёв, w слоёв
float4 _HdFogGrid;   // клеток вширь и ввысь и обратные
TEXTURE3D(_HdFogVolume);

float HdSliceToEye(float t) { return _HdFogBox.y * (exp(_HdFogBox.z * t) - 1.0) / (exp(_HdFogBox.z) - 1.0); }
float HdEyeToSlice(float eye) { return log(1.0 + eye / _HdFogBox.y * (exp(_HdFogBox.z) - 1.0)) / _HdFogBox.z; }

float3 HdFogColour(float3 way, float far)
{
    float3 colour = _HdFogTint.rgb;
    if (_HdFogTint.w > 0.5) colour *= HdSky(way, (1.0 - _HdFogFar.z * saturate((far - _HdFogFar.x) / max(_HdFogFar.y - _HdFogFar.x, 0.001))) * 6.0);
    return colour;
}

// rgb свет тумана, уже на экспозиции, w сколько он закрывает.
float4 HdFog(float3 way, float far, float eye, float2 uv)
{
    float4 fog = 0.0;
    float done = 0.0;
    if (_HdFogBox.x > 0.5)
    {
        float4 near = SAMPLE_TEXTURE3D_LOD(_HdFogVolume, sampler_LinearClamp, float3(uv, HdEyeToSlice(min(eye, _HdFogBox.y))), 0);
        fog = float4(near.rgb, 1.0 - near.a);
        done = min(far, _HdFogBox.y * far / max(eye, 0.001));
    }
    float left = far - done;
    if (_HdFogHeight.x > 0.0 && left > 0.0)
    {
        float depth = OpticalDepthHeightFog(_HdFogHeight.x, _HdFogHeight.y, _HdFogHeight.zw, way.y, _HdEyeAt.y + done * way.y, left);
        float open = TransmittanceFromOpticalDepth(depth), before = 1.0 - fog.w;
        float3 whole = _HdFogBox.x > 0.5 ? _HdFogAlbedo.rgb : 1.0;
        fog.rgb += before * HdFogColour(way, far) * HdExposure() * whole * (1.0 - open);
        fog.w = 1.0 - before * open;
    }
    return fog;
}

#endif
