# Handoff: Footsteps — Keepsake and Starlight themes

## Overview
Footsteps is a family follow-along site (plus a desktop "Studio" authoring app) for a missionary's weekly letters, photos, areas, transfers and hallmark moments. This bundle defines its visual language as **two themes over one component set**:

- **Keepsake** (default) — warm family album: cream page, photos as white-bordered prints, serif type.
- **Starlight** (alternate) — dark and cinematic: night page, borderless rounded photos; letters still open on light paper.

## About the design files
The files here are **design references built in HTML** — mockups showing the intended look, not production code. The task is to **recreate these designs in the target codebase** using its own framework and patterns (or, if none exists yet, pick the most suitable one). `tokens.css` and the SVGs in `assets/` are the exception: they are meant to be used directly.

## Fidelity
**High-fidelity.** Colours, type, spacing and radii are final. Photos are striped placeholders; all names, dates and letter text are fake sample content. Interactions are static (no working navigation, playback or scrubber).

## Files
- `Footsteps Directions.dc.html` — open in a browser (needs `support.js` beside it). **Round 2** at the top is the spec: `2a` Keepsake, `2b` Starlight, `2c` brand kit, `2d` tokens. Round 1 below is earlier exploration; ignore `1a`.
- `tokens.css` — the full token set for both themes.
- `assets/` — `icon-keepsake.svg`, `icon-starlight.svg` (app icons), `mark.svg` (wordmark glyph), `badge-hallmark.svg`, `icon-lock.svg`.
  - `mark.svg`: the three steps use `currentColor` (set it to the theme accent); the star is `--star` with a 0.8 `--star-ink` hairline on light grounds, no hairline on dark. The wordmark text is "Footsteps" in Young Serif 400, set as live text beside the glyph.
  - `badge-hallmark.svg`: disc `--star`, glyph `--star-ink`. Keepsake values are baked in; Starlight uses `#F5C451` / `#0F1626`. Minimum size 18px.

## How theming works
1. Every component reads CSS custom properties only — no hard-coded colours, fonts or radii.
2. `data-theme="keepsake" | "starlight"` on the root swaps the token set. Keepsake is also the `:root` fallback.
3. `data-reading="night"` (Starlight only) keeps the letter surface dark. Default is light paper.
4. `data-flat="1"` removes print tilt.
5. Display sizes are written as `calc(<px> * var(--scale))` because Instrument Serif runs small (Starlight `--scale: 1.22`).
6. **Only two components differ structurally between themes** (render per theme, not per token):
   - **Home hero** — Keepsake: eyebrow + headline, then a tilted print with caption. Starlight: full-bleed photo with scrim, eyebrow + headline overlaid at the bottom.
   - **Progress strip** — Keepsake: 17 beads (MTC + 16 transfers) with a seal above baptism transfers. Starlight: an 8–10px segmented bar with stars (baptisms) and dots (other hallmarks) rising above it on 1px stems.
7. White-label: override `--accent`, `--accent-text`, `--on-accent`, `--tint`, `--on-tint`. `--star` never changes. App name, icon ground and wordmark text come from config.

## Hard constraints
- Open-source fonts only (all OFL, Google Fonts): Young Serif 400; Literata 400/600 + italic 400; Figtree 500/600/700; Instrument Serif 400; Instrument Sans 400/500/600.
- Phone body text ≥ 17px; no text under 14px anywhere.
- Text contrast ≥ 4.5:1 (3:1 for headline-scale only).
- Touch targets ≥ 44px.
- No Church branding or logos.
- Privacy cues are words plus an icon, never colour alone.

## Shared component specs
Values below are phone (390px wide) unless noted; desktop is 1440px with a 1216px content column and 56px side padding.

- **Screen base**: `background: var(--page); color: var(--ink); font: 400 18px/1.6 var(--f-body)` (desktop 19px).
- **Eyebrow**: `700 14px/1.2 var(--f-ui)`, `letter-spacing .07em`, uppercase, `var(--accent-text)` (15px desktop).
- **H1**: home 35px/1.12 (Keepsake), 46px/1 (Starlight overlay); desktop 58px/1.08 and 88px/.96. Other screens `calc(30px*var(--scale))/1.1`. All `var(--f-display)` 400, `text-wrap: balance`.
- **H2**: `400 calc(27px*var(--scale))/1.12 var(--f-display)`; desktop 38px base.
- **Secondary text**: `500 15–16px var(--f-ui)`, `var(--ink-2)`.
- **Primary button**: min-height 54px, `border-radius: var(--r-btn)`, `background: var(--accent)`, `color: var(--on-accent)`, `font: var(--w-strong) 18px var(--f-ui)`. Secondary: 1.5px border `var(--ink)`, transparent.
- **Card**: `background: var(--card)`, `1px solid var(--line)`, `border-radius: var(--r-card)`, padding 20px (26–28px desktop).
- **Photo print**: wrapper `padding: var(--print-pad); background: var(--print-bg); box-shadow: var(--print-shadow); transform: rotate(calc(var(--tilt) * Ndeg))` with N between −1.5 and 1.5 (hero accent print 2.2); image `border-radius: var(--r-photo)`; caption 16px, `font-style: var(--caption-style)`, `color: var(--caption-ink)`.
- **Family-only pill** (headers): min-height 32px (36 desktop), padding 0 12px, radius 999px, `var(--tint)` / `var(--on-tint)`, `600 14px var(--f-ui)`, lock icon 14px + "Family only". **On photos**: short "Family" pill, `var(--card)` / `var(--ink)`, padding 4px 8px.
- **Hallmark seal**: circle `var(--star)` with five-point star `var(--star-ink)` at 70% scale. Sizes 18–56px.
- **Segmented control**: container `var(--card)`, 1px `var(--line)`, radius `var(--r-btn)`, 4px padding and gap; segments min-height 44px, `600 15–16px var(--f-ui)`; selected = `var(--accent)` / `var(--on-accent)`.
- **Phone tab bar**: 4 equal tabs (This week, Map, Timeline, Highlights), fixed to the bottom; bar `var(--card)` with top border; tab min-height 50px, radius 10px, `600 15px var(--f-ui)`; active = `var(--tint)` / `var(--on-tint)`; inactive `var(--ink-2)`.
- **Desktop header**: 3-column grid (name left, nav centre, Family-only pill right), padding 18px 56px, bottom border; nav links min-height 44px, padding 0 18px, same active treatment.
- **List row**: min-height 60–76px, top border `var(--line)`, title `600 18px`, meta `500 15px var(--ink-2)`.

