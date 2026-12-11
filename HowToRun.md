# How to Run Omnia (MVP v1)

Omnia is a cross-platform synchronized clipboard: sign in on several devices and they share one
real-time clip list, and (on supported heads) the OS clipboard itself syncs automatically in both
directions.

This guide gets the backend + database running with Docker, launches the Desktop client, and shows
how to run the automated tests.

---

## 1. Prerequisites

- **.NET SDK 10** or later — <https://dotnet.microsoft.com/download>
- **Docker Desktop** (running) — <https://www.docker.com/products/docker-desktop/>
  - Needed for PostgreSQL + the API, and for the API test suite (Testcontainers).

Check:

```bash
dotnet --version    # 10.x
docker version      # server section must be present (engine running)
```

> The Desktop and Browser heads need no extra workloads. Building the **whole** solution also builds
> the Android/iOS heads, which require the `android`/`ios` workloads; the commands below avoid them.

---

## 2. Configure secrets

```bash
cp .env.example .env
```

Generate a signing key and a database password, then put both in `.env`:

```bash
openssl rand -base64 48   # Jwt__Secret
openssl rand -base64 24   # POSTGRES_PASSWORD; also paste it into ConnectionStrings__Default
```

The stack fails closed: `docker compose up` refuses to start without `POSTGRES_PASSWORD` and
`Jwt__Secret`, and the API refuses a secret that is missing, shorter than 32 bytes, low-entropy, or a
known example value (including the old `replace-with-...` placeholder). Store production secrets in a
secret manager, not in a committed file.

---

## 3. Start the backend (PostgreSQL + migration job + API)

From the repository root:

```bash
docker compose up --build
```

This builds the API image, starts PostgreSQL, runs the one-shot `migrate` service (advisory-locked
EF Core migrations), and only then starts the API. The API never applies schema changes itself.

Verify it is up:

```bash
curl -i http://localhost:8080/live       # process is alive: 200
curl -i http://localhost:8080/ready      # DB reachable + schema current: 200, otherwise 503
docker compose ps -a                      # postgres + api healthy, migrate exited 0
```

`/health` is kept as an alias for readiness. Stop later with `docker compose down`.

