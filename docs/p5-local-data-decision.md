# P5 Local-Data Decision

**Date:** 2026-12-04
**Branch:** `v1.0_dev`
**Status:** Decided — no literal local CRUD and no offline cache/outbox in v1.0.

## Decision

P5's literal "local CRUD" item is **not applicable** to Omnia. Clips are server-authoritative:
REST persists them to PostgreSQL, and SignalR only broadcasts after persistence. The client keeps no
clip database, no update path, and no offline write queue. What does persist locally is limited to
session and preference state (below).

## Why

- **Split-brain and conflict resolution.** Two devices editing the same local copy would need a merge
  or last-writer-wins policy. Omnia has neither, by design: one ordered clip list per account.
- **SignalR is not persistence.** The hub is a delivery channel. A client that treated hub events as
  its source of truth would lose data whenever it was disconnected; `GET /clips` is the source of
  truth, re-fetched on reconnect.
- **No update operation.** Clips are immutable: create, list, delete. There is no edit endpoint and
  no local edit surface, so a local CRUD layer would have nothing to update.
- **Sensitive data at rest.** Clip content is private user data. Caching it on disk adds an at-rest
  exposure surface (backups, shared machines, malware) without a v1.0 requirement that needs it.

## Local persistence that does exist

Desktop/browser heads store only what is needed to resume a session and remember preferences.

| Store | File / medium | Contents | Protection |
|---|---|---|---|
| `FileTokenStore` | `token.dat` (+ `token.key`) under `%AppData%\Omnia` (or the equivalent app-data directory) | Access token and refresh token as JSON | DPAPI (`CurrentUser`) on Windows; AES-GCM with a random per-user key file (`token.key`, mode `0600`) elsewhere |
| `FileDeviceIdStore` | `device-id.dat` | A GUID identifying this install, so its own clips are not re-applied; survives sign-out | Plaintext; not a secret |
| `FileAutoSyncSettings` | `auto-sync.dat` | `"true"` / `"false"` for the pause/resume toggle; default on when missing | Plaintext; not a secret |
| `BrowserTokenStore` | `sessionStorage` key `omnia.session` | Access token and refresh token as JSON | **None** — plaintext, readable by any script on the origin; not encrypted |

`sessionStorage` is chosen over `localStorage` so the token does not survive tab close, but it is
still script-readable. The real mitigations are short access-token lifetime, rotating refresh tokens,
and immediate revocation. A strict CSP is a **recommended hardening step** and is **not currently
configured**: neither `src/Omnia.Client.Browser/wwwroot/index.html` nor `deploy/nginx.conf` sends a
`Content-Security-Policy` header.

## Evidence

Every persisted value is proven to survive a new store instance over the same directory — the
test-level equivalent of an app restart.

| Test | Proves |
|---|---|
| `FileTokenStoreTests.Save_ThenNewInstance_ReadsBackToken` | Access token survives store recreation |
| `FileTokenStoreTests.SaveRefreshToken_ThenNewInstance_ReadsBackRefreshToken` | Access and refresh tokens both survive recreation |
| `FileTokenStoreTests.Save_DoesNotWritePlaintextTokenToDisk` | `token.dat` does not contain the token verbatim |
| `FileTokenStoreTests.Clear_RemovesBothTokens` | Sign-out removes both tokens |
| `FileTokenStoreTests.Save_BlankToken_Throws` | Blank tokens are rejected before write |
| `FileDeviceIdStoreTests.GetDeviceId_SecondInstanceOverSameDirectory_ReturnsSameId` | Device id survives recreation |
| `FileDeviceIdStoreTests.GetDeviceId_ConcurrentFirstCalls_ReturnSameId` | First-run race yields one stable id |
| `FileAutoSyncSettingsTests.SetEnabled_False_PersistsAcrossInstances` | Paused state survives recreation |
| `FileAutoSyncSettingsTests.SetEnabled_TrueAfterFalse_RoundTrips` | Resume round-trips through disk |
| `FileAutoSyncSettingsTests.GetEnabled_NoFile_ReturnsTrue` | Default is on when nothing was stored |

Coverage assessment: the three stores each have at least one new-instance test, so the P5
"data survives restart" expectation is already covered. No additional test file was added; the
browser store's live `sessionStorage` behaviour remains a manual check because it needs a real
browser (its `JSImport` bindings are verified at build time).

## If offline sync ever becomes a requirement

Not implemented. A future design would need, at minimum:

1. An **encrypted local cache** of clips (key derived from the session, not a static secret) so
   content is not plaintext at rest.
2. An **outbox** of pending creates/deletes with client-generated ids, replayed idempotently on
   reconnect.
3. A **conflict rule** for concurrent deletes and duplicates, and a compaction/eviction policy.

Until that exists, the client must not claim offline read or write support.

## P5 rubric mapping

| Rubric expectation | Status |
|---|---|
| Local data persists across restarts | **Met** — new-instance tests for token, device id, and auto-sync settings |
| Local CRUD for the core entity | **N/A by design** — clips are server-authoritative and immutable; no update operation exists |
| Offline cache / outbox | **Out of scope** — documented above, not implemented, not claimed |
| Sensitive data protected at rest | **Met on desktop** (DPAPI / AES-GCM); browser is plaintext `sessionStorage` with short-lived, revocable tokens |
