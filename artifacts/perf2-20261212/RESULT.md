# PERF2 — 오프라인 교역 성능과 동일성

기준 `4649c8b`(게임·데이터는 `67b801e`와 동일). Windows, .NET SDK 10.0.404. 공유 슬롯에서 순차 실행. 원래 Debug 19번 20초 미만 기준을 유지했다. 시간은 초, 용량은 실제 할당 바이트(생존 크기가 아님). 단회 비교이므로 작은 차이를 개선으로 단정하지 않는다.

## 단계별 Debug와 저장 대조

|단계|정식 19|6도시|12도시|시험 40도시|12도시 할당|정지 %|01~40·저장·혼합 120·UI 8|
|---|---:|---:|---:|---:|---:|---:|---|
|기준|7.3|7.729431|7.435458|7.954775|991,226,936|0.71277|[PASS](s0/check.log)|

## 같은 21,600일: 구성·정지·세대별 수집

|단계·도시|구성|초|정지 ms|정지 %|0/1/2세대|할당 B|Debug 대비 배율|
|---|---|---:|---:|---:|---|---:|---:|
|s0·6|Debug|7.729431|81.7670|1.05787|214/1/1|1,789,422,304|1.000×|
|s0·6|Release|5.756800|83.8720|1.45692|211/6/1|1,769,271,096|1.343×|
|s0·12|Debug|7.435458|52.9980|0.71277|118/0/0|991,226,936|1.000×|
|s0·12|Release|5.294824|52.2670|0.98713|115/0/0|969,527,168|1.404×|
|s0·12|ExportRelease|4.990483|47.7980|0.95778|116/0/0|970,412,504|1.490×|
|s0·40|Debug|7.954775|56.0540|0.70466|119/0/0|997,667,848|1.000×|
|s0·40|Release|5.143168|52.2680|1.01626|116/0/0|972,503,904|1.547×|

## 정식 19번 밖의 12도시 21,600일 (Debug)

|조건|단계|초|정지 %|할당 B|종료 시 활동 라이벌|완주 회차|성장 기록|
|---|---|---:|---:|---:|---:|---:|---:|
|auto|s0|16.507412|1.07415|3,520,094,304|1|1537|0|
|live|s0|9.377692|1.28151|2,091,038,296|1|0|1424|
|easy|s0|7.151264|0.71740|1,005,237,952|1|0|0|
|normal|s0|8.056689|0.68454|992,755,152|1|0|0|
|hard|s0|8.237891|0.75036|1,243,867,008|1|0|0|
|master|s0|9.877780|1.06848|2,157,366,664|1|0|0|
|five|s0|29.210588|1.06661|4,325,345,664|5|0|0|

## 방법과 재현

- 정식 시험: `dotnet build game/tests/Economy.Tests.csproj` 후 `dotnet run --no-build --project game/tests/Economy.Tests.csproj -- .`. 13번 1곳·19번 2곳의 경과시간만 제외하고 직전 단계 및 EXP1 suite4와 출력 전체 대조. `s*/suite.log` 원문, `check.log` 차이와 SHA-256, `host.log` CPU 표본 및 실행 전후 Godot·Lost Ark 확인, `ui.log`는 실제 렌더러 8종(기존 캡처를 덮지 않도록 스크래치 사본).
- `python artifacts/exp1-cities-20261211/performance/fixtures.py <저장소밖경로>` → `dotnet build artifacts/perf2-20261212/probe/Probe.csproj -c Debug` (Release도 별도) → `dotnet artifacts/perf2-20261212/probe/bin/Debug/net10.0/Probe.dll base 21600 <저장소밖경로>/n12` (n6, n40도 동일). 매번 새 프로세스, 시드 2026으로 별도 720일 예열 후 시드 7의 새 월드에서 CatchUp만 측정. Save() UTF-8 SHA-256은 타이머 밖에서 EXP1 s2와 대조. 실제 정지율 = GC.GetTotalPauseDuration 차이 ÷ 경과시간 × 100. 세대별 횟수는 합산하지 않음.
- 추가 경로는 위 명령의 마지막 세 인자를 `<조건> 720 .` 또는 `<조건> 21600 .`로 교체. 19번과 같은 플레이어 자금·라이벌 기본 시작 조건. auto는 플레이어만 자동 해금 전력에 맞춰 일반마를 넣은 저장을 불러와 코른펠트 → 티엘 → 잘츠브뤼크를 순환, live만 잡음·사건·성장 활성. easy/normal/hard/master는 판단 차이만 반영. five는 기존 한 곳에 티엘·잘츠브뤼크·라마르슈·홀츠하펜 출발 상단을 추가한 시험용 사본이며 기획 수치가 아니다. 모든 단계에서 추가 7경로의 720일 해시도 기준과 대조.
- `dotnet build game/Muyeok.csproj -c ExportRelease`, `dotnet build artifacts/perf2-20261212/probe/Probe.csproj -c ExportRelease -p:UseGameAssembly=true -p:Optimize=true`. 해당 DLL로 같은 base 실행. `build.log`에서 실제 게임 어셈블리 최적화 설정 확인. PC의 Godot 내보내기 템플릿이 없어 패키지 실행 시간은 미확인. 어셈블리 측정에 엔진 초기화나 화면 비용은 포함되지 않는다.
- [검사기](probe/check.py): `python -B artifacts/perf2-20261212/probe/check.py s0` (각 단계 이름 사용). [혼합 짐 시험](probe/Cargo.cs.txt)은 별도 .NET 10 콘솔의 진입점으로 `game/core/*.cs`와 함께 빌드해 EXP1 `followup/cargo_a.log`와 대조. `dotnet-trace collect --profile gc-verbose` 별도 실행의 GCAllocationTick 건수는 준비·저장 포함 표본이며 정확한 형식별 할당량이 아니다.

### [s0 할당 표본](s0/alloc.log)

```text
gc-verbose entire probe including warmup/save, ticks=9616
samples=3873 tickBytes=412924168 type=Lot
samples=2535 tickBytes=272811840 type=Lot[]
samples=689 tickBytes=73441648 type=Entry[System.String][]
samples=379 tickBytes=40401296 type=Entry[System.String,System.Double][]
samples=355 tickBytes=37847320 type=System.Int32[]
samples=220 tickBytes=23464520 type=System.Func`2[System.Double,System.Double]
```
