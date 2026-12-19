// Hero reel. Both tracks (the cards, and the phone's screen) share one offset, so the screen always shows the card
// under it. Left alone, it steps: a card glides into the phone (ease in-out), holds there, then the next one comes. Page
// scroll moves it (scrolling down moves the cards left), and it can be dragged or swiped sideways with momentum; when the
// input stops it settles onto the nearest card. Vertical wheel and touch scrolling are never taken from the page.
// Cards shrink, dip and fade with distance from the phone; the chips say what Cutlist found in the card it shows.
// Clips play only while their card is on screen (and the phone's only while it is in the screen); the rest drop their
// source and show the still, so a few small videos decode at once however many cards the loop holds.
// Reduced motion: no stepping, no scroll link and no playing clips; dragging still works and settles.
(() => {
  const reel = document.querySelector("[data-hx]");
  if (!reel) return;
  const tracks = [...reel.querySelectorAll(".hx-track")];
  const cards = [...reel.querySelectorAll("[data-hx-card]")];
  const copies = Number(reel.dataset.copies) || 3;
  const count = cards.length / copies;
  const chips = [...reel.querySelectorAll(".hx-chip")];
  const a = reel.querySelector("[data-hx-a]"), aLabel = reel.querySelector("[data-hx-a-label]"), b = reel.querySelector("[data-hx-b]");
  const calm = matchMedia("(prefers-reduced-motion: reduce)");
  const cardClips = cards.map(c => c.querySelector("video"));
  const panelClips = [...reel.querySelectorAll(".hx-panel video")];
  const playing = new Set();
  const play = (video, want, from) => {
    if (want === playing.has(video)) return;
    if (want) {
      playing.add(video);
      video.src = video.dataset.src;
      // The phone picks up where the card under it is, so the wipe does not jump in time.
      if (from && from.currentTime) video.addEventListener("loadedmetadata", () => { video.currentTime = from.currentTime % video.duration; }, { once: true });
      video.play().catch(() => {});
    } else {
      playing.delete(video);
      video.pause();
      video.removeAttribute("src");
      video.load();
    }
  };
  const stopAll = () => { for (const v of [...playing]) play(v, false); };
  const clipsOn = () => !calm.matches && !(navigator.connection && navigator.connection.saveData);

  const HOLD = 2200, STEP = 950, IDLE = 160, SCROLL = 0.75, FLING = 220;
  const inOut = t => t < .5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
  const out = t => 1 - Math.pow(1 - t, 3);

  let width = 0, pitch = 0, cardW = 0, reelW = 0, base = 0;
  let x = 0, v = 0, tween = null, drag = null, hover = false, visible = false;
  let holdUntil = 0, lastInput = -Infinity, frame = 0, shown = -1, lastScroll = scrollY;

  const mod = (n, m) => ((n % m) + m) % m;
  const measure = () => {
    width = tracks[0].scrollWidth / copies;
    pitch = width / count;
    cardW = cards[0].offsetWidth;
    reelW = reel.clientWidth;
    base = cardW / 2 - reelW / 2;          // offset that puts card 0 in the middle of the reel
  };
  const nearest = at => base + Math.round((at - base) / pitch) * pitch;
  const go = (to, ms, ease, now) => { tween = { from: x, to, start: now, ms, ease }; };

  const chipsFor = card => {
    a.textContent = card.dataset.a;
    aLabel.textContent = card.dataset.aLabel;
    b.textContent = card.dataset.b;
  };
  const paint = () => {
    if (!width) return;
    const offset = mod(x, width);
    for (const t of tracks) t.style.transform = `translate3d(${-offset}px, 0, 0)`;
    const clips = visible && clipsOn();
    for (let k = 0; k < cards.length; k++) {
      const from = k * pitch + cardW / 2 - offset - reelW / 2;   // card centre, from the middle of the reel
      if (clips) {
        play(cardClips[k], Math.abs(from) < reelW / 2 + cardW);
        play(panelClips[k], Math.abs(from) < pitch, cardClips[k]);
      }
      const d = Math.min(Math.abs(from / pitch), 4);
      cards[k].style.transform = `translateY(${(d * d * 4).toFixed(1)}px) scale(${(1 - d * .045).toFixed(3)})`;
      cards[k].style.opacity = (1 - Math.max(0, d - 1.2) * .14).toFixed(3);
    }
    const index = mod(Math.round((x - base) / pitch), count);
    if (index !== shown) {
      const first = shown < 0;
      shown = index;
      chipsFor(cards[index]);
      if (!first && !calm.matches) for (const chip of chips) {
        chip.classList.remove("is-new");
        void chip.offsetWidth;
        chip.classList.add("is-new");
      }
    }
  };

  const tick = now => {
    if (tween) {
      const t = Math.min(1, (now - tween.start) / tween.ms);
      x = tween.from + (tween.to - tween.from) * tween.ease(t);
      if (t === 1) { tween = null; holdUntil = now + HOLD; }
    } else if (!drag && now - lastInput > IDLE) {
      const snap = nearest(x);
      if (Math.abs(snap - x) > .5) go(snap, 480, out, now);
      else if (now >= holdUntil && !hover && !calm.matches) go(snap + pitch, STEP, inOut, now);
    }
    paint();
    frame = visible ? requestAnimationFrame(tick) : 0;
  };
  const wake = () => { if (!frame && visible) frame = requestAnimationFrame(tick); };
  const nudge = dx => { tween = null; x += dx; lastInput = performance.now(); wake(); };

  addEventListener("scroll", () => {
    const y = scrollY;
    if (!calm.matches && !drag) nudge((y - lastScroll) * SCROLL);
    lastScroll = y;
  }, { passive: true });

  // Sideways trackpad swipes and shift+wheel. Mostly-vertical wheel input is left alone.
  reel.addEventListener("wheel", e => {
    const dx = e.deltaX || (e.shiftKey ? e.deltaY : 0);
    if (!e.shiftKey && Math.abs(dx) <= Math.abs(e.deltaY)) return;
    e.preventDefault();
    nudge(dx);
  }, { passive: false });

  reel.addEventListener("pointerdown", e => {
    if (e.button !== 0) return;
    tween = null; v = 0;
    drag = { id: e.pointerId, px: e.clientX, x, lastX: e.clientX, lastT: e.timeStamp, moved: 0 };
    reel.setPointerCapture(e.pointerId);
    reel.classList.add("is-dragging");
  });
  reel.addEventListener("pointermove", e => {
    if (!drag || e.pointerId !== drag.id) return;
    x = drag.x - (e.clientX - drag.px);
    drag.moved = Math.max(drag.moved, Math.abs(e.clientX - drag.px));
    const dt = e.timeStamp - drag.lastT;
    if (dt > 0) v = -(e.clientX - drag.lastX) / dt * .6 + v * .4;
    drag.lastX = e.clientX; drag.lastT = e.timeStamp;
    wake();
  });
  const release = e => {
    if (!drag || e.pointerId !== drag.id) return;
    reel.classList.remove("is-dragging");
    if (e.timeStamp - drag.lastT > 80) v = 0;   // held still before letting go: no fling
    const click = e.type === "pointerup" && drag.moved < 6;
    drag = null;
    // A click rather than a drag opens the recording under the pointer (a card, or the one in the phone) in the editor.
    if (click) {
      const target = document.elementsFromPoint(e.clientX, e.clientY).find(el => el.dataset && el.dataset.href);
      if (target) { location.href = target.dataset.href; return; }
    }
    reel.classList.remove("is-dragging");
    // Throw: land on the card the momentum would carry it to, slowing down into place.
    const to = nearest(x + v * FLING);
    const now = performance.now();
    go(to, Math.min(900, Math.max(360, 300 + Math.abs(to - x) * .6)), out, now);
    lastInput = now;
    wake();
  };
  reel.addEventListener("pointerup", release);
  reel.addEventListener("pointercancel", release);
  reel.addEventListener("pointerenter", e => { if (e.pointerType === "mouse") hover = true; });
  reel.addEventListener("pointerleave", () => { hover = false; });
  calm.addEventListener?.("change", () => { if (calm.matches) stopAll(); });
  addEventListener("resize", () => { measure(); lastInput = performance.now(); wake(); });

  measure();
  x = base;
  holdUntil = performance.now() + HOLD;
  reel.classList.add("is-live");
  paint();
  if ("IntersectionObserver" in window) {
    new IntersectionObserver(([e]) => {
      visible = e.isIntersecting;
      if (!visible) stopAll();
      if (visible) { holdUntil = Math.max(holdUntil, performance.now() + 600); wake(); }
    }).observe(reel);
  } else { visible = true; wake(); }
})();

