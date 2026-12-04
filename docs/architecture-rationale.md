# Architecture Rationale — Omnia v1.1

This document explains the current folder structure and why it is shaped this way. It is the v1.1 review
companion to `Architecture.MD`; the latter is the design reference, this one is the reasoning and tradeoffs.

## 1. Shape: modular monolith, not microservices

Omnia is a single relay with one database and one real-time hub. At MVP scale the dominant constraints are
correctness, deployability, and a small operational surface, not independent team scaling. A modular monolith
keeps one build, one migration job, one compose stack, and one place to reason about user isolation.

```mermaid
flowchart LR
  subgraph Client["Omnia.Client (shared UI)"]
    V[Views] --> VM[ViewModels]
    VM --> S[Services: ApiClient, RealtimeClient, Clipboard]
  end
  subgraph Heads["Platform heads"]
    D[Desktop]
    B[Browser]
    A[Android/iOS]
  end
  subgraph Api["Omnia.Api"]
    C[Controllers / Hubs]
    SVC[Services: Auth, Clip, Retention, Throttle]
    INF[Infrastructure: migration, readiness, logs, errors]
    DATA[Data: DbContext, entities, migrations]
    TEL[Telemetry]
  end
  SH[Omnia.Shared: contracts, routes, hub interface]
  DB[(PostgreSQL)]
  D --> Client
  B --> Client
  A --> Client
  Client --> SH
  Api --> SH
  C --> SVC --> DATA --> DB
  C --> TEL
  INF --> DATA
```

Dependency direction is inward: `Omnia.Shared` depends on nothing in the solution; both API and client depend
on it; `Omnia.Api` owns the database and business rules; ViewModels depend on interfaces, not concrete HTTP or
SignalR types.

## 2. Folder-by-folder rationale

### `src/Omnia.Shared`

`Contracts/`, `Http/`, and `Realtime/` hold DTOs, route constants, and the hub client interface. The API and
every client compile against the same assembly, so the wire format cannot drift silently. There are no EF
attributes, no ASP.NET dependencies, and no client dependencies.

**Why not duplicate DTOs?** Duplication is the usual source of "works on desktop, breaks on browser" contract
bugs. One shared assembly is cheaper than generated clients at this scale.

### `src/Omnia.Api`

| Folder | Responsibility | Why it is separate |
|---|---|---|
| `Controllers/` | HTTP surface, validation, status codes | Thin adapters; easy to test with `WebApplicationFactory` |
| `Hubs/` | SignalR endpoint and user groups | Realtime concerns do not leak into REST services |
| `Services/` | Auth, clips, retention, login throttle | Business rules are testable without HTTP |
| `Data/` | `DbContext`, entities, migrations | Persistence is replaceable and migration history is explicit |
| `Auth/` | JWT options, token service, bearer validation | Security policy is centralized, not spread across controllers |
| `Infrastructure/` | Migration runner, readiness check, request logging, DB exception mapping | Cross-cutting operational behavior |
| `Telemetry/` | Activity source and meters | Observability is explicit and named |
| `Program.cs` | Composition root | One place to see middleware, auth, rate limits, health, and DI |

**Why controllers stay thin:** validation and status mapping belong at the edge; user scoping, dedupe, quota,
and broadcast belong in services. This is what makes `ClipServiceTests` and `AuthServiceTests` possible without
a web server.

**Why `Infrastructure/` exists:** migration locking, readiness, structured request logging, and 503 mapping are
not domain rules. Keeping them out of `Services/` prevents business code from depending on ASP.NET/EF plumbing.

### `src/Omnia.Client`

The Avalonia shared library holds all Views, ViewModels, and Services. Platform heads (`Desktop`, `Browser`,
`Android`, `iOS`) are thin bootstraps that select clipboard capability and token storage.

| Folder | Responsibility | Why |
|---|---|---|
| `Views/` | XAML layout only | No business logic in code-behind |
| `ViewModels/` | UI state and commands | Testable with fakes; no HTTP/SignalR concrete types |
| `Services/` | API, realtime, clipboard, token storage, sync coordination | Interfaces let tests replace the network and OS |
| `Services/` platform implementations | Desktop/browser clipboard and token stores | Platform-specific behavior stays at the edge |

**Why MVVM:** Avalonia is XAML-first, and CommunityToolkit.Mvvm gives source-generated observable properties and
commands. ViewModels can be tested without a UI process, which is how the 163 client tests run in milliseconds.

**Why platform heads are thin:** clipboard access and secure storage differ per OS. The shared library defines
`IClipboardService` and `ITokenStore`; each head supplies the implementation. Adding a head does not fork the UI.

### `tests/`

- `Omnia.Api.Tests` uses `WebApplicationFactory` + Testcontainers for real PostgreSQL behavior (migrations,
  unique indexes, rate limits, sessions, hub broadcasts).
- `Omnia.Client.Tests` uses fakes for HTTP, SignalR, clipboard, settings, and time. It runs without Docker and
  covers the business rules that would otherwise only be caught manually.

**Why two projects:** the API suite is slower and needs Docker; the client suite must stay fast enough to run on
every change. Splitting them keeps the fast feedback loop intact.

### `deploy/` and `docs/`

`deploy/` contains operational artifacts (nginx, backup/restore, alerts, dashboard) that are not application
code. `docs/` contains security, incident, and verification evidence. Keeping them out of `src/` prevents the
application build from depending on operations files.

## 3. Key decisions and tradeoffs

| Decision | Benefit | Cost / limit |
|---|---|---|
| Shared contracts assembly | No wire-format drift | API and clients must be released together for breaking changes |
| REST for CRUD, SignalR for fan-out | Simple retries and pagination; push for live updates | Two paths to keep consistent; reconnect resync required |
| Account id as the SignalR group | Isolation by construction | No cross-account sharing; groups are per user |
| EF Core + PostgreSQL | Transactions, indexes, migrations, strong constraints | Migration discipline and a migration job |
| JWT access + refresh session row | Short-lived tokens with immediate revocation | One database read per authenticated request |
| Single API instance | No backplane, no distributed cache, simple deploy | Horizontal scaling needs Redis and sticky sessions |
| In-process login throttle | No extra infrastructure | Resets on restart; not shared across replicas |
| Client-side capability tiers | Honest UX per platform | Browser/iOS remain manual |
| Docker Compose | Reproducible local/self-hosted stack | Not a full orchestrator; no autoscaling |

## 4. How to add a feature without breaking the shape

1. Add or change the contract in `Omnia.Shared` first.
2. Put the rule in `Omnia.Api/Services` and test it without HTTP.
3. Add the thin controller/hub adapter and an endpoint/integration test.
4. Add the client service interface, then the ViewModel command.
5. Add a fake and a ViewModel/service test in `Omnia.Client.Tests`.
6. Update `Architecture.MD` and this rationale if a boundary moves.

## 5. What v1.1 deliberately did not change

- No microservice split. The API is one deployable unit with clear internal modules.
- No generic repository layer. EF Core's `DbContext` is already the unit of work; a repository would add
  indirection without a second storage provider.
- No MediatR/CQRS pipeline. The services are small enough that direct calls are clearer.
- No SignalR backplane. `Architecture.MD` explicitly scopes multi-instance scaling out; adding Redis without a
  deployment need would be speculative complexity.
