# Security Verification — Omnia MVP v1

**Date:** 2026-12-04  
**Branch:** `v1.0_dev`  
**Scope:** API, desktop/browser client, compose stack, and the security fixes tracked in issues #1-#16.

This is an evidence-based security review of the repository, not a third-party penetration test. Every claim
below is reproducible with the commands in this document.

## 1. Automated checks

| Check | Command | Result |
|---|---|---|
| Vulnerable NuGet packages | `dotnet list <project> package --vulnerable --include-transitive` | **No vulnerable packages** for API, client, API tests, and client tests |
| Tracked secrets | `git grep` for JWT/database/private-key patterns | **No tracked secret values**; only documentation placeholders and test values |
| Environment file | `git check-ignore -v .env` | `.env` is ignored; `.env.example` ships empty secrets |
| Client tests | `dotnet test tests/Omnia.Client.Tests` | **163 passed, 0 failed** |
| API tests | `dotnet test tests/Omnia.Api.Tests` | **106 passed, 0 failed** |
| Container build context | `.dockerignore` + CI canary test | `.env`, `.git`, `**/bin`, `**/obj` excluded |

Reproduce the package scan:

```bash
for p in src/Omnia.Api/Omnia.Api.csproj src/Omnia.Client/Omnia.Client.csproj \
         tests/Omnia.Api.Tests/Omnia.Api.Tests.csproj tests/Omnia.Client.Tests/Omnia.Client.Tests.csproj; do
  dotnet list "$p" package --vulnerable --include-transitive
done
```

## 2. Security controls and evidence

| Control | Implementation | Test evidence |
|---|---|---|
| Password storage | `PasswordHasher<User>`; plaintext never persisted | `AuthServiceTests.Register_StoresHashAndReturnsToken` |
| Password policy | 8-128 characters, 254-character email, validated before hashing | `AuthRateLimitTests.OversizedCredentials_AreRejectedBeforeHashing`, `InvalidRegistrationInput_Returns400` |
| Auth rate limiting | 20 requests/minute per address on `/auth/*`; 300/minute on the API | `AuthRateLimitTests.RepeatedLogins_FromOneAddress_Return429WithRetryAfter` |
| Per-account lockout | 5 failures in 5 minutes; bounded cache lifetime | `AuthRateLimitTests.RepeatedWrongPasswords_LockTheAccount...`, `LoginThrottleTests` |
| Access-token lifetime | 15 minutes; session id and token version claims | `AuthSessionTests.Register_ReturnsRefreshTokenAndShortLivedAccessToken` |
| Refresh rotation | Random 48-byte token, stored as SHA-256 hash, rotated on use | `AuthSessionTests.Refresh_RotatesRefreshTokenAndKeepsAccessWorking` |
| Immediate revocation | Session row checked on every request; logout, logout-all, password change | `AuthSessionTests.Logout_RevokesAccessTokenAndRefreshTokenImmediately`, `LogoutAll_...`, `ChangePassword_...` |
| Hub credential scope | 60-second hub-audience token; access tokens cannot open the hub | `JwtTokenTests.CreateHubToken_...`, `ClipHubTests.ClipHub_WithAccessTokenInsteadOfHubToken_FailsToConnect` |
| Secret validation | Missing, short, low-entropy, and known placeholder secrets rejected at startup | `JwtTokenTests.Validate_ExamplePlaceholderSecret_Throws`, `Validate_WeakSecrets_Throw` |
| Transport | Non-loopback `http://` base URLs rejected before any request | `ApiOptionsTests` |
| Token at rest | Desktop: DPAPI on Windows, AES-GCM + per-user 0600 key elsewhere. Browser: plaintext `sessionStorage` (script-readable, not encrypted) | `FileTokenStoreTests` (desktop); browser storage is a manual check |
| Clip read cache at rest | Desktop: newest 200 clips / 256 KiB in `clip-cache.dat`, DPAPI or AES-GCM with a 0600 key, cleared on sign-out and session expiry; never logged. Browser: no cache | `FileClipCacheTests`, `ClipSyncServiceTests.StopAsync_ClearsCacheAndClips`, `SessionExpired_ClearsCache` |
| Log redaction | Request logs contain method, path (no query), status, duration, hashed user id | `ObservabilityTests.RequestLog_DoesNotContainQueryStringOrToken` |
| Clip limits | 8 KiB content, 30 KiB serialized broadcast, 10k clip quota, 90-day retention | `ClipLimitTests` |
| User isolation | Every clip query is scoped by the authenticated user id | `ClipsEndpointTests`, `ClipHubTests` |
| Container hardening | Loopback-only PostgreSQL, non-root API, read-only root FS, dropped capabilities, limits | `docker-compose.yml`, `src/Omnia.Api/Dockerfile` |
| Dependency and secret hygiene | `.dockerignore`, no tracked `.env`, no vulnerable packages | CI `Docker context` step; package scan above |

## 3. Changes made for this review

| Change | Reason |
|---|---|
| Access tokens shortened to 15 minutes; rotating refresh tokens added | A 7-day stateless token could not be revoked |
| Session row (`sid`), token version (`ver`), logout-all and password change | Makes sign-out, lost devices, and password changes effective immediately |
| Hub-scoped 60-second tokens | A long-lived access token no longer appears in the SignalR query string |
| Auth rate limiting and per-account lockout with bounded cache | Blocks credential stuffing and prevents unique-email cache growth |
| Encrypted token storage on desktop; browser moved to `sessionStorage` | A copied token file no longer yields a long-lived bearer token. Browser tokens stay XSS-readable, so they are short-lived and rotated |
| HTTPS validation in the client | Prevents cleartext credentials/clips to a remote relay |
| Clip size, broadcast size, quota, and retention limits | Prevents one client from exhausting memory, disk, or SignalR frames |
| Structured logs without query strings, headers, or bodies | Tokens and clip contents cannot leak through logs |
| Loopback-only PostgreSQL, non-root API, read-only containers | Reduces exposure if the host or app is compromised |
| `.dockerignore` and secret validation | Secrets and stale host artifacts never enter a build context |

## 4. Residual risks

- **Single-instance design.** `LoginThrottle` is in-process and SignalR has no backplane. This is deliberate in
  `Architecture.MD`; a multi-instance deployment needs a distributed cache and a backplane.
- **No end-to-end encryption.** The relay can read clip content by design; at-rest protection is the database's
  responsibility. This remains out of MVP scope.
- **Browser storage.** `sessionStorage` holds the tokens in plaintext and is script-readable, so XSS on the
  origin can read them. Short token lifetimes, refresh rotation, and revocation are the current mitigations. A
  strict CSP is a **recommended hardening step, not currently configured**: neither
  `src/Omnia.Client.Browser/wwwroot/index.html` nor `deploy/nginx.conf` sends a `Content-Security-Policy`
  header. An httpOnly cookie would require a same-site deployment.
- **Mobile heads** were not built in this environment because the Android/iOS workloads are not installed.
- **No third-party penetration test or load test** has been performed.

## 5. Reporting

Do not open a public issue for a vulnerability. Use GitHub's private security advisory flow for
`Welazure/Omnia`, or contact the maintainer directly.
