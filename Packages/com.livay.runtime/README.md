# liv_ay_runtime

Game Definition 실행 런타임의 **C# 구현**. 서비스가 아니라 사용자 Unity 프로젝트에
임포트되는 **UPM 패키지**다 (studio-final-spec v1.3 D10, repo-operations-final §2).

```
com.livay.runtime  ·  com.unity.nuget.newtonsoft-json 3.2.1
```

```
https://github.com/hs9147/liv_ay_runtime.git?path=Packages/com.livay.runtime
```

이 패키지는 저장소 루트의 Unity 프로젝트에 임베드돼 있다 — 저장소 구조는
[루트 README](../../README.md) 참조.

## 이 저장소가 소유하지 않는 것

규칙의 **의미론은 `liv_ay_contract`가 소유한다** (U3). 이 저장소는 그 스펙의 두 번째
구현체일 뿐이다.

- 여기서 규칙을 편의상 확장·변형하지 않는다.
- 새 메커닉이 필요하면 순서는 항상 이렇다:
  계약 저장소에 **범용 프리미티브로 제안 → TS 참조 엔진 반영 → 픽스처 추가 → 여기 구현**.
- 완료 기준은 "테스트베드가 돌아간다"가 아니라 **Golden Replay 정합성 스위트 전체 통과**다.

## 현재 구현 범위

| 레이어 | 상태 |
|---|---|
| 1. Input — Definition 파서 + Loader 검증 (스키마 + 참조) | ✅ `DefinitionLoader`, `JsonSchemaValidator` |
| 2. Core Engine — 규칙 엔진 (정본 상태) | ✅ `Engine`, `Primitives`, `Board`, `Rng` |
| 2. 정합성 하네스 | ✅ `ConformanceRunner` (+ `Tools~/ConformanceCli`) |
| 3. Physics & Rendering — Addressables 스포너, 레이아웃, 주사위 연출 | ⬜ 미착수 |
| 4. Interaction & UI — 레이캐스트, 동적 캔버스, 카메라 | ⬜ 미착수 |

3·4 레이어는 Unity 에디터 없이는 작성해도 검증할 수 없으므로 착수하지 않았다.
`unity-runtime-impl-final-v1.1.md` §2의 상태/연출 경계는 이미 코드로 지켜지고 있다 —
**Core 어셈블리는 `noEngineReferences: true`이고 UnityEngine에 전혀 의존하지 않는다.**
그래서 이 엔진은 Unity 밖에서도 그대로 돌고, 정합성 스위트를 Editor 라이선스 없이
CI에서 돌릴 수 있다.

미구현으로 남긴 것 중 명시할 것:

- 물리 주사위 연출 (U1: 눈은 이미 시드 RNG가 결정한다. 남은 것은 착지 보정뿐이다).

## Loader 게이트

계약의 `assertDefinition`과 같은 두 단계다 — **스키마 → 참조 무결성**.

```csharp
var result = DefinitionLoader.Validate(json);   // 진단만
GameDefinition def = DefinitionLoader.Assert(json);  // 통과 못 하면 INVALID_DEFINITION
```

`JsonSchemaValidator`는 범용 JSON Schema 구현이 **아니다.** 계약 스키마가 실제로 쓰는
키워드만 구현하고, **모르는 키워드를 만나면 건너뛰지 않고 예외를 던진다.** 이게 이
설계의 핵심이다 — 조용히 무시하는 검증기는 스키마가 엄격해질수록 계속 "valid"를
보고하게 되고, 그러면 런타임이 계약은 거절하는 정의를 받아들이면서 일치한다고 주장한다.

### 벤더링된 스키마

픽스처와 달리 **스키마는 벤더링한다.** 런타임은 계약 체크아웃 없이도 정의를 검증할 수
있어야 하기 때문이다 (repo-operations-final §3.4의 패턴: 소비자는 **좌표**를 고정한다).

```sh
python3 Packages/com.livay.runtime/Tools~/sync-schema.py ../liv_ay_contract
```

스탬프된 버전이 계약과 같은데 내용이 다르면 **재벤더링을 거부한다** — 계약이 버전을 안
올리고 스키마를 바꿨다는 뜻이고, 그걸 조용히 흡수하면 소비자가 자기가 무엇을
받아들이는지에 대해 거짓말을 시작한다. 계약이 옆에 있으면 테스트가 사본의 드리프트를
잡는다.

## 정합성 스위트 실행

픽스처는 **계약 저장소에서 직접 읽는다.** 이 저장소로 복사하지 않는다 — 벤더링한 사본은
두 구현이 서로가 아니라 자기 자신과 일치하기 시작하는 지점이다.

### Unity 안에서

