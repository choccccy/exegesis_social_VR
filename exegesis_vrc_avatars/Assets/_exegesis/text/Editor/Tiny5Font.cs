using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Exegesis.Text
{
    /// <summary>
    /// The tiny5mk2 bitmap font, as exported by Tools/fonts/tiny5_export.py. Each glyph is rows of
    /// one character per pixel: '.' background, '#' text colour, a palette letter for a fixed
    /// colour. See docs/tiny5-text.md.
    /// </summary>
    public sealed class Tiny5Font
    {
        public const string DefaultPath = "Assets/_exegesis/text/tiny5mk2.font.json";

        [Serializable] private class PaletteEntry { public string key; public int r, g, b; }
        [Serializable] private class GlyphEntry { public string ch; public int width; public string[] rows; }
        [Serializable] private class FontFile
        {
            public string name;
            public int height;
            public PaletteEntry[] palette;
            public GlyphEntry errorGlyph;
            public GlyphEntry[] glyphs;
        }

        public sealed class Glyph
        {
            public int Width;
            public string[] Rows;
        }

        public int Height { get; }
        public Glyph ErrorGlyph { get; }
        private readonly Dictionary<string, Glyph> _glyphs = new Dictionary<string, Glyph>();
        private readonly Dictionary<char, Color32> _palette = new Dictionary<char, Color32>();

        private Tiny5Font(FontFile f)
        {
            Height = f.height;
            foreach (var p in f.palette) _palette[p.key[0]] = new Color32((byte)p.r, (byte)p.g, (byte)p.b, 255);
            ErrorGlyph = ToGlyph(f.errorGlyph);
            foreach (var g in f.glyphs) _glyphs[g.ch] = ToGlyph(g);
        }

        private Glyph ToGlyph(GlyphEntry g)
        {
            if (g.rows == null || g.rows.Length != Height)
                throw new FormatException($"tiny5 font: glyph '{g.ch}' needs {Height} rows");
            foreach (var r in g.rows)
                if (r.Length != g.width) throw new FormatException($"tiny5 font: glyph '{g.ch}' rows must be {g.width} wide");
            return new Glyph { Width = g.width, Rows = g.rows };
        }

        public static Tiny5Font Parse(string json)
        {
            var f = JsonUtility.FromJson<FontFile>(json);
            if (f == null || f.glyphs == null || f.height <= 0) throw new FormatException("tiny5 font: not a font file");
            return new Tiny5Font(f);
        }

        public static Tiny5Font Load(string path = DefaultPath) => Parse(File.ReadAllText(path));

        /// <summary>
        /// HUDgifGenerator.get_glyph: the exact character, else its uppercase form, else null
        /// (the caller draws ErrorGlyph and reports the character).
        /// </summary>
        public Glyph Find(string ch)
        {
            if (_glyphs.TryGetValue(ch, out var g)) return g;
            var upper = ch.ToUpperInvariant();
            if (upper != ch && _glyphs.TryGetValue(upper, out g)) return g;
            return null;
        }

        /// <summary>The fixed colour of a palette cell; false for '.' and '#'.</summary>
        public bool TryPalette(char cell, out Color32 c) => _palette.TryGetValue(cell, out c);
    }
}
