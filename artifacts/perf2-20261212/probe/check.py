"""Read-only comparison. Run after each set of captures: python check.py s0 [s1 ...]."""
from pathlib import Path
import sys, re, difflib, hashlib

root = Path(__file__).resolve().parents[1]
old = root.parent / 'exp1-cities-20261211'
perf = old / 'performance'
extra = ('auto', 'live', 'easy', 'normal', 'hard', 'master', 'five')


def read(path):
    return path.read_text(encoding='utf-8-sig').splitlines()


def normalize(rows):
    ids = [int(r[5:7]) for r in rows if r.startswith('PASS ')]
    assert ids == list(range(1, 41)), ids
    output = []
    for row in rows:
        if row.startswith('PASS 13 '):
            row, n = re.subn(r'(?<=solvent company 21,600 days in )\d+\.\d{2}s(?=\.$)', '<time>', row)
            assert n == 1
        if row.startswith('PASS 19 '):
            row, n = re.subn(r'(?<=the rival )\d+\.\d+s|(?<=2 years )\d+\.\d+s', '<time>', row)
            assert n == 2
        output.append(row)
    return output


def case(folder, scenario='base', size=12, days=21600, config='Debug'):
    rows = read(folder / f'{scenario}{size}_{days}_{config}.log')
    row, = [r for r in rows if r.startswith('CASE ')]
    fields = dict(part.split('=', 1) for part in row.split()[1:])
    assert fields['scenario'] == scenario and int(fields['cities']) == size and int(fields['days']) == days
    assert re.fullmatch('[A-F0-9]{64}', fields['sha']) and float(fields['seconds']) > 0
    return fields


def verify(stage):
    path = root / stage
    first = root / 's0'
    prev = root / ('s' + str(int(stage[1:]) - 1)) if stage != 's0' else None
    original = read(perf / 'suite4.log') if prev is None else read(prev / 'suite.log')
    current = read(path / 'suite.log')
    print('Raw diff before masking:', stage)
    for row in difflib.unified_diff(original, current, prev.name if prev else 'EXP1', stage, n=0, lineterm=''):
        print(row)
    clean = normalize(current)
    assert normalize(original) == clean == normalize(read(perf / 'suite4.log'))
    print('PASS 01–40, all ordered output except 3 elapsed fields;', sum(r.startswith('MEASURE ') for r in clean),
          'MEASURE; SHA256', hashlib.sha256(('\n'.join(clean)+'\n').encode()).hexdigest())
    print(next(r for r in current if r.startswith('PASS 20 ')))
    assert read(path / 'cargo.log') == read(old / 'followup/cargo_a.log')
    print('PASS mixed 120', *read(path / 'cargo.log'))
    for size in (6, 12, 40):
        baseline = next(r for r in read(perf / f's2_{size}.log') if r.startswith('PROFILE ')).split('save=')[1]
        actual = case(path, size=size)
        print('Debug', size, actual['seconds'], actual['sha'])
        assert baseline == actual['sha'] == case(first, size=size)['sha']
    for name in extra:
        a = case(path, name, days=720)
        assert a['sha'] == case(first, name, days=720)['sha'], name
        print(name, '720', a['sha'])
    if stage in ('s0', 's5'):
        for size in (6, 12, 40):
            assert case(path, size=size, config='Release')['sha'] == case(path, size=size)['sha']
        assert case(path, config='ExportRelease')['sha'] == case(path)['sha']
        for name in extra:
            a = case(path, name)
            assert a['sha'] == case(first, name)['sha'], name
            print(name, '21600', a['seconds'], a['sha'])
        assert case(path, 'normal')['sha'] == case(path)['sha']
        assert case(path, 'auto')['laps'] != '0' and int(case(path, 'live')['growth']) > 0
        assert any(r.startswith('samples=') for r in read(path / 'alloc.log'))
        print('PASS Release, ExportRelease assembly and all additional long saves')
    ui = read(path / 'ui.log')
    assert sum(r.startswith('PASS UI') for r in ui) == 8 and 'UI 8/8' in ui[-1]
    assert not any(re.match(r'^(SCRIPT )?ERROR:', r) for r in ui)
    print('PASS', stage, 'all required save hashes and UI 8/8')


if __name__ == '__main__':
    for name in sys.argv[1:]:
        verify(name)
