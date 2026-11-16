---
schema_version: 2.1.0
status: draft
last_updated: 2026-11-16
doc: frd
owns: per-feature inputs, validation, outputs, UI states, errors, concurrency, technical limits, calculations, acceptance checks
---
# Functional Requirements — Raw-Takes Rough-Cut Assistant

Version 0.1. Observable mechanics, not an implemented API. Product criteria live in [PRD §5](prd.md); this document owns technical limits (§5), calculations and data (§6), and acceptance checks (§7). All proposed defaults remain subject to feasibility testing.

## 1. Coverage

| Feature | Stories | Entry here | Disposition |
|---|---|---|---|
| F-001 | US-001 | yes | Import and private project |
| F-002 | US-002, US-003 | yes | Transcript and fallback |
| F-003 | US-004 | yes | Candidate preparation |
| F-004 | US-005, US-006 | yes | Compare and edit plan |
| F-005 | US-007 | yes | Approval |
| F-006 | US-008 | yes | Render/export |
| F-007 | US-009 | yes | Jobs |
| F-008 | US-010 | yes | Delete |
| F-009 | none | no | Could, explicitly deferred |
| F-010, F-011 | none | no | Won't; no downstream behavior |

## 2. Per-Feature Mechanics

### F-001 — Private project and media import

Implements US-001. Screens: projects/import and source review. Rules: BR-003, BR-005, BR-006.

| Input | Required / source | Validation | On invalid |
|---|---|---|---|
| Project title | yes, owner form | Trimmed, nonempty plain text; display-encode; never used as path | ERR-001; retain entered text |
| Recording consent | yes, owner form | Explicit affirmation of permission to process the recording | ERR-001; no upload processing |
| One file | yes, multipart upload | Byte cap and actual probed media contract: Q:input; extension/MIME alone insufficient | ERR-002 or ERR-003; clean staging file |
| Request identity/token | yes, authenticated form | Access rules in §5.3; valid antiforgery token and owner | ERR-004; do not reveal project existence |

Stream upload into a random server-owned staging path outside the web root. Compute source hash, probe and validate; only then commit original/media metadata. Check storage before processing and handle full-disk errors during writes. Strip path components from display name; ignore embedded instructions or URLs. Never execute uploaded content as a command.

Output: private project, immutable original ID/hash, duration/streams/cadence, and supported/unsupported explanation. Subtitle streams are disclosed but excluded from the output contract. Reject unsupported extra audio/video tracks, rotation, timestamps or frame cadence rather than silently dropping/transcoding them into support. Source captions are not copied into shortened media.

States: uploading, validating, ready, rejected. An interrupted upload is discarded; a committed source remains recoverable after navigation. Empty project list offers import; exact-cap files proceed to probe, over-cap files fail without full buffering. Partial probe failure exposes no playable original. Source playback/download requires an ownership check, not a public file URL.

### F-002 — Local transcription and correction

Implements US-002 and US-003. Screen: source review. Rules: BR-002 through BR-006.

| Input | Required / source | Validation | On invalid |
|---|---|---|---|
| Source ID | yes, project | Owned, validated and unchanged | ERR-004 or ERR-005 |
| Local ASR tool/model | yes for automatic mode, setup | Trusted executable, readable configured model, recorded version/hash; Q:jobs | ERR-006; offer manual mode |
| Segment text correction | optional, review form | Existing segment and expected transcript revision; plain text, encoded on display; range changes use F-004 | ERR-001 or ERR-005 |

Queue audio extraction and transcription; keep provider-native output private. Convert tool timestamps into the canonical source timeline, rejecting missing, negative, reversed, out-of-range, or unparseable values rather than substituting zero. Retain raw and corrected text separately. Store model, tool build, language setting and timing provenance. Segment times are approximate; no word-level accuracy claim.

Output: source-linked segments, revision, editable text, and a visible ASR status. Silence/repetition hallucinations and wrong numbers remain possible. Editing text never changes the recorded speech and invalidates dependent suggestions/approval. Offer regeneration as an explicit action, not a hidden loop.

States: unavailable, queued, running, ready, failed. Failure preserves the source and manual take/range controls. Empty output says no usable transcript; it is not a successful recognition of silence. Invalid segments are marked unavailable and excluded from automatic repeat comparison. Retry starts a new job/revision; do not append duplicate segments.

### F-003 — Candidate preparation

Implements US-004. Screens: source review and take comparison. Rules: BR-001, BR-002, BR-004, BR-005.

| Input | Required / source | Validation | On invalid |
|---|---|---|---|
| Low-volume settings | yes, defaults or owner | Q:detector; finite numbers, accepted units | ERR-001; do not clamp silently |
| Section/take ranges | yes for repeat analysis, owner-confirmed | Existing source, positive in-bounds intervals, one confirmed section per take; F-004 geometry | ERR-001 |
| Transcript revision | yes for lexical analysis | Current, with usable source ranges; manual mode may omit it | ERR-005 or omit lexical suggestions explicitly |
| Candidate-analysis request | yes, project | Q:jobs capacity; current settings/source revision | ERR-007 or ERR-005 |

