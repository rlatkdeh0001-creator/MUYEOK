"""건강검진: 수익·순위 등에 합격선을 두지 않는 전후 측정."""
import argparse
import hashlib
import json
import math
import subprocess
from decimal import Decimal
import importlib
from itertools import product, pairwise
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / 'road/measure'))
road = importlib.import_module('road')
sys.path.pop(0)
exp2, require, pair = road.exp2, road.require, road.pair

SEEDS = (2026, 2529, 7, 42, 12345)
SIDES = ('before', 'after')
DLL = HERE / 'bin/Debug/net10.0/Health.dll'


def fronts(cfg):
    cities = cfg['cities']
    result = {'aquitania': set(), 'morkia': set()}
    for link in cfg['travel']['links']:
        a, b = link['a'], link['b']
        if link['tier'] != 'none':
            for realm in result:
                if {cities[a]['realm'], cities[b]['realm']} == {exp2.EMPIRE, realm}:
                    result[realm].update([a, b])
    return {realm: sorted(ids) for realm, ids in result.items()}


def stats(values):
    observed = [Decimal(v) for v in values if v is not None]
    if not observed:
        return '—'
    count = '' if len(observed) == len(values) else f' ({len(observed)}/{len(values)})'
    return f'{sum(observed) / len(observed):,.2f} / {min(observed):,.2f}{count}'


def check(source, raw, seed):
    cfg = road.parse(source)
    require(raw['dataSha256'] == hashlib.sha256(source).hexdigest() and raw['seed'] == seed, 'input or seed mismatch')
    cities = {k: v for k, v in cfg['cities'].items() if isinstance(v, dict) and 'prod' in v}
    require(raw['cityNames'] == {k: v['ko'] for k, v in cities.items()} and len(cities) == 28, 'cities')
    require(raw['fronts'] == fronts(cfg), 'wrong front cities')
    travel = cfg['travel']
    tiers = {pair(r['a'], r['b']): r['tier'] for r in travel['links']}
    km = {pair(a, b): float(d) for a, b, d in cfg['routes_km']}
    points = cfg['map']['cities']
    for a, b in tiers.keys() - km.keys():
        km[a, b] = math.dist(points[a], points[b]) * float(travel['offroad']['distance_mult'])

    def legs(trip):
        edges = [pair(a, b) for a, b in pairwise(trip['path'])]
        require(edges and exp2.close(trip['km'], sum(km[e] for e in edges)), 'trip km')
        return edges

    drive = raw['drive']
    edges = legs(drive)
    require(drive['path'][0] == 'tiel' and drive['path'][-1] == 'tamast' and not drive['direct'], 'drive')
    require(drive['tiers'] == [tiers[e] for e in edges], 'drive tiers')
    days = sum(km[e] / float(travel['base_km_per_day'] * travel['offroad' if tiers[e] == 'none' else tiers[e]]['speed_mult'])
               for e in edges)
    require(exp2.close(drive['days'], days), 'arrival time')

    auto = exp2.index(raw['auto'], 'route', 'mode', 'scenario', 'seed', 'horizon')
    rivals = exp2.index(raw['rivals'], 'scenario', 'level', 'seed', 'days')
    books = exp2.index(raw['ledgers'], 'scenario', 'level', 'seed')
    require(auto.keys() == set(product(exp2.ROUTES, exp2.MODES, ['events'], [seed], exp2.DAYS)), 'auto grid')
    require(rivals.keys() == set(product(exp2.SCENARIOS, exp2.LEVELS, [seed], exp2.DAYS)), 'rival grid')
    require(books.keys() == set(product(exp2.SCENARIOS, exp2.LEVELS, [seed])), 'ledger grid')
    require(all(r['stops'] == road.FIXED[r['route']] for r in auto.values()), 'route stops')
    exp2.validate_rows(raw, auto, rivals)
    for key, book in books.items():
        starts, trips = [], []
        for e in book['entries']:
            if e['kind'] == 'depart':
                require(len(starts) == len(trips), 'overlapping trips')
                starts.append(e)
            elif e['kind'] == 'trip':
                require(len(starts) == len(trips) + 1, 'missing departure')
                s = starts[-1]
                require((e['subject'], e['city'], e['units']) == (s['city'], s['subject'], e['day'] - s['day']), 'arrival')
                trips.append(e)
        paths = book['departures']
        for s, p in zip(starts, paths, strict=True):
            require((p['day'], p['path'][0], p['path'][-1]) == (s['day'], s['city'], s['subject']), 'departure')
            legs(p)
        for d in exp2.DAYS:
            row = rivals[*key, d]
            n = sum(t['day'] <= d for t in trips)
            end = [e['day'] for e in book['entries'] if e['kind'] == 'bankrupt' and e['day'] <= d]
            require(end == ([row['elapsedDays']] if row['bankrupt'] else []) and
                    (row['bankrupt'] or row['elapsedDays'] == d), 'bankruptcy clock')
            require(row['trips'] == n and ((row['meanKm'] is None) if not n else
                    exp2.close(row['meanKm'], sum(p['km'] for p in paths[:n]) / n)), 'completed km')
    return auto, rivals


