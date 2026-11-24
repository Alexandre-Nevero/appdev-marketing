# Premium video tool design inspiration — Awwwards corpus

*Read-only research; every fact below is tagged **[Observed]** (tool output or page/image returned by a tool) or **[Inference]**.*

## Which Awwwards sites and elements best fit this product?

### Takeaway
Eleven candidates were found. The best fits are **not generic video editors**: they are product/app entries that expose a real working UI. **Butter** is the exact category match — a video editor built around a timeline — and the only **Site of the Day** with a real editing surface. **Woday**, **DOT Audio Recorder**, **The Bluejack Group Dashboard**, **SQSP Weekly** and **NBR** supply the operational language. No Awwwards entry found shows a complete transcript-review or A/B take-comparison app; the closest are Butter's timeline, DOT's clip table, Woday's list-plus-detail rail, Bluejack's state/metric tiles, SQSP's approval rows and NBR's dense reading grid.

### Cited Findings
Search surface used: `mcp__awwwards_search_sites` with `--responseMode compact`, `mcp__awwwards_search_elements`, `mcp__awwwards_list_categories`, `mcp__awwwards_get_site_details`, `mcp__awwwards_get_site_elements`, `mcp__awwwards_get_collections`, `mcp__awwwards_export_design_tokens`, `mcp__awwwards_compare_sites`, `mcp__awwwards_create_design_brief`. Valid taxonomy slugs observed include `video`, `sound-audio`, `music-sound`, `film-tv`, `app-style`, `ui-design`, `minimal`, `clean`, `luxury`, `microinteractions`, `forms-and-input`, `data-visualization`, `technology` — `mcp__awwwards_list_categories`. Entries are numbered in discovery order, not rank; design priority is in the ranked shortlist below.

**1. Woday — https://woday.app**
- Screenshot: https://assets.awwwards.com/awards/submissions/2026/11/6ae9d62ab8b87792194972.jpg
- Surface: **in-app UI shown inside a marketing page**. Actual Mac planner window dominates the frame. Awwwards status: Nominee — `mcp__awwwards_get_site_details --slugs woday`.
- Similarity: local desktop productivity app; sidebar + task list + detail rail; calm dense list with explicit states. Same screen grammar our Projects and Cut-plan screens need.
- Observed cues: black page surround, white rounded app window; dark sidebar with line icons and a white active-row pill; middle list of checkbox rows with tag chips in pale lavender/green/blue; one red-orange date/time line; right rail with large title, metadata chips and dashed circular add button. Exact DOM palette: `#000000`, `#ffffff`, `#0000ee`, `#666666`, `#f5f5f5`; type `Inter Display` 400/600/700, sizes 14–80px, tracking −0.32 to −3.2px; radii 10/20/30/120px — `mcp__awwwards_export_design_tokens --url https://woday.app`.
- Transfer: dark rail + white work area; category chips as state tokens; one strong selected row; generous row height; right detail rail.
- Does not transfer: giant 80px marketing headline, black page surround, Mac window chrome (our app is a browser page).
- Evidence: **[Observed]** screenshot and tokens. **[Inference]** chip colors inside the app bitmap are not DOM-tokenized, so their hex values are unknown.

**2. DOT Audio Recorder — https://plastic.audio/dot/**
- Screenshots: https://assets.awwwards.com/awards/submissions/2026/10/6ace8b33a1c02708646331.png (OG); app-window element https://assets.awwwards.com/awards/element/2026/10/6ace8d5f52c8b198877958.png; hero element https://assets.awwwards.com/awards/element/2026/10/6ace894f496d2688105319.png
- Surface: **marketing page wrapped around a large real app window**. Awwwards status: Nominee, Oct 31 2026 — https://www.awwwards.com/sites/dot-audio-recorder/.
- Similarity: audio capture/recording tool for producers; clip list with key/tempo metadata, waveform and recorder timer. Closest category match in the corpus.
- Observed cues: warm paper ground `#f2f0ea`, near-black `#0a0908`, signal red `#da291c`, greys `#ededed/#cfcfcf`; `Uncut Sans` 400/500/700 at 14–18px body and 45/63/81/88px display with tight negative tracking; radii 8/16/24 and 999px pills — `mcp__awwwards_export_design_tokens --url https://plastic.audio/dot/`. App window is near-black with a huge timer (`0:03.5`), metadata grid (key/tempo/source/recorded labels), waveform with ruler, and a clip table with columns Clip / F? / Bpm / Key / Date — app-window element image above.
- Transfer: paper + near-black + one signal accent; one dominant work surface; metadata as a micro-grid; tabular clip rows with aligned numerics; red reserved for the record/live state.
- Does not transfer: sunrise gradient hero, autoplay product video, four-card marketing bento, oversized display type inside the app.
- Evidence: **[Observed]** palette/type via token tool; table and timer via element image. **[Inference]** using red as a state color is viable only if it stays a status token, not film-edge decoration — the rejected contact-sheet direction also used black + red.

