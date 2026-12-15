"""MUYEOK ed33b642 console diagnostics, not a replacement for the formal suite.

python -B -X utf8 cases.py COPY_ROOT --build-only
python -B -X utf8 cases.py COPY_ROOT 01-18 20-44 --reuse BUILD_DIR
python -B -X utf8 cases.py COPY_ROOT 19 --reuse BUILD_DIR
python -B -X utf8 cases.py COPY_ROOT all

All writes are to fresh subdirectories of this script's directory. No lock is
acquired. The caller is responsible for any measurement policy, including #19.
"""
from __future__ import annotations
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
DOTNET = Path('D:/tools/dotnet/dotnet.exe')
PROJECT = Path('game/tests/Economy.Tests.csproj')
DLL = PROJECT.parent / 'bin/Debug/net10.0/Economy.Tests.dll'
DATA = ('balance-data/p0_economy.json', 'artifacts/exp1-cities-20261211/checker.log')
SELECTOR = 'MUYEOK_DIAG_CASE'
# Only the line-indexed files need a specific layout. A changed WarTest (e.g.
# initial alliances) uses the copy's actual sections and checks, not a baseline stub.
PINS = {
    'Program.cs': '70e3e80dcdf6c98bacff408f592a29011adc0dc3eb774e0567d60370a423cc51',
    'ExpansionTest.cs': '65c57160de514859bc160e5a936da2ccd32234341f585cc64a332d3697813cd0',
    'Economy.Tests.csproj': 'f5d2f202bd14f576ae75f04bc60493b3adbe07061ad4d897be50ecd5856f82f3',
}
# Inclusive source intervals in ed33b642 Program.cs. All main body statements
# are included once, in order. Multi-number delegates are split in their own file.
STARTS = (19, 42, 61, 92, 104, 136, 172, 202, 228, 256, 295, 309, 330, 422,
          458, 501, 531, 702, 753, 830, 864, 1110, 1278, 1377, 1417)
SETUP = {
    2: [(20,20)], 5: [(19,19),(24,27)], 7: [(138,139)], 9: [(138,138)],
    11: [(138,139)], 12: [(20,20)], 13: [(138,139)], 14: [(138,139)],
    18: [(138,139)], 20: [(757,758)], 21: [(138,138)],
    22: [(138,138),(360,360),(869,870),(875,895)],
    # #23 checks the actual bankrupt debtor created by #08, including the
    # original failed post-bankruptcy transactions (but not #08's unrelated recovery).
    23: [(138,139),(204,217),(360,360),(1114,1114),(1118,1118),(1137,1152)],
    24: [(138,139)],
}


def select(tokens):
    if tokens == ['all']:
        return list(range(1,45))
    ids = []
    for token in tokens:
        m = re.fullmatch(r'([0-9]{1,2})(?:-([0-9]{1,2}))?', token)
        if not m:
            raise ValueError(f'expected 01..44, e.g. 01-18 20-44, or all: {token}')
        lo, hi = int(m[1]), int(m[2] or m[1])
        if not 1 <= lo <= hi <= 44:
            raise ValueError(f'invalid case range: {token}')
        ids.extend(range(lo, hi+1))
    if not ids or len(set(ids)) != len(ids):
        raise ValueError('specify distinct cases, all, or --build-only')
    return ids


def digest(data):
    return hashlib.sha256(data).hexdigest()


