"""Render a .tiny5 text file with the REAL GIF generator, frame by frame, as the reference the
Unity importer is tested against (Tiny5ParityTests).

    python -I -X utf8 make_parity_fixture.py <terminal_text_gen dir> <in.tiny5> <out dir>

For every blob (event) it renders exactly what HUDgifGenerator would for that event:
with CONFIG['PREROLL'] true, the earlier events are pre-rolled onto the screen first, as
with START_EVENT_ID; otherwise the event starts on an empty screen. It writes
<out>/<stem>_<id>.png (every frame stacked top to bottom) and <out>/<stem>.frames.json
(each frame's start time and duration, in ms).

The generator is imported from the site repo, unmodified; only its file writers are skipped.
"""
import json
import sys
import types
from pathlib import Path


def main(argv):
    if len(argv) != 4:
        print(__doc__)
        return 2
    gen_dir, src, out_dir = Path(argv[1]), Path(argv[2]), Path(argv[3])
    sys.path.insert(0, str(gen_dir))
    import HUDgifGenerator as gen
    from PIL import Image

    doc = json.loads(src.read_text(encoding='utf-8'))
    config = doc['CONFIG']
    events = doc['events']
    for ev in events:  # the generator's parse_color takes tuples, not lists
        for line in ev.get('lines', []):
            if isinstance(line.get('color'), list):
                line['color'] = tuple(line['color'])
    preroll = bool(config.get('PREROLL', False))
    out_dir.mkdir(parents=True, exist_ok=True)
    stem = src.name.split('.')[0]
    index = {'source': src.name, 'blobs': []}

    for i, ev in enumerate(events):
        module = types.SimpleNamespace(CONFIG={k: tuple(v) if isinstance(v, list) else v
                                               for k, v in config.items()},
                                       events=events[:i + 1] if preroll else [ev])
        captured = {}
        gen.render_frames_to_webp = lambda frames, durations, path: captured.update(f=frames, d=durations)
        gen.render_frames_to_gif = gen.render_frames_to_webp
        module.START_EVENT_ID = ev['id'] if preroll else None
        module.OUTPUT_NAME = '_parity_unused'
        module.__name__ = '_parity_unused'
        gen.load_config_and_render(module)
        frames, durations = captured['f'], captured['d']

        w, h = frames[0].size
        strip = Image.new('RGB', (w, h * len(frames)))
        for n, f in enumerate(frames):
            strip.paste(f.convert('RGB'), (0, n * h))
        name = f'{stem}_{ev["id"]}.png'
        strip.save(out_dir / name)
        t, timeline = 0, []
        for d in durations:
            timeline.append({'t': t, 'd': d})
            t += d
        index['blobs'].append({'id': ev['id'], 'strip': name, 'width': w, 'height': h, 'frames': timeline})
        print(f'{ev["id"]}: {len(frames)} frames, {t} ms')

    (out_dir / f'{stem}.frames.json').write_text(json.dumps(index, indent=1) + '\n', encoding='utf-8')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))
