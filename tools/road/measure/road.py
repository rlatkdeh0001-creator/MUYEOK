"""R1 paired measurements. Run the measurement command inside bench_lock only."""
import argparse
from decimal import Decimal
import hashlib
import json
import math
from pathlib import Path
import re
import subprocess
import sys

HERE = Path(__file__).resolve().parent
DLL = HERE / 'bin/Debug/net10.0/RoadMeasure.dll'
WEST = ('tiel', 'westheim', 'torburg', 'lamarche')
SPEED = {'offroad': .5, 'dirt': 1, 'gravel': 1.25, 'paved': 1.5, 'imperial': 2}
VARIANTS = ('start', 'imperial')
CITIES = {'K': 'kornfeld', 'T': 'tiel', 'S': 'salzbrueck', 'E': 'eisenburg', 'Ta': 'tamast'}
TIERS = {'none': '길 없음', 'dirt': '흙길', 'gravel': '자갈길', 'paved': '포장도로', 'imperial': '제국길'}
sys.path.insert(0, str(HERE.parents[1] / 'exp2/measure'))
import verify as exp2
sys.path.pop(0)
FIXED = {k: [CITIES[x] for x in k.split('-')] for k in exp2.ROUTES}


def require(ok, why):
    if not ok:
        raise ValueError(why)


def parse(raw):
    return json.loads(raw, parse_float=Decimal)


def pair(a, b):
    require(a != b, 'self link')
    return tuple(sorted((a, b)))


def promote(raw):
    obj = parse(raw)
    t = obj['travel']
    require(t['base_km_per_day'] == 25 and all(t[k]['speed_mult'] == v for k, v in SPEED.items()), 'R1 speed')
    west = {pair(a, b) for a, b in zip(WEST, WEST[1:])}
    roads = {pair(a, b) for a, b, km in obj['routes_km'] if km > 0}
    require(len(obj['routes_km']) == len(roads) == 36 and west <= roads, 'road survey')
    links = t['links']
    covered = {pair(r['a'], r['b']) for r in links}
    require(len(covered) == len(links) == 67 and roads <= covered, 'missing/duplicate link')
    for r in links:
        p = pair(r['a'], r['b'])
        expected = 'gravel' if p in west else 'dirt' if p in roads else 'none'
        require(r['tier'] == expected, f'wrong start tier {p}')
        if p in roads:
            r['tier'] = 'imperial'
    # Preserve every other byte (including decimal spellings), check against the structured edit.
    upgraded, count = re.subn(rb'("tier"\s*:\s*)"(?:dirt|gravel)"', rb'\1"imperial"', raw)
    require(count == len(roads) and parse(upgraded) == obj, 'non-tier edit')
    return upgraded


def contacts(row):
    caught = row['encounters']
    require(caught == sum(row[k] for k in ('won', 'lost', 'fled', 'potion')), 'encounter outcomes')
    return caught + row['avoided'], row['avoided'], caught


def audit_west(west, row, tier, config):
    require(west['seed'] == 2529 and west['horizon'] == 720 and west['power'] == 20 and
            west['policy'] == config['trade_policy']['start']['monster'], 'western policy')
    require(all(west[k] == row[k] for k in ('days', 'laps', 'cash', 'bankrupt')), 'western replay')
    require(set(west['tierDays']) == {tier} and abs(west['tierDays'][tier] - row['days']) < 1e-8, 'western exposure')
    events = west['events']
    rules = config['encounters']
    monsters = {m['ko']: m for m in rules['tiers'].values()}
    last = 0
    for e in events:
        require(last < e['day'] <= row['days'] and e['tier'] == tier and {e['from'], e['to']} == set(WEST[:2]),
                'western leg or tick')
        last = e['day']
        m = monsters[e['monster']]
        avoids = m['avoids'] and west['power'] >= m['power'] * rules['avoid_ratio']
        require(e['avoided'] == avoids == (e['outcome'] == 'monster_avoided'), 'avoidance rule')
    avoided = sum(e['avoided'] for e in events)
    require(contacts(row) == (len(events), avoided, len(events) - avoided), 'western encounters')
    for key, name in [('won', 'fight_won'), ('lost', 'fight_lost'), ('fled', 'fled'), ('potion', 'potion_used')]:
        require(row[key] == sum(e['outcome'] == name for e in events), f'western {name}')