**3. The Bluejack Group Dashboard — https://me.thebluejackgroup.com**
- Screenshots: OG https://assets.awwwards.com/awards/submissions/2026/09/6aaebbb55d1eb062619248.jpg; login https://assets.awwwards.com/awards/element/2026/09/6aaec4e91bc44034579474.jpg; stats https://assets.awwwards.com/awards/element/2026/09/6aaec4e92f697545539543.jpg; summary https://assets.awwwards.com/awards/element/2026/09/6aaec4e942cac987874674.jpg
- Surface: **in-app dashboard** (login, summary, website stats, AI tracker, email warming, concierge widget). Awwwards status: Nominee — `mcp__awwwards_get_site_details --slugs the-bluejack-group-dashboard`; elements listed by `mcp__awwwards_get_site_elements --slug the-bluejack-group-dashboard`.
- Similarity: operational dashboard with metrics, tabs, status and data lists — the closest premium precedent for our Jobs/export and project-state screens.
- Observed cues: cream/off-white canvas with near-black text and a saturated red data accent; cobalt-blue brand band on the summary; tiny uppercase letterspaced labels above very large numerals; green/red delta lines; red area chart; tab row with red underline; segmented Daily/Weekly/Monthly control; hairline dividers. Login screen: centered white card, comfortable single-line inputs, black full-width pill button, small secondary links.
- Transfer: micro-label + big-number hierarchy; 1px rules instead of card shadows; red underline for the active tab; small radii (3–14px); metric tiles that fit four across without feeling like SaaS cards.
- Does not transfer: decorative blue field, mixed dark/light theme signals, marketing copy tone.
- Evidence: **[Observed]** screenshots. **[Inference]** the live DOM token scan returned a dark palette (`#1b1b22`, `#14181e`, `#9aa1a9`, `#5b33f0`, `#c0392b`) — `mcp__awwwards_export_design_tokens --url https://me.thebluejackgroup.com` — which conflicts with the cream screenshots. Treat the screenshots as the UI evidence and the DOM tokens as a theme/entry-page artifact.

**4. SQSP Weekly — https://sqspweekly.com**
- Screenshot: https://assets.awwwards.com/awards/submissions/2026/11/6aec5f90c5a0c108949899.png
- Surface: **community voting list** — a web app list screen, not a marketing hero. Awwwards status: Nominee — `mcp__awwwards_get_site_details --slugs sqsp-weekly`.
- Similarity: project list with states, ranks, vote/approval actions and thumbnails; directly reusable for project rows and "keep/remove" decisions.
- Observed cues: warm off-white page, near-black `#050607` text, grey `#505151`, white cards, `#efefef` fills; `Saans` 400/500 at 12–30px with −0.16 to −0.3px tracking, display 52.72/85.12px; radii 10/50px — `mcp__awwwards_export_design_tokens --url https://sqspweekly.com`. Screen shows a pill date selector ("Week of Nov 2, 2026"), an olive status pill ("3 days left to vote"), rank pills, landscape thumbnails, circular icon buttons, and a black pill carrying the vote score.
- Transfer: list rows as soft cards; status pill with one muted accent; one dark primary action; score as a compact pill; calm cream ground.
- Does not transfer: 85px editorial headline, oversized page margins, marketing footer.
- Evidence: **[Observed]** screenshot and tokens. **[Inference]** `Saans` is a commercial typeface; do not assume it is self-hostable. Substitute an open grotesque.

