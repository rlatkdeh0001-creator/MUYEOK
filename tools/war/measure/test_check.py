"""소형 합성 행만 사용한다. 게임·계측·저장 파일 접근 없음."""
import unittest
import gzip
import json
from copy import deepcopy
from decimal import Decimal
from hashlib import sha256

import check


def sample(auto=True):
    data = dict(cities={'kornfeld': {'realm': 'a'}, 'b1': {'realm': 'b'}},
                travel={'links': [dict(a='kornfeld', b='b1', tier='dirt')], 'progression': dict(open_passages=30)},
                war_cycle=dict(auto=auto, gauge_threshold_days=2, rumor_fill_ratio=0.7,
                               tension_days=2, war_days=1, postwar_days=1),
                finance=dict(bankruptcy_negative_days=360, reset_positive_days=30),
                player=dict(starting_cash=500, start_party=dict(horses=['normal'], wagons=0)),
                transport=dict(breeds={'normal': {'price': 500}}, wagon={'price': 2000}),
                rivals=dict(companies=[dict(id='r', start_city='b1')], difficulty='normal'),
                realms={'a': '갑', 'b': '을', 'unused': '도시 없음'})
    rows = []
    for day in range(3):
        states = {r: dict(food=0, threshold=10, need=5, rumor=False) for r in 'ab'}
        rival = dict(city='b1', day=day, cash=500, herd={'normal': 1}, wagons=0,
                     cargo=0, worth=1000, bankrupt=False)
        rows.append(dict(seed=7, day=day, marketDay=day, borders=[['a', 'b']], states=states,
                         passages=[], openings=[],
                         finance={'r': dict(interest=False, negativeDays=0, positiveStreak=0, bankrupt=False)},
                         sales=[], wars=[], snapshot=dict(city='kornfeld', cash=1000000, rivals={'r': rival})))
    rows[1]['sales'] = [dict(seq=1, company='r', city='b1', units=8, credited=auto,
                             food=8 if auto else 0, rumor=auto)]
    if auto:
        rows[1]['states']['b'].update(food=8, rumor=True)
        rows[2]['states']['b'].update(food=8, threshold=12, need=6)
    return data, rows


def idle(days):
    data, base = sample()
    rows = [deepcopy(base[0]) for _ in range(days + 1)]
    for day, row in enumerate(rows):
        row['day'] = row['marketDay'] = row['snapshot']['rivals']['r']['day'] = day
        if day not in (0, days):
            row['snapshot'] = None
    return data, rows


def cycle():
    data, rows = sample()
    rows = [rows[0]] + [deepcopy(rows[0]) for _ in range(7)]
    for day, row in enumerate(rows):
        row['day'] = row['marketDay'] = row['snapshot']['rivals']['r']['day'] = day
        if day not in (0, 2, 7):
            row['snapshot'] = None
        if day in (1, 2, 3, 4, 6, 7):
            for state in row['states'].values():
                state.update(food=10, rumor=day in (1, 6))
        if day in (1, 6):
            row['sales'] = [dict(seq=i, company='r', city=city, units=10, credited=True,
                                 food=10, rumor=True) for i, city in enumerate(['kornfeld', 'b1'], 1)]
        if day in (2, 3, 4, 5, 7):
            phase = {4: 'War', 5: 'Postwar'}.get(day, 'Tension')
            row['wars'] = [dict(a='a', b='b', phase=phase, left=2 if day in (2, 7) else 1)]
    rows[2]['sales'] = [dict(seq=1, company='r', city='b1', units=3, credited=False, food=10, rumor=False)]
    return data, rows


