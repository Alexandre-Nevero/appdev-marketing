---
team_size: 4
mode: team
build_type: graded
time_budget: showcase 2026-12-19
judged: true
computes_numbers: true
exposed_surface: true
outlives_demo: false
selection_mode: lean-user-selected
---
# Context — Raw-Takes Rough-Cut Assistant

## 1. Scope and Documentation Profile

The requester selected a raw-takes-to-approved-rough-cut assistant, using C# and .NET MVC with freely usable automation where practical. The earlier campaign-forensics proposal is no longer the product direction.

**User-selected lean CEF profile:** keep framework navigation, context, decision records, agent guidance and issue templates. Keep **PRD and FRD as the only build specifications**. Architecture, data, security, calculations and acceptance checks live inside FRD, not separate generated specs. No pitch kit. No BUILD or phase-task ledger is generated during this documentation-only stage; add execution tracking only when requested.

This overrides the factory's default expanded document selection. The private `cef/` factory remains installed and ignored; it is not the shared product documentation.

## 2. Confirmed Inputs and Unknowns

- Confirmed: selected workflow, C#/MVC constraint, preference for free/OSS tools, human approval and original speech.
- Four contributors; team roles are recorded in the course documentation.
- Confirmed by the COMP 019 final project guidelines: a C# ASP.NET Core MVC app, and localhost deployment is allowed.
- The supplied COMP 019 midterm reviewer discusses Scrum, C#, .NET, Git and MVC, including ASP.NET Core MVC. It is not the final-project rubric or approval of the pivot.
- The final showcase is Saturday 2026-12-19: booth style in the computer laboratory, run on localhost, no slides. The grade is 70% web application and 30% documentation, scored with the COMP 019 final project rubric ([guidelines](references/COMP019-Final-Project-Guidelines.pdf), [rubric](references/COMP019-Final-Project-Grading-Rubric.pdf)).
- Evaluation participants and a consented dataset remain unknown. Numeric technical limits are proposals owned by FRD §5.

## 3. Evidence and Delivery Boundaries

The initial documentation stage distinguished source claims, proposed design, and a limited synthetic FFmpeg result. No real-footage ASR result or usability study is claimed. [Research record](../research/2026-11-16-rough-cut-local-automation.md).

Commits and pushes require an explicit user request. The GitHub repository is public. Hosting is opt-in ([ADR-0002](adr/ADR-0002-opt-in-cloud-hosting.md), [deploy](deploy.md)). No GitHub board synchronization is authorized. Previously requested collaborator invitations still require exact GitHub usernames; never infer private-access identities from display names.

`POST /Projects/Import` (`ProjectsController`, signed-in owner) is the real import: it checks title, consent and the 1 GiB cap, probes and hashes the file, and keeps the original in private storage (FRD F-001). The public `/demo` uses labelled sample media and accepts no uploads.

## 4. Frontend screens and backend seams

- **Built:** the D5 Field Recorder design ([DESIGN.md](../DESIGN.md)) covers the five PRD §6.1 Razor views under `src/RoughCut.Web/Views`: Projects, Source review, Cut plan, Jobs/export and Setup. `Timeline.Kept` implements the FRD §6.1 calculation; `TimelineTests` cover the reference fixture, overlap union and bounds.
- **Development fixtures:** `/preview/{projects,source,plan,export,setup}` accept example states. Review decisions travel in the URL, for example `?d1=t2&d3=removed`. `/preview/export` without an explicit fixture state shows the approval prerequisite; `?state=ready` shows an example result. Fixtures live in `Controllers/PreviewSamples.cs`.
- **Approval:** the `/preview/plan` and `/demo/plan` POSTs check the sample choices and acknowledgements and store nothing. Owner projects approve through `POST /Projects/{id}/Plan`, which binds the approval to the plan's snapshot digest (`Plans/PlanService`); rendering rechecks it, and media is served only through owner-checked routes (FRD F-005 and F-006).
- **Browser evidence (earlier fixture build, before the NASA sample):** the guided sample flow ran at 1440×900 desktop and 390×844 touch, including the real file picker, consent, all four example decisions, playback, approval, download and recovery. The MP4 is a silent timecode clip (`wwwroot/sandbox/img/d4-scrub.mp4`), not a processed upload. No real-media timing or transcription result is claimed.
- **Sandbox:** `/_design-sandbox` keeps D1 to D4 as an archive of earlier explorations; the product screens no longer link to it.
- **Next:** verify seeking and timing on real footage through owner source playback (`GET /Projects/{id}/source`). The PRD and FRD remain the only build specifications.
