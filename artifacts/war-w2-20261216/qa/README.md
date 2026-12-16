# W2 코어 검증 방법

`baseline/`은 main `b3ce001411b6b7aaecad2fb853cd61b8eba76300`을 `git -c core.autocrlf=false archive`로 내보낸 뒤 따로 빌드한 로그다. `MUYEOK_BOOKS_DIR`는 해제했다. 정식 01~44의 원래 12도시 입력, 도로 검사의 고정 기준, 28도시 현행 입력을 각 검사에서 지정한 그대로 사용했다. 두 버전의 게임·테스트 어셈블리와 결과 폴더는 공유하지 않았다.

```bash
D=D:/tools/dotnet/dotnet.exe
"$D" run -c Debug --project game/tests/Economy.Tests.csproj -- .
"$D" run -c Debug --project tools/road/checks/Road.Tests.csproj -- .
"$D" run -c Debug --project tools/spacing/checks/Spacing.Tests.csproj -- .
"$D" run -c Debug --project tools/food/checks/Food.Tests.csproj -- .
"$D" run -c Debug --project tools/workshop/checks/Workshop.Tests.csproj -- balance-data/p0_economy.json
# 아래는 W2 추가 시험과 게임 빌드
"$D" run -c Debug --project tools/war/checks/War.Tests.csproj -- balance-data/p0_economy.json
"$D" build game/Muyeok.csproj -warnaserror
```

출력 비교는 시험 코드를 고치지 않고 별도 사본에서 한다. 01~44의 13·19번 실제 경과 시간 필드만 제외한다. 지도 시험은 `tools/spacing/checks/Program.cs:31`에서 읽은 JSON 전체의 LF SHA-256을 출력한다. 설정 키가 달라졌으므로 그 값은 각 입력에서 직접 다시 계산하여 검증하고 나머지 글자를 대조한다. 추가로 같은 입력 폴더에서 양쪽 빌드를 번갈아 `dotnet run --no-build --project <상대 빌드 프로젝트 경로> -- <동일 인자>`로 실행하면 SHA 출력까지 원본 바이트 그대로 대조할 수 있다.

`carry-write.log`는 기준선 코어로 실제 v4 이동 중 저장 세 개를 생성한 결과다. 저장 생성과 읽기는 각 격리 폴더에 .NET 10 콘솔 프로젝트를 만들어 기본 컴파일 항목을 끄고 `game/core/*.cs`, `game/tests/AutoRouteTest.cs`, `tools/food/checks/legacy/Program.cs`만 포함한 뒤 각각 `-- write <빈 폴더>`와 `-- read <같은 폴더>`를 인자로 실행한다. 사용자 저장은 열지 않는다.

`tdd/`는 개발 중 실패와 수정 순서다. 자동 시작 없음(`start`), 전쟁 종료 시 미초기화(`reset`), 70% 소문 없음(`rumor`), 양국 전운 소문 없음(`event`), 저장 후 게이지 유실(`save`), 다음 납품 때 넘칠 수 있는 손상 수량 수락(`strict`)을 순차 재현했다. 이 시점의 임시 T는 기획안 3.3의 90일이다. 시험의 직접 납품·화물 주입, 신규 국경 도로 개통, 테스트용 네 번째 나라 등은 관찰 실측의 입력이 아니다.

`replay-red.log`는 첫 코어 검토에서 지적된 네 건을 재현한 것이다. 전운만 남긴 시험 세계에서 두 번째 전운이 열린 D512에 두 사건의 순서가 바뀌고, D602에 254개 항목의 회복 배수가 달라졌다. 자동 전쟁을 켰을 때 사건을 제거한 뒤 빈 사전 슬롯을 정리해 복원하지 않은 세계에서도 사건이 같은 순서로 추가되게 했다. 또한 도로 소문이 비활성인 상태에서 같은 날 새로 끼어든 소문도 주제 키로 구별한다. W2 전운에는 양국 사건 시계가 필요하다는 표식을 넣어 W1 수동 기록과 구별한다. 나라 누계는 읽을 때와 적립할 때 동일한 정수 안전 상한을 쓴다. `replay-green.log`는 기대값을 바꾸지 않은 동일 18건 재실행이다. W2 미배포 중간형의 전운 저장을 지원한다는 뜻은 아니다.

