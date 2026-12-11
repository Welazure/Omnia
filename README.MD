# Omnia

Omnia is a cross-platform synchronized clipboard. Sign in with an email and password on any device, and every
device signed into that account shares one real-time clip list. Type short text, a URL, or a note on your phone and
it appears on your laptop within seconds.

On supported devices Omnia also syncs the OS clipboard itself: copy text anywhere and it propagates to your other
devices automatically, and a clip created on another device is written straight to this device's clipboard. The
account is the sync channel, so there is no room PIN, no pairing step, and nothing to configure between devices.

## Why Omnia

### The problem being solved

Short text — a URL, an address, a code snippet — is still awkward to move between your own devices. Emailing
yourself, a chat app, or a cloud note means extra accounts, manual steps, and often a copy that is stale on the
other device. Many existing clipboard-sync tools require pairing codes, run on only one OS, or route everything
through a vendor's cloud.

### Target users

- One person with two or more devices (laptop, phone, browser) who moves short text throughout the day.
- Self-hosters and privacy-conscious users who want the relay on hardware they control.
- Small teams or families that share one instance while keeping accounts isolated.

### Main benefits

- **No pairing.** Sign in on each device; the account is the sync channel.
- **Real-time.** A clip reaches the account's other devices in seconds (CI asserts a 2-second budget).
- **Automatic clipboard sync** on supported heads, with echo suppression and a pause toggle.
- **Cross-platform**, including a browser client that needs no install.
- **Self-hosted.** One Docker Compose stack, no external service dependency.
- **Account isolation** and short-lived, revocable sessions.

### Core features (MVP)

- Email/password accounts with 15-minute access tokens, rotating refresh tokens, and immediate revocation on
  sign-out, sign-out-everywhere, or password change.
- Create, list, copy, and delete text clips, newest first; a create identical to the newest clip is skipped.
- Live fan-out over SignalR, with a reconnect re-fetch of the newest page.
- An encrypted, bounded local read cache (newest 200 clips, 256 KiB) so the workspace paints the last
  known list before the API answers; the server stays authoritative.
- Two-way OS clipboard sync on Desktop, best-effort on Android, manual on iOS/Browser; the pause choice persists.
- Vault lock: Windows Hello on Windows or Android fingerprint/face hides clips until biometric auth; optional per account.
- Self-hosted stack: PostgreSQL 17, a one-shot migration job, `/live` and `/ready`, a TLS proxy sample,
  backup/restore, and alerts.
- Limits: 8 KiB per clip, 10,000 clips per account, 90-day retention.

### Explicitly not done (out of scope for v1.0)

- **End-to-end encryption.** The relay can read clip text; at-rest protection is the database's responsibility.
- **Files, images, rich text, clip editing, or search.** Clips are immutable plain text.
- **Offline write outbox or local clip CRUD.** Clips are server-authoritative; an encrypted read cache
  exists, but it is never replayed as a write (see
  [docs/p5-local-data-decision.md](docs/p5-local-data-decision.md)).
- **Multi-instance scaling.** Throttling is in-process and SignalR has no backplane.
- **Automatic clipboard sync on iOS and in the browser.** Both are manual because the OS/browser gates reads.
- **Password reset, email verification, and 2FA.**
- **A strict Content-Security-Policy.** Recommended hardening, not configured; the browser keeps tokens in
  plaintext `sessionStorage`.
- **Store distribution.** Android ships as a release APK, not a Play Store listing.

### Success criteria

- Two devices on one account exchange a clip within 2 seconds, asserted by `ClipSyncLatencyTests`.
- Register → create → copy → delete → sign out works end-to-end on Desktop, Android, and Browser.
- A fresh clone builds, runs, and passes the client, API, and desktop E2E suites using only the documented steps.
- Automatic sync uploads each change once, applies remote clips, and produces no echo loop; pausing stops both
  directions.
- Every security control names its test in [docs/security-review.md](docs/security-review.md), and the three
  exposure areas are tracked in [docs/risk-register.md](docs/risk-register.md).
- An operator can self-host from this README and confirm readiness at `/ready`.

## Stack

- **Backend:** ASP.NET Core Web API (.NET 10)
- **Database:** PostgreSQL 17 with Entity Framework Core
- **Realtime:** ASP.NET Core SignalR
- **Auth:** Email + password with JWT bearer tokens
- **Client:** Avalonia UI 12 (Desktop, Android, iOS, Browser/WASM)
- **Client MVVM:** CommunityToolkit.Mvvm
- **Deployment:** Docker Compose

