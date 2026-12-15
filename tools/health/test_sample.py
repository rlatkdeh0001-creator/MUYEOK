"""Check a 733b52c integration sample already measured inside bench_lock."""
import json
from pathlib import Path

import sys
import unittest

import health

fixture = dest = None


class Sample(unittest.TestCase):
    def test_snapshot(self):
        if not fixture or not dest:
            self.skipTest('supply --check road-28.json before.2026.json')
        source = Path(fixture).read_bytes()
        result = health.exp2.load(dest)
        auto, rivals = health.check(source, result, 2026)
        arm = health.summarize(health.road.parse(source), [result], auto, rivals, (2026,))
        self.assertEqual(arm['live 720 쉬움']['파산 수'], '1/1' if rivals['live', 'easy', 2026, 720]['bankrupt'] else '0/1')
        self.assertIn('자동 360 T-Ta', arm)
        self.assertIn('제국 720', arm)
        self.assertIn('시험 20 720 최고', arm)
        self.assertIn('서부 전선', arm)
        self.assertIn('경로', arm['티엘–타마스트'])
        for group in ('auto', 'rivals', 'ledgers'):
            row = result[group].pop()
            with self.assertRaises(ValueError):
                health.check(source, result, 2026)
            result[group].append(row)
        result['ledgers'][0]['departures'][0]['km'] += 1
        with self.assertRaises(ValueError):
            health.check(source, result, 2026)
        result['ledgers'][0]['departures'][0]['km'] -= 1
        result['drive']['days'] += 1
        with self.assertRaises(ValueError):
            health.check(source, result, 2026)
        raw = json.loads(Path(dest).read_bytes())
        self.assertEqual(raw['drive']['path'], ['tiel', 'mittelfeld', 'kornfeld', 'tamast'])
        self.assertAlmostEqual(raw['drive']['days'], 30)
        self.assertEqual({k: len(v) for k, v in raw['fronts'].items()}, {'aquitania': 7, 'morkia': 2})
        self.assertEqual(len(raw['auto']), 28)
        self.assertEqual(len(raw['rivals']), 16)
        self.assertEqual(len(raw['ledgers']), 8)
        for group in ('auto', 'rivals'):
            self.assertEqual({r['seed'] for r in raw[group]}, {2026})
        for row in raw['rivals']:
            ledger = next(l for l in raw['ledgers'] if l['scenario'] == row['scenario'] and l['level'] == row['level'])
            trips = [e for e in ledger['entries'] if e['kind'] == 'trip' and e['day'] <= row['days']]
            self.assertEqual(len(trips), row['trips'])
            self.assertEqual(row['bankrupt'], any(e['kind'] == 'bankrupt' and e['day'] <= row['days'] for e in ledger['entries']))
            km = [d['km'] for d in ledger['departures'][:len(trips)]]
            self.assertAlmostEqual(row['meanKm'], sum(km) / len(km) if km else None)


if __name__ == '__main__':
    if len(sys.argv) != 4 or sys.argv[1] != '--check':
        sys.exit('test_sample.py --check road-28.json before.2026.json')
    fixture, dest = sys.argv[2:]
    unittest.main(argv=[sys.argv[0]], verbosity=2)
