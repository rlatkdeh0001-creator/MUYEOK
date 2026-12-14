# MUYEOK 축척 실험 — 정식 시험 번호별 진단

`cases.py`는 정식 시험을 대체하지 않는다. `ed33b642d73642fa55436f9a003eb324353c8e73`의 `game`, `balance-data`, `artifacts/exp1-cities-20261211/checker.log`를 꺼낸 사본이 `base/`다. 별도 사본을 넘기면 해당 사본의 코어·데이터·검사를 사용한다. 실행기와 입력은 수정하지 않고 매번 이 스크립트 옆의 새 `run-*/`에 생성한다. Git, Godot, 측정 잠금에 접근하지 않는다. `D:/tools/dotnet/dotnet.exe`와 .NET 10 SDK, Python 표준 라이브러리만 사용한다.

## 명령 (Git Bash, 이 폴더 기준)

```bash
ROOT="$PWD/base"  # Windows 기본 Python에서는 아래처럼 네이티브 경로 권장
ROOT="$(cygpath -am "$ROOT")"  # 또는 ROOT='C:/.../실험사본'
python -B -X utf8 cases.py "$ROOT" --build-only
# 출력의 BUILD_DIR= 뒤 경로를 B 변수에 복사한다. 예: B='C:/.../cases/run-xxxxxxxx'
python -B -X utf8 cases.py "$ROOT" 07 --reuse "$B"
python -B -X utf8 cases.py "$ROOT" 01-18 20-44 --reuse "$B"
# 아래 두 명령은 19번을 포함한다. 계측할 경우 부모 측정 절차 안에서만 실행.
python -B -X utf8 cases.py "$ROOT" 19 --reuse "$B"
python -B -X utf8 cases.py "$ROOT" all --reuse "$B"
```

`--reuse`를 빼면 새로 한 번 빌드하고 이어서 지정 번호만 실행한다. `--reuse`는 사본 경로·시험 입력(코어, C# 시험, 프로젝트, 데이터, checker)·실행기·생성 소스·DLL 등이 이전 빌드와 일치해야 한다. `manifest.json`에 SHA-256과 빌드 명령을 남긴다. 사본을 바꿨으면 새로 빌드한다. `Program.cs`, `ExpansionTest.cs`, `.csproj` 형식은 기준선과 같아야 한다(UTF-8 BOM/CRLF 차이는 허용). `WarTest.cs`는 해당 사본의 구간 표식으로 분리한다. 알 수 없는 구조는 오류 처리한다.

## 결과와 한계

- `RESULT_DIR=.../results-*/` 아래 `NN.log`는 프로세스별 원문, `results.json`은 번호·상태·종료 코드·실제 PASS 표식·예외 첫 줄·스택의 원본 파일/행·로그명이다. `#line`은 잘라낸 세 파일의 원문 사본 `BUILD_DIR/source/`를 가리킨다. 나머지 코어와 시험은 복사한 그대로다. `build.log`에 빌드 출력을 보존한다.
- 번호마다 새 프로세스를 순서대로 실행한다. **종료 코드 0 + 정확히 해당 번호 PASS 한 번**이어야 통과다. 선행 PASS 출력 이후 예외도 실패로 기록하며 다음 번호로 넘어간다. 실행기 종료값: 0 전부 성공, 1 하나 이상 실패, 2 입력·빌드 오류. 프로세스당 기본 안전 제한은 180초(`--timeout`); 코드 안의 시간 단언과 별개다.
- 번호 **안에서는** 처음 실패한 단언까지만 간다. 23은 08의 실제 파산 상태 생성(204~217행), 42는 41의 양면 전쟁 준비(원본 15~20행, 상태를 만드는 단언 포함)를 다시 수행한다. 43은 `Step`만 가져오고 44는 자체 초기화다. 36·37도 독립이다. 29·32·38·39·40 뒤의 무번호 측정 호출은 원문 순서대로 해당 번호에 남아 있다.
- 19는 원본 `Program.cs` 753~828행 전체, 원래 시드·`CatchUp`·시간 단언·출력, 동일 Debug 조건이다. 선행 01~18이 실행되지 않으므로 JIT·캐시가 달라 정식 연속 실행 시간과 구별한다. 앞선 단언에서 멈추면 측정값도 없다. `MUYEOK_BOOKS_DIR` 외부 CSV 출력은 자식 환경에서 지정하지 않는다.
- `python -B -X utf8 test_cases.py -v`는 구간 보존 검사와 기준선의 가벼운 기능 시험만 돌린다. 여기서 `error-path/`는 checker가 없는 별도 입력으로 실패 후 다음 번호가 계속되는지 확인한 부정 시험이다. `results-*/`의 기준선 결과와 섞지 않는다.
