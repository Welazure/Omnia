# Threat Model — Omnia

**Date:** 2026-12-18
**Scope:** ASP.NET Core API, SignalR hub, Avalonia clients (Desktop, Android, Browser), PostgreSQL, and the nginx/Cloudflare tunnel used for the demo deployment.
**Method:** asset inventory, trust-boundary analysis, and STRIDE. Every mitigation below is implemented in this repository and points at the file that enforces it. This is a design review, not a penetration test.

Companion documents: [security-review.md](security-review.md) (controls and test evidence), [owasp-top10.md](owasp-top10.md), [masvs.md](masvs.md), [risk-register.md](risk-register.md).

## 1. Assets

| Asset | Where it lives | Impact if disclosed or altered |
|---|---|---|
| **Clip text** | PostgreSQL `Clips.Content`; client caches (`clip-cache.dat`, browser memory) | Disclosure of copied text (passwords, tokens, personal notes); tampering breaks trust in sync |
| **Access token (JWT)** | Client memory / encrypted token store | Bearer credential for REST calls for up to 15 minutes |
| **Refresh token** | Client encrypted store; server stores only its SHA-256 hash | 30-day session takeover if the plaintext token leaks |
| **Password hash** | `Users.PasswordHash` (ASP.NET Core Identity `PasswordHasher<User>`, PBKDF2, salted) | Offline cracking if the database leaks |
| **Device id** | `device-id.dat` on the client; `Clips.DeviceId`, `RefreshTokens.DeviceId` | Links clips and sessions to one install; used for echo suppression |
| **User email** | `Users.Email`, JWT `email` claim | Identifies the account; enables phishing and enumeration |

Supporting secrets (JWT signing key, database credentials) are configuration, not user data, but compromise of either defeats every control above. They are validated at startup (`JwtOptions.Validate`) and supplied through `.env`, which is gitignored.

## 2. Trust boundaries

```
[Desktop / Android / Browser]        untrusted, user-controlled
        │  HTTPS (remote) or cleartext loopback (dev only)
        ▼
[Cloudflare quick tunnel / nginx]    TLS terminates at Cloudflare; edge can read plaintext
        │  loopback / private network
        ▼
[Omnia API + SignalR hub]            trusted compute, non-root, read-only container
        │  loopback-only PostgreSQL connection
        ▼
[PostgreSQL]                         trusted storage, not reachable from the internet
```

| Boundary | What crosses it | Enforced controls |
|---|---|---|
| **Client devices** | Credentials, tokens, clip text | HTTPS-only remote (`ApiOptions.Validate`), encrypted token/cache at rest, Android app sandbox |
| **Public tunnel / nginx** | TLS-terminated HTTP, WebSocket upgrade, `?access_token=` for the hub | HSTS, `$uri`-only access logs, body limit 64k, hub token scoped to `/hubs/clips` |
| **API** | Authenticated REST and SignalR traffic | JWT validation, per-request session check, rate limits, per-user query scoping |
| **PostgreSQL** | SQL over a loopback socket | Bound to `127.0.0.1`, internal compose network only, non-root API |
| **Android app sandbox** | App-private files (tokens, device id, cache) | `allowBackup=false`, `dataExtractionRules` exclude all domains, `network_security_config` cleartext only for loopback |

## 3. STRIDE analysis

