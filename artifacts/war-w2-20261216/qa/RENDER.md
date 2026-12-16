# W2 화면·저장 보호 재현

실제 사용자 경로를 사용하지 않는다. 같은 소스를 서로 다른 두 개의 일회용 사본으로 내보낸다. `game/`, `balance-data/`, `tools/war/guard/`, `tools/spacing/guard/` 포함. 아래쪽의 테스트 전용 파일은 본 게임에 복사하지 않는다.

```bash
unset MUYEOK_BOOKS_DIR
export DOTNET_ROOT=D:/tools/dotnet
D=D:/tools/dotnet/dotnet.exe
G=D:/tools/godot-dotnet/Godot_v4.6.3-stable_mono_win64/Godot_v4.6.3-stable_mono_win64_console.exe
# 화면 사본. OUT은 새 출력 폴더의 절대 경로.
cp tools/war/guard/{WarUiGuard.cs,war_ui_guard.gd} game/
"$D" build game/Muyeok.csproj -c Debug -warnaserror
"$G" --path game --script res://war_ui_guard.gd --resolution 1280x720 --max-fps 60 --quit-after 1800 -- --out "$OUT"
# 별도 저장 보호 사본
cp tools/spacing/guard/{SaveGuard.cs,save_guard.gd} game/
"$D" build game/Muyeok.csproj -c Debug -warnaserror
"$G" --headless --path game --script res://save_guard.gd --quit-after 1800
```

화면은 `main.tscn`을 불러와 트리에 넣기 전에 `UseSave=false`와 격리된 `UserRoot`를 확인한다. 기본 설정에서 여관을 클릭해 기존 일지 동작을 확인하고, 그 뒤 시험용 월드에서만 `auto=true`로 바꾼다. 소문 화면을 만들 때는 코른펠트와 라마르슈에 직접 게이지 수량을 전달한 뒤 실제 시계를 돌린다. 전조는 70%에 필요한 정수 수량에서 한 개 부족할 때 꺼지고, 마지막 한 개를 넣으면 켜지는지 확인한다. 이전·다음 날과 전쟁 진입 후에는 오래된 문구가 남지 않아야 한다. 마우스 입력으로 매번 한 잔 값을 차감하고, 한 줄의 글자 폭·화면 내 위치·일지 불변을 검사한다. 판매 경로는 별도 코어 시험을 거친다. 화면 재현용 수량과 세계는 방치 측정에 섞지 않는다.

저장 보호 검사는 기존 `tools/spacing/guard/`로 별도 임시 루트에 만든 파일만 연다. 이전 지도 및 손상 파일 거부, 백업과 새 게임 저장, 백업 불가 시 쓰기 차단을 확인한다.
