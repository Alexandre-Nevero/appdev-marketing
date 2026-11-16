# Marketing automation: twelve project directions

Research date: November 16, 2026. Research memo, not a PRD or implementation commitment.

## Recommendation

Prototype **real-footage UGC variant assembly** if the team wants a visible media-automation result and can test rendering early. Prefer **solo-shoot coverage and pickup detection** if preventing wasted production work matters more than editing effects. **Release preflight and delivery packaging** is the strongest smaller alternative: concrete automation, observable failures, less subjective judgment.

These are project-selection recommendations, not claims of an uncontested market. Existing products cover substantial portions of every direction. The useful question is whether a narrowly defined workflow beats the target user's current tools on a real task.

Do not combine all twelve directions into one application. Select one core job and, at most, one adjacent supporting step.

## Scope and evidence

- The supplied COMP 019 document is titled a midterm departmental-examination reviewer for A.Y. 2026–2027. Its outline covers Scrum, C#/.NET, Git, and MVC. It is not a final-project grading rubric. Exact final assessment criteria, deadline, team capacity, deployment environment, and permitted paid services remain unknown. [S01]
- The repository initially contained a README and icon, with no application code. This memo does not assume an existing implementation.
- Four parallel Codex research tracks covered video/UGC, expert-content operations, growth/creator operations, and platform feasibility. Main recommendations were checked against primary sources rather than accepted from delegate summaries alone.
- Official product pages establish advertised capabilities, not tested quality, adoption, conversion lift, or willingness to pay. Official developer documentation establishes documented constraints, not successful account-level access.
- Proposed pains, differentiators, metrics, and evaluation thresholds below are hypotheses and research designs. No user interviews, paid pilots, workflow timings, or live integrations were performed.

### What the research supports

Patreon's 2025 State of Create reports that 78% of surveyed creators say burnout affects their motivation, and 81% want direct communication with fans. These are self-reported results from a vendor-sponsored survey, not evidence that creators want any particular automation tool. They support investigating workload and owned-audience workflows; they do not validate demand for the products below. [S02]

Basic AI editing is not an open field. Descript advertises instruction-driven editing; OpusClip AI Producer advertises turning a single-person talking-head recording into a finished video; Adobe Premiere advertises natural-language footage search, text-based editing, and translated captions. [S03–S05]

Nor is source-grounded content an untouched niche. Castmagic's current feature page describes recurring content workflows, source-citing plans, interviews, and lead capture. A proposal claiming that existing repurposers lack source links would be wrong. [S06]

Two different products are often called UGC automation:

1. **Authentic-footage automation:** organize, select, edit, caption, and deliver recordings made by actual creators.
2. **Synthetic creator-style production:** generate a presenter or avatar performing a script. HeyGen explicitly markets this approach. It does not establish that a genuine customer had the depicted experience. [S07]

For a student project, authentic footage makes provenance, evaluation, and a consented demo easier to explain. That is a scope recommendation, not a guarantee of commercial advantage.

## 1. Real-footage UGC variant assembler

**User and job:** A solo UGC creator or small brand has filmed usable material but repeatedly rebuilds similar ads from the same shoot.

**Concrete failure:** Three hooks, two CTAs, and two lengths create twelve theoretical combinations. Some exceed duration, use an unapproved take, or repeat the wrong claim. Merely producing many files does not produce twelve usable ads.

**Automation:** Upload approved real clips; assign or suggest hook, demonstration, proof, and CTA segments; lock approved body sections; create a constrained variant plan; render only selected combinations. Each output keeps its source clip/time range and approval version. Human approves shot choices, claims, captions, and the final export.

**Smallest demo:** Eight short clips; three hook choices; one fixed body and CTA; three downloadable vertical MP4s. Changing an approved source invalidates affected output approvals. Do not build a timeline editor.

**Existing solutions:** Descript and OpusClip already automate edits. Billo advertises a creator-content production pipeline. Synthetic platforms also produce variants, so “many videos from one brief” alone is not differentiation. [S03, S04, S07, S08]

**Narrow hypothesis:** A constrained, real-footage-only workflow with approved components and traceable outputs saves more revision work than a general editor for this particular user.

**Measure:** Hands-on minutes per accepted variant, accepted exports per shoot, source/approval errors, rendering cost per accepted output. Do not claim improved ad performance without a separate properly designed campaign evaluation.

