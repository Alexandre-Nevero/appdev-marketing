# Premium peer in-app interfaces (video tools and operational peers)

This is read-only research: no logins, sign-ups, paid services, builds, or repository assets were used.

**Search-method note.** The prescribed DuckDuckGo HTML endpoint returned a bot challenge (“Select all squares containing a duck”) and empty result pages, so I did not use it further and did not attempt to solve the challenge. Discovery then used Bing HTML plus direct official URLs. Every retained claim was checked against the vendor page, help article, changelog, or official screenshot linked beside it. The Awwwards/Inspo MCP endpoint was reachable (`mcp__inspo_get_filters --help` succeeded), but its archive is website/marketing design, not in-app product UI; the Awwwards/Inspo slices belong to the other researchers. No Awwwards or Inspo evidence is used below.

**Scope.** “In-app UI” means the product surface, not the marketing page. Where the only public image is an official marketing render of the app, that is stated. Screenshot dates are given where the source gives one; otherwise “capture date unknown” means the image may be older than the page.

## What does each peer's in-app UI look like on the screens we need?

### Takeaway

The strongest matches are not the flashiest marketing sites. They are products that make one working surface carry the whole job: **Descript** makes the transcript the edit surface; **Gling** makes proposed cuts visible and reversible; **Frame.io** makes review state and version comparison explicit; **Riverside** shows a complete operational editor shell with honest saving/error feedback. **Screen Studio** is the best craft reference for restrained dark chrome around a large canvas, but its timeline editing model is much heavier than our rough-cut plan screen needs.

### Candidate register

#### 1. Descript

