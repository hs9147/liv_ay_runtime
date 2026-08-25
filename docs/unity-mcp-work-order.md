# Unity MCP 세션 작업 지시

> **대상:** Unity 에디터 + Unity MCP가 붙어 있는 세션.
> **전제:** 이 컨테이너에는 Unity가 없다. 여기 있는 것은 **에디터가 있어야만 확인되거나
> 만들어지는 일들**이다.
> **작업 브랜치:** `claude/liv-ay-platform-spec-qninux`. 머지는 총괄 지시로만.

기준 커밋: runtime `main` = `718c1c0`.

---

## 지키는 선 (작업 중 계속 유효)

- **규칙 의미론을 Unity에서 만들지 않는다** (U3/B2). 새 메커닉이 필요하면 순서는
  계약 → TS 참조 엔진 → 픽스처 → 여기 구현이다.
- **합법수를 UI에서 다시 계산하지 않는다.** `GameController.LegalMoves()`를 쓴다.
- **Definition에 Unity 경로를 넣지 않는다** (U2). 논리 ID만 들어간다.
- **물리가 주사위 눈을 정하지 않는다** (U1).
- **JSON은 Newtonsoft.Json으로 다룬다** (U8/D10). `JsonUtility`는 기각된 선택지다.
- 숨은 정보가 있는 게임은 `GameController.Rendered`를 그린다. `State`를 그리면 샌다.

---

## 1차 (완료 기록)

| 항목 | 상태 | 근거 |
|---|---|---|
| S-A 에디터 회귀 | ✅ | EditMode **45/45**, 에디터 직접 실행 (`8a9b68d`). 같은 커밋에 Unity가 생성한 `.meta`가 들어와 새 어셈블리 `Livay.Runtime.Package`가 실제로 임포트됐음이 확인된다. |
| S-B 투표 게임 화면 | ✅ | `avalon-mini`·`mafia-mini` 0버튼 구간 없음, `chess`에 상대 말 혼입 없음 (`8a9b68d`). |
| S-C NetworkBoot 실 fetch | ⏭ | 미실시. **실제 HTTP는 아직 한 번도 안 돌았다** — 2차 F2와 함께 한다. |
| S-D 에셋 맵 로드 | ⚠️ | 커밋됐으나 항상 실패 경로였다 — F1에서 코드는 고쳐졌고 화면 확인이 남았다. |
| S-E UaaL 브리지 | ▶ | `GameBridge` + iOS/Android 플러그인 + `Bootstrap` 씬 착수 (`0ac8a8d`·`59778c7`·`0d57d8f`). |

컨테이너 쪽 재현: 어셈블리 분리 빌드 **43/43 통과**(나머지 2개는 에디터 전용
`LayoutTests`). `.gitignore` 변경으로 NuGet 바이너리가 딸려 들어오지 않은 것도 확인.

---

## 2차 — 검증 완료 (F1·F2 부분, F3 간접 확인)

세 건 모두 **"게임이 안 뜬 이유를 알 수 없다"**는 같은 증상으로 모인다.

**`849ad8a`에서 F1·F2·F3의 코드가 전부 들어갔다.** 아래는 그 뒤 에디터에서 실제로 돌려
확인한 결과다.

### F1. KindMap 주소가 아무 데서도 맞지 않았다 *(S-D를 실제로 동작시키는 일)* — 검증됨

무엇이 문제였나: 카탈로그에 등록된 주소는 `livay/kindmap/default` 하나인데 `NetworkBoot`는
`livay/kindmap/{GameId}`를 요청했다. 실제 game id로는 **언제나 로드 실패 → 더미 캡슐**이고,
등록된 `default`는 아무도 요청하지 않았다. S-D의 검증 조건 중 "프리팹이 서는 경우"가
발생할 수 없는 배선이었다.

고쳐진 것: 게임별 주소 실패 시 `default`로 한 번 더 떨어지고, 둘 다 실패해야 더미 +
경고(U6). 경고 문구가 세 갈래로 갈려 **폴백과 더미가 로그에서 구분된다.**

**검증 결과** (`WaitForCompletion` 동기 API로 에디터에서 직접 실행):
- 등록된 주소: `livay/piece/{pawn,dice,card,token,tile}`, `livay/kindmap/default`.
  게임별 맵은 아무것도 등록돼 있지 않다(당연히 — 아직 아무도 발행한 적 없다).
