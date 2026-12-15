# 공방 공급: 기능·회귀 시험

기준은 2단계 `38348ec07aac6e9c270486b6e38a5bbdd5c1397c`, 후보는 트리 `33d1318a5a2106d785e619c7d6f68b4d27fb4307`(코어 `24854140a23eedfc46a2be030f28f1c77f2824db`). [소스 대조](qa/identity1.log): 양쪽 Git LF 아카이브의 코어·정식 시험·밸런스·건강검진 의존 파일을 각각 원본 blob과 대조했다. 라이벌 3단계 변경은 포함하지 않았다.

|대상|판정과 원자료|
|---|---|
|단계별 실패 재현|[기존 유입](qa/quarter-red.log) → [배율만 적용한 뒤 첫 판매](qa/delivery-red.log) → [필수 필드가 누락된 저장](qa/saves-red.log). 수정 전 재현 기록으로, 최종 결과와 구별한다.|
|공방 공급|[13개 PASS](qa/checks1.log). 같은 날 합산, 29일 포함·30일 제외, 충족 상태 유지, 갱신과 부활, 성장, 다른 도시·다른 원료, 실제 라이벌 판매, 가정용 초과분, 길 점수, 자동 교역과 v4, 전시·봉쇄·회복·묶음 일수.|
|설정 검증|[잘못된 20개 입력 거부](qa/invalid1.log). 5개 키 각각 누락·−1, 기간 2개와 충족률은 0도 검사, 세 비율은 1.1과 1e100, 부활 비율은 1도 검사. `Balance.Load` 단계의 필수 속성/범위 오류만 거부 성공으로 셌다.|
|정식 01~44|[전](qa/formal-before.log) · [후](qa/formal-after1.log) · [대조](qa/compare1.log). 전후 모두 순서대로 통과, 13·19번의 초 단위 소요 시간만 제외하면 215줄 일치. 19번 `<20초` 단언 유지.|
|도로·지도·식량|[도로 51](qa/road1.log), [현재 지도 이동·저장 6](qa/spacing1.log), [지도 기하 6](qa/map1.log), [식량 30](qa/food1.log) 통과. 정식·도로는 기존 고정 입력, 지도·식량·공방은 현행 입력. 옛 지도 이동 중 저장 거부는 의도된 진단이다.|
|이전 단계 v4|[2단계 작성](qa/carry-write.log) → [4단계 읽기](qa/carry-read.log). 자동·수익 우선·수동 명령의 이동 중 저장을 그대로 다시 썼고 100일 더 진행한 실시간·오프라인 저장이 같았다. 이전 판매 기록은 추정하지 않는다.|
|게임 빌드와 저장 보호|[.NET Debug 경고·오류 없음](qa/game1.log). [Godot 헤드리스 10개 PASS](qa/guard1.log). 안내문은 일부러 만든 불량 저장의 보호 경로다. QA 전용 복사본에서만 실행했다.|

## 공방 통계 검산기

측정 전에 검토에서 나온 세 문제를 재현했다. [수정 전 로그](qa/report-red.log), [수치 표현 차이](qa/precision.log), [수정 후](qa/report-green.log), [Git 사본 재검사](qa/report-final.log). 목표 9, 생산 8.999999999991에서 C#의 `double`로는 부족이지만 Decimal로는 임계점과 같다. 일별 판정은 두 쪽 모두 binary64로 계산하고 금액은 Decimal로 검산한다. 또 0→360→720일 구간마다 누적 조우·완주·굶은 날·유실량과 이월 원가의 모순을 거부한다. 기존 5개와 추가 4개 시험은 일반·`-O` 양쪽에서 통과했다. 변경한 것은 검산기와 그 시험뿐이다. 앞서 검증한 게임·건강검진 및 양쪽 C# 실측 드라이버의 원본은 동일하다.

## 재현 (Git Bash)

서로 다른 빈 디렉터리에 기준 커밋과 결과 커밋을 `git -c core.autocrlf=false archive`로 각각 풀고 루트에서 아래를 실행한다. 검증 기록은 `qa/` 아래에 있다. 정식 입력의 기존 파일과 시험 단언은 바꾸지 않는다.

```bash
set -eo pipefail
D=D:/tools/dotnet/dotnet.exe
unset MUYEOK_BOOKS_DIR
"$D" run -c Debug --project game/tests/Economy.Tests.csproj -- .  # 양쪽
# 아래는 결과 쪽
"$D" build game/Muyeok.csproj -c Debug -warnaserror
for p in tools/road/checks/Road.Tests tools/spacing/checks/Spacing.Tests tools/food/checks/Food.Tests; do
  "$D" run -c Debug --project "$p.csproj" -- .
done
"$D" run -c Debug --project tools/workshop/checks/Workshop.Tests.csproj -- balance-data/p0_economy.json
python -B -X utf8 tools/map/verify_spacing.py
```

이전 저장 검증은 [식량 보충 재현 절차](../auto-food-resupply-20261215/RESULT.md#기능-시험-재현)의 작성 빌드만 `38348ec`로 바꿔 실행한다. 저장 보호 시험은 **별도 폐기용 사본** 루트에서 `cp tools/spacing/guard/{SaveGuard.cs,save_guard.gd} game/` 후 다시 빌드하고 승인된 Godot 4.6.3 .NET 콘솔로 `--headless --path game --script res://save_guard.gd`를 실행한다. 사용자 저장 또는 게임 메인 씬을 열지 않는다.
