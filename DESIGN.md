---
name: Cutlist
description: A calm, exact workspace for turning one raw recording into an approved rough cut.
colors:
  ground: "#f2f2f2"
  panel: "#ffffff"
  sunken: "#fafafa"
  ink: "#1d1d1f"
  ink-2: "#4a4a4f"
  muted: "#67676c"
  faint: "#aeaeb2"
  accent: "#0071e3"
  accent-hover: "#0068d1"
  accent-soft: "#e2f0ff"
  accent-edge: "#9cc7f5"
  accent-ink: "#0060df"
  pending: "#a64a00"
  pending-soft: "#fff3e0"
  line: "rgba(0, 0, 0, 0.07)"
  line-strong: "rgba(0, 0, 0, 0.12)"
  player: "#1c1c1e"
  player-2: "#2c2c2e"
  on-player: "#f5f5f7"
  on-player-2: "#a1a1a6"
  ready: "#1e7a4f"
  error: "#9a3b2e"
typography:
  decision-number:
    fontFamily: "Archivo, Geist, system-ui, sans-serif"
    fontSize: "23px"
    fontWeight: 820
    lineHeight: 1
    letterSpacing: "-0.035em"
    fontVariation: "'wdth' 125"
    fontFeature: "tnum"
  headline:
    fontFamily: "Geist, system-ui, Segoe UI, sans-serif"
    fontSize: "22px"
    fontWeight: 600
    lineHeight: 1.2
    letterSpacing: "-0.015em"
  panel-heading:
    fontFamily: "Archivo, Geist, system-ui, sans-serif"
    fontSize: "17px"
    fontWeight: 800
    lineHeight: 1
    letterSpacing: "-0.02em"
  title:
    fontFamily: "Geist, system-ui, Segoe UI, sans-serif"
    fontSize: "15px"
    fontWeight: 600
    lineHeight: 1.2
  decision-name:
    fontFamily: "Archivo, Geist, system-ui, sans-serif"
    fontSize: "14px"
    fontWeight: 750
    lineHeight: 1.25
  body:
    fontFamily: "Geist, system-ui, Segoe UI, sans-serif"
    fontSize: "13px"
    fontWeight: 400
    lineHeight: 1.45
  label:
    fontFamily: "Geist, system-ui, Segoe UI, sans-serif"
    fontSize: "12px"
    fontWeight: 600
  data:
    fontFamily: "Geist Mono, ui-monospace, Consolas, monospace"
    fontSize: "12px"
    fontWeight: 400
    letterSpacing: "-0.01em"
    fontFeature: "tnum"
  runtime:
    fontFamily: "Geist Mono, ui-monospace, Consolas, monospace"
    fontSize: "28px"
    fontWeight: 600
    lineHeight: 1.1
    letterSpacing: "-0.02em"
rounded:
  sm: "4px"
  md: "6px"
  lg: "8px"
  xl: "12px"
spacing:
  xs: "4px"
  sm: "8px"
  gutter: "12px"
  lg: "16px"
  xl: "20px"
  xxl: "24px"
components:
  button:
    backgroundColor: "{colors.panel}"
    textColor: "{colors.ink}"
    typography: "{typography.body}"
    rounded: "{rounded.lg}"
    height: "32px"
    padding: "0 12px"
  button-hover:
    backgroundColor: "{colors.sunken}"
  button-pressed:
    backgroundColor: "{colors.ink}"
    textColor: "{colors.panel}"
  button-approve:
    backgroundColor: "{colors.accent}"
    textColor: "{colors.panel}"
    rounded: "{rounded.lg}"
    height: "40px"
    padding: "0 16px"
  button-approve-hover:
    backgroundColor: "{colors.accent-hover}"
  panel:
    backgroundColor: "{colors.panel}"
    rounded: "{rounded.xl}"
  chip:
    textColor: "{colors.ink-2}"
    rounded: "{rounded.md}"
    height: "22px"
    padding: "0 8px"
  decision-row:
    textColor: "{colors.ink}"
    padding: "12px 16px"
  decision-row-current:
    backgroundColor: "{colors.ground}"
  pending-pill:
    backgroundColor: "{colors.pending-soft}"
    textColor: "{colors.pending}"
    typography: "{typography.label}"
    padding: "0 4px"
  input-text:
    backgroundColor: "{colors.panel}"
    textColor: "{colors.ink}"
    rounded: "{rounded.lg}"
    height: "34px"
    padding: "0 12px"
  source-player:
    backgroundColor: "{colors.player}"
    textColor: "{colors.on-player}"
    rounded: "{rounded.xl}"
  mobile-tab:
    textColor: "{colors.ink-2}"
    rounded: "{rounded.md}"
    height: "48px"
  mobile-tab-current:
    backgroundColor: "{colors.accent-soft}"
    textColor: "{colors.accent-ink}"
