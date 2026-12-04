# P1–P12 Completion Matrix

**Baseline:** `main` at `91ba58d` plus the gap branches and PRs (`gaps/docs`, `gaps/ui`, `gaps/tests`).
**Rule:** a requirement is **Done** only when its evidence exists in the repository; "Done with documented
deviation" means the requirement is met in substance but one stated part is deliberately different. "Out of
scope" means the requirement does not apply to this product, with the reason recorded.

P4/P7/P8 are delivered by `gaps/ui`; P6/P9 by PR #20 (`gaps/tests`). Merge those PRs before tagging a release; this
matrix is the cross-PR accountability record, not a claim that every row is already on `main`. Snapshot:
2026-12-04, `main` at `91ba58d`; rows citing a branch are verified against that branch at this snapshot.

| P# | Requirement | Status | Owner | Evidence | Residual note |
|---|---|---|---|---|---|
| P1 | README states the problem, target users, benefits, core MVP features, what is out of scope, and success criteria | **Done** | Docs/QA | [README.MD](../README.MD#why-omnia) sections *Why Omnia* → *Success criteria*; [checklist_mvp.md](../checklist_mvp.md) | Keep the out-of-scope list aligned with release notes when scope changes. |
| P2 | Folder/code architecture that is coherent and explainable | **Done** | API + Client UI | [Architecture.MD](../Architecture.MD) (*Solution Structure*, *Domain Model*, *Data Flow*); [docs/architecture-rationale.md](architecture-rationale.md) | Mobile heads need the Android/iOS workloads; they were not built on this host. |
| P3 | Written rationale for the architecture choices | **Done** | Docs/QA + API | [docs/architecture-rationale.md](architecture-rationale.md) (*Shape*, *Folder-by-folder rationale*, *Key decisions*) | Single-instance design is deliberate; revisit if a backplane and distributed throttle are added. |
| P4 | Six explicit UI states (initial loading, empty, error + retry, populated, reconnecting, paused/disabled) with UI tests or screenshots | **Done with documented deviation** | Client UI | `gaps/ui` branch/PR: state tests and headless screenshots; existing `LoginViewModelTests`, `ClipboardViewModelTests`, `ShellViewModelTests` | Screenshots are desktop/headless captures, not a physical phone; Android visual behavior is emulator-only. |
| P5 | Local data / local CRUD | **Out of scope** | Client UI | [docs/p5-local-data-decision.md](p5-local-data-decision.md) | Clips are server-authoritative and immutable. Local state is limited to the session token, device id, and auto-sync toggle; there is no offline cache or outbox. |
| P6 | Six explicit API contract cases, including malformed JSON | **Done** | API + Docs/QA | PR #20, commits `483903f` (wrap malformed JSON) and `04ad207` (contract matrix in `ApiClientTests`): success, empty page, HTTP failure, malformed JSON, model limits, invalid URL; `Omnia.Api.Tests` covers the server side | Client contract tests use a stub handler; real HTTP + PostgreSQL behavior stays in `Omnia.Api.Tests`. |
| P7 | Three advanced features (authentication, notifications, and a device feature such as camera/location/sensor) | **Done with documented deviation** | Client UI + API | Auth: `AuthController`, `AuthService`, `AuthSessionTests`, `JwtTokenTests`; notifications: remote-clip in-app toast + haptic feedback (`IRemoteClipNotifier`, `IHapticFeedback`, `VIBRATE`) in the `gaps/ui` branch/PR | 2 of 3 delivered. Camera, location, and sensors are unrelated to clipboard sync and would add permission exposure, so they are deliberately omitted (see [risk register](risk-register.md)). Alerts are in-app, not OS notifications. |
| P8 | Adaptive layout, keyboard-safe input, accessibility properties, and four screenshots | **Done with documented deviation** | Client UI | `gaps/ui` branch/PR: adaptive layout, keyboard-safe scroll, `AutomationProperties`, four screenshots | No iOS build in this environment; accessibility is verified by properties and headless tests, not a screen-reader audit. |
| P9 | Clear separation of UI, logic, and data, with a small refactor and a regression test | **Done** | Client UI | PR #20, commits `483903f` + `04ad207`: shared authorized send/read path in `ApiClient`, malformed-JSON wrapping, regression tests | The refactor is internal; `IApiClient` callers and behavior are unchanged. |
| P10 | Deployment evidence: at least 10 filed issues fixed, safe logs, release artifacts, fresh-clone proof | **Done** | Release/Ops | [docs/deployment-issues.md](deployment-issues.md) (16 closed issues), [docs/incident-log-examples.md](incident-log-examples.md), [docs/verification.md](verification.md), [docs/releases.md](releases.md), release `v1.0.0` | Android APK is debug-signed and emulator-tested; no Play Store listing. Deployment is single-instance. |
| P11 | Failed-test impact documented, with a safe way to show a red run | **Done** | Docs/QA | [docs/testing-failure-impact.md](testing-failure-impact.md): blocked surfaces, CI jobs, worked example, throwaway-branch reproduction | `main` is not branch-protected on GitHub, so the merge gate is reviewer policy rather than a server rule. |
| P12 | Risk register for device permission, sensitive storage, and logs | **Done** | Docs/QA + Release/Ops | [docs/risk-register.md](risk-register.md), linked from [SECURITY.md](../SECURITY.md) | No CSP is configured; browser tokens remain plaintext in `sessionStorage`. |

## Status summary

| Status | Count | Requirements |
|---|---|---|
| Done | 8 | P1, P2, P3, P6, P9, P10, P11, P12 |
| Done with documented deviation | 3 | P4, P7, P8 |
| Out of scope | 1 | P5 |

> 8 + 3 + 1 = 12. P4/P7/P8 evidence lands with `gaps/ui`; P6/P9 with `gaps/tests`.

## How to keep this honest

- When a gap PR merges, replace the branch name with the PR number and re-run the named tests.
- Do not change a status to **Done** without a file, test, or PR in the evidence column.
- P4/P7/P8 evidence lands with `gaps/ui`; P6/P9 with `gaps/tests`. If one of those PRs is not merged, its row
  is the first thing to re-check before a release.
