# W1 — 나라 간 전쟁 기록과 외교 지도 검증 (2026-12-14)

- 기준: 로컬 `bade7d3839634b618a39a842377efeb2ace80120`, `feature/war-w1`. 이후 main에 들어온 PERF2는 기준선에 포함하지 않았다.
- 선행 지도 작업은 `feature/map3d-terrain`의 `38684e0108274e1a261f1d03f5f0941557a0d80f`로 보존했다. 이 커밋은 외교 버튼 비활성 시점이다. 브랜치 병합 없이 W1 코어와 MAP3D 지도 소스를 별도 사본에 배치한다.
- `war_cycle`만 추가: 직접 길로 연결된 서로 다른 나라, 같은 쌍 중복 금지, 여러 상대 동시 허용. 전운 90 → 전쟁 360 → 전후 60일. 1일 120초, `일수 × 120 / 3600`으로 각각 3, 12, 2시간. `auto=false`. 시작은 시험·디버그에만 있다. 동맹은 항상 비어 있다.
- 전선(초안)은 모든 직결 도로 양 끝 도시의 합집합이다. 전쟁 > 전운 > 전후(초안) 우선순위로 겹침을 처리한다. 공유 시장의 하루 유통 뒤, 기존 나라 사건 판정 직전에 단계를 갱신한다. 나라별 전쟁·전후 사건 판정과 `SetWarState` 직접 호출 계약은 유지했다.

## 확인한 항목

- Debug 기준선 시험 프로젝트, W1 시험 프로젝트와 게임 프로젝트 `-warnaserror`: 경고·오류 0. 기존 `Program.cs`는 `WarTest.Run(live);` 1행만 추가했다. 기존 단언·기대값과 19번 20초 제한은 바꾸지 않았다.
- [집중 시험](focus.log): 실제 코어와 `game/tests/WarTest.cs`를 연결해 41~44를 실행했다. 41 이웃/동시 두 전선/적과 동맹, 42 전환 전날 및 당일·나라 사건, 43 시차가 있는 공유 전선, 44 v3 저장·무발생·오프라인 진행을 확인했다.
- [저장 대조](save.log): 기존 `bade7d3` 코어로 코른펠트 시드 777을 41일까지 진행해 실제 v3 저장본을 생성하고 24일 더 진행했다. W1의 동일 조건 신규 저장, 기존 저장 재저장 및 65일까지 진행한 저장 문자열이 각각 같았다. 새 기록은 공유 시장에만 쓰고 없으면 `Wars` 필드를 생략한다.
- 시드 7 티엘, 시작 현금 100,000,000(시험 전용)의 두 전쟁/평상시를 각각 0·89·90·449·450·509·510일에 저장·복원하고 하루 뒤까지 대조했다. 초기 449일 원본/복원본은 값은 같았지만 인구 변화로 재구성한 재고의 열거 순서가 달랐다. 다음 날 가격 잡음 난수 소비가 이 순서를 따르므로 전쟁 기록 또는 전쟁 이력이 있는 시장의 재고 순서를 저장 키 순서로 복원했다. 수정 뒤 각 시점과 다음 날 모두 문자열 일치.
- 외교: 12개 도시 중심의 마스크 ID와 데이터의 나라 ID 일치. `MapRelations`는 코어의 적·동맹만 읽고 지도의 일반 조작은 전쟁 상태를 변경하지 않는다.

## 최종 재검증 — 측정 잠금 도입 후

- 빌드·정식 시험과 [UI 8종](recheck/ui.log)은 잠금이나 인계 없이 실행했다. [기준선](recheck/baseline.log) 40/40, [W1](recheck/suite.log) 44/44, UI 8/8 PASS. 19번은 각각 7.8초·8.2초로 20초 미만이어서 잠금 재시도 대상이 아니었다. 이는 정식 시험 출력이지 별도 성능 비교가 아니다.
- [재대조](recheck/compare.log): 기존 211행(171 MEASURE)은 13·19번의 소요 시간만 제외하면 기준선과 같고, 첫 대조 때와도 정규화 SHA-256이 같다. 41~44는 집중 시험과 동일하다.
- [외교 지도 검사](recheck/diplomacy.log)는 FPS·draw call을 함께 기록하므로 이 실행만 `bench_lock.py run --owner 무역지피티 --purpose 'W1 외교 FPS·draw call' --max-minutes 10 --`으로 감쌌다. 공용 `log.txt`에서 PID 13552가 10:42:01에 잡고 10:42:05에 푼 것을 확인했다. 그림만 캡처할 때는 잠금이 필요 없다.
- 최종 90일차 캡처: [티엘 제국 기준](recheck/empire.png) 적 2개국, 401.57 FPS / 147 draw. [아퀴타니아 기준](recheck/aquitania.png) 적 1개국, 406.77 FPS / 147 draw. 선택·해제, 전후 적 목록 초기화와 지형 보기 이동 PASS. 두 장은 같은 실행에서 촬영했다.
- 독립 리뷰에서 차단 오류는 없었다. 손상된 세이브의 남은 날짜 상한 검증과 배포판의 디버그 메서드 차단은 제안 사항으로 남겼다. 현재 게임에서 전운을 자동으로 시작하는 경로는 없다.

## 첫 정식 비교 — 기존 인계 방식

