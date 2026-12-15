# 행상인 모션 시험 — 재생 확인

- Blender 4.3.2: `blender -b --factory-startup --python-exit-code 1 -P tools/asset/mocap/build.py` (저장소 루트, 기존 원본 보호를 위해 재제작 전 별도 출력 폴더 지정). `assets/characters/merchant/merchant.blend`와 `merchant.glb`. 하나의 메시, 1,480삼각형, 13뼈, 바닥 중앙 기준, 원형 높이 1.909, Godot +Z 정면. 지도 배율 미적용.
- 원본 60 Hz에서 시작·끝 관절 차이가 작은 내부 구간을 선택했다(0부터, 양끝 포함). Walk 601–681, Idle 572–758. 30 Hz로 키를 기록했다. 상체 관절을 합치고 팔의 기준 자세를 변환했다. 양끝 각도 차이를 분산하고 최저 신발 높이를 바닥에 맞췄다.
- Godot 4.6.3 .NET: DOTNET_ROOT=D:/tools/dotnet 및 PATH에 해당 폴더 추가 후 console exe로 `--path game --position -3000,-3000 --resolution 64x64 --script res://assets_check/capture.gd --quit-after 220`. 스크립트가 merchant_check.tscn에 GLB를 직접 로드해 정면과 측면을 렌더한다. 본편과 분리. GLTFDocument의 trim과 AnimationPlayer의 LOOP_LINEAR를 켠다.
- Walk 1.333초, 오른쪽 발목 최대 변위 0.3076, Idle 3.1초, 머리 최대 변위 0.0290. 각 한 바퀴 후 해당 관절 위치 오차 0.0. GLB 전 채널 양끝 성분 차이 최대 1.2e-7 미만. Walk005.png, Idle000.png는 Godot 캡처, Walk.gif와 Idle.gif는 동일 렌더 연속 프레임을 FFmpeg로 묶은 것.
- 등짐은 모델 소품이며 실제 하중 보행·수레·고삐 캡처는 아니다. Idle은 자연스러운 자세 변화로 별도 호흡 변형은 없다. 제자리 걷기라 본편 이동 속도와의 발 미끄러짐은 미검증(원본 한 주기 전진 약 1.165 모델 단위).
