using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Baker = Exegesis.NchoEyes.NchoEyeLedMapBaker;

namespace Exegesis.NchoEyes.Tests
{
    /// <summary>
    /// Pins the LED map against its sources. The key property: every frame of the authored
    /// blink sheet is reproducible from the map alone, so the eyes blink exactly as drawn.
    /// </summary>
    public class NchoEyeLedMapTests
    {
        Baker.Image _glow, _sheet;

        [OneTimeSetUp]
        public void Load()
        {
            _glow = Baker.Image.Load(Baker.GlowMaskPath);
            _sheet = Baker.Image.Load(Baker.BlinkSheetPath);
        }

        [Test]
        public void FourChevrons_TwoPerHalf_FrontBelowRearInTexture()
        {
            var leds = Baker.Analyze(_glow, _sheet);
            var byChevron = leds.GroupBy(l => l.Chevron).ToDictionary(g => g.Key, g => g.ToList());
            Assert.AreEqual(4, byChevron.Count);

            Assert.That(byChevron[Baker.Chevron.TexLeftFront].Max(l => l.Row),
                Is.GreaterThan(byChevron[Baker.Chevron.TexLeftRear].Max(l => l.Row)));
            Assert.That(byChevron[Baker.Chevron.TexRightFront].Max(l => l.Row),
                Is.GreaterThan(byChevron[Baker.Chevron.TexRightRear].Max(l => l.Row)));

            float mid = _glow.Width * 0.5f;
            Assert.That(byChevron[Baker.Chevron.TexLeftFront].Concat(byChevron[Baker.Chevron.TexLeftRear]).All(l => l.X < mid));
            Assert.That(byChevron[Baker.Chevron.TexRightFront].Concat(byChevron[Baker.Chevron.TexRightRear]).All(l => l.X >= mid));
        }

        /// <summary>
        /// Gaze X peels each chevron half by half, so every texel column holds exactly one texel
        /// of each half, the face-forward (half 1) one lower in the texture, and R encodes both.
        /// </summary>
        [Test]
        public void EveryColumn_HasOneTexelOfEachHalf_ForwardIsLower()
        {
            var leds = Baker.Analyze(_glow, _sheet);
            foreach (var col in leds.GroupBy(l => (l.Chevron, l.X)))
            {
                var c = col.OrderBy(l => l.Row).ToList();
                Assert.AreEqual(2, c.Count, $"{col.Key} texel count");
                Assert.AreEqual(1, c[1].Row - c[0].Row, $"{col.Key} rows must be adjacent");
                Assert.AreEqual(0, c[0].Half, $"{col.Key} upper texel is the back half");
                Assert.AreEqual(1, c[1].Half, $"{col.Key} lower texel is the front half");
            }

            var img = new Baker.Image(_glow.Width, _glow.Height,
                Baker.Encode(leds, Baker.CountFrames(_glow, _sheet), _glow.Width, _glow.Height));
            foreach (var l in leds)
                Assert.AreEqual((int)l.Chevron * 2 + l.Half + 1, Baker.Dec(img.Get(l.X, l.Row).r), $"R at ({l.X},{l.Row})");
        }

        [Test]
        public void LedCount_EqualsGlowMaskLitTexels()
        {
            int lit = 0;
            for (int row = 0; row < _glow.Height; row++)
                for (int x = 0; x < _glow.Width; x++)
                    if (_glow.Get(x, row).r > 127) lit++;
            Assert.AreEqual(lit, Baker.Analyze(_glow, _sheet).Count);
        }

        [Test]
        public void EveryLed_IsTwoTexelsWide_EvenAligned()
        {
            var set = Baker.Analyze(_glow, _sheet).Select(l => (l.X, l.Row)).ToHashSet();
            foreach (var (x, row) in set)
                Assert.IsTrue(set.Contains((x ^ 1, row)), $"LED texel ({x},{row}) has no 2-wide partner");
        }

        /// <summary>
        /// Rebuild every frame of the authored blink sheet from the map (lit iff offFrame &gt; k)
        /// and compare it to the sheet over its whole frame band. Pixel-exact, so a lit pixel
        /// drawn anywhere but an LED fails too.
        /// </summary>
        [Test]
        public void BlinkSheetFrames_ReproducedExactly()
        {
            var leds = Baker.Analyze(_glow, _sheet);
            int frames = Baker.CountFrames(_glow, _sheet);
            var offAt = leds.ToDictionary(l => (l.X, l.Row), l => l.OffFrame);
            int ledTop = leds.Min(l => l.Row) - (leds.Min(l => l.Row) % Baker.FrameHeight);

            for (int k = 0; k < frames; k++)
            {
                int bandTop = ledTop + Baker.FrameHeight * k;
                for (int row = bandTop; row < bandTop + Baker.FrameHeight; row++)
                    for (int x = 0; x < _sheet.Width; x++)
                    {
                        bool expected = Baker.IsLit(_sheet.Get(x, row));
                        bool actual = offAt.TryGetValue((x, row - Baker.FrameHeight * k), out int off) && off > k;
                        if (expected != actual)
                            Assert.Fail($"Frame {k}: texel ({x},{row}) sheet={expected} map={actual}");
                    }
            }
        }

