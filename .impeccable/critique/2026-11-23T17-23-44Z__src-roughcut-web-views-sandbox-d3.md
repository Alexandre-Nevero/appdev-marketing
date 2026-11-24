---
target: Cutlist sandbox D3
total_score: 23
max_score: 36
na_heuristics: 9
p0_count: 0
p1_count: 1
target_identity: "file:C:\\Users\\Bennett\\Documents\\PROJECT\\appdev-marketing\\src\\RoughCut.Web\\Views\\Sandbox\\d3"
timestamp: 2026-11-23T17-23-44Z
slug: src-roughcut-web-views-sandbox-d3
---
Method: dual-agent (A: CritiqueDesignReview on opus; fable is not available in this harness · B: CritiqueDetectorEvidence on deepseek)

## D3 Decision List

### (a) Is it designed for this product?

**Verdict: distinctive and grounded in the product's name.** A cut list is literally a numbered list of decisions. The Swiss poster style is a known style, but it is applied with discipline: one typeface family used across its width range (Archivo, 62-125%) and one signal colour with a stated rule.

- **Clarity.** It is the easiest of the three to read at a glance, and it works best on a phone.
- **It breaks its own colour rule.** Orange should mark "only what still needs you", yet it also marks:
  - "Pending 0";
  - a status block that looks like a button but does nothing;
  - the entire approved banner.
- **Character it misses.**
  - The creator's words, the actual content of a talking-head lesson, are nearly absent. Timecodes and 56 px decision numbers carry the page (d3.css:270, 282).
  - The loud visuals are allowed, since the reopened brief no longer requires a calm feeling, but they sit awkwardly beside copy that stays plain and quiet.
- **Pattern risks.**
  - The counts block (DECISIONS 4 / PENDING 2 / SOURCE 06:42.0) is a big-number, small-label pattern common in generated UIs.
  - The 1-2-3 steps become a three-column "how it works" strip at 721-1080 px (d3.css:369).

### (b) Nielsen heuristics

| # | Heuristic | Score | Key issue |
|---|---|---|---|
| 1 | Visibility of system status | 3 | A huge pending count and filled buttons. The selected row differs by 1.11:1 (d3.css:269), and "Kept. …" stays hidden when you decide a row that is not selected. |
| 2 | Match with the real world | 3 | The plainest copy of the three ("Plan 3 is ready.", "Review again"). Handles and dBFS are unexplained. |
| 3 | User control and freedom | 3 | Keep/Remove switch inline, "Review again" is there, and the armed state has a visible outline. |
| 4 | Consistency and standards | 2 | Orange should mean "needs you" but also marks a 44 px non-button block, "Pending 0" (d3.css:255) and the approved banner (d3.css:357). |
| 5 | Error prevention | 2 | Keep/Remove on every row while the evidence is elsewhere. 3 of 4 detail panels have no play control. The approve button sits above the evidence. |
| 6 | Recognition rather than recall | 3 | Every range and reason stays visible. The transcript context appears only for the selected row. |
| 7 | Flexibility and efficiency | 2 | One click per decision, the fastest of the three. No shortcuts and no bulk keep. |
| 8 | Aesthetic and minimalist design | 3 | Clear hierarchy, but 56 px numbers and 44 px count figures compete with the content. |
| 9 | Error recovery | n/a | No error state is mocked. |
| 10 | Help and documentation | 2 | Good 1-2-3 steps. 3 of 4 detail panels have no caution line (d3/review.cshtml:54-99). |
| | **Total** | **23/36 (64%)** | **Acceptable** |

### (c) Cognitive load

**3 of 8 checks fail (moderate).**

- **Too many choices on the First screen.** 9 targets.
- **One thing at a time.** Every row has live Keep/Remove buttons (8 buttons plus 4 row selectors visible together) while the evidence shows only one row.
- **Working memory.** Deciding row 02 while the detail panel shows 03 means remembering what 02 sounded like. The approve list shows ranges and reasons, not words.
- **Decision points with more than 4 options.** The review list (12 targets plus 2 play buttons) and the First screen (9).

### (d) Emotional journey

- **First screen.** Confident and energetic. To a tired creator just off a shoot it may feel shouty [INFERENCE].
- **Review.**
  - Fast and game-like.
  - The orange PENDING blocks create pressure to clear colour, which works against "keep by default".
  - The confirmation line only appears for the selected row, so deciding feels efficient but unaccompanied.
- **Approve (the high-stakes moment).**
  - Before the click, reassurance is weaker. The button comes before the decision list, and "Cutlist writes a new file… Your original stays untouched." sits below a 900 px window at y≈1053 (d3/approve.cshtml:65).
  - After the click comes the best ending of the three. The orange "Plan 3 is ready." banner turns black with "Plan 3 is approved." in orange.
  - Keyboard focus falls to the top of the page (`<body>`), so screen-reader users miss that moment.

### (e) Strengths