- **Live URL / surface:** `https://www.descript.com`; help center `https://help.descript.com`. Surface: in-app UI, captured in official help-center screenshots. Relevant screens: project list (Drive), import/transcription, transcript review.
- **What it looks like:** The Drive is a warm off-white workspace (`#FAF8F7` sampled from the screenshot) with a white left sidebar, a centered search field, a black **New project** button, and a project grid of white cards with video thumbnails, duration in the lower-right, collaborator count, and date/time metadata. The editor is a white script panel plus video preview and transport, with a black **Export** button top-right and a small violet accent (`#4030F0`–`#5050F0` sampled) on primary actions. The transcript is the main object; the wordbar sits at the bottom of the script.
- **Similarity:** Closest product model to our **Source review** and **Cut-plan review**: text is the working representation of the recording, and edits are non-destructive. The Drive is a direct peer for our **Projects/import** list.
- **Premium cues observed:** Warm paper-white instead of sterile white; very few accent colors; compact 12–14px UI type; soft 8–12px radii; low-contrast borders; content thumbnails do the color work. The interface feels expensive because the chrome recedes, not because it is decorative.
- **What transfers:** Three-part editor shell (transcript / preview / inspector); project cards with duration and state metadata; sync indicator in the top-left; non-destructive “restore removed media”; explicit empty/processing/error copy in help docs.
- **What does not transfer:** Word-level transcript editing tied to media timing, waveform wordbar, and multi-track scene/layer editing are heavy client-side models. We need a reviewable transcript and range list, not a full text-based NLE.
- **Evidence quality / date:** Official help-center captures; exact capture date unknown, docs current in 2026. Visual details are observed; density/radius judgments are inference from the image.
- **Sources:** [Drive view guide](https://help.descript.com/descript-tour/drive-view.md); [Navigating Descript](https://help.descript.com/descript-tour/navigating-descript.md); [Drive screenshot](https://mintcdn.com/descript-5bf56f3f/x_o3AVZ-HKjw1TIM/images/external/descript-37656854786061-c10bec9d7d.png?fit=max&auto=format&n=x_o3AVZ-HKjw1TIM&q=85&s=4e3e9c52e5b8430e604747a5350a3603); [Editor screenshot](https://mintcdn.com/descript-5bf56f3f/x_o3AVZ-HKjw1TIM/images/external/descript-37656838379405-d245893a27.png?fit=max&auto=format&n=x_o3AVZ-HKjw1TIM&q=85&s=8cadde9882a0d71e195c969b30bd5020); [Edit like a doc](https://help.descript.com/getting-started/edit-like-a-doc.md); [Automatic transcription](https://help.descript.com/script-editing/automatic-transcription.md); [Save/sync](https://help.descript.com/working-in-projects/save.md); [Font stack](https://www.descript.com) (`--font-booton`, `--font-brett`, `--font-gamuth-display`).

#### 2. Gling

- **Live URL / surface:** `https://www.gling.ai`; app `https://app.gling.ai/app`. Surface: in-app editor, shown in an official marketing screenshot. Relevant screens: import, AI rough-cut review, keep/remove takes, export.
- **What it looks like:** A black stage (`#000000` sampled) with white video cards and a horizontal thumbnail-strip timeline. Proposed cuts are marked in hot pink/magenta (`#F80858` sampled), with small callouts such as “2 more cuts” and “2.4 sec silence.” Right-side white toggle cards offer **Cut Bad Takes** and **Jumpcut Zoom** with checkmarks. A separate panel reviews bad takes, silences, and filler words; the creator keeps or restores any take. The text-based trimmer lets the creator edit transcript text and have the video follow.
- **Similarity:** The closest workflow match in the set: import one talking-head recording, let AI propose cuts, review those cuts, keep or restore, then export. This is almost our product’s core loop.
- **Premium cues observed:** Radical black/white contrast, one hot accent, thumbnail strips rather than a dense NLE timeline, short verb-led labels, and visible counts (“2 more cuts,” “2.4 sec silence”). The interface reads as an editorial decision surface, not a generic upload tool.
- **What transfers:** Cut markers as first-class UI state; per-suggestion keep/restore; plain-language reason labels (“silence,” “bad take,” “filler”); a “review before export” gate; a small number of global toggles for suggestion categories.
- **What does not transfer:** The black stage and pink marks are close to the user’s rejected film contact-sheet direction if used as decoration. Use them as **state**, not as film-edge bands or grease-pencil styling. Do not copy the thumbnail-strip timeline; our plan is a list of ranges with A/B take comparison.
- **Evidence quality / date:** Official screenshot; capture date unknown and may be 2024-era, so treat the visual as directional. The current page copy (updated 2026) still describes the same review loop.
- **Sources:** [Homepage](https://www.gling.ai/); [Save Time page](https://www.gling.ai/save-time); [Timeline screenshot (AVIF, viewed after local decode)](https://cdn.prod.website-files.com/661e4b87a937b4e02f561ea5/662768f91ab0a14385a5cc26_st1.avif); [Upload screenshot (AVIF)](https://cdn.prod.website-files.com/661e4b87a937b4e02f561ea5/6626129105c513450c64b0de_Upload%20Your%20Raw%20Recording.avif).

#### 3. Frame.io

- **Live URL / surface:** `https://frame.io`; help `https://help.frame.io`. Surface: in-app file grid, player, comments rail, comparison viewer, transfer manager. Relevant screens: project list, review/approval, version comparison, job progress.
- **What it looks like:** A near-black product UI (`#12141E` and `#1F2332` sampled from the V4 player; `#000000` in the share player). The file grid is a dark card grid with thumbnail, star rating, keyword chips, and metadata. The player is a dominant video canvas with a narrow left icon rail and a right comments panel; timestamps are yellow badges (`#F8C000` sampled), resolved comments use a green check, and the send/primary control is violet-blue (`#5B53FF` sampled). The comparison viewer puts two assets side by side with linked zoom and playback; static assets add overlay/slider and pixel-difference views.
- **Similarity:** The best public reference for **review and approval**, **version comparison**, and **transfer progress**. It is a review platform rather than an editor, so it maps to our approval and export states more than to our transcript screen.
- **Premium cues observed:** Dark, low-chroma surfaces; hairline separators; tiny 12–13px metadata; content thumbnails supply color; one violet primary and one yellow time accent; comments feel attached to the frame rather than to a generic activity feed.
- **What transfers:** A sticky approval bar with explicit **Needs Review / In Progress / Approved**; a separate approver decision **Approved / Needs Work**; notification on status change; version stack with “compare versions”; side-by-side linked playback; a comments rail with timestamp chips; transfer table with **In Progress / Completed**, per-asset progress, cancel, and a log.
- **What does not transfer:** Frame-accurate comment pins, pixel-difference comparison, full-screen player chrome, and checksum/log tooling for desktop batch transfers are too heavy for a local MVC app. Copy the state model and information hierarchy, not the player.
- **Evidence quality / date:** V4 help articles dated September–October 2026; screenshots from 2024–2026. Strong.
- **Sources:** [File-management screenshot](https://cdn.sanity.io/images/s6lu43cv/production-v4/7b29d8d228b95c915a72e1f9af07e60a164131eb-1056x745.png?w=2400&h=1693&q=80&auto=format&fit=max); [Share-player screenshot](https://cdn.sanity.io/images/s6lu43cv/production-v4/56be069f6a33d56f51d21d721eada2449ddf424b-3840x2160.png?w=2400&h=1350&q=80&auto=format&fit=max); [Player screenshot](https://cdn.sanity.io/images/s6lu43cv/production-v4/ddd9d393b97e3c190188b3fb01fe5ad1706b4269-3840x2160.png?w=2400&h=1350&q=80&auto=format&fit=max); [Anchored-comments screenshot](https://cdn.sanity.io/images/s6lu43cv/production-v4/0810022e8c3628fce1697fb3b0ec8387af2f3b2f-2160x1000.png?w=2400&h=1111&q=80&auto=format&fit=max); [Player status labels](https://help.frame.io/en/articles/9105311-player-page-features); [Approval decisions](https://help.frame.io/en/articles/12242607-adobe-workfront-integration-overview); [Versioning](https://help.frame.io/en/articles/9101068-versioning-in-frame-io); [Comparison viewer](https://help.frame.io/en/articles/9952618-comparison-viewer); [Transfer log](https://help.frame.io/en/articles/14501692-how-to-transfer-upload-download-in-frame-io-drive).

#### 4. Riverside

- **Live URL / surface:** `https://riverside.com`; help `https://support.riverside.com`. Surface: in-app editor and recording studio. Relevant screens: transcript review, cut adjustment, track/source states, export.
- **What it looks like:** A near-black editor (`#0D0D0D` sampled). Left: transcript with timestamps (`00:51`, `01:06`) and speaker names, with small dot markers where words are removed. Center: video canvas with a blue `#1830F3` outline around the active speaker. Right: a narrow labeled rail (AI Producer, Tracks, Brand, Layout, Music, Captions, Uploads, Record, Images, Videos, Text). Top: project name, **Feedback**, **Share**, and a violet **Export** (`#714AF6` sampled). Bottom: transport, **Expand tracks**, **Hide timeline**, chapter markers, and a waveform with green and pink segments.
- **Similarity:** Closest complete **operational editor shell** to our Cut-plan review: transcript on the left, preview in the middle, tools on the right, timeline at the bottom. It is heavier than our plan screen but the layout logic transfers.
- **Premium cues observed:** Near-black neutral rather than blue-black; white transcript type with generous line height; one violet primary; one blue active-speaker state; restrained icon rail with labels; no card shadows.
- **What transfers:** Three-pane shell; transcript timestamps and speaker labels; active-range outline; per-track/source state; **Saving** text that must clear before export; red timeline alert with hover explanation; short error vocabulary (“Export failed,” “File missing,” “Recording deleted,” “Processing failed”).
- **What does not transfer:** Multi-track timeline, layout/brand controls, AI producer panel, and per-track audio editing. Our cut plan needs a range list, not a full timeline.
- **Evidence quality / date:** Official help screenshot dated August 2025 (visible in the file name); current help docs. Strong for layout, possibly one year old.
- **Sources:** [Editor screenshot](https://support.riverside.com/hc/article_attachments/29344969386781); [Editor overview](https://support.riverside.com/hc/en-us/articles/16673658517277-Riverside-editor-Overview); [Export-stuck/error states](https://support.riverside.com/hc/en-us/articles/6840323039901-I-can-t-export-my-edit-or-editor-is-stuck); [Upload errors](https://support.riverside.com/hc/en-us/articles/18746537967773-I-can-t-upload-files-in-the-editor); [Recording UI screenshot](https://cdn.prod.website-files.com/685be7dcd32275d3830651d3/685be7dcd32275d383066db0_record-it-image.webp); [Font stack](https://riverside.com) (`Inter-custom-woff2`).

#### 5. Screen Studio

- **Live URL / surface:** `https://screen.studio`. Surface: in-app editor, shown in the official 4.0 hero capture. Relevant screens: editor shell, inspector, timeline/export.
- **What it looks like:** A near-black canvas (`#08090C` sampled) with a large video preview, a thin top toolbar, a left vertical tool rail, and a right inspector with grouped controls (Background, Wallpaper, etc.). The bottom timeline has an amber clip block and violet/indigo zoom blocks (`#6050E0` sampled); primary export is a violet button. Type is the macOS system stack (SF Pro), not a custom brand face.
- **Similarity:** Not a rough-cut tool, but the best reference for **premium dark craft** and a focused inspector around a large canvas. It shows how to make a complex editor feel calm.
- **Premium cues observed:** Almost no chrome; one accent family; floating rounded panels with soft shadow; large negative space around the canvas; tiny labels and tabular numbers; no gradients or decorative cards.
- **What transfers:** Restrained panel system; one accent; large preview; inspector grouping; segmented controls; visual hierarchy that lets the recording be the only colorful object.
- **What does not transfer:** Zoom-block timeline, cursor/motion rendering, wallpaper/background composition, and live export preview. Those are the product’s core engine, not our plan review.
- **Evidence quality / date:** Official 4.0 hero (2026). Strong for visual craft.
- **Sources:** [Editor hero](https://screen.studio/landing/hero/hero-editor-frame.png); [Homepage](https://screen.studio); [System font stack](https://screen.studio) (`BlinkMacSystemFont, -apple-system…`).

#### 6. Tella

- **Live URL / surface:** `https://www.tella.com`; editor `https://www.tella.com/editor`. Surface: in-app editor, represented by an official marketing mock built from real UI markup (`data-mock-ui="true"`), not a live app capture. Relevant screens: editor/transcript, AI cut review, download progress.
- **What it looks like:** A light `#FDFDFD` workspace with 12px left rail labels (Cut, Layout, Zoom, Effects, Style, Subs, Audio), 230px side panels, 12px radius panels, indigo primary buttons (`bg-indigo-800`), an indigo-50 canvas, and a rose playhead (`rose-600`). The script panel shows removed words in gray strike-through and kept words in near-black; the timeline is built from word chips. A “Cut” panel offers **Mistakes**, **Silences**, and **Filler words** cards with counts and one-click removal. Brand accent is `#7D83FF` (from the page meta).
- **Similarity:** Strong for transcript-first review and explicit AI-cut suggestions; the official mock is close to our Source review screen. The light indigo system is also the closest to the “generic creator SaaS” direction the user rejected, so use it carefully.
- **Premium cues observed:** Very small type (12–13px), tabular numbers, 1px slate borders, 12px radii, subtle shadows, restrained indigo, and a single rose playback accent. Density is high but calm because each panel has one job.
- **What transfers:** The three-zone shell; word-level strike-through for removed speech; suggestion cards with counts; accept/decline review; “Saved” confirmations; download progress that names file, format, settings, and expected time.
- **What does not transfer:** AI agent chat, full multi-track timeline, and the indigo/rounded-card look if it becomes generic. The product’s own changelog shows the useful part is the state language, not the decoration.
- **Evidence quality / date:** Official 2026 marketing mock; DOM tokens are observed, but this is not proof of the live app’s final pixels. Changelog entries are current to November 2026.
- **Sources:** [Editor page raw markup](https://www.tella.com/editor:raw); [Changelog](https://www.tella.com/changelog); [Getting started](https://www.tella.com/docs/help/introduction/getting-started.md); [Font stack](https://www.tella.com) (`ABCOracle_Regular/Medium`).

#### 7. Cap

- **Live URL / surface:** `https://cap.so`; repo `https://github.com/CapSoftware/Cap`. Surface: native recorder UI, shown in an official marketing render; web dashboard not visually verified. Relevant screens: import/record, upload states.
- **What it looks like:** A white floating recorder card on a sky-blue desktop background, with tabs, toggles, a camera bubble, and a blue primary (`#5C95FF` sampled). The web product is a Next.js dashboard, but the desktop app is native Rust/GPUI, so the recorder chrome is not a web layout.
- **Similarity:** Local-first, open-source screen recorder with instant share links, transcripts, comments, and teams. Product philosophy matches our local/offline constraint more than the visual system does.
- **Premium cues observed:** Clean white floating panel, one blue accent, generous padding, simple toggles. It is friendly rather than luxurious.
- **What transfers:** Explicit upload/processing state vocabulary; error object with code, message, hint, docs; webhooks for ready/errored; “upload while recording” honesty about when a link exists.
- **What does not transfer:** Native recorder chrome and GPUI interaction model. The web library/dashboard was not captured publicly.
- **Evidence quality / date:** Official current README/landing render; API docs current. Visual evidence is a marketing render, not a live app capture.
- **Sources:** [Landing screenshot](https://raw.githubusercontent.com/CapSoftware/Cap/refs/heads/main/apps/web/public/landing-cover.png); [README](https://raw.githubusercontent.com/CapSoftware/Cap/main/README.md); [Cap docs/state model](https://cap.so/llms.txt); [Cap features](https://cap.so/features).

#### 8. Kapwing

- **Live URL / surface:** `https://www.kapwing.com`; help `https://www.kapwing.com/help`. Surface: in-app editor, captured in official help screenshots. Relevant screens: import, editor/timeline, export.
- **What it looks like:** A very dark editor (`#101010`/`#202020` sampled). Left icon rail with numeric badges, top bar with project title and a small autosave line (“Last edited a few seconds ago”), right inspector, bottom timeline with thumbnails, and a bright cyan/teal **Export** (`#20E0D0` sampled). Type is Open Sans (loaded from Google Fonts in the observed page).
- **Similarity:** Dense web editor for social video; useful for the mechanics of a tool rail, autosave, and a persistent export action, not for premium restraint.
- **Premium cues observed:** High contrast and clear grouping, but the screen is busier and more “tool-heavy” than Descript, Tella, or Screen Studio. Include it as an operational reference, not an aesthetic north star.
- **What transfers:** Autosave status with a relative timestamp; tool rail with counts; export always visible; panel/timeline separation.
- **What does not transfer:** Full multi-track canvas/timeline editing, sticker/text effects, and the bright cyan-on-black look, which can read as consumer editing software.
- **Evidence quality / date:** Help screenshots dated February–March 2025; the top hero image is from 2022 and should be treated as outdated. Visual details from the 2025 panels are current enough for layout.
- **Sources:** [Studio guide](https://www.kapwing.com/help/getting-started-with-the-kapwing-studio/); [Audio-panel screenshot](https://www.kapwing.com/help/content/images/2025/02/CleanShot-2025-02-26-at-16.06.02.png); [Top studio image (2022)](https://www.kapwing.com/help/content/images/size/w960/2022/03/1920-1080-1.png); [Font loading](https://www.kapwing.com) (Open Sans via `fonts.gstatic.com`).

#### 9. CapCut (web)

- **Live URL / surface:** `https://www.capcut.com/tools/online-video-editor`. Surface: in-app import and export, captured in official page screenshots. Relevant screens: import/upload, export.
- **What it looks like:** A dark `#202023` workspace with a media panel, canvas, and timeline. The upload menu uses tabs for **Project / Cloud** (observed) and source buttons for **Local**, **Dropbox**, **Google Drive**, plus a format/size note. A small line reads “Saved in Myspace · Change,” making the save location explicit. The export modal is a dark sheet titled “Your video is ready!” with destination rows, a file summary, resolution/frame-rate/format settings, and a download action.
- **Similarity:** Consumer web editor; useful for import source choice and export summary, not for calm density.
- **Premium cues observed:** Teal/cyan accent, clear source choices, explicit export facts. It is functional and high-density, not premium in the Screen Studio sense.
- **What transfers:** Show the selected file, source, destination, and export facts before committing; show save location next to the project name; put export destinations in one list.
- **What does not transfer:** Template/effects marketplace, multi-track timeline, and the teal-on-charcoal consumer look.
- **Evidence quality / date:** Official page screenshots; capture date unknown, page current in 2026. No individual screenshot date.
- **Sources:** [Online editor page](https://www.capcut.com/tools/online-video-editor); [Upload menu screenshot](https://p16-seeyou-sg.ibyteimg.com/tos-alisg-i-2zwwjm3azk-sg/6147f33f957d479596b31bd21499d091~tplv-2zwwjm3azk-compress:q75.image); [Editor screenshot](https://p16-seeyou-sg.ibyteimg.com/tos-alisg-i-2zwwjm3azk-sg/7f9dcfeff8364df1b1a33a3db734e226~tplv-2zwwjm3azk-compress:q75.image); [Export modal screenshot](https://p16-seeyou-sg.ibyteimg.com/tos-alisg-i-2zwwjm3azk-sg/a770b1b182aa47079595f6acd6b5aa0e~tplv-2zwwjm3azk-compress:q75.image).

#### 10. Loom

- **Live URL / surface:** `https://www.loom.com`. Surface: marketing/recording campaign page; the in-app video library was not visually verified. Relevant screens: recording overlay, share/watch page, transcripts/comments (documented, not captured).
- **What it looks like:** The homepage shows a campaign poster of a desktop recording session and a share/watch experience, plus copy about transcripts, comments, tasks, CTAs, and viewer insights. I did not find a public, official screenshot of the logged-in library.
- **Similarity:** Category baseline for async screen-recorded messages. Useful for feature vocabulary (transcript, comments, tasks, viewer insights), not for a verified visual system.
- **Premium cues observed:** Unknown from in-app evidence. The marketing page is light and friendly; do not infer the app from it.
- **What transfers:** The idea that a recording has a transcript, comments, and viewer state attached to it; export/share destinations.
- **What does not transfer:** The recording bubble overlay and consumer share-page aesthetics; neither helps an operational rough-cut planner.
- **Evidence quality / date:** Weak. Only marketing/campaign imagery and product copy; no logged-in library capture. Treat all visual claims as gaps.
- **Sources:** [Homepage](https://www.loom.com); [Screen-recorder page](https://www.loom.com/screen-recorder); [Campaign poster](https://cdn.sanity.io/images/pvn35iyy/production/1a608cd404baee2c346aa5afd28f9b1114ec79fa-2400x1254.png); [Loom support index](https://support.atlassian.com/loom).

#### 11. Linear (non-video operational reference)

- **Live URL / surface:** `https://linear.app`; design essay `https://linear.app/now/behind-the-latest-design-refresh`. Surface: in-app UI, official before/after screenshots. Relevant screens: dense list/board, status system, navigation.
- **What it looks like:** A near-black interface with a dimmer navigation sidebar, compact rounded tabs with smaller icons, status dots, priority icons with counts, segmented filters, and softened borders. The refresh article shows the old bright label chips and full-width tabs against the new dim, compact versions.
- **Similarity:** The best reference for **calm density** in an operational tool with many states. It is not a video product, but its list/status/navigation discipline maps directly to project and job lists.
- **Premium cues observed:** Warm-gray dark palette (instead of blue-black), reduced icon usage, smaller icon sizes, no colored team-icon backgrounds, fewer separators, and hierarchy through contrast rather than boxes. Inter Variable is the UI face.
- **What transfers:** “Don’t compete for attention you haven’t earned”: dim navigation, keep the working area brightest; compact tabs; status dot + text; soften borders; reduce icons; one strong primary action.
- **What does not transfer:** Optimistic sync, offline-first data model, keyboard-heavy command system, and the full design-system component library. We need server-rendered pages, not a SPA.
- **Evidence quality / date:** Article dated March 12, 2026; screenshots from that article. Strong.
- **Sources:** [Design refresh essay](https://linear.app/now/behind-the-latest-design-refresh); [Sidebar comparison](https://webassets.linear.app/images/ornj730p/production/c1611af8f3780f2dc05100205c7a2cf9c43e51a2-2352x1280.png?q=95&auto=format&dpr=2); [Tab comparison](https://webassets.linear.app/images/ornj730p/production/36869cc79ec19741d75a35dd2beadf5d9d58e2c8-2352x1600.png?q=95&auto=format&dpr=2); [Brand guidelines](https://linear.app/brand); [Inter Variable](https://linear.app) (`InterVariable.woff2`).

#### 12. Raycast (non-video operational reference)

- **Live URL / surface:** `https://www.raycast.com`; redesign post `https://www.raycast.com/blog/a-fresh-look-and-feel`; 2026 release `https://www.raycast.com/blog/the-new-raycast`. Surface: in-app launcher UI, official screenshots. Relevant screens: command list, action bar, toast/status.
- **What it looks like:** A near-black glass window (`#0B0B0B`/`#111111` sampled), one dominant search field, grouped result rows with icon + title + subtitle, right-aligned shortcut hints, and a bottom action bar that consolidates actions, navigation title, and toasts. Compact mode blends the chrome away.
- **Similarity:** Not a video product, but the best reference for a **single focused list with actions** and for putting status/toasts inside the working window instead of in a separate notification area.
- **Premium cues observed:** One search field; large leading icons; strong selected-row contrast; shortcut hints as quiet metadata; no decorative borders.
- **What transfers:** Bottom action bar for the current selection; inline toast; shortcut hints only where they are stable; grouped list sections; one dominant input.
- **What does not transfer:** Keyboard-first command launcher, global hotkey model, and glass/Liquid Glass effects. Our app is a mouse-and-form web workflow.
- **Evidence quality / date:** Official 2022 and 2026 posts; screenshots current to May 2026. Strong for patterns, not category similarity.
- **Sources:** [Fresh look and feel](https://www.raycast.com/blog/a-fresh-look-and-feel); [The New Raycast](https://www.raycast.com/blog/the-new-raycast); [App screenshot](https://www.raycast.com/uploads/blog-new-raycast/app.png); [Feature screenshot](https://www.raycast.com/uploads/blog-new-raycast/new-features.png).

### Ranked top 5

1. **Descript** — the closest premium match to our transcript-first source review and project list; warm neutral surfaces, one violet accent, and honest sync/restore states.
2. **Gling** — the exact AI rough-cut review loop: proposed cuts, keep/restore, plain-language reasons, and a review-before-export gate.
3. **Frame.io** — the best-documented review/approval and version-comparison state model; copy the status vocabulary and comparison logic, not the heavy player.
4. **Riverside** — the best operational editor shell: transcript + canvas + labeled rail + timeline, plus specific saving and failure states.
5. **Screen Studio** — the best dark-craft reference: restrained chrome, one accent, inspector panels, and a large canvas that carries the color.

**Tella** is a close sixth. Its light indigo system is premium in execution but sits nearest the rejected generic creator-SaaS direction; use its state language and panel discipline, not its palette alone.

### Cited findings

- Descript’s Drive has Home/Recents/Shared views, a search header, Record/New project actions, project actions, and Trash with 30-day restore — [Drive view](https://help.descript.com/descript-tour/drive-view.md).
- Descript has no Save button; a top-left spinner shows cloud sync and can be hovered for status — [Save/sync](https://help.descript.com/working-in-projects/save.md).
- Descript’s transcript is directly linked to media; deleting text removes media, and **Restore removed media** brings it back — [Edit like a doc](https://help.descript.com/getting-started/edit-like-a-doc.md).
- Gling analyzes bad takes, silences, and filler words, lets the creator review/restore, and exports MP4/MP3/SRT or an editor timeline — [Save Time](https://www.gling.ai/save-time); [Homepage](https://www.gling.ai/).
- Frame.io’s Status field offers **Needs Review**, **In Progress**, and **Approved**, and notifies all project users on change — [Player page features](https://help.frame.io/en/articles/9105311-player-page-features).
- Frame.io approvers can choose **Approved** or **Needs Work** in the viewer; reviewers can comment but cannot approve; decisions sync across platforms — [Workfront integration](https://help.frame.io/en/articles/12242607-adobe-workfront-integration-overview).
- Frame.io version stacks keep revisions in one thumbnail, expose version history, and open a side-by-side comparison viewer with linked zoom/playback and comments on either asset — [Versioning](https://help.frame.io/en/articles/9101068-versioning-in-frame-io); [Comparison viewer](https://help.frame.io/en/articles/9952618-comparison-viewer).
- Frame.io Drive’s Transfers tab uses **In Progress** and **Completed**, per-asset progress, cancel, and a log that records uploaded/verified/unverified/failed/canceled and resumes after interruption — [Transfer guide](https://help.frame.io/en/articles/14501692-how-to-transfer-upload-download-in-frame-io-drive).
- Riverside’s editor puts transcript left, canvas center, labeled tool rail right, and timeline bottom; the active speaker gets a blue outline and Export is violet — [Editor screenshot](https://support.riverside.com/hc/article_attachments/29344969386781).
- Riverside asks the user to wait until **Saving** disappears before export, and uses red timeline sections with hover explanations for deleted/missing/processing-failed media — [Export troubleshooting](https://support.riverside.com/hc/en-us/articles/6840323039901-I-can-t-export-my-edit-or-editor-is-stuck).
- Tella’s **Review mistakes** accepts/declines cuts one by one; **Cut & review** cuts all and lets the creator restore any — [Changelog, Oct 30 2026](https://www.tella.com/changelog).
- Tella’s download-progress window names the file, format, settings, and expected time; auto-save settings show a **Saved** confirmation; failed publishes show a clear message — [Changelog, Nov 6 2026](https://www.tella.com/changelog).
- Cap’s API exposes `uploading`, `ready`, and `errored` states, with `errored` reasons such as `download_timeout`, and errors carry `code`, `message`, `hint`, and `docs` — [Cap docs](https://cap.so/llms.txt).
- Linear’s 2026 refresh dimmed the sidebar, compacted tabs, reduced icon usage/size, removed colored team-icon backgrounds, softened borders, and warmed the gray palette — [Design refresh](https://linear.app/now/behind-the-latest-design-refresh).
- Raycast consolidates navigation title, toast, and contextual actions into a bottom action bar, with shortcuts shown beside actions — [Fresh look and feel](https://www.raycast.com/blog/a-fresh-look-and-feel).

### Inferences

- The premium feeling in these products comes more from **restraint and hierarchy** than from a distinctive illustration style: warm/cool neutral surfaces, one accent, small type, tabular numbers, few borders, and a large working canvas.
- The recurring operational pattern is **one primary work surface + one contextual rail + one status strip**. Descript and Riverside put the transcript left; Frame.io puts comments right; Gling puts category toggles right.
- Gling and Tella both treat AI output as a **set of reviewable proposals**, not an automatic result. That is the correct model for our “nothing removed without approval” rule.
- Frame.io’s status model is more mature than its visual model. The exact labels **Needs Review / In Progress / Approved** plus a separate approver decision **Approved / Needs Work** map cleanly onto our plan revision states.
- The user’s three rejected directions each over-index on a metaphor (film, paper, creator SaaS). The strongest references avoid metaphor and instead make state visible: cut markers, range chips, approval labels, progress logs.

### Gaps

- No public, official in-app screenshot of Loom’s logged-in library was verified; Loom visual claims are therefore limited to marketing/campaign imagery.
- Tella’s editor evidence is an official marketing mock, not a live app capture; the real app may differ in spacing and final color.
- Cap’s web library/dashboard was not publicly captured; only the native recorder render and API state docs were verified.
- Gling’s help center host (`help.gling.ai`) did not resolve, and no official upload-failure copy was found. Gling’s screenshot date is unknown and may be outdated.
- Descript’s exact app font mapping is not public; the site exposes Booton, Brett, and Gamuth Display, but which is used for which app text is not verified.
- Frame.io’s app font is not explicitly documented; the help center declares Inter, but the app could use a different stack.
- No public UI motion durations/easing tokens were found for any peer. Motion claims below are limited to described behavior, not measured timing.

## Which typefaces, palettes, density, state indicators and motion do they use, and what is publicly documented?

### Takeaway

Most peers do not publish a design system. The exceptions are **Vercel Geist** (fully public tokens and components), **Linear** (a detailed refresh essay with before/after images), and **Raycast** (design-principle posts). Everyone else can only be read from screenshots and help-center captures. Across the set, the consistent premium recipe is: **small UI type (12–14px), one accent, neutral surfaces, tabular numbers, hairline borders, and a large preview**. Dark mode is common in editing surfaces; light mode is common in project lists and transcript-first tools.

### Comparison table

| Product | Mode | Typeface | Palette (observed/sampled) | Density / spacing | State indicators / motion | Public design docs? |
|---|---|---|---|---|---|---|
| Descript | Light, warm | Booton / Brett / Gamuth Display (site CSS; app mapping unverified) | `#FAF8F7` canvas, `#FFFFFF` panels, `#4030F0`–`#5050F0` violet | 4-up project grid; 12–14px UI; 8–12px radii; soft borders | Sync spinner top-left + hover status; red transcript underline for misalignment; collab badge/duration on cards; no Save button | No design-system site found; help docs only |
| Gling | Dark stage + white cards | Unknown (Webflow `font-family: inherit`) | `#000000`, `#FFFFFF`, `#F80858` cut accent, warm neutral `#E4E0DD` | Thumbnail-strip timeline; large video cards; short labels; pill callouts | Pink cut markers; “2 more cuts” / “2.4 sec silence” counts; category toggles with checks; keep/restore | No public design system found |
| Frame.io | Dark | Inter in help center; app font not verified | `#12141E`, `#1F2332`, `#000000`, `#5B53FF` primary, `#F8C000` time badge | 12–13px metadata; three-pane viewer; hairline separators; 6–12px radii | Status labels; green resolved check; yellow timestamp chips; transfer states; hover preview; JKL speed | No public design-system site found; mature help docs |
| Riverside | Dark | Inter (custom WOFF2) | `#0D0D0D`, `#714AF6` primary, `#1830F3` active outline | High density; transcript 14px-ish; labeled rail; timeline always visible | **Saving** text; red timeline alert with hover reason; “Export failed”; per-track states | No public design system found |
| Screen Studio | Dark | macOS system stack (SF Pro) | `#08090C`, `#15171C` panels, `#6050E0` accent | Large canvas; narrow inspector; tiny labels; 8–12px panel radii | Toggle/slider states; amber/violet timeline blocks; no documented progress UI | No public design system found |
| Tella | Light by default, dark mode via `prefers-color-scheme` | ABC Oracle (brand) | `#FDFDFD`, `#7D83FF` brand; Tailwind `indigo-800`, `indigo-50`, `slate-200/500/950`, `rose-600` | 230px panels; 12–13px text; 8px rail labels; 12px radius; 140px timeline | Strike-through removed words; count cards; accept/decline; **Saved**; download progress with ETA; clear failure copy | No public design-system site found |
| Cap | Light recorder | Custom `ht-sans`/`ht-geist` on marketing site; native app font unknown | `#FFFFFF`, `#5C95FF` primary | Floating panel; generous padding; simple toggles | Uploading/ready/errored; error `code`/`message`/`hint`/`docs`; polling/webhooks | API docs, not a design system |
| Kapwing | Dark | Open Sans (via Google Fonts) | `#101010`/`#202020`, `#20E0D0` export, `#1080D0` blue | Very dense; icon rail; inspector; timeline; small type | “Last edited a few seconds ago”; tool badges; selection states | No public design system found |
| CapCut | Dark | Unknown | `#202023` surface, teal/cyan accent | Dense media panel + timeline; modal export sheet | Save location + **Change**; source tabs; export summary; destination rows | No public design system found |
| Loom | Unknown (app) | Unknown | Unknown | Unknown | Transcript/comments/tasks/CTAs documented, not visually verified | No public design system found |
| Linear | Dark + light | Inter Variable | Near-black `#0B0B0B`–`#1A1A1A`; warm gray; desaturated blue brand | Very dense; compact tabs; 13px labels; soft borders | Status dots; priority counts; dimmed navigation; segmented filters; custom themes | Yes: design-refresh essay + brand guidelines |
| Raycast | Dark (also light) | Unknown | `#000000`, `#0B0B0B`, `#111111` | One search field; grouped rows; bottom action bar | Toast in action bar; shortcut hints; selected row; compact mode | Yes: design-principle/redesign posts |
| Vercel | Light + dark | Geist Sans / Geist Mono / Geist Serif / Geist Pixel | 10-step scales: backgrounds, gray, gray-alpha, blue, red, amber, green, teal, purple, pink | `label-14` default; `label-13` secondary; `label-12` tertiary; 6/12/16px radii; 1px grid | Tokenized hover/active/border/text steps; translucent shadows | Yes: full Geist design-system site |

### Typeface notes for an offline, self-hostable build

- **Inter** is the most common operational face in this set: Riverside, Linear, and Frame.io’s help center use it. It is a safe, neutral UI choice and is widely available for self-hosting. [Riverside CSS](https://riverside.com); [Linear CSS](https://linear.app); [Frame.io help center](https://help.frame.io/en/).
- **Open Sans** is used by Kapwing, but the observed page loads it from `fonts.gstatic.com`; do not copy that delivery for an offline app. Self-host the WOFF2 if chosen. [Kapwing](https://www.kapwing.com).
- **Geist Sans/Mono** is public through Vercel’s Geist system; confirm the license before bundling. It gives a developer-tool flavor that may read colder than a creator tool. [Geist](https://vercel.com/geist/introduction).
- **Screen Studio** uses the macOS system stack, which is not a self-hostable cross-platform choice. Do not plan on SF Pro for a Windows desktop browser. [Screen Studio](https://screen.studio).
- **Descript (Booton/Gamuth/Brett)** and **Tella (ABC Oracle)** are proprietary brand faces. Do not copy the fonts; copy the typographic behavior: small sizes, tight tracking, strong weight contrast, tabular numbers. [Descript](https://www.descript.com); [Tella](https://www.tella.com).
- **No peer publishes a full app-wide type scale** except Vercel. Geist’s scale is the most directly reusable: `label-14` as the default, `label-13` for secondary metadata, `label-12` for tertiary/comment text, `copy-14` for body. [Geist typography](https://vercel.com/geist/typography.md).

### Density and spacing observations

- **Descript** is the calmest of the light UIs: a 4-up project grid, 12–14px labels, generous card padding, and a wide editor canvas. The density is in the metadata (duration, collaborators, date), not in the chrome.
- **Tella** is the most precisely tokenized public mock: 230px side panels, 12px panel radius, 8px rail labels, 12–13px UI text, 140px timeline. It proves that a dense editor can still feel light. [Tella editor markup](https://www.tella.com/editor:raw).
- **Riverside** and **Frame.io** are the densest dark UIs: three panes, 12–14px text, hairline dividers, and no card shadows. They rely on alignment and contrast, not boxes.
- **Screen Studio** is the most spacious: a large canvas, a narrow inspector, and very few visible controls. It is the best model for “the work is the interface.”
- **Linear** is the best model for a dense list: dim navigation, compact tabs, small icons, status dots, and softened separators. [Linear refresh](https://linear.app/now/behind-the-latest-design-refresh).
- **Vercel** documents the spacing/material logic: 6px radius for everyday surfaces, 12px for raised/menu/modal, 16px for full-screen; translucent shadows; one border drawn once. [Geist materials](https://vercel.com/geist/materials.md).

### State indicators and motion

- **Honest progress is textual, not just a spinner.** Descript adds a hoverable sync status; Riverside requires **Saving** to clear before export; Frame.io separates **In Progress** from **Completed** and writes a per-asset log; Tella names the file, format, settings, and ETA in its download window. [Descript save](https://help.descript.com/working-in-projects/save.md); [Riverside export](https://support.riverside.com/hc/en-us/articles/6840323039901-I-can-t-export-my-edit-or-editor-is-stuck); [Frame.io transfer](https://help.frame.io/en/articles/14501692-how-to-transfer-upload-download-in-frame-io-drive); [Tella changelog](https://www.tella.com/changelog).
- **Failure states use short, concrete nouns.** Riverside: “Export failed,” “File missing,” “Recording deleted,” “Processing failed.” Cap: `download_timeout`, with `code`/`hint`/`docs`. Tella: explains that an audio-only upload needs a video track instead of converting forever. [Riverside](https://support.riverside.com/hc/en-us/articles/6840323039901-I-can-t-export-my-edit-or-editor-is-stuck); [Cap](https://cap.so/llms.txt); [Tella changelog](https://www.tella.com/changelog).
- **Approval is a named state, not a green button.** Frame.io uses **Needs Review / In Progress / Approved** and a separate **Approved / Needs Work** approver decision, with notifications and the ability to deselect. [Frame.io status](https://help.frame.io/en/articles/9105311-player-page-features); [Frame.io approval](https://help.frame.io/en/articles/12242607-adobe-workfront-integration-overview).
- **Motion is mostly functional, not decorative.** Descript spins a sync indicator; Frame.io adds frame-accurate hover previews and JKL speed feedback; Tella streams the agent’s steps and shows a **Saved** confirmation; Raycast puts toasts in the action bar. No peer publishes duration/easing tokens. [Descript](https://help.descript.com/working-in-projects/save.md); [Frame.io player](https://help.frame.io/en/articles/9105311-player-page-features); [Tella](https://www.tella.com/changelog); [Raycast](https://www.raycast.com/blog/a-fresh-look-and-feel).
- **Color is not the only state carrier.** Linear pairs status dots with labels and counts; Frame.io pairs status color with a text label and notification; Riverside uses a red section plus an alert icon plus hover text. This matters for accessibility and for calm density. [Linear](https://linear.app/now/behind-the-latest-design-refresh); [Frame.io](https://help.frame.io/en/articles/9105311-player-page-features); [Riverside](https://support.riverside.com/hc/en-us/articles/6840323039901-I-can-t-export-my-edit-or-editor-is-stuck).

### Cited findings

- Vercel Geist defines ten color scales and maps steps 100–1000 to background, hover, active, border, high-contrast background, secondary text, and primary text — [Geist colors](https://vercel.com/geist/colors.md).
- Geist materials use 6px radii for everyday surfaces and 12px for raised/menu/modal, with 16px for full-screen; shadows stay translucent — [Geist materials](https://vercel.com/geist/materials.md).
- Geist typography uses `label-14` as the most common menu text, `label-13` for secondary lines and tabular numbers, and `label-12` for tertiary text/comments — [Geist typography](https://vercel.com/geist/typography.md).
- Linear uses Inter Variable and explicitly warmed its default gray palette away from the old cool blue-gray — [Linear homepage](https://linear.app); [Linear refresh](https://linear.app/now/behind-the-latest-design-refresh).
- Frame.io’s status change notifies all project users; the help center declares Inter as its typeface — [Player page](https://help.frame.io/en/articles/9105311-player-page-features); [Help home](https://help.frame.io/en/).
- Tella’s editor mock uses `bg-[#fdfdfd]`, `bg-indigo-800`, `bg-indigo-50`, `text-rose-600`, `rounded-xl`, 230px panels, and 12–13px text — [Editor markup](https://www.tella.com/editor:raw).
- Descript’s marketing/editor surface loads Booton, Brett, and Gamuth Display faces — [Descript homepage](https://www.descript.com).
- Kapwing’s observed page loads Open Sans from Google Fonts — [Kapwing homepage](https://www.kapwing.com).
- Screen Studio’s observed page uses a `BlinkMacSystemFont, -apple-system` stack — [Screen Studio](https://screen.studio).

### Inferences

- A **10-step token scale** (Geist-style) is more useful for our many states than a handful of named colors. It gives us a consistent way to style `queued`, `running`, `succeeded`, `failed`, `rejected`, `approved`, and `needs review` without inventing a new hue per state.
- **6px/12px radii and hairline borders** are the common premium denominator. Large 20px+ card radii read consumer/generic; the references that feel expensive use smaller radii and fewer shadows.
- **12–14px UI type** is the operational norm. The premium effect comes from weight, tracking, and tabular numerals, not from large text.
- **Dark mode is not automatically premium.** Riverside, Frame.io, and Screen Studio use dark to make video content dominant. Descript and Tella use light to make text work dominant. Our source review and cut plan are text-heavy, so a warm light surface with a dark preview well is a defensible hybrid.
- **One accent is enough.** Descript violet, Riverside violet, Frame.io violet, Screen Studio violet, Tella indigo, Gling pink. The accent marks the primary action or the active edit, not every card.
- **Public motion systems are absent.** If we add motion, keep it to state feedback: progress, save, approve, error reveal. Avoid scroll storytelling and WebGL; they do not transfer to an operational screen.

### Gaps

- No peer publishes exact UI motion durations/easing except through general design principles; motion timing is unverified.
- No public design-system site was found for Descript, Riverside, Screen Studio, Gling, Kapwing, CapCut, or Loom.
- Some palettes were sampled from compressed WebP/AVIF screenshots; hex values may be off by a few points.
- Frame.io and Riverside app fonts are not explicitly documented; Inter is verified for Riverside and Frame.io’s help center, not necessarily every app surface.
- Loom’s in-app palette and type are unknown.

## Which patterns fit a Razor + plain-CSS build, and how do peers handle progress, failure and approval?

### Takeaway

The patterns that fit our stack are the **state-and-hierarchy** patterns, not the editor engines. We can build the project list, import form, transcript review, A/B comparison, approval bar, and job/export screens with semantic HTML, CSS grid/flex, small vanilla JS, and server-rendered partials. We should not build a multi-track timeline, word-level media editing, frame-accurate comment pins, or a pixel-diff viewer. Those are the parts that require a heavy client framework and would distract from the rough-cut job.

### Screen-by-screen pattern fit

| Our screen | Pattern to borrow | Peer evidence | Razor + plain-CSS implementation | Heavy dependency avoided |
|---|---|---|---|---|
| **Projects/import** | Warm neutral project list with title, duration, state chip, last-modified, and one primary **New project** action. Keep search and filters in the header. | Descript Drive cards and project actions — [Drive view](https://help.descript.com/descript-tour/drive-view.md); [Drive screenshot](https://mintcdn.com/descript-5bf56f3f/x_o3AVZ-HKjw1TIM/images/external/descript-37656854786061-c10bec9d7d.png?fit=max&auto=format&n=x_o3AVZ-HKjw1TIM&q=85&s=4e3e9c52e5b8430e604747a5350a3603) | Razor `foreach` over projects; `<ul>`/`<table>`; CSS grid; status chip = text + icon + color token; `<details>` for row actions. | React card grid, client-side table library |
| **Import form** | Show source choices explicitly (local file), selected file facts, validation, and destination/save location. Avoid a dashed dropzone; use a solid bordered file control and a normal file input. | CapCut source tabs + “Saved in Myspace · Change” — [Upload menu](https://p16-seeyou-sg.ibyteimg.com/tos-alisg-i-2zwwjm3azk-sg/6147f33f957d479596b31bd21499d091~tplv-2zwwjm3azk-compress:q75.image); Descript upload flow — [Upload guide](https://help.descript.com/add-and-manage-media/local.md) | `<form enctype="multipart/form-data">`; `<input type="file" accept="video/mp4">`; server-side validation summary; `<dl>` for filename/size/type; consent checkbox; plain submit button. | Filepond/Uppy/dropzone JS |
| **Source review** | Three-zone shell: transcript left/center, video preview, suggestion rail right. Keep transcript as the primary object; show timestamps, speaker labels, and removed/kept word state. | Riverside editor — [screenshot](https://support.riverside.com/hc/article_attachments/29344969386781); Descript editor — [screenshot](https://mintcdn.com/descript-5bf56f3f/x_o3AVZ-HKjw1TIM/images/external/descript-37656838379405-d245893a27.png?fit=max&auto=format&n=x_o3AVZ-HKjw1TIM&q=85&s=8cadde9882a0d71e195c969b30bd5020); Tella mock — [editor markup](https://www.tella.com/editor:raw) | CSS grid `grid-template-columns: minmax(0,1.1fr) minmax(0,1.4fr) 320px`; `<video controls>`; transcript as semantic paragraphs with `<mark>`/`<del>`; suggestion list as `<ol>`; each suggestion a `<form>` with Keep/Remove buttons. | contenteditable transcript editor, waveform canvas, video annotation layer |
| **Take comparison** | Side-by-side A/B with linked play/pause and a shared time readout; comments or decisions attach to the left/right asset header. | Frame.io Comparison Viewer — [help](https://help.frame.io/en/articles/9952618-comparison-viewer); version stacks — [versioning](https://help.frame.io/en/articles/9101068-versioning-in-frame-io) | Two `<video>` elements in a CSS grid; one vanilla JS `play()`/`pause()`/`currentTime` sync function; a shared range input; explicit “A is kept / B is removed” radio group. | synchronized WebGL/canvas compare, pixel diff |
| **Cut-plan review / approval** | A sticky approval bar with **Needs Review / In Progress / Approved** and a separate **Approved / Needs Work** decision. Show who approved, when, and which revision. Keep the plan immutable after approval. | Frame.io status + approval — [status](https://help.frame.io/en/articles/9105311-player-page-features); [approval](https://help.frame.io/en/articles/12242607-adobe-workfront-integration-overview) | Server-rendered plan summary; `<form method="post">`; `<dialog>` confirm; status chip + timestamp + actor; disable edit controls when `Approved`; create a new revision instead of mutating the approved one. | optimistic client state, real-time collaboration |
| **Jobs/export** | A transfer/job table with **Queued / Running / Cancelled / Succeeded / Failed**, phase text, percent, elapsed, and a `<details>` log. Separate “completed” from “in progress”; keep cancel/retry actions explicit. | Frame.io Transfers — [transfer guide](https://help.frame.io/en/articles/14501692-how-to-transfer-upload-download-in-frame-io-drive); Tella download progress — [changelog](https://www.tella.com/changelog); Cap statuses — [Cap docs](https://cap.so/llms.txt) | `<progress value max>` plus text; server endpoint returning JSON; small `fetch` poll every 2–3 s; `<noscript>` meta refresh fallback; `<details><summary>Log</summary>` for per-step events; status chip text + icon. | WebSocket/SSE, job dashboard framework |
| **Failed/rejected upload** | Short error title, one-sentence cause, one next action, and a diagnostics `<details>` block. Keep the failed item in the list; do not silently remove it. | Riverside error vocabulary — [export troubleshooting](https://support.riverside.com/hc/en-us/articles/6840323039901-I-can-t-export-my-edit-or-editor-is-stuck); Tella audio-only explanation — [changelog](https://www.tella.com/changelog); Cap error object — [Cap docs](https://cap.so/llms.txt) | Razor partial for `_StatusMessage`; `role="status"`/`role="alert"`; `<details>` for log; retry button posts the same upload ID; no toast-only errors. | client-side notification system |
| **Dense job/project lists** | Dim navigation, compact tabs, status dot + label, softened separators, one primary action. | Linear refresh — [essay](https://linear.app/now/behind-the-latest-design-refresh) | CSS custom properties for a 10-step gray scale; `aria-current` for nav; `<nav>` + `<table>`; no colored icon backgrounds; `:focus-visible` rings. | SPA router, design-system package |
| **Action bar / toast** | Put the current selection’s actions and a status toast inside the working window, with shortcut hints only where stable. | Raycast action bar/toast — [fresh look](https://www.raycast.com/blog/a-fresh-look-and-feel) | Sticky bottom bar inside the review panel; `<output>`/`role="status"` for toast; buttons with `<kbd>` hints; no global notification center. | command palette, global hotkey manager |
| **Token system** | A 10-step color scale + 6/12/16px radii + translucent shadow; use text tokens for labels. | Vercel Geist — [colors](https://vercel.com/geist/colors.md); [materials](https://vercel.com/geist/materials.md); [typography](https://vercel.com/geist/typography.md) | `:root` custom properties: `--gray-100…1000`, `--radius-sm/md/lg`, `--shadow-menu`; class utilities or element selectors; no React package. | `@vercel/geistcn` React components |

### How peers handle honest progress, failed/rejected uploads, and approval/review states

**Honest progress**

- **Frame.io** is the strongest model: a Transfers tab with **In Progress** and **Completed**, per-asset progress, cancel, a real-time log, terminal states `uploaded / verified / unverified / failed / canceled`, checksum verification, and resume without losing progress. [Transfer guide](https://help.frame.io/en/articles/14501692-how-to-transfer-upload-download-in-frame-io-drive).
- **Tella** names the file, format, settings, and expected time in the preparing-download window; it also shows a **Saved** confirmation when settings auto-save. [Tella changelog](https://www.tella.com/changelog).
- **Descript** has no Save button; a top-left spinner shows cloud sync, and hovering reveals status. It can keep editing while syncing. [Descript save](https://help.descript.com/working-in-projects/save.md).
- **Riverside** shows **Saving** text and tells the user to wait until it disappears before export. [Riverside export](https://support.riverside.com/hc/en-us/articles/6840323039901-I-can-t-export-my-edit-or-editor-is-stuck).
- **Cap** exposes `uploading`, `ready`, `errored`, polling every 3 seconds, and webhooks `video.ready` / `video.errored`; errors include `code`, `message`, `hint`, `docs`. [Cap docs](https://cap.so/llms.txt).

**Failed or rejected uploads**

- **Riverside** uses precise, user-facing error strings: “You've reached the max amount of files you can upload. Remove one to add a new file.”; “An error occurred, please try again later.”; “Export failed”; “File missing”; “Recording deleted”; “Processing failed.” It also explains likely causes (unverified email, unsupported type, upload limit) and gives a next step. [Upload errors](https://support.riverside.com/hc/en-us/articles/18746537967773-I-can-t-upload-files-in-the-editor); [Export errors](https://support.riverside.com/hc/en-us/articles/6840323039901-I-can-t-export-my-edit-or-editor-is-stuck).
- **Riverside** marks a problem on the timeline with a red section and an alert icon; hovering explains whether the media is deleted, missing, failed processing, or archived. That is a better pattern than a detached toast. [Export errors](https://support.riverside.com/hc/en-us/articles/6840323039901-I-can-t-export-my-edit-or-editor-is-stuck).
- **Tella** explicitly fixed infinite spinners: an audio-only upload now explains that it needs a video track instead of “converting forever”; a stuck “processing” state no longer persists after opening the watch page; a failed publish always shows a clear message. [Tella changelog](https://www.tella.com/changelog).
- **Cap** returns machine-readable errors with a human `message`, a `hint`, and a `docs` link, which is a good model for our server-side validation responses. [Cap docs](https://cap.so/llms.txt).

**Approval and review states**

- **Frame.io** has the most complete public model:
  - Asset **Status**: **Needs Review**, **In Progress**, **Approved**; changing it notifies all project users. [Player page](https://help.frame.io/en/articles/9105311-player-page-features).
  - Approver **decision**: **Approved** or **Needs Work**; approvers can click again to deselect; reviewers can comment but cannot approve; decisions sync across systems. [Workfront integration](https://help.frame.io/en/articles/12242607-adobe-workfront-integration-overview).
  - **Version stack**: newest version on top, version history, and a **Compare Versions** action; the comparison viewer supports linked zoom/playback and comments on either asset. [Versioning](https://help.frame.io/en/articles/9101068-versioning-in-frame-io); [Comparison viewer](https://help.frame.io/en/articles/9952618-comparison-viewer).
- **Tella** treats AI cuts as proposals: **Review mistakes** accepts/declines one by one; **Cut & review** cuts all and lets the creator restore any. That is the right interaction model for “nothing removed without explicit approval.” [Tella changelog](https://www.tella.com/changelog).
- **Gling** keeps the rough cut controllable: proposed cuts are visible, the creator can restore a take or pause, and export is a separate deliberate step. [Save Time](https://www.gling.ai/save-time).
- **Descript** keeps deletion non-destructive: **Restore removed media** brings back a cut, and edits are script-linked. [Edit like a doc](https://help.descript.com/getting-started/edit-like-a-doc.md).
- **Riverside** supports sharing an edit for review and comments, but its public docs do not show a formal approval status model. [Editor overview](https://support.riverside.com/hc/en-us/articles/16673658517277-Riverside-editor-Overview).

### Cited findings

- Frame.io’s transfer log records `uploaded`, `verified`, `unverified`, `failed`, and `canceled`, and explains failure reasons; unverified checksum entries link to the file. [Transfer guide](https://help.frame.io/en/articles/14501692-how-to-transfer-upload-download-in-frame-io-drive).
- Tella’s download window shows file, format, settings, and expected time; auto-save settings show **Saved**. [Tella changelog](https://www.tella.com/changelog).
- Tella’s **Review mistakes** and **Cut & review** flows are explicitly accept/decline and restore-any. [Tella changelog](https://www.tella.com/changelog).
- Riverside’s editor uses a red timeline section with an alert icon and hover explanation for deleted/missing/processing-failed/archived media. [Riverside export troubleshooting](https://support.riverside.com/hc/en-us/articles/6840323039901-I-can-t-export-my-edit-or-editor-is-stuck).
- Frame.io’s approval decision is **Approved** or **Needs Work**; reviewers cannot approve; decisions can be deselected. [Frame.io Workfront integration](https://help.frame.io/en/articles/12242607-adobe-workfront-integration-overview).
- Linear’s refresh reduced icon usage and colored icon backgrounds, compacted tabs, dimmed the sidebar, and softened borders. [Linear refresh](https://linear.app/now/behind-the-latest-design-refresh).
- Vercel’s Geist maps color steps to usage, which is directly expressible as CSS custom properties. [Geist colors](https://vercel.com/geist/colors.md).

### Inferences

- **The best fit for our app is a warm light operational shell with a dark video well.** Descript/Tella prove text-first light surfaces; Frame.io/Riverside prove dark video surfaces. A hybrid gives the transcript and plan the calm paper feel while keeping the video preview focused.
- **Cut suggestions should be rendered twice:** once as a transcript mark (word/phrase level) and once as a range row (start–end, reason, keep/remove). Gling and Descript each show one half; our approval job needs both.
- **Approval should be a separate, explicit state from editing.** Frame.io’s separation of Status and Approval Status is the right precedent. We should not let “Approve plan” be the same control as “Save.”
- **A `<progress>` plus phase text beats a spinner.** The peer evidence is consistent: users need to know whether the app is uploading, validating, transcribing, rendering, or exporting, and whether the job can be cancelled.
- **Logs should be visible but secondary.** Frame.io’s `<details>`-style log and Cap’s `code`/`hint`/`docs` error shape suggest a compact diagnostic drawer, not a wall of text.
- **The 10-step token scale is the single highest-leverage transfer.** It lets a plain-CSS Razor app express many states consistently without a component library.

### Gaps

- No peer publishes a complete Razor/CSS-ready component spec; the implementation column is my mapping, not a vendor claim.
- Loom’s in-app project list, job states, and approval model were not visually verified.
- Gling’s upload failure/rejection copy was not found; its help host did not resolve.
- Tella’s **My videos** project list was not captured; only the editor mock and changelog behavior are verified.
- Cap’s web library/project list was not publicly captured.
- Frame.io’s approval model is partly documented through the Adobe Workfront integration; a standalone Frame.io approval UI may use different labels.
- No peer documents exact motion durations/easing; any motion recommendation here is a design inference, not a copied token.