**Main risk / kill condition:** Media processing and quality control, not text generation. Stop if export quality is poor, reviewers rebuild most cuts, or a familiar editor finishes the same package faster. Prototype one real render before committing to the project.

## 2. Solo-shoot coverage checker and pickup planner

**User and job:** One person scripts, films, and edits product or educational videos. They need to know whether the shoot contains everything required for the planned deliverable.

**Concrete failure:** Editing starts after the setup is dismantled; the demonstration close-up, proof shot, or final CTA is missing. A new filming session becomes necessary.

**Automation:** Turn an approved brief into required shots; group recording tasks by setup; associate uploaded takes with requirements; transcribe dialogue; distinguish confirmed coverage, missing material, and uncertain suggestions; generate a short pickup list.

**Smallest demo:** Six explicit shot requirements and five supplied takes. Show the uncovered requirement, upload its replacement, and move the job from incomplete to ready for editing. Manually confirmed visual tags are acceptable; do not imply speech recognition proves visual coverage.

**Existing solutions:** StudioBinder already imports scripts into shot-list workflows, supports shot tagging, and groups shots by camera setup. A shot-list generator alone is weak differentiation. [S09]

**Narrow hypothesis:** Comparing the intended deliverable with actual captured takes, then issuing targeted pickups, is more useful for a solo operator than another planning board.

**Measure:** Missing required shots caught before edit, false-ready decisions, reshoot requests, and time to confirm coverage.

**Main risk / kill condition:** False confidence is worse than a checklist. Start with user-confirmed mappings and deterministic completeness rules; add visual suggestions only after evaluation. Stop if manual tagging takes longer than checking the footage.

## 3. Searchable reusable-footage library

**User and job:** A creator or small editor has material across many shoots and needs a particular approved moment without replaying folders of footage.

**Concrete failure:** They remember a useful demonstration but cannot find its source, or find it without knowing whether it can still be reused.

**Automation:** Ingest files, extract transcript/timecodes and technical metadata, create thumbnails, suggest tags, and search by dialogue plus human-confirmed shot descriptions. Apply explicit creator, product, language, campaign, and permitted-use filters.

**Smallest demo:** Twenty short clips across three shoots. Search for a spoken phrase and filter to an approved product demonstration. Open the result at the relevant time. Start with ordinary database search rather than a separate vector database.

**Existing solutions:** Premiere already offers natural-language footage search. Its current page also advertises assistance with footage organization. Do not describe semantic media search itself as new. [S05]

**Narrow hypothesis:** A lightweight cross-shoot catalog that combines retrieval with explicit reuse eligibility fits users who do not want to manage everything inside an editing project.

**Measure:** Time to retrieve an acceptable clip, usable results among the first five, expired/unapproved assets incorrectly returned as eligible.

**Main risk / kill condition:** Ingest time, storage, and inaccurate visual tags can erase the savings. Test with genuinely varied footage, not ten clips whose filenames already reveal the answer. Stop if folders and naming conventions are enough.

## 4. Raw-takes-to-approved-rough-cut assistant

**User and job:** A solo talking-head creator records repeated takes and needs a coherent first cut without losing qualifications or changing their meaning.

**Concrete failure:** The clearest opening comes from one take and the best explanation from another; an automatic cut removes a caveat or joins incompatible sentences.

**Automation:** Transcribe with timecodes; suggest repeated-take groups and removable pauses; propose a segment sequence; let the creator accept/reject each segment; render a simple rough cut with the original audio.

**Smallest demo:** A three-to-five-minute recording containing obvious retakes. Produce one approved thirty-to-forty-five-second cut and a source-range manifest. No voice cloning or generated replacement speech.

**Existing solutions:** Descript, Premiere text-based editing, and OpusClip AI Producer directly overlap. OpusClip's documented focus on single-person talking-head footage is especially close. [S03–S05]

**Narrow hypothesis:** A stricter, reviewable edit plan that preserves claim context may help one specific instructional or testimonial format. This is not a broad AI-editor opportunity.

**Measure:** Time to first approved cut, suggested segments retained, meaning-changing omissions caught, and manual recuts.

**Main risk / kill condition:** Crowded and subjective. Stop if users prefer the incumbent's default result or if the project depends on proving an undefined “better edit.”