- `livay/kindmap/some-game-id` → **FAIL** (예상대로. `InvalidKeyException`)
- `livay/kindmap/default` → **OK**: `PieceKindMap` (entries=5, `FallbackPrefab`=pawn
  프리팹, GUID `4e24f1b77721e48f188ce1eeb0477829`)
- 폴백 분기 시뮬레이션: "falling back to default" 경고 → `Fallback OK: PieceKindMap,
  entries=5`

**남은 것:** ③ 카탈로그를 완전히 비운 상태(더미 캡슐 + 경고)는 아직 화면으로 안 봤다 —
지금 그룹을 비우면 `default`도 같이 사라지므로 별도 시나리오로 다뤄야 한다.

### F2. 거절 사유가 30초 타임아웃으로 뭉개진다 *(S-C를 겸한다)* — 플러밍 검증됨, 실사용자 케이스 일부 남음

고쳐진 것: `NetworkBoot.OnFailure`가 fetch 실패 즉시 호출되고, `GameBridge`가 그 사유를
`{"type":"error"}`에 싣는다. 타임아웃은 정말로 응답이 없을 때만 남는다.

**배포본 확인**(DEV_SETUP §7-7): `liv-ay-universe-api`
(`https://liv-ay-universe-api-piif6kysvq-uc.a.run.app`) `/health` 200, 인증 없이
`/api/v1/boardgames/{id}` 호출 시 422(필드 누락) — 낡은 리비전 404는 아니다.

**막혔던 지점과 원인**: 처음엔 `LaunchGame` 호출 뒤 아무리 기다려도 `SendToFlutter` 로그가
안 나왔다. 원인은 F2 코드가 아니라 **에디터 상태**였다 — Unity MCP로 Play mode에
진입시키면 에디터 창이 포커스를 받지 않고, `Application.runInBackground`가 기본값
`false`라 게임 루프가 `frameCount=1`에서 멈춘다(코루틴이 아예 진행되지 않음). 동기
`UnityWebRequest`는 그와 무관하게 0.2~0.3초에 정상 응답했다 — 즉 HTTP 자체는 처음부터
문제없었다. `Application.runInBackground = true`로 설정하자 큐에 쌓여 있던 코루틴이 즉시
흘러 결과가 나왔다.

**검증 결과** (같은 배포본, 실제 fetch):

| 넣은 값 | 서버 응답 | `SendToFlutter` 페이로드 | 소요 시간 |
|---|---|---|---|
| `authToken` 비움 | 422 | `{"type":"error","message":"fetch failed (422): HTTP/1.1 422 Unprocessable Entity"}` | ~0.37초 |
| `authToken`에 임의 문자열(`invalid_token_abc123`) | 401 | `{"type":"error","message":"fetch failed (401): HTTP/1.1 401 Unauthorized"}` | 0.270초 |

두 경우 다 **30초를 전혀 기다리지 않고**, 서로 다른 사유가 `NetworkBoot` 로그와
`GameBridge.SendToFlutter` 양쪽에 즉시 찍혔다. `OnFailure` 배선 자체는 완성됐다.

**남은 것 — 막힌 지점 그대로**: "없는 `GameId`"와 "남의 비공개 게임" 두 시나리오는
**유효한 Firebase ID 토큰이 있어야** 서버가 401이 아니라 404 `STUDIO_BOARDGAME_NOT_PUBLISHED`
를 돌려준다(§7-6). 이 세션에는 그 토큰 발급 경로(Firebase 웹 API 키 + 테스트 계정 로그인)가
없어 두 경우를 못 돌렸다 — HTTP 코드가 다르니 사유 문자열도 401과는 구분될 것이 거의
확실하지만, **추정이지 측정이 아니다.** 다음 세션에서 §7-5의 `identitytoolkit` REST로
ID 토큰을 발급받아 이어서 돌려야 한다.

알려진 한계(재확인): `OnFailure`는 fetch 실패에만 걸린다. 정의를 받은 뒤 스폰 단계에서
나는 문제는 여전히 30초 타임아웃이다.

### F3. 이벤트 JSON을 문자열 접합으로 만들었다 — 간접 확인

