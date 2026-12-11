# End-to-end testing

Omnia has two E2E layers:

| Layer | Project / script | Runs in PR CI | Real backend |
|---|---|---|---|
| Desktop + shared UI | `tests/Omnia.E2E.Tests` | Yes (`desktop-e2e` job) | Real API process + PostgreSQL 17 container |
| Android smoke | `scripts/e2e-android.sh` | No (manual workflow) | Real API + PostgreSQL, emulator/device |

The desktop suite deliberately uses **no fakes**: it launches the real `App` from `Omnia.Client` on
Avalonia's headless platform, a real `Omnia.Api` Kestrel process on a free loopback port, and a real
PostgreSQL 17 instance from `Testcontainers.PostgreSql`. Requests, JWTs, SignalR, EF Core migrations,
and the client's HTTP/SignalR services all run for real.

## Desktop/shared UI E2E

### Prerequisites

- .NET SDK 10.0.x
- Docker running locally (Testcontainers pulls `postgres:17` on first use)
- No Android/iOS workloads required

### Run

```bash
dotnet test tests/Omnia.E2E.Tests
```

The first run pulls `postgres:17`; afterwards the suite takes roughly 20 seconds. To see per-test
output:

```bash
dotnet test tests/Omnia.E2E.Tests --logger "console;verbosity=normal"
```

`tests/Omnia.E2E.Tests` references `src/Omnia.Api`, so building the test project also builds the API.
The harness launches `src/Omnia.Api/bin/<Configuration>/net10.0/Omnia.Api.dll`; run the same
configuration (`Debug` by default, or `dotnet test -c Release`).

### What is covered

1. **Register → workspace** — fill the real email/password `TextBox` controls, click the real
   "No account? Sign up" and "Sign up" buttons, and assert `ClipboardView` is shown with the
   auto-sync toggle on.
2. **Create clip → appears in the list** — type into `ClipInput`, press Enter (the view's real
   `KeyDown` handler), and assert the clip text is visible in the `ItemsControl`.
3. **Delete clip → disappears** — perform the view's swipe-left gesture (pointer down/move/up past
   the 60px threshold) and assert the clip is gone.
4. **Sign out → login page** — open Account, click Sign out, and assert `LoginView` is shown.
5. **Auto-sync toggle persists** — click the `ToggleSwitch`, wait for `auto-sync.dat` in the
   isolated per-test data directory, restart the application with the same directory, and assert the
   toggle is still off (the persisted token also restores the session).
6. **Empty/whitespace input creates no clip** — submit empty and whitespace-only text through the
   real input and assert the list stays empty.
7. **Server down at sign-up** — a stopped API shows the notification and leaves the form usable.
8. **Offline cold start** — a restarted app with an unreachable API paints the cached workspace
   instead of dropping to the login page.

### How it works

- `Infrastructure/AvaloniaHeadlessHost` runs `AppBuilder.Configure<App>().UseHeadless(...)` with a
  `ClassicDesktopStyleApplicationLifetime`, then `lifetime.Start()` — the same startup path as
  `Omnia.Client.Desktop` (`Program.cs`). The real `MainWindow` is created by
  `App.OnFrameworkInitializationCompleted`.
- Each test gets a fresh application instance and a fresh temp data directory. `ITokenStore`,
  `IAutoSyncSettings`, and `IDeviceIdStore` are redirected there through the existing
  `App.ConfigurePlatformServices` seam; `App.ConfigureClient` sets `ApiOptions.BaseUrl`.
- `Infrastructure/ApiProcessHost` starts the API with `dotnet <api.dll>`, `ASPNETCORE_URLS` on a free
  loopback port, a fixed high-entropy JWT secret, and the Testcontainer connection string. It polls
  `/ready` and fails with the captured API log if the process exits.
- The PostgreSQL container is shared by the collection; the database is created once. **Each test
  starts its own API process** so the in-process rate limiter and hosted services cannot leak
  between scenarios.
- Tests poll visible state (`UiDriver.WaitForAsync`) instead of sleeping for fixed durations. Only
  the absence of state is asserted immediately, after the synchronous command has run.

### Test seams

The suite uses only two production seams, both minimal:

1. `App.ConfigureClient` / `App.ConfigurePlatformServices` / `App.ClipboardCapability` already
   existed for the desktop, browser, Android, and iOS heads.
2. `App.Initialize` skips `AttachDeveloperTools()` when `OMNIA_DISABLE_DEVTOOLS=1`. Developer tools
   support a single attachment per process; automated UI hosts create several `Application`
   instances in one test process. Debug builds keep the normal behavior unless the variable is set.

### Known limitations

- Avalonia 12.1.3 package reference assemblies strip `[PrivateApi]` members. The harness reaches
  `Dispatcher.ResetBeforeUnitTests`, `Dispatcher.ResetForUnitTests`,
  `AppBuilder.ResetSetupForUnitTests`, and the private `App.services` field by reflection. A
  version bump may require updating `Infrastructure/AvaloniaTestHooks.cs`.
- The headless platform has no OS clipboard. The suite therefore asserts the clip list and the
  auto-sync setting file, not OS clipboard contents.
- Tests run serially (`CollectionBehavior(DisableTestParallelization = true)`) because Avalonia's
  headless platform and the `App` statics are process-wide.
- Assertions are made against the visual tree; there is no pixel/screenshot comparison. The Android
  script captures a screenshot for diagnostics.

## Manual cross-device check

