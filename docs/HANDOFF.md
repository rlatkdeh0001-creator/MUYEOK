# HANDOFF — 개발 현황 및 인계

봇이 재시작하거나 컨텍스트가 압축된 뒤에도 바로 이어서 일할 수 있게 남기는 문서다. **최신 상태만 짧게** 적고, 지난 내용은 요약해서 줄인다.
결정 기록은 [production/DECISIONS.md](production/DECISIONS.md)에, 문서 목차는 [README.md](README.md)에 있다.

## 현재 상태 (2026-12-04)
- 단계: **P0 경제 프로토타입 구현·검증 완료 (feature 브랜치)**. main에는 아직 병합하지 않았다.
- 문서: 기획서 하나로 쓰던 것을 시스템별 문서(`docs/design/*.md`)로 나눴다. 옛 기획서는 `docs/_old/`에 남겨 뒀다.
- 기술: Godot 4.6.3 .NET + .NET SDK 10 (`D:/tools/`). C#은 시뮬레이션 코어, GDScript는 씬과 UI를 맡는다 → [design/TECH.md](design/TECH.md)
- 참고 지도: `assets/reference/world_map_v0.png`

## 다음 작업
1. 미정 항목 결정: 전쟁 결과와 보상 범위(WAR_CYCLE), 식료품 손해 방지 방식 A/B(ECONOMY)
2. **P0 기획 검수 및 재미 평가**: 브랜치 `feature/p0-economy` · [실행 명령과 검증 결과](../artifacts/p0-econ-sim-20261204/RESULT.md)

## 최근 완료
- 품목 분류 체계(GOODS), 번영과 전쟁 사이클(WAR_CYCLE), 해외 교역(FOREIGN), 교역 스킬과 후계(GROWTH) 문서화
- 검산 스크립트에 식료품 규칙 점검 [5] 추가. 가격 공식만으로는 규칙이 깨질 수 있어서 별도 장치가 필요함을 확인
- P0 도시 5곳(독일 지명)과 품목 6종, 가격 공식 초안 확정. `tools/p0_econ_check.py`로 검산 완료 (`artifacts/p0-econ-check-20261204/`)
