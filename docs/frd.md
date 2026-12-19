---
schema_version: 2.1.0
status: draft
last_updated: 2026-12-18
doc: frd
owns: per-feature inputs, validation, outputs, UI states, errors, concurrency, technical limits, calculations, acceptance checks
---
# Functional Requirements — Raw-Takes Rough-Cut Assistant

Version 0.1. Observable mechanics, implemented in `src/RoughCut.Web`; the controllers own the exact routes. Product criteria live in [PRD §5](prd.md); this document owns technical limits (§5), calculations and data (§6), and acceptance checks (§7). All proposed defaults remain subject to feasibility testing.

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
| Project title | yes, owner form; the owner can rename an Active project later | Trimmed, nonempty plain text, at most 200 characters as typed; display-encode; never used as path. Not part of the approval snapshot (§6.2), so a rename keeps approval | ERR-001; retain entered text |
| Recording consent | yes, owner form | Explicit affirmation of permission to process the recording | ERR-001; no upload processing |
| One file | yes, multipart upload | Byte cap and actual probed media contract: Q:input; extension/MIME alone insufficient | ERR-002 or ERR-003; clean staging file |
| Request identity/token | yes, authenticated form | Access rules in §5.3; valid antiforgery token and owner | ERR-004; do not reveal project existence |

Stream upload into a random server-owned staging path outside the web root. Compute source hash, probe and validate the original against the tested list (Q:input), then commit the original and media metadata. Check storage before processing (including room for a working copy when normalization is needed) and handle full-disk errors during writes. Strip path components from display name; ignore embedded instructions or URLs. Never execute uploaded content as a command.

Output: private project, immutable original ID/hash, duration/streams/cadence, and supported/unsupported explanation. Convert inputs on the tested list that are not already canonical 30 fps 8-bit SDR BT.709/untagged H.264/AAC MP4 into a disclosed private 30 fps working copy via a queued Normalize job; reject everything else (including HDR and >8-bit video) with a plain reason. Subtitle streams are disclosed but excluded from the output contract; extra timecode/data/metadata tracks are ignored when normalizing. Source captions are not copied into shortened media.

States: uploading, validating, preparing, ready, rejected. An interrupted upload is discarded; a committed source remains recoverable after navigation. A Preparing project becomes Ready only after the working copy passes canonical validation unchanged (BR-006); on Normalize failure, timeout or cancellation, the working copy is deleted, the original stays untouched, and the owner can retry or delete. Empty project list offers import; exact-cap files proceed to probe, over-cap files fail without full buffering. Partial probe failure exposes no playable original. Source playback/download requires an ownership check, not a public file URL, and serves the working copy (never the unnormalized original).

### F-002 — Local transcription and correction

Implements US-002 and US-003. Screen: source review. Rules: BR-002 through BR-006.

| Input | Required / source | Validation | On invalid |
|---|---|---|---|
| Source ID | yes, project | Owned, validated and unchanged | ERR-004 or ERR-005 |
| Local ASR tool/model | yes for automatic mode, setup | Trusted executable, readable configured model, recorded version/hash; Q:jobs | ERR-006; offer manual mode |
| Segment text correction | optional, review form | Existing segment and expected transcript revision; plain text, encoded on display; range changes use F-004 | ERR-001 or ERR-005 |

Queue audio extraction and transcription; keep provider-native output private. Convert tool timestamps into the canonical source timeline, rejecting missing, negative, reversed, out-of-range, or unparseable values rather than substituting zero. Retain raw and corrected text separately. Store model, tool build, language setting and timing provenance. Segment and word times are approximate; no word-level accuracy claim. Word times come from whisper.cpp token offsets and serve only to propose takes (F-003) and to place each cut in the quietest 10 ms near a word's edge; a line whose text the owner corrects drops its word times.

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

Transcript word timings may propose groups of repeated takes; the user must confirm or adjust them, and unconfirmed proposals group or cut nothing. Confirming a proposal as-is requires a current analysis run for that transcript revision (otherwise analysis runs first), saves the section marked as confirmed from a proposal, writes its pending repeat candidates into that analysis run in the same transaction without re-running analysis or superseding other suggestions, and revokes approval. Lexical analysis compares nearby confirmed complete takes within the same section using §6: manually grouped takes must meet the Q:matching similarity threshold, whereas takes confirmed directly from a proposal are compared without the similarity gate because the owner's confirmation is the grouping evidence. Either way it preserves order, negation, numbers and units, does not form transitive equivalence classes, and never marks one take as the winner. A similarity label means text overlap, not equal meaning.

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

