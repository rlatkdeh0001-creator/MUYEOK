"""자동 교역 식량 보충 · 두 빌드 비교 및 기존 증거 재검산."""
import argparse
import hashlib
import json
import subprocess
from decimal import Decimal as D
from itertools import product
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
HEALTH = HERE.parents[2] / 'artifacts/city-spacing-150-20261215/health'
sys.path.insert(0, str(HERE.parents[1] / 'exp2/measure'))
import verify as exp2
sys.path.pop(0)
require = exp2.require
SEEDS = (2026, 2529, 7, 42, 12345)
KEYS = ('route', 'mode', 'scenario', 'seed', 'horizon')
# 24cec8475c9ea88391f91e54e12c8e45073e5bb7:artifacts/city-spacing-150-20261215/health/manifest.json
PIN = '4d1c12a2b482e68a61079df799627cf5c98ecb5f13457948d288c171fcad4b65'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def load(path):
    def unique_object(pairs):
        obj = {}
        for key, value in pairs:
            if key in obj:
                raise ValueError(f'duplicate JSON key: {key}')
            obj[key] = value
        return obj

    return json.loads(Path(path).read_text(encoding='utf-8-sig'), parse_float=D,
                      object_pairs_hook=unique_object)


def auto_rows(raw, seed, baseline=None):
    rows = exp2.index(raw['auto'], *KEYS)
    require(raw['seed'] == seed and rows.keys() == set(product(
        exp2.ROUTES, exp2.MODES, ['events'], [seed], exp2.DAYS)), f'grid {seed}')
    if baseline is not None:
        for k, row in rows.items():
            require(row == baseline[k], f'24cec84 health mismatch {k}')
    exp2.validate_rows(raw, rows, {})
    return rows


def control(health):
    manifest = health / 'manifest.json'
    require(sha(manifest) == PIN, 'not 24cec84 health')
    files, rows = load(manifest)['files'], {}
    for seed in SEEDS:
        path = health / f'after.{seed}.json'
        require(sha(path) == files[path.name], f'health hash {seed}')
        raw = load(path)
        require(raw['dataSha256'] == files['after.input.json'], 'health input')
        rows.update(auto_rows(raw, seed))
    return files['after.input.json'], rows


def shares(slots, capacity):
    def pct(i):
        return D(100 * slots[i]) / capacity

    def avg(day):
        return D(100 * sum(slots[1:day + 1])) / (capacity * day)

    return [pct(0), pct(30), avg(30), pct(60), avg(60), avg(len(slots) - 1)]


def audit(row, obs, foods, before):
    cap, slots, usable = obs['capacity'], obs['slots'], obs['usable']
    require(cap == 72 and len(slots) == len(usable) == row['days'] + 1 and
            all(0 <= u <= s <= cap for u, s in zip(usable, slots)) and slots[-1] <= row['cargo']
            and obs['hungryDays'] == row['hungryDays'], 'daily samples')
    passes, cost = obs['passes'], obs['passCost']
    require(not before or not passes, 'old core made waypoint purchases')
    require(all(p['good'] in foods and 0 < p['units'] <= cap and p['cost'] > 0 and
                0 < p['at'] <= row['days'] for p in passes), 'waypoint entries')
    require(sum(p['units'] for p in passes) == obs['passUnits'] and
            sum(p['cost'] for p in passes) == cost, 'waypoint totals')
    flows, closed, current = obs['flows'], obs['closed'], obs['current']
    sales, goods, food = (closed[k] + current[k] for k in ('sales', 'purchases', 'food'))
    # CashBook has signed deltas; the route ledger has positive expenses and omits interest/upkeep.
    meals = -flows.get('forced_food', 0) - flows.get('inn_food', 0)
    require(abs(row['startCash'] + sum(flows.values()) - row['cash']) < D('1e-8'), 'cash delta')
    require(sales == flows.get('sell', 0) and goods + food == meals - flows.get('buy', 0) and
            cost + meals <= food and closed['sales'] - closed['purchases'] - closed['food'] == row['completeLapNet'],
            'closed + open ledger')
    return dict(row, passUnits=obs['passUnits'], passCost=cost, shares=shares(slots, cap), usable=shares(usable, cap))


