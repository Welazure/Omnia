# P5 Local-Data Decision

**Date:** 2026-12-04
**Branch:** `feat/local-cache`
**Status:** Decided — an encrypted, bounded **read cache** is implemented. There is still no local CRUD
and no offline create/delete outbox.

## Decision

P5's literal "local CRUD" item is **not applicable** to Omnia. Clips are server-authoritative:
REST persists them to PostgreSQL, and SignalR only broadcasts after persistence. The client keeps no
clip database, no update path, and no offline write queue.

The client does keep an **encrypted read cache** of the newest clips so the workspace can render the
last known list before the API answers, or while it is unreachable. The cache is a snapshot, not a
source of truth:

- `GET /clips` still replaces it on every refresh; the cache never wins over the server.
- Nothing in the cache is replayed as a write. Create and delete still require the API.
- It is bounded (200 clips / 256 KiB) and encrypted at rest like the session token.
- Cold start distinguishes *offline* from *signed out*: an unreachable API opens the workspace with
  the cached clips, while a 401/revoked session still clears the token and returns to login.

## Why

- **Split-brain and conflict resolution.** Two devices editing the same local copy would need a merge
  or last-writer-wins policy. Omnia has neither, by design: one ordered clip list per account.
- **SignalR is not persistence.** The hub is a delivery channel. A client that treated hub events as
  its source of truth would lose data whenever it was disconnected; `GET /clips` is the source of
  truth, re-fetched on reconnect.
- **No update operation.** Clips are immutable: create, list, delete. There is no edit endpoint and
  no local edit surface, so a local CRUD layer would have nothing to update.
- **Sensitive data at rest.** Clip content is private user data. A read cache is still an at-rest
  exposure surface, so it is encrypted with the same protection as the token file, capped, and
  cleared on sign-out and session expiry. It is never logged.

## Local persistence that does exist

Desktop/browser heads store only what is needed to resume a session, remember preferences, and paint
the last known clip list.

| Store | File / medium | Contents | Protection |
|---|---|---|---|
| `FileTokenStore` | `token.dat` (+ `token.key`) under `%AppData%\Omnia` (or the equivalent app-data directory) | Access token and refresh token as JSON | DPAPI (`CurrentUser`) on Windows; AES-GCM with a random per-user key file (`token.key`, mode `0600`) elsewhere |
| `FileClipCache` | `clip-cache.dat` (+ `clip-cache.key`) in the same directory | Newest clips (`Id`, `Content`, `DeviceId`, `CreatedAt`) plus the cache `SavedAt` timestamp and a schema version; at most 200 clips and 256 KiB | DPAPI (`CurrentUser`) on Windows; AES-GCM with a per-user key file (`clip-cache.key`, mode `0600`) elsewhere. No tokens, no plaintext content |
| `FileDeviceIdStore` | `device-id.dat` | A GUID identifying this install, so its own clips are not re-applied; survives sign-out | Plaintext; not a secret |
| `FileAutoSyncSettings` | `auto-sync.dat` | `"true"` / `"false"` for the pause/resume toggle; default on when missing | Plaintext; not a secret |
| `BrowserTokenStore` | `sessionStorage` key `omnia.session` | Access token and refresh token as JSON | **None** — plaintext, readable by any script on the origin; not encrypted |

`sessionStorage` is chosen over `localStorage` so the token does not survive tab close, but it is
still script-readable. The real mitigations are short access-token lifetime, rotating refresh tokens,
and immediate revocation. A strict CSP is a **recommended hardening step** and is **not currently
configured**: neither `src/Omnia.Client.Browser/wwwroot/index.html` nor `deploy/nginx.conf` sends a
`Content-Security-Policy` header. The browser head has no local clip cache.

### Cache lifecycle

| Moment | Behaviour |
|---|---|
| `ClipSyncService.StartAsync` | Loads the cache and raises `ClipsChanged` **before** connecting to the hub and refreshing from REST |
| `RefreshAsync`, `LoadMoreAsync`, `ClipCreated`, `ClipDeleted` | Saves the current list after the in-memory update; a failed save is logged and never fails the operation |
| API failure | Cached clips stay in memory and on disk; the existing status/error paths report the offline state |
| Cold start with a stored token and an unreachable API | The workspace opens **offline** instead of the login page: the token is kept, `ShellViewModel` loads the cache and navigates **before** session validation, then validates `GetMe` in the background. A shell notice reads "Offline — showing cached clips. Reconnecting when the server is available." with a retry action. An empty cache still opens the workspace and shows its normal empty or error + retry state |
| Cold start with a stored token the server rejects (401) | Treated as a revoked session, not an offline one: the token and cache are cleared and the login page is shown |
| Sign-out (`StopAsync`) and session expiry | Clears the in-memory list and deletes `clip-cache.dat`, so one account's clips cannot leak into the next |
| Corrupt or old-schema file | Treated as disposable: deleted on load, empty list returned, startup continues |
| Oversized or excess clips | Trimmed to the newest 200 clips; a single clip that would exceed the 256 KiB budget is skipped, never truncated |

## Evidence

Every persisted value is proven to survive a new store instance over the same directory — the
test-level equivalent of an app restart.