States: active, deleting, deleted, cleanup_failed. Mark deleting transactionally; deny media/export access immediately; revoke approvals, cancel jobs, invalidate worker leases, then remove originals, extracted audio, transcript text, proxies, temporary renders and exports. While cleanup is unfinished the project row stays (deleting or cleanup_failed) so it can be retried; once every file is removed, every row of the project, the project row included, is deleted in one transaction. Nothing is merely hidden.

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

## 5. Technical Contract and Proposed Limits

### 5.1 Minimal architecture and free dependencies

Proposed stack: C# ASP.NET Core MVC on .NET 10 LTS, Razor views, EF Core with Microsoft SQL Server ([ADR-0003](adr/ADR-0003-course-required-stack.md); NUnit and Moq for tests), private local files, and one database-backed queue processed by a hosted background service. Controllers validate requests and return views; application services own transcript, plan and approval logic; the worker owns long-running native processes. No separate Python service, message broker, workflow platform, vector database or mandatory LLM.

Use separately installed `ffprobe`/FFmpeg for media processing and `whisper.cpp` for local speech recognition. A multilingual Whisper base model is the initial candidate; record the exact artifact and checksum, then benchmark before choosing a larger model. Whisper.net is an alternative integration, not an additional required dependency. Setup may require internet; cached-model processing must not. No mandatory paid APIs, subscription, GPU or cloud account. Hardware, electricity, disk, maintenance and license obligations still have costs.

Dependency source, build flags, model origin, version and license must be inventoried. FFmpeg's effective license depends on the actual build; do not assume every binary is LGPL-only. Do not bundle executables or models until distribution terms have been checked. Evidence and primary sources remain in the [research record](../research/2026-11-16-rough-cut-local-automation.md). The opt-in container image installs Debian's `ffmpeg` package (FFmpeg >= 6.0, GPLv2+/GPLv3+ depending on Debian build flags, not LGPL-only; [ADR-0002](adr/ADR-0002-opt-in-cloud-hosting.md)).

### 5.2 Numeric policy

Every value below is a proposed **[assumption]**, not demonstrated performance or a user-approved hardware guarantee. `Q:` identifiers elsewhere in this document refer to this table.

| ID | Proposed contract | Enforcement |
|---|---|---|
| Q:input | Tested list: MP4 or MOV; H.264 or HEVC 8-bit SDR video (BT.709, BT.601 or untagged); AAC audio; average 23–61 fps (constant or variable); up to 3840x2160 in either orientation; rotation and non-zero start times allowed; at most 600000 ms and 1073741824 bytes (1 GiB). Canonical working-copy contract: MP4, H.264 8-bit SDR BT.709 limited-range, AAC, constant 30 fps, <= 1920x1080, zero rotation, zero start | Stream upload byte limit; probe actual container, streams, colour/bit-depth tags and frame timestamps; refuse HDR (PQ/HLG or >8-bit), missing audio or anything outside the tested list. Fast-path inputs already matching the canonical contract pass straight through; all other tested-list inputs run a queued Normalize job whose output must pass canonical validation unchanged |
| Q:jobs | One heavy processing job at a time (Normalize, Transcribe, Analyze, Render); at most 5 queued per owner; each child process at most 900 seconds; process-tree cancellation within 5 seconds; retained logs at most 1 MiB per job | Transactional enqueue/claim, wall-clock timeout, capped asynchronous stdout/stderr capture, observed child exit |
| Q:detector | Default threshold −40 dBFS, minimum run 1500 ms, preserved handles 300 ms per side; permitted threshold [−60,−20], minimum [500,5000] ms, handles [100,1000] ms | Validate finite numeric settings and units; propose only a positive padded interior |
| Q:matching | Similarity at least 0.85 for manually grouped takes (no similarity gate for takes confirmed directly from a transcript proposal); compare a confirmed complete take with up to 3 preceding confirmed takes in the same section | Pairwise comparison only; no transitive equivalence grouping, automatic winner or deletion |
| Q:render | Duration within one output frame at 30 fps of the manifest expectation; measured A/V offset at most 50 ms on timed fixtures | Probe/full decode, expected duration comparison, independently measured sync markers in integration tests |
| Q:recovery | At most one automatic retry for a recoverable interruption | Never automatically retry invalid media, source drift, revoked approval, cancellation or deletion |

Frame/memory budgets, free-disk reserve, total completion latency and lease heartbeat are not established. Measure them on the target machine before promising real-footage support or speed. Process timeout is a safety limit, not a processing-time promise.

### 5.3 Access, native processes and private media

