# RoughCut Assistant: local automation research

Checked November 16, 2026. Research input for the CEF intake, PRD, and FRD. Capability claims below are distinct from runtime evidence.

## 1. Decision summary

Use a C# ASP.NET Core MVC application with a local database, private files, and one durable background worker. Invoke separately installed **whisper.cpp** and **FFmpeg/ffprobe** through bounded child processes. No mandatory cloud API, paid account, subscription, GPU, Python service, or local generative model.

The product generates **reviewable cut suggestions**, not a guarantee of preserved meaning. Retained speech remains the original recording. Keep source order, keep all material initially, and require approval of the exact edit revision before rendering a downloadable cut.

Whisper supplies local speech recognition. Deterministic rules supply low-volume intervals, possible repeated-take groups, range checks, and timeline mapping. Human listening supplies the final editorial decision. A local LLM is deferred unless it adds measurable value beyond that baseline.

Recommended initial format: one adult speaker recording short English instructional/product-explanation takes in a quiet room; one complete point per take, with deliberate pauses. This is a proposed test envelope, not a claim that the tools require this format.

## 2. Free means no mandatory service bill

- After installation and model download, the required workflow must run with outbound networking disabled.
- Local compute, electricity, disk, setup, maintenance, and dependency-compliance work still have costs.
- Hosted free tiers are not the foundation: quotas, credits, payment-card requirements, and availability can change.
- Model downloads are explicit setup actions with source, version, size, license, and checksum records. Never download arbitrary models supplied by an upload or silently fall back to cloud processing.
- Do not introduce a workflow engine, vector database, separate Python backend, or LLM to do work already covered by the framework and local executables.

## 3. Components and alternatives

| Component | Research finding | Proposed use |
| --- | --- | --- |
| whisper.cpp | Local inference; CPU and Apple Silicon support; MIT; word timing explicitly experimental. Stable 1.9.5 found in official release records and installed locally. [R01] | Primary ASR executable; segment-level navigation, not unattended word-level cutting |
| OpenAI Whisper weights | Official project licenses code and weights under MIT; multilingual models available. The model card warns about hallucinations, repetitions, and uneven language performance. [R02] | Start with multilingual base; small only after a measured accuracy/resource comparison |
| Whisper.net | MIT .NET wrapper with native runtime packages; stable 1.9.1 found in official records. [R03] | Alternative if in-process integration demonstrably simplifies deployment; not an additional mandatory dependency |
| faster-whisper / WhisperX | Local options with Python/native dependencies; WhisperX adds language-specific alignment with documented limitations. [R04] | Deferred; not needed for the chosen single-process integration boundary |
| FFmpeg / ffprobe | Probe, extract, detect low-volume spans, decode, trim, concatenate, and encode locally. Exact build license depends on enabled components. [R05] | Primary media tools; matching audio/video source ranges and normalized output |
| Auto-Editor | Already automates loudness-based edits and timeline exports; source and released-binary licensing/feature conditions differ. [R06] | Comparison baseline, not a required runtime or copied implementation |
| LosslessCut | Existing segment-based local editing reference; keyframe/stream-copy limits differ from exact re-encoded cuts. [R07] | Manual workflow comparison; not bundled |
| ASP.NET Core / EF Core SQLite | Built-in hosted services and local identity support; SQLite lacks native database-generated concurrency tokens. [R08] | One web app, one worker, application-managed revision/concurrency fields |
| Optional Ollama | Local inference runtime; runtime license does not establish downloaded model rights. [R09] | Deferred. Baseline must work with it absent |

CLI integration is a parent decision: it reuses existing executables, isolates native crashes and cancellation, and avoids requiring a second language service. This is not proof it will outperform a managed wrapper.

## 4. What can be automated

**Required proposal:** upload validation; technical probing; working-audio extraction; transcription; timestamped navigation; low-volume candidate detection; lexical repeat suggestions within confirmed sections; boundary validation; proposed source-ordered plan; pending/keep/remove review states; approval invalidation; preview rendering; final export; source-to-output manifest; progress, cancellation, retries, and cleanup.

**Human-owned:** confirming take boundaries and sections; choosing which repeated take expresses the intended point; deciding whether a pause matters; resolving transcript errors; listening to source context; approving the exact proposed output; judging clarity and meaning.

