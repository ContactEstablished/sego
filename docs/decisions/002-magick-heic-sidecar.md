# 002 — Magick.NET HEIC decoding in a self-contained single-file sidecar

Status: accepted for Windows (verified locally); macOS verified in CI — see "Results" (Dec 2026)

## Question
Can the shipped sidecar (self-contained, published per OS) decode iPhone HEIC with Magick.NET and
write a JPEG thumbnail, on Windows **and** macOS (arm64 + x64)? And what publish shape do we use?

## Publish shape (decision)
Tauri's `bundle.externalBin` copies **one file** per target, so the sidecar is published as a
**self-contained single-file** executable:

```
dotnet publish apps/api/Journey.Api -c Release -r <rid>   # win-x64 | osx-arm64 | osx-x64
  SelfContained=true, PublishSingleFile=true,
  IncludeNativeLibrariesForSelfExtract=true, EnableCompressionInSingleFile=true
```

Native libraries (Magick.Native, e_sqlite3) are bundled and extracted on first run to the .NET
single-file extraction folder. The built Vue app is **embedded** in the executable
(`ManifestEmbeddedFileProvider`), so nothing has to sit next to it. This replaces the plan's
"non-single-file publish" idea, which would need the whole publish folder shipped as Tauri
resources.

## How it's tested
- `apps/api/tests/Journey.Ingest.Tests/MagickSpikeTests.cs` (xUnit, both OSes in CI): HEIC decodes,
  400px JPEG thumbnail, metadata stripped, original unchanged, EXIF orientation honoured.
- `journey-api --self-test <image> <outDir>` runs the same pipeline **inside the published
  single-file binary** and prints a JSON report; CI runs it on each OS after publishing.

## Results

| Target | Unit tests | Single-file `--self-test` | Notes |
|---|---|---|---|
| win-x64 (Windows 11, local) | pass | pass — 400×300 thumb, GPS stripped, 285 ms | exe 66 MB (compressed); ~1.8 s to `READY` |
| osx-arm64 (macos-15, CI, macOS 15.8.2) | pass | pass — 400×300 thumb, GPS stripped, 182 ms | binary 66.6 MB; .dmg artifact 65 MB; CI run 47514055990 |
| osx-x64 | — | not run yet | release.yml builds it on `macos-15-intel`; untested until the first tagged release |

Library versions: Magick.NET-Q8-AnyCPU 15.1.1 (delegates include `heic`), .NET 10.0.

## Findings
- Magick.NET 15.1.1 **reads** HEIC but cannot **write** it (no HEVC encoder, as expected for
  licensing reasons). Fixtures are therefore generated with `scripts/fixtures/make_fixtures.py`
  (pillow-heif, dev-only, optional).
- `MagickImage.Strip()` removes EXIF/GPS; verified by reading the thumbnail back.
- Startup of the single-file binary is ~1.8 s on a warm Windows machine (natives extraction is
  cached after first run). If this becomes a problem, try ReadyToRun or trimming later.

## Consequences
- Sidecar ≈ 66 MB per OS (Windows and macOS arm64); acceptable (see 001).
- If a macOS run fails to load Magick.Native from the single-file extraction folder, fall back to
  shipping the publish folder via `bundle.resources` and spawning it by path.
