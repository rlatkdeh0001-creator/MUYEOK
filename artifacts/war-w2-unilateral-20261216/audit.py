"""W2: 저장된 방치 원자료로 결과 요약을 다시 계산한다. 시뮬레이션을 실행하지 않는다."""
from collections import Counter, defaultdict
from decimal import Decimal as D, localcontext
from hashlib import sha256
from itertools import pairwise, product
from pathlib import Path
from statistics import mean, median
import gzip
import json

ROOT = Path(__file__).resolve().parent
SEEDS = (2026, 2529, 7, 42, 12345)
STOPS = (720, 3600, 10800)
WEST, SOUTH, EMPIRE = REALMS = ('aquitania', 'morkia', 'tiel_empire')


def require(ok, where):
    if not ok:
        raise ValueError(where)


def summary(name, groups):
    gaps = [b - a for seq in groups for a, b in pairwise(seq)]
    if gaps:
        print(name, 'n', len(gaps), 'days', sum(gaps), 'mean yr', f'{mean(gaps)/360:.6f}',
              'median yr', f'{median(gaps)/360:.6f}', 'range d', min(gaps), max(gaps),
              'in 8..10 yr', sum(2880 <= n <= 3600 for n in gaps))
    else:
        print(name, 'n 0')


def stats(name):
    case = ROOT / 'measure' / name
    meta = json.loads((case / 'manifest.json').read_bytes())
    source = (case / 'input.json').read_bytes()
    trace = case / 'daily.jsonl.gz'
    require(sha256(trace.read_bytes()).hexdigest() == meta['rawSha256'] and
            sha256(source).hexdigest() == meta['balanceSha256'], name)
    cfg = json.loads(source)
    require(meta['seeds'] == list(SEEDS) and meta['stops'] == list(STOPS), name)
    roles, seen, failed = Counter(), Counter(), {}
    starts, entries, pairs = defaultdict(list), defaultdict(list), defaultdict(list)
    npc, credit, sold, paid = Counter(), Counter(), Counter(), Counter()
    wealth = defaultdict(list)
    peak = (D(0), 0, 0)
    zero_defense = 0
    count = 0
    print(name)
    with gzip.open(trace) as rows:
        for (s, d), raw in zip(product(SEEDS, range(STOPS[-1] + 1)), rows, strict=True):
            row = json.loads(raw, parse_float=D)
            require((row['seed'], row['day'], row['marketDay']) == (s, d, d), (s, d))
            count += 1
            if row['finance']['hartmann']['bankrupt']:
                failed.setdefault(s, d)
            if d in STOPS:
                wealth[d].append(row['snapshot']['rivals']['hartmann']['worth'])
            state = row['states'][EMPIRE]
            peak = max(peak, (D(state['food']) / state['threshold'], s, d))
            for w in row['wars']:
                if (w['phase'], w['left']) not in [('Tension', 90), ('War', 360)]:
                    continue
                op = w['opening']
                a, b = op['attacker'], op['defender']
                require(op['kind'] == 'attack' and {a, b} == {w['a'], w['b']}, (s, d))
                if w['phase'] == 'Tension':
                    pairs[s, *sorted((a, b))].append(d)
                    zero_defense += int(op['defenderFill'] == 0)
                    for end in STOPS:
                        if d <= end:
                            roles[end, a, 'attack'] += 1
                            roles[end, b, 'defense'] += 1
                for k in (a, b):
                    (starts if w['phase'] == 'Tension' else entries)[s, k].append(d)
                    for end in STOPS:
                        if d <= end:
                            seen[end, k, w['phase']] += 1
            for k, flow in row['npc'].items():
                npc[k] += flow['raw']
                credit[k] += flow['credited']
            for sale in row['sales']:
                k = cfg['cities'][sale['city']]['realm']
                sold[k] += sale['units']
                # All observed sales end strictly below the cap. This shortcut does not apply to saturated traces.
                require(sale['food'] < 2**63 - 2**31, 'use full partial-credit replay')
                if sale['credited']:
                    paid[k] += sale['units']
    print('rows', count, 'bankrupt', failed, 'empire max end-of-day (%,seed,day)', f'{peak[0]*100:.6f}',
          peak[1:], 'zero defender openings', zero_defense)
    print('D: realm (tension, attack, defense, war); median worth')
    for d in STOPS:
        print(d, {k: (seen[d, k, 'Tension'], roles[d, k, 'attack'], roles[d, k, 'defense'],
                      seen[d, k, 'War']) for k in REALMS}, f'{median(wealth[d]):.2f}')
    for k in REALMS:
        print(k, 'NPC raw, credit', f'{npc[k]:.6f}', f'{credit[k]:.6f}', 'merchant sold, credit', sold[k], paid[k])
        summary(k + ' tension', [starts[s, k] for s in SEEDS])
        summary(k + ' war', [entries[s, k] for s in SEEDS])
    for a, b in sorted({(a, b) for _, a, b in pairs}):
        summary(a + ':' + b, [pairs[s, a, b] for s in SEEDS])
    summary('all pairs', pairs.values())


def disabled():
    before = ROOT.parent / 'war-w2-20261216' / 'measure' / 'initial-off-90'
    after = ROOT / 'measure' / 'off-90-0.04'
    zero_npc = {k: {'raw': 0, 'credited': 0} for k in REALMS}
    people = b',"people":'
    with_npc = b',"npc":' + json.dumps(zero_npc, separators=(',', ':')).encode('ascii') + people
    count = snapshots = 0
    with gzip.open(before / 'daily.jsonl.gz') as old, gzip.open(after / 'daily.jsonl.gz') as new:
        for x, y in zip(old, new, strict=True):
            require(x.count(people) == 1 and b'"npc":' not in x, count)
            require(y == x.replace(people, with_npc, 1), count)
            r = json.loads(y)
            require(r['npc'] == zero_npc, count)
            count += 1
            snapshots += r['snapshot'] is not None
    require((count, snapshots) == (54005, 20), count)
    print('PASS auto=false: identical bytes except zero-only npc', count, snapshots)


if __name__ == '__main__':
    with localcontext() as ctx:
        ctx.prec = 660
        for case_name in ('on-90-0.1', 'on-200-0.1', 'on-90-0.04', 'off-90-0.04'):
            stats(case_name)
    disabled()
