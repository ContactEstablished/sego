# Journey Studio — guidance for Claude

Journey Studio is a **local-first desktop app** that turns a long journey (first target: a full-time
missionary's 18–24 month mission) into a follow-along website: weekly letters, photos, a map of the
areas served, a timeline organized by transfer, starred "hallmark" moments (baptisms, transfers,
arrivals), and a highlights replay. Family members run it on their own Mac or Windows PC. It must
be easy for **non-technical** people to install and use.

Read these before making changes:

- `docs/PRODUCT_SPEC.md` — what the app does, terminology, privacy rules
- `docs/ARCHITECTURE.md` — stack, process model, data model, pipelines, packaging
- `docs/ROADMAP.md` — phases and acceptance criteria; work one phase at a time
- `docs/DESIGN.md` + `docs/design/screens/*.dc.html` — visual design reference
- `docs/RESEARCH.md` — verified external constraints (Google Photos, Takeout, maps), with links

## Non-negotiables

1. **Everything runs on the user's computer.** No cloud services, no hosted backend, no accounts,
   no telemetry. Network use is limited to: Google OAuth + Photos Picker (when the user connects it),
   downloading the offline map extract once, and checking for app updates.
2. **All journey data lives in one library folder** the user picks (database, originals, derived
   images, offline map, exports). Paths stored in the DB are **relative to the library root** so the
   folder can be copied to another machine. Secrets (OAuth tokens) are **never** stored in the
   library folder.
3. **Originals are never modified.** Derived files (thumbnails, web sizes) go in `derived/`.
4. **Privacy defaults are enforced in code, not just UI:** baptism media default to Family-only;
   exported web images have EXIF/GPS stripped; exported coordinates are coarsened to
   neighborhood/area level; the apartment and members' homes are never pinned.
5. **White-label ready.** No hard-coded person, mission, or "Elder/Sister/transfer/P-day" strings in
   components. Labels come from the journey template (terminology pack); colors/fonts from theme
   tokens; app name and bundle id from one config file.
6. **Sample content in the design files is placeholder** (Elder Whitaker, Puebla, etc.). Never ship it.
7. Non-technical users: every error shown to a user must say what happened and what to do next, in
   plain language. Long operations show progress and can be cancelled.

## Stack (see ARCHITECTURE.md for the why)

- **Backend:** .NET 10 (LTS), ASP.NET Core minimal APIs, EF Core + SQLite, Magick.NET (HEIC and
  thumbnails), MetadataExtractor (EXIF/GPS), MimeKit (.eml letters), Google.Apis.Auth (desktop OAuth).
- **Frontend:** Vue 3 + Vite + TypeScript, Vue Router, Pinia, MapLibre GL JS + PMTiles, terra-draw.
  Fonts self-hosted (no CDN calls at runtime).
- **Desktop shell:** Tauri 2 (Rust) — window, menus, single-instance, installers, auto-update. It
  launches the .NET backend as a **sidecar** bound to 127.0.0.1 on a random port.
- **Tests:** xUnit (backend), Vitest (frontend), Playwright (end-to-end).
- **CI:** GitHub Actions on `windows-latest` and `macos-15` (pinned; `macos-latest` jobs were never picked up).

Use current stable versions of each tool; don't pin to versions remembered from training data —
check what's current when adding a dependency.

## Conventions

- C#: file-scoped namespaces, nullable enabled, `TreatWarningsAsErrors` in Release, records for DTOs,
  minimal APIs grouped by feature (`/api/media`, `/api/letters`, …). Domain logic lives in
  `Journey.Core`, not in endpoint lambdas.
- EF Core: code-first migrations committed to the repo; migrations run automatically at startup on
  the opened library (with a backup of `journey.db` taken first).
- Vue: `<script setup lang="ts">`, composables in `src/shared/composables`, components named by
  feature. Two entry points: `studio` (authoring, talks to the API) and `site` (read-only follower
  site that runs from static exported data). Shared components and tokens in `src/shared`.
- Strings shown to users go through the terminology helper (`t('chapter')` → "Transfer").
- Accessibility: real buttons/links/inputs, 44px minimum touch targets, 4.5:1 text contrast.
- Keep `CLAUDE.md` up to date: when you add a script or change a command, update the Commands
  section below in the same change.

## Commands

All commands run from the repo root. `.sh` and `.ps1` versions behave the same; the shared logic
lives in `scripts/*.mjs`.

- Bootstrap a dev machine (idempotent; `-CheckOnly` / `--check-only` just reports):
  `./scripts/bootstrap.ps1` (Windows, winget) / `scripts/bootstrap.sh` (macOS, official installers)
- Run in dev:
  - `./scripts/dev.ps1` / `scripts/dev.sh` — browser mode: API `--dev` on :5421 + Vite on :5420,
    opens `http://localhost:5420/studio.html` (site: `/index.html`). Dev app-data: `.local/dev-appdata`.
  - `... tauri` — same, inside the Tauri window (hot reload; the shell doesn't spawn the sidecar).
  - `... sidecar` — the real desktop flow: builds the sidecar, `tauri dev` launches it.
- Backend tests: `dotnet test --solution apps/api/Journey.slnx` (add `-c Release` for CI's
  warnings-as-errors build). Uses Microsoft.Testing.Platform (set in `global.json`).
- Frontend: `npm test --workspace apps/web` (Vitest), `npm run typecheck --workspace apps/web`,
  `npm run e2e --workspace apps/web` (Playwright; builds the export bundle, starts the API and Vite itself).
- Build the exported-site bundle (one classic `site.js` + `site.css`, `decisions/006`):
  `npm run build:export --workspace apps/web` → `apps/web/dist-export/` (`npm run build` does both builds).
- Desktop shell tests: `cargo test` in `apps/desktop/src-tauri`.
- Build the sidecar only: `node scripts/build-sidecar.mjs` (web → embedded `wwwroot` →
  single-file publish → `apps/desktop/src-tauri/binaries/journey-api-<triple>`).
- Sidecar self-test (HEIC + metadata + embedded export bundle, from the published binary):
  `<binary> --self-test <image> <outDir>`
- Build an installer locally: `./scripts/package.ps1` / `scripts/package.sh` → `dist/`
  (unsigned; see `docs/decisions/004-signing.md`).
- After editing `app.config.json`: `node scripts/sync-config.mjs` (dev/package do it for you).
- New EF migration: `dotnet ef migrations add <Name> --project apps/api/Journey.Data
  --startup-project apps/api/Journey.Data --output-dir Migrations` (after `dotnet tool restore`).
- Regenerate image fixtures (optional, needs `uv`): `uv run scripts/fixtures/make_fixtures.py`
- Rebuild the offline place list (rare; downloads GeoNames, output committed):
  `node scripts/make-places.mjs` → `apps/api/Journey.Core/Places/places.tsv.gz`
- Refetch the bundled map label fonts (rare; output committed): `node scripts/fetch-map-fonts.mjs`
- Cut maps from a local file instead of the internet (dev/e2e only, needs `--dev`; Playwright uses
  `apps/web/e2e/fixtures/test-city.pmtiles`):
  `dotnet run --project apps/api/Journey.Api -- --dev --map-source <file.pmtiles>`
- Export from the dev API (it has no embedded site files): add `--web-dir apps/web` (reads
  `dist-export/` and `public/`; run `build:export` first).

## Working style for this repo

- Work phase by phase from `docs/ROADMAP.md`. At the start of a phase, restate its acceptance
  criteria and any deviations from the docs before writing code.
- Commit in small, buildable steps with clear messages.
- When a doc and the code disagree, fix one of them in the same change and say which.
- Record spike results and decisions in `docs/decisions/NNN-title.md` (short ADRs).
