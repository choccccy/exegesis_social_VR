using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Exegesis.NchoEyes
{
    /// <summary>
    /// Bakes ncho's LED eye map: one texel per LED texel, carrying which chevron it belongs
    /// to, the blink frame at which it goes dark, and its column index along the strip. The
    /// eye shader does all of its logic from this one point-sampled lookup.
    ///
    /// Sources (read as raw PNG bytes, so their import settings don't matter):
    ///   - ncho_eye_glow_mask.png  — which texels are LEDs (R &gt; 0.5). Equal to blink frame 0.
    ///   - ncho_eye_blink_steps.png — the authored blink. Frame k (0 open .. N-1 closed) is the
    ///     LED region shifted DOWN by 16k rows; frame 0 equals the glow mask and the last frame
    ///     is the first one with no LED lit. White = lit. (The old 6-frame ncho_eye_blink_mask.png
    ///     is still ncho.mat's emission map, but no longer a bake source.)
    /// (Eyeshadow is not baked: the shader draws it from the Eyeshadow Upper/Lower settings.)
    ///
    /// Encoding: each channel stores a small integer n as the byte n * 8 (decode with
    /// round(v * 255 / 8)). Non-LED texels are all zero; every LED texel is non-zero in all
    /// four channels, so no channel is ever a "transparent" zero that a paint tool might eat.
    ///   R = chevron id * 2 + half + 1 (1..8). Chevron id: 0 tex-left rear, 1 tex-left front,
    ///       2 tex-right rear, 3 tex-right front. Half: every chevron is 2 texels thick (each
    ///       texel column holds 2 vertically adjacent texels); half 1 is the lower one in the
    ///       texture, i.e. the more face-forward one. Gaze X peels these rows one at a time.
    ///   G = off frame: first blink frame (1..N-1) where the LED is dark; N = never dark
    ///   B = texel-column index from the chevron's texture-left end + 1
    ///   A = texel-column index from the chevron's texture-right end + 1
    /// Plus a blink-profile block in the top-left corner (see Encode), so gaze Y can shift the
    /// blink window along the strip.
    ///
    /// The UV island is rotated: texture-down is face-forward, so in each texture half the
    /// chevron lower in the texture (larger top-down row) is the FRONT one. See docs/ncho-eyes.md.
    /// </summary>
    public static class NchoEyeLedMapBaker
    {
        public const string GlowMaskPath = "Assets/_exegesis/ncho/ncho_tex/ncho_eye_glow_mask.png";
        public const string BlinkSheetPath = "Assets/_exegesis/ncho/ncho_tex/ncho_eye_blink_steps.png";
        public const string LedMapPath = "Assets/_exegesis/ncho_eyes/ncho_eye_led_map.png";
        public const string ShaderName = "Exegesis/ncho LED Eyes (proto)";

        public const int FrameHeight = 16;
        public const int MaxFrames = 31; // n * 8 must fit a byte
        public const int ChannelStep = 8;
        public const int LedWidth = 2;   // each LED is 2 texels wide, even-aligned
        public const int ProfileWidth = 32; // blink-profile row length (texel columns per chevron, max)
        public const int HeaderRow = 4;     // top-down row of the frame-count texel
        public const int WindowRow = 5;     // top-down rows 5-8: lit-window extents per chevron per frame

        public enum Chevron { TexLeftRear = 0, TexLeftFront = 1, TexRightRear = 2, TexRightFront = 3 }

        public struct LedTexel
        {
            public int X, Row; // Row is top-down, as in an image editor
            public Chevron Chevron;
            public int OffFrame;
            public int Half; // 1 = the more face-forward (lower in the texture) texel of its column
            public int IndexFromLeft, IndexFromRight;
        }

        /// <summary>Top-down RGBA image, so row numbers match Aseprite and the docs.</summary>
        public sealed class Image
        {
            public readonly int Width, Height;
            readonly Color32[] _pixels; // Unity order: bottom-up

            public Image(int width, int height, Color32[] bottomUpPixels)
            {
                Width = width; Height = height; _pixels = bottomUpPixels;
            }

            public Color32 Get(int x, int row) => _pixels[(Height - 1 - row) * Width + x];

            public static Image Load(string assetPath)
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                try
                {
                    if (!tex.LoadImage(File.ReadAllBytes(assetPath)))
                        throw new IOException($"Could not decode {assetPath}");
                    return new Image(tex.width, tex.height, tex.GetPixels32());
                }
                finally { Object.DestroyImmediate(tex); }
            }
        }

        public static bool IsLit(Color32 c) => c.a > 127 && c.r > 127;

        /// <summary>
        /// Number of frames in the authored sheet: frame k is the band 16k rows below the LED
        /// region, and the last frame is the first band with no LED lit (fully closed).
        /// </summary>
        public static int CountFrames(Image glow, Image sheet)
        {
            var leds = new List<Vector2Int>();
            for (int row = 0; row < glow.Height; row++)
                for (int x = 0; x < glow.Width; x++)
                    if (glow.Get(x, row).r > 127) leds.Add(new Vector2Int(x, row));

            foreach (var p in leds)
                if (!IsLit(sheet.Get(p.x, p.y)))
                    throw new System.InvalidOperationException(
                        $"{BlinkSheetPath}: frame 0 must equal the glow mask, but LED texel ({p.x},{p.y}) is dark.");

            for (int k = 1; k < MaxFrames; k++)
            {
                bool any = false;
                foreach (var p in leds)
                {
                    int r = p.y + FrameHeight * k;
                    if (r >= sheet.Height)
                        throw new System.InvalidOperationException($"{BlinkSheetPath}: ran off the image before a fully closed frame.");
                    if (IsLit(sheet.Get(p.x, r))) { any = true; break; }
                }
                if (!any) return k + 1;
            }
            throw new System.InvalidOperationException($"{BlinkSheetPath}: no fully closed frame within {MaxFrames} frames.");
        }

        public static List<LedTexel> Analyze(Image glow, Image sheet)
        {
            int frames = CountFrames(glow, sheet);
            int w = glow.Width, h = glow.Height;
            var isLed = new bool[w, h];
            var leds = new List<Vector2Int>();
            for (int row = 0; row < h; row++)
                for (int x = 0; x < w; x++)
                    if (glow.Get(x, row).r > 127) { isLed[x, row] = true; leds.Add(new Vector2Int(x, row)); }

            // 8-connected components = chevrons.
            var label = new int[w, h];
            var comps = new List<List<Vector2Int>>();
            foreach (var start in leds)
            {
                if (label[start.x, start.y] != 0) continue;
                var comp = new List<Vector2Int>();
                comps.Add(comp);
                var queue = new Queue<Vector2Int>();
                label[start.x, start.y] = comps.Count;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    var p = queue.Dequeue();
                    comp.Add(p);
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = p.x + dx, ny = p.y + dy;
                            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                            if (!isLed[nx, ny] || label[nx, ny] != 0) continue;
                            label[nx, ny] = comps.Count;
                            queue.Enqueue(new Vector2Int(nx, ny));
                        }
                }
            }
            if (comps.Count != 4)
                throw new System.InvalidOperationException(
                    $"Expected 4 LED chevrons in {GlowMaskPath}, found {comps.Count}.");

            // Assign: texture half by mean x; within a half, front = lower in the texture.
            var chevronOf = new Chevron[comps.Count];
            for (int half = 0; half < 2; half++)
            {
                var inHalf = new List<int>();
                for (int i = 0; i < comps.Count; i++)
                    if ((MeanX(comps[i]) < w * 0.5f) == (half == 0)) inHalf.Add(i);
                if (inHalf.Count != 2)
                    throw new System.InvalidOperationException(
                        $"Expected 2 chevrons in texture half {half}, found {inHalf.Count}.");
                bool firstIsFront = MaxRow(comps[inHalf[0]]) > MaxRow(comps[inHalf[1]]);
                int front = firstIsFront ? inHalf[0] : inHalf[1];
                int rear = firstIsFront ? inHalf[1] : inHalf[0];
                chevronOf[front] = half == 0 ? Chevron.TexLeftFront : Chevron.TexRightFront;
                chevronOf[rear] = half == 0 ? Chevron.TexLeftRear : Chevron.TexRightRear;
            }

            var result = new List<LedTexel>(leds.Count);
            for (int i = 0; i < comps.Count; i++)
            {
                int minCol = int.MaxValue, maxCol = int.MinValue;
                foreach (var p in comps[i]) { minCol = Mathf.Min(minCol, p.x); maxCol = Mathf.Max(maxCol, p.x); }

                // Each texel column of a chevron is exactly 2 vertically adjacent texels; the lower
                // (larger row) one is the face-forward half.
                var rowsByCol = new Dictionary<int, List<int>>();
                foreach (var p in comps[i])
                {
                    if (!rowsByCol.TryGetValue(p.x, out var rows)) rowsByCol[p.x] = rows = new List<int>();
                    rows.Add(p.y);
                }
                foreach (var kv in rowsByCol)
                {
                    var r = kv.Value;
                    if (r.Count != 2 || Mathf.Abs(r[0] - r[1]) != 1)
                        throw new System.InvalidOperationException(
                            $"{GlowMaskPath}: chevron {chevronOf[i]} column x={kv.Key} must be exactly 2 vertically adjacent texels (gaze X peels the halves), found rows [{string.Join(",", r)}].");
                }

                foreach (var p in comps[i])
                {
                    int off = frames;
                    for (int k = 1; k < frames; k++)
                    {
                        if (!IsLit(sheet.Get(p.x, p.y + FrameHeight * k))) { off = k; break; }
                    }
                    // Once dark, an LED stays dark for the rest of the blink.
                    for (int k = off + 1; k < frames; k++)
                        if (IsLit(sheet.Get(p.x, p.y + FrameHeight * k)))
                            throw new System.InvalidOperationException(
                                $"{BlinkSheetPath}: LED texel ({p.x},{p.y}) goes dark at frame {off} but is lit again at frame {k}.");
                    int col = p.x;
                    result.Add(new LedTexel
                    {
                        X = p.x, Row = p.y, Chevron = chevronOf[i], OffFrame = off,
                        Half = p.y == Mathf.Max(rowsByCol[p.x][0], rowsByCol[p.x][1]) ? 1 : 0,
                        IndexFromLeft = col - minCol, IndexFromRight = maxCol - col,
                    });
                }
            }
            return result;
        }

        /// <summary>
        /// The blink is a 1-D profile along each chevron: an LED's off frame depends only on its
        /// column (face-vertical position), never its row. Returns profile[chevron][column from
        /// texture-left]. Throws if the art ever breaks that, since gaze-Y shifting relies on it.
        /// </summary>
        public static int[][] BlinkProfiles(List<LedTexel> leds)
        {
            var prof = new int[4][];
            for (int c = 0; c < 4; c++) prof[c] = new int[ProfileWidth];
            foreach (var l in leds)
            {
                if (l.IndexFromLeft >= ProfileWidth)
                    throw new System.InvalidOperationException($"Chevron {l.Chevron} wider than {ProfileWidth} texel columns.");
                int have = prof[(int)l.Chevron][l.IndexFromLeft];
                if (have != 0 && have != l.OffFrame)
                    throw new System.InvalidOperationException(
                        $"Blink is not per-column: chevron {l.Chevron} column {l.IndexFromLeft} has off frames {have} and {l.OffFrame}.");
                prof[(int)l.Chevron][l.IndexFromLeft] = l.OffFrame;
            }
            return prof;
        }

        /// <summary>
        /// The lit window of each chevron at each blink frame: the lowest and highest column
        /// (from texture-left) still lit, or (-1, -1) when none is. Returns [chevron][frame].
        /// Gaze Y uses it to keep a narrow window (a squint) on the strip.
        /// </summary>
        public static (int Lo, int Hi)[][] WindowExtents(int[][] blinkProfiles, int frames)
        {
            var ext = new (int, int)[4][];
            for (int c = 0; c < 4; c++)
            {
                ext[c] = new (int, int)[frames];
                for (int f = 0; f < frames; f++)
                {
                    int lo = -1, hi = -1;
                    for (int col = 0; col < ProfileWidth; col++)
                        if (blinkProfiles[c][col] > f) { if (lo < 0) lo = col; hi = col; }
                    ext[c][f] = (lo, hi);
                }
            }
            return ext;
        }

        /// <summary>
        /// Encodes the analysis into bottom-up RGBA32 pixels (Unity order). Besides the LED
        /// texels, the top-left corner holds the profile block (R = 0 throughout, so it never
        /// reads as an LED):
        ///   rows 0-3 (top-down) = chevron id, x = column from texture-left:
        ///     G = off frame (n*8), B = A = 1 (marker)
        ///   row 4, x = 0: G = frame count N (n*8), B = A = 1
        ///   rows 5-8 = chevron id, x = blink frame: G = lowest lit column + 1, B = highest + 1
        ///     (n*8; both 0 when nothing is lit), A = 1
        /// </summary>
        public static Color32[] Encode(List<LedTexel> leds, int frames, int width, int height)
        {
            var px = new Color32[width * height];
            foreach (var l in leds)
            {
                px[(height - 1 - l.Row) * width + l.X] = new Color32(
                    Enc((int)l.Chevron * 2 + l.Half + 1), Enc(l.OffFrame), Enc(l.IndexFromLeft + 1), Enc(l.IndexFromRight + 1));
            }
            var prof = BlinkProfiles(leds);
            for (int c = 0; c < 4; c++)
                for (int col = 0; col < ProfileWidth; col++)
                    px[(height - 1 - c) * width + col] = new Color32(0, Enc(prof[c][col]), Enc(1), Enc(1));
            px[(height - 1 - HeaderRow) * width] = new Color32(0, Enc(frames), Enc(1), Enc(1));
            var ext = WindowExtents(prof, frames);
            for (int c = 0; c < 4; c++)
                for (int f = 0; f < frames; f++)
                    px[(height - 1 - WindowRow - c) * width + f] = new Color32(0, Enc(ext[c][f].Lo + 1), Enc(ext[c][f].Hi + 1), Enc(1));
            return px;
        }

        public static int Dec(byte b) => Mathf.RoundToInt(b / (float)ChannelStep);
        static byte Enc(int n) => (byte)Mathf.Clamp(n * ChannelStep, 0, 255);

        static float MeanX(List<Vector2Int> c) { float s = 0; foreach (var p in c) s += p.x; return s / c.Count; }
        static int MaxRow(List<Vector2Int> c) { int m = int.MinValue; foreach (var p in c) m = Mathf.Max(m, p.y); return m; }

        public static Color32[] BakeFromSources(out int width, out int height, out List<LedTexel> leds)
        {
            var glow = Image.Load(GlowMaskPath);
            var sheet = Image.Load(BlinkSheetPath);
            width = glow.Width; height = glow.Height;
            leds = Analyze(glow, sheet);
            return Encode(leds, CountFrames(glow, sheet), width, height);
        }

        [MenuItem("Tools/Exegesis/ncho Eyes/Bake LED Map", priority = 300)]
        public static void BakeMenu()
        {
            var px = BakeFromSources(out int w, out int h, out var leds);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            try
            {
                tex.SetPixels32(px);
                File.WriteAllBytes(LedMapPath, tex.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(tex); }

            AssetDatabase.ImportAsset(LedMapPath, ImportAssetOptions.ForceSynchronousImport);
            ConfigureImporter(LedMapPath);

            var counts = new int[4];
            foreach (var l in leds) counts[(int)l.Chevron]++;
            Debug.Log($"[ncho eyes] Baked {LedMapPath}: {leds.Count} LED texels in 4 chevrons " +
                      $"(texL rear {counts[0]}, texL front {counts[1]}, texR rear {counts[2]}, texR front {counts[3]}).");
        }

        public static void ConfigureImporter(string path)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = false;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = false;
            imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Point;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.isReadable = false;
            imp.maxTextureSize = 512;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
        }
    }
}
