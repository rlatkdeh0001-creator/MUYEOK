"""W2 관찰 원자료 검산과 Markdown 표 생성. 계측이나 게임 실행은 하지 않는다."""
import argparse
import gzip
import io
import json
import re
from collections import Counter
from copy import deepcopy
from decimal import Decimal, localcontext
from fractions import Fraction
from functools import cmp_to_key, lru_cache
from hashlib import sha256
from itertools import combinations, pairwise
from math import dist, gcd, isclose, isfinite, log10, prod
from pathlib import Path

SEEDS = [2026, 2529, 7, 42, 12345]
STOPS = [720, 3600, 10800]


def require(ok, message):
    if not ok:
        raise ValueError(message)


def natural(n):
    return type(n) is int and n >= 0


def money(n):
    if type(n) is int:
        return abs(n) < 2**96
    if type(n) is not Decimal or not n.is_finite():
        return False
    if n.is_zero():
        return True
    # 반올림 없이 .NET decimal의 96비트 계수와 소수 자릿수(0~28)에 들어가야 한다.
    _, digits, exponent = n.as_tuple()
    digits = list(digits)
    while exponent < 0 and digits[-1] == 0:
        digits.pop()
        exponent += 1
    return exponent >= -28 and Decimal((0, digits, max(0, exponent))) < 2**96


def add_money(a, b):
    # RivalCompany.Worth의 덧셈 순서와 .NET decimal(96비트, 짝수 반올림) 유지.
    with localcontext() as ctx:
        ctx.prec = 64
        total = Decimal(a) + b
        for scale in range(min(28, -total.as_tuple().exponent), -1, -1):
            rounded = round(total, scale)
            if abs(rounded).scaleb(scale) < 2**96:
                return rounded
    raise ValueError('금액 범위')


def positive_rule(section, key):
    value = section.get(key) if isinstance(section, dict) else None
    require(natural(value) and value > 0, f'{key} 설정')
    return value


def check_finance(row, counters, failed, limit, reset, where):
    daily = row.get('finance')
    require(isinstance(daily, dict) and daily.keys() == counters.keys(), f'{where} 재무 상단')
    for cid, f in daily.items():
        require(isinstance(f, dict) and type(f.get('interest')) is bool and natural(f.get('negativeDays'))
                and natural(f.get('positiveStreak')), f'{where} {cid} 재무 기록')
        debt, streak = counters[cid]
        # ApplyFinance는 당일 거래보다 먼저다. 결산 잔액이 아닌 이자 발생 여부를 쓴다.
        if f['interest']:
            require(row['day'] and cid not in failed, f'{where} {cid} 이자')
            debt, streak = debt + 1, 0
            if debt == limit:
                failed[cid] = row['day']
        elif debt and cid not in failed:
            streak += 1
            if streak == reset:
                debt = streak = 0
        require((f['negativeDays'], f['positiveStreak']) == (debt, streak)
                and f.get('bankrupt') is (cid in failed), f'{where} {cid} 적자·회복·파산')
        counters[cid] = debt, streak


def snapshot(s, companies, data, previous, day, where, failed):
    tr, player = data['transport'], data['player']
    require(isinstance(s, dict) and s.get('city') == 'kornfeld' and money(s.get('cash'))
            and (day or s['cash'] == 1000000) and isinstance(s.get('rivals'), dict)
            and s['rivals'].keys() == companies.keys(), f'{where} 관찰자·상단')
    for cid, r in s['rivals'].items():
        herd, cash, wagons, cargo = r['herd'], r.get('cash'), r['wagons'], r.get('cargo')
        require(natural(wagons) and all(natural(n) and n for n in herd.values())
                and money(cash) and money(cargo) and money(r.get('worth')) and cargo >= 0, f'{where} {cid} 자산')
        animals = sum((tr['breeds'][k]['price'] or 0) * n for k, n in herd.items())
        worth = add_money(add_money(add_money(cash, animals), wagons * tr['wagon']['price']), cargo)
        require(worth == r['worth'], f'{where} {cid} worth')
        require(natural(r['day']) and r['day'] == failed.get(cid, day) and r['bankrupt'] is (cid in failed)
                and (not r['bankrupt'] or cash < 0), f'{where} {cid} 파산일')
        if not day:
            party = player['start_party']
            require(r['city'] == companies[cid] and cash == player['starting_cash'] and not cargo
                    and wagons == party['wagons'] and herd == Counter(party['horses']), f'{where} 시작 조건')
        else:
            old = previous[cid]
            require(r == old if old['bankrupt'] else r['day'] > old['day'], f'{where} 파산 후 변동')
    return s['rivals']


