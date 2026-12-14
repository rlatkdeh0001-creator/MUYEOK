"""EXP2 지도 계약 검사. Python 3.11+, Pillow. build_terrain을 불러오지 않는다."""
import argparse
import hashlib
import json
import math
from collections import Counter, defaultdict
from pathlib import Path

from PIL import Image, ImageChops, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'game/map3d/terrain'
EMPIRE = 'tiel_empire'

# map-scale의 기존 좌표(표시용 반올림 전)와 도시 기획 5.1 후보 1.
ORIGINAL = {
    'tiel': [0, 0], 'eisenburg': [-37.5, -468.75], 'kornfeld': [-56.25, 337.5],
    'salzbrueck': [356.25, 150], 'lamarche': [-393.75, -56.25], 'tamast': [-270, 562.5],
    'weidenfeld': [-172.5, 187.5], 'holzhafen': [390, -217.5], 'schneefeld': [217.5, -457.5],
    'sandburg': [330, 337.5], 'montroche': [-480, -307.5], 'beaumarche': [-562.5, 195],
}
NEW = {
    'nordheim': ('노르트하임', 'Nordheim', 17, -159),
    'kaltenbrunn': ('칼텐브룬', 'Kaltenbrunn', 5, -315),
    'mittelfeld': ('미텔펠트', 'Mittelfeld', -28, 169),
    'ostheim': ('오스트하임', 'Ostheim', 195, 34),
    'lindenau': ('린데나우', 'Lindenau', 131, -71),
    'waldheim': ('발트하임', 'Waldheim', 261, -144),
    'seeheim': ('제하임', 'Seeheim', 445, -30),
    'nordwald': ('노르트발트', 'Nordwald', 304, -338),
    'marktdorf': ('마르크트도르프', 'Marktdorf', 165, 278),
    'westheim': ('베스트하임', 'Westheim', -125, -56),
    'torburg': ('토어부르크', 'Torburg', -255, -75),
    'bergstadt': ('베르크슈타트', 'Bergstadt', -216, -262),
    'wiesental': ('비젠탈', 'Wiesental', -103, 112),
    'lerchenfeld': ('레르헨펠트', 'Lerchenfeld', -126, 248),
    'frostheim': ('프로스트하임', 'Frostheim', 90, -463),
    'suedufer': ('쥐트우퍼', 'Südufer', 440, 244),
}


def load(path):
    return json.loads(path.read_text(encoding='utf8'))


def check_cities(data):
    coords = data['map']['cities']
    assert set(coords) == set(data['cities']) == ORIGINAL.keys() | NEW.keys(), 'expected 28 cities'
    for cid, pos in ORIGINAL.items():
        assert coords[cid] == pos, cid
    for cid, (ko, de, x, z) in NEW.items():
        city = data['cities'][cid]
        pop = 1000 if cid in ('marktdorf', 'torburg', 'bergstadt') else 100
        assert (city['ko'], city['de'], city['pop']) == (ko, de, pop), cid
        assert coords[cid] == [x, z], cid
    foreign = {'montroche': 'aquitania', 'lamarche': 'aquitania', 'beaumarche': 'aquitania', 'tamast': 'morkia'}
    for cid, city in data['cities'].items():
        assert city['realm'] == foreign.get(cid, EMPIRE), cid
    print('PASS sites 28 (empire 24), names, population and realms')


def pair(a, b):
    assert a != b, a
    return tuple(sorted((a, b)))


