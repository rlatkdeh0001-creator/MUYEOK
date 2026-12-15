# 무역·시티즈 공용 측정 잠금

**시간·FPS·draw call·메모리 수치를 남길 때만** 사용한다. 빌드, 정식 시험, UI 조작, 그림만 캡처, Blender 렌더는 연락이나 잠금 없이 동시에 진행한다. 무역 정식 19번이 부하로 20초 기준을 넘기면 잠금을 잡고 한 번만 재시험한다.

두 프로젝트 모두 아래 공용 경로를 쓴다. Git Bash 예시에서 `--` 뒤를 실제 측정 명령으로 바꾼다.

```bash
PY='C:/Users/wlgml/AppData/Local/hermes/tools/python-3.14.9+20261021-win32-x64/python.exe'
LOCK='D:/tools/bench_lock/bench_lock.py'
"$PY" -X utf8 "$LOCK" status
"$PY" -X utf8 "$LOCK" run --owner cities-gpt --purpose '지도 FPS' --max-minutes 60 -- "$PY" -c 'print("측정 명령 자리")'
```

- `run` 권장. 사용 중이면 `대기: 소유자 목적 시작시각`을 한 번 출력하고 10초마다 재시도한다. 명령의 종료 코드를 돌려주며 실패·Ctrl+C에도 해제한다. 측정이 끝날 때까지 종료되지 않는 명령을 넣는다. Ctrl+C는 직접 실행한 자식 프로세스만 종료하므로 백그라운드 실행이나 중첩 잠금은 피한다.
- `--max-minutes`는 **획득 후 유효 시간**(기본 60분)이다. 만료되거나 소유 PID가 종료되면 다음 호출이 인계받는다. 만료는 작업을 중단시키지 않으므로 예상 소요 시간보다 길게 잡는다.
- Windows에서 `run` 강제 종료나 자식 생성 직후의 Ctrl+C로 측정 명령만 살아남으면 잠금을 유지하고, 명령 종료 또는 만료 후 다음 호출이 회수한다.
- 수동으로는 같은 셸에서 `"$PY" -X utf8 "$LOCK" acquire --owner cities-gpt --purpose '메모리'`로 잡고 출력의 `token=` 뒤 값을 `TOKEN` 변수에 저장한다. 측정 후 `"$PY" -X utf8 "$LOCK" release --owner cities-gpt --token "$TOKEN"`으로 푼다. 처음에는 `--token`을 생략해도 되지만 **수동 잠금을 한 번이라도 빼앗긴 소유자는 이후 매번 새 토큰이 필요**하다. 이 이력은 `.manual-<소유자 해시>` 파일에 남는다. `run` 잠금은 수동으로 풀 수 없다.
- `acquire`의 기본 PID는 부모 셸이다. 셸이 매번 바뀌면 `run`을 쓰거나 `acquire --pid`에 측정 내내 살아 있는 본인 프로세스의 Windows PID를 지정한다.
- 이력은 `D:/tools/bench_lock/log.txt`(UTF-8)에 남는다. 강제 종료로 `lock.json`이 비거나 JSON이 끊기면 다음 획득 시 `.guard`를 잡고 `빼앗음:기록 중단`을 남긴 뒤 복구한다. `.guard`가 남아 있어도 정상이다. 파일을 직접 지우지 않는다.