## 5. Interview-to-approved-expert-content desk

**User and job:** An expert-led business records interviews or voice notes and needs publishable content with correct attribution and review.

**Concrete failure:** A fluent draft contains an unsupported number, turns a tentative statement into a certainty, or attributes one speaker's experience to another.

**Automation:** Upload consented recordings; transcribe and label speakers; draft a small content set; attach factual claims and quotations to source passages; separate unsupported material; request speaker approval before export.

**Smallest demo:** One interview, one short post, and one newsletter draft. Every quotation opens its exact source range. Removing or changing a source flags dependent drafts for reapproval.

**Existing solutions:** Castmagic already generates recurring content sets, applies brand voice, and cites source moments in content planning. “Recording to posts with citations” is therefore not sufficient differentiation. [S06]

**Narrow hypothesis:** Claim-by-claim attribution and approval/version dependencies may help teams where review is the bottleneck. Verify this by testing the real competitor workflow, not by assuming a feature is absent from its marketing page.

**Measure:** Unsupported claims caught, reviewer correction time, attribution accuracy, and drafts actually approved for use.

**Main risk / kill condition:** Source links do not prove a statement is true; they only show what was said. Stop if reviewers replay the entire recording anyway or if available products already satisfy the review requirement.

## 6. Customer-question-to-recording queue

**User and job:** A consultant, educator, or small business repeatedly answers questions across support messages, calls, and comments but has no reliable process for turning them into content.

**Concrete failure:** Generic ideas fill the calendar while recurring, answerable customer questions remain scattered and unanswered publicly.

**Automation:** Import an intentionally supplied question batch; redact identities; group duplicates; preserve source wording and sample counts; compare with an existing-answer inventory; prepare one recording prompt and draft answer; mark covered only after an approved asset is attached.

**Smallest demo:** Thirty supplied questions grouped into five topics, two already answered. Generate a recording task for an uncovered topic, attach an answer video, and update coverage.

**Existing solutions:** Castmagic already uses library-grounded planning, asynchronous interviews, and questions as content signals. The distinction must be a cross-source answer-coverage workflow, not topic suggestions alone. [S06]

**Narrow hypothesis:** A source-counted backlog with an explicit unanswered/recorded/approved state is more actionable than a general content planner.

**Measure:** Duplicate answers avoided, accepted recording prompts, and time from a recurring question to an approved answer.

**Main risk / kill condition:** Counts describe the imported sample, not market demand or purchase intent. Start with CSV/manual imports rather than scraping private groups. Stop if users cannot supply sources or do not act on the queue.

## 7. Code-switch caption and localization review

**User and job:** A bilingual creator produces speech mixing Filipino and English, with names, local terms, and product vocabulary that need careful caption review.

**Concrete failure:** A plausible transcript changes a brand name, negation, price, or intended tone; translated captions sound unnatural or become unreadable at the original pace.

**Automation:** Transcribe a short clip; apply a user-approved glossary; highlight uncertain or changed terms; preserve numbers and names for explicit confirmation; support side-by-side original and translated subtitles; warn about reading speed and caption boundaries; export reviewed SRT and video.

**Smallest demo:** Two consented code-switched clips, one glossary, two reviewed caption tracks. Keep the original voice. Human correction is part of the product, not a hidden failure.

**Existing solutions:** Riverside advertises multilingual transcription and editable caption files; Premiere advertises caption translation. Generic “many languages” is not differentiation. Neither vendor's headline claim establishes accuracy on the proposed local test set. [S05, S10]

**Narrow hypothesis:** A glossary-led review workflow for specific code-switching and terminology reduces correction time compared with a general transcription tool.

**Measure:** Human-corrected errors involving names/numbers/negation, correction time, and bilingual reviewer acceptance. Word error rate alone is insufficient for meaning-critical mistakes.

**Main risk / kill condition:** Requires bilingual evaluators and a real local dataset. Do not claim general models fail Filipino or that the proposed tool outperforms them before testing. Stop if corrections and glossary setup add work.

## 8. Release preflight and delivery-pack automation

**User and job:** A creator or tiny agency has finished an edit but repeatedly prepares delivery files and checks the same technical and campaign requirements.

**Concrete failure:** The video has the wrong aspect ratio, its subtitle file belongs to an earlier revision, the promised CTA link is broken, or the ZIP contains the wrong approved version.

**Automation:** Inspect media metadata; compare with a versioned delivery profile; validate subtitle timing; check owned CTA URLs safely; compare required files and approval versions; block packaging on deterministic failures; generate a manifest and delivery ZIP. Flag rather than claim to automatically resolve visual or legal concerns.

**Smallest demo:** An intentionally wrong-size video, an out-of-range subtitle cue, and a missing CTA file. Show exact failures; correct them; download the approved package. ffprobe provides machine-readable media information for the metadata portion. [S11]

**Existing solutions:** Editors already provide exports and production features. The proposed application is an external delivery gate tying assets, revisions, metadata, subtitles, and campaign instructions together, not a new editor. [S05]

**Narrow hypothesis:** Repeated handoff errors justify a small automated gate outside the editing tool.

**Measure:** Seeded errors detected, false warnings, final-delivery rejections, and minutes spent preparing each accepted package.

**Main risk / kill condition:** Distinguish what can be tested from what needs human inspection. Metadata cannot establish caption legibility or whether an endorsement is appropriate. Stop if clients have few repeatable requirements or their existing checklist takes less time.

## 9. UGC permissions, expiry, and renewal automation

**User and job:** A small brand reuses creator assets and testimonials across organic posts, ads, landing pages, and edits.

**Concrete failure:** An asset is marked approved without a record of which uses were permitted; a permission change does not reach the derivative videos made from it.

**Automation:** Collect an asset and explicit permitted-use fields; review; record channel, editing allowance, and expiry; track derivative outputs; send internal expiry reminders; block new in-app reuse after expiry or revocation; open a renewal request.

**Smallest demo:** One testimonial approved for organic use but not paid ads. Allow one use and reject the other. Change permission and mark dependent exports ineligible for new delivery.

**Existing solutions:** Senja already includes consent collection and approval workflows. Insense advertises brief workflows and content rights. A testimonial form plus an approved checkbox is not a new product. [S12, S13]

**Narrow hypothesis:** Cross-source, derivative-aware permission tracking helps teams that source assets outside a single marketplace.

**Measure:** Time to answer whether an asset may be used for a specified placement, disallowed in-app uses stopped, and renewals completed before expiry.

**Main risk / kill condition:** This records permissions; it does not determine legal sufficiency. It cannot recall downloaded files or delete content already posted elsewhere. Stop if target users already have sufficient rights records or rarely reuse limited-rights assets.

## 10. Brief-to-delivery creator handoff automation

**User and job:** A small brand works with creators it already knows and manages briefs, revisions, and deliverables through messages and folders.

**Concrete failure:** A creator films to an old brief; a revised hook is missing; final approval refers to the wrong version.

**Automation:** Structure a brief into required deliverables; record creator acceptance of the brief version; send due-date reminders; collect drafts; consolidate timestamped feedback; detect missing deliverables; require approval of the current version before packaging.

**Smallest demo:** One brand, two creators, one revised brief. Changing the required CTA creates an outstanding task for only the affected deliverable. Finish with one versioned delivery package.

**Existing solutions:** Insense already advertises creator briefs, campaigns, rights, and production workflows. Billo also supplies creator production. A general marketplace or all-in-one creator platform is unjustified scope. [S08, S13]

**Narrow hypothesis:** A lightweight tool for creators sourced elsewhere can reduce handoff mistakes without requiring a marketplace, payments system, or full project-management product.

**Measure:** Brief-related rework, missing items at deadline, conflicting revisions, and time from draft upload to approval.

**Main risk / kill condition:** Easily becomes a generic task board. Exclude discovery, escrow, payment handling, and creator ranking. Stop if a shared folder and existing board already solve the target team's process.

## 11. Content-to-consented-lead workflow

**User and job:** A creator or small business offers a useful guide in content but manually reconciles requests, subscribers, delivery, and follow-ups.

**Concrete failure:** A comment or repeated webhook is treated as a new subscriber; the wrong guide is delivered; a person who opted out remains queued for follow-up.

**Automation:** Connect a content item to an approved lead magnet and owned landing page; record campaign/source attribution; collect explicit opt-in; deduplicate; deliver the correct resource; enroll eligible contacts in a bounded approved sequence; stop pending messages after withdrawal. A comment-to-link integration is optional, not the core dependency.

