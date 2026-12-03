# 001 — Stack: Tauri shell + .NET sidecar + Vue

Status: accepted (Dec 2026)

## Context
Non-technical families on Mac and Windows must install and run the app with no prerequisites.
Everything runs locally. The owner is a senior .NET developer with Vue experience. The app must
decode iPhone HEIC photos, read EXIF/GPS, parse .eml letters, use SQLite, and later talk to
Google OAuth + the Photos Picker.

## Decision
- Tauri 2 provides the native window, installers (macOS .dmg, Windows NSIS), signing hooks and
  auto-update. Its Rust code stays minimal: sidecar lifecycle, single instance, menus.
- An ASP.NET Core (.NET 10) app, published self-contained per OS, runs as a Tauri sidecar on
  127.0.0.1 with a random port and a per-launch token. It serves the API and the Vue UI.
- Vue 3 + Vite + TypeScript builds both the studio UI and the exported static follower site.

## Consequences
- Three toolchains on dev machines (.NET, Node, Rust); `scripts/bootstrap.*` installs them.
- Download is larger than pure Tauri (the .NET runtime is bundled, roughly 60–100 MB) — acceptable.
- The UI is a plain web app, so the shell can change (Electron or a browser) without touching the
  backend or frontend.
- Code signing (Apple Developer ID + notarization; a Windows signing certificate) is needed before
  wide distribution.
