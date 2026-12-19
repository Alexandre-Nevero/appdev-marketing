// Cutlist editor. The server renders every decision; this script adds playback, the timeline, keyboard
// shortcuts, and sends choices without reloading the page (the video keeps playing). Without it every
// form and link still works as a plain page load.
(() => {
  const root = document.querySelector("[data-editor]");
  if (!root) return;

  const $ = (s, el = root) => el.querySelector(s);
  const $$ = (s, el = root) => [...el.querySelectorAll(s)];
  const video = $("[data-video]");
  const live = root.dataset.live === "true";
  let data = JSON.parse($("[data-editor-data]").textContent);
  let selected = Number($('.ed-li[data-selected="true"]')?.dataset.n ?? 0) || null;
  let tab = "suggestions";
  let filter = "all";
  let mode = "original";
  let range = null;          // a part being previewed: {start, end, skips, button}
  let zoom = 1;
  let peaks = null;          // Uint8Array, data.perSecond per second
  let perSecond = 40;
  let busy = false;
  const sampleHistory = { undo: [], redo: [] };

  const fmt = ms => {
    const t = Math.max(0, Math.round(ms / 100));
    const h = Math.floor(t / 36000), m = Math.floor(t / 600) % 60, s = Math.floor(t / 10) % 60, d = t % 10;
    const mm = String(m).padStart(2, "0"), ss = String(s).padStart(2, "0");
    return h ? `${h}:${mm}:${ss}.${d}` : `${mm}:${ss}.${d}`;
  };
  const secs = ms => `${(ms / 1000).toFixed(1)} s`;
  const nowMs = () => (video ? video.currentTime * 1000 : 0);
  const seek = ms => { if (video) video.currentTime = Math.max(0, Math.min(data.sourceMs, ms)) / 1000; paintPlayhead(); };

  /* ---------- Save status ---------- */
  function status(text, state) {
    const box = $("[data-save]");
    if (!box) return;
    box.toggleAttribute("data-busy", state === "busy");
    box.toggleAttribute("data-error", state === "error");
    const use = box.querySelector("use");
    if (use) use.setAttribute("href", `/icons/icons.svg#${state === "busy" ? "circle-notch" : state === "error" ? "warning-circle" : live ? "check" : "info"}`);
    const label = box.querySelector("[data-save-text]");
    if (label) label.textContent = text;
  }

  /* ---------- Sending choices: fetch, then swap the server's regions in place ---------- */
  async function send(url, init, { remember = true } = {}) {
    if (busy) return;
    busy = true;
    const before = location.href;
    status(live ? "Saving…" : "Updating…", "busy");
    root.setAttribute("aria-busy", "true");
    try {
      const response = await fetch(url, { ...init, credentials: "same-origin", headers: { "X-Requested-With": "fetch" } });
      if (!response.ok || !response.redirected && init?.method === "POST") throw new Error(String(response.status));
      const html = await response.text();
      const doc = new DOMParser().parseFromString(html, "text/html");
      if (!doc.querySelector("[data-editor]")) throw new Error("not the editor");
      swap(doc);
      const next = new URL(response.url);
      if (next.href !== location.href) history.replaceState(null, "", next.pathname + next.search);
      if (!live && remember && before !== location.href) { sampleHistory.undo.push(before); sampleHistory.redo = []; }
      status($("[data-save]")?.dataset.saved || (live ? "All changes saved" : "Sample · not saved"));
    } catch (err) {
      console.warn("[editor] update failed, loading the page instead:", err);
      status(live ? "Couldn’t save. Reloading…" : "Couldn’t update", "error");
      if (init?.method === "POST") { busy = false; return fallback(url, init); }
      location.href = url;
    } finally {
      busy = false;
      root.removeAttribute("aria-busy");
      syncSampleHistory();
    }
  }
  function fallback(url, init) {
    const form = document.createElement("form");
    form.method = "post"; form.action = url; form.hidden = true;
    for (const [k, v] of init.body) { const i = document.createElement("input"); i.name = k; i.value = v; form.append(i); }
    document.body.append(form);
    form.submit();
  }

  function swap(doc) {
    const panel = $(".ed-panel:not([hidden])");
    const scroll = panel?.scrollTop ?? 0;
    const tlScroll = $("[data-tl-scroll]").scrollLeft;
    for (const region of $$("[data-swap]")) {
      const fresh = doc.querySelector(`[data-swap="${region.dataset.swap}"]`);
      if (fresh) region.replaceWith(document.importNode(fresh, true));
    }
    const island = doc.querySelector("[data-editor-data]");
    if (island) { $("[data-editor-data]").textContent = island.textContent; data = JSON.parse(island.textContent); }
    const fresh = doc.querySelector("[data-editor]");
    if (fresh) root.dataset.revision = fresh.dataset.revision ?? "";
    document.title = doc.title;
    if (!$(`.ed-li[data-n="${selected}"]`)) selected = Number($('.ed-li[data-selected="true"]')?.dataset.n ?? 0) || null;
    showTab(tab);
    applyFilter(filter);
    select(selected, { scroll: false, focus: false });
    const p = $(".ed-panel:not([hidden])");
    if (p) p.scrollTop = scroll;
    $("[data-tl-scroll]").scrollLeft = tlScroll;
    setZoom(zoom, null);
    clearSelection();
    paintPlayhead();
    paintThumbs();
  }

  root.addEventListener("submit", e => {
    const form = e.target.closest("form[data-ed-action]");
    if (!form || form.method.toLowerCase() !== "post") return;
    e.preventDefault();
    const body = new FormData(form, e.submitter);
    send(form.action, { method: "POST", body });
  });
  root.addEventListener("click", e => {
    const link = e.target.closest("a[data-ed-nav]");
    if (!link || e.metaKey || e.ctrlKey || e.shiftKey || e.button !== 0) return;
    e.preventDefault();
    send(link.href, { method: "GET" });
  });

  /* ---------- Undo and redo ---------- */
  function syncSampleHistory() {
    const u = $("[data-sample-undo]"), r = $("[data-sample-redo]");
    if (u) u.disabled = sampleHistory.undo.length === 0;
    if (r) r.disabled = sampleHistory.redo.length === 0;
  }
  function undo() {
    if (live) { const b = $("[data-undo]"); if (b && !b.disabled) b.form.requestSubmit(b); return; }
    const to = sampleHistory.undo.pop();
    if (!to) return;
    sampleHistory.redo.push(location.href);
    send(to, { method: "GET" }, { remember: false });
  }
  function redo() {
    if (live) { const b = $("[data-redo]"); if (b && !b.disabled) b.form.requestSubmit(b); return; }
    const to = sampleHistory.redo.pop();
    if (!to) return;
    sampleHistory.undo.push(location.href);
    send(to, { method: "GET" }, { remember: false });
  }
  root.addEventListener("click", e => {
    if (e.target.closest("[data-sample-undo]")) undo();
    if (e.target.closest("[data-sample-redo]")) redo();
  });

  /* ---------- Suggestions: select, filter, tabs ---------- */
  function select(n, { scroll = true, focus = false, seekTo = false } = {}) {
    selected = n;
    for (const li of $$(".ed-li")) {
      const on = Number(li.dataset.n) === n;
      li.dataset.selected = String(on);
      const item = li.querySelector(".ed-item");
      item.setAttribute("aria-expanded", on ? "true" : "false");
      on ? item.setAttribute("aria-current", "true") : item.removeAttribute("aria-current");
      li.querySelector(".ed-detail").hidden = !on;
      if (on && scroll) li.scrollIntoView({ block: "nearest", behavior: "smooth" });
      if (on && focus) li.querySelector(".ed-detail h2")?.focus({ preventScroll: true });
    }
    for (const mark of $$(".ed-mark")) mark.toggleAttribute("data-current", Number(mark.dataset.cue) === n && n !== null);
    const s = data.suggestions.find(x => x.n === n);
    if (s && seekTo) { seek(Math.max(0, s.start - 1000)); reveal(s.start); }
  }
  function visibleItems() { return $$(".ed-li").filter(li => !li.hasAttribute("data-hidden-by-filter")); }
  function step(dir) {
    const items = visibleItems();
    if (!items.length) return;
    const i = items.findIndex(li => Number(li.dataset.n) === selected);
    const next = items[Math.max(0, Math.min(items.length - 1, i < 0 ? 0 : i + dir))];
    select(Number(next.dataset.n), { seekTo: true });
  }
  function applyFilter(kind) {
    filter = kind;
    for (const b of $$("[data-filter]")) b.setAttribute("aria-pressed", b.dataset.filter === kind ? "true" : "false");
    for (const li of $$(".ed-li")) li.toggleAttribute("data-hidden-by-filter", kind !== "all" && li.dataset.kind !== kind);
  }
  function showTab(name) {
    tab = name;
    for (const t of $$("[data-tab]")) t.setAttribute("aria-selected", t.dataset.tab === name ? "true" : "false");
    const s = $("#panel-suggestions"), t = $("#panel-transcript");
    if (s) s.hidden = name !== "suggestions";
    if (t) t.hidden = name !== "transcript";
  }

  root.addEventListener("click", e => {
    const item = e.target.closest("[data-select]");
    if (item) {
      const n = Number(item.dataset.select);
      select(selected === n && !item.closest(".ed-li").querySelector(".ed-detail").hidden ? null : n, { seekTo: selected !== n });
      return;
    }
    const f = e.target.closest("[data-filter]");
    if (f) return applyFilter(f.dataset.filter);
    const t = e.target.closest("[data-tab]");
    if (t && !t.disabled) return showTab(t.dataset.tab);
    if (e.target.closest("[data-next]")) return step(1);
    if (e.target.closest("[data-prev]")) return step(-1);
    const s = e.target.closest("[data-seek]");
    if (s) { seek(Number(s.dataset.seek)); reveal(Number(s.dataset.seek)); return; }
    const mark = e.target.closest(".ed-mark");
    if (mark) {
      if (mark.dataset.cue) { showTab("suggestions"); select(Number(mark.dataset.cue), { seekTo: true }); }
      else if (mark.dataset.manual) { const [a, b] = mark.dataset.manual.split(",").map(Number); showRestore(a, b); seek(a); }
      return;
    }
    const pr = e.target.closest("[data-play-range]");
    if (pr) { const [a, b] = pr.dataset.playRange.split(",").map(Number); return playRange(a, b, [], pr); }
    const pv = e.target.closest("[data-preview]");
    if (pv) {
      const skips = (pv.dataset.skip || "").split(";").filter(Boolean).map(x => x.split(",").map(Number));
      return playRange(Number(pv.dataset.start), Number(pv.dataset.end), skips, pv);
    }
  });

  /* ---------- Player ---------- */
  function toggle() {
    if (!video) return;
    if (video.paused) { range = null; markRangeButtons(); video.play().catch(() => {}); }
    else video.pause();
  }
  function playRange(start, end, skips, button) {
    if (!video) return;
    if (range?.button === button && !video.paused) { video.pause(); return; }
    range = { start, end, skips, button };
    markRangeButtons();
    seek(start);
    reveal(start);
    video.play().catch(() => {});
  }
  function markRangeButtons() {
    for (const b of $$("[data-play-range], [data-preview]")) b.setAttribute("aria-pressed", range?.button === b ? "true" : "false");
  }
  function setMode(next) {
    mode = next;
    for (const b of $$("[data-mode]")) b.setAttribute("aria-pressed", b.dataset.mode === mode ? "true" : "false");
    const total = $("[data-total]");
    if (total) total.textContent = fmt(mode === "cut" ? runtime() : data.sourceMs);
    paintClock();
  }
  const runtime = () => data.sourceMs - data.removed.reduce((sum, [a, b]) => sum + (b - a), 0);
  const cutTime = ms => ms - data.removed.reduce((sum, [a, b]) => sum + Math.max(0, Math.min(ms, b) - a), 0);
  function toast(text) {
    const t = $("[data-skip-toast]");
    if (!t) return;
    t.textContent = text; t.hidden = false;
    clearTimeout(toast.timer);
    toast.timer = setTimeout(() => { t.hidden = true; }, 1100);
  }
  function paintClock() {
    const now = $("[data-now]");
    if (now) now.textContent = fmt(mode === "cut" && !range ? cutTime(nowMs()) : nowMs());
  }

  function tick() {
    if (video && !video.paused) {
      const t = nowMs();
      const skips = range ? range.skips : mode === "cut" ? data.removed : [];
      const inside = skips.find(([a, b]) => t >= a && t < b - 30);
      if (inside) { video.currentTime = inside[1] / 1000; toast(`Skipped ${secs(inside[1] - inside[0])}`); }
      if (range && t >= range.end) { video.pause(); range = null; markRangeButtons(); }
      follow();
    }
    paintPlayhead();
    paintClock();
    requestAnimationFrame(tick);
  }

  if (video) {
    video.addEventListener("play", () => $("[data-play]")?.setAttribute("data-playing", ""));
    video.addEventListener("pause", () => { $("[data-play]")?.removeAttribute("data-playing"); markRangeButtons(); });
    video.addEventListener("click", toggle);
  }
  root.addEventListener("click", e => {
    if (e.target.closest("[data-play]")) return toggle();
    if (e.target.closest("[data-back]")) return seek(nowMs() - 5000);
    const m = e.target.closest("[data-mode]");
    if (m) return setMode(m.dataset.mode);
    const mute = e.target.closest("[data-mute]");
    if (mute && video) { video.muted = !video.muted; mute.setAttribute("aria-pressed", String(video.muted)); return; }
    if (e.target.closest("[data-fullscreen]")) return fullscreen();
    const sp = e.target.closest("[data-speed]");
    if (sp && video) {
      const speeds = [1, 1.25, 1.5, 2, 0.75];
      video.playbackRate = speeds[(speeds.indexOf(video.playbackRate) + 1) % speeds.length];
      sp.textContent = `${video.playbackRate}x`;
    }
  });

  // The orange bar along the bottom of the picture: click or drag to move through the recording.
  let scrubbing = false;
  const scrubTo = e => {
    const bar = $("[data-scrub]");
    const box = bar.getBoundingClientRect();
    seek(((e.clientX - box.left) / box.width) * data.sourceMs);
  };
  root.addEventListener("pointerdown", e => {
    const bar = e.target.closest("[data-scrub]");
    if (!bar || e.button !== 0) return;
    e.preventDefault();
    scrubbing = true;
    bar.setPointerCapture(e.pointerId);
    $("[data-player]")?.setAttribute("data-scrubbing", "");
    scrubTo(e);
  });
  root.addEventListener("pointermove", e => { if (scrubbing) scrubTo(e); });
  root.addEventListener("pointerup", () => { scrubbing = false; $("[data-player]")?.removeAttribute("data-scrubbing"); });
  function paintScrub() {
    const fill = $("[data-scrub-fill]"), knob = $("[data-scrub-knob]");
    if (!fill) return;
    const pct = `${(Math.min(nowMs(), data.sourceMs) / data.sourceMs) * 100}%`;
    fill.style.inlineSize = pct;
    knob.style.insetInlineStart = pct;
    $("[data-scrub]")?.setAttribute("aria-valuenow", String(Math.round(nowMs())));
  }
  function fullscreen() {
    const p = $("[data-player]");
    if (document.fullscreenElement) document.exitFullscreen();
    else p?.requestFullscreen?.().catch(() => {});
  }

  /* ---------- Timeline ---------- */
  const scroller = () => $("[data-tl-scroll]");
  const inner = () => $("[data-tl-inner]");
  const msAt = clientX => {
    const box = inner().getBoundingClientRect();
    return Math.max(0, Math.min(data.sourceMs, ((clientX - box.left) / box.width) * data.sourceMs));
  };
  const xOf = ms => (ms / data.sourceMs) * inner().clientWidth;

  function setZoom(next, anchorClientX) {
    const sc = scroller(), el = inner();
    if (!sc || !el) return;
    const before = anchorClientX == null ? null : msAt(anchorClientX);
    zoom = Math.max(1, Math.min(24, next));
    el.style.inlineSize = `${zoom * 100}%`;
    const range = $("[data-zoom-range]");
    if (range) range.value = String(zoom);
    if (before != null) sc.scrollLeft = xOf(before) - (anchorClientX - sc.getBoundingClientRect().left) + parseFloat(getComputedStyle(sc).paddingLeft);
    ruler();
    wave();
    film();
    paintPlayhead();
  }
  function reveal(ms) {
    const sc = scroller();
    if (!sc || zoom === 1) return;
    const x = xOf(ms);
    if (x < sc.scrollLeft || x > sc.scrollLeft + sc.clientWidth - 40) sc.scrollLeft = x - sc.clientWidth * 0.25;
  }
  function follow() {
    const sc = scroller();
    if (!sc || zoom === 1 || dragging) return;
    const x = xOf(nowMs());
    if (x > sc.scrollLeft + sc.clientWidth - 60) sc.scrollLeft = x - 60;
  }

  function ruler() {
    const box = $("[data-ruler]");
    if (!box) return;
    const width = inner().clientWidth;
    const pxPerSec = width / (data.sourceMs / 1000);
    const steps = [0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600];
    const major = steps.find(s => s * pxPerSec >= 72) ?? 600;
    const minor = major / 5;
    let html = "";
    for (let s = 0; s * 1000 <= data.sourceMs; s += major) {
      html += `<span style="inset-inline-start:${(s * 1000 / data.sourceMs) * 100}%">${fmt(s * 1000).replace(/\.\d$/, major < 1 ? "$&" : "")}</span>`;
    }
    if (minor * pxPerSec >= 10) {
      for (let s = minor; s * 1000 <= data.sourceMs; s += minor) {
        if (Math.abs(s / major - Math.round(s / major)) < 1e-6) continue;
        html += `<i style="inset-inline-start:${(s * 1000 / data.sourceMs) * 100}%"></i>`;
      }
    }
    box.innerHTML = html;
  }

  // The canvas only covers what is on screen, so zooming in never makes a huge bitmap.
  function wave() {
    const canvas = $("[data-wave-canvas]");
    if (!canvas) return;
    const sc = scroller(), track = canvas.parentElement;
    const visible = Math.min(track.clientWidth, sc.clientWidth);
    const left = Math.max(0, Math.min(track.clientWidth - visible, sc.scrollLeft - inner().offsetLeft));
    const dpr = window.devicePixelRatio || 1;
    canvas.style.inlineSize = `${visible}px`;
    canvas.style.left = `${left}px`;
    canvas.width = Math.round(visible * dpr);
    canvas.height = Math.round(track.clientHeight * dpr);
    const ctx = canvas.getContext("2d");
    ctx.clearRect(0, 0, canvas.width, canvas.height);
    if (!peaks) return;
    const total = track.clientWidth, h = canvas.height, mid = h / 2;
    const css = getComputedStyle(document.documentElement);
    const ink = css.getPropertyValue("--text-3").trim() || "#74747d";
    const cutInk = "rgba(255,112,56,.55)";
    const barW = Math.max(1, Math.round(2 * dpr)), gap = Math.max(1, Math.round(dpr));
    for (let x = 0; x < canvas.width; x += barW + gap) {
      const ms0 = ((left + x / dpr) / total) * data.sourceMs, ms1 = ((left + (x + barW) / dpr) / total) * data.sourceMs;
      const i0 = Math.floor((ms0 / 1000) * perSecond), i1 = Math.max(i0 + 1, Math.ceil((ms1 / 1000) * perSecond));
      let peak = 0;
      for (let i = i0; i < i1 && i < peaks.length; i++) peak = Math.max(peak, peaks[i]);
      const amp = Math.max(1 * dpr, (peak / 255) * (h * 0.46));
      const cut = data.removed.some(([a, b]) => ms0 >= a && ms0 < b);
      ctx.fillStyle = cut ? cutInk : ink;
      ctx.fillRect(x, mid - amp, barW, amp * 2);
    }
  }
  async function loadPeaks() {
    if (!data.peaks) return;
    try {
      const r = await fetch(data.peaks, { credentials: "same-origin" });
      if (r.status !== 200) return;
      const json = await r.json();
      perSecond = json.perSecond || 40;
      const bin = atob(json.peaks);
      peaks = Uint8Array.from(bin, c => c.charCodeAt(0));
      wave();
    } catch { /* the timeline works without a waveform */ }
  }

  function paintPlayhead() {
    paintScrub();
    const head = $("[data-playhead]");
    if (head && inner()) head.style.transform = `translateX(${xOf(nowMs())}px)`;
    if (tab === "transcript") {
      const t = nowMs();
      for (const line of $$(".ed-line[data-start]")) {
        const on = t >= Number(line.dataset.start) && t < Number(line.dataset.end);
        if (on !== line.hasAttribute("data-now")) line.toggleAttribute("data-now", on);
      }
    }
  }

  // Click a track to move the playhead; in your own projects, drag across the waveform to select a part to cut.
  let dragging = null;
  root.addEventListener("pointerdown", e => {
    const track = e.target.closest(".ed-track--wave, .ed-track--words, [data-ruler], .ed-track--marks");
    if (!track || e.target.closest(".ed-mark") || e.button !== 0) return;
    const start = msAt(e.clientX);
    seek(start);
    if (!live || !track.matches(".ed-track--wave")) return;
    dragging = { start, end: start };
    track.setPointerCapture(e.pointerId);
  });
  root.addEventListener("pointermove", e => {
    if (!dragging) return;
    dragging.end = msAt(e.clientX);
    drawSelection(Math.min(dragging.start, dragging.end), Math.max(dragging.start, dragging.end));
  });
  root.addEventListener("pointerup", () => {
    if (!dragging) return;
    const a = Math.round(Math.min(dragging.start, dragging.end)), b = Math.round(Math.max(dragging.start, dragging.end));
    dragging = null;
    if (b - a < 150) return clearSelection();
    choose(a, b);
  });
  function drawSelection(a, b) {
    const sel = $("[data-selection]");
    if (!sel) return;
    sel.hidden = false;
    sel.style.insetInlineStart = `${(a / data.sourceMs) * 100}%`;
    sel.style.inlineSize = `${((b - a) / data.sourceMs) * 100}%`;
  }
  function choose(a, b) {
    drawSelection(a, b);
    const form = $("[data-cut-form]");
    if (!form) return;
    form.querySelector("[data-cut-start]").value = a;
    form.querySelector("[data-cut-end]").value = b;
    form.querySelector("[data-cut-selection]").disabled = false;
    $("[data-restore-form]").hidden = true;
    const hint = $("[data-tl-hint]");
    if (hint) hint.textContent = `Selected ${fmt(a)} – ${fmt(b)} (${secs(b - a)}). Nothing is cut until you press Cut selection.`;
  }
  function clearSelection() {
    const sel = $("[data-selection]");
    if (sel) sel.hidden = true;
    const btn = $("[data-cut-selection]");
    if (btn) btn.disabled = true;
    const hint = $("[data-tl-hint]");
    if (hint) hint.textContent = "Drag across the waveform to select a part to cut.";
  }
  function showRestore(a, b) {
    const form = $("[data-restore-form]");
    if (!form) return;
    clearSelection();
    form.querySelector("[data-restore-start]").value = a;
    form.querySelector("[data-restore-end]").value = b;
    form.hidden = false;
    const hint = $("[data-tl-hint]");
    if (hint) hint.textContent = `Your cut ${fmt(a)} – ${fmt(b)} (${secs(b - a)}).`;
  }

  root.addEventListener("click", e => {
    const z = e.target.closest("[data-zoom]");
    if (!z) return;
    const sc = scroller().getBoundingClientRect();
    const center = video && nowMs() ? null : sc.left + sc.width / 2;
    if (z.dataset.zoom === "fit") return setZoom(1, null);
    setZoom(z.dataset.zoom === "in" ? zoom * 1.6 : zoom / 1.6, center);
    reveal(nowMs());
  });
  root.addEventListener("input", e => {
    if (e.target.matches("[data-zoom-range]")) { setZoom(Number(e.target.value), null); reveal(nowMs()); }
  });
  root.addEventListener("wheel", e => {
    if (!(e.ctrlKey || e.metaKey) || !e.target.closest("[data-tl-scroll]")) return;
    e.preventDefault();
    setZoom(zoom * (e.deltaY < 0 ? 1.15 : 1 / 1.15), e.clientX);
  }, { passive: false });
  document.addEventListener("scroll", e => { if (e.target.matches?.("[data-tl-scroll]")) { wave(); film(); } }, true);
  new ResizeObserver(() => { ruler(); wave(); film(); paintPlayhead(); }).observe(root);

  /* ---------- Resizable panels: review panel width and timeline height, remembered per browser ---------- */
  (() => {
    const main = $(".ed-main"), stage = $(".ed-stage");
    const handles = $$("[data-split]");
    if (!main || !stage || !handles.length) return;
    const KEY = "cutlist.editor.layout";
    let layout = {};
    try { layout = JSON.parse(localStorage.getItem(KEY)) || {}; } catch { layout = {}; }
    const save = () => { try { localStorage.setItem(KEY, JSON.stringify(layout)); } catch { /* private window */ } };
    const clamp = (v, lo, hi) => Math.round(Math.min(hi, Math.max(lo, v)));
    const shown = { side: 0, film: 64 };
    const waveFor = film => Math.max(24, Math.round(film * 0.6));
    // The player keeps at least ~440px of width and ~240px of height, so neither panel can swallow it.
    const sideMax = () => Math.max(300, Math.min(760, main.clientWidth - 440));
    const filmMax = () => {
      const room = (stage.clientHeight - 240) / 1.6; // the waveform grows with the film strip
      return Math.max(shown.film, Math.min(200, shown.film + room));
    };
    const clampSide = v => clamp(v, 300, sideMax());
    const clampFilm = v => clamp(v, 40, filmMax());
    let drawQueued = false;
    const redraw = () => {
      if (drawQueued) return;
      drawQueued = true;
      requestAnimationFrame(() => { drawQueued = false; ruler(); wave(); film(); paintPlayhead(); });
    };
    function apply() {
      if (layout.side) { shown.side = clampSide(layout.side); main.style.setProperty("--side-w", `${shown.side}px`); }
      else { main.style.removeProperty("--side-w"); shown.side = 0; }
      if (layout.film) {
        shown.film = clampFilm(layout.film);
        main.style.setProperty("--film-h", `${shown.film}px`);
        main.style.setProperty("--wave-h", `${waveFor(shown.film)}px`);
      } else { main.style.removeProperty("--film-h"); main.style.removeProperty("--wave-h"); shown.film = 64; }
      const side = shown.side || sideWidth();
      handles.forEach(h => h.setAttribute("aria-valuenow", h.dataset.split === "side" ? side : shown.film));
      redraw();
    }
    const sideWidth = () => Math.round(parseFloat(getComputedStyle(main).gridTemplateColumns.split(" ")[1]) || 380);
    const set = (which, value) => {
      if (which === "side") layout.side = clampSide(value); else layout.film = clampFilm(value);
      apply();
    };
    const current = which => (which === "side" ? shown.side || sideWidth() : shown.film);

    for (const handle of handles) {
      const which = handle.dataset.split;
      handle.setAttribute("aria-valuemin", which === "side" ? 300 : 40);
      handle.setAttribute("aria-valuemax", which === "side" ? 760 : 200);
      handle.addEventListener("pointerdown", e => {
        if (e.button !== 0) return;
        e.preventDefault();
        handle.setPointerCapture(e.pointerId);
        handle.setAttribute("data-dragging", "");
        document.body.dataset.resizing = which;
        const x0 = e.clientX, y0 = e.clientY, start = current(which);
        const stop = new AbortController();
        // The handle sits on the panel's leading edge / the timeline's top edge: dragging left or up grows it.
        handle.addEventListener("pointermove", ev => set(which, which === "side" ? start + (x0 - ev.clientX) : start + (y0 - ev.clientY)), { signal: stop.signal });
        const end = () => { stop.abort(); handle.removeAttribute("data-dragging"); delete document.body.dataset.resizing; save(); };
        handle.addEventListener("pointerup", end, { signal: stop.signal });
        handle.addEventListener("pointercancel", end, { signal: stop.signal });
      });
      handle.addEventListener("keydown", e => {
        const step = e.shiftKey ? 64 : 16;
        const grow = which === "side" ? { ArrowLeft: step, ArrowRight: -step } : { ArrowUp: step, ArrowDown: -step };
        if (!(e.key in grow)) return;
        e.preventDefault();
        e.stopPropagation();
        set(which, current(which) + grow[e.key]);
        save();
      });
      handle.addEventListener("dblclick", () => { delete layout[which]; apply(); save(); });
    }
    window.addEventListener("resize", apply);
    apply();
  })();

  /* ---------- Frames: take thumbnails and the timeline's film strip, read from the recording itself ---------- */
  // A second, hidden copy of the video is seeked frame by frame (one at a time) and drawn into small canvases.
  const frames = { video: null, cache: new Map(), chain: Promise.resolve(), strip: [] };
  const STRIP = 40;
  function frameVideo() {
    if (!frames.video && video) {
      const v = document.createElement("video");
      v.muted = true; v.preload = "auto"; v.playsInline = true;
      v.src = video.currentSrc || video.getAttribute("src");
      frames.video = v;
    }
    return frames.video;
  }
  const until = (el, name, ms) => new Promise(res => { const t = setTimeout(res, ms); el.addEventListener(name, () => { clearTimeout(t); res(); }, { once: true }); });
  async function grab(ms) {
    const key = Math.round(ms / 100) * 100;
    if (frames.cache.has(key)) return frames.cache.get(key);
    const v = frameVideo();
    if (!v) return null;
    if (v.readyState < 1) await until(v, "loadedmetadata", 8000);
    if (!v.duration) return null;
    const wait = until(v, "seeked", 4000);
    v.currentTime = Math.min(key / 1000, v.duration - 0.05);
    await wait;
    if (v.readyState < 2) await until(v, "loadeddata", 2000);
    const c = document.createElement("canvas");
    c.width = 320; c.height = 180;
    const ctx = c.getContext("2d");
    const scale = Math.max(c.width / v.videoWidth, c.height / v.videoHeight) || 1;
    const w = v.videoWidth * scale, h = v.videoHeight * scale;
    try { ctx.drawImage(v, (c.width - w) / 2, (c.height - h) / 2, w, h); } catch { return null; }
    frames.cache.set(key, c);
    return c;
  }
  const queue = ms => (frames.chain = frames.chain.then(() => grab(ms)).catch(() => null));
  function paintThumbs() {
    for (const canvas of $$("canvas[data-thumb-at]")) {
      queue(Number(canvas.dataset.thumbAt)).then(frame => {
        if (frame && canvas.isConnected) canvas.getContext("2d").drawImage(frame, 0, 0, canvas.width, canvas.height);
      });
    }
  }
  function loadStrip() {
    if (!video) return;
    for (let i = 0; i < STRIP; i++) {
      const ms = ((i + 0.5) / STRIP) * data.sourceMs;
      queue(ms).then(frame => { if (frame) { frames.strip[i] = frame; filmSoon(); } });
    }
  }
  let filmQueued = false;
  function filmSoon() { if (!filmQueued) { filmQueued = true; requestAnimationFrame(() => { filmQueued = false; film(); }); } }
  // Like the waveform, the canvas covers only the visible part of the timeline.
  function film() {
    const canvas = $("[data-film-canvas]");
    if (!canvas) return;
    const sc = scroller(), track = canvas.parentElement;
    const visible = Math.min(track.clientWidth, sc.clientWidth);
    const left = Math.max(0, Math.min(track.clientWidth - visible, sc.scrollLeft - inner().offsetLeft));
    const dpr = window.devicePixelRatio || 1;
    canvas.style.inlineSize = `${visible}px`;
    canvas.style.left = `${left}px`;
    canvas.width = Math.round(visible * dpr);
    canvas.height = Math.round(track.clientHeight * dpr);
    const ctx = canvas.getContext("2d");
    ctx.fillStyle = "#0d0d0f";
    ctx.fillRect(0, 0, canvas.width, canvas.height);
    if (!frames.strip.length) return;
    const total = track.clientWidth, h = canvas.height, tile = Math.round(h * 16 / 9);
    const first = Math.floor((left * dpr) / tile) * tile - left * dpr;
    for (let x = first; x < canvas.width; x += tile) {
      const ms = ((left + (x + tile / 2) / dpr) / total) * data.sourceMs;
      const i = Math.max(0, Math.min(STRIP - 1, Math.floor((ms / data.sourceMs) * STRIP)));
      const frame = frames.strip[i] ?? frames.strip.find(Boolean);
      if (frame) ctx.drawImage(frame, x, 0, tile, h);
      ctx.fillStyle = "rgba(0,0,0,.35)";
      ctx.fillRect(x + tile - Math.max(1, dpr), 0, Math.max(1, dpr), h);
    }
  }

  /* ---------- Keyboard ---------- */
  document.addEventListener("keydown", e => {
    if (e.target.closest("input, textarea, select, [contenteditable]") || e.altKey) return;
    const mod = e.ctrlKey || e.metaKey;
    const key = e.key.toLowerCase();
    if (mod && key === "z") { e.preventDefault(); return e.shiftKey ? redo() : undo(); }
    if (mod && key === "y") { e.preventDefault(); return redo(); }
    if (mod) return;
    const detail = $('.ed-li[data-selected="true"] .ed-detail:not([hidden])');
    const press = k => detail?.querySelector(`[data-key="${k}"]`);
    switch (key) {
      case " ": if (e.target.closest("button, a, summary")) return; e.preventDefault(); return toggle();
      case "arrowleft": e.preventDefault(); return seek(nowMs() - (e.shiftKey ? 1000 : 5000));
      case "arrowright": e.preventDefault(); return seek(nowMs() + (e.shiftKey ? 1000 : 5000));
      case "j": case "arrowdown": if (key === "arrowdown" && !e.target.closest(".ed-side")) return; e.preventDefault(); return step(1);
      case "arrowup": if (!e.target.closest(".ed-side")) return; e.preventDefault(); return step(-1);
      case "1": case "2": case "k": case "c": case "l": {
        const b = press(key);
        if (!b) return;
        e.preventDefault();
        return b.tagName === "A" ? b.click() : b.form.requestSubmit(b);
      }
      case "x": { const b = $("[data-cut-selection]"); if (b && !b.disabled) { e.preventDefault(); b.form.requestSubmit(b); } return; }
      case "escape": return clearSelection();
      case "m": return $("[data-mute]")?.click();
      case "f": return fullscreen();
      case "o": return setMode(mode === "cut" ? "original" : "cut");
      case "=": case "+": return setZoom(zoom * 1.6, null), reveal(nowMs());
      case "-": return setZoom(zoom / 1.6, null);
      case "0": return setZoom(1, null);
    }
  });

  /* ---------- Start ---------- */
  setMode("original");
  setZoom(1, null);
  select(selected, { scroll: false });
  syncSampleHistory();
  loadPeaks();
  paintThumbs();
  loadStrip();
  requestAnimationFrame(tick);
})();