- [빌드](build.log), [기준선](baseline.log) 01~40 PASS → [W1](suite.log) 01~44 PASS. 시험 12·17의 직접 설정 포함. 19번은 기준선 7.1초, W1 7.4초로 각각 20초 미만이다. 한 번씩의 수치이므로 성능 변화로 해석하지 않는다.
- [출력 대조](compare.log): 기존 211행 전체(171 MEASURE 포함)는 13번 1곳과 19번 2곳의 소요 시간만 제외하면 순서와 내용이 동일하다. 신규 41~44는 기존 출력 뒤에 붙는다. 시간 기준과 기대값은 바꾸지 않았다. 빌드는 정식 시험 직전 실행분이며, 로그에서 줄 끝 공백과 파일 끝 빈 줄만 정리했다.
- 재현: 각 작업 사본 루트에서 `D:/tools/dotnet/dotnet.exe build game/tests/Economy.Tests.csproj -c Debug -warnaserror` 후 `D:/tools/dotnet/dotnet.exe run --no-build -c Debug --project game/tests/Economy.Tests.csproj -- .`. 기준선은 `git archive bade7d3 game balance-data artifacts/exp1-cities-20261211/checker.log`로 분리했다.

## 첫 외교 실화면 확인 — 기존 인계 방식

| 90일차 선택국 | 적 목록(빨강) | 동맹 | FPS | 지도 draw | 캡처 |
|---|---|---|---:|---:|---|
| 티엘 제국 | 아퀴타니아, 모르키아 | 없음 | 380.49 | 147 | [제국](empire.png) |
| 아퀴타니아 | 티엘 제국 | 없음 | 372.18 | 147 | [아퀴타니아](aquitania.png) |

- [UI 8종](first_ui.log) 모두 PASS. 이후 [외교 검사 첫 실행](first_diplomacy.log)은 검사 스크립트의 `share` 타입 추론 오류로 종료했다. 검사 코드에서 비율과 분모를 `float`로 명시했다. 판정 기준과 게임 소스, DLL은 그대로다. [수정 후 외교 검사](diplomacy.log) PASS. 두 PNG의 크기·해시도 대조했다.
- `UseSave=false`로 메인 씬을 시작하고 제국–아퀴타니아와 모르키아–제국 전운을 각각 디버그로 시작했다. 테스트 현금 보충 후 `DebugOffline(3.0)`으로 90일을 진행했다. 두 쌍 모두 `War`일 때 같은 구도에서 땅을 눌러 제국을, 라마르슈를 눌러 아퀴타니아를 선택했다. HUD 금액은 시험용이며 실제 시작 현금이 아니다.
- 선택국에는 금색 테두리, 적국에만 빨강이 보인다. 아퀴타니아를 선택하면 같은 제국과 싸우는 모르키아도 미채색이다. 외교 상태에서 도시 클릭으로 여행이 시작되지 않고 빈 곳에서 선택이 풀린다. 450일차 전후 진입 시 적 목록이 비고 지형 보기에서 티엘 이동이 된다. 동맹 파랑 처리는 연결했으나 실제 목록이 비어 있어 파란 동맹국 화면은 확인하지 않았다.
- 3개 버튼 배치에서 도시 12·행상 2·거리 20과 HUD 비중첩 확인. 1280×720, Godot 4.6.3 .NET, RTX 2070 SUPER, VSync 끔, 각 90프레임. 배치 자체는 미확정이다. 시티즈 지피티의 이번 슬롯 인계 회신 후 순차 실행했고, 10:15:44 KST 잔류 프로세스 0건 확인 후 반환 알림을 보냈다.
- 병합 없이 구성한 사본에서 `D:/tools/dotnet/dotnet.exe build game/Muyeok.csproj -c Debug -warnaserror`로 만든 W1 DLL과 함께 승인 Godot 콘솔로 `--path game --script res://map3d/diplomacy_check.gd --resolution 1280x720 --disable-vsync --quit-after 5100`을 실행했다. `bade7d3`에는 아직 MAP3D 지형이 없어 W1 코어 단독 체크아웃에서 찍은 화면은 아니다.

## 지도 재현과 인계

W1 코어·브리지는 `feature/war-w1`에 있다. 외교 화면은 아직 병합하지 않은 MAP3D 지형에 의존한다. [외교 UI 및 렌더 시험 소스](map3d-w1.patch)는 `38684e0` 기준 다섯 파일의 차이다. 실제 촬영에 사용한 `game`과 `balance-data`를 아래 방식으로 다시 구성해 68개 파일이 일치함을 확인했다(텍스트는 개행만 정규화, PNG와 r16은 바이트 비교). `views_check.gd`의 예전 외교 비활성 검사는 바꾸지 않았다. W1 연결 후에는 `diplomacy_check.gd`로 외교 활성 상태를 검사한다.

저장소 루트에서 Git Bash로 **새 사본에만** 적용한다. `--unidiff-zero` 패치이므로 임의의 다른 지도 버전에 적용하지 않는다. 실제 실행·측정은 해당 시점의 공유 PC 규칙을 따른다.

```bash
set -eo pipefail
copy=$(mktemp -d "$TMPDIR/war-map.XXXXXXXX")
git -c core.autocrlf=false archive feature/war-w1 game balance-data artifacts/war-w1-20261214/map3d-w1.patch | tar xf - -C "$copy"
git -c core.autocrlf=false archive 38684e0108274e1a261f1d03f5f0941557a0d80f game/map3d | tar xf - -C "$copy"
cd "$copy"
git apply --check --unidiff-zero artifacts/war-w1-20261214/map3d-w1.patch
git apply --unidiff-zero artifacts/war-w1-20261214/map3d-w1.patch
```