The automated suites are per-head. A manual check on 2026-12-11 signed the Android emulator and the
Desktop client into the same account: a clip created on Android appeared on Desktop without a
refresh, and a clip created on Desktop appeared on Android. The automated fan-out proof remains
`ClipSyncLatencyTests` (two SignalR connections, 2-second budget).

## Android smoke E2E

### Prerequisites

- A booted emulator or physical device visible to `adb devices`
- `adb` on `PATH`, or `ADB=/path/to/adb`
- The API reachable on the host at `http://127.0.0.1:8080/ready`
- `artifacts/omnia-android-1.0.0.apk` (or `APK=<path>`)

Start the API stack (or any API on port 8080) first:

```bash
docker compose up -d --wait
```

### Run

```bash
bash scripts/e2e-android.sh
```

The script:

1. Skips with a clear `SKIP:` message and exit code 0 when no device is attached
   (`E2E_REQUIRE_DEVICE=1` turns that into an error).
2. Verifies `/ready`, installs the APK with `adb install -r`, and maps the device loopback with
   `adb reverse tcp:8080 tcp:8080`.
3. Clears app data, disables the first-boot Calendar OOBE on the test device, launches
   `com.welazure.omnia`, and waits for the app to be foreground.
4. Switches to registration mode, fills the email/password fields, and registers a unique account.
5. Enters a unique clip in the workspace input and presses Enter.
6. Verifies the clip appears. On the tested API 35 image Avalonia's accessibility bridge exposes the
   login and workspace text, so the script taps exact `uiautomator` bounds; if an image does not
   expose them, it falls back to checking the clip through the API and keeps the screenshot for
   manual confirmation.
7. Writes `artifacts/android/e2e.png` on success and captures `e2e.png`, `e2e-logcat.txt`, and
   `e2e-ui.xml` on failure.

### Emulator result

On the `omnia-test` AVD (Pixel 5, Android 15/API 35, WHPX) the script registers an account
(`POST /auth/register` → 201), reaches the workspace, negotiates the SignalR hub
(`POST /hubs/clips/negotiate` → 200), creates a clip (`POST /clips` → 201), and finds that clip in
the UI — so the hub event reached the device.

Earlier runs crashed instead. The app targets API 36, and Android blocks cleartext HTTP for apps
that target API 28+. The Java HTTP stack behind `AndroidMessageHandler` enforces that policy even
for loopback, while the REST client (`IHttpClientFactory`) uses the managed handler and was
unaffected, so only the SignalR negotiate failed:

```text
System.Net.Http.HttpRequestException: Connection failure
 ---> Java.IO.IOException: Cleartext HTTP traffic to localhost not permitted
   at com.android.okhttp.HttpHandler$CleartextURLFilter.checkURLPermitted
```

`src/Omnia.Client.Android/Resources/xml/network_security_config.xml` now permits cleartext for
`localhost`, `127.0.0.1` and `::1` only, so the demo APK works over
`adb reverse tcp:8080 tcp:8080` while every remote host still has to use HTTPS. `RealtimeClient`
also treats a failed hub handshake as "offline" rather than fatal: the workspace still opens, the
status line reads `Auto-sync on - offline`, and clips keep flowing over REST.

The script also force-stops and disables `com.google.android.calendar` on the test device; the
Google APIs image ships a multi-page "What's New" OOBE that steals focus from the app mid-flow.

### Coordinates and fallbacks

Avalonia's Android accessibility bridge may or may not expose text nodes to `uiautomator`, so the
script first tries to tap by node bounds and otherwise falls back to deterministic DIP coordinates
derived from the layouts:

- Login panel: 320 DIP wide, vertically centered, `Spacing=12`; email/password/submit/toggle at
  roughly +66/+110/+154/+198 DIP from the panel top.
- Workspace input (`ClipInput`): about 110 DIP from the top.
- The screen size and density are read from `adb shell wm size` / `wm density`, so the fallback
  scales across devices.

Environment variables: `APK`, `PACKAGE`, `API_PORT`, `API_URL`, `ARTIFACT_DIR`, `ADB`,
`ANDROID_SERIAL`, `E2E_REQUIRE_DEVICE`.

### Manual CI workflow

`.github/workflows/android-e2e.yml` is `workflow_dispatch` only. It builds the APK, starts
PostgreSQL + the real API, boots an Android 34 x86_64 emulator, and runs the script. PR CI never
waits on an emulator.

## CI

`.github/workflows/ci.yml` has a separate `desktop-e2e` job:

- restores/builds `tests/Omnia.E2E.Tests`
- runs the suite on `ubuntu-latest` (Docker is available for Testcontainers)
- uploads `TestResults/desktop-e2e.trx` on failure

It is separate from `build-test` so the fast unit suites stay fast.

## Troubleshooting

| Symptom | Fix |
|---|---|
| `The API assembly was not found at .../Omnia.Api.dll` | Build the E2E project (`dotnet build tests/Omnia.E2E.Tests`) so the `Omnia.Api` project reference is built in the same configuration. |
| `Omnia.Api exited ... before becoming ready` | Read the API log in the exception; usually PostgreSQL was unreachable or the JWT secret failed validation. |
| `Docker is not running` / Testcontainers cannot connect | Start Docker Desktop / the Docker daemon. |
| Avalonia setup throws `Setup was already called` | The reflection hooks in `AvaloniaTestHooks` did not run; check the Avalonia version. |
| Android script prints `SKIP: no booted Android device` | Start an emulator (`emulator -avd <name>`) or set `E2E_REQUIRE_DEVICE=1` to fail instead. |
| Android app cannot reach the API | Confirm `adb reverse --list` contains `tcp:8080 tcp:8080` and `/ready` returns 200 on the host. |
