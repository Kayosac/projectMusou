// Anime look of the heroine: all the light is painted, the scene does not affect it. Math only, no Unity here.
// The numbers come from HeroAnime.asset and are shared by all skins. Per material: textures, surface type and smoothness.
#ifndef MUSOU_HERO_ANIME_CORE
#define MUSOU_HERO_ANIME_CORE

float4 _AnimeKey;       // key light: x from the right, y from above, z from the camera; w where the light ends, 0..1
float4 _AnimeSoft;      // x edge softness; y gradient inside the light; z fold strength (AO); w second, deeper shadow
float4 _AnimeTop;       // light at the head, w brightness
float4 _AnimeLow;       // light at the feet
float4 _AnimeShadeTop;  // shadow at the head, w how much more saturated it is than the color
float4 _AnimeShadeLow;  // shadow at the feet, w fill on black
float4 _AnimeGlow;      // warm band on the shadow edge, w strength
float4 _AnimeShine;     // highlights: x strength; y stretch along the body; z reflections on glossy; w sharpness
float4 _AnimeHalo;      // hair halo, w strength
float4 _AnimeHaloShape; // x height; y width; z jaggedness
float4 _AnimeRim;       // rim light, w strength
float4 _AnimeTone;      // x 1 when the frame uses ACES; y cancels the post exposure; z brightest value on screen; w contrast of the frame
float _AnimeVivid;      // saturation of the frame

struct AnimeSkin
{
    float3 colour;
    float metal, smoothness, open; // metallic, smoothness, openness (AO)
    float3 normal;  // with the normal map
    float3 calm;    // calm normal: near-sphere for face and hair, regular for the body
    float3 crown;   // crown direction
    float tall;     // position by height, 0 feet, 1 crown
    float fall;     // 1 where a cast shadow from bangs, collar or sleeve falls
    float rim;      // 1 where the rim light is
    float face, hair; // surface type
};