def check_roads(data):
    # 6.3 표의 반올림 전 합계와 분할 비율. 그대로인 5개는 map-scale 정수 유지.
    expected = {}

    def split(path, total, *parts):
        ids = path.split()
        lengths = parts or [total / (len(ids) - 1)] * (len(ids) - 1)
        assert len(ids) == len(lengths) + 1 and sum(lengths) == total
        for a, b, km in zip(ids, ids[1:], lengths):
            expected[pair(a, b)] = km

    split('tiel nordheim kaltenbrunn eisenburg', 562.5)
    split('tiel mittelfeld kornfeld', 375)
    split('tiel ostheim salzbrueck', 468.75)
    split('tiel lindenau waldheim holzhafen', 562.5)
    split('tiel wiesental weidenfeld', 281.25, 168.75, 112.5)
    split('kornfeld lerchenfeld weidenfeld', 281.25, 168.75, 112.5)
    split('kornfeld marktdorf salzbrueck', 468.75)
    split('marktdorf sandburg', 225)
    split('salzbrueck suedufer sandburg', 281.25)
    split('salzbrueck seeheim holzhafen', 468.75)
    split('holzhafen nordwald schneefeld', 375)
    split('eisenburg frostheim schneefeld', 281.25)
    split('tiel westheim torburg lamarche', 656.25, 217, 217, 222.25)
    split('eisenburg bergstadt lamarche', 562.5)
    split('weidenfeld lamarche', 400)
    split('eisenburg montroche', 563)
    split('weidenfeld beaumarche', 469)
    split('kornfeld tamast', 375)
    split('lamarche montroche', 375)
    split('lamarche beaumarche', 375)
    routes = data['routes_km']
    assert len(routes) == len(expected) == 36, 'expected 36 roads'
    actual = {pair(a, b): km for a, b, km in routes}
    assert actual == expected, actual.items() ^ expected.items()
    assert set(data['map']['roads']) == {a + '|' + b for a, b, _ in routes}, 'road bends / direction'
    mountain = data['mountain_routes']
    assert len(mountain) == 5 and {pair(*p) for p in mountain} == {
        pair('eisenburg', 'bergstadt'), pair('bergstadt', 'lamarche'), pair('weidenfeld', 'lamarche'),
        pair('eisenburg', 'montroche'), pair('weidenfeld', 'beaumarche')}
    assert len(data['desert_routes']) == 1 and pair(*data['desert_routes'][0]) == pair('kornfeld', 'tamast')
    print('PASS 36 roads, 13 split totals, 5 mountain, 1 desert')
    return actual


def check_lines(countries, owners, ink, biome):
    # 좌·위와 다른 칸, 국경 3표본 우선, 관할선 1표본. 가장자리는 모두 대해다.
    def edges(image):
        left = ImageChops.difference(image, ImageChops.offset(image, 1, 0))
        above = ImageChops.difference(image, ImageChops.offset(image, 0, 1))
        return ImageChops.lighter(left, above).point([0] + [255] * 255)

    expected = edges(countries).filter(ImageFilter.MaxFilter(3))
    thin = edges(owners).point(lambda value: round(value * .3))
    thin.paste(0, mask=owners.filter(ImageFilter.MinFilter(3)).point(lambda i: 255 if not i else 0))
    expected = ImageChops.lighter(expected, thin)
    coast = biome.point(lambda i: 255 if i in (5, 6) else 0).filter(ImageFilter.MaxFilter(5))
    expected.paste(0, mask=coast)
    assert expected.tobytes() == ink.tobytes(), 'political ink differs from country/district boundaries'