> **`docker compose down -v` is destructive.** It deletes the `postgres-data` volume and every
> account and clip. It is not part of an upgrade. See [Backup and restore](#7-backup-and-restore).

### Upgrading an existing PostgreSQL 16 volume

The default image is now **PostgreSQL 17**. A data directory created by PostgreSQL 16 cannot be opened by 17
(`database files are incompatible with server`), so do not point 17 at an existing 16 volume.

1. With `POSTGRES_VERSION=16`, start the old stack and take a backup (`deploy/backup.sh`).
2. Stop the stack without deleting the volume (`docker compose down`, never `-v`).
3. Start PostgreSQL 17 with an empty volume, or use `pg_upgrade`/a dump-and-restore into a new volume.
4. Restore the backup (`deploy/restore.sh`), then start `migrate` and `api`.

For a throwaway development volume only, `docker compose down -v` followed by `docker compose up -d` is
acceptable. That deletes all data; never do it on a shared or production instance.

---

## 4. Run the Desktop client

In a second terminal (leave the backend running):

```bash
dotnet run --project src/Omnia.Client.Desktop
```

The client talks to `http://localhost:8080` by default. To point it elsewhere:

```bash
OMNIA_API_BASE_URL=https://relay.example.com dotnet run --project src/Omnia.Client.Desktop
```

Only loopback URLs may use plaintext HTTP. Any remote `http://` URL is rejected before the first
request, because credentials, clips, and bearer tokens would otherwise travel in the clear. Terminate
TLS at a reverse proxy that forwards WebSockets and `X-Forwarded-For` (see `deploy/nginx.conf`).

---

## 5. Use the app

1. **Create an account / sign in** — enter an email and password (register on first use; minimum 8
   characters, maximum 128; email maximum 254).
2. **Add a clip** — type text in the input and submit. It appears at the top of the list. Clips are
   limited to 8 KiB of UTF-8 content.
3. **Copy / delete** — use a clip's **Copy** button to put it on the OS clipboard, or **Delete**.
4. **Sign in on a second device** (another Desktop instance) with the same account — clips sync in
   real time, both ways.
5. **Automatic clipboard sync** (Desktop, on by default) — copy text in any other program; it uploads
   automatically. A clip created on another device is written straight to this device's clipboard.
   Use the workspace toggle to **pause/resume**; the choice is remembered across restarts.
6. **Session lifetime** — access tokens last 15 minutes and refresh automatically. Signing out revokes
   the refresh token and the session immediately. If a session expires or is revoked, the client
   clears its stored credentials and returns to the login screen with a "Session expired" notice.

---

## 6. Run the tests

```bash
# Client tests — fakes only, no Docker required
dotnet test tests/Omnia.Client.Tests

# API tests — uses WebApplicationFactory + Testcontainers, so Docker must be running
dotnet test tests/Omnia.Api.Tests

# Desktop/shared UI E2E — real Avalonia app + real API process + PostgreSQL 17 container
dotnet test tests/Omnia.E2E.Tests
```

The E2E suite covers register → workspace, create/delete clip, sign-out, auto-sync persistence, and
empty-input handling. See [docs/e2e-testing.md](docs/e2e-testing.md) for prerequisites, the Android
emulator smoke test (`scripts/e2e-android.sh`), and known limitations.

The API suite covers migration/readiness failures, concurrent startup, token rotation/revocation,
rate limiting, clip limits/pagination/quota/retention, hub tokens, and log redaction. Testcontainers
pulls `postgres:17` on first run.

Expected result on the final v1.0 code:

| Suite | Result |
|---|---|
| `Omnia.Client.Tests` | **254 passed, 0 failed** |
| `Omnia.Api.Tests` | **109 passed, 0 failed** |
| `Omnia.E2E.Tests` | **8 passed, 0 failed** (Docker required) |

See [checklist_mvp.md](checklist_mvp.md) for how each user story maps to these tests, and
[docs/security-review.md](docs/security-review.md) for the security evidence.

---

## 7. Backup and restore

Backups use `pg_dump` from the running compose stack, gzip-compressed, with retention and optional
off-host copy (`rclone`):

```bash
BACKUP_DIR=/srv/omnia-backups BACKUP_REMOTE=s3:omnia-backups/postgres bash deploy/backup.sh
```

Schedule it (for example a daily cron entry) and alert if it exits non-zero. **RPO** is the backup
interval; **RTO** is a restore drill, typically minutes for a small instance.

Restore into an empty stack:

```bash
docker compose down                 # keep the volume; never use -v
bash deploy/restore.sh /srv/omnia-backups/omnia-20261202T030000Z.dump.gz
```

The script verifies the archive, asks for the database name, restores with `pg_restore`, then brings
the migration job and API back up. Rehearse this before you need it. Full runbook:
[deploy/README.md](deploy/README.md).

---

## 8. Troubleshooting

- **API container restarts / `/ready` is 503** — check `docker compose logs migrate api`. A failed
  migration exits non-zero on purpose; a pending schema with `Database__MigrateOnStartup=false` also
  fails startup rather than serving a broken schema.
- **`docker compose up` refuses to start** — `POSTGRES_PASSWORD` or `Jwt__Secret` is missing. Generate
  them as shown above; there are deliberately no defaults.
- **401 from the API** — the access token expired or the session was revoked. The client refreshes
  once; if that fails it returns to login. Keep `Jwt__Secret` identical across API replicas.
- **Hub never connects over HTTPS** — the proxy must forward WebSockets and `Upgrade` headers; see
  `deploy/nginx.conf`.
- **Browser client blocked with a CORS error** — add the browser origin to
  `Cors__AllowedOrigins__*` and restart the API.
- **`NETSDK1147: workloads must be installed`** — you ran a repo-wide `dotnet build/test`, which also
  builds the mobile heads. Build the Desktop head instead, or run `dotnet workload restore`.
- **Port 8080 already in use** — set `API_PORT=8090` in `.env` and restart compose; then point the
  client at it with `OMNIA_API_BASE_URL=http://localhost:8090`.
