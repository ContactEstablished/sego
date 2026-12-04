# 004 — Unsigned builds until Phase 7, and what signing will need

Status: accepted (Dec 2026)

## Decision
Phase 0–6 installers are **unsigned**. CI (`ci.yml`) and tagged releases (`release.yml`) build
them and upload them as workflow artifacts. Signing, notarization and the auto-updater are
stubbed in `release.yml` with the secret names below and are done in Phase 7.

## What pilot testers have to do with an unsigned build

**Windows** (`Footsteps_<version>_x64-setup.exe`): SmartScreen shows "Windows protected your PC".
Click **More info**, then **Run anyway**. The installer is per-user, so there's no admin prompt.

**macOS** (`Footsteps_<version>_aarch64.dmg` for Apple silicon, `_x64.dmg` for Intel): open the dmg
and drag the app to Applications. The first time you open it, macOS says it can't verify the
developer. Open **System Settings → Privacy & Security**, scroll down, and click **Open Anyway**
next to the message about the app. Then confirm.

## Secrets needed for Phase 7

| Secret | Purpose |
|---|---|
| `APPLE_CERTIFICATE`, `APPLE_CERTIFICATE_PASSWORD` | Developer ID Application certificate (.p12, base64) |
| `APPLE_SIGNING_IDENTITY` | e.g. `Developer ID Application: Name (TEAMID)` |
| `APPLE_ID`, `APPLE_PASSWORD`, `APPLE_TEAM_ID` | notarization (app-specific password) |
| `WINDOWS_CERTIFICATE`, `WINDOWS_CERTIFICATE_PASSWORD` | code-signing .pfx (base64), **or** |
| `AZURE_TENANT_ID`, `AZURE_CLIENT_ID`, `AZURE_CLIENT_SECRET` | Azure Trusted Signing instead of a .pfx |
| `TAURI_SIGNING_PRIVATE_KEY`, `TAURI_SIGNING_PRIVATE_KEY_PASSWORD` | signed updater manifests |

Notes: Tauri signs `externalBin` sidecars along with the app on macOS; the .NET single-file
sidecar must be signed with the hardened runtime and needs the
`com.apple.security.cs.allow-jit` and `com.apple.security.cs.disable-library-validation`
entitlements (to be verified in Phase 7 — it extracts and loads native libraries).