`check-red.log`는 실측기 개발 중의 소형 합성 검산 실패다. 전조 표시 오류, 문턱 판단 오류, 파산 뒤 판매를 넣은 원자료가 잘못 통과하던 사례다. 이 기록은 실제 경제 결과가 아니다.

측정기 검토에서 지적된 합성 720일 관찰의 오류는 `tdd/meter-repro.log`(수정 전)와 `tdd/meter-green1.log`(수정 후)로 대조한다. 정상 표본은 양쪽 다 통과했다. 이른 파산, 미개통 국경을 인접국으로 기록, 관찰자 현금 누락·문자열, DLL 해시 누락은 수정 후 각각 거부했다. `tdd/combined1-check.log`에는 통행 누계·개통 전후, 적자 누계·흑자 회복, 금액 범위 등 17개 시험을 일반·최적화 모드로 실행한 결과가 있다.

`precision-red.log`에서 확인한 오류는 세 가지다. 인구 101명인 세 도시와 한 도시의 수요 비율이 3:1이고 공급도 60,000:20,000인데 이진 부동소수점 오차 때문에 앞선 ID가 밀렸다. 반대로 큰 정수의 실제 한 개 차이는 사라졌다. T=1.1에서 각각 4,070개와 220개를 채웠을 때는 소수점 오차로 두 나라 모두 미달로 판정했다. `precision-green.log`는 동일 19건 재실행이다. 이 중간 버전은 도시별 하루 수요를 십진수로 바꾼 뒤 합산하고, 순위는 공통 T를 소거해 비교했다. `decimal-check-red2.log`와 `decimal-check-green.log`에 비례 동률, 한 개 차이, 70% 경계 등을 추가한 19개 검산기 시험의 전후 결과가 있다.

추가 반례(`precision-limit-core.log`, `precision-limit-check.log`): 인구 125·1,250·640의 합산 수요는 정확히 500인데, 위 방식은 500.000000000001로 처리했다. 이 때문에 T=90에서 31,500개 소문, 45,000개 전운, 50,000개 대 20,000개 동률 판정이 실패했다. 또 JSON 1.100000000000001이 1.1이 되어 조기에 소문·전운이 발생했다. 이 자료는 별도 격리 시험이며, 실제 방치 결과가 아니다.

추가 1회 승인 범위는 위 두 정밀도 문제에 한정했다. `extend-red.log`의 새 단언은 19건을 그대로 둔 뒤 서로 다른 인구의 문턱과 비례 동률, 1개 우위, T의 원문 정밀도를 검사한다. 과도하게 정밀한 T는 다른 값으로 바꿔서 사용하지 않고 읽을 때 거부한다. 유효숫자는 15자리까지이며, 뒤의 0은 정밀도를 늘리지 않는다. `extend-meter-red.log`와 `extend-meter-green.log`는 일일 도시 인구에서 수요를 다시 구하는 검산과 T 원문 검사를 추가한 합성 시험이다.

`extend-green.log`에는 같은 20개 시험의 통과 결과가 있다. `WarFoodMath.cs`는 나라별 수요를 표시하기 전의 인구 비율 곱을 정수 분자·분모로 보존한다. 전조·전운 진입은 수량과 문턱을, 순위는 두 채움 비율의 교차 곱을 비교한다. 지수가 작으면 직접 거듭제곱하고, 큰 지수는 같은 거듭제곱인지 약분으로 먼저 확인한 뒤 로그 급수의 하한·상한이 분리될 때까지 정밀도를 늘린다. 검산기는 별도로 Python의 `Decimal.log10`과 유리수를 쓴다. 수요가 500인 나라의 50,000개와 200인 나라의 20,000개는 각각 100일분이라 ID순이며, 뒤쪽에 한 개 더 있으면 그쪽이 앞선다. T는 JSON 원문의 유효 숫자열과 10의 지수가 `double`의 15자리 표현과 같아야 한다. `1.100000000000001`은 거부하고 `1.1000000000000000`과 `11e-1`은 허용한다.
