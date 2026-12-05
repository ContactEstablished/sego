# Architecture — Journey Studio

## 1. Decision summary

| Layer | Choice | Why |
|---|---|---|
| Desktop shell | **Tauri 2** (Rust, thin) | Native window on Mac/Windows using the OS webview (WebView2 / WKWebView); real installers (`.dmg`, NSIS `.exe`); signing + notarization support; built-in updater; small footprint. The Rust code is a few hundred lines of glue. |
| Backend | **.NET 10 + ASP.NET Core** (self-contained sidecar) | Owner's primary stack; mature libraries for the hard parts (HEIC decoding, EXIF, .eml parsing, Google OAuth, EF Core/SQLite). |
| Database | **SQLite via EF Core** | Single file inside the library folder; zero setup. |
| Frontend | **Vue 3 + Vite + TypeScript** | Owner knows Vue; same code builds the studio UI and the exported static site. |
| Maps | **MapLibre GL JS + PMTiles** | Offline vector map from one file per city; no tile server or API key. |
| Images | **Magick.NET** | Ships native ImageMagick (with libheif) for Windows and macOS: reads iPhone HEIC, writes JPEG/WebP. |

### Alternatives considered

- **Pure Rust (Tauri with a Rust backend):** smallest download, but HEIC needs libheif bundled per
  OS, and the owner is far more productive in .NET. The download-size win doesn't matter for an app
  that stores gigabytes of photos.
- **Pure .NET with Photino or opening the default browser:** one toolchain, but the upstream
  Photino native layer has had little release activity, and a browser-tab app with a hidden server
  confuses non-technical users ("is it running? how do I quit?").
- **Electron + .NET sidecar:** proven, but ships its own Chromium (~150 MB+). Fallback if Tauri's
  system-webview approach causes problems.

Because the UI is a normal web app served by the backend, the shell can be swapped
(Tauri → Electron → plain browser) without touching the backend or frontend.

## 2. Process model

```
┌──────────────────────────── Tauri app (Rust) ────────────────────────────┐
│ - single-instance lock, menus, window state, updater                      │
│ - spawns sidecar:  journey-api --port 0 --parent-pid <pid>                │
│ - reads stdout line:  READY http://127.0.0.1:53817 token=<random>         │
│ - navigates the webview to http://127.0.0.1:53817/?t=<token>              │
│ - on quit: asks the sidecar to shut down (POST /api/system/shutdown),     │
│   then kills it after a timeout                                           │
└──────────────────────────────────────┬───────────────────────────────────┘
                                       │ HTTP on loopback only
┌──────────────────────────── journey-api (.NET) ──────────────────────────┐
│ Kestrel on 127.0.0.1:<random>  ·  serves /api/* and the built Vue app     │
│ Background workers (Channels + BackgroundService): import, thumbnails,    │
│ Takeout reconcile, map download, export                                   │
│ EF Core → <library>/journey.db                                            │
│ Exits if the parent PID disappears                                        │
└──────────────────────────────────────────────────────────────────────────┘
```

Security for a local server:
- Bind to `127.0.0.1` only. Random port per launch.
- Per-launch random token: the first request sets an HttpOnly, SameSite=Strict cookie; every
  `/api/*` call requires it. Reject requests whose `Host` header isn't `127.0.0.1:<port>` or
  `localhost:<port>` (DNS-rebinding defense).
- No CORS.

Dev mode: run the API and Vite dev server directly (no Tauri needed); Vite proxies `/api` to the
API. A `--dev` flag on the API disables the token check for localhost.

## 3. Repository layout

```
/
├─ CLAUDE.md
├─ README.md                 how to install (users) and how to develop (contributors)
├─ app.config.json           white-label: appName, bundleId, defaultAccent, updater URL
├─ apps/
│  ├─ api/                   .NET solution (Journey.slnx)
│  │  ├─ Journey.Api/        host: endpoints, static files, startup, sidecar handshake
│  │  ├─ Journey.Core/       domain model, services, location rules, templates
│  │  ├─ Journey.Data/       EF Core DbContext, migrations
│  │  ├─ Journey.Ingest/     pipelines: inbox, picker, takeout, letters, derived images
│  │  ├─ Journey.Export/     static site builder
│  │  └─ tests/              xUnit projects
│  ├─ web/                   Vue 3 + Vite + TS
│  │  ├─ src/studio/         authoring app (entry: studio.html)
│  │  ├─ src/site/           follower site (entry: index.html), static-data mode + API mode
│  │  ├─ src/shared/         tokens, components, terminology helper, map components
│  │  └─ e2e/                Playwright
│  └─ desktop/               Tauri 2 project (src-tauri/), sidecar binaries copied here at build
├─ templates/                mission.json, study-abroad.json, travel.json (terminology packs)
├─ scripts/                  bootstrap, dev, package (ps1 + sh)
├─ docs/
└─ .github/workflows/        ci.yml (build+test), release.yml (installers)
```