        [Test]
        public void BlinkSheet_StartsOpen_EndsClosed_FitsTheEncoding()
        {
            int frames = Baker.CountFrames(_glow, _sheet);
            Assert.That(frames, Is.InRange(2, Baker.MaxFrames));
            var leds = Baker.Analyze(_glow, _sheet);
            Assert.That(leds.All(l => l.OffFrame >= 1 && l.OffFrame <= frames - 1),
                "every LED must be lit in frame 0 and dark by the last frame");
        }

        /// <summary>
        /// Gaze Y shifts the blink window by reading the per-chevron profile block, so every
        /// LED's own off frame must equal its column's profile entry (blink is per-column).
        /// </summary>
        [Test]
        public void BlinkProfile_MatchesEveryLedsOffFrame()
        {
            var leds = Baker.Analyze(_glow, _sheet);
            var prof = Baker.BlinkProfiles(leds);
            foreach (var l in leds)
                Assert.AreEqual(l.OffFrame, prof[(int)l.Chevron][l.IndexFromLeft],
                    $"LED ({l.X},{l.Row}) {l.Chevron} col {l.IndexFromLeft}");

            int frames = Baker.CountFrames(_glow, _sheet);
            var px = Baker.Encode(leds, frames, _glow.Width, _glow.Height);
            var img = new Baker.Image(_glow.Width, _glow.Height, px);
            for (int c = 0; c < 4; c++)
                for (int col = 0; col < Baker.ProfileWidth; col++)
                {
                    var t = img.Get(col, c);
                    Assert.AreEqual(0, t.r, "profile texel must not read as an LED");
                    Assert.AreEqual(prof[c][col], Baker.Dec(t.g));
                }
            var header = img.Get(0, Baker.HeaderRow);
            Assert.AreEqual(0, header.r, "header texel must not read as an LED");
            Assert.AreEqual(frames, Baker.Dec(header.g), "frame-count header");
        }

        /// <summary>
        /// Gaze Y keeps a narrow window on the strip from the per-frame window extents, so they
        /// must be exactly the lit columns of each frame (and frame 0 the whole chevron).
        /// </summary>
        [Test]
        public void WindowExtents_MatchTheBlinkProfile()
        {
            var leds = Baker.Analyze(_glow, _sheet);
            var prof = Baker.BlinkProfiles(leds);
            int frames = Baker.CountFrames(_glow, _sheet);
            var img = new Baker.Image(_glow.Width, _glow.Height, Baker.Encode(leds, frames, _glow.Width, _glow.Height));
            for (int c = 0; c < 4; c++)
            {
                int width = 0;
                foreach (var l in leds) if ((int)l.Chevron == c) width = System.Math.Max(width, l.IndexFromLeft + 1);
                for (int f = 0; f < frames; f++)
                {
                    int lo = -1, hi = -1;
                    for (int col = 0; col < width; col++)
                        if (prof[c][col] > f) { if (lo < 0) lo = col; hi = col; }
                    var t = img.Get(f, Baker.WindowRow + c);
                    Assert.AreEqual(0, t.r, "window texel must not read as an LED");
                    Assert.AreEqual(lo + 1, Baker.Dec(t.g), $"chevron {c} frame {f} lowest lit column");
                    Assert.AreEqual(hi + 1, Baker.Dec(t.b), $"chevron {c} frame {f} highest lit column");
                    if (f == 0) Assert.AreEqual((0, width - 1), (lo, hi), $"chevron {c}: frame 0 must light the whole strip");
                    if (f == frames - 1) Assert.AreEqual(-1, lo, $"chevron {c}: the last frame must be dark");
                }
            }
        }

        /// <summary>The committed map is exactly what a fresh bake produces.</summary>
        [Test]
        public void CommittedMap_MatchesFreshBake()
        {
            Assert.IsTrue(File.Exists(Baker.LedMapPath),
                $"{Baker.LedMapPath} missing — run Tools > Exegesis > ncho Eyes > Bake LED Map");
            var committed = Baker.Image.Load(Baker.LedMapPath);
            var fresh = Baker.BakeFromSources(out int w, out int h, out _);
            Assert.AreEqual(w, committed.Width);
            Assert.AreEqual(h, committed.Height);
            var freshImg = new Baker.Image(w, h, fresh);
            for (int row = 0; row < h; row++)
                for (int x = 0; x < w; x++)
                {
                    Color32 a = committed.Get(x, row), b = freshImg.Get(x, row);
                    if (a.r != b.r || a.g != b.g || a.b != b.b || a.a != b.a)
                        Assert.Fail($"LED map differs at ({x},{row}): committed {a}, fresh {b} — re-bake.");
                }
        }

        [Test]
        public void ProtoShader_CompilesWithoutErrors()
        {
            var shader = Shader.Find(Baker.ShaderName);
            Assert.IsNotNull(shader, $"Shader '{Baker.ShaderName}' not found");
            var errors = ShaderUtil.GetShaderMessages(shader)
                .Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                .Select(m => $"{m.file}:{m.line} {m.message}").ToArray();
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader), string.Join("\n", errors));
        }

        [Test]
        public void LedMapImporter_IsPointUncompressedLinearNoMips()
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(Baker.LedMapPath);
            Assert.IsNotNull(imp, "LED map not imported");
            Assert.AreEqual(FilterMode.Point, imp.filterMode);
            Assert.IsFalse(imp.mipmapEnabled);
            Assert.IsFalse(imp.sRGBTexture);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, imp.textureCompression);
        }
    }
}
