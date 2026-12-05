# Product spec — Journey Studio

## 1. Summary

A desktop app (Mac + Windows) that a family member installs to collect a missionary's weekly letters
and photos, organize them by transfer and area, star the hallmark moments, and publish a
follow-along website for family and friends. When the mission ends, the same material plays back
as a highlights replay of the whole journey.

First users: two specific missionaries' families. Later: a white-label build others can install for
their own missionary — or for other long journeys (study abroad, travel).

## 2. People and editions

| Who | What they do |
|---|---|
| **Author** (parent/sibling running the app) | Imports photos and letters, tags hallmarks, sets privacy, builds the site |
| **Family followers** | View the **Family edition** of the site |
| **Public followers** (optional) | View the **Public edition**: no Family-only items, coarse locations |

The app itself is single-user (no logins). One install can hold **several journeys** (one library
folder per journey) with a switcher — both target families may live on one machine.

## 3. Journey templates (terminology packs)

A template supplies labels, hallmark types and defaults. Ship three: **Full-time mission**
(default), **Study abroad**, **Travel**. Mission template:

| Concept | Mission label | Generic label |
|---|---|---|
| Person title | Elder / Sister | — |
| Chapter | Transfer (default 6 weeks; dates editable) | Chapter |
| Place | Area | Place |
| Entry | Weekly letter (written on P-day) | Journal entry |
| Pre-chapters | The call, MTC | — |
| Length | 18 or 24 months | Free |

Mission hallmark types: Mission call opened, Entered the MTC, Arrived in mission, Transfer,
New companion, Leadership calling, **Baptism** (starred by default), Holiday call home (Christmas,
Mother's Day, Father's Day), Zone conference, Halfway point, Release/Homecoming, Custom.

## 4. Core concepts

- **Journey** — person (title, name), mission/journey name, main city, home city, start date,
  planned length, time zone (IANA, derived from the main city; all dates display in local time).
- **Chapter** — a dated span: Call, MTC, Transfer N (with area and companion), Home.
- **Area** — named polygon drawn on the city map, with a color. Chapters point to an area.
- **Letter** — the weekly email/letter: P-day date, week number, title, body (Markdown), attached
  media, chapter.
- **Media item** — photo, video or audio, with capture time, location + location source, starred
  flag, visibility, caption.
- **Hallmark** — a typed, dated event with optional media and letter; can be starred.
- **Person** — companions, leaders, members; used for credits and privacy (e.g. names hidden in
  the Public edition).
- **Visibility** — `Public`, `Family`, `Private` on media, letters and hallmarks.
  Private = kept for the author and the end-of-journey replay only.

## 5. Screens

### Studio (the app)
1. **First-run setup** — template, title + name, mission, main city, home, start date, length,
   transfer length; library folder; offline map download; photo sources; site title + accent
   color with live preview; privacy defaults. (Design: `Setup.dc.html`)
2. **Inbox** — new items from all sources, grouped by week; multi-select; "looks like a
   baptism" suggestions; actions: star, make a hallmark (pick its type), visibility, add to letter.
   Shows location coverage (exact GPS / placed by area-on-that-date / needs review).
   Shows library path, size and "Open folder". (Design: `MissionStudio.dc.html`)
3. **Letters** — list by week; editor (paste text or drop `.eml`); attach media; preview.
4. **Hallmarks** — list and edit; star/unstar; link media and letters.
5. **Areas & transfers** — draw/edit area polygons on the offline map; chapter list with dates,
   area and companion.
6. **People & privacy** — people list; per-person "hide name in Public edition".
7. **Export** — build the Family or Public edition, for a website (with the zoomable map) or for a
   folder / USB stick (opens by double-clicking `index.html`; shows a picture of the map), into
   `exports/`; progress and cancel; open the folder or the site; earlier builds. Says that a Family
   edition on a website is only private if the host asks for a password.
8. **Settings** — journeys (switch/add), sources, theme (saved with the journey: the studio, the
   preview and the exported site use it), updates, about/licenses.

### Site (what followers see; also previewable inside the app)
1. **This week** — latest letter, "right now" card (area, companion, transfer, local time, next
   P-day), mission progress bar split into transfers with stars on baptisms, stats, hallmark
   moments row, this week's photos. (`MissionHome.dc.html`)
2. **Map** — city view (areas by transfer, photo clusters, starred hallmarks, legend) and
   whole-journey view (home → MTC → mission → home); transfer scrubber. (`MissionMap.dc.html`)
3. **Timeline** — grouped by transfer; filters Everything / Letters only / Hallmarks only.
   (`MissionTimeline.dc.html`)
4. **Letter** — the weekly letter with inline photos, hallmark block, voice note, spiritual
   thought; prev/next. (`Letter.dc.html`)
5. **Highlights** — full-screen replay; modes Hallmarks only / Every letter / Everything;
   chapter strip; inset map; progress bar with stars. (`MissionReplay.dc.html`)

## 6. Import sources

| Source | How | Notes |
|---|---|---|
| **Inbox folder** | Watched `inbox/` folder + drag-and-drop onto the window | Keeps original EXIF incl. GPS. Simplest path; build first. |
| **Google Photos Picker** | User picks items or an album in Google's picker; app downloads originals | GPS is stripped by Google on download. Base URLs expire after 60 min. |
| **Google Takeout zip** | User picks a downloaded archive | JSON sidecars contain GPS + capture time; used to restore locations on already-imported items and import missing ones. |
| **Weekly letter** | Paste text, or drop `.eml` | Attachments become media; date → week number → chapter. |

Deduplicate by SHA-256 of file bytes; second-level match by original filename + capture time.

## 7. Location rules

Resolution order for a media item's location:
1. EXIF GPS in the original (inbox imports)
2. Takeout `geoData` match
3. GPS track point nearest in time (later phase; GPX import)
4. **Area on that date** — the area of the chapter covering the capture date (the area's inside
   point, flagged as approximate; on the map these count toward the area instead of being pinned)
5. Manual placement — "Place in area…" in the Inbox; the author's choice is never overwritten

Store `LocationSource` on every item. Maps show exact vs approximate differently.

## 8. Privacy defaults (on by default, user can change except the last)

- Baptism media start as **Family-only**.
- Public edition excludes Family/Private items and hides names flagged as private.
- Coordinates on the site — preview and export, Family and Public — are coarsened (exact GPS snaps
  to a ~1 km grid; area-placed items count toward their area and are not pinned).
- Exported images have all EXIF/XMP metadata stripped; exported voice notes have their metadata
  removed. Videos aren't exported until they can be transcoded (an original can carry GPS).
- The apartment and members' homes are never pinned (there is no "home" pin type).

## 9. White-label requirements

- App name, bundle identifier, icons and default accent color from one config.
- Templates are data (JSON), not code.
- Theme tokens (colors, fonts) drive both studio and exported site.
- No person-specific or mission-specific content in the codebase.

## 10. Not in v1

Cloud hosting, user accounts, comments on the site, automatic face recognition, mobile app,
editing originals, multi-user sync.
