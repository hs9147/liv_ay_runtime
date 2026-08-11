# 3·4 레이어 인계 — Physics & Rendering / Interaction & UI

> **대상:** Unity MCP가 붙은 로컬 세션. 1·2 레이어(Loader, Core Engine, 정합성 하네스)는
> 완료돼 있고, 3·4 레이어는 에디터에서 눈으로 봐야 검증되므로 여기서 이어받는다.
> **상위 사양:** `liv_ay_studio/docs/unity-runtime-impl-final-v1.1.md` §2·§4

---

## 1. 지금 있는 것

```
Packages/com.livay.runtime/
├── Runtime/Core/          Livay.Runtime          noEngineReferences: true
├── Runtime/Conformance/   Livay.Runtime.Conformance
└── Tests/Editor/          Livay.Runtime.Tests    (EditMode)
```

**검증된 상태** (Unity 밖 mono 하네스 + 계약 대조):

| 항목 | 결과 |
|---|---|
| Golden Replay 정합성 | 픽스처 51, 리플레이 50, 커맨드 401 — 드리프트 0 |
| Loader (스키마 + 참조) | 정의 51개, 결함 0 |
| 합법수 열거 | 451개 상태의 2855수가 TS 참조 구현과 순서까지 일치 |
| 스키마 검증 등가성 | 변이 391건에 대해 ajv와 판정·문구 불일치 0 |
| 난수열 | 시드 42에서 참조 구현과 동일 |

**이것이 회귀 게이트다.** 3·4 레이어 작업은 `Runtime/Core`를 건드릴 이유가 없고,
건드렸다면 그 자체가 신호다.

---

## 2. 넘지 말아야 할 경계 — 이게 제일 중요하다

사양 §2:

> **게임 상태를 바꾸는 유일한 경로는 커맨드 → Rules Engine이다.**
> 인터랙션 레이어는 입력을 커맨드로 변환해 제출할 뿐이고,
> 물리/렌더링 레이어는 확정된 상태를 연출할 뿐이다.

구체적으로:

- 연출 코드는 `GameState`를 **읽기 전용으로 취급한다.** 필드에 쓰지 않는다.
- `GameState.Clone()`은 **얕은 복사**다. 중첩 컬렉션(`Pieces`, `Resources`, `Hand`…)이
  원본과 **공유된다.** 연출 레이어가 그중 하나를 수정하면 엔진 상태가 오염되고,
  그 오염은 리플레이가 갈라질 때까지 안 보인다.
- 상태 변경은 오직 `Engine.ApplyCommand(def, state, cmd)` → 새 `GameState` 반환.
- 애니메이션이 진행 중이라고 상태를 유예하지 마라. 상태는 즉시 확정되고,
  연출이 뒤늦게 따라가는 구조다.

### 새 코드가 들어갈 자리

```
Runtime/Presentation/   Livay.Runtime.Presentation.asmdef   ← 새로 만든다
                        references: ["Livay.Runtime"], noEngineReferences: false
Runtime/Interaction/    Livay.Runtime.Interaction.asmdef    ← 새로 만든다
                        references: ["Livay.Runtime", "Livay.Runtime.Presentation"]
```

`Runtime/Livay.Runtime.asmdef`는 `Runtime/` 전체를 덮으므로, 하위 폴더에 자기 asmdef를
두지 않으면 Core에 UnityEngine 의존이 섞여 들어간다. **Core의 `noEngineReferences: true`는
장식이 아니라 정합성 스위트를 Unity 밖에서 돌릴 수 있게 하는 장치다.**

`Newtonsoft.Json`을 쓰는 어셈블리는 `precompiledReferences`에 `Newtonsoft.Json.dll`을
직접 나열해야 한다 (`overrideReferences: true`). 이걸 빠뜨려서 한 번 깨졌다.

---

## 3. 소비할 API