def check_timer(timer, code):
    expected = dict(city='kornfeld', seed=7, days=21600, level='normal', rivals=1, playerCash=1000000,
                    rivalCash=500, noise=False, events=False, growth=False, monsters=True,
                    schedule=False, offlineBatch=False, cargoMerge=False)
    require(timer['conditions'] == expected and timer['worldCities'] == 28 and timer['build'] == 'Debug', '#19 fixture')
    require(timer['elapsedDays'] == expected['days'] and timer['seconds'] > 0, '#19 incomplete')
    require((code == 0) == timer['pass'] == (timer['seconds'] < 20) and code in (0, 1), '#19 status')


def check_rows(raw, data):
    cfg = parse(raw)
    require(hashlib.sha256(raw).hexdigest() == data['dataSha256'], 'input hash')
    names = {k: c['ko'] for k, c in cfg['cities'].items() if isinstance(c, dict) and 'prod' in c}
    require(data['cityNames'] == names and len(names) == 28, 'city manifest')
    require(data['roads'] == [{'from': a, 'to': b} for a, b, km in cfg['routes_km']], 'survey manifest')
    auto, rivals = exp2.keyed(data)
    exp2.validate_rows(data, auto, rivals)
    trips = exp2.survey(data)
    links = cfg['travel']['links']
    tiers = {pair(r['a'], r['b']): r['tier'] for r in links}
    distances = {pair(u, v): float(km) for u, v, km in cfg['routes_km']}
    points = cfg['map']['cities']
    for u, v in tiers.keys() - distances.keys():
        distances[u, v] = math.dist(points[u], points[v]) * float(cfg['travel']['offroad']['distance_mult'])
    expected = {(True, r['a'], r['b']) for r in links}
    for stops in FIXED.values():
        expected.update((False, a, b) for a, b in zip(stops, stops[1:] + stops[:1]))
    drives = exp2.index(data['drives'], 'direct', 'from', 'to')
    require(drives.keys() == expected, 'missing drives')
    for (direct, a, b), r in drives.items():
        path = r['path']
        require(path[0] == a and path[-1] == b and r['days'] > 0 and r['km'] > 0, 'drive endpoints')
        legs = [pair(u, v) for u, v in zip(path, path[1:])]
        require(r['tiers'] == [tiers[p] for p in legs], 'drive tier')
        require(exp2.close(r['km'], sum(distances[p] for p in legs)), 'drive km')
        # Starting party: no wagons, camels, size penalty, manual bonus, hunger or events.
        days = sum(distances[p] / (25 * SPEED.get(tiers[p], SPEED['offroad'])) for p in legs)
        require(exp2.close(r['days'], days), 'drive days')
        if direct:
            speed = SPEED.get(r['tiers'][0], SPEED['offroad'])
            require(len(path) == 2 and exp2.close(float(r['days']) * 25 * speed, r['km']), 'direct speed')
    for r in [*auto.values(), *trips.values()]:
        contacts(r)
        stops = r['stops']
        require(stops == FIXED.get(r['route'], r['route'].split('>')), 'wrong stops')
        for i, leg in enumerate(r['legs']):
            require((leg['from'], leg['to']) == (stops[i], stops[(i+1) % len(stops)]), 'stop order')
            require(exp2.close((leg['meanDays'] or 0) * leg['trips'], leg['elapsedDays']), 'leg mean')
    west = trips['tiel>westheim', 'auto', 'events', 2529, 720]
    audit_west(data['west'], west, tiers[pair(*WEST[:2])], cfg)
    return dict(auto=auto, rivals=rivals, trips=trips, drives=drives, west=data['west'], names=names,
                sha=data['dataSha256'])