def summarize(cfg, raws, auto, rivals, seeds):
    rows = {}
    names = raws[0]['cityNames']
    empire = [k for k in names if cfg['cities'][k]['realm'] == exp2.EMPIRE]
    require(len(empire) == 24, 'empire size')
    for realm, title in [('aquitania', '서부'), ('morkia', '남부')]:
        lists = [r['fronts'][realm] for r in raws]
        rows[title + ' 전선'] = {'양국 합계': stats([len(ids) for ids in lists]),
            '제국 측': stats([len(set(ids) & set(empire)) for ids in lists]),
            '도시': '·'.join(names[c] for c in lists[0]) or '—'}
    drive = raws[0]['drive']
    require(all(r['drive'] == drive for r in raws), 'controlled route changed')
    rows['티엘–타마스트'] = {'경로': '→'.join(names[c] for c in drive['path']),
        'km': f"{drive['km']:.4f}", '실제 일수': f"{drive['days']:.6f}"}
    for d in exp2.DAYS:
        cities = [rivals['live', 'normal', s, d]['cities'] for s in seeds]
        rows[f'제국 {d}'] = {'충족률(%)': stats([100 * sum(x[c]['fulfillment'] for c in empire) / len(empire) for x in cities]),
            '인구': stats([sum(x[c]['population'] for c in empire) for x in cities]),
            '증감': stats([sum(x[c]['growth'] for c in empire) for x in cities])}
    for mode, d in product(exp2.MODES, exp2.DAYS):
        for route in (*exp2.ROUTES, '7노선'):
            routes = exp2.ROUTES if route == '7노선' else [route]
            groups = [[auto[r, mode, 'events', s, d] for r in routes] for s in seeds]
            row = {}
            for field, label in [('cashPerDay', '현금 일당'), ('hungryDays', '식량 부족일')]:
                row[label] = stats([sum(Decimal(x[field]) for x in group) / len(group) for group in groups])
            row['파산 수'] = f"{sum(x['bankrupt'] for group in groups for x in group)}/{len(seeds)*len(routes)}"
            rows[f'{exp2.MODES[mode]} {d} {route}'] = row
    for scenario, d in product(exp2.SCENARIOS, exp2.DAYS):
        for level, label in exp2.LEVELS.items():
            group = [rivals[scenario, level, s, d] for s in seeds]
            row = {title: stats([r[k] for r in group]) for k, title in
                   [('worth', '자산'), ('animals', '말'), ('trips', '완주'), ('meanKm', '평균 km')]}
            row['파산 수'] = f"{sum(x['bankrupt'] for x in group)}/{len(group)}"
            row['시드별 순위'] = '·'.join(str(x['rank']) for x in group)
            rows[f'{exp2.SCENARIOS[scenario]} {d} {label}'] = row
    return rows


