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

## 3차 — F1~F3 다음

- **S-E 나머지**: Flutter 호스트 쪽 임베드. universe 앱의 게임 섹션은 지금 목록까지이고
  화면도 그렇게 말하고 있다.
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
