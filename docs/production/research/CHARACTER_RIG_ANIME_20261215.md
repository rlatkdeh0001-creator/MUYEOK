# 조사: 애니메이션풍(원신 같은) 캐릭터와 제대로 된 리깅 (2026-12-15, 무역클로드, 제안)

## 사용자 요청
- 원문: "깃에서 스킬이나 레딧에서 찾아보고 좀더 부드럽게 움직이게하고싶은데. 나는 로우폴리로 만들고싶지않아. 원신같은 그래픽으로 만들고싶거든 다시만들어보고싶은데 리깅부터 제대로해보자"
- 앞의 예시(도마뱀족 소녀 `141cbc0`, 뼈대 검수 `8c4820d`)에서 드러난 한계는 다음과 같다.
  - 뼈가 13개뿐이라 손가락, 손목, 발가락, 꼬리 마디, 머리카락, 치마 뼈가 없다.
  - 정점마다 뼈 하나에 100%로 붙어 있어 관절이 섞이지 않는다.
  - 꼬리, 치마, 머리카락이 골반이나 머리와 한 덩어리로 움직인다.
  - 걸을 때 신발이 겹친다.

## 1. 저장소 문서
- `docs/design`에는 캐릭터 화풍 규칙이 없다. 있는 것은 지도의 판화풍(WORLD.md 32행, 지도 전용)과 "라이벌 상단주 캐릭터 바이블(예정)"(RIVALS.md 143행)뿐이다.
- 걸리는 팀 규칙이 두 가지 있다.
  - 무역클로드 SOUL 규칙 5: "애셋 원본은 사용자가 만든다"
  - 무역애셋 SOUL 규칙 2: "원본은 직접 만든 지오메트리만, 외부 모델 금지"
  - 아래 선택지 중 VRoid나 외부 도구를 쓰는 안은 이 규칙과 부딪치므로 사용자가 정해야 한다.

## 2. 공식 자료와 GitHub
| 항목 | 내용 | 출처 |
|---|---|---|
| Godot 흔들림 뼈 | Godot 4.4부터 `SpringBoneSimulator3D`가 엔진에 들어 있다. 머리카락, 천, 꼬리 뼈 사슬을 관성으로 흔들고 원래 자세로 돌아온다. 마디마다 강성, 끌림, 중력을 정하고 충돌체(`SpringBoneCollision3D`)를 둔다. 갈라지는 사슬(Y자)은 안 되고, 뼈에 크기 조절이 걸리면 이상해진다 | docs.godotengine.org/en/stable/classes/class_springbonesimulator3d.html, gamefromscratch.com "Godot 4.4 Gets Jiggle Physics" |
| Godot 리타깃 | `SkeletonProfileHumanoid` + `BoneMap`으로 표준 사람 뼈대에 맞추면 어떤 모션 캡처든 엔진 안에서 옮겨 붙인다 | docs.godotengine.org/en/stable/tutorials/assets_pipeline/retargeting_3d_skeletons.html |
| 리타깃 함정 5가지 (실측 글, 2026-11) | ① 모션 캡처 원본에만 Fix Silhouette를 켠다 ② 캐릭터는 +Z를 보게 한다(−Z면 팔이 뒤집힌다) ③ headless에서는 전역 자세 값이 갱신되지 않는다 ④ 비틀림은 기본 자세 대비로 잰다 ⑤ Blender에서 메시와 뼈를 따로 회전 적용하면 애니메이션 때 팔이 솟는다 | medium.com/@nelfayran "Godot 4 animation retargeting with free mocap" |
| Blender 리깅 | Rigify(Blender 내장)로 메타 뼈대 → 리그를 만들고, 게임에는 DEF 뼈만 내보내는 것이 표준 흐름이다 | voyager.so/blog/blender-rigging, griestopf.github.io/Visual3 (Rigify + Mixamo → Godot) |
| VRoid Studio | 애니풍 사람 캐릭터 제작 도구(무료). **만든 모델은 상용 사용 가능**하다. 단, 특수 라이선스가 표시된 아이템과 샘플 모델은 그 조건을 따른다. 사람 표준 뼈대, 머리카락·치마 흔들림 뼈, 표정 블렌드셰이프가 기본으로 들어 있다 | vroid.pixiv.help 4405813333657, vroid.com/en/studio/guidelines |
| Godot VRM | VRM 불러오기·내보내기와 MToon(애니풍 셰이더) 애드온이 있다(V-Sekai 계열) | godotengine.org/asset-library/asset/5222 |
| 애니 셰이더 | 셀 셰이딩, SDF 얼굴 그림자(원신식 얼굴 명암), 외곽선 셰이더 공개본이 있다 | github.com/albanogiovanni/godot-anime-sdf-shader 외 |

