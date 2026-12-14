"""MUYEOK 지도 시안 → 지형 데이터. Python 3.11+, Pillow. 실행 위치와 무관하다."""
import argparse
import json
import math
import random
import sys
from array import array
from importlib import import_module
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / 'tools/mockups'))
tm = import_module('terrain_mockups')

# EXP1에서 south_desert가 morkia로 바뀌었다. 옛 그림의 색 키만 import 동안 연결한다.
# 시안 좌표계에 투영해 같은 산맥·해안·도로 여백을 그린다. 출력만 실제 km로 돌린다.
SCALE = 3.75


def to_draft(point):
    return [round(v / SCALE, 6) for v in point]


MAP = dict(tm.MAP,
           cities={k: to_draft(pt) for k, pt in tm.MAP['cities'].items()},
           roads={k: [to_draft(pt) for pt in line] for k, line in tm.MAP['roads'].items()})
colors = tm.MAP['realm_colors']
if 'south_desert' not in colors:
    tm.MAP['realm_colors'] = dict(colors, south_desert=colors[tm.DATA['cities']['tamast']['realm']])
try:
    world = import_module('world_map_mockup')
finally:
    tm.MAP['realm_colors'] = colors

SEED = 20261212
R = world.R
CHUNK = 64
X = math.floor(world.X0/CHUNK)*CHUNK
Z = math.floor(world.Z0/CHUNK)*CHUNK
W = (math.ceil(world.X1/CHUNK)*CHUNK-X)*R + 1
H = (math.ceil(world.Z1/CHUNK)*CHUNK-Z)*R + 1
SIZE = W, H
PLAIN, FOREST, MOUNTAIN, DESERT, TUNDRA, LAKE, SEA, WILD = range(8)


def blank(value=0):
    return Image.new('L', SIZE, value)


def pixel(x, z):
    return round((x-X)*R), round((z-Z)*R)


def raster(line):
    return [pixel(*p) for p in line]


def paths():
    # EconomyBridge.MapData와 같은 경로 순서. 굴곡점이 없으면 직선.
    for a, b, _km in tm.DATA['routes_km']:
        yield [MAP['cities'][a], *MAP['roads'].get(a+'|'+b, []), MAP['cities'][b]]


def clearance():
    base = blank()
    draw = ImageDraw.Draw(base)
    for path in paths():
        line = raster(path)
        draw.line(line, fill=255, width=12*R+1, joint='curve')
        for x, y in line:
            draw.circle((x, y), 6*R, fill=255)
    for site in MAP['cities'].values():
        draw.circle(pixel(*site), 16*R, fill=255)
    # 도로·도시 안쪽은 완전한 평면. 바깥으로만 높이를 복귀시킨다.
    return ImageChops.lighter(base, base.filter(ImageFilter.GaussianBlur(3*R)).point(lambda t: t*2))


def mountains():
    relief = blank()
    for ridge, half in world.RIDGES_W:
        strip = blank()
        draw = ImageDraw.Draw(strip)
        for k in range(24, 0, -1):
            t = k/24
            radius = round(t*(half+6)*R)
            level = round(255*(1-t)**1.55)
            draw.line(raster(ridge), fill=level, width=2*radius+1, joint='curve')
            for pt in raster(ridge):
                draw.circle(pt, radius, fill=level)
        relief = ImageChops.lighter(relief, strip)
    return relief.filter(ImageFilter.GaussianBlur(1.25))


def noise(rng, spacing):
    size = math.ceil(W/(spacing*R)), math.ceil(H/(spacing*R))
    return Image.frombytes('L', size, rng.randbytes(math.prod(size))).resize(SIZE, Image.Resampling.BICUBIC)


