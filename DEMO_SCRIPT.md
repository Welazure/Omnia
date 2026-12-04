# Demo Script — record `demo.mp4`

A ~3–4 minute walkthrough covering every user story. The presenter records this locally (OBS / Windows Game
Bar `Win+G` / Loom) and saves the result as `demo.mp4` at the repo root. The repository ships this script and
the runbook, not a fabricated video.

**Before recording**

1. Backend running: `docker compose up --build` → `curl -i http://localhost:8080/health` shows `200 OK`.
2. Open **two** Desktop clients (two terminals):
   ```bash
   dotnet run --project src/Omnia.Client.Desktop
   dotnet run --project src/Omnia.Client.Desktop
   ```
   (If Windows blocks a second instance on the same settings, that is fine — sign in to account A in
   one window and account B in the other to also show isolation; or use a second machine.)
3. Have a plain text editor open to show the OS clipboard.

---

## Segment 1 — App runs + tests pass (40s)

- Terminal: `curl -i http://localhost:8080/health` → point at **200 OK**.
- Terminal: `dotnet test tests/Omnia.Client.Tests` → point at **Passed: 163**.
- Terminal: `dotnet test tests/Omnia.Api.Tests` → point at **Passed: 106**.
- Say: *"The backend is up and all unit tests are green — 269 tests total."*

## Segment 2 — US-1 register / sign in (30s)

- In client 1, register with `student1@omnia.test` / a password; you land in the workspace.
- Say: *"Sign-up returns a JWT; the workspace opens connected."*
- (Optional) In client 2, sign in to the **same** account.

## Segment 3 — US-2 create a clip + validation (30s)

- Type `Hello from device 1` and submit → it appears at the top of the list.
- Click submit again with the **empty** box (or spaces) → nothing is added.
- Say: *"Empty input is rejected client-side and on the server."*

## Segment 4 — US-3 realtime sync / copy / delete (45s)

- With both clients signed into the same account, the new clip appears in **both** without refresh.
- In client 2, click **Copy** on that clip, then paste into the text editor → shows the text.
- In client 1, **Delete** the clip → it disappears from both.
- Say: *"Clips fan out to every device on the account in real time."*

## Segment 5 — US-4 automatic two-way clipboard sync (60s)

- In the text editor, select and **copy** `auto-sync-text` (Ctrl+C).
- Within ~1–2 s it appears as a new clip in both clients (uploaded automatically) and on the OS
  clipboard of the other device (auto-applied).
- Point out there is **one** new clip only (no echo/duplicate).
- Say: *"Copying anywhere uploads once and lands on the other device's clipboard — values Omnia wrote
  are suppressed so there is no loop."*

## Segment 6 — US-5 pause / persist + tiers (40s)

- Flip the workspace **auto-sync toggle off**.
- Copy `should-not-upload` (Ctrl+C) → **no** new clip appears. Manual **Submit** still works.
- Restart the client → the toggle is still **off** (persisted).
- Show `README.md` capability table (Desktop Supported, Android BestEffort, iOS/Browser Manual).
- Say: *"Pausing stops both directions and survives a restart; each head declares its capability tier."*

## Segment 7 — closing (15s)

- Say: *"That's MVP v1: account-based real-time clip sharing plus automatic two-way clipboard sync,
  269 unit tests passing, runnable end-to-end."*

---

### What the recording should visibly contain
- `200 OK` from `/health` and both test totals (163 and 106).
- Two clients showing the **same** clip list.
- A paste from the OS clipboard proving Copy works.
- A new clip appearing with **no manual submit** after Ctrl+C (auto-upload) and **no duplicate**.
- Toggle off → Ctrl+C produces no clip; after restart the toggle is still off.