**5. NBR (National Business Review) — https://www.nbr.co.nz**
- Screenshot: https://assets.awwwards.com/awards/submissions/2022/06/62a3bc0ba3046348790192.jpg
- Surface: **dense editorial/news product UI**. Awwwards status: Nominee (2022) — `mcp__awwwards_get_site_details --slugs nbr-national-business-review`.
- Similarity: long-form reading density, tabbed lists, lead video player, metadata rows; informs transcript reading and the Source-review screen.
- Observed cues: white/off-white ground, black text, navy/teal/red category accents; serif headlines against small sans caps labels; 3–4 column hairline grid; lead story with a wide video player and play overlay; tab row for Latest/Most popular; thumbnail + headline + timestamp rows; no card shadows.
- Transfer: 12-column hairline grid; text-first hierarchy; serif body for transcript, sans for controls/metadata; compact tabbed switch; player as a flat block inside the grid.
- Does not transfer: ad slots, carousel, colored category dots, newspaper branding density.
- Evidence: **[Observed]** screenshot. **[Inference]** exact fonts/hexes are unknown: token extraction returned only 3 DOM nodes (`#000000`, `Times New Roman`) — `mcp__awwwards_export_design_tokens --url https://www.nbr.co.nz`; the rendered page appears bot/paywall-limited.

**6. Serus — https://serus.ai/**
- Screenshot: https://assets.awwwards.com/awards/submissions/2026/09/6aaaaff0e4605740270894.png
- Surface: **marketing page with a phone product UI**. Awwwards: Honorable Mention, Oct 1 2026 — `mcp__awwwards_get_site_details --slugs serus`.
- Similarity: agent/task app with privacy findings; status-led cards and review actions.
- Observed cues: `#0d0d0d` ink, `#a290e5`/`#7567bf` lavender-violet brand, `#f2f2f2`/`#ebebeb` neutrals; `Geist Variable` 400–600 at 12–25px and `Reckless`/`Instrument Serif` at 40px; radii 12/16/32 — `mcp__awwwards_export_design_tokens --url https://serus.ai/`. UI shows a green dot + "Active" status row, circular gauge, segmented bars and pill toggles.
- Transfer: status language = dot + label + last-run time; one accent per state; compact cards; gauge/progress arc for job progress.
- Does not transfer: lavender/purple field — too close to the rejected generic creator-SaaS look; phone frame.
- Evidence: **[Observed]** screenshot and tokens. **[Inference]** the green UI accent is inside the bitmap; exact hex unknown.

**7. Dorot — The Jewish Timeline — https://dorot.tali.org.il/en/from:1550/to:1750**
- Screenshot: https://assets.awwwards.com/awards/submissions/2026/07/6a4a51ba9dae3158682251.png
- Surface: **interactive educational timeline tool** (in-app). Awwwards: Nominee (2026) — `mcp__awwwards_get_site_details --slugs dorot-the-jewish-timeline`.
- Similarity: horizontal time axis, range selection, zoom/scrubber, color-coded bands; informs the kept/removed range strip in Cut-plan review.
- Observed cues: cream ground, teal/magenta/yellow/olive bands, large year numerals, top toolbar with title/legend/filters, bottom range scrubber with handles, labels pinned to bands.
- Transfer: direct-manipulation time axis; two-handle range; legend limited to three or four states; label collision strategy.
- Does not transfer: 1970s palette, museum content density, touch-first layout.
- Evidence: **[Observed]** screenshot. **[Inference]** exact hexes/fonts unknown (no token extraction attempted).

**8. Viture Dashboard — https://www.viture.com/dashboard**
- Screenshot: https://assets.awwwards.com/awards/submissions/2022/09/63267986ad307488086137.jpg
- Surface: product dashboard. Awwwards: Honorable Mention, Sep 26 2022 — `mcp__awwwards_get_site_details --slugs viture-dashboard`.
- Similarity: consumer-hardware dashboard with stats.
- Observed cues: screenshot is a 3D head render, not the dashboard; live URL now resolves to `https://www.viture.com/` — `mcp__awwwards_export_design_tokens --url https://www.viture.com/dashboard` reported `finalUrl: https://www.viture.com/`. Homepage tokens: `#0c0c0c`, `#ffffff`, `#ff5f34`, `#3655ff`, `#efefef`; `FontSeasonSans` 400–900 + `Alegreya`; radii 30/9999.
- Transfer: dark canvas with one warm accent and one cool data accent, if a dark direction is chosen.
- Does not transfer: the reference is effectively dead and its screenshot is not the dashboard. Low confidence; do not use as primary evidence.
- Evidence: **[Observed]** redirect and tokens. **[Inference]** the original dashboard layout cannot be verified.

