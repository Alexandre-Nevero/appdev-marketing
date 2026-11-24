---
team_size: 4
mode: team
build_type: graded
time_budget: unknown
judged: true
computes_numbers: true
exposed_surface: true
outlives_demo: false
selection_mode: lean-user-selected
---
# Context — Raw-Takes Rough-Cut Assistant

## 1. Scope and Documentation Profile

The requester selected a raw-takes-to-approved-rough-cut assistant, using C# and .NET MVC with freely usable automation where practical. The earlier campaign-forensics proposal is no longer the product direction.

**User-selected lean CEF profile:** keep framework navigation, context, decision records, agent guidance, hooks and issue templates. Keep **PRD and FRD as the only build specifications**. Architecture, data, security, calculations and acceptance checks live inside FRD, not separate generated specs. No pitch kit. No BUILD or phase-task ledger is generated during this documentation-only stage; add execution tracking only when requested.

This overrides the factory's default expanded document selection. The private `cef/` factory remains installed and ignored; it is not the shared product documentation.

## 2. Confirmed Inputs and Unknowns

- Confirmed: selected workflow, C#/MVC constraint, preference for free/OSS tools, human approval and original speech.
- [assumption] Four contributors, inferred from the original author list; roles and availability unknown.
- [assumption] ASP.NET Core MVC and owner-local operation are acceptable; instructor confirmation pending.
- The supplied COMP 019 midterm reviewer discusses Scrum, C#, .NET, Git and MVC, including ASP.NET Core MVC. It is not the final-project rubric or approval of the pivot.
- Deadline, final assessment format/weights, required deployment, evaluation participants and consented dataset remain unknown. Numeric technical limits are proposals owned by FRD §5.

## 3. Evidence and Delivery Boundaries

The initial documentation stage distinguished source claims, proposed design, and a limited synthetic FFmpeg result. No real-footage ASR result or usability study is claimed. [Research record](../research/2026-11-16-rough-cut-local-automation.md).

Commits and pushes require an explicit user request. No public deployment, repository visibility change or GitHub board synchronization is authorized. Previously requested collaborator invitations still require exact GitHub usernames; never infer private-access identities from display names.

The Development-only `DemoImportController` accepts `POST /Projects/Import`. It checks title, consent, the `.mp4` name and the size cap, then discards the file. The receipt says the file was not processed and links to a sample review. The row lasts until restart. The demo does not probe, hash or keep the media. Production returns 404 until the real import replaces this controller and its `DemoImports` registration.

## 4. Frontend screens and backend seams

- **Built:** Friendly steps covers the five PRD §6.1 Razor views under `src/RoughCut.Web/Views`: Projects, Source review, Cut plan, Jobs/export and Setup. `Timeline.Kept` implements the FRD §6.1 calculation; `TimelineTests` cover the reference fixture, overlap union and bounds.
- **Development fixtures:** `/preview/{projects,source,plan,export,setup}` accept example states. Review decisions travel in the URL, for example `?d1=t2&d3=removed`. `/preview/export` without an explicit fixture state shows the approval prerequisite; `?state=ready` shows an example result. Fixtures live in `Controllers/PreviewSamples.cs`.
- **Approval seam:** the Development POST checks the current sample choices and human acknowledgements before showing the approved preview. It is not an approval store. The real backend must bind an authenticated approval to an immutable digest, verify that it is still current when rendering, and supply private media URLs (FRD F-005 and F-006).
- **Browser evidence:** the guided sample flow ran at 1440×900 desktop and 390×844 touch, including the real file picker, consent, all four example decisions, playback, approval, download and recovery. The MP4 is a silent timecode clip (`wwwroot/sandbox/img/d4-scrub.mp4`), not a processed upload. No real-media timing or transcription result is claimed.
- **Sandbox:** `/_design-sandbox` keeps D1 to D4 as an archive of earlier explorations; the product screens no longer link to it.
- **Next:** verify seeking and timing against real ownership-checked source playback once the backend serves it. The PRD and FRD remain the only build specifications.
