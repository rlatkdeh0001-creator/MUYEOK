# EXP2 길 등급 · 기능 검증

**중단점 `a170ccf9e5365c94147dd6863969c52484fa4458`** — 길·등급·세이브 v4·최단거리 실적 [재검증](tiers-recheck.log), 12도시 회귀 01~44 통과. 자정 이월: 신규 품목 20종·도시별 생산 배치와 단일/복수 원료 가공, 말 재고·위험도 초안, 360·720일 경제·19번·FPS 측정, 지도 3장 캡처와 결과 보고.

근거: 지시서 `docs/production/instructions/EXP2_EMPIRE_24_20261214.md` 1절 및 `809cbf0`의 2026-12-14 길 등급 결정. 이 기록은 길·저장 부분에 한정한다. 품목·도시별 생산·말 재고·위험도 초안과 경제·성능 측정, 렌더 캡처는 이 검증에 포함하지 않았다. 신규 도시의 생산 목록은 이 단계에서 비어 있다.

- `balance-data/p0_economy.json`의 `travel.links`에 양방향 한 쌍당 `{a,b,tier}` 한 행을 둔다. 같은 나라에서 가장 가까운 도시로 나눈 면의 가로·세로 공유 변과 대조했다. 전체 도시 28곳(티엘 제국 24곳), 접경 67쌍 = 흙길 `dirt` 36쌍 + 길 없음 `none` 31쌍. `routes_km`은 실제 도로 거리만 담아 여관·유통 통계에 길 없는 통행을 도로로 더하지 않는다.
- 흙길은 `routes_km` 거리, 속도 ×`travel.dirt.speed_mult`(1.0). 길 없음은 중심 간 직선 거리 ×`travel.offroad.distance_mult`(1.2 초안), 속도 ×`travel.offroad.speed_mult`(0.5 초안). 다른 효과가 없을 때 하루 25km와 12.5km다. `RouteChecks`의 직선 50.5km 예에서 길 없음은 60.6km로 4.848일, 100km 흙길 우회는 4일이다. 시장의 직접 이동과 자동 경로 선택을 구분한다. 지형과 날씨는 등급 속도에 곱한다. 상위 세 등급은 식별자만 있고 승급·게이지·재료 계산은 없다.
- `map.roads`와 `map.offroad_bends`는 그리기 전용이다. 흙길 실선과 길 없음 점선의 중심선에 다른 도시 관할이 끼지 않는지 검사했다. 마르크트도르프–타마스트는 타마스트의 떨어진 작은 영역과 면을 공유한다. 이 점선은 도시 관할이 배정되지 않은 사막도 지난다. 지도 모양과 무관하게 계산식은 위와 같다.
- `user://muyeok_save_v4.json`으로 기존 `user://muyeok_save.json`과 분리했다. 최상위 `RoadTiers`에 전체 목록을 한 번, 플레이어·라이벌의 이동 중 `Legs`에 각 구간 `Tier`를 저장한다. 현재는 승급이 없으므로 로드할 때 등급표·구간을 대조한다. 누락·중복·불일치는 거부한다. 기존 v3은 12도시에서만 사용한다. 사용자 세이브를 시험 입력으로 쓰지 않았다.

## 검증 근거

코드·데이터 tree `cb1737a45553c3a735b8e0dd364f97b4780636d9`를 격리한 시험 결과는 `tier-tests.log`에 있다. 회귀는 `e8cf5d9` 사본(SHA-256 `40ec8462e2ecf93af49e2caf33a40c95c0f6e9d6433141ff813ad9b4a7f83ba9`)을 사용해 입력 경로만 바꾸고 01~44 단언을 유지했다. 새 지도에서는 양방향 134건의 직접 이동·진행 중 저장·복원·오프라인 연속성을 검사했다. Godot 검사는 `UseSave=false`로 메인 씬의 데이터와 점선 메시를 검사한 헤드리스 시험으로, 화면 가독성에 대한 판정은 아니다.

```bash
export DOTNET_ROOT=D:/tools/dotnet
DOTNET="$DOTNET_ROOT/dotnet.exe"
GODOT=D:/tools/godot-dotnet/Godot_v4.6.3-stable_mono_win64/Godot_v4.6.3-stable_mono_win64_console.exe
"$DOTNET" build game/Muyeok.csproj -warnaserror -c Debug
"$DOTNET" run -c Debug --project game/tests/Economy.Tests.csproj -- .
"$DOTNET" run -c Debug --project tools/exp2/checks/Empire.Tests.csproj -- .
python -B -X utf8 tools/map/verify_empire.py
"$GODOT" --headless --path game --script res://tests/exp2_tiers.gd --resolution 1280x720 --quit-after 100
```

`tools/map/build_terrain.py --out <별도 폴더>`로 재생성한 biomes.png·borders.png·heights.r16·layout.json·props.json은 모두 검사 대상과 바이트 단위로 일치했다.
