---
version: 1
slug: "src-roughcut-web-views-projects-index-cshtml"
primary_target: "src/RoughCut.Web/Views/Projects/Index.cshtml"
related_targets: ["src/RoughCut.Web/wwwroot/css/site.css","src/RoughCut.Web/Views/Shared/_Layout.cshtml"]
---

# Projects / import

Scope: the Projects screen (`/`, `/preview/projects` in Development). Visitor mode: Operate.

Audience and job: a solo creator sees every imported recording and its source state (uploading, validating, ready, rejected), and imports one consented MP4. Content: title, state word, duration, probed file facts, import time, rejection reason; import form with title, recording, format limits, consent, a plain statement of where the file lives. Constraints: FRD state words and error text verbatim; backend posts to `/Projects/Import`; fonts and icons self-hosted for offline use.

Chosen direction: the D4 Workspace system in DESIGN.md (user choice 2026-11-24, whole app), replacing the 2026-11-22 calm-authorship ledger look. Memorable moment: the recording rows, every number a creator cares about set in Geist Mono and aligned.

Unresolved: row links to Source review wait for that screen; upload progress waits for a streamed backend endpoint.

## Direction contract

THESIS: A calm ledger of the creator's recordings that states facts exactly. Refuses the category's thumbnail-card grid with a dashed dropzone.

OWN-WORLD: Ground #F2F2F2, white 12px panels, ink #1D1D1F, ink 2 #4A4A4F, muted #67676C, hairlines rgba(0,0,0,0.07/0.12). Blue #0071E3 only for focus, position and approval. Ready #1E7A4F and error #9A3B2E with Phosphor glyphs and words. Geist for interface text, Geist Mono for every time, size and file fact, Archivo for the panel heading. Flat, hairlines, 8px controls.

STORY: The creator sees what is ready, what is still being checked and why a file was refused, then imports the next recording knowing it stays on this computer and the original is never changed.

FIRST VIEWPORT: 48px top bar with the two-stroke cut mark, "Cutlist" and a "Projects" nav chip. Left: the Projects panel with a recording-count chip and hairline-separated rows: state glyph and word, title, mono facts, right-aligned mono duration, import time. Right: a 360px import panel whose ink "Import recording" button is the only primary action. Phones show one pane at a time with Projects and Import tabs at the bottom; the page never scrolls.

FORM: Operate shell with a precision-ledger signature; brand round option 1 (calm authorship) with the experts' mix. seed:90bca277f0ab5536 (assignment declined by the user; direction from the brand round).

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance
