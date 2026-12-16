"""한쪽 전운 검산 회귀. 실측 파일이나 게임을 읽지 않고 합성 JSON만 재생한다."""
import gzip
import json
import re
import unittest
from copy import deepcopy
from decimal import Decimal
from hashlib import sha256

import check
from test_check import idle


def scenario(days=1, *, auto=True, share=1, links=('ab',)):
    data, rows = idle(days)
    data['war_cycle'].update(auto=auto, npc_gauge_share=share, empire_offense_debuff=0.5,
                             initial_alliances=[])
    ids = sorted(set('ab' + ''.join(links)))
    cities = {r: 'kornfeld' if r == 'a' else r+'1' for r in ids}
    data['cities'] = {city: dict(realm=r) for r, city in cities.items()}
    data['realms'].update({r: r for r in ids if r not in data['realms']})
    data['travel']['links'] = [dict(a=cities[a], b=cities[b], tier='dirt') for a, b in links]
    for row in rows:
        row['borders'] = [sorted(link) for link in links]
        row['states'] = {r: dict(food=0, threshold=10, need=5, rumor=False) for r in ids}
        row['npc'] = {r: dict(raw=0, credited=0) for r in ids}
    return data, rows


def trace(rows):
    # JSON 숫자 토큰을 double 변환 없이 넣어 10^-9 차이를 보존한다.
    text = ''.join(json.dumps(r, default=lambda n: 'DECIMAL:'+str(n)) + '\n' for r in rows)
    return gzip.compress(re.sub(r'"DECIMAL:([0-9.Ee+-]+)"', r'\1', text).encode())


def run_case(data, rows, stops=None, seeds=(7,)):
    return check.replay(trace(rows), check.parse(json.dumps(data)), seeds, stops or (rows[-1]['day'],))


def evidence(data, rows, **changes):
    data = deepcopy(data)
    data['cities'].update({f'x{i}': {'realm': 'a'} for i in range(26)})
    data['map'] = {'cities': {k: [i*150, 0] for i, k in enumerate(data['cities'])}}
    data['time'] = {'game_days_per_month': 30}
    raw, balance, dll = trace(rows), json.dumps(data).encode(), b'synthetic'
    w = data['war_cycle']
    meta = dict(seeds=[7], stops=[1], cityCount=28, rivalDifficulty='normal', auto=w['auto'],
                gaugeThresholdDays=2, rumorFillRatio=0.7, tensionDays=2, warDays=1, postwarDays=1,
                rawSha256=sha256(raw).hexdigest(), dllSha256=sha256(dll).hexdigest(),
                balanceSha256=sha256(balance).hexdigest())
    for key, name in [('npc_gauge_share', 'npcGaugeShare'), ('empire_offense_debuff', 'empireOffenseDebuff')]:
        if key in w:
            meta[name] = w[key]
    return check.report(balance, dll, raw, json.dumps(meta | changes), [7], [1])


