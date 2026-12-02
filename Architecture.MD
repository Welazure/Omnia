# Omnia — Architecture

## Overview

Omnia is a cross-platform synchronized clipboard. A user signs in with an email and password, and every device
signed into that account shares a single real-time clip list. Short text, URLs, and temporary notes typed on one
device appear on the others within seconds.

The original concept used a shared 4-digit room PIN with anonymous access and a Supabase backend. This version
replaces that with user accounts, so the account itself is the sync channel and the PIN is no longer needed.

## Stack

| Layer            | Technology                                                        |
|------------------|-------------------------------------------------------------------|
| Backend          | ASP.NET Core Web API (.NET 10)                                    |
| Persistence      | PostgreSQL 16 + Entity Framework Core (Npgsql)                    |
| Realtime         | ASP.NET Core SignalR (WebSockets)                                 |
| Auth             | Email + password, JWT bearer tokens                               |
| Client           | Avalonia UI 12 (Desktop, Android, iOS, Browser/WASM)              |
| Client MVVM      | CommunityToolkit.Mvvm                                             |
| Deployment       | Docker Compose (PostgreSQL + API)                                 |
| UI language      | English                                                           |

## Solution Structure

```
Omnia.sln
├─ src/
│  ├─ Omnia.Shared/          # contracts shared by API and client (no dependencies on either)
│  │    Contracts/  ClipDto, CreateClipRequest, RegisterRequest, LoginRequest, AuthResponse
│  │    Realtime/   IClipClient (hub methods), HubRoutes
│  │    Http/       ApiRoutes (route constants)
│  ├─ Omnia.Api/             # ASP.NET Core Web API
│  │    Endpoints/  AuthController, ClipsController
│  │    Hubs/       ClipHub : Hub<IClipClient>
│  │    Services/   IAuthService, IClipService (+ implementations)
│  │    Data/       OmniaDbContext, Migrations/
│  │    Auth/       JwtTokenService, PasswordHasher
│  │    Program.cs
│  └─ Omnia.Client/          # Avalonia UI (shared: all UI and logic live here)
│       Views/      LoginView, ClipboardView, AccountView
│       ViewModels/ LoginViewModel, ClipboardViewModel, AccountViewModel
│       Services/   IApiClient, IRealtimeClient, IClipboardService, ITokenStore,
│                   IClipboardMonitor, ClipboardSyncCoordinator, RemoteClipApplier,
│                   IAutoSyncSettings, ClipboardCapability
│       App.axaml
├─ src/
│  ├─ Omnia.Client.Desktop/  # platform head
│  ├─ Omnia.Client.Android/  # platform head
│  ├─ Omnia.Client.iOS/      # platform head
│  └─ Omnia.Client.Browser/  # platform head (WebAssembly)
└─ tests/
   └─ Omnia.Api.Tests/       # xUnit: service + endpoint integration tests
```

The client follows Avalonia's multi-platform layout (the `avalonia.xplat` template): a shared `Omnia.Client`
library holds every View, ViewModel, and Service, and thin platform "head" projects bootstrap it for each target.
Platform-specific service implementations (clipboard, token storage) are selected in each head.

Boundaries:

- `Omnia.Shared` depends on nothing in the solution. Both API and client compile against it, so the wire format
  cannot drift between the two.
- `Omnia.Api` owns the database and all business rules. The client never talks to PostgreSQL directly.
- Client ViewModels depend only on interfaces (`IApiClient`, `IRealtimeClient`, `IClipboardService`, `ITokenStore`),
  never on concrete HTTP or SignalR types, so they are unit-testable with fakes.

## Domain Model

Two tables. There is no `Room` table and no PIN.

### Users

| Column       | Type        | Notes                        |
|--------------|-------------|------------------------------|
| Id           | uuid        | Primary key                  |
| Email        | text        | Unique, case-insensitive     |
| PasswordHash | text        | ASP.NET Core password hash   |
| CreatedAt    | timestamptz |                              |