**9. VibeMe AI — https://www.vibemeai.net/**
- Screenshot: https://assets.awwwards.com/awards/submissions/2026/06/6a42335fb5b52648269891.jpg
- Surface: **in-app generative video/music workspace** shown on a marketing page. Awwwards: Nominee (2026) — `mcp__awwwards_get_site_details --slugs vibeme-ai`.
- Similarity: creator video tool with sidebar, project canvas, prompt controls, media cards.
- Observed cues: black shell, charcoal cards, white text, violet CTA; left icon+label sidebar; top project title; right-side controls; bottom prompt bar with model chip; bento media grid.
- Transfer: only the shell skeleton — fixed sidebar + central canvas + right inspector + persistent bottom command bar.
- Does not transfer: violet gradient CTA, glowing thumbnails, dense bento — this is the rejected generic creator-SaaS look in another color.
- Evidence: **[Observed]** screenshot. **[Inference]** exact hexes/fonts unknown.

**10. Linearity.ai — https://www.linearity.io/**
- Screenshot: https://assets.awwwards.com/awards/submissions/2026/08/6a71b5afda583279158386.jpg
- Surface: **marketing page** for a professional vector/AI tool; product render only. Awwwards: Honorable Mention, Aug 9 2026 — `mcp__awwwards_get_site_details --slugs linearity-ai`.
- Similarity: professional creative tool; premium product-as-hero presentation.
- Observed cues: near-black field, orange-red gradient glow, high-gloss 3D monitor render, white type, very few elements.
- Transfer: restraint and one accent; product UI treated as the hero object.
- Does not transfer: shader backdrop, 3D render, scroll choreography. Marketing-only.
- Evidence: **[Observed]** screenshot. **[Inference]** palette values not tokenized; do not quote hexes.

**11. Butter — https://www.butter.video/**
- Screenshots: OG https://assets.awwwards.com/awards/submissions/2026/08/6a7b33d4a482e323591067.png; desktop app thumbnail https://assets.awwwards.com/awards/element/2026/08/6a7c6fbf33b1b499093433.png; timeline poster https://assets.awwwards.com/awards/element/2026/08/6a7c6b6852fda060181017_static.jpeg; timeline video https://assets.awwwards.com/awards/element/2026/08/6a7c6b6852fda060181017.mp4
- Surface: **marketing page containing real app walkthrough videos** (Home, Timeline, Navigation, Footer). Awwwards: **Site of the Day, Sep 28 2026**, score **7.5/10** — `mcp__awwwards_get_site_details --slugs butter`; https://www.awwwards.com/sites/butter/.
- Similarity: video editor; timeline with timecode ruler, clip blocks, media library, project home and template/blocks navigation. It is the same object our Cut-plan screen manipulates.
- Observed cues: near-black page surround with a floating white app window and 10px-ish radii; split pill navigation (logo left; Login + black "Try for free" right); black editing canvas; clip blocks shown as image tiles; thin timeline strip with timecode scale; dark sidebar (Explore, Favorites, My Files, Projects, Brand Kit, Templates, Blocks, Try, Learn, Earn); white "Hot This Week" media panel; monochrome UI where all color comes from media. Official palette `#1E1E1E` / `#F7F7F7`; DOM colors `#0f0f0f`, `#1e1e1e`, `#b6b6b6`, `#ebebeb`, `#fafafa`, `#808080`; type `DieGrotesk` 400 + `ABCDiatype` 400 at 13–107px; radii 5/8/10/11/12/16/32/50/60 — https://www.awwwards.com/sites/butter/ and `mcp__awwwards_export_design_tokens --url https://www.butter.video/`.
- Transfer: near-black canvas + light floating chrome; timeline ruler with clip blocks; narrow dark sidebar; media wall as project home; monochrome interface with color only from the footage; one black primary button; pill navigation.
- Does not transfer: WebGL cursor/trails, magenta gradient 3D blobs, ghost display type ("Engineered for Creativity"), video-scroll choreography. Marketing-only.
- Caution: black + red-free timeline UI is close in value to the rejected contact sheet, but Butter has no film perforations, grease marks or red annotation layer — the resemblance is only "dark editing surface". Safe if we keep the surrounding chrome light and the accent out of the footage.
- Evidence: **[Observed]** screenshot, palette/type tokens, app UI in element videos, jury score. **[Inference]** 10px radii are estimated from the bitmap; the token tool lists 10/11/12/16/32/50/60 exactly.

