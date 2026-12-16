# 검산과 재현 — W2 한쪽 판정

- 기준 `23d7efa10eeb82d1bd23cceb37869ebc510e937f`, 지시서 `git show 65c59a6:docs/production/instructions/WAR_W2_20261216.md`의 추가 지시. [원 W2](../war-w2-20261216/RESULT.md)와 [외국 판매 진단](../war-w2-foreign-food-20261216/RESULT.md)은 이전 계약 자료다.
- 실측 직전 Git 트리 `668cec224cd4d2354072eef89bc3f4e082b9c572` → [공통 수치 반영 트리](qa/tuned-src.log) `a3f06be42c9660b36a07e7cdd51d2f6140601866`. 차이는 `balance-data/p0_economy.json`의 비율 `0.1 → 0.04` 한 줄. 트리 ID는 커밋 SHA가 아니다. 두 트리에서 `game/core` = `ea583e2a68be8edb7810cb0a6991ebfaffe04e6b`, `tools/war/measure` = `bac26fc31d7a5cc8161170037c37bbde2000d22f`. 최종 데이터(LF)는 `off-90-0.04/input.json`과 바이트 동일, 선택한 켜짐 입력과는 `auto`만 다르다.
- [실측 전 검토 대상 대조](qa/sum2-review-match.log). 수치 반영 이후 게임과 계측기 C#은 불변이며, 검증 자료 외에는 `tools/war/measure/check.py`의 표 출력만 보정했다. 납품본의 `tools/war/measure`는 `0987e1e7d278beea9a44ab2e5217e2ca1db14189`다. `git diff --binary 23d7efa <납품커밋> -- balance-data game/core tools/war/unilateral tools/war/measure`의 SHA-256은 `6ebad91031a1457282e7165611a5226e96350eb4652f52e06c1e95da50528f8b`다. 중간 트리가 없어도 납품 커밋과 동봉한 입력으로 재현한다.
- 실제 네 번 사용한 `sum2` Release DLL SHA-256: `74d6d1e971b353ad156f248388bfb34c496078a424d03916cbd25873c31629dd`. 동봉한 `qa/check-*.log`는 해당 DLL과 입력, gzip, 표를 대조한 기록이다. 별도 `tuned` 경로의 최종 같은 소스 재빌드 DLL은 `30e7071cbe67d93051a01eaccb078d4b2e712a9ba7a7759a397354041d12b046`이며 실측 바이너리로 대신하지 않았다. 바이너리는 커밋하지 않는다.

## 1. 기존 결과 읽기만 하기

납품 커밋의 루트에서 Git Bash, Hermes Python 3.14.9(표준 라이브러리), .NET SDK 10.0.404, Godot 4.6.3 .NET 콘솔판을 사용했다. `P`에는 현재 Hermes Python의 전체 경로를 쓴다. 모든 예시는 같은 셸에서 순서대로 실행한다. 게임 일반 실행은 없다.

```bash
set -euo pipefail
unset MUYEOK_BOOKS_DIR
export DOTNET_ROOT=D:/tools/dotnet
D=D:/tools/dotnet/dotnet.exe
G=D:/tools/godot-dotnet/Godot_v4.6.3-stable_mono_win64/Godot_v4.6.3-stable_mono_win64_console.exe
P=$(python -c 'import sys;print(sys.executable.replace(chr(92),"/"))' | tr -d '\r')
E=artifacts/war-w2-unilateral-20261216
M=tools/war/measure
cases=(on-90-0.1 on-200-0.1 on-90-0.04 off-90-0.04)
for n in "${cases[@]}"; do
  a="$E/measure/$n"
  "$P" -B -O -X utf8 "$M/check.py" "$a" "$a/input.json" --verify
done
"$P" -B -X utf8 "$E/audit.py" | cmp - "$E/qa/audit.log"
"$P" -B -X utf8 "$E/test_evidence.py" -v
"$P" -B -O -X utf8 "$E/test_evidence.py" -v
(cd "$M"; "$P" -B -X utf8 -m unittest -v test_check test_attack; "$P" -B -O -X utf8 -m unittest -v test_check test_attack)
for n in initial-on-90 on-0.0001 initial-off-90; do
  a="artifacts/war-w2-20261216/measure/$n"
  "$P" -B -O -X utf8 "$M/check.py" "$a" "$a/input.json" --verify
done
```

`--verify`만 쓰면 DLL은 해시 형식만 확인한다. 최초 실측 DLL이 있으면 `--dll <그 DLL 경로>`를 더한다. `check.py`는 입력·gzip 해시와 설정, 날짜/인구/국경/단계, 나라별 원유입에서 계산한 적립, 상단 판매와 매칭, 소문·장부를 검산하고 `TABLES.md`를 바이트 비교한다. 도시별 재고 계산 자체를 Python에서 모사한 것은 아니다. `audit.py`는 별도 집계다. 전운·전쟁의 첫날만 뽑아 참여와 쌍의 간격을 구분하고 꺼짐 원자료를 구 버전과 대조한다. 상단의 부분 적립이 가능한 상한에 닿으면 단순 집계를 거부한다. 그 경우 `check.py`의 잔여량 계산을 쓴다. 출력 로그 비교는 Windows에서의 줄 끝을 전제로 한다.

