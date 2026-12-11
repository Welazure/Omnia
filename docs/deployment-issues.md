# Deployment Issue Traceability

All deployment findings from the review are tracked in GitHub and closed. This table maps each issue to the
code that resolves it and the test that proves it.

| Issue | Problem | Resolution | Evidence |
|---|---|---|---|
| [#1](https://github.com/Welazure/Omnia/issues/1) | API served traffic after migrations failed; `/health` ignored the database | Startup now fails on migration errors; `/live` is liveness, `/ready` checks the database and pending migrations | `Program.cs`, `Infrastructure/DatabaseMigrator.cs`, `Infrastructure/DatabaseReadinessHealthCheck.cs`; `StartupMigrationTests` |
| [#2](https://github.com/Welazure/Omnia/issues/2) | Concurrent API starts raced on schema DDL | One-shot `migrate` job plus `pg_advisory_lock`; the API refuses to start with pending migrations | `docker-compose.yml`, `DatabaseMigrator.cs`; `StartupMigrationTests.TwoApis_StartSimultaneously...` |
| [#3](https://github.com/Welazure/Omnia/issues/3) | Example JWT secret passed length validation | Startup rejects missing, short, low-entropy, and known placeholder secrets | `Auth/JwtOptions.cs`; `JwtTokenTests.Validate_ExamplePlaceholderSecret_Throws`, `Validate_WeakSecrets_Throw` |
| [#4](https://github.com/Welazure/Omnia/issues/4) | Seven-day JWTs could not be revoked | 15-minute access tokens, rotating refresh tokens, session id/token version, logout, logout-all, password change | `Auth/JwtTokenService.cs`, `Services/AuthService.cs`, `Auth/AuthServiceCollectionExtensions.cs`; `AuthSessionTests` |
| [#5](https://github.com/Welazure/Omnia/issues/5) | No auth throttling or credential length caps | Per-address rate limiter, per-email lockout, 254/128-character caps, 8-character minimum, bounded throttle cache | `Program.cs`, `Controllers/AuthController.cs`, `Services/LoginThrottle.cs`; `AuthRateLimitTests`, `LoginThrottleTests` |
| [#6](https://github.com/Welazure/Omnia/issues/6) | Large clips persisted then broke the SignalR broadcast | 8 KiB content limit and 30 KiB serialized-frame check before persistence | `Shared/Contracts/ClipLimits.cs`, `Controllers/ClipsController.cs`; `ClipLimitTests` |
| [#7](https://github.com/Welazure/Omnia/issues/7) | `GET /clips` returned unbounded history | Cursor pagination (`limit`/`before`), `(UserId, Sequence DESC)` index, 10k quota, 90-day retention | `Services/ClipService.cs`, `Services/ClipRetentionService.cs`, migrations; `ClipLimitTests` |
| [#8](https://github.com/Welazure/Omnia/issues/8) | PostgreSQL published publicly; API ran as root | PostgreSQL bound to `127.0.0.1` and an internal network; non-root API; read-only FS; dropped capabilities; CPU/memory/PID limits; restart policy | `docker-compose.yml`, `src/Omnia.Api/Dockerfile` |
| [#9](https://github.com/Welazure/Omnia/issues/9) | No backup/restore path; `down -v` destroyed data | `deploy/backup.sh` (gzip, retention, optional rclone, optional encryption) and `deploy/restore.sh` with a documented drill | `deploy/README.md`, `HowToRun.md` section 7 |
| [#10](https://github.com/Welazure/Omnia/issues/10) | Clients defaulted to plaintext HTTP | Non-loopback HTTP is rejected before the first request; HTTPS reverse proxy and WebSocket config documented | `Client/Services/ApiOptions.cs`; `ApiOptionsTests` |
| [#11](https://github.com/Welazure/Omnia/issues/11) | Tokens stored in plaintext on disk/localStorage | Desktop: DPAPI on Windows, AES-GCM + per-user 0600 key elsewhere. Browser: plaintext `sessionStorage` (script-readable), short access tokens, rotating refresh tokens | `Client/Services/FileTokenStore.cs`, `Client.Browser/Services/BrowserTokenStore.cs`; `FileTokenStoreTests` |
| [#12](https://github.com/Welazure/Omnia/issues/12) | Long-lived JWT in the hub query string | 60-second hub-audience token; proxy logs `$uri` (no query string); log-redaction test | `Controllers/AuthController.cs`, `Auth/AuthServiceCollectionExtensions.cs`, `deploy/nginx.conf`; `ClipHubTests`, `ObservabilityTests` |
| [#13](https://github.com/Welazure/Omnia/issues/13) | No telemetry, metrics, or alerting | OpenTelemetry traces/metrics, JSON request logs, readiness, Prometheus alerts, Grafana dashboard | `Program.cs`, `Telemetry/OmniaTelemetry.cs`, `deploy/observability/`; `ObservabilityTests` |
| [#14](https://github.com/Welazure/Omnia/issues/14) | No transient DB retry or timeout policy | `EnableRetryOnFailure` (5 attempts), command timeout, pool size, 503 + `Retry-After` mapping | `Program.cs`, `Infrastructure/DatabaseExceptionHandler.cs`; `DatabaseExceptionHandlerTests` |
| [#15](https://github.com/Welazure/Omnia/issues/15) | Expired token left a dead workspace | 401/hub-close detection, refresh-once, session-expiry notice, token clear, stop sync, return to login | `Client/Services/ApiClient.cs`, `RealtimeClient.cs`, `ViewModels/ShellViewModel.cs`; `ApiClientTests`, `RealtimeClientTests`, `ShellViewModelTests` |
| [#16](https://github.com/Welazure/Omnia/issues/16) | `.env` and host `bin/obj` entered the Docker context | `.dockerignore` excludes secrets, VCS, and build output; CI canary verifies the context | `.dockerignore`, `.github/workflows/ci.yml` |

## Verification

```bash
gh issue list --state all --limit 20
dotnet test tests/Omnia.Client.Tests   # 244 passed
dotnet test tests/Omnia.Api.Tests      # 106 passed
```

All 16 issues are `CLOSED / COMPLETED`. The deployment runbook is `deploy/README.md`; the operational entry
point is `HowToRun.md`.