### Clips

| Column    | Type        | Notes                                    |
|-----------|-------------|------------------------------------------|
| Id        | uuid        | Primary key                              |
| UserId    | uuid        | Foreign key to Users.Id, indexed         |
| Content   | text        | The clip text                            |
| DeviceId  | text        | Nullable; identifies the sending device  |
| CreatedAt | timestamptz |                                          |

Rules:

- A clip belongs to exactly one user and is only ever visible to that user.
- Deleting a clip is permanent (hard delete).
- Every query is scoped by the authenticated user's `UserId`.

## Authentication

- `POST /auth/register` and `POST /auth/login` return a short-lived access JWT, a rotating refresh token, and user info.
- Passwords are hashed with `Microsoft.AspNetCore.Identity.PasswordHasher`; the plaintext is never stored.
- Access tokens last 15 minutes and carry the user id (`sub`), session id (`sid`), and token version (`ver`).
- Every authenticated request checks the session row: sign-out, "sign out everywhere", and password changes revoke
  access immediately instead of waiting for the token to expire.
- Refresh tokens are random 48-byte values stored only as SHA-256 hashes; each use rotates the secret in place.
- The SignalR hub does not accept the access token. The client exchanges it for a 60-second, hub-audience token
  (`GET /auth/hub-token`), which is the only credential that ever appears in the `access_token` query string.
- REST endpoints are protected with `[Authorize]` and the JWT bearer handler; token type and audience are checked
  against the endpoint so a hub token cannot call REST and an access token cannot open the hub.
- `ITokenStore` persists the session. Desktop encrypts it with DPAPI (Windows) or AES-GCM with a per-user 0600 key
  file (other platforms); the browser uses `sessionStorage`, never `localStorage`.


## REST API Surface

| Method | Route             | Auth | Body                     | Result                         |
|--------|-------------------|------|--------------------------|--------------------------------|
| POST   | /auth/register    | no   | email, password          | 201 `AuthResponse` (tokens+user)|
| POST   | /auth/login       | no   | email, password          | 200 `AuthResponse`             |
| POST   | /auth/refresh     | no   | refreshToken, deviceId   | 200 rotated `AuthResponse`     |
| POST   | /auth/logout      | no   | refreshToken             | 204 (session revoked)          |
| POST   | /auth/logout-all  | yes  | —                        | 204 (all devices revoked)      |
| POST   | /auth/password    | yes  | currentPassword,newPassword | 204 (sessions revoked)      |
| GET    | /auth/hub-token   | yes  | —                        | 200 `HubTokenResponse` (60 s)  |
| GET    | /clips            | yes  | limit, before (query)    | 200 `ClipPage` + `nextCursor`  |
| POST   | /clips            | yes  | content, deviceId        | 201 `ClipDto`                  |
| DELETE | /clips/{id}       | yes  | —                        | 204                            |
| GET    | /live             | no   | —                        | 200 (process liveness)         |
| GET    | /ready            | no   | —                        | 200 / 503 (DB + schema)        |

Errors are returned as RFC 7807 `ProblemDetails`; oversized clips and quota exhaustion return 413, rate limits 429.

## Realtime (SignalR)

- Hub endpoint: `/hubs/clips`.
- On connect, the server adds the connection to a group named after the user id, so a user's devices only receive
  their own events.
- After a successful REST `POST` or `DELETE`, the API broadcasts to that user's group:

```
IClipClient:
    OnClipCreated(ClipDto clip)
    OnClipDeleted(Guid id)
```

- Clients reconnect automatically (with backoff). Connection state is surfaced to the UI as Connected / Reconnecting.

## Client (Avalonia)

Single-window app, minimalist dark theme (pure black background, white text), no app bar or bottom navigation.

Screens:

1. **Login / Register** — email and password fields, toggle between sign in and sign up.
2. **Clipboard (main workspace)** — opens to an autofocused text field. A list of clips below, newest first.
   Tap a clip to copy it to the OS clipboard (with a transient toast). Swipe a clip to delete it locally and on the
   server. A read-only connection indicator shows Connected (green) or Reconnecting (orange). An auto-sync toggle
   (on by default) pauses/resumes OS-clipboard sync, with a status line beside it; the choice is persisted.
3. **Account** — shows the signed-in email and a sign-out button.

Client services:

| Service          | Responsibility                                                        |
|------------------|-----------------------------------------------------------------------|
| `IApiClient`     | Typed `HttpClient`: register, login, get/create/delete clips          |
| `IRealtimeClient`| Wraps `HubConnection`: connect with token, raise clip events           |
| `IClipboardService` | Reads/sets text on the OS clipboard (platform-specific implementation) |
| `ITokenStore`    | Persists the access + refresh session (encrypted at rest)              |
| `IClipboardMonitor` | Polls the OS clipboard and raises a change event for external edits  |
| `ClipboardWriteGuard` | Marks a value Omnia wrote so the monitor never re-raises it        |
| `ClipboardSyncCoordinator` | Debounces local changes and uploads them when enabled             |
| `RemoteClipApplier` | Writes a clip created on another device to the local clipboard      |
| `IAutoSyncSettings` | Persists the pause/resume toggle (default on)                       |
| `ClipboardCapability` | Per-head tier (Supported / BestEffort / Manual) gating the monitor |

ViewModels use `[ObservableProperty]` and `[RelayCommand]` from CommunityToolkit.Mvvm.

## Data Flow

- **Sign in:** client posts credentials → receives a short access token and a refresh token → stores both → connects
  the hub with a fresh 60-second hub token → loads the first page of clips via `GET /clips?limit=50`.
- **Create clip:** client optimistically clears the input → `POST /clips` → server saves and broadcasts
  `OnClipCreated` to the user's group → every device (including the sender) appends the returned clip.
- **Delete clip:** swiping calls `DELETE /clips/{id}` → server deletes and broadcasts `OnClipDeleted` → every device
  removes the clip.
- **Auto-upload:** an external change to the OS clipboard raises `IClipboardMonitor.ClipboardTextChanged`; the
  `ClipboardSyncCoordinator` debounces it and, when auto-sync is on and the client is connected and authenticated,
  sends `POST /clips` once. The value is recorded in the `ClipboardWriteGuard` so it is never re-uploaded.
- **Auto-apply:** an `OnClipCreated` event from another device is written to the local OS clipboard through the write
  guard, so applying it cannot echo back as an upload. A clip authored by this device (matching its `DeviceId`) is
  ignored. Pausing auto-sync disables both directions; the manual list keeps working.
- **Reconnect:** on a dropped connection the client shows Reconnecting (orange), retries, then re-fetches `GET /clips`
  to resync once reconnected.

### Clipboard Sync Tiers

Continuous clipboard reads are not available on every platform, so each head declares a `ClipboardCapability` and the
session only starts the monitor for heads that can read it:

| Head    | Tier        | Effect                                                          |
|---------|-------------|-----------------------------------------------------------------|
| Desktop | Supported   | Monitor runs; full two-way automatic sync.                      |
| Android | BestEffort  | Monitor runs; the OS may prompt for or drop background reads.   |
| iOS     | Manual      | Monitor does not run; sync is manual.                           |
| Browser | Manual      | Monitor does not run (the clipboard needs a user gesture).      |

Echo suppression has two layers: the `ClipboardWriteGuard` stops a value Omnia wrote from being re-read as an
external change, and the server skips a clip identical to the account's newest one so re-copies do not accumulate.

## Security

