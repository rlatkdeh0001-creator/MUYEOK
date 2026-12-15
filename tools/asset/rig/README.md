# R0 붙이기

Blender 4.3.2 `-b --factory-startup --python-exit-code 1 -P tools/asset/rig/template.py`로 생성한다. `profile.json`은 Godot 4.6.3 SkeletonProfileHumanoid 이름→부모다. 기존 원본이 있으면 새 버전 경로를 지정한다. `bind.py`는 인자 없이 실행하면 이전 도마뱀 모델 시연이다. 일반형:

`blender -b --factory-startup --python-exit-code 1 -P tools/asset/rig/bind.py -- 새모델.blend 메시이름 landmarks.json 결과이름`

1. T자 단일 메시로 회전과 배율을 적용한다. Blender +X 왼손, −Y 정면, +Z 위, 미터. `assets/characters/rig_template/layout.json`에서 `bones` 객체만 복사한 뒤 모든 head와 tail을 모델에 맞춘다. 이름과 부모는 유지한다.
2. 스크립트가 지정 관절로 시험 몸을 변형하고 Data Transfer 최근접 면 보간으로 그룹을 전사한다. 4개 제한 후 정규화한다.
3. 검수 폴더 `<결과이름>_review.json`에서 미사용 그룹과 거리 35mm 초과 정점을 확인한다. 얼굴·손·머리카락·꼬리·겹옷의 가중치는 수동 검수한다. 외부 모델은 미사용.

## VRoid 대비표

VRM 1.0 `humanoid.humanBones` 키로 대응 노드를 찾는다. 아래 노드명은 예시이며 파일별로 다르다. VRM 0.x 엄지는 proximal→metacarpal, intermediate→proximal 여부를 버전으로 구분한다.

|VRM 키|노드 예시|Godot|
|---|---|---|
|chest|J_Bip_C_Chest|Chest|
|head|J_Bip_C_Head|Head|
|hips|J_Bip_C_Hips|Hips|
|jaw|파일별 선택|Jaw|
|leftEye|파일별 선택|LeftEye|
|leftFoot|J_Bip_L_Foot|LeftFoot|
|leftHand|J_Bip_L_Hand|LeftHand|
|leftIndexDistal|J_Bip_L_Index3|LeftIndexDistal|
|leftIndexIntermediate|J_Bip_L_Index2|LeftIndexIntermediate|
|leftIndexProximal|J_Bip_L_Index1|LeftIndexProximal|
|leftLittleDistal|J_Bip_L_Little3|LeftLittleDistal|
|leftLittleIntermediate|J_Bip_L_Little2|LeftLittleIntermediate|
|leftLittleProximal|J_Bip_L_Little1|LeftLittleProximal|
|leftLowerArm|J_Bip_L_LowerArm|LeftLowerArm|
|leftLowerLeg|J_Bip_L_LowerLeg|LeftLowerLeg|
|leftMiddleDistal|J_Bip_L_Middle3|LeftMiddleDistal|
|leftMiddleIntermediate|J_Bip_L_Middle2|LeftMiddleIntermediate|
|leftMiddleProximal|J_Bip_L_Middle1|LeftMiddleProximal|
|leftRingDistal|J_Bip_L_Ring3|LeftRingDistal|
|leftRingIntermediate|J_Bip_L_Ring2|LeftRingIntermediate|
|leftRingProximal|J_Bip_L_Ring1|LeftRingProximal|
|leftShoulder|J_Bip_L_Shoulder|LeftShoulder|
|leftThumbDistal|J_Bip_L_Thumb3|LeftThumbDistal|
|leftThumbMetacarpal|J_Bip_L_Thumb1|LeftThumbMetacarpal|
|leftThumbProximal|J_Bip_L_Thumb2|LeftThumbProximal|
|leftToes|J_Bip_L_Toes|LeftToes|
|leftUpperArm|J_Bip_L_UpperArm|LeftUpperArm|
|leftUpperLeg|J_Bip_L_UpperLeg|LeftUpperLeg|
|neck|J_Bip_C_Neck|Neck|
|rightEye|파일별 선택|RightEye|
|rightFoot|J_Bip_R_Foot|RightFoot|
|rightHand|J_Bip_R_Hand|RightHand|
|rightIndexDistal|J_Bip_R_Index3|RightIndexDistal|
|rightIndexIntermediate|J_Bip_R_Index2|RightIndexIntermediate|
|rightIndexProximal|J_Bip_R_Index1|RightIndexProximal|
|rightLittleDistal|J_Bip_R_Little3|RightLittleDistal|
|rightLittleIntermediate|J_Bip_R_Little2|RightLittleIntermediate|
|rightLittleProximal|J_Bip_R_Little1|RightLittleProximal|
|rightLowerArm|J_Bip_R_LowerArm|RightLowerArm|
|rightLowerLeg|J_Bip_R_LowerLeg|RightLowerLeg|
|rightMiddleDistal|J_Bip_R_Middle3|RightMiddleDistal|
|rightMiddleIntermediate|J_Bip_R_Middle2|RightMiddleIntermediate|
|rightMiddleProximal|J_Bip_R_Middle1|RightMiddleProximal|
|rightRingDistal|J_Bip_R_Ring3|RightRingDistal|
|rightRingIntermediate|J_Bip_R_Ring2|RightRingIntermediate|
|rightRingProximal|J_Bip_R_Ring1|RightRingProximal|
|rightShoulder|J_Bip_R_Shoulder|RightShoulder|
|rightThumbDistal|J_Bip_R_Thumb3|RightThumbDistal|
|rightThumbMetacarpal|J_Bip_R_Thumb1|RightThumbMetacarpal|
|rightThumbProximal|J_Bip_R_Thumb2|RightThumbProximal|
|rightToes|J_Bip_R_Toes|RightToes|
|rightUpperArm|J_Bip_R_UpperArm|RightUpperArm|
|rightUpperLeg|J_Bip_R_UpperLeg|RightUpperLeg|
|별도 루트|Root|Root|
|spine|J_Bip_C_Spine|Spine|
|upperChest|J_Bip_C_UpperChest|UpperChest|
