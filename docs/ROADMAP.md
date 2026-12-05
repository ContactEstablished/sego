# Roadmap

Work one phase at a time. Each phase ends with green CI on Windows and macOS and an updated
`CLAUDE.md` Commands section.

## Phase 0 — Scaffold and walking skeleton  ← first session

Goal: an installable app that opens a window, creates a library, and shows the navigation of
every screen with placeholder content.

Acceptance criteria:
1. Repo layout as in `ARCHITECTURE.md §3`; `app.config.json` drives the app name and bundle id
   (placeholder `com.example.journeystudio`).
2. `scripts/bootstrap.*`, `scripts/dev.*`, `scripts/package.*` exist and work on Windows and macOS.
3. **API:** `GET /api/system/health`; sidecar handshake (`READY <url> token=<t>` on stdout);
   loopback-only binding, random port, token cookie and Host check; parent-PID watchdog;
   graceful `POST /api/system/shutdown`.
4. **Data:** EF Core model for all entities in `ARCHITECTURE.md §5`; initial migration; DB created
   in a new library folder with the folder layout from §4; backup-before-migrate.
5. **Library:** create/open library endpoints; app-data settings remember the last library.
6. **Web:** Vue multi-page app (studio + site), router with placeholder pages for every screen in
   `PRODUCT_SPEC.md §5`, design tokens and self-hosted fonts in place, terminology helper reading
   `templates/mission.json`. Setup wizard steps 1–2 work (journey details + library folder).
7. **Desktop:** Tauri launches the sidecar, waits for READY, loads the UI, and shuts the sidecar
   down on quit; single-instance.
8. **CI:** build + test on `windows-latest` and `macos-15` (pinned; `macos-latest` jobs were never picked up); unsigned installers uploaded as
   workflow artifacts.
9. **Spikes** (write up in `docs/decisions/`): Magick.NET reads a HEIC and writes a JPEG thumbnail
   on both OSes from the self-contained publish; MetadataExtractor reads capture time + GPS from
   HEIC and JPEG fixtures.

## Phase 1 — Library and inbox import
Inbox folder watcher + drag-and-drop, the common ingest pipeline, derived images, the media grid
in Inbox, multi-select, star, visibility, captions. Journey/chapter/companion editing.

Acceptance criteria:
1. **Common ingest pipeline** (`Journey.Ingest`): SHA-256 → dedupe → copy into `originals/YYYY/MM/`
   (by local capture month; name clashes get ` (2)`; the source is never moved or edited) → metadata →
   `MediaItem` → derived `thumb` 400px + `web` 2048px JPEGs (upright, sRGB, metadata/GPS stripped).
2. **Time:** EXIF time with offset is exact; wall-clock time without an offset is read in the
   journey's IANA zone; no time at all → the file's modified time.
3. **Background jobs:** Channel + BackgroundService runner, progress over SSE (`/api/jobs/stream`),
   cancel, and resume after restart (state in `ImportJob.StateJson`).
4. **Inbox folder:** FileSystemWatcher + periodic rescan; waits for the size to stop changing; moves
   a file to `inbox/.imported/` only after it is in the library; failures stay put with a plain reason.
5. **Drag-and-drop:** desktop window → file/folder paths are copied (never moved); browser mode →
   upload into `inbox/`.
6. **Inbox screen:** grid grouped by week (newest first), live progress, click / Shift / Ctrl-Cmd
   multi-select, bulk star / visibility / hide, caption editing; keyboard accessible, 44px targets.
7. **Editing:** journey details, chapters (add/edit/delete, dates, companions) and people (role,
   hide name in public).
8. **Tests:** unit tests for the pipeline, API tests for import/dedupe/media updates, Playwright:
   drop a photo into the inbox → it appears → star it. CI green on both OSes.

Deferred: baptism → Family-only and "add to letter" (Phase 2; they need hallmarks and letters);
"looks like a baptism" suggestions (Later: they need time/place clusters); AreaByDate location
(Phase 3); video thumbnails (FFmpeg, later); WebP derived images (decide at export); a "delete from
inbox instead of moving" setting.

## Phase 2 — Letters and hallmarks
Paste/.eml letters, week numbering, attach media, hallmarks CRUD with types from the template.
Site pages: Timeline (with filters) and Letter.

Acceptance criteria:
1. **Letter intake:** paste text, or an `.eml` (dropped on the window, chosen with a button, or put
   in `inbox/`). Subject → title, sent date (in the journey's zone) → P-day date, text body (HTML-only
   mail converted to Markdown) → body. Image/audio/video attachments go through the common pipeline
   (`MediaSource.Letter`); inline (`cid:`) images stay in place as `![caption](media:<id>)`. The raw
   `.eml` is copied unchanged to `letters/YYYY/`; the same file twice (by `Letter.SourceSha256`) opens
   the existing letter.
2. **Week and chapter:** week number from the P-day date (same numbering as the Inbox) and the
   chapter covering that date (Transfer preferred); both editable.
3. **Letter editor:** title, date, body, visibility; attach library media, reorder, insert a photo
   at the cursor; preview as followers see it.
4. **Hallmarks:** add/edit/delete; types from the template (+ Custom label); star/unstar; link media
   and a letter. New hallmarks take `starredByDefault` / `defaultVisibility` from the template.
5. **Inbox actions** on a selection: "Make a hallmark…" (type; date from the photos) and "Add to
   letter…" (that week's letter suggested).
6. **Baptism rule in code** (`Journey.Core`): linking media to a hallmark whose type has a
   `defaultVisibility` lowers Public media to it; Private stays Private; the author may raise it later.
7. **Site (in-app preview via the API):** Timeline grouped by chapter, newest first, filters
   Everything / Letters only / Hallmarks only, plus photo days not in a letter or hallmark, plus the
   computed halfway point; Letter page with inline photos, hallmark block, voice note (attached audio),
   "All N photos from this week", prev/next. A "Letters" tab opens the Timeline on Letters only.
   One edition filter in `Journey.Core` (Family / Public; hidden media and Private never shown; names
   hidden in Public) is used by the preview now and the exporter in Phase 4.
8. **Tests:** unit (.eml parsing, week/chapter lookup, baptism rule, edition filter), API, Playwright:
   paste a letter → attach a photo → make it a baptism → photo becomes Family → shown on the Timeline
   and hidden in the Public preview. CI green on both OSes.

Deferred: area name and map link on the Letter page (Phase 3); "Replay from this week" (Phase 6);
a styled "Spiritual thought" block (blockquotes render as quotes for now); static export (Phase 4).

## Phase 3 — Areas and the map
Offline map download, area drawing (terra-draw), AreaByDate location resolution, Map page (city +
whole journey), transfer scrubber, attribution.

## Phase 4 — Export and the home page
Static site builder, Family/Public editions, privacy enforcement (EXIF strip, coordinate
coarsening, Visibility filter), "This week" home page, progress bar, hallmark row. Test the
exported site from a web host and from a folder.

## Phase 5 — Google Photos and Takeout
Desktop OAuth, Picker sessions, 60-minute download window handling, Takeout reconcile with
location restore and filename-quirk handling.

## Phase 6 — Highlights replay
Replay sequencer (hallmarks only / letters / everything), chapter strip, inset map, voice notes.

## Phase 7 — Distribution polish
Code signing + notarization, auto-update, multi-journey switcher, white-label templates
(study abroad, travel), app icons, user-facing install guide.

## Later
Face blur for the Public edition, video transcodes (FFmpeg), GPX tracks, "looks like a baptism"
suggestions from time/place clusters, printing a book of the mission.
