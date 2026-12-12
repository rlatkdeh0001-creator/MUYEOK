# 시뮬레이션 속도 추가 조사: Claude Fable 5.2 (2026-12-12)

> 대상: main `97d6b1b`의 `game/core/*.cs` (현재 HEAD `59e37bd`는 문서만 추가, 코어 같음) · 질문지: [PERF_RESEARCH_PROMPT_20261212.md](PERF_RESEARCH_PROMPT_20261212.md)
> 읽기 전용 조사다. 코드는 고치지 않았고, 빌드·실행·계측도 하지 않았다. 만든 파일은 이 문서 하나다.
> 이 문서의 내용은 모두 **제안**이다. 확정은 사용자가 한다.

표기
- **확인**: 저장소 코드나 로그, 또는 연 자료에서 직접 본 것.
- **보고된 계측**: `artifacts/exp1-cities-20261211/`에 무역지피티가 남긴 숫자.
- **추정**: 위 숫자에서 내가 계산했거나 코드 구조로 미루어 본 값. 실측이 아니다. 검산은 awk로 했다(이 실행 환경에서 `python -c`가 막혀 python은 쓰지 못했다).

## 0. 결론

1. **"PollGC 41.5% = GC 대기"는 잘못 읽은 것일 가능성이 높다.** .NET 10에서 `dotnet-trace` 표본 수집기가 스레드를 멈출 때 생기는 계측 인공물로 알려져 있다(dotnet/runtime #135050). GC가 실제로 얼마를 쓰는지는 아직 아무도 재지 않았다. GC 설정(Server, Concurrent, LatencyMode)을 만지기 전에 3줄짜리 측정부터 해야 한다(4.0절).
2. **결과를 바꾸지 않고 뺄 수 있는 큰 덩어리가 main에 남아 있다.** 가장 큰 것은 이동 속도를 구할 때마다 도는 LINQ(`TotalTradeLevel`)다. 1단계 추적에서 하위 포함 15.3%였고 2단계에서 고쳐지지 않았다. 상위 5개(4절)를 다 하면 12도시 19번 조건 6.9초가 3~4초대가 될 것으로 본다(추정: ① 1.0~1.5초, ② 1.0~1.5초, ③④⑤ 0.7~1.0초를 뺀 값).
3. **19번이 재지 않는 느린 경로가 세 개 있다.** 19번은 잡음·사건·성장을 끄고, 플레이어는 코른펠트에 서 있고, 라이벌은 보통 1곳이다.
   - 플레이어가 길 위에 있으면(자동 교역 노선) 하루를 0.05일씩 20걸음으로 나눠 돈다. 걸음마다 라이벌 속도 계산이 다시 돈다. 지금 코드로는 한 달에 6.5~13초가 더 붙을 수 있다(추정, 미계측).
   - 실제 게임 설정(잡음 `daily_sd` 0.045, 사건 켬)에서는 2단계의 "평형 재고 건너뛰기"가 한 번도 걸리지 않고, 사건 배율을 매일 모든 재고에 대해 LINQ로 다시 계산한다.
   - 플레이어 자동 교역의 구매 견적은 이분 탐색을 하면서 견적마다 짐 객체를 수천 개 만들었다 버린다.
4. **도시 수는 주된 위험이 아니다.** 같은 조건에서 100곳은 약 8.3초로 추정된다(6절). 위험은 라이벌 수(미정), 최고 난이도의 판단 범위, 그리고 위 3번의 세 경로다.
5. **19번은 Debug 빌드로 잰다.** 내보낸 게임은 최적화 빌드라서 같은 코드가 2~4배 빠를 것으로 본다(추정). 기준은 그대로 두고 Release 수치를 함께 기록하기를 제안한다.
6. **결과가 바뀌는 방법은 지금 필요 없다.** 4.0 → 4.1~4.5 → 다시 재기 순서로 하고, 그래도 모자라면 5절의 D1(길 감시 간격), D2(오프라인 상한) 순으로 본다.

## 1. 앞선 기록에서 바로잡을 점

### 1.1 PollGC는 GC 시간이 아니다
- **확인**: [dotnet/runtime #135050](https://github.com/dotnet/runtime/issues/135050) ".NET 10: `PollGCWorker` dominates EventPipe profiles due to sampling suspension". 할당도 GC도 0인 루프에서 .NET 9는 99.6%가 앱 함수로, .NET 10.0.12는 99.4%가 `PollGCWorker`로 잡혔다. 본문: "This is sampling bias, not evidence of equivalent CPU usage or GC pressure."
- **확인**: 고침은 `release/10.0`에 2026-10-23 병합됐다([PR #136091](https://github.com/dotnet/runtime/pull/136091)). 어느 10.0.x부터 들어갔는지는 미확인.
- **확인**: 이 PC의 런타임은 `Microsoft.NETCore.App 10.0.15`(`D:/tools/dotnet`)이고, 추적 결과 맨 위가 `PollGCWorker` 자체 41.52%다(`performance/top10_raw.log`). 고친 런타임이면 이 프레임이 맨 위에 나오지 않으므로, 이 추적은 고치기 전 동작으로 보인다(추정).
- 뜻: 41.5%는 "표본을 뜨려고 멈춘 순간 스레드가 서 있던 자리"다. 실제 GC 시간이 일부 섞였을 수는 있지만 이 추적으로는 가를 수 없다. 하위 포함 비율(`inclusive.log`)은 그대로 쓸 수 있다.

### 1.2 추적은 1단계 코드 기준이다
`trace1.log`는 1단계(`9a6718d`)에서 떴다. 2단계(`7d02a1f`)가 고친 것과 안 고친 것을 지금 코드와 대조했다(확인).

| 추적 항목 (하위 포함) | 1단계 시간 환산(추정) | 지금 코드 |
|---|---:|---|
| `get_TotalTradeLevel` 15.31% | 약 1.5초 | **그대로** (`Simulation.cs:187`) |
| `Remember` 8.22% | 약 0.8초 | **그대로** (`Simulation.cs:952-953`) |
| `AddWithResize` 8.87% | 약 0.85초 | **그대로** (`fills = new()` `Simulation.cs:1068`) |
| `get_Capacity` 3.26% | 약 0.3초 | **그대로** (`Simulation.cs:228-229`) |
| `Enumerable.ToList` 4% | 약 0.4초 | 일부 그대로 (`DrainEvents` `Simulation.cs:257`, `Stables.cs:41`. 이 4%가 어느 호출인지는 추정) |
| `get_FoodCarried` 8.4% | 약 0.8초 | 고침 (묶음 훑기) |
| `ConsumeFood` 20.22% | 약 1.9초 | 고침 (지금 Food 0.65초) |
| `Plan`의 `Left`, `b__4` | — | 고침 (없어짐) |

환산은 `비율 × 9.58초`(1단계 12도시 전체)다.

### 1.3 지금 시간이 어디에 있나 (보고된 계측, `performance/s2_12.log`)
- 전체 6.89초, 하루 갱신 6.56초. 그중 라이벌 판단(Act) 4.28초(65%), 시장 0.29초, **나머지 2.00초**.
- 나머지 2.00초 안에 식량 0.65초, 시세 기억 약 0.4초, 그리고 속도 계산(`TotalTradeLevel`)이 들어 있다(추정).
- Act 안: 거래(Trade) 2.35초(16,574회, 회당 142µs), 후보 비교 0.74초(4,117회, 회당 179µs), 성장 0.32초.
- 할당 918,965,448바이트 ÷ 21,600일 = **하루 42.5KB**, 초당 127MB.
- 라이벌이 도시에 있는 날은 4,117일(19%)이다. 나머지 81%는 길 위다.

## 2. 핫패스의 할당과 낭비 (파일:줄, 모두 확인)

### 2.1 시계가 한 걸음 갈 때마다
| 위치 | 무엇이 생기나 |
|---|---|
| `Simulation.cs:364` → `322-337` `MovingRate` → `200-207` `SizeMult` → `189` `FreeAnimals` → `187` `TotalTradeLevel` | `Select`+`Distinct`(HashSet을 매번 만들고 키움)+`Sum(TradeLevel)`(인스턴스 메서드라 델리게이트도 매번). 분류마다 `Math.Pow` 반복(`178-185`). 라이벌 한 곳당 하루 5~7번(코드를 따라가며 센 값) |
| `Simulation.cs:339-343` `UpdateTravelDaysLeft` | `AdvanceTo`가 끝날 때마다(`402`) 위 계산을 한 번 더 |
| `Simulation.cs:217` → `Balance.cs:307-308` `IsDesert`, `RoutePlanner.cs:41` → `Balance.cs:304-305` `IsMountain` | 길 위에서 속도를 구할 때마다 클로저+`Any` |
| `Simulation.cs:334` → `MarketEvents.cs:62-63` → `53-54` `Product` | 사건이 켜져 있으면 클로저+`Where`+`Aggregate`를 두 번 |
| `SimulationMeet.cs:49` `WatchingRoads` | `_rivals.Any(...)` |
| `SimulationMeet.cs:61-88` `CheckMeets` → `:8` `RoadSpot.Road` | 둘 다 길 위면 문자열 두 개를 만들어 비교(`:69`) |
| `Simulation.cs:368` | 플레이어가 길 위면 걸음 간격이 `check_days` 0.05일 → 하루 20걸음 |

### 2.2 매일 (상단마다)
| 위치 | 무엇이 생기나 |
|---|---|
| `Simulation.cs:421` → `231` `UpkeepPerMonth` | 말 수백 마리를 매일 사전 조회+decimal 합산. 지금 데이터는 유지비가 전부 0이라 결과는 늘 0 |
| `Simulation.cs:429` → `952-953` `Remember` | 도시에 서 있는 날마다 `Where`+`ToDictionary`(크기를 몰라 3→7→17→37로 커짐). 46,572회, 회당 13.4µs |
| `Simulation.cs:536` → `Balance.cs:126-127` `Risk` | 길 위의 날마다 문자열 1~2개 |
| `Simulation.cs:437`, `443` | `Where`, `All` |
| `RivalCompany.cs:98`, `120` → `Simulation.cs:255-260` | `DrainEvents`가 비어 있어도 `ToList()`. 길 위의 날 1번, 도시에 있는 날 2번 |
| `Simulation.cs:667-718` `ConsumeFood` | 할당은 없음(2단계). 다만 매일 짐 전체를 훑고(`682-690`), 먹은 만큼 `RemoveRange`로 뒤쪽 전체를 당긴다(`709`). 말 580마리면 하루 약 39끼 |

### 2.3 라이벌이 도시에 있는 날 (Act)
| 위치 | 무엇이 생기나 |
|---|---|
| `RivalCompany.cs:199`, `327` → `Simulation.cs:958-978` | `CargoSummary`가 Dictionary를 하루 두 번 새로 만든다 |
| `RivalCompany.cs:176-193` `TradeGoods` | List를 두 번 새로 |
| `RivalCompany.cs:334` | `Where(...).ToArray()` 클로저 |
| `RivalCompany.cs:336-340` | 닿지 않는 도시까지 모든 도시에 `RouteBetween`. 호출 수가 12곳 58,592 → 40곳 171,136 |
| `RoutePlanner.cs:5` `Journey.TotalKm` | 읽을 때마다 `Legs.Sum(...)`(LINQ). 길은 캐시돼 있는데 합은 매번 |
| `RivalCompany.cs:382-383` | (목적지 × 품목)마다 `BuyCurve` 클로저와 델리게이트를 새로. 출발지 곡선은 품목당 하나면 된다 |
| `RivalCompany.cs:271` `Sells` → `Market.cs:93-94`, `91` | 튜플 키(문자열 2개) 조회 3번 + `GroupOf`(`Balance.cs:98`, 약한 참조 표 조회) |
| `RivalCompany.cs:363` | 더 좋은 후보가 나올 때마다 `new Plan` |
| `RivalCompany.cs:292-293` `SellsFood`, `297-304` `DaysToResupply` | 클로저+`Any`. 최고 난이도는 후보마다 모든 도시를 다시 돈다(도시² × 품목) |
| `RivalCompany.cs:311-312` | 식량 고를 때 `Where`+`OrderBy` |
| `RivalCompany.cs:230`, `237-245` → `Simulation.cs:784-797`, `915-931` | 말 한 마리 살 때마다 `Offers()`가 목록과 한글 라벨 문자열을 새로 만들고(`792`, `795`), `Stables.cs:16`의 LINQ를 돈다 |
| `RivalCompany.cs:407-421` `Relocate` | 도시마다 `BestPlan`(도시²) |

### 2.4 거래 한 번
| 위치 | 무엇이 생기나 |
|---|---|
| `Simulation.cs:41-48`, `1114` | **짐 한 개 = 객체 한 개**(`Lot`, 약 88바이트 추정). 살 때 개수만큼 만든다. **견적(`Quote`)과 실패한 거래에서도 만들고 버린다**(`1005-1006`, `1157`) |
| `Simulation.cs:1068` | `fills = new()`를 용량 없이 시작해 수천 개까지 배열을 키운다 |
| `Simulation.cs:1106-1107`, `1154` | 단위마다 double→decimal 변환 1번, decimal 곱 1번, 덧셈 1번 |
| `Simulation.cs:1026` | `RemoveAll`에 클로저 |
| `Simulation.cs:1035`, `1039` | `GroupBy`, `Skip().Count()` |
| `Simulation.cs:1046` | 거래마다 `RememberCity()` |
| `RivalCompany.cs:286`, `315` | 실패하면 수량을 줄여 다시 `Trade` → 그때마다 위 할당 반복 |
| `SimulationAutoTrade.cs:291-297`, `299-308` | 플레이어 자동 교역: 이분 탐색이 `Quote(buy)`를 약 log₂(수량)번 부르고, 부를 때마다 `Lot`을 그 수량만큼 만든다 |
| `SimulationBatches.cs:7-33` | 짐 합치기를 켜도 `Lot`은 단위마다 만든 뒤 합친다. 단위마다 짐 전체를 뒤에서부터 훑는다 |

짐 합치기를 켰을 때 할당량이 줄지 않은 것이 로그에 있다(보고된 계측): 12도시 918,965,448바이트(`s2_12.log`) → 짐만 켬 997,785,272바이트(`s4merge_12.log`), 8.6% 증가. 4단계에서 빨라짐이 들쭉날쭉했던 원인 가운데 하나로 본다(추정).

### 2.5 시장 (매일, 도시 수에 비례)
| 위치 | 무엇이 생기나 |
|---|---|
| `Market.cs:381-386` → `299-309` `FlowRate` | 도시마다 길마다 튜플 키 조회 + 문자열 키 조회 2~3번. 값은 길·전쟁·사건이 바뀔 때만 달라진다 |
| `Market.cs:393` | 재고마다 `rates[s.City]`(문자열 해시) |
| `Market.cs:421` | 잡음이 켜져 있으면 재고마다 `Math.Log(1 - noise.Max)`를 다시 계산 |
| `Market.cs:47-49`, `MarketProcessing.cs:5` | 재고 표의 키가 `(도시, 품목)` 문자열 튜플 |
| `Stables.cs:41` | 매일 `_stock.Keys.ToList()`, 가득 찬 재고도 매일 다시 쓴다(`:44`) |

### 2.6 실제 게임 설정에서만 (19번에는 안 잡힌다)
| 위치 | 무엇이 생기나 |
|---|---|
| `Market.cs:390`, `395-396` | 잡음이 켜져 있으면 `quiet`가 거짓 → 평형 건너뛰기가 걸리지 않는다. 재고마다 매일 정규 난수(`Log`·`Sqrt`·`Cos`) |
| `MarketEvents.cs:183` → `186-197` | 사건이 켜져 있으면 **매일** 모든 재고마다 클로저+`Where`(`:193`). 활성 사건이 그대로인 날에도 돈다 |
| `MarketEvents.cs:45` | `RealmIds`가 부를 때마다 `Select`+`Distinct`+`OrderBy` |
| `MarketEvents.cs:114`, `121`, `132`, `159`, `105` | 매일 `ToList` 2번, 나라마다 사건 표를 `Where`·`OrderBy`(정렬), `AtWar` 클로저 |

추정: 사건 배율 재계산은 재고 하나에 약 180바이트를 쓴다. 12도시(재고 약 330개) 하루 58KB ≈ 한 달 1.3GB로, 지금 잰 전체 할당(하루 42.5KB)보다 크다. 100도시(약 2,750개)면 한 달 약 10.7GB. 잡음 계산은 100도시에서 한 달 약 6초(Debug, 재고당 0.1µs로 잡은 값). 둘 다 미계측이다.

## 3. 새로 찾은 방법

앞선 조사([SIM_PERFORMANCE_20261212.md](../research/SIM_PERFORMANCE_20261212.md))의 주기 나누기·묶음 합치기·활성 개체·큰 걸음과 겹치지 않는 것만 적었다. "④" 같은 번호는 4절 항목이다.

| # | 방법 | 출처 | 근거 요약 | MUYEOK 어디에 | 결과 숫자 | 기대 효과 (추정) | 위험 |
|---:|---|---|---|---|---|---|---|
| 1 | 추적을 다시 읽고 GC를 따로 잰다 | [runtime #135050](https://github.com/dotnet/runtime/issues/135050), [PR #136091](https://github.com/dotnet/runtime/pull/136091) | .NET 10 표본 수집기가 멈출 때 `PollGCWorker`가 맨 위에 잡히는 알려진 문제 | 측정 사본(저장소 밖) | 안 바뀜 | 방향 교정. GC 설정에 헛손질을 막는다 | 없음 |
| 2 | 최적화(Release) 빌드로도 잰다 | [Learn: Optimize](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-options/code-generation), [godot #96435](https://github.com/godotengine/godot/issues/96435) | Optimize는 Debug에서 꺼짐이 기본. 이슈 사례: 같은 코드가 콘솔 Debug 1분 22초, Release 22초(3.7배). Godot는 `Debug`/`ExportDebug`/`ExportRelease` 구성을 쓴다 | `game/tests/Economy.Tests.csproj`, `game/Muyeok.csproj` | 안 바뀜 (저장 해시로 확인 필요) | 2~4배 | 19번의 측정 조건이 달라진다 → 사용자 결정. 기록만 추가하면 위험 없음 |
| 3 | 파생값을 바뀔 때만 다시 계산 (더티 플래그) | Victoria 3 DD#76의 modifier node(검색 요약만 확인), Dwarf Fortress Tarn Adams 인터뷰(검색 요약만 확인), Songs of Syx 모드 SyxSpeed "exact cache 약 20개"(검색 요약만 확인) | 값이 의존하는 것이 바뀔 때만 다시 계산하고 답은 같게 유지 | ①④⑤ | 안 바뀜 | ①만 약 1.0~1.5초 | 무효화를 빠뜨리면 틀린 값. 저장 해시 대조로 잡는다 |
| 4 | 개체마다가 아니라 묶음(런)으로 보관 | [Factorio FFF-176](https://factorio.com/blog/post/fff-176) | 벨트 위 아이템을 하나씩 옮기지 않고 간격만 저장. 이동 계산 50~100배, 벨트 전체 5~10배 기대라고 적음. 개별 정보는 버리지 않는다 | ② (`Simulation.cs:41-49`) | 안 바뀜 | 약 1.0~1.5초, 할당 절반 이하 | 손대는 함수가 많다(거래·식사·약탈·저장) |
| 5 | 핫패스 할당 없애기: LINQ→for, 컨테이너 재사용, 용량 미리 잡기 | [dotnet/skills collections-and-linq.md](https://github.com/dotnet/skills/blob/main/plugins/dotnet-diag/skills/analyzing-dotnet-performance/references/collections-and-linq.md), [reddit r/IndieDev: AI 상인 850명 4ms](https://www.reddit.com/r/IndieDev/comments/1v6135x/i_can_now_process_over_850_independent_ai/) | 스킬: `EnsureCapacity`, 메서드 안에서 매번 만드는 컬렉션 밖으로 빼기. reddit(.NET 10 코어 + Godot 화면, MUYEOK와 같은 구조): "AI가 상태를 조회하는 횟수를 줄이고 .NET이 최대한 할당하지 않게 한 것이 대부분" | ③④⑤ | 안 바뀜 | 약 0.7~1.0초 | 낮음 |
| 6 | 문자열 키를 번호와 배열로 (데이터 지향) | Songs of Syx 기술 해설(검색 요약만 확인), SyxSpeed "flat arrays, bit-identical"(검색 요약만 확인), dotnet/skills: FrozenDictionary 조회 약 50% 빠름 | 속성을 객체가 아니라 촘촘한 배열에 둔다 | `Market.cs:47-49`, `Simulation.cs:253`, `992` | 안 바뀜 | 조회가 많은 후보 비교·거래에서 20~40% | 큰 리팩터. FrozenDictionary는 나열 순서가 달라 조회에만 써야 한다(순서가 난수 순서를 정함) |
| 7 | `CollectionsMarshal` | [Learn API](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.collectionsmarshal), dotnet/skills(조회+갱신 약 48% 빠름) | `AsSpan(List)`, `GetValueRefOrAddDefault`로 이중 조회를 한 번으로 | `Simulation.cs:1059-1061`, `Market.cs:385` | 안 바뀜 | 작음 | 쓰는 동안 컬렉션을 바꾸면 안 된다 |
| 8 | 따라잡기 동안만 GC 지연 모드 `Batch` | [Learn: Latency modes](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency) | `Batch`는 백그라운드 GC를 막는 처리량 우선 모드. 실행 중에 바꿀 수 있다 | `EconomyBridge.cs:71`, `222`의 `CatchUp` 앞뒤 | 안 바뀜 | GC 실측 전에는 모름. 작을 것으로 본다 | 프로세스 전체 설정. 문서: 호스팅된 앱은 호스트 설정이 우선할 수 있다(Godot에서 미확인) |
| 9 | Server GC, Concurrent 끄기 (csproj) | [Learn: GC config](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector) | 기본은 Workstation + 백그라운드 GC. 설정은 GC 초기화 때만 읽는다 | csproj | 안 바뀜 | 미확인 | 게임 전체의 멈춤 특성이 바뀐다. Godot가 runtimeconfig를 따르는지 미확인. **추천하지 않음** |
| 10 | 계층 컴파일·PGO 설정 | [Learn: Compilation config](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation) | 계층 컴파일은 기본 켜짐. 동적 PGO도 기본 켜짐(.NET 8부터, 이 문장은 검색 요약만 확인) | — | 안 바뀜 | Release면 이미 적용 | 건드릴 것 없음. Debug에서는 최적화 자체가 꺼져 무관 |
| 11 | 따라잡기를 작업 스레드에서 돌리고 진행 표시 | incrementalgames.org의 Antimatter Dimensions 사례(검색 요약만 확인), Victoria 3 DD#76 틱 작업 사이 화면 갱신(검색 요약만 확인) | 계산은 그대로 두고 화면이 멈추지 않게 | `EconomyBridge.cs:53-83` (지금은 불러올 때 한 번에) | 안 바뀜 | 속도는 같다. 멈춘 화면이 없어진다 | Godot API는 메인 스레드에서만. 코어는 엔진 없는 C#이라 가능 |
| 12 | BenchmarkDotNet으로 후보끼리 비교 | [dotnet/skills microbenchmarking](https://github.com/dotnet/skills/blob/main/plugins/dotnet-diag/skills/microbenchmarking/SKILL.md) | 비교 축을 먼저 정한다. 케이스당 15~25초, `--job Dry` → `Short` → 기본 순 | 저장소 밖 임시 프로젝트 | 안 바뀜 | 판단 근거 | 낮음 |
| 13 | 길 감시를 같은 길에 있을 때만 잘게 | 코드 분석 (`Simulation.cs:368`) | 다른 길에 있으면 만날 수 없다 | D1 | **바뀜** | 이동 중 하루 20걸음 → 1~2걸음 | 5절 |
| 14 | 오프라인 상한, 틱 예산 | [The Math of Incremental Games: Offline Progress](https://open-loop-games.github.io/incremental-math/modern/offline-progress/) | Cookie Clicker 1시간 상한에 5% 비율, Antimatter Dimensions 틱 최대 100만 개, Synergism 길이와 무관하게 200틱 | D2 (`TECH.md:7` "오프라인 한 달치") | **바뀜** | 상한에 비례 | 5절 |
| 15 | 상태가 바뀌는 지점 사이를 식으로 건너뛰기, 볼 때만 계산 | tideward 개발 글(검색 요약만 확인): 86,400틱을 20~30개 전환으로. Kongregate "The Math of Idle Games I"(검색 요약만 확인): 묶음 구매 닫힌 식 | 재고 식 `Market.cs:410-419`는 사건이 없으면 1차 점화식, 잡음 `:421`은 AR(1) | D3, D4 | **바뀜** | 100곳 + 잡음에서 큼 | 5절 |
| 16 | 멀리 있는 것은 단순하게 (저주의 시뮬레이션) | X4 "low attention"(reddit, 검색 요약만 확인), STALKER A-Life 오프라인(검색 요약만 확인), r/gamedev "Simulating a world"(검색 요약만 확인) | 플레이어 근처만 정밀, 나머지는 간단한 수식 | D5 | **바뀜** | 라이벌이 많을 때 큼 | 사용자 확정(2026-12-10 "사람처럼 시뮬레이션, 기록이 남는다")과 부딪친다 |
| 17 | 후보를 먼저 걸러 상위만 정밀 평가 | EU5 Tinto Talks #106(검색 요약만 확인): 선거 후보를 상위 25개만 전체 평가 | `RivalCompany.cs:336`, `410` | D5 | **바뀜** | 최고 난이도 + 100곳에서 큼 | 걸러진 도시는 못 고른다 |
| 18 | 돈을 decimal에서 정수 고정소수로 | [Learn: 부동소수 형식](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/floating-point-numeric-types) | decimal은 96비트 정수 + 10의 거듭제곱. 문서도 성능이 더 중요하면 double을 쓸 수 있다고 적는다 | `Simulation.cs:1106-1114`, `1154` | **바뀜** | 거래 루프 수 배(미계측) | D6 |
| 19 | 라이벌을 병렬로 (거래는 모았다가 하루 끝에 반영) | r/gamedev 콜로니 스레드(검색 요약만 확인), Victoria 3 DD#76 병렬 배치(검색 요약만 확인) | 서로 독립이게 만든 뒤 스레드에 나눈다 | `Simulation.cs:435-448` | **바뀜** | 라이벌 4곳 이상일 때만 | D7 |

Godot 문서의 성능 항목([C# basics: Performance of C# in Godot](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html))은 GodotObject 속성 접근과 문자열·배열 넘기기(마샬링) 비용을 말한다. 코어는 엔진을 부르지 않으므로 오프라인 계산에는 해당 없고, `EconomyBridge.cs` 쪽 화면 갱신에만 해당한다.

## 4. 결과가 안 바뀌는 것: 먼저 잴 것과 상위 5개

### 4.0 먼저 잴 것 (게임 코드 변경 없음, 기준 변경 없음)
앞선 단계처럼 저장소 밖 측정 사본에서 한다.
1. **GC 실제 비용**: `CatchUp(21_600)` 앞뒤로 `GC.CollectionCount(0)`, `(1)`, `(2)`, `GC.GetTotalPauseDuration()`, `GC.GetTotalAllocatedBytes(true)`의 차이를 찍는다. 무엇이 할당되는지는 `dotnet-trace collect --profile gc-verbose`로 본다. 멈춤 합계가 전체의 5% 아래면 3절 8·9번은 접는다.
2. **Release 수치**: 같은 측정을 `-c Release`로 한 번 더 한다. 6·12·40도시 저장 SHA-256이 Debug와 같은지 본다. 같으면 정식 시험 로그에 Release 시간을 MEASURE 줄로 함께 남기기를 제안한다(19번 판정은 지금처럼 Debug, 20초 미만).
3. **19번이 못 보는 세 경로**: 각각 21,600일.
   - (가) 플레이어 자동 교역 노선 가동 + 라이벌
   - (나) `live` 규칙(잡음·사건·성장 켬) + 라이벌
   - (다) 4난이도 각각 (특히 최고)
4. **내보낸 게임 확인**: 내보내기 빌드가 `ExportRelease`(Optimize 켬)로 나오는지와 실제 한 달 따라잡기 시간. 코어가 `game/Muyeok.csproj`(Godot.NET.Sdk) 안에서 같이 컴파일되므로 #96435의 함정(참조 프로젝트만 최적화가 빠짐)에는 해당하지 않을 것으로 본다(추정).

### 공통: 같음을 확인하는 방법
- (a) 정식 `dotnet run --project game/tests/Economy.Tests.csproj -- .`의 01~40 PASS. 직전 커밋 출력과 비교해 시간 숫자(13번 1곳, 19번 2곳)만 다르고 PASS 줄과 MEASURE 줄이 글자 단위로 같다.
- (b) `performance/fixtures.py`의 6·12·40도시 세계에서 21,600일 뒤 저장 SHA-256이 2단계 값과 같다: 6도시 `22CA05FB…CFE24E`, 12도시 `E364330A…D590BA`, 40도시 `613D1B77…194792`(`s2_*.log`).
- (c) **새로 필요**: 4.0의 (가)(나)(다)를 720일씩 돌린 전후 저장 SHA-256. 아래 ①⑤의 절반은 19번 조건에서 실행되지 않는 줄이라 (a)(b)만으로는 검증되지 않는다.
- (d) UI 8종.
- 시험 기대값·단언·`balance-data`는 건드리지 않는다.

### ① 이동 속도 계산에서 LINQ와 반복 합산 없애기 (추정 −1.0~1.5초, 이동 중 오프라인에서는 훨씬 큼)
무엇을
- `Simulation.cs:187` `TotalTradeLevel`: 분류 목록(`Rules.Goods.Values`에서 처음 나온 순서, 중복 없음)을 `Simulation` 생성자에서 한 번 배열로 만들고 for로 합산한다.
- `Simulation.cs:178-185` `TradeLevel`: 문턱값 `tl.XpBase * (Math.Pow(tl.Growth, n) - 1)`(n = 1…MaxLevel)을 같은 식으로 한 번 계산해 배열에 두고, 지금처럼 앞에서부터 차례로 비교한다.
- **값 자체는 캐시하지 않는다.** `SkillXp`는 공개 사전이고 시험이 직접 고친다(`game/tests/Program.cs:439-440`).
- `Simulation.cs:228-229` `Capacity`, `231` `UpkeepPerMonth`, `163` `Camels`, `165-172` `DesertBonus`: `_horses`가 바뀌는 네 곳(생성자 `:89`, `Purchase` `:923`, `Apply` `SimulationSave.cs:86-87`, `DebugHorses` `SimulationMeet.cs:333-334`)에서 목록 순서대로 다시 합산해 필드에 둔다.
- `Balance.cs:304-308` `IsMountain`·`IsDesert`, `126-127` `Risk`: `SetPlan`(`Simulation.cs:312-319`) 때 다리마다 한 번 구해 `TravelLeg`에 두거나, `Balance`에 양방향 조회 표를 한 번 만든다.
- `MarketEvents.cs:53-63`: 나라별 배율 4종(유통·관세·조우·속도)을 `_active`가 바뀔 때만 다시 계산한다(`Begin` `:81-86`, `Finish` `:88-100`, `ResetEvents` `:210-213`, `ImportEvent` `:215-232`). 곱하는 순서는 지금처럼 `_active` 나열 순서.
- `SimulationMeet.cs:49`, `:69`, `Simulation.cs:437`, `443`: `Any`·`Where`·`All`을 for로. 길 비교는 문자열을 만들지 않고 두 도시 이름을 순서 맞춰 비교한다.

왜 같은가: 정수 합은 순서와 무관하다. 실수는 같은 입력에 같은 식을 같은 순서로 쓴다. 난수는 건드리지 않는다.

확인: 공통 (a)(b)(c). (c)의 (가)가 특히 필요하다(길 감시 경로).

### ② 짐을 "구매 묶음"으로 보관하기 (추정 −1.0~1.5초, 할당 절반 이하)
두 단계로 나눈다.

②-가 (작음, 먼저)
- `Simulation.cs:1065-1159` `Plan`: 살 때는 수량과 합계만 계산하고, `Lot`은 `Trade`가 성공한 뒤에만 만든다. `Quote(buy)`와 실패한 `Trade`는 객체를 만들지 않는다. 단가를 구하는 식과 순서(`1105-1107`, `1154`)는 그대로.
- `fills`(`:1068`)는 상단마다 하나를 재사용하거나 요청 수량으로 용량을 잡는다(`_mealBatches`가 이미 이 방식이다, `:50`).

②-나 (큼)
- 지금: `List<Lot>`에 단위마다 객체 하나(`:41-49`).
- 바꿈: 묶음 = 품목, 산지, 구매일, 손해 허용 여부가 같은 연속 단위. 묶음 하나가 단위별 원가·관세 배열(decimal)과 남은 범위(시작, 개수)를 가진다. 단위별 값과 순서는 그대로 남는다(4단계의 평균 합치기와 다른 점).
- 식사(`:667-718`): 같은 품목·구매일로 이어진 묶음들의 앞에서부터 줄인다(지금 `EndOfBatch` `:655-665`와 같은 경계). 시작 번호만 옮기면 되고, 뒤쪽을 당기지 않는다.
- 매도(`:1127-1149`, `1026-1033`): 지금처럼 앞에서부터 단위별로 판정한다. 건너뛴 단위는 묶음 안에 남긴다.
- 요약(`:958-978`): **지금과 같은 순서로 단위마다 더한다.** 묶음 소계를 미리 더해 두지 않는다. 관세 도시에서는 원가가 `decimal × decimal`이라 자릿수가 28자리를 넘어 반올림될 수 있고, 그러면 더하는 순서에 따라 끝자리가 달라질 수 있다(추정).
- 무작위 손실(`SimulationBatches.cs:74-83`), 약탈(`SimulationMeet.cs:234-260`): 단위 번호 → 묶음 위치로 바꾸는 함수 하나를 둔다. 정렬 기준(`:254-257`)은 그대로.
- 저장(`SimulationSave.cs:34`, `SimulationBatches.cs:41-65`): 저장할 때 단위별 `SaveLot`으로 풀어 쓴다. **저장 JSON이 지금과 같으므로 저장 SHA-256 대조를 그대로 쓸 수 있다.**
- 4단계의 짐 합치기 옵션(`Lot.Units`, `Range`)은 "모든 단위의 값이 같은 묶음"으로 같은 구조에 담을 수 있다. 옵션을 유지할지는 사용자 결정(5절 D8).

확인: 공통 (a)(b)(c) + 4단계 40번 시험 + `followup/cargo_a.log`와 같은 혼합 적재 120건 대조.

### ③ 도시 시세 기억을 가볍게 (추정 −0.3~0.4초)
- `Simulation.cs:952-953` `Remember`: 도시별 상장 품목 배열을 `Market`이 캐시한다(`_dailyPiles`처럼 `BuildCity`에서 무효화, `MarketGrowth.cs:74`). `Remember`는 `new Dictionary<string, double>(개수)`에 for로 채운다.
- 품목 순서는 `Rules.Goods.Keys` 순서를 지킨다. 저장 JSON의 순서가 같아야 해시가 같다.
- 사전을 재사용하지는 않는다. `LearnFrom`(`SimulationMeet.cs:272-282`)이 `MarketMemory`를 상단끼리 공유하므로, 한 사전을 고쳐 쓰면 남의 기억이 바뀐다(시험 21번이 `ReferenceEquals`로 본다, `Program.cs:934`).

확인: 공통 (a)(b). 시세 기억을 보는 시험은 05·06·07·21번이다.

### ④ 라이벌 판단의 반복 조회와 임시 객체 줄이기 (추정 −0.3~0.5초, 100곳·최고 난이도에서 더 큼)
- `RivalCompany.cs:382` `BuyCurve`, `379` `BuyStock`: 품목당 한 번 구해 목적지 루프에 넘긴다. 정규 난수를 뽑는 순서(`:347`, `:377`)는 그대로 둔다.
- `RivalCompany.cs:271` `Sells`, `292-293` `SellsFood`: (도시, 품목) 표와 도시별 "식량을 파는가"를 `Market`이 캐시한다(`BuildCity`에서 무효화).
- `RivalCompany.cs:297-304` `DaysToResupply`: 도시별 "가장 가까운 식량 도시까지 km"를 캐시한다. 일수는 `km ÷ kmPerDay`로 그 자리에서 구한다. 같은 수로 나누므로 최솟값이 같다.
- `RivalCompany.cs:336-340`: 출발지별로 닿는 목적지 목록(길 수 제한 반영, 도시 순서 유지)을 캐시한다.
- `RoutePlanner.cs:5` `Journey.TotalKm`: 만들 때 한 번 계산한다(정수 합).
- `RivalCompany.cs:363` `new Plan`은 지역 변수로, `:327`의 빈 Dictionary와 `:176-193`의 List, `Simulation.cs:958-978`의 Dictionary는 재사용 버퍼로.
- `RivalCompany.cs:237-250` + `Simulation.cs:915-931`: 말·마차를 살 때 `Offers()`(라벨 문자열 포함)를 거치지 않고 `CheckPurchase`(`:802-812`)를 바로 쓰는 내부 경로를 둔다. 실패 사유의 판정 순서는 같게. `:230`의 최소 식량 기준가는 한 번 계산한다.
- `Simulation.cs:255-260` `DrainEvents`: 비어 있으면 `Array.Empty<SimEvent>()`를 돌려준다.
- 2차(큼): `Market.cs:47-49`의 튜플 키 사전을 도시별 표 + 품목 번호 배열로 바꾼다.

확인: 공통 (a)(b)(c)의 (다). 20번의 난이도별 자산 네 숫자(1,049,155 < 1,379,292 < 1,414,139 < 1,417,575)가 그대로여야 한다.

### ⑤ 매일 도는 시장·사건·마구간의 LINQ와 재계산 없애기 (19번 조건 −0.05~0.1초, 실제 설정에서 큼)
- `MarketEvents.cs:186-197` `UpdateEventMults`: 매일(`:183`) 부르지 않고 활성 사건 집합이 바뀐 날에만 부른다(`Begin`, `Finish`, 불러오기, `BuildCity` `MarketGrowth.cs:142`). 남은 일수만 줄이는 `:119`는 배율과 무관하다. 안쪽 `Where`(`:193`)는 나라별 활성 목록을 한 번 뽑아 for로.
- `MarketEvents.cs:45` `RealmIds`: 생성자에서 한 번 정렬해 둔다. `:132`, `:159`의 사건 표 `Where`·`OrderBy`도 한 번만. `:114`, `:121`의 `ToList`는 재사용 버퍼로.
- `Market.cs:299-309` `FlowRate`: 도시별 값을 캐시하고 `SetRoadState`(`:286-290`), `SetWarState`(`:292-296`), 사건 시작·끝에서 무효화한다. `:393`의 `rates[s.City]`는 재고에 도시 번호를 두고 배열로. `:421`의 `Math.Log(1 - noise.Max)`는 루프 밖으로.
- `Stables.cs:39-49`: 항목을 고칠 수 있는 객체로 두고 `ToList`를 없앤다. 재고가 가득이고 진행이 0이면 건너뛴다(지금도 같은 값을 다시 쓸 뿐이다, `:44`).
- 덤: `Market.cs:395-396`의 평형 건너뛰기는 잡음이 켜지면 통째로 꺼진다. 재고 계산은 잡음과 무관하므로 "재고는 쉬고 잡음만 굴리기"로 나눌 수 있다(같은 결과, 효과는 작음).

확인: 공통 (a)(b) + **(c)의 (나)가 필수**. 이 항목의 대부분은 사건·잡음이 켜져야 실행된다.

## 5. 결과가 바뀌는 방법 (설계 결정 필요)

| | 방법 | 장점 | 단점 |
|---|---|---|---|
| D1 | 길 감시(0.05일)를 플레이어와 라이벌이 같은 길에 있을 때만 | 플레이어 이동 중 하루 20걸음 → 1~2걸음. 만남 규칙은 그대로 | 라이벌 위치를 잘게 더하던 것이 크게 더해져 부동소수 끝자리가 달라진다. 드물게 도착 시각·만남이 달라질 수 있다. 기대값을 다시 맞춰야 한다 |
| D2 | 오프라인 상한 또는 구간별 정밀도 (예: 최근 N일만 하루 단위) | 가장 단순하고 확실하다. 시간이 상한에 비례한다 | "오프라인 한 달치 계산"(`TECH.md:7`)을 바꾼다. 상한 밖의 경제·라이벌을 어떻게 채울지 규칙이 새로 필요하다 |
| D3 | 시장을 볼 때만 계산 (재고는 닫힌 식, 잡음은 k일치 분포에서 한 번에) | 아무도 안 들르는 도시는 0에 가깝다. 100곳 + 잡음에서 효과가 크다 | 난수 순서가 바뀌어 같은 시드의 결과가 전부 달라진다(분포는 거의 같음). 충족률 이동평균과 성장 판정은 매일 값이 필요해 식이 복잡하다 |
| D4 | 거래 단가를 단위별이 아니라 묶음 한 번의 식(적분 근사)으로 | 거래가 수량과 무관하게 한 번 계산 | 합계가 조금 달라진다. 손해 판정이 단위별 → 묶음별로 바뀐다(4단계 짐 합치기와 같은 문제) |
| D5 | 라이벌 저주의 시뮬레이션, 또는 후보 도시를 먼저 걸러 상위만 평가 | 라이벌 수·도시 수가 늘어도 버틴다 | "사람처럼 시뮬레이션하고 기록이 남는다"(사용자 확정 2026-12-10)와 부딪친다. 난이도별 자산 순서를 다시 검증해야 한다 |
| D6 | 돈을 decimal에서 정수 고정소수로 | 거래 루프의 변환·곱셈이 빨라진다 | 반올림이 달라진다. 저장 형식 변경. 장부 검산(`Opening + Booked = Cash`)을 다시 맞춰야 한다 |
| D7 | 라이벌 병렬 처리 | 코어 수만큼 빨라질 수 있다 | 같은 날 서로의 거래를 못 본다(규칙 변경). 라이벌이 1곳이면 이득이 없다 |
| D8 | 이미 넣어 둔 주기 나누기·짐 평균 합치기 | — | 지금처럼 끔을 권한다. 주기는 성장 판정을 바꿨고, 짐 합치기는 할당이 줄지 않았다(2.4절). ②-나를 하면 짐 합치기의 속도 목적은 결과 변화 없이 달성된다 |

추천: **지금은 아무것도 켜지 않는다.** 4.0과 ①~⑤를 한 뒤 4.0의 (가)(나)(다)를 다시 재고, 20초에 가까운 경로가 남으면 D1 → D2 순으로 사용자에게 묻는다. D3~D7은 라이벌 수와 100곳 지도가 정해진 뒤에 본다.

## 6. 도시 40곳·100곳 예상

보고된 계측(2단계, 19번과 같은 조건, 초)과 직선 연장(추정).

| 항목 | 6곳 | 12곳 | 40곳 | 100곳 (추정) | 무엇에 비례하나 |
|---|---:|---:|---:|---:|---|
| 전체 | 7.06 | 6.89 | 7.04 | 약 8.3 | — |
| 시장 하루 갱신 | 0.106 | 0.291 | 0.866 | 약 2.2 | **도시 수** (도시당 0.018~0.024) |
| 그중 NPC 유통 | 0.083 | 0.212 | 0.634 | 약 1.6 | 도시 수 |
| 그중 공방 | 0.001 | 0.037 | 0.112 | 약 0.28 | 가공 도시 수 |
| 인구·충족 | 0.018 | 0.037 | 0.115 | 약 0.29 | 도시 수 |
| 길 찾기 | 0.006 | 0.011 | 0.031 | 약 0.08 | 도시 수 (호출 58,592 → 171,136) |
| 후보 비교 1회 | 68µs | 179µs | 220µs | 비슷 | 닿는 도시 수 (보통은 길 2개까지) |
| 라이벌 판단 합계 | 5.02 | 4.28 | 4.04 | 비슷 | **라이벌 수 × 상단 크기** |
| 시세 기억 | 0.33 | 0.62 | 0.65 | 비슷 | 상단 수 |
| 식량 | 0.50 | 0.65 | 0.55 | 비슷 | 상단 수 × 짐 개수 |

읽는 법
- 100곳 전체 = 40곳 7.04 − 시장 0.87 + 시장 2.16 = 약 8.3초. 40곳 지도는 12곳을 복제한 시험용이라 실제 지도와는 다를 수 있다(RESULT.md도 같은 단서를 달았다).
- **도시 수에 비례하는 것은 시장뿐이고 전체의 작은 부분이다.** 전체의 60% 이상은 라이벌 한 곳의 판단·거래이고, 상단 크기가 말 580마리 안팎에서 멈춘 것으로 보여(세 지도 모두 580~585마리) 도시 수와 거의 무관하다.
- 표에 없는 위험(모두 미계측)
  - **라이벌 수**: 한 곳에 한 달 4~5초(Debug). 수는 미정(`RIVALS.md:141`). 5곳이 모두 같은 크기까지 큰다고 가정하면 라이벌만 20~25초다.
  - **최고·어려움 난이도**: `reach_legs` 0이라 후보 비교가 도시 수에, `Relocate`가 도시²에 비례한다. 최고의 보급 확인(`RivalCompany.cs:297-304`)은 100곳에서 판단 한 번에 조회 20만 번이 될 수 있다(100 × 100 × 품목 20). ④의 캐시로 없어진다.
  - **실제 설정**: 잡음 계산이 100곳에서 한 달 약 6초, 사건 배율 재계산 할당이 한 달 약 10.7GB(2.6절). ⑤로 배율 쪽은 없어지고, 잡음은 D3 없이는 도시 수에 비례해 남는다.
  - **플레이어 이동 중**: 2.1절의 20걸음. 도시 수와는 무관하지만 라이벌 수에 곱해진다.

## 7. 스킬 카탈로그

- 이 실행에는 `manage_catalog` 도구가 없어 `hermes skills search dotnet`, `hermes skills search "game simulation performance"`(읽기 전용)로 찾았다. 설치하지 않았다.
- `dotnet` 25건 가운데 쓸 것은 dotnet/skills의 `dotnet-diag` 묶음뿐이다(스킬 7개: analyzing-dotnet-performance, dotnet-trace-collect, microbenchmarking, dump-collect, clr-activation-debugging, android·apple 크래시 기호화). 앞의 둘은 앞선 조사에서 이미 썼고, 이번에 새로 읽은 것은 `microbenchmarking`과 `analyzing-dotnet-performance/references/collections-and-linq.md`다.
- 게임 쪽 16건은 웹 게임 기초·2D 시험 등으로, 코어 시뮬레이션 속도와는 무관했다.
- 빌린 규칙: 핫패스가 아닌 곳은 고치지 않는다, 근거 없는 `unsafe`를 쓰지 않는다, 동작이 바뀔 수 있는 고침은 따로 표시한다(`optimizing-dotnet-performance.agent.md`).

## 8. 출처

본문을 연 것
- dotnet/runtime #135050: https://github.com/dotnet/runtime/issues/135050 (가운데 댓글 일부는 잘려서 못 봄)
- dotnet/runtime PR #136091 (release/10.0): https://github.com/dotnet/runtime/pull/136091
- dotnet/runtime 회귀 시험 `SampledStacksOmitGCPollHelpers`: https://github.com/dotnet/runtime/blob/main/src/tests/tracing/eventpipe/eventsvalidation/SampleProfilerSampleType.cs
- Microsoft Learn, GC 설정: https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector (가운데 일부 생략된 채로 봄. Gen0 크기 설정은 본 범위에서 찾지 못함)
- Microsoft Learn, Latency modes: https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency
- Microsoft Learn, Compilation config: https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation (PGO 기본값 문장은 발췌에 없었음)
- Microsoft Learn, C# 컴파일러 옵션(Optimize): https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-options/code-generation
- Microsoft Learn, CollectionsMarshal: https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.collectionsmarshal
- Microsoft Learn, 부동소수 형식(decimal): https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/floating-point-numeric-types
- dotnet/skills dotnet-diag 스킬 목록: https://github.com/dotnet/skills/tree/main/plugins/dotnet-diag/skills
- dotnet/skills microbenchmarking SKILL.md: https://github.com/dotnet/skills/blob/main/plugins/dotnet-diag/skills/microbenchmarking/SKILL.md (가운데 일부 생략)
- dotnet/skills optimizing-dotnet-performance.agent.md: https://github.com/dotnet/skills/blob/main/plugins/dotnet-diag/agents/optimizing-dotnet-performance.agent.md
- dotnet/skills collections-and-linq.md: https://github.com/dotnet/skills/blob/main/plugins/dotnet-diag/skills/analyzing-dotnet-performance/references/collections-and-linq.md
- godotengine/godot #96435: https://github.com/godotengine/godot/issues/96435 (가운데 일부 생략)
- Godot 문서, C# basics: https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html
- Factorio Friday Facts #176: https://factorio.com/blog/post/fff-176
- The Math of Incremental Games, Offline Progress: https://open-loop-games.github.io/incremental-math/modern/offline-progress/
- reddit r/IndieDev "I can now process over 850 independent AI Merchants in ~4ms": https://www.reddit.com/r/IndieDev/comments/1v6135x/i_can_now_process_over_850_independent_ai/

검색 요약만 확인
- Microsoft Learn, dotnet-trace (`dotnet-sampled-thread-time`은 벽시계 시간 표본): https://learn.microsoft.com/en-us/dotnet/core/diagnostics/dotnet-trace
- dotnet/runtime PR #135219 (main 쪽 고침)
- Paradox, Victoria 3 Dev Diary #76 (modifier node, 병렬 배치): https://paradoxinteractive.com/games/victoria-3/news/dev-diary-76-performance
- Paradox, EU5 Tinto Talks #106: https://forum.paradoxplaza.com/forum/developer-diary/tinto-talks-106-24th-of-april-2026.1918744/
- Game Developer, Tarn Adams 인터뷰 (Dwarf Fortress 최적화): https://www.gamedeveloper.com/programming/how-tarn-adams-upgraded-and-optimized-dwarf-fortress-for-its-official-steam-release
- Dwarf Fortress Wiki, Maximizing framerate: https://dwarffortresswiki.org/Maximizing_framerate
- Songs of Syx Under the Hood: https://www.simstructures.com/songs-of-syx-under-the-hood
- SyxSpeed 모드 설명: https://mod.io/g/songsofsyx/m/syxspeed-halby
- reddit r/songsofsyx "Crowd Control" (개발자 글): https://www.reddit.com/r/songsofsyx/comments/dirkmw/crowd_control/
- reddit r/X4Foundations (low attention): https://www.reddit.com/r/X4Foundations/comments/1vwyejq/is_and_oos/ , https://www.reddit.com/r/X4Foundations/comments/g5rl29/question_about_what_happens_to_the_parts_of_the/
- reddit r/gamedev "How can colony management games simulate 500+ units": https://www.reddit.com/r/gamedev/comments/1uccg2b/how_can_colony_management_games_simulate_500/
- reddit r/gamedev "Simulating a world": https://www.reddit.com/r/gamedev/comments/f1t31r/simulating_a_world/
- reddit r/godot "C# Garbage Collector Question", "My C# advice": https://reddit.com/r/godot/comments/mvi068/c_garbage_collector_question , https://reddit.com/r/godot/comments/1cjkn7f/my_c_advice
- godotengine/godot #105750 (C# 끊김): https://github.com/godotengine/godot/issues/105750
- tideward, The math behind idle games: https://tideward.app/blog/the-math-behind-idle-games
- Kongregate, The Math of Idle Games Part I: https://www.kongregate.com/en/pages/the-math-of-idle-games-part-i
- incrementalgames.org, 오프라인 진행 12가지: https://incrementalgames.org/guides/how-to-implement-offline-progress
- STALKER A-Life 설명: https://medium.com/black-shell-media/a-life-an-insight-into-ambitious-ai-2eb435fa4054
- Patrician IV 인터뷰 (AI 상인도 시뮬레이션한다는 말뿐, 속도 이야기는 없음): https://www.gamewatcher.com/interviews/patrician-iv-interview/11366

열지 못했거나 쓸 내용이 없던 것
- Argosy 개발자의 기술 글(Steam): https://store.steampowered.com/news/app/4847550/view/674000651716395151 — 열렸지만 본문이 거의 추출되지 않았다.
- mertozen.com의 PerfView 글 — 시간 초과로 열지 못했다. 검색 요약에서는 `PollGCWorker`를 "GC 대기"로 읽는데, 1.1절의 런타임 팀 설명과 다르다.
- Port Royale 개발 글, GDC 발표, X4 개발사(Egosoft) 공식 글 — 속도에 관한 것은 찾지 못했다.
- Microsoft Learn "Garbage collection and performance" — 열었지만 쓸 내용이 없었다.

## 9. 이 조사의 한계

- 아무것도 돌리지 않았다. "추정"이라고 적은 시간은 1단계 추적 비율과 2단계 타이머에서 계산한 값이고, 타이머끼리 겹치는 구간이 있어 더해서 맞아떨어지지 않는다.
- 추적은 한 번, 1단계 코드, Debug, 표본 치우침이 있는 수집기로 뜬 것이다.
- `Lot` 88바이트, 사건 배율 180바이트, 잡음 재고당 0.1µs는 구조를 보고 잡은 값이다.
- 다른 조사자(무역지피티)의 결과는 보지 않았다.
- `docs/README.md`에 링크를 추가하지 않았다(파일 하나만 쓰라는 조건). 필요하면 사용자 승인 뒤에 넣는다.
