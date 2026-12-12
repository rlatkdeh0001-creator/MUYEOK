# 3D 지도 지형: Blender로 만드나, 높이맵으로 만드나 (2026-12-12, 무역클로드)

사용자: "3d 맵 모델은 블렌더쓰는게좋나 레딧이랑 스킬찾아볼래? 대항해시대같은거 할때 어떻게하는지"

## 1. 저장소에 이미 있는 것
- 3D 애셋은 Blender로 만든다. 재미 검증 뒤에 한다 (DECISIONS 2026-12-04, TECH.md:10, BACKLOG "애셋 봇과 Blender 파이프라인 — P2 재미 검증 통과 후").
- 지금 3D 지도는 점과 선으로 된 가벼운 지도이고 애셋은 나중에 끼운다 (사용자 확정 2026-12-10, TRAVEL 5.1). 약속: 1 = 1km, +X 동쪽, +Z 남쪽, 모델 기준점은 바닥 한가운데.
- 도시 좌표·길·관할구역·지형은 데이터(`balance-data/p0_economy.json`의 map)와 시안 스크립트(`tools/mockups/*.py`)에 있다. 도시는 100곳까지 늘린다.
- "지도 지형 자체"를 무엇으로 만들지는 정한 적이 없다.

## 2. 비슷한 게임은 어떻게 하나
| 게임 | 지도 지형 | 그 위의 것 |
|---|---|---|
| Europa Universalis 4 (Paradox) | **높이맵 이미지**로 지형 메시를 만들고 조각(36개)으로 나눠 그린다. 지형 종류·색·나라 경계도 각각 이미지(색으로 칠한 지역 지도)다 | 도시·유닛은 3D 모델 |
| Crusader Kings 3 (Paradox DD#177) | 처음엔 손으로, 지금은 Gaea(침식을 흉내 내는 지형 생성 도구)로 높이맵과 재질 마스크를 만든다 | 3D 모델 |
| Mount & Blade 1·2 (캠페인 지도) | 엔진 편집기에 **높이맵(8/16비트)을 가져와** 다듬는다. 모더들도 Gaea·World Machine → 높이맵 → 가져오기 | 도시·마을은 3D 모델 |
| Total War (Shogun 2 이후) | 3D 프로그램으로 만든 **지도 조각 타일**(보이지 않으면 끈다). 경계선은 화면 위에 덧그림 | 3D 모델 |
| 대항해시대 오리진 | 제작 방식 자료를 찾지 못했다 (Steam 소개만: 4K 3D 세계 지도) | — |

공통점: **땅 자체는 높이맵(이미지)으로 만들고, 도시·유닛·나무 같은 물건은 3D 모델로 만든다.** 경계선·나라 색은 지형에 굽지 않고 따로(이미지나 덧그림) 둔다. Total War만 지형도 모델 조각이다.

## 3. reddit (검색 요약만 확인)
- r/godot "Terrain3D vs Blender"(2024·2025·2026 글 여러 개): Blender로 만든 땅 한 덩어리도 된다. 다만 **삼각형 수를 조심하고, 큰 땅은 조각을 나누고 멀리 있는 곳은 단순하게(LOD)** 해야 한다. Terrain3D는 엔진 안에서 바로 고치며 보고, LOD·풀 배치가 자동이다. "둘 다 쓸 수 있다: Blender 모델에서 높이맵을 뽑아 Terrain3D에 넣는다."
- r/godot "Best way to create terrain in Godot 4": 방법은 Blender / 높이맵 / Terrain3D / GridMap 넷. 초보에게는 "Blender가 맞다"는 답이 가장 많은 추천을 받았다(Terrain3D는 처음엔 너무 무겁다).
- r/godot "Terrain3d"(2026-08): Terrain3D는 빽빽한 땅용이라 낮은 사양에서 무겁고, 갱신이 뜸했다는 불만.
- r/totalwar: Shogun 2 이후 캠페인 지도는 3D 모델링 프로그램으로 만든다.
- r/godot 대전략 지도: "Paradox 방식 — 지역마다 다른 색으로 칠한 이미지, 마우스 아래 색으로 지역을 찾는다."
- Unreal 포럼(본문): Total War는 3D 조각 타일, Paradox는 이미지 위에 3D 물건 — "앞은 보기 좋지만 무겁고, 뒤는 가볍다."

## 4. 스킬·도구 (설치하지 않음)
- Hermes 카탈로그: 공식 `blender` 플러그인, 커뮤니티 `blender`·`blender-asset-qa`·`blender-addon-development` 스킬. 모두 Blender **물건 만들기**용이고 지도 지형용은 없었다. 지도용은 2D 지도 생성 스킬뿐이었다.
- Terrain3D(Godot 4, C++ GDExtension, C#에서도 사용): 64m~65km 땅, LOD 10단계, 풀·나무 대량 배치, Gaea·World Machine·Blender 높이맵 가져오기. 높이맵은 **16비트 이상(EXR/r16)**이어야 계단이 안 생긴다(공식 문서).
- Gaea 공식 문서: Gaea 높이맵을 Blender로 가져오는 방법도 있다(두 도구를 같이 쓰는 흐름).

## 5. MUYEOK에 맞춰 본 선택지 (제안)
MUYEOK 지도는 약 300km × 300km(1 = 1km), 위에서 내려다보는 대전략식 지도이고, 도시 좌표·길·관할구역이 **게임 데이터**에 있다.

| | A. 지도를 Blender로 통째 조각 | B. 높이맵 이미지로 땅을 만들고 Godot에서 그림 | C. B + 물건은 Blender (추천) |
|---|---|---|---|
| 방법 | Blender에서 땅을 조각해 .glb로 내보냄 | 데이터(도시·길·지형 종류)에서 스크립트로 16비트 높이맵·지형 마스크를 만들고, 필요하면 Gaea·Krita로 다듬음. Godot에서 조각 메시(직접) 또는 Terrain3D로 그림 | 땅은 B. 도시·행상·마물·나무·산 소품은 Blender로 만들어 지형 종류 이미지에 따라 대량 배치 |
| 장점 | 익숙하고 자유롭다. 땅을 보면서 만든다 | 비슷한 게임들의 방식. **도시 좌표·길과 어긋나지 않는다**(같은 데이터에서 나옴). 도시 100곳 확장 때 스크립트를 다시 돌리면 된다. 관할구역 색·경계를 따로 바꿀 수 있다(시안 2) | B의 장점 + 물건은 Blender 장점(이미 정한 방향과 같음) |
| 단점 | 도시·길을 옮길 때마다 Blender에서 다시 고쳐야 한다. 도시 100곳까지 가면 일이 커진다. 큰 땅은 조각·LOD를 손으로 해야 한다 | 지형 셰이더(높이·종류별 색 섞기)를 짜야 한다. Terrain3D를 쓰면 애드온 의존(낮은 사양에서 무겁다는 불만) | 두 흐름을 같이 관리한다 |
| 일 | 애셋 담당 | 무역지피티(스크립트·셰이더) + 다듬기는 사용자 | 둘 다 |

**추천: C.** "3D 애셋은 Blender"(이미 정함)는 그대로 두고, **땅만** 데이터에서 만든 높이맵으로 한다. 지금 지도 시안(지형·관할구역)이 이미 같은 데이터에서 그림을 만들고 있어서, 같은 스크립트가 16비트 높이맵·지형 마스크까지 내면 된다. 그리기는 처음엔 Terrain3D 없이 조각 메시(EU4처럼 몇십 개 조각)로 시작하고, 숲·풀을 많이 깔 때 Terrain3D를 시험한다(초안).

정할 것(사용자): A/B/C, 그리고 지금(P2 재미 검증 중) 할지 백로그 그대로 둘지.

## 사용자 답 (2026-12-12)
- 사용자: "좋아 C로가볼까 일단 무역애셋용 아스트라6.3으로 봇만들어줘" → C안 확정. 물건 애셋 담당 봇 무역애셋(`muyeok-asset`)을 만들었다. 시작 시점은 미정.

## 출처
- Paradox Forum, CK3 Dev Diary #177 "A Fresh Coat of Paint" (검색 요약만 확인): https://forum.paradoxplaza.com/forum/threads/dev-diary-177-a-fresh-coat-of-paint.1854817/page-3
- "What can we learn from GPU Frame Captures: Europa Universalis 4" (검색 요약): http://www.hlsl.co.uk/blog/2018/7/18/what-can-we-learn-from-gpu-frame-captures-europa-universalis-4
- calandiel, Clausewitz 엔진 분석 (검색 요약): https://gitlab.com/bremby/project-garibaldi/-/wikis/calandiel's-short-analysis-of-clausewitz-engine
- Bannerlord 공식 모드 문서 Terrain Creation (검색 요약): https://moddocs.bannerlord.com/editor/scene-editor/terrain_creation
- r/Bannerlord "How I made my mod's campaign map" (검색 요약만 확인): https://reddit.com/r/Bannerlord/comments/1r8wz7z/how_i_made_my_mods_campaign_map
- Unreal 포럼 "Campaign Map for RTS Game" (검색 요약): https://forums.unrealengine.com/t/campaign-map-for-rts-game/121824
- r/totalwar "Total War - Entire World Map" (검색 요약만 확인): https://www.reddit.com/r/totalwar/comments/2u75yh/total_war_entire_world_map
- r/godot "Terrain3D vs Blender" (검색 요약만 확인): https://www.reddit.com/r/godot/comments/1cn9b2l/terrain3d_vs_blender/
- r/godot "How do you make terrains-in blender or godot?" (검색 요약만 확인): https://www.reddit.com/r/godot/comments/1rdjw0y/how_do_you_make_terrainsin_blender_or_godot/
- r/godot "Terrain3D or blender terrain" (검색 요약만 확인): https://www.reddit.com/r/godot/comments/1pwvrz9/terrain3d_or_blender_terrain/
- r/godot "Best Way to Create Terrain in Godot 4.x?" (검색 요약만 확인): https://www.reddit.com/r/godot/comments/1e68kmk/best_way_to_create_terrain_in_godot_4x/
- r/godot "Terrain3d" (검색 요약만 확인): https://www.reddit.com/r/godot/comments/1vmmjcn/terrain3d/
- r/godot "Grand strategy game map with clickable regions" (검색 요약만 확인): https://www.reddit.com/r/godot/comments/hdlg9a/grand_strategy_game_map_with_clickable_regions/
- Terrain3D GitHub: https://github.com/TokisanGames/Terrain3D · 가져오기 문서: https://terrain3d.readthedocs.io/en/latest/docs/import_export.html
- Gaea 문서 Blender: https://docs.gaea.app/guides/use-in/apps/blender.html
- Uncharted Waters Origin Steam: https://store.steampowered.com/app/1574360/Uncharted_Waters_Origin/
