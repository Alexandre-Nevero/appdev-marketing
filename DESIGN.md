---
name: Cutlist
description: A warm dark glass editing tool. Frosted translucent panels float over soft ambient light; the recording and the owner's decisions carry the screen, and orange marks the main action and the cuts the owner chose.
colors:
  bg: "#111113"
  bg-raised: "rgb(0 0 0 / 0.24)"
  surface: "rgb(255 255 255 / 0.055)"
  surface-2: "rgb(255 255 255 / 0.085)"
  surface-3: "rgb(255 255 255 / 0.11)"
  hover: "rgb(255 255 255 / 0.13)"
  line: "rgb(255 255 255 / 0.1)"
  line-2: "rgb(255 255 255 / 0.14)"
  line-3: "rgb(255 255 255 / 0.22)"
  text: "#ededef"
  text-2: "#a5a5ae"
  text-3: "#74747d"
  accent: "#ec6127"
  accent-hi: "#f47436"
  proposed: "#f0b13c"
  kept: "#46c37b"
  danger: "#f0565c"
  info: "#74a7ff"
  focus: "#8fb6ff"
typography:
  ui:
    fontFamily: "Instrument Sans, system-ui, sans-serif"
    fontSize: "14px"
    fontWeight: 400
    lineHeight: 1.5
  heading:
    fontFamily: "Instrument Sans, system-ui, sans-serif"
    fontWeight: 600
    letterSpacing: "-0.01em"
  timecode:
    fontFamily: "ui-monospace, Cascadia Mono, Menlo, Consolas, monospace"
    fontVariant: "tabular-nums"
rounded:
  sm: "6px"
  base: "10px"
  lg: "14px"
  card: "16px"
  pill: "999px"
---

# Design System: Cutlist

## Overview

Cutlist is a rough-cut assistant for one talking-head recording. It should feel like a professional editor
(CapCut, Descript, DaVinci Resolve, Linear): dark, calm, dense where the work is, and quiet everywhere else.

Three rules come from the product, not from taste:

1. **Nothing is removed silently (BR-001).** A suggestion is only a proposal until the owner chooses. The UI always
   shows which parts are *original*, *proposed*, *kept* and *cut*, and never draws a proposal as a cut.
2. **The original is never touched.** Every export is a new file; the final-cut page says so next to the button.
3. **Approval is of an exact cut.** Export approves the plan revision and snapshot digest the page showed. If the
   plan changed since, nothing is approved and the page says "This project changed. Review the current version."

## Colors

Neutral greys carry the interface (`--bg` → `--surface-3`, `--line` → `--line-3`, `--text` → `--text-3`). Color is
semantic and rare:

| Token | Use | Never |
|---|---|---|
| `--accent` `#ec6127` (orange) | The primary action on a screen (Export, Download, Add a video), the selected item, and cuts the owner applied | Proposals, decoration, headings |
| `--proposed` `#f0b13c` (amber) | Suggestions still to decide ("To review", "Later"), as outlines and badges | Anything already decided |
| `--kept` `#46c37b` (green) | Kept on purpose, tool ready, saved | Primary actions |
| `--danger` `#f0565c` | Errors, failed jobs, refused files | Cuts (a cut is not an error) |
| `--info` `#74a7ff` | Neutral notices; `--focus` is the focus ring | |

The whole site is **glassmorphism** over ambient light:

- **Light.** The page root (`html` in `cl.css`) carries fixed radial blobs: orange top-left, rose top-right, amber
  bottom-right, violet bottom-left. The editor uses a dimmer set so the video stays the brightest thing on screen.
  The body is clear so the light shows through.
- **Glass.** Panels, cards, the rail, the editor top bar, side panel and timeline use a translucent white fill
  (`--glass-fill`, a 160° gradient), a light 1px edge (`--line`), a top highlight (`--glass-hi`), a soft drop shadow
  (`--glass-shadow`) and `backdrop-filter: var(--glass-blur)`. Neutral tokens (`--surface*`, `--line*`, `--hover`) are
  translucent white, so buttons, segments and hovers are glass too; inputs are recessed dark glass (`--bg-raised`).
- **Readability first.** Menus use near-solid glass (`--glass-solid`) so text behind them never shows through. Video
  frames, thumbnails and timeline labels stay opaque.
- **Stacking.** A blurred surface forms its own layer, so any glass card holding an open menu is lifted
  (`:has(details[open])`), and the rail and editor top bar sit above the page.
- A soft orange shadow stays on primary buttons, and hero moments (processing ring, export success card) keep their
  orange glow.

## Typography

One family: self-hosted **Instrument Sans** (`wwwroot/fonts`), 14px base, 600 for headings. **Gochi Hand** is used
once, for the handwritten note beside the landing video. Timecodes, runtimes and
sizes use the system monospace with tabular numbers (`.num`, `.tc`, `time`) so digits do not jump while playing.
Copy is short and plain: a heading names the state ("Your video is ready", "Making your video"), one line explains it.

## Layout

