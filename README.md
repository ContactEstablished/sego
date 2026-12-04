# Journey Studio

A local-first desktop app (Windows + macOS) that turns a long journey — first target: a full-time
missionary's 18–24 month mission — into a follow-along website: weekly letters, photos, a map of
the areas served, a timeline by transfer, starred hallmark moments and a highlights replay.

Everything runs on your own computer. There is no account and no cloud service.

## For families (users)

Installers are not published yet. Once they are, you'll download one file, double-click it, and the
app's Setup wizard walks you through the rest.

## For developers

```powershell
./scripts/bootstrap.ps1     # Windows: .NET 10, Node LTS, Rust, MSVC build tools, WebView2 (winget)
./scripts/dev.ps1           # API + Vite in the browser; add 'tauri' or 'sidecar' for the desktop window
./scripts/package.ps1       # unsigned installer in dist/
```

```bash
scripts/bootstrap.sh        # macOS: Xcode CLT, .NET 10, Node LTS, Rust (official installers, no Homebrew)
scripts/dev.sh
scripts/package.sh
```

More commands are in `CLAUDE.md` (Commands section). The product spec, architecture, roadmap and
design references are in `docs/`; decisions and spike results are in `docs/decisions/`.
