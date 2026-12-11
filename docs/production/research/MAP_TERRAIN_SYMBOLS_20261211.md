# 지도 지형 표시 조사 → 시안 3개 (2026-12-11)

사용자(2026-12-11): "간단하게 구현하기전에 지형을 맵에 표시는해둬야할거같아 사막은 점으로찍고 그런거있잖아? 산맥은 빗금을친다던지 다른 간단한지도들에서 어떻게구현하는지 스킬이나 레딧같은거 보고 넣자고. 모르는건 스킬,레딧보고하기했었잖아? 티엘 주위로 북부는 툰드라 아래는 사막 우측은 호수 서쪽은 산맥에 외길이뚫려있는 지도 봤었지?"

- 팀 규칙 8(조사 절차)의 순서대로 봤다: 저장소 문서·코드 → 스킬·공식 자료 → 다른 지도와 reddit.
- 출처는 맨 아래 Sources에 있다. reddit 글은 본문을 열 수 없어서(웹 추출이 403) 검색 요약만 봤고, 제목에 그렇게 적었다.
- "초안"은 무역클로드가 채운 것이다.

## 1. 저장소에서 확인한 것
- **참고 지도** `assets/reference/world_map_v0.png` (사용자가 준 그림)
  - 가운데에 티엘이 있다.
  - 북쪽에는 북부 공국(옅은 평원)과 스카 왕국(산)이 있다.
  - 바로 남쪽에 남부 사막(모래 언덕 그림)이 있다.
  - 동쪽에는 남북으로 긴 큰 호수인 동호가 있고, 둘레에 숲이 있다.
  - 서쪽에는 산맥이 있고, 그 너머에 검게 칠한 미지의 땅이 있다.
  - 흑백 판화풍이다. 산은 작은 산 그림, 사막은 모래 언덕, 호수는 어두운 면으로 그렸다.
- **WORLD.md**
  - 아이젠부르크는 "북쪽 산기슭 (스카 왕국 쪽)"이다.
  - 잘츠브뤼크는 "동쪽 (동호 쪽)"이다.
  - 남부 사막은 티엘 바로 남쪽이다.
  - 미지의 땅은 서쪽 미개척지다.
- **지금 3D 지도** (TRAVEL 5.1, `game/map3d/map_view.gd`)
  - 도시마다 반지름 62km짜리 나라 색 원판을 깐다.
  - 길은 띠로 그리고, 보통길·산길·사막길마다 색이 다르다.
  - 카메라는 52도 기울였고, 배경색은 #101c1a다.
  - 지형 높낮이와 텍스처는 아직 없다.
- **길 종류 데이터**
  - 산길은 아이젠부르크–그렌츠슈타트 1개뿐이다(`mountain_routes`).
  - 사막길은 티엘–타마스트 1개뿐이다(`desert_routes`).
  - 마차가 산길에서 느려지는 것(×0.7)과 사막길의 낙타 버프 같은 규칙은 길 종류가 정한다.

## 2. 다른 지도들은 이렇게 한다
| 지형 | 흔한 표현 | 출처 |
|---|---|---|
| 사막 | 옅은 점(스티플)과 가는 가로선 몇 개로 평평한 황무지를 나타낸다. 더 그림처럼 하려면 모래 언덕을 그린다 | [1] |
| 사막 | 모래 언덕과 오아시스를 그린다. 그냥 비워 두기만 해도 빈 황무지로 보인다 | [2] |
| 산 (그림식) | 지그재그 삼각형에 가운데 능선을 긋고 한쪽을 칠한다 | [3] |
| 산맥 (그림식) | 작은 산 기호를 겹쳐 산맥의 폭을 만들고, 가장자리에는 언덕 기호를 둔다 | [4] |
| 산 (하슈르) | 가장 가파른 방향으로 짧은 선을 긋는다. 가파를수록 짧고 굵게, 완만할수록 길고 가늘게 긋고, 평평한 곳은 비운다. 보통 한 가지 색(검정·회색·갈색)이다. 축척이 작은 지도는 규칙을 느슨하게 해도 된다 | [8] |
| 툰드라 | 정해진 기호가 없다. 지도 도구에도 마땅한 붓이 없다는 글이 있고, 흙 갈색 위에 옅고 칙칙한 색을 겹쳐 칠한다는 답이 있다 | [5][6] |
| 호수·바다 | 물가선(워터라인): 물가에서 안쪽으로 선을 여러 겹 긋는다. 19세기 지도에 많이 쓰였고, 멀리서 보면 물이 한 층 내려가 보여 깊이가 생긴다 | [9] |
| 주의 | 지역 표시에 빗금을 쓰니 지도가 지저분해 보인다는 Godot 개발자의 글이 있다 | [7] |

