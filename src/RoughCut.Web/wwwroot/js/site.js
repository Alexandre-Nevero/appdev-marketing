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
      if (file && !title.value.trim()) {
        const stem = file.name.replace(/\.mp4$/i, '');
        title.value = title.maxLength > 0 ? stem.slice(0, title.maxLength) : stem;   // script values skip maxlength
      }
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

  // Hover-to-play (120ms intent delay, audio with muted fallback) + click-to-pin on every video player.
  // Uses a monotonic intent counter per player so rapid hover/leave never races play() against pause().
  const HOVER_DELAY_MS = 120;
  const videos = [...document.querySelectorAll('video:not([data-thumb])')];   // take thumbnails are stills, not players
  const controllers = new Map();

  for (const video of videos) {
    const zone = video.closest('.d5-monitor, .d5r-well, .d5p-player, .d5-screen') || video;
    const isTile = video.hasAttribute('data-tile-video');
    let timer = 0;
    let intent = 0;

    function cancelIntent() {
      intent++;
      if (timer) { clearTimeout(timer); timer = 0; }
    }

    function stopNow(resetTile) {
      cancelIntent();
      const wasHover = video.dataset.hoverPlaying === 'true';
      delete video.dataset.hoverPlaying;
      delete video.dataset.pinned;
      if (!video.paused) video.pause();
      if (video.dataset.hoverMuted === 'true') {
        video.muted = false;
        delete video.dataset.hoverMuted;
      }
      if (resetTile && isTile && video.readyState >= 1) {
        const start = Number(video.dataset.start) / 1000;
        if (Math.abs(video.currentTime - start) > 0.08) video.currentTime = start;
      }
      if (wasHover) video.dataset.hoverState = 'idle';
    }

    controllers.set(video, { stopNow, cancelIntent });
    if (isTile) video.addEventListener('timelinecue', () => stopNow(false));

    async function startHoverPlay(myIntent) {
      if (myIntent !== intent || !video.paused || video.dataset.awaitPlay) return;
      for (const other of videos) {
        if (other !== video) controllers.get(other)?.stopNow(true);
      }
      if (isTile) {
        if (video.readyState < 1) {
          await new Promise((resolve) => video.addEventListener('loadedmetadata', resolve, { once: true }));
          if (myIntent !== intent) return;
        }
        const start = Number(video.dataset.start) / 1000;
        const end = Number(video.dataset.end) / 1000;
        if (!Number.isFinite(video.currentTime) || video.currentTime < start - 0.05 || video.currentTime >= end - 0.08) {
          video.currentTime = start;
        }
      }
      if (myIntent !== intent) return;
      video.dataset.hoverPlaying = 'true';
      video.dataset.hoverState = 'pending';
      delete video.dataset.pinned;
      delete video.dataset.hoverMuted;
      video.muted = false;
      try {
        await video.play();
        if (myIntent !== intent) {
          delete video.dataset.hoverPlaying;
          video.pause();
          return;
        }
        video.dataset.hoverState = 'playing';
      } catch (err) {
        if (myIntent !== intent || err?.name === 'AbortError') return;
        if (err?.name === 'NotAllowedError') {
          video.muted = true;
          video.dataset.hoverMuted = 'true';
          try {
            await video.play();
            if (myIntent !== intent) {
              delete video.dataset.hoverPlaying;
              delete video.dataset.hoverMuted;
              video.muted = false;
              video.pause();
              return;
            }
            video.dataset.hoverState = 'muted';
            return;
          } catch (mutedErr) {
            if (myIntent !== intent || mutedErr?.name === 'AbortError') return;
            video.dataset.hoverState = `error:${mutedErr?.name || 'play'}`;
          }
        } else {
          video.dataset.hoverState = `error:${err?.name || 'play'}`;
        }
        delete video.dataset.hoverPlaying;
        delete video.dataset.hoverMuted;
        video.muted = false;
      }
    }

    function stopHoverPlay() {
      cancelIntent();
      if (video.dataset.hoverPlaying !== 'true') return;
      delete video.dataset.hoverPlaying;
      video.dataset.hoverState = 'idle';
      video.pause();
      if (video.dataset.hoverMuted === 'true') {
        video.muted = false;
        delete video.dataset.hoverMuted;
      }
      if (isTile && video.readyState >= 1) {
        const start = Number(video.dataset.start) / 1000;
        if (Math.abs(video.currentTime - start) > 0.08) video.currentTime = start;
      }
    }

    zone.addEventListener('pointerenter', (event) => {
      if (event.pointerType === 'touch') return;
      cancelIntent();
      const myIntent = intent;
      timer = window.setTimeout(() => {
        timer = 0;
        if (myIntent !== intent || !zone.matches(':hover')) return;
        void startHoverPlay(myIntent);
      }, HOVER_DELAY_MS);
    });

    zone.addEventListener('pointerleave', (event) => {
      if (event.pointerType === 'touch') return;
      stopHoverPlay();
    });

    // Clicking a hover-playing native video (when not enhanced by monitor.js) pins playback with sound.
    if (!isTile) {
      video.addEventListener('click', (event) => {
        if (video.hasAttribute('data-player-video') || video.dataset.hoverPlaying !== 'true') return;
        event.preventDefault();
        delete video.dataset.hoverPlaying;
        video.dataset.pinned = 'true';
        video.dataset.hoverState = 'pinned';
        if (video.dataset.hoverMuted === 'true') {
          video.muted = false;
          delete video.dataset.hoverMuted;
        }
      });
    }

    video.addEventListener('pause', () => {
      if (video.dataset.pinned === 'true') delete video.dataset.pinned;
      if (video.dataset.hoverPlaying !== 'true') video.dataset.hoverState = 'idle';
    });
  }
})();
