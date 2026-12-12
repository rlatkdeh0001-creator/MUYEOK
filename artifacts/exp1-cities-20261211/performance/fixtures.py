"""Run from the repository root. Argument: new directory outside the repository."""
import json, subprocess, sys
from pathlib import Path
from copy import deepcopy

target = Path(sys.argv[1]).resolve()
if target.is_relative_to(Path.cwd()):
    raise ValueError("Place test worlds outside the repository")
key = 'balance-data/p0_economy.json'
for size, ref in [(6, '79076be'), (12, 'a4ed78d'), (40, 'a4ed78d')]:
    world = json.loads(subprocess.check_output(['git', 'show', f'{ref}:{key}']))
    if size == 40:
        original = deepcopy(world)
        for layer, count in [(1, 12), (2, 12), (3, 4)]:
            ids = {c: f'mock{layer}_{c}' for c in list(original['cities'])[:count]}
            for c, name in ids.items():
                world['cities'][name] = dict(original['cities'][c], capital=False, ko=name, de=name)
                if c in original['facilities']:
                    world['facilities'][name] = original['facilities'][c]
            for k in ['routes_km', 'mountain_routes', 'desert_routes']:
                for a, b, *extra in original[k]:
                    if a in ids and b in ids:
                        world[k].append([ids[a], ids[b], *extra])
            for c in ['kornfeld', 'tiel']:
                previous = c if layer == 1 else f'mock{layer - 1}_{c}'
                world['routes_km'].append([previous, ids[c], 100])
    reachable = {'tiel'}
    for _ in range(size):
        for a, b, km in world['routes_km']:
            if a in reachable or b in reachable:
                reachable.update([a,b])
    assert len(reachable) == size and reachable == world['cities'].keys()
    path = target / f'n{size}' / key
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open('x',encoding='utf-8') as f:
        json.dump(world, f, ensure_ascii=False)
    print('PASS fixture', ref, size, 'connected cities, roads', len(world['routes_km']))
