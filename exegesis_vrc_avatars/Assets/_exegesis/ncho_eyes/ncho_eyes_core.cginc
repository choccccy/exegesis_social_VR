// ncho LED eyes — the whole behaviour, as a function over the point-sampled LED map.
// Kept free of any lighting/pipeline code so the prototype shader and the Poiyomi module both
// include it as-is. Layout, LED-map encoding and calibration are documented in
// docs/ncho-eyes.md; the map is baked by NchoEyeLedMapBaker.cs.

#ifndef NCHO_EYES_CORE_INCLUDED
#define NCHO_EYES_CORE_INCLUDED

struct NchoEyeInputs
{
    float lidL, lidR;         // VRCFT v2/EyeLidLeft/Right: 0 closed, 0.75 relaxed open, 1 wide
    float squintL, squintR;   // VRCFT v2/EyeSquintLeft/Right: 0..1
    float gazeX, gazeY;       // VRCFT v2/EyeX/EyeY: -1..1 (negative X = looking toward ncho's left)
    float trackingActive;     // VRCFT EyeTrackingActive: 0 => neutral static
    float shadow;             // eyeshadow toggle: on (> 0.5) dims the top of each chevron
    float gazeXEnable;        // 0: both chevrons always lit, gaze X ignored
};

struct NchoEyeSettings
{
    float swapSides;          // 0: texture-left half is ncho's RIGHT (verified in editor). 1: swapped.
    // Per TEXTURE half (a UV-layout fact, so Swap Sides never affects it).
    // 0: face-up is toward the chevron's texture-right end. 1: toward texture-left.
    float upFlipTexL, upFlipTexR;
    float gazeXDeadzone;      // |gaze X| at or below this: all 4 rows of each side lit
    float gazeXRange;         // |gaze X| at which the last peel step is reached
    float gazeXMaxPeel;       // rows peeled at the extreme (1-3): 2 = one whole chevron
    float gazeYMaxShift;      // texel columns the blink window moves at full gaze Y
    float gazeYFullAtUp;      // gaze Y (looking up) at which the shift reaches gazeYMaxShift
    float gazeYFullAtDown;    // |gaze Y| (looking down) at which it does
    float gazeYDeadzoneUp;    // gaze Y (looking up) at or below this: no shift
    float gazeYDeadzoneDown;  // |gaze Y| (looking down) at or below this: no shift
    float gazeYKeepVisible;   // texel columns of the lit window gaze Y never pushes off the strip
    float lidOpenAt;          // lid at/above this: fully open (frame 0)
    float lidClosedAt;        // lid below this: fully closed (last frame)
    float squintOn, squintFull;
    float squintMax;          // how closed full squint gets, 0..1 of the way to fully closed
    float lidWidenStart, lidWidenFull; // lid range of VRCFT's widen (0.75 -> 1)
    float shadowUpperTexels, shadowLowerTexels; // eyeshadow: texels dimmed at the top and bottom...
    float shadowLevel;                          // ...to this brightness
    float shadowUpperWiden, shadowLowerWiden;   // texels each band retracts by at full widen
};

struct NchoEyeLed
{
    bool  isLed;
    bool  isNchoLeft;
    bool  isFront;
    int   chevronId;          // 0 texL rear, 1 texL front, 2 texR rear, 3 texR front
    int   depth;              // 0..3 across the side, rear to front: rear back/front half, front back/front half
    int   offFrame;           // first blink frame at which this LED is dark; N = never
    int   fromTexLeft;        // column index from the chevron's texture-left end
    int   fromTexRight;
    bool  bottomIsTexLeft;    // face-down end of this chevron is its texture-left end
};

int NchoEyeDecode(float v) { return (int)round(v * 255.0 / 8.0); } // byte = n * 8

NchoEyeLed NchoEyeDecodeTexel(float4 t, NchoEyeSettings s)
{
    NchoEyeLed led;
    int r = NchoEyeDecode(t.r);
    led.isLed = r > 0;
    led.chevronId = max(r - 1, 0) >> 1;     // R = chevron * 2 + half + 1
    bool texLeft = led.chevronId < 2;
    led.isNchoLeft = (s.swapSides > 0.5) ? texLeft : !texLeft;
    led.isFront = (led.chevronId & 1) == 1;
    led.depth = (led.isFront ? 2 : 0) + (max(r - 1, 0) & 1);
    led.offFrame = NchoEyeDecode(t.g);
    led.fromTexLeft = NchoEyeDecode(t.b) - 1;
    led.fromTexRight = NchoEyeDecode(t.a) - 1;
    float upFlip = texLeft ? s.upFlipTexL : s.upFlipTexR;
    led.bottomIsTexLeft = upFlip < 0.5;
    return led;
}