저장소 루트를 프로젝트로 열고 Test Runner → EditMode → `Livay.Runtime.Tests`.
계약이 옆에 체크아웃돼 있지 않으면 `Assert.Ignore`로 건너뛴다 — 없는 것을 통과로
보고하지 않으므로, 초록이 아니라 회색이 나오면 픽스처를 못 찾은 것이다.

### Unity 없이 (CI)

저장소 루트에서:

```sh
P=Packages/com.livay.runtime
mcs -langversion:7.2 -out:conformance.exe -r:Newtonsoft.Json.dll \
    $P/Runtime/Core/*.cs $P/Runtime/Core/Schema/*.cs $P/Runtime/Conformance/*.cs \
    "$P/Tools~/ConformanceCli/Program.cs"
LIVAY_FIXTURES=../liv_ay_contract/fixtures mono conformance.exe
```

### 테스트는 어셈블리를 나눠서 빌드해야 한다

위 명령은 소스를 **한 어셈블리로** 묶는다. 정합성 확인에는 충분하지만, 그러면
`internal` 접근과 asmdef 참조 누락 같은 **어셈블리 경계 문제가 보이지 않는다.**
실제로 그 사각지대에서 두 번 깨졌다 — `precompiledReferences`에 Newtonsoft를
빠뜨린 것, 그리고 테스트가 `internal` 헬퍼를 호출한 것. 둘 다 에디터에서야 드러났다.

Unity와 같은 경계로 빌드하려면:

```sh
mcs -langversion:7.2 -target:library -out:Livay.Runtime.dll -r:Newtonsoft.Json.dll \
    $P/Runtime/Core/*.cs $P/Runtime/Core/Schema/*.cs
mcs -langversion:7.2 -target:library -out:Livay.Runtime.Conformance.dll \
    -r:Newtonsoft.Json.dll -r:Livay.Runtime.dll $P/Runtime/Conformance/*.cs
mcs -langversion:7.2 -out:Livay.Runtime.Tests.exe -r:Newtonsoft.Json.dll \
    -r:Livay.Runtime.dll -r:Livay.Runtime.Conformance.dll \
    -r:nunit.framework.dll -r:nunitlite.dll \
    $P/Tests/Editor/ConformanceTests.cs $P/Tests/Editor/LoaderTests.cs \
    $P/Tests/Editor/PortParityTests.cs Runner.cs
```

`LayoutTests`는 `BoardLayout`을 통해 UnityEngine에 의존하므로 여기 들어가지 않는다 —
에디터에서만 돈다.

```
Golden Replay conformance — protocol 1.0.0
  fixtures 51, replays 50, commands 401
  no drift
Loader validation (schema 1.1.0) — 51 definitions, 0 fault(s)
```

드리프트가 있으면 종료 코드 1과 함께 어긋난 스냅샷의 양쪽을 출력한다.

> CI 워크플로는 아직 없다. 계약 저장소를 체크아웃할 크로스-레포 토큰이 필요하고,
> 그것 없이 항상 실패하는 워크플로를 넣는 것보다 명령을 문서화해 두는 편이 낫다.

## 결정론 (B4)

리플레이·저장·네트워크 동기화가 전부 여기에 달려 있다.

- 모든 난수는 `Rng`(mulberry32)에서 나온다. 벽시계 없음, 부동소수 없음.
- **물리는 결과를 정하지 않는다** (U1). 주사위 눈은 엔진이 먼저 결정하고, 연출은 그
  결정된 눈이 위를 향하도록 착지를 보정할 뿐이다.
- 열거 순서는 안정적이다: 맵은 삽입 순서를 유지하는 `OrderedMap`이고, 문자열 비교는
  전부 서수(ordinal)다. 문화권 인식 비교는 기기마다 다른 수순을 만든다.
- 상태 직렬화는 **키의 존재 여부까지** 참조 구현과 일치해야 한다. 값이 null인 키는
  키가 없는 것과 다르다 — 참조 엔진의 `proposedTeam = undefined` 버그를 잡아낸 규칙이다.

## 참고

- 시스템 사양: `liv_ay_studio/docs/boardgame-runtime-final-v1.1.md`
- Unity 구현 설계: `liv_ay_studio/docs/unity-runtime-impl-final-v1.1.md`
- 하네스 계약: `liv_ay_contract/docs/conformance-suite-v1.0.md`

## 알려진 사항

`.meta` 파일과 `ProjectSettings/`는 커밋돼 있지 않다. Unity가 첫 오픈 시 생성하므로
동작에는 문제가 없지만, GUID와 에디터 버전을 고정하려면 한 번 연 뒤 그 결과를
커밋해야 한다.