| Category | Threat | Omnia scenario | Current mitigation | Residual |
|---|---|---|---|---|
| **Spoofing** | Forged or stolen access token | Attacker replays a JWT captured from a client | HMAC-SHA256 signature with a validated ≥32-byte secret; 15-minute lifetime; `sid` and `ver` claims checked against the session row on **every** request (`AuthServiceCollectionExtensions.ValidateSessionAsync`) | A token stolen and used within 15 minutes works until the session is revoked |
| **Spoofing** | Credential stuffing / password guessing | Botnet tries leaked email/password pairs | 20 requests/minute per client address on `/auth/*`; 5 failures in 5 minutes lock the account (`LoginThrottle`); generic `401 Invalid email or password`; auth-failure counter and alert | Distributed attempts across many IPs still reach the per-account lockout, which also enables lockout DoS |
| **Spoofing** | Hub token replay | `?access_token=` copied from a proxy log or browser history | Hub token is a separate 60-second, `omnia-clients:hub` audience token; access tokens are rejected on the hub (`token_type` claim); nginx logs `$uri`, not `$request_uri` | Usable for up to 60 seconds if captured live |
| **Tampering** | Clip modification in transit | MITM rewrites a clip on the wire | TLS for every non-loopback host (`ApiOptions` rejects plaintext); server assigns `Id`, `Sequence`, `CreatedAt`; Android cleartext limited to `localhost`/`127.0.0.1`/`::1` | Tunnel edge terminates TLS; a compromised edge can alter traffic |
| **Tampering** | Refresh-token replay | Stolen refresh token used to mint new sessions | 48-byte random token, stored only as SHA-256; rotated on every use (`AuthService.RefreshAsync`); session row revoked on logout, logout-all, password change | A stolen token used before the legitimate client refreshes wins the race; detection is not automated |
| **Tampering** | APK replacement | Attacker redistributes a modified APK | Release-signed APK (v1+v2+v3, `CN=Omnia`, RSA 2048); `debuggable=false`; keystore gitignored | Sideloading an unsigned/modified build is still possible if the user disables verification |
| **Repudiation** | User denies creating or deleting a clip | Dispute over who wrote a clip | Clips are scoped to the authenticated user; monotonic `Sequence` and `CreatedAt`; request logs carry method, path, status, duration, and a **hashed** user id | No per-clip audit trail of reads; deleted clips leave no tombstone |
| **Information disclosure** | XSS reads browser tokens | Script on the origin reads `sessionStorage` | Tokens live in `sessionStorage` (not `localStorage`), cleared on sign-out; 15-minute access token; rotation and revocation limit the window | `sessionStorage` is plaintext and script-readable; **no CSP is configured** |
| **Information disclosure** | Clipboard snooping | Malicious app or clipboard manager reads copied text | Android polls only while the app is focused; pause toggle stops upload and apply; 8 KiB cap; no local clipboard history; `ClipboardWriteGuard` prevents re-upload loops | Any focused app or OEM clipboard manager can read the same clipboard; a password copied while sync is on is uploaded |
| **Information disclosure** | Token or clip leakage through logs | Proxy or API logs capture a token, body, or clip text | `log_format omnia_redacted` logs `$uri` only; API logs method/path/status/duration and a hashed user id; no headers or bodies | Platform/CDN/crash logs outside this repo can still capture URLs or memory |
| **Information disclosure** | Database or backup exposure | Stolen volume or backup file | PostgreSQL bound to loopback; optional AES-256 backup encryption (`deploy/backup.sh`); container runs non-root with a read-only root filesystem | At-rest encryption is delegated to PostgreSQL/volume encryption; no application-level encryption |
| **Denial of service** | Auth or API flood | Attacker saturates `/auth/login` or `/clips` | Fixed-window limits: 20/min on `/auth/*`, 300/min on the API, per client address; `429` with `Retry-After`; `X-Forwarded-For` trusted only from known proxies | Single-instance in-memory limits; no WAF or upstream DDoS protection |
| **Denial of service** | Resource exhaustion through clips | One account floods storage or SignalR frames | 8 KiB content limit, 30 KiB serialized broadcast, 10,000 clips per user, 90-day retention sweep | A user can still consume their own quota and bandwidth |
| **Denial of service** | Hub connection exhaustion | Many unauthenticated or half-open WebSockets | Hub requires a valid 60-second hub token; connection lifetime bounded by token and session checks | No global connection cap or backplane; a single instance is the ceiling |
| **Elevation of privilege** | Cross-user data access | Attacker requests another user's clip by id | Every clip query and delete is scoped by the authenticated `UserId`; SignalR groups are per user (`ClipHub.GroupName(userId)`) | A bug in a future query that omits the scope would not be caught at runtime |
| **Elevation of privilege** | Revoked session keeps working | Stolen token used after sign-out | Session row is validated on every request; logout, logout-all, and password change revoke immediately; `TokenVersion` invalidates all access tokens | In-flight requests already past authentication complete normally |
| **Elevation of privilege** | Container escape / host compromise | Attacker with code execution in the API container | Non-root user, read-only root filesystem, dropped capabilities, memory/CPU limits, loopback-only database | Host-level compromise is out of scope for the application |

## 4. Abuse cases