// The profile block in the map's top-left corner (top-down rows):
//   rows 0-3 = chevron id, x = column: G = off frame (n*8)
//   row 4, x 0: G = frame count (n*8)
//   rows 5-8 = chevron id, x = blink frame: G = lowest lit column + 1, B = highest + 1 (n*8)
// The blink is a 1-D profile along each chevron, so gaze Y can move it by reading a shifted
// column.
float4 NchoEyeProfile(Texture2D<float4> map, int chevronId, int column)
{
    uint w, h;
    map.GetDimensions(w, h);
    return map.Load(int3(column, (int)h - 1 - chevronId, 0));
}

int NchoEyeFrameCount(Texture2D<float4> map)
{
    uint w, h;
    map.GetDimensions(w, h);
    return max(NchoEyeDecode(map.Load(int3(0, (int)h - 1 - 4, 0)).g), 2);
}

// Blink frame 0 (open) .. frames-1 (closed), from the authored sheet ncho_eye_blink_steps.png.
// Lid: open at lidOpenAt, closed below lidClosedAt, the frames in between spread evenly. (With
// the old 6-frame sheet, 0.5 and 0.1 this is exactly the old [ncho]_blink clip.)
// Squint: just above squintOn it closes one frame, up to squintMax of the way at squintFull.
// Stateless: the eye takes whichever of lid and squint is more closed.
int NchoEyeBlinkFrame(float lid, float squint, NchoEyeSettings s, int frames)
{
    float span = max(s.lidOpenAt - s.lidClosedAt, 1e-4);
    int frame = (int)ceil((s.lidOpenAt - lid) / span * (frames - 2) - 1e-4);
    frame = clamp(frame, 0, frames - 1);
    if (squint > s.squintOn)
    {
        float t = saturate((squint - s.squintOn) / max(s.squintFull - s.squintOn, 1e-4));
        // Squint Max picks the NEAREST frame: 0.867 x 15 = 13.005 must mean frame 13, not 14.
        int maxFrame = max(1, (int)round(saturate(s.squintMax) * (frames - 1)));
        int sq = max(1, (int)ceil(t * maxFrame - 1e-4));
        frame = max(frame, sq);
    }
    return frame;
}

// Gaze Y moves the blink window (and the eyeshadow with it) along the strip, one texel column
// at a time: nothing within the deadzone (up or down), then up to gazeYMaxShift columns, reached at
// gazeYFullAtUp looking up and gazeYFullAtDown looking down (trackers rarely report the two
// directions symmetrically).
int NchoEyeGazeShift(float gazeY, NchoEyeSettings s)
{
    float fullAt = gazeY >= 0 ? s.gazeYFullAtUp : s.gazeYFullAtDown;
    float dz = min(gazeY >= 0 ? s.gazeYDeadzoneUp : s.gazeYDeadzoneDown, fullAt - 1e-3);
    float y = saturate((abs(gazeY) - dz) / max(fullAt - dz, 1e-4));
    return (int)round(sign(gazeY) * y * s.gazeYMaxShift);
}

// Limits a displacement t (in columns from texture-left, + = toward texture-right) of this
// chevron's lit window at `frame` so at least min(window width, gazeYKeepVisible) of its
// columns stay on the strip of `len` columns. An open eye (the whole strip) can slide well off;
// a 4-column squint stays whole.
int NchoEyeKeepVisible(int t, Texture2D<float4> map, int chevronId, int frame, int len, NchoEyeSettings s)
{
    uint w, h;
    map.GetDimensions(w, h);
    float4 e = map.Load(int3(frame, (int)h - 1 - 5 - chevronId, 0));
    int lo = NchoEyeDecode(e.g) - 1, hi = NchoEyeDecode(e.b) - 1;
    if (lo < 0) return t; // nothing lit
    int k = min(hi - lo + 1, max((int)round(s.gazeYKeepVisible), 1));
    return clamp(t, k - 1 - hi, len - k - lo);
}

// Gaze X: how many depth rows of a side to peel, + = from the front (looking toward this side),
// - = from the rear (looking away). Nothing within the deadzone; the first row goes just past it
// and the last (gazeXMaxPeel) at gazeXRange, the steps between spread evenly.
int NchoEyeGazePeel(float toward, NchoEyeSettings s)
{
    float a = abs(toward);
    if (a <= s.gazeXDeadzone) return 0;
    int n = clamp((int)round(s.gazeXMaxPeel), 1, 3);
    float t = saturate((a - s.gazeXDeadzone) / max(s.gazeXRange - s.gazeXDeadzone, 1e-4));
    int p = 1 + (int)floor(t * (n - 1) + 1e-4);
    return toward > 0 ? p : -p;
}

// Widen (lid above lidWidenStart): how many texels a band of `texels` retracts by at this lid,
// stepping one texel at a time up to `widenTexels` at lidWidenFull.
float NchoEyeWidenedBand(float texels, float widenTexels, float lid, NchoEyeSettings s)
{
    float w = saturate((lid - s.lidWidenStart) / max(s.lidWidenFull - s.lidWidenStart, 1e-4));
    return max(round(texels) - round(w * widenTexels), 0);
}

