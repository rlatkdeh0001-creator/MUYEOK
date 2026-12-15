"""비계측: 고정 건강검진 조회와 합성 단위 입력만 사용한다."""
import unittest
from decimal import Decimal as D
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace

import food


class FoodTest(unittest.TestCase):
    def test_table(self):
        # 합성 단위 표본. 두 번째 시드부터 일당 10, 한 노선만 파산.
        _, keys = food.control(food.HEALTH)
        arm = {k: dict(cashPerDay=0 if k[3] == 2026 else 10, hungryDays=2,
                       bankrupt=k[0] == 'T-Ta', passUnits=7, passCost=D('12.5'),
                       shares=[0, 1, 2, 3, 4, 5], usable=[0, 1, 2, 3, 4, 4]) for k in keys}
        table = food.table([arm, arm]).decode()
        self.assertIn('티엘–타마스트', table)
        self.assertIn('8.00 / 0.00 → 8.00 / 0.00', table)
        self.assertIn('5/35 → 5/35', table)
        self.assertIn('수익 우선 720', table)
        self.assertIn('12.50 → 12.50', table)

    def test_occupancy(self):
        # 첫 출발=100%, 30일 시점=50%, 60일 시점=0%. 0일 제외, 61일까지 관찰.
        slots = [72] + [36] * 30 + [0] * 30 + [9]
        self.assertEqual(food.shares(slots, 72), [100, 50, 50, 0, 25, D(108900) / (72 * 61)])

    def test_open_lap_and_pass(self):
        row = dict(startCash=100, cash=89, days=60, completeLapNet=-3, cargo=5, hungryDays=1)
        passing = dict(at=D('2.75'), city='b', good='grain', units=2, cost=5)
        obs = dict(capacity=72, slots=[10] * 60 + [5], usable=[9] * 60 + [4], hungryDays=1,
                   flows=dict(buy=-15, sell=8, forced_food=-1, inn_food=-2, interest=-1),
                   closed=dict(sales=8, purchases=10, food=1), current=dict(sales=0, purchases=0, food=7),
                   passes=[passing], passUnits=2, passCost=5)
        self.assertEqual(food.audit(row, obs, {'grain'}, False)['passCost'], 5)
        for key, value in [('current', obs['closed']), ('passCost', 6), ('passUnits', 1),
                           ('slots', obs['slots'][:-1]), ('usable', [11] * 61),
                           ('passes', [dict(passing, good='salt')]), ('hungryDays', 2)]:
            with self.subTest(key=key), self.assertRaises(ValueError):
                food.audit(row, dict(obs, **{key: value}), {'grain'}, False)
        with self.assertRaises(ValueError):
            food.audit(row, obs, {'grain'}, True)
        with self.assertRaises(ValueError):
            food.audit(dict(row, cash=90), obs, {'grain'}, False)

    def test_only_padding_changes(self):
        original = food.exp2.load(food.HEALTH / 'after.input.json')
        self.assertNotIn('provision_padding_days', original['auto_trade'])
        trade = dict(original['auto_trade'], provision_padding_days=2)
        candidate = dict(original, auto_trade=trade)
        food.check_inputs(original, candidate)
        for edited in [original, dict(candidate, auto_trade=dict(trade, provision_padding_days=3)),
                       dict(candidate, auto_trade=dict(trade, unlock_power=19)),
                       dict(candidate, goods={}), dict(candidate, unexpected=True)]:
            with self.assertRaisesRegex(ValueError, 'provision_padding_days'):
                food.check_inputs(original, edited)

    def test_preserve_iteration_order(self):
        original = food.exp2.load(food.HEALTH / 'after.input.json')
        candidate = original.copy()
        candidate['auto_trade'] = dict(original['auto_trade'], provision_padding_days=2)
        for section in ('cities', 'goods'):
            keys = list(candidate[section])
            keys[0], keys[1] = keys[1], keys[0]
            reordered = {key: candidate[section][key] for key in keys}
            with self.subTest(section=section), self.assertRaisesRegex(ValueError, 'provision_padding_days'):
                food.check_inputs(original, dict(candidate, **{section: reordered}))
        city = candidate['cities']['kornfeld']
        changed = dict(city, prod=dict(reversed(list(city['prod'].items()))))
        with self.assertRaisesRegex(ValueError, 'provision_padding_days'):
            food.check_inputs(original, dict(candidate, cities=dict(candidate['cities'], kornfeld=changed)))

    def test_input_types_and_insertion(self):
        original = food.exp2.load(food.HEALTH / 'after.input.json')
        entries = list(original['auto_trade'].items())
        for pos in range(len(entries) + 1):
            edited = original.copy()
            trade = dict(entries[:pos] + [('provision_padding_days', 2)] + entries[pos:])
            edited['auto_trade'] = trade
            food.check_inputs(original, edited)
            self.assertEqual(list(trade)[pos], 'provision_padding_days')
        for key, changed in [('tick_schedule', dict(original['tick_schedule'], enabled=0)),
                             ('auto_trade', dict(original['auto_trade'], provision_padding_days=D('2.0')))]:
            bad = original.copy()
            bad['auto_trade'] = dict(original['auto_trade'], provision_padding_days=2)
            bad[key] = changed
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, 'provision_padding_days'):
                food.check_inputs(original, bad)

    def test_duplicate_recipe_masks_order(self):
        # 일반 dict로 읽으면 첫 cloth의 위치에 마지막 값이 남아 순서 변경이 숨겨진다.
        source = food.HEALTH / 'after.input.json'
        text = source.read_text(encoding='utf-8').replace(
            '"auto_trade": {', '"auto_trade": {"provision_padding_days": 2,', 1)
        cloth = text.index('"cloth": {', text.index('"processing": {'))
        craft = text.index('"craft": {', cloth)
        lime = text.index('"lime": {', craft)
        changed = text[:cloth] + '"cloth": null,' + text[craft:lime] + text[cloth:craft] + text[lime:]
        with TemporaryDirectory() as tmp:
            out = Path(tmp)
            (out / 'before').mkdir()
            (out / 'before/input.json').write_bytes(source.read_bytes())
            (out / 'after').mkdir()
            candidate = out / 'after/input.json'
            candidate.write_bytes(changed.encode('utf-8'))
            # 같은 빌드를 지정해 중복을 놓쳐도 절대 측정을 실행하지 않는다.
            (out / 'manifest.json').write_bytes(b'{"before":"same","after":"same"}')
            for action in ('run', 'verify'):
                args = SimpleNamespace(action=action, health=food.HEALTH, out=out,
                                       before_input=source, after_input=candidate,
                                       before_dll=source, after_dll=source)
                with self.subTest(action=action), self.assertRaisesRegex(ValueError, 'duplicate JSON key: cloth'):
                    food.compare(args)

    def test_control(self):
        self.assertEqual(food.SEEDS, (2026, 2529, 7, 42, 12345))
        digest, rows = food.control(food.HEALTH)
        self.assertEqual(len(rows), 140)
        self.assertEqual(digest, '1a1487a8bc1490962cff038d43b767b706ca5745819b0369f7341cfbf5746806')
        raw = food.exp2.load(food.HEALTH / 'after.2026.json')
        raw['auto'].reverse()
        food.auto_rows(raw, 2026, rows)
        first = raw['auto'][0]
        first['legs'][0]['km'] += D('0.0000000000000001')
        with self.assertRaisesRegex(ValueError, 'health'):
            food.auto_rows(raw, 2026, rows)
        raw['auto'][0] = raw['auto'][1]
        with self.assertRaisesRegex(ValueError, 'duplicate'):
            food.auto_rows(raw, 2026, rows)
        raw['auto'].pop(0)
        with self.assertRaisesRegex(ValueError, 'grid'):
            food.auto_rows(raw, 2026, rows)


if __name__ == '__main__':
    unittest.main()
