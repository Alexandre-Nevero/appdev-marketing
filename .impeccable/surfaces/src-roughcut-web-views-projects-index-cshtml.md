---
version: 1
slug: "src-roughcut-web-views-projects-index-cshtml"
primary_target: "src/RoughCut.Web/Views/Projects/Index.cshtml"
related_targets: ["src/RoughCut.Web/Views/Shared/_Layout.cshtml","src/RoughCut.Web/Views/Review/Source.cshtml","src/RoughCut.Web/Views/Review/Plan.cshtml","src/RoughCut.Web/Views/Export/Index.cshtml","src/RoughCut.Web/Views/Setup/Index.cshtml","src/RoughCut.Web/wwwroot/css/site.css"]
---

# Cutlist app surfaces

Scope: every app screen (PRD 6.1): Setup, Projects/import, Source review, Cut plan, Jobs/export, and the error page. Visitor mode: Operate.

Audience and job: a first-time solo creator who is not an editor turns one consented recording into an approved rough cut. Every screen asks one question and offers one obvious next button. Constraints: FRD state words and error text verbatim; backend posts to `/Projects/Import`; fonts and icons self-hosted; Development previews at `/preview/*` carry labelled sample data.

Chosen direction: Friendly steps (2026-11-25). User-pinned after the beginner critique (27/40) with Anim8 (tryanim8.com), Keeby (getkeeby.com) and Clucky (tryclucky.com) as the references and craft bar; no concept-seed roll. Replaces Wayfinding.

## Direction contract

THESIS: Cutlist reads like a friendly consumer app: one step at a time, one suggestion per card, one black button that moves you on. Refuses the editor workspace (panes, toolbars, timeline-first screens) and the signage look it replaced.

OWN-WORLD: Soft grey ground #F2F2F0, white cards with 16px corners and one shared soft offset shadow, near-black #1D1D1F pills for the next action, and white outlines for choices. Nunito for the interface, Literata for spoken words, and Gochi Hand with a drawn arrow for first-visit hints. Warm orange #A7350B marks attention. Green means success; red means blocked or rejected.

STORY: Add a video, answer each suggestion card (keep this take, keep both, keep or cut the pause), watch the runtime drop, approve once with plain confirmations, download the video.

FIRST VIEWPORT (Projects, empty): the app icon, "See every cut before it happens.", a plain explanation, and the black "Choose a video" pill with a "Start here" hint. An interactive sample sits beside this content on desktop and below it on phones.

SIGNATURE: one active suggestion, with playback and equally weighted choices next to each excerpt. The practice strip closes around the sample choice and the proposed duration updates.

FORM: user-pinned canon, references Anim8, Keeby and Clucky; seed: none (user-pinned direction, no roll).

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance

Finish evidence: Chromium desktop and touch walkthroughs passed; no horizontal overflow at 320px on the five main screens. The design tokens are recorded in DESIGN.md and `.impeccable/design.json`. This revision reuses the existing silent timecode asset and ships no new raster media.