## 4. Backend details

Libraries: EF Core SQLite, Magick.NET (Q8, AnyCPU or per-RID), MetadataExtractor, MimeKit,
Google.Apis.Auth, Serilog (rolling file in app-data `logs/`).

- Minimal APIs grouped by feature. DTOs are records. Validation at the edge.
- Background jobs: one `Channel<Job>` per job kind, processed by `BackgroundService`s. Jobs report
  progress over Server-Sent Events (`/api/jobs/stream`) so the UI can show progress bars. Jobs are
  cancellable and resumable (state persisted in an `ImportJob` table).
- Startup: resolve the last-opened library from app-data settings; if none, the UI shows Setup.
  Before migrating an existing `journey.db`, copy it to `journey.db.bak-<timestamp>`.
- Time: store `TakenAtUtc` plus original offset minutes; Journey has an IANA time zone; display
  in the journey's local time.

### App-data vs library folder

| Location | Contents |
|---|---|
| App-data (per OS: `%APPDATA%/JourneyStudio`, `~/Library/Application Support/JourneyStudio`) | list of known libraries, last opened, window state, logs, Data Protection keys, **OAuth tokens (encrypted)** |
| Library folder (user-chosen) | `journey.db`, `originals/YYYY/MM/`, `derived/thumb/`, `derived/web/`, `inbox/`, `maps/`, `exports/`, `letters/` (raw .eml) |

## 5. Data model (EF Core entities, first cut)

- `Journey` (one row per library): Id, TemplateKey, PersonTitle, PersonName, JourneyName,
  MainCity, MainCityLat/Lon?, HomeCity, HomeLat/Lon?, StartDate, PlannedEndDate, TimeZoneId,
  ThemeJson, SiteTitle. City coordinates come from the offline place list (section 8).
- `Area`: Id, Name, Color, PolygonGeoJson (one GeoJSON Polygon, lon/lat), CentroidLat/Lon (a
  point guaranteed **inside** the polygon — the label point and where area-placed items go)
- `Chapter`: Id, Kind (Call | Training | Transfer | Home | Custom), Number, Name, StartDate,
  EndDate, AreaId?, PlaceName?, PlaceLat/Lon? (for chapters outside the city map, e.g. the
  training place), Notes
- `MapFile`: Id, Kind (City | Overview), RelativePath (`maps/…pmtiles`), box (MinLon, MinLat,
  MaxLon, MaxLat), MinZoom, MaxZoom, SizeBytes, SourceBuild, SchemaVersion, DownloadedAtUtc
- `Person`: Id, DisplayName, Role (Companion | Leader | Member | Family | Other),
  HideNameInPublic
- `ChapterPerson`: ChapterId, PersonId, Role (Companion | Trainer | …)
- `MediaItem`: Id, Sha256, RelativePath, OriginalFileName, Kind (Photo | Video | Audio), MimeType,
  Width, Height, DurationMs, TakenAtUtc, TakenOffsetMinutes, Lat?, Lon?, LocationSource
  (Exif | Takeout | Track | AreaByDate | Manual | None), Source (Inbox | Picker | Takeout |
  Letter | Manual), GoogleMediaId?, Caption, Starred, Visibility (Public | Family | Private),
  ImportedAtUtc, Hidden, AreaId? (set when the location came from an area: AreaByDate or
  "Place in area…")
- `Letter`: Id, WeekNumber, PDayDate, Title, BodyMarkdown, ChapterId?, Visibility,
  SourceRelativePath (.eml), SourceSha256? (unique: the same .eml twice opens the existing letter),
  ImportedAtUtc. Photos inside the body are written `![caption](media:<id>)`.
- `LetterMedia`: LetterId, MediaItemId, SortOrder, Role (Cover | Inline | Gallery)
- `Hallmark`: Id, Type, CustomLabel?, Date, Title, Description, Starred, Visibility, ChapterId?,
  LetterId?
- `HallmarkMedia`: HallmarkId, MediaItemId, SortOrder
- On `Letter` and `Hallmark`, `ChapterId = null` means **automatic**: the chapter covering the date
  (`ChapterLookup`, Transfer preferred), so later changes to chapter dates re-file them. A set
  `ChapterId` is the author's override.
