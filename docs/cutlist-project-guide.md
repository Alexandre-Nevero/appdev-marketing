# Cutlist Complete Project Guide

**Product:** Cutlist — Raw-Takes Rough-Cut Assistant  
**Repository:** `Alexandre-Nevero/appdev-marketing`  
**Primary stack:** C#, .NET 10, ASP.NET Core MVC, Razor, Entity Framework Core, Microsoft SQL Server  
**Status:** Working application with draft product specifications; real-footage evaluation and user-study evidence remain outstanding.

This document consolidates the product, requirements, architecture, user experience, recorded decisions, deployment model, research basis, and known limitations for Cutlist. It describes the current project represented by the repository's `main` branch. Where an older source document conflicts with a later decision or implementation, this guide states the current interpretation and points to the original record so the history remains traceable.

## 1. Executive Summary

Cutlist helps a creator turn one talking-head recording into a reviewable rough-cut plan and an approved export. It organizes transcript and timestamp information, proposes possible repeated takes and quiet spans, lets the creator inspect the original footage and decide what to keep, then renders only the approved ranges.

The defining product rule is that **Cutlist suggests; the creator decides**. Similar wording does not prove that takes mean the same thing. A silence detector cannot know whether a pause is expressive. Every candidate remains pending until the owner reviews it. Approval binds to an exact plan revision, and any change to the plan invalidates that approval.

The local application uses Microsoft SQL Server for durable workflow data, private storage for media, a background worker for long-running jobs, FFmpeg/ffprobe for media operations, and whisper.cpp for optional local speech recognition. A public `/demo` shows a guided walkthrough using pre-rendered NASA sample media; it does not process visitor uploads.

## 2. Product Purpose and Problem

### 2.1 The problem

A solo creator may record a sentence several times, stumble and restart, leave a long gap, or correct an earlier statement. Finding these passages by scrubbing through a long video can be repetitive. Transcription makes words easier to locate, but it does not decide which attempt preserves the speaker's meaning or which hesitation should be removed.

Cutlist is designed to make candidate passages easier to find and compare. It keeps source playback and human review central and produces a rough cut rather than a finished, polished edit.

### 2.2 Intended users

The initial user is one creator editing their own consented talking-head footage. A secondary evaluator may inspect whether the application demonstrates MVC separation, persisted workflow, validation, background processing, and reproducible tests.

The initial product is not aimed at multi-camera teams, podcast studios, agencies needing shared timelines, multilingual interview pipelines, or autonomous publishing. The initial project scope is deliberately narrower than a general video editor.

### 2.3 Value hypothesis and evidence boundary

The hypothesis is that transcript-linked suggestions, source playback, and a structured approval flow can reduce manual searching while preserving creator control. This benefit has not been established by customer interviews, a controlled usability study, measured time savings, or a real-footage accuracy evaluation. These remain evaluation tasks, not product results.

## 3. User Experience and Product Flow

### 3.1 End-to-end workflow

1. **Set up the local tools.** The owner checks FFmpeg, ffprobe, whisper.cpp, and model readiness. Automatic speech recognition can be unavailable while manual review remains possible.
2. **Sign in and create a project.** The owner enters a title, confirms permission to process the recording, and selects one media file.
3. **Validate and prepare media.** The application probes the actual media properties, checks size and supported formats, and explains refusals. It retains the original. A supported non-canonical input can be normalized to a private working copy by a queued job.
4. **Transcribe.** whisper.cpp may create source-linked transcript text and word timestamps. Transcript text is editable. Correcting text invalidates word-level timing and dependent suggestions as needed.
5. **Analyze.** The system detects candidate quiet intervals and repeated word sequences. Results display their reason, range, settings, and uncertainty.
6. **Review suggestions.** The creator plays the source, compares possible takes and context, reads transcript differences, confirms or adjusts boundaries, and chooses keep or remove for each candidate.
7. **Review the cut plan.** The application shows original and planned duration, kept and removed ranges, joins, and warnings. The owner can restore ranges and revise boundaries.
8. **Approve.** The owner acknowledges required warnings and approves the exact current plan. Approval is never inferred from browsing, transcription, or a successful preview.
9. **Render and download.** A durable job renders the immutable approved snapshot, validates the output, and makes the private package downloadable only after successful completion.

### 3.2 Main screens

