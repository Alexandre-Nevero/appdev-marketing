---
name: Cutlist
description: A small, honest field recorder. One clear step at a time, from an original recording to a cut the creator approves.
colors:
  body: "#c3c0b8"
  plate: "#e6e4df"
  plate-hi: "#f1f0ec"
  key: "#f6f5f1"
  key-hover: "#fbfaf7"
  skirt: "#b2afa7"
  seam: "#bcb9b1"
  ink: "#171716"
  ink-2: "#47463f"
  ink-3: "#5d5b55"
  oled: "#121311"
  oled-line: "#2c2d29"
  px: "#f2f0e9"
  px-2: "#aaa79d"
  orange: "#ff5a1f"
  orange-hover: "#ff6d38"
  orange-skirt: "#bd3c0b"
  ok: "#156344"
  ok-wash: "#dfeee4"
  error: "#a12631"
  error-wash: "#f9e1df"
  strip-kept: "#9c9990"
  strip-pending: "#f2f0e9"
  strip-out-dark: "#4a4944"
  strip-out-light: "#161614"
typography:
  display:
    fontFamily: "Instrument Sans, system-ui, sans-serif"
    fontSize: "clamp(46px, 6vw, 82px)"
    fontWeight: 650
    lineHeight: .96
    letterSpacing: "-0.04em"
  title:
    fontFamily: "Instrument Sans, system-ui, sans-serif"
    fontSize: "2.35rem"
    fontWeight: 650
    lineHeight: 1.12
  heading:
    fontFamily: "Instrument Sans, system-ui, sans-serif"
    fontSize: "1.5rem"
    fontWeight: 650
  body:
    fontFamily: "Instrument Sans, system-ui, sans-serif"
    fontSize: "1rem"
    fontWeight: 450
    lineHeight: 1.5
  label:
    fontFamily: "Instrument Sans, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 600
  readout:
    fontFamily: "Doto, ui-monospace, monospace"
    fontSize: "2rem"
    fontWeight: 800
    fontVariant: "tabular-nums"
    letterSpacing: "0.02em"
  speech:
    fontFamily: "Literata, Georgia, serif"
    fontSize: "1.08rem"
    fontWeight: 500
    lineHeight: 1.5
  first-visit:
    fontFamily: "Gochi Hand, cursive"
    fontSize: "1.2rem"
    fontWeight: 400
rounded:
  key: "11px"
  plate: "18px"
  display: "18px"
  chip: "7px"
spacing:
  group: "8px"
  section: "20px"
  card: "26px"
  phone-card: "16px"
components:
  key:
    backgroundColor: "{colors.key}"
    textColor: "{colors.ink}"
    rounded: "{rounded.key}"
    height: "46px"
    padding: "0 18px"
  key-primary:
    backgroundColor: "#242422"
    textColor: "{colors.px}"
    rounded: "{rounded.key}"
    height: "48px"
  key-orange:
    backgroundColor: "{colors.orange}"
    textColor: "#1b0b03"
    rounded: "{rounded.key}"
    height: "54px"
  plate:
    backgroundColor: "{colors.plate}"
    rounded: "{rounded.plate}"
    padding: "{spacing.card}"
  display:
    backgroundColor: "{colors.oled}"
    textColor: "{colors.px}"
    rounded: "{rounded.display}"
  chip:
    backgroundColor: "#d6d3cc"
    textColor: "{colors.ink-2}"
    rounded: "{rounded.chip}"
  ready-chip:
    backgroundColor: "{colors.oled}"
    textColor: "{colors.px}"
    rounded: "{rounded.chip}"
---

# Design System: Cutlist

## Overview

**Creative North Star: "A small, honest instrument."**

Cutlist looks like a field recorder made for one job: an aluminium chassis, a dark readout, and labelled keys. The recording is the subject. The interface never decorates a decision it cannot make.

The shell is one shared device. The top plate holds the brand, the project and the step dial. Below it, one screen at a time shows the picture, the suggestion, the cut, or the finished file. Page-specific styles load after the shared sheet, so each screen can add its own panel layout without restyling the chassis.

**Key Characteristics:**

- Aluminium ground, pale plates, hairlines that read as seams, and keys with real travel.
- Dark OLED displays for time, playback state and outcomes. Doto appears at small sizes for numbers only.
- Instrument Sans for every label, heading and sentence.
- One orange key per screen: approve, make video, or download. Nothing else is solid orange.
- Every state has words beside it. Colour never carries the meaning alone.

