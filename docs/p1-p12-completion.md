# P1–P12 Completion Matrix

**Baseline:** `main` at `df262ba`, after merging the three gap PRs: #20 (P6/P9), #21 (P1/P11/P12), and
#22 (P4/P7/P8).
**Rule:** a requirement is **Done** only when its evidence exists in the repository; "Done with documented
deviation" means the requirement is met in substance but one stated part is deliberately different. "Out of
scope" means the requirement does not apply to this product, with the reason recorded.

| P# | Requirement | Status | Owner | Evidence | Residual note |
|---|---|---|---|---|---|
| P1 | README states the problem, target users, benefits, core MVP features, what is out of scope, and success criteria | **Done** | Docs/QA | [README.MD](../README.MD#why-omnia) sections *Why Omnia* → *Success criteria*; [checklist_mvp.md](../checklist_mvp.md); PR #21 | Keep the out-of-scope list aligned with release notes when scope changes. |
| P2 | Folder/code architecture that is coherent and explainable | **Done** | API + Client UI | [Architecture.MD](../Architecture.MD) (*Solution Structure*, *Domain Model*, *Data Flow*); [docs/architecture-rationale.md](architecture-rationale.md) | Android head is built and E2E-tested on the emulator; iOS head was not built in this environment. |
| P3 | Written rationale for the architecture choices | **Done** | Docs/QA + API | [docs/architecture-rationale.md](architecture-rationale.md) (*Shape*, *Folder-by-folder rationale*, *Key decisions*) | Single-instance design is deliberate; revisit if a backplane and distributed throttle are added. |
| P4 | Six explicit UI states (initial loading, empty, error + retry, populated, reconnecting, paused/disabled) with UI tests or screenshots | **Done with documented deviation** | Client UI | PR #22: state tests in `LoginViewModelTests`, `ClipboardViewModelTests`, `ShellViewModelTests`; screenshots in [docs/screenshots](../docs/screenshots) (`login`, `workspace-empty`, `workspace-clips`, `error-retry`) | Screenshots are desktop/headless captures, not a physical phone; Android visual behavior is emulator-only. |
| P5 | Local data / local CRUD | **Done with documented deviation** | Client UI | [docs/p5-local-data-decision.md](p5-local-data-decision.md); `FileClipCacheTests`, `ClipSyncServiceTests` cache cases, `DesktopUiE2ETests.ColdStart_Offline_ShowsCachedWorkspaceInsteadOfLogin` | An encrypted, bounded (200 clips / 256 KiB) read cache is implemented; cached startup navigates before session validation. There is no local CRUD, no offline write outbox, and the server remains authoritative. |
| P6 | Six explicit API contract cases, including malformed JSON | **Done** | API + Docs/QA | PR #20, commits `483903f` (wrap malformed JSON) and `04ad207` (contract matrix in `ApiClientTests`): success, empty page, HTTP failure, malformed JSON, model limits, invalid URL; `Omnia.Api.Tests` covers the server side | Client contract tests use a stub handler; real HTTP + PostgreSQL behavior stays in `Omnia.Api.Tests`. |
| P7 | Three advanced features (authentication, notifications, and device feedback such as haptics) | **Done** | Client UI + API | Auth: `AuthController`, `AuthService`, `AuthSessionTests`, `JwtTokenTests`; notifications: remote-clip in-app toast (`IRemoteClipNotifier`); device feedback: haptic pulse (`IHapticFeedback`, `AndroidHapticFeedback`, `VIBRATE`); notifications + haptics in PR #22 | Camera, location, and sensors are deliberately omitted: haptics is the third device feature, and the others add permission exposure without serving clipboard sync (see [risk register](risk-register.md)). Alerts are in-app, not OS notifications. |
| P8 | Adaptive layout, keyboard-safe input, accessibility properties, and four screenshots | **Done with documented deviation** | Client UI | PR #22: adaptive layout, keyboard-safe scroll, `AutomationProperties`, four screenshots in [docs/screenshots](../docs/screenshots) | No iOS build in this environment; accessibility is verified by properties and headless tests, not a screen-reader audit. |
| P9 | Clear separation of UI, logic, and data, with a small refactor and a regression test | **Done** | Client UI | PR #20, commits `483903f` + `04ad207`: shared authorized send/read path in `ApiClient`, malformed-JSON wrapping, regression tests | The refactor is internal; `IApiClient` callers and behavior are unchanged. |
| P10 | Deployment evidence: at least 10 filed issues fixed, safe logs, release artifacts, fresh-clone proof | **Done** | Release/Ops | [docs/deployment-issues.md](deployment-issues.md) (16 closed issues), [docs/incident-log-examples.md](incident-log-examples.md), [docs/verification.md](verification.md), [docs/releases.md](releases.md), release `v1.0.0` | Android release APK is release-signed (`omnia-android-1.0.0-release.apk`); the debug UI build is separate; emulator-tested, no Play Store listing. Deployment is single-instance. |
| P11 | Failed-test impact documented, with a safe way to show a red run | **Done** | Docs/QA | [docs/testing-failure-impact.md](testing-failure-impact.md): blocked surfaces, CI jobs, worked example, throwaway-branch reproduction; PR #21 | `main` is not branch-protected on GitHub, so the merge gate is reviewer policy rather than a server rule. |
| P12 | Risk register for device permission, sensitive storage, and logs | **Done** | Docs/QA + Release/Ops | [docs/risk-register.md](risk-register.md), linked from [SECURITY.md](../SECURITY.md); PR #21 | CSP + HSTS are configured in `deploy/omnia-web.conf`; browser tokens remain plaintext in `sessionStorage`. |

## Status summary

| Status | Count | Requirements |
|---|---|---|
| Done | 9 | P1, P2, P3, P6, P7, P9, P10, P11, P12 |
| Done with documented deviation | 3 | P4, P5, P8 |
| Out of scope | 0 | — |

> 9 + 3 + 0 = 12. P5's deviation is deliberate: the encrypted read cache is implemented, but local CRUD and
> the offline write outbox are not, because clips are server-authoritative and immutable. P7 is Done because
> authentication, notifications, and haptic device feedback are three delivered features; camera/location/
> sensors are a deliberate omission, not a missing feature.

## How to keep this honest

- When a requirement changes, update its evidence and rerun the named test.
- Do not change a status to **Done** without a file, test, or PR in the evidence column.
- The P4/P8 deviations are screenshot/accessibility scope (headless desktop captures, no physical phone or
  screen-reader audit), not missing behavior. The P5 deviation is an encrypted read-only cache with no local
  CRUD or write outbox, documented in [docs/p5-local-data-decision.md](p5-local-data-decision.md).
