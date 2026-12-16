# 외국 식료품 진단 및 W2 재측정 재현

## 고정 입력과 측정 구분

- 기준 커밋 `76c741f2823bb56003ecb21af1bdfd87e80c2066`. 코어 `3d0fbceecf72ccb8247fbd5ae5f4cb5783b0cca1`, 측정기 `1a9bac2b66e0d2d3c0627679bb600c7d97baccc3`는 Git 하위 트리다. 후속 변경은 W2 검사 2파일 및 이 근거 디렉터리에 한정한다. 검사 추가 후 근거 추가 전 트리 `9dcfe7d6d3d161e1221c3b966b45ec75e8cc9c91`의 검사 2파일 `git diff --binary` SHA-256은 `fb7d09d9de545e484d821a3166a616c3597e3ed9262b9096539c007b12916215`다.
- 시드·일수·시작 조건 및 W2 계산식은 [이전 재현 문서](../war-w2-20261216/REPRODUCE.md)와 같다. 정지 관찰자만 라이벌 생성 뒤 100만원으로 설정했다. 하르트만은 아이젠부르크에서 500원과 일반 말 5마리로 시작한다. 1년 360일, 마을에 실제로 들어간 외지 식료품 기준이며 공방·현지 재판매·NPC는 제외한다. 일평균은 5시드 누계 ÷ (5 × 경과일)이다. 파산한 시드도 분모에 포함한다.
- 원본 [T=90](../war-w2-20261216/measure/initial-on-90/input.json)과 [T=0.0001](../war-w2-20261216/measure/on-0.0001/input.json) LF 입력을 재사용했다. 각각 배포 JSON에서 `auto`만 켜거나 추가로 T만 낮춘 것이다. 각 `manifest.json`에 해당 입력·실행 DLL·일별 gzip SHA-256이 있다. DLL은 경로가 다른 빌드에서 달라질 수 있다. W2 각 입력의 새 일별 gzip은 이전 대응 파일과 바이트 동일하고 표는 DLL 해시 줄만 달랐다.
- [진단 패치](trace.patch)는 **저장소 밖 전용 사본에만** 적용했다. `RivalCompany.cs` 판단과 `Program.cs` 측정에 로그를 추가한 것이며 게임에서 로드하지 않는다. 진단과 재측정은 [공용 잠금 3회](qa/lock-summary.log)로 각각 따로 실행했다. 진단은 T=90에서만 돌렸다. 진단 [manifest](trace/manifest.json)의 `rawSha256`은 [T=90 일별 기록](initial-on-90/daily.jsonl.gz)과 바이트 동일한 진단 실행의 일별 기록이다. 추가 후보 로그의 해시는 아래와 같이 별도로 확인한다.

| 대상 | SHA-256 |
|---|---|
| 패치 | `dd539ea005f8804dfe8056fad95127e1cd312670e8c9adddc857766b52dab1a8` |
| 패치 적용 `game/core/RivalCompany.cs` | `1529547eaefff84cdb461386b0dd3b78c03482d86ae5039606216de91ae257ca` |
| 패치 적용 `tools/war/measure/Program.cs` | `80aa505739fe0749fbd4b298937ce8d28d8bfa9b429ba17fc37ac375e243656d` |
| 진단 `Measure.dll` | `482c2626b718850e88965412fc009d7aa1dc051458ed99bafc782094f0bbd97d` |
| `trace/candidates.jsonl.gz` | `13db8feb6026afb48870c76ca9568b8b1a4406dcdbe9986c082425a80dd6343d` |
| 재측정 `Measure.dll` | `bdf022d155a41b2c24ba0fb26ae73cbadab1a1cb08f15db2911cdf462b1a0208` |

## 기존 기록 검산

저장소 루트의 Git Bash에서 실행한다. 아래는 새 측정 없이 표와 일별 원자료를 다시 검사한다. 원본 DLL이 있다면 `--dll <경로>`도 지정한다.

```bash
set -eo pipefail
A=artifacts/war-w2-foreign-food-20261216
B=artifacts/war-w2-20261216/measure
for name in initial-on-90 on-0.0001; do
  cmp "$A/$name/daily.jsonl.gz" "$B/$name/daily.jsonl.gz"
  python -B -O -X utf8 tools/war/measure/check.py "$A/$name" "$B/$name/input.json" --verify
done
sha256sum "$A/trace.patch" "$A/trace/candidates.jsonl.gz"
```

### 후보 로그 읽는 법

`trace/candidates.jsonl.gz`를 풀면 132,750행이다. 같은 `seed`·`day`·`cityId`에서 `plan`부터 `choice`까지가 한 번의 판단이다. `live=true`가 현재 도시의 실제 매입 판단이고, `false`는 빈 이동을 결정하기 위한 가상 출발지 견적이다. 목적지를 고르는 `choice`와 실제로 떠난 `depart`를 구별한다. `depart.destination=null`이면 출발하지 않았다. `stop`은 외국에서 판단한 날마다 남겨 방문 수와 다르다. `sale`은 외국에서 실제로 `Trade`를 호출한 경우다.

