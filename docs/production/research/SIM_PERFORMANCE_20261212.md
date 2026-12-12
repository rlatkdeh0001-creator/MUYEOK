# 시뮬레이션 속도 개선 조사 (2026-12-12, 무역클로드)

사용자: "일단 이런게임에서 속도개선을어떻게하는지 레딧이나 스킬같은거찾아봐바"

배경: 확장 1단계(도시 12곳)에서 19번(라이벌과 함께 오프라인 한 달, 기준 20초)이 main 11.7초 → 16.4초(무역지피티 보고) / 22.2초(무역클로드 재실행, 실패)가 됐다. 최종 목표는 도시 100개다.

## 1. 저장소에 이미 있는 것
- 19번 기준 20초는 그대로 둔다(HANDOFF "시험 시간 주의"). PC 부하로도 느려진다(CPU 시간 36.5초 / 걸린 시간 37.3초, 2026-12-11).
- P2b 때 라이벌 대상단(말 수백, 짐 수천 묶음) 속도를 이미 한 번 고쳤다. 단계별 Stopwatch로 재고, (품목, 산지) 묶음마다 한 번만 계산, 끼니 고르기를 정렬 대신 한 번 훑기, 거래 값 계산을 한 번만 만들기 등으로 고쳤고, 같은 시드 PASS 숫자는 그대로였다. (game-design-planning 스킬 6f)

## 2. 스킬·공식 자료
| 출처 | 내용 | MUYEOK에 쓸 것 |
|---|---|---|
| .NET 공식 스킬 `analyzing-dotnet-performance` (dotnet/skills) | C# 코드의 느린 패턴 약 50가지를 찾는 순서. 자주 도는 곳(핫패스)의 LINQ, 호출마다 `new Dictionary/List`, 문자열 키 등을 본다. LINQ는 핫패스에서만 문제 삼고, 근거 없는 `unsafe`·미세 최적화는 하지 않는다 | 계측으로 찾은 핫패스(시장 하루 갱신, 라이벌 판단)에만 적용한다 |
| .NET 공식 스킬 `dotnet-trace-collect` | Windows + 최신 .NET은 PerfView(관리자) 또는 `dotnet-trace`(관리자 없이)로 CPU 샘플링을 뜬다 | 손으로 Stopwatch를 박기 전에 `dotnet-trace`로 어느 함수가 시간을 먹는지 먼저 본다 |
| 카탈로그 커뮤니티 스킬 `godot-performance-optimization` 등 | Godot 화면(렌더·노드) 쪽 최적화 | 19번은 Godot 없이 도는 C# 코어라 해당 없음 |

스킬은 설치하지 않고 규칙만 빌린다(팀 규칙).

## 3. 비슷한 게임·개발자 경험
- **Victoria 3 개발 일지 #76 (성능)**: 한 틱의 일을 "틱 작업"으로 나누고 작업마다 도는 주기(연·월·주·일·틱)를 따로 둔다. 매일 밤 시험에서 가장 비싼 작업 10개를 잰다. 가장 비싼 것은 고용 갱신이고, 이것은 인구 "숫자"가 아니라 인구 "묶음 개수"에 비례해서, 작은 묶음을 더 적극적으로 합쳐 빨라졌다. 메모리 할당기 교체로 약 4%.
- **RimWorld 틱 일정**: 일반 틱(초당 60), 드문 틱(250틱마다), 긴 틱(2000틱마다) 세 목록으로 비싼 일을 드물게 돌리고, 같은 주기의 일도 서로 다른 틱에 흩어 놓는다.
- **Factorio FFF #204**: 일하는 개체(활성)만 갱신하고, 쉬는 개체는 깨울 때까지 건너뛴다. 메모리 배치 같은 미세 최적화는 "측정을 많이 해서" 확인한다.
- **reddit r/incremental_gamedev·r/incremental_games (검색 요약만 확인)**: 오프라인 진행을 1초 틱으로 다시 돌리면 길어질수록 느려진다. 큰 걸음으로 건너뛰거나, 정해진 속도는 식으로 한 번에 계산한다.
- **reddit r/gamedev·r/Unity3D 월드 시뮬레이션 (검색 요약만 확인)**: 수천 개체의 판단은 매 틱 하지 않고 나눠서(몇 틱마다, 차례로) 한다. 트리거를 너무 자주 확인하는 것이 흔한 원인이다.

