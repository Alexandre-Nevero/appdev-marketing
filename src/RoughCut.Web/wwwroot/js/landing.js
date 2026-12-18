// Hero reel: the stat chips beside the phone say what Cutlist found in the card under it. The tracks move in CSS; this
// only reads which card is nearest the middle, a few times a second while the reel is on screen.
(() => {
  const reel = document.querySelector("[data-hx]");
  if (!reel) return;
  const cards = [...reel.querySelectorAll("[data-hx-card]")];
  const chips = [...reel.querySelectorAll(".hx-chip")];
  const a = reel.querySelector("[data-hx-a]"), aLabel = reel.querySelector("[data-hx-a-label]"), b = reel.querySelector("[data-hx-b]");
  let current = null, timer = 0;

  const sync = () => {
    const box = reel.getBoundingClientRect(), middle = box.left + box.width / 2;
    let best = null, gap = Infinity;
    for (const card of cards) {
      const r = card.getBoundingClientRect(), d = Math.abs(r.left + r.width / 2 - middle);
      if (d < gap) { gap = d; best = card; }
    }
    // The two copies of a card say the same thing, so only a different recording changes the chips.
    const key = best && best.dataset.a + best.dataset.aLabel + best.dataset.b;
    if (!best || key === current) return;
    const first = current === null;
    current = key;
    a.textContent = best.dataset.a;
    aLabel.textContent = best.dataset.aLabel;
    b.textContent = best.dataset.b;
    if (first) return;
    for (const chip of chips) {
      chip.classList.remove("is-new");
      void chip.offsetWidth;
      chip.classList.add("is-new");
    }
  };
  const run = on => {
    clearInterval(timer);
    if (on) { sync(); timer = setInterval(sync, 200); }
  };
  if ("IntersectionObserver" in window) new IntersectionObserver(([e]) => run(e.isIntersecting)).observe(reel);
  else run(true);
})();

// Landing demo: play either take from the real sample, choose one, and see what the cut would be.
(() => {
  const demo = document.querySelector("[data-lp-demo]");
  if (!demo) return;
  const video = demo.querySelector("[data-lp-video]");
  const sourceMs = Number(demo.dataset.sourceMs);
  let stopAt = null, playing = null;

  const fmt = ms => {
    const t = Math.max(0, Math.round(ms / 100));
    return `${String(Math.floor(t / 600)).padStart(2, "0")}:${String(Math.floor(t / 10) % 60).padStart(2, "0")}.${t % 10}`;
  };
  const press = (button, on) => button?.setAttribute("aria-pressed", on ? "true" : "false");

  for (const button of demo.querySelectorAll("[data-lp-play]")) {
    button.addEventListener("click", () => {
      if (playing === button && !video.paused) { video.pause(); return; }
      const [start, end] = button.dataset.lpPlay.split(",").map(Number);
      press(playing, false);
      playing = button; press(button, true);
      stopAt = end;
      video.currentTime = start / 1000;
      video.play().catch(() => {});
    });
  }
  video.addEventListener("timeupdate", () => {
    if (stopAt !== null && video.currentTime * 1000 >= stopAt) { video.pause(); }
  });
  video.addEventListener("pause", () => { press(playing, false); playing = null; stopAt = null; });

  for (const button of demo.querySelectorAll("[data-lp-choose]")) {
    button.addEventListener("click", () => {
      const choice = button.dataset.lpChoose;
      for (const b of demo.querySelectorAll("[data-lp-choose]")) press(b, b === button);
      const cuts = (button.dataset.cut || "").split(";").filter(Boolean).map(r => r.split(",").map(Number));
      const saved = cuts.reduce((sum, [a, b]) => sum + (b - a), 0);
      for (const take of demo.querySelectorAll("[data-take]")) {
        const fate = choice === "both" || take.dataset.take === choice ? "stays" : "out";
        take.dataset.fate = fate;
        take.querySelector("[data-lp-fate]").textContent = fate === "stays" ? "Stays" : "Cut";
      }
      const word = demo.querySelector("[data-lp-word]");
      word.textContent = choice === "both" ? "Keeping both" : `Using take ${choice}`;
      word.dataset.tone = choice === "both" ? "ok" : "accent";
      demo.querySelector("[data-lp-outcome]").textContent = choice === "both"
        ? "Both takes stay. Nothing is cut here."
        : `Take ${choice} stays. The other take comes out of your video.`;
      demo.querySelector("[data-lp-runtime]").textContent = fmt(sourceMs - saved);
      demo.querySelector("[data-lp-saved]").textContent = saved ? `−${(saved / 1000).toFixed(1)} s` : "";
    });
  }
})();