## 3. 스킬에서 빌려 온 규칙 (설치하지 않고 읽음)
Hermes 스킬 카탈로그에서 "map", "cartography", "terrain", "godot shader"로 찾았고, 쓸 만한 것은 GitHub의 SKILL.md를 읽었다.

| 스킬 | 빌려 올 것 | 출처 |
|---|---|---|
| mapbox-cartography | 시각 위계: 가장 중요한 것(위치·경로) → 다음(큰 길·도시 이름) → 배경(물·땅 쓰임·지형). 배경은 대비를 낮추고 색을 죽인다. 그래서 지형 기호는 길·도시·행상보다 옅게 한다 | [11] |
| godot-shaders | 셰이더를 쓰면 헤드리스로 컴파일하고 로그에서 `SHADER ERROR`를 찾아 확인한다 | [12] |
| map-systems | 이름과 달리 게임 시스템 나누기 스킬이라 해당 없다 | [13] |

- Godot 공식 문서: 같은 모양 수천 개는 MultiMesh로 한 번에 그린다. 개별 인스턴스는 화면 밖으로 빼는 처리가 없으니, 필요하면 지역별로 나눈다 [10].

## 4. MUYEOK 지형 자리 (초안)
| 지형 | 자리 (km, 티엘 0,0, +x 동쪽 +z 남쪽) | 도시와의 관계 | 상태 |
|---|---|---|---|
| 툰드라 | 북쪽 띠 (z ≈ −90보다 북쪽) | 아이젠부르크가 남쪽 가장자리에 있다 | "북부는 툰드라"는 사용자 확정, 자리는 초안 |
| 사막 | 남쪽 (z ≈ 105보다 남쪽) | 코른펠트가 북쪽 가장자리에 있고 타마스트가 안에 있다 | "아래는 사막"은 사용자 확정, 자리는 초안 |
| 호수 (동호) | 잘츠브뤼크 동쪽에 남북으로 긴 호수 (x 121~169, z −94~110) | 잘츠브뤼크가 서쪽 물가에 있다 | "우측은 호수"는 사용자 확정, 자리는 초안 |
| 서쪽 산맥 | (처음 시안, 바뀜) 그렌츠슈타트 서쪽을 남북으로 지난다. 북쪽 끝은 아이젠부르크 뒤(스카 왕국 쪽)로 휜다. → **2026-12-11 시안**: 티엘과 그렌츠슈타트 사이(x ≈ −72)를 남북으로 지난다 | 아이젠부르크–그렌츠슈타트 길(지금 산길)이 그 기슭을 지나고, 아이젠부르크는 산기슭에 있다(WORLD) | "서쪽은 산맥"은 사용자 확정, 자리는 초안 |
| 외길 | 그렌츠슈타트에서 산맥을 넘어 서쪽 미지의 땅으로 간다 | 아직 게임에 없는 길이라 시안에는 점선으로 그렸다 | 바뀜(아래 줄) |
| 대로·산길 (2026-12-11) | 대로: 티엘–그렌츠슈타트, 산맥이 끊긴 곳(z −30~−10)으로 지난다. 산길: 코른펠트–그렌츠슈타트(z ≈ 44), 아이젠부르크–그렌츠슈타트(z ≈ −45), 산을 넘는다 | 대로는 굵은 선, 산길은 점선으로 그렸다. 데이터에서는 아이젠부르크 길만 산길이고, 나머지는 그림에서만 바꿨다 | "대로 1개와 산길 여러 개"는 사용자 확정("서쪽외길은아니고 대로가 1개있고 산길은 여러개가있는식이야"), 자리와 배정도 사용자 확정 2026-12-11("좋네 내가원한게 이런거야") |

