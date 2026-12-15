# 도시 간 최저 직선거리 150km · 지도와 경제 기준선

`feature/city-spacing-150` · 기준 `733b52cc0f78c052befb7b523801cf192e33716b`. 2026-12-15 사용자 결정 1안으로 [시험 충돌](initial-conflict.md)을 해소했다. 28도시 중 22곳을 움직여 150km 미달 **21 → 0쌍**. 가장 가까운 슈네펠트–노르트발트는 150.066912km다. 국경, 67개 접경, 모든 시작 등급, 도시·생산 데이터와 길 승급 문턱은 그대로다.

**저장 분리:** 신지도에서는 처음에 새 게임으로 시작하고 이후 신지도 저장에서 이어진다. 옛 v4 파일은 그대로 둔다. 구지도 여정의 진행률은 변환하지 않는다. [저장 보호 시험](save-guard.log)은 격리한 합성 저장으로만 진행했다.

## 전후 경제

시드 2026·2529·7·42·12345, 360일/720일 누적, 각 열은 평균이다. 합격선이 아니라 후속 작업의 비교 기준이다. [노선별·난이도별 평균과 최저, 파산과 순위](health/HEALTH.md) · [원자료 해시](health/manifest.json) · [측정 로그](health-run.log). 동일한 Debug 코어에 두 지도 입력을 각각 적용했다. `bench_lock.py run` 목적 `1단계 28곳 5시드 재배치 전후 경제`, 공용 이력 203~204행에서 획득·해제 확인. 지도별 자동 140행, 라이벌 80행, 장부 40개다.

|지표|360일 전 → 후|720일 전 → 후|
|---|---:|---:|
|자동 7노선 현금 일당|50.83 → 45.56|55.86 → 54.01|
|자동 7노선 식량 부족일|16.34 → 22.17|33.17 → 41.97|
|수익 우선 7노선 일당|59.40 → 53.49|69.23 → 64.46|
|수익 우선 7노선 식량 부족일|16.40 → 21.94|32.57 → 43.46|
|자동 티엘–타마스트 일당|−14.12 → −8.34|−9.28 → −10.25|
|자동 티엘–타마스트 식량 부족일|46.00 → 66.60|132.40 → 169.60|
|제국 24도시 충족률|67.91% → 67.91%|65.14% → 65.10%|
|제국 24도시 인구|111,642 → 111,642|111,325.60 → 111,324.20|

- 티엘→미텔펠트→코른펠트→타마스트, 750.0000 → 771.3205km. 시작 일행이 기본 25km/일로 편도 실주행한 결과 **30.000000 → 30.852821일**이다. 사건·마물·라이벌·직접 몰기·식량 소비를 제외한 이동 시간이다. 위 자동 교역은 별도로 전력 20, 72칸, 현금 10,000, 사건·마물 켬, 라이벌 없음이다.
- 서부 전선은 양국 7곳(제국 4), 남부 전선은 양국 2곳(제국 1)으로 변화 없다. 각국 전운을 따로 시작해 직결 길에서 구한 명단과 비교했다.
- 720일 평균 자산 순서(live, 작은 쪽부터)는 쉬움 < 보통 < 최고 < 어려움 → 쉬움 < 보통 < 어려움 < 최고. 시험 20 조건은 쉬움 < 최고 < 보통 < 어려움 → 쉬움 < 보통 < 어려움 < 최고. **평균의 순서와 각 시드의 순서는 다르다.** 신지도에서 두 조건 모두 720일에 엄격한 순서를 지킨 시드는 각각 2/5개뿐이다. 쉬움은 두 지도·두 조건 모두 720일에 5/5 파산했다. 신지도에서는 보통(live)과 어려움(시험 20)도 각 1/5 파산했다. 원인 분석·판단 변경은 3단계다.

## 정치 지도

|시점|전체|티엘 주변|
|---|---|---|
|[전](before.log)|[전체 28곳](before/political_overview.png)|[근접 24곳](before/political_tiel.png)|
|[후](after.log)|[전체 28곳](after/political_overview.png)|[근접 23곳](after/political_tiel.png)|

Godot 4.6.3 .NET, 1280×720, 시안 1, 0일 정지. 두 버전 모두 씬 진입 전 `UseSave=false`. 도시 이름과 두 카메라의 변환을 로그로 대조했다. 근접 화면에서 코른펠트가 남쪽으로 옮겨 하단 HUD 밖에 위치한다. 자동 맞춤 및 고정 전체 화면에서는 28개 도시·행상 2개를 모두 표시한다. 재배치 직후 북쪽 도시 버튼에 밀려 하르트만 이름표가 [사라지던 문제](fit-red.log)는 기존 자리가 전부 찰 때만 좌우 바깥쪽 후보를 추가해 해결했다. 검사 기준은 바꾸지 않았다.

## 회귀와 호환 한계