def check_roads(row, pending, connected, threshold, movers, where):
    day = row['day']
    require(isinstance(row.get('passages'), list) and isinstance(row.get('openings'), list), f'{where} 국경 기록')
    today, crossings = {}, 0
    for field in ('passages', 'openings'):
        for item in row[field]:
            require(isinstance(item, dict), f'{where} 국경 링크')
            link = item.get('a'), item.get('b')
            require(link in pending, f'{where} {link} 미건설 링크 중복·불일치')
            pair, before = pending.pop(link)
            if field == 'passages':
                count = item.get('count')
                require(natural(count) and before <= count < threshold, f'{where} {link} 통행 수')
                today[link] = pair, count
            else:
                # Upgraded 전에 카운터가 지워진다. 전날 값에서 개통까지 필요한 통행을 합산한다.
                require(day and item.get('tier') == 'dirt' and natural(item.get('day'))
                        and day - 1 <= item['day'] <= day, f'{where} {link} 개통')
                count = threshold
                connected.add(pair)
            crossings += count - before
    # 이 지도에서 미건설 한 구간은 하루 이동 거리보다 길다. 관찰자는 정지 상태다.
    require(not pending and crossings <= (movers if day else 0), f'{where} 국경 통행 누락·초과')
    live = set(map(tuple, row['borders']))
    require(len(live) == len(row['borders']) and live == connected, f'{where} 인접쌍')
    return today


def collect(rows, data, seed, stops):
    owners = {city: c['realm'] for city, c in data['cities'].items()}
    realms = sorted(set(owners.values()))
    companies = {c['id']: c['start_city'] for c in data['rivals']['companies']}
    limit = positive_rule(data.get('finance'), 'bankruptcy_negative_days')
    reset = positive_rule(data.get('finance'), 'reset_positive_days')
    counters, failed = dict.fromkeys(companies, (0, 0)), {}
    war = data['war_cycle']
    opening = positive_rule(data['travel'].get('progression'), 'open_passages')
    live, pending, rivals = set(), {}, {}
    for link in data['travel']['links']:
        pair = tuple(sorted((owners[link['a']], owners[link['b']])))
        if pair[0] != pair[1]:
            if link['tier'] == 'none':
                pending[link['a'], link['b']] = pair, 0
            else:
                live.add(pair)
    tension, battle, post = (war[k + '_days'] for k in ('tension', 'war', 'postwar'))
    expected, starts, entries = {}, {}, {}
    borders, sold, credited, results = {}, Counter(), Counter(), []
    food = dict.fromkeys(realms, 0)
    rumors, visible = {r: [] for r in realms}, dict.fromkeys(realms, False)

    def observe(realm, sample):
        flag = sample['rumor']
        require(natural(sample['food']) and sample['food'] == food[realm], f'{where} {realm} 게이지')
        require(type(flag) is bool and (war['auto'] or not flag), f'{where} 소문')
        if flag and not visible[realm]:
            rumors[realm].append(day)
        visible[realm] = flag

    for day in range(stops[-1] + 1):
        where = f'seed={seed} D{day}'
        row = next(rows, None)
        require(row is not None and all(natural(row[k]) for k in ('seed', 'day', 'marketDay'))
                and row['seed'] == seed and row['day'] == row['marketDay'] == day,
                f'{where} 누락·중복·날짜 불일치')
        pending = check_roads(row, pending, live, opening, len(companies) - len(failed), where)
        check_finance(row, counters, failed, limit, reset, where)
        states = row['states']
        require(set(states) == set(realms), f'{where} 나라')
        for pair in live - borders.keys():
            borders[pair], starts[pair], entries[pair] = day, [], []
        busy, tomorrow = set(), {}
        for w in row['wars']:
            pair, phase, left = (w['a'], w['b']), w['phase'], w['left']
            require(day and war['auto'] and pair in live and not busy.intersection(pair)
                    and natural(left) and (phase, left) == expected.pop(pair, ('Tension', tension)),
                    f'{where} {pair} 단계·기간·중복')
            busy.update(pair)
            if phase == 'Tension' and left == tension:
                starts[pair].append(day)
            if phase == 'War' and left == battle:
                entries[pair].append(day)
            if phase == 'Postwar' and left == post:
                food[pair[0]] = food[pair[1]] = 0
            if left > 1:
                tomorrow[pair] = phase, left - 1
            elif phase != 'Postwar':
                tomorrow[pair] = ('War', battle) if phase == 'Tension' else ('Postwar', post)
        require(not expected, f'{where} 단계 누락')
        expected = tomorrow
        for seq, sale in enumerate(row['sales'], 1):
            realm, actor, units = owners[sale['city']], sale['company'], sale['units']
            require(day and natural(sale['seq']) and sale['seq'] == seq and actor in companies
                    and natural(units) and units and sale['credited'] is (war['auto'] and realm not in busy),
                    f'{where} 판매')
            sold[realm, actor] += units
            if sale['credited']:
                credited[realm, actor] += units
                food[realm] += units
            observe(realm, sale)
        for realm, state in states.items():
            require(state['threshold'] > 0 and isclose(state['threshold'], state['need'] * war['gauge_threshold_days'],
                    rel_tol=1e-12), f'{where} {realm} 문턱')
            observe(realm, state)
        if not day or day in stops:
            rivals = snapshot(row['snapshot'], companies, data, rivals, day, where, failed)
        else:
            require(row['snapshot'] is None, f'{where} 추가 스냅샷')
        if day in stops:
            results.append(deepcopy(dict(seed=seed, day=day, states=states, borders=borders, rumors=rumors,
                                         starts=starts, entries=entries,
                                         sold=sold, credited=credited, rivals=rivals)))
    return results


