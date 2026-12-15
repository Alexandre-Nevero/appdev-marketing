/* Dimension section port: ring intro -> shatter -> chain -> iris detail. */
(() => {
    "use strict";
    const root = document.querySelector("[data-dim]");
    if (!root) return;
    const { clips, previews } = JSON.parse(root.querySelector("[data-dim-data]").textContent);
    const TAU = Math.PI * 2, STEP = TAU / clips.length;
    const takes = clips.filter((clip) => clip.kind === "take");
    const pause = clips.find((clip) => clip.kind === "pause");
    const outcome = { kind: "outcome", name: "Your preview", take: "Sample", color: "#233bc8" };
    const guide = [...takes, pause, outcome];
    let items = guide;
    let reviewIndex = 0, lastTake = 0;

    const posterFor = (e) => (e === outcome ? "/media/sample/sample.jpg" : `${e.file}.jpg`);
    const srcFor = (e) => e === outcome ? e.src : `${e.file}.mp4`;
    const clamp = (e, t, n) => (e < t ? t : e > n ? n : e);
    const lerp = (e, t, n) => e + (t - e) * n;
    const smooth = (e) => e * e * (3 - 2 * e);
    const seed = (e) => ((0x9e3779b1 * e) >>> 0) / 0xffffffff;
    const rgba = (hex, a) => {
        const n = parseInt(hex.slice(1), 16);
        return `rgba(${(n >> 16) & 255},${(n >> 8) & 255},${n & 255},${a})`;
    };
    const p2out = (t) => 1 - Math.pow(1 - t, 3);
    const p2in = (t) => t * t * t;
    const p3out = (t) => 1 - Math.pow(1 - t, 4);
    const p3inOut = (t) => (t < 0.5 ? 8 * t * t * t * t : 1 - Math.pow(-2 * t + 2, 4) / 2);
    const sineOut = (t) => Math.sin((t * Math.PI) / 2);
    const sineInOut = (t) => 0.5 - 0.5 * Math.cos(Math.PI * t);

    // Opening pile: the cards gather at the centre as a loose deck, ghosts behind one sharp
    // card, then the bloom pulls them out into the ring. Numbers mirror the reference capture.
    // The lone card is take 1 playing, so it holds long enough to be watched (~2.6 s) before the
    // bloom; the headline is in by ~3.1-3.45 s, and any scroll down the page skips the hold at any point.
    // Every beat is long enough to read as one continuous motion rather than a snap.
    const PILE = {
        dur: 3.47,       // pile clock; hold ends at ~2.6 s, in seconds
        bloomAt: 2.6,    // bloom starts after the lone card holds
        bloomDur: 1.9,   // power2.out, ring settles ~4.5 s
        titleBy: 2.95,   // the headline fades in by now even if a card still crosses it
        titleDur: 0.5,   // headline fade once the deck has cleared the words
        hold: 0.75,      // the lone card holds at the centre for this share of the pile
        ramp: 0.25,      // entry ramp width, in pile progress
        stagger: 0.02,   // per-card entry delay, in pile progress
        leadDelay: 0.15, // front card entry start, seconds; clears the page's own first-paint work
        leadDur: 0.6,    // front card entry: opacity 0->1, blur 7->0, scale .62x -> 1x the solo peak
        leadScale: 0.62,
        leadBlur: 7,
        lead: 0.9,       // angle lead, so the sharp front card sits lower right
        r1: 120,         // deck radius as a card enters
        frontR: 130,     // the sharp card leads further out
        scale: 0.9,      // card scale, times the seed scale
        soloPx: 340,     // the playing lone card peaks at min(340px, 72vw, 54vh); layout() turns
        soloVw: 0.72,    // that into frontScale, the front card's size over the seed size
        soloVh: 0.54,
        ghost: 0.38,     // trailing card opacity
        blur: 1.6,       // trailing card blur, px
    };
    // The bent row: the active card lies flat at the centre and the others turn toward the viewer on
    // a concave curve, so their outer edges come nearer and stand taller (the perspective origin sits
    // low, so they rise more than they drop). deg: how far a card turns at 0-4 places from the centre.
    // depth: the perspective, in card widths. hinge: how much of a neighbour's near edge depth a card's
    // inner edge keeps, so the heights step up smoothly. Each card past the active one shows about 0.7
    // of its width and an outer edge about 1.25x taller; a 1366px window still shows a sliver of the
    // second card at each side.
    const ARC = { deg: [0, 64, 72, 77, 80], depth: 4.4, hinge: 0.6 };
    const pileCos = [], pileSin = [];
    for (let i = 0; i < clips.length; i++) {
        const a = i * STEP + PILE.lead;
        pileCos[i] = Math.cos(a);
        pileSin[i] = Math.sin(a);
    }

    // Tiny tween driver.
    const tweens = new Set();
    let tdrv = 0;
    function tickT(now) {
        tdrv = 0;
        for (const o of [...tweens]) {
            let k = (now - o.t0) / o.dur;
            if (k < 0) continue;
            if (k > 1) k = 1;
            o.update(o.ease(k));
            if (k === 1) {
                tweens.delete(o);
                if (o.done) o.done();
            }
        }
        if (tweens.size) tdrv = requestAnimationFrame(tickT);
    }
    function tw(o) {
        if (reduced) {
            o.update(1);
            o.done?.();
            return;
        }
        o.t0 = performance.now() + (o.delay || 0) * 1000;
        o.dur = Math.max((o.dur || 0) * 1000, 1);
        o.ease = o.ease || ((t) => t);
        tweens.add(o);
        if (!tdrv) tdrv = requestAnimationFrame(tickT);
        return o;
    }
    function killTag(tag) {
        for (const o of [...tweens]) if (o.tag === tag) tweens.delete(o);
    }

    // The shared header sits over the stage in a 76px band.
    const headerBottom = () => Math.max(76, document.querySelector("body > header")?.getBoundingClientRect().bottom || 0);
    const stageW = () => root.clientWidth || document.documentElement.clientWidth || window.innerWidth;

    function layout() {
        const s = stageW(), a = window.innerHeight, mob = window.innerWidth <= 700;
        // One centred composition under the header: the decision (HEAD), the active 16:9 card, then the
        // take and its controls (PANEL); phones keep a bottom row for browsing and "How it works" (FOOT).
        // The card is as wide as the screen allows while the bent row still shows a neighbour on each
        // side: about 78% of a phone, 37% of a 1366px window. The space held for the words above and
        // below never changes between clips, so the row stays put while they change.
        const top = headerBottom(), HEAD = mob ? 104 : 96, PANEL = mob ? 206 : 186, FOOT = mob ? 66 : 20, GAP = 14;
        let e = Math.min(640, s * (0.37 + 0.41 * Math.pow(clamp((1366 - s) / 976, 0, 1), 0.7)));
        let t = (e * 9) / 16;
        const room = a - top - HEAD - PANEL - FOOT - 2 * GAP;
        if (t > room) { t = Math.max(room, 120); e = (t * 16) / 9; }
        const rowTop = top + HEAD + GAP + Math.max(0, room - t) / 2;
        const o = clamp(Math.min(s, a) / 900, 0.34, 1);
        // The ring is an ellipse wide enough that its cards clear the headline instead of crossing it.
        // Its clearance keeps the card measure the opening was tuned with, so the ring does not move.
        const d = 0.38 * Math.min(s, a), card = 0.245 * o * (mob ? Math.min(0.78 * s, 360) : Math.min(460, 0.86 * s));
        // Centre the intro in the open space below the fixed header (and above any mobile dock) so
        // the top ring card never slides behind the masthead.
        const ringHalf = (ringCards[0] ? ringCards[0].offsetHeight * 0.245 * o : 0) / 2;
        let introCy = (top + a) / 2;
        if (mob) {
            const dock = document.querySelector("[data-dim-card]");
            const bottom = dock ? a - dock.offsetHeight - parseFloat(getComputedStyle(dock).bottom || "0") : a;
            introCy = clamp((top + bottom) / 2, top + d + ringHalf + 8, (top + a) / 2);
        }
        root.style.setProperty("--dim-intro-lift", `${(a / 2 - introCy).toFixed(1)}px`);
        // Keep the settled ring (including its 1.6% outward breath and slight tilt) clear of the header.
        let ringKy = 1;
        if (!mob) {
            const maxRy = (a - top) / 2 - ringHalf * 1.07 - 8;
            if (maxRy > 0 && d * 1.016 > maxRy) ringKy = clamp(maxRy / (d * 1.016), 0.72, 1);
        }
        const h1 = root.querySelector(".dim-title-h");
        const hr = h1 ? h1.getBoundingClientRect() : null;
        const clear = (hr ? hr.width / 2 : 0) + card * 0.6 + 24;
        // Desktop: wide enough to clear the corners of every line too, not only the headline's sides
        // at the ring's middle. Each line, grown by a tilted card, must sit inside the ellipse even when
        // the settled ring breathes 1.6% inward. Phones cannot clear the words and are handled below.
        let cornerKx = 1;
        if (!mob) {
            const hh = ringHalf * 1.07 + 4, inward = 0.984, ry = inward * d * ringKy;
            for (const el of root.querySelectorAll(".dim-title > *")) {
                let lines;
                if (el.matches("[data-dim-cta]")) lines = [...el.children].map((c) => c.getBoundingClientRect());
                else {
                    const rg = document.createRange();
                    rg.selectNodeContents(el);
                    lines = [...rg.getClientRects()];
                }
                for (const q of lines) {
                    if (q.width < 1) continue;
                    const x = Math.max(Math.abs(q.left - hh - s / 2), Math.abs(q.right + hh - s / 2));
                    const y = Math.max(Math.abs(q.top - hh - introCy), Math.abs(q.bottom + hh - introCy)) / ry;
                    if (y < 1) cornerKx = Math.max(cornerKx, x / (inward * d * Math.sqrt(1 - y * y)));
                }
            }
        }
        const ringKx = clamp(Math.max(clear / d, cornerKx), 1, Math.max(1, (s / 2 - card * 0.6 - 16) / d));
        // Where the ring cannot clear the words (narrow screens), cards dim as they pass behind them.
        // The words run from the headline down through the sample link and the line under it.
        const rows = [...root.querySelectorAll(".dim-title > *")].map((el) => el.getBoundingClientRect());
        const words = hr && {
            left: Math.min(...rows.map((x) => x.left)),
            right: Math.max(...rows.map((x) => x.right)),
            top: hr.top,
            bottom: Math.max(...rows.map((x) => x.bottom)),
        };
        // Phones: the ring cannot clear the words sideways, so it is drawn just tall enough that the
        // cards at its top and bottom sit clear of them; only the side cards pass behind the words.
        if (mob && words) {
            const need = Math.max(words.bottom - introCy, introCy - words.top) + ringHalf + 14;
            const room = Math.min(introCy - top, a - introCy) - ringHalf - 8;
            ringKy = clamp(need / d, 1, Math.max(1, room / d));
        }
        // The lone card is big enough to watch; the ring cards keep their own size (ovScale).
        const cardPx = ringCards[0]?.offsetWidth || 340;
        const soloPx = Math.min(PILE.soloPx, PILE.soloVw * s, PILE.soloVh * a);
        const frontScale = soloPx / (cardPx * 0.5 * o);
        return { vw: s, vh: a, mobile: mob, top, cardW: e, cardH: t, rowTop, gap: mob ? 10 : 16, ovScale: 0.245 * o, seedScale: 0.5 * o, frontScale, ringKx, ringKy, words, introCy };
    }

    // The composition's measures go to CSS (dimension.css): the row, the words around it, and the sound
    // switch 12px inside the active card's top-right corner.
    function publishGeom() {
        const set = (k, v) => root.style.setProperty(k, `${v.toFixed(1)}px`);
        set("--dim-top", geom.top);
        set("--dim-row-top", geom.rowTop);
        set("--dim-card-w", geom.cardW);
        set("--dim-card-h", geom.cardH);
        set("--dim-sound-right", (geom.vw - geom.cardW) / 2 + 12);
        row.style.perspective = `${(ARC.depth * geom.cardW).toFixed(0)}px`;
        root.classList.toggle("dim-compact", geom.mobile);
    }

    // DOM refs.
    const ambient = root.querySelector("[data-dim-ambient]");
    const glow = root.querySelector("[data-dim-glow]");
    const introLayer = root.querySelector("[data-dim-intro]");
    const poly = root.querySelector("[data-dim-poly]");
    const ringCards = [...root.querySelectorAll("[data-dim-ring]")];
    const titleWrap = root.querySelector("[data-dim-title]");
    const chainLayer = root.querySelector("[data-dim-chain]");
    const row = root.querySelector("[data-dim-row]");
    const head = root.querySelector("[data-dim-head]");
    const panel = root.querySelector("[data-dim-panel]");
    const elNum = root.querySelector("[data-dim-num]");
    const elName = root.querySelector("[data-dim-name]");
    const elMetam = root.querySelector("[data-dim-metam]");
    const elStatus = root.querySelector("[data-dim-status]");
    const prompt = root.querySelector("[data-dim-prompt]");
    const compareBtn = root.querySelector("[data-dim-compare]");
    const otherBtn = root.querySelector("[data-dim-other]");
    const previewBtn = root.querySelector("[data-dim-preview]");
    const takeKeys = root.querySelector("[data-dim-takes]");
    const pauseKeys = root.querySelector("[data-dim-pause]");
    const answers = root.querySelector("[data-dim-result]");
    const browseBtn = root.querySelector("[data-dim-browse]");
    const library = root.querySelector("[data-dim-library]");
    const browseControls = root.querySelector("[data-dim-browsing]");
    const sampleLinks = [...document.querySelectorAll("[data-sample-link]")];
    const elDecide = root.querySelector("[data-dim-decide]");
    const chipBtns = [...root.querySelectorAll("[data-dim-choice]")];
    const elDesc = root.querySelector("[data-dim-desc]");
    const pagerBtns = [...root.querySelectorAll("[data-dim-step]")];

    // State.
    let state = "intro";
    let b = 0;
    let pos = 0;           // where the row is drawn: b at rest, between two cards only while it glides
    let dark = true;
    let detail = null;     // M: { proj, x, y }
    let detailOpen = false;// A
    let geom = layout();
    // Web fonts change the headline's width; measure the ring's clearance again once they are in.
    document.fonts?.ready.then(() => { if (state === "intro") geom = layout(); });
    publishGeom();

    // The reel is a sticky stage inside a taller track (_Dimension.cshtml), and the page's own scroll
    // position continuously scrubs the row: wheel, touchpad, touch and keys all scroll natively and
    // nothing is cancelled. Card 0 sits at INTRO, consecutive cards are SEG apart, and TAIL gives a
    // short beat on the last card before the reel unsticks into "How it works". Once scrolling pauses,
    // the row settles cleanly onto a whole card and only then starts playing its video.
    const track = root.closest("[data-dim-track]");
    const INTRO = 0.35, SEG = 0.34, TAIL = 0.35;
    const introPx = () => root.offsetHeight * INTRO;
    const segPx = () => root.offsetHeight * SEG;
    const cardY = (n) => introPx() + n * segPx();
    const maxCardY = () => cardY(items.length - 1);
    const trackY = () => (track ? -track.getBoundingClientRect().top : 0);
    let lastY = trackY();
    let scrollDir = 1;
    let targetPos = 0;
    let scrubbing = false;
    let scrubRaf = 0;
    let scrubLast = 0;
    let settleTimer = 0;
    let snapCancel = null;
    let leaving = false;   // "How it works" is gliding out: the cards it passes do not play
    const choices = { take: "pending", pause: "pending" };
    const ea = { spin: 0, spinT: 0, bloom: 0, pile: 0, title: 0, titleStart: false, solo: 0, introDone: false, t0: 0, settledAt: 0, last: 0 };
    const es = [];
    const blurAt = new Float32Array(16);
    const ringW = ringCards[0] ? ringCards[0].offsetWidth : 340;
    // The row: still posters past each end (edges), then a card per clip in the list (cards).
    const cards = [], cardVids = [], edges = [[], []];
    const finePointer = window.matchMedia("(pointer: fine)").matches;
    const mouse = { x: -1, y: -1, has: false };
    const grow = { v: 0 };
    const floatAmt = [];
    const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    // The headline is part of the bloom, not the pile: keep it out of the first frames.
    titleWrap.style.opacity = reduced ? "1" : "0";
    // The first ring card is take 1 itself: while it holds alone at the centre it plays, muted, under
    // its poster. The poster stays on top until a real frame is shown, so a slow or failed load never
    // leaves a black card. Reduced motion keeps the still poster and never downloads the clip.
    const leadVid = !reduced && ringCards[0] ? (() => {
        const v = document.createElement("video");
        v.muted = true;
        v.defaultMuted = true;
        v.setAttribute("muted", "");
        v.loop = true;
        v.playsInline = true;
        v.preload = "auto";
        v.setAttribute("aria-hidden", "true");
        v.src = srcFor(items[0]);
        attachMediaDiagnostics(v, v.src);
        const live = () => ringCards[0].classList.add("dim-ring--live");
        if (v.requestVideoFrameCallback) v.requestVideoFrameCallback(live);
        else v.addEventListener("playing", live, { once: true });
        ringCards[0].prepend(v);
        return v;
    })() : null;
    const playLead = () => {
        if (!leadVid) return;
        leadVid.currentTime = 0;
        leadVid.play().catch(() => {}); // blocked or failed: the poster stays
    };
    const pauseLead = () => { if (leadVid) leadVid.pause(); };

    const cur = () => items[b];

    const posAt = (y) => clamp((y - introPx()) / segPx(), 0, Math.max(items.length - 1, 0));
    const indexAt = (y) => clamp(Math.round(posAt(y)), 0, Math.max(items.length - 1, 0));
    // Browsing all clips lengthens the track; review shortens it again.
    const sizeTrack = () => track?.style.setProperty("--dim-run", `${Math.round(100 * (INTRO + SEG * Math.max(items.length - 1, 0) + TAIL))}svh`);

    function cancelSnap() {
        if (!snapCancel) return;
        const fn = snapCancel;
        snapCancel = null;
        fn();
    }

    function clearSettle() {
        if (settleTimer) {
            clearTimeout(settleTimer);
            settleTimer = 0;
        }
    }

    function setScrollTop(trackOffset) {
        if (!track) return;
        const top = window.scrollY + track.getBoundingClientRect().top + trackOffset;
        window.scrollTo({ top: Math.max(0, Math.round(top)), behavior: "instant" });
        lastY = trackY();
    }

    // Buttons, keys, cards and browsing put the page right on that card's resting offset. The stage is
    // sticky, so the instant jump is invisible and go()'s own tween animates the card; a smooth scroll
    // would pass through every card in between.
    function scrollToCard(n) {
        cancelSnap();
        clearSettle();
        scrubbing = false;
        setScrollTop(cardY(n));
    }
    const lockPage = (on) => document.documentElement.classList.toggle("dim-lock", on);

    function applyTheme() {
        dark = document.documentElement.getAttribute("data-theme") !== "light";
        const eo = cur();
        const ec = dark ? "#0c0c10" : "#c3bfb9";
        const ed = dark ? "#f3f1ec" : "#141414";
        const eu = dark ? "rgba(243,241,236,0.68)" : "#4a4742";
        const ep = dark ? "rgba(243,241,236,0.22)" : "rgba(20,20,20,0.32)";
        const em = dark ? "#cdd0d8" : state === "chain" ? eo.color : "#c79a6a";
        root.style.setProperty("--ec", ec);
        root.style.setProperty("--ed", ed);
        root.style.setProperty("--eu", eu);
        root.style.setProperty("--ep", ep);
        root.style.setProperty("--em", em);
        ambient.style.background = `radial-gradient(58% 50% at 50% 44%, ${rgba(em, dark ? 0.16 : 0.13)}, transparent 70%)`;
        glow.style.display = dark ? "" : "none";
        poly.setAttribute("stroke", ep);
    }

    const takeWords = { pending: "To decide", kept: "Keep both", t1: "Use take 1", t2: "Use take 2" };
    const pauseWords = { pending: "To decide", kept: "Keep pause", removed: "Trim pause" };

    function updatePreview() {
        const { take, pause } = choices;
        const pending = Number(take === "pending") + Number(pause === "pending");
        // Pending material stays in playback only. The sample link always carries the actual answers.
        const footage = (choice) => choice === "pending" ? "kept" : choice;
        const cut = previews[`${footage(take)}-${footage(pause)}`];
        const original = previews["kept-kept"];
        outcome.src = cut.src;
        outcome.length = cut.length;
        outcome.status = pending ? `${pending} ${pending === 1 ? "choice" : "choices"} left` : "Ready to review";
        outcome.desc = pending
            ? cut === original
                ? "Anything still to decide stays in this preview."
                : `${cut.saved} comes out so far. Anything still to decide stays in this preview.`
            : cut === original
                ? "Nothing comes out. Your preview is the original recording."
                : `${cut.saved} comes out in this draft. Check and approve before rendering.`;
        outcome.caption = `${take === "pending" ? "Takes to decide" : takeWords[take]} · ${pause === "pending" ? "Pause to decide" : pauseWords[pause]}`;
        const href = pending === 2 ? "/demo?fresh=true"
            : `/demo/${pending ? "source" : "plan"}?d1=${take}&d2=${pause}`;
        const action = pending === 2 ? "Try the sample" : pending ? "Continue review" : "Check your cut";
        for (const link of sampleLinks) {
            link.href = href;
            const label = link.querySelector("[data-sample-label]");
            if (label) label.textContent = action;
        }
        previewBtn.querySelector("[data-dim-length]").textContent = cut.length;
        answers.querySelector("[data-dim-take-answer]").textContent = takeWords[take];
        answers.querySelector("[data-dim-pause-answer]").textContent = pauseWords[pause];

        const index = items.indexOf(outcome);
        const card = cards[index];
        if (!card) return;
        const video = cardVids[index];
        if (video.dataset.src !== cut.src) {
            video.dataset.src = cut.src;
            delete video.dataset.mediaError;
            delete card.dataset.mediaError;
            if (video === cardVids[b] && state === "chain" && !detailOpen && !library.open) {
                card.classList.remove("dim-playing");
                video.pause();
                video.src = cut.src;
                video.load();
                syncVideo();
            } else if (video.hasAttribute("src")) {
                card.classList.remove("dim-playing");
                video.pause();
                video.removeAttribute("src");
                video.load();
            }
        }
        card.setAttribute("aria-label", `Open preview, ${cut.length}. ${outcome.caption}`);
        card.querySelector(".dim-outcome-before").textContent = original.length;
        card.querySelector(".dim-outcome-after").textContent = cut.length;
        card.querySelector(".dim-outcome-note").textContent = cut === original && !pending ? "Nothing comes out" : outcome.caption;
        card.classList.toggle("dim-original", cut === original);
    }

    function fate(item) {
        if (item === pause) return choices.pause === "pending" ? "" : choices.pause === "removed" ? "out" : "stays";
        if (item.kind !== "take" || choices.take === "pending") return "";
        return choices.take === "kept" || choices.take === `t${takes.indexOf(item) + 1}` ? "stays" : "out";
    }

    function applyFates() {
        cards.forEach((card, i) => {
            const value = fate(items[i]);
            card.dataset.fate = value;
            const label = card.querySelector(".dim-fate-label");
            label.textContent = value === "out" ? items[i] === pause ? "Trimmed" : "Left out" : "Stays";
            label.hidden = !value;
        });
    }

    function progress(item) {
        if (items === clips) return `Clip ${b + 1} of ${clips.length}`;
        if (item === outcome) return "Sample preview";
        return item === pause ? "Decision 2 of 2" : "Decision 1 of 2";
    }

    function statusFor(item) {
        if (item === outcome) return outcome.status;
        if (item === pause) return pauseWords[choices.pause];
        if (item.kind === "take") return takeWords[choices.take];
        return "Said once · stays";
    }

    function updateLabels() {
        const item = cur(), browsing = items === clips;
        const result = item === outcome, compare = item.kind === "take";
        const decision = !browsing && !result;
        elNum.textContent = progress(item);
        elStatus.textContent = statusFor(item);
        elStatus.dataset.state = result ? "preview" : fate(item) || (item.kind === "single" ? "kept" : "pending");
        elName.textContent = browsing ? item.name : compare ? "Compare takes" : item.name;
        prompt.textContent = browsing
            ? (item.kind === "pause" ? item.desc : `“${item.desc}”`)
            : compare ? "Only take 1 names Artemis II." : item.desc;
        elMetam.textContent = `${item.take} · ${item.length}`;
        elMetam.parentElement.hidden = result;
        compareBtn.hidden = !decision || !compare;
        compareBtn.textContent = item === takes[0] ? "Play take 2" : "Play take 1";
        otherBtn.textContent = compare ? "Review pause →" : "← Compare takes";
        // Under the controls, a quiet line: the words of the take, or what this view changes.
        elDesc.textContent = result
            ? "You can change either decision. The full sample asks you to check and approve your cut."
            : browsing
                ? (item.kind === "single"
                    ? "Stays in your cut. Watching here does not change your choices."
                    : "Part of the two review choices. Return to review to change it.")
                : compare ? `“${item.desc}”` : "";
        elDesc.hidden = !elDesc.textContent;
        elDecide.hidden = !decision;
        takeKeys.hidden = !compare;
        pauseKeys.hidden = compare;
        answers.hidden = !result;
        browseControls.hidden = !browsing;
        chipBtns.forEach((btn) => {
            const key = takeKeys.contains(btn) ? "take" : "pause";
            btn.setAttribute("aria-pressed", String(btn.dataset.dimChoice === choices[key]));
        });
        pagerBtns.forEach((btn) => {
            const end = Number(btn.dataset.dimStep) < 0 ? b === 0 : b === items.length - 1;
            btn.setAttribute("aria-disabled", String(end));
        });
        cards.forEach((card, n) => {
            card.tabIndex = n === b ? 0 : -1;
            card.classList.toggle("dim-on", n === b);
        });
    }

    // Seats one card on its side of the centre, its inner edge at screen distance X from the centre and
    // at depth zi: where its centre goes (cx, z), how far it turns (a), and its outer edge (Xo, zo).
    function seat(d, X, zi, P, h) {
        const k = Math.min(Math.abs(d), ARC.deg.length - 1), i = Math.min(Math.floor(k), ARC.deg.length - 2);
        const a = ((ARC.deg[i] + (ARC.deg[i + 1] - ARC.deg[i]) * (k - i)) * Math.PI) / 180;
        const cx = (X * (P - zi)) / P + h * Math.cos(a), z = zi + h * Math.sin(a), zo = z + h * Math.sin(a);
        return { cx, z, a, zo, Xo: ((cx + h * Math.cos(a)) * P) / (P - zo) };
    }

    // Draws the row at pos. The card nearest the centre is seated first: flat at rest, its inner edge
    // gliding from the centre card's edge to half a gap past the middle as the row moves half a card.
    // Every other card is chained outward from it with the same gap on screen, so the gaps hold while
    // the row slides. pos only comes to rest on a whole card, so the row never settles between clips.
    function place() {
        if (!cards.length) return;
        const els = [...edges[0], ...cards, ...edges[1]];
        const h = geom.cardW / 2, g = geom.gap, P = ARC.depth * geom.cardW, reach = geom.vw / 2 + 40;
        const at = pos + edges[0].length, ia = Math.round(at), d0 = ia - at, s0 = d0 < 0 ? -1 : 1;
        const inner = -h + (h + g / 2) * 2 * Math.abs(d0);
        const seats = new Array(els.length);
        const A = seat(d0, inner, 0, P, h);
        seats[ia] = { x: s0 * A.cx, z: A.z, a: s0 * A.a };
        for (const dir of [1, -1]) {
            // This side starts from the lead card's outer edge, or from its inner edge across the centre.
            let X = dir === s0 ? A.Xo : -inner, Z = dir === s0 ? A.zo : 0;
            for (let i = ia + dir; i >= 0 && i < els.length; i += dir) {
                if (X > reach || Z > 0.7 * P) break;
                const c = seat(i - at, X + g, ARC.hinge * Z, P, h);
                seats[i] = { x: dir * c.cx, z: c.z, a: dir * c.a };
                X = c.Xo;
                Z = c.zo;
            }
        }
        els.forEach((el, i) => {
            const s = seats[i], ad = Math.abs(i - at);
            el.style.visibility = s ? "" : "hidden";
            if (!s) return;
            // At rest the active card is untransformed, so it is drawn as sharp as a flat image.
            el.style.transform = ad < 1e-3 ? "none"
                : `translate3d(${s.x.toFixed(1)}px,0,${s.z.toFixed(1)}px) rotateY(${(-s.a).toFixed(4)}rad)`;
            // Only the active card is bright; the rest are quieter posters.
            el.style.opacity = (1 - 0.4 * Math.min(ad, 1) - 0.1 * clamp(ad - 1, 0, 1)).toFixed(3);
            el.style.zIndex = String(50 - Math.round(10 * Math.min(ad, 4)));
        });
    }

    function pop(el, delay) {
        if (!el) return;
        killTag(el);
        el.style.transformOrigin = "center";
        el.style.opacity = "0";
        el.style.transform = "skewX(-24deg) scaleX(1.24) scaleY(0.7)";
        tw({
            tag: el, delay, dur: 0.26, ease: p2out,
            update: (k) => {
                el.style.opacity = k.toFixed(3);
                el.style.transform = `skewX(${(-24 + 31 * k).toFixed(2)}deg) scaleX(${(1.24 - 0.29 * k).toFixed(3)}) scaleY(${(0.7 + 0.37 * k).toFixed(3)})`;
            },
            done: () => {
                tw({
                    tag: el, dur: 0.5, ease: p3inOut,
                    update: (k) => {
                        el.style.transform = `skewX(${(7 * (1 - k)).toFixed(2)}deg) scaleX(${(0.95 + 0.05 * k).toFixed(3)}) scaleY(${(1.07 - 0.07 * k).toFixed(3)})`;
                    },
                });
            },
        });
    }

    let soundOn = false;
    try { soundOn = localStorage.getItem("dim-sound") === "on"; } catch { /* private mode */ }

    function teardownVids() {
        playback++;
        for (let i = 0; i < cardVids.length; i++) {
            const v = cardVids[i];
            if (!v) continue;
            cards[i]?.classList.remove("dim-playing");
            v.pause();
            v.removeAttribute("src");
            v.load();
        }
        floatAmt.length = 0;
    }

    function attachMediaDiagnostics(el, url, hostEl) {
        el.addEventListener("error", () => {
            const currentAttr = el.getAttribute("src");
            if (!currentAttr) return;
            if (el.dataset.src && currentAttr !== el.dataset.src) return;
            console.warn("[dimension] media failed:", el.currentSrc || currentAttr || url, el.error?.message || el.error?.code || "load error");
            el.dataset.mediaError = "true";
            if (hostEl) hostEl.dataset.mediaError = "true";
        });
    }

    // A late rejection from the previous card must never restart it over the new one.
    let playback = 0;

    function resetCardVideo(card, video, rewind) {
        card?.classList.remove("dim-playing");
        if (!video) return;
        video.muted = true;
        if (!video.paused) video.pause();
        if (rewind && video.readyState >= 1 && video.currentTime > 0) {
            try { video.currentTime = 0; } catch { /* ignore unseekable state */ }
        }
    }

    function pauseCardVideos(rewind) {
        playback++;
        for (let i = 0; i < cardVids.length; i++) resetCardVideo(cards[i], cardVids[i], rewind);
    }

    function revealWhenReady(card, video, request) {
        const show = () => {
            if (request !== playback || video.paused) return;
            card.classList.add("dim-playing");
        };
        if (video.requestVideoFrameCallback) video.requestVideoFrameCallback(show);
        else if (video.readyState >= 2 && !video.seeking) show();
        else video.addEventListener("playing", show, { once: true });
    }

    function syncVideo() {
        const request = ++playback;
        const active = state === "chain" && !detailOpen && !library.open ? cardVids[b] : null;
        const activeCard = active ? cards[b] : null;
        for (let i = 0; i < cardVids.length; i++) {
            if (cardVids[i] === active) continue;
            resetCardVideo(cards[i], cardVids[i], true);
        }
        if (!active || !activeCard) return;
        const sameSrc = active.getAttribute("src") === active.dataset.src;
        if (!sameSrc) {
            activeCard.classList.remove("dim-playing");
            active.pause();
            active.src = active.dataset.src;
            active.load();
        }
        active.muted = !soundOn;
        if (sameSrc && !active.paused && active.readyState >= 2) {
            activeCard.classList.add("dim-playing");
            return;
        }
        revealWhenReady(activeCard, active, request);
        active.play().catch((err) => {
            if (request !== playback || err.name !== "NotAllowedError" || active.muted) return;
            active.muted = true;
            revealWhenReady(activeCard, active, request);
            active.play().catch(() => {}); // the poster stays visible when autoplay is blocked
        });
    }

    window.addEventListener("dim:sound", (ev) => {
        soundOn = ev.detail.on;
        if (detailVideo) detailVideo.muted = !soundOn;
        syncVideo();
    });

    // Still posters past each end of the row, so the bend carries on off both edges even at the first
    // and last card: the six lines said once around the review's four stops or, while browsing all
    // nine, the clips from the other end, as on a loop. They are only decoration: hidden from
    // assistive tech, never focused or clicked, and never a second player.
    const singles = clips.filter((clip) => clip.kind === "single");
    const edgeClips = () => items === guide ? [singles.slice(0, 3), singles.slice(3)] : [clips.slice(-3), clips.slice(0, 3)];

    function buildChain() {
        sizeTrack();
        teardownVids();
        row.textContent = "";
        cards.length = 0; cardVids.length = 0;
        const still = (e) => {
            const el = document.createElement("div");
            el.className = "dim-ctx";
            el.setAttribute("aria-hidden", "true");
            el.style.background = e.color;
            const img = document.createElement("img");
            img.className = "dim-card-poster";
            img.src = posterFor(e);
            img.alt = "";
            img.draggable = false;
            el.append(img);
            row.append(el);
            return el;
        };
        const [before, after] = edgeClips();
        edges[0] = before.map(still);
        for (let n = 0; n < items.length; n++) {
            const e = items[n];
            const card = document.createElement("button");
            card.type = "button";
            card.className = "dim-card";
            card.style.background = e.color;
            card.setAttribute("aria-label", `Open ${e.name}, ${e.take}`);
            const img = document.createElement("img");
            img.className = "dim-card-poster";
            img.src = posterFor(e);
            img.alt = "";
            img.setAttribute("aria-hidden", "true");
            img.draggable = false;
            attachMediaDiagnostics(img, posterFor(e));
            card.append(img);
            const vid = document.createElement("video");
            vid.poster = posterFor(e);
            vid.muted = true;
            vid.loop = true;
            vid.playsInline = true;
            vid.preload = "metadata";
            vid.dataset.src = srcFor(e);
            vid.setAttribute("aria-hidden", "true");
            attachMediaDiagnostics(vid, srcFor(e), card);
            card.append(vid);
            if (e.kind === "outcome") {
                const summary = document.createElement("span");
                summary.className = "dim-outcome-card";
                summary.innerHTML = '<span class="dim-outcome-before"></span><span class="dim-outcome-arrow" aria-hidden="true">→</span><span class="dim-outcome-after"></span><span class="dim-outcome-note"></span>';
                card.append(summary);
            }
            const fateLabel = document.createElement("span");
            fateLabel.className = "dim-fate-label";
            fateLabel.hidden = true;
            card.append(fateLabel);
            card.addEventListener("click", (ev) => {
                if (n === b) openDetail(n, ev.clientX, ev.clientY);
                else go(n);
            });
            cards[n] = card;
            cardVids[n] = vid;
            row.append(card);
        }
        edges[1] = after.map(still);
        updatePreview();
        applyFates();
    }

    function shatter() {
        if (state !== "intro") return;
        state = "shatter";
        root.classList.add("dim-shatter");
        // Killing the intro tweens also drops the bloom's done, so the lead clip is paused here too.
        killTag("intro");
        pauseLead();
        const order = [...clips.keys()].sort((a, c) => (es[a]?.py ?? 0) - (es[c]?.py ?? 0));
        order.forEach((idx, n2) => {
            const el = ringCards[idx], s = es[idx];
            if (!el || !s) return;
            const o0 = parseFloat(el.style.opacity), b0 = Number.isNaN(o0) ? 1 : o0;
            tw({
                tag: "shatter", delay: 0.006 * n2, dur: 0.32, ease: p2in,
                update: (k) => {
                    el.style.transform = `translate(-50%,-50%) translate(${s.px.toFixed(1)}px,${s.py.toFixed(1)}px) rotate(${s.rot.toFixed(2)}deg) scale(${(s.sc * (1 + 0.35 * k)).toFixed(3)})`;
                    el.style.opacity = (b0 * (1 - k)).toFixed(3);
                },
            });
        });
        const p0 = parseFloat(poly.style.opacity) || 0;
        tw({ tag: "shatter", dur: 0.22, update: (k) => { poly.style.opacity = (p0 * (1 - k)).toFixed(3); } });
        const t0 = parseFloat(titleWrap.style.opacity), tb = Number.isNaN(t0) ? 1 : t0;
        tw({ tag: "shatter", dur: 0.26, ease: p2in, update: (k) => { titleWrap.style.opacity = (tb * (1 - k)).toFixed(3); titleWrap.style.transform = `scale(${(1 + 0.05 * k).toFixed(3)})`; } });
        tw({ tag: "shatter", delay: 0.35, dur: 0.01, update: () => {}, done: () => { if (state === "shatter") toChain(); } });
    }

    function syncActiveIndex(n) {
        if (n === b || !items[n]) return;
        b = n;
        if (items === guide && cur().kind === "take") lastTake = b;
        updateLabels();
        applyTheme();
    }

    function toChain() {
        state = "chain";
        root.classList.remove("dim-shatter");
        root.classList.add("dim-chain-on");
        introLayer.style.display = "none";
        chainLayer.hidden = false;
        let y = trackY();
        // A normal scroll through the brief shatter (even on a 640px phone) should land cleanly on
        // card 0 seated right at cardY(0) so Take 1 is never skipped and the next notch moves at once.
        // Only a deep jump past card 2 (e.g. direct jump toward the bottom) keeps its deep position.
        if (y < cardY(2)) {
            setScrollTop(introPx());
            y = trackY();
        }
        const livePos = posAt(y);
        b = clamp(Math.round(livePos), 0, items.length - 1);
        if (cur().kind === "take") lastTake = b;
        buildChain();
        updateLabels();
        applyTheme();
        const midScroll = !reduced && y > introPx() + 24;
        if (midScroll) {
            pos = targetPos = livePos;
            place();
            row.style.transform = "";
            head.style.opacity = "1";
            head.style.transform = "";
            panel.style.opacity = "1";
            panel.style.transform = "";
            scheduleSettle();
            return;
        }
        // The row arrives as the ring leaves: it slides the last half card into place and grows to size.
        const from = b + 0.5;
        pos = from;
        targetPos = b;
        place();
        row.style.transform = "scale(0.94)";
        tw({ tag: "chainy", dur: 0.55, ease: p3out, update: (k) => { pos = from + (b - from) * k; place(); } });
        tw({
            tag: "rowin", dur: 0.5, ease: p3out,
            update: (k) => { row.style.transform = `scale(${(0.94 + 0.06 * k).toFixed(4)})`; },
            done: () => { row.style.transform = ""; },
        });
        pop(head, 0.08);
        pop(panel, 0.14);
        syncVideo();
    }

    function restoreIntro() {
        cancelSnap();
        clearSettle();
        scrubbing = false;
        ["shatter", "chainy", "rowin"].forEach(killTag);
        killTag(head);
        killTag(panel);
        row.style.transform = "";
        pauseCardVideos(true);
        state = "intro";
        root.classList.remove("dim-chain-on", "dim-shatter");
        chainLayer.hidden = true;
        introLayer.style.display = "";
        titleWrap.style.display = "";
        titleWrap.style.opacity = "1";
        titleWrap.style.transform = "";
        ea.bloom = 1; ea.pile = 1; ea.title = 1; ea.titleStart = true; ea.solo = 1;
        ea.introDone = true; ea.settledAt = 0; ea.last = 0;
        applyTheme();
        paintIntro();
    }

    // Programmatic navigation (buttons, keys, card click, browse).
    function go(n) {
        if (detailOpen || library.open || state !== "chain" || !items[n]) return;
        const from = b;
        const hadFocus = chainLayer.contains(document.activeElement);
        b = n;
        scrollToCard(n);
        if (items === guide && cur().kind === "take") lastTake = b;
        updateLabels();
        applyTheme();
        syncVideo();
        if (hadFocus && (cards[from] === document.activeElement || !document.activeElement.getClientRects().length || document.activeElement === document.body)) {
            elName.focus({ preventScroll: true });
        }
        // The row slides sideways from wherever it is drawn to the new card and comes to rest flat on it.
        killTag("chainy");
        const p0 = pos;
        targetPos = n;
        tw({
            tag: "chainy", dur: 0.45 + 0.1 * Math.min(Math.abs(n - p0), 3), ease: p3out,
            update: (k) => { pos = p0 + (n - p0) * k; place(); },
        });
    }

    // The same player serves both lists. Switching list rebuilds the row.
    function rebuild() {
        cancelSnap();
        clearSettle();
        scrubbing = false;
        ["chainy", "rowin"].forEach(killTag);
        row.style.transform = "";
        for (const el of [head, panel]) {
            killTag(el);
            el.style.opacity = "1";
            el.style.transform = "";
        }
        buildChain();
        updateLabels();
        applyTheme();
        pos = targetPos = b;
        place();
        syncVideo();
    }

    // ---- Detail overlay ----
    let detailEl = null, detailVideo = null, detailClose = null;

    function openDetail(proj, x, y) {
        if (detailOpen) return;
        detailOpen = true;
        detail = { proj, x, y };
        lockPage(true);
        syncVideo();
        const e = items[proj];
        const vw = window.innerWidth, vh = window.innerHeight;
        const R = Math.hypot(Math.max(x, vw - x), Math.max(y, vh - y)) + 48;

        detailEl = document.createElement("div");
        detailEl.className = "dim-detail";
        detailEl.setAttribute("role", "dialog");
        detailEl.setAttribute("aria-modal", "true");
        detailEl.setAttribute("aria-label", e === outcome ? cards[b].getAttribute("aria-label") : `${e.name}, ${e.take}`);
        detailEl.innerHTML = `
            <div class="dim-detail-clip">
                <video class="dim-detail-media" src="${srcFor(e)}" poster="${posterFor(e)}" loop playsinline></video>
                <div class="dim-detail-shade"></div>
                <div class="dim-detail-copy">
                    <div class="dim-detail-top" data-line>${e.take} · ${e.length} · ${statusFor(e)}</div>
                    <h2 class="dim-detail-name" data-line>${e.name}</h2>
                    <p class="dim-detail-desc" data-line>${e === outcome ? e.caption : e.desc}</p>
                    <p class="dim-detail-count" data-line>${progress(e)}</p>
                </div>
                <button type="button" class="dim-detail-close" aria-label="Close">
                    <svg width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M3 3l10 10M13 3L3 13" stroke-linecap="round"/></svg>
                </button>
            </div>`;
        document.body.append(detailEl);
        const clip = detailEl.firstElementChild;
        detailVideo = clip.querySelector("video");
        detailClose = clip.querySelector(".dim-detail-close");
        const lines = [...clip.querySelectorAll("[data-line]")];
        clip.style.clipPath = `circle(0px at ${x}px ${y}px)`;
        tw({ tag: "detail", dur: 0.85, ease: p3inOut, update: (k) => { clip.style.clipPath = `circle(${(R * k).toFixed(1)}px at ${x}px ${y}px)`; } });
        tw({ tag: "detail", dur: 1.5, ease: p3out, update: (k) => { detailVideo.style.transform = `scale(${(1.18 - 0.18 * k).toFixed(4)})`; } });
        lines.forEach((ln) => { ln.style.opacity = "0"; ln.style.transform = "translateY(45%)"; });
        lines.forEach((ln, i) => {
            tw({
                tag: "detail", delay: 0.42 + 0.08 * i, dur: 0.7, ease: p3out,
                update: (k) => { ln.style.opacity = k.toFixed(3); ln.style.transform = `translateY(${((1 - k) * 45).toFixed(1)}%)`; },
            });
        });
        detailClose.addEventListener("click", closeDetail);
        detailEl.addEventListener("keydown", (ev) => {
            if (ev.key === "Escape") { ev.stopPropagation(); closeDetail(); }
            else if (ev.key === "Tab") { ev.preventDefault(); detailClose.focus(); }
        });
        detailVideo.muted = !soundOn;
        attachMediaDiagnostics(detailVideo, srcFor(e));
        const player = detailVideo;
        player.play().catch((err) => {
            if (err?.name !== "NotAllowedError" && err?.name !== "AbortError") {
                console.warn("[dimension] play failed:", player.currentSrc || srcFor(e), err);
            }
        });
        detailClose.focus({ preventScroll: true });
    }

    function closeDetail() {
        if (!detailOpen || !detailEl) return;
        const clip = detailEl.firstElementChild;
        const lines = [...clip.querySelectorAll("[data-line]")];
        const { x, y } = detail;
        const vw = window.innerWidth, vh = window.innerHeight;
        const R = Math.hypot(Math.max(x, vw - x), Math.max(y, vh - y)) + 48;
        killTag("detail");
        lines.forEach((ln) => {
            const o0 = parseFloat(ln.style.opacity) || 1;
            tw({ tag: "detail-out", dur: 0.28, ease: p2in, update: (k) => { ln.style.opacity = (o0 * (1 - k)).toFixed(3); ln.style.transform = `translateY(${(k * 30).toFixed(1)}%)`; } });
        });
        tw({
            tag: "detail-out", delay: 0.08, dur: 0.62, ease: p3inOut,
            update: (k) => { clip.style.clipPath = `circle(${(R * (1 - k)).toFixed(1)}px at ${x}px ${y}px)`; },
            done: () => {
                detailVideo.pause();
                detailVideo.removeAttribute("src");
                detailVideo.load();
                detailEl.remove();
                detailEl = null;
                detailVideo = null;
                detail = null;
                detailOpen = false;
                lockPage(false);
                // A browser that ignores the lock (older iOS) may have scrolled the page behind the view.
                if (Math.abs(trackY() - cardY(b)) > 2) scrollToCard(b);
                cards[b].focus({ preventScroll: true });
                syncVideo();
            },
        });
    }

    function startTitle() {
        if (ea.titleStart) return;
        ea.titleStart = true;
        // In-out, so the words ease up from nothing instead of popping in at full speed.
        tw({ tag: "intro", dur: PILE.titleDur, ease: sineInOut, update: (k) => { ea.title = k; titleWrap.style.opacity = k.toFixed(3); } });
    }

    // ---- Intro rAF loop ----
    function paintIntro() {
        const now = performance.now();
        if (!ea.t0) ea.t0 = now;
        const r = (now - ea.t0) / 1000;
        const s = stageW(), a = window.innerHeight;
        if (s !== geom.vw || a !== geom.vh) { geom = layout(); publishGeom(); }
        const l = s / 2, c = geom.introCy;
        const d = 0.38 * Math.min(s, a);
        const hov = geom.ovScale, g = geom.seedScale;
        // The spin is measured in 60 Hz frames of elapsed time, not in frames drawn, so it turns at
        // the same speed on a 120/144 Hz screen and does not stall through a dropped frame.
        const f = ea.last ? clamp((now - ea.last) / (1000 / 60), 0, 4) : 0;
        ea.last = now;
        if (!reduced && ea.introDone) ea.spinT += 58e-5 * f;
        ea.spin += (ea.spinT - ea.spin) * (1 - Math.pow(1 - 0.09, f));
        if (ea.introDone && !ea.settledAt) ea.settledAt = r;
        const y = reduced ? 0 : ea.introDone ? smooth(clamp((r - ea.settledAt) / 1.3, 0, 1)) : 0;
        const pts = [];
        let blocked = false;
        const u = hov / 0.245; // matches the layout() scale clamp
        const pileFade = 1 - ea.title;
        for (let i = 0; i < clips.length; i++) {
            let px, py, rot, sc, op, bt = 1, bl = 0;
            const w = ringCards[i];
            if (!w) continue;
            const k = i * STEP - ea.spin;
            const j = i === 0 ? 0 : (seed(13 * i) - 0.5) * 8;
            if (ea.introDone) {
                const t = d * (1 + 0.016 * y * Math.sin(0.45 * r + 0.7 * i));
                px = l + t * geom.ringKx * Math.cos(k);
                py = c + t * geom.ringKy * Math.sin(k);
                rot = j; sc = hov; op = 1;
                if (w.style.filter !== "none") w.style.filter = "none";
            } else if (i === 0) {
                const ee = smooth(clamp(ea.bloom, 0, 1));
                const rr = k + 1.7 * Math.pow(1 - ee, 1.5);
                const ii = d * ee;
                px = l + ii * geom.ringKx * Math.cos(rr);
                py = c + ii * geom.ringKy * Math.sin(rr);
                rot = j * ee;
                const o2 = 0.62 + 0.38 * clamp(ea.solo, 0, 1);
                sc = lerp(g, hov, ee) * o2;
                op = clamp(ea.solo, 0, 1);
                bt = ee;
                w.style.zIndex = "60";
            } else {
                const rr2 = (i / clips.length) * 0.32;
                const o2 = smooth(clamp((ea.bloom - rr2) / (1 - rr2), 0, 1));
                const mm = k + 1.7 * Math.pow(1 - o2, 1.5);
                const yy = d * o2;
                px = l + yy * geom.ringKx * Math.cos(mm);
                py = c + yy * geom.ringKy * Math.sin(mm);
                rot = j * o2;
                sc = lerp(g, hov, o2);
                op = clamp(ea.solo, 0, 1) * smooth(clamp((o2 - 0.06) / 0.7, 0, 1));
                bt = o2;
                w.style.zIndex = "20";
            }
            if (!ea.introDone && bt < 1) {
                // Pile: the sharp card holds alone at centre, then ghosts cycle in around it
                // while the bloom lifts each one out to its ring seat.
                const front = i === 0;
                const lead = front ? sineOut(clamp((r - PILE.leadDelay) / PILE.leadDur, 0, 1)) : 1;
                const vis = front ? lead : smooth(clamp((ea.pile - PILE.hold - (i - 1) * PILE.stagger) / PILE.ramp, 0, 1));
                const mv = smooth(clamp((ea.pile - PILE.hold - (i > 1 ? (i - 1) * PILE.stagger : 0)) / PILE.ramp, 0, 1));
                const rad = u * mv * (front ? PILE.frontR : PILE.r1 * (1 - 0.06 * i));
                px = lerp(l + pileCos[i] * rad, px, bt);
                py = lerp(c + pileSin[i] * rad, py, bt);
                rot = lerp(j * vis * 0.6, rot, bt);
                sc = lerp(g * (front ? geom.frontScale * lerp(PILE.leadScale, 1, lead) : PILE.scale * (1 - 0.06 * mv)), sc, bt);
                op = lerp(vis * (front ? 1 : PILE.ghost + (1 - PILE.ghost) * ea.pile) * pileFade, op, bt);
                bl = front ? PILE.leadBlur * (1 - lead) : PILE.blur * (1 - bt) * vis * pileFade;
            }
            if (geom.words) {
                const half = (ringW * sc) / 2, b = geom.words;
                if (op > 0.15 && px + half > b.left && px - half < b.right && py + half > b.top && py - half < b.bottom) blocked = true;
                if (ea.title > 0) {
                    // Distance from the card's box to the words, so a card overlapping the
                    // headline is dimmed even when its centre is outside it.
                    const gap = Math.max(b.left - px - half, px - half - b.right, b.top - py - half, py - half - b.bottom);
                    // Phones cannot clear the words at all, so a card crossing them fades out fully
                    // there, over a short reach so the cards above and below the words stay lit.
                    const floor = geom.mobile ? 0 : 0.12, reach = half * (geom.mobile ? 0.5 : 1.5);
                    // The dimming arrives with the headline, so a card already over the words (the
                    // big playing take early in the bloom) fades as they appear instead of in one frame.
                    op *= lerp(1, floor + (1 - floor) * smooth(clamp(gap / reach, 0, 1)), ea.title);
                }
            }
            es[i] = { px, py, rot, sc };
            w.style.transform = `translate(-50%,-50%) translate(${px.toFixed(1)}px,${py.toFixed(1)}px) rotate(${rot.toFixed(2)}deg) scale(${sc.toFixed(3)})`;
            w.style.opacity = op.toFixed(3);
            if (bl > 0.05) {
                // Quarter-pixel steps: fine enough that the focus pull reads as continuous.
                const q = Math.round(bl * 4) / 4;
                if (blurAt[i] !== q) { blurAt[i] = q; w.style.filter = `blur(${q.toFixed(2)}px)`; }
            } else if (blurAt[i]) {
                blurAt[i] = 0;
                w.style.filter = "none";
            }
            if (op > 0.05) pts.push(`${px.toFixed(1)},${py.toFixed(1)}`);
        }
        if (!ea.titleStart && r >= PILE.bloomAt && (!blocked || r > PILE.titleBy)) startTitle();
        poly.setAttribute("points", pts.length ? pts.concat(pts[0]).join(" ") : "");
        poly.style.opacity = (0.5 * y).toFixed(3);
    }

    function introFrame() {
        if (state === "intro") paintIntro();
        requestAnimationFrame(introFrame);
    }

    // ---- Hover float loop (pointer:fine) ----
    if (finePointer && !reduced) {
        window.addEventListener("pointermove", (e) => { mouse.x = e.clientX; mouse.y = e.clientY; mouse.has = true; });
        document.addEventListener("mouseleave", () => { mouse.has = false; });
        (function hover() {
            const s = performance.now() / 1000;
            let over = false;
            const active = state === "chain" ? cards[b] : null;
            if (active && mouse.has) {
                const r = active.getBoundingClientRect();
                over = mouse.x >= r.left && mouse.x <= r.right && mouse.y >= r.top && mouse.y <= r.bottom;
            }
            grow.v += ((over ? 1 : 0) - grow.v) * 0.18;
            for (let i = 0; i < cardVids.length; i++) {
                const t = cardVids[i];
                if (!t) continue;
                const want = (state === "chain" && i === b && cards[i]?.classList.contains("dim-playing")) ? 1 : 0;
                floatAmt[i] = (floatAmt[i] ?? 0) + (want - (floatAmt[i] ?? 0)) * 0.08;
                const a = floatAmt[i];
                if (a < 0.002) {
                    if (t.style.transform !== "none") t.style.transform = "none";
                    continue;
                }
                const sc = 1 + 0.05 * a + 0.05 * (i === b ? grow.v : 0);
                const dx = 6 * Math.sin(0.5 * s + i) * a;
                const dy = 5 * Math.cos(0.42 * s + i) * a;
                t.style.transform = `scale(${sc.toFixed(3)}) translate(${dx.toFixed(1)}px, ${dy.toFixed(1)}px)`;
            }
            requestAnimationFrame(hover);
        })();
    }

    function startIntro() {
        ea.spin = 0; ea.spinT = 0; ea.bloom = 0; ea.pile = 0; ea.title = 0; ea.titleStart = false; ea.solo = 0;
        ea.introDone = false; ea.t0 = 0; ea.settledAt = 0; ea.last = 0;
        titleWrap.style.opacity = "0";
        titleWrap.style.transform = "";
        if (reduced) {
            ea.bloom = 1; ea.pile = 1; ea.title = 1; ea.titleStart = true; ea.solo = 1; ea.introDone = true;
            titleWrap.style.opacity = "1";
            return;
        }
        playLead();
        tw({ tag: "intro", delay: PILE.leadDelay, dur: PILE.leadDur, ease: sineOut, update: (k) => { ea.solo = k; } });
        tw({ tag: "intro", dur: PILE.dur, update: (k) => { ea.pile = k; } });
        tw({ tag: "intro", delay: PILE.bloomAt, dur: PILE.bloomDur, ease: p2out, update: (k) => { ea.bloom = k; }, done: () => { ea.introDone = true; pauseLead(); } });
    }

    // ---- Input ----
    // The page scrolls natively everywhere; the stage reads scrollY continuously, smoothly follows it,
    // and gently settles onto a whole card once scrolling pauses. Video only plays when settled.
    const pinned = () => Math.abs(root.getBoundingClientRect().top) <= 2;
    const atFirst = () => b === 0;
    const atLast = () => b === items.length - 1;

    function startScrubLoop() {
        if (scrubRaf) return;
        scrubLast = performance.now();
        const step = (now) => {
            scrubRaf = 0;
            if (!scrubbing || state !== "chain") return;
            const dt = clamp((now - scrubLast) / 1000, 0.001, 0.05);
            scrubLast = now;
            const alpha = 1 - Math.exp(-dt * 24);
            pos += (targetPos - pos) * alpha;
            if (Math.abs(targetPos - pos) < 0.0008) {
                pos = targetPos;
                scrubbing = false;
            }
            syncActiveIndex(clamp(Math.round(pos), 0, items.length - 1));
            place();
            if (scrubbing) scrubRaf = requestAnimationFrame(step);
        };
        scrubRaf = requestAnimationFrame(step);
    }

    function snapScrollTo(targetTrackY, onDone) {
        cancelSnap();
        if (!track) { onDone?.(); return; }
        const startY = trackY();
        const dist = targetTrackY - startY;
        if (Math.abs(dist) < 1.5 || reduced) {
            setScrollTop(targetTrackY);
            onDone?.();
            return;
        }
        const dur = clamp(160 + Math.abs(dist) * 0.35, 180, 300);
        const t0 = performance.now();
        let raf = 0;
        let active = true;
        const stop = () => {
            if (!active) return;
            active = false;
            if (raf) cancelAnimationFrame(raf);
            if (snapCancel === stop) snapCancel = null;
        };
        snapCancel = stop;
        const step = (now) => {
            if (!active) return;
            const k = clamp((now - t0) / dur, 0, 1);
            const curY = startY + dist * p3out(k);
            setScrollTop(curY);
            if (state === "chain") {
                pos = curY < introPx()
                    ? (items === guide ? -0.18 * (1 - clamp(curY / introPx(), 0, 1)) : 0)
                    : posAt(curY);
                targetPos = pos;
                syncActiveIndex(clamp(Math.round(pos), 0, items.length - 1));
                place();
            }
            if (k < 1) raf = requestAnimationFrame(step);
            else { stop(); onDone?.(); }
        };
        raf = requestAnimationFrame(step);
    }

    function settleToCard(n) {
        scrubbing = false;
        snapScrollTo(cardY(n), () => {
            if (state !== "chain") return;
            pos = targetPos = n;
            syncActiveIndex(n);
            place();
            syncVideo();
        });
    }

    function onScrollSettled() {
        settleTimer = 0;
        if (state !== "chain" || detailOpen || library.open || leaving) return;
        const y = trackY();
        // Past the last card (or scrolled off screen into "How it works"): never yank the user back.
        if (!pinned() || y >= maxCardY() - 1) {
            const last = items.length - 1;
            if (y >= maxCardY() - 1) {
                scrubbing = false;
                pos = targetPos = last;
                syncActiveIndex(last);
                place();
            }
            if (pinned()) syncVideo();
            else pauseCardVideos(false);
            return;
        }
        // Above card 0: return to the settled hero if pulled past halfway, else settle onto card 0.
        if (y < introPx()) {
            if (items === guide && y <= introPx() * 0.55) {
                snapScrollTo(0, () => { if (state === "chain") restoreIntro(); });
                return;
            }
            settleToCard(0);
            return;
        }
        const raw = posAt(y);
        const floor = Math.floor(raw), frac = raw - floor;
        let target;
        if (frac < 0.015) target = floor;
        else if (frac > 0.985) target = Math.min(floor + 1, items.length - 1);
        else if (scrollDir > 0) target = frac >= 0.28 ? Math.min(floor + 1, items.length - 1) : floor;
        else target = frac <= 0.72 ? floor : Math.min(floor + 1, items.length - 1);
        settleToCard(target);
    }

    function scheduleSettle() {
        clearSettle();
        settleTimer = setTimeout(onScrollSettled, 190);
    }

    // Any fresh user gesture wins over a settle snap immediately.
    const interruptSnap = () => cancelSnap();
    window.addEventListener("wheel", interruptSnap, { passive: true });
    window.addEventListener("touchstart", interruptSnap, { passive: true });

    window.addEventListener("scroll", () => {
        const y = trackY(), dy = y - lastY;
        if (Math.abs(dy) < 0.5) return;
        const down = dy > 0;
        lastY = y;
        scrollDir = down ? 1 : -1;
        if (detailOpen || library.open || leaving) return;
        // Any scroll down skips the opening; scrolling up (Replay's glide back to the top) never does.
        if (state === "intro") {
            if (down && y > 2) shatter();
            return;
        }
        if (state !== "chain") return; // toChain() reads the position once the shatter ends
        cancelSnap();
        killTag("chainy");
        if (!down && y <= 6 && items === guide) {
            restoreIntro();
            return;
        }
        const tPos = y < introPx()
            ? (items === guide ? -0.18 * (1 - clamp(y / introPx(), 0, 1)) : 0)
            : posAt(y);
        const nearest = clamp(Math.round(tPos), 0, items.length - 1);
        // Pause videos while gliding across cards so rapid up/down scroll never stalls on decoding.
        if (!pinned() || nearest !== b || Math.abs(tPos - b) > 0.08 || y < introPx() * 0.9) {
            pauseCardVideos(nearest !== b);
        }
        if (reduced) {
            pos = targetPos = nearest;
            syncActiveIndex(nearest);
            place();
        } else {
            targetPos = tPos;
            scrubbing = true;
            startScrubLoop();
        }
        scheduleSettle();
    }, { passive: true });

    // "How it works": a pointer click glides down to the steps; a keyboard press keeps the native
    // instant jump, after which Tab carries on inside the steps. Reduced motion jumps either way.
    root.querySelector(".dim-howto")?.addEventListener("click", (e) => {
        if (e.detail === 0) return; // keyboard: native instant jump
        const dest = document.getElementById("steps");
        if (!dest) return;
        e.preventDefault();
        // The glide passes every card below this one; they stay still until it has finished.
        if (!reduced) {
            leaving = true;
            const done = () => { leaving = false; };
            if ("onscrollend" in window) window.addEventListener("scrollend", done, { once: true });
            setTimeout(done, 1500);
        }
        dest.scrollIntoView({ behavior: reduced ? "auto" : "smooth" });
        history.pushState(null, "", "#steps");
    });

    let libraryOpener = null;
    browseBtn.addEventListener("click", () => {
        if (items === guide) reviewIndex = b;
        libraryOpener = document.activeElement instanceof HTMLElement ? document.activeElement : browseBtn;
        const current = clips.indexOf(cur());
        for (const btn of library.querySelectorAll("[data-dim-goto]")) {
            if (Number(btn.dataset.dimGoto) === current) btn.setAttribute("aria-current", "true");
            else btn.removeAttribute("aria-current");
        }
        library.showModal();
        lockPage(true);
        syncVideo();
    });
    library.addEventListener("close", () => lockPage(false));

    function returnToReview() {
        if (library.open) library.close();
        if (items === clips) {
            items = guide;
            b = reviewIndex;
            rebuild();
            scrollToCard(b);
        } else syncVideo();
        const target = libraryOpener && libraryOpener.isConnected ? libraryOpener : browseBtn;
        libraryOpener = null;
        target.focus({ preventScroll: true });
    }

    library.addEventListener("cancel", (event) => {
        event.preventDefault();
        returnToReview();
    });
    library.addEventListener("click", (event) => {
        if (event.target === library) returnToReview();
    });
    root.querySelectorAll("[data-dim-return]").forEach((btn) => btn.addEventListener("click", returnToReview));
    library.querySelectorAll("[data-dim-goto]").forEach((btn) => {
        btn.addEventListener("click", () => {
            library.close();
            items = clips;
            b = Number(btn.dataset.dimGoto);
            rebuild();
            scrollToCard(b);
            elName.focus({ preventScroll: true });
        });
    });
    pagerBtns.forEach((btn) => btn.addEventListener("click", () => go(b + Number(btn.dataset.dimStep))));
    compareBtn.addEventListener("click", () => go(cur() === takes[0] ? 1 : 0));
    otherBtn.addEventListener("click", () => {
        go(cur() === pause ? lastTake : guide.indexOf(pause));
        elName.focus({ preventScroll: true });
    });
    previewBtn.addEventListener("click", () => go(guide.indexOf(outcome)));
    answers.querySelectorAll("[data-dim-edit]").forEach((btn) => {
        btn.addEventListener("click", () => go(btn.dataset.dimEdit === "take" ? lastTake : guide.indexOf(pause)));
    });

    chipBtns.forEach((btn) => {
        btn.addEventListener("click", () => {
            const key = cur().kind;
            if (items !== guide || !(key in choices)) return;
            const value = btn.dataset.dimChoice;
            choices[key] = choices[key] === value ? "pending" : value;
            updatePreview();
            updateLabels();
            applyFates();
        });
    });

    const isTyping = (el) => !!el && (el.tagName === "INPUT" || el.tagName === "TEXTAREA" || el.tagName === "SELECT" || el.isContentEditable);
    document.addEventListener("keydown", (ev) => {
        if (ev.ctrlKey || ev.metaKey || ev.altKey) return;
        if (ev.defaultPrevented) return;   // a control used the key already (the theme toolbar's arrows)
        if (isTyping(document.activeElement)) return;
        if (detailOpen || library.open || !pinned()) return;
        if (state === "intro" && ["ArrowDown", "PageDown"].includes(ev.key)) {
            ev.preventDefault();
            shatter();
            return;
        }
        if (state !== "chain") return;
        if (ev.key === "Escape" && items === clips) {
            ev.preventDefault();
            returnToReview();
            return;
        }
        // While the reel fills the screen, the paging keys step one card at a time (and move the page to
        // that card's stretch); at either end they let go, so the page scrolls on natively.
        const dir = ev.key === "ArrowDown" || ev.key === "PageDown" ? 1
            : ev.key === "ArrowUp" || ev.key === "PageUp" ? -1
                : ev.key === "End" ? 2 : ev.key === "Home" ? -2 : 0;
        if (dir) {
            if ((dir > 0 && atLast()) || (dir < 0 && atFirst())) return;
            ev.preventDefault();
            if (Math.abs(dir) === 2) go(dir > 0 ? items.length - 1 : 0);
            else if (!ev.repeat) go(b + dir);
            return;
        }
        if (items !== guide) {
            // Browsing all clips: ← → step along the row, as its pager buttons show.
            const step = ev.key === "ArrowLeft" ? -1 : ev.key === "ArrowRight" ? 1 : 0;
            if (!step || !items[b + step]) return;
            ev.preventDefault();
            if (!ev.repeat) go(b + step);
            return;
        }
        if (cur().kind === "take") {
            const choice = ev.key === "ArrowLeft" ? "t1"
                : ev.key === "ArrowRight" ? "t2"
                    : ev.key === "b" || ev.key === "B" ? "kept" : "";
            if (!choice) return;
            ev.preventDefault();
            const btn = takeKeys.querySelector(`[data-dim-choice="${choice}"]`);
            if (btn && !ev.repeat) btn.click();
        } else if (cur().kind === "pause") {
            const choice = ev.key === "k" || ev.key === "K" ? "kept"
                : ev.key === "r" || ev.key === "R" ? "removed" : "";
            if (!choice) return;
            ev.preventDefault();
            const btn = pauseKeys.querySelector(`[data-dim-choice="${choice}"]`);
            if (btn && !ev.repeat) btn.click();
        }
    });

    window.addEventListener("dim:replay", () => {
        cancelSnap();
        clearSettle();
        scrubbing = false;
        ["intro", "shatter", "chainy", "rowin", "detail", "detail-out"].forEach(killTag);
        killTag(head);
        killTag(panel);
        row.style.transform = "";
        if (detailEl) {
            if (detailVideo) { detailVideo.pause(); detailVideo.removeAttribute("src"); }
            detailEl.remove();
            detailEl = null; detailVideo = null; detail = null; detailOpen = false;
        }
        if (library.open) library.close();
        lockPage(false);
        libraryOpener = null;
        teardownVids();
        items = guide;
        sizeTrack();
        b = lastTake = reviewIndex = 0;
        choices.take = choices.pause = "pending";
        updatePreview();
        leaving = false;
        state = "intro";
        root.classList.remove("dim-chain-on");
        root.classList.remove("dim-shatter");
        chainLayer.hidden = true;
        introLayer.style.display = "";
        titleWrap.style.display = "";
        poly.style.opacity = "0";
        ringCards.forEach((el) => { el.style.opacity = "0"; });
        applyTheme();
        startIntro();
    });

    // ---- Observers ----
    new MutationObserver(applyTheme).observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme"] });
    let rzT = 0;
    window.addEventListener("resize", () => {
        clearTimeout(rzT);
        rzT = setTimeout(() => {
            geom = layout();
            publishGeom();
            if (state === "chain") {
                // The cards take their size from CSS, so the row only needs seating again.
                place();
                // A rotated phone keeps its card: a card's stretch is a share of the screen height,
                // so the page moves to where that card now rests. A browser bar sliding away
                // changes nothing here, since the stretch is measured in svh.
                if (pinned() && !scrubbing && !snapCancel && Math.abs(trackY() - cardY(b)) > 2) scrollToCard(b);
            }
        }, 150);
    });

    // ---- Start ----
    // The word box and the phone ring height depend on the headline font; measure again once it loads.
    document.fonts?.ready.then(() => {
        if (state !== "intro") return;
        geom = layout();
        publishGeom();
    });
    sizeTrack();
    updatePreview();
    applyTheme();
    // Start the intro clock as soon as the script runs, like the reference's GSAP timeline: the
    // two-frame wait that used to sit here charged the whole first paint to every beat (~0.3 s under
    // load). A hidden tab still holds the clock until it is visible, so no beat runs unseen.
    const boot = () => { startIntro(); introFrame(); };
    if (document.hidden) document.addEventListener("visibilitychange", boot, { once: true });
    else boot();
})();