class TraceTest(unittest.TestCase):
    def test_cycle(self):
        data, rows = cycle()
        data['travel']['links'][0]['tier'] = 'none'
        data['travel']['progression']['open_passages'] = 1
        rows[0]['borders'] = []  # 새 길
        rows[0]['passages'] = [dict(a='kornfeld', b='b1', count=0)]
        rows[1]['openings'] = [dict(a='kornfeld', b='b1', day=1, tier='dirt')]
        rows[1]['states']['b']['rumor'] = False  # 판매 때만 보인 소문
        first, last = check.collect(iter(rows), data, 7, (2, 7))
        self.assertEqual(first['entries']['a', 'b'], [])
        self.assertEqual(last['borders']['a', 'b'], 1)
        self.assertEqual(last['starts']['a', 'b'], [2, 7])
        self.assertEqual(last['entries']['a', 'b'], [4])
        self.assertEqual(last['rumors']['b'], [1, 6])
        self.assertEqual((last['sold']['b', 'r'], last['credited']['b', 'r']), (23, 20))

    def test_precise_matching(self):
        data, template = idle(2)
        data['cities']['c1'] = {'realm': 'c'}
        data['travel']['links'].append(dict(a='c1', b='b1', tier='dirt'))
        data['war_cycle']['gauge_threshold_days'] = 1

        def replay(needs, sales, winner):
            rows = deepcopy(template)
            for day, row in enumerate(rows):
                row['borders'].append(['b', 'c'])
                if day == 2 and winner:
                    a, b = sorted((winner, 'b'))
                    row['wars'] = [dict(a=a, b=b, phase='Tension', left=2)]
                for i, (r, city) in enumerate(zip('abc', ('kornfeld', 'b1', 'c1'))):
                    units = sales[i] if day else 0
                    rumor = bool(day and (day == 1 or not winner or r not in (winner, 'b')))
                    row['states'][r] = dict(food=units, need=needs[i], threshold=needs[i], rumor=rumor)
                    if day == 1:
                        row['sales'].append(dict(seq=i+1, company='r', city=city, units=units,
                                                 credited=True, food=units, rumor=True))
            raw = gzip.compress(b''.join(json.dumps(r).encode() + b'\n' for r in rows))
            return check.replay(raw, data, [7], (2,))[0]['starts']

        n = 2**55
        for needs, sales, winner, wrong in [((27000.15, 1, 9000.05), (60000, 3, 20000), 'a', 'c'),
                                            ((300, 1, 100), (3*n, n, n+1), 'c', 'a'),
                                            ((1, n, 1), (2, n-1, 2), None, 'a')]:
            with self.subTest(winner=winner):
                starts = replay(needs, sales, winner)
                self.assertEqual(starts['a', 'b'], [2] if winner == 'a' else [])
                self.assertEqual(starts['b', 'c'], [2] if winner == 'c' else [])
                with self.assertRaises(ValueError):
                    replay(needs, sales, wrong)

    def test_exact_rumor_boundary(self):
        data, rows = sample()
        goal = 10**18
        first = goal * 7 // 10
        for day, row in enumerate(rows[1:], 1):
            units = first - 1 if day == 1 else 1
            current = first - 1 if day == 1 else first
            row['states']['b'].update(need=goal // 2, threshold=goal, food=current, rumor=day == 2)
            row['sales'] = [dict(seq=1, company='r', city='b1', units=units, credited=True,
                                 food=current, rumor=day == 2)]
        raw = gzip.compress(b''.join(json.dumps(row).encode() + b'\n' for row in rows))
        self.assertEqual(check.replay(raw, data, [7], (1, 2))[-1]['rumors']['b'], [2])

    def test_input_precision(self):
        for token in ('1.100000000000001', '1.10000000000000000000001', '1100000000000001e-15'):
            data, rows = idle(1)
            data['war_cycle']['gauge_threshold_days'] = check.parse(token)
            with self.subTest(token=token), self.assertRaises(ValueError):
                list(check.audit_days(rows, data))
        for token in ('1.1000000000000000', '11e-1', '1.23456789012345'):
            data, rows = idle(1)
            data['war_cycle']['gauge_threshold_days'] = check.parse(token)
            list(check.audit_days(rows, data))

    def test_population_product(self):
        data, template = idle(2)
        data['food_rule'] = {'classes': ['food']}
        data['goods'] = {'grain': {'class': 'food', 'category': 1}}
        data['population'] = dict(need_by_category={'1': dict(pop=100)}, need_per_group=dict(per_decade=100))
        data['war_cycle']['gauge_threshold_days'] = 90
        data['travel']['links'].append(dict(a='c1', b='b1', tier='dirt'))
        data['cities'].update(a2={'realm': 'a'}, a3={'realm': 'a'}, c1={'realm': 'c'})
        people = dict(kornfeld=125, a2=1250, a3=640, b1=1000, c1=1000)
        for city, value in people.items():
            data['cities'][city]['pop'] = value

        def replay(a, c, winner, hint, edit=lambda rows: None):
            rows = deepcopy(template)
            for day, row in enumerate(rows):
                row['people'] = dict(people)
                row['borders'].append(['b', 'c'])
                if day == 2 and winner:
                    left, right = sorted((winner, 'b'))
                    row['wars'] = [dict(a=left, b=right, phase='Tension', left=2)]
                # Deliberately retain a rounded diagnostic value: eligibility must use populations.
                for i, (realm, city, units, need) in enumerate([('a', 'kornfeld', a, 500.000000000001),
                         ('b', 'b1', 1000000, 200), ('c', 'c1', c, 200)], 1):
                    show = hint if realm == 'a' else units >= 12600
                    rumor = bool(day and show and (day == 1 or not winner or realm not in ('b', winner)))
                    row['states'][realm] = dict(food=units if day else 0, need=need, threshold=90*need, rumor=rumor)
                    if day == 1:
                        row['sales'].append(dict(seq=i, company='r', city=city, units=units,
                                                 credited=True, food=units, rumor=rumor))
            edit(rows)
            raw = gzip.compress(b''.join(json.dumps(r).encode() + b'\n' for r in rows))
            return check.replay(raw, data, [7], (2,))[0]

        for a, c, winner, hint in [(31499, 1, None, False), (31500, 1, None, True), (44999, 1, None, True),
                                   (45000, 1, 'a', True), (50000, 20000, 'a', True), (50000, 20001, 'c', True)]:
            with self.subTest(a=a, c=c):
                result = replay(a, c, winner, hint)
                self.assertEqual(result['rumors']['a'], [1] if hint else [])
                self.assertEqual(result['starts']['a', 'b'], [2] if winner == 'a' else [])
                self.assertEqual(result['starts']['b', 'c'], [2] if winner == 'c' else [])
        for edit in [lambda t: t[1].pop('people'), lambda t: t[2]['people'].pop('a2'),
                     lambda t: t[0]['people'].update(a2=True), lambda t: t[1]['people'].update(a3=641)]:
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                replay(44999, 1, None, True, edit)

    def test_no_border_before_passages(self):
        data, rows = idle(2)
        data['travel']['links'][0]['tier'] = 'none'
        rows[0].update(borders=[], passages=[dict(a='kornfeld', b='b1', count=0)])
        for openings in [[], [dict(a='kornfeld', b='b1', day=1, tier='dirt')]]:
            rows[1]['openings'] = openings
            with self.subTest(openings=openings), self.assertRaises(ValueError):
                check.collect(iter(rows), data, 7, (2,))

    def test_border_link_evidence(self):
        data, rows = idle(31)
        data['cities']['b2'] = {'realm': 'b'}
        data['travel']['links'] = [dict(a='kornfeld', b=b, tier='none') for b in ('b1', 'b2')]
        for row in rows:
            row['passages'] = [dict(a='kornfeld', b='b2', count=0)]
            if row['day'] < 30:
                row['borders'] = []
                row['passages'].append(dict(a='kornfeld', b='b1', count=row['day']))
        rows[30]['openings'] = [dict(a='kornfeld', b='b1', day=29, tier='dirt')]
        self.assertEqual(check.collect(iter(rows), data, 7, (31,))[0]['borders'], {('a', 'b'): 30})
        for edit in [lambda t: t[0]['passages'][1].update(count=1), lambda t: t[1]['passages'][1].update(count=True),
                     lambda t: t[2]['passages'][1].update(count=0), lambda t: t[3]['passages'][1].update(count=4),
                     lambda t: t[5].pop('passages'), lambda t: t[9]['passages'].pop(),
                     lambda t: t[29]['passages'][1].update(count=28), lambda t: t[30].update(borders=[]),
                     lambda t: t[30]['openings'].clear(), lambda t: t[30]['openings'][0].update(b='b2'),
                     lambda t: t[30]['openings'][0].update(day=28), lambda t: t[30]['openings'][0].update(tier='paved'),
                     lambda t: t[30]['openings'].extend(t[30]['openings']), lambda t: t[31].pop('openings')]:
            bad = deepcopy(rows)
            edit(bad)
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                check.collect(iter(bad), data, 7, (31,))

    def test_opening_at_market_tick(self):
        data, rows = cycle()
        data['travel']['links'][0]['tier'] = 'none'
        data['travel']['progression']['open_passages'] = 2
        for row in rows[:2]:
            row.update(borders=[], passages=[dict(a='kornfeld', b='b1', count=row['day'])])
        rows[2]['openings'] = [dict(a='kornfeld', b='b1', day=1, tier='dirt')]

        def replay():
            raw = gzip.compress(b''.join(json.dumps(r).encode() + b'\n' for r in rows[:3]))
            return check.replay(raw, data, [7], (2,))[0]['starts']['a', 'b']

        self.assertEqual(replay(), [2])  # D1 도중 개통: D2 판정에 사용
        rows[2]['openings'][0]['day'] = 2  # D2 정각에 도착하면 시장 판정이 먼저
        with self.assertRaises(ValueError):
            replay()
        rows[2].update(wars=[], sales=[])
        for state in rows[2]['states'].values():
            state['rumor'] = True
        self.assertEqual(replay(), [])

    def test_progression_required(self):
        for settings in [None, {}, dict(open_passages=0), dict(open_passages=True)]:
            data, rows = sample()
            if settings is None:
                data['travel'].pop('progression')
            else:
                data['travel']['progression'] = settings
            with self.subTest(settings=settings), self.assertRaises(ValueError):
                check.collect(iter(rows), data, 7, (1, 2))

    def test_bad_calendar_phase_or_flow(self):
        for edit in [lambda t: t.pop(1), lambda t: t.insert(3, t[2]), lambda t: t[2].update(marketDay=1),
                     lambda t: t[0].update(borders=[]), lambda t: t[3]['wars'].extend(t[3]['wars']),
                     lambda t: t[4]['wars'][0].update(left=2), lambda t: t[3]['wars'].clear(),
                     lambda t: t[1]['sales'][0].update(units=-1), lambda t: t[2]['sales'][0].update(credited=True),
                     lambda t: t[5]['states']['a'].update(food=10), lambda t: t[6]['states'].pop('b'),
                     lambda t: t[1]['sales'].extend(t[1]['sales']), lambda t: t[2]['states']['b'].update(need=-1)]:
            data, rows = cycle()
            edit(rows)
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                check.collect(iter(rows), data, 7, (2, 7))

    def test_money_and_bankruptcy(self):
        data, rows = sample()
        data['finance']['bankruptcy_negative_days'] = 1
        for row in rows[1:]:
            row['finance']['r'].update(interest=row['day'] == 1, negativeDays=1, bankrupt=True)
            row['snapshot']['rivals']['r'].update(cash=Decimal('-1234.56'), worth=Decimal('-734.56'),
                                                  day=1, bankrupt=True)
        self.assertEqual(check.collect(iter(rows), data, 7, (1, 2))[-1]['rivals']['r']['day'], 1)
        for alteration in [dict(worth=-734), dict(day=2), dict(cargo=-1, worth=Decimal('-735.56')),
                           dict(herd={'normal': -1}), dict(bankrupt=False)]:
            bad = deepcopy(rows)
            bad[-1]['snapshot']['rivals']['r'].update(alteration)
            with self.subTest(alteration=alteration), self.assertRaises(ValueError):
                check.collect(iter(bad), data, 7, (1, 2))

    def test_bankruptcy_between_checkpoints(self):
        data, rows = idle(720)
        last = rows[720]['snapshot']['rivals']['r']
        last.update(cash=-1, worth=499, bankrupt=True, day=2)
        with self.assertRaises(ValueError):
            check.collect(iter(rows), data, 7, (720,))
        for row in rows[1:]:
            day = row['day']
            row['finance']['r'].update(interest=day <= 360, negativeDays=min(day, 360), bankrupt=day >= 360)
        last['day'] = 360
        self.assertEqual(check.collect(iter(rows), data, 7, (720,))[0]['rivals']['r']['day'], 360)
        for change in [dict(day=361), dict(day=720, bankrupt=False)]:
            with self.subTest(change=change), self.assertRaises(ValueError):
                last.update(change)
                check.collect(iter(rows), data, 7, (720,))

    def test_interest_and_recovery(self):
        data, rows = idle(5)
        data['finance'].update(bankruptcy_negative_days=3, reset_positive_days=2)
        # D1 이자를 낸 뒤 거래로 흑자. D2 하루만 회복했다가 D3 다시 적자, D5 초기화.
        rows[1]['snapshot'] = deepcopy(rows[0]['snapshot'])
        rows[1]['snapshot']['rivals']['r']['day'] = 1
        for row, (debt, streak) in zip(rows[1:], [(1, 0), (1, 1), (2, 0), (2, 1), (0, 0)]):
            row['finance']['r'].update(interest=row['day'] in (1, 3), negativeDays=debt, positiveStreak=streak)
        self.assertFalse(check.collect(iter(rows), data, 7, (1, 5))[-1]['rivals']['r']['bankrupt'])
        for day, change in [(0, dict(negativeDays=1)), (1, dict(interest=False)), (1, dict(negativeDays=True)),
                            (2, dict(positiveStreak=0)), (3, dict(negativeDays=1)), (4, dict(bankrupt=True)),
                            (5, dict(negativeDays=2, positiveStreak=2))]:
            bad = deepcopy(rows)
            bad[day]['finance']['r'].update(change)
            with self.subTest(day=day, change=change), self.assertRaises(ValueError):
                check.collect(iter(bad), data, 7, (1, 5))

    def test_finance_required(self):
        for edit in [lambda d, t: d.pop('finance'), lambda d, t: d['finance'].pop('reset_positive_days'),
                     lambda d, t: d['finance'].update(bankruptcy_negative_days=0), lambda d, t: t[1].pop('finance'),
                     lambda d, t: t[2]['finance'].clear(), lambda d, t: t[0]['finance']['r'].pop('interest')]:
            data, rows = sample()
            edit(data, rows)
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                check.collect(iter(rows), data, 7, (1, 2))

    def test_observer_money(self):
        data, rows = sample()
        for day in (1, 2):
            bad = deepcopy(rows)
            bad[day]['snapshot'].pop('cash')
            with self.subTest(day=day), self.assertRaises(ValueError):
                check.collect(iter(bad), data, 7, (1, 2))
        for amount in ['NOT_CASH', True, None, 1.0, 2**96, -(2**96), Decimal('1e-29'),
                       Decimal('7.9228162514264337593543950336'), Decimal('NaN'), Decimal('Infinity')]:
            rows[2]['snapshot']['cash'] = amount
            with self.subTest(amount=amount), self.assertRaises(ValueError):
                check.collect(iter(rows), data, 7, (1, 2))
        for amount in [0, 2**96-1, 1-2**96, Decimal('1e-28'), Decimal('7.92281625142643375935439503350')]:
            rows[2]['snapshot']['cash'] = amount
            self.assertEqual(len(check.collect(iter(rows), data, 7, (1, 2))), 2)

    def test_rival_money_range(self):
        for change in [dict(cash=-(2**96), worth=500-2**96), dict(cargo=Decimal('1e-29'))]:
            data, rows = sample()
            rows[1]['snapshot']['rivals']['r'].update(change)
            with self.subTest(change=change), self.assertRaises(ValueError):
                check.collect(iter(rows), data, 7, (1, 2))

    def test_start_or_snapshot_missing(self):
        for change in [lambda t: t[0]['snapshot'].update(cash=500),
                       lambda t: t[0]['snapshot']['rivals']['r'].update(cash=1000000, worth=1000500),
                       lambda t: t[2]['snapshot']['rivals'].clear(), lambda t: t[1].update(snapshot=None)]:
            data, rows = sample()
            change(rows)
            with self.subTest(change=change), self.assertRaises(ValueError):
                check.collect(iter(rows), data, 7, (1, 2))

    def test_daily_and_zero(self):
        for auto in [True, False]:
            data, rows = sample(auto)
            first, last = check.collect(iter(rows), data, 7, (1, 2))
            self.assertEqual(first['sold']['b', 'r'], 8)
            self.assertEqual(last['credited']['b', 'r'], 8 if auto else 0)
            self.assertEqual(last['sold']['a', 'observer'], 0)
            self.assertEqual(last['rumors'], {'a': [], 'b': [1] if auto else []})
            self.assertEqual(last['borders'], {('a', 'b'): 0})
            self.assertNotIn('unused', last['states'])

    def test_tables(self):
        data, rows = cycle()
        raw = gzip.compress(b''.join(json.dumps(row).encode() + b'\n' for row in rows))
        snaps = check.replay(raw, data, [7], (2, 7))
        text = check.tables(snaps, data, (2, 7), {})
        self.assertIn('| 7 | 을 | r | 23 | 3.285714 | 20 | 2.857143 |', text)
        self.assertIn('| 7 | 갑–을 | 0 | 2, 7 | 2 | 4 | 1 | 5 |', text)
        self.assertIn('| 7 | 갑–을 | 0 | 2 | 1 | 미발생 | 0 | — |', text)
        self.assertIn('| 7 | r | 1000 | 500 | 아니오 | 1 | 0 | 1 |', text)
        self.assertIn('| 7 | 을 | 5.000 | 10.000 | 10 | 1 | 6 |', text)
        with self.assertRaises(ValueError):
            check.replay(raw + raw, data, [7], (2, 7))
        with self.assertRaises(ValueError):
            check.parse('{"seed":7,"seed":7}')
        with self.assertRaises(ValueError):
            check.parse('{"cash":NaN}')

    def test_replay_decisions_and_rumors(self):
        def replay(data, rows, stops):
            raw = gzip.compress(b''.join(json.dumps(r).encode()+b'\n' for r in rows))
            check.replay(raw, data, [7], stops)

        for kind in ['early', 'late', 'false sale', 'not full', 'no start', 'bankrupt sale']:
            data, rows = cycle()
            stops = (2, 7)
            if kind == 'early':
                rows[0]['states']['a']['rumor'] = True
            if kind == 'late':
                data, rows = sample()
                stops = (1, 2)
                rows[1]['states']['b']['rumor'] = False
                rows[1]['sales'][0]['rumor'] = False
            if kind == 'false sale':
                rows[2]['sales'][0]['rumor'] = True
            if kind == 'not full':
                rows[2]['states']['a'].update(need=30, threshold=60)
            if kind == 'no start':
                stops = (2,)
                rows = rows[:3]
                rows[2].update(wars=[], sales=[])
                for state in rows[2]['states'].values():
                    state['rumor'] = True
            if kind == 'bankrupt sale':
                data['finance']['bankruptcy_negative_days'] = 1
                for row in rows[1:]:
                    row['finance']['r'].update(interest=row['day'] == 1, negativeDays=1, bankrupt=True)
                for day in (2, 7):
                    rows[day]['snapshot']['rivals']['r'].update(bankrupt=True, cash=-200, worth=300, day=1)
            with self.subTest(kind=kind), self.assertRaises(ValueError):
                replay(data, rows, stops)

    def test_evidence(self):
        data, rows = sample(False)
        data['cities'].update({f'x{i}': {'realm': 'a'} for i in range(26)})
        data['map'] = {'cities': {k: [i*150, 0] for i, k in enumerate(data['cities'])}}
        data['time'] = {'game_days_per_month': 30}
        raw = gzip.compress(b''.join(json.dumps(r).encode()+b'\n' for r in rows))
        balance, dll = json.dumps(data).encode(), b'synthetic'
        meta = dict(seeds=[7], stops=[1, 2], cityCount=28, rivalDifficulty='normal', auto=False,
                    gaugeThresholdDays=2, rumorFillRatio=0.7, tensionDays=2, warDays=1, postwarDays=1,
                    rawSha256=sha256(raw).hexdigest(), dllSha256=sha256(dll).hexdigest(),
                    balanceSha256=sha256(balance).hexdigest())
        def report(**change):
            return check.report(balance, dll, raw, json.dumps(meta | change), [7], [1, 2])
        self.assertIn('auto=false', report())
        for key in ['rawSha256', 'dllSha256', 'balanceSha256', 'warDays', 'gaugeThresholdDays', 'stops', 'seeds']:
            with self.subTest(key=key), self.assertRaises(ValueError):
                report(**{key: 'bad'})
        dll = None  # --verify만으로도 DLL 해시 형식은 필수
        self.assertIn('auto=false', report())
        for digest in [None, 0, '0'*63, '0'*65, 'g'*64, '0'*64+'\n']:
            with self.subTest(digest=digest), self.assertRaises(ValueError):
                report(dllSha256=digest)
        meta.pop('dllSha256')
        with self.assertRaises(ValueError):
            report()


if __name__ == '__main__':
    unittest.main()
