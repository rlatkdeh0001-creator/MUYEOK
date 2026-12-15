"""Scratch-only integration checks; never run #19 or the complete suite here."""
import json
from pathlib import Path
import re
import subprocess
import sys
import unittest

HERE = Path(__file__).resolve().parent
ROOT = HERE / 'base'


def cli(*arguments):
    return subprocess.run([sys.executable, '-B', '-X', 'utf8', str(HERE/'cases.py'), str(ROOT), *map(str, arguments)],
                          cwd=HERE, capture_output=True, encoding='utf-8', timeout=180)


class DiagnosticTests(unittest.TestCase):
    def test_extract_all(self):
        self.assertTrue((HERE/'cases.py').is_file(), 'Missing independent diagnostic runner')
        import cases
        self.assertEqual(cases.select(['all']), list(range(1, 45)))
        self.assertEqual(cases.select(['01-03','44']), [1, 2, 3, 44])
        for bad in (['0'], ['46'], ['5-2'], ['1', '01'], ['all', '3']):
            with self.assertRaises(ValueError):
                cases.select(bad)
        for name in ('Program.cs', 'WarTest.cs', 'ExpansionTest.cs'):
            text = (ROOT / 'game' / 'tests' / name).read_text(encoding='utf-8-sig')
            code = cases.generate(name, text)
            # Every original nonblank line, in sequence, including unnamed measurements.
            it = iter(code.splitlines())
            for line in text.splitlines():
                if line.strip():
                    self.assertIn(line, it, f'{name}: omitted/reordered source: {line}')
            self.assertEqual(re.findall('PASS [0-9]{2} ', code), re.findall('PASS [0-9]{2} ', text))
            if name == 'Program.cs':
                self.assertIn('\n'.join(text.splitlines()[752:828]), code)
                self.assertIn('Require(monthSeconds < 20,',code)
                self.assertIn('\n'.join(text.splitlines()[203:217]), code.split('case "23":')[1].split('case "24":')[0])
                with self.assertRaises(ValueError):
                    cases.generate(name, '// unexpected header\n' + text)

    def test_smoke(self):
        self.assertTrue((HERE/'cases.py').is_file(), 'Missing independent diagnostic runner')
        built = cli('--build-only')
        self.assertEqual(built.returncode, 0, built.stdout + built.stderr)
        folder = Path(re.search(r'(?m)^BUILD_DIR=(.+)$', built.stdout)[1])
        self.assertEqual(folder.parent, HERE)
        self.assertTrue((folder / 'game/tests/bin/Debug/net10.0/Economy.Tests.dll').is_file())
        ran = cli('01', '07', '23', '25', '36-37', '41-44', '--reuse',folder)
        self.assertEqual(ran.returncode, 0, ran.stdout + ran.stderr)
        output = Path(re.search(r'(?m)^RESULT_DIR=(.+)$', ran.stdout)[1])
        rows = json.loads((output / 'results.json').read_text(encoding='utf-8'))
        self.assertEqual([r['case'] for r in rows], ['01','07','23','25','36','37','41','42','43','44'])
        for row in rows:
            self.assertEqual(row['status'], 'PASS')
            self.assertEqual(row['returncode'], 0)
            self.assertRegex((output / row['log']).read_text(encoding='utf-8'), r'(?m)^PASS '+row['case']+' ')
        # Exercise a real missing-fixture exception in an incomplete input tree.
        # No changes to the archived source, checker, or test assertions.
        import cases
        partial = folder/'incomplete'
        (partial/'balance-data').mkdir(parents=True)
        data='balance-data/p0_economy.json'
        (partial/data).write_bytes((ROOT/data).read_bytes())
        out = folder/'error-path'
        out.mkdir()
        rc = cases.run_cases(folder, partial, out, [1, 4], 60)
        self.assertEqual(rc, 1)
        failure, following = json.loads((out/'results.json').read_text(encoding='utf-8'))
        self.assertEqual((failure['case'], failure['status']), ('01','FAIL'))
        self.assertNotEqual(failure['returncode'], 0)
        self.assertIn('checker.log', failure['reason'])
        self.assertIn('Program.cs:20', failure['source'])
        self.assertIn('Program.cs:line 20', (out / failure['log']).read_text(encoding='utf-8'))
        self.assertEqual((folder/'source/Program.cs').read_bytes(), (ROOT/'game/tests/Program.cs').read_bytes())
        self.assertEqual(re.findall(r'(?m)^PASS (\d{2}) ',ran.stdout),[row['case'] for row in rows])
        self.assertEqual((following['case'],following['status']),('04','PASS'))


if __name__ == '__main__':
    unittest.main()
