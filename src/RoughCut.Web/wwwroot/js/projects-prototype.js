// PROTOTYPE (throwaway): arrow keys switch variants, and the import sheet or row opens, on /preview/projects?variant=A|B|C.
(() => {
  document.addEventListener('keydown', (event) => {
    if (event.altKey || event.ctrlKey || event.metaKey || document.querySelector('dialog[open]')) return;
    if (event.target.closest('input, textarea, select, [contenteditable]')) return;
    const selector = { ArrowLeft: '[data-proto-prev]', ArrowRight: '[data-proto-next]' }[event.key];
    const link = selector && document.querySelector(selector);
    if (!link) return;
    event.preventDefault();
    location.replace(link.href);
  });

  const sheet = document.getElementById('import-sheet');
  sheet?.addEventListener('click', (event) => {
    if (event.target === sheet) sheet.close();
  });

  document.addEventListener('click', (event) => {
    if (event.target.closest('[data-sheet-open]') && sheet) {
      sheet.showModal();
      sheet.querySelector('input[name=Title]').focus();
    }
    if (event.target.closest('[data-import-open]')) {
      const row = document.getElementById('import-row');
      row.open = true;
      row.scrollIntoView({ block: 'nearest' });
      row.querySelector('input[name=Title]').focus();
    }
  });
})();
