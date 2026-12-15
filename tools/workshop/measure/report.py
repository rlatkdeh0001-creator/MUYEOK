"""Offline verification and before/after Markdown for WorkshopMeasure. Standard library only."""
import argparse
import hashlib
import json
import math
import re
from decimal import Decimal as D, getcontext
from pathlib import Path

getcontext().prec = 50
SEEDS = (2026, 2529, 7, 42, 12345)
DAYS = (360, 720)
MODES = {'idle': '관찰', 'route': '왕복'}
LINES = {'tiel/arquebus': '티엘 화승총', 'tiel/dyed_cloth': '티엘 염색 모직물',
         'tiel/craft': '티엘 공예(유리 투입)', 'waldheim/glass': '발트하임 유리(규사 투입)'}


def check(ok, why):
    if not ok:
        raise ValueError(why)


def load(raw):
    def unique(items):
        obj = {}
        for k, v in items:
            check(k not in obj, f'duplicate key: {k}')
            obj[k] = v
        return obj

    def invalid(s):
        raise ValueError(s)
    return json.loads(raw, parse_float=D, parse_constant=invalid, object_pairs_hook=unique)


def num(n):
    check(type(n) in (int, D) and math.isfinite(n), f'not a finite number: {n}')
    return n


def integer(n):
    check(type(n) is int and n >= 0, f'not a count: {n}')
    return n


def near(actual, expected, field):
    # Only binary64 accumulation uses a tolerance. All ledger fields are decimal.
    check(abs(num(actual) - expected) <= max(1, abs(expected)) * D('1e-12'), field)


def production(line, days, sums):
    target = made = D(0)
    short = zero = 0
    for t, m in zip(line['target'][:days], line['made'][:days], strict=True):
        # Match Program.cs Line.After in binary64, but sum the original numbers.
        t64, m64 = float(num(t)), float(num(m))
        eps = max(1.0, t64) * 1e-12
        check(t64 > 0 and 0 <= m64 <= t64 + eps, 'production bounds')
        target += t
        made += m
        short += t64 - m64 > eps
        zero += m64 == 0
    near(sums['target'], target, 'target total')
    near(sums['made'], made, 'made total')
    check(integer(sums['shortDays']) == short and integer(sums['zeroDays']) == zero, 'short/zero days')
    return dict(target=target, made=made, shortDays=short, zeroDays=zero)


def finances(run, snap, cities, opening):
    active = run['mode'] == 'route'
    ledger = run['ledger']
    count, day = integer(snap['ledgerCount']), snap['days']
    check(count <= len(ledger) and (count == len(ledger) or num(ledger[count]['at']) > day), 'ledger cutoff')
    if active:
        check(count > 0 and all(ledger[0][k] == v for k, v in dict(
            at=0, kind='buy', city='mittelfeld', good='barley', units=30).items()), 'initial barley')
    cash = run['startCash']
    prior_lost = opening['bought'] - opening['sold'] - opening['held']
    at = bought = sold = purchases = sales = food = other = sales_count = 0
    for i, e in enumerate(ledger[:count]):
        kind, city, good = e['kind'], e['city'], e['good']
        n, value = integer(e['units']), num(e['amount'])
        check(at <= num(e['at']) <= day and city in cities, 'ledger order/city')
        at = e['at']
        cash += value
        check(cash == num(e['cash']), 'ledger running balance')
        if good == 'woad':
            check(active and n > 0, 'non-route woad')
            if kind == 'buy':
                check(city == 'mittelfeld' and value < 0, 'wrong woad purchase')
                bought += n
                purchases -= value
            else:
                check(kind == 'sell' and city == 'tiel' and value > 0 and n <= bought - sold, 'wrong woad sale')
                if i >= opening['ledgerCount']:
                    check(n <= bought - sold - prior_lost, 'woad sale exceeds available cargo')
                sold += n
                sales += value
                sales_count += 1
        elif kind in ('upkeep', 'interest'):
            check(n == 0 and value <= 0, 'cost')
            other -= value
        else:
            check(n > 0 and value < 0 and ((kind == 'buy' and active and good in ('barley', 'grain')) or
                  (kind in ('forced_food', 'inn_food') and good == 'grain')), 'non-food ledger entry')
            food -= value
    net = cash - run['startCash']
    check(num(snap['cash']) == cash and net == sales - purchases - food - other, 'cash reconciliation')
    # The initial barley was paid before the lap opened. Do not subtract it twice.
    lap_food = food + ledger[0]['amount'] if active else 0
    expected = dict(sales=sales, purchases=purchases, food=lap_food, net=sales-purchases-lap_food)
    check(all(num(snap['book'][k]) == v for k, v in expected.items()), 'auto ledger including open lap')
    held, cost = integer(snap['held']), num(snap['heldCost'])
    lost = bought - sold - held
    check(bought == integer(snap['bought']) and sold == integer(snap['sold']) and 0 <= lost <= integer(snap['dropped']),
          'woad quantity reconciliation')
    check(held <= run['capacity'] and 0 <= cost <= purchases and (held == 0) == (cost == 0), 'cargo')
    laps = integer(snap['autoLaps'])
    check((sold > 0 and laps > 0) if active else laps == 0, 'missing sale or round trip')
    encounters, hungry = integer(snap['encounters']), integer(snap['hungryDays'])
    span = day - opening['days']
    new_encounters = encounters - opening['encounters']
    check(0 <= new_encounters <= span and (active or encounters == 0), 'encounters in interval')
    check(0 <= hungry - opening['hungryDays'] <= span, 'hungry days in interval')
    check(0 <= laps - opening['autoLaps'] <= span, 'round trips in interval')
    new_lost = lost - prior_lost
    new_dropped = snap['dropped'] - opening['dropped']
    check(0 <= new_lost <= new_dropped <= new_encounters * run['capacity'], 'cargo losses in interval')
    available_cost = opening['heldCost'] + (purchases - opening['book']['purchases'])
    if sold > opening['sold'] or new_lost > 0:
        check(cost < available_cost, 'missing cost of sold or lost woad')
    else:
        check(cost == available_cost, 'woad cost without sale or loss')
    return dict(bought=bought, sold=sold, purchases=purchases, sales=sales, food=food, other=other,
                net=net, held=held, heldCost=cost, lost=lost, flow=sales-purchases, salesCount=sales_count, laps=laps,
                encounters=encounters, hungry=hungry)


