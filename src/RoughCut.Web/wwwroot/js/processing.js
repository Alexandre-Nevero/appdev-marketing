// Processing: move the ring and the running step's bar between reloads, from the same status the page polls.
(() => {
  const ring = document.querySelector('[data-ring]');
  if (!ring) return;
  const fill = ring.querySelector('[data-ring-fill]');
  const pct = ring.querySelector('[data-ring-pct]');
  window.addEventListener('cl:status', (e) => {
    const steps = (e.detail.steps ?? []).filter(s => s.state !== 'skipped');
    if (!steps.length) return;
    const done = steps.filter(s => s.state === 'done').length;
    const active = steps.find(s => s.state === 'active')?.fraction ?? 0;
    const value = e.detail.ready ? 100 : Math.floor((done + active) * 100 / steps.length);
    fill.style.strokeDasharray = `${value} 100`;
    pct.textContent = `${value}%`;
  });
})();
