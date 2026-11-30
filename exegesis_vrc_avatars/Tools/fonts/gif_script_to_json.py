"""Convert a terminal-text GIF script (exegesis-site/_pyUtils/terminal_text_gen/input/*.py) into
a .tiny5 text file for the Unity importer (docs/tiny5-text.md).

    python -I -X utf8 gif_script_to_json.py <input/black_tangent.py> <out.tiny5>

Only CONFIG and events are kept; tuples become JSON arrays. GIF-only settings (output format,
START_EVENT_ID, ...) are dropped. Each event becomes one blob, named by its 'id'.
"""
import json
import runpy
import sys
from pathlib import Path


def main(argv):
    if len(argv) != 3:
        print(__doc__)
        return 2
    module = runpy.run_path(argv[1])
    if 'events' not in module:
        print(f'{argv[1]} has no events')
        return 1
    doc = {'CONFIG': module.get('CONFIG', {}), 'events': module['events']}
    for i, e in enumerate(doc['events']):
        e['id'] = str(e.get('id', f'event{i:03d}'))
    Path(argv[2]).write_text(json.dumps(doc, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(f'wrote {argv[2]} ({len(doc["events"])} blobs)')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv))