- **Landing (`/`)** introduces Cutlist and leads to the public sample or sign-in.
- **Sample (`/demo`)** demonstrates a curated video and pre-rendered choices without accepting or processing uploads.
- **Projects (`/Projects`)** lists an owner's projects and provides import and project status.
- **Source review** displays transcript lines, candidate suggestions, take comparisons, source playback, and review controls.
- **Cut plan** summarizes current ranges, projected output length, joins, warnings, and revision-bound approval.
- **Jobs and export** shows queued/running/terminal job state, output preview, and download availability.
- **Setup (`/Setup`)** checks local executables and the speech model and explains manual mode or setup errors.
- **Development previews (`/preview/*`)** show deterministic example states for UI development and evaluation; these are not evidence of real media processing.

### 3.3 Interaction principles

The interface should keep source context visible, use words as well as color to communicate state, make keep/remove choices explicit, and make the approval action deliberate. Pending suggestions are not styled as approved edits. Timecodes and range boundaries should be readable. Browser scrubbing is approximate; approved numeric ranges and the rendered preview are the final timing evidence.

## 4. Functional Scope

### 4.1 Included capabilities

| Area | Intended behavior |
|---|---|
| Private project and source import | Owner-only project, explicit permission, one supported source, preserved original, media facts and refusal reasons |
| Transcript | Local timestamped transcript, editable text, transcript revisions, uncertainty and manual fallback |
| Suggestions | Low-volume spans and possible repeated takes, with source ranges and reasons; no automatic removal |
| Take review | Source-linked comparison, editable/confirmable take groups, reversible decisions, preserved context |
| Cut plan | Manual and suggested range decisions, normalized intervals, source order, join warnings and duration calculations |
| Approval | Explicit owner approval of an immutable plan snapshot; stale edits revoke approval |
| Rendering/export | Private validated MP4 plus manifest/source map, available transcript and edit summary |
| Jobs | Durable state, observed progress, cancellation, recovery, bounded retries and stale-worker fencing |
| Deletion | Immediate access denial, work revocation/cancellation, private artifact cleanup with retryable failure reporting |

### 4.2 Deferred and excluded capabilities

- **Deferred:** output-mapped SRT subtitles. Subtitle source-to-output remapping has no current release commitment.
- **Excluded:** LLM semantic review, autonomous best-take selection, synthetic speech, social autopublishing, full timeline editing, and unsupported multi-track workflows.
- **Explicit non-goal:** Cutlist does not certify truth, semantic equivalence, or that an edit is safe merely because no warning appeared.

## 5. Product Rules and Trust Boundaries

1. **Keep by default:** a candidate is pending, not permission. Missing or uncertain transcript timing cannot create a silent cut.
2. **No semantic certificate:** lexical similarity is not meaning similarity. Preserve and surface differences in negation, numbers, units, qualifiers, word order, and correction context. A missing flag is not evidence of equivalence.
3. **Original/source order:** never overwrite the imported original, reorder retained ranges, insert generated speech, or choose the latest take by default.
4. **Versioned authority:** edits to transcript, boundaries, grouping, settings, or decisions revoke prior approval. Rendering uses the exact approved snapshot.
5. **Local baseline:** after setup, the owner-local workflow should not require a paid key, internet connection, GPU, or LLM. Missing ASR reduces automation but does not block manual review.
6. **Honest completion:** exit code alone is insufficient. Failed, partial, cancelled, stale, or revoked output is not a completed download.
7. **Private ownership:** each project, source, media range, job, and export request must be checked against the authenticated owner. Uploads and artifacts are outside the public static directory.
8. **Explicit consent:** the owner must confirm permission to process uploaded recordings. This affirmation is not legal clearance or a guarantee of rights.

## 6. Media Contract and Analysis Behavior

### 6.1 Supported input envelope

The accepted list in the current decision ledger is MP4 or MOV with H.264 or HEVC 8-bit SDR video (BT.709, BT.601, or untagged), AAC audio, average 23–61 fps, up to 3840×2160 in either orientation, with rotation and non-zero start times permitted, up to 10 minutes and 1 GiB. HDR (PQ/HLG or greater than 8-bit) and inputs outside the tested list are rejected with a reason.

The canonical working copy is MP4, H.264 8-bit SDR BT.709 limited range, AAC, constant 30 fps, no larger than 1920×1080, zero rotation, and zero start time. Inputs that already match use a fast path; other accepted inputs are normalized in a disclosed private working copy. These limits are tested-list boundaries, not support for all camera formats or a performance guarantee.