**Anti-references (avoid — they match the rejected direction 3)**
- **reelmuse.ai** — https://www.reelmuse.ai/ — screenshot https://assets.awwwards.com/awards/submissions/2026/01/69594350759ae790725193.png — dark purple AI SaaS, glowing cards, generic creator-tool layout — `mcp__awwwards_search_sites --query "video editing"`.
- **Nereo** — https://www.nereo.io/ — screenshot https://assets.awwwards.com/awards/submissions/2026/10/6ad04befa9be9880762291.jpg — dark AI video platform with purple gradient CTA — `mcp__awwwards_get_site_details --slugs nereo`.
- **Veo3 AI / Flow AI** — https://www.veo3ai.io/flow-ai — screenshot https://assets.awwwards.com/awards/submissions/2026/11/6aeb0055a208e926055278.png — black sidebar shell plus violet accents and prompt chips; the shell is usable, the skin is the cliché — `mcp__awwwards_search_sites --query "video ai"`.

### Ranked shortlist (top 5)
1. **Butter** — exact category match and an actual SOTD: video editor, timeline ruler, clip blocks, light chrome around a black canvas; 7.5/10.
2. **Woday** — closest structural match for an app screen: dark rail, white work area, list, detail rail; calm density with an Inter-class grotesque.
3. **DOT Audio Recorder** — closest audio atmosphere: waveform, clip metadata table, paper/black/red; use red only as a state token.
4. **The Bluejack Group Dashboard** — best proof that dense operational UI can look premium: micro-labels, giant numerals, tabs, hairlines.
5. **SQSP Weekly** — best list/approval row pattern: soft rows, status pill, rank, one dark primary action.

Honorable mentions: **NBR** (transcript-density precedent), **Dorot** (timeline/range interaction), **Serus** (status language), **Viture** (dead link), **VibeMe** (shell only).

### Inferences
- The transferable premium signal across the corpus is **restraint plus one strong structural idea**, not decoration: a single work surface, one accent, hairline rules, and typography doing the hierarchy.
- The strongest app references split by surface: **Butter** is a near-black editing canvas with light chrome; **Woday** and **Bluejack** are light work areas with a dark rail or brand band. Both models support a calm operational UI. A full dark marketing page is the rejected SaaS cliché; a dark *canvas* is not.
- Awwwards' "Elements" corpus is thin for app internals; site screenshots are the better evidence source.

### Gaps
- No Awwwards site found for a **transcript review** or **A/B take comparison** tool. Queries `transcription`, `clips`, `captions`, `video player` returned no relevant app UI.
- `mcp__awwwards_search_elements` returned 0 results for `video player`, `sidebar`, `status`, `form`, `upload`, `audio`, `progress`, `list`, `player`; only `dashboard` and `timeline` returned items. Element coverage is marketing-component heavy.
- Element image URLs are not printed by `mcp__awwwards_get_site_elements` (only inline images), so Woday element images have no citable URL.

## What are the palettes, technologies, design elements and jury scores of the top candidates?

### Takeaway
Of the six top candidates, five have usable palette/type evidence; NBR's live DOM was not scannable. **Aggregate jury scores exist only for final SOTD entries**, not nominees: Butter returns 7.5/10, while DOT, Woday, Bluejack, SQSP, NBR, Serus and Linearity return `score: null` in `mcp__awwwards_get_site_details` and `mcp__awwwards_compare_sites`. Rank by design fit, not by score.

