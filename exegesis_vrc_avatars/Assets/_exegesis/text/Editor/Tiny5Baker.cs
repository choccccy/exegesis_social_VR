using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Exegesis.Text
{
    /// <summary>
    /// Packs every blob of a .tiny5 file into the three textures the shaders read
    /// (tiny5_text.cginc), and can render a window on the CPU with exactly the shader's rules,
    /// which is what the tests compare against the GIF generator.
    ///
    /// All coordinates here are TOP-DOWN (row 0 = top); the arrays are written bottom-up, as
    /// Unity stores textures, and the shader flips back.
    ///
    /// pixels (RGBA32, sRGB): each blob is a BAND: its canvas rows [first scroll, last scroll +
    ///   HEIGHT), followed by the cursor glyph (font height rows). '#' cells of the cursor glyph
    ///   are white; the shader tints them with the step's cursor colour. Bands stack in columns
    ///   up to MaxColumnRows tall.
    /// order (RGBA32, linear): for each lit pixel, the character that drew it: R + 256 G
    ///   (0 = pre-rolled, always shown).
    /// table (RGBAFloat, linear), one row per blob, one column per step:
    ///   r = (cursorX + 1024) + 4096 (cursorY + 1024)   cursor top-left, window coordinates
    ///   g = band row at the top of the window           (the scroll)
    ///   b = characters shown
    ///   a = (cursor colour as 0xRRGGBB + 1), negative when the cursor is solid (no blink)
    ///   then two metadata rows, one column per blob:
    ///   row B:     (band x, band y, window width, window height)
    ///   row B + 1: (step count, blink ms, cursor glyph width, content rows)
    /// </summary>
    public sealed class Tiny5Baker
    {
        public const int MaxColumnRows = 8192;
        public const int CoordBias = 1024;

        public sealed class Blob
        {
            public string Id;
            public Tiny5Layout Layout;
            public int BandX, BandY, BandWidth, ContentRows;
            public int ScrollMin;
        }

        public int FontHeight { get; }
        public List<Blob> Blobs { get; } = new List<Blob>();
        public int PixelsWidth { get; private set; }
        public int PixelsHeight { get; private set; }
        public int TableWidth { get; private set; }
        public int TableHeight => Blobs.Count + 2;
        public Color32[] Pixels { get; private set; }   // bottom-up, Unity order
        public Color32[] Order { get; private set; }
        public Color[] Table { get; private set; }
        public SortedSet<string> Missing { get; } = new SortedSet<string>();
        public List<string> Problems { get; } = new List<string>();

        public Tiny5Baker(Tiny5Font font, Tiny5Script script)
        {
            FontHeight = font.Height;
            for (int i = 0; i < script.Events.Count; i++)
            {
                var layout = new Tiny5Layout(font, script, i);
                Missing.UnionWith(layout.Missing);
                var id = script.Events[i].Id;
                if (layout.Steps.Count == 0)
                {
                    Problems.Add($"blob '{id}' shows nothing (no lines, or every delay is 0)");
                    continue;
                }
                int scrollMin = layout.Steps.Min(s => s.Scroll);
                int scrollMax = layout.Steps.Max(s => s.Scroll);
                Blobs.Add(new Blob
                {
                    Id = id,
                    Layout = layout,
                    ScrollMin = scrollMin,
                    ContentRows = scrollMax - scrollMin + layout.Config.Height,
                    BandWidth = Math.Max(layout.Config.Width, layout.CursorGlyph.Width),
                });
            }
            Pack();
            Write();
        }

        private void Pack()
        {
            int colX = 0, colW = 0, y = 0, height = 0;
            foreach (var b in Blobs)
            {
                int rows = b.ContentRows + FontHeight;
                if (rows > MaxColumnRows)
                    Problems.Add($"blob '{b.Id}' is {rows} rows tall; the limit is {MaxColumnRows}. Split it.");
                if (y > 0 && y + rows > MaxColumnRows)
                {
                    colX += colW;
                    colW = 0;
                    y = 0;
                }
                b.BandX = colX;
                b.BandY = y;
                y += rows;
                colW = Math.Max(colW, b.BandWidth);
                height = Math.Max(height, y);
            }
            PixelsWidth = Math.Max(1, colX + colW);
            PixelsHeight = Math.Max(1, height);
            TableWidth = Math.Max(1, Math.Max(Blobs.Count, Blobs.Count == 0 ? 1 : Blobs.Max(b => b.Layout.Steps.Count)));
        }

        private int PixelIndex(int x, int yTop) => (PixelsHeight - 1 - yTop) * PixelsWidth + x;
        private int TableIndex(int x, int yTop) => (TableHeight - 1 - yTop) * TableWidth + x;

        private void Write()
        {
            Pixels = new Color32[PixelsWidth * PixelsHeight];
            Order = new Color32[PixelsWidth * PixelsHeight];
            Table = new Color[TableWidth * TableHeight];

            for (int bi = 0; bi < Blobs.Count; bi++)
            {
                var b = Blobs[bi];
                var layout = b.Layout;
                foreach (var kv in layout.Canvas)
                {
                    int row = kv.Key.y - b.ScrollMin;
                    if (row < 0 || row >= b.ContentRows) continue;   // never inside the window
                    int i = PixelIndex(b.BandX + kv.Key.x, b.BandY + row);
                    Pixels[i] = kv.Value.Color;
                    int o = kv.Value.Order;
                    if (o > 65535) { Problems.Add($"blob '{b.Id}' has more than 65535 characters"); o = 65535; }
                    Order[i] = new Color32((byte)(o & 255), (byte)(o >> 8), 0, 255);
                }

                // Cursor glyph, '#' cells white.
                var g = layout.CursorGlyph;
                for (int r = 0; r < g.Rows.Length; r++)
                    for (int c = 0; c < g.Width; c++)
                        if (layout.CellColor(g.Rows[r][c], new Color32(255, 255, 255, 255), out var col))
                            Pixels[PixelIndex(b.BandX + c, b.BandY + b.ContentRows + r)] = col;

                for (int s = 0; s < layout.Steps.Count; s++)
                {
                    var st = layout.Steps[s];
                    float packed = (st.CursorX + CoordBias) + 4096f * (st.CursorY + CoordBias);
                    float colour = ((st.CursorColor.r << 16) | (st.CursorColor.g << 8) | st.CursorColor.b) + 1;
                    Table[TableIndex(s, bi)] = new Color(packed, st.Scroll - b.ScrollMin, st.Shown, st.Blink ? colour : -colour);
                }
                Table[TableIndex(bi, Blobs.Count)] = new Color(b.BandX, b.BandY, layout.Config.Width, layout.Config.Height);
                Table[TableIndex(bi, Blobs.Count + 1)] = new Color(layout.Steps.Count, layout.Config.CursorBlinkMs, g.Width, b.ContentRows);
            }
        }

        // ---------------------------------------------------------------- CPU reference render

        private Color32 PixelAt(int x, int yTop) => Pixels[PixelIndex(x, yTop)];
        private int OrderAt(int x, int yTop) { var c = Order[PixelIndex(x, yTop)]; return c.r + 256 * c.g; }
        private Color TableAt(int x, int yTop) => Table[TableIndex(x, yTop)];

        /// <summary>
        /// The window of blob `blob` at step `step`, decoded from the packed arrays exactly as
        /// tiny5_text.cginc does it. Transparent where nothing is drawn. Top-down, row-major.
        /// </summary>
        public Color32[] RenderWindow(int blob, int step, bool cursorOn)
        {
            int B = Blobs.Count;
            var meta0 = TableAt(blob, B);
            var meta1 = TableAt(blob, B + 1);
            int bandX = (int)meta0.r, bandY = (int)meta0.g, w = (int)meta0.b, h = (int)meta0.a;
            int cursorW = (int)meta1.b, contentRows = (int)meta1.a;
            var st = TableAt(step, blob);
            int packed = (int)st.r;
            int curX = packed % 4096 - CoordBias, curY = packed / 4096 - CoordBias;
            int scroll = (int)st.g, shown = (int)st.b;
            int colour = (int)Mathf.Abs(st.a) - 1;
            var cursorColor = new Color32((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour, 255);

            var outPx = new Color32[w * h];
            for (int wy = 0; wy < h; wy++)
                for (int wx = 0; wx < w; wx++)
                {
                    var c = new Color32(0, 0, 0, 0);
                    int row = wy + scroll;
                    if (row < contentRows)
                    {
                        var p = PixelAt(bandX + wx, bandY + row);
                        if (p.a > 0 && OrderAt(bandX + wx, bandY + row) <= shown) c = p;
                    }
                    if (cursorOn)
                    {
                        int cx = wx - curX, cy = wy - curY;
                        if (cx >= 0 && cx < cursorW && cy >= 0 && cy < FontHeight)
                        {
                            var k = PixelAt(bandX + cx, bandY + contentRows + cy);
                            if (k.a > 0) c = (k.r == 255 && k.g == 255 && k.b == 255) ? cursorColor : k;
                        }
                    }
                    outPx[wy * w + wx] = c;
                }
            return outPx;
        }

        // ---------------------------------------------------------------- textures + metadata

        public Texture2D MakePixelsTexture() => MakeTexture("pixels", PixelsWidth, PixelsHeight, Pixels, linear: false);
        public Texture2D MakeOrderTexture() => MakeTexture("order", PixelsWidth, PixelsHeight, Order, linear: true);

        public Texture2D MakeTableTexture()
        {
            var t = new Texture2D(TableWidth, TableHeight, TextureFormat.RGBAFloat, false, true)
            {
                name = "table", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0,
            };
            t.SetPixels(Table);
            t.Apply(false, true);
            return t;
        }

        private static Texture2D MakeTexture(string name, int w, int h, Color32[] px, bool linear)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, linear)
            {
                name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0,
            };
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        /// <summary>What the FX helpers need, stored as a TextAsset next to the textures.</summary>
        public string MetadataJson()
        {
            var info = new Tiny5TextInfo
            {
                blobs = Blobs.Select((b, i) => new Tiny5TextInfo.BlobInfo
                {
                    id = b.Id,
                    index = i,
                    width = b.Layout.Config.Width,
                    height = b.Layout.Config.Height,
                    characters = b.Layout.CharCount,
                    totalMs = b.Layout.TotalMs,
                    stepStartMs = b.Layout.Steps.Select(s => s.StartMs).ToArray(),
                }).ToArray(),
            };
            return JsonUtility.ToJson(info, true);
        }
    }
}