Owner-local operation on loopback only by default (`Network:LoopbackOnly=true`). Hosting is opt-in: only a host that sets `Network:LoopbackOnly=false` accepts remote callers ([ADR-0002](adr/ADR-0002-opt-in-cloud-hosting.md), [deploy](deploy.md)). Use local ASP.NET Core Identity cookie sign-in, a Create account page (`GET/POST /Account/Register`, Data Annotations plus Identity's password rules, antiforgery-checked; open locally, closed on a hosted copy unless `Account:AllowRegistration=true`), a header Sign out button (`POST /Account/SignOut`, antiforgery-checked) that clears the cookie, antiforgery validation for writes, and ownership checks for every project, media range request, job and export. Never serve uploads from a public static directory. No remote media URLs, arbitrary filesystem paths or arbitrary FFmpeg arguments are accepted.

Use trusted executable paths and `ProcessStartInfo.ArgumentList` with shell execution disabled. FFmpeg and FFprobe that are not configured are looked up at startup in absolute `PATH` folders only (never the current folder, a relative or an empty entry), and the full path found is what runs; a configured path that is missing is reported, never replaced. Use generated per-job work directories, drain both output streams asynchronously, cap logs, bound execution, cancel the child process tree and keep native parsers patched. Do not log transcript text, tokens or media content. Treat uploaded transcripts, metadata and native-tool output as data, never instructions.

Persist cancellation/revocation before stopping processes. A single-instance guard prevents two local hosts from claiming simultaneous heavy jobs. Lease expiry alone cannot prove a child exited: fence the old generation and verify process termination, otherwise quarantine the job. A delete may block access immediately, but cleanup must wait for worker termination and report failures honestly. No undeclared backups or automatic external data transfer.

## 6. Calculations and Persisted Records

### 6.1 Timeline and candidate calculations

All authoritative ranges use integer source milliseconds and half-open bounds `[start,end)`. Require positive, in-bounds, sorted nonoverlapping kept ranges. Normalize the union of explicitly selected removal intervals before deriving their complement; never double-count overlaps. Removed times have no output position. For kept range `i`, output offset is the sum of prior kept durations; within that range, output time equals offset plus source time minus range start.

Hand-derived fixture: keeping `[0,1500)` and `[3500,6000)` yields `1500 + 2500 = 4000 ms`, or 120 video frames at 30 fps. Source 3500 ms maps to output 1500 ms; 5999 maps to 3999; removed source 2500 has no mapping. Source 6000 is exclusive. Audio and video use the same source boundaries; frame quantization is checked against Q:render, not independently rounded per stream.

For a measured low-volume run `[a,b)`, require the configured minimum duration; propose `[a+handle,b-handle)` only if positive. Bounds must belong to the source timeline. Quiet speech is not exempt from false detection; explicit review remains required.

For lexical comparison, collect each confirmed take's text from usable lines of the analysed transcript revision: where a line has word timings, include words whose cut-point midpoint lies inside `[start,end)` so takes may start or end mid-line; where a line has no word timings (for example after a text correction), include it only when it lies wholly inside `[start,end)`. Apply Unicode NFC, invariant lowercase and whitespace tokenization. Preserve punctuation, negation, numbers, units and token order; no stop-word removal, stemming, sorting or number rewriting. Calculate token Levenshtein distance with unit insertion/deletion/substitution cost; similarity is `1 − distance / max(token counts)`. An empty side is ineligible. Manually grouped takes require similarity at least Q:matching; takes confirmed directly from a transcript proposal always produce pending pairwise candidates (with similarity shown, never used as a gate). This is lexical match strength, never semantic confidence. For example, a long sentence with one added “not” can still exceed the threshold; it must remain a pending, reviewable suggestion.

### 6.2 Identity and immutable approval

Hash the uploaded original and the canonical working copy with SHA-256. Approval and export bind to a SHA-256 digest of a canonical UTF-8 snapshot containing the working-copy source hash (the file the plan times refer to and the render reads), transcript revision or explicit unavailable state, settings, candidate decisions, kept ranges, plan revision and review acknowledgements. The uploaded original's SHA-256 and probe summary are recorded alongside in the Source record and export manifest so every export traces back to the exact upload. Define a versioned deterministic serialization before implementing the hash; differently ordered object properties must not create accidental changes. Hashes establish identity, not meaning or consent.

Before rendering and before publishing its artifact, recheck source identity, current approval, job generation and project deletion state. Output publication is atomic within private storage, with crash reconciliation between file and database state. At-most-once visible publication is the goal; native execution itself may run more than once after a retry.

### 6.3 Minimum records

| Record | Required information |
|---|---|
| Owner/project | Owner ID, title, consent affirmation/time, source ID, state and concurrency revision |
| Source | Working-copy private path, SHA-256, byte count, duration, stream/cadence metadata, plus immutable uploaded original path, original SHA-256, original probe summary, display name and validation outcome |
| Transcript revision/segment | Original and corrected text, segment ID, source bounds, timing provenance, model/tool identifiers and revision |
| Section/take/candidate | Confirmed ranges and section IDs, candidate reason/pair, settings revision, pending/keep/remove state and warnings |
| Plan/approval | Immutable ranges and decisions, dependency revisions, snapshot digest, approver/time, acknowledgements and revocation |
| Job/attempt | Type, input snapshot, request identity, state, generation/lease, attempt count, progress, bounded error/log reference and cancellation |
| Artifact/cleanup | Owning job and snapshot, private paths, validation result, manifest, superseded status and retryable deletion state |

Foreign keys enforce ownership relationships; unique request and artifact identities prevent duplicate visible submissions. Concurrency versions are application-managed, and writes run one at a time (ADR-0003). Deletion removes the project's rows, the project row included, after its files are gone. Missing or uncertain values remain unavailable/uncertain, never invented zero or a safety percentage.

## 7. Acceptance Checks and Evaluation

The NUnit suite in `tests/RoughCut.Web.Tests` automates these checks (`dotnet test RoughCut.slnx`: 807 passed, 0 failed on 2026-12-18; tests name the TC they cover where one applies). The usefulness evaluation below is still a future check.

| Check | Traces | Required observable result |
|---|---|---|
| TC-001 Import and access | F-001 / US-001 | Valid fixture accepted; malformed/over-limit/unsupported media rejected; unauthenticated and wrong-owner reads/writes denied; failed upload staging cleaned |
| TC-002 ASR and fallback | F-002 / US-002, US-003 | Segments seek source; edits create revisions; missing model/failed output retains manual review/export; invalid timings never become zero |
| TC-003 Suggestions | F-003 / US-004 | Hand-labeled quiet spans respect handles; repeat pairs remain pending; negation, numbers, reordered words and later corrections are not certified equivalent; no transitive grouping |
| TC-004 Plan geometry | F-004 / US-005, US-006 | Reject empty/reversed/out-of-bounds/overlapping kept ranges; restore removals; normalize overlapping removed ranges; preserve source order; inspect joins for clipped words |
| TC-005 Approval | F-005 / US-007 | Pending removals cannot approve themselves; acknowledged snapshot renders; text/settings/boundary edits revoke approval; concurrent edits reject stale approval |
| TC-006 Actual export | F-006 / US-008 | Real 6-second fixture with §6.1 ranges gives decodable 4-second/120-frame output and exact source map; duration/sync meet Q:render; failed validation exposes no download |
| TC-007 Job races | F-007 / US-009 | Duplicate submission returns existing job; restart/cancel/late worker cannot double-publish; process exit and partial cleanup observed; missing ASR never triggers paid/cloud fallback |
| TC-008 Deletion | F-008 / US-010 | Access blocked immediately; running worker cannot republish; managed private files removed; cleanup failure is retryable and never reported as completed erasure |

Before implementing behavior: write and observe a failing test for the missing behavior, implement minimal passing code, then refactor. Use literal independently derived fixtures. Mutation-check realistic failures: pending treated as approved, stale snapshot accepted, milliseconds treated as seconds, handles omitted, negation discarded during matching, last take auto-selected, audio/video ranges diverged, cancellation ignored, or deletion cleanup skipped. Check actual side effects and media, not only mock calls.

For usefulness, obtain consented recordings from multiple speakers; separate development from held-out footage and do not tune thresholds on held-out results. Include meaningful pauses, quiet words, near-duplicate takes with changed numbers/negation, and later corrections. Counterbalance matched manual/assisted editing tasks. Record active editing time separately from background processing, retained suggestions, pair precision/recall with counts, clipped words and critical omissions. Review originals against exports; report sample size and individual outcomes. The PRD's time-saving target remains provisional, and zero observed omissions cannot establish universal safety.

Static document checks, unit tests, real-media integration and running-browser checks are separate evidence. The earlier synthetic FFmpeg smoke test is not an MVC, ASR, actual-camera or usability result.

## 8. Doc Integrity Check

- All Must features covered; US IDs belong to the PRD.
- Each input names validation and a failure response; mechanics do not imply implemented endpoints.
- No semantic guarantee, platform publishing, mandatory paid service or unattended removal is introduced.
- Numeric limits, calculations, storage/access boundaries and acceptance checks live in this document. No additional specification suite is required.

## References

[PRD](prd.md) · [Research and primary sources](../research/2026-11-16-rough-cut-local-automation.md).
