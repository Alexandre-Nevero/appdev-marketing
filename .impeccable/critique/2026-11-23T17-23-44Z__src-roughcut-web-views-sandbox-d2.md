---
target: Cutlist sandbox D2
total_score: 26
max_score: 36
na_heuristics: 9
p0_count: 0
p1_count: 2
target_identity: "file:C:\\Users\\Bennett\\Documents\\PROJECT\\appdev-marketing\\src\\RoughCut.Web\\Views\\Sandbox\\d2"
timestamp: 2026-11-23T17-23-44Z
slug: src-roughcut-web-views-sandbox-d2
---
Method: dual-agent (A: CritiqueDesignReview on opus; fable is not available in this harness · B: CritiqueDetectorEvidence on deepseek)

## D2 Edit Bay

### (a) Is it designed for this product?

**Verdict: competent and warm, but interchangeable with the category.** Remove the wordmark and the dark panels, condensed capitals labels, monitors and right-hand panel read as any dark video editor.

- **Product-specific ideas are real and useful but rendered too small to carry the identity.** Each decision has a tally light and a word, there are side-by-side take monitors, a level meter against −40 dBFS for quiet sections, and a cut map on approve. They are drawn as 7 px lights and 11 px labels.
- **It passes the explicit bans.** The background is a warm charcoal (#1B1A17), there is no purple glow, no glass effect and no icon grid.
- **Pattern risk.** Every panel opens with a small uppercase label ("IN THIS WALKTHROUGH", "WHERE YOUR FILES LIVE"), a common tell of generated UI.
- **Character it misses.** A full-size tally strip following each decision could have been the signature. The "Program · Walkthrough" slate is a cliché.

### (b) Nielsen heuristics

| # | Heuristic | Score | Key issue |
|---|---|---|---|
| 1 | Visibility of system status | 3 | The best overall status bar (Source, Transcript and Plan lights). The selected row barely differs from the rest (1.12:1, d2.css:353), and the header light stays amber next to "approved" (d2/approve.cshtml:14). |
| 2 | Match with the real world | 3 | Plain lines such as "Every decision has a light", but editor vocabulary: Program, slate, "Play each join". |
| 3 | User control and freedom | 3 | Approve has no "Back to review"; only the top bar gets back (d2/approve.cshtml:80-86). |
| 4 | Consistency and standards | 3 | The Take 1/Take 2 switch has no pressed style although the decision buttons do (d2.css:166-167). "0 pending" stays amber (d2.css:333). |
| 5 | Error prevention | 3 | Two-step approve with a visible outline (d2.css:168) and "Pending 0" in the summary. The main view can show another decision's evidence (issue 2). |
| 6 | Recognition rather than recall | 3 | Both takes side by side, the best of the three. No lesson title on Review or Approve. |
| 7 | Flexibility and efficiency | 2 | Keyboard hints `1` and `2` on the play buttons, but pressing `1` did nothing. No Keep/Remove shortcut. |
| 8 | Aesthetic and minimalist design | 3 | Review is dense but ordered. The empty 72 px "WALKTHROUGH" slate outshouts the 46 px promise. |
| 9 | Error recovery | n/a | No error state is mocked. |
| 10 | Help and documentation | 3 | A legend of the lights, a caution on every decision, and a meter that shows how "quiet" was measured. |
| | **Total** | **26/36 (72%)** | **Good** |

### (c) Cognitive load

**4 of 8 checks fail (high).**

- **Too many choices on the First screen.** 9 targets.
- **Visual hierarchy.** The slate beats the promise. In the decisions panel, the pending/kept/removed words are the smallest and dimmest text (11 px capitals in #A9A499, d2.css:359).
- **Single focus.** With a quiet section selected, the main view (about two-thirds of the screen) still shows the takes at 02:47.
- **Working memory at approval.** The approve list shows only the type and start time, such as "Quiet section 01:31.0" (d2/approve.cshtml:67-72).
- **Decision points with more than 4 options.** Review (3 play buttons, 4 rows and 2 decision buttons around one decision) and the First screen (9).

### (d) Emotional journey

- **First screen.** The largest object is an empty black monitor, about 1016×570 px. It reads as unfinished.
- **Review.**
  - Confident: two attempts side by side is exactly the creator's question, and the button press feels physical.
  - A low point: a quiet section still shows the wrong takes.
  - Long reading on a dark background.
- **Approve (the high-stakes moment).**
  - The cut map and "Play each join" give the best "see every cut" moment of the three.
  - The runtime renders at 14 px (issue 4), so the payoff number is lost.
  - After approval the big key shrinks to a small panel. The header still shows an amber light, and the warning that later edits revoke approval disappears. The ending is muddled.

### (e) Strengths

1. Side-by-side take monitors with captions (d2/review.cshtml:33-50), the best support for comparing attempts.
2. Measured reasons are visible. The level meter shows the quiet range under the −40 dBFS line (d2/review.cshtml:99-106), and each decision has a light plus a word.
3. The cut map, "Play the planned cut" and "Play each join" (d2/approve.cshtml:30-47) are the most literal expression of the promise.

### (f) Priority issues

**1. [P1] It reads as the category default, against the user's "not generic" constraint**
- **What.** The composition reproduces the standard dark editor. The distinctive ideas are drawn at 7-11 px.
- **Why it matters.** The constraint is binding. No listed ban is broken, but the brief itself calls D2 "closest to the category default", and polish will not change that.
- **Fix.** Make one Cutlist-only element the signature at full size. Options: a full-width tally strip across the recording, or the meter as the main view for quiet sections. Keep at most one capitals label per screen.
- **Command.** `/impeccable bolder`

**2. [P1] The main view only knows repeated takes**
- **What.** After selecting decision 02 (`.drow[data-select="c2"]`, a quiet section), the panel shows the meter. The main view still shows Take 1/Take 2 at 02:47 and "[Example] transcript around 02:47" (d2/review.cshtml:28-66 never changes).
- **Why it matters.** Half the sample decisions are quiet sections, so two-thirds of the screen shows evidence for another decision. "Play take 1" sits next to a pause.
- **Fix.**
  - Design the quiet-section view: one monitor around the range, the meter enlarged beneath it, and the transcript scrolled to 01:31.
  - Title the main view with the selected decision ("02 · Quiet section").
  - [INFERENCE] The mockup may simply not be wired up, but no quiet-section view is designed anywhere.
- **Command.** `/impeccable shape`

**3. [P2] State and selection are the quietest things in the decisions panel**
- **What.**
  - The state words are 11 px capitals in a muted colour (d2.css:359, 329).
  - The selected row differs from the others by 1.12:1 (d2.css:353).
  - A pressed Keep button's fill differs from an unpressed one by only 1.07:1, so the state rests on a 1 px border.
- **Why it matters.** PRODUCT.md asks for pending, kept and removed states that are easy to see. Here they are the least visible text, and the current decision is hard to find.
- **Fix.** Set the state words at 13 px in their state colour, mark the selected row with a 3 px ink rule, and give pressed buttons a solid fill.
- **Command.** `/impeccable typeset`

**4. [P2] The approve payoff is broken by CSS and mixed signals**
- **What.**
  - The runtime computes to 14 px instead of the intended 26-34 px, because the general `.panel > p` rule (d2.css:266) overrides `.runtime` (d2.css:410). The same rule overrides `.meter-legend` (d2.css:384).
  - After approval the header keeps `led-amber` (d2/approve.cshtml:14).
  - The warning about revocation hides together with the key (d2/approve.cshtml:85).
- **Why it matters.** The runtime change is the headline fact of approval, and amber means "waits for you" in D2's own legend.
- **Fix.** Use `.panel > .runtime`, drive the header light from the plan state, and replace the approve key in place with an "approved" block of the same size that keeps the revocation line.
- **Command.** `/impeccable polish`

**5. [P2] The First screen's largest element is an empty monitor**
- **What.**
  - The monitor fills about 1016×570 px, and its 72 px slate (d2.css:256) is larger than the 46 px promise (d2.css:222).
  - At 375 px the 16:9 box with `overflow: hidden` (d2.css:187-194) clips the top of the slate.
  - After pressing Watch, the "Not recorded yet" message is cut off mid-sentence.
- **Why it matters.** The main action's feedback is cut off on narrow windows, and an empty box makes the first impression.
- **Fix.** Make the walkthrough a compact card, or let `.walk-screen` grow taller than 16:9. Make the promise the largest type on the page.
- **Command.** `/impeccable layout`

### (g) Persona red flags

- **Jordan (first-timer).**
  - Editor words ("Program", "slate", "Play each join").
  - The empty monitor looks broken, and keyboard hints show keys that do nothing.
  - Good: the subline says what the app does, and the legend teaches the three lights.
- **Sam (keyboard and screen reader).**
  - The Review page has no `<h1>` (0 in d2/review.cshtml).
  - The selected row is 1.12:1.
  - The Take 1/Take 2 buttons set `aria-pressed` but look the same apart from hover, so a sighted keyboard user cannot tell which take is showing.
  - The lights above the monitors carry state by colour only.
- **Priya (solo creator, just filmed).**
  - The two monitors answer her first question.
  - Selecting a pause shows her factorial attempts instead.
  - No lesson title appears on Review or Approve.

### (h) Minor observations

- Approve has no "Back to review"; D1 and D3 both do.
- "0 pending" stays amber (d2.css:333).
- [INFERENCE] With 15 or more decisions, the 56 px rows push Keep/Remove below a 900 px window, because the panel does not stay in place while scrolling.
- "00:00.0 / 02:40.0" and the chapter times (d2/first.cshtml:45, 52) describe a walkthrough that does not exist, without a visible "[Example]" label.
- The header mixes capitals labels with lower-case code-style values ("LOCAL offline ready").
- The chapter list repeats the tick marks under the monitor.

### (i) Provocative questions

1. Remove the wordmark. Which single element would tell a user this is Cutlist?
2. Is a dark console right for reading six minutes of your own words?
3. Why does the meter, the most useful view for pauses, live in a 380 px side panel while two monitors sit idle?

---

## Shared findings (the same code or structure in all three directions)

- **S1 [P2] The armed approve button never disarms.** `approve()` in sandbox.js:28-34 has no timeout, no reset when focus leaves and no Escape handling, so a stray click minutes later approves. Fix: disarm after about 5 seconds, when focus leaves the button, and on Escape. `/impeccable harden`
- **S2 [P2] Confirmations are silent to screen readers.** The `[data-said]` lines (d1/review.cshtml:139, d2/review.cshtml:94, d3/review.cshtml:61 and siblings) have no `aria-live`. [INFERENCE] The armed label change is not announced either. `/impeccable audit`
- **S3 [P2] No Approve screen shows the words being cut.** D1 and D3 list ranges and reasons; D2 lists only type and start time (d1/approve.cshtml:29-39; d2/approve.cshtml:67-72; d3/approve.cshtml:47-64). `/impeccable clarify`
- **S4 [P2] Approve can be reached with decisions still pending.** The "Approve" link in the top bar is always active. No direction designs the screens for decisions still pending, a revoked approval or a failed transcript. `/impeccable harden`
- **S5 [P2] Nothing comes next after approval.** "Render queued… keeps running if you leave this page" offers no link to the render's progress (d1/approve.cshtml:52-56; d2/approve.cshtml:88-92; d3/approve.cshtml:40-43). `/impeccable clarify`
- **S6 [P3] Example timings are not visibly marked as examples.** D1 and D3 mark chapter times only for screen readers (`aria-label`); D2 does not mark them at all. Show "[Example]" on them as the frames already do.

### Assessment B (detector and browser evidence)
CLI detector: all 9 pages clean at 1280 and at 375 (exit 0), with a negative control proving the scanner fires. Overlay injected on d1/review, d2/review, d3/review and d3/first: "[impeccable] No anti-patterns found." Before Assessment B ran, three mechanical findings from a build-time pass were fixed (two stragglers, one all-caps paragraph).

### Fixed after this critique (implementation bugs only; scores above reflect the reviewed state)
- Shared: armed approval now disarms after 5 s, on focus loss and on Escape; confirmation lines are aria-live; deciding a row also selects it.
- D1: Keep/Remove shown inline at 721-1080 px; no sideways scroll after Watch at 375 px; visible armed style with fixed width; one-line summary under the promise; example chapter timings labelled.
- D2: runtime renders at its intended size (CSS specificity bug); header plan light turns green on approval; Take 1/2 switch shows its pressed state; keys 1 and 2 work; promise outranks the walkthrough slate; slate no longer clipped at 375 px; 'Back to review' and the revocation line added; zero pending no longer amber.
- D3: every detail has play controls and a caution line; kept/removed words shown on Review; buttons described by their range; focus lands on the approval result; zero pending turns ink; armed button keeps its width.