- 지형은 지금은 보이기만 한다. 속도·위험 같은 규칙은 지금처럼 길 종류가 정한다(초안).
- 지형 모양은 구현할 때 `balance-data`의 `map.terrain`(다각형, km)에 둔다. 초안 값은 시안 스크립트 `tools/mockups/terrain_mockups.py`의 `TERRAIN`과 `RIDGES`에 있다.

## 5. 시안 3개
그림은 `map-terrain-20261211/`에 있다. 도시·길·나라 색은 지금 게임 데이터를 쓰고, 52도 기울인 지도 카메라를 흉내 냈다. 다시 그리려면 `PYTHONIOENCODING=utf-8 python tools/mockups/terrain_mockups.py`를 돌린다.

| 시안 | 사막 | 산맥 | 툰드라 | 호수 | 좋은 점 | 나쁜 점 |
|---|---|---|---|---|---|---|
| [1 흑백 기호](map-terrain-20261211/terrain_mockup_1_ink.png) | 점 | 하슈르 빗금 | 짧은 가로선 | 어두운 면 + 물가선 3겹 | 말씀하신 방식 그대로다. 땅 색(나라 원판)을 건드리지 않아 지금 지도와 잘 맞고, 가장 가볍다 | 멀리서 보면 지형 경계가 흐리다 |
| [2 색 면 + 기호](map-terrain-20261211/terrain_mockup_2_tint.png) | 모래색 + 점 | 갈회색 띠 + 빗금 | 청회색 + 가로선 | 파랑 + 물가선 | 지형 경계가 한눈에 보인다 | 나라 원판 색과 겹쳐 색이 많아진다. 경계 모양이 그대로 드러나서 다듬을 일이 늘어난다 |
| [3 그림 기호](map-terrain-20261211/terrain_mockup_3_pictorial.png) | 모래 언덕 + 점 | 작은 산 그림 | 풀포기 | 물결선 여러 겹 | 참고 지도(판화풍)와 가장 비슷하다 | 가장 복잡하고 도시 이름·행상과 겹치기 쉽다. 기호를 만드는 데 손이 가장 많이 든다 |

**추천: 시안 1.** → 사용자는 **시안 3**을 골랐다(사용자: "난 3이 좀더 나은데? 3으로가자", 2026-12-11). 온 세계를 칠한 초안은 8장에 있다.
- 말씀하신 방식(사막은 점, 산맥은 빗금)과 같다.
- 지금의 점과 선으로 된 가벼운 3D 지도와 가장 잘 맞는다.
- 지형을 옅은 배경으로 두는 지도 디자인 원칙([11])과도 맞는다.
- 애셋을 넣을 때 시안 3 쪽으로 옮겨 가면 된다.

## 6. 구현 방법 (시안을 고른 뒤 무역지피티에게)
- **데이터**: `map.terrain`에 지형마다 종류와 다각형(km)을 둔다. 산맥은 능선 선으로 둔다.
- **그리기**
  - 지도를 만들 때 한 번만, 고정 씨앗으로 다각형 안의 기호 자리를 계산한다.
  - 지형 종류마다 MultiMeshInstance3D 하나로 그린다 [10].
  - 기호는 아주 작은 평면 메시다. 점은 작은 원판, 선은 가는 띠다.
  - 호수는 다각형 면에 물가선 띠를 더한다.
  - 셰이더는 쓰지 않는다(초안). 쓰게 되면 [12]의 헤드리스 컴파일 확인을 따른다.
- **높이와 색**: 나라 원판보다 위, 길보다 아래에 둔다. 색은 배경 쪽으로 옅게 한다([11]의 시각 위계).
- **확인**: UI 시험에서 지도 캡처를 남기고, 길·도시 이름·행상이 가려지지 않는지 본다.

