"""Compare scaled data with an unscaled map-3 checkout and an independent rebuild."""
import hashlib
import json
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CONFIG = 'balance-data/p0_economy.json'
TERRAIN = 'game/map3d/terrain'
SCALE = 3.75


def load(path):
    return json.loads(path.read_text(encoding='utf8'))


def check(old, rebuilt):
    base, data = load(old / CONFIG), load(ROOT / CONFIG)
    routes = base['routes_km']
    for road in routes:
        road[2] = math.floor(road[2] * SCALE + .5)
    assert data['routes_km'] == routes, 'route lengths or order'
    legs = {(a, b): km for a, b, km in routes}
    assert legs['tiel', 'kornfeld'] + legs['kornfeld', 'tamast'] == 750
    cities, roads = base['map']['cities'], base['map']['roads']
    bends = [pt for line in roads.values() for pt in line]
    for point in [*cities.values(), *bends]:
        point[:] = [round(v * SCALE, 6) for v in point]
    assert base == data, 'only coordinates and route lengths may change'
    print('PASS only scale changes: cities', len(cities), 'bends', len(bends), 'routes', len(legs))
    src, dest = old / TERRAIN, ROOT / TERRAIN
    assert rebuilt.resolve() != dest.resolve()
    before, now = load(src / 'layout.json'), load(dest / 'layout.json')
    for name in ('layout.json', 'biomes.png', 'borders.png', 'heights.r16', 'props.json'):
        raw = (dest / name).read_bytes()
        assert raw == (rebuilt / name).read_bytes(), name
        if name not in ('layout.json', 'props.json'):
            assert raw == (src / name).read_bytes(), name
        print('MATCH', name, len(raw), hashlib.sha256(raw).hexdigest())
    assert now['samples'] == before['samples'] and now['scale'] == SCALE
    assert now['chunk'] == before['chunk'] * SCALE
    assert now['origin'] == [v * SCALE for v in before['origin']]
    assert now['density'] * SCALE == before['density']
    for key in ('colors', 'political_colors', 'realms', 'districts'):
        assert now[key] == before[key]
    cells = now['chunk'] * now['density']
    assert cells % 4 == 0 and all((n - 1) % cells == 0 for n in now['samples'])
    sites = load(src / 'props.json')
    for row in sites:
        row[:2] = [round(v * SCALE, 6) for v in row[:2]]
    assert sites == load(dest / 'props.json')
    print('PASS props', len(sites), 'mesh spacing', 4 / now['density'], 'km, extent',
          [(n - 1) / now['density'] for n in now['samples']], 'km')


if __name__ == '__main__':
    check(Path(sys.argv[1]), Path(sys.argv[2]))