## Colors

The chassis is grey aluminium. Plates are lighter than the body so groups read as inset panels, not floating cards. Seams are 1px lines with a highlight below them.

The OLED is near black with a faint inner line. Timecodes, playback state, progress and consequence sentences sit on it in warm white. Secondary readout text is dimmer, never below 4.5:1 against the OLED.

Orange is reserved for one action per screen (`--d5-orange`): approve, make video, or download. Pending suggestions use the pale readout colour, not orange, so the orange key stays the only thing that looks approved. Success uses green; a rejected import or failed job uses red. A removed range uses neutral hatching.

All shared colours are CSS variables on `:root`: `--d5-body`, `--d5-plate`, `--d5-key`, `--d5-seam`, `--d5-ink`, `--d5-oled`, `--d5-orange`, `--d5-display-font`. Page CSS may add its own values but must not redefine these.

## Typography

Instrument Sans carries the interface: headings at 650, body at 450, labels at 600. It is self-hosted, with the licence beside it in `wwwroot/fonts`.

Doto is the readout face, and only that. Use it for timecodes, planned length, progress numbers, step numerals inside the dial, and the small count on a chip. It never sets a sentence, a label, or a button. Weight 800 with `ROND 100` gives the rounded dot-matrix shape; keep it at 12px or larger.

Literata holds spoken excerpts, as the product spec requires. Gochi Hand stays reserved for the first-visit hints, which never carry required instructions. Tabular numerals everywhere a time can change.

## Layout

The chassis is full width below 960px and a capped 1360px instrument above it, sitting on the aluminium ground with a 30px corner radius and a deep, soft shadow.

The top plate holds the brand, a grille, the model line, the places, and the step dial. The step dial goes to its own full-width row below 800px. The project bar repeats the project title and the current step, and only appears once a project exists.

Content sits in a workspace capped at 1120px with 28px inline padding. Review puts the player beside the decision; the plan puts the summary and cut list beside the approval column; download puts the finished picture beside the download key. Below 800px those columns stack, the approval column stops being sticky, and below 480px card padding drops to 16px.

## Elevation & Depth

Depth comes from the chassis, not from stacked cards. Plates use an inset highlight, a 1px outline, and a 1px lower edge. Keys sit on a visible skirt and travel down 3px when pressed. The OLED sits flush inside its plate with a thin frame.

Do not add a third elevation. Don't put a shadowed card inside a shadowed card.

## Shapes

Keys use 11px corners, plates and displays use 18px, small chips use 7px. There are no pills. The chassis uses 30px corners on desktop and none on a full-width phone layout.

Focus is a 2px ink outline with a 3px offset, and a 6px radius on the ring. On the OLED the ring switches to the pale readout colour.

## Components

- **Key (`.btn`):** the shared button. Light face, dark label, 1px outline, 4px skirt, 80ms press. `aria-pressed="true"` keeps the key down and inverts its face. Disabled keys keep a readable face instead of fading into the plate. This class is the contract used by every screen.
- **Primary key (`.btn-primary`):** near-black face with a warm-white label for the next step. It is never orange.
- **Orange key:** apply it with `data-approve` or `data-download`. These are the only solid orange surfaces in the product. The download key appears only for a finished render.
- **Plate (`.card`):** the inset panel. One per group. It holds a single decision or a single summary.
- **OLED (`.runtime`, `.outcome`, `.review-player`, `.player-caption`):** the readout. Doto numbers, dim labels, no colour except the orange progress sweep on a running render.
- **Step dial (`.steps`, `.step-pill`):** the four steps in a recessed tray. The current step is the raised key, `aria-current="step"`; completed steps are links; future steps are not actionable. Below 640px the numerals are dropped, never the labels.
- **State chip (`.state`):** a small plate key. Ready, uploading and validating read on the OLED; rejected reads in the error wash. Each carries the FRD word verbatim and an LED dot as a second cue.
- **Recording strip (`.strip`):** proportional to source time on the OLED. Kept is grey, pending is readout white, removed is dark hatching. Planned view collapses removals to 3px splice marks.
- **Check key (`.check input`):** the same travel and skirt as a key, with an indicator dot that goes dark when checked. Used for the consent box and the flagged-join acknowledgement.
- **Approval:** the acknowledgement stays next to its join. The orange approve key stays disabled until every suggestion is decided, the review box is checked, and any flagged join is acknowledged. No timer, no inferred approval.

