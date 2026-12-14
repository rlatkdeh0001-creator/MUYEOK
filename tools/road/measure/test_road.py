"""Functional tests only: archived EXP2 or R1, no stopwatch/production run."""
import json
import os
from pathlib import Path
import subprocess
import unittest

HERE = Path(__file__).resolve().parent
DATA = HERE.parents[2] / 'balance-data/p0_economy.json'


def fixture():
    # In memory only. Never write or pass the modified fixture to Balance.Load.
    obj = json.loads(DATA.read_bytes())
    t = obj['travel']
    for k, v in [('gravel', 1.25), ('paved', 1.5), ('imperial', 2)]:
        t[k] = {'speed_mult': v}
    for r in t['links']:
        if (r['a'], r['b']) in [('tiel', 'westheim'), ('westheim', 'torburg'), ('torburg', 'lamarche')]:
            r['tier'] = 'gravel'
    return obj


class Inputs(unittest.TestCase):
    def test_exact_promotion(self):
        self.assertTrue((HERE / 'road.py').exists(), 'missing R1 generator')
        import road
        original = fixture()
        raw = json.dumps(original).encode()
        upgraded = json.loads(road.promote(raw))
        links = upgraded['travel']['links']
        self.assertEqual(sum(r['tier'] == 'imperial' for r in links), 36)
        self.assertEqual(sum(r['tier'] == 'none' for r in links), 31)
        for a, b in zip(original['travel']['links'], links, strict=True):
            self.assertEqual(b['tier'], 'none' if a['tier'] == 'none' else 'imperial')
            b['tier'] = a['tier']
        self.assertEqual(original, upgraded)

    def test_reject_wrong_inputs(self):
        import road
        for kind in ['speed', 'west', 'none', 'duplicate', 'survey']:
            obj = fixture()
            t = obj['travel']
            if kind == 'speed': t['imperial']['speed_mult'] = 1.5
            if kind == 'west': t['links'][0]['tier'], t['links'][25]['tier'] = 'gravel', 'dirt'
            if kind == 'none': t['links'][-1]['tier'] = 'dirt'
            if kind == 'duplicate': t['links'][-1] = t['links'][-2]
            if kind == 'survey': obj['routes_km'][0] = obj['routes_km'][1]
            with self.subTest(kind=kind), self.assertRaises(ValueError):
                road.promote(json.dumps(obj).encode())


class Validation(unittest.TestCase):
    def test_multileg_speed_and_distance(self):
        import road
        import mock_report
        for raw, data in mock_report.example(fixture()):
            road.check_rows(raw, data)
            drive = next(r for r in data['drives'] if not r['direct'] and len(r['path']) > 2)
            for key in ('days', 'km'):
                with self.subTest(field=key, tier=data['west']['tierDays']):
                    changed = [dict(r, **{key: 2 * r[key]}) if r is drive else r for r in data['drives']]
                    with self.assertRaisesRegex(ValueError, 'drive ' + key):
                        road.check_rows(raw, dict(data, drives=changed))

    def test_auto_contacts(self):
        import road
        self.assertTrue(hasattr(road, 'contacts'), 'missing contact audit')
        row = dict(encounters=3, avoided=2, won=0, lost=0, fled=3, potion=0)
        self.assertEqual(road.contacts(row), (5, 2, 3))
        with self.assertRaises(ValueError):
            road.contacts(dict(row, fled=2))

    def test_covered_west(self):
        import road
        row = dict(encounters=1, avoided=1, won=0, lost=0, fled=1, potion=0,
                   days=5, laps=0, cash=8, bankrupt=False)
        def event(day, avoided):
            return {'day': day, 'from': 'westheim', 'to': 'tiel', 'tier': 'imperial',
                    'rateBeforeTick': 2, 'monster': '소형 마물' if avoided else '대형 마물',
                    'avoided': avoided, 'outcome': 'monster_avoided' if avoided else 'fled'}
        west = dict(days=5, seed=2529, horizon=720, cash=8, laps=0, bankrupt=False,
                    policy='always_flee', power=20, tierDays={'imperial': 5}, events=[event(1, True), event(2, False)])
        road.audit_west(west, row, 'imperial', fixture())
        with self.assertRaises(ValueError):
            road.audit_west(dict(west, tierDays={'none': 1, 'imperial': 4}), row, 'imperial', fixture())
        with self.assertRaises(ValueError):
            road.audit_west(dict(west, events=[event(1, False), event(2, False)]), row, 'imperial', fixture())

    def test_independent_19(self):
        import road
        conditions = dict(city='kornfeld', seed=7, days=21600, level='normal', rivals=1,
                          playerCash=1000000, rivalCash=500, noise=False, events=False, growth=False,
                          monsters=True, schedule=False, offlineBatch=False, cargoMerge=False)
        timer = dict(conditions=conditions, elapsedDays=21600, seconds=20, horses=1, worldCities=28, build='Debug')
        timer['pass'] = False
        road.check_timer(timer, 1)
        with self.assertRaises(ValueError):
            road.check_timer(dict(timer, seconds=19), 1)
        with self.assertRaises(ValueError):
            road.check_timer(dict(timer, conditions=dict(conditions, seed=8)), 1)


