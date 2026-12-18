# OWASP Top 10 (2021) Analysis — Omnia

**Date:** 2026-12-18  
**Scope:** ASP.NET Core API, Avalonia Desktop/Android/iOS/Browser clients, nginx/Tailscale/Cloudflare Tunnel deployment, PostgreSQL.  
**Method:** static review of code and deployment, unit/integration tests, NuGet vulnerability scan, APK inspection (`apksigner`, `aapt`). This is an engineering self-assessment, not a penetration test or certification.

## Summary

| # | Risk | Status | Residual risk |
|---|---|---|---|
| A01 | Broken Access Control | **Mitigated** | No admin surface; every clip query is user-scoped and tested. |
| A02 | Cryptographic Failures | **Partial** | TLS, DPAPI/AES-GCM, PBKDF2, refresh-token hashing; browser tokens are plaintext `sessionStorage`; DB at-rest encryption is delegated. |
| A03 | Injection | **Mitigated** | EF Core parameterization, no user-controlled raw SQL (the only raw SQL is a constant `SELECT 1` health probe), input validation, 8 KiB cap, logs redact query/body. |
| A04 | Insecure Design | **Partial** | Server-authoritative design, short tokens, rotation, revocation; STRIDE/abuse cases in `docs/threat-model.md`; no external design review. |
| A05 | Security Misconfiguration | **Partial** | Secrets validated, non-root/read-only API, loopback binds, CORS allow-list; web host sets CSP/HSTS; the demo tunnel terminates TLS at Cloudflare's edge. |
| A06 | Vulnerable and Outdated Components | **Partial** | No vulnerable NuGet packages (`Microsoft.Bcl.Cryptography` pinned to 10.0.16); CI adds SBOM and Trivy image scan; base images still use tags. |
| A07 | Identification and Authentication Failures | **Mitigated** | PBKDF2 password hashing, 8–128 character policy, 5-failure lockout, auth rate limit, 15-minute JWT, rotating refresh tokens, immediate revocation. No MFA/password reset (out of scope). |
| A08 | Software and Data Integrity Failures | **Partial** | Release-signed APK v1+v2+v3; CI SBOM; no dependency signature or auto-update. |
| A09 | Security Logging and Monitoring Failures | **Partial** | Request logs redact query/body and hash user id; auth failures log a truncated email hash and increment `omnia.auth.failures`; no bundled collector/alerting. |
| A10 | Server-Side Request Forgery | **N/A** | The API does not fetch user-supplied URLs. |

## A01 — Broken Access Control

- Every clip query and hub operation is scoped by the authenticated user id from the JWT; there is no admin or cross-user surface.
- The hub requires a 60-second hub-audience token; access tokens cannot open the hub (`ClipHubTests`).
- Tests cover user isolation for list/create/delete and hub fan-out (`ClipsEndpointTests`, `ClipHubTests`).
- **Gap:** if roles or sharing are added, add an authorization matrix test set.

## A02 — Cryptographic Failures

- HTTPS is required for every non-loopback host; Android cleartext is limited to loopback, and `ApiOptions` rejects remote plaintext.
- Desktop token/cache: DPAPI on Windows; AES-GCM with a per-user 0600 key elsewhere. Android files are app-private.
- Passwords: ASP.NET Core `PasswordHasher<User>` (PBKDF2-HMAC-SHA256). Refresh tokens: 48 random bytes, stored only as SHA-256.
- **Gaps:** browser tokens live in plaintext `sessionStorage`; database at-rest encryption is delegated to PostgreSQL/volume encryption; the demo tunnel terminates TLS at the relay edge; there is no end-to-end encryption by design.

## A03 — Injection

- EF Core LINQ for all user-facing queries; no user-controlled raw SQL or string-built queries. The only raw SQL is the constant readiness probe `ExecuteSqlRawAsync("SELECT 1")`, which takes no input.
- Input validation: 8 KiB clip cap, 30 KiB broadcast cap, 8–128 character password, 254-character email, bounded page sizes.
- Request logs contain method, path without query, status, duration, and a hashed user id; tokens/bodies are not logged.
- No shell/process execution with user input.
- **Gap:** none material.

## A04 — Insecure Design

- Server remains authoritative; clients cache only what they have read; deletes and reorders are server-ordered; reconnect re-fetches the first page.
- Short access tokens, rotating refresh tokens, immediate revocation, hub-scoped tokens, rate limits, and per-account lockout are design controls, not patches.
- **Gap:** the STRIDE/abuse-case analysis is in `docs/threat-model.md`; it has not had an external design review.

## A05 — Security Misconfiguration

- Startup rejects missing, short, low-entropy, or known placeholder JWT secrets; `.env` is gitignored and 0600 on the host.
- API container runs non-root with a read-only root filesystem, dropped capabilities, and loopback-only PostgreSQL.
- CORS is an explicit allow-list; API and database ports are not publicly exposed.
- `deploy/nginx.conf` sets HSTS for the API host.
- **Gaps:** CSP/HSTS are set by `deploy/omnia-web.conf`; the live demo uses a Cloudflare quick tunnel (TLS terminates at Cloudflare's edge; the origin is HTTP over the outbound tunnel); the tunnel APK and submission APK are release-signed.

## A06 — Vulnerable and Outdated Components

- `dotnet list package --vulnerable --include-transitive` reports no vulnerable packages for API, client, and test projects.
- Android targets API 36; .NET 10 current servicing.
- **Gaps:** `.github/workflows/security.yml` adds an SBOM and a Trivy image scan; base images still use tags; the Android APK has no SBOM.

## A07 — Identification and Authentication Failures

- PBKDF2 password hashing; passwords never stored or logged.
- 8–128 character policy; 254-character email bound; oversized credentials rejected before hashing.
- Auth rate limit 20/minute per address; per-account lockout after 5 failures in 5 minutes with bounded cache.
- 15-minute access token with session id and token version; 48-byte rotating refresh token stored as SHA-256; logout, logout-all, and password change revoke immediately.
- **Gaps:** no MFA, no password reset, no breached-password check. These are out of scope for v1.0 and should be added before public multi-tenant use.

## A08 — Software and Data Integrity Failures

- Android submission APK is release-signed (`CN=Omnia`) with v1+v2+v3 schemes; `debuggable=false`, `allowBackup=false`.
- No secrets are embedded in the package; the API base URL is a build-time constant.
- CI builds and tests the API and client.
- **Gaps:** CI generates an SBOM; there is no dependency signature verification or auto-update channel; release assets are uploaded manually.

## A09 — Security Logging and Monitoring Failures

- Request logs include method, path (no query), status, duration, and hashed user id; tokens and bodies are excluded.
- Auth throttling and lockout are enforced but not alerted.
- **Gaps:** auth failures log a truncated email hash and increment `omnia.auth.failures`; there is no bundled collector, alerting, or SIEM.

## A10 — Server-Side Request Forgery

- The API does not fetch user-supplied URLs, webhooks, or remote images; clips are stored text only.
- **N/A** for the current feature set. Revisit if link previews or file imports are added.

## Remediation priorities

1. Add account deletion and a privacy policy (also MASVS-PRIVACY).
2. Add CSP/HSTS to the web host and document the tunnel trust model.
3. Add container image scanning and an SBOM to CI.
4. Add centralized auth-failure monitoring/alerting.
5. Run a formal threat-model/abuse-case workshop before sharing or file support.
6. Consider MFA and password reset if the app moves beyond a course/self-hosted deployment.

## Related

- [OWASP MASVS v2.0 analysis](masvs.md)
- [Security verification](security-review.md)
