# R1 길 등급 비교

저장소 루트에서 Git Bash로 실행한다. `game/core`와 `tools/exp2/measure`의 C#을 같은 프로젝트에 링크하고 EXP2의 Python 검산 함수를 읽는다. 기존 실행기의 거리÷25 기준표나 750km 고정 단언은 호출하지 않는다. 게임·공식 시험·FPS를 실행하지 않는다.

```bash
PY=$(python -B -c 'import sys; print(sys.executable)')  # Hermes Python 환경에서
M=tools/road/measure
D:/tools/dotnet/dotnet.exe build "$M/RoadMeasure.csproj" -c Debug
"$PY" -B -X utf8 "$M/test_road.py" -v
```

기능 시험은 EXP2 사본 또는 R1 시작 데이터로 가능하다. 실제 코어의 편도·자동 이동과 전력 회피/도주 분기를 확인한다. 확률·마물 종류를 고정한 메모리 사본은 분기 시험용이다. `mock_report.py`와 `test_road.py`의 모의 입력·프로세스·시간은 메모리 안에서만 표와 오류 처리를 시험한다. **실측이 아니며** 측정 명령에서는 불러오지 않는다.

## 실제 실행 (측정 담당자만)

승급 입력을 받아들이는 R1 코어와 R1 시작 JSON을 배치한 뒤 다시 Debug 빌드한다. `OUT`은 존재하지 않는 경로를 쓴다. 아래 `run`은 외부 잠금을 한 번만 건다. 이미 해당 측정 잠금 안이라면 안쪽 Python 명령만 실행한다. `--under-lock` 자체가 잠금을 획득하는 것은 아니다.

```bash
OUT=artifacts/road-tiers-20261215/r1-measure
"$PY" -X utf8 D:/tools/bench_lock/bench_lock.py run --owner 무역지피티 --purpose 'R1 두 지도 자동·라이벌·독립19' --max-minutes 60 -- \
  "$PY" -B -X utf8 "$M/road.py" run --under-lock balance-data/p0_economy.json "$OUT"
# 재계측 없이 입력·원자료 검산 및 표 바이트 대조
"$PY" -B -X utf8 "$M/road.py" verify "$OUT"
```

- `start.input.json`은 원본 바이트, `imperial.input.json`은 `routes_km` 36쌍에 대응하는 `travel.links[].tier`만 `imperial`로 바꾼 비교용 사본. 서쪽 3쌍의 위치, 흙길 33쌍, 미건설 31쌍과 5배율을 검산한다. 미건설은 `none` 그대로다. 원본은 쓰지 않는다.
- `start.json`, `imperial.json`: 통제 편도 `drives`, 고정 7노선 두 모드 `auto`, 실도로 36쌍 자동 왕복 `roundTrips`, 라이벌 `rivals`, 서쪽 자동 이동 `west`. `*.19.json`은 독립 타이머 원문, `manifest.json`은 파일·DLL SHA-256과 종료 코드, `R1.md`는 원자료를 다시 읽어 만든 비교표다. 기존 출력 폴더에는 재실행하지 않는다.
- `run`은 독립 19번이 20초 이상이면 반대편까지 실행하고 표에 FAIL을 남긴 뒤 종료 코드 1을 돌려준다. `verify` 성공은 파일과 표의 일치이지 시간 기준 통과가 아니다. 공식 01~44와 별개다.

## 계산과 해석

- 통제 편도: 시작 일행, 직접 몰기·라이벌·사건·마물·식량 소비 끔. 67쌍 각각은 `BeginDirectTravel`, 고정 노선의 중복 없는 방향별 정차지 쌍은 `BeginTravel`. `AdvanceTo`로 실제 다음 일 경계·경유지까지 전진해 도착 시각을 읽고 ETA와 대조한다. 마차·낙타가 없는 시작 일행의 직통과 경유 노선 전부를 입력에서 재구성한 `Σ 구간 km` 및 `Σ(구간 km ÷ (25 × 등급 배율))`로 추가 검산한다. 기존 도로는 실측표 `routes_km`, 미건설 접경은 도시 중심 사이 직선 거리 × `distance_mult`를 쓴다.
- 자동: EXP2 `Party/Run`의 전력 20, 72칸, 현금 10,000, 시드 2529, 사건·마물 켬, 라이벌 없음. 360일과 720일 누적 스냅숏이다. 정차지 커서가 변한 시각으로 구간별 실주행을 재고, 마지막 복귀 시각 ÷ 완주 수로 바퀴 평균을 낸다. 미완료 바퀴는 평균에서 제외하되 현금 일당은 기말·시작 현금 차 ÷ 실제 경과일(파산 시 중단)이다. `baseDays`, `baseLapDays`는 EXP2 원자료의 거리 환산값으로 표에 쓰지 않는다. 경계별 관측 세계를 단일 `CatchUp` 재생의 저장값과 대조한다.
- 마물: `Simulation.DayTick → RollEncounter`는 일 경계에 주행 중이고 파산·지연 상태가 아니면 위험도 확률과 사건 배율로 추첨한다. `monster_avoided`는 전력 조건으로 마물이 먼저 피한 경우, `encounter`는 실제 대응이 필요한 잡힘이다. 전체는 둘의 합이며, 잡힘은 승+패+도주+포션과 일치해야 한다. 속도로 추격을 따돌리는 판정은 이 경로에 없다. 서쪽 티엘↔베스트하임은 별도 자동 재생으로 매 구간과 전 경과의 등급, 마물 종류·전력 조건, 대응을 검산한다. 직전 속도는 틱에 들어갈 때의 배율이고, 지연 해제일에도 추첨될 수 있다. 같은 왕복 행과 중복 합산하지 않는다.
- 라이벌: EXP2 `Rivals`의 live/시험 20 조건 각각 시드 2026, 난이도별 독립 세계. 관측자 증액 전 라이벌 시작금 확정. `Worth`(현금+보유 동물·마차 가격+짐 원가) 내림차순, 동률 공동 순위다.
- 독립 19번: EXP2 `Offline19` 그대로, 입력별 새 Debug 프로세스. 보통 1곳, 코른펠트, 관측자 100만, 라이벌 500, 잡음·사건·성장·일괄 처리·짐 병합 끔, 마물 켬. 시드 2026으로 720일 예열하고 시드 7 새 세계의 `CatchUp(21600)`만 한 번 잰다. 실행 순서는 시작 → 승급이다.
