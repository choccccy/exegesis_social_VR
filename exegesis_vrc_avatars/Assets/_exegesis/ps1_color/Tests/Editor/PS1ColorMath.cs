using System;

namespace Exegesis.PS1Color.Tests
{
    /// <summary>
    /// C# port of ps1_color_core.cginc (linear color space path), one channel at a time.
    /// Keep in step with the shader.
    /// </summary>
    static class PS1ColorMath
    {
        public static readonly float[] Dither =
        {
            -4,  0, -3,  1,
             2, -2,  3, -1,
            -3,  1, -4,  0,
             3, -1,  2, -2,
        };

        public static float DitherOffset(int x, int y) => Dither[(y & 3) * 4 + (x & 3)];

        public static float DitherCellPixels(float arcminutes, float screenHeight, float projYY) =>
            Math.Max(arcminutes * (3.14159265f / 10800f) * 0.5f * screenHeight * Math.Abs(projYY), 1);

        /// <summary>Surface anchor: the 0..3 pattern index along one axis (the shader's asuint(int) & 3).</summary>
        public static int SurfaceCellIndex(float cellCoord) => (int)Math.Floor(cellCoord) & 3;

        /// <summary>Surface anchor fade from cells per screen pixel (the shader's max fwidth).</summary>
        public static float SurfaceFade(float cellsPerPixel) => 1 - Math.Min(Math.Max((cellsPerPixel - 0.5f) / 0.5f, 0), 1);

        /// <summary>
        /// Lighting snap, Surface anchor: given the cell coordinate c and its screen derivatives,
        /// the screen offset that lands on the cell center (the shader's Cramer solve).
        /// </summary>
        public static (float x, float y) SnapOffsetSurface(float cx, float cy, float dxx, float dxy, float dyx, float dyy)
        {
            // dcdx = (dxx, dxy), dcdy = (dyx, dyy)
            float det = dxx * dyy - dyx * dxy;
            float dcx = (float)Math.Floor(cx) + 0.5f - cx, dcy = (float)Math.Floor(cy) + 0.5f - cy;
            float d = Math.Abs(det) > 1e-10f ? det : 1;
            float sx = (dcx * dyy - dyx * dcy) / d, sy = (dxx * dcy - dcx * dxy) / d;
            bool ok = Math.Abs(det) > 1e-10f && sx * sx + sy * sy < 256f * 256f;
            return ok ? (sx, sy) : (0, 0);
        }

        public static float SnapOffsetScreen(float px, float cell) => ((float)Math.Floor(px / cell) + 0.5f) * cell - px;

        // PS1DepthMatches: a screen-space shadow lookup belongs to this surface if the depth texture
        // is within 0.2% of the depth, plus the depth slope (per pixel) scaled by the lookup distance.
        public static bool DepthMatches(float sceneEyeDepth, float eyeDepth, float depthSlope, float distPixels) =>
            Math.Abs(sceneEyeDepth - eyeDepth) <= eyeDepth * 0.002f + depthSlope * (1f + 0.25f * distPixels);

        // PS1SnapToTexelCenter, for one axis: a screen UV moved to the center of its texel.
        public static float SnapToTexelCenter(float uv, float texSize) => ((float)Math.Floor(uv * texSize) + 0.5f) / texSize;

        public static float LinearToGamma(float c)
        {
            c = Math.Max(c, 0);
            return c <= 0.0031308f ? c * 12.92f : 1.055f * (float)Math.Pow(c, 1.0 / 2.4) - 0.055f;
        }

        public static float GammaToLinear(float c)
        {
            c = Math.Max(c, 0);
            return c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4);
        }

        public static float Quantize(float col, int x, int y, float levels, float ditherStrength)
        {
            levels = Math.Max(levels, 1);
            float d = (DitherOffset(x, y) + 0.5f) / 8f * ditherStrength;
            float g = LinearToGamma(col);
            g = Math.Max((float)Math.Floor(g * levels + d + 0.5f) / levels, 0);
            return GammaToLinear(g);
        }
    }
}
