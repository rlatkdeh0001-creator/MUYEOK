"""150 km map regression. Pillow, Python 3.11+. Run from any directory without -O."""
import hashlib
import itertools
import math
import struct
from collections import Counter

from PIL import Image

from verify_empire import ROOT, OUT, load, pair, check_mask, check_links


def check(data, original):
    xy = data['map']['cities']
    old = original['map']['cities']
    assert xy.keys() == old.keys() == data['cities'].keys() and len(xy) == 28
    pairs = sorted((math.dist(xy[a], xy[b]), a, b) for a, b in itertools.combinations(xy, 2))
    below = [p for p in pairs if not p[0] >= 150]
    assert len(pairs) == 378 and not below, (len(below), 'below 150 km', below[:5])
    assert data['map']['min_city_km'] == 150
    print('PASS all 378 straight distances; nearest:', pairs[:5])
    # check_mask independently recomputes the closest city at 1/8 km precision.
    assert all(len(pos) == 2 and all(v * 8 == int(v * 8) for v in pos) for pos in xy.values())
    for key in ('cities', 'mountain_routes', 'desert_routes', 'travel'):
        assert data[key] == original[key], key
    assert len(data['routes_km']) == len(original['routes_km']) == 36
    roads = {}
    for (a, b, km), (u, v, before) in zip(data['routes_km'], original['routes_km'], strict=True):
        assert (a, b) == (u, v)
        expected = before * math.dist(xy[a], xy[b]) / math.dist(old[a], old[b])
        assert math.isclose(km, expected, rel_tol=1e-12, abs_tol=1e-9), (a, b, expected, km)
        roads[pair(a, b)] = km
    assert len(roads) == 36
    for key, built in [('roads', True), ('offroad_bends', False)]:
        keys = {r['a']+'|'+r['b'] for r in data['travel']['links'] if (r['tier'] != 'none') == built}
        bends = data['map'][key]
        assert (set(bends) == keys if built else set(bends) <= keys), key
        for name, points in bends.items():
            a, b = name.split('|')
            assert all(len(p) == 2 for p in points)
            assert all(math.dist(p, q) > 0 for p, q in itertools.pairwise([xy[a], *points, xy[b]]))
    print('PASS unchanged city records, road endpoints, ratios, mountain/desert routes and travel rules')
    return roads


def terrain(data, roads):
    cfg, mask = check_mask(data, OUT)
    with Image.open(OUT / 'borders.png') as image:
        country = image.getchannel(0).tobytes()
    assert hashlib.sha256(country).hexdigest() == '406fcbb658cb7de522ecc55ce8428c99afece3118812d1cc67c0819901b5367c'
    w, h = cfg['samples']
    assert not any(mask[::w]) and not any(mask[w-1::w])  # no cross-row contacts
    check_links(data, cfg, mask, roads)
    heights = (OUT / 'heights.r16').read_bytes()
    assert len(heights) == w*h*2
    with Image.open(OUT / 'biomes.png') as image:
        kinds = image.getchannel(0).tobytes()
    ox, oz = cfg['origin']

    def index(x, z):
        i, j = round((x-ox)*cfg['density']), round((z-oz)*cfg['density'])
        assert 0 <= i < w and 0 <= j < h
        return j*w+i

    def flat(x, z):
        at = index(x, z)
        assert kinds[at] not in (5, 6) and struct.unpack_from('<H', heights, at*2)[0] == 6500, (x, z)

    xy = data['map']['cities']
    for x, z in xy.values():
        flat(x, z)
    for a, b, _ in data['routes_km']:
        path = [xy[a], *data['map']['roads'][a+'|'+b], xy[b]]
        for (x, z), (u, v) in itertools.pairwise(path):
            steps = math.ceil(math.hypot(u-x, v-z)*4)
            for k in range(steps+1):
                flat(x+(u-x)*k/steps, z+(v-z)*k/steps)
    props = load(OUT / 'props.json')
    for x, z, kind, angle, size in props:
        assert kinds[index(x, z)] == {'tree': 1, 'peak': 2, 'rock': 3}[kind]
        assert 0 <= angle <= math.tau and size > 0
        assert all(math.dist((x, z), pos) > 14*cfg['scale'] for pos in xy.values())
    counts = Counter(p[2] for p in props)
    assert len(counts) == 3
    print('PASS original countries pixel-for-pixel; regenerated heights, cities, road surfaces and props:', counts)


if __name__ == '__main__':
    if not __debug__:
        raise SystemExit('Assertions required; run without -O')
    sample = ROOT / 'game/tests/fixtures/road-28.json'
    assert hashlib.sha256(sample.read_text('utf8').encode()).hexdigest() == '46b6678bba87035a9928c317a8e53b0371998e91a507b8b51a0de1794b4296f4'
    current = load(ROOT / 'balance-data/p0_economy.json')
    terrain(current, check(current, load(sample)))