def mean(values):
    return sum(values, D(0)) / len(values)


def cells(rows, field):
    if field:
        return [f'{mean(column):,.2f}' for column in zip(*(r[field] for r in rows), strict=True)]
    n = len(rows) // len(SEEDS)
    result = []
    for key in ('cashPerDay', 'hungryDays'):
        values = [mean([r[key] for r in rows[i:i+n]]) for i in range(0, len(rows), n)]
        result.append(f'{mean(values):,.2f} / {min(values):,.2f}')
    result.append(f"{sum(r['bankrupt'] for r in rows)}/{len(rows)}")
    return result + [f'{mean([r[k] for r in rows]):,.2f}' for k in ('passUnits', 'passCost')]


def table(arms):
    lines = ['# 자동 교역 식량 보충 · 전 → 후', '',
             '시드 ' + ', '.join(map(str, SEEDS)) + '. 전력 20, 72칸, 시작 현금 10,000. 사건·마물 켬, 라이벌 없음.',
             '일당(현금 증감÷실제 경과일)과 굶은 날(hungry 발생일)은 평균 / 최저. 7노선은 시드별 노선 평균 기준. 파산은 건수/전체, 나머지는 산술평균.',
             '경유 매입은 이동 중 실제 buy의 누적 수량·지출(강제 곡물·여관 제외). 0일은 첫 출발 직후, 누적 점유율은 1일부터 매일 끝의 식료품 칸÷72 평균. 파산 시 관측 종료.',
             'K 코른펠트, T 티엘, S 잘츠브뤼크, E 아이젠부르크, Ta 타마스트. 합격선 없음.', '',
             f'검산: 전 {len(arms[0])}행은 24cec84 건강검진 after의 auto와 모든 필드 일치. 양쪽 식량·현금·완주+진행 장부 및 일별·단일 CatchUp 대조.']
    cols = '첫 출발|30일|1~30일 평균|60일|1~60일 평균|실경과일 평균'
    sections = [('', '손익과 보충', '일당|굶은 날|파산|경유 매입(개)|경유 비용'),
                ('shares', '식료품 짐칸 점유율(%, 기한 경과 포함)', cols)]
    if any(r['usable'] != r['shares'] for arm in arms for r in arm.values()):
        sections.append(('usable', '먹을 수 있는 식량 점유율(%, FoodCarried)', cols))
    else:
        lines.append('먹을 수 있는 식량(FoodCarried)의 점유율도 아래와 동일.')
    for field, title, header in sections:
        lines += ['', '## ' + title, '', '|조건|' + header + '|', '|---|' + '---|' * len(header.split('|'))]
        for mode, day in product(exp2.MODES, exp2.DAYS):
            for name in ('T-Ta', '7노선', *(r for r in exp2.ROUTES if r != 'T-Ta')):
                routes = exp2.ROUTES if name == '7노선' else [name]
                values = [cells([arm[r, mode, 'events', s, day] for s in SEEDS for r in routes], field) for arm in arms]
                label = '**티엘–타마스트**' if name == 'T-Ta' else name
                line = '|'.join(f'{a} → {b}' for a, b in zip(*values, strict=True))
                lines.append(f'|{exp2.MODES[mode]} {day} {label}|{line}|')
    return ('\n'.join(lines) + '\n').encode()


def check_inputs(before, after):
    def same(a, b):
        if type(a) is not type(b):
            return False
        if isinstance(a, dict):
            return same(list(a), list(b)) and all(same(a[k], b[k]) for k in a)
        if isinstance(a, list):
            return len(a) == len(b) and all(same(x, y) for x, y in zip(a, b))
        return a == b

    reason = 'only auto_trade.provision_padding_days=2 may differ from 24cec84'
    require(isinstance(after, dict) and isinstance(after.get('auto_trade'), dict), reason)
    # 새 키의 위치만 무시하고 기존 키의 순서는 유지한다.
    trade = after['auto_trade'].copy()
    require(same(trade.pop('provision_padding_days', None), 2), reason)
    require(same(before, dict(after, auto_trade=trade)), reason)


