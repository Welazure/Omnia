# OWASP MASVS v2.0 Analysis — Omnia Android

**Standard:** OWASP MASVS 2.0.0 (2024)  
**Target:** `com.welazure.omnia` 1.0.0, minSdk 23, targetSdk 36, release-signed APK  
**Method:** static review, APK inspection (`apksigner`, `aapt`), unit/integration tests, manual checks. This is an engineering self-assessment, not a MASVS certification or a dynamic penetration test.

## Summary

| Category | Status | Notes |
|---|---|---|
| MASVS-STORAGE | **Partial** | Encrypted app-private token/cache; backups disabled; browser storage is plaintext. |
| MASVS-CRYPTO | **Partial** | AES-GCM/DPAPI, SHA-256, PBKDF2; no Android Keystore/hardware-backed key. |
| MASVS-AUTH | **Mitigated** | 15-minute JWT, rotating refresh tokens, revocation, lockout, hub token. |
| MASVS-NETWORK | **Partial** | HTTPS for remote; cleartext loopback only; no certificate pinning. |
| MASVS-PLATFORM | **Partial** | Only the launcher is exported; no WebView; no `FLAG_SECURE` on clips. |
| MASVS-CODE | **Partial** | targetSdk 36, secure defaults, no vulnerable NuGet; no container scan/SBOM. |
| MASVS-RESILIENCE | **Gap** | No root/tamper/anti-debug/obfuscation; release signing only. |
| MASVS-PRIVACY | **Partial** | No analytics/third-party SDKs; no account deletion; no privacy policy. |

## MASVS-STORAGE

| Control | Status | Evidence |
|---|---|---|
| STORAGE-1 — sensitive data stored securely | **Partial** | Android token and clip cache are app-private; AES-GCM with a per-user 0600 key; backups and device transfer disabled (`allowBackup=false`, `dataExtractionRules`). Browser tokens are plaintext `sessionStorage` (web client, not Android). |
| STORAGE-2 — no unintended leakage | **Mitigated** | Logs redact query/body and hash the user id; the cache is bounded to 200 clips/256 KiB and cleared on sign-out/session expiry; no clipboard history beyond the stored clips. |

**Gap:** no hardware-backed keystore for the token key; a rooted device can read app-private files.

## MASVS-CRYPTO

| Control | Status | Evidence |
|---|---|---|
| CRYPTO-1 — strong cryptography | **Mitigated** | AES-GCM for local secrets/cache; DPAPI on Windows; PBKDF2-HMAC-SHA256 for passwords; SHA-256 for refresh-token hashes; 48-byte random refresh tokens. |
| CRYPTO-2 — key management | **Partial** | Per-user 0600 key file in app-private storage; no Android Keystore/StrongBox; no key rotation. |

**Gap:** move the Android token key to the Android Keystore for hardware-backed protection.

## MASVS-AUTH

| Control | Status | Evidence |
|---|---|---|
| AUTH-1 — authentication protocol | **Mitigated** | Email/password with PBKDF2; 8–128 character policy; auth rate limit; 5-failure lockout; no credentials in logs. |
| AUTH-2 — session management | **Mitigated** | 15-minute access token; rotating 48-byte refresh token stored as SHA-256; session id + token version claims; logout/logout-all/password change revoke immediately; 60-second hub token. |
| AUTH-3 — biometric authentication | **N/A** | No biometric or step-up flow in v1.0. |

**Gap:** no MFA, password reset, or breached-password check; out of scope for v1.0.

## MASVS-NETWORK

| Control | Status | Evidence |
|---|---|---|
| NETWORK-1 — TLS for all traffic | **Partial** | HTTPS for every non-loopback host; `ApiOptions` rejects remote plaintext; Android `network_security_config.xml` permits cleartext only for `localhost`/`127.0.0.1`/`::1`; API bound to loopback. |
| NETWORK-2 — certificate pinning | **Gap** | Not implemented. The app relies on the system trust store; the demo tunnel terminates TLS at pinggy. |

**Gap:** certificate pinning is impractical for a self-hosted relay with a changing tunnel URL; for a fixed production host, add pinning or a network security config trust anchor.

## MASVS-PLATFORM

| Control | Status | Evidence |
|---|---|---|
| PLATFORM-1 — IPC | **Mitigated** | Only `MainActivity` is exported (launcher); no other activities/services/receivers; no sensitive data in intents; no deep links. |
| PLATFORM-2 — WebView | **N/A** | The Android app uses Avalonia native rendering; no WebView. |
| PLATFORM-3 — UI | **Partial** | Clipboard reads are prompt-gated and best-effort; no overlays; no `FLAG_SECURE`, so clip text can appear in screenshots/recent-apps previews. |

