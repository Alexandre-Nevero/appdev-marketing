// Small screens show one Projects pane at a time, switched from the bottom tab bar.
// The bar follows the WAI-ARIA tabs pattern: arrow keys, Home and End move between tabs.
// Without this script every pane stays visible and the page scrolls.
(() => {
  const workspace = document.querySelector('[data-start-pane]');
  if (!workspace) return;
  const tabs = [...workspace.querySelectorAll('[role="tab"]')];
  const compact = matchMedia('(max-width: 760px), (max-height: 500px) and (pointer: coarse)');

  function show(pane) {
    workspace.dataset.pane = pane;
    for (const tab of tabs) {
      const selected = tab.dataset.paneTo === pane;
      tab.setAttribute('aria-selected', String(selected));
      tab.tabIndex = selected ? 0 : -1;
    }
  }

  // The panes are tab panels only while the tab bar is showing.
  function syncRoles() {
    for (const tab of tabs) {
      const panel = document.getElementById(tab.getAttribute('aria-controls'));
      if (compact.matches) panel.setAttribute('role', 'tabpanel');
      else panel.removeAttribute('role');
    }
  }

  for (const tab of tabs) {
    tab.addEventListener('click', () => {
      show(tab.dataset.paneTo);
      document.getElementById(`${tab.dataset.paneTo}-heading`).focus();
    });

    tab.addEventListener('keydown', (event) => {
      const i = tabs.indexOf(tab);
      const next = {
        ArrowRight: tabs[(i + 1) % tabs.length],
        ArrowLeft: tabs[(i - 1 + tabs.length) % tabs.length],
        Home: tabs[0],
        End: tabs[tabs.length - 1],
      }[event.key];
      if (!next) return;
      event.preventDefault();
      show(next.dataset.paneTo);
      next.focus();
    });
  }

  compact.addEventListener('change', syncRoles);
  syncRoles();
  show(workspace.dataset.startPane);
})();
