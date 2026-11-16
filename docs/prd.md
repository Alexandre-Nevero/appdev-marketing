---
schema_version: 2.1.0
status: draft
last_updated: 2026-11-16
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

Secondary: a student evaluator checking MVC separation, persisted workflow, validation, background processing, and reproducible tests. Actual marking weights and final assessment requirements are unknown; see §8.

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
| F-001 | Private project and original-media import | Must | One owner; preserve originals; inspect supported input; explicit consent and metadata |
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
