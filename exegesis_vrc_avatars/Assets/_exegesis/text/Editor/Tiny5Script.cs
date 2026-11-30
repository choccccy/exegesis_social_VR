using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Exegesis.Text
{
    /// <summary>
    /// A .tiny5 text file: the terminal-text GIF generator's script module as JSON
    /// (exegesis-site/_pyUtils/terminal_text_gen/input/*.py; Tools/fonts/gif_script_to_json.py
    /// converts one). CONFIG holds the GIF generator's settings; each event becomes one blob,
    /// named by its id. See docs/tiny5-text.md.
    /// </summary>
    public sealed class Tiny5Script
    {
        public sealed class Config
        {
            public int Width = 256, Height = 24;
            public int PaddingX = 2, PaddingY = 2;
            public int CharSpacing = 1, LineSpacing = 1;
            public Color32 PromptFg = new Color32(160, 160, 160, 255);
            public Color32 TextFg = new Color32(160, 160, 160, 255);
            public bool StartFromBottom;
            public string CursorChar = "█";
            public int CursorBlinkMs = 360;
            public int StartFrameDelayMs = 960, DelayPromptMs = 600, SegmentDelayMs = 600;
            public int DelayNewlineMs = 1440, DelayFinalMs = 7200;
            /// <summary>Pre-roll the earlier events onto the screen first, like START_EVENT_ID.</summary>
            public bool Preroll;

            public Config Clone() => (Config)MemberwiseClone();
        }

        public sealed class Line
        {
            public string Prompt = "";
            public List<string> Segments = new List<string>();
            public Color32? Color;
            public int CharDelayMs;
        }

        public sealed class Event
        {
            public string Id;
            public Config Config;
            public List<Line> Lines = new List<Line>();
        }

        public Config FileConfig { get; private set; }
        public List<Event> Events { get; } = new List<Event>();

        public static Tiny5Script Parse(string json)
        {
            var root = JObject.Parse(json);
            var s = new Tiny5Script { FileConfig = ReadConfig(root["CONFIG"] as JObject, new Config()) };
            var events = root["events"] as JArray ?? throw new FormatException("tiny5 text: no 'events' array");
            var ids = new HashSet<string>();
            for (int i = 0; i < events.Count; i++)
            {
                var e = (JObject)events[i];
                var ev = new Event
                {
                    Id = e["id"]?.ToString() ?? $"event{i:000}",
                    Config = ReadConfig(e["CONFIG"] as JObject, s.FileConfig.Clone()),
                };
                if (!ids.Add(ev.Id)) throw new FormatException($"tiny5 text: duplicate event id '{ev.Id}'");
                // HUDgifGenerator.normalize_events: {prompt, text} shorthand -> one line.
                if (e["lines"] is JArray lines)
                    foreach (var l in lines) ev.Lines.Add(ReadLine((JObject)l));
                else if (e["prompt"] != null || e["text"] != null)
                    ev.Lines.Add(ReadLine(e));
                s.Events.Add(ev);
            }
            return s;
        }

        private static Line ReadLine(JObject o)
        {
            var line = new Line
            {
                Prompt = o["prompt"]?.ToString() ?? "",
                Color = ReadColor(o["color"]),
                CharDelayMs = (int?)o["char_delay"] ?? 0,
            };
            var text = o["text"];
            if (text is JArray segs) foreach (var seg in segs) line.Segments.Add(seg.ToString());
            else line.Segments.Add(text?.ToString() ?? "");
            return line;
        }

        private static Config ReadConfig(JObject o, Config c)
        {
            if (o == null) return c;
            int I(string k, int d) => o[k] != null && o[k].Type != JTokenType.Null ? (int)o[k] : d;
            bool B(string k, bool d) => o[k] != null && o[k].Type != JTokenType.Null ? (bool)o[k] : d;
            c.Width = I("WIDTH", c.Width);
            c.Height = I("HEIGHT", c.Height);
            c.PaddingX = I("PADDING_X", c.PaddingX);
            c.PaddingY = I("PADDING_Y", c.PaddingY);
            c.CharSpacing = I("CHAR_SPACING", c.CharSpacing);
            c.LineSpacing = I("LINE_SPACING", c.LineSpacing);
            c.PromptFg = ReadColor(o["PROMPT_FG"]) ?? c.PromptFg;
            c.TextFg = ReadColor(o["TEXT_FG"]) ?? c.TextFg;
            c.StartFromBottom = B("START_FROM_BOTTOM", c.StartFromBottom);
            c.CursorChar = o["CURSOR_CHAR"]?.ToString() ?? c.CursorChar;
            c.CursorBlinkMs = I("CURSOR_BLINK_DELAY_MS", c.CursorBlinkMs);
            c.StartFrameDelayMs = I("START_FRAME_DELAY_MS", c.StartFrameDelayMs);
            c.DelayPromptMs = I("DELAY_PROMPT_MS", c.DelayPromptMs);
            c.SegmentDelayMs = I("SEGMENT_DELAY_MS", c.SegmentDelayMs);
            c.DelayNewlineMs = I("DELAY_NEWLINE_MS", c.DelayNewlineMs);
            c.DelayFinalMs = I("DELAY_FINAL_MS", c.DelayFinalMs);
            c.Preroll = B("PREROLL", c.Preroll);
            if (c.Width <= 0 || c.Height <= 0) throw new FormatException("tiny5 text: WIDTH and HEIGHT must be positive");
            return c;
        }

        /// <summary>HUDgifGenerator.parse_color: [r, g, b] or '#rrggbb'; null if absent.</summary>
        public static Color32? ReadColor(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return null;
            if (t is JArray a && a.Count == 3)
                return new Color32((byte)(int)a[0], (byte)(int)a[1], (byte)(int)a[2], 255);
            var s = t.ToString().Trim();
            if (s.StartsWith("#") && (s.Length == 7 || s.Length == 4))
            {
                if (s.Length == 4) s = "#" + s[1] + s[1] + s[2] + s[2] + s[3] + s[3];
                int v = int.Parse(s.Substring(1), NumberStyles.HexNumber);
                return new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);
            }
            if (ColorUtility.TryParseHtmlString(s, out var named)) return named;
            throw new FormatException($"tiny5 text: unsupported colour {t}");
        }
    }
}