## 7. 질문
1. (답함 2026-12-11: 시안 3. 사용자: "난 3이 좀더 나은데? 3으로가자") 시안 1·2·3 중 어느 것으로 할까? (추천 1)
2. (답함 2026-12-11: 외길이 아니라 대로 1개와 산길 여러 개다. 이어서 아래 초안도 확정했다: "좋네 내가원한게 이런거야". 가·나는 처음 질문이다.) 지금 남은 질문은 산맥 자리와 어느 길이 대로인지다. 초안은 "나"처럼 산맥이 티엘과 그렌츠슈타트 사이에 있고, 길 3개를 그대로 두어 티엘 길이 대로, 코른펠트·아이젠부르크 길이 산길이다. 코른펠트 길이 산길이 되면 마차가 느려진다.
   - 처음 질문: 서쪽 산맥의 외길은 어디일까?
   - 가: 시안처럼 그렌츠슈타트 서쪽에 있다. 그렌츠슈타트가 고개 입구이고, 외길은 미지의 땅으로 간다.
   - 나: 티엘과 그렌츠슈타트 사이에 산맥이 있고, 그렌츠슈타트로 가는 길이 외길 하나다. 이러면 지금 그렌츠슈타트로 가는 길 3개를 하나로 줄여야 한다.
3. 지형은 보이기만 할까, 지형마다 규칙도 줄까? (예: 툰드라에서 느려짐, 사막에서 식료품을 더 먹음) 초안은 "지금은 보이기만"이다. P2e에서 마물이 지도 위를 돌아다닐 때 지형으로 마물이 사는 곳을 정할 수도 있다.
4. 언제 할까? 초안은 P2d-3(자동 교역 고치기, 2026-12-11 시작) 다음, P2e(마물 추격) 전에 작은 단계로 하는 것이다.

## 8. 세계 지도 초안 (2026-12-11)
사용자: "니가 지도를 보고 임의로 게임 지도를 완성해봐 도시가없어도 다 색칠해서"

![세계 지도 초안](map-terrain-20261211/world_map_3_pictorial.png)

- 그림: [world_map_3_pictorial.png](map-terrain-20261211/world_map_3_pictorial.png)(1920×1080), 가운데를 실제 크기로 자른 [world_map_3_center.png](map-terrain-20261211/world_map_3_center.png)
- 다시 그리기: `PYTHONIOENCODING=utf-8 python tools/mockups/world_map_mockup.py`. 나라 경계, 산맥, 숲의 초안 값은 이 스크립트에 있다.

| 무엇 | 근거 | 상태 |
|---|---|---|
| 그리는 방식: 시안 3(그림 기호, 판화풍), 온 세계를 칠함 | 사용자: "난 3이 좀더 나은데? 3으로가자", 사용자: "니가 지도를 보고 임의로 게임 지도를 완성해봐 도시가없어도 다 색칠해서" | 사용자 확정 2026-12-11 |
| 티엘 주위 지형(북 툰드라, 남 사막, 동 호수, 서 산맥), 서쪽 대로 1개와 산길 2개 | 사용자 확정(WORLD) | 확정. 사막 모양은 둥글게 다듬었다(초안) |
| 도시, 길, 길 종류, 티엘 제국과 남부 사막의 색 | 게임 데이터(`balance-data/p0_economy.json`) | 지금 게임 그대로 |
| 스카 왕국: 맨 위, 산이 많은 나라 | 참고 지도, WORLD "북부의 산악 왕국" | 초안 |
| 북부 공국: 제국 북쪽의 툰드라 띠 | 참고 지도 | 초안 |
| 동호: 큰 호수와 그 동쪽 땅(숲, 남북으로 지나는 산줄기 2개) | 참고 지도, WORLD "동쪽의 큰 호수 지역" | 초안 |
| 남부 소국들: 사막 남쪽과 남동쪽의 작은 나라 조각들 | 참고 지도, WORLD "남쪽에 잘게 나뉜 영지들" | 초안. 경계는 고정 씨앗으로 나눴다 |
| 미지의 땅(마물의 영역): 서쪽과 북서쪽의 어두운 땅(마른 나무). 북서쪽 산맥이 북쪽 나라들과 가른다. 그렌츠슈타트가 바로 그 앞이다 | 참고 지도, WORLD "서쪽의 미개척지" | 초안 |
| 남서쪽 바다와 섬 5개(이름 없음) | 참고 지도의 왼쪽 아래 바다 | 초안 |
| 숲: 티엘과 동호 사이, 동호 동쪽, 남쪽 | 참고 지도 | 초안 |
| 다른 나라의 색 | 무역클로드 | 초안 |

