"""Export the tiny5mk2 emoji bitmap as (1) a TrueType pixel font and (2) the JSON the Unity
text importer reads (Assets/_exegesis/text/tiny5mk2.font.json).

    python -I -X utf8 tiny5_export.py <tiny5mk2.py> [--ttf out.ttf] [--json out.json] [--check]

TTF: every lit cell (anything that is not ⬛) becomes a 100-unit square; unitsPerEm is 900,
so the font is pixel-exact at 9 px (or 18, 27, ...) with antialiasing off. Each glyph
advances by its width + 1 px (HUDgifGenerator's CHAR_SPACING = 1). Baseline sits under
row 6: rows 0-6 are ascent (accents in rows 0-1), rows 7-8 descent. Coloured cells
(❌ ✅ ⚠) become plain outlines: a TrueType glyph has one colour.

JSON: one entry per glyph, rows as strings with one character per pixel: '.' background,
'#' text colour, and a palette letter for each fixed colour (HUDgifGenerator.PIXEL_COLORS).
Also carries HUDgifGenerator's ERROR_GLYPH, drawn for characters the font lacks.

--check renders every glyph back from the TTF with PIL at 9 px and compares it to the bitmap.
Needs: pip install fonttools pillow
"""
import json
import runpy
import sys
from pathlib import Path

from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen

PX = 100            # font units per bitmap pixel
ROWS = 9
BASELINE_ROW = 6    # last row above the baseline
ASCENT = (BASELINE_ROW + 1) * PX
DESCENT = (ROWS - BASELINE_ROW - 1) * PX
SPACING = 1         # px between glyphs, baked into the advance
LINE_GAP = 1 * PX   # HUDgifGenerator's LINE_SPACING = 1
BG = '⬛'
VARIATION_SELECTORS = {'\ufe0f', '\ufe0e'}
FAMILY = 'tiny5mk2'


def load_bitmap(path):
    raw = runpy.run_path(str(path))['bitmap']
    glyphs = {}
    for key, rows in raw.items():
        ch = ''.join(c for c in key if c not in VARIATION_SELECTORS)
        if len(ch) != 1:
            raise ValueError(f'key {key!r} is not a single code point after stripping selectors')
        if len(rows) != ROWS or len({len(r) for r in rows}) != 1:
            raise ValueError(f'glyph {key!r} is not a {ROWS}-row rectangle')
        if ch in glyphs:
            raise ValueError(f'duplicate glyph for {ch!r}')
        glyphs[ch] = [list(row) for row in rows]
    return glyphs


def lit(cells):
    return [[cell != BG for cell in row] for row in cells]


# HUDgifGenerator.PIXEL_COLORS, keyed by the letter the JSON uses. ⬜ is '#' (text colour).
PALETTE = {
    '🟥': ('R', (255, 0, 0)),
    '🟩': ('G', (0, 255, 0)),
    '🟨': ('Y', (255, 255, 0)),
    '🟦': ('B', (0, 0, 255)),
    '🟧': ('O', (255, 165, 0)),
    '🟪': ('P', (128, 0, 128)),
    '🟫': ('N', (139, 69, 19)),
}
# HUDgifGenerator.ERROR_GLYPH: one column, top to bottom.
ERROR_GLYPH = ['⬛', '⬜', '🟥', '🟩', '🟦', '🟫', '🟧', '🟪', '🟨']


def cell_letter(cell):
    if cell == BG:
        return '.'
    if cell == '⬜':
        return '#'
    if cell in PALETTE:
        return PALETTE[cell][0]
    raise ValueError(f'unknown cell {cell!r}')


def write_json(glyphs, out_path):
    doc = {
        'name': FAMILY,
        'height': ROWS,
        'palette': [{'key': k, 'r': c[0], 'g': c[1], 'b': c[2]} for k, c in PALETTE.values()],
        'errorGlyph': {'ch': '', 'width': 1, 'rows': [cell_letter(c) for c in ERROR_GLYPH]},
        'glyphs': [{'ch': ch, 'width': len(cells[0]),
                    'rows': [''.join(cell_letter(c) for c in row) for row in cells]}
                   for ch, cells in glyphs.items()],
    }
    Path(out_path).write_text(json.dumps(doc, ensure_ascii=False, indent=1) + chr(10), encoding='utf-8')


def outline(cells):
    """Merge lit pixels into closed contours (clockwise outside, y-up) via edge cancelling."""
    edges = {}  # start point -> list of end points
    def add(a, b):
        # an edge cancels its reverse (shared side of two lit pixels)
        if a in edges.get(b, []):
            edges[b].remove(a)
            if not edges[b]:
                del edges[b]
        else:
            edges.setdefault(a, []).append(b)
    for r, row in enumerate(cells):
        for c, lit in enumerate(row):
            if not lit:
                continue
            x0, x1 = c * PX, (c + 1) * PX
            y1 = ASCENT - r * PX          # top of this pixel row
            y0 = y1 - PX
            # clockwise in y-up space: top-left -> top-right -> bottom-right -> bottom-left
            add((x0, y1), (x1, y1))
            add((x1, y1), (x1, y0))
            add((x1, y0), (x0, y0))
            add((x0, y0), (x0, y1))
    contours = []
    while edges:
        start = next(iter(edges))
        contour = [start]
        cur = start
        while True:
            nxt = edges[cur].pop()
            if not edges[cur]:
                del edges[cur]
            if nxt == start:
                break
            contour.append(nxt)
            cur = nxt
        # drop collinear points so straight runs are one segment
        pts = []
        n = len(contour)
        for i, p in enumerate(contour):
            a, b = contour[i - 1], contour[(i + 1) % n]
            if (p[0] - a[0]) * (b[1] - p[1]) != (p[1] - a[1]) * (b[0] - p[0]):
                pts.append(p)
        contours.append(pts)
    return contours


