<p align="center">
  <img src="src/RoughCut.Web/wwwroot/media/brand/cutlist-mark.webp" width="112" height="112" alt="Cutlist mark">
</p>

<h1 align="center">Cutlist</h1>

<p align="center">
  <b>Raw-Takes Rough-Cut Assistant</b><br>
  See every cut before it happens. Turn one talking-head recording into a reviewable edit plan and an approved rough cut on your own computer.
</p>

<p align="center">
  <img alt="Runtime: .NET 10" src="https://img.shields.io/badge/Runtime-.NET%2010-1d1d1f?logo=dotnet&amp;logoColor=white">
  <img alt="Web: ASP.NET Core MVC" src="https://img.shields.io/badge/Web-ASP.NET%20Core%20MVC-c2410c?logo=dotnet&amp;logoColor=white">
  <img alt="UI: Razor and Plain CSS" src="https://img.shields.io/badge/UI-Razor%20%2B%20Plain%20CSS-c2410c">
  <img alt="Processing: Local Only" src="https://img.shields.io/badge/Processing-Local%20Only-156344">
</p>

<p align="center">
  <a href="#preview">Preview</a> &middot;
  <a href="#how-it-works">How it works</a> &middot;
  <a href="#run-locally">Run locally</a> &middot;
  <a href="#look-and-stack">Look and stack</a> &middot;
  <a href="#documentation">Documentation</a> &middot;
  <a href="#scope-moscow">Scope</a> &middot;
  <a href="#ground-rules">Ground rules</a>
</p>

Local transcription and candidate detection surface repeated takes and quiet pauses one suggestion at a time. Original speech and human approval stay in control: nothing comes out until you inspect the context and explicitly approve one exact plan revision.

> **Project status:** draft specifications (`PRD` + `FRD`) and an ASP.NET Core MVC app (`.NET 10`) in `src/RoughCut.Web` with an NUnit and Moq test suite (`WebApplicationFactory`). Microsoft SQL Server persistence (EF Core), Identity cookie sign-in (loopback-only unless hosting is opt-in), the durable local job worker, and FFmpeg/`whisper.cpp` execution are implemented. The public `/demo` workflow uses labelled NASA Artemis II sample media (`sample.mp4` plus pre-rendered cuts) and does not probe, process, or export uploaded files. Real-footage ASR evaluation, user study results, and instructor sign-off are not available yet.

## Preview

The public landing page and the sample project, using labelled NASA Artemis II sample media (`wwwroot/media/sample/sample.mp4`):

<p align="center">
  <img src="assets/screenshots/welcome.png" alt="Cutlist landing page: the headline Cut the retakes. Keep the take you meant., Try the sample and Start editing buttons, and a screenshot of the editor" width="100%">
  <br>
  <sub><b>Landing</b> (<code>/</code>) — hero, one interactive take decision on the sample, How it works, privacy, and a final call to action into the sample (<code>/demo</code>) or owner sign-in (<code>/Account/SignIn</code>).</sub>
</p>

<table>
  <tr>
    <td width="50%" valign="top">
      <img src="assets/screenshots/demo.png" alt="Cutlist editor: top bar with undo, redo and Export, the player, the suggestion panel with a repeated take open, and the timeline with markers and waveform"><br>
      <sub><b>Editor</b> (<code>/demo</code>, <code>/Projects/{id}/Review</code>) — player, suggestions by category with what, where, why and time saved, and a zoomable timeline with waveform and words.</sub>
    </td>
    <td width="50%" valign="top">
      <img src="assets/screenshots/source-review.png" alt="Cutlist editor with take 2 chosen and a long pause open: Before and After the cut previews, Keep original, Apply cut and Review later"><br>
      <sub><b>Deciding</b> — every suggestion stays amber until you choose: Keep original, Apply cut, Use take 1 / 2, Keep both, or Review later. Undo and redo with Ctrl+Z / Ctrl+Shift+Z.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="assets/screenshots/cut-plan.png" alt="Cutlist final cut page: original, cut and saved durations, a preview that skips the cuts, the export panel with resolution, and the list of what comes out"><br>
      <sub><b>Final cut</b> (<code>/demo/export</code>, <code>/Projects/{id}/Export</code>) — original vs. cut length, time saved, a preview that plays the joins, what comes out, and the export size. Exporting approves this exact cut.</sub>
    </td>
    <td width="50%" valign="top">
      <img src="assets/screenshots/export-ready.png" alt="Cutlist final cut page after export with the exported video and the Download MP4 button"><br>
      <sub><b>Export</b> — real job states and processed-duration progress, then the MP4 and an export package. The original file is never changed.</sub>
    </td>
  </tr>