// How it works (landing.css): the pinned runway. The scroll position through it is --p, 0 at the first step and 1 at
// the last; the browser animates it itself where it has scroll-driven animations, and this sets it on each frame
// otherwise. Either way this picks the step nearest the middle: its recording (loaded on first use) plays muted while
// the section is on screen; the one it replaces pauses and rewinds. Reduced motion, or a screen too short to pin: no
// runway; the steps stack and every recording gets controls. Save-Data: the runway stays, nothing plays by itself, and
// the middle recording gets controls.
(() => {
  const hw = document.querySelector("[data-hw]");
  if (!hw) return;
  const steps = [...hw.querySelectorAll("[data-hw-step]")];
  const calm = matchMedia("(prefers-reduced-motion: reduce)").matches;
  const still = calm || navigator.connection?.saveData === true;
  const video = i => steps[i].querySelector("video");
  const load = v => { if (!v.getAttribute("src")) v.src = v.dataset.src; };
  if (calm || !steps.length) {
    for (const s of steps) { const v = s.querySelector("video"); load(v); v.controls = true; }
    return;
  }

  // Too short to pin (a phone held sideways): the steps stack, every recording gets controls, nothing plays by itself.
  const fits = matchMedia("(min-height: 520px)");
  const native = window.CSS?.supports?.("animation-timeline: view()") === true;
  const last = steps.length - 1;
  let active = -1, visible = false, ticking = false;

  const progress = () => {
    const r = hw.getBoundingClientRect(), run = r.height - innerHeight;
    return run > 0 ? Math.min(1, Math.max(0, -r.top / run)) : 0;
  };
  const play = () => {
    const v = video(active);
    if (still) { load(v); v.controls = true; return; }
    if (!visible) { v.pause(); return; }
    load(v);
    v.play().catch(() => {});
  };
  const show = i => {
    if (i !== active) {
      if (active >= 0) {
        const old = video(active);
        old.pause();
        old.controls = false;
        setTimeout(() => { if (old.readyState) old.currentTime = 0; }, 300);
      }
      active = i;
      steps.forEach((s, k) => { s.dataset.active = String(k === i); });
    }
    play();
  };
  const update = () => {
    ticking = false;
    if (!fits.matches) return;
    const p = progress();
    if (!native) hw.style.setProperty("--p", p.toFixed(4));
    show(Math.round(p * last));
  };

  addEventListener("scroll", () => { if (!ticking) { ticking = true; requestAnimationFrame(update); } }, { passive: true });
  addEventListener("resize", update);
  new IntersectionObserver(([e]) => { visible = e.isIntersecting; if (fits.matches && active >= 0) play(); }).observe(hw);
  const mode = () => {
    hw.classList.toggle("is-live", fits.matches);
    steps.forEach((s, k) => {
      const v = video(k);
      if (fits.matches) { v.controls = still && k === active; return; }
      v.pause(); load(v); v.controls = true;
    });
    update();
  };
  fits.addEventListener?.("change", mode);
  mode();
})();