def render(rows, timers):
    before, after = rows
    names = before['names']
    require(names == after['names'], 'name mismatch')
    lines = ['# R1 · 시작 → 승급', '', '서쪽 대로 자갈길 3·흙길 33 → 제국길 36. 양쪽 모두 길 없음 31 유지. '
             '각 칸은 시작 → 승급 순서, —는 미관측, *는 파산. 360·720일은 시작부터 누적한 별도 시점이다.', '',
             f"입력 SHA-256: `{before['sha']}` → `{after['sha']}`"]
    add = lines.append
    def header(text):
        lines.extend(['', '|' + text + '|', '|' + '---|' * (text.count('|') + 1)])
    def line(*items):
        add('|' + '|'.join(str(i) for i in items) + '|')
    def both(a, b, field, spec=''):
        return exp2.pair(a[field], b[field], spec)
    def label(a, b):
        return names[a] + ' → ' + names[b]

    add('\n## 마물 · 자동 이동만 한 서쪽 고위험 구간')
    add('\n티엘↔베스트하임 자동 교역 720일 표본을 독립 재생했다. 매 틱·경유지 직전 실제 구간을 대조하고 '
        '정지 포함 전 경과가 단일 등급임을 확인했다. 아래 값은 왕복 표의 일부이며 더하지 않는다.')
    add('\n전체 = `encounter`(잡힘) + `monster_avoided`(전력 차로 마물이 먼저 피함). '
        '잡힘은 선택이 발생한 횟수로, 승·패·도주·포션의 합이다. 도주는 잡힌 뒤의 처리이지 자동 회피가 아니다. '
        '`Simulation.DayTick → RollEncounter`는 이동 중 일별 위험도·사건 배율로 추첨하며, 속도 대조나 추격 판정은 없다. '
        '직전 속도는 일 경계로 들어갈 때의 값이며, 정지 종료일에도 판정될 수 있다.')
    header('실제 등급|경과일|완주|전체|자동 회피|잡힘|승/패/도주/포션|해당 등급 기본 배율로 틱에 진입한 잡힘')
    for x in rows:
        w = x['west']
        tier, = w['tierDays']
        r = x['trips']['tiel>westheim', 'auto', 'events', 2529, 720]
        fast = sum(not e['avoided'] and e['rateBeforeTick'] == SPEED[tier] for e in w['events'])
        line(TIERS[tier], str(r['days']) + ('*' if r['bankrupt'] else ''), r['laps'], *contacts(r),
             '/'.join(str(r[k]) for k in ('won', 'lost', 'fled', 'potion')), fast)
    caught = sum(not e['avoided'] for e in after['west']['events'])
    add('\n' + ('제국길만 다녀도 이 표본에서 잡혔다.' if caught else '이 표본에서 잡힘은 없었으나 속도로 따돌렸다는 뜻은 아니다.'))

    add('\n### 고정 노선 마물 합계 · 실도로 왕복과 서쪽 재생 제외')
    header('시점|모드|노선 수|실제 경과일 합|전체|자동 회피|잡힘')
    for d in exp2.DAYS:
        for mode, title in exp2.MODES.items():
            def totals(x):
                group = [x['auto'][route, mode, 'events', 2529, d] for route in FIXED]
                return [sum(r['days'] for r in group), *map(sum, zip(*(contacts(r) for r in group)))]
            line(d, title, len(FIXED), *(exp2.pair(a, b) for a, b in zip(totals(before), totals(after), strict=True)))
    add('\n## 자동 노선 · 실주행과 현금 일당')
    add('\n시드 2529, 전력 20·72칸·현금 10,000, 마물·사건 켬, 라이벌 없음, 직접 몰기 없음. '
        '일당 = (기말 현금 − 출발 전 현금) ÷ 실제 경과일. 미판매 짐 평가액은 제외, 진행 중 바퀴 매입은 포함. '
        '평균 일수 = 마지막 복귀까지 경과일 ÷ 완주 수. 파산하면 그날로 멈춘다. 마물은 전체/자동 회피/잡힘 순.')
    add('\n' + ', '.join(k + ' ' + names[v] for k, v in CITIES.items()))
    for group, title in [('auto', '고정 7노선'), ('trips', '실도로 36쌍 양 끝을 정차지로 둔 자동 왕복 (경로 탐색 허용)')]:
        add('\n### ' + title)
        header('시점|노선|모드|경과일|완주|평균 일수|현금 일당|마물 전체/자동 회피/잡힘')
        for key in sorted(before[group], key=lambda k: (k[-1], k[0], k[1])):
            route, mode, _, _, horizon = key
            a, b = [x[group][key] for x in rows]
            line(horizon, route if group == 'auto' else ' ↔ '.join(names[c] for c in a['stops']), exp2.MODES[mode],
                 exp2.pair(*(str(r['days']) + ('*' if r['bankrupt'] else '') for r in (a, b))), both(a, b, 'laps'),
                 both(a, b, 'meanLapDays', '.3f'), both(a, b, 'cashPerDay', ',.2f'),
                 exp2.pair(*('/'.join(map(str, contacts(r))) for r in (a, b))))
    add('\n### 고정 노선 정류장 간 실주행 · 도착한 구간만')
    header('시점|노선|모드|방향|도착 수|평균 일수')
    for key in sorted(before['auto']):
        route, mode, _, _, horizon = key
        for a, b in zip(*(x['auto'][key]['legs'] for x in rows), strict=True):
            line(horizon, route, exp2.MODES[mode], label(a['from'], a['to']), both(a, b, 'trips'), both(a, b, 'meanDays', '.3f'))

    add('\n## 라이벌 · 자산 내림차순, 동률 공동 순위')
    add('\n시드 2026, 코른펠트 대기. 관측자 100만, 라이벌 시작금 500. 자산 = 현금 + 말·마차 가격 + 짐 원가. '
        'live는 기본 설정, 시험 20 조건은 잡음·사건·인구 성장 끔, 마물 유지. 난이도별 독립 세계다.')
    header('조건|시점|시작 순서 (자산)|승급 순서 (자산)')
    for scenario, title in exp2.SCENARIOS.items():
        for day in exp2.DAYS:
            def ranks(x):
                group = [x['rivals'][scenario, level, 2026, day] for level in exp2.LEVELS]
                return ' · '.join(f"{r['rank']}위 {exp2.LEVELS[r['level']]} {r['worth']:,.2f}" + ('*' if r['bankrupt'] else '')
                                  for r in sorted(group, key=lambda r: r['rank']))
            line(title, day, ranks(before), ranks(after))

    add('\n## 독립 19번 · 공식 01~44의 PASS가 아님')
    add('\n28곳 Debug, 각 입력 새 프로세스. 코른펠트, 보통 1곳, 시드 2026으로 720일 예열 후 새 세계에서 '
        '시드 7로 CatchUp(21,600일)만 측정. 사건·잡음·성장·배치·짐 병합 끔, 마물 유지. 20초 미만 기준, 단일 표본.')
    header('입력|경과일|초|20초 미만|말')
    for title, t in zip(('시작', '승급'), timers, strict=True):
        line(title, t['elapsedDays'], t['seconds'], 'PASS' if t['pass'] else 'FAIL', t['horses'])

    add('\n## 통제 편도 실주행 · 기본 일행')
    add('\n시드 2529, 직접 몰기·라이벌·사건·마물·식량 소비 끔. 경유지마다 실제 시계를 전진해 도착 시각을 읽었다. '
        '정류장 간은 시간 최단 경로, 이웃 67쌍은 우회 없이 해당 구간만 주행한다.')
    header('구분|방향|경유지|실제 등급|km|일수')
    for key in sorted(before['drives']):
        direct, u, v = key
        a, b = [x['drives'][key] for x in rows]
        line('이웃 직통' if direct else '시간 최단', label(u, v),
             exp2.pair(*('·'.join(names[c] for c in r['path'][1:-1]) or '직통' for r in (a, b))),
             exp2.pair(*('·'.join(TIERS[t] for t in r['tiers']) for r in (a, b))), both(a, b, 'km', '.3f'), both(a, b, 'days', '.4f'))
    return '\n'.join(lines) + '\n'


