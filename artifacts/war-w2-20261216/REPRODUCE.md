# W2 방치 측정 재현

- `game/core/`와 `tools/war/measure/`를 같은 트리에서 꺼내 각각의 소스와 맞춘다. 게임 프로젝트나 `tools/war/guard/`는 사용하지 않는다. `balance-data`는 실험마다 입력 사본을 쓰고, 원본을 수정하지 않는다.
- 시드 2026, 2529, 7, 42, 12345. 각 시드에서 28도시 기본 세계를 새로 만든다. 정지한 코른펠트 관찰자에게만 라이벌 생성 **후** 현금 100만원을 주고, 교역·여정·개입 없이 매일 `AdvanceDay()`를 호출한다. 하르트만 상단은 보통, 아이젠부르크 출발, 500원과 일반 말 5마리 그대로다. 한 해 360일, D0부터 D10800까지 매일 기록하고 같은 궤적에서 D720·3600·10800의 누적치를 읽는다. 별개의 짧은 판을 더하지 않는다.
- 유입은 외지 식료품 중 실제로 마을 게이지가 받은 수량이다. 국내 다른 도시도 외지다. 현지 재판매·공방 투입·NPC 유통은 제외한다. 표의 판매는 전운·전쟁·전후 수량도 포함한다. 순적립은 그중 나라 게이지가 받은 양으로, 전쟁 종료 시 소비한 양을 빼기 전의 누적치다. 나라별 일평균은 누계 ÷ 경과일이다.
- 소문 날짜는 결제한 날이 아니라 판매 직후 및 매일 말에 **들을 수 있게 된** 날이다. 같은 날 두 관찰 사이에 숨었다가 다시 나타나면 별도의 재시작으로 세지 않는다. 전운·전쟁 진입은 각 첫날 한 번씩 기록한다. 개통 전의 미건설 국경은 이웃으로 세지 않는다. 표의 ‘인접 시작일’은 두 나라가 처음 이웃으로 관측된 날짜다. 0은 초기부터 연결된 쌍이다. D29 도중 개통하면 D30에 처음 관측된다. 미건설 국경별 편도 통행 누계와 실제 개통 사건을 대조한다. 당일 시장 판정과 같은 정각에 도착하면 그 판정 뒤에 개통되므로 다음 판정부터 사용한다.
- 판정 검산은 매일 기록한 정수 인구에서 시작한다. 식료품 분류가 열린 도시의 인구를 `p`, 개방 인구를 `h`, 십 배당 수요를 `d`라 하면, `Σ d × (1 + log10(p/h)) = d × log10(∏(10p/h))`다. 예를 들어 125, 1,250, 640명인 세 도시에서 `h=d=100`이면 곱은 100,000, 하루 수요는 500이다. 검산기는 유리수로 곱을 만들고 두 로그의 정수배를 상·하한으로 비교한다. 구간이 겹치면 공통 인자를 약분해 비교 가능한 정수 거듭제곱으로 동률까지 확인하거나 정밀도를 높인다. 진단용 근삿값과 표의 소수점 반올림은 전운·소문 판정에 쓰지 않는다.
- 파산일은 거래 이후의 잔액만으로 추산하지 않는다. 매일 거래 전 부과된 이자 기록으로 적자 누계와 회복 일수를 다시 계산한다. 30일 연속 회복 시 적자 누계 초기화, 누적 360일 적자 시 파산을 실제 상단 상태 및 이후 정지된 날짜와 대조한다.
- 주기는 **같은 시드·같은 쌍**에서 전운 시작일부터 다음 전운 시작일까지의 실제 차이다. 양쪽에 전운 90일을 똑같이 더하면 전쟁 시작 간격도 같다. 첫 대기, 관측 종료 시점의 미완료 구간, 다른 쌍 사이의 차이는 주기가 아니다. 간격이 없으면 평균을 구하지 않는다.

## 기존 표 대조 (새 측정 없음)

저장소 루트의 Git Bash에서 실행한다. 원본 DLL을 가지고 있다면 `--dll <원본 DLL 경로>`도 지정한다. 아래 명령은 입력과 원자료의 SHA, 일별 사건·유입·재무·도로·소문, 표 전체를 검사한다.

```bash
set -eo pipefail
for name in initial-on-90 on-0.0001 initial-off-90; do
  p="artifacts/war-w2-20261216/measure/$name"
  python -B -O -X utf8 tools/war/measure/check.py "$p" "$p/input.json" --verify
done
```

`initial-off-90/input.json`은 검증 트리의 `balance-data/p0_economy.json` 원본(LF) 그대로다. `initial-on-90`은 `war_cycle.auto`만 켰다. `on-0.0001`은 거기서 T만 낮췄다. `qa/raw-comparison.log`는 세 gzip을 같은 행 순서로 읽어 JSON 소수는 `Decimal`로 파싱하고, 각 행의 `states` 및 `sales` 안에서만 `food`, `threshold`, `rumor`, `credited`를 제외해 비교한 기록이다. 스냅샷은 필드를 빼지 않고 전부 대조한다. 실측 입력마다 5시드 × (D0 + 10,800일)이며 시점별 평균은 파산한 시드를 포함한다. `qa/lock-summary.log` 열은 공용 이력의 행 번호, 시각, 동작, 모드, PID, 소유자, 목적이다.

## 새 측정 실행

```bash
unset MUYEOK_BOOKS_DIR
D=D:/tools/dotnet/dotnet.exe
P=$(python -c 'import sys;print(sys.executable.replace(chr(92),"/"))' | tr -d '\r')
m=tools/war/measure
"$D" build "$m/Measure.csproj" -c Release -warnaserror
dll="$m/bin/Release/net10.0/Measure.dll"
"$P" -B -X utf8 "$m/test_check.py" -v
"$P" -B -O -X utf8 "$m/test_check.py" -q
# INPUT: 해당 실험의 원본 JSON. OUT: 기존 경로가 아닌 새 결과 폴더. NAME: 실험 구분자.
"$P" -B -X utf8 D:/tools/bench_lock/bench_lock.py run --owner 무역지피티 --purpose "MUYEOK W2 28도시 5시드 2·10·30년 $NAME" --max-minutes 60 -- "$D" "$dll" --under-lock "$INPUT" "$OUT"
"$P" -B -X utf8 "$m/check.py" "$OUT" "$INPUT" --dll "$dll"
"$P" -B -O -X utf8 "$m/check.py" "$OUT" "$INPUT" --dll "$dll" --verify
```

`--under-lock`은 잠금을 잡지 않는다. 실제 측정 명령을 반드시 `bench_lock.py run`의 전경 자식으로 실행한다. 검산만 할 때는 잠금을 잡지 않는다. 새 빌드 경로에 따라 DLL 해시는 바뀔 수 있다. 원본 측정 DLL이 없으면 기존 표는 `--verify`만으로 대조할 수 있다. 그 경우 실행 파일 자체의 재대조는 제외된다.
