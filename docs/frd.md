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