```csharp
// 로드 — Load는 검증하지 않는다. 바깥에서 온 정의는 반드시 Assert.
GameDefinition  DefinitionLoader.Assert(string json)        // 실패 시 EngineError("INVALID_DEFINITION")
ValidationResult DefinitionLoader.Validate(string json)     // 진단만

// 진행
GameState       Engine.CreateInitialState(GameDefinition def)
List<LegalMove> Engine.LegalMoves(GameDefinition def, GameState state)          // 현재 차례
List<LegalMove> Engine.LegalMovesFor(GameDefinition def, GameState state, string player)
GameState       Engine.ApplyCommand(GameDefinition def, GameState state, Command cmd)
string          Engine.ActivePlayer(GameDefinition def, GameState state)
List<string>    Engine.OrderOf(GameDefinition def, GameState state)

// 시야 — 숨은 정보가 있는 게임의 클라이언트는 이걸 그린다
GameState       Engine.View(GameDefinition def, GameState state, string viewer)

// 보드
Board           Board.Build(GameDefinition def, GameState state)
  List<string>    board.Nodes
  List<string>    board.Adjacent(string node)
  int[]           board.CoordOf(string node)   // nodeGraph에서는 null
  string          board.NodeAt(int x, int y)   // nodeGraph에서는 null
int             Board.Facing(GameDefinition def, string player)   // order[0] = +1
```

`LegalMove`가 들고 있는 것 중 UI가 쓸 것: `Rule`, `Piece`, `To`, `Captures`, `Chain`,
`Kind`, `Amount`, `Card`, `Resource`, `Index`, `Voter`, `Team`, `With`.

**하이라이트는 `LegalMoves()`로 만들어라.** 규칙을 UI에서 다시 구현하는 순간 B2 위반이고,
두 곳이 갈라진다.

---

## 4. 착수 순서

각 단계는 **눈으로 확인 가능한 산출물**로 끝난다. MCP의 스크린샷 도구를 쓰면 좋다.

### S1 — 레이아웃 모듈
`BoardDef` → 노드별 월드 좌표. `squareGrid`·`hex`는 `CoordOf`가 이미 좌표를 준다.
`nodeGraph`는 **좌표가 없다** (`CoordOf` → null) — 그래프에서 배치를 유도해야 한다.

- 검증: 51개 픽스처 정의 전부에 대해 ① 모든 노드가 좌표를 받는가 ② 겹치는 노드가 없는가
  ③ `Adjacent`인 두 노드가 화면에서도 가까운가. 앞의 둘은 EditMode 테스트로,
  셋째는 스크린샷으로.

> **결정됨(§7.1):** 그래프에서 결정론적으로 유도한다. Definition에 좌표를 넣으면 엔진
> 중립성이 깨지고(U2가 에셋 경로에 대해 내린 판단과 같은 문제), 같은 정의는 어느
> 클라이언트에서도 같은 배치가 나와야 리플레이 영상이 재현된다. BFS 링 배치로 구현.

### S2 — Addressables 스포너 + 공용 프리팹
Pawn / Dice / Card / Token / Tile. 논리 에셋 ID → Addressables 주소는 **런타임 내부
매핑 테이블**이다 (U2). Definition에 Unity 경로가 들어가면 안 된다.

- 검증: `tic-tac-toe`·`chess` 정의를 로드해 초기 상태의 말이 올바른 칸에 스폰되는지 스크린샷.
- 에셋 로드 실패 시 더미 교체 + 알림 (U6). Loader 검증이 1차 방어선이고 이건 2차다.

### S3 — 상태 → 시각 동기화
`GameState.Pieces`(pieceId → node)를 읽어 오브젝트 위치를 갱신. 오브젝트 풀링 포함.

- 검증: 계약의 리플레이를 재생하면서 각 스냅샷에서 보드가 기대대로인지.
  `Engine.Replay(def, commands)`가 스냅샷 배열을 준다 — 그걸 한 프레임씩 그리면
  **정합성 픽스처가 그대로 시각 회귀 테스트가 된다.**

