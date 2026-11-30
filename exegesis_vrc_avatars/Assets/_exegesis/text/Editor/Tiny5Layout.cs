using System.Collections.Generic;
using UnityEngine;

namespace Exegesis.Text
{
    /// <summary>
    /// Lays out one blob (event) exactly as exegesis-site's HUDgifGenerator.py renders it, and
    /// records its timeline. This is a line-by-line port: apply_line, draw_one_char,
    /// check_and_scroll and the snapshot calls keep their names and order, so the two can be
    /// compared side by side. Tiny5ParityTests checks it frame by frame against the real
    /// generator's output.
    ///
    /// Instead of an image that scrolls, the text goes onto an unbounded CANVAS: a glyph drawn
    /// at window (x, y) lands at canvas (x, y + scroll), where scroll is how far the window has
    /// scrolled so far. The window at any moment shows canvas rows [scroll, scroll + HEIGHT).
    /// Every glyph pixel also records which character drew it (1-based; 0 = pre-rolled, always
    /// shown), so a reveal can hide the characters not typed yet.
    ///
    /// Each GIF frame becomes a STEP: how many characters are shown, where the cursor is, the
    /// scroll, the cursor colour and whether it blinks. A blinking hold is one step (the shader
    /// blinks it); consecutive identical steps merge.
    /// </summary>
    public sealed class Tiny5Layout
    {
        public struct Pixel
        {
            public Color32 Color;
            public int Order;
        }

        public struct Step
        {
            public int Shown;          // characters revealed
            public int CursorX, CursorY; // window coordinates of the cursor glyph's top-left
            public int Scroll;         // canvas row at the top of the window
            public Color32 CursorColor;
            public bool Blink;
            public int StartMs, DurationMs;
        }

        public Tiny5Script.Config Config { get; }
        public Dictionary<Vector2Int, Pixel> Canvas { get; } = new Dictionary<Vector2Int, Pixel>();
        public List<Step> Steps { get; } = new List<Step>();
        public SortedSet<string> Missing { get; } = new SortedSet<string>();
        public int CharCount { get; private set; }
        public Tiny5Font.Glyph CursorGlyph { get; }
        public int TotalMs { get; private set; }

        private readonly Tiny5Font _font;
        private int _lineHeight, _textLeft, _textRight, _baselineLimit;
        private int _scroll;
        private bool _record;
        private int _nextOrder;

        public static bool IsVariationSelector(string ch) => ch == "️" || ch == "︎";

        public Tiny5Layout(Tiny5Font font, Tiny5Script script, int eventIndex)
        {
            _font = font;
            var target = script.Events[eventIndex];
            Config = target.Config;
            CursorGlyph = GetGlyph(Config.CursorChar);

            // render_events_to_frames
            _lineHeight = font.Height + Config.LineSpacing;
            _textLeft = Config.PaddingX;
            int textTop = Config.PaddingY;
            _textRight = Config.Width - Config.PaddingX;
            int textBottom = Config.Height - Config.PaddingY;
            _baselineLimit = textBottom - (font.Height - 1);

            int cx = _textLeft;
            int cy = Config.StartFromBottom ? textBottom - font.Height : textTop;

            if (Config.Preroll)
            {
                // Pre-roll (START_EVENT_ID): earlier events drawn without frames, prompt_only.
                _record = false;
                _nextOrder = -1;
                for (int i = 0; i < eventIndex; i++)
                    ApplyEvent(script.Events[i], ref cx, ref cy, promptOnly: true);
            }
            _record = true;
            _nextOrder = 1;
            ApplyEvent(target, ref cx, ref cy, promptOnly: false);
            CharCount = _nextOrder - 1;

            // Final frame hold.
            if (Steps.Count > 0) Snapshot(cx, cy, Config.PromptFg, Config.DelayFinalMs, blink: true);
        }

        private void ApplyEvent(Tiny5Script.Event e, ref int cx, ref int cy, bool promptOnly)
        {
            for (int i = 0; i < e.Lines.Count; i++)
                ApplyLine(e.Lines[i], ref cx, ref cy, promptOnly, isFirstLine: i == 0);
        }

