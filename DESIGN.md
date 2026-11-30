---
name: Cutlist
description: One clear step at a time, from an original recording to a cut the creator approves.
colors:
  ground: "#f2f2f0"
  paper: "#ffffff"
  inset: "#f7f7f5"
  ink: "#1d1d1f"
  primary-hover: "#383739"
  neutral-hover: "#eeede9"
  muted: "#595854"
  line: "#dfded8"
  control: "#9c9990"
  warm: "#a7350b"
  warm-wash: "#fff0e4"
  warm-line: "#e8b19b"
  warm-ink: "#722f17"
  warm-hover: "#ffe1ce"
  selection: "#f8cfb8"
  difference: "#f8e3d4"
  app-mark: "#c2410c"
  ok: "#156344"
  ok-wash: "#e6f4ec"
  error: "#a12631"
  error-wash: "#fbecee"
  player: "#232124"
  strip-kept: "#c4c1b9"
  strip-pending: "#d5774a"
  strip-out-dark: "#514e48"
  strip-out-light: "#ddd9cf"
  sample-kept: "#d7d5cf"
  sample-pending: "#da8055"
typography:
  display:
    fontFamily: "Nunito, system-ui, sans-serif"
    fontSize: "4.05rem"
    fontWeight: 950
    lineHeight: 1.01
    letterSpacing: "-0.04em"
  title:
    fontFamily: "Nunito, system-ui, sans-serif"
    fontSize: "2.75rem"
    fontWeight: 950
    lineHeight: 1.08
  heading:
    fontFamily: "Nunito, system-ui, sans-serif"
    fontSize: "1.6rem"
    fontWeight: 900
  subheading:
    fontFamily: "Nunito, system-ui, sans-serif"
    fontSize: "1.15rem"
    fontWeight: 900
  body:
    fontFamily: "Nunito, system-ui, sans-serif"
    fontSize: "1rem"
    fontWeight: 600
    lineHeight: 1.5
  label:
    fontFamily: "Nunito, system-ui, sans-serif"
    fontSize: "0.875rem"
    fontWeight: 850
  runtime:
    fontFamily: "Nunito, system-ui, sans-serif"
    fontSize: "2.05rem"
    fontWeight: 900
  speech:
    fontFamily: "Literata, Georgia, serif"
    fontSize: "1.12rem"
    fontWeight: 500
    lineHeight: 1.5
  first-visit:
    fontFamily: "Gochi Hand, cursive"
    fontSize: "1.35rem"
    fontWeight: 400
rounded:
  field: "10px"
  notice: "12px"
  card: "16px"
  pill: "999px"
spacing:
  group: "8px"
  section: "22px"
  card: "28px"
  phone-card: "16px"
components:
  button-primary:
    backgroundColor: "{colors.ink}"
    textColor: "{colors.paper}"
    rounded: "{rounded.pill}"
    height: "48px"
    padding: "8px 21px"
  button-primary-hover:
    backgroundColor: "{colors.primary-hover}"
    textColor: "{colors.paper}"
  button-choice:
    backgroundColor: "{colors.paper}"
    textColor: "{colors.ink}"
    rounded: "{rounded.pill}"
    height: "44px"
    padding: "8px 17px"
  current-step:
    backgroundColor: "{colors.warm-wash}"
    textColor: "{colors.warm}"
    rounded: "{rounded.pill}"
  card:
    backgroundColor: "{colors.paper}"
    rounded: "{rounded.card}"
    padding: "{spacing.card}"
  input-text:
    backgroundColor: "{colors.paper}"
    rounded: "{rounded.field}"
    height: "44px"
  ready:
    backgroundColor: "{colors.ok-wash}"
    textColor: "{colors.ok}"
    rounded: "{rounded.pill}"
---

# Design System: Cutlist

## Overview

**Creative North Star: "A friendly guide through one edit."**

Friendly steps replaces Wayfinding. The app gives creators a file picker, one suggestion at a time, a check of the proposed cut, and a download. The interface borrows a clear first action and an interactive example from Anim8, Keeby and Clucky without copying their branding or marketing structure.

**Key Characteristics:**

- Soft grey, readable ink, rounded headings, and black pills for continuing.
- One visible suggestion with playback, comparable choices, and a plain consequence.
- First-visit handwritten hints point to real controls. They never carry required instructions.

## Colors

Use white cards on grey ground. Warm orange marks attention, current steps, selected decisions, and focus. Reserve green for success and red for blocked or rejected work. A removed recording range uses neutral hatching, not error red. Pair every state with words or another non-color cue.

## Typography

Use self-hosted Nunito for the interface, Literata for spoken excerpts and Gochi Hand only for first-visit hints. Use tabular numerals for durations and timecodes. Show visible labels alongside before-and-after lengths.

## Layout

Steps stay at the top. Use one page scroll rather than scrolling panes. Desktop places the player beside the current decision and keeps approval beside the cut list. At 800px and below these columns stack. At 480px reduce card padding to 16px; at 365px and below omit decorative step numerals rather than hiding step names.

## Elevation & Depth

Use the shared offset shadow on paper cards and the player. Do not add a second elevation layer to the choices inside a card.

## Shapes

Cards use 16px corners; text fields use 10px. Pills mark actions, steps and states. Controls retain native keyboard behavior with a visible 3px warm focus outline.

The Cutlist mark stacks two rounded recording-strip tracks on an orange squircle tile: an upper track cleanly split by a diagonal splice into kept white and trimmed warm-peach segments, above a shorter unified white rough-cut track. Use the same SVG for the browser tab, masthead, and welcome screen.

## Components

- **Primary action:** one ink button for the next available task. Its hover background stays dark and its label stays white.
- **Choice controls:** equally weighted outlines until selected. The chosen button is pressed and the outcome says what stays and what would come out.
- **Steps:** label the current step using `aria-current="step"`. Completed steps can link backward. Future steps are not actionable.
- **Recording strip:** ranges are proportional to source time. In Planned view removed ranges collapse to splice marks. Label stays, undecided ranges, and removals.
- **Practice strip:** choosing a sample take closes its opposing range and updates the planned length.
- **Approval:** keep the flagged acknowledgement next to its join. After all required confirmations, one explicit action approves; no countdown or inferred approval.
- **Download:** show the MP4 action before example file details and processing history. Point to browser downloads without claiming the save finished.

## Motion

Use the Crisp FEEL profile in the shared layout. Controls respond on press. The practice strip closes the removed take without animating layout. Editing steps move forward or back while the masthead stays still. Suggestions, disclosures, and inline download feedback fade in without delaying the action.

With Reduce Motion, dim controls instead of scaling them, crossfade pages instead of sliding, and update the practice strip without motion.

## Do's and Don'ts

- Show FRD state words and error text. Add practical recovery beside errors.
- Keep samples labelled, and technical detail available on demand.
- Do not invent progress, hide a competing decision, or make cutting the default.
- Do not use mascots, glowing buttons, purple gradients, or Inter as the display face.