float AnimeGrey(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

// The light follows the camera but not its pitch: the character is always lit from a flattering side, like in an anime shot.
float3 AnimeKey(float3 right, float3 up, float3 back)
{
    return normalize(right * _AnimeKey.x + up * _AnimeKey.y + back * _AnimeKey.z);
}

float3 AnimeColour(AnimeSkin s, float3 V, float3 right, float3 up, float3 back)
{
    float3 L = AnimeKey(right, up, back);
    float3 N = normalize(lerp(s.normal, s.calm, max(s.face * 0.92, s.hair * 0.45)));
    float grey = AnimeGrey(s.colour);

    // 1. How much light. One crisp edge, plus a soft gradient inside the lit area that carries the volume.
    float turn = dot(N, L) * 0.5 + 0.5;
    turn -= (1.0 - s.open) * _AnimeSoft.z * (1.0 - s.face * 0.7);
    float side = _AnimeKey.w;
    float lit = smoothstep(side - _AnimeSoft.x, side + _AnimeSoft.x, turn) * (1.0 - s.fall);
    float deep = smoothstep(side - 0.20, side - 0.20 - _AnimeSoft.x * 2.0, turn) * _AnimeSoft.w * (1.0 - s.face);
    float eye = s.face * smoothstep(0.55, 0.75, s.smoothness); // eyes and teeth are smooth: shadow barely touches them, so the gaze reads even under the bangs
    lit = lerp(lit, 1.0, eye * 0.8);
    float bloom = smoothstep(side, 1.0, turn); // 0 at the shadow edge, 1 in full light

    // 2. Gradient by height and slope: warm at the top, cooler towards the feet.
    float high = saturate(s.tall * 0.75 + (dot(s.normal, up) * 0.5 + 0.5) * 0.35 - 0.05);
    high = smoothstep(0.0, 1.0, high);
    float3 light = lerp(_AnimeLow.rgb, _AnimeTop.rgb, high) * _AnimeTop.w;
    float3 shade = lerp(_AnimeShadeLow.rgb, _AnimeShadeTop.rgb, high);

    // 3. The shadow is not grey: the color multiplied by itself, so skin goes coral and red goes cherry instead of muddy.
    float3 rich = s.colour * lerp(float3(1.0, 1.0, 1.0), s.colour / max(max(s.colour.r, max(s.colour.g, s.colour.b)), 0.001), _AnimeShadeTop.w);
    float3 dark = rich * shade * lerp(1.0, 0.62, deep);
    float3 bright = s.colour * light * lerp(1.0 - _AnimeSoft.y, 1.0, bloom);

    // 4. Black clothes do not sink into black: a lilac fill that the enemies do not have.
    float black = 1.0 - smoothstep(0.0, 0.10, grey);
    float edge = 1.0 - saturate(dot(s.normal, V));
    float3 lift = _AnimeShadeLow.rgb * _AnimeShadeLow.w * black * (0.35 + 0.65 * high) * (0.6 + 0.8 * edge * edge);

    float3 colour = lerp(dark, bright, lit) + lift;

    // 5. Warm band along the shadow edge, as if light passed through skin and fabric.
    float seam = lit * (1.0 - lit) * 4.0 * (1.0 - s.fall) * (1.0 - s.face * 0.6);
    colour = lerp(colour, colour * (1.0 + _AnimeGlow.rgb * 2.0), seam * _AnimeGlow.w * (1.0 - black));

    // 6. Highlights by roughness. Matte stays quiet, jacket leather glows softly, boot lacquer cuts a crisp stripe.
    float gloss = smoothstep(0.45, 0.72, s.smoothness) * (1.0 - s.hair) * (1.0 - s.face);
    float rough = 1.0 - s.smoothness;
    float3 flat0 = normalize(s.normal - up * dot(s.normal, up) * _AnimeShine.y); // the normal is flattened along the body, so the highlight stretches into a stripe
    float3 H = normalize(L + V);
    float3 Hf = normalize(H - up * dot(H, up) * _AnimeShine.y);
    float hit = saturate(dot(flat0, Hf));
    float wide = lerp(0.990, 0.965, saturate(rough * 1.5 - 0.25)), blur = lerp(0.0010, 0.020, saturate(rough * 1.6 - 0.3)) / max(_AnimeShine.w, 0.05);
    float shine = smoothstep(wide - blur, wide + blur, hit) * gloss * lerp(0.35, 1.0, lit);
    // painted studio reflection: bright top, dark horizon band
    float3 mirror = reflect(-V, s.normal);
    float sky = dot(mirror, up);
    float room = smoothstep(0.02, 0.10, sky) * 0.75 + smoothstep(0.55, 0.62, sky) * 0.35 + smoothstep(-0.25, -0.75, sky) * 0.25;
    float3 paint = lerp(float3(1.0, 1.0, 1.0), s.colour / max(max(s.colour.r, max(s.colour.g, s.colour.b)), 0.02), 0.6 * (1.0 - black));
    colour += paint * light * shine * _AnimeShine.x * lerp(0.30, 0.55, gloss);
    colour += lerp(_AnimeShadeLow.rgb, light, 0.5) * room * gloss * (1.0 - s.metal) * _AnimeShine.z * 0.05;
    colour = lerp(colour, s.colour * (0.18 + room * 1.25) * light + shine * light * 0.8, s.metal);

    // 7. Hair halo: a band across the strands, jagged by the painted strands, moves with the camera.
    float3 strand = normalize(-s.crown + s.calm * dot(s.crown, s.calm) + s.calm * 0.0001);
    float3 Hh = normalize(back * 0.8 + up * 0.55 + V * 0.4 + L * 0.35);
    float ring = dot(strand, Hh) + _AnimeHaloShape.x + (grey - 0.55) * _AnimeHaloShape.z + (dot(s.normal, right) - dot(s.calm, right)) * _AnimeHaloShape.z * 0.6;
    float halo = smoothstep(_AnimeHaloShape.y, _AnimeHaloShape.y * 0.55, abs(ring)) * s.hair * lerp(0.25, 1.0, lit) * smoothstep(0.05, 0.35, dot(s.calm, back)) * smoothstep(0.92, 0.55, dot(s.crown, V)); // fades out from above, otherwise it closes into a ring around the crown
    colour = lerp(colour, _AnimeHalo.rgb * light, halo * _AnimeHalo.w);

    // 8. Thin rim light: picks up a bit of the color it lies on.
    float3 back1 = _AnimeRim.rgb * lerp(float3(1.0, 1.0, 1.0), s.colour / max(max(s.colour.r, max(s.colour.g, s.colour.b)), 0.05), 0.5);
    colour = lerp(colour, back1, s.rim * saturate(_AnimeRim.w));
    return max(colour, 0.0);
}

// Outline color: the same color, only deep and dark, like colored line art in anime.
float3 AnimeInk(float3 colour, float3 ink, float own)
{
    float top = max(max(colour.r, max(colour.g, colour.b)), 0.02);
    float3 pure = colour / top;
    return lerp(ink, pure * pure * pure * 0.12 * smoothstep(0.02, 0.5, top) + ink * 0.35, own);
}

// ACES dulls pure colors: skin turns grey, red turns brown. Here the curve is run backwards, so the screen gets the paint as it was drawn.
// Contrast and saturation from Color Adjustments are cancelled the same way, so the look does not depend on the level.
// Numbers come from AcesTonemap in Color.hlsl, the order from LutBuilderHdr.shader.
float3 AnimeTone(float3 colour)
{
    if (_AnimeTone.x < 0.5) return colour * _AnimeTone.y;
    // The brightest values are compressed smoothly and as a whole, not per channel: otherwise lit skin turns yellow and loses its gradient.
    float most = max(max(colour.r, max(colour.g, colour.b)), 0.001), room = max(_AnimeTone.z - 0.7, 0.01);
    if (most > 0.7) colour *= (0.7 + room * (1.0 - exp((0.7 - most) / room))) / most;
    const float3 luma = float3(0.2722287, 0.6740818, 0.0536895);
    float3 y = float3(dot(colour, float3(0.613097, 0.339523, 0.047379)), dot(colour, float3(0.070194, 0.916354, 0.013452)), dot(colour, float3(0.020616, 0.109570, 0.869815)));
    float grey = dot(y, luma);
    y = clamp(grey + (y - grey) / 0.93, 0.0, 0.94);
    float3 a = 1.0 - 0.983729 * y, b = 0.0245786 - 0.4329510 * y, c = -(0.000090537 + 0.238081 * y);
    float3 x = (-b + sqrt(max(b * b - 4.0 * a * c, 0.0))) / (2.0 * a);
    grey = dot(x, luma);
    x = max(grey + (x - grey) / 0.96, 0.0);
    grey = dot(x, luma);
    x = max(grey + (x - grey) / max(_AnimeVivid, 0.2), 0.00001);
    x = 0.18 * pow(x / 0.18, 1.0 / max(_AnimeTone.w, 0.2));
    x = float3(dot(x, float3(1.704859, -0.621715, -0.083299)), dot(x, float3(-0.130078, 1.140734, -0.010560)), dot(x, float3(-0.023964, -0.128975, 1.153013)));
    return max(x, 0.0) * _AnimeTone.y;
}

#endif
