# Changelog

## [Unreleased]

### Added

- `TableReadout` — 보드 없는 게임이 화면에 보여야 할 것(시장·자원·점수·손패)을
  **데이터로** 만든다. UnityEngine 의존이 없어 에디터 밖에서 검증된다.
- `TableReadout.ToCommand` — `LegalMove` → `Command`. 둘은 이름이 대부분 같지만
  **같지 않다**: 말을 움직이는 세 규칙(`step`·`jump-capture`·`slide-adjacent-empty`)이
  전부 하나의 `"move"` 커맨드로 실려야 한다. 규칙 이름을 그대로 넘기면 대부분의
  게임에서 동작하다가 나머지에서 `UNKNOWN_COMMAND`로 죽는다.
- `TableReadoutView` — 그 판독을 그리고 합법수를 버튼으로 낸다. 버튼은 전부
  `Engine.LegalMoves`에서 오며 UI가 무엇이 가능한지 판단하지 않는다 (B2).
- 부트 스크립트가 보드 유무와 무관하게 판독 패널을 붙인다 — 보드 게임에서는
  점수판, 스플렌더에서는 그것이 게임 전부다.

### Fixed

- **연출 레이어가 숨은 정보를 그렸다.** `PieceSpawner`가 원본 `GameState`를 받아
  숨은 말의 칸이 화면에 남았다 — 상대가 읽을 수 있고 스크린샷으로도 새며, 그동안
  게임은 정상으로 보인다. `GameController.Rendered`가 `Engine.View()` 투영을 넘긴다.
  엔진 호출은 계속 정본 상태를 쓴다 — 시야는 렌더러용 투영이지 제2의 진실이 아니다.

- **키 순서 패리티.** JavaScript 객체는 정수형 키를 오름차순으로 먼저 열거하고 나머지를
  생성 순서로 돌려준다. `OrderedMap`은 삽입 순서만 지켰으므로, 말 id가 `"10"`·`"2"`처럼
  숫자인 정의에서 쌓인 노드의 `nodeToPiece` 승자가 갈렸다 — **두 엔진이 서로 다른 말을
  잡았다** (참조: `"10"`, 이식본: `"2"`). ECMAScript array-index 규칙을 구현했다.
- **`initialState` 유실.** 캠페인 carry-in이 `GameState`가 모델링하지 않은 키를 담고
  있으면 타입 왕복에서 조용히 사라졌다. 참조의 객체 스프레드는 그대로 보존한다.
  `[JsonExtensionData]`로 통과시킨다.
- **`pattern`의 `$` 의미 차이.** .NET의 `$`는 끝의 개행 앞에서도 매치되고 어떤
  RegexOptions로도 끌 수 없어, `"1.0.0\n"`을 런타임은 통과시키고 ajv는 거절했다.
  `$` → `\z`로 다시 쓴다 (이스케이프·문자 클래스 안의 `$`는 제외).

- 세 어셈블리 모두 `Newtonsoft.Json.dll`을 **명시적으로** 참조한다. `Livay.Runtime.Tests`는
  `overrideReferences: true`이면서 nunit만 나열해, 에디터에서 열자마자
  `CS0246: The type or namespace name 'Newtonsoft' could not be found`로 깨졌다.
  mono 하네스는 소스를 직접 컴파일하고 asmdef를 읽지 않으므로 이 결함을 볼 수 없다.

### Changed

- 개발 프로젝트에서 템플릿 패키지 6개를 제거. 락 파일에서 8개(전이 의존 2개 포함)가
  빠지고, `newtonsoft-json`을 요구하는 것이 이 패키지 하나가 됐다. 패키지 자체의
  의존은 바뀌지 않았다 — 소비자에게는 아무 영향이 없다.
- `unity: "6000.3"` — Unity 6.3 LTS(6000.3.20f1)로 확정.
- `com.unity.nuget.newtonsoft-json` 의존을 에디터가 실제로 해결한 **3.2.2**에 맞췄다
  (초안의 3.2.1은 추정값이었다).

## [0.2.0] — 2026-08-02

Loader의 나머지 반쪽. 0.1.0에서 "C# 등가물 없음"으로 남겨둔 스키마 검증을 채웠다.

### Added

- `JsonSchemaValidator` — 계약 스키마가 쓰는 키워드만 구현하고, **모르는 키워드를
  만나면 예외를 던진다.** 조용히 무시하는 검증기는 스키마가 엄격해질수록 계속
  "valid"를 보고하므로 없느니만 못하다.
  구현: `type` `properties` `required` `additionalProperties` `items` `enum` `const`
  `minimum` `minItems` `maxItems` `minProperties` `minLength` `pattern` `uniqueItems` `oneOf`.
- `DefinitionLoader.Validate` / `.Assert` — 계약 `validate.ts`와 같은 2단계 게이트
  (스키마 → 참조 무결성). 진단은 경로가 붙은 한 줄씩.
- `GameDefinitionSchema` — 계약에서 벤더링한 스키마 + 버전 스탬프. 런타임은 계약
  체크아웃 없이도 검증할 수 있어야 한다.
- `Tools~/sync-schema.py` — 재벤더링 스크립트. 스탬프가 계약 버전과 같은데 내용이
  다르면 거부한다.

### Changed

- `ConformanceRunner`가 정의를 `DefinitionLoader.Assert`로 읽는다. 참조 구현의
  하네스와 같아졌다 — 런타임이 로드를 거부할 픽스처는 재현된 것이 아니다.

### Verified

- 스키마 검증 등가성: 51개 픽스처를 무작위 변이시킨 **391개 정의**에 대해 계약의 ajv와
  대조 — **판정 불일치 0, 진단 문구 불일치 0**. 26종의 결함이 등장했고 구현한 모든
  키워드가 최소 한 번씩 발동했다.
- 정합성 스위트: 픽스처 51, 리플레이 50, 커맨드 401 — 드리프트 0 (변화 없음).
- 테스트 11개 통과 (정합성 5 + Loader 6).

### Repository

패키지 내용은 그대로지만 **저장소 구조가 바뀌었다.** 저장소 루트가 Unity 프로젝트가
되고 패키지는 `Packages/com.livay.runtime`에 임베드된다. 설치 URL에 `?path=`가 필요하다:

```
https://github.com/hs9147/liv_ay_runtime.git?path=Packages/com.livay.runtime
```

패키지만 있는 저장소는 에디터로 열 수 없어 Test Runner도 MCP도 붙지 않았다. 아직
릴리스 태그가 없으므로 이 변경으로 깨지는 소비자는 없다.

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
