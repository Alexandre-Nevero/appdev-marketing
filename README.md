# Raw-Takes Rough-Cut Assistant

Turn one talking-head recording into a reviewable edit plan and approved rough cut. Local transcription and candidate discovery assist the creator; original speech and human approval remain in control.

**Status:** research and draft specifications only. No application exists yet; no .NET build, ASR accuracy result, or user-study result is claimed.

- Start with the [CEF index](docs/index.md); build specs are [PRD](docs/prd.md) and [FRD](docs/frd.md).
- [Research](research/2026-11-16-rough-cut-local-automation.md) covers free/OSS options, competitors, limitations and the limited FFmpeg spike.

Proposed stack: C# ASP.NET Core MVC, SQLite, a durable local worker, separately installed whisper.cpp and FFmpeg. No mandatory cloud/API subscription; setup, hardware, storage and licensing still matter.

Initial format is intentionally narrow. No claim of guaranteed meaning preservation, professional finishing or universal phone-video support. The original campaign-forensics proposal is no longer the selected product direction.

Product specifications are limited to PRD and FRD. Technical constraints and acceptance checks are included in FRD. CEF scaffolding remains: index, context, decision records, documentation workflow, agent guidance, hooks and issue templates. No pitch or expanded specification suite. Local CEF factory and scratch files remain ignored.