// Demo cards: on hover or keyboard focus, the card's real recording plays muted in the thumbnail. Nothing loads until
// then (preload="none"), touch screens keep the poster, and reduced motion keeps every thumbnail still.
(() => {
  if (matchMedia("(prefers-reduced-motion: reduce)").matches || !matchMedia("(hover: hover)").matches) return;
  for (const card of document.querySelectorAll("[data-dm]")) {
    const thumb = card.querySelector("[data-dm-thumb]");
    const video = thumb?.querySelector("video");
    if (!video) continue;
    let timer = null;
    const start = () => {
      clearTimeout(timer);
      timer = setTimeout(() => {
        if (!video.src) video.src = video.dataset.src;
        video.play().then(() => thumb.setAttribute("data-playing", "")).catch(() => {});
      }, 150);
    };
    const stop = () => {
      clearTimeout(timer);
      thumb.removeAttribute("data-playing");
      video.pause();
    };
    card.addEventListener("pointerenter", start);
    card.addEventListener("pointerleave", stop);
    card.addEventListener("focusin", start);
    card.addEventListener("focusout", e => { if (!card.contains(e.relatedTarget)) stop(); });
  }
})();

// Stacked screen recordings (feature showcase and How it works). The chosen clip cross-fades in (CSS), loads on first
// use and plays muted only while the section is on screen; the one it replaces pauses and rewinds, so every clip starts
// from its beginning. Reduced motion or Save-Data: nothing plays by itself; the chosen clip gets controls instead.
(() => {
  const still = matchMedia("(prefers-reduced-motion: reduce)").matches || navigator.connection?.saveData === true;
  const hover = matchMedia("(hover: hover) and (pointer: fine)").matches;

  function stack(root, triggers, slideOf, mark) {
    let active = triggers.find(t => t.dataset.active === "true") ?? triggers[0];
    let visible = false, timer = null;
    const video = t => slideOf(t).querySelector("video");
    const load = v => { if (!v.getAttribute("src")) v.src = v.dataset.src; };
    const run = () => {
      const v = video(active);
      if (still) { load(v); v.controls = true; return; }
      if (!visible) { v.pause(); return; }
      load(v);
      v.play().catch(() => {});
    };
    const select = (t, focus) => {
      clearTimeout(timer);
      if (focus) t.focus();
      if (t === active) return;
      const old = video(active);
      old.pause();
      setTimeout(() => { if (old.readyState) old.currentTime = 0; }, 260);
      active = t;
      for (const x of triggers) {
        const on = x === t, slide = slideOf(x);
        mark(x, on);
        slide.dataset.active = String(on);
        slide.inert = !on;
        on ? slide.removeAttribute("aria-hidden") : slide.setAttribute("aria-hidden", "true");
      }
      run();
    };
    for (const t of triggers) {
      t.addEventListener("click", () => select(t));
      if (hover) {
        t.addEventListener("pointerenter", () => { clearTimeout(timer); timer = setTimeout(() => select(t), 70); });
        t.addEventListener("pointerleave", () => clearTimeout(timer));
      }
    }
    if ("IntersectionObserver" in window) {
      new IntersectionObserver(([e]) => { visible = e.isIntersecting; run(); }, { threshold: 0.3 }).observe(root);
    } else { visible = true; run(); }
    return { select, current: () => active };
  }

  // Feature showcase: tabs under the stage. Arrow keys, Home and End move between tabs (ARIA tabs pattern).
  const sc = document.querySelector("[data-sc]");
  if (sc) {
    const tabs = [...sc.querySelectorAll('[role="tab"]')];
    const { select, current } = stack(sc, tabs, t => document.getElementById(t.getAttribute("aria-controls")), (t, on) => {
      t.dataset.active = String(on);
      t.setAttribute("aria-selected", String(on));
      t.tabIndex = on ? 0 : -1;
    });
    sc.querySelector('[role="tablist"]').addEventListener("keydown", e => {
      const i = tabs.indexOf(current());
      const next = { ArrowRight: i + 1, ArrowDown: i + 1, ArrowLeft: i - 1, ArrowUp: i - 1, Home: 0, End: tabs.length - 1 }[e.key];
      if (next === undefined) return;
      e.preventDefault();
      select(tabs[(next + tabs.length) % tabs.length], true);
    });
  }

  // How it works: the steps on the left choose the recording on the right.
  const sl = document.querySelector("[data-sl]");
  if (sl) {
    const items = [...sl.querySelectorAll("[data-sl-item]")];
    stack(sl, items, li => sl.querySelector(`[data-sl-slide="${li.dataset.slItem}"]`), (li, on) => {
      li.dataset.active = String(on);
      li.querySelector("button").setAttribute("aria-pressed", String(on));
    });
  }
})();