def write_new(path, data):
    with path.open('xb') as fp:
        fp.write(data)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def report(out):
    raw = [(out / f'{v}.input.json').read_bytes() for v in VARIANTS]
    require(promote(raw[0]) == raw[1], 'input drift outside the 36 surveyed roads')
    meta = parse((out / 'manifest.json').read_bytes())
    rows, timers = [], []
    for v, cfg in zip(VARIANTS, raw, strict=True):
        for suffix in ('input.json', 'json', '19.json'):
            name = f'{v}.{suffix}'
            require(digest(out / name) == meta['files'][name], f'digest mismatch: {name}')
        rows.append(check_rows(cfg, parse((out / f'{v}.json').read_bytes())))
        timer = parse((out / f'{v}.19.json').read_bytes())
        check_timer(timer, meta['exit19'][v])
        timers.append(timer)
    table = render(rows, timers) + f"\n동일 Debug DLL SHA-256: `{meta['dll']}`\n"
    return table, max(meta['exit19'].values())


def run_pair(dotnet, src, out):
    original = src.read_bytes()
    upgraded = promote(original)
    binary = digest(DLL)
    out.mkdir(parents=True, exist_ok=False)
    meta = {'files': {}, 'exit19': {}, 'dll': binary}
    for v, raw in zip(VARIANTS, (original, upgraded), strict=True):
        inp, dest = out / f'{v}.input.json', out / f'{v}.json'
        write_new(inp, raw)
        meta['files'][inp.name] = hashlib.sha256(raw).hexdigest()
        require(digest(DLL) == binary, 'build changed')
        subprocess.run([dotnet, DLL, 'measure', inp, dest, '--under-lock'], check=True, timeout=1200)
        meta['files'][dest.name] = digest(dest)
        check_rows(raw, parse(dest.read_bytes()))
    # One independent Debug process per input. Retain a valid threshold failure and run the other arm too.
    for v in VARIANTS:
        inp, dest = out / f'{v}.input.json', out / f'{v}.19.json'
        require(digest(DLL) == binary and digest(inp) == meta['files'][inp.name], 'build/input changed')
        proc = subprocess.run([dotnet, DLL, 'time19', inp, '--under-lock'], stdout=subprocess.PIPE, timeout=300)
        write_new(dest, proc.stdout)
        meta['exit19'][v] = proc.returncode
        meta['files'][dest.name] = digest(dest)
        check_timer(parse(proc.stdout), proc.returncode)
    require(digest(DLL) == binary and src.read_bytes() == original, 'build/source changed')
    write_new(out / 'manifest.json', json.dumps(meta, indent=2).encode())
    table, code = report(out)
    write_new(out / 'R1.md', table.encode())
    require((out / 'R1.md').read_bytes() == table.encode(), 'report write mismatch')
    return code


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(required=True, dest='command')
    run = sub.add_parser('run', help='run with bench_lock; requires prebuilt Debug probe')
    run.add_argument('--under-lock', action='store_true', required=True)
    run.add_argument('--dotnet', default='D:/tools/dotnet/dotnet.exe')
    run.add_argument('source', type=Path)
    run.add_argument('out', type=Path)
    sub.add_parser('verify', help='regenerate in memory and compare; never times').add_argument('out', type=Path)
    args = parser.parse_args()
    if args.command == 'verify':
        text, code = report(args.out)
        require((args.out / 'R1.md').read_bytes() == text.encode(), 'table differs from raw records')
        print('PASS raw records and R1.md match; independent #19:', 'FAIL' if code else 'PASS')
        return 0
    code = run_pair(args.dotnet, args.source, args.out)
    print('R1:', args.out / 'R1.md', 'independent #19:', 'FAIL' if code else 'PASS')
    return code


if __name__ == '__main__':
    raise SystemExit(main())
