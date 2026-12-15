# 4단계 전후 비교 재현

결과 커밋의 루트에서 Git Bash로 실행한다. `python`은 Hermes 환경의 Python이다. 저장소에 빌드 산출물을 남기지 않도록 두 빌드를 새 디렉터리에서 분리한다. 측정 전용 소스만 양쪽에 같게 둔다. 게임과 입력은 각각 자기 커밋에서 가져온다. `--under-lock`은 잠금을 대신하지 않는다.

```bash
set -eo pipefail
unset MUYEOK_BOOKS_DIR
PRE=38348ec07aac6e9c270486b6e38a5bbdd5c1397c
POST=$(git rev-parse HEAD) # 4단계 결과 커밋
Q=$(mktemp -d D:/project/muyeok-workshop-XXXXXXXX)
D=D:/tools/dotnet/dotnet.exe
P=$(python -c 'import sys;print(sys.executable.replace(chr(92),"/"))' | tr -d '\r')
M=tools/workshop/measure
I=balance-data/p0_economy.json
DLL=$M/bin/Debug/net10.0/WorkshopMeasure.dll
for side in before after; do
  ref=$POST
  if [ "$side" = before ]; then ref=$PRE; fi
  mkdir "$Q/$side"
  git -c core.autocrlf=false archive "$ref" -- game/core balance-data tools/health tools/road/measure tools/exp2/measure | tar -xf - -C "$Q/$side"
  git -c core.autocrlf=false archive "$POST" -- "$M" tools/workshop/health_pair.py | tar -xf - -C "$Q/$side"
  (cd "$Q/$side"; "$D" build "$M/WorkshopMeasure.csproj" -warnaserror; "$D" build tools/health/Health.csproj)
done
cd "$Q"
"$P" -B -X utf8 "after/$M/test_report.py" -v
for side in before after; do
  "$P" -B -X utf8 D:/tools/bench_lock/bench_lock.py run --owner 무역지피티 --purpose "공방 원료 공급 $side" --max-minutes 60 -- "$D" "$side/$DLL" measure "$side/$I" "$side.json" --under-lock
done
for action in report verify; do
  "$P" -B -X utf8 "after/$M/report.py" "$action" before.json after.json WORKSHOPS.md --files "before/$I" "before/$DLL" "after/$I" "after/$DLL"
done
"$P" -B -X utf8 D:/tools/bench_lock/bench_lock.py run --owner 무역지피티 --purpose '공방 전후 지도 건강검진' --max-minutes 60 -- "$P" -B -X utf8 after/tools/workshop/health_pair.py run --under-lock before after health
"$P" -B -X utf8 after/tools/workshop/health_pair.py verify health
```

이 결과 묶음을 검산할 때는 결과 커밋 저장소 루트에서 다음을 실행한다.

```bash
A=artifacts/workshop-npc-supply-20261215
python -B -X utf8 tools/workshop/measure/report.py verify "$A/measure/before.json" "$A/measure/after.json" "$A/measure/WORKSHOPS.md"
python -B -X utf8 tools/workshop/health_pair.py verify "$A/health"
```

두 비교의 전후 원본 입력은 `health/{before,after}.input.json`이며 [공방 측정 입력·DLL 지문](qa/measure-inputs.log)을 대조할 수 있다. 새로 빌드하면 빌드 위치·환경에 따라 DLL 해시가 달라질 수 있다. `--files`는 해당 실행의 **원본 파일**에만 사용한다. 원자료로 표를 재생성하는 검산은 빌드·계측 없이도 가능하다. 이 검산은 당시 DLL을 재실행하는 것이 아니다.
