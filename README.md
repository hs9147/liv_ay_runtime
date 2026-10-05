# liv_ay_runtime

**Unity 프로젝트이자 UPM 패키지 저장소.** 저장소 루트를 Unity 에디터로 그대로 열면
되고, 배포 대상인 패키지는 `Packages/com.livay.runtime`에 임베드돼 있다.

```
liv_ay_runtime/
├── Assets/                          비어 있음 — 코드는 전부 패키지 안에 있다
├── Packages/
│   ├── manifest.json                외부 의존성 + testables
│   └── com.livay.runtime/           ← 배포되는 패키지 (README는 여기)
│       ├── Runtime/                 엔진 + 정합성 하네스
│       ├── Tests/Editor/            EditMode 테스트
│       └── Tools~/                  Unity가 무시하는 스크립트 (CLI, 스키마 동기화)
└── ProjectSettings/                 첫 오픈 시 에디터가 생성
```

호스트 프로젝트가 저장소 안에 있는 이유: 패키지만 있는 저장소는 에디터로 열 수 없어
Test Runner도 MCP도 붙지 않는다. 그러면 개발자·에이전트가 각자 프로젝트를 만들어야
하고, 그 설정은 재현되지 않는다. 방금 조사한 Unity MCP 구현들도 같은 구조다
(`?path=/MCPForUnity`, `?path=/Unity-MCP-Plugin/Assets/root`).

## 소비자 설치

```
https://github.com/hs9147/liv_ay_runtime.git?path=Packages/com.livay.runtime
```

`?path=` 없이는 이 저장소 전체(프로젝트)를 패키지로 읽으려 해서 실패한다.

## 개발자

1. 저장소 루트를 Unity Hub에서 프로젝트로 연다.
2. `liv_ay_contract`를 이 저장소와 **나란히** 체크아웃한다 (정합성 픽스처를 거기서 직접
   읽는다). 다른 위치라면 `LIVAY_FIXTURES` 환경변수로 지정한다.
3. Test Runner → EditMode → `Livay.Runtime.Tests` 실행.

패키지 자체 문서는 [`Packages/com.livay.runtime/README.md`](Packages/com.livay.runtime/README.md).

3·4 레이어(연출·입력) 착수는 [`docs/layer-3-4-handover.md`](docs/layer-3-4-handover.md) —
에디터에서만 검증되는 작업이라 Unity MCP가 붙은 세션이 이어받는다.

## 에디터 버전

```
ProjectSettings/ProjectVersion.txt   6000.3.20f1 (Unity 6.3 LTS)
```

에디터가 실제로 해결한 버전이 `Packages/packages-lock.json`에 고정돼 있다 — 내가
초안에서 추정했던 값이 아니라 이쪽이 사실이다.

| 패키지 | 해결된 버전 |
|---|---|
| `com.unity.nuget.newtonsoft-json` | 3.2.2 |
| `com.unity.test-framework` | 1.6.0 |
| `com.livay.runtime` | `file:com.livay.runtime` (임베드 인식됨) |

프로젝트 템플릿이 딸려 보낸 패키지 6개(`ai.navigation` · `analytics` · `collab-proxy` ·
`purchasing` · `timeline` · `xr.legacyinputhelpers`)는 아무것도 요구하지 않아 제거했다.
`services.core` · `services.analytics`가 따라 나가면서 **`newtonsoft-json`을 요구하는 것이
`com.livay.runtime` 하나로 정리됐다** — 의존이 왜 있는지가 그래프에 그대로 보인다.
`ide.rider` · `ide.visualstudio`는 코드 내비게이션용이라 남겼다.
# Studio draft WebGL bridge

`GameBridge.LaunchDraft` accepts a Game Definition JSON string, validates it with
`DefinitionLoader.Assert`, and runs the existing engine and presentation without
publishing or fetching a package. This author hotseat view includes hidden
information and uses primitive pieces when no published asset map exists.

WebGL dispatches `livay-runtime` DOM events (`ready`, `error`, `quit`) through
`Assets/Plugins/WebGL/StudioBridge.jslib`. The Studio host sends drafts only after
Unity creation, waits for the actual ready signal, and quits on teardown.

Build with Unity 6000.3.20f1 and its WebGL module:

```
Unity -batchmode -quit -projectPath . -buildTarget WebGL -executeMethod LivayBuild.WebGLPlayer
```

Then run `npm run unity:import -- ../liv_ay_runtime/build/WebGL` in the Studio
checkout before its build/deploy. Unity output is not committed. Source changes
alone do not produce the WebGL binary. `node --test tests/studio-bridge.test.cjs`
verifies the JavaScript event bridge; it does not compile C# or build Unity.

The integrated boot path keeps one `DraftBoot` and one WebGL event plugin.
`DraftBoot.Initialize` uses only synchronous primitive spawning so validation,
engine, and presentation exceptions reach `GameBridge` immediately. A failed
draft is removed before an error event; replacing a game disables its old root
before Unity's deferred destruction, preventing reuse of its camera.

`DraftBridgeTests` covers same-frame replacement, draft-owned camera cleanup,
boardless presentation, playable track moves, invalid input, and quit. Studio's
author view intentionally includes hidden information; this is not a player
authorization path.

Integration verification (2026-10-05, Unity 6000.3.20f1): the expanded draft
lifecycle test passed through Unity MCP; the full EditMode batch XML reports
56 passed, 0 failed, 0 skipped (39.81 s). The Node event-bridge test also passes.
The WebGL build reports `Succeeded` (1:53.31); its 60 error/20 warning counters
include repeated editor MCP connection-refused diagnostics during batchmode,
so this is not a zero-diagnostic build. The generated player was independently
checked in a browser with the real Studio host: tic-tac-toe placement and turn
change, ludo-mini roll/trackMove and turn change, and boardless splendor-mini.
