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

Acceptance criteria:
1. **Offline map download** (Setup step 3, and later from Areas & transfers): find the main city in
   the offline place list → an adjustable box around it with a live size estimate (stretching it to
   cover the whole mission lowers the detail level to keep the download under ~150 MB) → download
   to `maps/<slug>.pmtiles` with progress, cancel and retry, plain-language errors. A second small
   low-zoom extract covers home, the training place and the mission for the whole-journey view.
   Skippable; can be done later. The source (Protomaps daily builds, latest found via its build
   list) is set in `app.config.json`. Map fonts and sprites ship with the app: nothing else loads
   from the network.
2. **Extract method** decided by a spike (bundled `pmtiles` CLI vs C# range-request extract) with
   measured sizes for a typical mission city → `decisions/005-offline-map-extract.md`.
3. **Places:** an offline place list (GeoNames, CC BY 4.0, credited in About) gives coordinates to
   the home town, the main city and chapters with no area (e.g. the training place).
4. **Areas:** on the Areas & transfers screen, draw/edit/delete area polygons on the offline map
   (terra-draw), with a name and a color from a contrast-safe palette; assign an area to each
   chapter.
5. **AreaByDate in `Journey.Core`:** an item with no EXIF/Takeout/Manual location gets the area of
   the chapter covering its capture date → a stable point inside the polygon, `LocationSource =
   AreaByDate`. Re-runs after imports and when areas or chapter dates change; never overwrites
   EXIF/Takeout/Manual. The Inbox shows coverage (exact / placed by area / needs review); a
   "Place in area…" action sets a Manual location.
6. **Site Map page (preview):** city view with areas colored by chapter, an area list (newest first,
   companion, dates, photo count), clusters of exact photos, counts on areas for approximate ones,
   starred hallmarks, Photos / Letters / Hallmarks toggles, legend; whole-journey view (home →
   training → mission → home); chapter scrubber; "© OpenStreetMap contributors" on every map.
   Works with the network off; follows the Family/Public edition.
7. **Privacy in `Journey.Core`:** site coordinates are coarsened (~1 km grid in **both** editions;
   area-placed items snap to their area), in the site builder so the preview equals the export.
   There is no "home" pin type.
8. **Letter page:** area name and a "See on the map" link. A hallmark's map position comes from its
   photos, else its chapter's area.
9. **Tests:** unit (point-in-polygon, AreaByDate, coarsening, extract against a fixture archive),
   API, Playwright (draw an area → assign to a chapter → a photo without GPS lands there → shown on
   the Map preview). No network in tests. CI green on both OSes.

Deferred: static map image for sites opened from a folder (Phase 4); exact pin-drop placement;
several separate map extracts; labels in right-to-left and other complex scripts (CJK labels use
the system's fonts); the Highlights inset map (Phase 6); GPX tracks (Later).

## Phase 4 — Export and the home page
Static site builder, Family/Public editions, privacy enforcement (EXIF strip, coordinate
coarsening reused from Phase 3, Visibility filter), "This week" home page, progress bar, hallmark row. Test the
exported site from a web host and from a folder.

Acceptance criteria:
1. **"This week" home page** (both themes, per the design handoff): hero from the latest letter
   (eyebrow "Week N · Month M of T", title, cover photo — Keepsake as a tilted print beside the
   words, Starlight full-bleed with a scrim), a teaser card (greeting, two lines, "Keep reading"), a
   "Right now" card (area, companion, chapter and dates, next P-day, local time in the journey's time
   zone; Keepsake postmark / Starlight big week number), progress ("N months in, M to go", the strip —
   Keepsake beads with seals, Starlight segmented bar with stars and dots — with the chapters still
   to come at the template's length, start/today/halfway/end, one sentence of stats), hallmark
   moments (latest 12, "Play all"), this week's photos (the 7 days up to the latest P-day). Empty
   states before the start and before the first letter. Built by `SiteBuilder.Home()` in Core,
   through the same edition filter.
2. **Export screen:** choose Family or Public and where it will live ("On a website" | "In a folder
   or on a USB stick"); build into `exports/<edition>-<yyyy-mm-dd>/` with progress and cancel
   (rebuilding the same day replaces our own folder, never someone else's); size and contents,
   "Open the folder", "Open the site", earlier builds. Says plainly that the Family edition is only
   private on a website if the host asks for a password.
3. **Export contents** (`Journey.Export`): `index.html` + one classic script and one stylesheet (no
   ES modules, fonts inlined) so the site opens from `file://`; `data/journey.js` and
   `data/letters/<key>.js` (classic scripts, not JSON); `media/t|w/<id>.jpg`; voice notes
   `media/a/<id>.<ext>`; `CREDITS.txt`; `.journey-export.json`. Only media the pages reference are
   copied. No originals, no library paths, nothing outside the edition.
4. **Privacy, enforced in code and tested:** everything comes from `SiteBuilder`/`EditionFilter`
   (coordinates already coarsened); exported JPEGs carry no EXIF/XMP/GPS; voice notes lose their
   metadata (MP4 `udta`/`meta`/`uuid` boxes zeroed in place, MP3 ID3 tags dropped, WAV reduced to
   `fmt `/`data`); text in the data files is escaped so a letter can't inject markup.
5. **Maps in exports:** website builds carry the city/overview `.pmtiles` and label fonts, and the
   site shows the zoomable map (range requests). Every build carries a picture of each map, drawn
   off screen by the studio in the journey's theme, with exact edges; the site draws areas, photo
   counts, starred hallmarks and the route on top, so the scrubber and toggles still work. The
   picture is used from a folder, without WebGL, or when the host can't serve the map file in
   pieces. Attribution on both.
6. **Theme and words:** the journey's theme is saved with the journey (Settings), so the studio,
   the preview and the export match; the template's terms ship inside the export.
7. **Tests:** unit (home builder, planned chapters, months, exporter file set per edition, EXIF and
   voice-note metadata, map picture projection, strip layout), API (theme, export start/status/open,
   map picture validation), Playwright (build from the Export screen → open from a folder: home,
   letter with photo, map picture, timeline, no outside requests → build for a website → open from
   a local range-capable web server: the zoomable map reads the file). CI green on both OSes.

Deferred: videos in exports (no web-safe copy without a transcode, and an original can carry GPS —
counted on pages, not shown; with "video transcodes" in Later); uploading/hosting for the user;
RSS; letting followers switch themes; the accent colour picker; incremental exports; a search
engine opt-in (exports are `noindex`).

## Phase 5 — Google Photos and Takeout
Desktop OAuth, Picker sessions, 60-minute download window handling, Takeout reconcile with
location restore and filename-quirk handling.

## Phase 6 — Highlights replay
Replay sequencer (hallmarks only / letters / everything), chapter strip, inset map, voice notes.

## Phase 7 — Distribution polish
Code signing + notarization, auto-update, multi-journey switcher, white-label templates
(study abroad, travel), app icons, user-facing install guide.

## Later
Face blur for the Public edition, video transcodes (FFmpeg; then videos in exports), GPX tracks, "looks like a baptism"
suggestions from time/place clusters, printing a book of the mission.
