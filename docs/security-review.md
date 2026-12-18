# Security Verification — Omnia MVP v1

**Date:** 2026-12-04  
**Branch:** `v1.0_dev`  
**Scope:** API, desktop/browser client, compose stack, and the security fixes tracked in issues #1-#16.

This is an evidence-based security review of the repository, not a third-party penetration test. Every claim
below is reproducible with the commands in this document.

## Four required protections (2026-12-11)

| Requirement | Control | Evidence |
|---|---|---|
| **Perlindungan data** | Session token and clip cache encrypted at rest (DPAPI on Windows; AES-GCM with a per-user 0600 key elsewhere); Android tokens use the Android Keystore; app-private storage; cloud backup and device transfer disabled (`allowBackup=false`, `dataExtractionRules`); vault lock hides clips until Windows Hello/fingerprint; PostgreSQL loopback-only; request logs redact query/body and hash the user id | `FileTokenStore`, `AndroidKeystoreTokenStore`, `FileClipCache`, `AndroidManifest.xml`, `data_extraction_rules.xml`, `docker-compose.yml`, `ObservabilityTests` |
| **Sesi pengguna** | 15-minute access token; 48-byte rotating refresh token stored only as SHA-256 hash; session id + token version claims; immediate revocation on logout, logout-all, and password change; 60-second hub token; 5-failure lockout | `AuthService`, `AuthSessionTests`, `JwtTokenTests`, `LoginThrottleTests` |
| **Komunikasi jaringan** | HTTPS for every non-loopback host; Android cleartext only for loopback; API bound to loopback; CORS allow-list; hub token scoped to the hub | `ApiOptions`, `network_security_config.xml`, `docker-compose.yml`, `CorsTests`, `ClipHubTests` |
| **Paket aplikasi** | Release-signed APK (`CN=Omnia`, RSA 2048, v1+v2+v3 schemes); `debuggable=false`; `allowBackup=false`; `FLAG_SECURE`; no secrets in the package; network security config; vault lock is a local UI gate | `apksigner verify --print-certs`, `aapt dump xmltree`, `docs/releases.md` |

### Release signing (2026-12-11)

- Artifact: `artifacts/omnia-android-1.0.0-release.apk`, SHA-256 `b60b4a5b…`, 48,832,882 bytes.
- Signer: `CN=Omnia, OU=Mobile, O=Omnia, L=Jakarta, ST=Jakarta, C=ID`.
- Verified schemes: v1 (JAR), v2 (APK Signature Scheme v2), v3; `Verifies`.
- Manifest: `allowBackup=false`, `dataExtractionRules` present, `networkSecurityConfig` present, `debuggable` absent (release default false).
- Keystore: `artifacts/keystore/omnia-release.jks`, alias `omnia`, password in `artifacts/keystore/password.txt`; both gitignored and never committed.

### Trust model and open gaps

- The public demo URL is a **Cloudflare quick tunnel**: TLS terminates at Cloudflare's edge, which forwards over the outbound `cloudflared` tunnel to nginx. The Cloudflare edge can see plaintext; for production use a named Cloudflare tunnel with access controls or self-hosted TLS on the relay.
- Browser tokens live in plaintext `sessionStorage`; CSP/HSTS are now set, but XSS can still read the token. Short lifetimes, rotation, and revocation reduce the window but do not encrypt it.
- Database at-rest encryption is delegated to PostgreSQL/volume encryption; there is no end-to-end encryption by design.
- Android backup is disabled, but a rooted device or a compromised app sandbox can still read app-private files; the vault lock is a local UI gate, not a server control.

## Related analyses

- [OWASP Top 10 (2021)](owasp-top10.md)
- [OWASP MASVS v2.0](masvs.md)

## 1. Automated checks

| Check | Command | Result |
|---|---|---|
| Vulnerable NuGet packages | `dotnet list <project> package --vulnerable --include-transitive` | **No vulnerable packages** for API, client, API tests, and client tests |
| Tracked secrets | `git grep` for JWT/database/private-key patterns | **No tracked secret values**; only documentation placeholders and test values |
| Environment file | `git check-ignore -v .env` | `.env` is ignored; `.env.example` ships empty secrets |
| Client tests | `dotnet test tests/Omnia.Client.Tests` | **254 passed, 0 failed** |
| API tests | `dotnet test tests/Omnia.Api.Tests` | **109 passed, 0 failed** |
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
