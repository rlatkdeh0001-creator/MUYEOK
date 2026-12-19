# 도시 100곳 지도 — 추가 기획 요청 (Fable 5.2, 2026-12-19)

너는 MUYEOK(대항해시대식 교역을 육지로 옮긴 판타지 육상 교역 게임, Godot 4.6 .NET, 2D 쿼터뷰, 안드로이드 가로형)의 기획 검토자다. 한국어로, 쉬운 말로 쓴다.

## 상황
- 오늘 사용자와 세계 지도 초안을 다 만들었다. **구현은 내일**(코딩 봇 사용량이 그때 들어온다). 오늘은 **지금 지도 데이터 위에서 기획만** 더한다.
- 사용자 요청(원문): "구현은 안하지만 지금 지도에서는 만들수있잖아? fable5.2써서 더 추가할거있는지 추가기획해보라고하자"

## 먼저 읽을 것 (D:/project/muyeok-main)
1. `docs/production/research/WORLD_100_CITIES_FABLE_20261219.md` — 특히 맨 끝 "사용자 답" 1~9차가 최신 결정이다. 앞부분 초안과 다르면 사용자 답이 이긴다.
2. `docs/production/research/world-100-20261219/cities_draft.json` (+ 이름 덮어쓰기 `names_v2.json`, `names_v3.json`, 수도 `capitals.json`; 캉트=옛 보마르셰, 노데=옛 비드보르)
3. 지도 그림: `world-100-20261219/political_map.png`, `production_map.png`, `docs/production/research/terrain-tiles-20261219/tile_map.png`
4. `docs/production/DECISIONS.md`의 2026-12-18~19 줄, `docs/design/GOODS.md`, `docs/design/TRAVEL.md` 9장, `docs/design/WAR_CYCLE.md`, `docs/design/MONSTERS.md`, `docs/production/research/TERRAIN_TILES_20261219.md`, `docs/production/research/GATHERING_20261219.md`
5. `AGENTS.md`, `mistake.md`

## 할 일
지금 지도에 **더 넣으면 좋을 것**을 찾아 제안한다. 예시(이것만은 아님):
- 지역마다 교역할 이유가 충분한가: 품목 쏠림·빈 곳, 특산물 없는 나라, 가공품 재료가 너무 먼 곳 (숫자로 확인)
- 길·고개·나루·강 건너는 곳 같은 지도 지점, 교역 거점(큰 장터), 위험 구역
- 나라별 성격 한 줄(무엇을 팔고 무엇이 모자라나), 나라 사이 교역·갈등 축
- 마물의 땅 거점 3곳의 "마물의 ○○" 품목 등급표 초안(최고 등급 예: 마물의 용연향 = 고급 향료 — 사용자 확정)
- 채집물 스폰 지역(동·은·금), 사막 호수·북부 호수 둘레
- 외교 지도에 쓸 정보

## 규칙 (꼭 지킨다)
- **사용자가 이미 정한 것은 바꾸자고 하지 않는다.** 사용자가 준 분류·이름을 그대로 쓴다. 새 체계를 지어내지 않는다.
- 사용자가 일반적으로만 말한 것은 구체 규칙을 지어내지 말고 **질문**으로 남긴다.
- 네가 채운 숫자·이름은 모두 **"초안"**이라고 표시한다. 수치는 python으로 검산한다.
- 제안마다 **장단점과 추천**을 붙인다. 유사 게임(대항해시대, Patrician, Mount&Blade, EU 등) 근거가 있으면 짧게.
- 파일은 고치지 말고, 결과를 아래 파일 하나에만 쓴다. git 커밋·push 하지 않는다.

## 출력
`D:/project/muyeok-main/docs/production/research/WORLD_100_ADDON_FABLE_20261219.md`
1. 한 쪽 요약 (가장 중요한 제안 5개)
2. 제안 목록 (번호, 무엇·왜·근거 숫자·장단점·추천, "초안" 표시)
3. 사용자에게 물을 질문 (번호, 선택지 + 추천)