- `ImportJob`: Id, Kind, Status, Progress, StartedAt, FinishedAt, Summary, Error, StateJson
  (file list + per-file outcome, so an interrupted job resumes where it stopped)
- `Setting`: Key, Value (library-scoped settings)

## 6. Ingest pipelines

Common steps for every new file: hash → dedupe → copy into `originals/YYYY/MM/` (never move or
edit the source) → read metadata (MetadataExtractor) → create `MediaItem` → derived images
(Magick.NET: `derived/thumb/{id}.jpg` 400px and `derived/web/{id}.jpg` 2048px JPEG, auto-orient,
sRGB, strip metadata; made by the import job right after each file, and on demand by
`/api/media/{id}/thumb|web` if missing; WebP is decided at export) → resolve location (section 7).
Code: `Journey.Ingest` (`MediaImporter`, `DerivedImages`), jobs in `Journey.Api/Jobs`
(`ImportJobService` runs import jobs one at a time; `InboxWatcher`).

- **Inbox folder:** `FileSystemWatcher` + periodic rescan; wait until the file size is stable before
  importing; move nothing out of `inbox/` until the import succeeds, then move to
  `inbox/.imported/`. Files that fail stay put and aren't retried until they change.
  (A "delete instead of move" setting is deferred.)
- **Drag-and-drop:** in the desktop window, Tauri's drag-drop event gives real paths →
  `POST /api/import/paths` (copied, never moved). In browser dev mode, files are uploaded into
  `inbox/` (`POST /api/import/upload`) and the watcher takes it from there.
- **Google Photos Picker:** desktop OAuth (loopback redirect + PKCE) via Google.Apis.Auth;
  scope `photospicker.mediaitems.readonly`. Flow: create session → open `pickerUri` in the system
  browser → poll the session until items are set → list media items (paged) → download each with
  `baseUrl=d` (photos) or `=dv` (videos) **within 60 minutes** → common pipeline. Record
  `GoogleMediaId`. Downloads contain no GPS; location falls back to section 7.
- **Takeout zip:** stream the archive; for each media file find its JSON sidecar (handle the
  known filename quirks: truncated names, `-edited`, `(1)` suffixes); match to existing items by
  original filename + `photoTakenTime` (± 2 s); fill `Lat/Lon` from `geoData` (ignore 0,0) and
  set `LocationSource = Takeout`; import unmatched files through the common pipeline.
- **Letters:** paste (plain text/Markdown) or `.eml` via MimeKit → body to Markdown, attachments
  to the common pipeline, P-day date → week number → chapter. Save the raw `.eml` under `letters/YYYY/`. Inline `cid:`
  images become `media:<id>` references in place. An `.eml` dropped in `inbox/` becomes a letter.
- **Video (later phase):** thumbnails and web transcodes need FFmpeg; bundle an LGPL build per OS
  or make video thumbnails optional.

## 7. Location resolution

Order: EXIF → Takeout → GPX track (later) → **AreaByDate** → None. **Manual** ("Place in area…" in
the Inbox) is the author's choice and is never overwritten by automatic resolution.

AreaByDate (`Journey.Core`, `LocationResolver`): the capture date in the journey's time zone →
the chapter covering it (`ChapterLookup`, Transfer preferred) → its area → `Lat/Lon` = the area's
inside point, `AreaId` set, `LocationSource = AreaByDate` (approximate). Re-runs after every import
and whenever areas or chapter dates/areas change; it only touches items whose source is
AreaByDate or None.

## 8. Maps (offline)

- **Place list:** an offline gazetteer (GeoNames `cities1000`, CC BY 4.0: name, region, country,
  lat/lon, population, time zone) embedded in `Journey.Core` (`Places/places.tsv.gz`, built by
  `scripts/make-places.mjs`). `/api/places?q=` searches it; nothing is looked up online.
- **City map:** the backend cuts a box out of the newest Protomaps daily build with HTTP range
  requests (`Journey.Ingest/Maps`, see `decisions/005-offline-map-extract.md`) into
  `maps/city-<yyyymmdd>.pmtiles`. The plan step gives the exact size per zoom level; the app keeps
  max zoom 15 unless the box would exceed **150 MB**, then lowers it (never below 12). Typical city:
  ~8 MB. Runs as a cancellable background job with progress; written to a temp file and renamed.