---

# Design System: Cutlist

This file describes the D4 Workspace system the user chose on 2026-11-24 for the whole app. The production Projects/import screen (`Views/Projects/Index.cshtml`, `wwwroot/css/site.css`) uses it. Review and Approve exist only in the Development-only sandbox (`wwwroot/sandbox/d4.css`, `Views/Sandbox/d4/`) until the backend can feed them.

## Overview

**Creative North Star: "Calm Authorship"**

Cutlist is a working tool for a solo creator who stays the author of every cut. Every review screen is one workspace, modeled on the user's own reference: a numbered list of decisions, a single source player, an evidence panel that shows both takes side by side, and a timeline of the plan. Light grey ground, white panels, near-black ink, and a monospace for every time a creator checks.

Decisions are numbered in heavy Archivo numerals so the creator reads their order at a glance, and orange marks only the decisions still waiting for the creator. Blue marks where the creator is or the approve action: the selection, the playhead, the source position, focus, and the approve button.

The workspace behaves like an installed app rather than a web page. It fits the window, the page itself never scrolls, and on a phone a bottom tab bar switches between panes. The user rejected concept-poster layouts (D1 to D3 as built) as generic, along with the earlier rejected defaults: thumbnail-card grids, dashed upload dropzones, purple accents, film-strip decoration, highlighter marks, gradients and glow.

**Key Characteristics:**
- One workspace per task: decisions, player, evidence, timeline.
- Numbered decision rows; orange only for what still needs the creator.
- Fits the viewport on every device; panels scroll, the page does not.
- Geist for words, Geist Mono for every time and file fact, Archivo for decision numbers.
- Flat panels on a grey ground; depth comes from tone and hairlines.

## Colors

A cool neutral ladder, one blue for position and approval, one orange for pending work, and a dark player surface.

