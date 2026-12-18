# Demo Script — record `demo.mp4`

A ~4–5 minute walkthrough covering every user story, recorded on the **Android app** plus one Desktop
client. The presenter records this locally (OBS / Windows Game Bar `Win+G` / Loom) and saves the result
as `demo.mp4` at the repo root. The repository ships this script and the runbook, not a fabricated
video.

**Before recording**

1. Backend running:
   ```bash
   docker compose up --build
   curl -i http://localhost:8080/health    # 200 OK
   ```
2. Boot an Android emulator (Android Studio Device Manager, or `emulator -avd <name>`) or connect a
   phone, then confirm it is visible:
   ```bash
   adb devices
   ```
3. The shipped APK talks to `http://localhost:8080`, so map the device loopback to the host:
   ```bash
   adb reverse tcp:8080 tcp:8080
   ```
4. Install the current APK (rebuilt from `main`):
   ```bash
   adb install -r artifacts/omnia-android-1.0.0-release.apk
   ```
5. Start one Desktop client:
   ```bash
   dotnet run --project src/Omnia.Client.Desktop
   ```
6. Have a plain text editor open on the desktop to show the OS clipboard.

> If you demo only one platform, make it Android — it is the mobile deliverable. The Desktop client is
> the second device that proves real-time fan-out.

---

## Segment 1 — App runs + tests pass (40s)

- Terminal: `curl -i http://localhost:8080/health` → point at **200 OK**.
- Terminal: `dotnet test tests/Omnia.Client.Tests` → point at **Passed: 257**.
- Terminal: `dotnet test tests/Omnia.Api.Tests` → point at **Passed: 109**.
- Say: *"The backend is up and all unit tests are green — 366 tests total."*

## Segment 2 — US-1 register / sign in on Android (30s)

- On the phone/emulator, tap **Sign up**, register with `student1@omnia.test` / a password; you land in
  the workspace with the connection dot green.
- Say: *"Sign-up returns a JWT; the workspace opens connected on Android."*
- (Optional) Sign in to the **same** account on the Desktop client.

## Segment 3 — US-2 create a clip + validation (30s)

- On Android, type `Hello from my phone` and tap **Send** → it appears at the top of the list.
- Tap **Send** again with the **empty** box (or spaces) → nothing is added.
- Say: *"Empty input is rejected client-side and on the server."*

## Segment 4 — US-3 realtime sync / copy / delete (60s)

- With the Desktop client signed into the same account, the phone's clip appears there **without a
  refresh**.
- On Android, **tap** the clip → it is copied to the phone clipboard. Paste into a note app (or the
  input box) to show the text.
- On Android, **swipe the clip left** past the threshold → it disappears, and it disappears on the
  Desktop client too.
- Say: *"Clips fan out to every device on the account in real time; tap copies, swipe deletes."*

## Segment 5 — US-4 automatic two-way clipboard sync (60s)

Android clipboard reads are **best-effort** (Android 10+ restricts them to the focused app), so show
the guaranteed path on Desktop:

- On Desktop, select and copy `auto-sync-text` (Ctrl+C).
- Within ~1–2 s it appears as a new clip in both clients and on the phone's clipboard.
- Point out there is **one** new clip only (no echo/duplicate).
- Optional Android proof: keep Omnia in the foreground and copy text from another app, then return —
  the change uploads. State that background reads are not guaranteed.

Say: *"Copying anywhere uploads once and lands on the other device's clipboard; values Omnia wrote
are suppressed so there is no loop."*

## Segment 6 — US-5 pause / persist + tiers (40s)

- Flip the workspace **auto-sync toggle off** (on Desktop or Android).
- Copy `should-not-upload` (Ctrl+C) → **no** new clip appears. Manual **Send** still works.
- Restart the client → the toggle is still **off** (persisted).
- Show `README.md` capability table (Desktop Supported, Android BestEffort, iOS/Browser Manual).
- Say: *"Pausing stops both directions and survives a restart; each head declares its capability tier."*

## Segment 7 — closing (15s)

- Say: *"That's MVP v1: account-based real-time clip sharing plus automatic two-way clipboard sync,
  366 unit tests passing, and an Android build that runs end-to-end."*

---

### What the recording should visibly contain
- `200 OK` from `/health` and both test totals (**257** and **109**).
- The Android app running on a device/emulator: sign-up, workspace, and the auto-sync toggle.
- The same clip list on Android and Desktop without a manual refresh.
- A paste on Android after tapping a clip (proves copy), and a swipe-left delete reflected on Desktop.
- A new clip appearing with **no manual submit** after Ctrl+C (auto-upload) and **no duplicate**.
- Toggle off → Ctrl+C produces no clip; after restart the toggle is still off.
