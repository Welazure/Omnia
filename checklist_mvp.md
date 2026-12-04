# Omnia — MVP v1 Checklist

**MVP:** A cross-platform synchronized clipboard. An account is the sync channel: devices signed into
the same account share one real-time clip list, and on supported heads the OS clipboard syncs
automatically in both directions.

**Verification snapshot (this run):**

| Check | Result |
|---|---|
| `dotnet test tests/Omnia.Client.Tests` | **163 passed, 0 failed** |
| `dotnet test tests/Omnia.Api.Tests` | **106 passed, 0 failed** |
| Backend running | `GET /health` → **200 OK**, `postgres` + `api` healthy |
| Desktop client | launches, connects to the API |

---

## Core feature 1 — Account-based real-time clip sharing

Manual clip list: register/sign in, create a text clip, see it appear on every device on the account
in real time, copy it to the OS clipboard, delete it. Clips are private to the account.

**Core feature 2 — Automatic two-way clipboard sync**

On a supported head, copying text anywhere uploads it once (debounced, gated) and a clip created on
another device is written straight to the local OS clipboard — with echo suppression and a
pause/resume toggle that persists.

---

## 5 user stories with acceptance criteria

### US-1 — Account & isolation
> *As a user, I can register and sign in with email + password, so my clips are private to my account.*

- [x] A new email + password registers and returns a JWT.
- [x] Valid credentials log in and return a JWT; invalid credentials are rejected.
- [x] Two accounts never see each other's clips.
- **Implementation:** `src/Omnia.Api/Controllers/AuthController`, `Services/AuthService`, JWT auth; client `ViewModels/LoginViewModel`, `Services/FileTokenStore`.
- **Tests:** `AuthEndpointTests.cs`, `AuthServiceTests.cs`, `JwtTokenTests.cs` (API); `LoginViewModelTests.cs`, `FileTokenStoreTests.cs` (client).
- **Status: PASSED.**

### US-2 — Create a clip (with input validation)
> *As a user, I can submit a text clip and see it in my list, and empty input is rejected.*

- [x] Submitting non-empty text creates a clip and it appears at the top of the list.
- [x] Empty / whitespace-only input is rejected and creates nothing.
- [x] A create identical to the account's newest clip is skipped (no store, no broadcast), while a
  later repeat of an older value still stores (timeline semantics).
- **Implementation:** `src/Omnia.Api/Services/ClipService.CreateAsync`; client `ViewModels/ClipboardViewModel.SubmitAsync`, `Services/ApiClient`.
- **Tests:** `ClipServiceTests.cs` (`CreateAsync_DuplicateOfNewest_...`, `..._NonConsecutiveDuplicate_...`, `..._OtherUserIdenticalContent_...`), `ClipsEndpointTests.cs` (API); `ClipboardViewModelTests.cs`, `ApiClientTests.cs` (client).
- **Status: PASSED.**

### US-3 — View / copy / delete + realtime fan-out
> *As a user, I can see my clips newest-first, copy one to my clipboard, delete one, and changes reach my other devices live.*

- [x] List is user-scoped and newest-first.
- [x] **Copy** puts the clip text on the OS clipboard; **Delete** removes it.
- [x] Creating or deleting a clip broadcasts to the account's other connections; a clip created on
  device A arrives on device B within the latency budget.
- **Implementation:** `ClipHub`, `ClipSyncService`, `RealtimeClient`; client `ClipboardViewModel.CopyClipAsync/DeleteClipAsync`.
- **Tests:** `ClipHubTests.cs` (`CreateClip_BroadcastsOnClipCreatedToCaller`), `ClipsEndpointTests.cs`, `ClipSyncLatencyTests.cs` (API); `ClipSyncServiceTests.cs`, `RealtimeClientTests.cs`, `ClipboardViewModelTests.cs` (client).
- **Status: PASSED.**

### US-4 — Automatic two-way sync (no echo)
> *As a user, copying text on one device shows up on my other devices automatically, and remote clips land in my clipboard without bouncing back.*

- [x] A local clipboard change uploads **exactly once** when enabled and connected and signed in;
  rapid changes coalesce to the final value.
- [x] A clip authored by another device is written to the local OS clipboard.
- [x] An applied remote clip produces **no** outbound create (no echo loop); self-authored clips are
  not re-applied.
- [x] A value Omnia itself wrote is suppressed and never re-uploaded.
- **Implementation:** `ClipboardSyncCoordinator`, `RemoteClipApplier`, `PollingClipboardMonitor`, `ClipboardWriteGuard`, `IDeviceIdStore`.
- **Tests:** `ClipboardSyncCoordinatorTests.cs` (`EnabledConnectedAuthenticatedChange_UploadsExactlyOnce`, `RapidSuccessiveChanges_CoalesceToFinalValue`, disabled/disconnected/unauthenticated cases), `RemoteClipApplierTests.cs` (DW-4.x incl. no-echo), `PollingClipboardMonitorTests.cs`, `ClipboardWriteGuardTests.cs`, `FileDeviceIdStoreTests.cs`.
- **Status: PASSED.**

### US-5 — Pause / resume + capability tiers
> *As a user, I can pause automatic sync and see its state, and it stays paused after restart.*