### S4 — 입력 → 커맨드
Raycast → 말 선택 → `LegalMoves()`로 목적지 하이라이트 → 드래그·스냅 → 스냅 확정 시점에
`ApplyCommand`. 합법수 목록에 없는 드롭은 되돌린다.

- 검증: 사람이 체스 한 판. 그리고 불법 이동이 거부되는지.

### S5 — 주사위 연출 (U1)
**눈은 이미 `Engine`이 결정한다.** 물리는 굴러가는 연출을 하고, 정지 직전 확정된 눈이
위를 향하도록 회전을 보정한다. 물리 결과를 읽어 상태로 삼는 것은 금지.

- 검증: 같은 시드로 리플레이 → 매번 같은 눈. 저사양 옵션에서 물리를 꺼도 결과가 동일한지.

### S6 — DoD
사양 Phase 3b: **스플렌더가 Unity에서 구동.** 픽스처는 `splendor-mini`, `splendor-shuffled`.

스플렌더는 **보드가 없다** — 계약 픽스처 51개 중 18개가 그렇다. S2~S4는 노드 위의 말을
그리므로 이런 게임에서는 빈 화면이 나온다. `TableReadout`(데이터) + `TableReadoutView`
(그리기 + 합법수 버튼)가 그 구멍을 메운다. `BoardTestBoot`의 `Fixture`를
`splendor-mini`로 두면 판독 패널만으로 한 판이 진행된다.

---

## 5. 이 코드베이스 특유의 함정

- **`Board.Facing`**: `turn.order[0]`이 +y를 향하고 나머지는 −y. 카메라 각도와 보드 방향이
  여기 걸린다. 좌표계를 뒤집으면 `raceToGoal`·`farRank` 승리 조건과 화면이 어긋난다.
- **`squareGrid`의 원점**: `r0c0`이 y=0. 스튜디오 에디터는 **0행을 아래에 그린다.**
  Unity에서도 같게 맞춰야 작가가 본 것과 같은 판이 나온다.
- **정수만 쓴다.** 상태에 float가 들어가면 결정론이 깨진다(B4). 좌표 변환은 연출 레이어
  안에서만 float를 쓴다.
- **`kindVisibility`·`hidden`·`handVisibility`**: 숨은 정보가 있는 게임은 `View()`가
  redact한 상태를 그려야 한다. 원본 `GameState`를 그리면 정보가 새고, 그건 화면에
  나올 때까지 안 보인다.
  → `GameController.Rendered`가 이 투영을 담당한다. 렌더러는 그것만 받고, 엔진 호출은
  계속 `State`를 쓴다. `Viewer`가 비어 있으면 전부 보이며, 그건 한 화면 핫시트에서만
  옳다.
- **`chained`**: 연쇄 포획 중에는 턴이 넘어가지 않고 그 말에 묶인다. 턴 표시 UI가
  `ActivePlayer`만 보면 틀린다.
- **`phases`·`apLeft`**: 한 플레이어가 연속으로 여러 번 두는 게임이 있다.

---

## 6. 회귀 게이트

작업 중 수시로:

```
Test Runner → EditMode → Livay.Runtime.Tests   (34개)
```

**회색(Ignore)이면 통과가 아니다** — `liv_ay_contract`를 못 찾은 것이다.
이 저장소와 나란히 체크아웃하거나 `LIVAY_FIXTURES`를 걸어라.

Unity 없이 돌리려면 (CI·빠른 확인):

```sh
P=Packages/com.livay.runtime
mcs -langversion:7.2 -out:conformance.exe -r:Newtonsoft.Json.dll \
    $P/Runtime/Core/*.cs $P/Runtime/Core/Schema/*.cs $P/Runtime/Conformance/*.cs \
    "$P/Tools~/ConformanceCli/Program.cs"
LIVAY_FIXTURES=../liv_ay_contract/fixtures mono conformance.exe
```

