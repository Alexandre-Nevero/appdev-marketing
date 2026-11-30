# Product

<!-- impeccable:product-schema 1 -->

Design context for frontend work. The [PRD](docs/prd.md) and [FRD](docs/frd.md) remain the only build specifications; when this file and them disagree, they win.

## Platform

web

## Stack

ASP.NET Core MVC on .NET 10 LTS with server-rendered Razor views, plain CSS and minimal vanilla JavaScript. The `dotnet new mvc` template's Bootstrap and jQuery are removed. No SPA framework, Blazor or component library. User choice, 2026-11-22.

The frontend team owns Razor views, layouts, CSS, JavaScript and view models. Another developer owns the backend: EF Core and SQLite, the job queue and worker, FFmpeg and whisper.cpp integration, Identity, and the transcript, plan and approval services. Controllers are the shared seam; frontend stubs return fixture view models until backend services replace them.

## Users

Primary: one creator editing their own consented, English talking-head recording. They recorded several attempts at the same point and need to find complete takes, compare them, keep what they meant to say, and get an approved rough cut. They want a usable rough cut, not a finished edit.

Secondary: the instructor evaluating the project, checking MVC separation, persisted workflow, validation, background processing and reproducible tests.

Both audiences use the same five screens. Where their needs differ, the creator comes first, and the first screen a new user sees speaks to creators (user, 2026-11-23).

Not initial users: podcast teams, multi-camera editors, multilingual interviewers, agencies sharing live timelines, autonomous publishing.

## Product Purpose

Turn one raw recording into a reviewable edit plan and an approved rough cut without paid APIs. The creator makes fewer searching and comparison decisions. The app never decides what the speaker meant. Success means less active editing time than manual selection, zero unapproved removals, and no critical meaning distortions in reviewed exports.

## Positioning

Local preparation with inspectable suggestions, original-source playback, and approval bound to one exact plan revision. Suggestions show their measured reason and settings; nothing is removed until the creator explicitly approves. It does not claim to be a novel editor or to guarantee meaning preservation.

## Operating Context

- Runs on the owner's own computer, loopback only, in a desktop browser. No public deployment.
- No marketing or landing site is planned. The brand lives in the app's own screens (user, 2026-11-23).
- One-time setup installs FFmpeg, whisper.cpp and a local model. After setup the full workflow works offline.
- Input is one MP4 inside a narrow format envelope (FRD §5.2, `Q:input`). Unsupported files are rejected visibly, never silently converted.
- Transcription, analysis and rendering run as durable background jobs. Users leave and return; jobs survive browser disconnects.
- Flow: import, inspect, transcribe and detect candidates, confirm takes, compare suggestions, edit plan, approve exact revision, render, preview, download.
- Graded team project for COMP 019. Instructor approval of this product direction, deadline and rubric are still unknown.

## Capabilities and Constraints

- Five screens: Setup/sign-in, Projects/import, Source review, Cut-plan review, Jobs/export (PRD §6.1). Each has required non-happy states.
- State vocabularies come from the FRD and must be shown as-is: upload `uploading/validating/ready/rejected`; transcription `unavailable/queued/running/ready/failed`; approval `draft/approved/revoked`; jobs `queued/running/cancel_requested/cancelled/succeeded/failed`; project `active/deleting/deleted/cleanup_failed`.
- User-facing error text comes from FRD §3 (`ERR-001` to `ERR-010`). Never show command lines, file paths or native traces.
- Suggestions are pending, kept or removed. Bulk actions may keep suggestions, never approve all removals. No automatic best-take selection.
- Progress shows real stages and observed processed duration, otherwise indeterminate. Never invented percentages.
- Browser scrubbing is approximate; approved numeric ranges and the rendered preview are the timing authority. No waveform editor or polished timeline is required.
- Captions export (SRT) is deferred. LLM review, autopublishing and synthetic speech are out of scope.
- New creators can try a labelled, interactive take comparison before importing (user, 2026-11-23; onboarding in PRD §6.3). No walkthrough recording exists.
- Working product name is "Cutlist" (chosen 2026-11-22; trademark and domain unchecked). The app uses the orange cut mark in `src/RoughCut.Web/wwwroot/favicon.svg`. `assets/icon.svg` is an obsolete placeholder from an earlier proposal.

## Brand Commitments

Chosen by the user on 2026-11-22 after a SuperMe advisor round (Matthew Scott, Eli Myers, Aleksandra Rasic, Ryan Vanderbilt, Guilherme Maueler) and three moodboards in `.impeccable/mocks/brand/`.

The name, promise and voice stayed through D4 Workspace and Wayfinding. After the beginner walkthrough, the user chose Friendly steps: a guided flow using familiar consumer-app controls, with Anim8, Keeby and Clucky as references. First-visit handwritten hints are in scope; mascots are not. See [DESIGN.md](DESIGN.md).

- Promise: "See every cut before it happens."
- Privacy appears as plain facts at import and export (where files live, what new file is created, that the original is unchanged), never as reassurance theatre.
- Voice is plain, exact and quiet. It names times, files and states: "Kept. The pause stays in your cut." Keeping something is never framed as a mistake.
- Keep and Remove always carry equal weight; approval is the strongest action on its screen.
- Never use "AI magic" copy, confidence scores, sparkles, confetti, streaks, badges or mascots.
- The look must not be generic, AI-made or plain (user, 2026-11-23).
- Never use purple or indigo glow gradients on near-black (`#000`, `#0a0a0a`), floating glassmorphism pills, generic three-column icon-in-box feature grids, Inter as the only typeface, em dashes in UI copy, or fabricated testimonials, client logos or metrics (user, 2026-11-23).

## Evidence on Hand

- Product reasoning, competitors and tool limits: [research/2026-11-16-rough-cut-local-automation.md](research/2026-11-16-rough-cut-local-automation.md).
- No real recordings, user study, active-time measurement, ASR accuracy result, screenshots or testimonials exist, and none can be supplied before the mockup round (user, 2026-11-23). Do not fabricate them in UI copy, fixtures or demos; label sample data as sample.

## Product Principles

1. Keep by default. A suggestion is a question, not permission to cut.
2. Original source playback is the authority. Transcript text and similarity scores are hints with visible uncertainty, never a safety percentage.
3. Approval is a deliberate, separate act on one exact revision. Any later edit visibly revokes it.
4. Honest status. Failed, partial, cancelled, stale or superseded work never looks complete or current.
5. Manual review always works when transcription or detection fails.

## Accessibility & Inclusion

Keyboard-operable controls, readable timecodes, visible pending/kept/removed states, no color-only warnings, and transcript or caption text when available (PRD §6.4). No formal conformance standard has been specified.