// Features: the screen stays in view while the texts scroll past it. The text nearest the middle of the space beside
// (or, on narrow screens, below) the screen is lit, and the screen cross-fades to its recording, which loads on first
// use and plays muted only while the section is on screen; the one it replaces pauses and rewinds. The dots scroll to
// their text. Reduced motion or Save-Data: nothing plays by itself; the shown recording gets controls instead.
(() => {
  const root = document.querySelector("[data-ft-root]");
  if (!root) return;
  const steps = [...root.querySelectorAll("[data-ft]")];
  const slide = step => root.querySelector(`[data-ft-slide="${step.dataset.ft}"]`);
  const dot = step => root.querySelector(`[data-ft-dot="${step.dataset.ft}"]`);
  const video = step => slide(step).querySelector("video");
  const stage = root.querySelector(".ft-stage");
  const narrow = matchMedia("(max-width: 860px)");
  const calm = matchMedia("(prefers-reduced-motion: reduce)");
  const still = calm.matches || navigator.connection?.saveData === true;
  let active = steps[0], visible = false;

  const run = () => {
    const v = video(active);
    if (!v.getAttribute("src")) { if (!still && !visible) return; v.src = v.dataset.src; }
    if (still) { v.controls = true; return; }
    visible ? v.play().catch(() => {}) : v.pause();
  };
  const choose = step => {
    if (step === active) return;
    const old = video(active);
    old.pause();
    setTimeout(() => { if (old.readyState) old.currentTime = 0; }, 400);
    active = step;
    for (const s of steps) {
      const on = s === step, sl = slide(s);
      s.dataset.active = sl.dataset.active = String(on);
      sl.inert = !on;
      on ? sl.removeAttribute("aria-hidden") : sl.setAttribute("aria-hidden", "true");
      dot(s).setAttribute("aria-current", String(on));
    }
    run();
  };
  // Where the lit text sits: mid-screen beside the screen, or mid-way between it and the bottom below it.
  const middle = () => narrow.matches ? (stage.getBoundingClientRect().bottom + innerHeight) / 2 : innerHeight / 2;
  const follow = () => {
    ticking = false;
    const mid = middle();
    let best = active, gap = Infinity;
    for (const s of steps) {
      const r = s.getBoundingClientRect(), d = Math.abs(r.top + r.height / 2 - mid);
      if (d < gap) { gap = d; best = s; }
    }
    choose(best);
    fade();
  };
  // Wide screens: the last text and the screen stay pinned and sharp through the runway after it (.ft-list::after),
  // then fade out only as the next section's heading comes up: from the bottom edge of the screen to 60% of the way
  // up. So they hand over to it instead of leaving an empty screen between the two.
  const next = root.closest("section")?.nextElementSibling;
  const cue = next?.querySelector(".lp-head") ?? next;
  const fade = () => {
    let p = 0;
    if (!narrow.matches && cue) {
      p = Math.min(1, Math.max(0, (innerHeight - cue.getBoundingClientRect().top) / (innerHeight * 0.4)));
    }
    root.style.setProperty("--ft-out", p.toFixed(3));
    root.classList.toggle("is-out", p > 0);
  };
  // Once per frame while scrolling, and once more when it stops, so the screen always matches where it stopped.
  let ticking = false, settle = 0;
  addEventListener("scroll", () => {
    if (!ticking) { ticking = true; requestAnimationFrame(follow); }
    clearTimeout(settle);
    settle = setTimeout(follow, 140);
  }, { passive: true });
  addEventListener("resize", follow, { passive: true });
  for (const s of steps) dot(s).addEventListener("click", () => {
    const r = s.getBoundingClientRect();
    scrollTo({ top: scrollY + r.top + r.height / 2 - middle(), behavior: calm.matches ? "auto" : "smooth" });
  });
  if ("IntersectionObserver" in window) {
    new IntersectionObserver(([e]) => { visible = e.isIntersecting; run(); }).observe(root);
  } else { visible = true; run(); }
  root.classList.add("is-live");
  follow();
})();

