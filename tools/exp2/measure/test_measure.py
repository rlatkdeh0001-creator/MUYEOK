"""12-city regression against map-scale after.json. Never invokes the timer."""
import json
import os
import subprocess
import sys
import unittest
from decimal import Decimal
from pathlib import Path


def read(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"), parse_float=Decimal)


class Regression(unittest.TestCase):
    def collect(self, mode):
        path = output / (mode + ".json")
        if path.is_file():  # Shared within this run; destination must be new.
            return read(path)
        result = subprocess.run([os.getenv("DOTNET", "dotnet"), dll, mode, data, path],
                                capture_output=True, encoding="utf-8", errors="replace")
        self.assertEqual(result.returncode, 0, result.stderr)
        return read(path)

    def test_conditions19(self):
        result = subprocess.run([os.getenv("DOTNET", "dotnet"), dll, "check19", data],
                                capture_output=True, encoding="utf-8", errors="replace")
        self.assertEqual(result.returncode, 0, result.stderr)
        conditions = json.loads(result.stdout)
        self.assertEqual(conditions, {
            "city": "kornfeld", "seed": 7, "days": 21600, "level": "normal", "rivals": 1,
            "playerCash": 1000000, "rivalCash": 500, "noise": False, "events": False,
            "growth": False, "monsters": True, "schedule": False, "offlineBatch": False,
            "cargoMerge": False,
        })

    def test_smoke(self):
        sample = self.collect("smoke")
        self.assertTrue(sample["audit"] and sample["smoke"])
        self.assertEqual(sample["dataSha256"], baseline["dataSha256"])
        self.assertEqual(sample["focus"], baseline["focus"])
        expected = [r for r in baseline["auto"] if (r["route"], r["mode"], r["scenario"], r["seed"])
                    == ("K-T-S", "auto", "events", 2529)]
        self.assertEqual(len(expected), 2)
        self.assertEqual(sample["auto"], expected)

    def test_keyed_replay(self):
        measured = self.collect("measure")
        self.assertTrue(measured["audit"] and not measured["smoke"])
        self.assertEqual(measured["dataSha256"], baseline["dataSha256"])
        self.assertEqual(measured["cityNames"], baseline["cityNames"])
        self.assertEqual(measured["focus"], baseline["focus"])
        self.assertEqual(measured["roads"], baseline["roads"])
        expected = [r for r in baseline["auto"] if r["scenario"] == "events"
                    and r["seed"] == 2529 and ">" not in r["route"]]
        for field, source, keys, n in [
            ("auto", expected, ("route", "mode", "scenario", "seed", "horizon"), 28),
            ("rivals", baseline["rivals"], ("scenario", "level", "seed", "days"), 16),
        ]:
            def by_key(rows):
                self.assertEqual(len(rows), n)
                index = {tuple(r[k] for k in keys): r for r in rows}
                self.assertEqual(len(index), n)
                return index
            reference = by_key(source)
            actual = by_key(measured[field])
            self.assertEqual(reference.keys(), actual.keys())
            for key, row in reference.items():
                with self.subTest(key=key):
                    self.assertEqual(actual[key], row)

    def test_survey(self):
        control = [r for r in baseline["auto"] if ">" in r["route"]]
        measured = self.collect("measure")
        self.assertEqual(len(control), 40)
        self.assertEqual(measured["roundTrips"], control)
        self.assertEqual(sum(r["expiredUnits"] for r in control if r["horizon"] == 720), 88)
        import verify
        missing = dict(measured, roundTrips=measured["roundTrips"][:-1])
        with self.assertRaisesRegex(ValueError, "survey"):
            verify.compare(baseline, missing, data, True)

    def test_report(self):
        measured = self.collect("measure")
        script = Path(__file__).with_name("verify.py")
        self.assertTrue(script.is_file(), "missing table generator")
        dest = output / "ECONOMY.md"
        cmd = [sys.executable, "-B", script, base, output / "measure.json", data, dest, "--replay"]
        result = subprocess.run(cmd, capture_output=True, encoding="utf-8", errors="replace")
        self.assertEqual(result.returncode, 0, result.stderr)
        table = dest.read_text(encoding="utf-8")
        for text in ["12곳 재생", "-12.10 → -12.10", "라이벌", "시험 20", "보통", "충족률",
                     "바이덴펠트", "공방", "원료 부족일", "233,478.00", "모직물", "조우"]:
            self.assertIn(text, table[:len(table)], text)
        self.assertEqual(table.count("|720|T-Ta|"), 2)
        self.assertEqual(len(measured["auto"]), 28)
        self.assertIn("구간별 실주행", table)
        self.assertIn("티엘 → 코른펠트 → 타마스트", table)
        self.assertIn("|T-Ta|자동|720|티엘 → 타마스트|코른펠트 → 코른펠트|750 → 750|", table)
        self.assertNotEqual(subprocess.run(cmd, capture_output=True).returncode, 0)
        self.assertEqual(dest.read_text(encoding="utf-8"), table)

    def test_validation(self):
        import verify
        result = self.collect("measure")
        result["rivals"].reverse()
        result["auto"].reverse()
        original, replay = verify.compare(baseline, result, data, True)
        self.assertEqual(original, replay)
        # A city rebuilt at the end of day 360. Using tomorrow's goal is an error.
        growing = next(x for x in result["workshops"] if x["city"] == "weidenfeld" and x["level"] == "normal")
        growing["targets"][359] = growing["targets"][360]
        with self.assertRaisesRegex(ValueError, "target"):
            verify.compare(baseline, result, data, True)
        result = self.collect("measure")
        result["workshops"][0]["totals"][0]["shortDays"] += 1
        with self.assertRaisesRegex(ValueError, "short"):
            verify.compare(baseline, result, data, True)
        result = self.collect("measure")
        result["auto"][0] = result["auto"][1]
        with self.assertRaisesRegex(ValueError, "duplicate"):
            verify.compare(baseline, result, data, True)
        # One tiny conversion residual is not a shortage; partial and zero outputs each count once.
        self.assertEqual(verify.short_days([3, 3, 3], [2.9999999999999996, 2, 0]), 2)

    def test_workshops(self):
        result = self.collect("measure")
        self.assertIn("workshops", result.keys())
        config = read(data)
        products = {(city, good) for city, spec in config["cities"].items() if isinstance(spec, dict)
                    for good, weight in spec["prod"].items() if weight > 0 and good in config["processing"]}
        rows = result["workshops"]
        index = {(x["level"], x["city"], x["good"]): x for x in rows}
        self.assertEqual(len(rows), len(index))
        self.assertEqual(set(index), {(level, c, g) for level in ("easy", "normal", "hard", "master")
                                      for c, g in products})
        # This local workshop grows in the reference world. Day 360 uses the OLD population.
        local = index["normal", "weidenfeld", "meat"]
        self.assertEqual(local["targets"][359], local["targets"][358])
        self.assertGreater(local["targets"][360], local["targets"][359])
        self.assertEqual(local["targets"], local["made"])
        self.assertEqual(local["totals"][1]["shortDays"], 0)
        # Imported materials still arrive through the existing supply model.
        imported = index["normal", "tiel", "cloth"]
        self.assertGreater(sum(imported["made"]), 0)
        for x in rows:
            self.assertEqual(len(x["targets"]), 720)
            self.assertEqual(len(x["made"]), 720)
            self.assertEqual([t["days"] for t in x["totals"]], [360, 720])
            for t in x["totals"]:
                end = t["days"]
                pairs = list(zip(x["targets"][:end], x["made"][:end]))
                self.assertAlmostEqual(float(t["made"]), float(sum(q for p, q in pairs)), delta=1e-6)
                self.assertEqual(t["shortDays"], sum(float(p - q) > 1e-12 * max(1, float(p)) for p, q in pairs))


if __name__ == "__main__":
    base, data, dll, destination = sys.argv[1:5]
    del sys.argv[1:5]
    baseline = read(base)
    output = Path(destination)
    output.mkdir(parents=True, exist_ok=False)
    unittest.main()
