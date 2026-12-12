MUYEOK 시뮬레이션 속도를 더 올릴 방법을 조사해 주세요. 조사·제안만 합니다. 코드는 고치지 않고, 파일도 아래 출력 파일 하나만 씁니다. 답과 문서는 한국어로 씁니다.

## 배경
- MUYEOK: Godot 4.6 .NET(C#) 육상 교역 게임. 코어는 엔진 없는 순수 C#(`game/core/*.cs`), 데이터는 `balance-data/p0_economy.json`. 저장소: C:/Users/wlgml/MUYEOK-main (main 97d6b1b).
- 도시 12곳(목표 100곳, 다음 단계 약 40곳). 하루 단위 시뮬레이션: 도시 시장(재고·가격·NPC 유통·인구 성장·공방 가공), 플레이어 상단, AI 라이벌 상단(말 수백·짐 묶음 수천까지 큼). 오프라인 따라잡기: 현실 한 달 = 게임 21,600일을 하루씩 돌린다. 시험 19번은 "라이벌과 함께 오프라인 한 달"이 20초 미만이어야 한다(기준은 바꾸지 않는다).
- 지금 19번: 6.5초(12도시, .NET 10 Debug 빌드로 측정).
- 이미 한 것과 결과: `artifacts/exp1-cities-20261211/RESULT.md`의 "속도 개선" 장과 `artifacts/exp1-cities-20261211/performance/`. 꼭 먼저 읽으세요.
  - dotnet-trace 상위: `PollGC` 41.5%(GC 대기), `Simulation.ConsumeFood` 20%, `Simulation.Plan`(라이벌 판단) 25%, `CargoSummary` 5.9%, `Lot.get_Good`/`get_Day` 등 짐 묶음 접근.
  - 결과가 안 바뀌는 코드 개선(선형 탐색, 평형 재고 건너뛰기)은 넣었다.
  - 주기 나누기(NPC 주 1회, 충족률 월 1회)와 짐 묶음 합치기·오프라인 시장 주기는 넣었지만 기본 꺼짐. 주기를 켜면 성장 판정·라이벌 자산이 크게 바뀌었고, 짐 합치기는 빨라짐이 들쭉날쭉했다.
- 앞선 조사: `docs/production/research/SIM_PERFORMANCE_20261212.md` (Victoria 3 DD#76, RimWorld 틱, Factorio 활성 개체, .NET 공식 스킬). 이것과 겹치지 않는 새 방법을 우선 찾으세요.

## 조사 범위 (순서대로)
1. 저장소 코드: `game/core/Simulation*.cs`, `Market*.cs`, `RivalCompany.cs` 등의 핫패스를 직접 읽고, GC 할당이 생기는 곳(LINQ, 람다 캡처, 박싱, 호출마다 new List/Dictionary, 문자열 키, record/class 짐 묶음)을 파일:줄로 찾는다.
2. 스킬·공식 자료: Hermes 스킬 카탈로그(`manage_catalog` search, 설치는 하지 말 것)와 GitHub의 SKILL.md(dotnet/skills 등), Microsoft Learn(.NET GC 모드: Server/Concurrent/`TieredPGO`, Release 빌드, `GCSettings.LatencyMode`, `ArrayPool`, struct-of-arrays, `CollectionsMarshal`), Godot .NET 문서의 성능 항목.
3. 비슷한 게임·개발자 경험: reddit(r/gamedev, r/csharp, r/godot, r/incremental_gamedev, r/proceduralgeneration 등), 패러독스·Factorio·Dwarf Fortress·Songs of Syx·X4·Port Royale/Patrician 개발 글, GDC. 대규모 AI 상인·경제 시뮬레이션·오프라인 따라잡기에 대한 것. reddit 본문이 안 열리면 검색 요약만 쓰고 "검색 요약만 확인"이라고 표시.

## 결과 형식 (출력 파일에)
1. 새로 찾은 방법 표: 방법 | 출처(URL) | 근거 요약 | MUYEOK 어디에(파일:줄) | 결과 숫자가 바뀌나(안 바뀜/바뀜) | 기대 효과(대략) | 위험
2. 결과 안 바뀌는 것 중 효과 큰 순 상위 5개를, 구현 지시서에 바로 넣을 수 있게 구체적으로(무엇을 어떻게 바꾸는지, 같음을 확인하는 방법).
3. 결과가 바뀌는 방법은 "설계 결정 필요"로 따로 묶고 장단점.
4. 도시 40곳·100곳에서의 예상(무엇이 도시 수에 비례하는지, 앞선 계측 6/12/40도시 표를 근거로).
5. 출처 목록(실제로 연 것만, 못 연 것은 표시).
