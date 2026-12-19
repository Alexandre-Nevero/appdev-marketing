// Shared behaviour for every Cutlist page: popover menus, the format help link, copy buttons, live status polling.
(() => {
  // Menus are <details class="menu">: one open at a time; Escape or a click elsewhere closes them.
  const menus = () => [...document.querySelectorAll('details.menu[open]')];
  document.addEventListener('click', (e) => {
    for (const menu of menus()) if (!menu.contains(e.target)) menu.open = false;
  });
  document.addEventListener('toggle', (e) => {
    if (!e.target.matches?.('details.menu') || !e.target.open) return;
    for (const menu of menus()) if (menu !== e.target) menu.open = false;
  }, true);
  document.addEventListener('keydown', (e) => {
    if (e.key !== 'Escape') return;
    const open = menus().at(-1);
    if (open) { open.open = false; open.querySelector('summary')?.focus(); }
  });

  for (const link of document.querySelectorAll('a[href="#video-format"]')) {
    link.addEventListener('click', () => { const help = document.getElementById('video-format'); if (help) help.open = true; });
  }

  for (const button of document.querySelectorAll('[data-copy-command]')) {
    if (!navigator.clipboard?.writeText) continue;
    button.hidden = false;
    button.addEventListener('click', async () => {
      const status = document.querySelector('[data-copy-status]');
      try {
        await navigator.clipboard.writeText(button.parentElement.querySelector('code').textContent.trim());
        if (status) status.textContent = 'Command copied.';
      } catch {
        if (status) status.textContent = 'Could not copy. Select the command and copy it manually.';
      }
    });
  }

  // [data-poll="url"]: while something runs on the server, ask again every few seconds and reload the page when its
  // state changes (the server renders the truth; the page never guesses progress).
  for (const el of document.querySelectorAll('[data-poll]')) {
    const url = el.dataset.poll;
    if (!url) continue;   // Razor writes data-* attributes even when empty
    let last = el.dataset.pollState ?? '';
    const tick = async () => {
      try {
        const response = await fetch(url, { headers: { Accept: 'application/json' }, cache: 'no-store' });
        if (response.ok) {
          const data = await response.json();
          window.dispatchEvent(new CustomEvent('cl:status', { detail: data }));
          const state = data.state ?? '';
          if (state !== last) { last = state; if (data.reload !== false) { location.reload(); return; } }
          if (data.done) return;
        }
      } catch { /* offline for a moment: try again */ }
      setTimeout(tick, Number(el.dataset.pollEvery ?? 2000));
    };
    setTimeout(tick, Number(el.dataset.pollEvery ?? 2000));
  }
})();
