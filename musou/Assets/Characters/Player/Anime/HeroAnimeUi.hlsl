// Ink-and-paper look of the heroine for menus: the same anime shader, but every surface is repainted with the few flat tones of the interface palette (UiPalette.cs).
// Included by Musou/Hero Anime UI before HeroAnime.hlsl. Only replaces the final paint and the outline color, everything else (forms, cast shadows, rim) is shared with the game look.
#ifndef MUSOU_HERO_ANIME_UI
#define MUSOU_HERO_ANIME_UI

#include "HeroAnimeCore.hlsl"

#define AnimeColour(skin, V, right, up, back) AnimeUiColour(skin, V, right, up, back, float3(i.clipAt.xy, _HdSize.y))
#define AnimeInk(own, ink, share) AnimeUiInk(own)

float3 UiPaint(float r, float g, float b)
{
    float3 c = float3(r, g, b) / 255.0;
    return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878);
}

#define UI_CREAM    UiPaint(249, 238, 225)
#define UI_SOFT     UiPaint(74, 66, 70)
#define UI_GRAPHITE UiPaint(47, 41, 42)
#define UI_RED      UiPaint(162, 63, 60)
#define UI_DARKRED  UiPaint(92, 28, 32)
#define UI_BLACK    UiPaint(24, 19, 20)

// Printed dots, tilted like the cut of the screen. grow 0 none, 1 solid.
float UiDots(float3 pixel, float grow)
{
    const float2x2 tilt = float2x2(0.6018, -0.7986, 0.7986, 0.6018); // 53 degrees: 45 plus the 9 degrees of the cut, folded
    float pitch = pixel.z / 190.0;
    float2 cell = frac(mul(tilt, pixel.xy) / pitch) - 0.5;
    float radius = sqrt(saturate(grow)) * 0.72;
    float soft = 0.9 / pitch;
    return smoothstep(radius + soft, radius - soft, length(cell)) * step(0.01, grow);
}

