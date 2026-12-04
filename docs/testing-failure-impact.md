# Failed-Test Impact

**Status:** a red test is a stop sign, not a warning. This page states what it blocks, which CI jobs run, how to
fix and rerun, and how to reproduce a red state without putting `main` at risk.

## 1. What a red test blocks

| Surface | Blocked? | Mechanism |
|---|---|---|
| Merge to `main` | **Yes, by policy** | A pull request is merged only when its `ci` run is green. `main` is not currently branch-protected on GitHub, so this is enforced by the reviewer, not by the server. |
| Release / tag | **Yes** | Release artifacts are built from a tag on a green commit (`docs/releases.md`); a red suite means no new tag and no replacement asset. |
| Deploy (compose/VPS) | **Yes** | The runbook deploys only a commit whose CI is green; the post-deploy smoke (`/live`, `/ready`, register → create) is the last check before calling it live. |
| Android emulator smoke | **No PR gate** | `android-e2e` is `workflow_dispatch` only. A red Android smoke blocks a release decision, not a merge. |

A failure is not "somebody else's flaky test" until it is reproduced. Treat a red run on `main` as a release
freeze for that commit.

## 2. CI jobs that run

Defined in `.github/workflows/ci.yml` and `.github/workflows/android-e2e.yml`:

| Job | Trigger | What it runs | Typical time |
|---|---|---|---|
| `build-test` | every push to `main`, every PR | Restore/build API + shared client + test projects; `Omnia.Client.Tests`; `Omnia.Api.Tests` (Testcontainers + PostgreSQL 17); Docker-context secret/exclusion check | 3–6 min |
| `desktop-e2e` | every push to `main`, every PR | `tests/Omnia.E2E.Tests`: real Avalonia headless UI, real Kestrel API, real PostgreSQL 17 container | 10–20 min |
| `android-e2e` | manual (`workflow_dispatch`) | Builds the APK, starts PostgreSQL + the real API, boots an emulator, runs `scripts/e2e-android.sh` | 20–30 min |
| `android-release` | manual or `android-build-*` tag | Publishes the APK | ~15 min |

The fast unit suite is deliberately separated from `desktop-e2e` so a UI regression does not hide a unit
regression, and vice versa. Both PR jobs must be green.

## 3. A concrete failure and the expected workflow

Example: after changing clipboard debounce behavior, this test fails:

```text
Failed Omnia.Client.Tests.ClipboardSyncCoordinatorTests.RapidSuccessiveChanges_CoalesceToFinalValue
  Assert.Equal() Failure: Values differ
  Expected: 1
  Actual:   2
```

The test proves a business rule (rapid clipboard changes upload once, with the final value). Two uploads means
the debounce or the "last sent" reset regressed.

Expected workflow:

1. **Reproduce locally**, without Docker:

   ```bash
   dotnet test tests/Omnia.Client.Tests \
     --filter "FullyQualifiedName~RapidSuccessiveChanges_CoalesceToFinalValue"
   ```

2. **Read the assertion, not the log noise.** Confirm which rule broke: debounce window, coalescing, or the
   retry/reset path in `ClipboardSyncCoordinator`.
3. **Fix the cause** in `src/`, not the assertion. If the rule itself changed on purpose, update the test and
   the acceptance criterion in `checklist_mvp.md` in the same commit.
4. **Rerun the narrow test**, then the whole affected suite:

   ```bash
   dotnet test tests/Omnia.Client.Tests
   dotnet test tests/Omnia.Api.Tests        # Docker must be running
   dotnet test tests/Omnia.E2E.Tests        # if UI/realtime behavior changed
   ```

5. **Commit the fix** with the failing test named in the body, push, and wait for both `build-test` and
   `desktop-e2e` to turn green. Do not merge on a partial run.

For a UI-only regression, the same loop applies with the `desktop-e2e` job; its TRX artifact
(`desktop-e2e-results`) is uploaded on failure.

## 4. Reproduce a red state safely

Never break `main` or a release branch to demonstrate a failure. Use a throwaway branch:

```bash
git switch main
git pull --ff-only
git switch -c test/red-demo
# make the smallest deliberate break, e.g. change the expected count in one test
dotnet test tests/Omnia.Client.Tests --filter "FullyQualifiedName~RapidSuccessiveChanges_CoalesceToFinalValue"
git add -A && git commit -m "test: demonstrate a red run (throwaway)"
git push -u origin test/red-demo
gh pr create --draft --base main --head test/red-demo --title "RED DEMO - do not merge"
```

Open the PR checks page and capture: the failing job, the failing test name, and the assertion diff. Then:

```bash
gh pr close --delete-branch
```

Rules for the demo:

- Draft PR only; never merge it, never force-push `main`.
- No `--no-verify`, no skipping the suite, no "fix" that only hides the failure.
- Redact tokens, emails, hostnames, and IPs from any screenshot; clip text and `access_token` values must not
  appear.
- Keep the branch short-lived; delete it after the screenshot.

## 5. Evidence to attach

- Screenshot of the red PR check and the failing test name.
- Screenshot of the same test green after the fix (or the CI run link).
- The exact local command used to reproduce, and the commit that fixed it.

## 6. Related

- [README Delivery Evidence](../README.MD#delivery-evidence)
- [MVP checklist](../checklist_mvp.md)
- [E2E testing](e2e-testing.md)
- [Safe logs and remediation](incident-log-examples.md)
