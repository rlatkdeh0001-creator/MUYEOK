# 지도 추가 지시 3 · W1 통합과 초기 동맹

## 0. 통합 직후 (동맹 설정 전)

- `38684e0` + `925cbbd`, 시험한 Git 트리 `ed33b642d73642fa55436f9a003eb324353c8e73`. W1의 `map3d-w1.patch`와 실제 지도·시장 UI `git diff --full-index -U0`가 바이트 단위로 같다. SHA-256 `6b8631f6cf05ac531c84c4e388d00e59c538e20717b43efc59fe8d028d8ccaaf`.
- `merge/`에 [빌드](merge/build.log), [01~44 전부 통과](merge/suite.log), [UI 8개 전부 통과](merge/ui.log), [별도 외교 검증 통과](merge/diplomacy_check.log). 이때는 동맹이 없다.

## 1. 정치 지도 · 초기 동맹 (축척 전)

- 시험한 코드·데이터 트리 `7d3b62d4b62107b481a9f7d05c98f24b3aeef030`. 정치 덮개 초안 0.82→0.95, 제국 따뜻한 흰색 `#f2efe6`과 짙은 금갈색 국경, 아퀴타니아 `#7a4fb0`, 스카 왕국 `#7ec8f0`. 흰 땅에서 검은 이름표 바탕과 경계가 보인다. 나머지 나라의 기존 잉크 산식과 지형·외교의 색 규칙은 유지했다.
- [재생성 검증](politics/terrain3.log): 서부 각 도시에서 라마르슈–몽로셰 직선거리 이내(기존 경계 굴곡 적용, 초안)인 마물 권역 표본 24,683개만 편입했다. 그중 마물 지형 23,017개, 무주지로 남은 마물 지형 210,741개. 지형·높이·소품·관할 ID는 바이트 일치. 도시·교역로 소유 관계는 바꾸지 않았다.
- [동맹](politics/start-allies.log): `war_cycle.initial_alliances`에서 `tiel_empire`와 `north_duchy` 양방향 조회. 도시 없는 공국의 땅을 직접 선택하고 510일까지 자동 참전이 없음을 확인했다. 전쟁 개시는 캡처의 디버그 절차뿐이다.
- [빌드](politics/build.log), [기존 UI 8개](politics/ui.log), [지도 전용 검사](politics/politics_check.log) 통과. `UseSave=false`, 1280×720. 시작 화면 도시 12, 행상 2, 거리 20 표시. 90일째 실제 두 전쟁 상태에서 제국을 선택하면 아퀴타니아·모르키아가 빨강, 북부 공국이 파랑이다.
- **기존 기대값 충돌**: [정식 연속 실행](politics/suite.log)은 01~40 통과 후 41 `WarTest.cs:24–25`의 제국 동맹 없음에서 중단. [개별 진단](politics/focus1.log) 41 같은 실패, 42~44 별도 통과. [옛 W1 외교 검사](politics/diplomacy_check.log)도 `diplomacy_check.gd:40–41`의 빈 동맹 조건으로 실패. 새 설정상 동맹 `[north_duchy]`가 맞다. 이 두 실패는 거리 변경 전부터 발생한다. 기존 시험·기대값은 수정하지 않았다.

| 정치 전체 | 티엘 확대 |
|---|---|
| ![정치 전체](politics/political_world.png) | ![티엘 확대](politics/political_tiel.png) |
| ![외교 제국 선택](politics/diplomacy_empire.png) | ![아퀴타니아 마물 지대](politics/aquitania_wild.png) |

재현: 단계별 사본에서 `dotnet build game/Muyeok.csproj -warnaserror`, `dotnet run --project game/tests/Economy.Tests.csproj -- .`, `dotnet run --project tools/map/AlliesCheck.csproj -- balance-data/p0_economy.json`, Godot .NET `--path game --script res://map3d/politics_check.gd --resolution 1280x720 --max-fps 60`. `python -B tools/map/verify_politics.py <통합 직후 사본>/game/map3d/terrain`. 옛 외교 검사는 수치 출력이 있어 공용 잠금 안에서 실행했다. 일반 시험의 자체 시간은 성능 비교에 쓰지 않는다. 로그의 격리 경로는 `SCRATCH`로 축약했다.