class Table(unittest.TestCase):
    # In-memory contract examples. No generated data are written to the output directory.
    def test_table_and_coverage(self):
        import road
        self.assertTrue(hasattr(road, 'render'), 'missing R1 table')
        import mock_report
        start, imperial = mock_report.example(fixture())
        timer = dict(seconds=21, elapsedDays=21600, horses=1, **{'pass': False})
        raw, data = start
        data['rivals'].reverse()
        data['auto'].reverse()
        rows = [road.check_rows(*v) for v in [start, imperial]]
        text = road.render(rows, [timer, timer])
        for token in ['자갈길', '제국길', '자동 회피', '잡힘', '실주행', '현금 일당', '라이벌', '최고',
                      '19번', 'FAIL', '티엘', '베스트하임', 'K-T-S', 'T-Ta', '수익 우선']:
            self.assertIn(token, text)
        self.assertIn('고정 노선 마물 합계', text)
        self.assertEqual(text.count('|720|자동|7|'), 1)
        self.assertEqual(text.count('|360|수익 우선|7|'), 1)
        for name in ['drives', 'roundTrips', 'rivals', 'auto']:
            with self.subTest(name=name), self.assertRaises(ValueError):
                road.check_rows(raw, dict(data, **{name: data[name][1:]}))
        with self.assertRaises(ValueError):
            road.check_rows(imperial[0], data)
        data['rivals'][0]['rank'] = 9
        with self.assertRaises(ValueError):
            road.check_rows(raw, data)


class Runner(unittest.TestCase):
    def test_full_pair_replay_without_timer(self):
        import road
        import mock_report
        from unittest.mock import patch
        self.assertTrue(hasattr(road, 'run_pair'), 'missing paired CLI')
        # Simulated filesystem + child processes only. Do not touch the benchmark lock or filesystem.
        base = HERE / 'mock-not-on-disk'
        items = mock_report.example(fixture())
        store = {DATA: items[0][0], road.DLL: b'mock-dll'}
        calls = []
        def fake(cmd, **kwargs):
            dotnet, dll, op, src, *args = cmd
            self.assertEqual(args[-1], '--under-lock')
            calls.append(op)
            i = int(src.name.startswith('imperial'))
            self.assertEqual(store[src], items[i][0])
            if op == 'measure':
                store[args[0]] = json.dumps(items[i][1]).encode()
                return subprocess.CompletedProcess(cmd, 0)
            self.assertEqual(op, 'time19')
            conditions = dict(city='kornfeld', seed=7, days=21600, level='normal', rivals=1,
                              playerCash=1000000, rivalCash=500, noise=False, events=False, growth=False,
                              monsters=True, schedule=False, offlineBatch=False, cargoMerge=False)
            result = dict(seconds=20-i, conditions=conditions, build='Debug', worldCities=28,
                          elapsedDays=21600, horses=1, **{'pass': bool(i)})
            return subprocess.CompletedProcess(cmd, 1-i, json.dumps(result).encode())
        with patch.object(Path, 'read_bytes', lambda path: store[path]), patch.object(Path, 'mkdir'), \
                patch.object(road, 'write_new', store.__setitem__), patch.object(subprocess, 'run', fake):
            self.assertEqual(road.run_pair('mock', DATA, base), 1)
            self.assertEqual(calls, ['measure', 'measure', 'time19', 'time19'])
            self.assertEqual(road.report(base)[0].encode(), store[base / 'R1.md'])
            self.assertIn(b'FAIL', store[base / 'R1.md'])
            self.assertIn(b'PASS', store[base / 'R1.md'])
            store[base / 'imperial.input.json'] = store[DATA]
            with self.assertRaises(ValueError):
                road.report(base)


class Core(unittest.TestCase):
    def test_functional(self):
        import road
        self.assertTrue(road.DLL.exists(), 'missing R1 headless probe')
        proc = subprocess.run([os.getenv('DOTNET', 'D:/tools/dotnet/dotnet.exe'), road.DLL, 'selftest', DATA],
                              capture_output=True, encoding='utf-8', errors='replace', timeout=90)
        self.assertEqual(proc.returncode, 0, proc.stderr)
        self.assertEqual(proc.stdout.strip(), 'PASS travel / auto / encounter / avoidance / #19 config (untimed)')


if __name__ == '__main__':
    unittest.main()