### 6.2 Transcript and word timing

whisper.cpp is invoked locally with a configured model. The project stores transcript text, timing information, revision, and model/tool provenance. Invalid, negative, reversed, out-of-bounds, or unparseable timestamps are not silently replaced with zero. Word timing is approximate and supports candidate placement; no word-level accuracy guarantee is made. Editing text does not alter recorded speech and may invalidate word timing and dependent analysis.

### 6.3 Quiet-span suggestions

The detector measures audio level, not intent. Its proposed defaults are a threshold of -40 dBFS, a minimum run of 1500 ms, and 300 ms preserved handles on each side. The specified parameter ranges are threshold [-60,-20] dBFS, duration [500,5000] ms, and handles [100,1000] ms. A candidate shows both the measured quiet span and the proposed padded interior. A quiet word can still fall in a detected interval; a person must review it.

### 6.4 Repeated-take proposals and comparison

Transcript proposals use normalized word sequences and timestamps to find restarted phrases or repeated phrases within bounded windows. The implementation defines restart and repeat rules in `Analysis/RetakeProposer.cs`; proposals must be confirmed or adjusted by the owner before becoming take groups or cut candidates.

For confirmed takes, lexical comparison uses token-level Levenshtein distance. Similarity is `1 - distance / max(token counts)`; empty text is ineligible. The threshold for manually grouped takes is 0.85, comparing each take with up to three preceding takes in the same section. Proposal-confirmed groups use the creator's confirmation as grouping evidence and do not use the similarity threshold as a gate. Comparisons are pairwise, not transitive. Scores indicate text overlap, never semantic confidence or a preferred winner.

### 6.5 Timeline calculations

Authoritative ranges are integer source milliseconds using half-open intervals `[start,end)`. Each range must be positive and within source bounds. Removed ranges are normalized into a sorted, non-overlapping union before the application computes the complement as kept ranges. Touching removals are merged. The kept ranges remain in source order. Output offsets are cumulative durations of earlier kept ranges; removed source times have no output position.

## 7. Architecture and Implementation

### 7.1 Application stack

- **Language/runtime:** C# and .NET 10.
- **Web:** ASP.NET Core MVC, server-rendered Razor views, plain CSS, minimal vanilla JavaScript.
- **Data:** Entity Framework Core and Microsoft SQL Server. Local default is SQL Server Express; hosted mode uses Azure SQL.
- **Authentication:** ASP.NET Core Identity cookie sign-in and a Create account page (`/Account/Register`). Each account sees only its own projects. Registration is open on a local copy and closed on a hosted one unless `Account:AllowRegistration=true`.
- **Media:** separate FFmpeg/ffprobe processes.
- **Speech recognition:** separate whisper.cpp process plus local model.
- **Background work:** durable database-backed queue and hosted JobWorker.
- **Testing:** NUnit 4, Moq where real interfaces exist, and ASP.NET Core test hosting.

No SPA framework, mandatory Python service, message broker, vector database, paid API, or mandatory LLM is required by the current architecture.

### 7.2 Code areas

| Path | Responsibility |
|---|---|
| `src/RoughCut.Web/Controllers/` | MVC routes, request validation, view orchestration |
| `src/RoughCut.Web/Data/` | SQL entities, database access, ownership, write locks, cleanup lifecycle |
| `src/RoughCut.Web/Media/` | Import, format probes, normalization, private storage, setup and disk checks |
| `src/RoughCut.Web/Transcription/` | whisper output parsing, timestamps, transcript revisions and processing |
| `src/RoughCut.Web/Analysis/` | Quiet detection, lexical matching, take proposals and confirmed sections |
| `src/RoughCut.Web/Plans/` | Revisioned plans, range math, snapshots, approval and stale-state checks |
| `src/RoughCut.Web/Jobs/` | Queue, leases, process execution, progress, cancellation and recovery |
| `src/RoughCut.Web/Rendering/` | Approved range rendering, output checks and export packaging |
| `src/RoughCut.Web/Views/` | Razor UI for landing, demo, setup, projects, review and export |
| `src/RoughCut.Web/wwwroot/` | Public static UI assets and curated sample media; not private user uploads |
| `tests/RoughCut.Web.Tests/` | Unit, integration and end-to-end workflow tests |

### 7.3 Data lifecycle