def ground(state, out):
    rng = random.Random(SEED)
    hills = mountains()
    flat = clearance()
    field = Image.blend(noise(rng, 20), noise(rng, 5), .38)
    kind = state.point(lambda n: DESERT if n == world.TAMAST or world.SOUTH_STATE <= n < world.NE_STATE else PLAIN)
    draw = ImageDraw.Draw(kind)
    draw.polygon(raster(world.TUNDRA_P), fill=TUNDRA)
    for poly in world.FORESTS:
        draw.polygon(raster(poly), fill=FOREST)
    kind.paste(WILD, mask=state.point(lambda n: 255 if n == world.MIJI else 0))
    kind.paste(MOUNTAIN, mask=hills.point(lambda n: 255 if n >= 38 else 0))
    for n, biome in ((world.SEA, SEA), (world.LAKE, LAKE)):
        kind.paste(biome, mask=state.point(lambda v: 255 if v == n else 0))
    water = kind.point(lambda b: 255 if b in (LAKE, SEA) else 0)
    distance = water.filter(ImageFilter.GaussianBlur(9*R))
    # 바닥 높이 계산은 실수, 끝에서만 uint16 LE로 양자화한다.
    raw = array('H')
    for wet, n, m, clear in zip(water.tobytes(), field.tobytes(), hills.tobytes(), flat.tobytes()):
        if wet:
            raw.append(0)
            continue
        base = .3*n/255
        height = base + (3.75 + 1.95*n/255)*m/255
        height = min(5., height)
        raw.append(round(10000*(.5 + height + (.15-height)*clear/255)))
    if sys.byteorder != 'little':
        raw.byteswap()
    (out/'heights.r16').write_bytes(raw.tobytes())
    relief = Image.blend(field, hills, .42)
    Image.merge('RGB', (kind, relief, distance)).save(out/'biomes.png')
    return kind.tobytes(), flat.tobytes()


def boundaries(state, out):
    # 시안의 EMPIRE에는 서부 왕국도 들어 있다. 국경을 먼저 확정한 뒤 나라 안에서만
    # 관할을 나눠야 토어부르크·베르크슈타트가 생겨도 산맥 서쪽을 잠식하지 않는다.
    country = bytearray(state.tobytes())
    district = bytearray(len(country))
    groups = {}
    realms = {world.NORTH: 'north_duchy', world.SKA: 'ska'}
    colors = {}
    for n in sorted(set(country)):
        if n >= world.NE_STATE:
            col = world.NE_COLORS[(n-world.NE_STATE) % len(world.NE_COLORS)]
        elif n >= world.SOUTH_STATE:
            col = world.SOUTH_COLORS[(n-world.SOUTH_STATE) % len(world.SOUTH_COLORS)]
        else:
            col = world.COLOR[n]
        colors[n] = '#%02x%02x%02x' % col
    for i, (city, (x, z)) in enumerate(tm.MAP['cities'].items(), 1):
        realm = tm.DATA['cities'][city]['realm']
        key = 128 + list(MAP['realm_colors']).index(realm)
        realms[key] = realm
        colors[key] = MAP['realm_colors'][realm]
        groups.setdefault(key, []).append((x, z, i))
    ids = {name: key for key, name in realms.items()}
    west_id = ids['aquitania']
    # expansion_mockup.WEST_P의 동쪽 변(산맥의 틈도 연결). 외곽은 원래 대륙으로 자른다.
    north, south = tm.RIDGES
    divide = [(-45, Z), (-45, -152), *north[1:], *south, (-84, Z+H/R)]
    west_mask = blank()
    ImageDraw.Draw(west_mask).polygon(raster([(X, Z), *divide, (X, Z+H/R)]), fill=1)
    west_side = west_mask.tobytes()
    morkia = world.realm_at(*MAP['cities']['tamast'])
    # map-scale의 마물 지대 편입 범위와 굴곡은 그대로 둔다. 관할 거리에는 굴곡을 쓰지 않는다.
    west = [MAP['cities'][cid] for cid in MAP['cities'] if tm.DATA['cities'][cid]['realm'] == 'aquitania']
    reach = math.dist(MAP['cities']['lamarche'], MAP['cities']['montroche'])
    for j in range(H):
        z = Z+j/R
        dx = 4*math.sin(z/7)
        for i in range(W):
            at = j*W+i
            if country[at] == world.EMPIRE:
                country[at] = west_id if west_side[at] else ids['tiel_empire']
            elif country[at] == morkia:
                country[at] = ids['morkia']
            elif country[at] == world.MIJI:
                x = X+i/R
                if any((x+dx-u)**2 + (z+4*math.cos(x/8)-v)**2 <= reach**2 for u, v in west):
                    country[at] = west_id
            seeds = groups.get(country[at])
            if not seeds:
                continue
            # 원본 km 좌표로 계산한다. 시안 좌표 반올림을 거치면 동거리 판정이 달라진다.
            wx, wz = (X+i/R)*SCALE, z*SCALE
            _, _, district[at] = min(seeds, key=lambda s: (s[0]-wx)**2 + (s[1]-wz)**2)
    regions = Image.frombytes('L', SIZE, bytes(country))
    cities = Image.frombytes('L', SIZE, bytes(district))
    coast = state.point(lambda n: 255 if n in (world.SEA, world.LAKE) else 0).filter(ImageFilter.MaxFilter(5))
    # 국경은 이전과 같은 3표본 폭. 양쪽에 관할이 있고 같은 나라인 곳에만
    # 원래의 1표본 경계를 30%로 찍는다. 교차점에서는 국경이 우선한다.
    frontier = world.edges(regions).filter(ImageFilter.MaxFilter(3))
    internal = world.edges(cities)
    assigned = cities.point(lambda n: 255 if n else 0).filter(ImageFilter.MinFilter(3))
    thin = ImageChops.darker(internal, assigned).point(lambda n: round(n * .30))
    edges = ImageChops.lighter(frontier, thin)
    Image.merge('RGB', (regions, cities, ImageChops.subtract(edges, coast))).save(out/'borders.png')
    political = {i: MAP['political_colors'][name] for i, name in realms.items() if name in MAP['political_colors']}
    return dict(origin=[X*SCALE, Z*SCALE], samples=SIZE, density=R/SCALE, chunk=CHUNK*SCALE,
                scale=SCALE, realms=realms, colors=colors,
                political_colors=political,
                districts=list(MAP['cities']))


