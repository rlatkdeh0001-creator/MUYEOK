"""In-memory examples for test_road only. No real benchmark, output or CLI."""
from hashlib import sha256
import json
import road


def example(source):
    raw = json.dumps(source).encode()
    return [make(x) for x in (raw, road.promote(raw))]


def make(raw):
    cfg = json.loads(raw)
    names = {k: c['ko'] for k, c in cfg['cities'].items() if isinstance(c, dict) and 'prod' in c}
    cities = {k: dict(fulfillment=1, fulfillmentNow=1, population=1, startPopulation=1, growth=0,
                      grows=0, shrinks=0) for k in names}
    links = cfg['travel']['links']
    edges = {road.pair(x['a'], x['b']): x['tier'] for x in links}
    roads = [{'from': a, 'to': b} for a, b, _ in cfg['routes_km']]
    auto, trips, rivals = [], [], []
    directions = {}
    for d in (360, 720):
        food = 37 * d // 30
        def sample(route, mode, stops):
            legs = [{'from': a, 'to': b, 'trips': 1, 'elapsedDays': d // len(stops), 'meanDays': d // len(stops)}
                    for a, b in zip(stops, stops[1:] + stops[:1])]
            return dict(route=route, stops=stops, mode=mode, horizon=d, days=d, seed=2529, scenario='events',
                        cities=cities, startCash=10000, cash=10000, cashPerDay=0, bankrupt=False, foodDue=food,
                        foodEaten=food, fromCargo=food, forcedGrain=0, innMeals=0, missedUnits=0, hungerDays=0,
                        hungerDebt=0, hungryDays=0, encounters=0, avoided=0, won=0, lost=0, fled=0, potion=0,
                        actualShelfLoss={}, lostUnitDays=0, expiredUnits=0, expiredHeld=0, legs=legs, laps=1,
                        openLegDays=0, meanLapDays=d, openLapDays=0)
        for route, stops in road.FIXED.items():
            for a, b in zip(stops, stops[1:] + stops[:1]):
                directions[a, b] = False
            for mode in ('auto', 'profit'):
                auto.append(sample(route, mode, stops))
        for a, b, _ in cfg['routes_km']:
            trips.append(sample(f'{a}>{b}', 'auto', [a, b]))
        for scenario in ('test20', 'live'):
            for level in ('easy', 'normal', 'hard', 'master'):
                rivals.append(dict(level=level, scenario=scenario, days=d, seed=2026, worth=10, rank=1,
                                   cities=cities, bookError=0, bankrupt=False, trips=1, startCash=500))
    # A geometric contract example: unbuilt crossings use the scaled centre distance, not a survey.
    from math import dist
    lengths = {road.pair(a, b): km for a, b, km in cfg['routes_km']}
    pos = cfg['map']['cities']
    for u, v in edges:
        if (u, v) not in lengths:
            lengths[u, v] = dist(pos[u], pos[v]) * cfg['travel']['offroad']['distance_mult']
    drives = []
    for a, b, direct in [(x['a'], x['b'], True) for x in links] + [(a, b, False) for a, b in directions]:
        # Any contiguous path is enough for this shape test.
        queue = [[a]]
        seen = {a}
        for path in queue:
            if path[-1] == b:
                break
            for u, v in edges:
                if path[-1] in (u, v):
                    new = u if v == path[-1] else v
                    if new not in seen:
                        queue.append(path + [new])
                        seen.add(new)
        tiers = [edges[road.pair(u, v)] for u, v in zip(path, path[1:])]
        distances = [lengths[road.pair(u, v)] for u, v in zip(path, path[1:])]
        days = sum(km / (25 * road.SPEED.get(t, .5)) for km, t in zip(distances, tiers, strict=True))
        drives.append({'from': a, 'to': b, 'path': path, 'tiers': tiers, 'days': days, 'km': sum(distances), 'direct': direct})
    west = dict(days=720, horizon=720, seed=2529, cash=10000, laps=1, bankrupt=False, power=20,
                policy='always_flee', tierDays={edges[road.pair(*road.WEST[:2])]: 720}, events=[])
    return raw, dict(schema=2, dataSha256=sha256(raw).hexdigest(), cityNames=names, roads=roads, auto=auto,
                     roundTrips=trips, rivals=rivals, drives=drives, west=west)
