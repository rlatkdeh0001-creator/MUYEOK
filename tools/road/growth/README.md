# R2 길 성장 방치 측정

저장소 루트에서 실행한다. .NET 10 콘솔이 `game/core/**/*.cs`를 직접 컴파일한다. **R2 코어**(`TravelRules.Progression`, `WorldRoads.Upgraded`)와 `travel.progression`이 있는 실제 기본 데이터가 필요하다. R1 전용 코어나 모의 이벤트로 대체하지 않는다.

```bash
D=D:/tools/dotnet/dotnet.exe
P=tools/road/growth/RoadGrowth.csproj
DATA=balance-data/p0_economy.json
OUT=artifacts/road-tiers-20261215/r2-growth

# 단위 검사: 메모리의 가상 이력·표만 사용. 게임 실행이나 실측 자료 생성 없음.
"$D" run --project "$P" -- --self-test

# 측정 담당자만, 외부 측정 잠금을 이미 확보한 상태에서 신규 폴더로 한 번 실행
"$D" run --project "$P" -- --under-lock "$DATA" "$OUT"

# 재측정 없이 원본 입력·원자료·표 검산 (읽기 전용)
# 저장소에 보존된 결과는 이후 밸런스 변경·줄바꿈 변환과 무관하게 DATA="$OUT/input.json"으로 검산한다.
"$D" run --project "$P" -- --verify "$DATA" "$OUT"
```

`--under-lock`은 잠금을 잡지 않는다. 기존 폴더·파일을 덮어쓰지 않는다. 성공은 종료 코드 0, 자료·실행 오류는 1, 인자 오류는 2다. Godot, 기존 시험 및 사용자 저장 파일은 쓰지 않는다.

## 관측과 검산

- 입력 바이트의 SHA-256을 기록한다. 28도시·67접경 쌍, 코른펠트, 시드 2026, 보통 라이벌 1명. 기본 자금 500인 새 세계에서 `CatchUp(21600)` 후 **실제** 도달일과 파산 여부를 따로 남긴다. `OfflineReport.Days`는 요청량이므로 도달일로 쓰지 않는다.
- 다른 새 세계를 만든 **뒤** 관측자만 `DebugSetCash(1000000m)` 한 번, 라이벌은 그대로 500이다. 교역·이동을 지시하지 않고 사건·시세 잡음·마물·성장 등 규칙은 바꾸지 않는다. 시작과 `CatchUp(360)`, `CatchUp(360)`, `CatchUp(20880)` 직후에 각각 0·360·720·21600일(60년)인지 관측자·시장 시계로 확인한다. 관측자 파산이나 미도달은 실패다.
- `growth.json`: `baseline`은 기본 자금 대조군, `split`은 연속 방치, `single`은 별도 새 세계에서 관측자만 같은 금액으로 맞춘 단일 `CatchUp(21600)`이다. `points`는 실제 `WorldRoutes` 복사본과 다섯 등급별 개수, `changeCount`는 당시까지 수신한 누적 이벤트 수다. `changes`는 개통·승급 원순서, `cityNames`는 도시 ID별 한국어명이다.
- 시작 지도에서 각 구간의 이벤트를 받은 순서대로 재생한다. 양방향을 한 쌍으로 보고 `none → dirt → gravel → paved → imperial`의 한 단계 이동만 인정한다. 누락·중복·날짜 역행·구간 이탈·강등·시점별 실제 지도와의 차이를 거부한다. 분할과 단일의 전체 이벤트열, 최종 지도와 자금·파산 상태, 메모리 내 `sim.Save()` 문자열의 UTF-8 SHA-256이 같아야 한다.
- `R2.md`: 시점별 등급 집계와 변하지 않은 쌍을 포함한 67쌍의 한글 변화표. 금액은 표에서만 소수 둘째 자리까지 표시한다. 생성 직후에도 `--verify`와 같은 검산을 한다. 원자료에서 이력을 재생하고 원본 입력·집계로 JSON과 표를 다시 만들어 바이트 단위로 대조한다. 이 검산은 재시뮬레이션이나 원자료 진위 증명은 아니다.