Low-volume analysis measures audio level, not intent. Propose only the padded interior of each qualifying run; skip empty interiors. Show original measured interval, proposed interval, settings and reason. A quiet word may be inside it; nothing is removed.

Transcript/pause boundaries may propose take markers; the user must confirm or adjust them. Lexical analysis compares nearby confirmed complete takes within the same section using §6. It preserves order, negation, numbers and units, does not form transitive equivalence classes, and never marks one take as the winner. A similarity label means text overlap, not equal meaning.

Flags draw attention to negation differences, numeric/unit differences and possible corrections. They are incomplete hints. A creator can manually group dissimilar takes; that action carries no equivalence claim. Missing lexical data leaves low-volume/manual review available.

Output: versioned pending candidates, affected take IDs/ranges, literal supporting transcript excerpts if available, detector settings, score type and warnings. No candidates yields a usable all-kept plan and an explanation; never fabricate suggestions. Regeneration supersedes candidates instead of overwriting decisions. Failure in one detector does not erase valid source/manual work; show which detector failed.

### F-004 — Source-linked comparison and cut-plan editing

Implements US-005 and US-006. Screen: cut-plan review. Rules: BR-001 through BR-004.

| Input | Required / source | Validation | On invalid |
|---|---|---|---|
| Candidate action | yes, decision form | Existing current candidate; pending/keep/remove enum; expected revision | ERR-001 or ERR-005 |
| Manual kept/removed interval | optional, editor | Integer source milliseconds; start before end; in bounds; final kept plan sorted, nonoverlapping, positive and nonempty | ERR-001; keep last valid plan |
| Take selection/group | optional, comparison | Current confirmed source/section/take IDs; source order preserved | ERR-001 or ERR-005 |

Show A/B source playback, their transcript and surrounding section; let the creator hear the full section so a later correction is not hidden. Review removal in the context of retained material. Preview the proposed sequence with visible join markers; seek approximations are disclosed. Overlapping proposals are not summed: derive the union of explicit approved removals and show the resulting kept ranges. The normalized plan is the render authority.

Actions: keep, remove, restore, adjust, split a manually marked range, and bulk keep pending suggestions. No bulk removal or automatic latest/best selection. A repeat suggestion does not force choosing exactly one take; both may remain.

Output: new immutable plan revision, final kept ranges, pending decisions, source/output duration estimates from §6, warnings and changed approval status. Plan edits do not touch original media. Reject removal of the entire source and out-of-order/duplicate ranges. When adjustments invalidate candidates, mark them superseded and regenerate or retain material; never silently apply stale decisions. Navigation preserves committed edits; unsaved form edits get an explicit warning.

### F-005 — Exact-revision approval

Implements US-007. Screen: cut-plan review. Rules: BR-001 through BR-004, BR-006.

| Input | Required / source | Validation | On invalid |
|---|---|---|---|
| Plan version/digest | yes, approval form | Matches immutable current source, transcript, settings, decisions and kept-range snapshot | ERR-005 |
| Decisions and review acknowledgement | yes, owner | No unresolved applicable candidates; pending may be kept; flagged removals specifically acknowledged; source/context and join review confirmed | ERR-008 |
| Authenticated explicit approval | yes, owner | Separate deliberate action, valid antiforgery token, ownership | ERR-004 |

Produce approval ID, approver, time, snapshot digest and approved status. Acknowledgement records a human decision, not a semantic guarantee. Approving an all-kept plan is valid. Approval is never inferred from opening a preview or successfully transcribing.

States: draft, approved, revoked. Any plan-affecting change revokes approval and requires another explicit action. Rendering uses only a valid frozen snapshot. A concurrent edit fails the approval transaction rather than approving a mixture of versions. Transcript unavailable is explicit snapshot state, not an invented empty transcript.

### F-006 — Render and export package

Implements US-008. Screen: jobs/export. Rules: BR-003 through BR-006.

| Input | Required / source | Validation | On invalid |
|---|---|---|---|
| Approval ID and render request key | yes, owner action | Current valid approval, source hash unchanged, unique project/snapshot request; Q:jobs | ERR-005, ERR-007 or existing job returned |
| Kept-range snapshot | internal only | Revalidate geometry and digest; never accept arbitrary client FFmpeg arguments | ERR-001; no native process |
| Download artifact ID | yes, owner | Published, validated, owned, not cancelled/deleting; detect revocation | ERR-004, ERR-005 or ERR-009 |

Re-encode matching audio/video intervals, reset timestamps and concatenate. Use per-job private staging. No stream-copy promise, inserted speech, B-roll, automatic reframing, music, loudness normalization or filler-word cuts. Output is a rough cut; jump cuts may remain.

Probe and fully decode output, compare expected duration and stream contract, and require the worker's still-current fencing/approval/deletion checks before atomic publication. Timed-fixture A/V tests are a release qualification, not a claim that arbitrary footage sync can be automatically proven. Failed checks leave no completed download.

Output: private H.264/AAC MP4 and an export bundle containing versioned JSON manifest, available corrected/source transcript, and edit summary. Manifest records input hash, tool/model provenance, plan/approval IDs, integer-ms half-open source kept ranges, cumulative output ranges, settings, decisions and warnings. Transcript unavailable is explicit; no fake transcript file. SRT is deferred, including source-to-output subtitle remapping.