class NpcTest(unittest.TestCase):
    def test_manifest_requires_both_decimal_rules_and_exact_keys(self):
        data, rows = scenario(auto=False)
        data['war_cycle']['empire_offense_debuff'] = 0
        self.assertIn('auto=false', evidence(data, rows))
        for change in [dict(npcGaugeShare=True), dict(empireOffenseDebuff=False),
                       dict(npcGaugeShare=0), dict(empireOffenseDebuff=0.1), dict(extra=0)]:
            with self.subTest(change=change), self.assertRaises(ValueError):
                evidence(data, rows, **change)
        for key in ('npc_gauge_share', 'empire_offense_debuff'):
            for value in (None, True, '0.1', -0.001, 1.01, 1e-29):
                bad = deepcopy(data)
                bad['war_cycle'][key] = value
                with self.subTest(key=key, value=value), self.assertRaises(ValueError):
                    evidence(bad, rows)
            bad = deepcopy(data)
            del bad['war_cycle'][key]
            with self.subTest(key=key), self.assertRaises(ValueError):
                run_case(bad, rows)

    def test_extended_raw_crosses_midpoint_without_decimal_round_trip(self):
        data, rows = scenario(share=0.1)
        row = rows[1]
        raw = Decimal('50.0000000050000000000000000000040000000000005')
        row['npc']['a'].update(raw=raw, wide=True, credited=5.000000001)
        row['states']['a'].update(food=5.000000001)
        snap, = run_case(data, rows)
        self.assertEqual(snap['npc_raw']['a'], raw)
        self.assertEqual(snap['npc_credit']['a'], Decimal('5.000000001'))
        for change in (dict(wide=False), dict(wide=1), dict(raw=50), dict(credited=5),
                       dict(raw=Decimal('1e-325')), dict(raw=True), dict(raw=-50)):
            bad = deepcopy(rows)
            bad[1]['npc']['a'].update(change)
            with self.subTest(change=change), self.assertRaises(ValueError):
                run_case(data, bad)
        del row['npc']['a']['wide']
        with self.assertRaises(ValueError):
            run_case(data, rows)

    def test_wide_raw_table_retains_smallest_positive_import(self):
        data, rows = scenario(share=0)
        for raw in (Decimal('5e-324'), Decimal('1.' + '0' * 323 + '5')):
            rows[1]['npc']['a'].update(raw=raw, wide=True)
            self.assertIn('| 7 | 갑 | ' + format(raw, 'f') + ' |', evidence(data, rows))
        for invalid in (0, -1, 1, Decimal('1e-324'), Decimal('2e-325'), Decimal('1e310')):
            rows[1]['npc']['a']['raw'] = invalid
            with self.subTest(raw=invalid), self.assertRaises(ValueError):
                run_case(data, rows)

    def test_npc_mandatory_including_inactive_days(self):
        for auto in (False, True):
            data, rows = scenario(auto=auto, share=0)
            run_case(data, rows)
            for edit in [lambda t: t[0].pop('npc'), lambda t: t[1]['npc'].pop('b'),
                         lambda t: t[1]['npc'].update(unused=dict(raw=0, credited=0)),
                         lambda t: t[0]['npc']['a'].update(raw=1), lambda t: t[1]['npc']['a'].pop('raw'),
                         lambda t: t[1]['npc']['b'].update(credited=False),
                         lambda t: t[1]['npc']['b'].update(raw=True), lambda t: t[1]['npc']['a'].update(raw=-1),
                         lambda t: t[1]['npc']['a'].update(raw=1e-29),
                         lambda t: t[1]['npc']['a'].update(credited=1),
                         lambda t: t[1]['npc']['a'].update(raw=2**96)]:
                bad = deepcopy(rows)
                edit(bad)
                with self.subTest(auto=auto, edit=edit), self.assertRaises(ValueError):
                    run_case(data, bad)
            rows[1]['npc']['b']['raw'] = 2
            if auto:
                run_case(data, rows)
            else:
                with self.assertRaises(ValueError):
                    run_case(data, rows)

    def test_round_even_before_integer_sale_and_decimal_gauge(self):
        data, rows = scenario(share=0.5)
        row = rows[1]
        row['npc'] = {'a': dict(raw=2.000000001, credited=1), 'b': dict(raw=1.000000003, credited=0.500000002)}
        row['states']['a'].update(food=1)
        row['sales'] = [dict(seq=1, company='r', city='b1', units=7, credited=True, food=7.500000002, rumor=True)]
        row['states']['b'].update(food=7.500000002, rumor=True)
        snap, = run_case(data, rows)
        self.assertEqual(snap['states']['b']['food'], Decimal('7.500000002'))
        self.assertEqual(snap['credited']['b', 'r'], 7)
        for edit in [lambda r: r['npc']['b'].update(credited=0.500000001),
                     lambda r: r['npc']['a'].update(raw=2.000000003),
                     lambda r: r['sales'][0].update(food=7.5000000021),
                     lambda r: r['states']['b'].update(food=7.5000000021),
                     lambda r: r['states']['a'].update(food=True),
                     lambda r: r['sales'][0].update(units=7.5)]:
            bad = deepcopy(rows)
            edit(bad[1])
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                run_case(data, bad)

    def test_reject_v2_evidence_without_new_balance(self):
        data, rows = idle(1)
        rows[1]['npc'] = {'a': dict(raw=99, credited=99)}
        with self.assertRaises(ValueError):
            run_case(data, rows)

    def test_direct_collection_does_not_bypass_npc_checks(self):
        data, rows = scenario()
        rules = check.parse(json.dumps(data))
        inflow(rows[1], 'a', 3)
        check.collect(iter(rows), rules, 7, (1,))
        rows[1]['npc']['a']['raw'] = 2
        with self.assertRaises(ValueError):
            check.collect(iter(rows), rules, 7, (1,))

    def test_manifest_cannot_substitute_boolean_for_number(self):
        data, rows = scenario()
        for edit in [dict(auto=1), dict(warDays=True), dict(stops=[True])]:
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                evidence(data, rows, **edit)