def validate(data):
    check(integer(data['schema']) == 1, 'schema')
    for k in ('inputSha256', 'dllSha256'):
        check(re.fullmatch('[0-9a-f]{64}', data[k]), k)
    cities = set(data['cities'])
    check(len(cities) == len(data['cities']) == 28 and {'tiel', 'mittelfeld', 'waldheim'} <= cities, 'cities')
    rows = {}
    for run in data['runs']:
        mode, seed = run['mode'], integer(run['seed'])
        check(mode in MODES and seed in SEEDS, 'mode/seed')
        check(num(run['startCash']) == 1_000_000 and num(run['power']) == 20 and integer(run['capacity']) == 72,
              'initial conditions')
        start = run['startGauges']
        check(start.keys() == cities and all(num(v) == 0 for v in start.values()), 'initial gauges')
        lines = run['lines']
        check(lines.keys() == LINES.keys() and all(len(line[k]) == DAYS[-1] for line in lines.values()
                                                 for k in ('target', 'made')), 'daily series')
        check([integer(s['days']) for s in run['snapshots']] == list(DAYS), 'checkpoints')
        prev = start
        opening = dict(days=0, ledgerCount=0, bought=0, sold=0, held=0, heldCost=D(0), book={'purchases': D(0)},
                       dropped=0, encounters=0, hungryDays=0, autoLaps=0)
        for snap in run['snapshots']:
            days = snap['days']
            key = mode, seed, days
            check(key not in rows and snap['totals'].keys() == LINES.keys(), f'duplicate/missing row: {key}')
            gauges = snap['gauges']
            check(gauges.keys() == cities and all(num(gauges[c]) >= prev[c] for c in cities), 'city gauges')
            total = sum(gauges.values())
            near(snap['gaugeTotal'], total, 'all gauges')
            prev = gauges
            values = finances(run, snap, cities, opening)
            opening = snap
            values.update(tiel=gauges['tiel'] - start['tiel'], all=total - sum(start.values()))
            for name in LINES:
                for metric, value in production(lines[name], days, snap['totals'][name]).items():
                    values[name + '/' + metric] = value
            rows[key] = values
        check(run['snapshots'][-1]['ledgerCount'] == len(run['ledger']), 'unaccounted ledger tail')
    check(rows.keys() == {(m, s, d) for m in MODES for s in SEEDS for d in DAYS}, 'missing seed or row')
    return rows