보정 전 검토 트리는 `cfd3ed9e6a2b926aaee4e18b5e9e56ab41cedb46`이다. `audit.py`는 옛 행의 유일한 `people` 바로 앞에 세 나라의 `raw:0, credited:0`만 담은 `npc`를 한 번 삽입해 기대 바이트열을 만든다. 새 행 전체가 이와 같아야 한다. 원자료와 집계 로그의 자동 꺼짐 `NPC raw` 0은 미측정 표시다. `test_evidence.py`는 원본을 보존하고 첫 행만 메모리에서 변조한다. 보정 전 실패 로그의 추가 PASS 줄은 변조를 놓친 반례다.

게임·입력·실측 DLL·일별 원자료를 바꾸지 않고 네 표를 다시 생성했다. `off-90-0.04`는 NPC 원유입과 일평균 45행에 `미측정`을 표시하고 적립은 0을 유지한다. `on-90-0.1` 10년 전체 평균은 16,803일 ÷ (10 × 360) = 4.6675년이므로 세 자리 십진 표시를 4.667에서 4.668로 바로잡았다. 나머지 두 표는 바이트가 같다. `qa/check-*.log`의 `trials/`는 동봉한 `measure/`에 해당한다.

## 2. 고정 사본에서 정식 시험 및 호환성 확인

`HEAD`는 이 변경의 납품 커밋으로 지정한다. 두 사본을 새 디렉터리에만 만든다. `base`에는 이전 코어와 이전 데이터를 함께 쓴다. 기존 결과 파일이나 사용자 저장을 재사용하지 않는다.

```bash
Q=$("$P" -B -c 'import tempfile,pathlib;print(pathlib.Path(tempfile.mkdtemp(prefix="war-w2-",dir="D:/project")).as_posix())' | tr -d '\r')
for spec in base:23d7efa final:HEAD; do
  dst="$Q/${spec%:*}"; mkdir "$dst"
  git -c core.autocrlf=false archive "${spec#*:}" -- game balance-data tools/{road,exp2,spacing,food,workshop}/checks tools/spacing/guard tools/war artifacts/exp1-cities-20261211/checker.log artifacts/road-tiers-20261215/r1-measure/start.input.json | tar xf - -C "$dst"
  (cd "$dst"
   for c in game/tests/Economy.Tests tools/road/checks/Road.Tests tools/spacing/checks/Spacing.Tests tools/food/checks/Food.Tests; do
     "$D" run -c Debug --project "$c.csproj" -- .
   done
   "$D" run -c Debug --project tools/workshop/checks/Workshop.Tests.csproj -- balance-data/p0_economy.json)
done
cmp "$Q/final/balance-data/p0_economy.json" "$E/measure/off-90-0.04/input.json"
(cd "$Q/base"; "$D" run -c Debug --project tools/war/checks/War.Tests.csproj -- balance-data/p0_economy.json)
(cd "$Q/final"; "$D" run -c Debug --project tools/war/unilateral/OneSide.Tests.csproj -- balance-data/p0_economy.json; "$D" build game/Muyeok.csproj -warnaserror)
```

기준/최종 `qa/base/`, `qa/final/` 원문을 유지했다. 정식 비교는 PASS 순서와 나머지 출력 전체를 확인하며, 경제 13·19의 경과 초와 각자 실제 LF 입력에 맞는지 검사한 지도 SHA 외에는 치환하지 않는다. 교차 대조는 상대 사본의 절대 `--project` 경로로 `run -c Debug --no-build`하고 현재 사본의 `.` 또는 `balance-data/p0_economy.json` 인수를 유지한다. 경로 명칭 `before=base`, `tuned=final`. 구 W2 22건은 구 계약 기록이며 현행 한쪽 판정 시험은 `OneSide.Tests`다.

```bash
mkdir "$Q/v4" "$Q/v4-wars"
for p in "$E"/qa/probes/*.txt; do
  b=${p##*/}; b=${b%.txt}
  case "$b" in
    *.csproj) cp "$p" "$Q/base/$b"; cp "$p" "$Q/final/$b" ;;
    *.cs) cp "$p" "$Q/$b" ;;
  esac
done
for x in base:write final:read; do
  (cd "$Q/${x%:*}"
   "$D" run --project Carry.csproj -- "${x#*:}" ../v4
   "$D" run --project Legacy.csproj -- "${x#*:}" ../v4-wars)
done
(cd "$Q/final"; "$D" run --project Continuity.csproj --)
```

