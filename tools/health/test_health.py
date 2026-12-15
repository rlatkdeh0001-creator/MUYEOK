"""Unmeasured tests; no simulator, file writes or lock required."""
from decimal import Decimal
import unittest

import health


class HealthTest(unittest.TestCase):
    def test_reference_is_not_candidate(self):
        self.assertEqual(health.SEEDS, (2026, 2529, 7, 42, 12345))
        cfg = health.exp2.load(health.HERE.parents[1] / 'game/tests/fixtures/road-28.json')
        self.assertEqual(health.fronts(cfg), {
            'aquitania': ['beaumarche', 'bergstadt', 'eisenburg', 'lamarche', 'montroche', 'torburg', 'weidenfeld'],
            'morkia': ['kornfeld', 'tamast']})
        cfg['travel']['links'] = [x for x in cfg['travel']['links'] if x['tier'] == 'none']
        self.assertEqual(health.fronts(cfg), {'aquitania': [], 'morkia': []})

    def test_mean_minimum_and_missing_trip(self):
        self.assertEqual(health.stats([7, -3, 0, 5, 1]), '2.00 / -3.00')
        self.assertEqual(health.stats([None, Decimal('1.25'), 3]), '2.12 / 1.25 (2/3)')
        self.assertEqual(health.stats([None]), '—')


if __name__ == '__main__':
    unittest.main()
