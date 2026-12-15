"""Check political ink and country-only edits against the integrated W1 map."""
import json
import sys
from collections import Counter
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'game/map3d/terrain'


def check(before):
    cfg = json.loads((OUT / 'layout.json').read_text('utf8'))
    old = json.loads((before / 'layout.json').read_text('utf8'))
    targets = {'tiel_empire': '#f2efe6', 'aquitania': '#7a4fb0', 'ska': '#7ec8f0'}
    ids = {v: int(k) for k, v in cfg['realms'].items()}
    assert 'north_duchy' in ids and 'ska' in ids, 'missing realms without cities'
    assert {cfg['realms'][k]: v for k, v in cfg['political_colors'].items()} == targets
    assert old['colors'] == cfg['colors']
    for name in ('biomes.png', 'heights.r16', 'props.json'):
        assert (before/name).read_bytes() == (OUT/name).read_bytes(), name
    previous = Image.open(before/'borders.png')
    current = Image.open(OUT/'borders.png')
    assert current.size == previous.size
    assert previous.getchannel(1).tobytes() == current.getchannel(1).tobytes()
    biome = Image.open(OUT/'biomes.png').getchannel(0).tobytes()
    a, b = (m.getchannel(0).tobytes() for m in (previous, current))
    changes = Counter((x, y) for x, y in zip(a, b) if x != y)
    assert set(changes) == {(7, ids['aquitania'])}, changes
    west = Counter(y for x, y, k in zip(a, b, biome) if x == k == 7)
    assert west[ids['aquitania']] and west[7]
    assert all(b.count(ids[name]) > 0 for name in (*targets, 'north_duchy'))
    print('PASS original base colours, relief, terrain, props and districts unchanged')
    print('Country changes', changes, 'monster biome by owner', west, 'north', b.count(ids['north_duchy']))


if __name__ == '__main__':
    check(Path(sys.argv[1]))