## 3. reddit
- 찾은 글
  - r/gamedev "What method do games like Genshin Impact and Wuthering Waves use for..."
  - r/blenderhelp 치마 리깅 글 3개("skirt to flow more like the game", "skirt and long jacket", "skirt and hair clipping with jiggle physics")
  - r/blenderhelp 어깨 가중치 글 3개
- **본문은 읽지 못했다.** reddit이 추출과 json 요청을 모두 막았다. 검색 제목으로는 "치마·머리는 흔들림 뼈 사슬 + 다리 충돌", "어깨는 가중치 다듬기"가 주된 주제다. 이 부분은 근거로 쓰지 않는다.

## 4. 제안: 표준 리깅 규격 (초안)
1. **본체 뼈대 = Godot `SkeletonProfileHumanoid` 이름과 구조**: 손가락 포함 약 54개다. 100STYLE 등 모든 모션 캡처를 엔진에서 리타깃한다. 팔뚝·위팔 비틀림 뼈를 둔다.
2. **흔들림 뼈 사슬**: 동작에 굽지 않고 `SpringBoneSimulator3D`로 실시간 처리한다.
   - 머리카락: 앞·옆·뒤 4~8줄, 줄마다 3~5마디
   - 치마: 6~8줄, 줄마다 2~3마디, 허벅지 충돌체
   - 꼬리: 1줄, 5~6마디
   - 볏, 장식 천
3. **가중치**: 관절에서 섞는다. 정점마다 최대 4개 뼈다. 어깨, 팔꿈치, 무릎, 골반을 굽혀 보는 검사 자세 6개로 확인한다.
4. **얼굴**: 표정 블렌드셰이프(눈 깜빡임, 입 모양 등)를 둔다. 뼈가 아니다.
5. **방향과 단위**: +Z 정면, 1단위 = 1m, 메시와 뼈를 같이 회전 적용(함정 ⑤)한다.
6. **셰이더**: 셀 셰이딩 + 외곽선 + 얼굴 그림자를 쓴다. 지도의 판화풍과 어떻게 어울릴지는 따로 시안을 낸다.
7. **검수**: 뼈대 겹침 렌더, 가중치 표, 걷기·대기·뛰기 gif, Godot 화면 캡처(Blender 렌더가 아니라 엔진 화면으로 판단, 함정 글 결론)로 본다.

## 5. 모델을 누가 어떻게 만드나 (선택지)
| 안 | 방법 | 장점 | 단점 |
|---|---|---|---|
| **가 (추천)** | 사용자가 **VRoid Studio**로 도마뱀족 소녀를 만든다(머리, 옷, 얼굴). 무역애셋이 Blender에서 꼬리·볏을 붙이고, 4장 규격으로 뼈 이름 정리·흔들림 사슬·가중치를 보강해 Godot에 연결한다 | 원신풍 얼굴·머리카락 품질이 가장 빨리 나온다. 사람 뼈대·흔들림 뼈·표정이 이미 있다. 상용 가능 | 무역애셋 규칙 2(외부 모델 금지)에 예외가 필요하다. VRoid 얼굴이 다른 VRoid 게임과 비슷해 보일 수 있다. 꼬리는 따로 만들어야 한다 |
| 나 | 사용자가 Blender 등으로 직접 모델링한다. 리깅은 무역애셋이 4장 규격으로 한다 | 완전히 우리 것. 규칙 5 그대로 | 사용자 시간이 가장 많이 든다 |
| 다 | 무역애셋이 Blender 스크립트로 고밀도 모델을 만든다 | 사용자 손이 안 간다 | 스크립트 모델링으로는 원신급 얼굴·머리카락이 어렵다. 앞 예시보다 크게 나아지기 힘들다(무역클로드 판단) |

- 어느 안이든 **리깅 규격(4장)과 Godot 흔들림 뼈·리타깃 흐름은 같다.** 그래서 "리깅부터"는 모델이 오기 전에 할 수 있다.
  - 지금 도마뱀 모델에 표준 사람 뼈대와 꼬리·머리카락·치마 사슬을 시험으로 붙인다.
  - Godot에서 100STYLE 리타깃과 흔들림까지 한 번 통과시킨다(R0).

## 6. 다음 단계 (초안)
- **R0 리깅 파이프라인 시험(무역애셋)**: 표준 사람 뼈대 + 흔들림 사슬 + 섞인 가중치를 만든다. Godot `BoneMap` 리타깃(100STYLE 걷기·대기·뛰기)과 `SpringBoneSimulator3D`를 확인하고, 함정 5가지 검사를 한다. 결과는 Godot 캡처와 gif로 낸다.
- R1: 사용자가 고른 안으로 모델을 만든다.
- R2: 셰이더 시안 3개를 낸다.
- 성능은 나중이다(사용자 2026-12-15 "최적화는 일단 나중에").