**Deferred:** best-take scoring, semantic equivalence certification, filler-word microcuts, speech generation, speaker cloning, B-roll, background music, autonomous publishing, multi-speaker editing, translation, and arbitrary montage reordering.

## 5. Why safety cannot be reduced to a score

Whisper's model card describes hallucinations and repetition; a plausible transcript is not authoritative audio evidence. [R02]

The PAWS primary paper demonstrates that word overlap can be high for sentences with different meanings. A lexical similarity score must be called lexical similarity, never semantic confidence. [R10]

Examples requiring explicit review include:

- “Use this every day” versus “Do not use this every day.”
- “This costs fifteen pesos” versus “Correction, this costs fifty pesos.”
- “This works” versus “This works only if the surface is dry.”
- A later correction changing a claim in an earlier take.
- Similarity chains where A resembles B and B resembles C, but A and C differ.
- Quiet speech mistaken for silence, breaths cut too tightly, and transcript timestamps drifting from sound.

Preserve protected words, numbers, units, and order in comparison input. Flags are incomplete lexical heuristics. An unflagged candidate is not safe by implication. Default to keeping uncertain material; show why a suggestion exists and how to hear surrounding context.

## 6. Media and process boundaries

- Re-encode arbitrary approved cut points; do not claim frame-accurate stream-copy cuts. FFmpeg documents seeking/keyframe limitations. [R05]
- Trim corresponding video and audio ranges, reset timestamps, then concatenate paired segments. Manifest intervals use integer source milliseconds with half-open bounds.
- Initial support should be a bounded H.264/AAC MP4 envelope, constant frame rate, one video/audio stream, and explicit rejection of unsupported files. Variable-frame-rate phone recordings need their own validated normalization path before being called supported.
- Transcript timing is approximate. Require playable previews and adjustable boundaries; no automatic word-level edits.
- Generate source-preserving SRT only after mapping cues into output time; otherwise omit subtitles explicitly. Do not copy source subtitles unchanged into a shortened video.
- Use trusted executable paths, separate argument values, no shell interpolation, server-generated file paths, bounded logs, timeouts, process-tree cancellation, and per-job work directories. [R11]
- Preserve originals; render temporary outputs; validate decode/probe before atomic publication; never infer success from exit code alone.

## 7. Runtime evidence actually collected

Reference host: ARM64 with 16 GiB RAM. `ffmpeg` 9.0.2 and `whisper-cli` 1.9.5 were present. The FFmpeg build flags include `--enable-gpl` and `--enable-libx264`. `dotnet` was not found on PATH. No application or ASR model inference was run.

Synthetic FFmpeg spike: generated a six-second 640×360, 30 fps H.264/AAC clip, kept source intervals 0–1.5 and 3.5–6.0 seconds, re-encoded and concatenated matching audio/video. ffprobe reported **4.000000 seconds**, **120 video frames**, H.264 video, and AAC audio. Full null-output decoding completed without reported errors.

This establishes one installed toolchain's synthetic trim/concat path. It does not establish speech-boundary quality, actual camera support, measured A/V synchronization, ASR accuracy, application integration, performance on longer files, or deployment on teammates' machines. Temporary files are disposable, not canonical evidence. Repeat the spike when implementation begins.

## 8. Licensing and security findings

FFmpeg may be LGPL or GPL depending on build configuration and dependencies. Invoking a separately installed executable is different from bundling one, but is not a blanket exemption from licensing obligations. Keep exact build notices and obtain a distribution-specific review before packaging binaries. [R05]

Auto-Editor is not evidence that every automation feature or release binary is unrestricted. Its current repository distinguishes source, application assets, bundled dependencies, and feature conditions. Prefer using FFmpeg directly for this narrow workflow. [R06]

Whisper code/weights and whisper.cpp source have permissive licenses; record model conversion provenance and exact artifacts. A GitHub advisory affecting old whisper.cpp versions through 1.6.2 was fixed in 1.7.0; the inspected 1.9.5 is newer than that specific fix. This is not a complete vulnerability audit or a claim that a current version is vulnerability-free. [R12]

No third-party recordings, voices, or model files were downloaded during this research. A production media upload remains untrusted input to native parsers; resource limits, dependency patching, and least-privilege processes are required.

## 9. Evaluation recommendation