        private void ApplyLine(Tiny5Script.Line line, ref int cursorX, ref int cursorY, bool promptOnly, bool isFirstLine)
        {
            var bodyColor = line.Color;
            int charDelay = line.CharDelayMs;

            // 1. Start delay (first line of an event only).
            if (isFirstLine) Snapshot(cursorX, cursorY, Config.PromptFg, Config.StartFrameDelayMs, blink: true);

            // 2. Prompt.
            foreach (var ch in CodePoints(line.Prompt))
                DrawOneChar(ch, ref cursorX, ref cursorY, Config.PromptFg, promptOnly);

            // 3. Prompt delay.
            Snapshot(cursorX, cursorY, bodyColor ?? Config.TextFg, Config.DelayPromptMs, blink: true);

            // 4. Body segments.
            for (int idx = 0; idx < line.Segments.Count; idx++)
            {
                var segColor = bodyColor ?? Config.TextFg;
                if (charDelay > 0)
                {
                    foreach (var ch in CodePoints(line.Segments[idx]))
                    {
                        DrawOneChar(ch, ref cursorX, ref cursorY, segColor, promptOnly);
                        if (!promptOnly) Snapshot(cursorX, cursorY, segColor, charDelay, blink: false);
                    }
                    if (!promptOnly) Snapshot(cursorX, cursorY, segColor, Config.SegmentDelayMs, blink: true);
                }
                else
                {
                    foreach (var ch in CodePoints(line.Segments[idx]))
                        DrawOneChar(ch, ref cursorX, ref cursorY, segColor, promptOnly);
                    if (!promptOnly) Snapshot(cursorX, cursorY, segColor, Config.SegmentDelayMs, blink: true);
                }
                bool isLast = idx == line.Segments.Count - 1;
                if (!isLast && !promptOnly) Snapshot(cursorX, cursorY, segColor, Config.SegmentDelayMs, blink: true);
            }

            // 5. End of line: cursor to the next line.
            cursorX = _textLeft;
            cursorY += _lineHeight;
            CheckAndScroll(ref cursorY);
            if (!promptOnly) Snapshot(cursorX, cursorY, Config.PromptFg, Config.DelayNewlineMs, blink: true);
        }

        private void CheckAndScroll(ref int cy)
        {
            if (cy > _baselineLimit)
            {
                _scroll += _lineHeight;
                cy -= _lineHeight;
            }
        }

        private void DrawOneChar(string ch, ref int cx, ref int cy, Color32 color, bool promptOnly)
        {
            if (IsVariationSelector(ch)) return;
            if (ch == "\n")
            {
                cx = _textLeft;
                cy += _lineHeight;
                CheckAndScroll(ref cy);
                if (!promptOnly) Snapshot(cx, cy, Config.PromptFg, Config.DelayNewlineMs, blink: true);
                return;
            }
            var glyph = GetGlyph(ch);
            int w = glyph.Width;
            if (cx + w > _textRight)
            {
                cx = _textLeft;
                cy += _lineHeight;
                CheckAndScroll(ref cy);
            }
            DrawGlyph(glyph, cx, cy, color);
            cx += w + Config.CharSpacing;
        }

        private Tiny5Font.Glyph GetGlyph(string ch)
        {
            var g = _font.Find(ch);
            if (g != null) return g;
            Missing.Add(ch);
            return _font.ErrorGlyph;
        }

        private void DrawGlyph(Tiny5Font.Glyph glyph, int x, int y, Color32 fg)
        {
            int order = _nextOrder < 0 ? 0 : _nextOrder++;
            for (int r = 0; r < glyph.Rows.Length; r++)
            {
                int py = y + r;
                if (py < 0 || py >= Config.Height) continue;   // the GIF clips to its window
                var row = glyph.Rows[r];
                for (int c = 0; c < row.Length; c++)
                {
                    int px = x + c;
                    if (px < 0 || px >= Config.Width) continue;
                    if (!CellColor(row[c], fg, out var col)) continue;
                    Canvas[new Vector2Int(px, py + _scroll)] = new Pixel { Color = col, Order = order };
                }
            }
        }

        /// <summary>draw_glyph's colour rule: '#' takes the override, palette cells keep their colour.</summary>
        public bool CellColor(char cell, Color32 fg, out Color32 col)
        {
            col = default;
            if (cell == '.') return false;
            if (cell == '#') { col = fg; return true; }
            return _font.TryPalette(cell, out col);
        }

        private void Snapshot(int cx, int cy, Color32 color, int ms, bool blink)
        {
            if (!_record || ms <= 0) return;
            var s = new Step
            {
                Shown = _nextOrder - 1,
                CursorX = cx,
                CursorY = cy,
                Scroll = _scroll,
                CursorColor = color,
                Blink = blink && Config.CursorBlinkMs > 0,
                StartMs = TotalMs,
                DurationMs = ms,
            };
            TotalMs += ms;
            if (Steps.Count > 0)
            {
                var last = Steps[Steps.Count - 1];
                if (last.Shown == s.Shown && last.CursorX == s.CursorX && last.CursorY == s.CursorY &&
                    last.Scroll == s.Scroll && last.Blink == s.Blink && Same(last.CursorColor, s.CursorColor))
                {
                    last.DurationMs += ms;
                    Steps[Steps.Count - 1] = last;
                    return;
                }
            }
            Steps.Add(s);
        }

        private static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b;

        /// <summary>Python iterates strings by code point; so does this.</summary>
        public static IEnumerable<string> CodePoints(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    yield return s.Substring(i, 2);
                    i++;
                }
                else yield return s[i].ToString();
            }
        }
    }
}