- `plan.abroad`: 외국 목적지별 경로 구간 수·후보 포함 여부. `offers`는 여유 자금·적재칸이 있을 때 출발지에서 파는 상품이다. `excluded`는 목적지 자체 생산 또는 수요 없음으로 매입 견적에서 제외한 조합이다. [경로와 판단](../../game/core/RivalCompany.cs) · [수입 판정](../../game/core/MarketIndex.cs)
- `lot`: 외국행 매입 견적이다. `buy`는 첫 단위 매입가, `usual`은 평소 매도가, `age`는 기억 경과일(없으면 null), `expected`는 원격 추정가, `depth`는 한 개를 팔 때 값 변화, `seen`은 해당 판단에서 실제로 뽑은 오차 배수다. `net = expected × depth × (1 − foreignThere) × seen`. `units`, `profit`은 수량 묶음 전체를 원래 알고리즘으로 평가한 결과다. [원격 시세 추정](../../game/core/SimulationAutoTrade.cs) · [관세와 유통기한](../../game/core/Simulation.cs)
- `carried`는 기존 짐의 외국 판매 추정이다. `route`는 국내외 각 목적지의 기존 짐 이익 `held`와 최고 매입분 `pick`, `lot`을 기록한다. 보통 난이도에서는 `(held + lot) / (days + 0.5)` 최대 양수가 `choice.best`여야 한다. 동률이면 먼저 나온 노선이다. `days`에는 도로와 상단 속도가 반영된다. 예상 이익은 실제 매출이나 여정 결산이 아니다.

아래는 같은 폴더에서 `python -B -X utf8`로 돌리는 핵심 재집계 예다. [상세 집계](trace/summary.log)의 `pass`·`best`는 각각 기준 통과와 목적지별 매입 1위다.

```python
import gzip, json
from collections import Counter
from pathlib import Path
f = Path('artifacts/war-w2-foreign-food-20261216/trace/candidates.jsonl.gz')
d = json.loads(Path('balance-data/p0_economy.json').read_bytes())
foods = {g for g,v in d['goods'].items() if v['class'] in d['food_rule']['classes']}
c = Counter()
for event in map(json.loads, gzip.open(f)):
    kind, x = event['kind'], event['row']
    if kind == 'plan':
        live, routes = x['live'], []
    elif kind == 'lot' and live and x['good'] in foods:
        c['tested'] += 1
        c['net positive'] += x['net'] > x['buy']
        c['pass'] += x['units'] > 0
    elif kind == 'route' and live:
        routes.append(x)
    elif kind == 'choice' and live:
        eligible = [r for r in routes if r['held'] + r['lot'] > 0]
        if eligible:
            winner = max(eligible, key=lambda r: (r['held'] + r['lot']) / (r['days'] + 0.5))
            assert winner['dest'] == x['best']['destination']
            for r in eligible:
                if d['cities'][r['dest']].get('foreign') and r['pick'] in foods:
                    c['best'] += 1
                    c['selected'] += r is winner
print(c)
```

## 새 실행

- 시험: 후속 트리에서 `D:/tools/dotnet/dotnet.exe run -c Debug --project tools/war/checks/War.Tests.csproj -- balance-data/p0_economy.json`. 입력 원본의 `auto=false`를 확인한 뒤 검사 내부에서만 켠다. 금지 조건 검출 시험은 별도의 폐기용 사본에서 `RivalCompany.Sells` 식 앞에 `!(Sim.IsForeign(city) && IsFood(good)) &&`를 추가한 것이다. [통제 시험 코드](../../tools/war/checks/ForeignFood.cs)는 초기 과잉 재고가 다른 상품 생산으로 바뀌기 전에 D0의 `Act()`를 호출한다. 방치에서는 D0에 `Act()`를 호출하지 않는다.
- 새 실측은 저장소 루트에서 아래를 실행한다. `Q`는 **아직 없는 저장소 밖 절대 경로**로 `D:/...` 형식으로 지정한다. 입력은 앞의 `B` 아래 원본이다. 게임이나 사용자 저장을 사용하지 않는다.

```bash
set -euo pipefail
unset MUYEOK_BOOKS_DIR
: "${Q:?지정한 새 경로 필요}"
mkdir "$Q" "$Q/plain" "$Q/diag"
A="$(pwd -W)/artifacts/war-w2-foreign-food-20261216"
B=artifacts/war-w2-20261216/measure
D=D:/tools/dotnet/dotnet.exe
P=$(python -c 'import sys;print(sys.executable.replace(chr(92),"/"))' | tr -d '\r')
for variant in plain diag; do
  git -c core.autocrlf=false archive 76c741f -- game/core tools/war/measure | tar xf - -C "$Q/$variant"
done
(cd "$Q/diag" && git -c core.autocrlf=false apply --unidiff-zero "$A/trace.patch")
for variant in diag plain; do
  m="$Q/$variant/tools/war/measure"
  "$D" build "$m/Measure.csproj" -c Release -warnaserror
  dll="$m/bin/Release/net10.0/Measure.dll"
  for name in initial-on-90 on-0.0001; do
    if [ "$variant" = diag ] && [ "$name" != initial-on-90 ]; then continue; fi
    inp="$B/$name/input.json"; out="$Q/$variant/$name"
    "$P" -B -X utf8 D:/tools/bench_lock/bench_lock.py run --owner 무역지피티 --purpose "W2 외국 식량 재현 $variant $name" --max-minutes 60 -- "$D" "$dll" --under-lock "$inp" "$out"
    "$P" -B -X utf8 "$m/check.py" "$out" "$inp" --dll "$dll"
    "$P" -B -O -X utf8 "$m/check.py" "$out" "$inp" --dll "$dll" --verify
    cmp "$out/daily.jsonl.gz" "$B/$name/daily.jsonl.gz"
  done
done
cmp "$Q/diag/initial-on-90/candidates.jsonl.gz" "$A/trace/candidates.jsonl.gz"
```
