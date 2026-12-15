# 도마뱀족 소녀 — 동작 재사용 예시

- Blender 4.3.2: `blender -b --factory-startup --python-exit-code 1 -P tools/asset/mocap/lizard.py`. 행상인 원본을 메모리에서 열어 메시만 교체한다. 기존 출력이 있으면 중단하므로 재생성할 때는 별도 버전 경로를 쓴다.
- `assets/characters/lizardfolk_girl/lizardfolk_girl.glb`와 `.blend`. 1메시, 정점 색 재질 1개, 2,867삼각형, 13뼈. 정면 +Z, 바닥 중심, 원형 배율 0.75, 볏 포함 높이 약 1.5. 그림은 모델에 사용하지 않고 비교에만 넣었다.
- [100STYLE 크레딧](../../assets/licenses/MOCAP.md) 적용. 행상인 GLB와 Walk·Idle 총 78개 채널의 입력·출력 바이트 일치. 꼬리는 골반을 따라 움직이며 별도 물리 없음. 칼·칼집·방패 제외, 허리의 금색 용은 기호로 단순화. 고정형 머리카락·옷의 모든 자세에서 관통 여부는 미검증.
- Godot 4.6.3 .NET console: SDK 경로를 PATH와 DOTNET_ROOT에 지정하고 루트에서 `--path game --position -3000,-3000 --resolution 64x64 --script res://assets_check/lizard_capture.gd --quit-after 220`. 기존 확인 씬에 GLB를 동적으로 로드한다. AnimationPlayer에서 LOOP_LINEAR 지정, 대기 3.1초와 걷기 1.333초의 머리·발목 변위 확인, 각각 한 주기 뒤 위치 오차 0.0. 본편 미연결.
- `Idle000.png`, `Walk005.png`: Godot 캡처. `Walk.gif` 20장, `Idle.gif` 46장. FFmpeg 입력률 각각 15, 460/31. `python tools/asset/mocap/lizard_compare.py`로 세 구도와 비교 그림 생성(Pillow, 사용자 제공 front.png 필요). 참고 원본은 로컬에만 보관.