1. **Keep and Remove are truly equal.** They are identical buttons that both fill with ink when pressed (d3.css:122), the cleanest match to the brief.
2. **The approval change is unmistakable and memorable** (d3.css:339, 357), with plain copy.
3. **A disciplined system that adapts best to small screens.** Decisions stay inline at 375 px with no sideways scroll on any of the three screens.

### (f) Priority issues

**1. [P1] You can decide without hearing or seeing the evidence**
- **What.**
  - Every row has Keep/Remove (d3/review.cshtml:44-45), but evidence lives only in the detail panel for the selected row.
  - Only decision 03's detail has play buttons; decisions 01, 02 and 04 have none. Decision 02 still says "Listen before you decide." (d3/review.cshtml:72).
  - Pressing Keep on 02 while 03 was selected left the detail on 03 and hid "Kept. The pause stays in your cut."
- **Why it matters.** It breaks Principle 2 ("original source playback is the authority") and Principle 1 ("keep by default"). The orange count rewards clearing rows rather than listening.
- **Fix.**
  - Any Keep or Remove press also selects its row and shows its detail.
  - Every detail gets "Play this range", plus "Play take 1/2" for repeated takes.
  - Restore "Hear both takes before you decide".
- **Command.** `/impeccable shape`

**2. [P2] PENDING looks like a button**
- **What.** `.pending-block` is a 44 px orange label (d3.css:289-298) at the same height as the 44 px Keep/Remove buttons beside it (d3.css:118). At 375 px it becomes a full-width orange bar. Orange is also the colour of the First screen's main button.
- **Why it matters.** People will press it, nothing will happen, and the real buttons look secondary next to it.
- **Fix.** Make pending a tag: a 4 px orange rule down the left of the row plus the word "pending" at text size. Alternatively, make the block open the row's detail.
- **Command.** `/impeccable quieter`

**3. [P2] State words, selection and button names are thin**
- **What.**
  - On Review, kept and removed rows show no state word, only a filled button and a strike (d3/review.cshtml:42-46). The Approve screen does show the words.
  - The selected row is a 1.11:1 tint (d3.css:269).
  - Every row's buttons are simply named "Keep" and "Remove", with nothing saying which row they belong to.
- **Why it matters.** PRODUCT.md requires the FRD state words exactly as written, and states that are easy to see.
- **Fix.** Print "kept" or "removed" beside the buttons, add a 3 px ink rule for the selected row, and link each button to its range with `aria-describedby`.
- **Command.** `/impeccable polish`

**4. [P2] The Approve page puts the action before the evidence**
- **What.**
  - The decision list and the export fact sit below the button; the fact is below a 900 px window.
  - After approval, `sandbox.js:39` tries to focus the first `[data-after-approve]` element. Here that is a span inside the `<h1>` (d3/approve.cshtml:24) that cannot take focus, so focus lands on `<body>`.
- **Why it matters.** PRODUCT.md puts privacy facts at export, and the cuts should be visible before the click.
- **Fix.** Move the file fact into the orange banner under the summary, add a compact cut list or a "See the 3 cuts" link above the buttons, and focus the `.after` block by its id.
- **Command.** `/impeccable layout`

**5. [P3] The orange rule breaks on its own screens**
- **What.** "Pending 0" stays orange (d3.css:255). After approval everything in the banner is orange (d3.css:357), even though nothing needs the creator any more.
- **Why it matters.** Breaking the rule twice teaches users to ignore orange.
- **Fix.** Show the count in ink when it reaches zero. After approval, keep orange only for "Render queued".
- **Command.** `/impeccable polish`

### (g) Persona red flags

- **Jordan (first-timer).**
  - The steps are clear.
  - PENDING invites a press that does nothing.
  - Deciding from the list never explains the consequence unless the row is selected.
- **Sam (keyboard and screen reader).**
  - Four buttons named "Keep" and four named "Remove", with no row context.
  - The selected row is 1.11:1.
  - Focus is lost after approval.
  - The orange "2" is 3.3:1 on white; it only passes because it is set at 44 px.
  - Good: a 3 px focus ring.
- **Priya (solo creator, just filmed).**
  - She can clear four decisions in four clicks without hearing any of them.
  - For pauses she is told to listen but given nothing to press.
  - The ending feels great.

### (h) Minor observations

- The decision numbers (56 px) outweigh the ranges (23 px).
- The chapter times are set in 24 px heavy numerals (d3.css:234). Invented example timings are the loudest thing in that list.
- The 1-2-3 steps repeat the two buttons directly below them (d3/first.cshtml:27-39).
- When armed, the approve button widens and pushes "Review again" sideways.
- "Lesson 4 - Recursion explained" uses a spaced hyphen as a dash (d3/review.cshtml:25).
- [INFERENCE] With 20 suggestions the list runs to about 2,000 px.

### (i) Provocative questions

1. Does an orange PENDING push creators to clear suggestions instead of listening to them?
2. Why is "03" bigger than the words being cut?
3. Could Review earn its volume the way Approve does, staying quiet until something truly needs the creator?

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