### Cited Findings

**Palette and type (observed through `mcp__awwwards_export_design_tokens`)**
- Butter: official palette `#1E1E1E` / `#F7F7F7` — https://www.awwwards.com/sites/butter/; DOM `#0f0f0f`, `#1e1e1e`, `#b6b6b6`, `#ebebeb`, `#fafafa`, `#808080`; `DieGrotesk` 400 and `ABCDiatype` 400; 13–107px; positive tracking 0.34–0.73px on labels; radii 5/8/10/11/12/16/32/50/60.
- DOT: `#f2f0ea` ground, `#0a0908` ink, `#da291c` accent, `#ededed`, `#cfcfcf`; `Uncut Sans` 400/500/700; body 14/16/18px; display 45/63/72/81/88px; tracking down to −1.76px; radii 8/16/24/999.
- Woday: `#000000`, `#ffffff`, `#0000ee`, `#666666`, `#f5f5f5`; `Inter Display` 400/600/700, 14–80px; tracking −0.32 to −3.2px; radii 10/20/30/120. `Inter` 700 at 18/30px.
- Bluejack (live DOM, conflicting theme): `#1b1b22`, `#14181e`, `#9aa1a9`, `#ffffff`, `#5d5d6b`, `#5b33f0`, `#0000ee`, `#c0392b`, `#f0f0f0`; `DM Sans` 400/700/800 at 9.5–15.5px, `Inter` 400–800 at 10.5–46px, `Newsreader` serif 15/24px, `ui-monospace` 12.5px; tracking 1.14–1.5px on micro-labels; radii 3–18px.
- SQSP Weekly: `#050607`, `#505151`, `#ffffff`, `#efefef`, `#0c0c0c`, `#888888`; `Saans` 400/500, 12–30px body and 52.72/85.12px display; tracking −0.16 to −0.3px; radii 10/50/300.
- NBR: exact palette/type **unknown** — token scan returned 3 nodes (`#000000`, `Times New Roman`). Screenshot-observed only: white ground, black text, navy/teal/red accents, serif headlines, sans small caps.

**Typography and density**
- Butter uses a single 400-weight grotesque at UI scale; hierarchy comes from size and spacing, not weight. The app frame is light, the canvas black, and the timeline labels small. This is the best model for a calm editing surface (visual observation; exact app type sizes not extracted).
- DOT body 18px is unusually large for an app; the app window uses smaller text than the marketing page, so adopt the smaller end. Display scale is marketing-only.
- Woday app screenshot: comfortable single-line rows, roomy padding, small chips, large window radius; list density is the useful target (visual estimate, not measured).
- Bluejack app: 9.5–12px uppercase labels with 1.1–1.5px tracking (exact, from DOM tokens), large numerals, tight gutters, 1px rules. This is the best match for "dense but calm".
- SQSP: soft list rows with small gaps, 10px card radii and 50px pill radii (exact radii from tokens; row heights are a visual estimate).
- NBR: multi-column grid, small meta labels, a wide player block, text-first hierarchy (visual description, not measured).

**Design elements listed by Awwwards**
- Butter: Timeline (video), Home (video), Navigation (video), Footer (video) — `mcp__awwwards_get_site_elements --slug butter`. Timeline, Home and Navigation all show the working editor; this is the only candidate whose element set is app UI rather than marketing sections.
- DOT: "Sunrise hero over a real video of the app", "One price: free to try, $49 to keep", "How it works: a bento of four cards", "Catch the next one: a waveform into the closing call to action", desktop app screenshot — https://www.awwwards.com/sites/dot-audio-recorder/. Only the app screenshot and waveform are app-transferable.
- Bluejack: Login, Concierge Widget, Website Stats, Summary (Home), AI Presence Tracker, Email Warming Dashboard — `mcp__awwwards_get_site_elements --slug the-bluejack-group-dashboard`.
- Woday: Feature, Footer, Pricing, CTA, FAQ — `mcp__awwwards_get_site_elements --slug woday`. All marketing sections; the app UI is in the OG screenshot, not the element list.
- SQSP Weekly, NBR, Serus: `elementsCount: 0` — `mcp__awwwards_get_site_details`.
- Technologies: Butter's Awwwards tag list has 9 entries — Business & Corporate, Mobile & Apps, Web & Interactive, App Style, 3D, Filters and Effects, WebGL, React, P5.js — https://www.awwwards.com/sites/butter/. Do **not** copy the stack; only the visual language transfers to Razor/plain CSS. DOT's page lists Music & Sound, Technology, Typography, Video, Sound-Audio, CSS, HTML5, Vanilla JS — https://www.awwwards.com/sites/dot-audio-recorder/. MCP `technologiesCount` was `0` for Woday, Bluejack, SQSP, NBR, Serus. Other stacks: unknown.

