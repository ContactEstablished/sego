# 005 — Offline map extract in C#

Date: 2026-12-05. Status: accepted (Phase 3 spike).

## Question
How does the app cut a city out of the Protomaps world basemap (a ~140 GB PMTiles file on a
public host) without a tile server: ship the `pmtiles` CLI per OS, or read the archive with HTTP
range requests from C#? And how big is a typical download?

## Decision
**C# range-request extract** (`Journey.Ingest/Maps`: `PmTiles.cs`, `PmTilesExtractor.cs`).

- Plan step: read the header and root directory (first 16 KB), work out the tile ids inside the box
  for each zoom (Hilbert ids, spec v3), fetch only the leaf directories that cover them (neighbours
  merged into one request, cached for re-planning), and sum tile sizes per zoom. The plan gives the
  **exact** download size for every zoom level before anything big is downloaded, so the Setup box
  shows a real size and the app can lower the detail level to fit the budget.
- Write step: download the needed tile bytes (nearby tiles merged into ≤ 8 MB requests, 4 at a
  time, identical tiles once), then write a standalone v3 archive (root/leaf directories rebuilt,
  run-length entries, original metadata kept).
- Why not the CLI: one more binary per OS to sign/notarize and ship next to the sidecar, progress
  and cancel only via its stdout, and a few hundred lines of C# do the same job, testably.

## Source
- Daily builds: `https://build.protomaps.com/<yyyymmdd>.pmtiles`; the list with sizes, version and
  hashes is `https://build-metadata.protomaps.dev/builds.json`. Daily builds are kept for a week,
  Monday builds for a month, then one per version — so the app always picks the newest build from
  the list at download time instead of storing a fixed name.
- The tile schema version (4.x at the time of writing) must suit the `@protomaps/basemaps` style
  the app ships (5.x; Protomaps documents v4 tiles as working with styles ≥ 4.0.0). The app only
  picks builds whose major version it supports (`mapTileSchemaMajor` in `app.config.json`).
- Both URLs live in `app.config.json` (`mapBuildsUrl`, `mapBuildBaseUrl`), so a white-label
  distributor can host a copy.
- No account or key. Data © OpenStreetMap contributors (ODbL): attribution on every map.

## Measurements (build 20261205, from Windows, home broadband)

| Box | z≤13 | z≤14 | z≤15 | Notes |
|---|---|---|---|---|
| Mid-size city, 30 km square | 2.2 MB | 4.0 MB | **8.0 MB** | plan 2.4 s (9 requests, 0.9 MB of directories); download 2.5 s |
| Same city, 60 km square | 3.6 MB | 7.0 MB | 14.3 MB | |
| Whole mission, 300 km square | 42.8 MB | **84.9 MB** | 165.5 MB | over budget at z15 → z14 chosen |
| Dense megacity, 30 km square | 9.0 MB | 21.7 MB | 74.3 MB | worst case for a "city" |
| Overview (home → training → mission, ~1,700 km) | | | z≤8: 4.6 MB | |
| Overview spanning two continents | | | z≤6: 7.7 MB, z≤7: 29.7 MB | |

The written city archive read back with the same reader: 1,024 tiles, 8.0 MB.

## Consequences
- City map: budget 150 MB, max zoom 15, never below 12 (if even z12 doesn't fit, the box is too
  big and the user is told to make it smaller).
- Overview map: budget 30 MB, max zoom 8, from a box around home, training places and the city.
- Tests use archives written by `PmTilesWriter` from synthetic tiles and a local range source; no
  network in tests.
- Only gzip/uncompressed directories are supported (Protomaps uses gzip). Anything else is
  reported in plain language.
