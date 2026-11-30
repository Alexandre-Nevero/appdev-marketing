# Premium real-product UI references for the Raw-Takes Rough-Cut Assistant

Scope: Inspo archive only (`mcp__inspo_*` shell tools), plus the live URLs the tools returned. Read-only research. All screenshots are static captures; no live product was logged into. The product context is an offline ASP.NET Core MVC app for one solo creator: import MP4, transcribe, review repeated takes and quiet sections, approve a cut plan, render/export. It needs open-license self-hosted fonts and plain CSS/vanilla JS.

Marker convention used below:
- **[observed]** = returned by a tool or visible in the capture/page.
- **[inference]** = my judgement, not stated by the source.
- **[unknown]** = not obtainable from the archive/capture.

---

## 1. What the archive actually contains, and how reliable is its recommendation engine?

### Takeaway
Inspo is a screenshot archive of **public marketing pages** (mostly landing pages, some pricing/features/docs/auth pages). It has no logged-in app screens and no motion recordings. Its `recommend` tool optimises for landing-page composition, so its macrostructure picks are not useful for an operational app. Its per-screen design-system extraction is useful, but the five-colour palette is page-level and the role labels are heuristic; CSS variables are the higher-signal evidence.

### Cited Findings
- The archive's screen records expose `hero.1440`, `full.1440`, `thumb.384`, `mobile.384` images plus a fold-by-fold "autopsy", palette, fonts, tech and tags. `mcp__inspo_get_screen` help/record, e.g. [Diffusion Studio](https://inspomcp.dev/d/diffusion-studio/DESIGN.md) and [Descript](https://inspomcp.dev/d/descript-com/DESIGN.md).
- `mcp__inspo_get_filters` exposes `pageType` = landing, pricing, features, auth, about, blog, changelog, docs, other. There is **no** app, dashboard, editor, table, timeline or upload page type. [Tool: `mcp__inspo_get_filters`]
- `mcp__inspo_find_components` exposes only marketing component types: hero, pricing, features, cta, nav, footer, testimonial, logo-cloud, faq, stat. There is no app-shell, table, timeline, player, transcript or job-state component class. [Tool: `mcp__inspo_find_components --help`]
- `mcp__inspo_recommend` on the product brief in dark mode returned macrostructure **Marquee Hero**, with evidence measured over 24 sites: paper band mid 54%, display class grotesk-sans 92%, accent hue warm 46%. Exemplars were Standardvision, Deathandcompany, General Condition, Krea, Origin. [Tool: `mcp__inspo_recommend --mode dark --detail concise`]
- The same brief in light mode returned **Feature Stack** over 24 sites: grotesk-sans 58%, accent hue chromatic-other 46%. Exemplars were Warby Parker, Dia & Co, Glide, Arrows, Clay. [Tool: `mcp__inspo_recommend --mode light --detail concise`]
- Those recommended shapes are marketing page structures. Neither call returned an operational app screen; only Krea (creative suite) and Glide/Clay (product marketing) were product-adjacent. [observed in both tool outputs]

**What the key searches actually returned**

