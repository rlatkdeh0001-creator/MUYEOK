# 지도 축척 경제 계측기

검증용 .NET 10 콘솔이다. 입력은 **해당 단계**의 `game/core` C# 소스와 `balance-data/p0_economy.json`이다. 제품·밸런스·회귀 시험에 파일을 추가하거나 고치지 않는다. Godot과 사용자 저장 파일을 열지 않는다. 이동·경제 계산은 연결한 제품 코어가 한다. 이 계측기의 검산 통과는 기존 회귀 시험 통과를 뜻하지 않는다.

## 재현 (Git Bash, Windows)

`ScaleEconomy.csproj`, `ScaleEconomy.cs`, `verify.py`를 빌드 전용 **빈 격리 폴더**에 복사한다. 이 폴더에서 실행한다. 아래 `BEFORE`와 `AFTER`는 각각 `game/core`와 `balance-data`가 들어 있는 별개 입력 사본의 절대경로(`C:/...` 형식)다. `RUN`은 결과를 쓸 **새** 격리 경로다. 기존 출력은 덮어쓰지 않는다. 결과 폴더 외부 경로로 같은 `obj`, `bin`을 공유하지 않는다.

```bash
set -eu
: "${BEFORE:?}" "${AFTER:?}" "${RUN:?}"
DOTNET=D:/tools/dotnet/dotnet.exe
mkdir -p "$RUN/tmp"
export TEMP="$RUN/tmp" TMP="$RUN/tmp" TMPDIR="$RUN/tmp" DOTNET_CLI_HOME="$RUN/tmp"
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false NUGET_PACKAGES="$RUN/tmp/packages" NUGET_SCRATCH="$RUN/tmp/nuget"
export NUGET_HTTP_CACHE_PATH="$RUN/tmp/http" PYTHONDONTWRITEBYTECODE=1
measure() {
  tag=$1; input=$2
  "$DOTNET" build ScaleEconomy.csproj -c Release --disable-build-servers \
    -p:CoreDir="$input/game/core" -p:BaseIntermediateOutputPath="$RUN/$tag/obj/" \
    -p:BaseOutputPath="$RUN/$tag/bin/"
  dll="$RUN/$tag/bin/Release/net10.0/ScaleEconomy.dll"
  if [ "$tag" = before ]; then
    "$DOTNET" "$dll" "$input/balance-data/p0_economy.json" "$RUN/smoke.json" --smoke
    python -B verify.py "$RUN/smoke.json"
  fi
  "$DOTNET" "$dll" "$input/balance-data/p0_economy.json" "$RUN/$tag.json" --audit
}
measure before "$BEFORE"
measure after "$AFTER"
python -B verify.py "$RUN/before.json" "$RUN/after.json" "$RUN/ECONOMY.md"
```

같은 코어를 실제로 쓰는 두 단계라면 한 번 빌드하고 DLL을 각 입력에 실행해도 된다. 명령의 마지막 `--audit`을 생략하면 단일 `CatchUp` 재생 대조만 빠진다(파산 시는 대조 유지). `--smoke`는 기준 경로와 K-T-S 자동·사건 2529의 90일 단일 사례다. `verify.py BEFORE.json`은 전 단계만 검산한다. 전후 두 JSON을 함께 주면 도로와 노선·시드·난이도 키 및 거리 ×3.75의 정수 반올림(.5 올림)까지 확인한다. 세 번째 인자로 새 파일명을 주면 한국어 표를 쓴다. JSON의 `dataSha256`은 원본 입력 바이트의 SHA-256이다. 코어 커밋이나 동일성은 별도 기록한다.

## 시나리오와 필드

