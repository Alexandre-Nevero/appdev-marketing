// Projects dashboard: filter tabs, title search (a linear search over the cards), and live progress on cards that are still processing.
(() => {
  const tabs = document.querySelector('[data-pj-tabs]');
  const search = document.querySelector('[data-pj-search]');
  const rows = [...document.querySelectorAll('#project-list > li')];
  const none = document.querySelector('[data-pj-none]');
  let filter = 'all';

  function apply() {
    const q = (search?.value ?? '').trim().toLowerCase();
    let shown = 0;
    for (const row of rows) {
      const hit = (filter === 'all' || row.dataset.status === filter) && (!q || row.dataset.title.includes(q));
      row.hidden = !hit;
      if (hit) shown++;
    }
    if (none) none.hidden = shown > 0;
  }
  function pick(button) {
    filter = button.dataset.pjFilter;
    for (const b of tabs.querySelectorAll('[data-pj-filter]')) b.setAttribute('aria-pressed', String(b === button));
  }
  tabs?.addEventListener('click', (e) => {
    const button = e.target.closest('[data-pj-filter]');
    if (!button) return;
    pick(button);
    apply();
  });
  search?.addEventListener('input', apply);

  // Sorting loads the page again, so a sort link carries the current tab and search along in its #fragment.
  document.querySelector('[data-pj-sort]')?.addEventListener('click', (e) => {
    const link = e.target.closest('a');
    if (link) link.hash = new URLSearchParams({ show: filter, q: search?.value ?? '' }).toString();
  });
  const carried = new URLSearchParams(location.hash.slice(1));
  const tab = [...(tabs?.querySelectorAll('[data-pj-filter]') ?? [])].find((b) => b.dataset.pjFilter === carried.get('show'));
  if (tab) pick(tab);
  if (search && carried.get('q')) search.value = carried.get('q');
  if (tab || carried.get('q')) apply();

  // Rename in a card's menu: opening it puts the cursor in the title, ready to type over.
  for (const rename of document.querySelectorAll('.pc-rename')) {
    rename.addEventListener('toggle', () => {
      if (!rename.open) return;
      const input = rename.querySelector('[data-pj-rename]');
      input?.focus();
      input?.select();
    });
  }
  document.addEventListener('keydown', (e) => {
    if (e.key === '/' && search && document.activeElement?.tagName !== 'INPUT') { e.preventDefault(); search.focus(); }
  });

  // Cards still processing ask for their status; when one finishes (or fails) the page reloads to show it.
  const library = document.querySelector('[data-poll-projects]');
  const ids = (library?.dataset.pollProjects ?? '').split(',').filter(Boolean);
  if (ids.length === 0) return;
  const seen = new Map();
  const tick = async () => {
    for (const id of ids) {
      try {
        const response = await fetch(`/Projects/${id}/Status`, { headers: { Accept: 'application/json' }, cache: 'no-store' });
        if (!response.ok) continue;
        const data = await response.json();
        if (data.done) { location.reload(); return; }
        const card = document.querySelector(`[data-project="${id}"]`);
        const active = data.steps.find((s) => s.state === 'active');
        if (card && active) {
          card.querySelector('.badge').textContent = active.label;
          const step = card.querySelector('.pc-status .faint');
          if (step) step.textContent = `Step ${data.steps.indexOf(active) + 1} of ${data.steps.length}`;
          const barEl = card.querySelector('.pc-progress .bar');
          if (barEl) {
            if (active.fraction == null) barEl.dataset.indeterminate = 'true';
            else { barEl.dataset.indeterminate = 'false'; barEl.querySelector('i').style.inlineSize = `${Math.round(active.fraction * 100)}%`; }
          }
        }
        seen.set(id, data.state);
      } catch { /* try again next tick */ }
    }
    setTimeout(tick, 2500);
  };
  setTimeout(tick, 2500);
})();
