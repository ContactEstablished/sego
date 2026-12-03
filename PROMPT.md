# Kickoff prompt (paste into the first Claude Code session)

We're starting a new project in this repo: **Journey Studio**, a local-first desktop app (Mac +
Windows) that turns a missionary's weekly letters and photos into a follow-along website with a
map of the areas served, a timeline organized by transfer, starred hallmark moments like
baptisms, and a highlights replay. Families who aren't technical will install and run it, so
"double-click the installer and it works" matters more than anything clever.

The kickoff kit is already in the repo: `CLAUDE.md`, `docs/`, `templates/mission.json`.
Read `CLAUDE.md` first, then `docs/PRODUCT_SPEC.md`, `docs/ARCHITECTURE.md`, `docs/ROADMAP.md`,
`docs/DESIGN.md` (skim the `.dc.html` screens it lists), `docs/RESEARCH.md` and
`docs/decisions/001-stack.md`.

**This session: Phase 0 only** (scaffold and walking skeleton), as defined in `docs/ROADMAP.md`.
Stack: Tauri 2 shell → .NET 10 ASP.NET Core sidecar (EF Core + SQLite) → Vue 3 + Vite + TypeScript.

Before writing any code:
1. Check what's installed here (`dotnet --info`, `node -v`, `npm -v`, `rustc -V`, `cargo -V`, and
   on Windows the MSVC build tools and WebView2; on macOS the Xcode Command Line Tools). Tell me
   what's missing. The bootstrap script you write should be able to install it.
2. Give me a short plan (15 bullets max): the solution/project names, the npm workspace layout,
   how the sidecar gets built and copied for `tauri dev` and `tauri build`, the handshake/token
   design, and the CI workflow. List anything where you'd deviate from the docs, and why.
3. Wait for my OK.

Then build it in small, buildable commits. Requirements for this session:
- Everything from Phase 0's acceptance criteria, including the two spikes (Magick.NET HEIC →
  JPEG thumbnail, MetadataExtractor time + GPS) with results written to `docs/decisions/`.
  Add small fixture files for the spikes (generate or find permissively licensed samples; no
  personal photos).
- `scripts/bootstrap.ps1` + `scripts/bootstrap.sh`: idempotent; use winget on Windows and the
  official installers or Homebrew on macOS (ask before adding Homebrew as a requirement);
  print a clear summary at the end.
- `scripts/dev.*` and `scripts/package.*` as described in `ARCHITECTURE.md §12`.
- `.gitignore` covering .NET, Node, Rust/Tauri build output, `dist/`, and any local test
  library folders. Never commit secrets or OAuth client files.
- GitHub Actions: `ci.yml` (build + test on windows-latest and macos-latest) and a `release.yml`
  skeleton that builds unsigned installers on tags and uploads them as artifacts. Leave signing
  steps stubbed with clear TODOs and the secret names they'll need.
- Use current stable versions of everything; check rather than assume.
- No cloud services, no telemetry, no CDN fonts or scripts at runtime.

My main dev machine is Windows; I'll also test on a Mac. When Phase 0 is done, give me: what was
built, exact commands to run it on each OS, spike results, anything that didn't work, and the
proposed first steps for Phase 1. Update the Commands section of `CLAUDE.md` before you finish.