**Smallest demo:** A real owned form, test email delivery, duplicate submission, and unsubscribe before the next scheduled message. Show the actual resulting state. If social comments are simulated, label them simulated.

**Existing solutions:** Manychat already offers comment-triggered replies, DMs, and lead capture. Kit already offers automated funnels and sequences. A generic comment-to-DM flow or email sequence builder would duplicate mature products. [S14, S15]

**Narrow hypothesis:** The handoff from a specific content promise to correct resource delivery, consented segmentation, and visible exceptions needs less manual reconciliation for a selected niche.

**Measure:** Missed valid deliveries, duplicate sends, ineligible messages prevented, and verified opt-ins per campaign. Form attribution is not proof that content caused a purchase.

**Main risk / kill condition:** Platform access, sending reputation, consent, and opt-out handling. A comment is not blanket permission for indefinite follow-up. Stop if a straightforward Manychat–Kit connection already resolves the entire job.

## 12. Evergreen-content dependency and refresh workflow

**User and job:** An expert-led business has an archive containing changing prices, dates, offers, instructions, and destination URLs.

**Concrete failure:** An offer changes, but old posts, captions, landing pages, and derivative drafts still repeat it.

**Automation:** Import an owned content inventory; record facts and destinations selected for tracking; detect link failures or owner-entered changes; find dependent items; draft targeted revisions; require reapproval; prepare a repromotion package with updated metadata.

**Smallest demo:** Five archive items linked to one offer. Change its price or expiry; flag only the dependent items; approve updated drafts. Avoid treating every old post as stale.

**Existing solutions:** Kit already creates RSS-driven email drafts, digests, and optional automatic sends. Routine RSS-to-email is not the opportunity. [S16]

**Narrow hypothesis:** Keeping related content consistent after a concrete change is more useful than another scheduler or content recycler.

**Measure:** Relevant stale references found, false positives, revision time, and time from a source change to approved replacements.

**Main risk / kill condition:** Age alone does not establish inaccuracy; outside facts may need verification. Exported drafts do not mean remote posts were updated. Stop if the user's archive is too small or contains few changing dependencies.

## Selection: what to test first

These are qualitative judgments about student-project scope, not measured market scores.

| Direction | First-prototype complexity | Best reason to choose | Main reason to hesitate |
| --- | --- | --- | --- |
| 1. Real-footage variants | Higher | Visible exported automation; rich media workflow | Rendering quality and incumbent overlap |
| 2. Shoot coverage | Medium | Prevents a concrete downstream production failure | False-ready decisions; tedious manual tagging |
| 3. Footage library | Medium–higher | Repeated retrieval task with measurable output | Existing search; ingest effort |
| 4. Rough-cut assistant | Higher | Obvious editing demo | Strong direct competitors; subjective quality |
| 5. Expert-content desk | Medium | Review and attribution are testable | Source-grounded repurposing already exists |
| 6. Question-to-recording queue | Medium | Uses supplied audience questions, not generic ideas | Sparse inputs and weak follow-through |
| 7. Code-switch review | Medium–higher | Locally testable quality problem | Requires bilingual evaluation |
| 8. Release preflight | Lower–medium | Objective failures, artifacts, and repeatable tests | Existing checklist may be sufficient |
| 9. Permission/renewal workflow | Lower–medium | Strong data/state model; no social API needed | Rights pain unvalidated; no legal guarantee |
| 10. Creator handoff | Medium | Clear roles, versioning, and delivery state | Can become generic project management |
| 11. Content-to-lead | Medium; higher with social DMs | Direct marketing-automation experiment | Strong incumbents and platform constraints |
| 12. Archive refresh | Lower–medium on owned data | Bounded change propagation | False freshness signals; small archive |

**Best ambitious media project:** 1. **Best production-workflow hypothesis:** 2. **Best small, testable automation:** 8. **Safest relational-workflow alternative:** 9. **Best direct growth-funnel experiment:** 11, if it beats an existing integration on a real task.

## Platform constraints that can change the project

### TikTok

TikTok currently restricts unaudited Direct Post clients to private posts and a small posting-user limit. More importantly, its intended-use rules reject tools limited to internal/private use; an uploader just for a team's own accounts is an explicitly unacceptable example. Do not make public TikTok autoposting a required final-project outcome. Private testing is not proof of audit eligibility. [S17]