def unique(items):
    obj = dict(items)
    require(len(obj) == len(items), '중복 JSON 키')
    return obj


def parse(text):
    return json.loads(text, parse_float=Decimal, object_pairs_hook=unique,
                      parse_constant=lambda n: require(False, f'잘못된 숫자: {n}'))


@lru_cache(maxsize=2048)
def log_bounds(base, digits):
    # Decimal.log10 is correctly rounded. Enclose both terms before subtracting.
    with localcontext() as ctx:
        ctx.prec = digits
        n = Decimal(base.numerator).log10()
        if base.denominator == 1:  # log(1) is exactly zero.
            return Fraction(n.next_minus()), Fraction(n.next_plus())
        d = Decimal(base.denominator).log10()
        return (Fraction(n.next_minus()) - Fraction(d.next_plus()),
                Fraction(n.next_plus()) - Fraction(d.next_minus()))


def compare_logs(x, a, y, b):
    """Sign of a log(x) - b log(y), with x,y > 1 and nonnegative rational weights."""
    if x == y or not a or not b:
        return (a > b) - (a < b)
    p, q = a.numerator * b.denominator, b.numerator * a.denominator
    digits = 32
    while True:
        xl, xh = log_bounds(x, digits)
        yl, yh = log_bounds(y, digits)
        if xl*p > yh*q:
            return 1
        if xh*p < yl*q:
            return -1
        # If x^p == y^q with coprime p,q, the reduced numerators are qth and
        # pth powers. Only form powers when both exponents are bounded by input size.
        g = gcd(p, q)
        p, q = p // g, q // g
        if p < y.numerator.bit_length() and q < x.numerator.bit_length():
            left, right = x**p, y**q
            return (left > right) - (left < right)
        digits *= 2