## 4. MUYEOK와 연결
| 방법 | MUYEOK 지금 | 결과 숫자가 바뀌나 | 처리 |
|---|---|---|---|
| 먼저 재기 (`dotnet-trace` + 단계별 시간표, 6/12도시 비교) | 무역지피티가 단계별 계측 준비 중 | 안 바뀜 | **이번** |
| 코드만 빠르게 (핫패스 LINQ·할당 줄이기, 한 번만 계산) | P2b 때 라이벌 쪽에서 해 본 방법 | 안 바뀜 | **이번** |
| 쉬는 것 건너뛰기 (재고가 평형인 품목, 길 위의 라이벌 판단) | 일부만(라이벌은 도시에서만 판단) | 대부분 안 바뀜 | 이번, 바뀌면 보고 |
| 주기 나누기 (인구 성장·충족률·NPC 유통을 매일 → 주/월) | 모두 매일 | **바뀜** (경제 결과) | 2단계 전에 질문 |
| 묶음 합치기 (짐 묶음·도시 재고 묶음, Vic3 인구 합치기) | 짐은 산 날·값마다 묶음 | **바뀜** (손해 판정이 묶음 단위) | 2단계 전에 질문 |
| 오프라인 큰 걸음 (플레이어와 먼 도시는 식으로 건너뛰기) | 하루씩 그대로 돌림 | **바뀜** | 나중 (도시 40곳 이상) |

## 5. 선택지
- **A. 재기 + 숫자가 안 바뀌는 코드 개선만** (지금 무역지피티 작업)
  - 장점: 시험 결과가 그대로라 검증이 쉽다. 위험이 낮다.
  - 단점: 도시 수에 비례해 느는 구조는 그대로라, 100곳까지는 모자랄 수 있다.
- **B. A + 주기 나누기**
  - 장점: 도시가 늘어도 많이 빨라진다(Vic3·RimWorld 방식).
  - 단점: 경제 결과가 바뀌어 기대값을 다시 맞춰야 한다. 사용자 결정이 필요하다.
- **C. A + B + 묶음 합치기·오프라인 큰 걸음**
  - 장점: 100곳에 가장 안전하다.
  - 단점: 손해 판정·라이벌 정확도 같은 규칙에 손이 간다. 일이 가장 크다.

**추천: 이번 1단계는 A.** 12곳에서는 A로 12초 근처까지 갈 가능성이 크다(P2b 때 같은 방식으로 기준 안에 들어왔다). B는 2단계(약 40곳) 지시서를 쓰기 전에 A의 계측표를 보고 정한다. 계측표에서 "도시 수에 비례하는 작업"이 무엇인지가 B를 할지의 근거다.

## 사용자 답 (2026-12-12)
- 사용자: "좋아 다 해보자 그러면" → A·B·C를 모두 해 본다. 순서와 시험 방법은 EXP1 지시서 "추가 지시 2". 결과가 바뀌는 방법(B·C)은 기본값을 꺼 둔 채 넣고, 켤지는 측정을 보고 정한다.

## 출처
- Paradox, Victoria 3 Dev Diary #76 - Performance: https://www.paradoxinteractive.com/games/victoria-3/news/dev-diary-76-performance
- dotnet/skills, analyzing-dotnet-performance SKILL.md: https://github.com/dotnet/skills/blob/main/plugins/dotnet-diag/skills/analyzing-dotnet-performance/SKILL.md
- dotnet/skills, dotnet-trace-collect SKILL.md: https://github.com/dotnet/skills/blob/main/plugins/dotnet-diag/skills/dotnet-trace-collect/SKILL.md
- Microsoft Learn, Debug high CPU usage (.NET): https://learn.microsoft.com/en-us/dotnet/core/diagnostics/debug-highcpu
- RimWorld 틱 일정 (HugsLib wiki, 검색 요약만 확인): https://github.com/UnlimitedHugs/RimworldHugsLib/wiki/Custom-Tick-Scheduling
- Factorio Friday Facts #204: https://www.factorio.com/blog/post/fff-204
- reddit r/incremental_gamedev "Any suggestions on how to tackle offline progress simulation?" (검색 요약만 확인): https://www.reddit.com/r/incremental_gamedev/comments/1vj82w0/any_suggestions_on_how_to_tackle_offline_progress/
- reddit r/Unity3D "How to optimise a world simulator decision making system?" (검색 요약만 확인): https://reddit.com/r/Unity3D/comments/1h5nm6v/how_to_optimise_a_world_simulator_decision_making