### Instagram

The private-reply API works with professional-account content and specific login/permission requirements. Its documentation says: “Only one message can be sent to the commenter.” Follow-up depends on the recipient responding, with a limited messaging window. Manychat also documents that the initial private reply does not by itself open the normal follow-up window. This is not permission for unrestricted cold DMs. [S14, S18]

Professional-account content publishing can be a later integration, but login route, access level, and account ownership must be verified before promising availability to other people. No account-level preflight was performed for this research.

### YouTube: important recent correction

Google's November 2, 2026 revision explicitly removed the private-only restriction for uploads from unverified API projects. Older advice repeating that restriction is now stale. OAuth and quota requirements remain separate; explicitly request private visibility for rehearsal uploads instead of assuming the platform forces it. [S19]

### Core demo independent of social publishing

Finish at an app-owned result: consented input, durable processing, editable result, human approval, actual MP4/SRT/ZIP or actual owned-form/email workflow. That is a complete automation even when the user publishes manually. Label export, sandbox delivery, simulated events, and live posts separately.

## Minimal C#/.NET MVC shape

Recommended architecture, not an implementation plan:

- One MVC application for uploads/forms, review, approvals, and downloads.
- One relational database holding source assets, versions, permissions, jobs, attempts, and output records.
- Private media storage outside publicly browsable application paths.
- One background worker for transcription, media inspection, and rendering; persist jobs so a process restart does not erase work.
- Ordinary HTTP integrations for any selected transcription or rendering provider. One provider per required function is enough.
- A bounded template renderer rather than a custom timeline editor. Use a tested local FFmpeg build or one hosted render provider after an early technical spike; check the chosen build's license and codec requirements before distribution.
- Start with metadata and transcript search. A vector database, multi-agent orchestration, microservices, and a generic workflow builder are not prerequisites.

Microsoft documents hosted services in ASP.NET Core web apps and Worker Services. This does not mean the same setup can be pasted into classic MVC 5. Confirm whether the course expects ASP.NET Core MVC or classic ASP.NET MVC before choosing the hosting approach. [S20]

The project's owned engineering should be its data model, state transitions, constraint checks, review/version rules, error recovery, and artifact packaging. A single prompt forwarded to a vendor with a nice UI is a weak demonstration of automation engineering.

### Reliability and cost boundaries

- Do not run lengthy transcription or rendering inside an HTTP request.
- Version the exact material approved. A changed source, caption, claim, or permission can require renewed approval.
- Make retry behavior explicit. Repeated webhooks, double clicks, and ambiguous provider timeouts must not silently duplicate work or publishing.
- Validate upload size/type; set resource limits; protect credentials; scope any server-side URL fetching to prevent access to internal resources.
- Measure input minutes, render attempts, storage, and review time. Budget per accepted output, not merely per API call. Rejected drafts and failed renders still consume resources.
- Publish no claims of savings, virality, leads, or revenue before measurement. Downloads are not successful posts; generated assets are not accepted assets.

## How to choose without building twelve prototypes

Proposed research sequence, not measured results:

1. Recruit three to five people doing the target job now. Ask to see their last actual project, files, revisions, and current tools. Avoid asking whether they like an imagined product.
2. Have each person repeat one real task with their current workflow. Record hands-on time, accepted outputs, errors, and what required judgment.
3. Perform the proposed automation manually with the same inputs. This tests the value of the workflow before testing an AI model.
4. Compare against the nearest incumbent, including its current automation features. “We can code it” is not a reason to replace a tool that already works.
5. Test one end-to-end technical spike using real media or a real owned-form/email loop. Reject directions that depend on unapproved social access or unproven rendering.
6. Choose explicit pass/fail thresholds before evaluation. Illustrative target: materially lower hands-on time without worse accepted-output quality. The exact target should come from the measured baseline, not a made-up industry standard.

For any future implementation, write failing behavioral tests first and mutation-check the important boundaries: wrong approval version, expired permission, missing required shot, duplicate job delivery, invalid subtitle range, and follow-up after opt-out. No production code was written in this research task.

## Source register

