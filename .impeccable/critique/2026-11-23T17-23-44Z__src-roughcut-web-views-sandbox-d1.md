---
target: Cutlist sandbox D1
total_score: 23
max_score: 36
na_heuristics: 9
p0_count: 0
p1_count: 2
target_identity: "file:C:\\Users\\Bennett\\Documents\\PROJECT\\appdev-marketing\\src\\RoughCut.Web\\Views\\Sandbox\\d1"
timestamp: 2026-11-23T17-23-44Z
slug: src-roughcut-web-views-sandbox-d1
---
Method: dual-agent (A: CritiqueDesignReview on opus; fable is not available in this harness · B: CritiqueDetectorEvidence on deepseek)

## D1 Lined Script

### (a) Is it designed for this product?

**Verdict: yes, it is authored for Cutlist.** No unrelated tool could use it unchanged.

- **Review screen.** It is a real lined script, the script supervisor's document. Each take gets a vertical line in the left margin with its number. The take that stays is circled in blue pen. Timecodes and reasons sit in the right margin (d1/review.cshtml:29-46).
- **Approve screen.** It is a revision page printed in the Pink revision colour. Asterisks mark lines changed since "the Blue revision" (d1/approve.cshtml:15-40).
- **First screen.** It is a screenplay title page that ends "Cut by / you" (d1/first.cshtml:17-19).
- **The metaphor carries product rules, not just decoration.** Revision colours express Principle 3, that approval covers one exact revision: "Any later edit starts the Yellow revision and revokes this approval" (d1/approve.cshtml:55). The margin expresses "a suggestion is a question".
- **Coherence is high.** Courier Prime sets the script and data, Libre Franklin sets the interface, blue pen means kept, red pen means removed and dashed means pending.
- **Character it misses.**
  - Approval does not use the paperwork language it set up. A production "locks" a script, but here the page only gains a white status note.
  - The walkthrough panel is a generic grey video box (d1.css:211-221).
  - The facing page is a plain frame plus buttons rather than a page.

### (b) Nielsen heuristics

| # | Heuristic | Score | Key issue |
|---|---|---|---|
| 1 | Visibility of system status | 3 | In-place marks, state words, "2 to review" and "N left to review" all update. The first approve press only changes the label; d1.css has no `[data-armed]` style. |
| 2 | Match with the real world | 2 | Film-crew words with no explanation: "Pink rev.", "Blue revision", "Yellow revision", circled take numbers, "Handles", "dBFS". |
| 3 | User control and freedom | 3 | Keep and Remove can be switched at any time, and there is a "Put back" list and "Back to review". Once armed, approval can only be cancelled by leaving the page. |
| 4 | Consistency and standards | 2 | One plan has two names. The header says "Plan 3 · draft" and the button says "Approve the Pink revision" (d1/review.cshtml:13; d1/approve.cshtml:17, 47). |
| 5 | Error prevention | 3 | Two-step approve, a review gate (d1/review.cshtml:198) and a caution on every decision. The "Approve" link in the top bar skips the gate. |
| 6 | Recognition rather than recall | 3 | The whole transcript stays visible as context. The approve table lists ranges and reasons but not the words that will be cut. |
| 7 | Flexibility and efficiency | 1 | Each desktop decision takes two moves: select the margin note, then press Keep or Remove on the facing page. No shortcuts, no bulk keep. |
| 8 | Aesthetic and minimalist design | 3 | The page is calm. Each 180 px margin note stacks range, reason and state. The First screen repeats the wordmark and the privacy facts. |
| 9 | Error recovery | n/a | No error state is mocked. |
| 10 | Help and documentation | 3 | A caution on every decision and the walkthrough's principle line. The metaphor itself is never explained. |
| | **Total** | **23/36 (64%)** | **Acceptable** |

### (c) Cognitive load

**2 of 8 checks fail at 1440 (moderate).**

