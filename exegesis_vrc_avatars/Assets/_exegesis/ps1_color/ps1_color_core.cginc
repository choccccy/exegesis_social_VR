// PS1 color depth: quantize to N levels per channel (31 = the PS1's 5-bit output) with the
// PS1 GPU's 4x4 ordered dither. Pure functions with no Poi types, so the Poi module includes
// this file as-is and the locker inlines it. Documented in docs/ps1-color.md. The C# port in
// Tests/Editor/PS1ColorMath.cs must stay in step with this file.

#ifndef EXEGESIS_PS1_COLOR_CORE_INCLUDED
#define EXEGESIS_PS1_COLOR_CORE_INCLUDED

// The PS1 GPU's dither matrix, in 8-bit units (one 5-bit step = 8 units). Row = y & 3.
static const float PS1_DITHER[16] =
{
    -4,  0, -3,  1,
     2, -2,  3, -1,
    -3,  1, -4,  0,
     3, -1,  2, -2,
};

float PS1DitherOffset(uint2 px)
{
    return PS1_DITHER[(px.y & 3u) * 4u + (px.x & 3u)];
}

// Pixels covered by `arcminutes` of view at the screen center (resolution- and FOV-independent
// size). projYY = UNITY_MATRIX_P[1][1] = cot(vertical FOV / 2), so pixels per radian at the
// center =screenHeight / 2 * projYY.
float PS1DitherCellPixels(float arcminutes, float screenHeight, float projYY)
{
    return max(arcminutes * (3.14159265 / 10800.0) * 0.5 * screenHeight * abs(projYY), 1);
}

// Surface-anchored dither: the cell containing a texel-space coordinate. Negative coordinates
// (UVs outside 0..1) keep the pattern continuous: the int bits are reused, and & 3 on two's
// complement still steps through 0..3.
uint2 PS1SurfaceDitherCell(float2 cellCoord)
{
    return asuint((int2)floor(cellCoord));
}

// 1 while a surface dither cell covers at least 2 screen pixels, falling to 0 at 1 pixel.
// Smaller cells alias into shimmer, so the dither fades out at a distance instead.
// Must be called in uniform control flow (it takes screen-space derivatives).
float PS1SurfaceDitherFade(float2 cellCoord)
{
    float2 w = fwidth(cellCoord);
    float cellsPerPixel = max(w.x, w.y);
    return 1 - saturate((cellsPerPixel - 0.5) / 0.5);
}

// Screen anchor cell size in pixels. sizeMode 1 = View Angle (arcminutes), 0 = fixed pixels.
// Orthographic cameras have no angle, so they always use the pixel size.
float PS1ScreenCellPixels(float sizeMode, float pixels, float arcminutes)
{
    float cell = pixels;
    if (sizeMode >= 0.5 && unity_OrthoParams.w < 0.5)
        cell = PS1DitherCellPixels(arcminutes, _ScreenParams.y, UNITY_MATRIX_P[1][1]);
    return max(cell, 1);
}

// --- Lighting snap -------------------------------------------------------------------------
// To make lighting and shadows step with the dither cells, each pixel's lighting inputs are
// moved to the center of its cell: offset `ds` (in screen pixels) is found from the cell
// coordinate, and each smooth input is extrapolated along its screen derivatives. First-order,
// so it is exact on flat triangles and close on curved ones.

// Longest snap offset, in pixels. Grazing angles and UV seams make the solve blow up; beyond
// this the pixel just keeps its own lighting.
#define PS1_SNAP_MAX_PIXELS 256.0

// Surface anchor: solve [ddx(c) ddy(c)] * ds = cellCenter - c for ds (Cramer's rule).
// Must be called in uniform control flow (derivatives).
float2 PS1SnapOffsetSurface(float2 cellCoord)
{
    float2 dcdx = ddx(cellCoord);
    float2 dcdy = ddy(cellCoord);
    float det = dcdx.x * dcdy.y - dcdy.x * dcdx.y;
    float2 dc = floor(cellCoord) + 0.5 - cellCoord;
    float2 ds = float2(dc.x * dcdy.y - dcdy.x * dc.y, dcdx.x * dc.y - dc.x * dcdx.y) / (abs(det) > 1e-10 ? det : 1);
    bool ok = abs(det) > 1e-10 && dot(ds, ds) < PS1_SNAP_MAX_PIXELS * PS1_SNAP_MAX_PIXELS;
    return ok ? ds : 0;
}