def report(out, sample):
    meta = exp2.load(out / 'manifest.json')
    seeds = SEEDS[:1] if sample else SEEDS
    require(meta['seeds'] == list(seeds), 'sample/full seed mismatch')
    arms = []
    for side in SIDES:
        def read(tag):
            path = out / f'{side}.{tag}.json'
            require(road.digest(path) == meta['files'][path.name], f'changed {path}')
            return path.read_bytes()

        source = read('input')
        raws, auto, rivals = [], {}, {}
        for seed in seeds:
            data = road.parse(read(seed))
            a, r = check(source, data, seed)
            auto.update(a)
            rivals.update(r)
            raws.append(data)
        arms.append(summarize(road.parse(source), raws, auto, rivals, seeds))
    before, after = arms
    require(before.keys() == after.keys(), 'unpaired sections')
    lines = ['# ' + ('개발 표본' if sample else '지도 건강검진 · 전 → 후 기준선'), '',
        '시드 순서: ' + ', '.join(map(str, seeds)) + '. 수치 칸: **평균 / 최저 → 평균 / 최저**. 파산은 건수/전체, 순위는 시드 순(자산 1위가 최대, 동률 공동).',
        '360·720일 누적. 자동은 전력 20·72칸·현금 10,000, 사건·마물 켬, 라이벌 없음. 일당은 현금 증감÷실제 경과일(파산 시 중단). 식량 부족일은 hungry 발생일. 7노선 행은 시드별 노선 산술평균을 집계.',
        'K 코른펠트, T 티엘, S 잘츠브뤼크, E 아이젠부르크, Ta 타마스트. 자동 노선과 별개로 R1 방식의 티엘→타마스트 통제 편도(시드 2529, 직접 몰기·사건·마물·라이벌·식량 소비 끔)를 실주행.',
        '전선은 초기 직결 길 기준. 제국은 live 보통 세계 24곳의 충족률 단순평균·인구 합. 시험 20은 잡음·사건·인구 성장 끔. 평균 km는 시드별 완주 거리 평균(미완주 제외, 관측 없는 시드 제외 시 분모 병기).',
        '경제 합격선 없음. 정식 시험 19번은 별도 회귀에서 확인하며 여기서는 시간을 측정하지 않는다.', '',
        f"DLL SHA-256 `{meta['dll']}`", '',
        '입력 SHA-256 ' + ' → '.join('`' + meta['files'][s + '.input.json'] + '`' for s in SIDES)]
    last = None
    for label, record in before.items():
        if list(record) != last:
            last = list(record)
            lines.extend(['', '|조건|' + '|'.join(last) + '|', '|---|' + '---|' * len(last)])
        lines.append('|' + label + '|' + '|'.join(f'{v} → {after[label][k]}' for k, v in record.items()) + '|')
    return ('\n'.join(lines) + '\n').encode()


def run(args):
    out, dll = args.out, args.dll
    seeds = SEEDS[:1] if args.sample else SEEDS
    sources = [path.read_bytes() for path in (args.before, args.after)]
    require(sources[0] != sources[1], 'same inputs')
    require(road.parse(sources[0])['cities'] == road.parse(sources[1])['cities'], 'city data changed')
    meta = {'dll': road.digest(dll), 'seeds': seeds, 'files': {}}
    out.mkdir(parents=True, exist_ok=False)
    for side, source in zip(SIDES, sources, strict=True):
        inp = out / f'{side}.input.json'
        road.write_new(inp, source)
        meta['files'][inp.name] = hashlib.sha256(source).hexdigest()
        for seed in seeds:
            dest = out / f'{side}.{seed}.json'
            print(side, seed, flush=True)
            require(road.digest(dll) == meta['dll'], 'changed build')
            subprocess.run([args.dotnet, dll, 'seed', inp, dest, str(seed), '--under-lock'], check=True, timeout=600)
            check(source, exp2.load(dest), seed)
            meta['files'][dest.name] = road.digest(dest)

    require(road.digest(dll) == meta['dll'], 'changed build')
    road.write_new(out / 'manifest.json', json.dumps(meta, indent=2).encode())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(required=True, dest='action')
    measure = sub.add_parser('run')
    measure.add_argument('--under-lock', action='store_true', required=True)
    measure.add_argument('--dotnet', default='D:/tools/dotnet/dotnet.exe')
    measure.add_argument('--dll', type=Path, default=DLL)
    measure.add_argument('before', type=Path)
    measure.add_argument('after', type=Path)
    for p in (measure, sub.add_parser('verify')):
        p.add_argument('--sample', action='store_true', help='개발용: 2026만')
        p.add_argument('out', type=Path)
    args = parser.parse_args()
    if args.action == 'run':
        run(args)
    text = report(args.out, args.sample)
    table = args.out / 'HEALTH.md'
    if args.action == 'run':
        road.write_new(table, text)
    require(text == table.read_bytes(), 'table differs')
    print('PASS raw/table:', table)
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
