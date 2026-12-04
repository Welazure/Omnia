# Omnia operations runbook

## Topology

- `postgres` — data volume `postgres-data`; published only on `127.0.0.1:${POSTGRES_PORT:-5432}` and on the
  internal `backend` network. It is not reachable from the internet.
- `migrate` — one-shot job. Takes a PostgreSQL advisory lock, applies EF Core migrations, exits 0. A failed
  migration exits non-zero and the API is never started.
- `api` — non-root, read-only root filesystem, dropped capabilities, memory/CPU limits, `restart: unless-stopped`.
  Health check: `GET /ready` (database reachable and no pending migrations). `GET /live` is liveness only.

## TLS and proxy

Use `deploy/nginx.conf` as a starting point. It:

- redirects HTTP to HTTPS and sends HSTS;
- forwards WebSockets (`Upgrade`/`Connection`) for `/hubs/clips`;
- sets `X-Forwarded-For`/`X-Forwarded-Proto` so rate limits see real client addresses;
- is listed in `ForwardedHeaders__KnownProxies__0` when it runs on another host, so the API trusts its
  `X-Forwarded-For` header; loopback proxies are trusted by default;
- logs `$uri` (path only), so `?access_token=` never reaches access logs.

The API also emits structured JSON request logs containing the method, path, status, duration, and a hashed
user id. It never logs query strings, headers, bodies, tokens, or clip content.

## PostgreSQL major-version upgrades

The compose default is `postgres:17` (`POSTGRES_VERSION` can override it). A PostgreSQL 16 data directory cannot
be opened by 17; the container will restart with `database files are incompatible with server`.

Upgrade path:

1. Set `POSTGRES_VERSION=16`, start the old stack, and take a backup with `deploy/backup.sh`.
2. `docker compose down` (keep the volume; never `-v`).
3. Start 17 against a new/empty volume, or run `pg_upgrade`.
4. Restore the backup with `deploy/restore.sh`, then start `migrate` and `api`.

For a disposable development volume, `docker compose down -v` and a fresh `docker compose up -d` is fine. It
deletes all users and clips.

## Backup and restore

RPO: the backup interval (daily by default). RTO: one restore drill, typically minutes for a small instance.

```bash
# Daily, e.g. from cron:
BACKUP_DIR=/srv/omnia-backups \
BACKUP_RETENTION_DAYS=14 \
BACKUP_REMOTE=s3:omnia-backups/postgres \
bash deploy/backup.sh
```

Example daily schedule (03:00), logging failures to syslog:

```cron
0 3 * * * cd /srv/omnia && BACKUP_DIR=/srv/omnia-backups BACKUP_REMOTE=s3:omnia-backups/postgres bash deploy/backup.sh 2>&1 | logger -t omnia-backup
```

The script writes `omnia-<UTC timestamp>.dump.gz` (or `.dump.gz.enc` when `BACKUP_PASSPHRASE` is set),
verifies unencrypted archives, applies retention, and optionally copies the result off-host with `rclone`. Alert when the command exits non-zero or the newest archive is older than
2× the interval.

Restore drill:

```bash
docker compose down                 # keep the volume; never -v
bash deploy/restore.sh /srv/omnia-backups/omnia-YYYYMMDDTHHMMSSZ.dump.gz
curl -fsS http://127.0.0.1:8080/ready
```

`docker compose down -v` deletes all users, password hashes, and clips. It is destructive and is not part of
an upgrade; take a backup first and treat it as an explicit data-loss operation.

## Observability

Set `OpenTelemetry__Endpoint=http://collector:4317` to export traces and metrics over OTLP. The API emits:

- ASP.NET Core and HttpClient traces/metrics;
- Npgsql traces;
- `omnia.clips.created`, `omnia.auth.failures`, `omnia.hub.connections`, plus an `omnia-api` activity source
  with a `clips.broadcast` span per broadcast;
- JSON console logs with request correlation.

`deploy/observability/alerts.yml` contains Prometheus rules for readiness, 5xx rate, p95 latency, auth
failures, hub churn, and database size. `deploy/observability/dashboard.json` is a starter Grafana dashboard
for the same signals.
