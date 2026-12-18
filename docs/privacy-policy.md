# Privacy Policy — Omnia

**Effective date:** 2026-12-11
**Applies to:** the Omnia clients (Desktop, Android, Browser) and the Omnia API/database operated with them.

> **Template notice.** Omnia is a course project and a self-hosted template, not a commercial service. This document is provided for transparency and is **not legal advice**. An operator who deploys Omnia is responsible for adapting it to the laws that apply to them.

## 1. Who is responsible

Omnia is self-hosted: the person or team running the API and PostgreSQL instance (the **operator**) is the data controller. The upstream project does not receive, store, or have access to any data from a deployment.

**Contact:** `<operator contact — replace before publishing>`

## 2. What we collect

| Data | Details | Why it is needed |
|---|---|---|
| **Email address** | Normalized to lowercase; used as the account identifier | Authentication, account display |
| **Password hash** | Salted PBKDF2 hash via ASP.NET Core Identity `PasswordHasher<User>`; the plaintext password is never stored or logged | Authentication |
| **Refresh-token hash** | SHA-256 of a random 48-byte token; the plaintext token exists only on the user's device | Keeping a session signed in and revoking it |
| **Device id** | A random GUID generated on first run; not a hardware identifier or advertising id | Sync (identifying the source device) and echo suppression |
| **Clip text** | Up to 8 KiB per clip | The core sync feature |
| **Timestamps** | Account creation, clip creation, session creation/expiry/revocation | Ordering, retention, and abuse prevention |

Not collected: analytics events, advertising identifiers, contacts, location, files, microphone/camera content, or clipboard history.

Access tokens (15-minute JWTs) are issued to the client and validated by the API; they are not stored server-side.

## 3. Why we process it

- **Authentication and sessions** — verify the password, issue a 15-minute access token and a rotating refresh token, keep the user signed in for up to 30 days.
- **Sync** — deliver clips to the user's other signed-in devices in real time and on reconnect.
- **Echo suppression** — the device id lets a device skip a clip it uploaded itself and prevents re-upload loops.
- **Abuse prevention and reliability** — rate limits, per-account login lockout, clip quotas, retention, and security logging.

We do not use the data for profiling, advertising, or automated decision-making.

## 4. How it is stored and protected

- **Server:** self-hosted PostgreSQL. The database is bound to `127.0.0.1` and is not reachable from the internet. The API runs as a non-root user with a read-only root filesystem.
- **Passwords:** salted PBKDF2 hashes; plaintext passwords are never persisted.
- **Refresh tokens:** stored only as SHA-256 hashes; a database leak does not yield usable session tokens.
- **Transport:** HTTPS is required for every non-loopback host. Cleartext HTTP is permitted only for loopback development (`localhost`, `127.0.0.1`, `::1`) on Android and for the local desktop/browser default.
- **Client storage:** tokens and the clip read cache are encrypted at rest on desktop (DPAPI on Windows, AES-GCM with a per-user `0600` key elsewhere). The browser client keeps tokens in `sessionStorage`, which is cleared when the tab closes or the user signs out.
- **Android:** cloud backup and device-to-device transfer are disabled (`allowBackup=false`, `dataExtractionRules` exclude all app domains). Only `INTERNET` and `VIBRATE` permissions are requested.
- **Logs:** request logs contain method, path without query string, status, duration, and a hashed user id. Bodies, headers, tokens, and clip text are never logged.

## 5. Retention

| Data | Retention |
|---|---|
| **Clips** | **90 days** (`Clips:RetentionDays`, default `90`). A background sweep permanently deletes clips older than the window. The operator can change or disable this setting. |
| **Deleted clips** | Removed immediately on delete (hard delete) and the deletion is pushed to the user's connected devices. |
| **Deleted account** | The account row, its clips, and its refresh-token rows are removed immediately (`POST /auth/delete`, password-confirmed). |
| **Sessions (refresh tokens)** | Expire **30 days** after issue or last rotation. Signing out revokes the session immediately; the revoked row is retained as a revocation record until the operator purges it. |
| **Login-failure counters** | In memory only; expire within 10 minutes. |
| **Device id** | Kept on the device; also stored with clips and session rows it is associated with, so it is removed with them. |

## 6. Sharing

- **No analytics, advertising, tracking pixels, or third-party SDKs.**
- **No selling or renting of personal data.**
- Data leaves the deployment only through infrastructure the operator chooses (for example a hosting provider, a TLS-terminating tunnel such as Cloudflare Tunnel or a self-hosted TLS reverse proxy, or a backup target). Those providers process data on the operator's behalf and are the operator's responsibility to disclose.
- The upstream Omnia project receives no data from a deployment.

## 7. Your choices and rights

- **Delete a clip** — available in the client and via `DELETE /clips/{id}`; the clip is removed from the server and from connected devices.
- **Sign out** — revokes the current session immediately.
- **Sign out everywhere** — `POST /auth/logout-all` revokes every session and invalidates outstanding access tokens.
- **Change password** — `POST /auth/password` rotates the password hash and revokes all sessions.
- **Delete account** — available under Account → Delete account and at `POST /auth/delete` with the current password. It removes the account, its clips, and all sessions; clips and refresh tokens cascade from the user row.
- **Export** — **not available.** Omnia has no data-export feature; clip text can be copied from the client manually.

Requests are handled by the operator at the contact address above. Identity may need to be verified before a request is actioned.

## 8. Children

Omnia is a developer/course tool and is not directed at children. Do not create an account for a child.

## 9. Changes

Material changes to this policy will be published in this file with a new effective date. Because Omnia is self-hosted, the operator is responsible for notifying their own users.

## 10. Security contact

Report a suspected vulnerability through the private channel described in [SECURITY.md](../SECURITY.md), not a public issue. Do not include clip content or credentials in a report.

## 11. Summary of controls referenced here

| Claim | Where it is implemented |
|---|---|
| 15-minute access token, 30-day rotating refresh token | `src/Omnia.Api/Auth/JwtOptions.cs` |
| Refresh tokens stored as SHA-256 | `src/Omnia.Api/Auth/TokenHashing.cs` |
| Immediate revocation on sign-out and password change | `src/Omnia.Api/Services/AuthService.cs` |
| 60-second hub token | `JwtOptions.HubTokenLifetime` |
| Login throttle (5 failures / 5 minutes) | `src/Omnia.Api/Services/LoginThrottle.cs` |
| Encrypted token and clip cache | `src/Omnia.Client/Services/FileTokenStore.cs`, `FileClipCache.cs` |
| 90-day clip retention | `src/Omnia.Api/Services/ClipRetentionService.cs`, `appsettings.json` |
| Android backups disabled | `src/Omnia.Client.Android/Properties/AndroidManifest.xml` |
| HTTPS-only remote, cleartext loopback only | `src/Omnia.Client/Services/ApiOptions.cs`, `network_security_config.xml` |
