# Changelog

## [0.1.0] — 2026-08-02

첫 릴리스. Unity Runtime의 1·2 레이어(Input / Core Engine)와 정합성 하네스.

### Added

- `Engine` — 계약 `engine/engine.ts`의 C# 구현. 이동/배치/획득/구매/입찰/거래/굴림/
  보류/드로우/플레이/투표/제안/승인/시퀀스/패스 전 규칙, 왕수 안전 필터, 강제 포획,
  연쇄 포획, 계급 비교 포획, 경매, 라운드 경계(생산·리콜·핸드 회전·주사위 재굴림).
- `Primitives` — 승리 프리미티브 라이브러리 (axis F/J).
- `Board` — squareGrid / nodeGraph / hex 세 토폴로지.
- `Rng` — mulberry32. 참조 구현과 동일한 난수열 (B4).
- `DefinitionLoader` — Definition 파싱 + 참조 무결성 검사 (계약 `references.ts` 이식).
- `ConformanceRunner` + `Tools~/ConformanceCli` — Golden Replay 정합성 스위트를
  Unity 안팎에서 실행. 프로토콜 1.0.0.
- `OrderedMap` — 삽입 순서를 유지하는 맵. 참조 구현이 객체 키 순서에 의존하는
  지점(스택된 말의 `nodeToPiece`)에서 조용히 갈라지지 않게 한다.

### Verified

- 정합성 스위트: 픽스처 51, 리플레이 50, 커맨드 401 — **드리프트 0**.
- Loader 참조 검사: 정의 51개, 미해결 참조 0.
- 합법수 열거: 451개 상태에서 2855개 합법수가 참조 구현과 **순서까지 일치**.
- 난수열: 시드 42에서 참조 구현과 동일.