| Test | Proves |
|---|---|
| `FileClipCacheTests.Save_ThenNewInstance_ReadsBackClips` | Cached clips survive store recreation |
| `FileClipCacheTests.Save_DoesNotWritePlaintextContentToDisk` | `clip-cache.dat` does not contain clip text verbatim |
| `FileClipCacheTests.Save_OnUnix_RestrictsKeyFileToOwner` | The AES key file is mode `0600` off Windows |
| `FileClipCacheTests.Save_TrimsToNewestClips` | The cache is bounded to 200 clips, newest first |
| `FileClipCacheTests.Save_ClipLargerThanByteBudget_IsSkippedNotTruncated` | Oversized content is skipped, not altered |
| `FileClipCacheTests.Save_TotalOverByteBudget_DropsOldestClips` | The byte budget drops the oldest entries |
| `FileClipCacheTests.Save_Empty_ClearsExistingCache` | An empty server page clears stale content |
| `FileClipCacheTests.Clear_RemovesCacheFile` | Clearing removes the encrypted file |
| `FileClipCacheTests.Load_CorruptFile_ReturnsEmptyAndDeletesIt` | A corrupt file is ignored, deleted, and not fatal |
| `FileClipCacheTests.Load_OldSchema_ReturnsEmptyAndDeletesIt` | An old schema version is discarded |
| `ClipSyncServiceTests.StartAsync_SeedsCachedClipsBeforeRefresh` | Cached clips are visible before the REST page arrives |
| `ClipSyncServiceTests.StartAsync_WhenApiFails_KeepsCachedClips` | An API failure does not throw away the cache |
| `ClipSyncServiceTests.StartAsync_WhenRealtimeAndApiFail_KeepsCachedClips` | A hub and REST failure after the cache loads leaves the cached clips available |
| `ShellViewModelTests.Start_TransportFailure_OpensWorkspaceOfflineWithNotice` | A transport failure on session restore keeps the token and opens the workspace with the offline notice |
| `ShellViewModelTests.Start_CachedClips_NavigatesBeforeSessionValidationCompletes` | Cached clips navigate immediately; `GetMe` continues in the background |
| `DesktopUiE2ETests.ColdStart_Offline_ShowsCachedWorkspaceInsteadOfLogin` | Real headless desktop app, seeded token/cache, dead API: cached clip + offline notice, no login page |
| `ShellViewModelTests.Start_TransportFailureAndSyncFailure_KeepsOneOfflineNotice` | A failed sync after the offline fallback does not duplicate or replace the notice |
| `ShellViewModelTests.Start_InvalidToken_ClearsTokenAndShowsLogin` | A 401 still expires the session and clears the token |
| `ClipSyncServiceTests.RefreshAsync_ReplacesListAndSavesCache` | Refresh updates the cache |
| `ClipSyncServiceTests.ClipCreated_SavesCache`, `ClipDeleted_SavesCache`, `LoadMoreAsync_SavesCache` | Live events and paging update the cache |
| `ClipSyncServiceTests.StopAsync_ClearsCacheAndClips`, `SessionExpired_ClearsCache` | Sign-out and session expiry clear the cache |
| `FileTokenStoreTests.Save_ThenNewInstance_ReadsBackToken` | Access token survives store recreation |
| `FileTokenStoreTests.SaveRefreshToken_ThenNewInstance_ReadsBackRefreshToken` | Access and refresh tokens both survive recreation |
| `FileTokenStoreTests.Save_DoesNotWritePlaintextTokenToDisk` | `token.dat` does not contain the token verbatim |
| `FileTokenStoreTests.Clear_RemovesBothTokens` | Sign-out removes both tokens |
| `FileDeviceIdStoreTests.GetDeviceId_SecondInstanceOverSameDirectory_ReturnsSameId` | Device id survives recreation |
| `FileAutoSyncSettingsTests.SetEnabled_False_PersistsAcrossInstances` | Paused state survives recreation |

Coverage assessment: each of the four desktop stores has at least one new-instance test, so the P5
"data survives restart" expectation is covered. The browser store's live `sessionStorage` behaviour
remains a manual check because it needs a real browser (its `JSImport` bindings are verified at build
time).

## If offline write sync ever becomes a requirement

Not implemented. A future design would need, at minimum:

1. An **outbox** of pending creates/deletes with client-generated ids, replayed idempotently on
   reconnect. The encrypted read cache already exists; it is deliberately not a write queue.
2. A **conflict rule** for concurrent deletes and duplicates, and a compaction/eviction policy for
   the outbox.
3. A server-side idempotency key so a replayed create cannot duplicate a clip.

Until that exists, the client must not claim offline write support. Offline **read** is limited to the
cached snapshot and is reported through the existing disconnected/reconnecting status.

## P5 rubric mapping

| Rubric expectation | Status |
|---|---|
| Local data persists across restarts | **Met** — new-instance tests for token, clip cache, device id, and auto-sync settings |
| Local CRUD for the core entity | **N/A by design** — clips are server-authoritative and immutable; no update operation exists |
| Offline cache / outbox | **Cache: Met (read-only, encrypted, bounded). Outbox: not implemented** — documented above, not claimed |
| Sensitive data protected at rest | **Met on desktop** (DPAPI / AES-GCM for tokens and clip cache); browser is plaintext `sessionStorage` with short-lived, revocable tokens and no clip cache |
