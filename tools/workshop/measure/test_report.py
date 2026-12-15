"""Synthetic verifier fixtures only. No game assembly, simulation or measured files."""
import hashlib
import json
import tempfile
import unittest
from decimal import Decimal as D
from pathlib import Path

import report as r


class Checks(unittest.TestCase):
    def test_strict_json(self):
        self.assertEqual(r.load(b'{"v":0.1234567890123456789}')["v"], D("0.1234567890123456789"))
        for bad in (b'{"a":[{"x":null,"x":1}]}', b'[NaN]', b'[Infinity]'):
            with self.assertRaises(ValueError):
                r.load(bad)

    def test_line(self):
        line = dict(target=[2, 2, 3, 3], made=[D('1.9999999999999'), 0, 1, 3])
        sums = dict(target=10, made=D('5.9999999999999'), shortDays=2, zeroDays=1)
        r.production(line, 4, sums)
        for k in sums:
            with self.assertRaises(ValueError):
                r.production(line, 4, sums | {k: sums[k] + 1})
        with self.assertRaises(ValueError):
            r.production(line | {'made': [3, 0, 0, 3]}, 4, sums)


def fixture():
    cities = ['tiel', 'mittelfeld', 'waldheim'] + [f'city{i}' for i in range(25)]
    runs = []
    for mode in ('idle', 'route'):
        for seed in (2026, 2529, 7, 42, 12345):
            active = mode == 'route'
            cash = 1_000_000
            ledger, snapshots = [], []

            def entry(at, kind, city, good, units, amount):
                nonlocal cash
                cash += amount
                ledger.append(dict(at=at, kind=kind, city=city, good=good, units=units, amount=amount, cash=cash))

            if active:
                entry(0, 'buy', 'mittelfeld', 'barley', 30, -60)
                entry(0, 'buy', 'mittelfeld', 'woad', 3, -9)
                entry(9, 'sell', 'tiel', 'woad', 3, 12)
                entry(10, 'buy', 'tiel', 'grain', 1, -4)
            else:
                entry(1, 'forced_food', 'mittelfeld', 'grain', 1, -2)
            for day in (360, 720):
                if active and day == 720:
                    entry(D('360.1'), 'buy', 'mittelfeld', 'woad', 1, -3)
                held = int(active and day == 720)
                book = dict(sales=12, purchases=9+3*held, food=4, net=-1-3*held) if active else dict.fromkeys(('sales', 'purchases', 'food', 'net'), 0)
                totals = {k: dict(target=day, made=day, shortDays=0, zeroDays=0) for k in r.LINES}
                snapshots.append(dict(days=day, totals=totals, gauges=dict.fromkeys(cities, day), gaugeTotal=28*day,
                                      ledgerCount=len(ledger), cash=cash, autoLaps=int(active), book=book,
                                      held=held, heldCost=3*held, encounters=0, hungryDays=0,
                                      bought=3*int(active)+held, sold=3*int(active), dropped=0))
            lines = {k: dict(target=[1]*720, made=[1]*720) for k in r.LINES}
            runs.append(dict(seed=seed, mode=mode, startCash=1_000_000, power=20, capacity=72,
                             startGauges=dict.fromkeys(cities, 0), lines=lines, ledger=ledger, snapshots=snapshots))
    return dict(schema=1, inputSha256='1'*64, dllSha256='2'*64, cities=cities, runs=runs)