| Abuse case | Attacker goal | Walkthrough | Control in place | Residual |
|---|---|---|---|---|
| **Credential stuffing** | Account takeover | Replay leaked credentials against `/auth/login` from many addresses | Per-IP 20/min; 5-failure/5-minute per-email lockout; uniform 401; failure metric with alert | Slow, distributed attempts below the lockout threshold |
| **Stolen refresh token** | Persistent access | Copy `token.dat` or `sessionStorage`, call `/auth/refresh` | Token stored as SHA-256 server-side; single-use rotation; session revocation; 30-day sliding expiry | Whoever refreshes first keeps the session; the victim's next refresh fails |
| **XSS on browser client** | Token and clip theft | Inject script into the WASM origin, read `sessionStorage`, call the API | CSP + HSTS at nginx; 15-minute access token; rotation; immediate revocation on logout; no `localStorage` persistence | A same-origin script or browser extension can still read `sessionStorage` and exfiltrate tokens and rendered clips before revocation |
| **Tunnel MITM** | Read or modify credentials and clips | Compromise or impersonate the public tunnel endpoint | HTTPS-only remote base URLs; HSTS at nginx; encrypted outbound cloudflared tunnel; hub token short-lived | TLS terminates at Cloudflare's edge, so the edge can see plaintext; no certificate pinning |
| **APK tampering** | Backdoored client | Re-sign or patch the APK and distribute it | Release signature v1+v2+v3; `debuggable=false`; no secrets embedded | Users who disable signature verification or install from untrusted sources are exposed |
| **Clipboard snooping** | Capture secrets | Another app or clipboard manager reads the clipboard Omnia syncs | Foreground-only polling on Android; user pause toggle; 8 KiB cap; no clipboard history stored | Any app with clipboard access on the same device can read the same content |
| **Replay of hub token** | Subscribe to another user's clips | Capture `?access_token=` and open `/hubs/clips` | 60-second hub-audience token; rejected on REST; access tokens rejected on the hub; per-user groups | Live capture within 60 seconds grants read access to that user's new clips |
| **Account enumeration** | Discover registered emails | Compare responses from register/login | Login returns a uniform 401 for unknown email and wrong password | `POST /auth/register` returns `409 Email already registered`, which confirms an address exists |

## 5. Residual risks and out of scope

**Not implemented, accepted for v1.0:**

- **No end-to-end encryption.** Clip text is readable by the API and by the tunnel edge; at-rest protection is PostgreSQL/volume encryption.
- **No MFA.** A single password protects the account.
- **No password reset.** There is no email delivery or recovery flow; a forgotten password currently requires operator intervention.
- **Account deletion is implemented** at `POST /auth/delete` (password-confirmed; clips and sessions cascade).
- **iOS hardening not verified.** The iOS head is not built or tested in this environment.
- **No external penetration test or load test.**
- **CSP/HSTS are set** by `deploy/omnia-web.conf`; `sessionStorage` tokens remain script-readable (mitigated, not encrypted).
- **Optional certificate pinning** (`OMNIA_API_CERT_PIN`, SPKI SHA-256) is available; it is not enabled for the ephemeral tunnel URL.
- **Android tokens use the Android Keystore** (`AndroidKeystoreTokenStore`); StrongBox is not required. A rooted device can still read app-private files.
- **Single-instance design.** `LoginThrottle` is in-process and SignalR has no backplane.
- **`FLAG_SECURE` is set** on the Android activity, blocking screenshots and recents previews.

**Out of scope:** host/OS compromise, physical device seizure, malicious insiders with database access, and denial-of-service at the network edge.

## 6. Control-to-evidence map

| Control | Enforced by |
|---|---|
| 15-minute access token | `src/Omnia.Api/Auth/JwtOptions.cs` (`Lifetime`) |
| Rotating refresh token stored as SHA-256 | `src/Omnia.Api/Auth/TokenHashing.cs`, `Services/AuthService.cs` |
| Immediate revocation (logout, logout-all, password change) | `AuthService`, `AuthServiceCollectionExtensions.ValidateSessionAsync` |
| 60-second hub token | `JwtOptions.HubTokenLifetime`, `AuthController.HubToken` |
| Login throttle (5 failures / 5 minutes) | `src/Omnia.Api/Services/LoginThrottle.cs` |
| Rate limits (20/min auth, 300/min API) | `src/Omnia.Api/Program.cs` |
| Encrypted token and clip cache | `src/Omnia.Client/Services/FileTokenStore.cs`, `FileClipCache.cs` |
| Release-signed APK | `docs/releases.md`, `artifacts/` (gitignored keystore) |
| `allowBackup=false` and backup exclusion | `src/Omnia.Client.Android/Properties/AndroidManifest.xml`, `Resources/xml/data_extraction_rules.xml` |
| HTTPS-only remote, cleartext loopback only | `src/Omnia.Client/Services/ApiOptions.cs`, `Resources/xml/network_security_config.xml` |
| Log redaction | `deploy/nginx.conf`, `src/Omnia.Api/Telemetry/` |