## Motion

The chassis is still. Only the screen area changes: pages crossfade with a 18px direction shift, the top plate and step dial keep their positions.

Keys travel 3px on press and release in 240ms. Press is 80 to 90ms, so the key answers the finger. Disclosures fade in without delaying the action. The practice strip closes its removed take without animating layout.

With Reduce Motion: no page shift, no key travel, no LED blink. Pressed keys dim instead, pages crossfade only, and every value changes without transition.

## Screen CSS

`site.css` owns the chassis and every shared component. `feel.css` owns press, reveal and page transition timing. Screen owners add one file per screen, named `wwwroot/css/d5-{page}.css`, and load it through the layout's optional `Styles` section:

```cshtml
@section Styles {
    <link rel="stylesheet" href="~/css/d5-setup.css" asp-append-version="true">
}
```

That section renders after `site.css` and `feel.css`, before the scripts, so later rules can refine a screen without touching the shared contract. A screen file scopes itself with one top-level class, for example `.d5-export` or `.d5-setup`, and reads the shared variables instead of repeating colour values.

## Do's and Don'ts

- Do show FRD state words and error text. Add practical recovery beside errors.
- Do keep the orange key unique on each screen, and say what it does.
- Do label every LED state with a word.
- Do keep the sample note visible on any screen that uses sample media.
- Do not add rounded pills, glowing buttons, purple gradients, mascots or Inter.
- Do not set body copy or headings in Doto.
- Do not paint pending suggestions orange, and never make cutting the default.
- Do not invent progress, hide a competing decision, or claim a download finished.

## Dimension experiment (landing replica)

The landing replica on branch `dimension-landing` deliberately ignores the D5 system to test a rebrand against the Motion "Dimension" section. These values are settled:

- **Ground:** `#c3bfb9` with the light palette by default; the dark palette stays behind the theme switch. Why: the mid-tone needs dark ink to stay readable.
  <!-- 2026-12-06: "use this color instead of the dark/black background" -->
- **Sound:** reel videos carry their own audio through one visible speaker switch; the switch starts off (browsers block sound until a click) and remembers the visitor's choice. Only the active take is audible, and the full-screen view follows the same switch. Why: talking-head footage is its content, and one stream avoids nine overlapping.
  <!-- 2026-12-06: "enable the sound for each videos" -->
- **Display sizes:** the intro and ring match the reference: ring cards `ovScale .245`, first take `seedScale .5` with a solo floor of .62, so at 1440×900 the first take peaks at 170px and ring cards settle at 83px. The side take name stays 40px and the landing subtitle scales 15-17px.
  <!-- 2026-12-08: "make the first 5 seconds match the reference but keep our samples and the light background" -->
- **Nav pill:** `zoom: 1.1`, `top: 24.5px`, face `color-mix(in srgb, var(--bg-pure) 80%, transparent)`. "Lighter … more visible" means the pill's surface, not the page ground.
  <!-- 2026-12-06: "enlargen this by 70% and slightly lower it by 30%"; "make it smaller by 40% and 15% higher"; "enlargen it by 10%"; "ok put it 10% higher, and make the whole thing lighter than this color so it's more visible" -->
- **First frame:** the H1 "Your video, without the retakes" and its subline paint immediately at every width (32px on a phone, up to 72px on desktop) over a soft radial ground; the ring intro moves behind the words and never gates them. Reduced motion shows the settled ring and static words.
- **Reel escape:** the floating card's "How it works" action jumps to the steps section, and a focus-only "Skip the sample reel" link lets keyboard visitors leave the reel. The wheel still steps one item at a time and releases at either end.
- **Reel:** the reel shows a short set of 9 sample clips: one true retake pair labelled "Take 1 of 2" / "Take 2 of 2", the rest "Said once", then the recommended-cut outcome slide. The pair carries "You said this twice. Pick one." and the one-line take definition; a line said once reads "Said once · Nothing to decide · kept". The closing slide plays the real recommended cut behind the before → after length (1:09.8 → 1:03.3). The decision chips keep "Demo only. Nothing is saved."