See [Architecture.MD](Architecture.MD) for the full design.

## Prerequisites

- [.NET SDK 10](https://dotnet.microsoft.com/download) or later
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (for PostgreSQL and the API)
- Avalonia templates: `dotnet new install Avalonia.Templates`
- For Android: the `android` workload and the Android SDK with a JDK (`dotnet workload install android`)
- For iOS: macOS with Xcode and the `ios` workload (`dotnet workload install ios`)

The Desktop and Browser heads need no extra workloads. A repo-wide `dotnet build`/`dotnet test` also builds the
mobile heads, so it requires the `android`/`ios` workloads; the commands in [Build](#build) and [Test](#test) below
show what to run without them.

## Quick Start

### 1. Start the backend

Create your environment file and fill in the secrets:

```bash
cp .env.example .env
# Generate a signing key and a database password, then put them in .env:
openssl rand -base64 48   # Jwt__Secret
openssl rand -base64 24   # POSTGRES_PASSWORD (also paste it into ConnectionStrings__Default)
```

Then build and run PostgreSQL, the one-shot migration job, and the API:

```bash
docker compose up --build
```

The `migrate` service applies EF Core migrations and exits; the API starts only after it succeeds and never applies
schema changes itself. The API listens on `http://localhost:8080`. Readiness (database reachable, schema current) is
`/ready`; `/live` is process liveness only.

To run the API locally instead of in Docker (with PostgreSQL still in Docker), supply the connection string and JWT
secret as environment variables. The Compose values use the in-network host name `postgres`, so point a local run at
`localhost` and reuse the same credentials from your `.env`:

```bash
docker compose up -d postgres
export ConnectionStrings__Default="Host=localhost;Port=5432;Database=omnia;Username=omnia;Password=YOUR_POSTGRES_PASSWORD"
export Jwt__Secret="YOUR_JWT_SECRET"
dotnet run --project src/Omnia.Api
```

The `http` launch profile serves the API on `http://localhost:5242`. Point the client at it with
`OMNIA_API_BASE_URL=http://localhost:5242` (loopback may use HTTP; every remote URL must be HTTPS).

### 2. Run the client

Desktop:

```bash
dotnet run --project src/Omnia.Client.Desktop
```

Browser (WebAssembly) — serves the app on `http://localhost:5000`:

```bash
dotnet run --project src/Omnia.Client.Browser
```

Android (requires the `android` workload and Android SDK):

```bash
dotnet build src/Omnia.Client.Android -t:Run -f net10.0-android
```

iOS (requires macOS, Xcode, and the `ios` workload):

```bash
dotnet build src/Omnia.Client.iOS -t:Run -f net10.0-ios
```

Point any head at a non-default API with the `OMNIA_API_BASE_URL` environment variable. The Browser head forces the
SignalR WebSockets transport (skipping negotiation), which is required for WebAssembly.

## Automatic Clipboard Sync

In addition to the manual clip list, Omnia can sync the OS clipboard itself. When auto-sync is on, copying text on
one device uploads it and it is written to the OS clipboard of the account's other devices — no clicking required.
The workspace has a toggle to pause and resume this; auto-sync is **on by default**, and the choice is remembered
across restarts. Pausing stops both directions (nothing is uploaded and nothing is applied); the manual list, text
box, and Copy/Delete keep working while paused.

Continuous clipboard reading is not possible everywhere, so each head declares a capability tier:

| Head    | Tier        | Behavior                                                              |
|---------|-------------|-----------------------------------------------------------------------|
| Desktop | Supported   | Polls the OS clipboard; full two-way automatic sync.                  |
| Android | BestEffort  | Attempts automatic sync; the OS may prompt or drop background reads.  |
| iOS     | Manual      | Clipboard reads are prompt-gated, so sync is manual.                  |
| Browser | Manual      | The clipboard cannot be read without a user gesture, so sync is manual.|

A value Omnia writes to the clipboard is suppressed so it is never re-uploaded, and the server skips a clip that is
identical to the account's newest one, so re-copies do not pile up.

## Configuration

Server settings come from environment variables (as in the local-run example above):

| Variable                    | Purpose                                  |
|-----------------------------|------------------------------------------|
| `ConnectionStrings__Default`| PostgreSQL connection string             |
| `Jwt__Secret`               | HMAC signing key; required, 32+ bytes, examples rejected |
| `Jwt__Issuer`               | JWT issuer                               |
| `Jwt__Audience`             | JWT audience                             |
| `Jwt__Lifetime`             | Access-token lifetime (default 15 minutes) |
| `Jwt__RefreshTokenLifetime` | Refresh-token lifetime (default 30 days) |
| `Jwt__HubTokenLifetime`     | Hub-token lifetime (default 60 seconds)  |
| `Clips__MaxPerUser`         | Per-account clip quota (default 10000)   |
| `Clips__RetentionDays`      | Delete clips older than this (default 90; 0 disables) |
| `Database__MigrateOnStartup`| Apply migrations at startup (compose API sets `false`) |
| `Database__MigrateOnly`     | Apply migrations and exit (used by the `migrate` job) |
| `Database__MaxPoolSize`     | Npgsql pool size (default 20)            |
| `Database__CommandTimeoutSeconds` | Command timeout (default 15)       |
| `OpenTelemetry__Endpoint`   | OTLP collector URL; empty disables export |
| `ForwardedHeaders__KnownProxies__0` | Trusted proxy address for `X-Forwarded-For` (rate limiting) |
| `Cors__AllowedOrigins__0`   | Browser client origin allowed by CORS (add `__1`, `__2`, ... for more) |

`.env.example` lists the same keys for Docker Compose. Never commit a real `.env`. The stack has no default
database password or signing key: `docker compose up` fails fast until you provide them, and the API rejects the
example values that used to ship in this repository.

The client reads its API base URL from the `OMNIA_API_BASE_URL` environment variable (default `http://localhost:8080`).
Non-loopback HTTP URLs are rejected before the first request.

## Relay Hosting

Omnia has no dependency on any external service. The API is the relay that stores clips and fans them out to a
user's devices, and you decide where it runs:

- **Self-hosted** — run the Docker Compose stack on your own machine, home server, or VPS. Point each client's API
  base URL at it. Your data stays on hardware you control.
- **Shared instance** — run one instance and point many clients at it. The same stack works; you only need to add
  TLS (a reverse proxy) and CORS for the browser client. A single instance handles small groups without any
  additional infrastructure.

Either way, accounts are isolated automatically: a device only ever receives the clips belonging to the signed-in
user.

## Build

Build the whole solution (requires the Android/iOS workloads — see Prerequisites):

```bash
dotnet build
```

Without the mobile workloads, build the backend, shared core, and Desktop/Browser heads:

```bash
dotnet build src/Omnia.Client.Desktop
dotnet build src/Omnia.Client.Browser
dotnet build src/Omnia.Api
```

## Test

```bash
dotnet test tests/Omnia.Client.Tests
dotnet test tests/Omnia.Api.Tests
```

`Omnia.Client.Tests` runs against fakes and needs no Docker. `Omnia.Api.Tests` uses `WebApplicationFactory` with
`Testcontainers` to run the API against a real PostgreSQL instance, so Docker must be running.

`Omnia.E2E.Tests` drives the real Avalonia UI against a real API process and PostgreSQL. It also needs Docker and
takes roughly 20 seconds after the first image pull:

```bash
dotnet test tests/Omnia.E2E.Tests
```

See [docs/e2e-testing.md](docs/e2e-testing.md) for what it covers and for the Android emulator smoke test.

A repo-wide `dotnet test` also builds the mobile heads and therefore requires the `android`/`ios` workloads.

## Project Structure

```
Omnia.slnx
├─ src/
│  ├─ Omnia.Shared/          # DTOs, routes, hub contract shared by API and client
│  ├─ Omnia.Api/             # ASP.NET Core Web API, EF Core, SignalR hub, JWT auth
│  ├─ Omnia.Client/          # Avalonia shared UI: Views, ViewModels, Services
│  ├─ Omnia.Client.Desktop/  # Avalonia desktop head
│  ├─ Omnia.Client.Android/  # Avalonia Android head
│  ├─ Omnia.Client.iOS/      # Avalonia iOS head
│  └─ Omnia.Client.Browser/  # Avalonia WebAssembly head
├─ tests/
│  ├─ Omnia.Api.Tests/       # xUnit API integration/unit tests (Testcontainers)
│  ├─ Omnia.Client.Tests/    # xUnit client tests (fakes, no network)
│  └─ Omnia.E2E.Tests/       # Avalonia headless UI E2E against a real API + PostgreSQL
├─ deploy/                   # nginx, backup/restore, alerts, dashboard
└─ docs/                     # security, incident, architecture, verification
```

## How It Works

1. **Sign in** — the client posts credentials to `/auth/login` and stores a 15-minute access token plus a rotating
   refresh token. On desktop both are persisted encrypted (DPAPI on Windows, AES-GCM with a per-user `0600` key
   elsewhere). The browser keeps them in plaintext `sessionStorage` — script-readable, not encrypted, never
   `localStorage` — so the mitigations there are short lifetimes, refresh rotation, and revocation.
2. **Connect** — the client exchanges the access token for a 60-second hub token and opens a SignalR connection to
   `/hubs/clips`. Reconnects fetch a fresh hub token instead of reusing the long-lived one.
3. **Sync** — typing a clip sends `POST /clips`; the server saves it and broadcasts `OnClipCreated` to every device
   on that account. Swiping a clip sends `DELETE /clips/{id}` and broadcasts `OnClipDeleted`.
4. **Auto-sync** — on a supported head, a change to the OS clipboard is uploaded automatically, and an incoming
   clip from another device is written to the local OS clipboard. Values Omnia itself wrote are suppressed so they
   are not echoed back; the pause toggle turns this off in both directions.
5. **Recover** — if the connection drops, the client shows Reconnecting, retries, and re-fetches the first page of
   `GET /clips?limit=50` once it is back online. Older pages are loaded on demand. An expired or revoked session
   clears the stored credentials and returns to the login screen with a "Session expired" notice.

## Delivery Evidence

| Artifact | Location |
|---|---|
| Runbook (fresh clone, build, run, test, backup) | [HowToRun.md](HowToRun.md) |
| MVP user stories and test status | [checklist_mvp.md](checklist_mvp.md) |
| Demo walkthrough script | [DEMO_SCRIPT.md](DEMO_SCRIPT.md) |
| Demo video | Record locally with the script; save as `demo.mp4` at the repo root |
| Security verification | [docs/security-review.md](docs/security-review.md) |
| Security policy / private reporting | [SECURITY.md](SECURITY.md) |
| Risk register (device permission, sensitive storage, logs) | [docs/risk-register.md](docs/risk-register.md) |
| Failed-test impact and safe red-state reproduction | [docs/testing-failure-impact.md](docs/testing-failure-impact.md) |
| P1–P12 delivery matrix and owners | [docs/p1-p12-completion.md](docs/p1-p12-completion.md) |
| Safe logs and remediation | [docs/incident-log-examples.md](docs/incident-log-examples.md) |
| Folder architecture rationale (v1.1) | [docs/architecture-rationale.md](docs/architecture-rationale.md) |
| P5 local-data decision (encrypted read cache; no local CRUD/outbox) | [docs/p5-local-data-decision.md](docs/p5-local-data-decision.md) |
| Closed deployment issues and evidence | [docs/deployment-issues.md](docs/deployment-issues.md) |
| Fresh-clone build/test/run evidence | [docs/verification.md](docs/verification.md) |
| Desktop/shared UI and Android E2E suites | [docs/e2e-testing.md](docs/e2e-testing.md) |
| Operations runbook | [deploy/README.md](deploy/README.md) |
| Live private deployment (Tailscale) | <http://100.94.4.92:8090> — [docs/deployment-sikobe.md](docs/deployment-sikobe.md) |
| UI/UX design tokens and interaction rules | [docs/ui-ux.md](docs/ui-ux.md) |
| Course deliverable matrix (P1–P14) | [docs/course-deliverables.md](docs/course-deliverables.md) |

## Troubleshooting

- **Migrations not applied / cannot connect:** confirm the `migrate` job exited 0 (`docker compose ps -a`) and that
  `ConnectionStrings__Default` matches the compose service name and credentials. `/ready` reports pending migrations.
- **401 from the API:** the access token expired or the session was revoked. The client refreshes automatically once;
  if the refresh token is also invalid it returns to the login screen. Keep `Jwt__Secret` consistent across replicas.
- **Hub never connects over HTTP:** SignalR needs WebSockets or a supported transport; use HTTPS outside local dev.
  The proxy must forward `Upgrade`/`Connection` headers (see `deploy/nginx.conf`).
- **Browser client blocked with a CORS error:** the API only allows the origins listed in `Cors__AllowedOrigins__*`.
  Add the browser origin (default local dev origin is `http://localhost:5000`) and restart the API.
- **`NETSDK1147: workloads must be installed`:** the mobile heads need the `android`/`ios` workloads; run
  `dotnet workload restore`, or build the Desktop/Browser heads instead.
