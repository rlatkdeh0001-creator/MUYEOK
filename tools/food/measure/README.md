# 자동 교역 식량 보충: 전·후 측정

저장소 루트의 Git Bash 기준. `OLD`는 `24cec8475c9ea88391f91e54e12c8e45073e5bb7`, `NEW`는 후보의 **별도 격리 사본**이다. 각 사본에 `game/core`, `tools/exp2/measure/AutoProbe.cs`, 같은 `tools/food/measure/{FoodMeasure.cs,FoodMeasure.csproj}`를 두고 빌드한다. `food.py`와 `test_food.py`는 EXP2 `verify.py`와 1단계 건강검진 원자료가 있는 저장소에서 실행한다.

```bash
set -eo pipefail
M=tools/food/measure
H=artifacts/city-spacing-150-20261215/health
D=$M/bin/Debug/net10.0/FoodMeasure.dll
DOTNET=D:/tools/dotnet/dotnet.exe
PY=$(python -B -c 'import sys; print(sys.executable.replace(chr(92),"/"))' | tr -d '\r')
# HEAD는 2단계 결과 커밋. 후속 브랜치라면 해당 커밋 SHA로 대체한다.
REF=HEAD
Q=$(mktemp -d D:/project/muyeok-measure-XXXXXXXX)
OLD=$Q/before
NEW=$Q/after
OUT=$Q/result
mkdir "$OLD" "$NEW"
for tree in "$OLD" "$NEW"; do
  base=$REF
  if [ "$tree" = "$OLD" ]; then base=24cec8475c9ea88391f91e54e12c8e45073e5bb7; fi
  git -c core.autocrlf=false archive "$base" game/core balance-data tools/exp2/measure/AutoProbe.cs | tar -xf - -C "$tree"
  git -c core.autocrlf=false archive "$REF" "$M" | tar -xf - -C "$tree"
  "$DOTNET" build "$tree/$M/FoodMeasure.csproj" -c Debug -warnaserror
  "$DOTNET" "$tree/$D" --self-test
done
"$PY" -B -X utf8 "$M/test_food.py" -v
```

다음은 **실측**이다. `OUT`은 아직 없는 새 측정 전용 디렉터리. `--under-lock` 자체는 잠금을 얻지 않는다. 구 입력은 줄바꿈 변환이 없는 건강검진의 `after.input.json`을 쓴다(24cec84의 balance 원본과 바이트 동일). 실측과 기존 증거 검산 모두 수정 후 입력이 기준에서 `auto_trade.provision_padding_days` 2일 키만 추가한 것인지 먼저 검사한다. 시드별 가격 난수가 재고 순서에 따라 배정되므로 도시·품목·생산 목록 등을 포함한 기존 키의 순서까지 대조한다. 순서나 다른 밸런스 변경이 섞이면 측정을 시작하지 않는다.

```bash
"$PY" -X utf8 D:/tools/bench_lock/bench_lock.py run --owner 무역지피티 --purpose '자동 교역 식량 보충 전후' --max-minutes 60 -- \
  "$PY" -B -X utf8 "$M/food.py" run --under-lock "$OLD/$D" "$H/after.input.json" "$NEW/$D" "$NEW/balance-data/p0_economy.json" "${OUT:?}"
```

**기존 증거 검산만**: `python -B -X utf8 tools/food/measure/food.py verify "$OUT"` (빌드·잠금·시뮬레이션 없음). 건강검진 폴더는 양쪽 명령에서 `--health 경로`로도 지정 가능하다. `manifest.json`은 전·후 DLL과 `before/`, `after/` 아래 입력·시드별 JSON의 SHA-256을 담고, `FOOD.md`는 원자료에서 재생성해 바이트 대조한다. 증거 보관 시 줄바꿈 변환에 주의한다.

- `auto`는 EXP2 `Seven/Run` 그대로다. 전 140행 모두 노선·모드·상황·시드·목표일 키로 24cec84의 `after.<seed>.json`과 중첩 필드까지 대조한다. `food`는 같은 키의 별도 `Party` 관측이다. 매일·자연 경계·단일 CatchUp의 메모리 상태를 대조한다.
- `slots`는 기한이 지난 식료품과 교역용 식료품도 포함한 물리 점유 칸, `usable`은 `FoodCarried`다. 인덱스 0은 첫 출발 직후, 1부터는 해당 일 경계 처리 후. 누적 평균은 0일과 파산 뒤를 제외한다.
- `passes`는 `CashBook`에서 `ActiveJourney != null`인 `buy`만 기록한다. `at`은 게임 일수, `cost`는 실제 총지출이다. `flows`는 부호 있는 현금 증감이며 `closed`+`current`의 매출과 매입·식비를 검산한다. 강제 곡물과 여관은 식비에는 들어가지만 경유 매입에서는 뺀다.
