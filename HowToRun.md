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

## 2. Start the backend (PostgreSQL + API)

From the repository root:

```bash
# create your local environment file (already gitignored)
cp .env.example .env
# then edit .env and set a strong Jwt__Secret (the other defaults are fine for local use)

docker compose up --build
```

This builds the API image, starts PostgreSQL, applies EF Core migrations on startup, and serves the
API at **http://localhost:8080**.

Verify it is up:

```bash
curl -i http://localhost:8080/health      # expect: HTTP/1.1 200 OK
docker compose ps                          # postgres + api should be "healthy"
```

Stop it later with `docker compose down` (add `-v` to also drop the database volume).

---

## 3. Run the Desktop client

In a second terminal (leave the backend running):

```bash
dotnet run --project src/Omnia.Client.Desktop
```

The client talks to `http://localhost:8080` by default. To point it elsewhere:

```bash
OMNIA_API_BASE_URL=http://localhost:8080 dotnet run --project src/Omnia.Client.Desktop
```

---

## 4. Use the app

1. **Create an account / sign in** — enter an email and password (register on first use).
2. **Add a clip** — type text in the input and submit. It appears at the top of the list.
3. **Copy / delete** — use a clip's **Copy** button to put it on the OS clipboard, or **Delete**.
4. **Sign in on a second device** (another Desktop instance) with the same account — clips sync in
   real time, both ways.
5. **Automatic clipboard sync** (Desktop, on by default) — copy text in any other program; it uploads
   automatically. A clip created on another device is written straight to this device's clipboard.
   Use the workspace toggle to **pause/resume**; the choice is remembered across restarts.

---

## 5. Run the tests

```bash
# Client tests — fakes only, no Docker required
dotnet test tests/Omnia.Client.Tests

# API tests — uses WebApplicationFactory + Testcontainers, so Docker must be running
dotnet test tests/Omnia.Api.Tests
```

Expected (at the time of writing):

| Suite | Result |
|---|---|
| `Omnia.Client.Tests` | Passed: 138, Failed: 0 |
| `Omnia.Api.Tests` | Passed: 62, Failed: 0 |

See [checklist_mvp.md](checklist_mvp.md) for how each user story maps to these tests.

---

## 6. Troubleshooting

- **Cannot connect / migrations not applied** — confirm `postgres` is healthy (`docker compose ps`)
  and that `ConnectionStrings__Default` in `.env` matches the compose service credentials.
- **401 from the API** — the `Jwt__Secret` used to issue the token differs from the API's; keep it
  consistent.
- **`NETSDK1147: workloads must be installed`** — you ran a repo-wide `dotnet build/test`, which also
  builds the mobile heads. Build the Desktop head instead, or run `dotnet workload restore`.
- **Port 8080 already in use** — set `API_PORT=8090` in `.env` and restart compose; then point the
  client at it with `OMNIA_API_BASE_URL=http://localhost:8090`.
