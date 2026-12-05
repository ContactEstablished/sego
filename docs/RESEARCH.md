# Verified external constraints (checked Dec 2026)

Re-check these before building the related phase; external APIs change.

## Google Photos
- Since March 31, 2025 the Library API can no longer read media the app didn't upload; selecting
  from the user's library goes through the **Picker API**.
  https://developers.googleblog.com/en/google-photos-picker-api-launch-and-library-api-updates/
  https://developers.google.com/photos/support/updates
- Picker base URLs stay active **60 minutes**; downloading with `=d` returns the image with all
  metadata **except location**. Videos use `=dv`.
  https://developers.google.com/photos/picker/guides/media-items
- Picker scope: `https://www.googleapis.com/auth/photospicker.mediaitems.readonly`. Service
  accounts aren't supported; desktop apps use "OAuth 2.0 for mobile and desktop apps".
  https://developers.google.com/photos/overview/authorization
- Plan for Google's OAuth app verification before distributing the white-label build broadly.

## Google Takeout
- Photos export includes originals plus a JSON metadata file per item (`photoTakenTime`,
  `geoData.latitude/longitude/altitude`; 0,0 means no location).
- Incremental scheduled exports (June 2026): every 2 months for up to a year; after the first
  full export, only new/edited items. Delivery by link or to Drive/Dropbox/OneDrive/Box.
  https://support.google.com/accounts/answer/3024190
  https://www.ghacks.net/2026/06/02/google-photos-adds-incremental-exports-to-takeout-to-avoid-re-downloading-entire-libraries/

## Offline maps
- `pmtiles extract <planet build url> out.pmtiles --bbox=minLon,minLat,maxLon,maxLat` cuts a city
  extract from a Protomaps daily build. https://docs.protomaps.com/pmtiles/cli
- A city at z15 is roughly 10 MB. OpenStreetMap data (ODbL): keep "© OpenStreetMap contributors"
  visible. https://docs.protomaps.com/guide/getting-started
- MapLibre GL reads PMTiles via the `pmtiles` JS protocol. https://docs.protomaps.com/pmtiles/maplibre
- Daily builds live at `https://build.protomaps.com/<yyyymmdd>.pmtiles`; retention: all builds for a
  week, Monday builds for a month, then the latest per version. The list (key, size, version, b3sum)
  is `https://build-metadata.protomaps.dev/builds.json` (checked 2026-12-05: newest 20261205,
  version 4.15.2, 140 GB). https://docs.protomaps.com/basemaps/downloads
- v4 tiles work with `@protomaps/basemaps` styles ≥ 4.0.0 (5.7.2 current on npm).
  https://docs.protomaps.com/basemaps/downloads
- Measured extract sizes: `decisions/005-offline-map-extract.md` (30 km city at z15 ≈ 8 MB).
- GeoNames `cities1000` (places with population ≥ 1000, ~172k rows, 4.3 MB gzipped), CC BY 4.0 — credit GeoNames.
  https://download.geonames.org/export/dump/readme.txt

## Packaging
- Tauri 2 sidecars: declare in `bundle.externalBin`, one binary per target triple, allow with
  `shell:allow-execute` + `sidecar: true`. https://v2.tauri.app/develop/sidecar/
- Known issue: the NSIS installer may not replace a sidecar on a same-version reinstall — always
  bump the version. https://github.com/tauri-apps/tauri/issues/15134
- Prior art for Tauri + ASP.NET Core sidecar: `TauriKit.Sidecar.Loopback` (NuGet) and
  `c4bo3l/tauri-dotnet-react-boilerplate`.
- macOS: apps must be signed and notarized or users have to override Gatekeeper manually.

## Images
- Magick.NET reads HEIC on macOS (users report HEIC/CR3 thumbnails working); verify Windows +
  both Mac architectures in the Phase 0 spike.
  https://github.com/dlemstra/Magick.NET/discussions/1598

## Missionary context
- Since Feb 2019, missionaries may contact family weekly on their preparation day (P-day) by
  letter, email, text, calls or video chat; special occasions like Christmas and Mother's Day
  are encouraged. https://churchofjesuschrist.org/church/news/latter-day-saint-missionaries-can-now-call-text-home-weekly-first-presidency-announces
- The weekly P-day email is therefore the natural "journal entry" unit.
- Use the Church's full name "The Church of Jesus Christ of Latter-day Saints" where a name is
  needed; don't use Church logos or trademarks in the app or templates.