def glyph_name(ch):
    return 'space' if ch == ' ' else f'uni{ord(ch):04X}' if ord(ch) <= 0xFFFF else f'u{ord(ch):05X}'


def build(glyphs, out_path):
    order = ['.notdef'] + [glyph_name(ch) for ch in glyphs]
    cmap, metrics, tt_glyphs = {}, {}, {}

    pen = TTGlyphPen(None)  # .notdef: hollow box
    for x0, y0, x1, y1, cw in ((0, 0, 400, 700, False), (100, 100, 300, 600, True)):
        pts = [(x0, y0), (x0, y1), (x1, y1), (x1, y0)]
        if cw:
            pts.reverse()
        pen.moveTo(pts[0])
        for p in pts[1:]:
            pen.lineTo(p)
        pen.closePath()
    tt_glyphs['.notdef'] = pen.glyph()
    metrics['.notdef'] = (500, 0)

    for ch, cells in glyphs.items():
        name = glyph_name(ch)
        cmap[ord(ch)] = name
        pen = TTGlyphPen(None)
        for contour in outline(lit(cells)):
            pen.moveTo(contour[0])
            for p in contour[1:]:
                pen.lineTo(p)
            pen.closePath()
        tt_glyphs[name] = pen.glyph()
        width = len(cells[0])
        metrics[name] = ((width + SPACING) * PX, 0)

    fb = FontBuilder(ROWS * PX, isTTF=True)
    fb.setupGlyphOrder(order)
    fb.setupCharacterMap(cmap)
    fb.setupGlyf(tt_glyphs)
    fb.setupHorizontalMetrics({n: (adv, 0)
                               for n, (adv, _) in metrics.items()})
    fb.setupHorizontalHeader(ascent=ASCENT, descent=-DESCENT, lineGap=LINE_GAP)
    fb.setupNameTable({'familyName': FAMILY, 'styleName': 'Regular',
                       'psName': f'{FAMILY}-Regular', 'version': 'Version 1.000',
                       'uniqueFontIdentifier': f'{FAMILY}-Regular-1.000'})
    fb.setupOS2(sTypoAscender=ASCENT, sTypoDescender=-DESCENT, sTypoLineGap=LINE_GAP,
                usWinAscent=ASCENT, usWinDescent=DESCENT, sxHeight=4 * PX, sCapHeight=5 * PX,
                fsSelection=0x40 | 0x80, achVendID='EXGS', version=4)  # REGULAR | USE_TYPO_METRICS
    fb.setupPost(isFixedPitch=0)
    fb.save(str(out_path))


def check(glyphs, ttf_path):
    from PIL import Image, ImageDraw, ImageFont
    font = ImageFont.truetype(str(ttf_path), ROWS)
    bad = []
    for ch, cells in glyphs.items():
        w = len(cells[0])
        img = Image.new('1', (w + 4, ROWS + 4), 0)
        d = ImageDraw.Draw(img)
        d.fontmode = '1'
        # anchor 'ls' = left edge, baseline; baseline is below row BASELINE_ROW
        d.text((2, 2 + ASCENT // PX), ch, font=font, fill=1, anchor='ls')
        got = [[bool(img.getpixel((2 + c, 2 + r))) for c in range(w)] for r in range(ROWS)]
        stray = sum(img.histogram()[1:]) - sum(map(sum, got))
        adv = font.getlength(ch)
        if got != lit(cells) or stray or adv != w + SPACING:
            bad.append((ch, adv))
    if bad:
        for ch, adv in bad:
            print(f'MISMATCH {ch!r} U+{ord(ch):04X} advance={adv}')
        return False
    print(f'OK: {len(glyphs)} glyphs render pixel-exact at {ROWS}px')
    return True


def main(argv):
    args = argv[1:]
    if not args or args[0].startswith('--'):
        print(__doc__)
        return 2
    def opt(name):
        return Path(args[args.index(name) + 1]) if name in args else None
    src, ttf, js = Path(args[0]), opt('--ttf'), opt('--json')
    if not ttf and not js:
        print('nothing to do: pass --ttf and/or --json')
        return 2
    glyphs = load_bitmap(src)
    if js:
        write_json(glyphs, js)
        print(f'wrote {js} ({len(glyphs)} glyphs)')
    if ttf:
        build(glyphs, ttf)
        print(f'wrote {ttf} ({len(glyphs)} glyphs)')
        if '--check' in args:
            return 0 if check(glyphs, ttf) else 1
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))