- **Overview map:** the same, max zoom ≤ 8 and ≤ 30 MB, for a box around home, training places and
  the city (whole-journey view).
- Source URLs and the supported tile schema major version are in `app.config.json`. Picking the
  newest build and downloading tiles are the only network calls.
- Style: `@protomaps/basemaps` layers (light flavor for Keepsake, dark for Starlight) with **glyphs
  and sprites bundled** in the web build (`/map-assets/`), so nothing loads from a CDN. Labels in
  CJK use the system's fonts (MapLibre `localIdeographFontFamily`).
- Serve `.pmtiles` from the library with HTTP range support (`/api/maps/{id}`,
  `EnableRangeProcessing`).
- Area polygons drawn with **terra-draw** (MapLibre adapter); stored as GeoJSON.
- Show "© OpenStreetMap contributors" on every map (ODbL requirement).
- **Coordinates on the site are coarsened in `SiteBuilder`** (`GeoPrivacy`): exact locations snap
  to the centre of a ~1 km grid cell in both editions; area-placed items are not pinned at all (they
  count toward their area). Hallmarks are positioned from their photos, else their chapter's area.
  The preview and the export get the same coordinates. There is no "home" pin type.

## 9. Export (static site)

`Journey.Export` (`SiteExporter`) writes `exports/<edition>-<yyyy-mm-dd>/` (see
`decisions/006-export-bundle.md` for why it looks like this):

```
index.html                   written by the exporter: theme on <html>, noindex, two classic scripts
site.js, site.css            the follower site as ONE classic script + ONE stylesheet (fonts inlined),
                             from vite.export.config.ts — module scripts don't run from file://
data/journey.js              window.__JOURNEY__ = {...}: home, timeline, map, template, theme, file lists
data/letters/<key>.js        window.__JOURNEY_LETTER__({...}), loaded with a script tag when opened
media/w/<id>.jpg             web-size images (derived, metadata stripped)
media/t/<id>.jpg             thumbnails
media/a/<id>.<ext>           voice notes, metadata removed (AudioMetadata)
maps/city.jpg, overview.jpg  pictures of the maps, drawn by the studio at export time (all builds)
maps/city.pmtiles, …         the zoomable map files, plus map-assets/fonts (website builds only)
CREDITS.txt                  OSM/ODbL, Protomaps, MapLibre, fonts (OFL)
.journey-export.json         manifest: edition, target, time, counts; marks the folder as ours
```

- Built in `exports/.building-<id>/`, then moved into place; rebuilding the same day replaces a
  folder only if it has our manifest. Cancel or failure leaves nothing behind.
- Only media the pages reference are copied (the exporter walks the site models for `SiteMedia`).
  Videos aren't exported yet (no web-safe copy without a transcode; an original can carry GPS).
- The studio's Export screen draws each offline map off screen (`shared/map/capture.ts`) and sends
  the JPEG with its exact edges (`PUT /api/export/map-picture`, kept in `derived/maps/`). The site
  draws areas, counts, stars and the route over the picture (`StaticMap.vue`) when the zoomable
  map can't run: opened from a folder, no WebGL, or a host that can't serve the file in pieces.
- The export uses the journey's theme (`JourneyInfo.ThemeJson`, saved from Settings).
- Jobs: `ExportService` (one at a time, progress polled from `GET /api/export`), like map downloads.

The edition filter (Family | Public) lives in `Journey.Core` (`EditionFilter`) and is the only code
that reads Visibility for output: the in-app site preview (`/api/site/*`) and the exporter both go
through it. Public shows Public items only; Family shows Public + Family; Private and hidden media
are never shown; names flagged "hide in public" are dropped from the Public edition. Coordinates
are already coarsened by the site builder (section 8).

Hosting is the user's choice (GitHub Pages, Netlify, Cloudflare Pages, a NAS, a USB stick). The
Export screen says that a Family edition on a public host is only private if the host adds access
control (a password).

## 10. Frontend

- Vue 3 + Vite multi-page build: `studio.html` (served by the API in the app) and `index.html`
  (the follower site, used both in-app preview via the API and in exports via static data).
- `src/shared/theme/tokens.css` — the Footsteps token set (Keepsake + Starlight themes, switched with
  `data-theme` on <html>; accent can change at runtime). See `DESIGN.md`.
- Fonts self-hosted via `@fontsource` packages: Young Serif, Literata, Figtree (Keepsake) and
  Instrument Serif, Instrument Sans (Starlight). All OFL.