def food_goals(data, days):
    """Return goals as (base, scale): scale * log10(base), not per-city rounded needs."""
    cities = data['cities']
    if 'population' not in data:
        # Pure arithmetic fixtures have no map populations or economic model.
        require(not any('pop' in c for c in cities.values()) and 'goods' not in data, '인구 설정 누락')
        return lambda row, where: {k: (10, Fraction(v['need']) * days) for k, v in row['states'].items()}
    model = data['population']
    group, = data['food_rule']['classes']
    opens = min(model['need_by_category'][str(g['category'])]['pop']
                for g in data['goods'].values() if g['class'] == group)
    rate = Fraction(model['need_per_group']['per_decade'])
    require(natural(opens) and opens and rate > 0, '식료품 수요식')
    groups = {r: [k for k, c in cities.items() if c['realm'] == r] for r in {c['realm'] for c in cities.values()}}

    @lru_cache(maxsize=2048)
    def product(populations):
        return prod(Fraction(10 * n, opens) for n in populations if n >= opens)

    def goals(row, where):
        people = row.get('people')
        require(isinstance(people, dict) and people.keys() == cities.keys()
                and all(natural(n) and n and (row['day'] or n == cities[c]['pop']) for c, n in people.items()),
                f'{where} 도시 인구')
        result = {}
        for realm, ids in groups.items():
            x = product(tuple(people[c] for c in ids))
            need = float(rate) * (log10(x.numerator) - log10(x.denominator))
            require(x > 1 and isclose(need, row['states'][realm]['need'], rel_tol=1e-12), f'{where} {realm} 수요')
            result[realm] = x, rate * days
        return result
    return goals


def audit_days(rows, data):
    """Recompute the live idle-world decision before rival sales, then each hint after sales."""
    rules = data['war_cycle']
    ratio = Fraction(str(rules['rumor_fill_ratio']))
    t = rules['gauge_threshold_days']
    require(type(t) in (int, Decimal) and 0 < t and isfinite(t)
            and Decimal(format(float(t), '.15g')) == t, 'T 유효숫자')
    goals_for = food_goals(data, Fraction(t))
    previous, last_sale, market_borders = {}, {}, set()
    owners = {city: c['realm'] for city, c in data['cities'].items()}
    for row in rows:
        day, states = row['day'], row['states']
        where = f"seed={row['seed']} D{day}"
        if day == 0:
            previous, last_sale = {}, {}
            market_borders = set(map(tuple, row['borders']))
        # Public double values are diagnostic only. Use integer populations for decisions.
        require(all(type(s[k]) in (int, Decimal) and isfinite(s[k]) and s[k] > 0
                    for s in states.values() for k in ('need', 'threshold')), f'{where} 문턱 범위')
        goals = goals_for(row, where)
        busy, starts = set(), set()
        for w in row['wars']:
            pair = (w['a'], w['b'])
            if w['phase'] == 'Tension' and w['left'] == rules['tension_days']:
                starts.add(pair)
            else:
                busy.update(pair)
        # The market rebuilds demand and advances old wars before today's single matching pass.
        def reached(realm, units, fraction=1):
            base, scale = goals[realm]
            return compare_logs(10, units, base, scale * fraction) >= 0

        def descending(a, b):
            x, sx = goals[a]
            y, sy = goals[b]
            return compare_logs(x, previous[b] * sx, y, previous[a] * sy)

        rank = cmp_to_key(descending)
        ready = {k: rank(k) for k in goals if rules['auto'] and reached(k, previous.get(k, 0))}
        # D-1 도중 개통은 D 판정 전에 반영되지만, 정각 도착(D)은 DayTick의 시장 판정 뒤다.
        require(isinstance(row.get('openings'), list), f'{where} 개통 기록')
        for road in row['openings']:
            require(isinstance(road, dict) and road.get('a') in owners and road.get('b') in owners, f'{where} 개통 링크')
            if road.get('day') == day - 1:
                market_borders.add(tuple(sorted((owners[road['a']], owners[road['b']]))))
        candidates = sorted((max(ready[a], ready[b]), a, b) for a, b in market_borders if a in ready and b in ready)
        market_borders = set(map(tuple, row['borders']))
        chosen = set()
        for _, a, b in candidates:
            if a not in busy and b not in busy:
                chosen.add((a, b))
                busy.update((a, b))
        require(starts == chosen, f'{where} 전운 쌍 또는 시작일')

        def hint(realm, sample):
            visible = rules['auto'] and realm not in busy and reached(realm, sample['food'], ratio)
            require(sample['rumor'] is visible, f'{where} {realm} 소문 문턱')

        for sale in row['sales']:
            last_sale[sale['company']] = day
            hint(data['cities'][sale['city']]['realm'], sale)
        for k, state in states.items():
            hint(k, state)
        if row['snapshot']:
            for cid, rival in row['snapshot']['rivals'].items():
                require(not rival['bankrupt'] or last_sale.get(cid, -1) < rival['day'], f'{where} 파산 후 판매')
        previous = {k: state['food'] for k, state in states.items()}
        yield row