- HTTPS in all deployed environments; clients refuse non-loopback plaintext URLs.
- Passwords hashed, never logged; logs contain the route and a hashed user id, never query strings or clip content.
- JWT signed with a server-side secret that is validated at startup (length, entropy, known placeholders rejected).
- Access tokens are short-lived and revocable through the session row; refresh tokens are stored hashed and rotated.
- Auth endpoints are rate limited per address and per account, and credentials are length-capped before hashing.
- Clips are capped at 8 KiB and 30 KiB serialized, with per-user quota and configurable retention.
- All clip operations are scoped to the authenticated user id; there is no cross-user access path.

## Error Handling

- API returns `ProblemDetails` with appropriate status codes (400 validation, 401 unauthenticated, 409 duplicate
  email, 413 oversized/quota, 429 rate limited, 503 database unavailable with `Retry-After`).
- Client shows a non-blocking error message and keeps the input text when a create fails, so nothing is lost.
- Failed realtime delivery is recovered by the resync-on-reconnect step.

## Testing

- `Omnia.Api.Tests` uses xUnit with `WebApplicationFactory` for endpoint integration tests and `Testcontainers` for a
  real PostgreSQL instance.
- Service-layer unit tests cover auth (register/login, duplicate email, bad password) and clip CRUD scoping.
- Client ViewModel tests run against fake `IApiClient`/`IRealtimeClient` implementations.

## Deployment

The API is a self-contained relay with no dependency on any external service. It is deployment-agnostic: the same
image runs self-hosted for a single user or as a shared instance for many. The only thing that changes between
models is where it is hosted and what the clients' API base URL points at.

`docker-compose.yml` runs three services on an internal network:

- `postgres` — PostgreSQL 16 with a named volume; published only on loopback for admin use.
- `migrate` — one-shot schema job that takes a PostgreSQL advisory lock, applies migrations, and exits.
- `api` — the ASP.NET Core image, non-root and read-only, waiting for the migration job before serving; it never
  applies schema changes itself and fails to start if migrations are pending.

Both API and migration containers have restart policies, health checks against `/ready`, dropped capabilities, and
resource limits. PostgreSQL is not reachable from outside the host network.

Configuration via environment variables (`ConnectionStrings__Default`, `Jwt__Secret`, `Jwt__Issuer`,
`Jwt__Audience`, `OpenTelemetry__Endpoint`, `Clips__RetentionDays`, `Clips__MaxPerUser`). Secrets have no defaults:
the stack refuses to start without them, and the API refuses known example values. Clients are pointed at the API
base URL through `OMNIA_API_BASE_URL`, which must be HTTPS unless it is a loopback address.

Operational runbooks live in `deploy/`: TLS reverse proxy with query-string redaction (`nginx.conf`), backup and
restore scripts with RPO/RTO guidance (`backup.sh`, `restore.sh`), and Prometheus alerts plus a Grafana dashboard
(`observability/`).

### Deployment models

| Model | Description | Extra considerations |
|-------|-------------|----------------------|
| Self-hosted | Each user runs the stack on their own machine, home server, or VPS. Data stays on infrastructure they control. | Manual TLS (reverse proxy), backing up the Postgres volume. |
| Shared instance | One operator runs the API and many users point their clients at it. | TLS (a reverse proxy) and CORS for the browser client. |

Multi-tenancy is inherent in both models: every clip is scoped to its owning user id, and realtime events are sent
only to that user's SignalR group, so accounts are isolated from each other by construction rather than by
configuration.

### Scale

A single API instance is the intended deployment. It broadcasts to its own live connections and needs no backplane;
for a small number of users, one instance and one PostgreSQL database are sufficient. Multi-instance scaling and its
accompanying backplane are deliberately out of scope.

## Out of Scope

- Media/file sharing (images, video, documents).
- OAuth or third-party sign-in providers.
- End-to-end encryption.
- Long-term archival or folder organization; data is treated as temporary.
- Cross-user sharing of clipboards (sharing is now tied to the account, not to a shared PIN).
- Multi-instance horizontal scaling and a SignalR backplane; a single API instance is the target deployment.
