"""Drive the existing five-seed health probe with separate pre/post binaries. Rankings are observations only."""
import argparse
import importlib
import json
import subprocess
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'health'))
health = importlib.import_module('health')
sys.path.pop(0)

sha, write, require = health.road.digest, health.road.write_new, health.require
# Exact LF Git inputs: 38348ec and the same bytes with only workshop_npc_supply inserted.
INPUTS = {'before': 'd8bc11738709ce7230b780a4824b57a1a77d2eafb86f6f08e7efcb18cbe588a6',
          'after': 'b09c0605adf02db9965e23e5fdc4acebe60c5a3bc7fe455b411ccd84b03a6c08'}


def run(out, roots):
    builds, sources = {}, {}
    for side, root in zip(health.SIDES, roots, strict=True):
        builds[side] = root / 'tools/health/bin/Debug/net10.0/Health.dll'
        sources[side] = root / 'balance-data/p0_economy.json'
        require(sha(sources[side]) == INPUTS[side], f'wrong input {side}')
    binary = {k: sha(v) for k, v in builds.items()}
    require(binary['before'] != binary['after'], 'need two health builds')
    out.mkdir(parents=True, exist_ok=False)
    files = {}
    for side, dll in builds.items():
        data = out / f'{side}.input.json'
        write(data, sources[side].read_bytes())
        files[data.name] = sha(data)
        for seed in health.SEEDS:
            dest = out / f'{side}.{seed}.json'
            require(sha(data) == INPUTS[side] and sha(dll) == binary[side], 'source drift')
            subprocess.run(['D:/tools/dotnet/dotnet.exe', dll, 'seed', data, dest, str(seed), '--under-lock'],
                           check=True, timeout=600)
            require(sha(dll) == binary[side], 'binary drift')
            a, r = health.check(data.read_bytes(), health.exp2.load(dest), seed)
            files[dest.name] = sha(dest)
            print('PASS', side, seed, len(a), len(r), flush=True)
    meta = {'dll': ' -> '.join(binary[s] for s in health.SIDES), 'builds': binary,
            'seeds': health.SEEDS, 'files': files}
    write(out / 'manifest.json', json.dumps(meta, indent=2).encode())
    write(out / 'HEALTH.md', health.report(out, False))


def verify(out):
    meta = health.exp2.load(out / 'manifest.json')
    require(meta['dll'] == ' -> '.join(meta['builds'][s] for s in health.SIDES) and
            len(set(meta['builds'].values())) == 2, 'health binaries')
    for side, sig in INPUTS.items():
        require(sha(out / f'{side}.input.json') == sig, 'health input')
    require(health.report(out, False) == (out / 'HEALTH.md').read_bytes(), 'health table mismatch')
    print('PASS paired health evidence; rival ordering not an acceptance gate')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(required=True, dest='action')
    measure = sub.add_parser('run')
    measure.add_argument('--under-lock', required=True, action='store_true')
    measure.add_argument('roots', type=Path, nargs=2)
    for p in (measure, sub.add_parser('verify')):
        p.add_argument('out', type=Path)
    args = parser.parse_args()
    if args.action == 'run':
        run(args.out, args.roots)
    verify(args.out)
