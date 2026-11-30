# tiny5mk2 text: Aseprite font, and baked text in the HUD and callouts

The terminal font from the website's GIF generator
(`exegesis-site/_pyUtils/terminal_text_gen/`), brought into this project in two forms:

1. a **TrueType font** for Aseprite;
2. **text in the shaders**, written in a file shaped like the GIF generator's scripts, laid out
   exactly as the GIF generator lays it out, and typed out on the HUD or on any callout slot.

The font has 112 glyphs, all 9 px tall and 1–9 px wide: ASCII, the Igbo accented letters
(Ị Ṅ Ọ Ụ È Î and lowercase), █, and three coloured symbols (❌ ✅ ⚠). The look comes from
`HUDgifGenerator.py`:

- grey text on black;
- 1 px between characters and 1 px between lines;
- typewriter reveal with a blinking cursor.

## Files

| File | What |
|---|---|
| `source/fonts/tiny5mk2.py` | **The font's source of truth.** A vendored copy of the site's bitmap: `⬛` is background, `⬜` is text colour, other squares are fixed colours. Edit glyphs here. |
| `source/fonts/tiny5mk2.ttf` | Generated TrueType font (Aseprite). Don't edit it. |
| `Assets/_exegesis/text/tiny5mk2.font.json` | Generated font data that Unity reads. Don't edit it. |
| `Tools/fonts/tiny5_export.py` | `.py` → TTF + font JSON. |
| `Tools/fonts/gif_script_to_json.py` | A site GIF script (`input/*.py`) → a `.tiny5` text file. |
| `Tools/fonts/make_parity_fixture.py` | Renders a `.tiny5` with the real GIF generator, frame by frame, for the tests. |
| `Assets/_exegesis/text/Editor/` | The `.tiny5` importer (C#): `Tiny5Layout` is the line-by-line port of the GIF generator; `Tiny5Baker` packs the textures. |
| `Assets/_exegesis/text/tiny5_text.cginc` | The shader side, shared by the HUD and the callouts. |
| `Assets/_exegesis/fx/Editor/TextShapes.cs` | FX helpers that build the animation clips. |

The site repo keeps its own copy of the font, so the two can drift. If you edit a glyph in
one, copy it to the other.

After editing a glyph (`pip install fonttools pillow` once), from the git root:

```
python -I -X utf8 exegesis_vrc_avatars/Tools/fonts/tiny5_export.py source/fonts/tiny5mk2.py --ttf source/fonts/tiny5mk2.ttf --json exegesis_vrc_avatars/Assets/_exegesis/text/tiny5mk2.font.json --check
```

`--check` renders every glyph back from the TTF at 9 px and fails on any difference. Unity
reimports every `.tiny5` file when the font JSON changes.

## The Aseprite font

- **Install:** double-click `tiny5mk2.ttf` and choose Install. It shows up as **tiny5mk2** in
  Aseprite's Text tool. Restart Aseprite if it's open.
- **Use it at 9 px**, or 18, 27, and so on, **with antialiasing off**. Any other size is
  blurry or uneven.
- **Metrics:**
  - 100 units per pixel, unitsPerEm 900;
  - the baseline sits under row 6: rows 0–1 hold the accents, rows 7–8 the descenders;
  - each glyph advances by its width + 1 px;
  - the line height is 10 px.
- **The colour glyphs come out in the text colour:** a TrueType outline has one colour. The
  shaders keep their colours.

## Text files (`.tiny5`)

A `.tiny5` file is JSON shaped like a GIF script module: `CONFIG` plus `events`. Each **event
is one blob**, named by its `id`. Porting an existing script is one command:

```
python -I -X utf8 Tools/fonts/gif_script_to_json.py <site>/input/black_tangent.py Assets/.../black_tangent.tiny5
```

```json
{
  "CONFIG": { "WIDTH": 256, "HEIGHT": 24, "PADDING_X": 2, "PADDING_Y": 2,
              "PROMPT_FG": [160,160,160], "TEXT_FG": "#a0a0a0", "CURSOR_CHAR": "█",
              "CURSOR_BLINK_DELAY_MS": 360, "START_FRAME_DELAY_MS": 960, "DELAY_PROMPT_MS": 600,
              "SEGMENT_DELAY_MS": 480, "DELAY_NEWLINE_MS": 960, "DELAY_FINAL_MS": 7200,
              "CHAR_SPACING": 1, "LINE_SPACING": 1, "START_FROM_BOTTOM": false, "PREROLL": true },
  "events": [
    { "id": "boot", "prompt": "/ > ", "text": "boot-up sequence initiated" },
    { "id": "post", "lines": [
      { "prompt": "/POST > ", "text": ["Fusion Core: ", "✅"] },
      { "prompt": "/comms > ", "text": "yeah, i'm up.", "color": "#c499ff", "char_delay": 50 } ] }
  ]
}
```

**Same meaning as in the GIF generator:**
- every CONFIG key above;
- prompt / text / segments;
- `color` as `[r, g, b]` or `"#rrggbb"`;
- `char_delay` (typewriter);
- `\n`;
- wrapping per character;
- scrolling;
- `START_FROM_BOTTOM`;
- the uppercase fallback;
- the error glyph for missing characters (the importer warns, and lists them).

**Extensions:**
- **`PREROLL`** (default false): before a blob, draw the earlier events, the way the GIF
  generator's `START_EVENT_ID` does. Use it for a log that continues; leave it off for
  standalone messages.
- **A per-event `"CONFIG"`** overrides the file's CONFIG for that blob, for example a
  different `WIDTH`/`HEIGHT` for one callout.

**Ignored:** `BG_COLOR` and `TRANSPARENT_BG`. The background is transparent; the HUD has its
own background colour.

**Limits:**
- one blob is at most 8192 rows of canvas and 65 535 characters;
- the cursor blinks on the shader's own clock, so its phase differs from the GIF's.

**Saving the file reimports it.** The asset contains:
- **main object** `pixels` (RGBA, sRGB): every blob's canvas, colours baked;
- **`order`**: which character drew each pixel;
- **`table`**: for each step, the cursor, the scroll and the number of characters shown, plus
  per-blob metadata;
- **`blobs`** (TextAsset): ids, indices and timelines, for the FX helpers.

The full layout is in `Tiny5Baker.cs`.

### Steps, and what "reveal" means

The importer simulates the GIF generator once per blob and records its frames as **steps**.
Each step records:
- how many characters are shown;
- the cursor position and colour;
- the scroll;
- whether the cursor blinks.

A blinking hold, such as a prompt delay, is one step. Each `char_delay` character is its own
step.

**Reveal** is a 0..1 value. The shader shows step `floor(reveal × steps)`, so 0 is the opening
state (cursor only, plus any pre-roll) and 1 is the final hold. The FX helpers key each step's
midpoint at its start time, which reproduces the GIF's timing.

## HUD text log

`HUD.shader` has a **Text Log** category:
- drag a `.tiny5` onto *Text*; its order and table fill in, and the blobs are listed;
- set *Window Top-Left* in HUD texels from the HUD's top-left (default (128, 400));
- one glyph pixel is one HUD texel (about 0.18°);
- the window is the blob's `WIDTH × HEIGHT`.

It's composited after the paper doll. It costs a few exact texture loads per pixel near the
window and nothing when `_TextEnabled` is off.

Animation contract (DO NOT RENAME; also listed in docs/hud-shader.md):
- `_TextEnabled`;
- `_TextBlob` (which blob);
- `_TextReveal` (0..1).

## Callouts: 64 slots, content swap, text

See docs/callouts.md. In short:
- a quad's **slot** (0–63) comes from its UV0 cell in `_SlotGrid`;
- what the slot **shows** comes from `_CalloutShow<A..P>.<xyzw>`:
  - `0` = the atlas cell with the slot's own number (today's behaviour);
  - `1..999` = atlas cell `n-1`;
  - `1000+` = text blob `n-1000` from the material's `_TextPixels/_TextOrder/_TextTable`.