def placements(kinds, flat):
    rng = random.Random(SEED)
    result = []
    for biome, name, spacing in ((FOREST, 'tree', 5), (MOUNTAIN, 'peak', 6), (DESERT, 'rock', 13)):
        for j in range(0, H-1, spacing*R):
            for i in range(0, W-1, spacing*R):
                u = i + rng.uniform(.13, .87)*spacing*R
                v = j + rng.uniform(.13, .87)*spacing*R
                if u >= W-1 or v >= H-1:
                    continue
                x, z = round(X+u/R, 3), round(Z+v/R, 3)
                col, row = pixel(x, z)
                at = row*W + col
                if kinds[at] != biome or flat[at] > 8:
                    continue
                result.append([round(x*SCALE, 6), round(z*SCALE, 6), name,
                               round(rng.random()*math.tau, 5), round(rng.uniform(.72, 1.22), 3)])
    # 각 묶음의 앞부분만 그리는 먼 거리에서도 한쪽으로 몰리지 않게 한다.
    rng.shuffle(result)
    return result


def build(out):
    out.mkdir(parents=True, exist_ok=True)
    world.base_layer()
    state = blank(world.SEA)
    state.paste(world.STATE, pixel(world.X0, world.Z0))
    kinds, flat = ground(state, out)
    layout = boundaries(state, out)
    props = placements(kinds, flat)
    for name, data in [('layout', layout), ('props', props)]:
        with (out/(name+'.json')).open('w', encoding='utf8', newline='\n') as f:
            json.dump(data, f, separators=(',', ':'), sort_keys=True)
            f.write('\n')
    print('built', out, SIZE, 'props', len(props))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--out', type=Path, default=ROOT/'game/map3d/terrain')
    build(parser.parse_args().out)