- **App pages** (`/Projects`, `/Projects/New`, `/Setup`, processing, final cut): a left icon rail from
  `_Layout.cshtml` (brand, Projects / Upload / Setup, a "Local" lock and the account menu) beside the page. Below
  760px the rail becomes a top bar. Primary buttons on these pages are pills.
- **Editor** (`/Projects/{id}/Review`, `/demo`): the rail plus a full-height grid with its own top bar (title with
  project menu, undo/redo, save status, runtime, detection settings, Export), the player on the left, the
  Suggestions/Transcript card on the right (take thumbnails and Keep take N / Keep both), a filmstrip timeline with
  cut overlays, and a "Review progress" footer. Below 980px it stacks: player, timeline, panel; below 760px the rail
  is hidden.
- **Public pages** (`/`, `/Account/SignIn`): the same dark system. The landing page is short: hero, one interactive
  decision, How it works, privacy, final call to action.

## Information architecture

| Route | Screen |
|---|---|
| `/` | Landing |
| `/Account/SignIn` | Owner sign-in |
| `/Projects` | Projects dashboard (status, length, next action per video) |
| `/Projects/New` | Upload: one MP4 or MOV, consent, visible format refusal |
| `/Projects/{id}` | Processing: real stages (checking, transcribing, finding suggestions), no invented percentages |
| `/Projects/{id}/Review` | Editor |
| `/Projects/{id}/Export` | Final cut: durations, time saved, what comes out, size, progress, download |
| `/Setup` | Local tools (FFmpeg, whisper.cpp, speech model) |
| `/demo`, `/demo/export` | The same editor and final cut on the NASA sample, without sign-in; nothing is saved |

`/Projects/{id}/Plan` and `/demo/plan` redirect to the final-cut page.

## Components

Shared components live in `css/cl.css`:

- **Buttons** `.btn`, `.btn-primary` (orange, one per screen), `.btn-ghost`, `.btn-icon`, `.btn-sm`, `.btn-lg`.
- **Badges** `.badge[data-tone=warn|ok|accent|danger]` for state words (To review, Later, Kept, Cut, Using take 2).
- **Panels** `.panel` with `.panel-head` / `.panel-body`; **menus** `details.menu` + `.menu-panel`.
- **Notices** `.notice` (+ `-warn`, `-error`), always with an icon and a sentence that says what to do next.
- **Progress** `.bar` shows real processed duration; `data-indeterminate="true"` when no honest percentage exists.

Editor parts (`css/editor.css`): `.ed-item` suggestion rows; the `.ed-detail` decision card (what, where, why, time
saved, before/after preview, then Keep original / Apply cut / Review later, or Use take 1 / Use take 2 / Keep both);
`.ed-mark` timeline markers (`data-state` = `pending|later|kept|removed`); the waveform canvas, zoomable ruler and
playhead. Final-cut parts (`css/cl-pages.css`): `.fc-numbers` (Original, Your cut, Saved), `.fc-cut-list` (what comes
out, with "Approved" or "Your choice"), `.fc-step` side panels.

## Editor behaviour

The server renders the truth. `editor.js` submits the editor's forms with `fetch` and swaps the marked regions
(`data-swap="top|side|timeline"` and the `data-editor-data` JSON island), so the video keeps playing; if a request
fails it falls back to a normal form post. Undo and redo are server-side plan revisions (history is never rewritten).
In the sample (`data-live="false"`) every choice is a plain link that keeps the decision in the URL, and undo/redo is
a client-side stack of those URLs.

Keyboard: Space play, ← → seek, ↑ ↓ / J previous and next suggestion, 1 / 2 / K / C / L choose, X cut selection,
O original vs. your cut, M mute, F full screen, + − 0 zoom, Ctrl+Z / Ctrl+Shift+Z undo and redo.

## Motion

Short and functional: 120–200ms `--ease` on hover, selection and panel swaps. Nothing animates on scroll. Playback,
the playhead and the render progress bar are the only continuous motion. `prefers-reduced-motion` turns transitions off.

## Screen code

| Screen | View | Styles / script |
|---|---|---|
| Landing | `Views/Landing/Index.cshtml` | `landing.css`, `landing.js` |
| Sign in, waking, error | `Views/Account/SignIn.cshtml`, `Views/Shared/Waking.cshtml`, `Views/Shared/Error.cshtml` | `cl-pages.css` |
| Projects, upload, processing | `Views/Projects/*.cshtml` | `cl-pages.css`, `projects.js`, `upload.js` |
| Setup | `Views/Setup/Index.cshtml` | `cl-pages.css` |
| Editor | `Views/Review/Source.cshtml` | `editor.css`, `editor.js` |
| Final cut and export | `Views/Export/Index.cshtml`, `Views/Export/_ExportForm.cshtml` | `cl-pages.css`, `export.js` |

## Do's and Don'ts

- Do show every suggestion with what it is, where it is, why it was found and how much time it saves.
- Do keep the owner's last decision visible and undoable.
- Do use real job states only: queued, running, cancel requested, cancelled, succeeded, failed.
- Don't color a proposal orange, and don't say Cutlist "removes" anything by itself.
- Don't add a second primary button to a screen.
- Don't load fonts, scripts or media from a CDN; everything is served by the app.
