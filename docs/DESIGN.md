# Design reference

The screens in `docs/design/screens/` were exported from a design canvas. Each `.dc.html` file is
inline-styled HTML with a small script block of sample data. They **won't render on their own**
(they expect the design tool's runtime, `support.js`). Read them as precise layout and style
references: spacing, sizes, colors and structure. Rebuild them as Vue components with the
tokens below. Don't copy the sample content (Elder Whitaker, Puebla, Javier, etc.).

| File | Screen |
|---|---|
| `MissionHome.dc.html` | Site · This week (home) |
| `MissionMap.dc.html` | Site · Map (city + whole journey toggle) |
| `MissionTimeline.dc.html` | Site · Timeline by transfer, with filters |
| `Letter.dc.html` | Site · Weekly letter |
| `MissionReplay.dc.html` | Site · Highlights replay (dark) |
| `Setup.dc.html` | Studio · First-run setup with live preview |
| `MissionStudio.dc.html` | Studio · Inbox, tagging, export |

## Look

"Expedition log": map-paper background, ink text, one warm accent for the route and progress,
monospace for dates/coordinates, starred hallmarks in gold on an ink badge.

## Tokens

| Token | Value | Use |
|---|---|---|
| `--paper` | `#F4F1EA` | page background (site) |
| `--paper-2` | `#EFEBE2` | studio background |
| `--sand` | `#E6E0D3` | secondary buttons, empty progress |
| `--line` | `#DDD6C8` | borders, dividers |
| `--ink` | `#1B1F1D` | text, primary buttons, dark cards |
| `--ink-2` | `#2E3431` | body text |
| `--muted` | `#5A605C` | meta text (passes 4.5:1 on paper) |
| `--accent` | `#E4572E` | route lines, progress, play buttons (ink text on it) |
| `--accent-strong` | `#C2410C` | filled badges with white text |
| `--link` | `#B23A17` | links on paper |
| `--teal` | `#1F5C5B` | letters, MTC, secondary data |
| `--gold` | `#F2B705` | star icon (only on ink) |
| `--dark` | `#0E1412` | replay background |
| Area fills | `#CFE0D8`, `#F3D9B8`, `#F8C9B4` (+ strokes `#1F5C5B`, `#8C5428`, `#C2410C`) | area polygons, cycle per area |

The accent is a theme setting (Ember `#E4572E`, Teal `#1F7A78`, Navy `#3A5BA8`, Plum `#8E4A7E`,
each with a darker partner for text-on-fill).

## Type

- Display: **Bricolage Grotesque** 700, tight tracking (−0.02 to −0.03em): H1 58–72px, H2 26–32px.
- Body: **Inter** 400/500/600, 15–19px, line-height 1.55–1.7 for letters.
- Data: **JetBrains Mono** 400/500, 11–13px: dates, week numbers, counts, coordinates, labels in caps.

## Components to build

- Pill nav (active = ink fill), primary (ink) / secondary (sand) / accent buttons, 44px+ targets
- Star badge (ink circle + gold star), Visibility chip (lock + "FAMILY ONLY")
- Photo tile (rounded 6px, caption in mono on a dark bottom band)
- Mission progress bar: one block per chapter (MTC + transfers), markers above (stars, halfway flag)
- Stats strip (hairline grid)
- Timeline row: date column · node (diamond = letter, dot = media, ring = milestone, star = hallmark) · card
- Transfer header band
- Hallmark card (dark, gold label)
- Audio note player with waveform
- Map legend, area list rows with color swatches, transfer scrubber with stars
- Setup form sections, accent swatch radio group, live preview card
- Studio inbox grid with selectable tiles, tag panel, export panel