**Jury scores**
- Butter: **7.5/10 SOTD**, Design 7.38, Usability 7.56, Creativity 7.56, Content 7.69 — https://www.awwwards.com/sites/butter/ and `mcp__awwwards_get_site_details --slugs butter`. Jury votes observed on the page range 6.80–8.00.
- Cerebrium: 7.39/10 (Design 7.33, Usability 7.43, Creativity 7.38, Content 7.55) — `mcp__awwwards_get_site_details --slugs cerebrium`.
- Telescope: 7.75/10 (Design 7.88, Usability 7.36, Creativity 8.19, Content 7.55) — `mcp__awwwards_get_site_details --slugs telescope`.
- `score: null`, `juryDimensions: null` for DOT, Woday and Bluejack in `mcp__awwwards_compare_sites --slugs dot-audio-recorder --slugs woday --slugs the-bluejack-group-dashboard`; also null for SQSP, NBR, Serus, Linearity, Viture and VibeMe in their details calls.
- DOT's public page lists individual member votes of 6.40, 7.30, 7.80, 9.40, 7.90, 6.90, 7.40, 7.10, 7.70 — https://www.awwwards.com/sites/dot-audio-recorder/. No aggregate score is shown for nominees.
- Known statuses: Butter SOTD Sep 28 2026; Cerebrium SOTD Sep 10 2026; Telescope SOTD Jul 15 2025; DOT Nominee Oct 31 2026; Bluejack Nominee 2026; Woday Nominee; SQSP Weekly Nominee; NBR Nominee 2022; Serus Honorable Mention Oct 1 2026; Linearity Honorable Mention Aug 9 2026; Viture Honorable Mention Sep 26 2022.

**Design brief tool output (`mcp__awwwards_create_design_brief`)**
- Called once with goal: "An operational local web app for solo creators that turns a raw talking-head recording into an approved rough cut: projects list and import, transcript review, take comparison, approval, export."; slugs `dot-audio-recorder`, `woday`, `the-bluejack-group-dashboard`, `sqsp-weekly`, `nbr-national-business-review`; six constraints (operational screens not marketing, Razor + plain CSS, offline/self-hosted open fonts, no WebGL/scroll storytelling, dense states and long text, WCAG 2.2 AA).
- Cited direction returned: "For [goal], draw on the observed evidence without copying a single source." Shared signals, outliers, palette and technology signals were all **empty**; motion was **unavailable** for all five.
- Evidence limitations recorded verbatim: each source had `detail: cached`, `motion: unavailable`, `elements: cached`, `structure: not_requested`.
- Therefore the brief is **not a usable synthesis**. It confirms provenance only. The direction in these notes is my synthesis from the screenshots and token scans.
- Butter was found after the brief ran, so it is **not** in the brief's source list. It would be the strongest source: only SOTD in the set with a real video-editing timeline.

### Inferences
- A composite direction that fits the product: **warm paper or off-white chrome around a near-black editing surface, near-black text, a dark navigation rail, one signal accent, hairline rules, small radii, Inter-class grotesque for controls, serif for transcript body**.
- Butter and Woday pull in opposite but compatible directions: Butter says let the media carry all color; Woday says use chips and one red-orange metadata line for state. Combine them by keeping interface accents to one hue and never tinting the footage.
- Candidate accent: DOT red `#da291c` or Bluejack red `#c0392b`, used only for record/alert/active states; Bluejack navy/cobalt is too brand-specific to copy.
- Self-hosting: Inter, DM Sans, Newsreader and Geist have open-source distributions; **verify licenses before shipping**. Uncut Sans, Saans, Reckless, FontSeasonSans, DieGrotesk and ABCDiatype are not known to be open-license — assume commercial until checked.