// Footer (landing.css): the columns and the wordmark rise in the first time it comes into view, and the wordmark's shine
// and the glow under it run only while it is on screen. Reduced motion, or no observer: shown as is, nothing moves.
(() => {
  const foot = document.querySelector(".lp-footer");
  if (!foot || !("IntersectionObserver" in window) || matchMedia("(prefers-reduced-motion: reduce)").matches) return;
  foot.classList.add("lf-anim");
  new IntersectionObserver(([e]) => {
    if (e.isIntersecting) foot.classList.add("is-in");
    foot.classList.toggle("is-on", e.isIntersecting);
  }, { threshold: 0.12 }).observe(foot);
})();

// Header: full over the hero, just the logo and the call to action once the hero has scrolled away (landing.css).
(() => {
  const bar = document.querySelector(".site-top"), hero = document.querySelector(".hx");
  if (!bar || !hero || !("IntersectionObserver" in window)) return;
  document.body.classList.add("lp-page");
  new IntersectionObserver(([e]) => bar.classList.toggle("is-compact", !e.isIntersecting),
    { rootMargin: `-${bar.offsetHeight}px 0px 0px 0px` }).observe(hero);
  // Once the footer's own logo is on screen, the floating one steps aside so the logo is not shown twice.
  const footerLogo = document.querySelector(".lp-footer .lf-logo");
  if (footerLogo)
    new IntersectionObserver(([e]) => bar.classList.toggle("at-footer", e.isIntersecting)).observe(footerLogo);
})();

// "Built on" names: the gradient under the cursor follows it (landing.css).
(() => {
  const list = document.querySelector("[data-built]");
  if (!list || !matchMedia("(hover: hover)").matches) return;
  list.addEventListener("pointermove", e => {
    const name = e.target.closest("li")?.querySelector("span");
    if (!name) return;
    const r = name.getBoundingClientRect();
    name.style.setProperty("--mx", `${e.clientX - r.left}px`);
    name.style.setProperty("--my", `${e.clientY - r.top}px`);
  });
})();
