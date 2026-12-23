#ifndef MUSOU_HD_FRAME
#define MUSOU_HD_FRAME

// Для рисунков поверх готового кадра (FramePass.cs). Кадр лежит снизу вверх, поэтому точка экрана сразу даёт uv.
#include "HdCore.hlsl"

float4 _FrameSize; // ширина, высота, 1/ширина, 1/высота

struct FrameOut
{
    float4 positionCS : SV_POSITION;
};

FrameOut FrameVert(uint id : SV_VertexID)
{
    FrameOut o;
    o.positionCS = GetFullScreenTriangleVertexPosition(id);
    return o;
}

#endif