class Matrix(unittest.TestCase):
    def test_reconcile_open_cargo(self):
        rows = r.validate(fixture())
        self.assertEqual(len(rows), 20)
        self.assertEqual(rows['idle', 2026, 360]['net'], -2)
        self.assertEqual(rows['route', 2026, 360]['net'], -61)
        self.assertEqual(rows['route', 2026, 720]['net'], -64)
        self.assertEqual(rows['route', 2026, 720]['food'], 64)

    def test_reject(self):
        for mutate in (lambda d, run, snap: d.update(dllSha256='bad'),
                       lambda d, run, snap: run.update(seed=2529),
                       lambda d, run, snap: d['runs'].pop(),
                       lambda d, run, snap: snap.update(days=720),
                       lambda d, run, snap: run['lines']['tiel/craft']['made'].pop(),
                       lambda d, run, snap: snap.update(gaugeTotal=0),
                       lambda d, run, snap: snap['book'].update(food=64),
                       lambda d, run, snap: run['ledger'][2].update(city='mittelfeld'),
                       lambda d, run, snap: run['ledger'][2].update(units=0, amount=0),
                       lambda d, run, snap: snap.update(cash=0),
                       lambda d, run, snap: snap.update(bought=4),
                       lambda d, run, snap: run['ledger'][2].update(units=2),
                       lambda d, run, snap: snap.update(held=0, heldCost=0, sold=2) or run['ledger'][2].update(units=2),
                       lambda d, run, snap: snap.update(ledgerCount=5)):
            d = fixture()
            run = d['runs'][5]
            mutate(d, run, run['snapshots'][0])
            with self.subTest(mutate=mutate), self.assertRaises(ValueError):
                r.validate(d)


    def test_binary64_shortage(self):
        line = dict(target=[9], made=[D('8.999999999991')])
        sums = dict(target=9, made=line['made'][0], shortDays=1, zeroDays=0)
        self.assertEqual(r.production(line, 1, sums)['shortDays'], 1)
        with self.assertRaises(ValueError):
            r.production(line, 1, sums | {'shortDays': 0})

    def test_counter_intervals(self):
        for field in ('hungryDays', 'encounters', 'autoLaps'):
            for first, last in ((2, 1), (361, 362), (1, 362)):
                d = fixture()
                a, b = d['runs'][5]['snapshots']
                a[field], b[field] = first, last
                with self.subTest(field=field, first=first, last=last), self.assertRaises(ValueError):
                    r.validate(d)

    def test_losses_between_snapshots(self):
        for case in ('reappeared', 'dropped decreased', 'new loss without drop', 'no encounter'):
            d = fixture()
            run = d['runs'][5]
            a, b = run['snapshots']
            a.update(dropped=1, encounters=1)
            b.update(dropped=1, encounters=1)
            if case == 'reappeared':
                run['ledger'][2]['units'] = 2
                a.update(sold=2)
                b.update(sold=2, held=2, heldCost=6)
            elif case == 'dropped decreased':
                b.update(dropped=0)
            elif case == 'new loss without drop':
                b.update(held=0, heldCost=0)
            else:
                b.update(dropped=2)
            with self.subTest(case=case), self.assertRaises(ValueError):
                r.validate(d)

    def test_held_cost_interval(self):
        for cost in (12, 1):  # no intervening sale or loss: full cost of the only new purchase
            d = fixture()
            d['runs'][5]['snapshots'][1].update(heldCost=cost)
            with self.subTest(cost=cost), self.assertRaises(ValueError):
                r.validate(d)

    def test_report_and_verify(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as tmp:
            p = Path(tmp)
            paths = [p/'before', p/'after', p/'table.md']
            evidence = []
            for i, file in enumerate(paths[:2]):
                d = fixture()
                for field in ('inputSha256', 'dllSha256'):
                    proof = p/(str(i) + field)
                    proof.write_bytes(json.dumps([field, i]).encode())
                    d[field] = hashlib.sha256(proof.read_bytes()).hexdigest()
                    evidence.append(proof)
                if i:
                    s = d['runs'][0]['snapshots'][0]
                    s['gauges']['tiel'] += 5
                    s['gaugeTotal'] += 5
                file.write_bytes(json.dumps(d, default=float).encode())
            args = [*map(str, paths), '--files', *map(str, evidence)]
            r.main(['report', *args])
            md = paths[2].read_text('utf-8')
            self.assertIn('360 → 361 (+1)', md)
            self.assertIn('360 → 365 (+5)', md)
            r.main(['verify', *args])
            with self.assertRaises(FileExistsError):
                r.main(['report', *args])
            with self.assertRaises(ValueError):
                r.main(['verify', *args[:-1], args[-2]])
            wrong = p/'wrong.md'
            wrong.write_text(md + '!', encoding='utf-8')
            with self.assertRaises(ValueError):
                r.main(['verify', str(paths[0]), str(paths[1]), str(wrong)])


if __name__ == '__main__':
    unittest.main()
