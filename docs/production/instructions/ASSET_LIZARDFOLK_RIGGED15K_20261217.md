# 제작 요청서: 도마뱀 소녀 리깅판(1.5만) 다듬기 (2026-12-17, 무역클로드 → 무역애셋)

## 배경
- 사용자가 Tripo 유료판에서 리깅과 동작까지 끝낸 모델을 가져왔다. 앞으로 이 방식으로 가져온다.
- 사용자: "여러개의 테스트를해서 마음에드는걸로 할거니까 다만들어보자는거야 기존에 둔 애는 부관으로 쓰고"
  - v3(`assets/characters/lizardfolk_polish/v3.*`)는 **지우거나 고치지 않는다**. 부관 캐릭터로 남긴다.
  - 이번 결과물은 **별도 폴더**에 만든다. 여러 판을 나란히 비교할 수 있어야 한다.

## 원본 (muyeok-asset 작업 폴더, `assets/source/tripo/lizardfolk_girl/rigged_v2_20261217/`)
- `tripo_rigged_15k.glb`
  - 삼각형 14,046개, 정점 10,641개, 키 약 0.98
  - 텍스처: 4096² 색·노멀·rm 3장
  - 뼈: Mixamo 표준 65개(`mixamorig:*`)
  - 가중치 없는 정점 0개
  - Tripo 동작 7개: walk, run, wait, hit_to_body_01, cry, run_upstairs, volleyball
  - **원점에 지름 2m인 `Icosphere`(정점 42개)가 따라 들어왔다. 지운다.**
- `Sword And Shield {Slash,Impact,Death}.fbx`
  - Mixamo 동작이고 스킨이 없다. 뼈 이름은 같다.
  - 단위가 cm라서 엉덩이 이동값이 최대 약 100이다.
  - 쉬는 자세가 Tripo 뼈대와 다르다. 그래서 그대로 붙이면 팔다리가 꺾인다(무역클로드가 확인했고, 근거는 `D:/project/muyeok-tools/check/dragon_girl_rigged_20261217/check.png`).
- 라이선스
  - Tripo 유료판: `assets/licenses/TRIPO.md`에 이 원본을 추가한다.
  - Mixamo: Adobe의 로열티 프리이고 상용 게임에 쓸 수 있다. `assets/licenses/MOCAP.md`에 파일명과 출처를 추가한다.

## 할 일
1. **정리**
   - Icosphere를 지운다.
   - 크기와 방향을 v3와 같은 기준(키 약 1.0, Godot +Z 정면)으로 맞춘다.
   - 삼각형 수는 그대로 유지한다. 줄이지 않는다.
2. **흔들림 뼈 추가**
   - 꼬리, 망토·치마, 머리카락에 사슬 뼈를 추가하고 가중치를 나눈다.
   - 기존 65뼈의 이름과 계층은 바꾸지 않는다. Mixamo와 Tripo 동작 호환을 유지해야 하기 때문이다.
   - Godot에서 SpringBoneSimulator3D와 충돌 캡슐을 쓴다. v3 6차에서 쓴 방식을 그대로 다시 쓴다: 팔·몸통 캡슐, 꼬리 들기 보정.
3. **동작 연결**
   - Tripo 동작 7개를 그대로 연결한다.
   - Mixamo 3개는 Godot 리타깃(SkeletonProfileHumanoid, 쉬는 자세 맞춤)으로 옮긴다. 엉덩이 이동은 단위를 환산하고, 제자리 동작으로 만든다.
   - v3에서 쓰던 CMU 09_01 뛰기도 이 뼈대에 리타깃한다. **비교용 후보**로 하나 더 둔다.
4. **셀 셰이딩**
   - 3단 그림자를 쓴다.
   - 외곽선은 바깥 2.4mm, 안쪽 1.2mm로 한다. v3에서 쓴 셰이더를 다시 쓴다.
5. **측정과 결과물**
   - 동작마다 gif를 만든다. 대상은 walk, run, run(CMU), wait, Slash, Impact, Death다.
     - 정면 30° 컷을 만든다.
     - 뛰기와 걷기는 옆 컷도 추가한다.
   - 꼬리·발, 팔·머리카락, 손·치마 사이 최소 거리를 프레임마다 재서 CSV로 남긴다(v3와 같은 방식).
   - 메시가 찢어지거나 관통하는 프레임 목록을 남긴다.
   - v3와 이번 판을 같은 동작(걷기, 뛰기)으로 나란히 놓은 비교 gif를 만든다.
6. 출력 위치
   - 결과물: `assets/characters/lizardfolk_rigged15k/v1.{glb,blend,json}`
   - 근거: `artifacts/lizardfolk-rigged15k-20261217/`
   - 브랜치: `assets/lizardfolk-rigged15k-20261217`(main에서 만든다)
   - 로컬 커밋만 한다. push와 병합은 하지 않는다.
   - 5줄로 보고한다.

## 하지 않는 것
v3 수정, 삼각형 줄이기, 다른 캐릭터 제작, 외부 모델 사용(이번 Tripo·Mixamo 원본은 예외)
