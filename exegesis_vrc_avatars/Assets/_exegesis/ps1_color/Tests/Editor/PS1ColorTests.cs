using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Exegesis.PS1Color.Tests
{
    /// <summary>
    /// The color-depth math (through the C# port) and that the port matches the shader.
    /// See docs/ps1-color.md.
    /// </summary>
    public class PS1ColorTests
    {
        const string Core = "Assets/_exegesis/ps1_color/ps1_color_core.cginc";
        const float Levels = 31;

        [Test]
        public void DitherMatrix_MatchesTheShader()
        {
            string core = File.ReadAllText(Core);
            var block = Regex.Match(core, @"PS1_DITHER\[16\]\s*=\s*\{([^}]*)\}").Groups[1].Value;
            var values = Regex.Matches(block, @"-?\d+").Cast<Match>().Select(m => float.Parse(m.Value)).ToArray();
            CollectionAssert.AreEqual(PS1ColorMath.Dither, values);
        }

        [Test]
        public void DitherMatrix_IsThePS1Pattern_AndCenteredAfterTheHalfUnitShift()
        {
            CollectionAssert.AreEquivalent(new float[] { -4, -4, -3, -3, -2, -2, -1, -1, 0, 0, 1, 1, 2, 2, 3, 3 }, PS1ColorMath.Dither);
            Assert.AreEqual(0, PS1ColorMath.Dither.Select(o => o + 0.5f).Sum(), 1e-6);
        }

        [Test]
        public void GridValues_AreUnchanged_WithoutDither()
        {
            for (int n = 0; n <= 31; n++)
            {
                float lin = PS1ColorMath.GammaToLinear(n / Levels);
                Assert.AreEqual(lin, PS1ColorMath.Quantize(lin, 0, 0, Levels, 0), 1e-5, $"step {n}");
            }
        }

        [Test]
        public void Output_IsAlwaysOnTheGrid()
        {
            for (float v = 0; v <= 1.2f; v += 0.013f)
                for (int y = 0; y < 4; y++)
                    for (int x = 0; x < 4; x++)
                    {
                        float g = PS1ColorMath.LinearToGamma(PS1ColorMath.Quantize(v, x, y, Levels, 1)) * Levels;
                        Assert.AreEqual(System.Math.Round(g), g, 1e-3, $"v={v} at ({x},{y})");
                    }
        }

        [Test]
        public void TileAverage_KeepsTheInputBrightness()
        {
            // Averaged in gamma space over one 4x4 tile, the dithered output is within 1/16 step
            // (the matrix has 8 distinct thresholds) of the input: fewer steps, not darker.
            for (float g0 = 0.02f; g0 < 0.98f; g0 += 0.0173f)
            {
                float lin = PS1ColorMath.GammaToLinear(g0), sum = 0;
                for (int y = 0; y < 4; y++)
                    for (int x = 0; x < 4; x++)
                        sum += PS1ColorMath.LinearToGamma(PS1ColorMath.Quantize(lin, x, y, Levels, 1));
                Assert.AreEqual(g0, sum / 16, 1f / Levels / 16 + 1e-4, $"gamma {g0}");
            }
        }

        static float ProjYY(float vFovDeg) => 1f / (float)System.Math.Tan(vFovDeg * System.Math.PI / 360);

        [Test]
        public void DitherCell_ViewAngle_IsTheSameAngleOnEveryDisplay()
        {
            // 90 degree vertical FOV, 2000 px tall: 1000 px per radian at the center.
            Assert.AreEqual(8 * System.Math.PI / 10800 * 1000, PS1ColorMath.DitherCellPixels(8, 2000, ProjYY(90)), 1e-3);
            // Double the resolution, double the pixels: same apparent size.
            Assert.AreEqual(2 * PS1ColorMath.DitherCellPixels(8, 1080, ProjYY(60)), PS1ColorMath.DitherCellPixels(8, 2160, ProjYY(60)), 1e-4);
            // Wider FOV at the same resolution: fewer pixels per degree, so fewer pixels per cell.
            Assert.Less(PS1ColorMath.DitherCellPixels(8, 2000, ProjYY(100)), PS1ColorMath.DitherCellPixels(8, 2000, ProjYY(60)));
            // Never below one pixel.
            Assert.AreEqual(1, PS1ColorMath.DitherCellPixels(1, 100, ProjYY(120)), 1e-6);
        }

        [Test]
        public void DitherCellFormula_MatchesTheShader()
        {
            string core = File.ReadAllText(Core);
            StringAssert.Contains("arcminutes * (3.14159265 / 10800.0) * 0.5 * screenHeight * abs(projYY)", core);
        }

        [Test]
        public void SurfaceCell_PatternContinuesAcrossNegativeUVs()
        {
            // ... -5 -4 -3 -2 -1 | 0 1 2 3 4 ... must read 3 0 1 2 3 | 0 1 2 3 0: no doubled cell at 0.
            int[] expect = { 3, 0, 1, 2, 3, 0, 1, 2, 3, 0 };
            for (int i = 0; i < expect.Length; i++)
                Assert.AreEqual(expect[i], PS1ColorMath.SurfaceCellIndex(i - 5 + 0.5f), $"cell {i - 5}");
        }

        [Test]
        public void SurfaceFade_FullFromTwoPixelsPerCell_GoneAtOne()
        {
            Assert.AreEqual(1, PS1ColorMath.SurfaceFade(0.1f), 1e-6);   // close up: 10 px per cell
            Assert.AreEqual(1, PS1ColorMath.SurfaceFade(0.5f), 1e-6);   // 2 px per cell
            Assert.AreEqual(0.5f, PS1ColorMath.SurfaceFade(0.75f), 1e-6);
            Assert.AreEqual(0, PS1ColorMath.SurfaceFade(1f), 1e-6);     // 1 px per cell
            Assert.AreEqual(0, PS1ColorMath.SurfaceFade(4f), 1e-6);     // far away
        }

        [Test]
        public void SurfaceFormulas_MatchTheShader()
        {
            string core = File.ReadAllText(Core);
            StringAssert.Contains("asuint((int2)floor(cellCoord))", core);
            StringAssert.Contains("1 - saturate((cellsPerPixel - 0.5) / 0.5)", core);
        }

        [Test]
        public void SnapSurface_LandsOnTheCellCenter_UnderAnAffineMapping()
        {
            // c(s) = c0 + J s with a rotated, sheared, scaled J (cells per pixel), as on a slanted triangle.
            float a = 0.13f, b = 0.05f, c = -0.04f, d = 0.11f;  // dcdx = (a, b), dcdy = (c, d)
            foreach (var (cx, cy) in new[] { (3.1f, 7.9f), (-2.3f, 0.6f), (10.5f, 10.5f), (0.01f, -0.99f) })
            {
                var (sx, sy) = PS1ColorMath.SnapOffsetSurface(cx, cy, a, b, c, d);
                float nx = cx + a * sx + c * sy, ny = cy + b * sx + d * sy;
                Assert.AreEqual(System.Math.Floor(cx) + 0.5, nx, 1e-4, $"x from ({cx},{cy})");
                Assert.AreEqual(System.Math.Floor(cy) + 0.5, ny, 1e-4, $"y from ({cx},{cy})");
            }
        }

        [Test]
        public void SnapSurface_GivesUpOnDegenerateOrHugeOffsets()
        {
            Assert.AreEqual((0f, 0f), PS1ColorMath.SnapOffsetSurface(3.1f, 2.2f, 0.1f, 0.2f, 0.05f, 0.1f)); // det 0 (seam/edge-on)
            Assert.AreEqual((0f, 0f), PS1ColorMath.SnapOffsetSurface(3.1f, 2.2f, 1e-4f, 0, 0, 1e-4f));        // would need > 256 px
        }

        [Test]
        public void SnapScreen_LandsOnTheCellCenter()
        {
            Assert.AreEqual(4f, 0.5f + PS1ColorMath.SnapOffsetScreen(0.5f, 8), 1e-6);
            Assert.AreEqual(12f, 15.5f + PS1ColorMath.SnapOffsetScreen(15.5f, 8), 1e-6);
            Assert.AreEqual(20f, 16.5f + PS1ColorMath.SnapOffsetScreen(16.5f, 8), 1e-6);
        }

        [Test]
        public void SnapFormulas_MatchTheShader()
        {
            string core = File.ReadAllText(Core);
            StringAssert.Contains("float2(dc.x * dcdy.y - dcdy.x * dc.y, dcdx.x * dc.y - dc.x * dcdx.y)", core);
            StringAssert.Contains("#define PS1_SNAP_MAX_PIXELS 256.0", core);
            StringAssert.Contains("(floor(screenPixels / cellPixels) + 0.5) * cellPixels - screenPixels", core);
        }

        [Test]
        public void ShadowDepthCheck_AcceptsThisSurfaceAndRejectsOthers()
        {
            // Facing the camera at 1 m (depth barely changes per pixel).
            Assert.IsTrue(PS1ColorMath.DepthMatches(1.001f, 1f, 1e-5f, 10));   // same surface, depth-buffer error
            Assert.IsFalse(PS1ColorMath.DepthMatches(1.003f, 1f, 1e-5f, 10));  // a panel 3 mm behind
            Assert.IsFalse(PS1ColorMath.DepthMatches(0.985f, 1f, 1e-5f, 10));  // a panel 15 mm in front
            Assert.IsFalse(PS1ColorMath.DepthMatches(50f, 1f, 1e-5f, 10));     // background
            // Grazing: depth changes 5 mm per pixel, so a 6 mm miss on the same surface still passes (tolerance 7 mm).
            Assert.IsTrue(PS1ColorMath.DepthMatches(1.006f, 1f, 0.005f, 0));
        }

        [Test]
        public void ShadowDepthCheck_MatchesTheShader()
        {
            string core = File.ReadAllText(Core);
            StringAssert.Contains("float tolerance = eyeDepth * 0.002 + depthSlope * (1.0 + 0.25 * distPixels);", core);
            string coll = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Core), "PoiModule", "VRLTC_ExegesisPS1Color.poiTemplateCollection"));
            StringAssert.Contains("PS1DepthMatches(PS1_SCENE_EYE_DEPTH(ps1CSc), ps1CSc.w, ps1WSlope, length(ps1Ds))", coll);
            StringAssert.Contains("PS1DepthMatches(PS1_SCENE_EYE_DEPTH(ps1ShadowCoord), ps1ShadowCoord.w, ps1WSlope, 0)", coll);
            StringAssert.Contains("PS1DepthMatches(PS1_SCENE_EYE_DEPTH(ps1Sc), ps1Sc.w, ps1WSlope, length(PS1_NEIGHBORS[ps1K]))", coll);
        }

        [Test]
        public void ShadowLookup_SnapsToTheTexelCenter()
        {
            // 1000-pixel screen: a cell center at pixel 12.0 (a texel corner, where bilinear would
            // blend 4 texels) or 12.9 reads texel 12, centered at 12.5.
            Assert.AreEqual(12.5f / 1000f, PS1ColorMath.SnapToTexelCenter(12.0f / 1000f, 1000), 1e-7);
            Assert.AreEqual(12.5f / 1000f, PS1ColorMath.SnapToTexelCenter(12.9f / 1000f, 1000), 1e-7);
            Assert.AreEqual(12.5f / 1000f, PS1ColorMath.SnapToTexelCenter(12.5f / 1000f, 1000), 1e-7);
            string core = File.ReadAllText(Core);
            StringAssert.Contains("uv = (floor(uv * texSize) + 0.5) / texSize;", core);
        }

        [Test]
        public void HdrEmission_KeepsItsBrightness()
        {
            foreach (float v in new[] { 1.5f, 3f, 8f })
                for (int x = 0; x < 4; x++)
                    Assert.AreEqual(v, PS1ColorMath.Quantize(v, x, 0, Levels, 1), v * 0.05f, $"HDR {v}");
        }
    }
}