### Gaps
- No Awwwards motion durations/easings for these six; the brief reported motion unavailable. Do not invent transition timings.
- NBR exact colors and fonts could not be extracted; values quoted for NBR are visual approximations, not hex facts.
- Bluejack's DOM palette conflicts with its screenshots; the true app theme is unresolved.
- Nominee entries expose **no aggregate jury score**, only SOTD entries do.

## Are there curated collections that match?

### Takeaway
No curated collection is a strong match for an **operational app UI**. Awwwards collections are marketing-page- or element-centric. The closest titled collections are "Video and Audio Players", "Handy Tools and Apps for Designers", "Dark Mode in Websites and Apps", "Inspiring UX Design" and "Minimal", but their contents are mostly older sites or element-only galleries the tool cannot enumerate.

### Cited Findings
- **Video and Audio Players** (`awwwards/video-and-audio-players`): 95 items, but only **2 site cards** on page 1 — Earth Eclipsed (2021, Honorable Mention) and Ali Ali (2020, Developer Award + Site of the Month). Both pre-2022 and neither is an app UI — `mcp__awwwards_get_collections --slug video-and-audio-players`.
- **Handy Tools and Apps for Designers** (`awwwards/tools-apps-platforms-worth-trying`): 0 site cards, 194 element items — `mcp__awwwards_get_collections --slug tools-apps-platforms-worth-trying`. Element items are not listed by the tool; contents unknown.
- **Inspiring UX Design** (`awwwards/inspiring-ux-design`): 0 site cards, 8 element items — `mcp__awwwards_get_collections --slug inspiring-ux-design`.
- **Dark Mode in Websites and Apps** (`awwwards/dark-mode`): 0 site cards, 29 element items — `mcp__awwwards_get_collections --slug dark-mode`.
- **Minimal** (`awwwards/minimal`): 18 site cards, mostly 2013–2016; newest are fanfanfan (2021) and Serino (2021). Marketing/portfolio work, not app UI — `mcp__awwwards_get_collections --slug minimal`.
- Relevant collections that exist but were not opened: "Music Interfaces", "Web Audio API and Audio Visualization", "Film TV and Game Interfaces", "Code Editors and Online Front-end Tools", "Forms & Semantic Forms", "Search Filters" — `mcp__awwwards_get_collections --page 2` and `--page 3`.
- `mcp__awwwards_get_collections --slug black-and-white-websites` returned HTTP 404 despite being listed on page 1. Broken collection link.

### Inferences
- Use collections for **component-level** inspiration only: music interfaces for transport/waveform controls, forms for setup/import, loading animations for job progress.
- For app-screen inspiration, site-level entries (Butter, Woday, Bluejack, SQSP, NBR) are more useful than any curated collection. The "Video and Audio Players" page-1 window is stale: it surfaces 2020–2021 marketing sites, not the 2026 video-editor entries found by award-filtered search.

### Gaps
- The collection tool does not expose its element-item list, so "Handy Tools and Apps", "Dark Mode" and "Inspiring UX Design" cannot be assessed beyond counts.
- No curated collection named for dashboards, productivity apps or operational UI was found across four index pages.

---

### Method notes: failures and limits
- Butter was found late, through `mcp__awwwards_search_sites --tags app-style --award sotd`; earlier broad queries ("video editing", "video ai") returned only generic AI SaaS. Award-filtered searches were more productive than free text.
- `mcp__awwwards_capture_live_site` failed for `https://plastic.audio/dot/` with "PNG dimensions exceed the terminal image limit", for both full-page and forced viewport captures. Screenshots were read from Awwwards OG/element assets instead.
- `mcp__awwwards_get_site_details --slugs a b c` rejects space-separated values; repeat `--slugs` per slug.
- `mcp__awwwards_export_design_tokens` reached its 800-node cap (`nodesTruncated: true`) on DOT and Viture; values may be incomplete.
- `mcp__awwwards_search_sites` cannot deep-paginate; first-page results only.
- No paid services, sign-ups, downloads or repository edits were performed. Only this notes file was written.