Separate candidate detection, editorial judgment, timeline correctness, and workflow usefulness. Use a small consented, hand-labeled dataset with disjoint development and held-out speakers/recordings. Include negations, conditionals, numbers, later corrections, repeated correct takes, near-repeats that mean different things, low-volume speech, and meaningful pauses.

Measure accepted-candidate precision/recall, clipped words, protected-information loss in final human-reviewed exports, active editing time, accepted rough cuts, render failures, duration mapping, synchronization, and memory/disk use. Thresholds in the product documents are proposed gates, not results. Zero observed distortions on a small set is not a semantic guarantee.

Future tests must fail for plausible mutations: pending treated as approved; stale revision rendered; milliseconds interpreted as seconds; padding removed; negation dropped during matching; latest take auto-selected; audio and video trimmed differently; duplicate job completed twice; a cancelled job exposing a partial file.

## 10. Primary sources

- **R01:** https://github.com/ggml-org/whisper.cpp ; https://github.com/ggml-org/whisper.cpp/releases ; https://github.com/ggml-org/whisper.cpp/blob/master/models/README.md
- **R02:** https://github.com/openai/whisper ; https://raw.githubusercontent.com/openai/whisper/main/model-card.md
- **R03:** https://github.com/sandrohanea/whisper.net ; https://github.com/sandrohanea/whisper.net/releases
- **R04:** https://github.com/SYSTRAN/faster-whisper ; https://github.com/m-bain/whisperX
- **R05:** https://ffmpeg.org/ffmpeg.html ; https://ffmpeg.org/ffmpeg-filters.html ; https://ffmpeg.org/ffprobe.html ; https://ffmpeg.org/legal.html
- **R06:** https://github.com/WyattBlue/auto-editor ; https://github.com/WyattBlue/auto-editor/blob/master/LICENSE
- **R07:** https://github.com/mifi/lossless-cut ; https://losslesscut.app/docs/features
- **R08:** https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-10.0 ; https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity?view=aspnetcore-10.0 ; https://learn.microsoft.com/en-us/ef/core/providers/sqlite/limitations ; https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core
- **R09:** https://github.com/ollama/ollama
- **R10:** https://aclanthology.org/N19-1131/
- **R11:** https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.processstartinfo ; https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.processstartinfo.argumentlist
- **R12:** https://github.com/advisories/GHSA-v488-xqq5-cf9f

The earlier [opportunity research](2026-11-16-marketing-automation-directions.md) remains background, not the current product scope. User-selected direction takes precedence over its earlier recommendation.

## 11. Documentation-stage decisions and course evidence

The supplied Google document was accessible as a text export on 2026-11-16. It is a COMP 019 midterm reviewer covering Scrum, C#, .NET, Git and MVC; it specifically lists ASP.NET Core MVC among examples. It is not evidence of the final project's rubric, deadline, deployment requirements or approval of the pivot. The complete export is owner-local scratch, not redistributed course material. Source: https://docs.google.com/document/d/12SseQZnUzLoUI74zz1__nuJ94Rp3CmeN9kChTmscxQM/edit

The draft specifications choose CLI-based whisper.cpp over adding Whisper.net initially. This reuses installed tools; it is a simplicity decision, not an accuracy benchmark. Whisper.net remains a credible alternative, and neither path has been integrated into an MVC application here.

**Automation boundary by cost:** probe, extraction, low-volume detection, transcript navigation, lexical comparison, cut-list validation, queued rendering, manifests, retries and cleanup can all be local. This removes mandatory API subscriptions, not computer/storage/electricity/setup costs. Models and executable updates are deliberate setup steps. No hosted free-tier quota, cloud orchestration platform or LLM is needed for the proposed baseline.

**Free quality improvements to test before more dependencies:** complete-take recording guidance; confirmed sections; visible source context; preserving edit handles; integer source timelines; exact-revision approval; deterministic overlap normalization; cached model/files; explicit retry and cancellation. These are proposed design choices, not measured improvements. A local LLM, forced aligner, separate VAD, GPU and professional timeline export are not necessary to test the central hypothesis.

**Build-order decision:** first prove real media mapping and local transcription on consented footage, then build the MVC workflow. A synthetic four-second render alone cannot justify proceeding as if editing quality were solved. If review is slower than manual cutting, remove automation rather than hide it behind more generation.