- 구현할 때
  - 시안 3은 기호(작은 산, 모래 언덕, 풀포기, 나무, 마른 나무, 물가선)를 만드는 손이 가장 많이 든다(5장 표).
  - 온 세계를 칠하려면 나라 경계 다각형 데이터가 필요하다. 지금 게임은 도시 둘레 원판만 칠한다.
  - 지형과 나라 다각형은 `map.terrain`·`map.realms` 같은 데이터로 두고, 기호는 6장처럼 MultiMesh로 그린다(제안).

## Sources

[1] https://www.reddit.com/r/mapmaking/comments/5jji00/how_to_make_a_desert_texture_on_a_paper_and — r/mapmaking — How to make a desert texture on a paper and pencil map? (검색 요약만 확인)

[2] https://www.reddit.com/r/mapmaking/comments/5xzcat/drawing_a_desert — r/mapmaking — Drawing a desert (검색 요약만 확인)

[3] https://www.reddit.com/r/mapmaking/comments/12548rb/how_do_yall_draw_mountains — r/mapmaking — How do y'all draw mountains? (검색 요약만 확인)

[4] https://www.reddit.com/r/mapmaking/comments/1e4p769/how_can_i_make_the_mountains_look_better — r/mapmaking — How can I make the mountains look better? (검색 요약만 확인)

[5] https://www.reddit.com/r/inkarnate/comments/1b9dn7c/how_to_create_a_tundra_and_taiga_biome_on_a_world — r/inkarnate — How to create a tundra and taiga biome on a world map? (검색 요약만 확인)

[6] https://www.reddit.com/r/wonderdraft/comments/urflum/first_map_on_wonderdraft_how_do_i_paint_tundras — r/wonderdraft — First Map on Wonderdraft. How do I paint Tundras? (검색 요약만 확인)

[7] https://www.reddit.com/r/godot/comments/1xpi766/i_used_a_bunch_of_shaders_to_rework_my_map_before — r/godot — I used a bunch of shaders to rework my map (검색 요약만 확인)

[8] https://en.wikipedia.org/wiki/Hachure_map — Wikipedia — Hachure map

[9] https://adventuresinmapping.com/2017/12/05/hand-drawn-ish-coastal-effects — John Nelson, Adventures in Mapping — Hand-Drawn-ish Coastal Effects (2017)

[10] https://docs.godotengine.org/en/latest/tutorials/performance/using_multimesh.html — Godot 공식 문서 — Optimization using MultiMeshes

[11] https://raw.githubusercontent.com/mapbox/mapbox-agent-skills/main/skills/mapbox-cartography/SKILL.md — mapbox-agent-skills — mapbox-cartography SKILL.md (Hermes 카탈로그 community 스킬, 설치하지 않고 읽음)

[12] https://raw.githubusercontent.com/gamedev-skills/awesome-gamedev-agent-skills/main/skills/godot/godot-shaders/SKILL.md — awesome-gamedev-agent-skills — godot-shaders SKILL.md (설치하지 않고 읽음)

[13] https://raw.githubusercontent.com/Donchitos/Claude-Code-Game-Studios/HEAD/.claude/skills/map-systems/SKILL.md — Claude-Code-Game-Studios — map-systems SKILL.md (검색 요약만 확인)
