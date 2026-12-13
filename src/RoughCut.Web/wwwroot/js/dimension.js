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
    // bloom; the headline is in by ~3.1-3.45 s, and a wheel or swipe on the reel skips the hold at any point.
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

    function layout() {
        const s = window.innerWidth, a = window.innerHeight, mob = s <= 700;
        // Beside the card, each side column must hold the three take choices (about 300px). Narrower
        // than that, the text would run over the video, so the reel stacks it under the card instead.
        const wideW = Math.min(460, 0.86 * s), WIDE = 0.6521739130434783;
        const side = (s - wideW) / 2 - 0.045 * s - 24;
        const stack = mob || side < 300;
        let e, t, n, r;
        if (stack) {
            // Stacked: the take panel (name, status, the question, three choices, length, words) sits
            // under the card and one bottom row holds paging and "How it works"; the card gives way.
            // Phones keep a portrait card; wider windows keep the landscape one.
            const TEXT = 270, BAR = 68, TOP = 70, k = mob ? 1.25 : WIDE;
            e = mob ? Math.min(0.78 * s, 360) : wideW;
            t = k * e;
            const room = a - TOP - TEXT - 22 - BAR - 8;
            if (t > room) { t = Math.max(room, 160); e = t / k; }
            const cy = TOP + Math.max(0, room - t) / 2 + t / 2;
            r = cy / a;
            // The next card starts below the screen; the panel's ground hides the gap.
            n = Math.max(t + TEXT + 64, a + 40 - (cy - t / 2));
        } else {
            e = wideW;
            t = WIDE * e;
            n = t + (100 * t) / 300;
            r = 0.44;
        }
        const o = clamp(Math.min(s, a) / 900, 0.34, 1);
        // The ring is an ellipse wide enough that its cards clear the headline instead of crossing it.
        const d = 0.38 * Math.min(s, a), card = 0.245 * o * e;
        // Phones: centre the intro in the open space between the nav and the bottom card, not the raw viewport.
        let introCy = a / 2, top = 0;
        const ringHalf = (ringCards[0] ? ringCards[0].offsetHeight * 0.245 * o : 0) / 2;
        if (mob) {
            const nav = document.querySelector(".v2-pillnav"), dock = document.querySelector("[data-dim-card]");
            top = nav ? nav.getBoundingClientRect().bottom : 0;
            const bottom = dock ? a - dock.offsetHeight - parseFloat(getComputedStyle(dock).bottom || "0") : a;
            introCy = clamp((top + bottom) / 2, top + d + ringHalf + 8, a / 2);
        }
        root.style.setProperty("--dim-intro-lift", `${(a / 2 - introCy).toFixed(1)}px`);
        const h1 = root.querySelector(".dim-title-h");
        const hr = h1 ? h1.getBoundingClientRect() : null;
        const clear = (hr ? hr.width / 2 : 0) + card * 0.6 + 24;
        // Desktop: wide enough to clear the corners of every line too, not only the headline's sides
        // at the ring's middle. Each line, grown by a tilted card, must sit inside the ellipse even when
        // the settled ring breathes 1.6% inward. Phones cannot clear the words and are handled below.
        let cornerKx = 1;
        if (!mob) {
            const hh = ringHalf * 1.07 + 4, inward = 0.984;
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
                    const y = Math.max(Math.abs(q.top - hh - introCy), Math.abs(q.bottom + hh - introCy)) / (inward * d);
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
        let ringKy = 1;
        if (mob && words) {
            const need = Math.max(words.bottom - introCy, introCy - words.top) + ringHalf + 14;
            const room = Math.min(introCy - top, a - introCy) - ringHalf - 8;
            ringKy = clamp(need / d, 1, Math.max(1, room / d));
        }
        // The lone card is big enough to watch; the ring cards keep their own size (ovScale).
        const cardPx = ringCards[0]?.offsetWidth || 340;
        const soloPx = Math.min(PILE.soloPx, PILE.soloVw * s, PILE.soloVh * a);
        const frontScale = soloPx / (cardPx * 0.5 * o);
        // Side columns never reach the card: at most 26vw, and never past the gap beside it.
        const sideW = Math.min(0.26 * s, side);
        return { vw: s, vh: a, mobile: mob, stack, sideW, cardW: e, cardH: t, pitch: n, centerY: r, ovScale: 0.245 * o, seedScale: 0.5 * o, frontScale, ringKx, ringKy, words, introCy, panel: stack ? 270 : 0 };
    }

    // Sound control insets: 12px inside the active card's bottom-right corner.
    function publishSoundInset() {
        root.style.setProperty("--dim-sound-right", `${((geom.vw - geom.cardW) / 2 + 12).toFixed(1)}px`);
        const edge = geom.stack ? 1 - geom.centerY : geom.centerY;
        root.style.setProperty("--dim-sound-edge", `${(geom.vh * edge - geom.cardH / 2 + 12).toFixed(1)}px`);
    }

    // DOM refs.
    const ambient = root.querySelector("[data-dim-ambient]");
    const glow = root.querySelector("[data-dim-glow]");
    const introLayer = root.querySelector("[data-dim-intro]");
    const poly = root.querySelector("[data-dim-poly]");
    const ringCards = [...root.querySelectorAll("[data-dim-ring]")];
    const titleWrap = root.querySelector("[data-dim-title]");
    const chainLayer = root.querySelector("[data-dim-chain]");
    const inner = root.querySelector("[data-dim-inner]");
    const fade = root.querySelector("[data-dim-fade]");
    const sideL = root.querySelector("[data-dim-l]");
    const sideR = root.querySelector("[data-dim-r]");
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
    const elDisc = root.querySelector("[data-dim-disc]");
    const scrollBead = root.querySelector("[data-dim-scroll]");

    // State.
    let state = "intro";
    let b = 0;
    let dark = true;
    let settled = false;   // E: intro finished -> show SCROLL
    let detail = null;     // M: { proj, x, y }
    let detailOpen = false;// A
    let geom = layout();
    // Web fonts change the headline's width; measure the ring's clearance again once they are in.
    document.fonts?.ready.then(() => { if (state === "intro") geom = layout(); });
    publishSoundInset();
    let curY = 0;
    let lockUntil = 0;
    let wheelAcc = 0;
    // One swipe moves one clip. After a move, the rest of that swipe (a touchpad's momentum tail,
    // which outlasts the step lock) is swallowed. A tail only shrinks, so a new swipe shows up as the
    // input turning around, a 200 ms pause, or the smoothed delta climbing well above where the tail
    // had decayed to. A pause alone is not enough: on a recorded Windows touchpad, quick swipes were
    // only 82-185 ms apart, while a single swipe never paused for more than 34 ms.
    const swipe = { spent: false, at: -Infinity, sign: 0, recent: [], peak: 0, low: Infinity, decaying: false };
    const spendSwipe = () => Object.assign(swipe, { spent: true, recent: [], peak: 0, low: Infinity, decaying: false });
    function isNewSwipe(e) {
        const sign = Math.sign(e.deltaY);
        const fresh = e.timeStamp - swipe.at > 200 || (swipe.sign !== 0 && sign !== swipe.sign);
        swipe.at = e.timeStamp;
        swipe.sign = sign;
        const d = Math.abs(e.deltaY);
        if (fresh || !swipe.spent || d < 3) return fresh; // near-zero blips occur inside tails
        swipe.recent.push(d);
        if (swipe.recent.length > 3) swipe.recent.shift();
        if (swipe.recent.length < 3) return false;
        const m = [...swipe.recent].sort((x, y) => x - y)[1]; // the median ignores one-off spikes
        if (!swipe.decaying) {
            // Still the moving swipe's own build-up: wait until it has clearly started to fade.
            swipe.peak = Math.max(swipe.peak, m);
            if (m < 0.6 * swipe.peak) Object.assign(swipe, { decaying: true, low: m });
            return false;
        }
        swipe.low = Math.min(swipe.low, m);
        return m > 1.5 * swipe.low + 3;
    }
    let touchY = 0;
    const choices = { take: "pending", pause: "pending" };
    // Phones: a clip with a short panel lends its spare height to the card (k) and centres the rest (dy).
    let fit = { k: 1, dy: 0 };
    const ea = { spin: 0, spinT: 0, bloom: 0, pile: 0, title: 0, titleStart: false, solo: 0, introDone: false, t0: 0, settledAt: 0, last: 0 };
    const es = [];
    const blurAt = new Float32Array(16);
    const ringW = ringCards[0] ? ringCards[0].offsetWidth : 340;
    const cards = [], cardVids = [], pathsU = [], pathsG = [];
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
    const chainY = () => geom.vh * geom.centerY - b * geom.pitch - geom.cardH / 2 + fit.dy;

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
        root.querySelectorAll(".dim-thread-base").forEach((p) => p.setAttribute("stroke", ep));
        fade.style.background = geom.stack
            ? `linear-gradient(to bottom, ${rgba(ec, 0)}, ${ec} 16px)`
            : `linear-gradient(to top, ${ec} 45%, transparent)`;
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
                video.pause();
                video.src = cut.src;
                video.load();
                syncVideo();
            } else if (video.hasAttribute("src")) {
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
        otherBtn.textContent = compare ? "Review pause ↓" : "↑ Compare takes";
        elDisc.textContent = result ? "Before approval"
            : browsing ? item.take
            : compare ? item.take
            : item === pause ? previews["kept-removed"].saved : "Said once";
        elDesc.textContent = result
            ? "You can change either decision. The full sample asks you to check and approve your cut."
            : browsing
                ? (item.kind === "single"
                    ? "Stays in your cut. Watching here does not change your choices."
                    : "Part of the two review choices. Return to review to change it.")
                : item === pause ? "Time saved if you trim the pause." : `“${item.desc}”`;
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
        refit();
    }

    // A shorter panel leaves more space for the picture on phones.
    function refit() {
        fit = { k: 1, dy: 0 };
        if (geom.stack && state === "chain") {
            const slack = Math.max(0, geom.panel - sideL.offsetHeight);
            const kMax = Math.max(1, (geom.vw - 32) / geom.cardW);
            const k = clamp(1 + slack / geom.cardH, 1, kMax);
            const grow = geom.cardH * (k - 1);
            fit = { k, dy: (slack - grow) / 2 };
            const top = geom.vh * geom.centerY + geom.cardH / 2 + 22 + grow + fit.dy;
            sideL.style.top = `${top.toFixed(1)}px`;
            fade.style.top = `${(top - 16).toFixed(1)}px`;
            root.style.setProperty("--dim-sound-right", `${((geom.vw - geom.cardW * k) / 2 + 12).toFixed(1)}px`);
            root.style.setProperty("--dim-sound-edge", `${(geom.vh * (1 - geom.centerY) - geom.cardH / 2 + 12 - grow - fit.dy).toFixed(1)}px`);
        }
        if (cards.length) updateCardTransforms();
    }

    function updateCardTransforms() {
        for (let n = 0; n < items.length; n++) {
            const card = cards[n];
            if (!card) continue;
            const rot = (seed(13 * n) - 0.5) * 22 * clamp(Math.abs(n - b), 0, 1);
            const k = geom.stack && n === b ? fit.k : 1;
            card.style.transformOrigin = geom.stack ? "50% 0" : "";
            card.style.transform = `rotate(${rot.toFixed(2)}deg) scale(${k.toFixed(4)})`;
            card.tabIndex = n === b ? 0 : -1;
            card.style.transition = reduced ? "none" : "transform 0.8s cubic-bezier(0.22,1,0.36,1)";
        }
    }

    function drawThreads(animated) {
        const each = (p, n) => {
            if (!p) return;
            const len = p.getTotalLength();
            p.style.strokeDasharray = String(len);
            if (animated && !reduced) {
                p.style.transition = "none";
                p.style.strokeDashoffset = String(len);
                if (n === b - 1) {
                    p.getBoundingClientRect();
                    p.style.transition = "stroke-dashoffset 0.7s ease";
                    p.style.strokeDashoffset = "0";
                }
            } else {
                p.style.transition = "none";
                p.style.strokeDashoffset = n === b - 1 ? "0" : String(len);
            }
        };
        pathsU.forEach(each);
        pathsG.forEach(each);
    }

    function pop(el, delay, origin, yBase) {
        if (!el) return;
        killTag(el);
        const base = yBase ? `translateY(${yBase}%) ` : "";
        el.style.transformOrigin = `${origin} center`;
        el.style.opacity = "0";
        el.style.transform = `${base}skewX(-24deg) scaleX(1.24) scaleY(0.7)`;
        tw({
            tag: el, delay, dur: 0.26, ease: p2out,
            update: (k) => {
                el.style.opacity = k.toFixed(3);
                el.style.transform = `${base}skewX(${(-24 + 31 * k).toFixed(2)}deg) scaleX(${(1.24 - 0.29 * k).toFixed(3)}) scaleY(${(0.7 + 0.37 * k).toFixed(3)})`;
            },
            done: () => {
                tw({
                    tag: el, dur: 0.5, ease: p3inOut,
                    update: (k) => {
                        el.style.transform = `${base}skewX(${(7 * (1 - k)).toFixed(2)}deg) scaleX(${(0.95 + 0.05 * k).toFixed(3)}) scaleY(${(1.07 - 0.07 * k).toFixed(3)})`;
                    },
                });
            },
        });
    }

    let soundOn = false;
    try { soundOn = localStorage.getItem("dim-sound") === "on"; } catch { /* private mode */ }

    function teardownVids() {
        playback++;
        for (const v of cardVids) {
            if (!v) continue;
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
    function syncVideo() {
        const request = ++playback;
        const active = state === "chain" && !detailOpen && !library.open ? cardVids[b] : null;
        for (const video of cardVids) {
            if (video === active) continue;
            video.muted = true;
            video.pause();
        }
        if (!active) return;
        if (active.getAttribute("src") !== active.dataset.src) {
            active.pause();
            active.src = active.dataset.src;
            active.load();
        }
        active.muted = !soundOn;
        active.play().catch((err) => {
            if (request !== playback || err.name !== "NotAllowedError" || active.muted) return;
            active.muted = true;
            active.play().catch(() => {}); // the poster stays visible when autoplay is blocked
        });
    }

    window.addEventListener("dim:sound", (ev) => {
        soundOn = ev.detail.on;
        if (detailVideo) detailVideo.muted = !soundOn;
        syncVideo();
    });

    function buildChain() {
        teardownVids();
        inner.textContent = "";
        cards.length = 0; cardVids.length = 0; pathsU.length = 0; pathsG.length = 0;
        const ep = dark ? "rgba(243,241,236,0.22)" : "rgba(20,20,20,0.32)";
        for (let n = 0; n < items.length; n++) {
            const e = items[n];
            const slot = document.createElement("div");
            slot.className = "dim-slot";
            slot.style.top = `${n * geom.pitch}px`;
            if (n < items.length - 1) {
                const r = geom.pitch - geom.cardH + 40;
                const s = (seed(5 * n) - 0.5) * 22;
                const dd = `M 60 0 C ${60 - s} ${0.4 * r}, ${60 + s} ${0.6 * r}, 60 ${r}`;
                const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
                svg.setAttribute("width", "120");
                svg.setAttribute("height", String(r));
                svg.setAttribute("viewBox", `0 0 120 ${r}`);
                svg.setAttribute("class", "dim-thread");
                svg.setAttribute("aria-hidden", "true");
                svg.style.top = `${geom.cardH - 20}px`;
                const mk = (tag, attrs) => {
                    const p = document.createElementNS("http://www.w3.org/2000/svg", tag);
                    for (const k in attrs) p.setAttribute(k, attrs[k]);
                    return p;
                };
                const defs = mk("defs", {});
                const grad = mk("linearGradient", { id: `thr-${n}`, x1: "0", y1: "0", x2: "0", y2: "1" });
                grad.append(mk("stop", { offset: "0%", "stop-color": e.color, "stop-opacity": "1" }));
                grad.append(mk("stop", { offset: "50%", "stop-color": e.color, "stop-opacity": "0.95" }));
                grad.append(mk("stop", { offset: "100%", "stop-color": items[n + 1].color, "stop-opacity": "1" }));
                const filt = mk("filter", { id: `glow-${n}`, x: "-60%", y: "-10%", width: "220%", height: "120%" });
                filt.append(mk("feGaussianBlur", { stdDeviation: "2.4" }));
                defs.append(grad, filt);
                svg.append(defs);
                svg.append(mk("path", { d: dd, fill: "none", stroke: ep, "stroke-width": "1.6", "stroke-linecap": "round", class: "dim-thread-base" }));
                const pg = mk("path", { d: dd, fill: "none", stroke: `url(#thr-${n})`, "stroke-width": "5", "stroke-linecap": "round", filter: `url(#glow-${n})`, opacity: "0.6" });
                pg.style.mixBlendMode = dark ? "screen" : "normal";
                svg.append(pg);
                const pu = mk("path", { d: dd, fill: "none", stroke: `url(#thr-${n})`, "stroke-width": "2.6", "stroke-linecap": "round" });
                svg.append(pu);
                pathsG[n] = pg;
                pathsU[n] = pu;
                slot.append(svg);
            }
            const card = document.createElement("button");
            card.type = "button";
            card.className = "dim-card";
            card.style.width = `${geom.cardW}px`;
            card.style.height = `${geom.cardH}px`;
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
            slot.append(card);
            inner.append(slot);
        }
        // Side label + fade placement.
        if (geom.stack) {
            // Under the card: phones use the screen's margins; wider windows line up with the card.
            const el = geom.vh * geom.centerY + geom.cardH / 2 + 22;
            const inset = geom.mobile ? "6vw" : `${((geom.vw - geom.cardW) / 2).toFixed(1)}px`;
            sideL.style.left = inset;
            sideL.style.top = `${el}px`;
            sideL.style.right = inset;
            sideL.style.maxWidth = "";
            sideR.style.left = "6vw";
            sideR.style.right = "";
            sideR.style.top = "";
            sideR.style.bottom = "6vh";
            sideR.style.maxWidth = "";
            fade.style.top = `${el - 16}px`;
            fade.style.height = "auto";
            fade.style.display = "";
        } else {
            sideL.style.left = "4.5vw";
            sideL.style.top = `${100 * geom.centerY}%`;
            sideL.style.right = "";
            sideL.style.maxWidth = `${geom.sideW.toFixed(1)}px`;
            sideR.style.left = "";
            sideR.style.right = "4.5vw";
            sideR.style.top = `${100 * geom.centerY}%`;
            sideR.style.bottom = "";
            sideR.style.maxWidth = `${geom.sideW.toFixed(1)}px`;
            fade.style.display = "none";
        }
        root.classList.toggle("dim-stack", geom.stack);
        updatePreview();
        updateCardTransforms();
        applyFates();
    }

    function shatter() {
        if (state !== "intro") return;
        state = "shatter";
        root.classList.add("dim-shatter");
        // Killing the intro tweens also drops the bloom's done, so the lead clip is paused here too.
        killTag("intro");
        pauseLead();
        scrollBead.hidden = true;
        const order = [...clips.keys()].sort((a, c) => (es[a]?.py ?? 0) - (es[c]?.py ?? 0));
        order.forEach((idx, n2) => {
            const el = ringCards[idx], s = es[idx];
            if (!el || !s) return;
            const o0 = parseFloat(el.style.opacity), b0 = Number.isNaN(o0) ? 1 : o0;
            tw({
                tag: "shatter", delay: 0.006 * n2, dur: 0.42, ease: p2in,
                update: (k) => {
                    el.style.transform = `translate(-50%,-50%) translate(${s.px.toFixed(1)}px,${s.py.toFixed(1)}px) rotate(${s.rot.toFixed(2)}deg) scale(${(s.sc * (1 + 0.35 * k)).toFixed(3)})`;
                    el.style.opacity = (b0 * (1 - k)).toFixed(3);
                },
            });
        });
        const p0 = parseFloat(poly.style.opacity) || 0;
        tw({ tag: "shatter", dur: 0.25, update: (k) => { poly.style.opacity = (p0 * (1 - k)).toFixed(3); } });
        const t0 = parseFloat(titleWrap.style.opacity), tb = Number.isNaN(t0) ? 1 : t0;
        tw({ tag: "shatter", dur: 0.32, ease: p2in, update: (k) => { titleWrap.style.opacity = (tb * (1 - k)).toFixed(3); titleWrap.style.transform = `scale(${(1 + 0.05 * k).toFixed(3)})`; } });
        tw({ tag: "shatter", delay: 0.55, dur: 0.01, update: () => {}, done: () => { if (state === "shatter") toChain(); } });
    }

    function toChain() {
        state = "chain";
        root.classList.remove("dim-shatter");
        root.classList.add("dim-chain-on");
        introLayer.style.display = "none";
        chainLayer.hidden = false;
        buildChain();
        updateLabels();
        applyTheme();
        const t = chainY();
        curY = t;
        inner.style.transformOrigin = `50% ${(b * geom.pitch + geom.cardH / 2).toFixed(0)}px`;
        inner.style.transform = `translateY(${t.toFixed(1)}px) scale(0.94)`;
        tw({
            tag: "chainy", dur: 0.6, ease: p3out,
            update: (k) => { inner.style.transform = `translateY(${curY.toFixed(1)}px) scale(${(0.94 + 0.06 * k).toFixed(4)})`; },
            done: () => { inner.style.transform = `translateY(${curY.toFixed(1)}px)`; },
        });
        pop(sideL, 0.12, "left", geom.stack ? 0 : -50);
        pop(sideR, 0.18, "right", geom.stack ? 0 : -50);
        drawThreads(true);
        syncVideo();
    }

    function go(n) {
        if (detailOpen || library.open || state !== "chain" || !items[n]) return;
        const from = b;
        const hadFocus = sideL.contains(document.activeElement) || cards[b] === document.activeElement;
        b = n;
        if (items === guide && cur().kind === "take") lastTake = b;
        updateLabels();
        applyTheme();
        syncVideo();
        if (hadFocus && (cards[from] === document.activeElement || !document.activeElement.getClientRects().length || document.activeElement === document.body)) {
            elName.focus({ preventScroll: true });
        }
        const t = chainY(), y0 = curY;
        killTag("chainy");
        const jump = Math.abs(from - n) > 1;
        drawThreads(!jump);
        tw({
            tag: "chainy", dur: jump ? 0 : 0.65, ease: p3out,
            update: (k) => { curY = y0 + (t - y0) * k; inner.style.transform = `translateY(${curY.toFixed(1)}px)`; },
        });
    }

    // The same player serves both lists. Switching list or rotating the phone rebuilds its slots.
    function rebuild() {
        killTag("chainy");
        for (const side of [sideL, sideR]) {
            killTag(side);
            side.style.opacity = "1";
            side.style.transform = geom.stack ? "" : "translateY(-50%)";
        }
        buildChain();
        updateLabels();
        applyTheme();
        curY = chainY();
        inner.style.transform = `translateY(${curY.toFixed(1)}px)`;
        drawThreads(false);
        syncVideo();
    }

    function step(d) {
        if (detailOpen) return false;
        const t = performance.now();
        if (t < lockUntil) return false;
        lockUntil = t + 820;
        go(b + d);
        return true;
    }

    // ---- Detail overlay ----
    let detailEl = null, detailVideo = null, detailClose = null;

    function openDetail(proj, x, y) {
        if (detailOpen) return;
        detailOpen = true;
        detail = { proj, x, y };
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
    function introFrame() {
        if (state === "intro") {
            const now = performance.now();
            if (!ea.t0) ea.t0 = now;
            const r = (now - ea.t0) / 1000;
            const s = window.innerWidth, a = window.innerHeight;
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
                const want = (state === "chain" && i === b) ? 1 : 0;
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
        settled = false;
        // The scroll cue is there from the first frame: the reel never asks the visitor to wait.
        scrollBead.hidden = false;
        titleWrap.style.opacity = "0";
        titleWrap.style.transform = "";
        if (reduced) {
            ea.bloom = 1; ea.pile = 1; ea.title = 1; ea.titleStart = true; ea.solo = 1; ea.introDone = true;
            titleWrap.style.opacity = "1";
            settled = true;
            return;
        }
        playLead();
        tw({ tag: "intro", delay: PILE.leadDelay, dur: PILE.leadDur, ease: sineOut, update: (k) => { ea.solo = k; } });
        tw({ tag: "intro", dur: PILE.dur, update: (k) => { ea.pile = k; } });
        tw({ tag: "intro", delay: PILE.bloomAt, dur: PILE.bloomDur, ease: p2out, update: (k) => { ea.bloom = k; }, done: () => { ea.introDone = true; settled = true; pauseLead(); } });
    }

    // ---- Input ----
    // The reel acts like a pinned scroll section: it captures the wheel only
    // while it fills the viewport, and releases it at either end so the page
    // can scroll on to the steps (or back up to the reel).
    const pinned = () => Math.abs(root.getBoundingClientRect().top) <= 2;
    const atFirst = () => b === 0;
    const atLast = () => b === items.length - 1;

    root.addEventListener("wheel", (e) => {
        if (detailOpen || library.open || !pinned()) {
            wheelAcc = 0;
            return;
        }
        if (state === "intro" || state === "shatter") {
            e.preventDefault();
            if (isNewSwipe(e)) swipe.spent = false;
            // Breaking the opening apart is this swipe's move, so its tail must not move the reel once it appears.
            if (state === "intro" && e.deltaY > 2 && !swipe.spent) {
                shatter();
                spendSwipe();
            }
            return;
        }
        if (state !== "chain" || !e.deltaY) return;
        if (isNewSwipe(e)) swipe.spent = false;
        // The rest of a swipe that already moved a clip is swallowed, even at either end,
        // so its tail neither moves another clip nor scrolls the page.
        if (swipe.spent) {
            e.preventDefault();
            return;
        }
        const dir = e.deltaY > 0 ? 1 : -1;
        // At either end the wheel belongs to the page again: no wrap, no capture.
        if ((dir > 0 && atLast()) || (dir < 0 && atFirst())) {
            wheelAcc = 0;
            return;
        }
        e.preventDefault();
        wheelAcc += e.deltaY;
        if (Math.abs(wheelAcc) >= 40) {
            if (step(wheelAcc > 0 ? 1 : -1)) spendSwipe();
            wheelAcc = 0;
        }
    }, { passive: false });
    let swipeReel = false;
    root.addEventListener("touchstart", (e) => {
        swipeReel = e.touches.length === 1 && !detailOpen && !library.open && pinned();
        if (swipeReel) touchY = e.touches[0].clientY;
    }, { passive: true });
    const canSwipe = (dy) => state === "intro" ? dy > 0
        : state === "chain" && (dy > 0 ? !atLast() : !atFirst());
    root.addEventListener("touchmove", (e) => {
        if (!swipeReel || e.touches.length !== 1 || !e.cancelable) return;
        if (canSwipe(touchY - e.touches[0].clientY)) e.preventDefault();
    }, { passive: false });
    root.addEventListener("touchend", (e) => {
        if (!swipeReel || !e.changedTouches.length) return;
        const dy = touchY - e.changedTouches[0].clientY;
        if (Math.abs(dy) < 26 || !canSwipe(dy)) return;
        if (state === "intro") shatter();
        else step(dy > 0 ? 1 : -1);
    }, { passive: true });

    // "How it works": a pointer click glides down to the steps; a keyboard press keeps the native
    // instant jump, after which Tab carries on inside the steps. Reduced motion jumps either way.
    root.querySelector(".dim-howto")?.addEventListener("click", (e) => {
        if (e.detail === 0) return; // keyboard: native instant jump
        const dest = document.getElementById("steps");
        if (!dest) return;
        e.preventDefault();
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
        syncVideo();
    });

    function returnToReview() {
        if (library.open) library.close();
        if (items === clips) {
            items = guide;
            b = reviewIndex;
            rebuild();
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
        // While the reel fills the screen, the paging keys step through it like the wheel does, and
        // like the wheel they let go at either end so the page scrolls on.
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
        if (items !== guide) return;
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
        ["intro", "shatter", "chainy", "detail", "detail-out"].forEach(killTag);
        if (sideL) killTag(sideL);
        if (sideR) killTag(sideR);
        if (detailEl) {
            if (detailVideo) { detailVideo.pause(); detailVideo.removeAttribute("src"); }
            detailEl.remove();
            detailEl = null; detailVideo = null; detail = null; detailOpen = false;
        }
        if (library.open) library.close();
        libraryOpener = null;
        teardownVids();
        items = guide;
        b = lastTake = reviewIndex = 0;
        choices.take = choices.pause = "pending";
        updatePreview();
        lockUntil = wheelAcc = 0;
        swipe.spent = false;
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
            publishSoundInset();
            if (state === "chain") {
                const focused = document.activeElement === cards[b];
                rebuild();
                if (focused) cards[b].focus({ preventScroll: true });
            }
        }, 150);
    });

    // ---- Start ----
    // The word box and the phone ring height depend on the headline font; measure again once it loads.
    document.fonts?.ready.then(() => {
        if (state !== "intro") return;
        geom = layout();
        publishSoundInset();
    });
    root.classList.toggle("dim-stack", geom.stack);
    updatePreview();
    applyTheme();
    // Start the intro clock as soon as the script runs, like the reference's GSAP timeline: the
    // two-frame wait that used to sit here charged the whole first paint to every beat (~0.3 s under
    // load). A hidden tab still holds the clock until it is visible, so no beat runs unseen.
    const boot = () => { startIntro(); introFrame(); };
    if (document.hidden) document.addEventListener("visibilitychange", boot, { once: true });
    else boot();
})();
