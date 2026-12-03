# Design reference

**Source of truth (Dec 2026): the Footsteps theme handoff** in
`_docs/Footsteps missionary journey app/design_handoff_footsteps_themes/` — read its `README.md`
for component specs, and open `Footsteps Directions.dc.html` (Round 2 is the spec). It replaces
the earlier "Expedition log" look (Bricolage Grotesque / Inter / JetBrains Mono, ember accent),
which is no longer used.

The screens in `docs/design/screens/*.dc.html` are still the **layout** reference for screens the
handoff doesn't cover yet (Map desktop, Studio inbox, Setup steps other than 5). Read them for
structure and content, then style them with the Footsteps tokens. They won't render on their own.
Don't copy any sample content (Elder Whitaker, Puebla, Javier, etc.) — it is placeholder.

## Where things live in code

| Handoff file | In the app |
|---|---|
| `tokens.css` | `apps/web/src/shared/theme/tokens.css` (copied verbatim — update both together) |
| `assets/*.svg` | `apps/web/src/shared/assets/` |
| App icons | `apps/desktop/src-tauri/icons/` (generated from `icon-keepsake.svg` with `tauri icon`) |

## Themes

Two themes over one component set, chosen per journey in Studio (and optionally by followers):

- **Keepsake** (default) — warm family album: cream page, photos as white-bordered tilted prints,
  Young Serif / Literata / Figtree.
- **Starlight** — dark and cinematic: night page, borderless rounded photos, Instrument Serif /
  Instrument Sans. Letters still open on light paper (`data-reading="night"` keeps them dark).

Mechanics (see handoff README "How theming works"):

- Components read CSS custom properties only — no hard-coded colours, fonts or radii.
- `data-theme="keepsake" | "starlight"` on `<html>` swaps the token set; `data-flat="1"` removes
  print tilt (also applied under `prefers-reduced-motion`).
- Display sizes are `calc(<px> * var(--scale))`.
- Only the **Home hero** and the **Progress strip** render differently per theme.
- White-label overrides `--accent`, `--accent-text`, `--on-accent`, `--tint`, `--on-tint` only.
  `--star` never changes.

## Type (all OFL, self-hosted via `@fontsource`, no CDN)

| Role | Keepsake | Starlight |
|---|---|---|
| Display (`--f-display`) | Young Serif 400 | Instrument Serif 400 |
| Body (`--f-body`) | Literata 400/600, italic 400 | Instrument Sans 400 |
| UI (`--f-ui`) | Figtree 500/600/700 | Instrument Sans 500/600 |

## Hard constraints

- Phone body text ≥ 17px; no text under 14px anywhere.
- Text contrast ≥ 4.5:1 (3:1 for headline-scale only). Touch targets ≥ 44px.
- Privacy cues are words plus an icon, never colour alone.
- No Church branding or logos.

## Open items (from the handoff)

- Accent alternates in the Studio picker are placeholders and not contrast-tested yet.
- "Let followers switch themes" is a design assumption, not yet in `PRODUCT_SPEC.md`.
- Desktop Map, Timeline, Highlights, the whole-journey map and most Studio screens are not designed.
