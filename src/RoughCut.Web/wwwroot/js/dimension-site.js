(() => {
  "use strict";
  const root = document.documentElement;
  const KEY = "dim-theme";
  const mq = matchMedia("(prefers-color-scheme: dark)");

  // Theme: light | dark | system (unset attribute, follow OS live).
  const btns = [...document.querySelectorAll("[data-dim-theme]")];
  const apply = (mode) => {
    root.removeAttribute("data-theme");
    if (mode === "light") root.setAttribute("data-theme", "light");
    else if (mode === "dark") root.setAttribute("data-theme", "dark");
    for (const b of btns) {
      const on = b.dataset.dimTheme === mode;
      b.setAttribute("aria-pressed", String(on));
      // Roving tab stop: only the chosen theme is in the Tab order, so the hero's button comes sooner.
      b.tabIndex = on ? 0 : -1;
    }
  };
  let saved = null;
  try { saved = localStorage.getItem(KEY); } catch { /* private mode */ }
  if (saved === "light" || saved === "dark" || saved === "system") apply(saved);
  else apply(root.getAttribute("data-theme") === "light" ? "light" : "dark");
  for (const b of btns) b.addEventListener("click", () => {
    apply(b.dataset.dimTheme);
    try { localStorage.setItem(KEY, b.dataset.dimTheme); } catch { /* private mode */ }
  });
  // Arrow keys, Home and End move focus inside the theme toolbar; Enter or Space picks.
  btns[0]?.parentElement?.addEventListener("keydown", (e) => {
    const at = btns.indexOf(document.activeElement);
    if (at < 0) return;
    const to = { ArrowRight: at + 1, ArrowDown: at + 1, ArrowLeft: at - 1, ArrowUp: at - 1, Home: 0, End: btns.length - 1 }[e.key];
    if (to === undefined) return;
    e.preventDefault();
    const next = btns[(to + btns.length) % btns.length];
    for (const b of btns) b.tabIndex = b === next ? 0 : -1;
    next.focus();
  });

  // Sound: one switch for the reel's videos (stored; the section reads "dim-sound" too).
  const soundBtn = document.querySelector("[data-dim-sound]");
  let soundOn = false;
  try { soundOn = localStorage.getItem("dim-sound") === "on"; } catch { /* private mode */ }
  const paintSound = () => {
    if (!soundBtn) return;
    soundBtn.setAttribute("aria-pressed", String(soundOn));
  };
  paintSound();
  soundBtn?.addEventListener("click", () => {
    soundOn = !soundOn;
    try { localStorage.setItem("dim-sound", soundOn ? "on" : "off"); } catch { /* private mode */ }
    paintSound();
    window.dispatchEvent(new CustomEvent("dim:sound", { detail: { on: soundOn } }));
  });
  const armSoundTip = () => {
    if (!soundBtn || soundBtn.classList.contains("tip-ready")) return;
    setTimeout(() => soundBtn.classList.add("tip-ready"), 450);
  };
  soundBtn?.addEventListener("pointerenter", armSoundTip, { once: true });
  soundBtn?.addEventListener("focus", armSoundTip, { once: true });
  mq.addEventListener?.("change", () => { /* system mode follows via CSS */ });

  // Card minimise / restore. The card starts folded so the hero carries the one sample link;
  // the visitor's own choice always wins over the automatic folds below, and a fold only
  // undoes itself when it was automatic.
  const wrap = document.querySelector("[data-dim-card]");
  let cardChosen = false;
  let autoFolded = false;
  const fold = (min) => { wrap.dataset.min = String(min); };
  const autoFold = () => {
    if (wrap.dataset.min === "true") return;
    fold(true);
    autoFolded = true;
  };
  wrap?.querySelector("[data-dim-min]")?.addEventListener("click", () => {
    cardChosen = true;
    fold(true);
    wrap.querySelector("[data-dim-max]")?.focus();
  });
  wrap?.querySelector("[data-dim-max]")?.addEventListener("click", () => {
    cardChosen = true;
    fold(false);
    wrap.querySelector("[data-dim-min]")?.focus();
  });
  const reel = document.querySelector("[data-dim]");
  const narrow = matchMedia("(max-width: 640px)");
  if (wrap && reel) {
    // Phones: the card would cover the take picker, so it folds once the reel starts.
    new MutationObserver(() => {
      if (!cardChosen && narrow.matches && reel.classList.contains("dim-chain-on")) autoFold();
    }).observe(reel, { attributes: true, attributeFilter: ["class"] });
    // Past the reel the card would sit on the steps and the footer, which carry their own sample links.
    if ("IntersectionObserver" in window) {
      new IntersectionObserver(([entry]) => {
        if (cardChosen) return;
        if (entry.intersectionRatio < 0.35) autoFold();
        else if (autoFolded && !narrow.matches) { fold(false); autoFolded = false; }
      }, { threshold: [0, 0.35, 0.6] }).observe(reel);
    }
  }

  // Share: copy URL, confirm briefly.
  const share = document.querySelector("[data-dim-share]");
  share?.addEventListener("click", async () => {
    const label = share.querySelector("[data-dim-share-label]");
    try {
      await navigator.clipboard.writeText(location.href);
    } catch {
      const ta = document.createElement("textarea");
      ta.value = location.href;
      document.body.append(ta);
      ta.select();
      document.execCommand("copy");
      ta.remove();
    }
    if (label) {
      const orig = label.textContent;
      label.textContent = "Copied";
      setTimeout(() => { label.textContent = orig; }, 1500);
    }
  });

  // Replay: section restarts its intro.
  document.querySelector("[data-dim-replay]")?.addEventListener("click", () => {
    window.dispatchEvent(new CustomEvent("dim:replay"));
    window.scrollTo({ top: 0, behavior: "smooth" });
  });

  // Collection reveal on scroll.
  const cards = document.querySelectorAll(".v2-reveal");
  if ("IntersectionObserver" in window && cards.length) {
    const io = new IntersectionObserver((entries) => {
      for (const e of entries) if (e.isIntersecting) {
        e.target.setAttribute("data-inview", "true");
        io.unobserve(e.target);
      }
    }, { threshold: .15 });
    for (const c of cards) io.observe(c);
  } else {
    for (const c of cards) c.setAttribute("data-inview", "true");
  }

  // Sign-in thumbnails loop like the reference; hold the poster frame under reduced motion.
  if (matchMedia("(prefers-reduced-motion: reduce)").matches) {
    for (const v of document.querySelectorAll("[data-auth-thumb]")) { v.removeAttribute("autoplay"); v.pause(); }
  }
})();
