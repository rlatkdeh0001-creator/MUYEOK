"""표의 미측정·반올림 및 auto=false 원자료의 바이트 대조 회귀."""
from contextlib import contextmanager
from itertools import chain
import gzip
import json
import sys
import unittest
from unittest.mock import patch

import audit

sys.path.insert(0, str(audit.ROOT.parents[1] / 'tools/war/measure'))
from test_attack import check, evidence, run_case, scenario


class EvidenceTest(unittest.TestCase):
    def test_disabled_is_not_measured_zero(self):
        off = evidence(*scenario(auto=False)).splitlines()
        on = evidence(*scenario(auto=True)).splitlines()
        for realm in ('갑', '을'):
            missing = f'| 7 | {realm} | 미측정 | 미측정 | 0 | 0.000000000 |'
            zero = f'| 7 | {realm} | 0 | 0.000000000 | 0 | 0.000000000 |'
            self.assertIn(zero, on)
            self.assertNotIn(missing, on)
            self.assertEqual(off.count(missing), 1, realm)
            self.assertNotIn(zero, off)

    def test_years_decimal_midpoint(self):
        # 표시 단계만 시험한다. 10간격 합 16,803일 → 4.6675년.
        data, rows = scenario()
        snap, = run_case(data, rows)
        snap['day'] = 18000
        snap['starts']['a', 'b'] = [1 + i * 1680 for i in range(10)] + [16804]
        text = check.tables([snap], check.parse(json.dumps(data)), (18000,), {})
        for label in ('갑–을', '전체'):
            line, = (s for s in text.splitlines() if s.startswith(f'| {label} |'))
            self.assertEqual(line, f'| {label} | 10 | 1680.30 | 4.668 | 1680~1683 |')

    def test_original_streams(self):
        audit.disabled()

    def reject(self, mutate):
        # 실제 대조군의 맨 첫 행만 메모리에서 변조한다. 원본·행 수는 보존한다.
        real_open = gzip.open

        @contextmanager
        def altered(path):
            with real_open(path) as stream:
                if path.parent.name != 'off-90-0.04':
                    yield stream
                    return
                first = next(stream)
                changed = mutate(first)
                self.assertNotEqual(first, changed)
                self.assertEqual(json.loads(changed)['day'], 0)
                yield chain([changed], stream)

        with patch.object(audit.gzip, 'open', altered), self.assertRaises(ValueError):
            audit.disabled()

    def test_unexpected_adjacent_object(self):
        self.reject(lambda b: b.replace(b',"people":', b',"extra":{},"people":', 1))

    def test_duplicate_npc(self):
        def duplicate(b):
            return b.replace(b',"npc":', b[b.index(b',"npc":'):b.index(b',"people":')] + b',"npc":', 1)
        self.reject(duplicate)

    def test_boolean_is_not_numeric_zero(self):
        self.reject(lambda b: b.replace(b'"raw":0', b'"raw":false', 1))

    def test_non_npc_bytes_must_match(self):
        self.reject(lambda b: b.replace(b'"day":0', b'"day":0.0', 1))


if __name__ == '__main__':
    unittest.main()