- Terminology: `useTerms()` composable reads the journey's template (`t('chapter')`).
- Data access: a `SiteDataSource` interface with two implementations, `ApiSource` (in-app
  preview) and `StaticSource` (exports: reads `window.__JOURNEY__`, loads letters with script tags,
  chooses the zoomable map or its picture). The site picks one at startup by whether
  `data/journey.js` was loaded.
- Two builds of the site: the normal multi-page module build (studio + preview, embedded in the
  sidecar) and `vite.export.config.ts` (one IIFE `site.js` + `site.css` with inlined fonts and the
  inlined MapLibre worker, made into a `blob:` URL at runtime), embedded as `wwwroot/export/`.
- Letter bodies are Markdown rendered with `markdown-it` with raw HTML **off**, so text from an
  email can never inject markup or scripts; `media:<id>` image references resolve through the
  data source.
- Maps: `src/shared/map` (`MapCanvas.vue`, `basemap.ts`, `overlays.ts`). MapLibre's worker URL is
  set explicitly (`setWorkerUrl` → the bundled `maplibre-gl-worker.mjs`) because MapLibre otherwise
  looks for it next to its own file, which Vite moves. The style drops POI and shield icons, so no
  sprite sheet is shipped; label glyphs (Noto Sans, OFL) live in `public/map-assets/fonts` (fetched
  once by `scripts/fetch-map-fonts.mjs` and committed; the API serves `.pbf` as
  `application/x-protobuf`). Map colours come from theme tokens (`--map-land`, `--map-road`,
  `--map-water`).

## 11. Desktop shell, packaging, updates

- Tauri 2 app in `apps/desktop`. Sidecar: the .NET API published self-contained per target
  (`win-x64`, `osx-arm64`, `osx-x64`), renamed with the Rust target-triple suffix and declared in
  `bundle.externalBin`. It is a **single-file** publish with native libraries self-extracted and
  the built Vue app embedded, because `externalBin` ships exactly one file (see
  `decisions/002-magick-heic-sidecar.md`). Built by `scripts/build-sidecar.mjs`.
- Windows: NSIS installer, **per-user install (no admin prompt)**; WebView2 is present on
  Windows 10/11, with the bootstrapper as fallback.
- macOS: `.dmg` with the `.app`; build arm64 and x64 (or a universal binary).
- Updater: Tauri updater plugin with signed update manifests on GitHub Releases.
- **Code signing is required for non-technical users.** macOS: Apple Developer ID + notarization.
  Unsigned builds make users approve the app manually in System Settings.
  Windows: a code-signing certificate or cloud signing service, otherwise SmartScreen warns.
  Until signing is set up, document the manual steps for the two pilot families.
- Single-instance: a second launch focuses the existing window.

## 12. Scripts

- `scripts/bootstrap.ps1` / `bootstrap.sh` — developer machine setup: check for and install the
  .NET 10 SDK, Node LTS, Rust (rustup) and platform prerequisites (Xcode Command Line Tools on
  macOS); then `dotnet restore`, `npm ci`, `cargo fetch`. Idempotent; prints what it changed.
- `scripts/dev.*` — run API + Vite (browser dev) or `tauri dev` (full shell).
- `scripts/package.*` — publish the sidecar for the current OS, build the web assets, run
  `tauri build`, put installers in `dist/`.

End users never run scripts: they download an installer, and the in-app **Setup** wizard does the
first-run work (library folder, map download, connecting Google Photos).

## 13. Testing

- xUnit: domain rules (location resolution, week numbering, chapter lookup, export filtering,
  coordinate coarsening, EXIF stripping), pipelines with fixture files (JPEG with GPS, HEIC,
  Takeout sample with JSON sidecars, sample .eml).
- Vitest: components and composables.
- Playwright: setup wizard happy path, import from inbox, build export, open exported site.
- CI matrix: Windows + macOS on every push; installers built on tags.

## 14. Open questions / spikes

1. Magick.NET HEIC decode on Windows **and** macOS (arm64 + x64) in a self-contained publish.
2. ~~PMTiles extract: bundled CLI vs C# implementation~~ → C# range-request extract,
   `decisions/005-offline-map-extract.md` (typical city ~8 MB).
3. Tauri sidecar lifecycle on macOS (app quit, crash, sleep/wake) and the NSIS reinstall behavior
   for sidecar binaries.
4. Google OAuth for a distributed desktop app: verification requirements for the white-label
   release; whether each distributor brings their own OAuth client.
5. Secure token storage cross-platform (DPAPI / Keychain vs ASP.NET Data Protection).
