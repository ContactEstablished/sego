# 006 — Exported site: classic scripts, data as scripts, map pictures

Date: 2026-12-05. Status: accepted (Phase 4).

## Question
An exported site must work in two places: uploaded to any static web host, and opened straight from
a folder or USB stick (double-click `index.html`, so the page is `file://`). What does the folder
contain so that both work, with no server and nothing loaded from the internet?

## What a page opened from `file://` can't do (Chromium, checked in the Phase 4 spike)
- **ES module scripts** are fetched with CORS and the page's origin is `null`, so Vite's normal
  build (`<script type="module">`, code-split chunks) doesn't run.
- **`fetch()`** of a neighbouring file fails ("URL scheme 'file' is not supported"), so the data
  can't be JSON files.
- **Range requests** and **workers from files** aren't available, so the zoomable map (MapLibre +
  PMTiles, which reads the map file in pieces in a worker) can't run.
- Fonts in separate files are cross-origin for a `null` origin.
- Classic `<script src>` tags and `<img>` from the same folder **do** work.

## Decision
1. **One classic script and one stylesheet.** `vite.export.config.ts` builds the follower-site entry
   as a single IIFE (`site.js`, no code splitting) and one `site.css` with the fonts inlined
   (~1.3 MB of OFL fonts). The normal module build is still used for the studio and the in-app
   preview. MapLibre's worker is inlined too; at runtime it is turned into a `blob:` URL
   (`basemap.ts`), which is a same-origin worker on a web host.
2. **Data as scripts.** `data/journey.js` sets `window.__JOURNEY__` (home, timeline, map, template,
   theme, which media files exist); each letter is `data/letters/<key>.js`, calling
   `window.__JOURNEY_LETTER__(…)`, loaded with a script tag when opened. Written with
   System.Text.Json's default escaping, so letter text can't close a tag or a string.
   `StaticSource` (`site/data/siteData.ts`) reads them; the same pages and components serve the
   preview (`ApiSource`) and the export.
3. **Maps: zoomable on a host, a picture everywhere.** A "website" build also carries the city and
   overview `.pmtiles` and the label fonts; the site uses them when served over http(s) with WebGL.
   Every build carries a picture of each map: before building, the studio draws the map off screen
   in the journey's theme (`shared/map/capture.ts`, `preserveDrawingBuffer`), records the exact
   edges (`getBounds()`), and uploads a JPEG (`PUT /api/export/map-picture`). The site projects the
   areas, counts, stars and route onto the picture (Web Mercator, `shared/map/project.ts`), so the
   scrubber and toggles still work. It falls back to the picture if the map file can't be read
   (a host without range support).
4. **Only referenced media.** The exporter walks the built site models for every `SiteMedia` and
   copies just those: derived JPEGs (already metadata-free) and voice notes with their metadata
   removed. Videos aren't exported until there is a transcode (ROADMAP Later).

## Consequences
- An export is ~3.5 MB of site files plus media (and the map files for websites: typically 8–26 MB
  for the city, ≤ 30 MB for the overview — some free hosts cap single files at 25 MB; the folder
  build avoids them).
- The site can't lazy-load map code in the export (no code splitting); the script is ~2 MB.
- Map pictures need the studio window (WebGL) at export time; if drawing fails the build still
  succeeds and the Map page shows the list of areas with a note.
- Only Chromium was tested from `file://` (Playwright). Firefox and Safari also block module
  scripts and fetch on `file://`, which this design avoids, but haven't been checked by hand.