- a text slot's card is the blob's window size, one HUD texel per pixel;
- `_CalloutOn` is its reveal.

The callout material has no custom inspector, so assign the `.tiny5` asset's `order` and
`table` sub-assets by hand.

## FX helpers (`TextShapes`)

Use them from the avatar definitions in `fx/Editor/Avatars/`
(docs/working-on-the-animators.md):

```csharp
const string Log = "Assets/_exegesis/text/hud_log.tiny5";
new LayerSpec("hud_text")
    .State("off", TextShapes.HudTextOff("hud_text_off"))
    .State("boot", TextShapes.HudText("hud_text_boot", Log, "boot"))
    .Go("off", "boot", 0f, Cond.If("boot_seq"))      // must be instant
    .Go("boot", "off", 0f, Cond.IfNot("boot_seq"))
    .Default("off");

TextShapes.CalloutText("chest_warn", Callouts, slot: 0, blobId: "chest_warning");
TextShapes.CalloutSprite("chest_alt", slot: 0, row: 1, col: 2);
```

- **Blobs are found by `id`** when the definition is built. Reordering the file never breaks
  a clip; an unknown id fails the build with the list of ids that exist.
- **The clip is the timeline.** Its length is the blob's total, DELAY_FINAL included, and
  the state then holds the last frame. Play it slower or faster with the state's speed.
- **Transitions INTO these states must be instant**, and the build refuses a duration > 0.
  `_TextBlob` and `_CalloutShow*` are selectors: blending 3 → 7 passes through 4, 5 and 6 and
  flickers other content.

## Testing

`Assets/_exegesis/text/Tests/Editor` (`Exegesis.Text.Tests`):
- **parity:** every frame the real GIF generator renders for the fixtures must equal the baked
  window at that moment, decoded the way the shader decodes it;
- missing glyphs, pre-roll, and the importer's outputs.

Regenerate the fixtures after changing the generator or a fixture:

```
python -I -X utf8 Tools/fonts/make_parity_fixture.py <site>/_pyUtils/terminal_text_gen Assets/_exegesis/text/Tests/Editor/Fixtures/parity.tiny5 Assets/_exegesis/text/Tests/Editor/Fixtures
```

Other suites:
- **HUD:** golden states `text_half` and `text_full` (`GoldenImage/hud_text_test.tiny5`).
- **Callouts:** `CalloutTests`:
  - content swap;
  - text card size;
  - typewriter reveal;
  - slots ≥ 16.
- **FX:** `TextShapesTests`:
  - names → indices;
  - stepped curves;
  - slot components;
  - the no-blend rule.

## Why it's built this way

- **A shader can't read a file**, so "text from a file" means an import step that turns the file
  into textures. Edit the text and the avatar needs a re-upload.
- **The text is laid out at import, not in the shader.** Laying out variable-width glyphs in a
  shader means looping over the string for every pixel. Pre-drawn pixels cost a few loads, and
  they reuse the GIF generator's exact rules.
- **The timing lives in the animation**, because a shader can't tell when an animation started.
  The cursor blink is the only thing on the shader's clock.
- **Python stays outside Unity.** Python turns the font into JSON once; the importer is C# and
  reruns itself whenever a file changes.
- **Rejected: text that changes at runtime** (typed in-game, e.g. over OSC). It needs character
  codes in material properties, a per-pixel layout loop, and about 7 sync bits per character.