`Carry`는 기존 `tools/food/checks/legacy/Program.cs`를 쓴다. `Legacy`는 구 자동 전운이 시작되도록 두 나라에 판매한 후 옛 4개 단계 저장을 생성한다. `Continuity`는 최종 입력에서만 자동을 켜고 실제 일 단위 처리·일괄 처리·재저장을 대조한다. 이 보조 소스는 QA용 텍스트로만 보관한다.

정밀도 검산: `qa/raw-tuned.log`의 `FLOW share 번호 x y z 원유입 적립 증가량`과 `qa/tuned-spread.log`의 `WIDE share 번호 x y z 증가량 JSON`은 아퀴타니아 3개 풀의 통제 실험이다. `x,y,z`는 각 보충량의 불변 `R` 표기다. 아래 코드는 저장된 관측값을 다시 검산한다. 도시 순서를 바꾼 실제 저장 반례는 `OneSide.Tests`가 실행한다.

```bash
"$P" -B -X utf8 -c 'from decimal import Decimal as D
from fractions import Fraction as F
from pathlib import Path
import sys,json
for path,count in zip(sys.argv[1:],(1280,960),strict=True):
 lines=Path(path).read_text(encoding="utf8").splitlines(); assert len(lines)==count
 for line in lines:
  kind,s,i,x,y,z,*tail=line.split(); raw=F(x)+F(y)+F(z); credit=round(raw*F(s),9)
  if kind=="FLOW": a,b,c=map(F,tail)
  else:
   assert kind=="WIDE"; c=F(tail[0]); v=json.loads(tail[1],parse_float=D); a,b=F(v["raw"]),F(v["credited"])
  assert a==raw and b==c==credit
 print("PASS",path,count)' "$E/qa/raw-tuned.log" "$E/qa/tuned-spread.log"
```

## 3. 저장 분리 UI 시험

```bash
for target in ui save; do
  mkdir "$Q/$target"; cp -r "$Q/final/balance-data" "$Q/$target/"
  git -c core.autocrlf=false archive HEAD -- game | tar xf - -C "$Q/$target"
done
cp "$Q/final"/tools/war/guard/{WarUiGuard.cs,war_ui_guard.gd} "$Q/ui/game/"
cp "$Q/final"/tools/spacing/guard/{SaveGuard.cs,save_guard.gd} "$Q/save/game/"
(cd "$Q/ui"; "$D" build game/Muyeok.csproj -warnaserror; "$G" --path game --script res://war_ui_guard.gd --resolution 1280x720 --max-fps 60 --quit-after 1800 -- --out "$Q/captures")
(cd "$Q/save"; "$D" build game/Muyeok.csproj -warnaserror; "$G" --headless --path game --script res://save_guard.gd --quit-after 1800)
```

`WarUiGuard`는 준비 전에 `UseSave=false`와 고유 `UserRoot`를 설정한다. 저장 시험도 독립 경로를 쓴다. `qa/save-tuned.log`의 잘못된 파일 거절·백업 불가 메시지는 의도한 입력이다. 세 PNG의 문구와 위치는 직접 확인하며 런타임 시드가 다른 화면의 픽셀 일치를 요구하지 않는다.

## 4. 새로 실측할 때만 — 공용 잠금

기존 결과 검산과 별개다. 다시 측정한다면 `Q` 아래의 비어 있는 새 경로만 쓴다. `--under-lock` 자체는 잠금이 아니므로 단독 실행하지 않는다. 아래는 `bench_lock.py run`의 자식으로 실행하는 방법이다.

```bash
"$D" build "$Q/final/$M/Measure.csproj" -c Release -warnaserror
dll="$Q/final/$M/bin/Release/net10.0/Measure.dll"
for n in "${cases[@]}"; do
  input="$E/measure/$n/input.json"; out="$Q/run-$n"
  test ! -e "$out"; test ! -e "$out.log"
  "$P" -B -X utf8 D:/tools/bench_lock/bench_lock.py run --owner 무역지피티 --purpose "MUYEOK W2 한쪽 재현 $n" --max-minutes 60 -- "$D" "$dll" --under-lock "$input" "$out" 2>&1 | tee "$out.log"
  "$P" -B -X utf8 "$M/check.py" "$out" "$input" --dll "$dll"
  "$P" -B -O -X utf8 "$M/check.py" "$out" "$input" --dll "$dll" --verify
  cmp <(gzip -dc "$E/measure/$n/daily.jsonl.gz") <(gzip -dc "$out/daily.jsonl.gz")
done
```

새 빌드는 새 DLL 해시로 검증하고 일별 JSON을 비교한다. 원래 `manifest.json`이나 `TABLES.md`에 다른 DLL 해시를 덮어쓰지 않는다. 관측 단위는 입력당 5 × (D0~D10800) = 54,005행, 스냅숏 20개다. 잠금 근거에는 해당 실측의 소유자·목적·시각만 남겼다.