무엇이 문제였나: `e.Message`·`Def.Id`를 이스케이프 없이 JSON에 끼워 넣어, 따옴표나
역슬래시가 섞이면 Flutter 쪽 파싱이 깨졌다. F2가 사유 문자열을 그대로 싣게 되므로 **F2를
하는 순간 실제 사고가 되는 자리였다.

고쳐진 것: 직렬화·역직렬화 모두 Newtonsoft.Json(U8/D10). 저장소에 `JsonUtility`는 한 곳도
남지 않았다.

**검증 결과**: F2 검증 과정에서 나온 실제 사유 문자열(`"fetch failed (401): HTTP/1.1 401
Unauthorized"` 등 콜론·괄호가 섞인 문자열)이 `MakeEvent`를 거쳐 유효한 JSON으로 나왔다 —
`{"type":"error","message":"fetch failed (401): HTTP/1.1 401 Unauthorized"}`.
`JsonConvert.SerializeObject`가 실제 오류 문구에 대해 깨지지 않는 것은 확인됐다.

**남은 것**: 역슬래시(`\`)가 낀 사유를 일부러 만들어 넣는 것과, Flutter(네이티브) 쪽에서
실제로 파싱해 보는 것은 아직이다 — 지금까지 나온 사유 문자열엔 역슬래시가 없었다.

---

## 3차 — S-E 나머지 (Flutter 호스트 임베드) — Android 경로 검증됨

universe 앱에서 **Unity가 실제로 떴다.** 앱 프로세스 안에서 부팅한 것이지, 별도 앱이
아니다 — Unity가 스스로 찍은 로그가 그렇게 말한다:

```
Unity: ApplicationInfo 'com.chofam.livay.universe', Min API 25, Target API 36
Unity: Built from '6000.3/staging', Scripting Backend 'il2cpp', CPU 'arm64-v8a'
Unity: Company Name: Livay / Product Name: Livay Runtime
Unity: HasWindow = 1 ... APP_CMD_GAINED_FOCUS
```

`ApplicationInfo`가 `com.livay.runtime`이 아니라 **universe의 패키지 이름**인 것이
임베드가 됐다는 증거다.

### 무엇을 만들었나

| 자리 | 무엇 | 저장소 |
|---|---|---|
| export 진입점 | `Assets/Editor/LivayBuild.cs` — 에디터·배치·MCP가 같은 코드를 부른다 | runtime |
| 인텐트 수신 | `GameBridge.Start()`가 `livay.launch` extra를 읽는다 | runtime |
| Dart 계약 | `lib/services/game_host.dart` — Method/EventChannel, 사유 문자열 보존 | universe |
| 실행 화면 | `lib/screens/game_play_screen.dart` | universe |
| Android 호스트 | `GameHostPlugin.kt` — Unity를 전부 리플렉션으로 부른다 | universe |
| Gradle 통합 | unityLibrary 조건부 포함 + Unity `gradle.properties` 주입 | universe |

**Unity를 리플렉션으로만 부르는 이유**: unityLibrary는 546MB짜리 export 산출물이라
커밋하지 않는다. 없는 빌드가 정상적으로 존재하고, 직접 참조하면 그 빌드는 컴파일조차
안 된다. 없으면 `isAvailable=false`가 되고 화면이 실행 버튼을 내린다 — 눌러 놓고 30초
뒤에 실패하는 것보다 낫다.

**커스텀 Activity를 만들지 않은 이유**: unityLibrary가 이미
`com.unity3d.player.UnityPlayerGameActivity`를 매니페스트에 등록한다. 그걸 그대로 띄우고
띄울 게임은 인텐트로 싣는다. 우리 Activity를 끼우면 unityLibrary 유무에 따라 소스셋과
매니페스트가 갈라지는데, 얻는 것이 없다.

### 측정값

| 항목 | 결과 |
|---|---|
| Android export | 성공 — `unityLibrary`/`launcher`/`shared`, 546MB |
| APK | 223MB, `libil2cpp.so` 50MB + `libunity.so` 16MB, Unity 데이터 32파일 |
| 매니페스트 병합 | `com.unity3d.player.UnityPlayerGameActivity` 확인 |
| 에뮬레이터 | arm64-v8a / API 35 설치·실행 성공 |
| Unity 부팅 | 위 로그 — universe 패키지로 부팅, 창 획득 |
| Flutter 검사 | 신규 9개 포함 전부 통과 |

### 인텐트 경로 — 끝까지 돌았다

없는 `gameId`를 인텐트에 실어 Unity Activity를 직접 띄웠다:

```
adb shell am start -n com.chofam.livay.universe/com.unity3d.player.UnityPlayerGameActivity \
  --es livay.launch '{"gameId":"bg_does_not_exist","baseUrl":"https://…","authToken":"","viewer":""}'
```

결과 (`adb logcat -s Unity`):

```
[NetworkBoot] fetch failed (422): HTTP/1.1 422 Unprocessable Entity
```

인텐트 extra → `GameBridge.Start()` → `LaunchGame` → `NetworkBoot` → **실제 HTTP**까지
갔고, 사유가 그대로 남았다. 앱 시작 00:16:18, 사유 00:16:20 — **30초를 기다리지 않았다**
(F2가 고친 자리가 임베드된 앱에서도 성립한다). 422는 authToken이 빈 값이어서이고,
2차 F2에서 에디터로 받은 것과 같은 응답이다.

F3의 남은 항목이던 **역슬래시가 낀 사유**는 Dart 쪽에서 확인했다
(`test/game_host_test.dart` — `bad path C:\livay\game`이 그대로 살아 온다). Unity가
그런 사유를 실제로 만들어 보내는 경로는 아직 못 돌렸다.

### 여기서도 F2의 그 성질이 나왔다 — `runInBackground`

처음엔 인텐트를 실어도 **스크립트가 한 줄도 돌지 않았다.** 로그는 `Starting Game Loop`
다음에 `GAINED_FOCUS` → 곧바로 `LOST_FOCUS`, 그리고 끝이었다. 에뮬레이터 창이 뒤에 있으면
포커스가 없고, `Application.runInBackground`가 `False`라 게임 루프가 첫 프레임에서 멈춘다.
2차 F2에서 에디터가 보인 것과 **같은 뿌리이고, 이번엔 빌드된 앱에서 나왔다.**

`PlayerSettings.runInBackground = true`로 바꾸자 `Start()`가 돌고 위 결과가 나왔다.

진단이 오래 걸린 이유: `GameBridge.Start()`에 로그가 없어서 **"인텐트가 비어서 조용한
것"과 "Start까지 오지도 못한 것"이 구분되지 않았다.** 지금은 진입 로그가 있다 —
`[GameBridge] Start — pending launch: …`.

### 성공 경로 — **판이 섰다** (막혀 있던 지점이 풀렸다)

띄울 게임이 없던 것이 문제였다. 테스트 계정으로 발행 사슬을 처음부터 끝까지 돌렸다:

```
Studio 작성(tic-tac-toe 픽스처) → 발행 v1 → 공개 전환 → universe 목록 노출
  → 앱에 임베드된 Unity가 수신 → 판이 섰다
```

에뮬레이터 로그(arm64-v8a / API 35):

```
[GameBridge] Start — pending launch: {"gameId": "bg_f7186c6deb51", …}
[NetworkBoot] 틱택토 (검증용) v1 (contract 1.1.0)
[NetworkBoot] ready — click a piece then click a yellow disc to move.
```

화면: `turn: X`, **`9 legal move(s)`**, `place r0c0` … `place r2c2`. 빈 3×3의 합법수는
정확히 9개다 — **엔진이 발행된 정의를 그대로 해석했다.** 목록·주소·정의가 한 줄로
이어진 것을 이걸로 본다.

### F1의 남은 ③도 여기서 풀렸다

2차에서 에디터 시뮬레이션으로만 봤던 폴백이 **실기기에서, 실제 발행 게임으로** 찍혔다:

```
[PieceSpawner] KindMap not found for 'livay/kindmap/bg_f7186c6deb51';
               falling back to 'livay/kindmap/default'.
```

게임별 맵은 아무도 발행한 적이 없으므로 실패가 정상이고, `default`로 떨어졌다.
**더미 캡슐 경고가 아니라 폴백 경고다** — F1이 세 갈래로 갈라 놓은 문구가 실제로
구분되어 나온다.

### 보드가 그려지지 않던 것 — 해소(`73c916b`)

원인이 하나가 아니었다. 넷이 겹쳐 있었고, 앞의 둘은 서로를 가리고 있었다:

1. **판을 세우는 코드가 없었다.** `BoardLayout`은 좌표를 계산만 한다 → `BoardRenderer` 신설.
2. **Bootstrap 씬에 카메라도 조명도 없었다.** UaaL 씬이라 GameBridge 하나만 들고 있다.
   Canvas인 합법수 버튼만 보이니 **"판이 없다"와 "판을 못 본다"가 구분되지 않았다** —
   말이 안 보이던 것도 실은 이것이었다(틱택토는 초기 말이 0개라 그때는 정상으로 읽혔다).
3. **세로 화면에서 판이 좌우로 잘렸다.** `fieldOfView`는 세로 기준이다.
4. **판 전체가 마젠타였다.** 빌드에서 Standard 셰이더가 스트리핑됐다 → Unlit/Color를
   Always Included Shaders에 등록.

확인: 3×3 아홉 칸이 전부 화면에 들어오고, 교차 색이 칠해지고, 합법수 버튼 9개가 그대로.

### 아직 남은 것

**Unity → Flutter 이벤트 통로.** 위 검증은 Unity Activity를 직접 띄운 것이라 Flutter 쪽
리스너가 없었다. `GameBridge.SendToFlutter` → `UnityBridge.onEvent` →
`GameHostPlugin.emit` → EventChannel → 화면까지는 앱에서 실행 버튼을 눌러야 돈다.


### 이 판에서 알게 된 에디터 성질 (F2의 것과 같은 뿌리)

- **MCP `script-execute`로 `BuildPlayer`를 부르면 호출은 "10 retries 후 실패"로 끝난다.
  그래도 빌드는 진행되어 산출물이 나온다.** 실패로 읽고 다시 부르면 빌드를 두 번 돌린다.
  결과는 MCP 응답이 아니라 에디터 로그의 `[LivayBuild] result=`로 본다.
- **`EditorApplication.delayCall`은 에디터가 백그라운드면 처리되지 않는다.** 이걸로
  BuildPlayer를 미루는 우회는 통하지 않는다 — 아무 일도 일어나지 않고 로그도 안 남는다.
  F2의 "포커스가 없으면 코루틴이 안 돈다"와 같은 뿌리다.

---

## 4차 — 다음

- **앱 실행 버튼으로** LaunchGame → ready를 돌린다. 인텐트 경로는 섰으므로 남은 것은
  Unity → Flutter 이벤트 통로(EventChannel까지)다. 검증용 게임은
  `bg_f7186c6deb51`(틱택토)로 공개돼 있다.
- **Studio Unity WebGL 임베드.** 빌드는 됐다(`build/WebGL`, 47MB — wasm 38MB).
  studio 웹에 붙이는 것과, **발행 전 초안 정의를 주입하는 경로**가 남았다 —
  NetworkBoot는 서버에서 받아 오므로 저작 중 초안에는 그대로 쓸 수 없다.
- **`runInBackground`를 켠 채로 둘 것인가**는 따로 판단해야 한다. 지금은 검증을 위해
  켰다. 모바일에서 백그라운드에도 도는 것은 배터리를 쓴다 — 출하 전에 결정한다.
- **iOS 임베드**: `UnityFramework.framework` export + `GameBridgePlugin_setEventCallback`
  등록. Android 경로가 실제 게임으로 한 번 돌아간 뒤에 한다.
- **원격 카탈로그**(`Addressables.LoadContentCatalogAsync`): F1이 로컬 그룹으로 도는 것을
  본 뒤에 판단한다. 순서를 뒤집지 마라.

---

## 보고 형식

각 항목마다:

- **한 일**과 **확인한 화면**(스크린샷이면 더 좋다).
- 통과/실패는 **측정값으로**. "테스트 통과"가 아니라 "45개 중 45개".
- 고친 것이 있으면 그 커밋 해시.
- 막힌 것은 막힌 지점 그대로. 우회해서 통과시킨 것은 통과가 아니다.
- **결과는 커밋 본문에 적어라.** 1차의 S-A·S-B 결과가 커밋 본문에만 있어서 검토에서 한 번
  놓쳤다. 거기 적는 것은 맞다 — 다만 그게 유일한 자리라는 것을 서로 알고 있어야 한다.
