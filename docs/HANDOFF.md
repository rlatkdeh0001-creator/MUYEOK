# HANDOFF — 개발 현황 및 인계

봇이 재시작하거나 컨텍스트가 압축된 뒤에도 바로 이어서 일할 수 있게 남기는 문서다. **최신 상태만 짧게** 적고, 지난 내용은 요약해서 줄인다.
결정 기록은 [production/DECISIONS.md](production/DECISIONS.md)에, 문서 목차는 [README.md](README.md)에 있다.

## 현재 상태 (2026-12-04)
- 단계: **기획**. 코드는 아직 없다.
- 문서: 기획서 하나로 쓰던 것을 시스템별 문서(`docs/design/*.md`)로 나눴다. 옛 기획서는 `docs/_old/`에 남겨 뒀다.
- 기술: Godot 4.6.3 .NET + .NET SDK 10 (`D:/tools/`). C#은 시뮬레이션 코어, GDScript는 씬과 UI를 맡는다 → [design/TECH.md](design/TECH.md)
- 참고 지도: `assets/reference/world_map_v0.png`

## 다음 작업
1. 미정인 "나이·후계"와 "소비지 가격 차별화"를 정한다 → `design/GROWTH.md`, `design/ECONOMY.md`
2. P0 작업 지시서를 쓴다 (`docs/templates/INSTRUCTION_TEMPLATE.md` 사용, 근거: `design/ECONOMY.md` 4장, `balance-data/p0_economy.json`). 구현 봇이 생기면 넘긴다

## 최근 완료
- P0 도시 5곳(독일 지명)과 품목 6종, 가격 공식 초안 확정. `tools/p0_econ_check.py`로 검산 완료 (`artifacts/p0-econ-check-20261204/`)