def generate(name, text, original=None):
    """Slice original lines unchanged. #line puts failure sites in input coordinates."""
    if name in PINS and digest(text.encode('utf-8')) != PINS[name]:
        raise ValueError(f'{name}: not the expected ed33b642 source; refusing stale ranges')
    if name == PROJECT.name:
        return text.replace('<PropertyGroup>', '<PropertyGroup>\n    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>').replace(
            '<ItemGroup>', '<ItemGroup>\n    <Compile Include="*.cs" />')
    lines = [''] + text.splitlines(keepends=True)
    end = len(lines)-1

    def src(first, last):
        if not 1 <= first <= last <= end:
            raise ValueError(f'{name}: invalid source span {first}:{last}')
        return f'#line {first} "{original or name}"\n' + ''.join(lines[first:last+1]) + '\n#line default\n'

    def anchor(needle):
        found = [i for i, line in enumerate(lines) if needle in line]
        if len(found) != 1:
            raise ValueError(f'{name}: ambiguous or missing marker {needle!r}')
        return found[0]

    def dispatch(sections):
        code = f'switch (Environment.GetEnvironmentVariable("{SELECTOR}"))\n{{\n'
        for ids, spans in sections:
            code += ''.join(f'case "{n:02}":\n' for n in ids) + '{\n'
            code += ''.join(src(a,b) for a,b in spans)
            code += 'break;\n}\n'
        return code + 'default: throw new ArgumentException("Missing or invalid diagnostic case");\n}\n'

    if name == 'Program.cs':
        sections = [([n], SETUP.get(n, []) + [(start, next_start-1)])
                    for n, (start,next_start) in enumerate(zip(STARTS,STARTS[1:]), 1)]
        # Retain unnumbered measurements following 29, 32, 38, 39, 40. A late
        # exception after a printed PASS is still a failure of the invocation.
        sections.extend(([n], [(n+1392,n+1392)]) for n in range(25,32))
        sections.extend([([32],[(1424,1425)]), ([33],[(1426,1426)]),
                         ([34],[(1427,1427)]), ([35],[(1428,1428)]),
                         ([36,37],[(1429,1429)]), ([38],[(1430,1431)]),
                         ([39],[(1432,1436)]), ([40],[(1437,1444)]),
                         ([41,42,43,44],[(1445,1445)])])
        # Keep original return codes, including usage. At the process boundary
        # report the full exception, not a Windows crash dialog or a false PASS.
        return (src(1,4) + 'Console.OutputEncoding = new System.Text.UTF8Encoding(false);\ntry\n{\n'
                + src(5,18) + dispatch(sections) + src(1446,end)
                + '}\ncatch (Exception ex) { Console.Error.WriteLine(ex); return 1; }\n')
    if name == 'ExpansionTest.cs':
        # Both original blocks use the local rules declaration on line 143.
        return src(1,143) + dispatch([([36],[(144,155)]), ([37],[(156,175)])]) + src(176,end)
    if name == 'WarTest.cs':
        first = anchor('public static void Run(Balance rules)') + 2
        market = anchor('var market = new Market(rules, 7);')
        south = anchor('Check(market.TryStartTension(Empire, South),')
        step = anchor('static void Step(Market m, int days)')
        a,b,c,d = [anchor(f'PASS {n} ') for n in range(41,45)]
        if not (first <= market < south < a < step < b < c < d and
                lines[south].rstrip().endswith(';') and lines[step].rstrip().endswith('}') and
                not any('market.TryStartTension(' in line for line in lines[south+1:a])):
            raise ValueError('WarTest.cs: verify the shared market setup before splitting')
        # #42 needs the actual mutations inside #41 checks, including the
        # duplicate/invalid attempts. #43 only needs the Step helper; #44 neither.
        return src(1,first-1) + dispatch([
            ([41],[(first,a)]), ([42],[(market,south),(a+1,b)]),
            ([43],[(step,step),(b+1,c)]), ([44],[(c+1,d)])]) + src(d+1,end)
    raise ValueError(f'unknown extraction target: {name}')


def save_json(path, value):
    path.write_text(json.dumps(value, indent=2, ensure_ascii=False)+'\n', encoding='utf-8')


def inputs(root):
    files = [root/PROJECT, *(root/name for name in DATA)]
    for directory in ('game/core', 'game/tests'):
        sources = sorted(f for f in (root/directory).rglob('*.cs')
                         if not {'obj','bin'}.intersection(f.relative_to(root/directory).parts))
        if not sources:
            raise ValueError(f'no C# files in {root/directory}')
        if directory == 'game/tests' and any(f.parent != root/directory for f in sources):
            raise ValueError('unexpected nested C# tests; verify project layout')
        files.extend(sources)
    return {p.relative_to(root).as_posix():p.read_bytes() for p in files}


def environment(folder):
    env = dict(os.environ)
    env.pop('MUYEOK_BOOKS_DIR', None)  # Optional CSV export must never reach a shared target.
    temp = folder/'tmp'
    temp.mkdir(exist_ok=True)
    for key in ('TMP','TEMP','TMPDIR','NUGET_SCRATCH'):
        env[key] = str(temp)
    env.update(DOTNET_CLI_HOME=str(folder/'cli'), NUGET_PACKAGES=str(folder/'pkg'),
               NUGET_HTTP_CACHE_PATH=str(folder/'http'), DOTNET_CLI_TELEMETRY_OPTOUT='1',
               DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1', DOTNET_GENERATE_ASPNET_CERTIFICATE='false',
               DOTNET_NOLOGO='1', DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1',
               DOTNET_CLI_UI_LANGUAGE='en-US', MSBUILDDISABLENODEREUSE='1',
               DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='0')
    return env