def compare(args):
    old_input, baseline = control(args.health)
    out = args.out
    new = args.action == 'run'
    manifest = out / 'manifest.json'
    old_path = args.before_input if new else out / 'before/input.json'
    new_path = args.after_input if new else out / 'after/input.json'
    require(sha(old_path) == old_input, 'before: use 24cec84 balance bytes (LF)')
    new_input = sha(new_path)
    check_inputs(load(old_path), load(new_path))
    if new:
        meta = {'before': sha(args.before_dll), 'after': sha(args.after_dll), 'files': {}}
        require(meta['before'] != meta['after'], 'need two builds')
        out.mkdir(parents=True, exist_ok=False)
    else:
        meta = load(manifest)
        require(meta['before'] != meta['after'], 'same build')

    def checked(path):
        name = path.relative_to(out).as_posix()
        digest = sha(path)
        if new:
            meta['files'][name] = digest
        require(meta['files'][name] == digest, f'changed: {name}')
        return load(path)

    arms = []
    for side in ('before', 'after'):
        before = side == 'before'
        folder = out / side
        source = folder / 'input.json'
        if new:
            folder.mkdir()
            dll = args.before_dll if before else args.after_dll
            source.write_bytes((old_path if before else new_path).read_bytes())
        cfg = checked(source)
        digest = sha(source)
        require(digest == (old_input if before else new_input), f'{side} input hash')
        foods = {g for g, v in cfg['goods'].items() if isinstance(v, dict) and v.get('class') in cfg['food_rule']['classes']}
        arm = {}
        for seed in SEEDS:
            dest = folder / f'{seed}.json'
            if new:
                print(side, seed, flush=True)
                require(sha(dll) == meta[side], f'changed build: {side}')
                subprocess.run([args.dotnet, dll, 'seed', source, dest, str(seed), '--under-lock'], check=True, timeout=600)
            raw = checked(dest)
            require(raw['dataSha256'] == digest and raw['dllSha256'] == meta[side], f'build/input {side} {seed}')
            auto = auto_rows(raw, seed, baseline if before else None)
            observations = exp2.index(raw['food'], *KEYS)
            require(observations.keys() == auto.keys(), f'food grid {side} {seed}')
            for k, row in auto.items():
                require(row['stops'] == baseline[k]['stops'], f'changed stops {k}')
                try:
                    arm[k] = audit(row, observations[k], foods, before)
                except ValueError as e:
                    raise ValueError(f'{side} {k}: {e}') from e
        require(sha(source) == digest and arm.keys() == baseline.keys(), f'input or grid changed: {side}')
        arms.append(arm)
    report = out / 'FOOD.md'
    text = table(arms)
    if new:
        manifest.write_bytes(json.dumps(meta, indent=2).encode())
        report.write_bytes(text)
    require(text == report.read_bytes(), 'table differs')
    print(f'PASS 24cec84 health: {len(baseline)}; ledger, raw/table: {len(arms[0])} + {len(arms[1])}; {report}')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(required=True, dest='action')
    run = sub.add_parser('run')
    run.add_argument('--under-lock', required=True, action='store_true')
    run.add_argument('--dotnet', default='D:/tools/dotnet/dotnet.exe')
    for arg in ('before_dll', 'before_input', 'after_dll', 'after_input'):
        run.add_argument(arg, type=Path)
    for cmd in (run, sub.add_parser('verify')):
        cmd.add_argument('out', type=Path)
        cmd.add_argument('--health', type=Path, default=HEALTH)
    compare(parser.parse_args())


if __name__ == '__main__':
    main()
