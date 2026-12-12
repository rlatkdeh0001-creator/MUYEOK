# MUYEOK 오프라인 21,600일: 경제를 바꾸지 않고 더 빠르게 하는 방법

2026-12-12 · 무역지피티 독립 조사 · **제안·미확정** · 코드 기준 `main 97d6b1b` · 코드·데이터·시험 변경, 설치, 새 성능 측정 없음

**추천은 GC 설정 변경이 아니라, 현행 Debug 판정을 유지하면서 같은 시뮬레이션을 Release로도 비교하는 것이다.** 첫 코드 후보는 매매 때 물건마다 만드는 임시 객체다. 12도시 기본값에서 거래 전체가 2.326초인 반면 시장 전체는 0.299초였다. 시장의 날짜를 바꾸기 전에, 같은 거래를 같은 순서로 하되 계산 중 만드는 물건을 줄이는 편이 낫다. 3·4단계 옵션은 꺼 둔다.

### 출발점: 먼저 두 가지를 바로잡는다

- **`PollGC` 41.52%는 GC 정지율이 아니다.** [1단계 자체 순위](../../../artifacts/exp1-cities-20261211/performance/top10_raw.log)와 [포함 순위](../../../artifacts/exp1-cities-20261211/performance/inclusive.log)는 최적화 전 Debug에서 준비·저장까지 포함해 수집한 관리 스레드 표본이다. `dotnet-sampled-thread-time`은 스레드 스택을 주기적으로 보고 경과시간을 추정한다.[1] .NET 10의 Windows x64 재현 사례에서는 미리 만든 배열끼리 복사해 측정 루프의 할당·수집이 모두 0인데도 `PollGCWorker`가 99.4%였다. EventPipe가 스택을 얻으려고 스레드를 멈추는 과정 자체가 이 프레임을 만들 수 있다.[2][3] **MUYEOK의 실제 정지율과 표본 편향의 크기는 미확인**이다. 6.5초에 41.52%를 곱하거나, 이 표본을 빼고 나머지를 100%로 환산하지 않는다.
- **`Simulation.Plan`은 매매 계산이다.** `Simulation.cs:1005–1011,1065–1158`의 견적·체결 공용 함수다. 목적지·품목 선택은 `RivalCompany.cs:279–287,322–402`의 `BestPlan`·`LotFor`다. 당시 하위 호출 포함 비중은 각각 `Plan` 25.32%, `BestPlan` 6.44%, `ConsumeFood` 20.22%, `CargoSummary` 5.89%였다. 당시 `Lot.get_Good/get_Day`가 보이지만 지금은 `Simulation.cs:41–49`의 필드다. 당시의 `Left`·후보 선별도 이미 바뀌었다. 옛 비중은 후보를 찾는 단서일 뿐이다.
- **현재 기준은 따로 본다.** [정식 19번](../../../artifacts/exp1-cities-20261211/performance/suite4.log) 6.5초, 20초 미만 유지. [4단계 기본값 별도 계측](../../../artifacts/exp1-cities-20261211/performance/s4daily_12.log) 6.95504초, `Act` 4.367초(62.80%), `Trade` 2.326초(33.44%), `BestPlan` 0.789초, 식사 0.641초, 시세 기억 0.614초. 부모·자식이 겹치는 **포함 시간**이라 합산할 수 없다. `bytes=991,255,440`은 누적 할당 지표이지 최대 사용 메모리나 정지 시간이 아니다. 거래당 몇 바이트인지는 이 로그로 알 수 없다.