| Query / filters | Useful hits | Noise / pattern |
|---|---|---|
| `video editor timeline interface` | Diffusion Studio (#1), Descript (#7) | The rest were unrelated brand/media sites (Amie, Are.na, BIG, Bird, CuriosityStream, E2B, Ferrari, Figma, Fjällräven, Kent C. Dodds). [Tool: `mcp__inspo_search_screens --query "video editor timeline interface"`] |
| `AI video generation editing tool product app` + `--industry ai` | Krea, Captions, Diffusion Studio | Fourmula, Anima, Detroit, LlamaIndex, OpenAI, Synthesia, Mage, Oryzo, Cartesia are marketing pages, not editor screens. [Tool: `mcp__inspo_search_screens`] |
| `audio transcription transcript editor` | Captions (weak), Amie (weak) | The top results were hi-fi and music-culture sites: Bowers & Wilkins, Factmag, Hypebeast, KEF, Output, Shure, Poster, Apartamento. Lexical matching failed on "transcript". [Tool: `mcp__inspo_search_screens`] |
| `dark developer tool app dashboard` + `--industry developer-tools --mode dark` | Linear, Raycast, Novu | Apple Developer, Anima, Unkey, Azure, Bun, Liveblocks, Algolia, Astro, Bolt are marketing pages. [Tool: `mcp__inspo_search_screens`] |
| `media library asset management app` | Superlist, Creators Spotify, Sourcetree | Later, Apple, Are.na, Farcaster, Flomo, Frieze are not media libraries. [Tool: `mcp__inspo_search_screens`] |
| `creator tool for video and audio production` + `--industry creator` | Creators Spotify (weak) | Burb, CD Baby, Anchor, Epidemic Sound, beehiiv, ConvertKit, Highlight, Lemon Squeezy, Contra, Later, Linktree are creator-economy marketing. [Tool: `mcp__inspo_search_screens`] |
| `product dashboard application interface with sidebar and data table` | Novu, Clay (weak) | Flatfile, Ghost, Rippling, Detroit, Portal One, Parachute, DuckDB, HAY. Only Novu's description suggests a dashboard. [Tool: `mcp__inspo_search_screens`] |
| `file upload import interface` | Frame.io, Poly, Uploadcare | Price & Pierce (timber), Claude, LottieFiles, Flatfile, Twitch. Frame.io/Poly are media-review/file-browser screens; Uploadcare is an upload vendor. [Tool: `mcp__inspo_search_screens`] |
| `app UI screenshot product interface` | Builder (weak) | Anima, Glide, Apple, Fellow, Flomo, Brand Appart, Design Maestro, Parachute, Arc are marketing pages. [Tool: `mcp__inspo_search_screens`] |
| `premium sign in authentication screen` + `--pageType auth` | None usable | Cooper Hewitt, Flomo, CuriosityStream, Convex, DigitalOcean, Fontshare, GitButler, GitHub, Lusion, YouTube Music; several are not auth pages. [Tool: `mcp__inspo_search_screens --pageType auth`] |

The search returns a full page of results even when only one or two are relevant; there is no relevance threshold. Treat hits 3–12 as candidates to reject, not as evidence. [inference from observed result sets]

### Inferences
- Do not use `recommend`'s macrostructure pick to design the app shell. It answers "what should the landing page look like", not "what should the transcript/cut-plan screens look like".
- Use `recommend` only for palette/type register evidence, and even then treat it as weak: the sample is 24 marketing sites, not app UIs.
- The design-system route (`get_screen` + `get_design_system`) is the useful path for this task, because several captures embed real product screenshots inside the marketing page.

### Gaps
- No logged-in product capture exists in the archive, so component states, hover/focus behaviour, empty/loading/error states and motion timing are **not observable**.
- The archive's `pageType` labels are noisy: an `--pageType auth` query returned a GitHub profile page and a Fontshare type specimen, not a sign-in form. [Tool: `mcp__inspo_search_screens --pageType auth`]
- No numeric "premium" score exists in the tool output; any ranking below is my judgement from observed layout, type, palette and density.

---

## 2. Candidate shortlist: 12 premium references

### Takeaway
Twelve sites are worth studying. Five are direct or near-direct category matches: **Frame.io** (video review/asset management), **Diffusion Studio** (multi-track video editor), **Descript** (transcript-based editing), **Granola** (notes + AI-enhanced transcript), and **Captions** (creator video tool). Five more are strong operational-UI craft references: **Linear**, **Amie**, **Superlist**, **Raycast**, **Poly**. **Krea** and **Novu** are weaker category matches but useful for creative-tool and dev-dashboard registers.

All captures below are **marketing pages**; the app UI is an embedded screenshot unless explicitly stated. This distinction matters: a marketing page cannot prove how the real app behaves.

### Cited Findings

#### Candidate table

| # | Name | Live URL | Surface type | Why it is similar | Fonts (observed) | Page palette (observed) |
|---|---|---|---|---|---|---|
| 1 | Frame.io | https://frame.io | Marketing landing with embedded in-app asset dashboard | Video review, asset management, comment/collaboration workflow | FrameGothic, Times, Arial | `#6760fb` `#6e3a1b` `#9a96d1` `#9e785e` `#d5d4de` |
| 2 | Diffusion Studio | https://diffusion.studio/ | Marketing landing with embedded browser-mock video editor | Multi-track video/motion editor, media canvas, timeline | Geist Variable | `#1cbc34` `#84d4e4` `#08578e` `#6c979e` `#acd2d3` |
| 3 | Descript | https://descript.com | Marketing landing with embedded transcript/editor UI | Transcript-first video editing, AI edit agent, export | Brett, Booton | `#0ba7cc` `#3c0c1c` `#eb6e6d` `#a4748c` `#d4b8a4` |
| 4 | Granola | https://granola.ai | Marketing landing with two embedded note/transcript panes | Raw notes beside AI-enhanced transcript; two-pane review | quadrant, melange | `#e29244` `#5c6d04` `#e5dc90` `#929c52` `#c7caa8` |
| 5 | Linear | https://linear.app | Marketing landing with embedded app issue view | Dense operational UI, sidebar, issue detail, explicit states | Inter Variable | `#b69a24` `#947c0c` `#e9d890` `#80848c` `#c4cacc` |
| 6 | Amie | https://amie.so | Marketing landing with embedded note/email app UI | Premium light productivity app; sidebar + content + compose | Inter var, Inter | `#14a4fc` `#d6950e` `#84d1fb` `#946c5c` `#cccee1` |
| 7 | Captions | https://captions.ai | Marketing landing; design-system description says large central input area | Creator video editing/captioning, AI editing | Exposure, DenimINK | `#54d3f4` `#2a688c` `#93f8fa` `#698a8f` `#94c3c6` |
| 8 | Superlist | https://www.superlist.com | Marketing landing with embedded task app UI | Premium productivity app; dark sidebar + planning panel | Haffer XH SemiBold | `#048ce4` `#75c1f2` `#08367c` `#7d75b3` `#b67dae` |
| 9 | Poly | https://poly.app | Marketing landing with embedded file-browser UI on a MacBook | Media/file library browsing and organisation | Inter | `#d62324` `#653411` `#efc5a4` `#927b6c` `#cbb9a7` |
| 10 | Raycast | https://raycast.com | Marketing landing only; abstract light-streak hero | Desktop productivity utility; command-palette density, keycaps, mono labels | Inter, GeistMono | `#ce1326` `#770e18` `#fc6464` `#b25660` `#beb4b4` |
| 11 | Krea | https://krea.ai | Marketing landing; iMac displays the Krea app UI | AI creative suite for image/video/3D; dark creative tool | Suisse Intl | `#ce9e33` `#e3a290` `#302c0c` `#9c8368` `#d4ccc4` |
| 12 | Novu | https://novu.co | Marketing landing; app/dashboard UI **not verified** in capture | Developer tooling, notification workflow, dark technical register | brother-1816 | `#04c6ed` `#9aaadc` `#04748c` `#8d629c` `#bfbfc0` |

Each row is observed from at least one of `mcp__inspo_search_screens`, `mcp__inspo_get_screen`, or `mcp__inspo_get_design_system`; per-candidate citations below name the exact tool. Hex arrays are the five most frequent page colours, not semantic tokens.

#### Detailed candidate notes

**Motion/state note for all 12:** every capture is a static image. No motion timing, scroll behaviour, hover, focus, loading, error, cancel or transition evidence exists in these records. Any "state" note below is a visual inference from a still, not observed interaction. [unknown]

**1. Frame.io — strongest category match**
- Name/URL: Frame.io, https://frame.io. [observed — `mcp__inspo_get_screen(frame-io)`]
- Images exactly as returned: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/frame-io/hero.1440.webp?v=1777899180`; full page `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/frame-io/full.1440.webp?v=1777899180`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/frame-io/thumb.384.webp?v=1777899180`. [observed]
- Surface: marketing landing; the hero embeds a dark in-app dashboard with a persistent left sidebar, video thumbnails and a main asset area. [observed in autopsy + tool description]
- Similarity: video review/approval and asset management are the closest product categories in the archive. The captured UI reads as a media library with a player/detail pane. [observed]
- Premium cues: deep charcoal/indigo surfaces `#0d0d18` (grey-05), `#161722` (grey-10), `#1d1f2c` (grey-12), `#2e2f40` (grey-20); cool accent family cobalt-light `#6369ff`, iris-light `#9f75f9`, turquoise `#6199f6`, coral `#fc856d`; FrameGothic display at 80px/600/-3.6 tracking; 24–240px spacing scale; radii 6/8/12/20/40. [observed — `mcp__inspo_get_design_system(frame-io)` CSS variables and type table]
- Layout: 55/45 split; left text block, right-floating app screenshot, ~60% viewport height; sentence-case 3-line headline, no all-caps. [observed in autopsy]
- Transfer: the surface ladder (near-black page → raised panel → border → secondary text) is directly portable to CSS custom properties. The media grid + sidebar + detail/comment pane maps to Projects and Source review. The cobalt/iris accent used sparingly on links and active states maps to our approval actions. [inference]
- Do not transfer: 80px marketing display type and the floating hero composition. They are landing-page devices, not app chrome. [inference]
- States: the capture shows what look like asset cards and a comment/detail region, but the static image cannot prove hover, selected, empty or error states. [unknown]

**2. Diffusion Studio — the only real multi-track editor UI in the set**
- Name/URL: Diffusion Studio, https://diffusion.studio/. [observed — `mcp__inspo_get_screen(diffusion-studio)`]
- Images: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/diffusion-studio/hero.1440.webp?v=1779917871`; full `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/diffusion-studio/full.1440.webp?v=1779917871`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/diffusion-studio/thumb.384.webp?v=1779917871`. [observed]
- Surface: marketing landing; hero is a browser-mock screenshot of a video editor with a multi-track timeline, media/inspector regions and colourful clips. [observed in autopsy]
- Similarity: the only captured UI that shows an actual editing timeline, track stacking and clip blocks. Directly relevant to cut-plan review. [observed]
- Premium cues: page ground `#0a0a0a`; white/off-white text; the sole page accent is a red "NOW IN OPEN ALPHA" micro-label. The editor UI itself adds green/cyan/pink clip colours. Geist Variable at 51px/470 weight, -1.28 tracking; body 16/400/1.6; captions 14/520; buttons 14/470; radii 10/14/26; 4px base spacing (24–128). [observed — autopsy + `mcp__inspo_get_design_system(diffusion-studio)`]
- CSS tokens: `--background: oklch(10% 0 0)`, `--card: oklch(20% 0 0)`, `--muted: oklch(19.8% 0 0)`, `--secondary: oklch(25.4% 0 .27)`, `--border: oklch(100% 0 0/.1)`, `--brand: oklch(65% .224 25.72)`, `--radius: .625rem`, `--font-sans: "Geist Variable", sans-serif`. [observed — design system]
- Layout: 45/55 text-to-visual; 2-line 4.5rem headline left, editor visual bottom 55% full width. [observed]
- Transfer: the dark editing canvas, coloured timeline blocks, and thin 10%-white borders are exactly the visual grammar our A/B take comparison and cut-plan timeline need. A single restrained page accent plus content-coded track colours prevents "rainbow editor" clutter. Geist is a strong candidate for a self-hosted UI face (verify its OFL licence before shipping). [inference]
- Do not transfer: the "infinite canvas" marketing promise and the abstract radial-blur footage. Our app is a form-and-list workflow, not a freeform canvas. [inference]
- States: clip selection, trim handles and playhead are visible in the screenshot but their actual behaviour is not observable. [unknown]

**3. Descript — transcript-first editing, and the editorial serif move**
- Name/URL: Descript, https://descript.com. [observed — `mcp__inspo_get_screen(descript-com)`]
- Images: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/descript-com/hero.1440.webp?v=1779109612`; full `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/descript-com/full.1440.webp?v=1779109612`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/descript-com/thumb.384.webp?v=1779109612`. [observed]
- Additional captures: pricing, about, tools. [observed — `mcp__inspo_get_site_pages(descript-com)`]
- Surface: marketing landing; the hero sits above an embedded editing UI with an "Underlord" agent panel. [observed]
- Similarity: transcript-as-editing-surface is the exact mental model of our Source review. Descript is the category reference, not just an aesthetic one. [observed + inference]
- Premium cues: deep burgundy page ground `#3c0c1c`, warm off-white text, coral `#eb6e6d` on the CTA and small tracked "AI VIDEO EDITOR" label; high-contrast modern transitional serif display around 60px+ against 16px sans body; extreme scale jump; editorial voice in a technical SaaS category. [observed — autopsy]
- Design-system tokens: `--Core-Screen-Black: #27181e` (warm black), `--Core-White: #fffafc`, `--Maroon-950: #190308`, `--Maroon-700: #772a4d`, `--Red-500: #e62324`, `--Green-300: #5baa7b`, `--Lilac-400: #8787e0`, `--Neutral-750: #4c343e`, `--Neutral-500: #8b6f7a`; radii 0/4/8/12/50/60. [observed — `mcp__inspo_get_design_system(descript-com)`]
- Type caveat: the extracted h1 says Brett 18px and button Booton 16px. That ramp is almost certainly an element-level extraction artefact (probably a nav label), not the hero scale. Trust the autopsy's "display ~60px+, body ~16px" instead. [inference]
- Transfer: a warm dark surface plus a serif display can make a utilitarian tool feel editorial without imagery. Coral is used only for the primary action and micro-label, which is a disciplined accent budget. The transcript + agent panel layout maps to our transcript + suggestion rail. [inference]
- Do not transfer: the 60px+ marketing headline and the burgundy full-page field. In the app, use the warm neutrals as surface tints and keep body text 14–16px. [inference]
- Licensing: Brett and Booton are commercial faces; do not copy them. Use an OFL serif with a similar high-contrast editorial voice (e.g. Source Serif 4 or Newsreader — verify licence and offline subsetting). [inference]
- Pages: `descript-com--tools` is a light cream tool index with eight pill tabs (Video, Audio, AI, Transcribe, Write, Record, Collaborate, Convert). This is useful for our Setup/import shortcut row, not for the editor. [observed — `mcp__inspo_get_screen(descript-com--tools)`]

**4. Granola — closest structural match to Source review**
- Name/URL: Granola, https://granola.ai. [observed — `mcp__inspo_get_screen(granola-ai)`]
- Images: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/granola-ai/hero.1440.webp?v=1779109931`; full `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/granola-ai/full.1440.webp?v=1779109931`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/granola-ai/thumb.384.webp?v=1779109931`. [observed]
- Surface: marketing landing; two UI mockups sit side by side below the fold line — left is a notes interface, right is the "AI enhanced" transcript view. [observed in autopsy]
- Similarity: the raw-note vs enhanced-transcript pairing is the same comparison our creator makes between the transcript and the app's suggested takes. [observed + inference]
- Premium cues: near-white page `#ffffff`/`#fcfcf8`, ink `#292929`, muted `#6a6c6a`, olive/lime accent `#94f27f` with dark green text `#0d7916`, soft green tint `#e5eacd`, warm yellow `#febe29`; Quadrant serif at 86px/400/0.93/-1.728 and Melange body 16/400/1.5; radii 1–28px; spacing 64–160px. [observed — design system + autopsy]
- CSS tokens: `--color-accent: #94f27f`, `--color-accent-strong: #79d65e`, `--color-accent-text: #0d7916`, `--color-fill-primary: #292929`, `--color-oats-neutral-50: #fcfcf8`, `--color-oats-neutral-800: #292929`, `--color-oats-neutral-900: #212121`, `--color-tertiary: #6a6c6a`, `--color-ink-danger: #bd4a30`, `--color-fill-danger: #e95d3d`. [observed]
- Layout: centered 3-line serif headline ~48px in the first viewport, sans subhead, olive pill CTA, two mockups anchor the bottom at ~55% height. [observed]
- Transfer: light mode with an off-white canvas, dark ink and one olive-lime accent is a credible alternative to the rejected white/purple SaaS look. The two-pane "Your notes / AI enhanced" split maps almost 1:1 to transcript beside suggestions. Use restrained semantic colour: green for kept, red/terracotta for removed. [inference]
- Do not transfer: the marketing headline at 86px and the Apple-only download CTA. Quadrant and Melange are commercial; find OFL equivalents. [inference]
- States: no hover/selected/empty states visible; the two panes are static mockups. [unknown]

**5. Linear — the token-level operational-UI reference**
- Name/URL: Linear, https://linear.app. [observed — `mcp__inspo_get_screen(linear-app)`]
- Images: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/linear-app/hero.1440.webp?v=1777897828`; full `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/linear-app/full.1440.webp?v=1777897828`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/linear-app/thumb.384.webp?v=1777897828`. [observed]
- Surface: marketing landing; hero is an app screenshot with left sidebar (Inbox, Issues, Reviews) and an issue detail ("Faster app launch"). [observed in autopsy]
- Similarity: the best reference for a dense but calm operational shell: sidebar, detail pane, statuses, many explicit states. [observed + inference]
- Premium cues: page ground `#0a0a0a`, off-white `#f5f5f5`, pale-gold marketing accent `#e9d890`; product UI accent is a different violet `#7170ff`; Inter Variable at 64px/510/-1.408 display, 20px/590 h3, 13px buttons, 15px regular UI text, 11–12px micro labels. [observed — autopsy + design system]
- CSS tokens: `--color-bg-level-3: #191a1b`, `--color-bg-quinary: #282828`, `--color-fg-primary: #f7f8f8`, `--color-text-secondary: #d0d6e0`, `--color-text-tertiary: #8a8f98`, `--color-text-quaternary: #62666d`, `--color-line-primary: #37393a`, `--color-line-secondary: #202122`, `--color-line-tertiary: #18191a`, `--color-border-secondary: #34343a`, `--color-border-tertiary: #3e3e44`, `--color-accent: #7170ff`, `--color-accent-hover: #828fff`, `--color-accent-tint: #18182f`, `--color-border-translucent: #ffffff0d`; radii 2/4/6/8/12/32; text sizes 11/12/13/14/15/16/18; weights 400/510/590/680. [observed]
- Layout signature: product UI screenshot as hero, cropped at the bottom; no CTA button in the hero; "real issue data" rather than an abstract illustration. [observed]
- Transfer: this is the closest thing to a ready-made token system for our app. Port the surface ladder, border tiers and text tiers to CSS variables; use 13–15px UI text and 32–40px rows; keep the accent violet for active/approved states only. [inference]
- Do not transfer: the 64px display scale and the massive negative space of the marketing hero. In-app, use 20–24px section titles and 14–16px body. [inference]
- States: the screenshot shows status-like chips and issue metadata, but interaction and transition behaviour is not observable. [unknown]

**6. Amie — light, dense productivity with a single warm highlight**
- Name/URL: Amie, https://amie.so. [observed — `mcp__inspo_get_screen(amie-so)`]
- Images: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/amie-so/hero.1440.webp?v=1777901504`; full `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/amie-so/full.1440.webp?v=1777901504`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/amie-so/thumb.384.webp?v=1777901504`. [observed]
- Surface: marketing landing; embedded app screenshot with sidebar, timeline and email compose panel, lower ~65% of the viewport. [observed in autopsy]
- Similarity: premium light productivity shell; useful for a non-dark option that still feels dense and operational. [observed + inference]
- Premium cues: white `#ffffff`, black text, blue `#14a4fc` action, yellow-ochre `#d6950e` inline highlight behind "without a bot", muted grays in the UI; Inter var, 72px bold display, 16px/1.75 body, 14px/500 captions; radii 3–32. [observed — autopsy + design system]
- CSS tokens: `--color-accent: rgb(253,43,56)` = `#fd2b38`; `--color-gray-885: rgb(25,25,25)`; `--color-gray-50: #fafafa`; `--color-gray-100: #ebebeb`; `--color-blue-400: rgb(65,186,255)` = `#41baff`; `--color-yellow-400: #f6bf33`; `--color-red-400: #fd5561`; `--color-separator: 0,0,0`. [observed]
- Note: the CSS accent is red `#fd2b38`, while the page's visible action colour is blue `#14a4fc`. Two different systems are mixing on the page; do not treat one as canonical. [observed + inference]
- Transfer: the inline highlight is a lightweight way to mark the "take to keep" phrase or a changed plan row. The dense sidebar + content layout is a good model for Projects. [inference]
- Do not transfer: the 72px marketing headline and the email/calendar specifics. [inference]
- States: static screenshot only. [unknown]

**7. Captions — direct creator tool, but the light pastel register is risky**
- Name/URL: Captions, https://captions.ai. [observed — `mcp__inspo_search_screens` + `get_design_system`]
- Images: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/captions-ai/hero.1440.webp?v=1777898851`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/captions-ai/thumb.384.webp?v=1777898851`. [observed]
- Surface: marketing landing. The tool's own tone description says "large, central input area" and "soft pastels". [observed — design-system Tone]
- Similarity: creator video editing/captioning, AI-assisted editing. [observed]
- Premium cues: `#54d3f4` sky, `#93f8fa` pale cyan, `#2a688c` deep blue, `#698a8f`, `#94c3c6`; Exposure display 48px/400/-0.48, DenimINK body 16/1.4; radii 4/8/12/15/40/58; section gap 160px. [observed — design system]
- CSS tokens: `--color-sea: #00d0ff`, `--color-bone: #f5f9fa`, `--color-charcoal: #1d1f20`, `--color-dark-green: #0e663b`, `--color-lime-green: #aaff4e`, `--color-pink-red: #ff423b`, `--color-mustard: #fd3`, `--color-sky: #a6ecff`, `--section-gap: 160px`. [observed]
- Transfer: the semantic palette is richer than the visible marketing pastels; `--color-pink-red` and `--color-dark-green` suggest usable danger/success tones. [inference]
- Do not transfer: the airy pastel gradients and 160px marketing rhythm; at app density they read as a consumer toy rather than an approval tool. [inference]
- States/motion: not observed; no screen autopsy was pulled beyond the palette. [unknown]

**8. Superlist — dark task app with an italic display voice**
- Name/URL: Superlist, https://www.superlist.com. [observed — `mcp__inspo_get_screen(superlist-com)`]
- Images: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/superlist-com/hero.1440.webp?v=1780314278`; full `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/superlist-com/full.1440.webp?v=1780314278`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/superlist-com/thumb.384.webp?v=1780314278`. [observed]
- Surface: marketing landing; embedded dark task UI with sidebar (Inbox, Today, Upcoming, Lists, Trash) and a "Production planning - June" panel. [observed in autopsy]
- Similarity: premium task/project app; the production-planning panel is close to our cut-plan rows. [observed + inference]
- Premium cues: near-black/indigo ground, white headline plus coral/orange second line, Haffer XH SemiBold at 88px/600/0.95/-1.76, 30px h2, 24px h3, 12px body, italic display button; radius 0; spacing 26/40. [observed — design system]
- Page palette: `#048ce4` blue, `#75c1f2`, `#08367c`, `#7d75b3`, `#b67dae`. [observed]
- Transfer: the zero-radius, hard-edged panel language is a useful antidote to "rounded card" SaaS. The sidebar/detail split maps to our project list. [inference]
- Do not transfer: 88px display type and the gradient coral CTA; also Haffer XH is commercial. [inference]
- States: static capture only. [unknown]

**9. Poly — file-browser / media-library language**
- Name/URL: Poly, https://poly.app. [observed — `mcp__inspo_get_screen(poly-app)`]
- Images: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/poly-app/hero.1440.webp?v=1778749352`; full `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/poly-app/full.1440.webp?v=1778749352`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/poly-app/thumb.384.webp?v=1778749352`. [observed]
- Surface: marketing landing; a MacBook on a desk displays a file-browser UI, lower ~55% of the viewport. [observed in autopsy]
- Similarity: media/file library browsing, asset organisation, desktop-app feel. [observed]
- Premium cues: red diamond mark `#d62324`, dark neutral UI, Inter; headline is described as serif but the detected face is Inter — a conflict in the extraction. Treat the type as unresolved. [observed + gap]
- Transfer: the file-browser grid and the physical-desktop framing suggest a "local app" identity, which suits an offline tool. Use the grid for Projects/import; drop the desk photography. [inference]
- Do not transfer: the hero's physical props and lifestyle photography; they are marketing-only. [inference]
- States: none observable. [unknown]

**10. Raycast — density and keyboard-first chrome, but marketing-only capture**
- Name/URL: Raycast, https://raycast.com. [observed — `mcp__inspo_get_screen(raycast-com)`]
- Images: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/raycast-com/hero.1440.webp?v=1777662025`; full `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/raycast-com/full.1440.webp?v=1777662025`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/raycast-com/thumb.384.webp?v=1777662025`. [observed]
- Surface: marketing landing only; the hero is abstract diagonal red-pink light streaks, no product screenshot. [observed in autopsy]
- Similarity: desktop productivity utility; command-palette density, mono labels, keycap/button language. [observed + inference]
- Premium cues: `#07080a` background, `#101111`/`#18191a`/`#313133` raised surfaces, `#f5f5f7` foreground, `#78787c` tertiary, border `hsl(195,5%,15%)`; Inter 64/600 display, GeistMono 12px buttons; radii 4/6/8/16/20. [observed — design system]
- CSS tokens: `--color-bg: #07080a`, `--color-bg-100: rgb(16,17,17)`, `--color-bg-200: rgb(24,25,26)`, `--color-bg-300: rgb(49,49,51)`, `--color-fg: hsl(240,11%,96%)`, `--color-fg-200: rgb(194,199,202)`, `--color-fg-300: #78787c`, `--color-border: hsl(195,5%,15%)`, `--color-blue: hsl(202,100%,67%)`, `--color-green: hsl(151,59%,59%)`, `--color-red: hsl(0,100%,69%)`, `--color-yellow: hsl(43,100%,60%)`, `--radius-md: 6px`, `--rounding-normal: 8px`. [observed]
- Transfer: surface ladder and mono micro-labels are excellent for job IDs, timecodes and status metadata. [inference]
- Do not transfer: the light-streak hero and the 64px marketing type; both are pure landing-page theatre. [inference]
- States: none observable. [unknown]

**11. Krea — creative-suite register, weaker editor match**
- Name/URL: Krea, https://krea.ai. [observed — `mcp__inspo_get_screen(krea-ai)`]
- Images: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/krea-ai/hero.1440.webp?v=1780313919`; full `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/krea-ai/full.1440.webp?v=1780313919`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/krea-ai/thumb.384.webp?v=1780313919`. [observed]
- Surface: marketing landing; an iMac on a desk shows the Krea interface, lower ~55% of the viewport, with a peach/salmon glow. [observed in autopsy]
- Similarity: AI creative suite for images/video/3D; the creative-tool register is relevant, the workflow is not. [observed]
- Premium cues: dark ground, 3-line centered 400-weight headline, fixed nav with App/Image/Video/Upscaler/API/Pricing, Suisse Intl, warm accent `#ce9e33`, peach `#e3a290`; 45/55-ish text/visual balance. [observed — autopsy + palette]
- Transfer: the 400-weight display instead of a heavy bold is a sophisticated move; it reads premium without shouting. [inference]
- Do not transfer: the iMac-on-desk photography and the "world's most powerful" marketing register. [inference]
- States: none observable. [unknown]

**12. Novu — dev-dashboard register, not a product-screen match**
- Name/URL: Novu, https://novu.co. [observed — `mcp__inspo_search_screens` + `get_design_system`]
- Images: hero `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/novu-co/hero.1440.webp?v=1780314206`; thumb `https://0nme3pk5am3urwa9.public.blob.vercel-storage.com/captures/novu-co/thumb.384.webp?v=1780314206`. [observed]
- Surface: marketing landing; no app screenshot was fetched, so any dashboard claim is unverified. [unknown]
- Similarity: developer tooling / notification workflow; lower than the others. [inference]
- Premium cues: dark technical register, `#04c6ed` cyan accent, `#9aaadc` lavender, `#04748c` deep teal, `#8d629c`; brother-1816 at 52px/500/-1.04, body 16/400/1.5, 14px captions, 15px buttons; radii 2/4/6/10/12/16/20/50; 4px base spacing. [observed — design system]
- CSS tokens: `--color-token-tag: #00c951`, `--color-attribute: #ad46ff`, `--color-meta: #313233d6`, `--color-tag: #313233`, `--color-meta-string: #2b7fff`. [observed]
- Transfer: the cyan/green/violet tag colours are a good model for status chips, provided we define one semantic role per colour. [inference]
- Do not transfer: the bento marketing layout and the 52px display scale. [inference]
- States: not observed. [unknown]

### Inferences
- The archive splits into two useful registers: **dark workbench** (Frame.io, Diffusion, Linear, Superlist, Raycast, Krea) and **light editorial** (Granola, Amie, Descript's tools page). The rejected directions were all metaphor-heavy (film strips, paper/highlighter) or generic SaaS (white/purple rounded cards); none of the top references relies on those devices. These references win by typographic discipline and surface hierarchy, not by a visual metaphor.
- The most transferable premium signal is **restrained accent budget**: one chromatic accent, a neutral surface ladder, and content-coded colours only where they carry meaning.
- The strongest category matches are Frame.io and Diffusion; the strongest structural match for our transcript review is Granola; the strongest token system is Linear.

### Gaps
- No capture shows the **A/B take comparison** screen from any product. Frame.io and Descript are the nearest analogues (playback + comments/agent panel), but no side-by-side compare UI was found.
- No capture shows upload dropzones, job progress, failure/retry states, or approval confirmation. The archive is marketing-page biased.
- No motion data. All screenshots are static; no scroll or interaction recording is exposed by these tools.

---

## 3. Ranked top five

### Takeaway
Rank by **transfer to our exact screens**, not by overall beauty: Frame.io, Diffusion Studio, Descript, Granola, Linear. Amie is the first alternate if we choose a light-mode product.

### Cited Findings
1. **Frame.io** — closest category and best dark operational chrome for a media library plus review/detail pane. [observed: https://frame.io ; `mcp__inspo_get_screen(frame-io)`]
2. **Diffusion Studio** — the only captured multi-track editor UI; best reference for timeline/track colour semantics on a near-black canvas. [observed: https://diffusion.studio/ ; `mcp__inspo_get_screen(diffusion-studio)`]
3. **Descript** — transcript-first editing and the strongest proof that an editorial serif plus utilitarian app UI can coexist. [observed: https://descript.com ; `mcp__inspo_get_screen(descript-com)`]
4. **Granola** — two-pane notes/transcript + AI-enhanced view maps directly to Source review, in a calm light palette. [observed: https://granola.ai ; `mcp__inspo_get_screen(granola-ai)`]
5. **Linear** — the most complete set of real product tokens for sidebar/detail/status density; the best system to port into CSS variables. [observed: https://linear.app ; `mcp__inspo_get_design_system(linear-app)`]

### Inferences
- A hybrid direction is defensible: **Linear's token discipline + Frame.io's media surfaces + Descript's editorial type accent + Granola's two-pane review**. That is a system, not a moodboard. [inference]
- If the user rejects dark again, **Granola (light) + Amie (light)** are the fallback pair; if they want a distinctive non-SaaS signature, **Descript's serif** is the lowest-risk editorial move. [inference]
- If the report can show only three images, use Frame.io hero (media dashboard), Diffusion hero (editor/timeline) and Granola hero (two-pane transcript). They cover the three core surfaces and both surface modes. [inference]
- The one-line definition of "premium" supported by these captures: **tight type scales, one accent, layered near-black or off-white surfaces, thin borders, and real product UI as the hero image** — not decorative gradients. [inference]

### Gaps
- These five are ranked on screenshots and tokens, not on a live usability review. No keyboard, focus, contrast or performance evidence was gathered.
- "Premium" remains a judgement; no tool returned a premium score.

---

## 4. Design systems for the top five: fonts, palettes, CSS variables, type ramps, colour roles

### Takeaway
The most reusable data is the **actual CSS variable dumps**, not the five-colour page palettes. Linear and Raycast give near-complete surface/text/border ladders; Diffusion gives a dark editor canvas; Descript gives a warm editorial palette; Granola gives a light, organic palette. Font licensing is the main constraint: Geist and Inter are plausible self-hostable choices, while FrameGothic, Brett, Booton, Quadrant, Melange, Haffer XH, Suisse Intl and Exposure are commercial and cannot simply be copied.

### Cited Findings

#### Frame.io
- Design system: https://inspomcp.dev/d/frame-io/DESIGN.md. [observed]
- Fonts: **FrameGothic** display; secondary `NeueMachinaInktrap`; detected Times/Arial are likely fallbacks. [observed, fallback judgement inference]
- Type ramp: h1 80px/600/1.04/-3.6; h2 48px/600/1.02/-1.92; h3 12px NeueMachinaInktrap; body 10px Times; button 13px Arial. The body/button values look like extraction artefacts; do not implement them literally. [observed + inference]
- Palette roles: page grey-05 `#0d0d18`, grey-10 `#161722`, grey-12 `#1d1f2c`, grey-20 `#2e2f40`, grey-90 `#dedfee`; accent `#f5f5f8`; cobalt-light `#6369ff`; iris-light `#9f75f9`; coral `#fc856d`; turquoise `#6199f6`. [observed]
- Radius: 2/6/8/12/20/40 with 20 = 2rem. Spacing: 6/10/16/24/32/40/48/54/62/80/96/124/144/160/192/228/240/480. [observed]
- Colour roles are heuristic; the CSS names (grey-05, cobalt-light, coral) are more trustworthy than the five-colour extraction. [observed + inference]

#### Diffusion Studio
- Design system: https://inspomcp.dev/d/diffusion-studio/DESIGN.md. [observed]
- Font: **Geist Variable** only. [observed]
- Type ramp: h1 51px/470/1.1/-1.28; h2 30px/470/1.38/-0.75; h3 16px/470/1.38; body 16px/400/1.6; caption 14px/520/1.43/-0.35; button 14px/470. [observed]
- Palette roles: page accent `#1cbc34` green, `#84d4e4` cyan, `#08578e` blue, `#6c979e`, `#acd2d3`. The actual CSS brand token is a red-orange `oklch(65% .224 25.72)`, so the page palette is not the brand token. [observed]
- Surface tokens: `--background: oklch(10% 0 0)`, `--card: oklch(20% 0 0)`, `--muted: oklch(19.8% 0 0)`, `--secondary: oklch(25.4% 0 .27)`, `--border: oklch(100% 0 0/.1)`, `--highlight: oklch(94.6% 0 0/.1)`, `--radius: .625rem`. [observed]
- Radius: 0/10/14/26. Spacing: 24/32/48/64/80/128. [observed]
- Tone: "video editor built on an infinite canvas", multi-track timeline, export up to 4K. [observed — description]

#### Descript
- Design system: https://inspomcp.dev/d/descript-com/DESIGN.md. [observed]
- Fonts: **Brett** display, **Booton** body/UI; a Gamuth display face is also declared. These are commercial. [observed]
- Type ramp: h1 Brett 18px (artefact), h2 Brett 18px, h3 Booton 20px/600, body Booton 16px/400/1.5, button Booton 16px/400/1.5. Use the autopsy's ~60px display / 16px body instead. [observed + inference]
- Colour tokens: `--Core-Screen-Black: #27181e`, `--Core-White: #fffafc`, `--Maroon-950: #190308`, `--Maroon-700: #772a4d`, `--Maroon-500: #ab5c86`, `--Maroon-100: #f4d7ea`, `--Red-500: #e62324`, `--Red-400: #ff5340`, `--Green-300: #5baa7b`, `--Green-200: #84c696`, `--Lilac-400: #8787e0`, `--Neutral-750: #4c343e`, `--Neutral-500: #8b6f7a`, `--Neutral-100: #e4dde0`. [observed]
- Radius: 0/4/8/12/50/60. Spacing: 10/24/64/86/88/104. [observed]
- Colour story: a warm near-black plus warm off-white, with coral as the only saturated action colour; green and lilac exist in the token set but are not dominant on the landing. [observed + inference]

#### Granola
- Design system: https://inspomcp.dev/d/granola-ai/DESIGN.md. [observed]
- Fonts: **Quadrant** display, **Melange** body. Both commercial; find OFL equivalents. [observed + inference]
- Type ramp: h1 86px/400/0.93/-1.728; h2 160px/400/1/-2.4; h3 24px/400/1.05/-0.24; body 16px/400/1.5; caption 13px/400/1.23/0.13; button 14px/400/1.29/0.14. [observed]
- Colour tokens: `--color-accent: #94f27f`, `--color-accent-strong: #79d65e`, `--color-accent-text: #0d7916`, `--color-fill-primary: #292929`, `--color-oats-neutral-50: #fcfcf8`, `--color-oats-neutral-800: #292929`, `--color-oats-neutral-900: #212121`, `--color-tertiary: #6a6c6a`, `--color-ink-danger: #bd4a30`, `--color-fill-danger: #e95d3d`, `--color-oats-green-100: #e5eacd`, `--color-oats-yellow-200: #febe29`. [observed]
- Radius: 0/1/4/6/8/10/12/16/18/24/28. Spacing: 64/112/120/128/160. [observed]
- Colour story: off-white paper, near-black ink, muted olive/khaki support, lime accent used for positive/AI emphasis, terracotta danger. [observed + inference]

#### Linear
- Design system: https://inspomcp.dev/d/linear-app/DESIGN.md. [observed]
- Font: **Inter Variable**, with `--font-settings: "cv01", "ss03"`. [observed]
- Type ramp: h1 64px/510/1/-1.408; h2 48px/510/1/-1.056; h3 20px/590/1.33/-0.24; body 16px/400/1.5; button 13px/400/1.5. UI sizes 11/12/13/14/15/16/18; title1 36px. [observed]
- Surface tokens: `--color-bg-level-3: #191a1b`, `--color-bg-quinary: #282828`, `--color-fg-primary: #f7f8f8`, `--color-text-secondary: #d0d6e0`, `--color-text-tertiary: #8a8f98`, `--color-text-quaternary: #62666d`, `--color-line-primary: #37393a`, `--color-line-secondary: #202122`, `--color-line-tertiary: #18191a`, `--color-border-secondary: #34343a`, `--color-border-tertiary: #3e3e44`, `--color-border-translucent: #ffffff0d`. [observed]
- Accent: `--color-accent: #7170ff`, hover `#828fff`, tint `#18182f`, selection `color-mix(in lch, #5e6ad2, black 10%)`. [observed]
- Radius: 2/4/6/8/12/32 + full. Spacing: 8/14/17/20/24/32/40/72/80/128/224. [observed]
- Colour story: neutral near-black surfaces, cool grey text tiers, a violet product accent that is distinct from the pale-gold marketing accent. [observed + inference]

### Inferences
- **Font strategy for our app:** Geist (Diffusion) and Inter (Linear/Amie) are the safest starting points because they are widely available and plausibly open-licensed; verify the exact licence text and self-host only a subset. Do not ship FrameGothic, Brett, Booton, Quadrant, Melange, Haffer XH, Suisse Intl or Exposure without a licence. [inference]
- **Token strategy:** port Linear's surface/text/border ladder into CSS custom properties, then swap the hue per direction. This is a smaller, more maintainable move than copying any single page's look. [inference]
- **Accent strategy:** keep one saturated action colour; use content-coded colours only for timeline clips and keep/remove status. Do not use four accent hues decoratively. [inference]
- **Type strategy:** a serif display at 24–32px for screen titles plus a sans at 14–16px for controls can deliver the editorial premium cue without the marketing scale. Descript and Granola prove the pairing; neither proves it at app density. [inference]

### Gaps
- No design system exposes a complete **semantic state palette** (success/warning/danger/info/disabled) with accessible contrast pairs. The nearest are Granola's `ink-danger`/`fill-danger`, Linear's accent tints, and Captions' `pink-red`/`dark-green`. These are starting points, not a verified a11y palette.
- No font licences were verified in this session. The self-hostable/open-licence requirement remains an implementation check.
- The five-colour palettes are page-frequency data, not UI token roles. Do not treat them as design tokens without checking the CSS variables/source.

---

## 5. App-like components, nearest neighbours, and whether any in-app flow is captured

### Takeaway
Several captures **show** product UI embedded in marketing pages (Frame.io, Diffusion, Descript, Linear, Granola, Amie, Superlist, Poly), but the archive has **no logged-in app flow**. The component search is marketing-only. Nearest-neighbour results are useful for discovery but are dominated by shared page layout, not shared product category.

### Cited Findings
- `mcp__inspo_find_components features --industry creator` returned marketing feature sections for Creators Spotify, Ghost, Lemonsqueezy, Burb, Contra Labs, Beard Meats Food and Linktree. None is an app-shell/table/timeline component crop. [Tool: `mcp__inspo_find_components`]
- `mcp__inspo_find_components hero --industry developer-tools` returned Algolia, Arweave, Astro, Atlassian, Azure, Biome and Bolt. These are marketing heroes, not product components. [Tool: `mcp__inspo_find_components`]
- `mcp__inspo_find_components features --industry ai` returned Anthropic, Bolt, Claude, Cluely, Cohere, Cursor, Devin and E2B feature sections. None is an app-shell, timeline or job-state component; they are marketing feature blocks, some with product screenshots. [Tool: `mcp__inspo_find_components`]
- `mcp__inspo_find_components features --industry media` returned Archdaily, Are.na, BBC, BBC Earth, Creative Review, Creators Spotify, CuriosityStream, Google Design, Discord and Dropout. The Creators Spotify crop is a marketing section with a phone mockup, not a creator dashboard. [Tool: `mcp__inspo_find_components`]
- The tool's own type list confirms only eight marketing component classes; there is no app component class. [Tool: `mcp__inspo_find_components --help`]
- **Descript's nearest neighbours** (embedding): Modal, Bolt, Linear · About, Builder, MICRODOT, Dolby, Diffusion Studio, Cohere. The category-relevant hits are Diffusion (#7) and Linear (#3); the rest share the dark "Specimen" page shape. [Tool: `mcp__inspo_find_similar --slug descript-com`]
- **Linear's nearest neighbours**: Builder, Modal, Bolt, Remix, Descript, Vite, Dolby, Locomotive. Descript (#5) is the only content-category neighbour; the rest are dark technical marketing pages. [Tool: `mcp__inspo_find_similar --slug linear-app`]
- **Diffusion's nearest neighbours**: Builder, Descript, Remix, Dolby, MICRODOT, Linear · About, Modal, xAI. Descript (#2) and Linear (#6) are the useful ones. [Tool: `mcp__inspo_find_similar --slug diffusion-studio`]
- **Amie's nearest neighbours**: Lookback, Smartsheet, Anytype, Trychroma, Granola · Updates, Cursor · Learn, Ghost · Creators, Snap. Granola (#5) and Lookback (#1) are the relevant ones; the rest are light SaaS pages. [Tool: `mcp__inspo_find_similar --slug amie-so`]
- **Captured page flows** (via `mcp__inspo_get_site_pages`):
  - Descript: landing → pricing → about → other (`--tools`). [observed]
  - Linear: landing → pricing → features → about → blog → docs → other (`--brand`). [observed]
  - Raycast: landing → pricing → blog → changelog → other (`--why`). [observed]
  - Amie: landing → pricing → blog → changelog → docs. [observed]
  - Frame.io: landing → pricing → changelog → other (`--lp-signup`) → other (`--resources`). [observed]
- None of those sequences is a signed-in app flow. The "other" pages are tools/brand/lp-signup/resources, not the editor or job queue. [observed]
- The `--pageType auth` query returned non-auth pages (GitHub profile, Fontshare specimen, Lusion portfolio, YouTube Music), confirming that page-type labels are unreliable for app-flow research. [Tool: `mcp__inspo_search_screens --pageType auth`]

### Inferences
- Use nearest-neighbour results as a **discovery aid only**. They rank visual/page similarity, so they mix true category peers with unrelated dark marketing sites. Do not cite "nearest neighbour" as proof of product similarity. [inference]
- The absence of app flows is the biggest evidence gap for our project: we cannot observe how any of these products handles empty states, re-run, cancel, failure, or approval. Those must be designed from first principles, using the token systems above. [inference]
- If the report needs "in-app flow" evidence, the honest answer is: **no captured in-app flow exists in this slice**. The closest evidence is (a) embedded app screenshots on landings and (b) public docs/pricing pages. [inference]

### Gaps
- No app-level component crops; no timeline, table, player, transcript, upload or job-state examples in the component index.
- No state-transition or motion recordings.
- No authenticated pages, so no real setup/sign-in, project list, source review, cut-plan review or jobs/export screen from any product.

---

## 6. Transfer map to our screens, and what not to borrow

### Takeaway
Borrow **systems**, not page compositions. The highest-value transfers are token ladders, transcript/timeline layout grammar, and a disciplined accent budget. The lowest-value transfers are marketing heroes, oversized display type, abstract light streaks, lifestyle photography, and full-bleed gradients.

### Cited Findings

| Our screen | Closest reference(s) | What transfers | What does not transfer |
|---|---|---|---|
| Setup / sign-in | Linear, Raycast, Granola | Calm neutral surface, one accent, 13–15px UI text, 6–8px radius controls, mono micro-labels for version/build info. [inference from observed systems] | Marketing hero type, light-streak backgrounds, 64–88px headlines. |
| Projects / import | Frame.io, Poly, Amie | Media/file grid with clear thumbnails; persistent sidebar; visible status chips; restrained surface ladder. [inference] | Desk photography, floating hero mockups, 80px display type. |
| Source review | Granola, Descript, Frame.io | Two-pane transcript + suggestions; document/transcript as the primary surface; player/detail rail; warm off-white or warm black; serif only for the screen title. [inference] | Granola's 86px marketing headline; Descript's burgundy full-page field; commercial fonts. |
| Cut-plan review | Diffusion Studio, Frame.io, Linear | Timeline blocks with content-coded colours; thin 10%-white borders; selected/kept/removed states; A/B panes side by side; comment/annotation rail. [inference] | Infinite-canvas freedom, abstract footage, marketing gradients. |
| Jobs / export | Linear, Raycast, Novu | Status chips with one semantic colour per state; progress rows; mono timecodes/job IDs; honest failure/retry surfaces. [inference] | Bento marketing layout, oversized numbers used as decoration. |
| Global | Descript, Granola | Editorial serif for screen titles + sans for controls; one accent colour; restrained shadows; 4px spacing base. [inference] | Serif at marketing scale; multiple accent hues; decorative textures. |

### Inferences
- A concrete direction that satisfies "premium but operational" without repeating the rejected three:
  - **Dark workbench option:** Linear's surface/text/border tokens + Frame.io's media-library layout + Diffusion's timeline colour semantics + a Geist/Inter UI face. Descript's serif appears only at 24–32px for screen titles.
  - **Light editorial option:** Granola's off-white/ink/olive tokens + Descript's serif title + Linear's density rules + semantic terracotta for removal. This is the safer choice if the user rejects dark again.
- The rejected directions all used a **metaphor** (film edge, grease pencil, paper/highlighter). These references are premium because they use **hierarchy, restraint and craft**, which is more durable for an approval tool.
- Keep marketing effects out of the app: no full-bleed hero imagery, no scroll storytelling, no abstract WebGL/light streaks, no 60–88px display type, no lifestyle desk photography. None of these helps a creator compare two takes or approve a cut. [inference]

### Gaps
- No reference shows an A/B take comparison or an approval gate, so the layout for our most important screen must be derived, not copied.
- No reference gives job progress/failure patterns. Linear/Raycast offer a status-chip vocabulary, but not the actual progress UX.
- No motion/transition evidence. Any motion recommendation would be speculation.
- No accessibility evidence (contrast ratios, focus rings, target sizes) was collected. The token values are observations, not a11y approval.

---