All sources accessed November 16, 2026 unless a publication date is explicitly stated. Vendor numerical performance claims were not treated as independently established results. URLs below support the named capabilities or restrictions, not the proposed unmet-market hypotheses.

- **S01 — Supplied COMP 019 reviewer.** Retrieved through Google's text-export endpoint. Covers Scrum, C#/.NET, Git, and MVC; no final-project grading rubric found. https://docs.google.com/document/d/12SseQZnUzLoUI74zz1__nuJ94Rp3CmeN9kChTmscxQM/edit
- **S02 — Patreon, State of Create (2025).** Survey framing, burnout-motivation response, and desire for direct fan communication. https://stateofcreate.co/ ; release announcement dated February 19, 2025: https://news.patreon.com/articles/state-of-create
- **S03 — Descript, Underlord.** Advertised instruction-driven editing and media workflow capabilities. https://www.descript.com/underlord
- **S04 — OpusClip, AI Producer.** Raw talking-head footage to edited output; documented single-person focus and unsupported multi-camera/screen-recording inputs. https://producer.opus.pro/
- **S05 — Adobe, Premiere AI features.** Media Intelligence search, footage organization assistance, text-based editing, translated captions. https://www.adobe.com/products/premiere/ai-video-editing.html
- **S06 — Castmagic, features.** Recurring content set, source-citing content planning, asynchronous interviews, and lead capture. https://www.castmagic.io/features
- **S07 — HeyGen, UGC.** Synthetic creator-style presenters and video variants; distinct from genuine creator-shot footage. https://www.heygen.com/ugc
- **S08 — Billo, for brands.** Advertised creator-ad production pipeline. Its performance language is promotional, not evidence of guaranteed results. https://billo.app/for-brands/
- **S09 — StudioBinder, shot-list software.** Script imports, shot tagging, and camera-setup grouping already exist. https://www.studiobinder.com/shot-list-storyboard/
- **S10 — Riverside, transcription.** Multilingual transcription, editable transcripts, and SRT/TXT export; advertised accuracy was not adopted as an independently tested benchmark. https://riverside.com/transcription
- **S11 — FFmpeg, ffprobe documentation.** Machine-readable media/container/stream inspection. https://ffmpeg.org/ffprobe.html
- **S12 — Senja, form setup.** Testimonial form and consent configuration; the help center also documents approval workflows. https://support.senja.io/how-to-set-up-questions-and-pages-in-senja-form-rlui9
- **S13 — Insense.** Advertised creator marketplace, brief, rights, and campaign workflow capabilities. https://insense.pro/
- **S14 — Manychat, Instagram comments trigger.** Public/private replies and lead capture; private-reply interaction and follow-up limitations. Page updated October 29, 2026. https://help.manychat.com/en/articles/17741897-instagram-post-and-reel-comments-trigger
- **S15 — Kit, visual automations.** Existing email funnels, sequences, and automation capabilities. https://kit.com/features/automations
- **S16 — Kit, RSS connections.** Automatic drafts/digests and optional sends; page dated September 17, 2026. https://help.kit.com/en/articles/2502636-how-to-connect-your-rss-feed-to-kit
- **S17 — TikTok, Content Sharing Guidelines.** Unaudited-client private visibility, user cap, intended-use restrictions, and explicit user control. Page updated August 4, 2026. https://developers.tiktok.com/docs/en/content-sharing-guidelines
- **S18 — Meta, Instagram private replies.** Professional-account requirements and restricted private-reply/follow-up behavior. Retrieved through Grounded when the web fetch was unavailable. https://developers.facebook.com/documentation/instagram-platform/private-replies
- **S19 — Google, YouTube Data API revision history.** November 2, 2026 removal of private-only restriction for unverified-project uploads; privacy defaults described separately. https://developers.google.com/youtube/data/revision_history
- **S20 — Microsoft, ASP.NET Core hosted services.** Background work in web apps and Worker Services. Retrieved through Grounded and checked against Microsoft Learn. https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-10.0

## Remaining unknowns

No final grading rubric, working budget, timeline, or framework version was supplied. No competitor account was tested hands-on. No local user workflow or willingness to switch/pay was validated. No live platform account permissions or API quotas were tested. No legal clearance is implied by a permission record. Recommendations should be narrowed after a real-workflow test, not promoted directly into a feature-heavy PRD.