- **Too many choices on the First screen.** It shows 9 targets plus 3 navigation links: Watch, Import, the play button and 6 chapter buttons. Eight of the nine produce the same "Not recorded yet" message.
- **Working memory at approval.** To approve, the creator has to know that "Pink revision" means "Plan 3" and that "Blue revision" is a plan they never saw. They also have to remember which words sat behind each struck-out range.
- **At 721-1080 px two more checks fail.** Single focus and one-thing-at-a-time break because Keep and Remove end up more than 1,000 px below the selected line (issue 1).
- **Decision points with more than 4 options.** The First screen (9 targets). The facing page once removals pile up: two play buttons, Keep, Remove, one "Put back" per removal and "Go to approval". I saw 7 after two removals.

### (d) Emotional journey

- **First screen.** Quiet and literate. A creator feels invited but is not told what the tool does.
- **Review.**
  - It feels personal, because the creator reads their own lesson as a script.
  - A high point is the blue ring drawing itself around the take that stays (a 0.32 s animation, d1.css:361-368).
  - A low point is that the creator's own stumbles get a red-pen strike, which reads like a teacher's marking right after a tiring shoot.
- **Approve (the high-stakes moment).**
  - Reassurance before the click is the strongest of the three. One sheet shows the runtime change, the change list, the exact output file and "Your original stays untouched" (d1/approve.cshtml:22-42).
  - The armed state is weak, only a label change.
  - The ending is flat. The pink sheet does not change, and a small white "RENDER queued" note appears with no next step.

### (e) Strengths

1. **The most authored concept of the three.** Real production paperwork (lined script, circled takes, revision colours with asterisk marks) maps directly onto takes, suggestions and approval of one exact revision.
2. **Words first.** The creator's transcript is the review surface. Each state shows as a mark plus a word, never colour alone: dashed for pending, red strike for removed, blue circle or outline for kept, and an italic state word in the margin.
3. **The best reassurance before approval.** Runtime change, change marks, output file and the original's safety sit on one page. The "Trims" list with "Put back" (d1/review.cshtml:187-196) is the only view in any direction of everything that will be removed.

### (f) Priority issues

**1. [P1] At 721-1080 px, Review loses its Keep and Remove controls**
- **What.** In this width range the page collapses to one column and the facing page drops below the whole script (d1.css:509-510). The inline Keep/Remove buttons stay hidden (d1.css:396); they only appear at 720 px and below (d1.css:536). At 1024×768 the facing page starts at y=1095 and Keep sits at y=1868. Clicking a margin note only draws a box around it.
- **Why it matters.** Split-screen windows and small laptops at 125-150% scaling fall in this range [INFERENCE]. The creator selects a suggestion and has nothing nearby to act with.
- **Fix.** Show `.inline-decide` at widths up to 1080 px, or keep the facing page as a sticky bottom sheet in that range. Scroll the detail into view when a note is selected.
- **Command.** `/impeccable adapt`

**2. [P1] One plan has two names at the moment of approval**
- **What.** The plan is called five different things:
  - the header says "Plan 3 · draft";
  - the chip says "Pink rev.";
  - the sheet header says "Pink revision · Plan 3";
  - the strongest button says "Approve the Pink revision";
  - the legend cites "the Blue revision", which the creator never saw.

  Sources: d1/review.cshtml:13; d1/approve.cshtml:17, 40, 45-47, 55.
- **Why it matters.** Approval covers one exact revision. The button that grants it uses a name the creator never chose.
- **Fix.**
  - Use the plan number everywhere: "Approve Plan 3", "* Changed since Plan 2", "Any later edit starts Plan 4 and revokes this approval."
  - Keep the pink paper as the visual signal, with a small "pink page" tag.
- **Command.** `/impeccable clarify`

**3. [P2] The approval sheet hides what is actually being cut**
- **What.** Removed ranges are struck through in red (d1.css:497), so the numbers being approved are harder to read. No row shows the words that will go, and there is no way to hear a cut point before approving.
- **Why it matters.** This sheet is where "See every cut before it happens" is tested. Creators may approve days later, since jobs survive the browser closing.
- **Fix.**
  - Leave the ranges unstruck.
  - Under each row, quote the words being cut in Courier (for example "So the base case is, um, the part that... no, let me start that again.") and strike that line instead.
  - Add a "Play each join" button.
