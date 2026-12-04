# Risk Register

**Scope:** the three areas requested for v1.0 — device permission, sensitive storage, and logs. This register
records what the code actually does, what can go wrong, and what remains after mitigation. It complements
[docs/security-review.md](security-review.md) (controls and tests) and
[docs/incident-log-examples.md](incident-log-examples.md) (safe logs and remediation).

**Owners:** `Client UI` = Avalonia client (desktop/Android/browser heads); `API` = ASP.NET Core service and
SignalR hub; `Release/Ops` = compose stack, proxy, release artifacts.

## 1. Device permission (Android clipboard / background / notification access)

| Field | Detail |
|---|---|
| **Feature** | Automatic two-way clipboard sync on Android (`ClipboardCapability.BestEffort`). The client polls the OS clipboard through `PollingClipboardMonitor` and applies remote clips through `RemoteClipApplier`; an applied remote clip raises an in-app toast and a short haptic pulse. |
| **Trigger** | The user enables auto-sync (default on) and copies text while the app is in the foreground; or a remote clip arrives while the app is connected. |
| **Exposed data / access** | The clipboard text itself. The v1.0 manifest requests `android.permission.INTERNET`; the gap UI branch adds `android.permission.VIBRATE` for copy/remote-clip haptics (`src/Omnia.Client.Android/Properties/AndroidManifest.xml`). Neither requests notification, foreground-service, overlay, boot, or storage permissions. Android 10+ restricts clipboard reads to the focused app (or the default IME), so there is no background reader to abuse. |
| **Mitigation** | Foreground-only polling; the head is declared `BestEffort`, so the UI does not promise background sync. The pause toggle stops both upload and apply and persists. `ClipboardWriteGuard` suppresses values Omnia itself wrote, so they are not re-uploaded. Only text is read, capped at 8 KiB, and no clipboard history is stored locally. `VIBRATE` is a normal permission with no data access, and `AndroidHapticFeedback` swallows failures so denied feedback cannot break a copy. |
| **Residual risk** | Any text copied while Omnia is focused and auto-sync is on can be uploaded — including a password copied from a password manager. Android/OEM clipboard managers and other focused apps can read the same clipboard independently of Omnia. Without a foreground service or notification permission there is no reliable background sync, and adding one later would expand this risk. Remote-clip alerts are in-app only (toast + vibration); they do not reach the notification shade. |
| **Owner** | Client UI (Android) |

Desktop note: the desktop head polls continuously while it is running (`Supported`), so the same "sensitive text
copied while auto-sync is on" exposure applies without a focus gate. The pause toggle is the user control; the
capability table in the README states the difference.

## 2. Sensitive storage (desktop token file, browser `sessionStorage`)

| Field | Detail |
|---|---|
| **Feature** | Session persistence: the client stores the access token and rotating refresh token so a restart can resume without re-entering the password. |
| **Trigger** | Login or refresh writes the tokens. On desktop they are written to the per-user data directory (`FileTokenStore`); in the browser they are written to `sessionStorage` (`BrowserTokenStore`). The exposure event is local disk access by the same user/malware (desktop) or script execution on the origin (browser). |
| **Exposed data / access** | Access token (15 minutes) and refresh token (30 days). On desktop the file is encrypted with DPAPI on Windows, and AES-GCM with a per-user `0600` key elsewhere. The desktop clip read cache (`clip-cache.dat`, at most 200 clips / 256 KiB) is protected the same way and holds recent clip text. In the browser both tokens are **plaintext and script-readable** in `sessionStorage`; they are never written to `localStorage`, and there is no browser clip cache. |
| **Mitigation** | Encryption at rest on desktop; `0600` key file; short access-token lifetime; refresh rotation on every use; server-side session row checked on every request, so logout, logout-all, and password change revoke immediately; non-loopback HTTP is rejected before any request; the hub uses a separate 60-second token. The clip read cache is bounded, encrypted, and cleared on sign-out and session expiry. Browser storage is scoped to the tab session and cleared on sign-out. |
| **Residual risk** | Malware or another process running as the same desktop user can use the unlocked DPAPI/AES key and read the tokens; a stolen unlocked machine is equivalent to a stolen session until revoked. In the browser, any XSS on the origin can read `sessionStorage`. A strict CSP is **not configured** — neither the browser `index.html` nor `deploy/nginx.conf` sends a `Content-Security-Policy` header — so CSP is a recommended hardening step, not a current control. `sessionStorage` survives reloads in the same tab and is only cleared when the tab closes or the user signs out. |
| **Owner** | Client UI (desktop/browser); API for token lifetime and revocation |

## 3. Logs (hub token in query, proxy logs, redaction)

| Field | Detail |
|---|---|
| **Feature** | Request logging in the API, SignalR hub authentication, and reverse-proxy access logs. |
| **Trigger** | A browser WebSocket cannot set an `Authorization` header, so the client supplies the hub token as `?access_token=` on `/hubs/clips` (`AuthServiceCollectionExtensions.ReadAccessTokenFromQuery`). If a proxy logs `$request_uri` instead of `$uri`, that query string is written to disk. Error/exception paths and platform logs can also capture URLs. |
| **Exposed data / access** | A 60-second, hub-audience token — it cannot call REST endpoints, but within its lifetime it can open the hub and receive clips created for that account. Logs also carry the hashed user id, method, path, status, and duration; they must never carry clip text, passwords, refresh tokens, `Authorization`/`Cookie` headers, or connection strings. |
| **Mitigation** | `deploy/nginx.conf` defines `log_format omnia_redacted` with `$uri` (not `$request_uri`), so query strings never reach the access log. The API's request log records method, path without query, status, duration, and a hashed user id — asserted by `ObservabilityTests.RequestLog_DoesNotContainQueryStringOrToken`. Bodies and headers are not logged. Hub tokens are short-lived and audience-scoped, so a leaked one is not a REST credential. The incident runbook says to rotate the signing key and revoke sessions if a token appears in logs. |
| **Residual risk** | Platform, CDN, WAF, APM, or container-runtime logs configured outside this repository can still record full URLs; browser history/devtools retain the WebSocket URL locally; a crash dump can contain memory with a live token. If a hub token is logged, it is usable for up to 60 seconds. Clip content can still appear in a client-side crash report or a user-supplied screenshot, which the server cannot redact. |
| **Owner** | Release/Ops (proxy and platform logging); API (application logs and token scope) |

## Review and change rules

- Re-review this register when a permission is added to `AndroidManifest.xml`, a new storage medium is
  introduced, a new log sink is configured, or a CSP is added.
- A mitigation without a test or a config file reference is a claim, not a control. Add the test or the file
  path to this table when the control changes.
- Report a suspected exposure through the private channel in [SECURITY.md](../SECURITY.md), not a public issue.
