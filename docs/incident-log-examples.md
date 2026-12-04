# Safe Logs, Failure Causes, and Remediation

Omnia emits one structured JSON line per request plus targeted error logs. This document shows what a safe
production log looks like, how to read the common failure signatures, and what to do about each one.

## 1. What is safe to log

The API logs:

- HTTP method and **path only** (`/clips`, `/hubs/clips`), never the query string;
- status code, duration, and a 16-character SHA-256 prefix of the user id;
- exception type/message for infrastructure failures;
- migration and health-check state.

The API never logs request bodies, headers, bearer tokens, refresh tokens, passwords, or clip content. The
reverse-proxy example in `deploy/nginx.conf` logs `$uri` rather than `$request_uri` for the same reason.

## 2. Safe log examples

### Successful request

```json
{
  "Timestamp": "2026-12-04T10:15:22.418Z",
  "LogLevel": "Information",
  "Category": "Omnia.Api.Infrastructure.RequestLoggingMiddleware",
  "Message": "HTTP GET /clips responded 200 in 8 ms for user 4f2c9a1b7d3e0a61",
  "State": {
    "Method": "GET",
    "Path": "/clips",
    "StatusCode": 200,
    "ElapsedMs": 8,
    "UserId": "4f2c9a1b7d3e0a61"
  }
}
```

### Expired or revoked session

```json
{
  "Timestamp": "2026-12-04T10:16:03.102Z",
  "LogLevel": "Information",
  "Category": "Omnia.Api.Infrastructure.RequestLoggingMiddleware",
  "Message": "HTTP GET /clips responded 401 in 3 ms for user anonymous"
}
```

The response body is the generic `ProblemDetails` for invalid credentials. Do not add the token or the
`Authorization` header to the log to "debug" this.

### Rate limit

```json
{
  "Timestamp": "2026-12-04T10:17:44.900Z",
  "LogLevel": "Information",
  "Category": "Omnia.Api.Infrastructure.RequestLoggingMiddleware",
  "Message": "HTTP POST /auth/login responded 429 in 1 ms for user anonymous"
}
```

### Database outage

```json
{
  "Timestamp": "2026-12-04T10:18:12.771Z",
  "LogLevel": "Error",
  "Category": "Microsoft.EntityFrameworkCore.Update",
  "Message": "An exception occurred while iterating over the results of a query for context type 'OmniaDbContext'.",
  "Exception": "Npgsql.NpgsqlException: Failed to connect to 10.0.0.12:5432"
}
```

The client receives `503` with `Retry-After: 5`, not a raw 500. The exception text is safe: it contains the
host/port, not credentials or clip content.

### Migration job failure

```json
{
  "Timestamp": "2026-12-04T10:19:01.004Z",
  "LogLevel": "Error",
  "Category": "Omnia.Api.Infrastructure.DatabaseMigrator",
  "Message": "Applying database migrations.",
  "Exception": "Npgsql.PostgresException: 42P01: relation \"Clips\" does not exist"
}
```

The `migrate` container exits non-zero. The API has `depends_on: migrate: service_completed_successfully`, so it
does not start against a partial schema.

### Backup failure

```json
{
  "Timestamp": "2026-12-04T03:00:05Z",
  "LogLevel": "Error",
  "Category": "omnia-backup",
  "Message": "pg_dump failed for database omnia: connection refused"
}
```

Alert on a non-zero exit or on the newest archive being older than twice the backup interval.

## 3. Common failures and fixes

| Symptom | Likely cause | Safe log signature | Fix | Prevention |
|---|---|---|---|---|
| API exits at startup | Missing/short/placeholder `Jwt__Secret`, or missing connection string | `Configuration 'Jwt:Secret' is required` | Generate a real secret with `openssl rand -base64 48`; set the connection string | Compose fails closed; keep secrets in a manager |
| API exits at startup | Pending migrations with `Database:MigrateOnStartup=false` | `Database schema is out of date ... Pending: ...` | Run the `migrate` job (`docker compose up migrate`) | One-shot migration job in compose |
| `migrate` exits non-zero | Bad migration, lock timeout, permissions, disk full | `PostgresException` with SQLSTATE | Read the SQLSTATE; fix the migration or grant the role; restore from backup if destructive | Test migrations in CI; advisory lock; backup before deploy |
| `/ready` returns 503 | Database unreachable or schema behind | `database` health check failure | Check `docker compose ps`, credentials, network, migration job | Health check in compose; alert on `/ready` |
| 401 after working yesterday | Access token expired and refresh failed/revoked | 401 on `/auth/refresh` or `/clips` | Sign in again; inspect refresh-token revocation | 15-minute access tokens; automatic refresh; session-expiry UI |
| 401 immediately after login | `Jwt__Secret` differs between API instances/proxies | Signature validation failure | Use one secret across the deployment | Secret manager; do not rotate without a plan |
| 409 on register | Email already exists (case-insensitive) | `Email already registered` | Sign in or reset the account | Unique normalized-email index |
| 413 on create | Clip over 8 KiB or broadcast over 30 KiB, or quota reached | `Clips are limited to 8192 bytes` / quota message | Shorten the clip; delete old clips or raise the quota deliberately | Client-side pre-check; retention |
| 429 on login | Per-IP auth limit or per-account lockout | 429 + `Retry-After` | Wait for the window; check for credential stuffing | Rate limiting and lockout metrics |
| 503 on any request | PostgreSQL restart/failover/network | `NpgsqlException` / `DbUpdateException` | Retry after `Retry-After`; check database health | `EnableRetryOnFailure`; database health check |
| Hub stays "Reconnecting" | Proxy does not forward WebSocket `Upgrade`/`Connection` | 502/504 on `/hubs/clips` | Fix `deploy/nginx.conf`; verify `proxy_http_version 1.1` | Proxy config in repo; smoke test after deploy |
| Browser CORS error | Origin missing from `Cors__AllowedOrigins__*` | Preflight has no `Access-Control-Allow-Origin` | Add the exact origin and restart the API | Configure per environment |
| Token appears in logs | Proxy logs `$request_uri` instead of `$uri` | `access_token=...` in access log | Switch to `$uri`; rotate the exposed token | Redacted log format in `deploy/nginx.conf` |

## 4. Capturing logs safely

```bash
# API only, last 200 lines, no environment dump
docker compose logs --no-color --tail=200 api

# Migration job result
docker compose ps -a migrate
docker compose logs --no-color migrate

# Readiness
curl -fsS http://127.0.0.1:8080/ready || true
```

When attaching logs to an issue, redact hostnames, IP addresses, and any `Authorization`/`Cookie` header. The
API already avoids them, but proxy and platform logs may not.

## 5. What not to log

- `Authorization`, `Cookie`, `Set-Cookie`, or `access_token` values;
- request/response bodies (clip content, passwords, refresh tokens);
- database connection strings;
- full user emails when a hashed id is enough;
- raw exception stack traces in client-facing responses.