- **Command.** `/impeccable clarify`

**4. [P2] The First screen never says what Cutlist does**
- **What.** The title page shows the wordmark twice, the promise, "Cut by you", the format facts and the privacy facts (d1/first.cshtml:6, 17-30). The only explanation is the chapter list of a walkthrough that has not been recorded.
- **Why it matters.** PRODUCT.md says this screen speaks to creators. A creator who finds no walkthrough never reads a sentence about repeated takes and quiet sections.
- **Fix.** Add a one-line summary in script style under the promise ("Finds repeated takes and long pauses in one recording. You decide every cut.") and drop the duplicate privacy line at the foot of the page.
- **Command.** `/impeccable onboard`

**5. [P2] The two-step approve has no visible armed state**
- **What.** The first press only relabels the button "Confirm: approve the Pink revision" (d1/approve.cshtml:45). There is no armed style in d1.css. The button grows from about 267 px to 331 px and pushes "Back to review" sideways.
- **Why it matters.** The deliberate second step should look different from the first, otherwise it reads as lag.
- **Fix.** Give the armed state its own style, such as an inverted fill or a double rule in the pink-page ink, and fix `min-width` so nothing shifts. Disarming is covered in shared finding S1.
- **Command.** `/impeccable harden`

### (g) Persona red flags

- **Jordan (first-timer).**
  - No sentence on the title page says what the app does, and the help it points to does not exist yet.
  - Margin notes look like plain text with a transparent border until hovered (d1.css:305-318), so other suggestions may never get selected.
  - "PINK REV." and the circled numbers are unexplained.
- **Sam (keyboard and screen reader).**
  - From a margin note, the tab path to its Keep/Remove crosses every later note and both play buttons, because the facing page comes after the whole script in the page source.
  - The confirmation lines (`[data-said]`, d1/review.cshtml:139, 154, 169, 184) are not announced to screen readers.
  - Good: a 2 px focus ring, states are never colour-only, and focus moves to the status block after approval.
- **Priya (solo creator, just filmed).**
  - She reads six minutes of her own words in Courier to find four decisions, with no "next pending" jump.
  - Take 1 and take 2 are never side by side.
  - Her stumbles are struck in red.
  - The final button asks her to approve "the Pink revision".

### (h) Minor observations

- [P3] At 375 px, pressing "Watch the walkthrough" adds a sideways scroll (page width 398 px). The message makes the 16:9 player (d1.css:211-221) grow inside an automatic-width grid column (d1.css:203). Fix: `.walk { grid-template-columns: minmax(0, 1fr); }`.
- The promise ends on "happens." alone on its last line at both sizes (24ch limit, d1.css:188). `text-wrap: balance` fixes it.
- The format facts break mid-phrase at 1440 ("Constant 30 fps · up / to 1920×1080", d1/first.cshtml:29).
- After pressing Watch, "not recorded yet" appears twice.
- The facing-page frame is the same image for all four decisions (d1/review.cshtml:118).
- The dashed pending outline on take 1 extends over an empty third line.
- "Snapshot 9f3a 61c2 … c21e" is developer vocabulary.
- Keep (blue pen) and Remove (red pen) are the same size and shape. Red still reads as alarm; acceptable inside the metaphor, but worth watching in testing.
- "Lesson 4 - Recursion explained" uses a spaced hyphen as a dash (d1/review.cshtml:19; d1/approve.cshtml:20).
- On a phone, the frame and play buttons sit at the very bottom of a 3,037 px page.

### (i) Provocative questions

1. Principle 5 says manual review must work when transcription fails. What does a lined script mark up when there is no transcript?
2. Will a YouTube creator ever say "Pink revision"? If not, is the colour a feature or a toll?
3. A production locks its script. Why doesn't approval lock this page?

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