// Screen anchor: offset from this pixel to the center of its screen cell.
float2 PS1SnapOffsetScreen(float2 screenPixels, float cellPixels)
{
    return (floor(screenPixels / cellPixels) + 0.5) * cellPixels - screenPixels;
}

// The main light's screen-space shadow is one value per screen pixel, worked out for whatever
// surface the depth texture holds there. A lookup only belongs to this surface if the depth
// texture agrees with this surface's (extrapolated) eye depth. The tolerance has to be tight:
// avatar parts are separate meshes a few millimeters apart (a panel over a body), and a fixed
// percentage let those pass as one surface. So it is 0.2% of the depth (about 2 mm at 1 m),
// plus this surface's depth change per screen pixel (large at grazing angles, where the
// point-sampled depth texel can be half a pixel off), growing with the lookup's distance in
// pixels for curvature (extrapolation is exact only on flat triangles).
// depthSlope: |ddx(eyeDepth)| + |ddy(eyeDepth)|. distPixels: how far the lookup was moved.
bool PS1DepthMatches(float sceneEyeDepth, float eyeDepth, float depthSlope, float distPixels)
{
    float tolerance = eyeDepth * 0.002 + depthSlope * (1.0 + 0.25 * distPixels);
    return abs(sceneEyeDepth - eyeDepth) <= tolerance;
}

// Moves a screen-space shadow coordinate (ComputeScreenPos form: xy / w = UV) to the center of
// the screen texel it falls in. The shadow mask is sampled with bilinear filtering, so a lookup
// between texel centers (a cell center usually is) blends in the neighboring texels. At an edge
// those belong to the other surface, while the depth check only looked at this one texel.
float4 PS1SnapToTexelCenter(float4 sc, float2 texSize)
{
    float2 uv = sc.xy / max(sc.w, 1e-5);
    uv = (floor(uv * texSize) + 0.5) / texSize;
    return float4(uv * sc.w, sc.zw);
}

static const float2 PS1_NEIGHBORS[8] =
{
    float2(1, 0), float2(-1, 0), float2(0, 1), float2(0, -1),
    float2(1, 1), float2(-1, 1), float2(1, -1), float2(-1, -1),
};

float3 PS1Extrapolate(float3 a, float2 ds) { return a + ddx(a) * ds.x + ddy(a) * ds.y; }
float4 PS1Extrapolate(float4 a, float2 ds) { return a + ddx(a) * ds.x + ddy(a) * ds.y; }

// Exact sRGB curves, extended above 1 so HDR emission keeps its brightness. UnityCG's
// GammaToLinearSpace is a polynomial fit, not the inverse of LinearToGammaSpace, so a value
// already on the grid would drift on every round trip.
float3 PS1LinearToGamma(float3 c)
{
    c = max(c, 0);
    return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(c, 1.0 / 2.4) - 0.055;
}

float3 PS1GammaToLinear(float3 c)
{
    c = max(c, 0);
    return c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4);
}

// Snap a color to `levels` steps per channel (in display/gamma space, as the PS1 did), with
// the ordered dither added first. The offset is shifted by half a unit so it averages to zero:
// the PS1 truncated, which darkened slightly, but here the average brightness is unchanged.
// px: integer pixel coordinate (already divided by the dither scale).
// ditherStrength: 0 = plain rounding, 1 = PS1 amplitude.
float3 PS1Quantize(float3 col, uint2 px, float levels, float ditherStrength)
{
    levels = max(levels, 1);
    float d = (PS1DitherOffset(px) + 0.5) / 8.0 * ditherStrength;
#ifdef UNITY_COLORSPACE_GAMMA
    return max(floor(col * levels + d + 0.5) / levels, 0);
#else
    float3 g = PS1LinearToGamma(col);
    g = max(floor(g * levels + d + 0.5) / levels, 0);
    return PS1GammaToLinear(g);
#endif
}

#endif