def war(attacker, defender, attack_fill=1, defense_fill=0, phase='Tension', left=2):
    a, b = sorted((attacker, defender))
    return dict(a=a, b=b, phase=phase, left=left,
                opening=dict(attacker=attacker, defender=defender, attackerFill=attack_fill,
                             defenderFill=defense_fill, kind='attack'))


def inflow(row, realm, units, rumor=False):
    row['npc'][realm].update(raw=units, credited=units)
    row['states'][realm].update(food=units, rumor=rumor)


def phases():
    data, rows = scenario(5, links=('ab', 'bc'))
    # D1 NPC로 을→갑. 매칭 뒤 병이 판매로 차도 D4까지 이웃 을은 바쁘다.
    inflow(rows[1], 'b', 12)
    inflow(rows[1], 'a', 4)
    inflow(rows[1], 'c', 5)  # 매칭 때 병 0.5 > 갑 0.4, 판매 후 1.0
    rows[1]['sales'] = [dict(seq=1, city='b1', company='r', units=2, credited=False, food=12, rumor=False),
                        dict(seq=2, city='c1', company='r', units=5, credited=True, food=10, rumor=True)]
    for day, (phase, left) in enumerate([('Tension', 2), ('Tension', 1), ('War', 1), ('Postwar', 1)], 1):
        row = rows[day]
        row['wars'] = [war('b', 'a', 1.2, 0.4, phase, left)]
        row['states']['c'].update(food=10, rumor=True)
        if day > 1:
            row['states']['b'].update(need=10, threshold=20)
        if day < 4:
            row['states']['a']['food'], row['states']['b']['food'] = 4, 12
    for row in rows[2:]:
        for r in 'ab':
            row['npc'][r]['raw'] = 3
    # D5 전후 종료 직후 병→을. 오늘 NPC는 갑·을 모두 미적립, 상단은 갑만 적립.
    rows[5]['wars'] = [war('c', 'b')]
    rows[5]['states']['c'].update(food=10)
    rows[5]['states']['a'].update(food=7, rumor=True)
    rows[5]['sales'] = [dict(seq=1, city='kornfeld', company='r', units=7, credited=True, food=7, rumor=True)]
    return data, rows


class RealmCapTest(unittest.TestCase):
    def test_npc_partial_then_full_rejects_uncapped_history(self):
        data, rows = scenario(days=3)
        data['war_cycle']['initial_alliances'] = [['a', 'b']]
        raw, cap = 5_000_000_000_000_000_000, 9_223_372_034_707_292_160
        for row, credit in zip(rows[1:], (raw, 4_223_372_034_707_292_160, 0)):
            row['npc']['a'].update(raw=raw, credited=credit)
            row['states']['a'].update(food=raw if row['day'] == 1 else cap, rumor=True)
        with self.subTest(history='capped'):
            snap, = run_case(data, rows)
            self.assertEqual((snap['npc_raw']['a'], snap['npc_credit']['a']), (3 * raw, cap))
        for row in rows[2:]:
            row['npc']['a']['credited'] = raw
            row['states']['a']['food'] = row['day'] * raw
        with self.subTest(history='uncapped'), self.assertRaises(ValueError):
            run_case(data, rows)

    def test_sales_use_remaining_fraction_then_stop_crediting(self):
        data, rows = scenario(days=2)
        data['war_cycle']['initial_alliances'] = [['a', 'b']]
        cap = 9_223_372_034_707_292_160
        inflow(rows[1], 'a', Decimal('9223372034707292157.499999999'), rumor=True)
        rows[1]['sales'] = [
            dict(seq=1, company='r', city='kornfeld', units=2, credited=True,
                 food=Decimal('9223372034707292159.499999999'), rumor=True),
            dict(seq=2, company='r', city='kornfeld', units=3, credited=True, food=cap, rumor=True),
            dict(seq=3, company='r', city='kornfeld', units=1, credited=False, food=cap, rumor=True)]
        rows[1]['states']['a']['food'] = cap
        rows[2]['npc']['a']['raw'] = 1
        rows[2]['states']['a'].update(food=cap, rumor=True)
        snap, = run_case(data, rows)
        self.assertEqual(snap['sold']['a', 'r'], 6)
        self.assertEqual(snap['credited']['a', 'r'], Decimal('2.500000001'))
        text = check.tables([snap], check.parse(json.dumps(data)), (2,), {})
        self.assertIn('| 7 | 갑 | r | 6 | 3.000000 | 2.500000001 | 1.250000 |', text)
        for index, change in [(1, dict(credited=False)), (2, dict(credited=True)), (1, dict(food=cap-1))]:
            bad = deepcopy(rows)
            bad[1]['sales'][index].update(change)
            with self.subTest(index=index, change=change), self.assertRaises(ValueError):
                run_case(data, bad)

    def test_sales_integer_remainder_and_npc_already_at_cap(self):
        data, rows = scenario()
        data['war_cycle']['initial_alliances'] = [['a', 'b']]
        cap = 9_223_372_034_707_292_160
        inflow(rows[1], 'a', cap, rumor=True)
        inflow(rows[1], 'b', cap-1, rumor=True)
        rows[1]['sales'] = [dict(seq=1, company='r', city='kornfeld', units=2, credited=False, food=cap, rumor=True),
                            dict(seq=2, company='r', city='b1', units=2, credited=True, food=cap, rumor=True)]
        rows[1]['states']['b']['food'] = cap
        text = evidence(data, rows)
        self.assertIn('| 7 | 갑 | r | 2 | 2.000000 | 0 | 0.000000 |', text)
        self.assertIn('| 7 | 을 | r | 2 | 2.000000 | 1 | 1.000000 |', text)