</table>

## How it works

```text
1. Upload → 2. Processing (check, transcribe, find suggestions)
  → 3. Review in the editor → 4. Final cut: approve this exact cut and export
```

- **Landing (`/`) & Sign in (`/Account/SignIn`)** — a short dark landing page with one live take decision on the sample; owner sign-in unlocks `/Projects` and `/Setup`, and **Sign out** in the account menu (`POST /Account/SignOut`) ends the session.
- **Projects (`/Projects`, `/Projects/New`)** — a dashboard of videos with status, length and one next action each, plus Rename (`/Projects/{id}/Edit`) and Duplicate in each card's menu; upload takes one MP4 or MOV with a permission check and a visible format refusal instead of silent conversion.
- **Processing (`/Projects/{id}`)** — the real stages (checking the file, transcribing, finding suggestions) with processed-duration progress; no invented percentages. Analysis starts on its own after import.
- **Editor (`/Projects/{id}/Review`, `/demo`)** — the player, a suggestions panel (repeated takes, long pauses, extra footage before and after speech) with what, where, why, time saved and before/after previews, a transcript, and a zoomable timeline with waveform, word track and markers for proposed, kept and cut parts. Choices: Keep original, Apply cut, Use take 1 / 2, Keep both, Review later; drag on the waveform to cut a selection by hand. Every change is saved as a new plan revision and can be undone or redone.
- **Final cut (`/Projects/{id}/Export`, `/demo/export`)** — original and cut durations, time saved, a preview that skips the cuts, the list of what comes out (approved vs. your choice), open suggestions to keep or review first, and the export size (original, or 1080p / 720p when smaller than the recording). Export approves exactly the plan revision and snapshot shown, then renders; honest job states (`queued`, `running`, `cancel_requested`, `cancelled`, `succeeded`, `failed`) and a private MP4 plus manifest, transcript and edit summary package.
- **Setup (`/Setup`, `/preview/setup`)** — verifies FFmpeg (`6.0+`), `whisper.cpp`, and model readiness with OS-specific install commands and explicit manual-mode disclosure when ASR is missing.

## Run locally

The app and the tests use Microsoft SQL Server Express on this computer (instance `.\SQLEXPRESS`, Windows sign-in). `create-owner` creates and migrates the app's database (`roughcut_<hash>`, named after the storage folder); after you update Cutlist, it applies any new database changes itself the first time it uses the database. Each test makes and drops its own. Open either in SQL Server Management Studio. To use another server, set `ConnectionStrings:RoughCut` for the app and `ROUGHCUT_SQLSERVER` (a connection string without a database name) for the tests.