---

## 7. 결정 기록

미결 3건을 권고안대로 종결했다. 각 항목에 **뒤집는 조건**을 같이 적어 둔다 —
근거 없이 되돌리지 말고, 조건이 실제로 발생했는지부터 확인하라.

### 7.1 nodeGraph 배치 — 그래프에서 결정론적으로 유도한다 *(구현 완료)*

Definition에는 좌표를 넣지 않는다. `BoardLayout`의 BFS 링 배치가 위상만 보고 좌표를
만든다. 같은 정의는 어느 클라이언트에서도 같은 배치를 내므로 리플레이 영상이 재현된다.
§4 S1의 ⚠는 이것으로 닫힌다.

검증: `LayoutTests`가 **보드를 가진 픽스처 정의 전부**에 대해 ① 모든 노드가 좌표를 받고
② 두 노드가 겹치지 않음을 확인한다. ③(인접 노드가 화면에서도 가까운가)은 스크린샷 기준.

### 7.2 Track — 계약에 `track` 타입을 추가하지 않는다

`BoardDef`는 `nodeGraph` / `hex` / `squareGrid` 셋으로 남는다. U5의 Linear/Circular
Track은 `nodeGraph`로 표현하고, 링으로 **보이게** 하는 것은 `BoardLayout`의 몫이다.

근거: **링 배치는 위상이 아니라 그리기 방식의 문제다.** 트랙의 규칙적 의미는 이미
인접 관계로 전부 표현되므로 전용 타입을 넣어도 엔진이 새로 할 수 있는 일이 없고,
계약·TS 참조·C# 포팅·픽스처 네 곳이 동시에 늘어난다. 7.1이 배치를 이미 결정론적으로
유도하니 연출 쪽 비용도 없다.

**뒤집는 조건:** 규칙이 트랙 위의 *거리·방향*을 봐야 하는 메커닉(“N칸 전진”, 역주행 금지,
한 바퀴 판정)이 필요해질 때. 그건 그리기가 아니라 위상이므로 계약으로 올라가야 한다.
순서는 이 절 끝의 U3 그대로.

### 7.3 에셋 매핑 테이블 — 프레젠테이션 레이어의 ScriptableObject, 게임 패키지에 동봉

**형식:** `PieceKindMap`이 이미 그 형태다 — `List<Entry> { string KindId; AssetReferenceGameObject PrefabRef; }`
와 `FallbackPrefab`. 키가 문자열이므로 카드·주사위·토큰·타일의 논리 ID도 같은 모양으로
덮인다. 자산 종류마다 새 타입을 만들지 않는다.

**위치:** 코드는 `Runtime/Presentation`, 맵 에셋은 **게임당 하나를 Addressables 자산으로
게임 패키지 안에** 둔다. 앱 빌드에 구우면 CDN으로 새 게임을 받아도 매핑이 따라오지
않는다(U6).

JSON 곁다리 파일이 아니라 ScriptableObject인 이유: `AssetReference`는 빌드 시점에 참조
유효성과 의존성이 검사된다. 주소를 그냥 문자열로 들고 있으면 그 검사가 전부 런타임
실패로 밀린다 — U6의 더미 교체는 2차 방어선이지 1차가 아니다.

Definition에는 여전히 **논리 ID만** 들어간다(U2). 이건 협상 대상이 아니다.

**아직 안 한 것:** 맵 에셋을 게임 패키지에서 주소로 로드하는 경로. 지금은 씬에서
인스펙터로 꽂는다. 게임 패키지·CDN 작업(U6)을 시작할 때 함께 한다.

---

새 메커닉이 필요해지면 순서는 항상 이렇다:
**계약에 범용 프리미티브로 제안 → TS 참조 엔진 반영 → 픽스처 추가 → 여기 구현** (U3).
Unity 쪽에서 규칙 의미론을 확장·변형하지 않는다.