def replay(raw, data, seeds, stops):
    with gzip.GzipFile(fileobj=io.BytesIO(raw)) as stream:
        rows = audit_days(map(parse, stream), data)
        snaps = [s for seed in seeds for s in collect(rows, data, seed, stops)]
        require(not stream.readline(), '마지막 시드 뒤에 추가 원자료')
    return snaps


def tables(snaps, data, stops, hashes):
    w, names = data['war_cycle'], data['realms']
    lines = ['# W2 방치 관찰', '',
             f"- {len(data['cities'])}도시 · 코른펠트 정지(관찰자만 100만원) · 라이벌 보통, 시작 {data['player']['starting_cash']}원.",
             f"- auto={str(w['auto']).lower()} · T={w['gauge_threshold_days']}일 · 전운/전쟁/전후 "
             f"{w['tension_days']}/{w['war_days']}/{w['postwar_days']}일. 하루 수요와 문턱은 해당 일 끝의 값.",
             '- 판매는 외지 식료품 중 마을 적립분, 순적립은 그중 나라에 들어간 양(전쟁 종료 차감 전). 일평균은 누계 ÷ 경과일.',
             '- 소문은 판매 직후와 매일 종료 시 비노출→노출을 기록. 인접 시작 0은 초기 도로. 전쟁 횟수는 전쟁 진입만 센다.',
             '- 전운 간격은 같은 시드·쌍의 연속 시작일 차. 첫 대기·마지막 미완 구간은 제외하고 관측 간격만 평균(360일/년).',
             '- [일별 원자료](daily.jsonl.gz) · [입력·해시](manifest.json)']
    lines.extend(f'- {k}: `{v}`' for k, v in hashes.items())

    def table(header, rows):
        lines.extend(['', '| ' + header + ' |', '|---' * (header.count('|') + 1) + '|'])
        lines.extend('| ' + ' | '.join(map(str, row)) + ' |' for row in rows)

    def dates(days, blank='미발생'):
        return ', '.join(map(str, days)) or blank

    def label(pair):
        return '–'.join(names[r] for r in pair)

    for day in stops:
        lines.extend(['', f'## {day / 360:g}년 · {day}일 누적'])
        flows, gauges, pairs, finances, summary = [], [], [], [], []
        periods = {}
        for s in (snap for snap in snaps if snap['day'] == day):
            seed = s['seed']
            for realm, state in sorted(s['states'].items()):
                for cid in ['observer', *s['rivals']]:
                    sold, paid = s['sold'][realm, cid], s['credited'][realm, cid]
                    flows.append((seed, names[realm], '관찰자' if cid == 'observer' else cid,
                                  sold, f'{sold/day:.6f}', paid, f'{paid/day:.6f}'))
                starts = s['rumors'][realm]
                gauges.append((seed, names[realm], f"{state['need']:.3f}", f"{state['threshold']:.3f}",
                               state['food'], dates(starts[:1]), dates(starts[1:], '—')))
            for p, first in sorted(s['borders'].items()):
                starts, entries = s['starts'][p], s['entries'][p]
                gaps = [b-a for a, b in pairwise(starts)]
                periods.setdefault(p, []).extend(gaps)
                pairs.append((seed, label(p), first, dates(starts), len(starts), dates(entries), len(entries), dates(gaps, '—')))
            for cid, r in s['rivals'].items():
                total, camels = sum(r['herd'].values()), r['herd'].get('camel', 0)
                finances.append((seed, cid, format(Decimal(r['worth']), 'f'), format(Decimal(r['cash']), 'f'),
                                 f"D{r['day']}" if r['bankrupt'] else '아니오', total-camels, camels, total))
        for p, gaps in [*sorted(periods.items()), (None, sum(periods.values(), []))]:
            avg = sum(gaps) / len(gaps) if gaps else None
            summary.append((label(p) if p else '전체', len(gaps), f'{avg:.2f}' if gaps else '—',
                            f'{avg/360:.3f}' if gaps else '—', f'{min(gaps)}~{max(gaps)}' if gaps else '—'))
        table('시드 | 나라 | 상단 | 판매 | 판매/일 | 순적립 | 순적립/일', flows)
        table('시드 | 나라 | 하루 수요 | 문턱 | 게이지 | 70% 소문 최초일 | 재시작일', gauges)
        table('시드 | 쌍 | 인접 시작일 | 전운 시작일 | 전운 수 | 전쟁 진입일 | 전쟁 수 | 전운 간격(일)', pairs)
        table('쌍 | 간격 수 | 평균(일) | 평균(년) | 최단~최장(일)', summary)
        table('시드 | 라이벌 | worth(원) | 현금(원) | 파산일 | 말 | 낙타 | 동물 합', finances)
    return '\n'.join(lines) + '\n'