- [x] Toggling off stops **both** upload and apply; the manual list/input/Copy/Delete keep working.
- [x] The toggle state persists across restarts (default **on**).
- [x] Each head declares a capability: Desktop = Supported, Android = BestEffort, iOS/Browser = Manual.
- **Implementation:** `ViewModels/ClipboardViewModel.IsAutoSyncEnabled`, `Services/FileAutoSyncSettings`, `ClipboardCapability` per head.
- **Tests:** `AutoSyncToggleTests.cs`, `FileAutoSyncSettingsTests.cs`, `ClipboardViewModelTests.cs`, `ServiceCollectionExtensionsTests.cs`, `ShellViewModelTests.cs`.
- **Status: PASSED.**

---

## Unit test inventory (meaningful, business-rule focused)

Only files that assert business rules are listed; all pass.

| Test file | Project | What it proves |
|---|---|---|
| `AuthServiceTests.cs` | API | Password hashing, credential checks |
| `AuthEndpointTests.cs` | API | Register/login contract, rejections |
| `JwtTokenTests.cs` | API | Token issue/validate, claims |
| `ClipServiceTests.cs` | API | User scoping, consecutive-duplicate suppression |
| `ClipsEndpointTests.cs` | API | Create/list/delete endpoints, auth |
| `ClipHubTests.cs` | API | Real-time broadcast to the account group |
| `ClipSyncLatencyTests.cs` | API | End-to-end delivery under budget |
| `UniqueEmailIndexTests.cs` / `PostgresErrorsTests.cs` | API | Data-integrity rules |
| `ClipboardViewModelTests.cs` | Client | Submit validation, copy/delete, toggle persistence |
| `ClipboardSyncCoordinatorTests.cs` | Client | Upload-once, debounce/coalesce, gating (off/disconnected/unauthenticated), retry after failed upload |
| `RemoteClipApplierTests.cs` | Client | Apply remote clip, skip self-device, no echo |
| `PollingClipboardMonitorTests.cs` | Client | One event per distinct change, guard suppression |
| `ClipboardWriteGuardTests.cs` | Client | Self-write suppression, clears on failure |
| `FileAutoSyncSettingsTests.cs` | Client | Default on, persistence |
| `FileDeviceIdStoreTests.cs` | Client | Stable id across restarts/concurrency |
| `ClipSyncServiceTests.cs` | Client | Realtime list + reconnect refresh |
| `AutoSyncToggleTests.cs` | Client | Pause stops both directions |
| `LoginThrottleTests.cs` | API | Per-email lockout, reset, bounded cache lifetime |

---

## Scope-completion checklist (as the brief asks)

- [x] **All core features** implemented (features 1 and 2 above).
- [x] **UI + logic + data/API integrated** (Avalonia MVVM → ApiClient/SignalR → ASP.NET Core → PostgreSQL).
- [x] **Main flows work end-to-end** (register → add → sync → copy/delete → auto-sync).
- [x] **Invalid input / empty / loading / failure** handled: empty submit rejected (client + server),
  reconnect/“Reconnecting” status + re-fetch on recovery, upload failures swallowed without crashing,
  clipboard read failures logged and skipped, 401/connection gates on auto-sync.
- [x] **Regression:** full client + API suites re-run green after the final change.

---

## Delivery gaps P1/P11/P12

| Item | Status | Evidence |
|---|---|---|
| P1 — product framing in the README | **Done** | Six explicit sections (problem, target users, benefits, core MVP features, out of scope, success criteria) in [README.MD](README.MD#why-omnia), linked to the architecture and security docs. |
| P11 — failed-test impact | **Done** | [docs/testing-failure-impact.md](docs/testing-failure-impact.md): what a red test blocks, the CI jobs, a worked failure, and a safe throwaway-branch reproduction. |
| P12 — risk register | **Done** | [docs/risk-register.md](docs/risk-register.md): device permission, sensitive storage, and logs, each with trigger, exposure, mitigation, residual risk, and owner. Linked from [SECURITY.md](SECURITY.md). |
| P1–P12 accountability matrix | **Done** | [docs/p1-p12-completion.md](docs/p1-p12-completion.md) — one row per requirement with status, owner, evidence, and residual note. |

---

## P5 local-data decision

P5's literal local CRUD is **not applicable**: clips are server-authoritative and immutable, and
SignalR only broadcasts after PostgreSQL persistence. Local storage holds the session token
(DPAPI/AES-GCM on desktop; plaintext `sessionStorage` in the browser), the device id, the
auto-sync toggle, and an encrypted **read-only** cache of the newest clips (200 clips / 256 KiB,
DPAPI/AES-GCM, cleared on sign-out and session expiry). The cache paints the last known list before
the API answers and is never replayed as a write; there is no offline create/delete outbox.
Persistence across store recreation is covered by `FileTokenStoreTests`, `FileClipCacheTests`,
`FileDeviceIdStoreTests`, `FileAutoSyncSettingsTests`, and the cache cases in
`ClipSyncServiceTests`. See [docs/p5-local-data-decision.md](docs/p5-local-data-decision.md).

---

## How to reproduce the verification

```bash
# 1. tests
dotnet test tests/Omnia.Client.Tests     # 163 passed
dotnet test tests/Omnia.Api.Tests        # 106 passed (Docker must be running)

# 2. runnable app
docker compose up --build                # API + PostgreSQL
curl -i http://localhost:8080/health      # HTTP/1.1 200 OK
dotnet run --project src/Omnia.Client.Desktop
```

See [HowToRun.md](HowToRun.md) and [DEMO_SCRIPT.md](DEMO_SCRIPT.md).