class AttackTest(unittest.TestCase):
    def test_equal_zero_and_normalized_fill_across_different_population_products(self):
        data, rows = scenario(links=('ab', 'bc'))
        data['goods'] = {'grain': {'class': 'food', 'category': 1}}
        data['food_rule'] = dict(classes=['food'])
        data['population'] = dict(need_by_category={'1': dict(pop=100)}, need_per_group=dict(per_decade=5))
        # 10² 대 10. 인구에서 계산한 정확한 비율은 0:0, 1/2:1/2, 1:1이다.
        for city, pop in [('kornfeld', 1000), ('b1', 100), ('c1', 100)]:
            data['cities'][city]['pop'] = pop
        for row in rows:
            row['people'] = dict(kornfeld=1000, b1=100, c1=100)
            row['states']['a'].update(need=10, threshold=20)
        for a, b, c, winner, hint in [(0, 10, 0, war('b', 'a'), False),
                                      (10, 10, 5, war('b', 'a', 1, 0.5), False),
                                      (20, 0, 10, war('a', 'b'), True)]:
            for r, value in zip('abc', (a, b, c)):
                inflow(rows[1], r, value, r == 'c' and hint)
            rows[1]['wars'] = [winner]
            with self.subTest(a=a):
                run_case(data, rows)
                rows[1]['wars'] = [war('c', 'b') if hint else war('b', 'c', 1, c/10)]
                rows[1]['states']['a']['rumor'] = hint
                rows[1]['states']['c']['rumor'] = False
                with self.assertRaises(ValueError):
                    run_case(data, rows)

    def test_busy_raw_reset_release_and_new_target(self):
        data, rows = phases()
        snap, = run_case(data, rows)
        self.assertEqual(snap['starts'], {('a', 'b'): [1], ('b', 'c'): [5]})
        self.assertEqual(snap['entries']['a', 'b'], [3])
        self.assertEqual((snap['npc_raw']['b'], snap['npc_credit']['b']), (24, 12))
        self.assertEqual(snap['rumors'], {'a': [5], 'b': [], 'c': [1]})
        for edit in [lambda t: t[1]['sales'][0].update(credited=True),
                     lambda t: t[2]['npc']['b'].update(credited=3),
                     lambda t: t[3]['states']['b'].update(food=0),
                     lambda t: t[4]['states']['a'].update(food=4),
                     lambda t: t[4]['npc']['a'].update(credited=3),
                     lambda t: t[5]['npc']['a'].update(credited=3),
                     lambda t: t[5]['wars'].clear(), lambda t: t[3]['wars'][0].update(left=2)]:
            bad = deepcopy(rows)
            edit(bad)
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                run_case(data, bad)

    def test_opening_required_and_unchanged_through_postwar(self):
        data, rows = phases()
        run_case(data, rows)
        for day, change in [(1, dict(attacker='a', defender='b')), (1, dict(kind='reconquest')),
                            (1, dict(defenderFill=0.5)), (1, dict(attackerFill=0.5)), (1, dict(extra=0)),
                            (2, dict(attackerFill=0.6)), (3, dict(defenderFill=0.400000000000001)),
                            (4, dict(attackerFill=0)), (5, dict(attackerFill=True)),
                            (5, dict(defenderFill=False)), (5, dict(defenderFill=-1e-20))]:
            bad = deepcopy(rows)
            bad[day]['wars'][0]['opening'].update(change)
            with self.subTest(day=day, change=change), self.assertRaises(ValueError):
                run_case(data, bad)
        for day in range(1, 6):
            bad = deepcopy(rows)
            del bad[day]['wars'][0]['opening']
            with self.subTest(day=day), self.assertRaises(ValueError):
                run_case(data, bad)

    def test_attacker_diagnostic_below_one_is_never_valid(self):
        data, rows = scenario()
        inflow(rows[1], 'a', 10)
        rows[1]['wars'] = [war('a', 'b', 0.99999999999999)]
        with self.assertRaises(ValueError):
            run_case(data, rows)

    def test_full_attacker_tie_not_undirected_pair(self):
        data, rows = scenario()
        for r in 'ab':
            inflow(rows[1], r, 10)
        rows[1]['wars'] = [war('b', 'a', 1, 1)]
        with self.assertRaises(ValueError):
            run_case(data, rows)
        rows[1]['wars'] = [war('a', 'b', 1, 1)]
        run_case(data, rows)

    def test_allies_zero_fill_tie_and_consumed_neighbor(self):
        data, rows = scenario(links=('ad', 'ab', 'ac', 'ec', 'ef'))
        data['war_cycle']['initial_alliances'] = [['b', 'a'], ['unused', 'a']]
        row = rows[1]
        inflow(row, 'a', 20)
        inflow(row, 'e', 15)
        inflow(row, 'f', 1)
        row['states']['d'].update(need=15, threshold=30)
        row['wars'] = [war('e', 'f', 1.5, 0.1), war('a', 'c', 2)]
        snap, = run_case(data, rows)
        self.assertEqual(snap['starts']['a', 'c'], [1])
        self.assertEqual(snap['starts']['e', 'f'], [1])
        for wrong in [[war('a', 'b', 2), war('e', 'c', 1.5)], [war('a', 'd', 2), war('e', 'c', 1.5)],
                      [war('e', 'c', 1.5), war('a', 'c', 2)], [war('a', 'c', 2)], [war('a', 'f', 2, 0.1)]]:
            row['wars'] = wrong
            with self.subTest(wrong=wrong), self.assertRaises(ValueError):
                run_case(data, rows)

    def test_only_ally_keeps_full_gauge(self):
        data, rows = scenario()
        data['war_cycle']['initial_alliances'] = [['a', 'b']]
        for r in 'ab':
            inflow(rows[1], r, 10, rumor=True)
        snap, = run_case(data, rows)
        self.assertEqual(snap['starts']['a', 'b'], [])
        self.assertEqual(snap['rumors']['a'], [1])

    def test_midday_vs_market_tick_border(self):
        data, rows = scenario()
        data['travel']['links'][0]['tier'] = 'none'
        data['travel']['progression']['open_passages'] = 1
        rows[0].update(borders=[], passages=[dict(a='kornfeld', b='b1', count=0)])
        rows[1]['openings'] = [dict(a='kornfeld', b='b1', day=0, tier='dirt')]
        inflow(rows[1], 'a', 10)
        rows[1]['wars'] = [war('a', 'b')]
        run_case(data, rows)
        rows[1]['openings'][0]['day'] = 1
        with self.assertRaises(ValueError):
            run_case(data, rows)
        rows[1]['wars'].clear()
        rows[1]['states']['a']['rumor'] = True
        run_case(data, rows)

    def test_growth_precedes_matching_and_sales_follow_it(self):
        data, rows = scenario(2)
        data['goods'] = {'grain': {'class': 'food', 'category': 1}}
        data['food_rule'] = dict(classes=['food'])
        data['population'] = dict(need_by_category={'1': dict(pop=100)}, need_per_group=dict(per_decade=5))
        for city in data['cities'].values():
            city['pop'] = 100
        for row in rows:
            row['people'] = dict(kornfeld=100, b1=100)
        rows[1]['people']['kornfeld'] = 1000
        inflow(rows[1], 'a', 10)
        rows[1]['states']['a'].update(need=10, threshold=20)
        rows[1]['sales'] = [dict(seq=1, city='b1', company='r', units=10, credited=True, food=10, rumor=True)]
        rows[1]['states']['b'].update(food=10, rumor=True)
        rows[2]['states']['a'].update(food=10, need=5.00000000000005, threshold=10.0000000000001)
        rows[2]['states']['b'].update(food=10)
        rows[2]['wars'] = [war('a', 'b', 1, 1)]
        snap, = run_case(data, rows)
        self.assertEqual(snap['starts']['a', 'b'], [2])
        rows[2]['wars'] = [war('b', 'a', 1, 1)]
        with self.assertRaises(ValueError):
            run_case(data, rows)

    def test_nano_boundaries_and_ranking_with_equal_double_diagnostics(self):
        # 전운·70% 직전, 공격·방어 우선순위 모두 double로는 경계와 같아 보인다.
        n, step = 10**12, Decimal('0.000000001')
        for a, b, c, expected, hints in [
                (n-step, 0, 0, [], 'a'), (n, 0, 0, [war('a', 'b')], ''),
                (n*7//10-step, 0, 0, [], ''), (n*7//10, 0, 0, [], 'a'),
                (n, 0, n+step, [war('c', 'b')], 'a'), (n, 0, n, [war('a', 'b')], 'c'),
                (n//2, n, n//2-step, [war('b', 'c', 1, 0.5)], ''),
                (n//2, n, n//2, [war('b', 'a', 1, 0.5)], '')]:
            data, rows = scenario(links=('ab', 'bc'))
            for r, value in zip('abc', (a, b, c)):
                inflow(rows[1], r, value, r in hints)
                rows[1]['states'][r].update(need=n//2, threshold=n)
            rows[1]['wars'] = expected
            with self.subTest(a=a, b=b, c=c):
                run_case(data, rows)
                if expected:
                    rows[1]['wars'] = []
                else:
                    rows[1]['states']['a']['rumor'] = 'a' not in hints
                with self.assertRaises(ValueError):
                    run_case(data, rows)


class TableTest(unittest.TestCase):
    def test_npc_roles_and_legacy_columns_at_each_stop(self):
        data, rows = phases()
        rows[1]['snapshot'] = deepcopy(rows[0]['snapshot'])
        rows[1]['snapshot']['rivals']['r']['day'] = 1
        snaps = run_case(data, rows, (1, 5))
        text = check.tables(snaps, check.parse(json.dumps(data)), (1, 5), {})
        for fragment in ['npc_gauge_share=1', 'empire_offense_debuff=0.5',
                         'NPC 원유입 | 원유입/일 | NPC 적립 | 적립/일',
                         '| 7 | 을 | 12 | 12.000000000 | 12 | 12.000000000 |',
                         '| 7 | 을 | 24 | 4.800000000 | 12 | 2.400000000 |',
                         '전운 시작일 | 공격국 | 방어국 | 공격 채움 | 방어 채움 | 종류',
                         '| 7 | 1 | 을 | 갑 | 1.2 | 0.4 | attack |',
                         '나라 | 전운 수 | 공격 수 | 방어 수 | 전운 시작일 | 전운 간격(일)',
                         '| 7 | 을 | 1 | 1 | 0 | 1 | — |', '| 7 | 을 | 2 | 1 | 1 | 1, 5 | 4 |',
                         '| 7 | 갑–을 | 0 | 1 | 1 | 3 | 1 | — |',
                         '| 7 | 갑 | 5.000 | 10.000 | 7 | 5 | — |',
                         '| 7 | 을 | r | 2 | 0.400000 | 0 | 0.000000 |',
                         '| 7 | r | 1000 | 500 | 아니오 | 1 | 0 | 1 |']:
            with self.subTest(fragment=fragment):
                self.assertIn(fragment, text)
        self.assertEqual(text.count('| 7 | 5 | c | 을 | 1 | 0 | attack |'), 1)
        self.assertNotIn('도시 없음', text)

    def test_decimal_totals_and_no_starts(self):
        data, rows = scenario(share=0.5)
        rows[1]['npc']['b'].update(raw=1.000000003, credited=0.500000002)
        rows[1]['states']['b'].update(food=0.500000002)
        text = evidence(data, rows)
        self.assertIn('| 7 | 을 | 1.000000003 | 1.000000003 | 0.500000002 | 0.500000002 |', text)
        self.assertIn('| 7 | 을 | 0 | 0 | 0 | 미발생 | — |', text)


if __name__ == '__main__':
    unittest.main()