def build(root, reuse):
    blobs = inputs(root)
    identity = {'root':str(root), 'runner':digest(Path(__file__).read_bytes()),
                'inputs':{k:digest(v) for k,v in blobs.items()}}
    if reuse:
        folder = Path(reuse).resolve(strict=True)
        if folder.parent != HERE or not folder.name.startswith('run-'):
            raise ValueError('--reuse expects a BUILD_DIR created by this script')
        manifest = json.loads((folder/'manifest.json').read_text(encoding='utf-8'))
        if identity != manifest['source'] or any(digest((folder/k).read_bytes()) != v
                                                  for k,v in manifest['built'].items()):
            raise ValueError('source, tool, fixture or build changed; rebuild without --reuse')
        print(f'BUILD_DIR={folder.as_posix()}', flush=True)
        return folder
    folder = Path(tempfile.mkdtemp(prefix='run-', dir=HERE))
    print(f'BUILD_DIR={folder.as_posix()}', flush=True)
    originals = folder/'source'
    originals.mkdir()
    for key, data in blobs.items():
        dest = folder/key
        dest.parent.mkdir(exist_ok=True, parents=True)
        if dest.parent == folder/PROJECT.parent and dest.name in {*PINS,'WarTest.cs'}:
            original = originals/dest.name
            original.write_bytes(data)
            text = data.decode('utf-8-sig').replace('\r\n','\n')
            data = generate(dest.name, text, original.as_posix()).encode('utf-8')
        dest.write_bytes(data)
    config = folder/'NuGet.Config'
    config.write_text('<configuration><packageSources><clear /></packageSources></configuration>',encoding='utf-8')
    cmd = [str(DOTNET),'build',str(PROJECT),'-c','Debug','--disable-build-servers',
           '-p:UseSharedCompilation=false','-p:NuGetAudit=false',f'-p:RestoreConfigFile={config}']
    with (folder/'build.log').open('wb') as log:
        proc = subprocess.run(cmd, cwd=folder, env=environment(folder), stdout=log, stderr=subprocess.STDOUT, timeout=180)
    print((folder/'build.log').read_text(encoding='utf-8-sig', errors='replace'), flush=True)
    if proc.returncode or not (folder/DLL).is_file():
        raise ValueError(f'Debug build failed ({proc.returncode})')
    built = [folder/key for key in blobs] + list(originals.iterdir()) + [f for f in (folder/DLL).parent.iterdir() if f.is_file()]
    save_json(folder/'manifest.json', {'source':identity, 'command':cmd,
              'built':{p.relative_to(folder).as_posix():digest(p.read_bytes()) for p in built}})
    return folder


def run_cases(folder, root, output, numbers, timeout):
    rows = []
    env = environment(folder)
    for number in numbers:
        case = f'{number:02}'
        env[SELECTOR] = case
        log = output/f'{case}.log'
        rc = None
        reason = ''
        with log.open('wb') as stream:
            try:
                rc = subprocess.run([str(DOTNET), str(folder/DLL), str(root)], cwd=folder,
                                    stdout=stream, stderr=subprocess.STDOUT, env=env, timeout=timeout).returncode
            except (OSError, subprocess.TimeoutExpired) as exc:
                reason = str(exc)
                stream.write(('\nRUNNER ERROR: '+reason+'\n').encode('utf-8'))
        text = log.read_text(encoding='utf-8-sig',errors='replace')
        markers = re.findall(r'^PASS (\d{2}) ', text, re.M)
        if rc != 0 and not reason:
            reason = next((s for s in text.splitlines() if s.strip() and not s.startswith(('PASS ', 'MEASURE '))), f'exit {rc}')
        elif rc == 0 and markers != [case]:
            reason = f'expected exactly PASS {case}, got {markers}'
        status = 'FAIL' if reason else 'PASS'
        frames = [f'{name}:{line}' for name,line in re.findall(r'([\w.]+\.cs):line (\d+)', text)]
        rows.append({'case':case, 'status':status, 'returncode':rc, 'markers':markers,
                     'reason':reason, 'source':frames, 'log':log.name})
        save_json(output/'results.json', rows)
        if reason:
            print(f'FAIL {case} {reason}', ' -> '.join(frames), flush=True)
        else:
            print(next(s for s in text.splitlines() if s.startswith(f'PASS {case} ')), flush=True)
    failed = [row['case'] for row in rows if row['status'] != 'PASS']
    print(f'DIAGNOSTIC: {len(rows)} cases, {len(failed)} failures: {",".join(failed) or "-"}')
    return int(bool(failed))


def main():
    parser = argparse.ArgumentParser(description=__doc__,formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('root',type=Path)
    parser.add_argument('cases',nargs='*')
    parser.add_argument('--build-only',action='store_true')
    parser.add_argument('--reuse',metavar='BUILD_DIR')
    parser.add_argument('--timeout',type=int,default=180,help='per-process watchdog, not the original time assertion')
    args = parser.parse_intermixed_args()
    if args.timeout <= 0 or (args.build_only and (args.cases or args.reuse)):
        parser.error('use a positive timeout and do not combine --build-only with --reuse or cases')
    numbers = [] if args.build_only else select(args.cases)
    folder = build(args.root.resolve(strict=True),args.reuse)
    if args.build_only:
        return 0
    output = Path(tempfile.mkdtemp(prefix='results-', dir=folder))
    print(f'RESULT_DIR={output.as_posix()}',flush=True)
    return run_cases(folder,folder,output,numbers,args.timeout)


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8',errors='backslashreplace')
    try:
        sys.exit(main())
    except (OSError, ValueError, subprocess.SubprocessError) as exc:
        print(f'ERROR: {exc}',file=sys.stderr)
        sys.exit(2)
