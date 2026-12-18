## Current verification (2026-12-18, `main`)

| Suite | Result |
|---|---|
| `Omnia.Client.Tests` | **257 passed, 0 failed** |
| `Omnia.Api.Tests` | **109 passed, 0 failed** |
| Total | **366 tests, 0 failed** |
| `Omnia.E2E.Tests` | **8 passed, 0 failed** (desktop UI, real API + PostgreSQL) |
| Android smoke E2E | **PASS** on the release-signed tunnel APK (emulator-5554, 2026-12-17) |
| Cloudflare E2E | **PASS**: web, Android, and desktop sign-in, real-time sync, validation (2026-12-17) |
| Biometric vault lock | **PASS**: Android fingerprint and Windows Hello lock/unlock/auto-lock (2026-12-18) |
| Desktop ↔ Android sync | **Manual PASS**: an Android clip appeared on Desktop and a Desktop clip/clipboard appeared on Android (same account, 2026-12-11) |

The client suite grew from 163 to 257 after the encrypted read cache, offline cold start,
crash-notification work, and corrupt-token recovery tests. The run below is the original `v1.0_dev` snapshot and is kept as history.

---

# Fresh-Clone Verification — v1.0_dev

**Date:** 2026-12-04  
**Commit:** `81fa200` (`v1.0_dev`)  
**Environment:** Windows 11, .NET SDK 10.0.103, Docker 29.9.3

This is the reproducible "fresh clone" check requested by the delivery brief. It starts from the remote branch,
not the working tree, and does not rely on any local `bin/`, `obj/`, or `.env`.

## 1. Clone

```bash
git clone --branch v1.0_dev --depth 1 https://github.com/Welazure/Omnia.git omnia-fresh
cd omnia-fresh
git log --oneline -1
# 81fa200 docs(mvp): add security, incident, architecture, and release evidence
```

## 2. Build

```bash
for p in src/Omnia.Api/Omnia.Api.csproj src/Omnia.Client/Omnia.Client.csproj \
         tests/Omnia.Api.Tests/Omnia.Api.Tests.csproj tests/Omnia.Client.Tests/Omnia.Client.Tests.csproj; do
  dotnet build "$p" --nologo -v minimal
done
```

Result:

| Project | Warnings | Errors |
|---|---|---|
| `Omnia.Api` | 0 | 0 |
| `Omnia.Client` | 0 | 0 |
| `Omnia.Api.Tests` | 0 | 0 |
| `Omnia.Client.Tests` | 0 | 0 |

The mobile heads are excluded because the Android/iOS workloads are not installed in this environment; the
Desktop and Browser heads need no extra workloads.

## 3. Tests

```bash
dotnet test tests/Omnia.Client.Tests --nologo -v minimal
dotnet test tests/Omnia.Api.Tests --nologo -v minimal
```

Result:

```text
Passed!  - Failed: 0, Passed: 163, Skipped: 0, Total: 163 - Omnia.Client.Tests.dll (net10.0)
Passed!  - Failed: 0, Passed: 109, Skipped: 0, Total: 109 - Omnia.Api.Tests.dll (net10.0)
```

**269 tests, 0 failed.** The API suite used Testcontainers with PostgreSQL 17, so Docker was running.

## 4. Run the API

The API was started from the working tree against a throwaway PostgreSQL instance (port 55432) with a
verification-only database password and JWT secret:

```bash
ASPNETCORE_URLS=http://127.0.0.1:8080 \
ConnectionStrings__Default='Host=127.0.0.1;Port=55432;Database=omnia;Username=omnia;Password=verify-only-password' \
Jwt__Secret='omnia-local-verify-2026-abcdefghijklmnopqrstuvwxyz' \
Database__MigrateOnStartup=true \
dotnet run --project src/Omnia.Api --no-launch-profile
```

Observed:

```text
GET  /live                                    -> 200 Healthy
GET  /ready                                   -> 200 Healthy
POST /auth/register                           -> 200, access + refresh token
POST /clips                                   -> 201, clip id returned
GET  /clips?limit=10                          -> 200, count=1
DELETE /clips/{id}                            -> 204
GET  /clips?limit=10 (after delete)           -> 200, count=0
```

The API applied both EF migrations at startup, logged the expected first-run `__EFMigrationsHistory` probe, and
then served the full register -> create -> list -> delete flow. The Desktop client uses the same
`OMNIA_API_BASE_URL` path; it was not launched in this headless verification.

For the full Docker path, follow `HowToRun.md` sections 2-4. The compose file pins `postgres:17`; the local
verification used an already-present PostgreSQL image to avoid a network pull. Deployment to a VPS/RPi is
intentionally out of scope.

## 5. What this proves

- A clean checkout restores and builds without host `bin/`/`obj/` artifacts.
- The API and client test suites pass from the remote branch, not just the author's working tree.
- The Docker context excludes `.env`, `.git`, and build output (`.dockerignore`).
- The run path is the one documented in `HowToRun.md`; deployment to a VPS/RPi is intentionally out of scope.

## Security hardening (2026-12-18)

| Check | Result |
|---|---|
| Client tests | **257 passed, 0 failed** |
| API tests | **109 passed, 0 failed** |
| Total | **366 passed, 0 failed** |
| Vault lock tests | 3 passed; corrupt token/key tests added (3) |
| Account deletion tests | 3 API + 4 client |
| Windows Hello | Verified: prompt, unlock, workspace return, auto-lock (2026-12-18) |
| Android biometrics / Keystore | Verified: fingerprint lock/unlock/auto-lock/restart (2026-12-18) |
| Web CSP/HSTS | headers verified on sikobe nginx; importmap hash synced |
| Release APK | `b60b4a5b…`, 48,832,882 bytes (submission build) |

Android sign-in, session persistence, vault-lock enable, **Lock now**, fingerprint unlock, background auto-lock, and fingerprint re-unlock were verified on the emulator (API 35) with an enrolled fingerprint (PIN `1234`, finger 1). Windows Hello was verified on the Windows desktop build: Account showed "Windows Hello / fingerprint is available", **Lock now** opened the Windows Hello prompt, the user completed it with their PIN, and the workspace returned; auto-lock is wired to `MainWindow.Deactivated` and was confirmed working. Web sign-in and workspace were verified through the Cloudflare quick tunnel; the nginx CSP allows the inline importmap by SHA-256 and `scripts/update-web-csp.py` refreshes the hash. Cloudflare E2E passed on web, Android, and desktop.