### Primary
- **Position Blue** (#0071e3): the approve action, the timeline playhead, the source-ruler readout line, focus rings, checkbox accent. White text on it measures 4.70:1.
- **Position Blue Hover** (#0068d1): approve-button hover.
- **Blue Wash** (#e2f0ff) with **Blue Edge** (#9cc7f5) and **Blue Ink** (#0060df): kept and "stays" states, timeline sections, the current mobile tab, the current source-ruler marker, text selection. Blue ink on the wash measures 4.85:1.

### Secondary
- **Pending Orange** (#a64a00) on **Pending Wash** (#fff3e0): decisions still to make, the "to decide" count, pending timeline blocks (dashed). 5.32:1 on the wash.

### Neutral
- **Ground** (#f2f2f2): the app background behind panels.
- **Panel** (#ffffff): panels, inputs, secondary buttons.
- **Sunken** (#fafafa): take tiles and button hover.
- **Ink** (#1d1d1f): text, pressed toggle buttons, planned-view join markers.
- **Ink 2** (#4a4a4f): secondary text and chip text.
- **Muted** (#67676c): timecodes beside titles, hints, tick labels. 5.02:1 on ground, 5.62:1 on white.
- **Faint** (#aeaeb2): minor ruler ticks and removed-range hatching. Graphic use only, never text.
- **Line** (rgba(0,0,0,0.07)) and **Line Strong** (rgba(0,0,0,0.12)): panel borders, row dividers, take-tile rules.

### Player
- **Player** (#1c1c1e) and **Player 2** (#2c2c2e): the source player and its overlay labels.
- **On Player** (#f5f5f7) and **On Player 2** (#a1a1a6): text over the player. 6.61:1 for the secondary text.

### Source states
- **Ready Green** (#1e7a4f) and **Error Brick** (#9a3b2e): the FRD source states ready and rejected, field errors and the form alert. Always paired with a Phosphor glyph and the state word. 4.75:1 and 6.17:1 on ground, 5.31:1 and 6.91:1 on white. Uploading and validating use ink 2; validating spins its glyph unless reduced motion is on.

### Named Rules
**The Orange Means You Rule.** Orange appears only on decisions the creator has not made yet, and on the count of them. Once every decision is made, no orange remains on the screen.

**The Blue Position Rule.** Blue marks where you are (selection, playhead, source position, focus) or the approve action. Other primary actions use the plain button or the pressed ink style, never blue.
<!-- 2026-11-24: conflict resolved by the user's "write all": D4 blue limited to Approve and the current selection. -->

## Typography

**Body Font:** Geist (variable, self-hosted, SIL OFL 1.1), falling back to system-ui and Segoe UI.
**Data Font:** Geist Mono (variable, self-hosted, SIL OFL 1.1), falling back to ui-monospace and Consolas.
**Numeral Font:** Archivo (variable width and weight, self-hosted, SIL OFL 1.1), for decision numbers, decision names and the decision panel heading.

**Character:** Geist sets the interface text, Geist Mono every time and file fact, and Archivo, wide and heavy, the decision numbers and the decision panel heading.

### Hierarchy
- **Decision number** (Archivo 820, 23px, width 125%, tabular): 01, 02, 03 in the decision list.
- **Headline** (Geist 600, 22px, 1.2, -0.015em): page headings such as "Rough cuts from one recording".
- **Panel heading** (Archivo 800, 17px): the "Decisions" heading.
- **Title** (Geist 600, 15px): the evidence-panel heading and approval summary heading.
- **Decision name** (Archivo 750, 14px): "Repeated take", "Quiet section".
- **Body** (Geist 400 to 500, 13px, 1.45): workspace text and buttons; 14px for intro paragraphs, max 62ch.
- **Label** (Geist 600, 12px): state words, legend items.
- **Data** (Geist Mono 400 to 500, 12 to 12.5px, tabular; 11px on ruler and timeline ticks): timecodes, ranges, file facts.
- **Runtime** (Geist Mono 600, 28px): the before-and-after runtime on the approval screen.

### Named Rules
**The Ledger Rule.** Every time, duration, range, size, count and file fact is set in Geist Mono with tabular figures.

## Layout

**The One Workspace Rule.** Review screens are one working surface: a decision list, a single source player, an evidence panel, and a plan timeline. Never a styled concept page or poster layout.
Why: the user found the concept directions generic ("it still feels generic and slop") and chose their own workspace mockup as the base.
<!-- 2026-11-24: "it still feels generic and slop". The user then adopted their cut-plan-review workspace as D4. -->

**The Fits-the-Screen Rule.** Workspace screens fit the viewport (`100dvh`). The document never scrolls and shows no page scrollbar, on desktop or mobile; only panels scroll inside themselves.
Why: "it must behave like a real native app even though it isn't."
<!-- 2026-11-24: "in the mobile it shouldn't need to be scrolled down, it must behave like a real native app"; "remove this scrollbar". -->

**Wide desktop (at least 1200px wide and 501px tall).** A top bar (48px) over a three-column grid: decisions 292px, player flexible, evidence 348px, with 12px gutters and 12px outer padding. The timeline spans the bottom (188px). A 104px source ruler runs down the right edge from the panels to the bottom.

**Medium (up to 1100px).** Decisions 280px beside the player; the evidence panel moves below both.

**Projects (desktop).** The recordings panel is flexible and the import panel is 360px, both under the top bar with 12px gutters. Panels size to their content and scroll inside themselves when taller than the window. Recording rows reflow to a stacked layout when the panel is narrower than 36rem (a container query), so medium widths stay readable.

**Phone (up to 760px, or a coarse pointer at most 500px tall).** One pane at a time: Decisions, Player or Timeline, chosen from a bottom tab bar that respects `env(safe-area-inset-bottom)`. Tapping a decision opens its evidence in place with an "All decisions" back button. The top bar keeps the back button, title and plan chip, with the approval button full width beneath. Touch targets are at least 44px; tab buttons are 48px.

**Projects (phone).** The same bottom tab bar switches between Projects and Import. A refused import reopens on Import so the errors are in view; the heading of the chosen pane takes focus. Text fields use 16px type so phones don't zoom into them. Without JavaScript both panes stay visible and the page scrolls.

**Phone landscape (coarse pointer, at least 640px wide, at most 500px tall).** Decisions in two columns; the evidence panel puts the takes on the left and the choices on the right, so every action fits without scrolling.

Spacing sits on a 4px grid: 4, 8, 12, 16, 20 and 24px. Panels sit 12px apart, and panel content sits 16px from the panel edge. Type is never smaller than 12px, except 11px tick labels.

## Elevation & Depth

Flat. Depth comes from tone (white panels on the grey ground, the dark player) and 1px hairlines. The only shadow is the selected segment of a two-way switch (`0 1px 2px rgba(0,0,0,0.14)`), which reads as a raised toggle.

### Named Rules
**The No-Nesting Rule.** A panel is the only bordered box. Content inside it separates with spacing and hairlines; take tiles use top and bottom rules only, never a full border.

## Shapes

Radii 4px (keyboard hints, ruler markers), 6px (chips, file button, tabs), 8px (buttons, inputs, banners) and 12px (panels and the player). Lines are 1px; pending timeline blocks use a 1.5px dashed orange border. Icons are Phosphor regular weight, 14px in the workspace and 20px in the mobile tab bar.

## Components

### Buttons
- **Shape:** 8px radius, 32px tall, 12px padding; 40px tall for large actions; 36px in decision groups, 44px on phones.
- **Default:** white with a strong hairline, ink text. Hover goes to sunken on pointer devices only; press scales to 0.97.
- **Pressed toggle (chosen take, Keep, Remove):** ink fill, white text. Keep and Remove carry equal weight.
- **Approve:** Position Blue fill, white text, lock icon. Approval takes two presses; the armed state shows an ink outline and disarms after 5 seconds, on blur, or on Escape.
- **Disabled:** #e8e8ed fill, ink-2 text, with the pending count beside the label in orange.

### Decision list (signature)
**The Numbered Decision Rule.** Decision lists are numbered rows (01, 02…) in heavy Archivo numerals, separated by hairlines rather than cards. Orange appears only on decisions still to make.
Why: numbering makes the order scannable, and orange then always means "this needs you".
<!-- 2026-11-24: "I like D3's taste and how it's organized information and D4's overall base"; reason confirmed by the user. -->

- **Row:** number column 2.15rem, then name and mono start time, then a state pill and detail line. 12px by 16px padding. The current row has the ground tint; hover tints sunken.
- **State pill:** pending shows a dashed glyph and "To decide" on the orange wash; kept shows a blue square; removed or a replaced take shows hatching.
- **Bulk action:** "Keep the rest" only keeps. Nothing bulk-removes.

### Evidence panel
- Heading, mono start time, a one-sentence reason, both takes side by side with their wording differences bold and underlined, the choice buttons, a live sentence stating what comes out, and a collapsed "How this was found".

### Source player
- Dark 12px panel with the source frame, a mono position label and a "Hold B to compare" button that previews the other take while held. Play/Pause is separate from scrubbing.

### Source ruler and scrubbing
**The Source Clock Rule.** Desktop workspaces have a right-edge ruler of source time: major ticks each minute, minor ticks every 15 seconds, numbered decision markers, and a blue readout line at the current position. On wide desktop Review the mouse wheel scrubs the source from anywhere on the page, down for forward and up for backward; Alt+wheel scrolls panels instead. Scrubbing pauses playback, holds the frame, and never changes decisions or approval. The frame, ruler readout and timeline playhead always show the same source time.
Why: the ruler shows where the creator is in the whole recording without taking space from the panels, and the wheel moves through the source without reaching for the player controls.
<!-- 2026-11-24: adopted from https://getartcraft.com/'s sidebar; "when the user scrolls down it the video plays and forwards"; "anywhere in the whole page". Reasons confirmed by the user. -->

- The ruler is a native vertical range input (`aria-label="Scrub source video"`), so arrow keys, Home and End also seek.

### Timeline
- White panel with an Original/Planned switch, the planned runtime, and a legend. Sections are blue-wash bands divided by 1px blue-edge lines, with no box around each. Decision ranges are blocks: kept in blue outline, removed hatched, pending dashed orange. In Planned view removed ranges collapse to 3px ink join markers.

### Chips
- 22px tall, 6px radius, a 5% black tint, 500 weight at 12px in ink 2: plan state, counts, timecodes in headings. Items in a chip are separated by commas, never middle dots.

### Inputs
- 34px tall (44px on phones), 8px radius, 1px rgba(0,0,0,0.42) border on white. Hover darkens the border to ink 2 on pointer devices. Focus is a 2px blue outline, brick when the field is invalid. Disabled fields go sunken with muted text. The file button is restyled to match; checkboxes use the blue accent, and on phones the whole label is the 44px tap target.

### Mobile tab bar
- Equal-width tabs (three on Review, First and Approve, two on Projects) with 20px icons and 12px labels; the current tab uses the blue wash and blue ink. The bar is a real tab list: Left and Right arrows, Home and End move between tabs and show their pane, and only the current tab is in the Tab order.

### Import sheet
- On layouts that import from a sheet, the form opens in a modal dialog that slides in from the right edge over a 24% ink backdrop. Focus stays inside while it is open; Escape, the backdrop and Close all dismiss it, and focus returns to the button that opened it.

### Recording rows
- One row per recording, hairline-separated, no cards and no numbering: state glyph and word, title (Geist 600, 14px), a mono line of file facts, the rejection reason as a plain sentence, a right-aligned mono duration and a mono import time.

### Plain primary button
- Ink fill, white text, 40px tall (44px on phones), 8px radius, full width in its panel: "Import recording". Hover goes to #333336. Blue stays reserved for approval.

## Motion
- **Hover:** colour, background and border only, 150ms ease-out, on pointer devices only.
- **Press:** buttons scale to 0.97 (the round play button to 0.95).
- **Pane switch:** on phones the pane a tab opens fades in and rises 4px over 160ms.
- **Sheet:** slides in over 240ms and out over 200ms; the backdrop fades with it.
- **Status:** the validating glyph spins. Nothing else loops.
- Reduced motion turns all of the above off. No shimmer, glow, gradient sweeps, number tickers or confetti.

## Do's and Don'ts

### Do:
- **Do** build every review task as one workspace: decisions, player, evidence, timeline.
- **Do** number decisions and keep orange for undecided ones only.
- **Do** fit workspace screens to `100dvh` and let panels, not the page, scroll.
- **Do** keep the frame, source ruler and timeline playhead on one source clock.
- **Do** set every time and file fact in Geist Mono with tabular figures.
- **Do** self-host fonts and icons; the app must work offline.

### Don't:
- **Don't** build styled concept pages, posters or card grids for review screens.
- **Don't** let a workspace screen scroll the document or show a page scrollbar.
- **Don't** use blue on ordinary primary actions; it marks position and approval.
- **Don't** use thumbnail-card grids, dashed upload dropzones, purple accents, film-strip decoration, highlighter fills, gradients, glass or glow.
- **Don't** use Inter, purple gradients, glowing buttons, a serif headline with one word in italic, or a row of four stat cards. If a screen looks like every other AI-built site, start it over rather than polishing it.
  <!-- 2026-11-24: "No Inter, no purple gradients, no glowing buttons, no serif headline with one word in italic, no four stat cards in a row. If it looks like every other AI site, start over." -->
- **Don't** nest a bordered box inside a panel, or use coloured side stripes on rows or alerts.
- **Don't** let scrubbing, bulk actions or any shortcut remove material or approve a plan.