A project belongs to one owner and refers to an uploaded original and a working source. Transcript revisions preserve edits and their relationship to source timing. Analysis runs record settings and candidates. Confirmed sections/takes provide the groups used for comparison. Plan revisions record manual ranges and candidate decisions. Approval stores the approver, timestamp, revision digest, and acknowledgements. Jobs and attempts record execution state and provenance. Exports point to the approved snapshot and are marked superseded after relevant edits. Deletion blocks access first and then removes sensitive payload and artifacts keeping the project row only until cleanup finishes, then deleting it too.

### 7.4 SQL Server write coordination

The accepted stack decision uses SQL Server instead of the earlier SQLite/xUnit proposal. EF Core migrations target SQL Server. The application uses a transaction-level application lock (`sp_getapplock`) to serialize writers, requires writes to run through guarded transactions, and configures a bounded row-lock wait. This preserves single-writer workflow assumptions around job claims, approval, and deletion. Tests use SQL Server databases and NUnit; the CI deployment workflow starts a disposable SQL Server service for its deployment-configuration checks.

### 7.5 Long-running jobs and native tools

Heavy work is persisted before tools start. The worker handles normalize, transcribe, analyze, and render jobs in the background. The architecture specifies one heavy job at a time, at most five queued per owner, a 900-second child-process bound, process-tree cancellation within five seconds, and capped per-job logs up to 1 MiB. These are configured technical contracts, not measured speed claims.

Executables are trusted configured paths or found in permitted absolute PATH folders; shell execution is disabled and arguments are passed as separate arguments. Output streams are drained asynchronously. Logs should not include transcript text, secrets, or media content. Cancellation, deletion, approval revocation, and worker generations fence publication so a late process cannot make a stale artifact current.

## 8. User Interface Design System

Cutlist's product interface follows the creative direction **“a small, honest instrument.”** It evokes a field recorder: an aluminium body, pale inset plates, a dark OLED monitor, and labelled keys. The recording remains the subject; controls should not visually overstate certainty.

- **Shared interface palette:** aluminium-grey body and pale plates; near-black display; warm white readout; restrained orange (`#ff5a1f`) reserved for the screen's primary approval, create-video, or download action; green for success and red for errors.
- **Typography:** Instrument Sans for interface copy; Doto for compact numerical readouts only; Literata for spoken excerpts. Fonts are self-hosted with license files.
- **Components:** inset plates, keys with visible press travel, dark monitor surfaces, state chips with a word plus an LED cue, proportional source strip, transcript and timeline drawers, and revision approval controls.
- **Motion:** subtle screen changes and key feedback; reduced-motion preferences remove travel, blinking, and large movement.
- **Accessibility intent:** visible focus, keyboard-operable controls, descriptive state text, readable contrast, and no meaning conveyed by color alone.

The landing page includes a separate Dimension theme/reel experiment. Its scroll position drives the reel using native page scrolling; it is distinct from the D5 Field Recorder visual language used by the owner workflow. See [`DESIGN.md`](../DESIGN.md) for detailed tokens, interaction behavior, and the recorded landing experiment decisions.

## 9. Public Sample and Media Provenance

The sample uses NASA Scientific Visualization Studio Artemis II interview footage featuring Dr. Kelsey Young. `sample.mp4` is a continuous excerpt from the source and retains its original audio. The sample workflow uses the continuous excerpt or one of five pre-rendered cuts. The clip reel shows nine cards: one repeated-take pair, lines said once, and a pause. The example deliberately illustrates that two lexically similar takes are not interchangeable: one passage names Artemis II and the other omits the name.

The demo does not splice or process uploads and does not save choices as an owner plan. The sample media documentation provides source links, exact source ranges, crop/encode details, transcript provenance, cut durations, and NASA credit. NASA does not endorse Cutlist. The sample README notes that whisper-generated subtitles are not verified by ear; do not treat sample transcript text as authoritative without checking the media notes.

## 10. Deployment and Operations

### 10.1 Owner-local default

The default deployment is owner-local and loopback-only. The application expects private local storage and SQL Server Express by default. It does not require a public account service. The Windows `setup.ps1` helps check or install prerequisites and can configure whisper paths as user secrets. Configure credentials through user secrets or host settings; never commit connection strings, seed passwords, or tokens.

### 10.2 Optional Azure hosting

Cloud hosting is opt-in; the current approved target is Azure for Students: Linux App Service (Free F1) with Azure SQL Database. `ADR-0003` narrowed the target to Azure and withdrew the earlier Render plan. Cloud configuration disables the local loopback-only gate and enables database migrations explicitly. A seed owner may be configured in host settings.

