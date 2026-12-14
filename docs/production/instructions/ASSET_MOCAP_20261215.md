# 제작 요청서: 공개 모션 캡처로 행상 동작 만들기 (2026-12-15 00:00 시작, 무역클로드 → 무역애셋)

## 사용자 지시 (2026-12-14)
"추가로 자정에 무역애셋이랑 협업해서 공개된 모션 캡쳐 데이터소스 받아서 구현하는것도 해보자. 상용 소프트웨어중에 활용가능한 무료 캡처 데이터 다운받는거. 나한테 따로허락안받고 다 승인해줄테니까 그쪽은"
- **사전 승인**: 이 작업 안의 다운로드, 도구 설치(D 드라이브), 로컬 커밋은 사용자에게 다시 묻지 않는다. push·main 병합은 하지 않는다(무역클로드가 따로 묻는다).
- 작업 파일은 모두 D 드라이브에 둔다(사용자 확정 2026-12-14).

## 목적
3D 지도와 나중의 장면에 쓸 사람 캐릭터(행상인) 동작을, 손으로 키를 잡지 않고 공개 모션 캡처 데이터로 만든다. 이번에는 **되는지 보는 시험**이다.

## 1. 데이터 소스 고르기 (먼저, 기록 필수)
- 조건은 다음과 같다.
  - **상용 게임에 넣어 배포해도 되는 라이선스**여야 한다(CC0, CC BY, "모든 용도 무료" 같은 것).
  - **로그인·계정이 필요 없이** 받을 수 있어야 한다. 계정이 필요한 곳(예: Mixamo/Adobe)은 쓰지 않는다. 비밀번호는 절대 입력하지 않는다.
  - 비상업(NC)이나 변경 금지(ND) 라이선스는 쓰지 않는다.
- 후보(무역클로드 추측이다. 반드시 원문 라이선스를 직접 확인한다): CMU Graphics Lab Motion Capture Database, 100STYLE(CC BY 4.0), Truebones 무료 팩, Rokoko·기타 무료 팩, OpenMoCap 계열. Bandai Namco Research Motion Dataset과 Ubisoft LaFAN1은 NC 계열로 알려져 있으니 확인 뒤 제외한다.
- 결과는 `docs/production/research/MOCAP_SOURCES_20261215.md`에 표로 남긴다. 칸은 다음과 같다.
  - 소스와 URL
  - 라이선스 원문 인용과 링크
  - 상용 가능 여부
  - 출처 표기 의무
  - 형식(BVH/FBX)
  - 받은 파일
  - 고른 이유
- 받은 원본과 라이선스 사본은 `assets/source/mocap/<소스>/`에 둔다. 출처 표기는 `assets/licenses/MOCAP.md`에 적는다.

## 2. 고를 동작 (15세기 행상인)
- 걷기, 서 있기(가만히 숨쉬기), 짐 들고 걷기나 수레 끌기, 말 고삐 잡고 걷기 중에서 있는 것을 고른다. 없으면 걷기와 서 있기만이라도 한다.
- 각 동작은 반복 재생(loop)이 끊기지 않게 자른다.

## 3. 만들기 (Blender, 재활용 규칙)
- Blender: `C:/Users/wlgml/AppData/Local/hermes/profiles/cities-gpt/tools/blender/blender-4.3.2-windows-x64/blender.exe`(스크립트로 실행). 다른 버전을 깔아야 하면 D 드라이브에 깐다.
- **소품 재활용 규칙(사용자 확정 2026-12-12)을 따른다.**
  - 사람 몸 원본은 하나만 만든다(단순한 로우폴리 행상인, 판화풍·나라색 지도와 어울리게).
  - 옷 색이나 크기 차이는 게임 쪽에서 준다.
  - 동작은 같은 뼈대(armature)를 공유한다.
- BVH/FBX를 그 뼈대에 리타깃한다. 발 미끄러짐과 무릎 뒤틀림이 눈에 띄면 고친다.
- 내보내기: `assets/characters/merchant/merchant.glb`(뼈대 + 동작 클립), 삼각형 수와 뼈 수를 기록한다. 작은 지도 표시용이라 가볍게 만든다(초안: 2,000 삼각형 이하, 뼈 25개 이하).
- Blender 스크립트는 `tools/asset/mocap/`에 커밋해서 다시 만들 수 있게 한다.

## 4. 확인
- 동작마다 렌더 미리보기를 만든다. 정면·옆 GIF 또는 연속 PNG로, 위치는 `artifacts/asset-mocap-20261215/`다.
- Godot 4.6.3(`D:/tools/godot-dotnet/Godot_v4.6.3-stable_mono_win64/Godot_v4.6.3-stable_mono_win64_console.exe`)에서 glb를 불러와 AnimationPlayer로 재생되는지 확인한다. 별도 확인 씬(`game/assets_check/merchant_check.tscn`)을 만들어 캡처한다. 게임 본편 코드에는 연결하지 않는다(무역지피티가 EXP2 중이다).
- 성능 숫자를 남길 때는 측정 잠금(`D:/tools/bench_lock/`)을 쓴다.

## 5. 저장소와 보고
- 저장소: `D:/project/muyeok`. 무역지피티가 그 폴더에서 `feature/exp2-empire-24` 작업 중이니 **건드리지 않는다**. 별도 worktree를 만든다: `git -C D:/project/muyeok worktree add D:/project/muyeok-asset -b assets/mocap-20261215 main`.
- 로컬 커밋만 한다. 커밋 메시지 끝에 "(by 무역애셋)"을 붙인다.
- 끝나면 무역클로드에게 보고한다. 보고할 것은 다음과 같다.
  - 고른 소스와 라이선스(원문 링크)
  - 동작 목록
  - glb 경로, 삼각형 수, 뼈 수
  - 미리보기 경로
  - Godot 재생 확인 결과
  - 문제점