Completed historical exports show their snapshot revision; a later edit marks them superseded and disables ordinary current-export downloads until reapproval/render. Do not call a historical file current. No range may refer to generated speech. If packaging fails after a valid render, expose a retryable packaging failure, not a broken ZIP; source and validated staging remain private.

### F-007 — Durable job control

Implements US-009. Screen: jobs/export. Rules: BR-004 through BR-006.

| Input | Required / source | Validation | On invalid |
|---|---|---|---|
| Submit/retry request | yes, owner or permitted recovery | Owned active project, supported job type, current input revision, capacity Q:jobs | ERR-004, ERR-005 or ERR-007 |
| Cancel request | optional, owner | Owned known job; repeat cancellation permitted | ERR-004; terminal status otherwise returned |
| Worker completion | internal | Matching lease/fencing generation and source/approval revision; project not deleting | ERR-005; discard stale output |

States: queued, running, cancel_requested, cancelled, succeeded, failed. Persist state before launching tools. Progress reports real stages and observed processed duration if supplied; otherwise indeterminate, never invented percentages. Browser disconnect does not terminate durable jobs.

Cancellation immediately blocks publication, terminates the process tree within Q:jobs, then cleans partial files. Recovery after crash reconciles leases and private staging; it cannot trust old process exit or silently duplicate publication. Retry preserves prior failure, starts a new attempt with bounded retry budget, and keeps deterministic invalid input failures non-retrying. Unknown failure after publication is reconciled against stored artifact identity before another render. Zero exit without a valid artifact is failure.

### F-008 — Delete and cleanup

Implements US-010. Screen: projects/jobs. Rules: BR-003, BR-004, BR-006.

| Input | Required / source | Validation | On invalid |
|---|---|---|---|
| Project ID and delete confirmation | yes, owner | Ownership, antiforgery, expected current project identity; duplicate deletion idempotent | ERR-004; never disclose other owners' records |

States: active, deleting, deleted, cleanup_failed. Mark deleting transactionally; deny media/export access immediately; revoke approvals, cancel jobs, invalidate worker leases, then remove originals, extracted audio, transcript text, proxies, temporary renders and exports. Keep only minimal cleanup tombstone needed to retry; purge sensitive payload, not merely hide database rows.

Output: deletion status and retry control for cleanup_failed. A worker finishing during deletion must fail its publication check. Partial deletion is reported honestly; no success claim until all managed artifacts are removed. External copies/downloads, OS backups and secure physical erasure are outside this local app's guarantee. The app creates no backup service in the MVP.

## 3. Cross-Feature Error Catalogue

Proposed internal identifiers; show the safe message, not command lines, paths or native traces.

| Code | Meaning / raised by | System response | User-facing message |
|---|---|---|---|
| ERR-001 | Invalid input or ranges; F-001–F-006 | Reject atomically; retain last valid edit | Check the highlighted fields or time ranges. |
| ERR-002 | Input unsupported; F-001 | Reject/clean staging; name unsupported property | This recording is outside the supported format. |
| ERR-003 | Storage failure; F-001, F-006, F-008 | Stop writes; private partial cleanup/retry | Storage is unavailable. Your original has not been replaced. |
| ERR-004 | Authentication/ownership; all | Deny; generic missing-resource response | Sign in or open a project you own. |
| ERR-005 | Stale or revoked state; F-002–F-008 | Refuse commit/publication; reload snapshot | This project changed. Review the current version. |
| ERR-006 | Tool/model unavailable; F-002, F-006, F-007 | Record failure; manual mode if ASR only | A local processing dependency is unavailable. Check setup. |
| ERR-007 | Queue limit; F-002, F-003, F-006, F-007 | Do not enqueue | Processing queue is full. Wait or cancel a job. |
| ERR-008 | Incomplete review; F-004, F-005 | No approval | Keep or review remaining suggestions before approving. |
| ERR-009 | Processing/validation failure; F-002, F-003, F-006, F-007 | Mark failure, safe retry if transient | Processing did not finish. No new completed export is available. |
| ERR-010 | Cleanup failure; F-007, F-008 | Deny access; retain cleanup record and retry | Access is blocked, but cleanup is not finished. Retry cleanup. |

## 4. Concurrency & Idempotency

| Operation | Risk | Guarantee / mechanism |
|---|---|---|
| Transcript/plan edit | Lost update | Compare expected revision in one transaction; conflict requires reload |
| Approval | Mixed versions | Snapshot digest and current revision checked transactionally; later edits revoke |
| Job submit | Duplicate browser request | Unique request/snapshot identity; return existing job |
| Worker finish | Crash, duplicate attempt, late process | Lease/fencing generation plus job/project/approval checks; one visible artifact per job, not exactly-once execution |
| Delete versus render | Revoked media reappears | Deleting state blocks reads immediately and invalidates publication authority before cleanup |
| Restart after disk publication | Orphan artifact | Reconcile private staging/database identity; no public directory enumeration |