The supplied container installs Debian's FFmpeg package and runs as a non-root user with `/tmp/cutlist-data` private storage. The documented Azure App Service setup stores uploaded/export files on container-local temporary storage, which resets on restart. The documented cloud configuration disables background jobs because the hosted environment lacks the complete local worker toolchain and continuous polling could consume the free database allowance. Thus cloud hosting is not equivalent to the full owner-local processing workflow. Check [`docs/deploy.md`](deploy.md) and current cloud limits before relying on it.

### 10.3 Deployment workflow

The GitHub Actions workflow is manually dispatched. It creates a disposable SQL Server container, runs deployment configuration tests, publishes the MVC app, and deploys to Azure using repository secrets and variables. The workflow does not itself provision an Azure database or set production secrets. Operators must configure those separately. The deploy guide documents the required settings and verification path.

## 11. Dependencies and Licensing

The README maintains the versioned dependency inventory. Key external tools are installed separately: FFmpeg/ffprobe, whisper.cpp, and a Whisper model. NuGet dependencies include EF Core SQL Server, ASP.NET Core Identity, NUnit, Moq, and ASP.NET test packages. The precise effective FFmpeg license depends on the build: the Windows development build and Debian container package must not be described as universally LGPL-only. Review the inventory and the associated ADR before redistributing binaries or images. Frontend fonts and icons have their own licenses in the static asset tree.

Free-to-use tooling still has setup, disk, electricity, maintenance, and licensing costs. Model and executable downloads may require internet during installation; local processing after setup should not rely on a network service.

## 12. Testing, Verification, and Product Evaluation

### 12.1 Automated software tests

The NUnit suite covers areas including accounts and owner checks, SQL write coordination, project listing/import/deletion, private storage, media format/probing/normalization, transcript parsing and word timing, lexical matching, take proposals, sections, plan math and approval, job state/cancellation/recovery, rendering and export validation, setup checks, static asset delivery, and end-to-end workflows. Tests use fixtures and test hosting; some integration paths need SQL Server and local media tools.

A test suite can establish specific coded behavior under its fixtures. It does not by itself establish ASR quality on real creator footage, general camera compatibility, user satisfaction, or reduced editing time. Run commands and required local services are described in the README.

### 12.2 Required product evaluation

Before making usefulness claims, evaluate consented recordings with multiple speakers. Separate development recordings from held-out recordings. Include pauses, quiet words, near-duplicate takes with changed numbers or negation, and later corrections. Compare algorithm candidates with human labels and report counts plus pair precision and recall. Counterbalance manual and assisted tasks and report active editing time separately from background processing. Review source against exports for clipped words and critical omissions. Zero observed errors in a finite sample is not a universal safety guarantee.

The PRD contains a provisional time-saving target, but it is an assumption and not a measured result. Instructor approval, final course scoring details, and the evaluation study are not recorded as complete.

## 13. Risks and Limitations

| Risk or limitation | Why it matters | Current response or needed work |
|---|---|---|
| ASR misrecognizes speech or timing | Suggestions may be missed, misplaced, or misleading | Preserve source playback, mark uncertainty, retain manual mode, evaluate on consented footage |
| Lexical similarity masks changed meaning | One word such as “not” can reverse a claim | Keep suggestions pending, show difference hints, require human review |
| Quiet detector mistakes expression for dead air | A pause may carry meaning or emphasis | Show measured interval and settings; require review; never auto-remove |
| Media outside tested envelope | Unsupported codecs or HDR may fail or produce bad output | Probe actual properties and refuse unsupported input explicitly |
| Native tool failure, timeout, or cancellation | Partial files or stale work could appear successful | Persist jobs, cap execution, fence publication, validate complete output |
| Local storage loss or full disk | Upload, working copy, or export may fail | Check reserve space, use private staging, disclose failure and allow recovery where possible |
| Cloud ephemeral storage | Azure temporary files reset on restart | Cloud jobs disabled in documented free setup; do not promise persistent media there |
| Product value unproven | Workflow may not reduce creator effort | Conduct real workflow and usability evaluation before promoting savings |
| Licensing changes/build variation | FFmpeg and model terms depend on exact source/build | Keep provenance inventory current; review before redistribution |

## 14. Project History and Recorded Decisions