// Is this column within `texels` of a chevron end (one eyeshadow band)?
bool NchoEyeShadowBand(int fromEnd, float texels)
{
    return fromEnd < (int)round(texels);
}

// Emission level for one texel: 0 where dark; on the active chevron where the blink window is
// open, 1, dimmed at the top and bottom while eyeshadow is on.
float NchoEyeLevel(NchoEyeLed led, NchoEyeInputs i, NchoEyeSettings s, Texture2D<float4> map)
{
    if (!led.isLed) return 0;

    // Not tracking: neutral static - relaxed open (0.75, not widened), no shift, gaze centred.
    if (i.trackingActive < 0.5)
    {
        i.lidL = 0.75; i.lidR = 0.75; i.squintL = 0; i.squintR = 0; i.gazeX = 0; i.gazeY = 0;
    }

    // Gaze X (VRCFT: -X = looking left). Within +-deadzone all 4 depth rows of each side are lit.
    // Past it the side looked toward peels rows from the front, and the other side from the rear,
    // one row per step (Max Peel 2 = down to one chevron). Gaze X disabled: nothing peels.
    if (i.gazeXEnable > 0.5)
    {
        float toward = led.isNchoLeft ? -i.gazeX : i.gazeX; // + = looking toward this side
        int peel = NchoEyeGazePeel(toward, s);
        if (peel > 0 && led.depth >= 4 - peel) return 0;
        if (peel < 0 && led.depth < -peel) return 0;
    }

    float lid    = led.isNchoLeft ? i.lidL : i.lidR;
    float squint = led.isNchoLeft ? i.squintL : i.squintR;
    int frame = NchoEyeBlinkFrame(lid, squint, s, NchoEyeFrameCount(map));

    // This LED shows the state of the column `t` before it (t = the window's displacement
    // toward texture-right); columns shifted in from beyond the end are dark.
    int len = led.fromTexLeft + led.fromTexRight + 1;
    int shift = NchoEyeGazeShift(i.gazeY, s);
    int tGaze = led.bottomIsTexLeft ? shift : -shift;
    int t = NchoEyeKeepVisible(tGaze, map, led.chevronId, frame, len, s);
    int src = led.fromTexLeft - t;
    if (src < 0 || src >= len) return 0;

    float4 p = NchoEyeProfile(map, led.chevronId, src);
    if (frame >= NchoEyeDecode(p.g)) return 0;

    if (i.shadow < 0.5) return 1.0;
    // Eyeshadow: a band at each end. Measured at the GAZE-shifted column, not the clamped one, so
    // it moves with gaze Y but stays put while Keep Visible slides the lit window to hold a
    // squint on the strip (otherwise the bands jump by the clamp as the squint opens: at full
    // gaze down, squint 0.5 showed 4 bright texels, then 0.43 flipped the top 2 to eyeshadow).
    // Past either end it counts as inside that end's band.
    int gazeSrc = led.fromTexLeft - tGaze;
    int srcFromBottom = led.bottomIsTexLeft ? gazeSrc : len - 1 - gazeSrc;
    // Widen winds both bands back toward their ends, a texel at a time.
    bool shaded = NchoEyeShadowBand(len - 1 - srcFromBottom, NchoEyeWidenedBand(s.shadowUpperTexels, s.shadowUpperWiden, lid, s))
               || NchoEyeShadowBand(srcFromBottom, NchoEyeWidenedBand(s.shadowLowerTexels, s.shadowLowerWiden, lid, s));
    return shaded ? s.shadowLevel : 1.0;
}

// Debug visualisations (0 = off). Returns rgb; alpha = 1 when the debug view owns the pixel.
float4 NchoEyeDebug(int view, NchoEyeLed led, NchoEyeInputs i, NchoEyeSettings s, Texture2D<float4> map)
{
    if (view == 0 || !led.isLed) return 0;
    if (view == 1) // chevron: red = ncho-left, blue = ncho-right; brighter toward the front, per half
    {
        float b = 0.25 + 0.25 * led.depth;
        return float4(led.isNchoLeft ? float3(b, 0, 0) : float3(0, 0, b), 1);
    }
    if (view == 2) // blink off-frame: dark = goes out first, white = stays lit longest
        return float4(((float)led.offFrame / NchoEyeFrameCount(map)).xxx, 1);
    if (view == 3) // face-vertical: black at the bottom, green at the top
    {
        int fromBottom = led.bottomIsTexLeft ? led.fromTexLeft : led.fromTexRight;
        return float4(0, fromBottom / max(1.0, (float)(led.fromTexLeft + led.fromTexRight)), 0, 1);
    }
    if (view == 4) // emission level
        return float4(max(NchoEyeLevel(led, i, s, map), 0.05).xxx, 1);
    return 0;
}

#endif