- `roads`: 모든 직결 도로의 거리와 기본 편도 일수(`km / 25`). `focus`: `FindRoute`가 티엘→코른펠트→타마스트를 택하는지, 게임 기본 일행(말 5)으로 사전 곡물을 사서 도착 0.01일 전에는 이동 중이며 정시에 도착하는지 검사한다. 국가 사건·마물·라이벌을 끄고 직접 몰기 보너스는 없다. `shelfLoss`는 **정수 시각에 새 짐을 실었다고 가정한 운송 기준**이다. 일 경계를 넘은 횟수 `floor(days)`를 품목별 기한으로 나눈 값(최대 1). 실제 그 출발지가 그 상품을 생산하거나 실었다는 뜻이 아니다. 코어는 만료된 물건을 판매·식용에서 제외하며 연속적인 가치 할인 곡선은 미정이다.
- `auto`: `AutoRouteFixMeasure`와 `AutoRouteTest.Party`의 7개 왕복·순환 노선 × `auto`/`profit` × `calm` 2529 + `events` 2529·7·99. 추가로 직결 도로 20개를 첫 도시에서 출발하는 `auto` 왕복(`from>to`, `events` 2529)으로 전수 측정한다. 각 조건은 새 월드로 시작한다. 초기 현금 10,000, 말 18, 전투력 20, 마차 없음, 72칸, 적재 0, 기본 원칙·우선순위, 라이벌·라이벌 접촉 없음. `calm`은 나라 사건과 마물만 끈다. 시세 잡음·도시 성장 유지. 전후 같은 시드라도 선택과 조우가 달라지면 이후 난수 소비는 달라질 수 있다.
- `horizon`은 요청한 360·720일, `days`는 실제 누적 일수다. 360일 스냅샷 이후 같은 월드로 720일까지 계속한다. 파산 시 코어가 멈추므로 `bankrupt`, `negativeDays`, 실제 날짜를 보존한다. 미달한 기간을 채우거나 720일치로 환산하지 않는다. `legs`는 정차지 간 방향별 경유지·기본 일수·완료 횟수와 합계·평균 실측 일수다. `meanLapDays`는 출발지에 다시 도착한 완주만, `openLegDays`·`openLapDays`는 진행 중 구간과 회차의 경과 일수다. `cashPerDay = (cash − startCash) / days`는 매입 직후 미판매 짐을 현금화하지 않은 현금 기준이다. `cargoCost`와 완주한 회차 장부 순액 `completeLapNet`을 별도 제공한다.
- `foodDue`는 월 37개 기준 누적 정수 지급량, `fromCargo`는 매입 + 획득 − 판매 − 조우 손실 − 기말 짐, `foodEaten = fromCargo + forcedGrain + innMeals`다. `foodDue = foodEaten + hungerDebt`와 `missedUnits = forcedGrain + innMeals + hungerDebt`를 대조한다. `hungryDays`는 `hungry`가 한 번 이상 발생한 날짜 수(같은 날짜 2개 부족도 하루), `endHungryDays`는 정수 시각 처리 직후 여전히 굶은 날짜 수, `hungryElapsedDays`는 실제 허기 상태 경과 일수(소수)다. `encounters`는 마물이 실제로 붙은 횟수, `avoided`는 마물이 먼저 물러난 횟수다.
- `actualShelfLoss`는 **실제 적재품**의 품목별 매입량, 기한 감소량 `lostUnitDays`(개·일), 신규 만료 누적 `expired`와 매입원가 `expiredCost`, 기말 잔존 만료분 `held`다. 만료된 물건을 매일 중복으로 세지 않는다. 만료 뒤 조우로 잃으면 누적 만료에만 남는다. 일 경계와 도착이 겹치면 코어가 일 처리를 먼저 한다. 그래서 그 경계 **직전**에 남은 기한이 하루이던 적재 단위로 만료를 집계한다. 제품에는 소수 경과 시각과 개별 짐 기한 스트림이 없어 계측 프로젝트에서만 읽기 전용 `partial Simulation`으로 관찰한다. `--audit`은 모든 자동 노선·시점의 계측 후 `Save()` 문자열을 같은 초기 조건에서 단일 `CatchUp(horizon)`으로 진행한 결과와 정확히 비교한다. 저장 파일은 쓰지 않는다.
- `rivals`: 시드 2026, 난이도별 라이벌 한 곳, 유저는 코른펠트에서 현금 1,000,000으로 대기하고 라이벌 시작 자금은 500을 유지한다. `test20`은 기존 20번처럼 시세 잡음·나라 사건·도시 성장을 끄고, `live`는 기본값을 쓴다. 두 조건 모두 마물 조우는 켠다. `AdvanceDay()`로 진행한다. `worth`는 `RivalCompany.Worth`(현금 + 말·마차 + 기말 상품 원가), `rank`는 조건·시점별 내림차순 공동 순위, `bookError`는 장부 대조 오차다. 순위가 달라져도 관측값으로 기록할 뿐 기존 20번의 단언은 바꾸지 않는다.
- `cities`는 자동 노선과 라이벌 **모든** 관측의 12개 도시다. `fulfillment`는 코어의 평활 충족률, `fulfillmentNow`는 순간값(각각 0~1), `startPopulation`, `population`, `growth`는 시작·실제 기말 인구·누적 증감이다. `grows`·`shrinks`는 인구가 실제로 바뀐 횟수다. 사건을 끄면 코어의 `Market.Day`가 멈추므로 기간 기준은 `Simulation.Day`다. 표의 도시는 기본·보통 라이벌 월드만 싣는다.

## 기준 검산과 범위

`verify.py`는 W1 `recheck/suite.log`의 90일 자동 계측 및 20번 720일 자산 표시값을 축척 전 기준으로 확인한다. 추가 직결 왕복의 축척 전 파산일은 단일 `CatchUp(720)`으로 직접 재생한 결과를 대조한다. 기존 7개 자동 노선과 중복되는 직결 왕복은 별개 실험이며 합산하지 않는다. 단일 시드 표는 전후 경향을 보이는 사례이며 전체 시드의 평균이나 기대값이 아니다. 시간·FPS·19번 측정, 시험 수정, 입력 생성은 이 도구의 범위 밖이다.