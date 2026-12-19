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
  <img alt="UI: Razor and Bootstrap 5.3" src="https://img.shields.io/badge/UI-Razor%20%2B%20Bootstrap%205.3-c2410c">
  <img alt="Database: SQL Server with EF Core" src="https://img.shields.io/badge/Database-SQL%20Server%20%2B%20EF%20Core-1d1d1f">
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

Captured on 2026-12-19 from the running app. The signed-in screens show real projects: NASA recordings bundled with the app, uploaded, transcribed, analysed and exported by Cutlist on one computer.

<p align="center">
  <img src="assets/screenshots/welcome.png" alt="Cutlist landing page: the headline Cut the retakes. Keep your best take., Upload a video and Try a demo project buttons, and a reel of recordings sliding past a phone that shows what Cutlist found" width="100%">
  <br>
  <sub><b>Landing</b> (<code>/</code>): what Cutlist finds, how it works, privacy, and the demo projects.</sub>
</p>

<table>
  <tr>
    <td width="50%" valign="top">
      <img src="assets/screenshots/projects.png" alt="Your projects page: three videos with thumbnails, length and status, filters for To review and Ready to export, sorting by date or title, and a search box"><br>
      <sub><b>Projects</b> (<code>/Projects</code>): every video with its status. Filter, sort by date or title, search, rename, duplicate or delete.</sub>
    </td>
    <td width="50%" valign="top">
      <img src="assets/screenshots/demo.png" alt="Cutlist sample editor: the player, a repeated take with both takes side by side, and a filmstrip timeline with waveform and words"><br>
      <sub><b>Sample editor</b> (<code>/demo</code>): the same editor on a sample recording, with no sign-in or upload.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="assets/screenshots/source-review.png" alt="Cutlist editor on a real project: take 2 is kept, so take 1 is orange on the timeline, while the suggestions still to review are amber"><br>
      <sub><b>Deciding</b> (<code>/Projects/{id}/Review</code>): suggestions stay amber until you choose. Orange is cut, green is kept. Every choice is saved and can be undone.</sub>
    </td>
    <td width="50%" valign="top">
      <img src="assets/screenshots/cut-plan.png" alt="Final cut page: original, cut and saved durations, a preview that skips the cuts, the Export video button, and the list of what comes out"><br>
      <sub><b>Final cut</b> (<code>/Projects/{id}/Export</code>): check what comes out and preview the joins. Exporting approves this exact cut.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="assets/screenshots/export-ready.png" alt="Export finished: Your cut is ready, with the original and final durations, time removed, three approved edits, and buttons to download the video or the export package"><br>
      <sub><b>Export</b>: the finished MP4 and an export package. The original file is never changed.</sub>
    </td>
    <td width="50%" valign="top">
      <img src="assets/screenshots/setup.png" alt="Set up Cutlist page: FFmpeg, whisper.cpp and the speech model are all ready"><br>
      <sub><b>Setup</b> (<code>/Setup</code>): checks FFmpeg, whisper.cpp and the speech model on this computer.</sub>
    </td>
  </tr>
</table>

## How it works

```text
1. Upload → 2. Processing (check, transcribe, find suggestions)
  → 3. Review in the editor → 4. Final cut: approve this exact cut and export
```

- **Landing (`/`) & accounts (`/Account/SignIn`, `/Account/Register`)** — the landing page shows the features and opens the demo projects. Create an account or sign in to reach `/Projects` and `/Setup`; each account sees only its own projects. Creating an account is open on a local copy and closed on a hosted one unless `Account:AllowRegistration=true`. **Sign out** is in the account menu (`POST /Account/SignOut`).
- **Projects (`/Projects`, `/Projects/New`)** — a dashboard of videos with status and length, filters, search, and sorting by date or title (`?sort=title&dir=asc`, a merge sort written in `Models/ProjectSort.cs`). Each card's menu has Rename (`/Projects/{id}/Edit`), Duplicate and Delete. Upload takes one MP4 or MOV with a permission check and a visible format refusal instead of silent conversion.
- **Processing (`/Projects/{id}`)** — the real stages: reading the video, transcribing speech, finding long pauses, finding repeated takes, preparing suggestions. The percentage comes from finished stages and reported progress, not a time estimate. Analysis starts on its own after import.
- **Editor (`/Projects/{id}/Review`, `/demo`)** — the player, a suggestions panel (repeated takes, long pauses, extra footage before and after speech) with what, where, why, time saved and before/after previews, a transcript, and a zoomable filmstrip timeline with waveform, word track and markers for proposed, kept and cut parts. Choices: Keep take 1 / 2 or Keep both for repeated takes, Keep pause or Trim pause, Keep it or Trim it for extra footage, and Review later; drag on the waveform to cut a selection by hand. Every change is saved as a new plan revision and can be undone or redone.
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