**Gap:** add `WindowManagerFlags.Secure` (`FLAG_SECURE`) to the clip/account screens to block screenshots and recents previews.

## MASVS-CODE

| Control | Status | Evidence |
|---|---|---|
| CODE-1 — up-to-date platform | **Mitigated** | minSdk 23, targetSdk 36, .NET 10; no deprecated platform APIs in the app path. |
| CODE-2 — secure defaults | **Mitigated** | Release-signed APK (`CN=Omnia`, v1+v2+v3); `debuggable=false`; `allowBackup=false`; cleartext restricted to loopback; no secrets in the package. |
| CODE-3 — vulnerable dependencies | **Partial** | `dotnet list package --vulnerable` reports no vulnerable NuGet packages; no container image scan/SBOM. |
| CODE-4 — input validation | **Mitigated** | 8 KiB clip cap, 30 KiB broadcast cap, 8–128 character password, 254-character email, bounded page sizes; EF Core parameterized queries. |

**Gap:** add SBOM and container image scanning to CI; the Android package itself has no third-party analytics SDKs.

## MASVS-RESILIENCE

| Control | Status | Evidence |
|---|---|---|
| RESILIENCE-1 — root detection | **Gap** | Not implemented. |
| RESILIENCE-2 — tamper detection | **Partial** | Release signing with v1+v2+v3; no runtime integrity check. |
| RESILIENCE-3 — reverse engineering | **Gap** | .NET trimming only; no obfuscation. The package contains no server secrets. |
| RESILIENCE-4 — anti-debugging | **Gap** | Not implemented. |

**Assessment:** resilience controls are defense-in-depth for high-risk apps (banking, DRM). Omnia stores user-authored text behind an authenticated API; the server remains authoritative, so the residual risk is accepted and documented rather than implemented.

## MASVS-PRIVACY

| Control | Status | Evidence |
|---|---|---|
| PRIVACY-1 — data minimization | **Mitigated** | Stores email, password hash, refresh-token hash, clip text, and a client-generated device identifier (`RefreshToken.DeviceId`, `Clip.DeviceId`) used for echo suppression; no analytics, advertising, or third-party SDKs. |
| PRIVACY-2 — user consent | **Partial** | Account-based use; no tracking consent needed; no in-app privacy notice. |
| PRIVACY-3 — data deletion | **Partial** | Clips can be deleted; logout clears local session/cache; there is no account-deletion endpoint. |
| PRIVACY-4 — privacy policy | **Gap** | No privacy policy in the repo; required before store distribution. |

**Gap:** add account deletion and a privacy policy before publishing beyond the course/self-hosted context.

## Android verification commands

```bash
apksigner verify --print-certs artifacts/omnia-android-1.0.0-release.apk
apksigner verify --verbose artifacts/omnia-android-1.0.0-release.apk
aapt dump xmltree artifacts/omnia-android-1.0.0-release.apk AndroidManifest.xml \
  | grep -E "allowBackup|debuggable|exported|dataExtractionRules|networkSecurityConfig"
```

Observed on 2026-12-11:

- Signer `CN=Omnia`; v1, v2, and v3 schemes verified.
- `allowBackup=0x0`; `dataExtractionRules` and `networkSecurityConfig` present.
- `MainActivity` exported (launcher); no other exported components.
- `debuggable` absent (release default false).

## Conclusion

MASVS-L1 controls are largely met for the Android client, with documented gaps in privacy (account deletion, policy), platform hardening (`FLAG_SECURE`), and crypto key storage (Android Keystore). MASVS-L2/resilience controls are intentionally not implemented for this risk profile. The browser client's plaintext `sessionStorage` and the tunnel's TLS termination are the main cross-client residual risks.

## Remediation priorities

1. Account deletion + privacy policy (PRIVACY-3/4).
2. `FLAG_SECURE` on clip/account screens (PLATFORM-3).
3. Android Keystore for the token key (CRYPTO-2).
4. CSP/HSTS on the web host (NETWORK-1, A05).
5. SBOM + container image scan (CODE-3, A06/A08).
6. Certificate pinning for a fixed production host (NETWORK-2).

## Related

- [OWASP Top 10 (2021) analysis](owasp-top10.md)
- [Security verification](security-review.md)
