---
schema_version: 2.1.0
status: draft
last_updated: 2026-12-18
doc: prd
owns: problem, users, product scope, F features, US criteria, BR rules, flow, outcome metrics
---
# Product Requirements — Raw-Takes Rough-Cut Assistant

Version 0.1, proposed replacement project. Working title, not a registered brand.

> Purpose: define what the team should build and what would make it useful. The [FRD](frd.md) contains functional mechanics, technical limits and acceptance checks. These are the only product specification documents.

## 1. Problem, Evidence & Target User

A solo talking-head creator records several attempts at the same point. Before finishing the video, they must locate complete takes, compare alternatives, keep the intended statement, and join usable ranges. Transcription alone does not decide which take should survive.

**Evidence boundary.** This problem was selected by the requester; no customer interviews, measured editing baseline, or willingness-to-pay evidence has been collected. Descript advertises retake removal and Auto-Editor automates loudness-based first passes. These establish competing capabilities, not their quality or an unmet market. See [research §§3–5](../research/2026-11-16-rough-cut-local-automation.md).

**Testable angle:** local preparation with inspectable suggestions, original-source playback, exact approval records, and adversarial evaluation. Do not claim a novel editor or guaranteed meaning preservation.

## 2. Personas & Segments Summary

Primary: one creator editing their own consented, English talking-head recording. They need a usable rough cut, not automatic cinematic finishing.

Secondary: a student evaluator checking MVC separation, persisted workflow, validation, background processing, and reproducible tests against the COMP 019 final project rubric; see §8.

Not initial users: podcast teams, multi-camera editors, multilingual interviewers, agencies requiring shared live timelines, or autonomous publishing operations.

## 3. Value Proposition & Success Metrics

**Value:** turn one raw recording into a reviewable edit plan and approved rough cut without mandatory paid APIs. The creator makes fewer searching and comparison decisions; the app never decides what the speaker meant.

| Outcome | Measure | Proposed decision rule |
|---|---|---|
| Less active editing work | Counterbalanced manual versus assisted tasks, matched recordings; report median active time and individual results | [assumption] At least 20% median reduction, without more critical omissions; otherwise narrow or reject the workflow |
| Useful repeat discovery | Human-labeled pair precision and recall, with counts and recording-level results | Report both; false positives cannot authorize deletion. See FRD §7 for evaluation |
| Safe authority boundary | Unapproved deletions, stale approvals accepted, out-of-order ranges exported | Zero observed violations; required checks in FRD §7 |
| Understandable rough cuts | Reviewer checks original versus export for missing negation, numbers, caveats, later corrections, and clipped words | Zero observed critical distortions in the held-out sample; not a population guarantee |
| Free-service independence | Complete workflow after setup with internet disconnected and no paid keys | Must work, including manual review when transcription is unavailable |