In Visual Studio 2026:

1. Open `RoughCut.slnx`.
2. In Solution Explorer, right-click **RoughCut.Web** and choose **Set as Startup Project**.
3. Press **Ctrl+F5**. The views, controllers and background worker are one app, so this starts everything.
4. Open `http://localhost:5110`, then create an account or sign in. On a new computer, run `create-owner` first: it also creates the database.

Close the console window to stop the app. If the build says a file is locked, another copy of Cutlist is still running.

On a computer without FFmpeg or whisper.cpp, skip the tests that need them with `dotnet test RoughCut.slnx --filter "TestCategory!=RealMedia"`. The remaining tests still need SQL Server Express.

The public sample opens the editor at `/demo` (no sign-in or upload required) and continues to the final cut at `/demo/export` in every environment. Choices live in the address (`?d1=t2&d2=removed`), so nothing is saved.

Three more NASA recordings open the same way: `/demo/podcast`, `/demo/lesson` and `/demo/product`. Their transcripts and suggestions come from Cutlist's own pipeline run on those exact clips (`DemoLibraryBuild`). Their final cut at `/demo/{slug}/export` is a labelled preview that does not render a file. Sources, windows, encode settings and licence notes are in [`wwwroot/media/demos/README.md`](src/RoughCut.Web/wwwroot/media/demos/README.md).

In `Development`, the `/preview/*` sample screens are also available for signed-in owners (outside `Development`, `/preview/*` returns `404`):

| Route | Screen | Example states (`?state=...`) |
|---|---|---|
| `/preview/projects` | Projects & import | `empty`, `errors` |
| `/preview/source` | Editor | `asr-failed`, `no-suggestions`, `uncertain`, `edited` |
| `/preview/export` | Final cut & export | `ready`, `running`, `failed`, `interrupted`, `cancelled`, `stale`, `cleanup`, `deleted` |
| `/preview/setup` | Setup | `missing`, `unsupported`, `no-model`, `manual` |

## Look and stack

- **Interface:** one dark system ([DESIGN.md](DESIGN.md)): neutral greys, self-hosted `Instrument Sans`, monospace timecodes, orange `#ec6127` for the primary action, the selected item and applied cuts, amber for suggestions still to decide, and green for kept parts. Signed-in pages use plain, flat surfaces beside a left rail. Shared styles in `cl.css`; the editor in `editor.css` / `editor.js`; the landing page in `landing.css` / `landing.js`.
- **Frontend:** ASP.NET Core MVC on `.NET 10`, server-rendered Razor views, Bootstrap 5.3 (reboot, grid, utilities and form, alert and button components on the signed-in app and account pages, in a lower cascade layer so Cutlist's own CSS sets the look), minimal vanilla JavaScript, Phosphor icons, and a waveform drawn on a canvas from FFmpeg peaks. No jQuery or SPA framework.
- **Backend:** EF Core with Microsoft SQL Server (local SQL Server Express by default, Azure SQL when hosted), loopback-only ASP.NET Core Identity cookie sign-in, a durable database-backed local `JobWorker`, and separately installed `FFmpeg` and `whisper.cpp`. No mandatory cloud account, paid API, GPU, LLM, or Python service.

## Documentation

| Document | Purpose |
|---|---|
| [Documentation index](docs/index.md) | Source-of-truth map and active decision overlays. |
| [Product requirements (PRD)](docs/prd.md) | Users, scope, `F` features, `US` stories, `BR` rules, outcomes, and app flow. |
| [Functional requirements (FRD)](docs/frd.md) | Mechanics, errors (`ERR-001` to `ERR-010`), limits (§5), calculations (§6), and acceptance checks (§7). |
| [Design system](DESIGN.md) | The dark editor system: colour roles, typography, layout, information architecture, components and editor behaviour. |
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