def check_mask(data, out):
    cfg = load(out / 'layout.json')
    coords = data['map']['cities']
    assert cfg['districts'] == list(coords), 'district IDs'
    assert cfg['scale'] == 3.75 and cfg['density'] == 1 / 1.875 and cfg['origin'] == [-1680, -1440]
    borders, biomes = (Image.open(out / n) for n in ('borders.png', 'biomes.png'))
    assert list(borders.size) == cfg['samples'] == [1921, 1409] and biomes.size == borders.size
    # map-scale의 지형 RGB (PNG 압축 설정과 무관)와 아퀴타니아 편입 마물 지형.
    assert hashlib.sha256(biomes.tobytes()).hexdigest() == '7fd35844b3d8b8bf6dfd8c8cfd1995defabdc93a0737fbab13ad66ff797ba5bb'
    country, owners, ink = borders.split()
    biome = biomes.getchannel(0)
    check_lines(country, owners, ink, biome)
    w, h = borders.size
    start_x, start_z = cfg['origin']
    ids = {name: int(n) for n, name in cfg['realms'].items()}
    assert {'north_duchy', 'ska', EMPIRE, 'aquitania', 'morkia'} <= ids.keys()
    groups = defaultdict(list)
    for n, (cid, (x, z)) in enumerate(coords.items(), 1):
        realm = ids[data['cities'][cid]['realm']]
        groups[realm].append((int(x * 8), int(z * 8), n))
        at = round((x - start_x) * cfg['density']), round((z - start_z) * cfg['density'])
        assert borders.getpixel(at)[:2] == (realm, n), (cid, at)

    # 1/8km 정수 좌표로 독립 재계산. 동일 거리는 layout의 앞선 ID 우선.
    mask = owners.tobytes()
    wild = 0
    for i, (reg, actual, terrain) in enumerate(zip(country.tobytes(), mask, biome.tobytes())):
        if terrain == 7 and reg == ids['aquitania']:
            wild += 1
        if reg not in groups or terrain in (5, 6):
            assert not actual, ('water/unassigned', i, reg, actual)
            continue
        x, z = start_x * 8 + (i % w) * 15, start_z * 8 + (i // w) * 15
        _, expected = min(((x - u)**2 + (z - v)**2, n) for u, v, n in groups[reg])
        assert actual == expected, ('nearest in realm', x/8, z/8, actual, expected)
    assert wild == 23017, ('Aquitania wild biome', wild)
    print('PASS nearest city, water, district IDs and lines, biomes, Aquitania wild', wild)
    return cfg, mask


def check_links(data, cfg, mask, roads):
    # 접경은 상하좌우의 공통 변만 인정한다. 대각선에서 한 점만 닿으면 이웃이 아니다.
    w, _ = cfg['samples']
    names = [None] + cfg['districts']
    borders = set()
    for delta in (1, w):
        for u, v in zip(mask, mask[delta:]):
            if u and v and u != v:
                borders.add(pair(names[u], names[v]))
    links = data['travel']['links']
    tiers = {pair(row['a'], row['b']): row['tier'] for row in links}
    assert len(tiers) == len(links) and tiers.keys() == borders, tiers.keys() ^ borders
    assert roads.keys() <= borders and len(borders) == 67
    west = {pair('tiel', 'westheim'), pair('westheim', 'torburg'), pair('torburg', 'lamarche')}
    assert west <= roads.keys()
    for key, tier in tiers.items():
        assert tier == ('gravel' if key in west else 'dirt' if key in roads else 'none'), (key, tier)
    assert [data['travel'][t]['speed_mult'] for t in ('gravel', 'paved', 'imperial')] == [1.25, 1.5, 2.0]
    assert data['travel']['dirt']['speed_mult'] == 1.0
    assert data['travel']['offroad']['speed_mult'] == 0.5 and data['travel']['offroad']['distance_mult'] == 1.2
    print('PASS all shared borders and tiers:', dict(Counter(tiers.values())))

    xy = data['map']['cities']
    ox, oz = cfg['origin']
    def owner(x, z):
        i = round((x - ox) * cfg['density'])
        j = round((z - oz) * cfg['density'])
        return names[mask[j * w + i]]

    for link in links:
        a, b, tier = link['a'], link['b'], link['tier']
        bends = data['map'].get('offroad_bends' if tier == 'none' else 'roads', {})
        points = [xy[a], *bends.get(a + '|' + b, []), xy[b]]
        trace = []
        for (x, z), (u, v) in zip(points, points[1:]):
            steps = math.ceil(math.hypot(u - x, v - z) * 8) + 1
            for i in range(steps + 1):
                region = owner(x + (u-x)*i/steps, z + (v-z)*i/steps)
                if not trace or trace[-1] != region:
                    trace.append(region)
        assert [r for r in trace if r] == [a, b], (a, b, trace)
        if tier != 'none':
            assert trace == [a, b], (a, b, trace)
    print('PASS built roads and offroad polylines: no third district')


def main():
    if not __debug__:
        raise SystemExit('Run without -O: this checker uses assertions')
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--terrain', type=Path, default=OUT)
    args = parser.parse_args()
    data = load(ROOT / 'balance-data/p0_economy.json')
    check_cities(data)
    roads = check_roads(data)
    cfg, mask = check_mask(data, args.terrain)
    check_links(data, cfg, mask, roads)


if __name__ == '__main__':
    main()