The repository began with an unrelated campaign/marketing automation direction. That direction was superseded by the raw-takes-to-approved-rough-cut workflow; it remains in the research archive and is not Cutlist's current product scope.

- **DEC-001 / ADR-0001 (proposed):** local processing and review-first approval. The principles describe product intent, but the ADR remains marked Proposed; implementation status is tracked in the current README and code.
- **DEC-002 / ADR-0002 (accepted, scoped):** explicit opt-in cloud mode may override owner-local networking/storage defaults. The original ADR mentions Render as an option, but later ADR-0003 withdraws Render; Azure is the current hosting target.
- **DEC-003 / ADR-0003 (accepted):** C#/.NET MVC, Microsoft SQL Server, NUnit and Moq; one language; SQL Server write serialization; Azure for Students as hosting target.
- **DEC-004 (accepted):** broaden import to a tested camera/phone list while preserving the original and normalizing eligible non-canonical files into private working copies.

The decision ledger is append-only. Do not silently rewrite history when changing these choices; supersede accepted decisions with a new decision record. The product specifications remain drafts and should not be described as instructor-approved requirements.

## 15. Research Background

The research record explored local raw-footage editing as well as other marketing automation directions. It reviewed existing tools and documented alternatives, licensing, technical spikes, and evidence limits. Vendor capability pages show that related features exist; they do not establish competitor quality, unmet demand, or Cutlist's differentiation. No competitor account was tested hands-on, and no willingness-to-switch or willingness-to-pay study was completed.

The project chose Cutlist because a bounded rough-cut workflow could be explored with owned code for state transitions, data constraints, review, approval, job recovery, and media packaging. It does not claim a novel editor or proven market need. See [`research/2026-11-16-rough-cut-local-automation.md`](../research/2026-11-16-rough-cut-local-automation.md) and the archived [`marketing automation directions`](../research/2026-11-16-marketing-automation-directions.md) for original source records.

## 16. Running the Project

From the repository root on Windows:

```powershell
.\setup.ps1

dotnet test RoughCut.slnx

dotnet run --project src/RoughCut.Web
```

The setup script checks or installs prerequisites; inspect it before use if you need check-only behavior. Configure SQL Server through `ConnectionStrings:RoughCut` if the default local `.\SQLEXPRESS` instance is not used. FFmpeg and ffprobe must be available. Automatic transcription also needs configured whisper.cpp and a local model; the README documents `WHISPER_CLI`, `WHISPER_MODEL`, and user-secrets configuration. Create the first owner using the app's `create-owner` command. Never put secrets in tracked files.

The full test suite may need SQL Server, FFmpeg, ffprobe, whisper.cpp, the model, and network access for setup. A failure caused by missing prerequisites is not a passing test result. Use README instructions for current exact dependencies and routes.

## 17. Source-of-Truth Map

This guide is a consolidated orientation document. The original canonical documents retain detailed requirements and implementation records:

| Topic | Primary source |
|---|---|
| Quick start, current feature status, screenshots, route examples and dependency versions | [README](../README.md) |
| Product intent, users, feature priorities, stories and behavioral rules | [PRD](prd.md) |
| Request mechanics, media limits, security, persisted records, calculations and acceptance checks | [FRD](frd.md) |
| Visual tokens, layout, components, motion and interaction design | [Design system](../DESIGN.md) |
| Intake, evidence boundary and open context | [Context](context.md) |
| Recorded identifiers, decisions and unresolved items | [Decision ledger](decision-ledger.md) |
| Architecture/deployment trade-offs | [ADR index](adr/index.md) and [ADR records](adr/README.md) |
| Azure deployment settings and operational caveats | [Deployment guide](deploy.md) |
| Document ownership and verification workflow | [Documentation index](index.md) and [workflow](documentation-workflow.md) |
| Research sources, alternatives, evidence and licensing notes | [Local automation research](../research/2026-11-16-rough-cut-local-automation.md) |
| Historical marketing automation exploration | [Marketing automation research](../research/2026-11-16-marketing-automation-directions.md) |
| Public NASA sample provenance, source timecodes, cuts and credit | [Sample media notes](../src/RoughCut.Web/wwwroot/media/sample/README.md) |

When an implementation question arises, inspect the current code and tests; requirements and designs do not prove that a feature works. When an implementation or a source document changes, update this guide only if the consolidated account would otherwise become materially misleading. Preserve draft status, assumptions, and evidence boundaries.