float3 AnimeUiColour(AnimeSkin s, float3 V, float3 right, float3 up, float3 back, float3 pixel) // pixel: xy place, z height of the picture
{
    float3 L = AnimeKey(right, up, back);
    float3 N = normalize(lerp(s.normal, s.calm, max(s.face * 0.92, s.hair * 0.35)));
    float turn = dot(N, L) * 0.5 + 0.5;
    turn -= (1.0 - s.open) * _AnimeSoft.z * (1.0 - s.face * 0.7);
    float side = _AnimeKey.w;

    // What it is made of, by its own color.
    float most = max(s.colour.r, max(s.colour.g, s.colour.b)), grey = AnimeGrey(s.colour);
    float red = smoothstep(2.6, 4.2, s.colour.r / max(max(s.colour.g, s.colour.b), 0.004)) * smoothstep(0.02, 0.05, s.colour.r);
    float dark = (1.0 - smoothstep(0.10, 0.24, most)) * (1.0 - red);
    float warm = smoothstep(1.18, 1.45, s.colour.r / max(s.colour.b, 0.004)) * (1.0 - red) * (1.0 - dark);
    float eye = s.face * smoothstep(0.55, 0.75, s.smoothness);

    // Three hard tones. On cloth the second one starts early and the third is solid black, like brush shadows on the folds.
    float cloth = max(red, dark);
    float edge = _AnimeSoft.x * 0.6;
    float lit = smoothstep(side - edge, side + edge, turn) * (1.0 - s.fall * (1.0 - dark)); // on black cloth a cast shadow is only a grey box
    float deep = smoothstep(side - lerp(0.24, 0.13, cloth), side - lerp(0.24, 0.13, cloth) - edge, turn) * (1.0 - s.face);
    deep = max(deep, s.fall * red * smoothstep(side + 0.05, side - 0.05, turn));
    lit = lerp(lit, 1.0, eye);
    deep *= 1.0 - eye;
    float dots = UiDots(pixel, smoothstep(side + 0.13, side, turn) * 0.55) * lit * (1.0 - s.face) * (1.0 - s.hair);

    float3 light = UI_CREAM, shade = UiPaint(217, 191, 178), low = UiPaint(141, 127, 128);                        // hair, metal
    light = lerp(light, UiPaint(250, 224, 204), warm); shade = lerp(shade, UiPaint(224, 168, 150), warm); low = lerp(low, UiPaint(176, 112, 104), warm);   // skin
    light = lerp(light, UI_RED * 1.12, red); shade = lerp(shade, UI_DARKRED, red); low = lerp(low, UI_BLACK, red);
    light = lerp(light, UI_SOFT, dark); shade = lerp(shade, UI_GRAPHITE, dark); low = lerp(low, UI_BLACK, dark);

    // What is painted on the texture stays readable: seams, zips, strands.
    float usual = lerp(lerp(lerp(0.62, 0.55, warm), 0.13, red), 0.02, dark);
    float drawn = clamp(pow(max(grey, 0.0005) / usual, lerp(0.55, 0.25, dark)), 0.45, 1.35);
    light *= min(drawn, 1.12);
    shade *= clamp(drawn, 0.7, 1.12);

    float3 colour = lerp(shade, light, lit);
    colour = lerp(colour, shade, dots);
    colour = lerp(colour, low, deep);

    // Brows, lashes, the line of the mouth: solid ink, no light on them.
    float drawnFace = s.face * (1.0 - smoothstep(0.10, 0.30, most)) * (1.0 - eye);
    colour = lerp(colour, UI_BLACK, drawnFace);

    // Glossy black: one crisp stripe of paper color.
    float gloss = smoothstep(0.45, 0.72, s.smoothness) * (1.0 - s.hair) * (1.0 - s.face);
    float3 flat0 = normalize(s.normal - up * dot(s.normal, up) * _AnimeShine.y), H = normalize(L + V);
    float hit = saturate(dot(flat0, normalize(H - up * dot(H, up) * _AnimeShine.y)));
    float shine = smoothstep(0.972, 0.980, hit) * gloss * lit;
    colour = lerp(colour, lerp(UI_CREAM, UI_RED * 2.0, red), shine * lerp(0.75, 0.8, red));
    float sky = dot(reflect(-V, s.normal), up);
    colour = lerp(colour, sky > 0.30 || shine > 0.5 ? UI_CREAM : sky > -0.15 ? UiPaint(196, 182, 178) : UI_GRAPHITE, s.metal);

    // Eyes keep their own color: this is where the emotion is.
    float white = 1.0 - smoothstep(0.12, 0.35, (most - min(s.colour.r, min(s.colour.g, s.colour.b))) / max(most, 0.01));
    colour = lerp(colour, saturate(s.colour * lerp(1.9, 1.15, white)), eye);

    // Hair: paper-white band.
    float3 strand = normalize(-s.crown + s.calm * dot(s.crown, s.calm) + s.calm * 0.0001);
    float3 Hh = normalize(back * 0.8 + up * 0.55 + V * 0.4 + L * 0.35);
    float ring = dot(strand, Hh) + _AnimeHaloShape.x + (grey - 0.55) * _AnimeHaloShape.z + (dot(s.normal, right) - dot(s.calm, right)) * _AnimeHaloShape.z * 0.6;
    float halo = step(abs(ring), _AnimeHaloShape.y * 0.75) * s.hair * smoothstep(0.05, 0.35, dot(s.calm, back)) * lit;
    colour = lerp(colour, float3(1.0, 0.985, 0.96), halo * (1.0 - red));

    // Rim: a clean cut-out edge.
    colour = lerp(colour, lerp(UI_CREAM, UI_RED * 1.9, red), s.rim * (1.0 - eye) * (1.0 - drawnFace) * 0.95);
    return max(colour, 0.0);
}

float3 AnimeUiInk(float3 own)
{
    float red = smoothstep(2.6, 4.2, own.r / max(max(own.g, own.b), 0.004)) * smoothstep(0.02, 0.05, own.r);
    return lerp(UI_BLACK, UI_BLACK * 0.8, red);
}

#endif
