(() => {
  document.addEventListener('touchstart', () => {}, { passive: true });

  for (const hint of document.querySelectorAll('[data-first-hint]')) {
    try {
      const key = `cutlist.hint.${hint.dataset.firstHint}`;
      if (localStorage.getItem(key)) continue;
      localStorage.setItem(key, 'seen');
    } catch {
      // Storage can be disabled. The hint is still usable on this visit.
    }
    hint.hidden = false;
  }

  const form = document.querySelector('[data-import-form]');
  if (form) {
    const fileInput = form.querySelector('input[type="file"]');
    const title = form.querySelector('[name="Title"]');
    const fields = form.querySelector('[data-import-fields]');
    const fileLabel = form.querySelector('[data-file-label]');
    const fileName = form.querySelector('[data-file-name]');
    function syncFile() {
      const file = fileInput.files[0];
      fields.hidden = !file && form.dataset.startOpen !== 'true';
      fileLabel.textContent = file ? 'Choose a different video' : 'Choose a video';
      fileName.hidden = !file;
      fileName.textContent = file?.name ?? '';
      if (file && !title.value.trim()) title.value = file.name.replace(/\.mp4$/i, '');
    }
    syncFile();
    window.addEventListener('pageshow', syncFile);
    fileInput.addEventListener('change', () => {
      syncFile();
      if (!fileInput.files.length) return;
      const hint = form.querySelector('[data-first-hint]');
      if (hint) hint.hidden = true;
      title.focus();
    });
  }

  for (const link of document.querySelectorAll('a[href="#video-format"]')) {
    link.addEventListener('click', () => { document.getElementById('video-format').open = true; });
  }
  for (const button of document.querySelectorAll('[data-copy-command]')) {
    if (!navigator.clipboard?.writeText) continue;
    button.hidden = false;
    button.addEventListener('click', async () => {
      const status = document.querySelector('[data-copy-status]');
      try {
        await navigator.clipboard.writeText(button.parentElement.querySelector('code').textContent.trim());
        status.textContent = 'Command copied.';
      } catch {
        status.textContent = 'Could not copy. Select the command and copy it manually.';
      }
    });
  }
  document.querySelector('[data-download]')?.addEventListener('click', (event) => {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    document.querySelector('[data-download-status]').hidden = false;
  });

  const practice = document.querySelector('[data-practice]');
  if (practice) {
    const results = {
      '1': ['09:05.4', 'Take 1 stays. Take 2 would come out when you approve.'],
      '2': ['09:06.2', 'Take 2 stays. Take 1 would come out when you approve.'],
      both: ['09:12.0', 'Both takes stay. Nothing comes out here.'],
    };
    const buttons = [...practice.querySelectorAll('[data-practice-choice]')];
    for (const button of buttons) {
      button.addEventListener('click', () => {
        const choice = button.dataset.practiceChoice;
        for (const other of buttons) other.setAttribute('aria-pressed', String(other === button));
        for (const take of practice.querySelectorAll('[data-practice-take]')) {
          take.dataset.fate = choice === 'both' || choice === take.dataset.practiceTake ? 'stays' : 'out';
        }
        for (const piece of practice.querySelectorAll('[data-practice-piece]')) {
          piece.classList.toggle('piece-out', choice !== 'both' && choice !== piece.dataset.practicePiece);
        }
        const [time, text] = results[choice];
        practice.querySelector('[data-practice-time]').textContent = time;
        practice.querySelector('[data-practice-result]').textContent = text;
      });
    }
  }
})();