The full test suite runs FFmpeg, ffprobe, and whisper.cpp on the bundled recordings. Put FFmpeg and ffprobe together on `PATH`. Set `WHISPER_CLI` to the absolute path of `whisper-cli` and `WHISPER_MODEL` to the absolute path of `ggml-base.bin`. Use the versions in the [dependency inventory](#dependency-inventory). To save the two Whisper paths for this project, set `LocalTools:WhisperCliPath` and `LocalTools:WhisperModelPath` with `dotnet user-secrets set --project src/RoughCut.Web`.

On Windows, `.\setup.ps1` checks and installs missing prerequisites (.NET 10 SDK, SQL Server Express, FFmpeg), downloads `whisper.cpp` and `ggml-base.bin`, sets the two Whisper user secrets, and optionally runs `create-owner` (pass `-CheckOnly` to inspect without changing anything).

```sh
.\setup.ps1
dotnet test RoughCut.slnx
dotnet run --project src/RoughCut.Web
dotnet run --project src/RoughCut.Web -- create-owner <username>
```

On a computer without FFmpeg or whisper.cpp, skip the tests that need them with `dotnet test RoughCut.slnx --filter "TestCategory!=RealMedia"`. The remaining tests still need SQL Server Express.

The public sample opens the editor at `/demo` (no sign-in or upload required) and continues to the final cut at `/demo/export` in every environment. Choices live in the address (`?d1=t2&d2=removed`), so nothing is saved.

The landing page section "See what Cutlist can do." (`/#demos`) also opens three more NASA recordings the same way: `/demo/podcast`, `/demo/lesson` and `/demo/product`. Their transcripts and suggestions come from Cutlist's own pipeline run on those exact clips (`DemoLibraryBuild`). Their final cut at `/demo/{slug}/export` is a labelled preview that does not render a file. Sources, windows, encode settings and licence notes are in [`wwwroot/media/demos/README.md`](src/RoughCut.Web/wwwroot/media/demos/README.md).

In `Development`, the `/preview/*` sample screens are also available for signed-in owners (outside `Development`, `/preview/*` returns `404`):

| Route | Screen | Example states (`?state=...`) |
|---|---|---|
| `/preview/projects` | Projects & import | `empty`, `errors` |
| `/preview/source` | Editor | `asr-failed`, `no-suggestions`, `uncertain`, `edited` |
| `/preview/export` | Final cut & export | `ready`, `running`, `failed`, `interrupted`, `cancelled`, `stale`, `cleanup`, `deleted` |
| `/preview/setup` | Setup | `missing`, `unsupported`, `no-model`, `manual` |

## Look and stack

- **Interface:** one dark system ([DESIGN.md](DESIGN.md)): neutral greys, self-hosted `Instrument Sans`, monospace timecodes, orange `#ff5a1f` only for the primary action, the selected item and applied cuts, amber for suggestions still to decide, and no gradients, glow or glassmorphism. Shared styles in `cl.css`; the editor in `editor.css` / `editor.js`; the landing page in `landing.css` / `landing.js`.
- **Frontend:** ASP.NET Core MVC on `.NET 10`, server-rendered Razor views, Bootstrap 5.3 (reboot, grid, utilities and form, alert and button components on the signed-in app and account pages, in a lower cascade layer so Cutlist's own CSS sets the look), minimal vanilla JavaScript, Phosphor icons, and a waveform drawn on a canvas from FFmpeg peaks. No jQuery or SPA framework.
- **Backend:** EF Core with Microsoft SQL Server (local SQL Server Express by default, Azure SQL when hosted), loopback-only ASP.NET Core Identity cookie sign-in, a durable database-backed local `JobWorker`, and separately installed `FFmpeg` and `whisper.cpp`. No mandatory cloud account, paid API, GPU, LLM, or Python service.

## Documentation

| Document | Purpose |
|---|---|
| [Documentation index](docs/index.md) | Source-of-truth map and active decision overlays. |
| [Product requirements (PRD)](docs/prd.md) | Users, scope, `F` features, `US` stories, `BR` rules, outcomes, and app flow. |
| [Functional requirements (FRD)](docs/frd.md) | Mechanics, errors (`ERR-001` to `ERR-010`), limits (§5), calculations (§6), and acceptance checks (§7). |
| [Design system](DESIGN.md) | The dark editor system: colour roles, typography, layout, information architecture, components and editor behaviour. |
| [Product design context](PRODUCT.md) | Brand commitments, frontend/backend seam, and non-goals. |
| [ADR 0001](docs/adr/ADR-0001-local-review-first.md), [ADR 0003](docs/adr/ADR-0003-course-required-stack.md) & [Decision ledger](docs/decision-ledger.md) | Local review-first architecture, the course-required stack (SQL Server, NUnit, Moq), and immutable identifiers. |
| [Deploying to Azure](docs/deploy.md) | Azure for Students: App Service plus Azure SQL. |
| [Context](docs/context.md) | Intake, confirmed inputs, frontend seams, and open unknowns. |
| [Research](research/2026-11-16-rough-cut-local-automation.md) | Free/OSS options, competitors, licensing, and limited synthetic FFmpeg spike. |

Product specifications are intentionally limited to PRD and FRD (lean CEF profile).

## Scope (MoSCoW)

| Priority | Features |
|---|---|
| **Must** | Private project & original-media import (`F-001`) · Local timestamped transcript with manual fallback (`F-002`) · Low-volume & possible-repeat suggestions (`F-003`) · Source-linked take comparison & cut-plan editing (`F-004`) · Revision-bound human approval (`F-005`) · Local rough-cut render & export package (`F-006`) · Durable jobs, cancellation & recovery (`F-007`) · Project deletion & private artifact cleanup (`F-008`) |
| **Could** | Output-mapped SRT captions (`F-009`, deferred) |
| **Won't** | LLM semantic review or autonomous best-take selection (`F-010`) · Social autopublishing, synthetic speech, or full timeline editor (`F-011`) |

## Ground rules

- **BR-001 Keep by default:** A suggested removal is pending, never permission to cut. Bulk actions may keep suggestions, never approve all removals.
- **BR-002 No semantic certificate:** Transcript text, lexical similarity, and absent warnings cannot prove equivalent meaning. Preserve numbers, negation, caveats, word order, and correction context.
- **BR-003 Original/source order:** Never overwrite originals, generate speech, reorder retained ranges, or auto-select the latest take.
- **BR-004 Versioned authority:** Any edit to transcript, boundaries, grouping, settings, or decisions revokes prior approval. Cancelled, deleted, or revoked work cannot publish.
- **BR-005 Local baseline:** After one-time setup, paid keys, internet, GPU, and LLMs are unnecessary. Missing ASR reduces automation without blocking manual review or export.
- **BR-006 Honest completion:** Exit code alone is insufficient. Failed, partial, or cancelled output is never exposed as a completed download.

## Dependencies

- `.NET 10` SDK to build and run the MVC app and its NUnit tests.
- Microsoft SQL Server Express (instance `.\SQLEXPRESS`, Windows sign-in) for the app and the tests; SQL Server Management Studio to inspect the database (`roughcut_<hash>`).
- Separately installed `FFmpeg` (`6.0+`) and `ffprobe` for local probing and rendering.
- Optional `whisper.cpp` and an explicitly downloaded local Whisper model for automatic transcription (manual review works without them).
- Recording envelope (`Q:input`, [FRD §5.2](docs/frd.md#52-numeric-policy)): one MP4 or MOV up to `1 GiB` (`10` minutes), H.264 or HEVC 8-bit SDR video, AAC audio, `23`–`61 fps` average, up to `3840×2160`; rotation and non-zero start times are allowed. A recording that is not already constant `30 fps` H.264 up to `1920×1080` is converted to a private working copy; the original is kept unchanged.

### Dependency inventory

Required by [FRD §5.1](docs/frd.md#51-minimal-architecture-and-free-dependencies): source, version, license and how each dependency is used. Versions are the ones verified on the development machine on 2026-11-30.

| Dependency | Version | Source | License | Use | Shipped with the app? |
|---|---|---|---|---|---|
| FFmpeg + ffprobe | 9.1 `full_build` (Windows) | gyan.dev via `winget install Gyan.FFmpeg` | **GPL v3** (built with `--enable-gpl --enable-version3`) | Probing and rendering, run as a separate process | No, installed separately |
| whisper.cpp `whisper-cli` | 1.9.5 (release `b5454`, CPU x64) | github.com/ggml-org/whisper.cpp releases | MIT | Local transcription, run as a separate process | No, installed separately |
| Whisper model `ggml-base.bin` | multilingual base, 147,951,465 bytes, SHA-256 `60ed5bc3…2efe` | huggingface.co/ggerganov/whisper.cpp | MIT (OpenAI Whisper weights) | Speech model for whisper.cpp; checksum checked by Setup | No, downloaded once during setup |
| Microsoft.EntityFrameworkCore.SqlServer | 10.0.15 | NuGet | MIT | Database access (Microsoft SQL Server) | Yes, as a NuGet package |
| Microsoft SQL Server Express | SQL Server 2025 Express (17.0.1165.4), instance `SQLEXPRESS` | microsoft.com | Microsoft license (free edition) | The local database server | No, installed separately |
| Microsoft.Data.SqlClient | 6.1.7 | NuGet, via EF Core SqlServer | MIT | SQL Server driver | Yes, as a NuGet package |
| Microsoft.AspNetCore.Identity.EntityFrameworkCore | 10.0.16 (December security update) | NuGet | MIT | Owner account and cookie sign-in | Yes, as a NuGet package |
| Microsoft.EntityFrameworkCore.Design, `dotnet-ef` tool | 10.0.15 | NuGet | MIT | Migrations at development time only | No |
| NUnit, NUnit3TestAdapter, NUnit.Analyzers | 4.6.1, 6.4.0, 4.15.0 | NuGet | MIT | Tests only | No |
| Moq | 4.21.0 | NuGet | BSD-3-Clause | Mocks in tests only | No |
| Microsoft.AspNetCore.Mvc.Testing, Microsoft.NET.Test.Sdk, coverlet.collector, AngleSharp | 10.0.15, 17.14.1, 6.0.4, 1.10.5 | NuGet | MIT | Tests only | No |

The app only starts FFmpeg and whisper.cpp as separate programs at paths the owner configures; it does not bundle or redistribute them. Distributing the FFmpeg build above would bring GPL v3 obligations, so any future bundling needs a license review first ([FRD §5.1](docs/frd.md#51-minimal-architecture-and-free-dependencies)). Frontend fonts, icons and the landing page's scroll libraries carry their own license files under `src/RoughCut.Web/wwwroot`.

## Open questions

Instructor approval of this replacement direction, target-machine performance budgets, dependency distribution licenses, and consented multi-speaker footage evaluation remain unresolved. The COMP 019 final project guidelines and rubric are in [`docs/references/`](docs/references/). See [`docs/prd.md` §8](docs/prd.md#8-dependencies--open-questions).
