# R0 중간 검수 — 100STYLE 리타깃 미완료

## 확인한 결과

- `assets/characters/rig_template/rig_template.blend` 및 GLB. Godot 4.6.3에서 표준 프로필 56개 이름과 부모 일치, 위팔·팔뚝 보조 비틀림 좌우 4개, 사슬 53개로 총 113뼈. 22,764정점, 45,224삼각형, Godot에서 혼합 13,416정점, 정점당 최대 4, 합계 오차 0.001 미만. `Weights.png`는 실제 스킨 가중치로 뼈별 색을 혼합한 정·후면이다. `Front.png`, `Side.png`, `Quarter.png`는 Godot T 자세 위에 기준 뼈 좌표를 투영한 것이다.
- 15개 단일 사슬: Fringe 3, LockLeft/Right 각 4, FallLeft/Right 각 5, Pleat0_~Pleat7_ 각 3, Tail 6, Crest 2. `SpringBoneSimulator3D` 강성 꼬리 2.8, 치마 5.0, 나머지 3.2. 끌림 0.39, 중력 0.12, 반경 0.012m. 척추 캡슐 반경/높이 0.119/0.45m, 양 허벅지 각각 0.083/0.50m. 전체 사슬에 자식 충돌 활성화. `SpringTurn.gif`는 **모션 캡처가 아닌 회전 자극 시험**이다. Godot 45장, Tail5 기준 자세 대비 최대 회전 약 19.72°. 모든 충돌을 막는다는 의미는 아니다.
- `Poses.png`와 6개 개별 Godot 캡처. 첫 검사에서 팔 단면 방향 오류와 쪼그릴 때 허벅지 돌출을 확인하고 단면 축, 허벅지 위쪽 반경·가중치 및 치마 폭을 수정했다. 최종 시점에서 큰 돌출은 보이지 않는다. 쪼그리기는 치마 앞쪽 세 사슬을 명시적으로 들어 올린 정적 검사다. 동적 의상 관통 검증과 다르다.
- `Compare.png`는 13뼈 기존 대기와 113뼈 전사 후 팔을 내린 자세로 같은 모션 비교가 아니다. `demo.blend`와 `demo.glb`는 Data Transfer 시연으로 1,909정점 중 혼합 1,468개, 최대 4개. `demo_review.json`에 전사 원본과 35mm 넘게 떨어진 정점 597개와 미사용 그룹을 기록했다. 어깨 보호대·얼굴·손·꼬리·머리카락은 수동 검토가 필요하다. 절차와 VRoid 대응은 `tools/asset/rig/README.md`.

## 함정 5가지

1. **미완료.** 대상 GLB에는 Fix Silhouette를 적용하지 않았다. BoneMap에 대상 56개를 등록했으나 원본 임포트 Fix Silhouette 및 소스→대상 재생 검증은 하지 못했다.
2. `Axes.png`: 빨강 +X, 파랑 +Z, 노랑 LeftHand. 왼손 중심 (0.669,1.29,0), 왼발 앞 (0.093,0.04,0.119). +Z 정면 확인.
3. Godot 콘솔의 실제 OpenGL 뷰포트에서 렌더했다. headless 미사용.
4. 기본 전역 기저로 회전축을 변환해 자세를 지정했다. Twist는 손 72°·팔뚝 보조 36° 수동 시험이다. 자동 비틀림 분배 미검증.
5. 메시와 뼈를 동일 공간에서 만들고 glTF로 함께 변환했다. Godot의 모든 뼈 rest scale이 단위값임을 검사했다.

## 실행 및 차단

- Godot 4.6.3 .NET 콘솔에 DOTNET_ROOT 및 PATH를 지정하고 `--path game --position -3000,-3000 --resolution 64x64 --quit-after 600 --fixed-fps 30 --script res://assets_check/r0_check.gd`로 확인한다. `-- spring`을 추가하면 회전 시험을 별도로 출력한다. `python tools/asset/rig/plates.py`로 도판을 생성한다. 본편 연결 없음.
- Neutral_FR.bvh(4,625프레임, 72채널)는 원본 저장 완료. `blender -b --factory-startup --python-exit-code 1 -P tools/asset/rig/source.py && Godot_console.exe --path D:/project/muyeok-asset/artifacts/rig-template-r0-20261215/_stage/ --position -3000,-3000 --import` 및 `curl -fsSL https://raw.githubusercontent.com/godotengine/godot/4.6/editor/import/3d/post_import_plugin_skeleton_rest_fixer.cpp`를 묶은 실행이 명령 승인 시간 초과로 실행 전 차단됐다. 재시도하지 않았다. `source.py`는 미실행 초안이다. 원본 BoneMap 연결, Walk·Idle·Run 캡처와 GIF는 미제출이다.