def report(balance, dll, raw, manifest, seeds=SEEDS, stops=STOPS):
    data, meta = parse(balance), parse(manifest)
    hashes = {k: meta.get(k) for k in ('balanceSha256', 'dllSha256', 'rawSha256')}
    require(isinstance(hashes['dllSha256'], str) and re.fullmatch('[0-9a-f]{64}', hashes['dllSha256']), 'dllSha256 형식')
    require(sha256(balance).hexdigest() == hashes['balanceSha256'] and sha256(raw).hexdigest() == hashes['rawSha256']
            and (dll is None or sha256(dll).hexdigest() == hashes['dllSha256']), 'SHA-256 불일치')
    pos, w = data['map']['cities'], data['war_cycle']
    require(len(pos) == 28 and pos.keys() == data['cities'].keys() and
            min(dist(a, b) for a, b in combinations(pos.values(), 2)) >= 150, '28도시·150km')
    ids = [c['id'] for c in data['rivals']['companies']]
    require(ids and len(set(ids)) == len(ids) and 'observer' not in ids and data['rivals']['difficulty'] == 'normal'
            and data['time']['game_days_per_month'] == 30, '상단·달력 설정')
    require(type(w['auto']) is bool and w['rumor_fill_ratio'] == Decimal('0.7') and w['gauge_threshold_days'] > 0
            and all(natural(w[k]) and w[k] for k in ('tension_days', 'war_days', 'postwar_days')), 'war_cycle')
    require(meta == dict(hashes, seeds=seeds, stops=stops, cityCount=len(pos), rivalDifficulty='normal', auto=w['auto'],
                         gaugeThresholdDays=w['gauge_threshold_days'], rumorFillRatio=w['rumor_fill_ratio'],
                         tensionDays=w['tension_days'], warDays=w['war_days'], postwarDays=w['postwar_days']),
            'manifest 설정 불일치')
    return tables(replay(raw, data, seeds, stops), data, stops, hashes)


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('case', type=Path, help='Measure가 생성한 실험 폴더')
    cli.add_argument('balance', type=Path, help='이 실험에서 읽은 JSON 원본')
    cli.add_argument('--dll', type=Path, help='실측 Measure.dll (표 최초 생성 시 필수)')
    cli.add_argument('--verify', action='store_true', help='기존 TABLES.md를 재계산 결과와 바이트 비교')
    args = cli.parse_args()
    if not args.dll and not args.verify:
        cli.error('표 생성 시 --dll 필수')
    path = args.case / 'TABLES.md'
    content = report(args.balance.read_bytes(), args.dll.read_bytes() if args.dll else None,
                     (args.case / 'daily.jsonl.gz').read_bytes(), (args.case / 'manifest.json').read_bytes()).encode('utf-8')
    if args.verify:
        require(path.read_bytes() == content, 'TABLES.md 불일치')
    else:
        with path.open('xb') as stream:
            stream.write(content)
    print(f"검산 완료: {path} · {len(SEEDS)}시드 × {STOPS}일 · DLL {'대조' if args.dll else '해시 기록만'}")


if __name__ == '__main__':
    main()
