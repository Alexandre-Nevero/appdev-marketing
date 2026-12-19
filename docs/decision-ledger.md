# Decision Ledger — Raw-Takes Rough-Cut Assistant

Updated 2026-12-18. Append-only decision history; requirements remain draft. [Index](index.md) owns document routing.

## 1. Names and Immutable Identifiers

| Name / ID | Kind | Rule |
|---|---|---|
| Raw-Takes Rough-Cut Assistant | Working product title | Not a registered or uniqueness-checked brand |
| Alexandre-Nevero/appdev-marketing | Public GitHub repository | Do not rename or change visibility without request |
| F / US / BR / TC identifiers | Requirement traceability | Preserve existing meanings; retire explicitly rather than renumber |

## 2. Evidence and Assumptions

User-selected: rough-cut workflow, free-tool preference, C#/MVC, and PRD/FRD-only build specs with CEF scaffolding retained. Proposed: local CLI architecture and narrow recording envelope. Unvalidated: time savings, candidate usefulness, real-camera compatibility and assessment fit. See [context](context.md), [FRD](frd.md) and [research](../research/2026-11-16-rough-cut-local-automation.md).

## 3. Decisions

### 2026-11-16 — Local, Review-First Architecture Proposal

- **ID:** DEC-001
- **Type:** architecture
- **State:** Proposed; no semantic override.
- **Change:** use local media/transcription tools and exact human approval rather than mandatory hosted services or autonomous take deletion.
- **Why:** [ADR-0001](adr/ADR-0001-local-review-first.md).
- **Invalidated:** none; acceptance and implementation remain pending.
- **Status note (2026-12-18):** implemented in `src/RoughCut.Web`; still Proposed, as no acceptance is recorded.

### 2026-12-09 — Opt-in Cloud Hosting

- **ID:** DEC-002
- **Type:** architecture
- **State:** Accepted; scoped overlay of FRD §5.3 and FRD §5.1 inventory for explicit opt-in only. Owner-local loopback remains the default.
- **Change:** allow explicit opt-in cloud hosting (`Network:LoopbackOnly=false`, `Storage:AutoMigrate=true`, `/healthz`, optional `Owner:SeedUsername`/`Owner:SeedPassword` on Render Free Docker and Azure for Students App Service Linux F1), forwarded-header trust via `Network:ForwardLimit=1` with optional `Network:KnownProxies`/`Network:KnownNetworks` allowlists and dynamic platform proxy fallback, and a Debian container `ffmpeg` package (FFmpeg >= 6.0, GPLv2+/GPLv3+ depending on Debian build flags) inventoried in place of an assumed LGPL-only binary.
- **Why:** [ADR-0002](adr/ADR-0002-opt-in-cloud-hosting.md).
- **Invalidated:** none; FRD §5.3 default preserved outside explicit opt-in.
- **Status note (2026-12-18):** DEC-003 withdrew the Render Free target. The code has no dynamic platform proxy fallback: forwarded headers are trusted only from loopback and `Network:KnownProxies`/`Network:KnownNetworks` ([deploy](deploy.md)).

### 2026-12-12 — Course-Required Stack

- **ID:** DEC-003
- **Type:** architecture
- **State:** Accepted; overlay of FRD §5.1 (stack and dependency inventory) and FRD §6.3 (concurrency wording).
- **Change:** Microsoft SQL Server through EF Core (local SQL Server Express by default, `ConnectionStrings:RoughCut` for Azure SQL), one writer at a time through an application lock, NUnit and Moq for tests, Azure for Students as the only hosting target (Render and `render.yaml` removed), and no second language (TypeScript `workflows/` removed).
- **Why:** [ADR-0003](adr/ADR-0003-course-required-stack.md).
- **Invalidated:** the SQLite provider, its migration history and the xUnit suite; DEC-002's Render Free target.

### 2026-12-13 — Tested-List Import Normalization into a Private Working Copy

- **ID:** DEC-004
- **Type:** scope
- **State:** Accepted; updates FRD F-001, §5.2 (`Q:input`, `Q:jobs`), §6.2 and §6.3.
- **Change:** accept a tested list of camera and phone SDR recordings (MP4 or MOV, H.264 or HEVC 8-bit SDR BT.709/BT.601/untagged, AAC, 23–61 fps constant or variable, up to 3840x2160, rotated or non-zero start, up to 10 min and 1 GiB) while keeping the uploaded original untouched and normalizing non-canonical inputs into a private 30 fps H.264/AAC BT.709 working copy through a queued `Normalize` job (`SourceState.Preparing`). Inputs already matching the canonical 30 fps 8-bit SDR BT.709/untagged MP4 contract take the fast path with no re-encode. HDR (PQ/HLG or >8-bit) and everything outside the tested list remain rejected with a plain reason.
- **Why:** real camera and phone footage (including the bundled 23.98 fps sample) rarely arrives as constant 30 fps unrotated H.264 MP4; keeping the original byte-for-byte while normalizing a disclosed private working copy preserves `BR-003` and `BR-006` without promising arbitrary-file support.
- **Invalidated:** the earlier FRD §5.2 note excluding phone-footage normalization from this version.

Next decision ID: DEC-005. Next ADR ID: ADR-0004. No task, phase or GitHub projection counters exist at this stage.

## 4. Open Items

Consented footage and target-machine measurements remain unresolved. The framework, rubric and showcase date are set by the COMP 019 final project documents in [`references/`](references/); team roles are recorded in the course documentation. Record decisions here; keep product behavior in PRD/FRD. No extra spec is needed to hold an unknown.
