// Final cut page: preview the cut (the original with every cut skipped, or the exported file), jump to a cut,
// move the render progress bar from the server's numbers, and confirm a download started.
(() => {
  const player = document.querySelector("[data-fc-player]");
  const video = document.querySelector("[data-fc-video]");
  const skips = player ? JSON.parse(player.dataset.skips || "[]") : [];
  let mode = "cut";

  const fmt = ms => {
    const t = Math.max(0, Math.round(ms / 100));
    const m = Math.floor(t / 600) % 60, s = Math.floor(t / 10) % 60, h = Math.floor(t / 36000);
    const core = `${String(m).padStart(2, "0")}:${String(s).padStart(2, "0")}.${t % 10}`;
    return h ? `${h}:${core}` : core;
  };

  if (video) {
    const made = video.dataset.made, original = video.dataset.original;
    const skipping = () => mode === "cut" && !made;
    const loop = () => {
      if (!video.paused && skipping()) {
        const t = video.currentTime * 1000;
        const inside = skips.find(([a, b]) => t >= a && t < b - 30);
        if (inside) video.currentTime = inside[1] / 1000;
      }
      requestAnimationFrame(loop);
    };
    requestAnimationFrame(loop);

    for (const button of document.querySelectorAll("[data-fc-mode]")) {
      button.addEventListener("click", () => {
        if (button.getAttribute("aria-pressed") === "true") return;
        mode = button.dataset.fcMode;
        for (const b of document.querySelectorAll("[data-fc-mode]")) b.setAttribute("aria-pressed", String(b === button));
        const note = document.querySelector("[data-fc-note]");
        if (made) {
          const src = mode === "cut" ? made : original;
          if (src && video.getAttribute("src") !== src) { video.src = src; video.load(); }
        }
        if (note) note.textContent = mode === "original"
          ? "The recording as it was. Cutlist never changes it."
          : made ? "This is the file you download." : "Plays the original and skips every cut, so you hear each join before exporting.";
        video.play().catch(() => {});
      });
    }

    // A cut in the list: play the original from just before it so you hear what comes out.
    for (const link of document.querySelectorAll("[data-fc-seek]")) {
      link.addEventListener("click", () => {
        const original = document.querySelector('[data-fc-mode="original"]');
        if (original && original.getAttribute("aria-pressed") !== "true") original.click();
        const go = () => { video.currentTime = Math.max(0, Number(link.dataset.fcSeek) - 1500) / 1000; video.play().catch(() => {}); };
        video.readyState >= 1 ? go() : video.addEventListener("loadedmetadata", go, { once: true });
      });
    }
  }

  // Render progress between reloads (cl.js polls; the page reloads when the state word changes).
  const job = document.querySelector("[data-fc-job]");
  if (job) {
    const runtime = Number(job.dataset.runtime) || 1;
    window.addEventListener("cl:status", e => {
      const d = e.detail || {};
      const done = Math.min(runtime, Number(d.processedMs) || 0);
      const bar = job.querySelector("[data-fc-bar]");
      bar?.setAttribute("aria-valuenow", String(done));
      const fill = bar?.querySelector("i");
      if (fill) fill.style.inlineSize = `${(done * 100) / runtime}%`;
      const label = job.querySelector("[data-fc-done]");
      if (label) label.textContent = fmt(done);
      const stage = job.querySelector("[data-fc-stage]");
      if (stage && d.stage) stage.textContent = d.stage;
    });
  }

  for (const link of document.querySelectorAll("[data-download]")) {
    link.addEventListener("click", () => {
      const status = document.querySelector("[data-download-status]");
      if (status) status.hidden = false;
    });
  }
})();
