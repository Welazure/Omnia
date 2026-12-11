# Omnia 1.0.0 release artifacts

The Windows archive is built from the `v1.0.0` tag. The Android APK was rebuilt from `main`
(`925f410` plus the 2026-12-11 UI/UX pass) so it includes the post-1.0.0 encrypted read cache,
offline cold start, crash-notification, `Omnia` app-label, dark splash, and mobile-first UI changes;
the original `v1.0.0` APK remains attached to the GitHub release. The Android build includes the loopback cleartext/network-security fix; rebuilding
from the older `release/android-1.0.0` branch (`ae4f3ae`) would reproduce the pre-fix APK that
crashes after registration.

| Platform | Asset | Build | Size (bytes) | SHA-256 |
|---|---|---|---|---|
| Windows x64 | `omnia-win-x64-1.0.0.zip` | `v1.0.0` tag | 74,984,535 | `5f340bfe6a5cd9663cf8ed523fd68ac31be7cd784b3484de1fd6247354699bcd` |
| Android (release-signed) | `omnia-android-1.0.0-release.apk` | `main` + hardening | 48,820,594 | `4be55b7eb442bed9458052d3e7d9531f6aeeff36f49982c8888bde2529af46cf` |
| Android (debug, UI pass) | `omnia-android-1.0.0-main.apk` | `main` + UI pass | 48,631,919 | `79f2366f164fc37cec2bab13c536b3032df8fb22ea80aa5abe3f5fae12a9a2b2` |
| Android (original) | `omnia-android-1.0.0.apk` | `v1.0.0` tag | 29,282,276 | `820a5ef8135968cf905766f3679f28fee8b5e50acbdce0c7fef990e1a89526db` |

All three Android assets are attached to the same `v1.0.0` release. Download
`omnia-android-1.0.0-release.apk` for the release-signed submission build (default API
`http://localhost:8080`, hardened manifest with `allowBackup=false`); use
`omnia-android-1.0.0-main.apk` for the debug-signed UI build; keep the original
`omnia-android-1.0.0.apk` only if you need to reproduce the tagged build. The keystore is not
committed: `artifacts/keystore/omnia-release.jks`, alias `omnia`, password in
`artifacts/keystore/password.txt` (both gitignored).

Verify a download with:

```powershell
Get-FileHash .\omnia-win-x64-1.0.0.zip -Algorithm SHA256
Get-FileHash .\omnia-android-1.0.0-main.apk -Algorithm SHA256
Get-FileHash .\omnia-android-1.0.0.apk -Algorithm SHA256
```

```bash
sha256sum omnia-win-x64-1.0.0.zip omnia-android-1.0.0-main.apk omnia-android-1.0.0.apk
```

## Windows x64

1. Download and extract `omnia-win-x64-1.0.0.zip`.
2. Start the API (Docker Compose or `dotnet run --project src/Omnia.Api`) and note its URL.
3. Run `Omnia.Client.Desktop.exe` from the extracted folder. If the API is not on
   `http://localhost:8080`, set `OMNIA_API_BASE_URL` before starting the client:

   ```powershell
   $env:OMNIA_API_BASE_URL = "https://relay.example.com"
   .\Omnia.Client.Desktop.exe
   ```

The archive is a self-contained win-x64 publish, so no separate .NET runtime install is required.

## Android

Requirements: Android 6.0 (API 23) or newer, ARM64 or x86_64 device/emulator.

1. Download `omnia-android-1.0.0-main.apk` (recommended) or `omnia-android-1.0.0.apk` (original tag
   build).
2. Install it with `adb install omnia-android-1.0.0-main.apk`, or copy it to the device and allow
   installation from unknown sources for the file manager.
3. The APK reads its API base URL from `OMNIA_API_BASE_URL`, which Android apps cannot set at
   runtime, so the packaged default is `http://localhost:8080`. For a local demo, forward the
   device port to the machine running the API:

   ```bash
   adb reverse tcp:8080 tcp:8080
   ```

   For any backend on another host, rebuild the APK with the URL baked in:

   ```bash
   OMNIA_API_BASE_URL=https://relay.example.com dotnet publish src/Omnia.Client.Android/Omnia.Client.Android.csproj \
     -c Release -f net10.0-android -p:AndroidPackageFormat=apk
   ```

   The client rejects plaintext HTTP to non-loopback hosts; use HTTPS outside local development.
   Android also blocks cleartext by default, so the APK ships a network security config that
   permits it for `localhost`, `127.0.0.1` and `::1` only — enough for the `adb reverse` demo above,
   and remote relays still need HTTPS.

Package identity (verified with `aapt dump badging`):

```text
package: name='com.welazure.omnia' versionCode='1' versionName='1.0.0'
sdkVersion:'23' targetSdkVersion:'36'
```

### Signing caveat

The APK is signed with the Android debug key (`CN=Android Debug`), because no release keystore is
committed to the repository. It installs and runs for demos, but it is **not Play Store-ready**:
a production build must be signed with a private upload key and the key must stay outside the repo.