- [Economy 01~44](formal.log)는 12도시 사본, [Road 51개](road.log)는 `733b52c`와 같은 `game/tests/fixtures/road-28.json`에 고정했다. 이전과 비교해 Economy는 13·19의 시간 필드를 제외한 출력이 같고 Road는 전체 출력이 같다. 이전 단언·기대값과 R1 원본은 그대로다.
- [재배치 전 거리 실패](spacing-red.log) → [새 거리·관할·도로·지형 검사](map.log). [도시별 이동·전후 최근접 5쌍·도로 거리 표](GEOGRAPHY.md)에 전수 결과와 계산법을 실었다.
- [새 지도 스크립트](spacing.log): 756개 방향의 최속 경로를 독립 계산과 대조, 비접경 직통 622건 거부, 134개 방향별 이동 도중 v4 복원·도착·오프라인 재생과 다구간 왕복 확인. [기존 입력 대조](spacing-origin.log)도 통과했다.
- 추가 진단: `733b52c` 입력의 저장 5종을 시험 중 생성했다. 구지도에서는 모두 복원, 신지도 코어에 직접 넣으면 정지본만 동일하게 복원됐다. 67구간 중 64개 거리가 달라져 플레이어 다구간·라이벌만 이동·흙길·미건설 이동본은 헤더가 v4여도 `SimulationSave.cs:111`의 구간 검사에서 거부됐다. 이 검사는 유지했다.

### 저장 원본 보호 (무역클로드 결정 A)

- 이전 빌드에서는 불러오기가 실패해 새 게임으로 넘어가면 다음 저장이 원본을 덮을 수 있었다. 신지도 빌드는 `user://muyeok_save_v4_spacing150.json`에만 저장한다. 이전 `user://muyeok_save_v4.json`은 자동으로 읽지도, 쓰지도 않는다. v3의 `user://muyeok_save.json`은 그대로다. 저장 형식은 변경하지 않았다.
- 활성 파일이 없을 때만 일반 첫 실행으로 처리한다. 버전 불일치·깨진 JSON·필드 누락·복원 실패 시 해당 파일을 `.bak`으로 옮기고 새 게임 기록에 한 줄을 남긴다. 백업이 이미 있으면 새 이름을 쓴다. 파일 이동마저 실패하면 그 실행에서는 게임 저장을 막는다. 이 보호는 지도 판과 무관하다.
- [격리 Godot 검증 10건](save-guard.log): 이전 v4 이동 4종을 새 경로에 복사해 실제 거부·기록 한 줄·백업 일치를 확인했다. 자동 저장·새 게임·종료 후 다시 열어 이전 파일과 기존 백업이 그대로이고 새 진행은 복구됨을 확인했다. 신지도 이동 중 자동 저장·복원, 잘못된 버전·깨진 JSON·시각 누락, v3에서의 백업·복원, 백업 불가 시 원본 보호도 통과했다. 로그의 실패 문구는 의도한 거부다. **실제 사용자 파일에는 접근하지 않았다.**

## 성능 체크

정식 19번은 기존 `<20초` 단언 그대로 통과했다. 사용자 결정으로 별도 시간 비교·FPS 측정은 취소했다. 성능 최적화는 하지 않았다.

## 재현

[건강검진 실행법](../../tools/health/README.md). 저장소 루트의 Git Bash에서 아래를 실행한다. 실게임이 아니라 QA 스크립트만 사용한다. 전후 캡처는 각각 `733b52c`와 이 브랜치의 격리 사본에서 같은 `spacing_map.gd`로 실행하며, 전 사본에는 이 드라이버만 추가한다. 출력 폴더 이름은 겹치지 않게 지정한다.

```bash
D=D:/tools/dotnet/dotnet.exe
G=D:/tools/godot-dotnet/Godot_v4.6.3-stable_mono_win64/Godot_v4.6.3-stable_mono_win64_console.exe
export DOTNET_ROOT=D:/tools/dotnet
python -B -X utf8 tools/map/verify_spacing.py
"$D" run -c Debug --project game/tests/Economy.Tests.csproj -- .
"$D" run -c Debug --project tools/road/checks/Road.Tests.csproj -- .
"$D" run -c Debug --project tools/spacing/checks/Spacing.Tests.csproj -- .
"$D" build game/Muyeok.csproj -c Debug
"$G" --headless --path game --script res://tests/road_bends.gd
"$G" --headless --path game --script res://tests/road_sweep.gd
"$G" --path game --script res://tests/spacing_map.gd --resolution 1280x720 --max-fps 60 --quit-after 600 -- --out=fresh
```

저장 보호 시험은 아래처럼 **새 격리 사본에서만** 실행한다. `HEAD`는 이 단계 결과가 담긴 커밋이다. 테스트용 partial 클래스는 격리 사본에서만 빌드하며, 모든 저장과 설정 경로는 그 사본의 `.godot/save-guard-<고유값>/` 아래로 지정한다.

```bash
set -eo pipefail
QA=$(mktemp -d D:/project/muyeok-guard-XXXXXXXX)
git -c core.autocrlf=false archive HEAD game balance-data tools/spacing/guard | tar -xf - -C "$QA"
cd "$QA"
cp tools/spacing/guard/{SaveGuard.cs,save_guard.gd} game/
"$D" build game/Muyeok.csproj -c Debug -warnaserror
"$G" --headless --path game --script res://save_guard.gd --quit-after 200
```
