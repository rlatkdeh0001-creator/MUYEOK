# 28곳 지도 건강검진

저장소 루트의 Git Bash에서 Hermes Python을 사용한다. 아래 두 절차는 독립적이다. 기록한 표만 확인할 때는 재측정하지 않는다.

## 기존 증거 검산 (빌드·잠금 불필요)

```bash
EVIDENCE=artifacts/city-spacing-150-20261215/health
python -B -X utf8 tools/health/test_health.py -v
python -B -X utf8 tools/health/test_sample.py --check game/tests/fixtures/road-28.json "$EVIDENCE/before.2026.json"
python -B -X utf8 tools/health/health.py verify "$EVIDENCE"
```

## 새로 측정 (공용 잠금 필요)

같은 코어로 입력만 바꾸는 비교다. 코어 변경 자체를 비교하려면 양쪽 커밋에서 각각 빌드하고 해당 입력의 결과끼리 대조한다. `--under-lock`은 잠금을 대신하지 않는다. `run`이 출력 폴더를 직접 만들기 때문에 `OUT`은 아직 없는 경로여야 한다.

```bash
PY=$(python -B -c 'import sys; print(sys.executable.replace(chr(92),"/"))' | tr -d '\r')  # Hermes Python
OUT="artifacts/city-spacing-150-20261215/health-rerun-$(date +%Y%m%d-%H%M%S)-$$"
D:/tools/dotnet/dotnet.exe build tools/health/Health.csproj -c Debug && \
"$PY" -X utf8 D:/tools/bench_lock/bench_lock.py run --owner 무역지피티 --purpose '28곳 건강검진 전후' --max-minutes 60 -- \
  "$PY" -B -X utf8 tools/health/health.py run --under-lock game/tests/fixtures/road-28.json balance-data/p0_economy.json "$OUT" && \
"$PY" -B -X utf8 tools/health/health.py verify "$OUT"
```

- 1단계 `before`는 `733b52c`의 28곳, `after`는 재배치 후 입력이다. 입력 사본 `*.input.json`, 시드별 `*.{2026,2529,7,42,12345}.json`, 해시 `manifest.json`, 원자료에서 다시 만든 전후 표 `HEALTH.md`를 남긴다. 바이트 검산 대상 JSON의 줄바꿈은 변환하지 않는다.
- EXP2 `Seven/Run`의 자동 두 모드 및 단일 CatchUp 대조, `Cities`, R1 `Drive`의 통제 편도를 재사용한다. 게임이나 사용자 세이브에 접근하지 않는다. 전선은 각 시드의 별도 시장에서 전운을 시작해 양국 도시 목록을 읽고 건설된 직결 링크와 대조한다.
- `rivals`는 live와 시험 20 각각 4단계, 360·720일까지 관측한다. 코른펠트에 대기하는 관측자만 증액한다. `ledgers[].entries`는 하루마다 새 줄을 보존한 전체 장부다. `departures`는 출발할 때의 실제 경로와 km로, `trip`으로 닫힌 여정만 평균에 포함한다. `elapsedDays`는 파산 시 멈춘 라이벌 시계다. `auto[].days`도 실제 경과일이다.
- 1단계는 경제 합격선이 없다. 정식 01~44 및 옛 51개와 별개이며 시간·FPS는 측정하지 않는다. 개발 표본은 `run` 및 `verify` 양쪽에 `--sample`을 붙인다(시드 2026만). 외부 빌드 시 `run --dll 경로`로 Debug DLL을 지정할 수 있다.