## Screens

### 1. This week (phone + desktop)
Order: header (name, mission, Family-only pill) → hero (theme-specific, see above) → letter teaser card ("Hola familia!" greeting in display type, two-line excerpt, primary button "Keep reading the letter") → "Where he is now" card (area name in display type, "an area of Puebla, Mexico", then rows: Companion, Transfer, Next P-day, His local time; Keepsake adds a dashed round postmark, Starlight a large week number) → progress ("Ten months in, fourteen to go", strip, start/end dates, one prose sentence of stats) → Hallmark moments (horizontal scroll of 204px print cards on phone, 6-column grid on desktop; seal top-left, "Family" pill top-right; "Play all" link) → This week's photos (2-column grid phone, 6-column desktop) → privacy footer → tab bar.
Desktop: Keepsake hero is two columns (overlapping prints left, text + teaser right, 72px gap); Starlight hero is a 620px full-bleed photo with horizontal scrim and two buttons. Below: 1fr / 1.5fr grid for the "now" card and progress.

### 2. Letter (phone + desktop)
Top bar: back link and a "Text size" button. Article on the reading surface (`--read-*` tokens): eyebrow, headline, "Written in … · with …", paragraphs at 19px/1.65 (21px/1.7 desktop), inline photo print with caption, **hallmark block** (bordered, 40–52px seal, label, title, date, Family-only pill), **voice note** (52–56px round play button in `--read-accent`, label with duration, waveform bars), **thought for the week** (ruled top and bottom, display type), sign-off in display type. Then Earlier / Next letter cards (next is dashed and inert until it arrives).
Desktop: article (padding 56px 72px) plus a 340px side column with the letter's photos in a 2-column grid and the Earlier / Next cards.

### 3. Map (phone)
Title, segmented control (Puebla | Whole journey), 400px map. Areas are polygons: past areas `--map-area` with `--ink-2` 1.5px outline; current area `--map-now` with 3.5px `--accent` outline; dotted accent route joins them in order. Numbered name pills label each area (current pill is accent-filled with "· now"). Photo clusters are 34px circles with a count; hallmarks are 30px seals. Bottom-right: "Approximate areas · © OpenStreetMap". Below: transfer scrubber card (48px prev/next round buttons, transfer title, dates and companion, bead row), then the Areas list and a two-item key.

### 4. Timeline (phone)
Title, segmented filter (Everything | Letters | Hallmarks). Grouped by transfer, newest first: group title in display type, dates + companion beneath, then rows — hallmarks show a 38px seal, letters a 56px photo thumb. Older transfers, MTC and The call are collapsed rows with a chevron.

### 5. Highlights replay (phone)
"Close replay" button, mode control (Hallmarks only | Every letter | Everything), large photo (380px) as a print with a 96px inset map bottom-right, eyebrow with seal ("Hallmark 6 of 8 · Baptism"), headline, date · area · transfer, horizontally scrolling chapter chips (44px, selected = accent-filled), progress bar with seals above baptisms and a 4px playhead, then controls: 56px previous, 76px accent play/pause, 56px next.

### 6. Studio — first-run setup, step 5 "Name and look" (desktop app)
Three columns: 320px step rail (wordmark, six steps; done and current steps have accent-filled numbers, current row has `--tint` background), form, 440px live-preview panel on `--card`. Form: site title input (52px high), **theme picker** (two radio cards with four swatches, theme name in that theme's display face, one-line description; selected card has a 2.5px accent border), checkbox "Let followers switch between the two themes on the site", accent colour radio pills, Back / "Continue to privacy" footer. The Studio UI itself uses the selected theme's tokens.

## Interactions and behaviour
- Theme: default Keepsake. Persist the follower's choice (when switching is allowed) and apply before first paint to avoid a flash.
- Text size button: steps the reading surface font size up (suggest 19 → 22 → 25px) and persists.
- Tab bar / nav: standard routing; Letter sits under This week.
- Map: scrubber steps through transfers and highlights that transfer's area; segmented control swaps city and whole-journey views.
- Replay: play/pause, previous/next, chapter chips jump to that chapter; mode control changes what is included.
- Honour `prefers-reduced-motion`; nothing in the design depends on animation.

## State
`theme` (keepsake | starlight), `reading` (paper | night, Starlight only), `textSize`, `allowThemeSwitch` and `accent` (set in Studio, exported with the site), map `view` + `selectedTransfer`, timeline `filter`, replay `mode` / `index` / `playing`.

## Open items to confirm
- Accent alternates in the Studio picker (Pine, Harbor, Plum; Mint, Sky, Lilac) are placeholder choices and have not been contrast-tested like the core palettes.
- "Let followers switch themes" is a design assumption, not in the product spec.
- Desktop Map, Timeline and Highlights, the whole-journey map view, and the other Studio screens are not designed yet.
