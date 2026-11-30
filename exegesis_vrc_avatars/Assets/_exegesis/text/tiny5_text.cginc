// Draws one window of baked tiny5 text: a blob of a .tiny5 file at a reveal step, with its
// cursor. Shared by the HUD (HUD_core.cginc) and the callouts (Callout.shader).
// See docs/tiny5-text.md; the texture layout is documented in Tiny5Baker.cs, and
// Tiny5Baker.RenderWindow is the CPU twin of tiny5Window below (the tests run that one).
//
// Textures are read with Load (exact texels, no sampler slots, no filtering). DX11-class
// targets only, which is everything that runs these shaders (PC VRChat).
#ifndef TINY5_TEXT_INCLUDED
#define TINY5_TEXT_INCLUDED

#define TINY5_FONT_HEIGHT 9
#define TINY5_COORD_BIAS 1024

struct Tiny5Blob
{
    float bandX, bandY, w, h;
    float steps, blinkMs, cursorW, contentRows;
};

// Texel (x, y) with y counted from the TOP, as Tiny5Baker writes it.
float4 tiny5Load(Texture2D<float4> t, float2 size, float x, float y)
{
    return t.Load(int3((int)x, (int)(size.y - 1 - y), 0));
}

float2 tiny5Size(Texture2D<float4> t)
{
    uint w, h;
    t.GetDimensions(w, h);
    return float2(w, h);
}

// Blob count is the table height - 2 (two metadata rows). Out-of-range blobs clamp.
float tiny5BlobCount(Texture2D<float4> table)
{
    return max(tiny5Size(table).y - 2, 0);
}

Tiny5Blob tiny5GetBlob(Texture2D<float4> table, float blob)
{
    float2 ts = tiny5Size(table);
    float n = max(ts.y - 2, 1);
    blob = clamp(round(blob), 0, n - 1);
    float4 m0 = tiny5Load(table, ts, blob, n);
    float4 m1 = tiny5Load(table, ts, blob, n + 1);
    Tiny5Blob b;
    b.bandX = m0.x; b.bandY = m0.y; b.w = m0.z; b.h = m0.w;
    b.steps = max(m1.x, 1); b.blinkMs = m1.y; b.cursorW = m1.z; b.contentRows = m1.w;
    return b;
}

float3 tiny5UnpackColor(float packed)
{
    float3 c = float3(floor(packed / 65536), fmod(floor(packed / 256), 256), fmod(packed, 256)) / 255;
#if !defined(UNITY_COLORSPACE_GAMMA)
    c = GammaToLinearSpace(c);   // the bytes are sRGB, like the pixels texture's
#endif
    return c;
}

// win: whole window pixel, x right / y DOWN from the window's top-left.
// reveal01: 0..1 picks the step (floor(reveal * steps)); the FX helpers key each step's middle.
// Returns straight (non-premultiplied) colour; alpha 0 where nothing is drawn.
float4 tiny5Window(Texture2D<float4> pixels, Texture2D<float4> order, Texture2D<float4> table,
                   float blob, float reveal01, float2 win, float timeSec, bool blinkAllowed)
{
    Tiny5Blob b = tiny5GetBlob(table, blob);
    if (win.x < 0 || win.y < 0 || win.x >= b.w || win.y >= b.h) return 0;

    float2 ts = tiny5Size(table);
    float2 ps = tiny5Size(pixels);
    float step = clamp(floor(saturate(reveal01) * b.steps), 0, b.steps - 1);
    float4 st = tiny5Load(table, ts, step, clamp(round(blob), 0, max(ts.y - 3, 0)));
    float cy = floor(st.r / 4096);
    float cx = st.r - cy * 4096 - TINY5_COORD_BIAS;
    cy -= TINY5_COORD_BIAS;
    float scroll = st.g, shown = st.b;

    float4 c = 0;
    float row = win.y + scroll;
    if (row < b.contentRows)
    {
        float4 p = tiny5Load(pixels, ps, b.bandX + win.x, b.bandY + row);
        float4 o = tiny5Load(order, ps, b.bandX + win.x, b.bandY + row);
        float ord = round(o.r * 255) + 256 * round(o.g * 255);
        if (p.a > 0.5 && ord <= shown) c = float4(p.rgb, 1);
    }

    bool blinks = st.a > 0 && blinkAllowed && b.blinkMs > 0;
    bool cursorOn = !blinks || frac(timeSec * 1000 / (2 * b.blinkMs)) < 0.5;
    float2 k = win - float2(cx, cy);
    if (cursorOn && k.x >= 0 && k.y >= 0 && k.x < b.cursorW && k.y < TINY5_FONT_HEIGHT)
    {
        float4 kc = tiny5Load(pixels, ps, b.bandX + k.x, b.bandY + b.contentRows + k.y);
        if (kc.a > 0.5)
            c = float4(all(kc.rgb > 0.999) ? tiny5UnpackColor(abs(st.a) - 1) : kc.rgb, 1);
    }
    return c;
}

#endif