저장소 근거: [기존 결과 152~302행](../../../artifacts/exp1-cities-20261211/RESULT.md#속도-개선) · [앞선 조사](../research/SIM_PERFORMANCE_20261212.md) · [경제 규칙](../../design/ECONOMY.md) 23~34행 · [라이벌 규칙](../../design/RIVALS.md) 35~46행. 라이벌도 같은 시장과 시간을 쓰며 먼 도시의 실시간 가격을 볼 수 없다. 아래 `.cs` 파일은 별도 표기가 없으면 `game/core/` 기준이다.

## 1. 새 방법 비교

효과는 **실측 절감량이 아니라 후보의 규모**다. 절감 시간 예시는 해당 구간의 기록에 가정한 감소율만 곱한 값이다. 다른 행과 더하지 않는다. ‘안 바뀜’은 경제·난수·저장 결과를 보존한다는 채택 조건이며, 새 구현을 검증했다는 뜻이 아니다.

| 방법 | 출처(URL) | 근거 요약 | MUYEOK 적용 위치(파일:줄) | 결과 숫자 | 기대 효과(대략) | 위험 |
|---|---|---|---|---|---|---|
| ① Release 병행, 동적 PGO 실제값 확인 | [컴파일러](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-options/code-generation) · [Godot SDK](https://raw.githubusercontent.com/godotengine/godot/4.6.3-stable/modules/mono/editor/Godot.NET.Sdk/Godot.NET.Sdk/Sdk/Sdk.props) · [PGO](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-8/runtime) | 기본 최적화가 빌드별로 다르다. 동적 PGO는 .NET 8부터 기본 활성이다.[10][11][13] | `game/tests/Economy.Tests.csproj:1–10`, `game/Muyeok.csproj:1–9`, `game/tests/Program.cs:823–827` | 안 바뀜 | 전 구간 대상, 폭 미확인. Debug 자체 단축은 아님 | 다른 실행 구성·예열 효과를 코드 개선으로 오인 |
| ② 견적과 실물 생성을 분리하고 체결 임시 목록 재사용 | [C# 할당](https://learn.microsoft.com/en-us/dotnet/csharp/advanced-topics/performance) · [캡처](https://devblogs.microsoft.com/dotnet/understanding-the-cost-of-csharp-delegates) | 값만 필요한 경로와 실제로 객체가 남는 경로를 분리한다.[19][20] | `Simulation.cs:1005–1046,1065–1158`, `RivalCompany.cs:197–218,283–286` | 안 바뀜 | 거래 2.326초 중 25%면 약 0.58초. 견적만 바꾸면 이보다 작을 수 있음 | 부분 실패, 매입 순서, 원산지별 공적 |
| ③ 교역 레벨·말 합계를 변경 시만 갱신 | [핫패스](https://raw.githubusercontent.com/dotnet/skills/main/plugins/dotnet-diag/skills/analyzing-dotnet-performance/SKILL.md) · [예측 지표](https://www.paradoxinteractive.com/games/victoria-3/news/victoria-3-dev-diary-59-ai) | 매번 분류 목록·중복 제거 집합을 만들지 않고 원본의 변화만 반영한다.[8][33] | `Simulation.cs:163–205,228–231,324–342,421,915–929,1052–1061` | 안 바뀜 | 중~큼. 옛 `TotalTradeLevel` 포함 15.31%, 현행 분리 시간 미확인 | 공개 XP 직접 수정과 불러오기 누락 |
| ④ 개별 짐을 유지한 채 연속 구간 색인 | [Factorio](https://www.factorio.com/blog/post/fff-176) · [Godot CPU](https://docs.godotengine.org/en/4.6/tutorials/performance/cpu_optimization.html) | 변하지 않는 구간은 순회 대신 경계만 갱신한다.[32][28] | `Simulation.cs:232–245,655–709,958–977`, `SimulationBatches.cs:67–82` | 안 바뀜 | 식사 0.641초 중 절반이면 약 0.32초. 요약은 별도 | 같은 날 다른 단가·조기 만료·중간 삭제 |
| ⑤ 시장에 나온 품목 목록 재사용·시세 사본 보호 | [컬렉션](https://raw.githubusercontent.com/dotnet/skills/main/plugins/dotnet-diag/skills/analyzing-dotnet-performance/references/collections-and-linq.md) · [캡처](https://devblogs.microsoft.com/dotnet/understanding-the-cost-of-csharp-delegates) | 고정 키 탐색과 매번 달라지는 관측값 생성을 분리한다.[21][20] | `Simulation.cs:950–953`, `MarketGrowth.cs:72–82,125–127`, `SimulationMeet.cs:275–278` | 안 바뀜 | 46,572회, 0.614초의 절반이면 약 0.31초 | 공유한 상대에게 미래 가격이 보이면 탈락 |
| 시장 가격 함수를 작은 읽기 전용 계산기로 | [델리게이트](https://devblogs.microsoft.com/dotnet/understanding-the-cost-of-csharp-delegates) · [값 복사](https://learn.microsoft.com/en-us/dotnet/csharp/advanced-topics/performance) | 캡처된 람다와 인스턴스 메서드 델리게이트 생성을 줄인다.[20][19] | `Market.cs:144–179,205`, `RivalCompany.cs:382–393` | 안 바뀜 | 중간 후보. 거래·판단 안에 포함 | 공방 경계·재판매 상한·연산 순서 변질 |
| 도달 가능 도시와 거래 후보를 원래 순서로 사전 색인 | [DF](https://www.gamedeveloper.com/programming/how-tarn-adams-upgraded-and-optimized-dwarf-fortress-for-its-official-steam-release) · [Songs of Syx](https://steamcommunity.com/app/1162750/discussions/3/3419934814481362952) | 기존 최단 경로는 그대로 쓰고 탈락이 확정된 후보만 미리 제외한다.[35][36] | `RoutePlanner.cs:46–51`, `RivalCompany.cs:297–303,334–365,407–420` | 안 바뀜 | 40도시 `BestPlan` 0.929초가 대상. 길 찾기만은 0.031초 | 동점 순서·산길 허용·난수 소모 변경 |
| 도시·재고 일련번호로 유통률 참조 | [순차 접근](https://docs.godotengine.org/en/4.6/tutorials/performance/cpu_optimization.html) · [SoA](https://www.intel.com/content/www/us/en/developer/articles/technical/data-layout-optimization-using-simd-data-layout-templates.html) | 문자열 사전 대신 같은 도시 번호의 유통률·기간을 배열에서 읽는다.[28][30] | `Market.cs:299–309,380–396`, `MarketGrowth.cs:72–82` | 안 바뀜 | 40도시 시장 0.887초 중 25%면 약 0.22초 | 재건 뒤 옛 참조, 잡음 난수 순서 |
| `CollectionsMarshal`·`ArrayPool`의 제한적 사용 | [AsSpan](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.collectionsmarshal.asspan?view=net-10.0) · [ArrayPool](https://learn.microsoft.com/en-us/dotnet/api/system.buffers.arraypool-1?view=net-10.0) | 읽기 구간의 연속 뷰 또는 수명이 짧은 큰 임시 배열만 대상.[22][23] | `Simulation.cs:958–977,1026–1035`, `RivalCompany.cs:176–192` | 안 바뀜 | 작음~미확인. 단순 재사용과 먼저 비교 | 크기 변경 후 무효 참조, 반환 후 재사용 |
| GC 모드 단일 변수 비교 | [GC 설정](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector) · [지연 모드](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency) | 정지 시간과 처리량을 구분한다.[14][17] | `game/tests/Program.cs:823–827`, `game/EconomyBridge.cs:71,222` | 안 바뀜 | 실제 정지량 확인 전 방향도 미확인 | RAM·타 프로세스 경쟁·긴 정지 |
| 원거리 AI 상세도 축소 또는 교역망 집계 | [GDC](https://gdcvault.com/play/1035718) · [Stellaris](https://www.paradoxinteractive.com/games/stellaris/news/stellaris-update-4-0) | 계산할 행위 자체를 줄이는 방식이다.[41][34] | `Simulation.cs:435–441`, `RivalCompany.cs:95–120`, `Market.cs:373–435` | 바뀜 | 상단 증가 시 잠재력 큼. 현행 1상단엔 부적합 | 공유 경제·마주침과 수익 분포 변경 |

### 할당 지점과 오진하기 쉬운 곳

- **거래:** `Simulation.cs:1068,1114,1153`은 견적도 `List<Lot>`을 만들며 매입 단위마다 `new Lot`을 넣는다. `Quote`는 그 목록을 버린다. `Trade`는 정상 구매한 `Lot`을 계속 보유하므로 전부 임시 쓰레기는 아니다. `TradeQuote`와 `CargoLine`은 이미 값 형식(6,25행)이다. 4단계 합치기를 켜도 `AddUnit`보다 `new Lot`이 먼저다(`1015,1114`, `SimulationBatches.cs:7–32`).
- **람다와 목록:** `Simulation.cs:1025–1035`의 `RemoveAll`은 `sold/fills`를 캡처하며 뒤이어 `GroupBy`한다. `Market.cs:161–179`는 여러 지역값을 붙잡는 가격 함수를 반환한다. 반면 `Simulation.cs:1082–1086`의 지역 함수는 직접 호출되고 사건 사전도 필요할 때만 생성된다. 캡처 문법만으로 호출당 힙 할당을 확정하지 않는다.[20]
- **일일 분기:** `Simulation.cs:255–259,437–443`의 이벤트 복사와 `Where`, `RivalCompany.cs:95–100,120,167–172`의 배출 호출을 본다. 빈 이벤트는 빈 읽기 전용 결과로 돌려주고, 상단 열거는 기존 순서의 조건문으로 바꿀 수 있다. `Simulation.cs:648`의 사건 집계는 따라잡기 종료 때 한 번이라 후순위다.
- **키와 박싱:** `Market.cs:91–100`의 `(city,good)`은 기존 문자열을 담은 값 튜플이다. 해시 조회 비용과 새 문자열 할당은 다르다. `Market.cs:311–338`의 보간 키는 저장·복원 경로다. 반면 `MarketGrowth.cs:32`의 `int[] → Where → Cast<int?>`는 비제네릭 열거자의 `object Current`를 거치므로 박싱 후보이다(`Balance.cs:76`).[26][27] 같은 순서로 첫 상위 구간을 찾고 없으면 `null`로 끝낼 수 있다. 19번은 성장 OFF라 여기서 시간을 벌지는 못한다.
- **실제 플레이 전용:** `MarketEvents.cs:107–127,132–159`는 사건이 있을 때 키 목록 복사와 국가·사건 정렬을 한다. 변경 중 순회 보호용 복사는 무조건 삭제하지 않는다. `SimulationAutoTrade.cs:179–208,291–296`의 목적지 배열·사전과 예산 이진 탐색의 반복 견적도 정지한 19번 플레이어만으로는 평가할 수 없다.

## 2. 결과 보존 후보 상위 5개 — 구현 지시용

순위는 **현재 Debug에서 시간이 오래 걸리는 곳, 개입 가능한 범위, 변경 위험**을 함께 고려해 예상 효과가 큰 순으로 정한 가설이다. 1번은 배포 효과와 남은 병목을 구분하는 비교군이다. 2번은 거래 구간이 커서, 3번은 이동 중에도 같은 값을 반복 계산해서 우선했다. 4·5번은 시간 규모가 비슷하지만 4번은 식사 외에도 짐 요약·보급에 쓰인다. Release에서 순서가 바뀌면 새 근거를 우선한다. Debug도 빨라져야 한다면 2번부터가 실제 코드 변경 순서다. 모든 변경은 한 건씩 독립 비교하고, 숫자가 다르면 원인을 찾을 때까지 채택하지 않는다.

### 공통 기준선과 탈락 조건

1. **원래 합격 기준 유지.** `game/tests/Program.cs:11–18,759–760,823–828` 그대로. 12도시, 보통 라이벌 1, 시드 7, `CatchUp(21_600)`만, 주기·묶음·잡음·사건·인구 성장 OFF. 원래 Debug 19번 **20초 미만**과 01~40 단언은 손대지 않는다. 실플레이 검증은 별도로 성장·사건·잡음 ON, 4난이도, 자동 노선·마주침·저장 중간 재개를 포함한다.
2. **측정과 추적 분리.** 추후 슬롯을 확보한 뒤 같은 PC·런타임 패치·자료·예열·시드에서 기존/후보를 번갈아 실행한다. 제안: 첫 실행은 따로, 이후 조건마다 5회 이상, 중앙값과 범위·프로세스 CPU·최대 메모리를 기록한다. 같은 초기 월드로 되돌려야 한다. 추적을 켠 실행은 정식 시간과 섞지 않는다. 전후 차이가 반복 간 흔들림보다 작으면 개선 미확인으로 남긴다. 작은 루프만 따로 비교할 때도 결과를 실제 사용해 최적화로 코드가 사라지지 않게 한다.[9][28]
3. **동일성.** 원문 차이를 먼저 남긴다. 13번 경과시간 하나, 19번 둘 외에는 정규화하지 않는다. 01~40 PASS, 기존 MEASURE 93줄과 추가 `MEASURE PERF` 행을 대조한다. `s4daily_{6,12,40}.log` 각 2행의 전체 저장 SHA-256과 같은 버전의 원본을 비교한다. 1·30·360·720·21,600일의 별도 체크포인트도 **타이머 밖 독립 재생**에서 원본과 비교한다. 저장 파일에 안 담기는 견적 실패 사유, 가격 관측 순서·참조 공유, 사건 순서, 다음 난수와 장부도 본다. 차이가 나면 첫 불일치 날·행동을 좁히고, 허용 오차나 시험 기대값을 바꾸지 않는다.

### ① 배포 구성 비교와 실제 GC 정지 분리

- **무엇을:** 같은 `Economy.Tests.csproj`의 Debug와 Release를 각각 빌드한 뒤 동일 인자로 따로 실행한다. 빌드·시작을 제외한 내부 시간과 최초 진입 지연은 분리한다. `Muyeok.csproj`는 Godot SDK를 쓰므로 일반 콘솔의 `Release`와 실제 게임의 `ExportRelease`를 혼동하지 않는다. Godot 4.6.3 SDK는 `Debug/ExportDebug`에서 기본 `Optimize=false`, `ExportRelease`에서 `true`다.[10][11]
- **어떻게:** 단계별 컴파일·동적 PGO·런타임 패치와 환경 재정의 여부를 기록한다. `TieredPGO`는 GC가 아니라 JIT 설정이다. `TieredPGO=true`를 새 속도 개선으로 세지 않는다. 필요할 때만 Release에서 같은 단계별 컴파일 조건으로 기본값과 `DOTNET_TieredPGO=0`을 별도 프로세스에서 비교한다.[12][13] Godot의 `EconomyBridge.cs:71,222`는 코어를 호출한다. 콘솔 시험에 Godot 컬렉션 변환 비용을 붙이지 말고 실제 불러오기·화면 반영 비용과 분리한다.[29]
- **판별:** 진단 사본에서 따라잡기 직전·직후 `GC.GetTotalPauseDuration()` 차이를 같은 구간 경과시간으로 나눈다. 프로세스 누계라 동시에 돌던 다른 작업이 섞일 수 있다. `dotnet.gc.pause.time`, `dotnet.gc.collections`(세대별), `dotnet.gc.heap.total_allocated`와 대조한다. 단일 스레드 할당 차이는 `GC.GetAllocatedBytesForCurrentThread()`의 범위에 한정한다.[4][5][6] 별도 실행에서 `gc-collect`로 수집 시점, `gc-verbose`로 할당 표본의 형식·호출 스택을 본다. CPU가 여전히 불명확하면 권한이 허용될 때만 Windows ETW CPU 표본과 대조한다.[1][7] 정지가 작으면 GC 모드를 뒤로 미루되, 객체 생성·복사 자체의 CPU 비용까지 작다고 결론내리지는 않는다.
- **같음 확인:** 구성별로 위 공통 대조 전부. Release의 시간만 좋아진 경우는 ‘배포 차이’로 보고하며 Debug 통과 기준을 대체하지 않는다.

### ② 매매를 ‘값 계산’과 ‘선택 내역’으로 구분

- **무엇을:** `Simulation.Plan`의 가격·세금·손실·만료·재고 순회를 한 벌로 유지한다. 조회용 `Quote`는 수량·총액·원가·실패 사유만 누적하고 실제 매입 `Lot`과 체결 목록은 만들지 않는다. `Trade`만 선택 내역을 요청한다. `RivalCompany.cs:211–217`처럼 견적 직후 그대로 파는 경우에는 내부 한 호출 안에서만 검증된 선택 내역을 재사용한다. 다른 거래·날짜에 넘기는 공개 견적 캐시는 금지한다.
- **어떻게:** 먼저 `new Lot`, 목록 확장, 거절된 구매, `GroupBy`별 할당과 호출 수를 분리한다. 체결 경로는 상단 소유의 재사용 버퍼에 매도는 원래 짐 순번·선택 수량, 매입은 단위 원가·관세를 남긴다. 전량 성공이 확정된 뒤에만 실제 짐을 추가한다. `units=0`의 최대 체결과 양수의 전량 체결을 구분한다. 매입 성공이 대부분이면 임시 목록 절감만으로는 한계가 있다. 그때만 ④의 개별 짐 저장 방식까지 검토한다.
- **지킬 것:** 가격곡선은 재고 한 개씩 바뀔 때마다 기존과 같은 순서로 평가한다. `double→decimal` 변환 위치와 원산지 최초 등장 순서를 유지한다. 매도 공적은 원산지별로, 공방 우선 납품 후 주민에게 간 마지막 수량만 식량 게이지에 반영한다(`Simulation.cs:1034–1042`). 이벤트·장부 호출 중 재진입, 거절·예외 때 버퍼 참조가 남지 않게 한다.
- **같음 확인:** 같은 저장에서 견적 전후 무변경, 실제 체결 반환값과 잔액·재고·원가·세금·XP 대조. 만료와 손실 혼합, 다른 산지, 창고 경계, 부분 판매, 실패 재시도, `SimulationAutoTrade.cs:291–296` 예산 탐색을 포함한다. `Trade` 시간과 할당이 함께 줄었는지 보고한다. 19번에는 매입을 바로 실행하는 라이벌이 있으므로, 자동 노선의 견적만 빨라진 결과를 19번 개선으로 보고하지 않는다.

### ③ 반복 계산을 줄일 때 ‘언제 달라지는가’를 명시

- **무엇을:** `FreeAnimals → TotalTradeLevel` 경로의 `Select·Distinct·Sum`과 `TradeLevel`의 반복 `Pow` 대신, 규칙 사본별로 품목 분류의 최초 등장 순서와 레벨 경계값을 한 번 만든다. 경계는 원래 식 `XpBase × (Pow(Growth, level+1)−1)` 그대로다. 현재 자료는 품목 20개, 분류 14개다. `MovingRate` 전체는 허기·날씨·도로·수동 조작에 따라 바뀌므로 저장하지 않는다.
- **어떻게:** 분류별 **현재 XP를 읽고** 마지막 값과 같을 때만 레벨 재사용. `SkillXp`는 공개 사전이고 `game/tests/Program.cs:439–440`이 직접 쓴다. `RecordMerit`에서만 무효화하면 틀린다. 말·낙타 적재량과 월 유지비 합은 초기화·구매 성공·복원 때 기존 순서로 갱신하고 마차 항은 별도로 더한다(`Simulation.cs:89–90,228–231,923–926`, `SimulationSave.cs:76,86–92`). 시험 전용 적재량 덮어쓰기도 유지한다. 여정이 없으면 `UpdateTravelDaysLeft`에서 `MovingRate`를 읽기 전에 0으로 끝낼 수 있는지 별도 비교한다.
- **같음 확인:** XP 한계 직전·정확히 경계·직후와 최고 레벨, 직접 대입·감소, 일괄 구매 중 실패와 재개를 포함한다. 이동속도·도착 시각·말 한도·유지비·20번 네 난이도 자산을 이전과 대조한다. 먼저 최신 `TotalTradeLevel`과 말 합계 자체 시간을 분리해 효과가 작으면 확장하지 않는다.

### ④ 평균을 내지 않는 짐 구간 색인

- **무엇을:** `EndOfBatch`는 이미 같은 날·품목의 **연속 구간**을 찾는다. 지금은 `FoodCarried`와 `ConsumeFood`가 경계를 매번 다시 훑는다. 다음 후보는 수량·산지·가격·세금·예외를 개별 그대로 두고, 연속 구간의 시작·길이·만료 기준만 재사용하는 것이다. Factorio가 항목 대신 변하는 간격을 추적한 발상을 빌리되, MUYEOK의 경계는 중간 삭제로 바뀌므로 단조성까지 가정하지 않는다.[32]
- **어떻게:** 추가는 꼬리 구간 연장, 앞부분 식사는 구간 시작 이동으로 처리한다. 매도·약탈·무작위 소실·복원은 우선 구간 무효화 후 다시 만든다. 매일 식사 때마다 전부 재구축된다면 중단한다. `CargoSummary`도 품목별 수량·최초일·원가를 내부 전용으로 재사용할 수 있지만, 삭제 때 합에서 빼는 대신 바뀐 품목만 원래 순서대로 다시 합산한다. 외부 반환 사전을 돌려 쓰지 않는다.
- **확장 조건:** 개별 `Lot` 할당이 실제 상위일 때만 품목 번호·날짜 같은 잦은 열과 원가·세금 열을 분리한 배열(struct of arrays, SoA)을 별도 비교한다. 큰 가변 `struct`로 기계적으로 바꾸면 복사와 참조 동일성 문제가 생긴다.[19][30] 기존 `ReferenceEquals` 매도 경로(`Simulation.cs:1028–1032`)부터 순번 기반으로 바꿔야 한다. `SaveLot`의 순서·내용은 그대로 내보내고 색인은 저장하지 않는다. 4단계 평균 묶음은 별도 옵션으로 둔다.
- **같음 확인:** 같은 품목·날짜지만 단가와 원산지가 다른 짐, 떨어진 동일품, 만료 없음·당일 만료, 한 묶음 일부 식사, 만료 임박→구매일→원래 순서, 약탈 및 복원 뒤 **남은 개별 짐의 값과 순서**까지 대조한다. 이전 평균 묶음은 12도시에서 식사 0.641→0.062초였지만 거래 2.326→3.236초였다. 전체와 거래를 같이 본다([기본](../../../artifacts/exp1-cities-20261211/performance/s4daily_12.log) / [평균 묶음](../../../artifacts/exp1-cities-20261211/performance/s4merge_12.log)).

### ⑤ 시세는 ‘무엇을 볼 수 있나’와 ‘그때 얼마였나’를 분리

- **무엇을:** `MarketGrowth.cs`의 `Market.BuildCity`에서 시장을 다 만든 뒤 `Rules.Goods.Keys` 순서 그대로 `HasListing`을 만족하는 품목 번호만 저장한다. `IsSellOnly`까지 넣지 않는다. 매번 `Where·ToDictionary`를 만들기보다 해당 개수로 사전을 미리 잡고 현재 `Market.Price`를 같은 순서로 채운다. 관측 시각 자체는 줄이지 않는다.
- **어떻게:** 1차는 외부에 넘긴 뒤 바꾸지 않는 새 관측값을 만든다. 추가로 같은 도시·같은 날짜에 시세가 바뀌지 않았음을 증명할 수 있을 때만 가격 사본 재사용을 검토한다. 품목 하나를 팔아도 같은 수요 풀이나 공방을 공유하는 다른 값이 달라질 수 있다. 거래·강제 보급·사건·성장·일일 갱신·복원 중 하나라도 빠지면 이 추가안은 제외한다. `SimulationMeet.cs:275–278`은 상대의 `MarketMemory`를 **참조로** 넘긴다. 발행한 사전은 절대 `Clear`하거나 풀에 반환하지 않는다.
- **같음 확인:** 도중 통과와 도착, 같은 날 거래 전후, 공유 직후 한쪽만 거래, 새 수요 개방, 복원 후 외지 추정가를 대조한다. `game/tests/Program.cs:155–169,791–811,933–935`의 과거 가격 고정·원격 시세 차단·참조 동일성을 유지한다. `SimulationAutoTrade.cs:165–169`의 감쇠식과 `SimulationSave.cs:38,95–96`의 저장·복원 순서도 그대로 둔다.

### 설정 및 저수준 도구의 보류 조건

- **GC 종류:** 독립 실행은 기본적으로 워크스테이션 GC를 쓰며 호스트가 다르게 정할 수 있다. `GCSettings.IsServerGC`로 실제 모드를 본다.[15][18]
- **백그라운드 수집:** GC 종류와 별개로 기본 활성이고, 2세대 처리 중에도 0·1세대 수집이 가능하다.[14][16] 정지와 할당이 실제 병목일 때만 기본 → `System.GC.Server`만 변경 → 원복 후 `System.GC.Concurrent`만 변경 순으로 각각 새 프로세스를 비교한다. 서버 GC가 작업 스레드·메모리를 더 써서 같은 PC의 게임이나 다른 작업을 늦출 수 있다.[15] 전역 환경변수나 공유 PC 설정 변경은 제안하지 않는다.
- **지연 모드:** `GCSettings.LatencyMode`는 프로세스 전체에 영향을 준다. `Batch`는 UI가 없는 비교용이며 백그라운드 설정을 덮어쓴다. `LowLatency`는 워크스테이션의 짧은 구간용이고, `SustainedLowLatency`도 힙 증가·단편화 위험이 있다.[17] 오프라인 전체에 일괄 적용하거나 매일 강제 수집하는 안은 제외한다.
- **버퍼:** 우선 상단별 재사용 목록을 쓴다. `CollectionsMarshal.AsSpan`은 목록 추가·삭제가 없는 읽기 구간에만 쓴다.[22] `ArrayPool`은 큰 임시 배열을 자주 만들 때만 검토한다. 대여 길이는 요청 이상일 수 있고 초기값은 보장되지 않는다. 유효 길이를 따로 두고 참조를 정리해 한 번만 반환하며 다른 객체가 보유 중인 배열은 빌려주지 않는다.[23][24][25] SIMD는 연속된 독립 데이터에 한정한다. 누적 원가·한계 가격·공유 난수에 벡터화나 병렬 합산을 먼저 적용하지 않는다.[31]

## 3. 설계 결정 필요 — 숫자가 바뀌는 방법

기본 추천은 **아래 방법을 켜지 않는 것**이다. 3단계의 ‘가격 5% 이내’만 보면 성장 여부와 상단 간 격차를 놓친다. 아래는 2단계 최적화와 별개인 선택지다.

| 방법 | 출처(URL) | 근거 요약 | MUYEOK 적용 위치(파일:줄) | 결과 숫자 | 기대 효과·장점 | 위험·단점 |
|---|---|---|---|---|---|---|
| 화면 밖 상단은 목적과 도착 일정만 유지 | [Kingdom Come](https://gdcvault.com/play/1035718) · [AI 재사용](https://www.gdcvault.com/play/1022411/massive-crowd-on-assassin-s) | 대규모 NPC에서 멀리 있는 개체의 판단 상세도를 낮춘다.[41][42] | `SimulationMeet.cs:49–69`, `RivalCompany.cs:95–120` | 바뀜 | 상단 수가 크게 늘면 계산 감소 | 동일한 날 재고 선점·길 위 마주침·약탈과 장부가 어긋남 |
| 시장을 권역 단위 수지로 대체하거나 시장일에 동시 결제 | [Stellaris](https://www.paradoxinteractive.com/games/stellaris/news/stellaris-update-4-0) · [시장일 모형](https://reddit.com/r/proceduralgeneration/comments/10umlun/economic_simulation_brainstorm) | 개별 경로·체결 대신 흐름이나 주기별 주문을 기록하는 대안이다.[34][46] | `Market.cs:208–221,373–435`, `Simulation.cs:1008–1047` | 바뀜 | 대형 세계의 거래 수 감소 가능 | 동일 품목의 다음 한 개 가격, 지역별 부족과 관세 경쟁을 훼손 |
| 유망 목적지만 평가하거나 권역 대표 경유지만 탐색 | [Songs of Syx](https://steamcommunity.com/app/1162750/discussions/3/3419934814481362952) · [Victoria 3](https://www.paradoxinteractive.com/games/victoria-3/news/victoria-3-dev-diary-59-ai) | 계층화나 경제 지표로 전체 후보를 근사하는 응용안이다.[36][33] | `RivalCompany.cs:334–365,407–420` | 바뀜 | 전체 도시를 보는 어려움·최고에서 후보 감소 | 탈락 도시의 역전 기회와 난수 순서가 사라져 20번 순위 재역전 가능 |
| 사건 사이를 식으로 건너뛰거나 일부 구간만 근사 | [오프라인 계산 토론](https://www.reddit.com/r/incremental_games/comments/ocowq8/offline_gains_optimizations) | 단순 누적은 접을 수 있어도 자동구매 같은 불연속 사건에서 식이 달라진다.[47] | `Simulation.cs:351–402,411–441`, `MarketEvents.cs:107–160` | 바뀜 | 장기 부재·사건이 드문 세계에서만 잠재력 | 재고 바닥·만료·이자·사건·성장 문턱·부동소수점 반올림 때문에 동일성 보장 곤란 |

**이미 해 본 방식과의 차이.** 3단계 주간 NPC·월간 충족률은 최대 도시 평균 가격 차이가 2.9007%였으나 잘츠브뤼크·홀츠하펜의 연말 충족률이 70% 아래로 내려갔다. 라이벌 자산은 333,707.96→414,129.51이었다. 4단계 평균 묶음과 오프라인 주기를 함께 켜면 12도시는 8.57% 빨랐지만 6도시는 28.83% 느렸다. [원인 분리](../../../artifacts/exp1-cities-20261211/performance/isolation3.log) · [4단계 비교](../../../artifacts/exp1-cities-20261211/performance/delta4.log). ④의 구간 색인은 **원가·구매일을 합치지 않는다**. 다른 설계를 다시 검토한다면 평균 가격 외에 성장선 통과 횟수·재고 품절일·라이벌 자산·마주침·난이도 순위·접속/부재 전환을 함께 제시한다. 새 허용치는 여기서 정하지 않는다.

## 4. 40도시와 100도시에서 어디가 커질까

아래는 같은 코드의 4단계 **전부 OFF**, 시험 전용으로 생성한 세계 포함, 각 조건 1회, 단위 초. 6도시는 원래 가공법이 없는 구 지도다. 40도시는 실제 설계가 아니라 12도시 일부를 복제해 연결한 70도로 시험 지도다. [생성기](../../../artifacts/exp1-cities-20261211/performance/fixtures.py) · [시험 조건](../../../artifacts/exp1-cities-20261211/RESULT.md#단계별-계측-초). 1~3단계 결과와 섞지 않았다. NPC는 기존 보고 방식대로 유통률 계산과 재고 적용의 합이며 공방·인구·NPC는 시장에 포함된다.

| 도시 | 전체 | 라이벌 Act | 거래 | BestPlan | 시세 기억 | 식사 | 시장 | NPC | 공방 | 인구·충족 | 길 찾기 |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| [6](../../../artifacts/exp1-cities-20261211/performance/s4daily_6.log) | 7.1791 | 5.1315 | 3.6942 | 0.2685 | 0.3541 | 0.4907 | 0.1075 | 0.0824 | 0.0012 | 0.0186 | 0.0062 |
| [12](../../../artifacts/exp1-cities-20261211/performance/s4daily_12.log) | 6.9550 | 4.3675 | 2.3259 | 0.7890 | 0.6141 | 0.6405 | 0.2990 | 0.2184 | 0.0373 | 0.0378 | 0.0113 |
| [40](../../../artifacts/exp1-cities-20261211/performance/s4daily_40.log) | 7.1480 | 4.1324 | 2.2009 | 0.9288 | 0.6538 | 0.5485 | 0.8874 | 0.6496 | 0.1134 | 0.1184 | 0.0306 |

- **40도시에서 확인한 것:** 시장은 12→40도시에서 2.97배, 공방 3.04배, 인구·충족 3.14배였다. 전체 중 시장 비중은 4.30%→12.41%다. 반대로 `Act`는 4.367→4.132초였다. 총 실행시간을 도시 수에 정비례시킬 수 없다. 거래 횟수도 16,574→15,462회로 다르다.
- **대체로 선형:** `Market.cs:299–309,380–419`는 도시별 연결 도로를 합산하고 재고 칸마다 유통을 적용한다. `MarketProcessing.cs:54–68`은 생산 칸·레시피, `Market.cs:267–276,424–435`는 도시의 생활 수요 칸을 돈다. 연결 수·품목·레시피 밀도가 비슷할 때 도시 수에 가깝게 는다. 새 상품·도시당 도로가 함께 늘면 더 가파르다. 도시별 도로·수요 풀과 일일 재고 목록은 이미 일부 캐시하므로 중복 구현하지 않는다.
- **100도시 조건부 계산:** 시장 시간만 12→40의 기울기를 연장하면 `0.887383 + (0.887383−0.298999)×60/28 ≈ 2.148초`. 40도시당 비용을 비례 적용하면 `0.887383×100/40 ≈ 2.218초`. 40도시의 나머지 `7.14799−0.887383 ≈ 6.261초`가 **그대로일 때만** 전체가 각각 **8.41초 / 8.48초**다. 이는 시장 증가분만 반영한 두 산술 시나리오다. 예측 구간·상한이나 20초 통과 보장이 아니다.
- **비선형 위험:** `BestPlan`은 모든 목적지를 순회하되 보통 난이도는 경로 두 구간 이내만 평가하고 어려움·최고는 전부 본다(`balance-data/p0_economy.json:1194–1231`). `Relocate`가 여러 출발지에서 다시 `BestPlan`을 호출하거나 최고가 `DaysToResupply`를 반복하면 한 결정에서 도시 쌍을 훑을 수 있다. 40도시에서 경로 조회는 171,136회지만 경로 구축은 28회, 길 찾기 시간은 0.031초였다. 최단 경로 알고리즘 교체보다 `origin × 산길 허용 × 판단 범위`별로 **원래 순서를 지킨 유효 후보**를 보관한다. 도시 재건 시 판매 가능 품목만 갱신하고 `Gaussian()` 호출 순서와 동점의 첫 선택은 바꾸지 않는다(`RivalCompany.cs:90,347,363,377`).
- **19번이 못 보는 비용:** 인구가 바뀔 때 `MarketGrowth.cs:79–82,127`은 한 도시를 고치려고 세계의 여러 사전을 훑는다. 같은 날 다수 도시가 성장하면 ‘재건 도시 수 × 전체 재고 칸’이 된다. `MarketEvents.cs:45–54,107–159`에는 국가·사건·인접국 처리도 있다. 도시별 소유 키 목록을 별도로 유지하되 기존 재고 순회 순서를 바꿔 잡음 난수가 다른 칸에 붙지 않도록 한다. 다음 비교는 40·100도시에서 **기존 19번과 실제 규칙 ON을 분리**하고, 보통/최고·정지/자동 노선·상단 수·시장 재건 횟수·후보 수·구입 및 판매 단위 수를 함께 기록한다.

## 5. 조사 근거와 적용 범위

**순서:** 기존 보고서·로그와 코드 → Hermes 카탈로그와 공식 문서 → 개발자 사례·커뮤니티. `manage_catalog`에서 `dotnet performance`, `dotnet diagnostics`, `godot performance`를 검색만 했다. `analyzing-dotnet-performance`, `build-perf-diagnostics`, `godot-performance-optimization` 등이 나왔다. 빌드 시간과 화면 최적화는 19번과 달라 우선하지 않았다. `dotnet/skills`의 핫패스 선별, 작은 비교 실험의 기준선·결과 소비 규칙을 원문에서 확인했다.[8][9] 앞선 조사에서 이미 다룬 평형 건너뛰기·주기 분산·평균 묶음은 새 권고로 세지 않았다.

### 비슷한 게임에서 가져올 원칙

- **Factorio / Dwarf Fortress:** Factorio는 벨트가 밀집한 구간에서 마지막 양의 간격 위치를 기록했다. Tarn Adams는 탐색 노드를 매번 별도 객체로 만들기보다 기존 칸에 표식을 두는 방법과 그 메모리 비용을 함께 설명했다.[32][35] 짐의 원본을 없애기보다 부가 색인을 두되 재구축 횟수와 메모리를 잰다.
- **Paradox:** Victoria 3의 AI는 경제를 매번 처음부터 예측하지 않고 지출 판단용 상태를 추적한다. Stellaris 4.0은 아예 무역로를 제거하고 교역을 저장 가능한 자원으로 바꿨다.[33][34] 전자는 변하지 않은 입력을 다시 계산하지 않는 참고 사례, 후자는 설계 변경의 경계다.
- **Songs of Syx:** Gamatron은 경로망을 여러 크기의 격자로 나누며 작은 구획의 비용과 부정확한 경로 가능성을 밝혔다. 별도의 SyxSpeed 모드 제작자는 검색 절차를 유지하고 연결 객체를 평면 배열로 바꿨다고 설명한다.[36][37] 공식 구현과 모드 주장을 구분하며, 모드의 배수를 우리 전망에 대입하지 않는다.
- **X4 / Patrician IV / Port Royale 4:** Egosoft는 국지적 부족이 기회이며 작은 변화가 연쇄 효과를 낸다고 설명한다.[38] Patrician IV 제작사는 실시간 수급 가격을, Port Royale 4 제작사는 생산·교역 선택과 날씨에 따른 항로 판단을 설명했다.[39][40] 이 자료는 시세 순서와 지역성을 보전해야 하는 이유이지 내부 최적화 수치의 근거가 아니다.
- **GDC:** Kingdom Come 개발진은 두 번째 작품에서 약 2,400명의 NPC를 다루기 위한 AI 상세도 조절을, Ubisoft는 단순 군중과 상세 AI 간 전환을 소개했다. 두 자료는 **공개 세션 개요만 확인**했다.[41][42] 상호작용이 적은 군중과 공유 재고를 실제로 사 가는 라이벌은 다르다.
- **Reddit:** r/gamedev의 연속 배치 조언과 r/csharp에서 지적한 큰 구조체 복사 비용는 함께 봐야 한다.[43][44] r/godot의 인벤토리 비교는 작은 실제 조작과 반복 계산을 구분한다.[45]
- **Reddit의 경제 사례:** r/proceduralgeneration은 시장일 방식의 공급·가격 피드백을 논의하고, r/incremental_games에서는 자동구매 같은 불연속 사건이 닫힌식의 약점이라고 지적한다.[46][47] 경험담이며 벤치마크 근거는 아니다.

### 접근 한계

- Reddit r/incremental_gamedev [오프라인 진행 논의](https://www.reddit.com/r/incremental_gamedev/comments/1vj82w0/any_suggestions_on_how_to_tackle_offline_progress/)는 **검색 요약만 확인**(본문 403). 초당 한 번씩 오프라인 시간을 재생하면 긴 부재 처리가 느리다는 질문까지만 확인했다. 댓글이나 해결책은 인용하지 않았다. [다른 글](https://reddit.com/r/incremental_gamedev/comments/1d33s81/how_do_i_make_offline_progress_in_htmljavascript)도 **검색 요약만 확인**(본문 403), 근거에서 제외했다.
- [X4 포럼](https://forum.egosoft.com/viewtopic.php?t=477519)은 확인 화면에서 막혀 공식 뉴스에 실린 같은 대담의 텍스트를 사용했다.[38] [Songs of Syx의 별도 공지](https://steamcommunity.com/games/1162750/announcements/detail/3714963077103900280)도 본문 열람 실패로 제외했다. SoA 자체의 구체적인 배치 예시는 Intel 자료이고, Microsoft Learn은 값 복사와 SIMD의 적용 조건만 뒷받침한다.[19][30][31]

## Sources

**출처 목록.** 아래는 실제로 읽은 자료다. 세션 개요·댓글·비공식 자료는 확인 범위를 함께 적었다.

[1] <https://learn.microsoft.com/en-us/dotnet/core/diagnostics/dotnet-trace> — Microsoft Learn · dotnet-trace 표본과 GC 수집 프로필

[2] <https://github.com/dotnet/runtime/issues/135050> — dotnet/runtime #135050 · .NET 10 PollGCWorker 재현 및 런타임 개발자 답변(GitHub API 본문·댓글)

[3] <https://github.com/microsoft/perfview/issues/2412> — microsoft/perfview #2412 · 같은 현상의 별도 보고(GitHub API 본문)

[4] <https://learn.microsoft.com/en-us/dotnet/api/system.gc.gettotalpauseduration?view=net-10.0> — Microsoft Learn · GC.GetTotalPauseDuration

[5] <https://learn.microsoft.com/en-us/dotnet/core/diagnostics/built-in-metrics-runtime> — Microsoft Learn · .NET 런타임 계측값

[6] <https://learn.microsoft.com/en-us/dotnet/api/system.gc.getallocatedbytesforcurrentthread?view=net-10.0> — Microsoft Learn · GC.GetAllocatedBytesForCurrentThread

[7] <https://learn.microsoft.com/en-us/dotnet/core/diagnostics/debug-highcpu> — Microsoft Learn · CPU 진단, 관리 스택 표본의 한계

[8] <https://raw.githubusercontent.com/dotnet/skills/main/plugins/dotnet-diag/skills/analyzing-dotnet-performance/SKILL.md> — dotnet/skills · analyzing-dotnet-performance SKILL.md

[9] <https://raw.githubusercontent.com/dotnet/skills/main/plugins/dotnet-diag/skills/microbenchmarking/SKILL.md> — dotnet/skills · microbenchmarking SKILL.md

[10] <https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-options/code-generation> — Microsoft Learn · C# Optimize와 빌드 구성

[11] <https://raw.githubusercontent.com/godotengine/godot/4.6.3-stable/modules/mono/editor/Godot.NET.Sdk/Godot.NET.Sdk/Sdk/Sdk.props> — Godot 4.6.3 · Godot.NET.Sdk의 실제 빌드 설정

[12] <https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation> — Microsoft Learn · 단계별 컴파일, TieredPGO

[13] <https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-8/runtime> — Microsoft Learn · .NET 8부터 동적 PGO 기본 활성

[14] <https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector> — Microsoft Learn · System.GC.Server / Concurrent

[15] <https://raw.githubusercontent.com/dotnet/docs/main/docs/standard/garbage-collection/workstation-server-gc.md> — Microsoft Learn 원문 · 워크스테이션과 서버 GC

[16] <https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/background-gc> — Microsoft Learn · 백그라운드 GC

[17] <https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency> — Microsoft Learn · GCSettings.LatencyMode와 제약

[18] <https://learn.microsoft.com/en-us/dotnet/api/system.runtime.gcsettings.isservergc?view=net-10.0> — Microsoft Learn · GCSettings.IsServerGC

[19] <https://learn.microsoft.com/en-us/dotnet/csharp/advanced-topics/performance> — Microsoft Learn · C# 할당과 값 복사 비용

[20] <https://devblogs.microsoft.com/dotnet/understanding-the-cost-of-csharp-delegates> — Microsoft .NET 블로그 · 델리게이트와 캡처

[21] <https://raw.githubusercontent.com/dotnet/skills/main/plugins/dotnet-diag/skills/analyzing-dotnet-performance/references/collections-and-linq.md> — dotnet/skills · 컬렉션·LINQ 패턴 참조 문서

[22] <https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.collectionsmarshal.asspan?view=net-10.0> — Microsoft Learn · CollectionsMarshal.AsSpan

[23] <https://learn.microsoft.com/en-us/dotnet/api/system.buffers.arraypool-1?view=net-10.0> — Microsoft Learn · ArrayPool 사용 목적

[24] <https://learn.microsoft.com/en-us/dotnet/api/system.buffers.arraypool-1.rent?view=net-10.0> — Microsoft Learn · 대여 배열 길이와 초기값

[25] <https://learn.microsoft.com/en-us/dotnet/api/system.buffers.arraypool-1.return?view=net-10.0> — Microsoft Learn · 반환 후 소유권

[26] <https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/types/boxing-and-unboxing> — Microsoft Learn · 값 형식 박싱과 언박싱

[27] <https://raw.githubusercontent.com/dotnet/runtime/v10.0.0/src/libraries/System.Linq/src/System/Linq/Cast.cs> — dotnet/runtime v10.0.0 · Enumerable.Cast의 비제네릭 열거 경로

[28] <https://docs.godotengine.org/en/4.6/tutorials/performance/cpu_optimization.html> — Godot 4.6 · CPU 측정과 순차 메모리 접근

[29] <https://docs.godotengine.org/en/4.6/tutorials/scripting/c_sharp/c_sharp_collections.html> — Godot 4.6 · C# 컬렉션, 마샬링 비용

[30] <https://www.intel.com/content/www/us/en/developer/articles/technical/data-layout-optimization-using-simd-data-layout-templates.html> — Intel · AoS와 SoA 자료 배치 비교(C++ 사례)

[31] <https://learn.microsoft.com/en-us/dotnet/standard/simd> — Microsoft Learn · .NET SIMD와 병렬 처리 조건

[32] <https://www.factorio.com/blog/post/fff-176> — Factorio 개발진 · Friday Facts #176, 벨트 간격과 인덱스

[33] <https://www.paradoxinteractive.com/games/victoria-3/news/victoria-3-dev-diary-59-ai> — Paradox · Victoria 3 개발 일지 #59, AI의 예측용 지표

[34] <https://www.paradoxinteractive.com/games/stellaris/news/stellaris-update-4-0> — Paradox · Stellaris 4.0, 교역로 체계 변경

[35] <https://www.gamedeveloper.com/programming/how-tarn-adams-upgraded-and-optimized-dwarf-fortress-for-its-official-steam-release> — Game Developer · Dwarf Fortress, Tarn Adams 인터뷰

[36] <https://steamcommunity.com/app/1162750/discussions/3/3419934814481362952> — Songs of Syx · Gamatron의 경로 계층화 답변(Steam)

[37] <https://mod.io/g/songsofsyx/m/syxspeed-halby> — Songs of Syx · SyxSpeed 모드 제작자 설명(비공식)

[38] <https://www.egosoft.com/news/archive/2026October_en.php> — Egosoft · X4 경제 설계자 대담(공식 뉴스의 발췌 본문)

[39] <https://www.gamewatcher.com/interviews/patrician-iv-interview/11366> — GameWatcher · Patrician IV 제작사 인터뷰

[40] <https://www.fanatical.com/en/blog/port-royale-4-extremely-fun-rewarding-to-work-on-says-dev> — Fanatical · Port Royale 4 제작사 인터뷰

[41] <https://gdcvault.com/play/1035718> — GDC Vault · Kingdom Come 두 작품의 AI 상세도(세션 개요만)

[42] <https://www.gdcvault.com/play/1022411/massive-crowd-on-assassin-s> — GDC Vault · Assassin’s Creed Unity 군중 AI 재사용(세션 개요만)

[43] <https://reddit.com/r/gamedev/comments/1uccg2b/how_can_colony_management_games_simulate_500> — Reddit r/gamedev · 다수 이동 개체와 데이터 배치(댓글)

[44] <https://www.reddit.com/r/csharp/comments/gtd0gn/is_struct_bad_for_35_variables> — Reddit r/csharp · 큰 구조체 전달 비용(댓글)

[45] <https://www.reddit.com/r/godot/comments/1g6myde/c_vs_gdscript_performance_under_gameplay_workloads> — Reddit r/godot · 인벤토리 등 실제 작업량 비교(게시글)

[46] <https://reddit.com/r/proceduralgeneration/comments/10umlun/economic_simulation_brainstorm> — Reddit r/proceduralgeneration · 경제 모형과 시장일(게시글)

[47] <https://www.reddit.com/r/incremental_games/comments/ocowq8/offline_gains_optimizations> — Reddit r/incremental_games · 오프라인 계산과 불연속 사건(본문·댓글)
