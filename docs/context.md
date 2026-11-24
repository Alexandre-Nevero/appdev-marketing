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

A Development-only demo import (`src/RoughCut.Web/Controllers/DemoImportController.cs`, registered in `Program.cs`) accepts the Projects form at `POST /Projects/Import`. It checks the title, consent and `.mp4` name, discards the file, and lists a "Ready" sample row in memory until restart; it does not store, hash or probe anything. Each demo row's "Open review" goes to the sandbox Review at `/_design-sandbox/d4/review`, which shows sample content, not the imported file. In Production the route returns 404. The backend's streamed import replaces it: delete the controller, `DemoImports` and its registration, and restore `ProjectsController.Index`. A Projects row shows "Open review" whenever `ProjectSummary.ReviewUrl` is set; the backend sets it to the real Source review route for ready projects.

## 4. D4 Review interaction handoff

- **Built in the Development-only sandbox:** On wide desktop `/_design-sandbox/d4/review`, scroll down anywhere on the page to move forward in the source, and up to move backward. The page fits the viewport with no page scrollbar; hold Alt while scrolling to scroll a panel normally. Scroll scrubbing pauses playback and holds the last frame. The frame, [ArtCraft](https://getartcraft.com/)-inspired ruler timecode, and timeline playhead share the same source clock; Planned view maps that position onto the cut timeline. Play/Pause is separate. Scrubbing does not change decisions or approval. Mobile navigation and its sample-only player are unchanged.
- **Fixture and evidence:** `src/RoughCut.Web/wwwroot/sandbox/img/d4-scrub.mp4` is a locally generated, silent H.264 test clip with burned-in timecode. Its 09:12.0 duration matches the sample plan. Chromium verified changed decoded frames, frame hold, keyboard seeking, Play/Pause, A/B return, exact approval handoff, and unchanged mobile navigation. The 18 sandbox tests passed.
- **Phone tabs (375px pass):** On phones, Projects, D4 First, Review and Approve each show one pane at a time from a bottom tab bar that follows the WAI-ARIA tabs pattern (Left/Right, Home/End, one tab in the Tab order). Chromium at 375px verified keyboard switching on all four bars, no page scroll, no horizontal overflow, content inside its panel, and 44px tap targets; the "Projects" link in the app bar gets its 44px from an invisible hit area. Wide desktop First and Approve still show every pane. The 29 tests passed.
- **Next:** When the backend provides ownership-checked source playback, verify seeking and timing with that source before moving this interaction out of the sandbox. The PRD and FRD remain the only build specifications.
