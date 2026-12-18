# Course deliverable matrix (P1–P14)

Status of each requested deliverable, with the evidence a reviewer can open.

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| P1 | Theme: problem, target users, benefits, core features, out of scope, success criteria | Done | `README.MD` → **Why Omnia** (six sections) |
| P2 | Architecture document | Done | `Architecture.MD`, `docs/architecture-rationale.md`, `docs/ui-ux.md` |
| P3 | AI-generated code, runnable, UI visible | Done | Desktop/Android/browser heads build; Cloudflare E2E (web + Android + desktop) passed 2026-12-17; Android release-signed tunnel APK; manual desktop↔Android sync verified both directions; screenshots in `docs/screenshots/` |
| P4 | MVP v1: two core features, brief → plan → build → verify → commit | Done | Feature 1 account-based real-time clips; feature 2 automatic clipboard sync; `checklist_mvp.md`, `DEMO_SCRIPT.md`; git history |
| P5 | Five user stories with acceptance criteria and meaningful unit tests, all passing | Done | `checklist_mvp.md` (US-1…US-5); **257 client + 109 API = 366 tests**, all green |
| P6 | Complete MVP: UI + logic + API, main flows, invalid/empty/loading/failure, regression; `HowToRun.md`, `checklist_mvp.md`, `demo.mp4` | Mostly done | Flows and failure states verified on desktop and the Android emulator, including live desktop↔Android sync; `HowToRun.md`, `checklist_mvp.md`. **`demo.mp4` is not recorded** — `DEMO_SCRIPT.md` is ready for it |
| P7 | Security test and change notes; README fresh clone; safe logs; fresh clone/install/run/build/deploy | Done | `docs/security-review.md`, `docs/incident-log-examples.md`, `docs/verification.md`, `docs/deployment-sikobe.md` |
| P8 | Deployment on VPS/RPi; reviewer sees it online; screenshots and test/build results | Done (public demo) | <https://lead-combines-sees-criterion.trycloudflare.com> (Cloudflare quick tunnel, `/ready` Healthy; keep `cloudflared` running) and <http://100.94.4.92:8090> (Tailscale fallback); `docs/deployment-sikobe.md`; deployed screenshots |
| P9 | At least 10 deployment bugs filed as issues and solved | Done | `docs/deployment-issues.md` (16 issues closed); GitHub issue history |
| P10 | Branch `v1.0` | Done | Tag `v1.0.0`; release artifacts in `docs/releases.md` |
| P11 | `v1.0_dev`/staging, 200+ unit tests, auto build → deploy → live, failed-test impact, screenshots, `v1.1` | Done | 366 tests; `.github/workflows/ci.yml`, `android-e2e.yml`, `android-release.yml`; `docs/testing-failure-impact.md`; `docs/verification.md` |
| P12 | Sensible folder architecture and the reason for it | Done | `docs/architecture-rationale.md`; project layout in `README.MD` |
| P13 | Project review: find bugs, fix bugs, add small features | Done | `docs/deployment-issues.md`; post-1.0.0 commits (encrypted cache, offline cold start, crash notifications, UI/UX pass, clipboard UI-thread fix, account back navigation, token-store recovery) |
| P14 | Final presentation: problem/users, completed features, one architecture diagram, live demo + failure response, testing/UAT finding | Mostly done | `docs/final-presentation.pptx` (11 slides, speaker notes), `docs/final-presentation.md`, `DEMO_SCRIPT.md`, `Architecture.MD`, `docs/screenshots/`; **UAT with external users is not recorded** — internal desktop/Android E2E and the clipboard UAT finding only |

## Open items before submission

1. **Record `demo.mp4`** using `DEMO_SCRIPT.md` (Android + Desktop). The script now covers the mobile
   path, including `adb reverse` and the APK.
2. **P8 public URL is a Cloudflare quick tunnel.** Keep `cloudflared` running; if it restarts, the URL
   changes and the web/Android builds must be rebuilt with the new URL. The Tailscale URL
   `http://100.94.4.92:8090` remains the private fallback.
3. **UAT.** Add one short paragraph naming who tried the app, the scenarios, one finding, and the
   follow-up. The existing evidence is internal manual/E2E, not external human UAT.
4. **Browser copy** needs HTTPS; the Cloudflare demo is HTTPS, but browser copy was not part of the
   E2E; demonstrate copy on Android/Desktop (see `docs/deployment-sikobe.md`).

## Verified test totals (2026-12-18)

```text
dotnet test tests/Omnia.Client.Tests   -> 257 passed, 0 failed
dotnet test tests/Omnia.Api.Tests      -> 109 passed, 0 failed
Total                                  -> 366 passed, 0 failed
```
