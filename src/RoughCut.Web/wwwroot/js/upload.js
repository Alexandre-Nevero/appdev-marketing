// The upload form: choose or drop one video, then name it and confirm permission. With script the file is sent with
// XMLHttpRequest so the page can show real upload progress; without script the form posts normally.
(() => {
  const form = document.querySelector('[data-import-form]');
  if (!form) return;
  const input = form.querySelector('input[type="file"]');
  const title = form.querySelector('[name="Title"]');
  const fields = form.querySelector('[data-import-fields]');
  const label = form.querySelector('[data-file-label]');
  const heading = form.querySelector('[data-file-heading]');
  const name = form.querySelector('[data-file-name]');
  const drop = form.querySelector('[data-drop]');
  const progress = form.querySelector('[data-upload-progress]');
  const bar = form.querySelector('[data-upload-bar]');
  const pct = form.querySelector('[data-upload-pct]');
  const stage = form.querySelector('[data-upload-label]');
  const submit = form.querySelector('[data-upload-submit]');
  const cancel = form.querySelector('[data-upload-cancel]');

  const size = (bytes) => bytes >= 1 << 30 ? `${(bytes / (1 << 30)).toFixed(2)} GiB` : `${Math.max(1, Math.round(bytes / (1 << 20)))} MB`;

  function sync() {
    const file = input.files[0];
    fields.hidden = !file && form.dataset.startOpen !== 'true';
    drop.classList.toggle('has-file', !!file);
    label.textContent = file ? 'Choose another' : 'Choose file';
    heading.textContent = file ? file.name : 'Upload your video';
    name.textContent = file ? `${size(file.size)} · ready to add` : 'Drag and drop or click to browse';
    if (file && !title.value.trim()) title.value = file.name.replace(/\.(mp4|mov)$/i, '');
  }
  sync();
  window.addEventListener('pageshow', sync);
  input.addEventListener('change', () => { sync(); if (input.files.length) title.focus(); });

  // Drag and drop: a dropped file fills the real input, so the form behaves exactly as if it was picked.
  const hasFiles = (e) => [...(e.dataTransfer?.types ?? [])].includes('Files');
  let depth = 0;
  drop.addEventListener('dragenter', (e) => { if (!hasFiles(e)) return; e.preventDefault(); depth++; drop.classList.add('is-over'); });
  drop.addEventListener('dragover', (e) => { if (!hasFiles(e)) return; e.preventDefault(); e.dataTransfer.dropEffect = 'copy'; });
  drop.addEventListener('dragleave', () => { if (--depth <= 0) { depth = 0; drop.classList.remove('is-over'); } });
  drop.addEventListener('drop', (e) => {
    if (!hasFiles(e)) return;
    e.preventDefault();
    depth = 0;
    drop.classList.remove('is-over');
    const file = e.dataTransfer.files[0];
    if (!file) return;
    const box = new DataTransfer();
    box.items.add(file);
    input.files = box.files;
    input.dispatchEvent(new Event('change', { bubbles: true }));
  });
  // The whole drop zone opens the file picker, not only its button.
  drop.addEventListener('click', (e) => { if (!e.target.closest('label, a, button, input')) input.click(); });
  window.addEventListener('dragover', (e) => { if (hasFiles(e)) e.preventDefault(); });
  window.addEventListener('drop', (e) => { if (hasFiles(e) && !drop.contains(e.target)) e.preventDefault(); });

  // Real progress: bytes sent, then "Checking the video" while the server validates (it does not report a percentage).
  let request = null;
  form.addEventListener('submit', (e) => {
    if (!window.XMLHttpRequest || !form.checkValidity()) return;
    e.preventDefault();
    request = new XMLHttpRequest();
    request.open('POST', form.action);
    request.upload.addEventListener('progress', (p) => {
      if (!p.lengthComputable) return;
      const value = Math.round((p.loaded / p.total) * 100);
      bar.style.inlineSize = `${value}%`;
      pct.textContent = `${value}%`;
      if (p.loaded >= p.total) { stage.textContent = 'Checking the video'; pct.textContent = ''; bar.parentElement.dataset.indeterminate = 'true'; }
    });
    request.addEventListener('load', () => {
      // A redirect means the project exists; any other page is the form again with what to fix.
      if (request.responseURL && !request.responseURL.endsWith('/Projects/Import')) { location.href = request.responseURL; return; }
      document.open(); document.write(request.responseText); document.close();
    });
    request.addEventListener('error', () => reset('The upload stopped. Check the connection and try again.'));
    request.addEventListener('abort', () => reset(null));
    progress.hidden = false;
    cancel.hidden = false;
    submit.disabled = true;
    input.disabled = false;
    stage.textContent = 'Uploading';
    request.send(new FormData(form));
  });
  cancel.addEventListener('click', () => request?.abort());
  function reset(message) {
    progress.hidden = true;
    cancel.hidden = true;
    submit.disabled = false;
    bar.parentElement.dataset.indeterminate = 'false';
    bar.style.inlineSize = '0%';
    if (message) stage.textContent = message;
    request = null;
  }
})();