def compare(before, after, files):
    tables, inputs, hashes = [], [], []
    for i, path in enumerate((before, after)):
        raw = path.read_bytes()
        data = load(raw)
        tables.append(validate(data))
        inputs.append(data)
        hashes.append(hashlib.sha256(raw).hexdigest())
        if files:
            for j, k in enumerate(('inputSha256', 'dllSha256')):
                artifact = files[2*i+j].read_bytes()
                check(hashlib.sha256(artifact).hexdigest() == data[k], f'{path}: {k} mismatch')
                if j == 0:
                    load(artifact)  # duplicate keys in balance, including nested objects
    check(inputs[0]['cities'] == inputs[1]['cities'], 'city lists differ')
    check(inputs[0]['dllSha256'] != inputs[1]['dllSha256'], 'same build on both sides')
    out = ['# 공방 원료 공급 비교', '',
           '각 칸은 **전 → 후 (후−전)**. 360일과 720일은 같은 세계에서 0일부터 누적. 평균은 5시드 산술평균이며 반올림 전 값으로 계산한다. 표는 소수 3자리까지 표시한다.', '',
           '계측 전용 초기조건(기획값 변경 아님): 신지도 28도시, 라이벌 없이 미텔펠트에서 현금 100만원·전력 20·적재 72칸으로 시작. 사건·시세 변동·성장·마물·식사·길 승급은 현행 규칙이다.', '',
           '- 관찰: 제자리에서 식비만 현행 처리. 왕복: 보리 30개를 실구매한 뒤 자동 교역의 수동 주문으로 미텔펠트에서 대청 최대 72개 매입, 티엘에서 전량 판매 지시. 이후 보급은 자동이다.',
           '- 부족일: 매일 성장 전 목표(DailyProduction)에서 당일 총생산(LastProduction)을 뺀 값이 max(1, 목표) × 10⁻¹² 초과. 무생산일은 그중 생산량 0인 날이다. 원료별 원인이나 공급자 몫을 추정하지 않는다.',
           '- 길 게이지는 각 도시 Gauge의 시작 대비 증가량. 합계는 28개 도시 합이며 NPC 몫만의 수치는 아니다.',
           '- 현금 순변동 = 대청 매출−매입−식비−기타비. 식비는 초기 보리·자동 보급·강제 구매·여관 포함. 미완료 회차도 포함하며 남은 대청은 현금으로 환산하지 않는다. 현금 원장과 완주+진행 중 노선 장부를 대조했다.', '']

    def fmt(n):
        s = f'{n:.3f}'.rstrip('0').rstrip('.')
        return '0' if s == '-0' else s

    def cell(metric, mode, day, seed):
        def value(rows):
            if seed:
                return rows[mode, seed, day][metric]
            return sum((rows[mode, s, day][metric] for s in SEEDS), D(0)) / len(SEEDS)
        a, b = map(value, tables)
        diff = fmt(b-a)
        sign = '+' if b > a and diff != '0' else ''
        return f'{fmt(a)} → {fmt(b)} ({sign}{diff})'

    def table(title, columns, lines=False):
        header = ['조건', '일', '시드'] + (['공방'] if lines else []) + list(columns.values())
        out.extend(['## ' + title, '', '| ' + ' | '.join(header) + ' |', '|' + '---|'*len(header)])
        for seed in (None, *SEEDS):
            for mode, label in MODES.items():
                for day in DAYS:
                    for line, name in (LINES.items() if lines else [('', '')]):
                        row = [label, str(day), str(seed or '**평균**')]
                        if line:
                            row.append(name)
                        row.extend(cell((line+'/' if line else '')+k, mode, day, seed) for k in columns)
                        out.append('| ' + ' | '.join(row) + ' |')
        out.append('')

    table('공방 생산', dict(shortDays='부족일', zeroDays='무생산일', target='목표 합', made='생산 합'), True)
    table('길 게이지 증가량', dict(tiel='티엘', all='전 도시 합'))
    table('대청과 현금(원)', dict(bought='매입 수량', sold='판매 수량', purchases='매입액', sales='매출액',
                              flow='매출−매입', food='식비', other='기타비', net='현금 순변동'))
    table('운행과 기말 잔량', dict(laps='완주', salesCount='매출 건수', held='남은 대청', heldCost='남은 대청 원가',
                              lost='대청 유실', encounters='마물 조우', hungry='식량 부족일'))
    out.extend(['## SHA-256 (원본 바이트)', ''])
    for label, data, digest in zip(('전', '후'), inputs, hashes):
        out.extend([f'- {label} 입력: `{data["inputSha256"]}`', f'- {label} DLL: `{data["dllSha256"]}`',
                    f'- {label} 원자료: `{digest}`'])
    return ('\n'.join(out)+'\n').encode('utf-8')


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=('report', 'verify'))
    for name in ('before', 'after', 'table'):
        parser.add_argument(name, type=Path)
    parser.add_argument('--files', nargs=4, type=Path, metavar=('PRE_INPUT', 'PRE_DLL', 'POST_INPUT', 'POST_DLL'),
                        help='also bind each recorded digest to the original balance and build')
    args = parser.parse_args(argv)
    md = compare(args.before, args.after, args.files)
    if args.action == 'report':
        with args.table.open('xb') as f:
            f.write(md)
    else:
        check(md == args.table.read_bytes(), 'report bytes do not match')


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, KeyError, TypeError, ArithmeticError, AttributeError) as error:
        raise SystemExit(f'FAIL: {error}')
    print('PASS workshop: both matrices, production, gauges, cash and report')