Performance, size, and timing budgets have one home: [FRD §5](frd.md#5-technical-contract-and-proposed-limits). No study result or runtime speed claim is implied by these targets.

## 4. Feature Set & Priority

| ID | Feature | Priority | Scope / rationale |
|---|---|---|---|
| F-001 | Private project and original-media import | Must | One owner; preserve originals; inspect supported input; explicit consent and metadata; rename a project; search projects by title and sort them by date or title |
| F-002 | Local timestamped transcript | Must | Queued ASR, source-linked segments, editable text, uncertainty, manual-only fallback |
| F-003 | Low-volume and possible-repeat suggestions | Must | Automatic detection/group suggestions; user-confirmed take/section boundaries; never automatic removal |
| F-004 | Source-linked take comparison and cut-plan editing | Must | Play source/context, select complete takes, adjust ranges, restore removals, keep source order |
| F-005 | Revision-bound human approval | Must | Resolve suggestions by keeping or explicitly removing; acknowledge flagged conflicts; approve exact plan |
| F-006 | Local rough-cut render and export package | Must | Original audio/video, matched cuts, validated MP4, JSON source map, transcript and edit summary |
| F-007 | Durable jobs, cancellation, recovery and progress | Must | Queued processing, persisted status, bounded retries, no duplicate visible output |
| F-008 | Project deletion and artifact lifecycle | Must | Cancel work, deny access, remove private artifacts with retryable cleanup status |
| F-009 | Output-mapped SRT captions | Could | Deferred until baseline is useful; no story/task/test commitment in this release |
| F-010 | LLM semantic review or autonomous best-take selection | Won't | Reason: unproven authority and extra complexity. Reconsider advisory-only flags after labeled evaluation; never delegate approval |
| F-011 | Social autopublishing, synthetic speech, full editor | Won't | Reason: outside rough-cut workflow. Reconsider separate approved projects, not scope creep |

## 5. User Stories & Acceptance Criteria

| ID | Feature | Given / When / Then |
|---|---|---|
| US-001 | F-001 | Given a signed-in owner and supported consented file, when import completes, then the original is preserved, hashed, privately playable, and attached to one project; invalid files leave no usable project media |
| US-002 | F-002 | Given validated source media and an installed model, when transcription completes, then each segment opens its source time; corrections are saved as a new transcript revision without altering original speech |
| US-003 | F-002 | Given missing/failed ASR, when the creator continues manually, then they can mark takes, review ranges, approve, and export; the interface clearly says no transcript was generated |
| US-004 | F-003 | Given a qualifying low-volume interval or nearby similar confirmed takes, when analysis finishes, then pending suggestions show source ranges, measured reason, settings, and limits; nothing is removed |
| US-005 | F-004 | Given two possible-repeat takes, when the creator compares and chooses a removal, then both source passages and their context remain accessible, changes are reversible, and retained ranges stay in source order |
| US-006 | F-004 | Given a boundary inside a spoken word or an invalid/overlapping range, when a change is attempted, then invalid geometry is rejected and uncertain speech boundaries remain reviewable rather than treated as safe |
| US-007 | F-005 | Given resolved decisions and reviewed warnings, when the owner approves, then approval binds exact source, transcript, settings, and kept-range revisions; any later edit requires new approval |
| US-008 | F-006 | Given current valid approval, when rendering succeeds, then the private downloadable package contains a decodable rough cut and source-to-output map matching the approved ranges; stale or invalid approval produces no new render |
| US-009 | F-007 | Given an active job, when cancelled, restarted, or submitted twice, then status remains recoverable, a late worker cannot publish a cancelled result, and at most one current artifact is exposed per job |
| US-010 | F-008 | Given a project with work/artifacts, when deletion is requested, then access is denied immediately, jobs are cancelled, and cleanup reaches deleted or reports retryable failure without exposing files |

### 5.1 Cross-cutting rules (`BR-###`)

- **BR-001 — Keep by default.** Suggested deletion is pending, not permission. Missing/uncertain transcript or timestamps never become silent removals. A bulk action may keep suggestions, never approve all removals.
- **BR-002 — No semantic certificate.** ASR text, lexical score, and absent warnings cannot establish meaning equivalence. Preserve numbers, negation, qualifications, word order, and correction context in comparison. Show uncertainty rather than a safety percentage.
- **BR-003 — Original/source order.** Never overwrite originals, generate speech, reorder retained ranges, or select the latest take by default. Only positive, in-bounds, source-ordered retained ranges may be rendered.
- **BR-004 — Versioned authority.** Transcript, boundaries, grouping, settings, or decision edits invalidate prior plan approval. Workers render an immutable approved snapshot; cancelled/deleted/revoked work cannot publish.
- **BR-005 — Local baseline.** After setup, paid keys, internet, GPU, and an LLM are unnecessary. Missing ASR reduces automation, not access to manual review/export.
- **BR-006 — Honest completion.** Exit code alone is insufficient. A failed, partial, or cancelled file is never a completed download. Export is not social publication.

## 6. App Flow, Screen Inventory & UX Intent

### 6.1 Screen inventory

| Screen | Main job | Required non-happy states |
|---|---|---|
| Setup / sign-in | Verify local tools/model and owner access; sign out from the header | Missing dependency, unsupported tool version, missing model, manual mode |
| Projects / import | Create project, upload, consent, inspect, rename | Empty list, unsupported input, cancelled upload, storage full |
| Source review | Transcript, confirmed sections/takes, candidate list, source player | ASR failure, no suggestions, uncertain timing, edited transcript |
| Cut-plan review | Compare original/proposed order, adjust boundaries, resolve warnings | All-kept plan, conflicting edits, no kept ranges, approval stale |
| Jobs / export | Status, cancel, preview completed cut, download package | Failed validation, interrupted job, stale output, cleanup pending |

### 6.2 App flow

Import source, inspect, transcribe and detect candidates, confirm takes, compare suggestions, edit plan, approve exact revision, render, preview and download. A no-change export is allowed; artificial cuts are not required to show value.

### 6.3 Onboarding flow

Install local dependencies once; configure owner access; check tool and model readiness; explain recording limits; import a consented test file. Model download is an explicit setup action, never hidden runtime network traffic.

### 6.4 UX constraints

Keyboard-operable controls, readable timecodes, visible pending/kept/removed states, no color-only warnings, and captions/transcript text when available. Source playback remains the authority when ASR is wrong. Browser scrubbing is approximate; approved numeric ranges and rendered preview are the final timing evidence. No waveform editor or polished timeline is required.

### 6.5 Instrumentation & event taxonomy

Local records only: import validated/rejected; analysis completed/failed; suggestion kept/removed; plan approved/revoked; render completed/failed/cancelled; export downloaded; cleanup completed/failed. Log durations and counts, not raw transcripts or media. Evaluation active-time observation is separate and consented; do not equate background processing with human editing time.

## 7. Riskiest Assumption & Non-Goals

The riskiest assumption: reviewing these suggestions takes materially less effort than manual selection while retaining context. Validate with real recordings before building advanced automation. If the workflow is only a silence cutter or users still replay everything, its differentiation is weak.

Not a guarantee of intended meaning, truth verification, professional finishing, multi-track support, a creator marketplace, or a campaign optimizer. Reject unsupported inputs visibly; do not disguise format conversion or a mock as a tested capability.

## 8. Dependencies & Open Questions

- Required by the course: C# and ASP.NET Core MVC. The COMP 019 final project guidelines allow localhost deployment. The media envelope (FRD §5.2) is a team decision recorded as DEC-004.
- The COMP 019 [final project guidelines](references/COMP019-Final-Project-Guidelines.pdf) and [grading rubric](references/COMP019-Final-Project-Grading-Rubric.pdf) set the assessment: a booth-style showcase on Saturday 2026-12-19, run on localhost, scored 70% web application and 30% documentation. Team roles are recorded in the course documentation.
- Need consented recordings with deliberately contrasting takes and independent annotations. English-only is an initial test scope, not a quality claim.
- Free executables/models still require disk, electricity, setup, license compliance, and patching. Runtime and distribution terms differ; [research §8](../research/2026-11-16-rough-cut-local-automation.md).
- The app is built on .NET 10 in `src/RoughCut.Web`, with whisper.cpp transcription and an NUnit suite in `tests/RoughCut.Web.Tests`. The real-footage evaluation and usefulness study (FRD §7) have not been run.

## 9. Doc Integrity Check

- Must features map to US IDs here and acceptance checks in [FRD §7](frd.md#7-acceptance-checks-and-evaluation).
- Deferred/excluded features have no implementation commitment.
- Research observations, design assumptions, proposed targets, and actual runtime evidence remain distinct.
- Current status is draft; this document does not imply instructor approval of the pivot.

## References

[FRD](frd.md) · [Research and primary sources](../research/2026-11-16-rough-cut-local-automation.md).
