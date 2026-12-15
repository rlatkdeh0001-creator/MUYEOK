"""지도 계약 검사. 저장소 출력과 별도 경로에 재생성한 파일을 대조한다."""
import hashlib
import json
import math
import struct
import sys
from collections import Counter
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
DATA = json.loads((ROOT / 'balance-data/p0_economy.json').read_text('utf8'))
OUT = ROOT / 'game/map3d/terrain'


def check_regions(biomes, borders):
    w, h = borders.size
    country, district, lines = (c.tobytes() for c in borders.split())
    kind = biomes.getchannel(0).tobytes()
    assert set(lines) == {0, round(255*.30), 255}, sorted(set(lines))
    # 폭 3의 국경과 같은 나라의 폭 1 시군선만 허용한다. 물 둘레에는 선이 없다.
    for i in range(w*h):
        x, z = i % w, i // w
        if min(x, z, w-1-x, h-1-z) < 4:
            assert kind[i] == 6 and lines[i] == 0
        if lines[i] == round(255*.30):
            assert district[i] and country[i] == country[i-1] == country[i-w]
            assert district[i-1] and district[i-w] and (district[i] != district[i-1] or district[i] != district[i-w])
    print('PASS sea perimeter; country / district line samples', lines.count(255), lines.count(round(255*.30)))


def check(other):
    assert other.resolve() != OUT.resolve()
    for name in ('layout.json', 'heights.r16', 'biomes.png', 'borders.png', 'props.json'):
        raw = (OUT / name).read_bytes()
        digest = hashlib.sha256(raw).hexdigest()
        assert digest == hashlib.sha256((other / name).read_bytes()).hexdigest(), name
        print(name, len(raw), digest, 'MATCH')
    cfg = json.loads((OUT / 'layout.json').read_text('utf8'))
    x0, z0 = cfg['origin']
    w, h = cfg['samples']
    r = cfg['density']
    assert r == 2 and (w-1) % (64*r) == (h-1) % (64*r) == 0
    heights = (OUT / 'heights.r16').read_bytes()
    assert len(heights) == 2*w*h
    biomes, borders = (Image.open(OUT / name) for name in ('biomes.png', 'borders.png'))
    assert biomes.size == borders.size == (w, h)
    classes = biomes.getchannel(0).tobytes()
    territory = borders.tobytes()
    assert set(classes) == set(range(8))
    assert borders.getchannel(2).getextrema() == (0, 255)
    check_regions(biomes, borders)
    values = {p[0] for p in struct.iter_unpack('<H', heights)}
    assert min(values) == 0 and len(values) > 256 and 3 <= max(values)/10000 - .5 <= 5.001
    print('r16 samples', w, h, 'levels', len(values), 'range', -.5, max(values)/10000-.5)

    def at(x, z):
        i, j = round((x-x0)*r), round((z-z0)*r)
        assert 0 <= i < w and 0 <= j < h
        return i, j

    def flat(x, z):
        i, j = at(x, z)
        assert struct.unpack_from('<H', heights, (w*j+i)*2)[0] == 6500, (x, z)
        assert classes[w*j+i] not in (5, 6)

    cities = DATA['map']['cities']
    for n, (city, (x, z)) in enumerate(cities.items(), 1):
        i, j = at(x, z)
        start = (j*w+i)*3
        realm, district, _ = territory[start:start+3]
        assert district == n and cfg['realms'][str(realm)] == DATA['cities'][city]['realm'], city
        for dx, dz in [(0, 0), (11, 8), (-11, 8), (0, -10)]:
            flat(x+dx, z+dz)
    samples = 0
    segments = []
    for a, b, _ in DATA['routes_km']:
        line = [cities[a], *DATA['map']['roads'].get(a+'|'+b, []), cities[b]]
        for (x, z), (u, v) in zip(line, line[1:]):
            length = math.hypot(u-x, v-z)
            segments.append((x, z, u-x, v-z, length**2))
            steps = math.ceil(length*4)
            for k in range(steps+1):
                for offset in (-2.1, 0, 2.1):
                    flat(x+(u-x)*k/steps-(v-z)*offset/length, z+(v-z)*k/steps+(u-x)*offset/length)
                    samples += 1
    # 2km 격자에서 도로와 겹치는 삼각형의 꼭짓점까지 전부 평탄한지 검사한다.
    def road_distance(x, z):
        nearest = math.inf
        for a, b, dx, dz, squared in segments:
            t = min(1, max(0, ((x-a)*dx+(z-b)*dz)/squared))
            nearest = min(nearest, math.hypot(x-a-t*dx, z-b-t*dz))
        return nearest

    for x in range(x0, x0+(w-1)//r+1, 2):
        for z in range(z0, z0+(h-1)//r+1, 2):
            if road_distance(x, z) <= math.sqrt(2)*(2+2.04):
                flat(x, z)
    props = json.loads((OUT/'props.json').read_text('utf8'))
    counts = Counter()
    for x, z, kind, angle, scale in props:
        i, j = at(x, z)
        assert classes[w*j+i] == {'tree': 1, 'peak': 2, 'rock': 3}[kind]
        assert 0 <= angle <= math.tau and scale > 0
        assert min(math.hypot(x-u, z-v) for u, v in cities.values()) > 14
        assert road_distance(x, z) > 6
        counts[kind] += 1
    assert set(counts) == {'tree', 'peak', 'rock'} and min(counts.values()) > 1
    print('PASS cities', len(cities), 'roads', len(DATA['routes_km']), 'flat probes', samples, 'props', len(props), dict(counts))


if __name__ == '__main__':
    check(Path(sys.argv[1]))
