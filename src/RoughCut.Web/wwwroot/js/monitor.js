(() => {
  // Auto-upgrade any bare .review-player or .d5-screen (e.g. before Razor Hot Reload rebuilds)
  // into the full D5 field-monitor player structure.
  for (const bare of document.querySelectorAll('.review-player:not([data-monitor-player]):not([data-demo-player]), .d5-screen:not([data-monitor-player])')) {
    const vid = bare.querySelector('video');
    if (!vid) continue;
    bare.classList.add('review-player', 'd5-monitor');
    bare.dataset.monitorPlayer = '';
    vid.dataset.playerVideo = '';

    const caption = bare.querySelector('.player-caption, .d5-hud');
    const titleEl = caption?.querySelector('[data-playing], [data-cut-label], strong, b');
    const sourceMs = Number(bare.closest('[data-source-ms]')?.dataset.sourceMs) || 0;
    if (sourceMs > 0) bare.dataset.durationMs = String(sourceMs);

    const screen = document.createElement('div');
    screen.className = 'd5-monitor-screen';
    vid.parentNode.insertBefore(screen, vid);
    screen.appendChild(vid);

    const overlay = document.createElement('button');
    overlay.className = 'd5-monitor-overlay';
    overlay.type = 'button';
    overlay.setAttribute('aria-label', 'Play video');
    overlay.dataset.playerOverlay = '';
    overlay.innerHTML = '<span class="d5-monitor-reticle" aria-hidden="true"><svg class="icon" viewBox="0 0 256 256"><use href="/icons/icons.svg#play"></use></svg></span>';
    screen.appendChild(overlay);

    const deck = document.createElement('div');
    deck.className = 'd5-monitor-deck';
    deck.dataset.playerDeck = '';
    deck.innerHTML = `
      <div class="d5-monitor-scrub-wrap">
        <div class="d5-monitor-track" aria-hidden="true"><span class="d5-monitor-fill" data-player-fill></span></div>
        <input class="d5-monitor-range" type="range" min="0" max="${sourceMs || 1000}" step="100" value="0" aria-label="Seek video" data-player-seek>
      </div>
      <div class="d5-monitor-controls">
        <button class="d5-mon-key" type="button" aria-label="Play" aria-pressed="false" data-player-toggle>
          <svg class="icon" aria-hidden="true" data-icon-play><use href="/icons/icons.svg#play"></use></svg>
          <svg class="icon" aria-hidden="true" data-icon-pause hidden><use href="/icons/icons.svg#pause"></use></svg>
        </button>
        <div class="d5-monitor-readout" aria-live="off">
          <span class="d5-monitor-tc" data-player-current>00:00.0</span>
          <span class="d5-monitor-sep" aria-hidden="true">/</span>
          <span class="d5-monitor-tc d5-monitor-tc-total" data-player-total>00:00.0</span>
        </div>
        <div class="d5-monitor-util">
          <button class="d5-mon-key d5-mon-key-quiet" type="button" aria-label="Mute" aria-pressed="false" data-player-mute>
            <svg class="icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" data-icon-vol><path d="M11 5L6 9H3v6h3l5 4V5z"/><path d="M15.5 8.5a5 5 0 0 1 0 7"/><path d="M18.5 6a8.5 8.5 0 0 1 0 12"/></svg>
            <svg class="icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" data-icon-muted hidden><path d="M11 5L6 9H3v6h3l5 4V5z"/><path d="M22 9l-6 6"/><path d="M16 9l6 6"/></svg>
          </button>
          <button class="d5-mon-key d5-mon-key-quiet" type="button" aria-label="Fullscreen" data-player-fs>
            <svg class="icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M8 3H4v4"/><path d="M16 3h4v4"/><path d="M8 21H4v-4"/><path d="M16 21h4v-4"/></svg>
          </button>
        </div>
      </div>`;
    screen.after(deck);

    const foot = document.createElement('div');
    foot.className = 'player-caption d5-monitor-foot';
    const status = document.createElement('span');
    status.className = 'd5-monitor-status';
    status.innerHTML = '<span class="led" data-on="green" data-player-led aria-hidden="true"></span>';
    if (titleEl) status.appendChild(titleEl);
    else status.insertAdjacentHTML('beforeend', '<strong>Preview</strong>');
    const meta = document.createElement('span');
    meta.className = 'd5-monitor-meta';
    meta.dataset.playerFallbackTime = '';
    meta.textContent = '30 fps · MP4';
    foot.append(status, meta);
    if (caption) caption.replaceWith(foot);
    else deck.after(foot);
  }

  const players = [...document.querySelectorAll('[data-monitor-player], [data-demo-player]')];
  if (!players.length) return;

  function formatMs(ms) {
    const clamped = Math.max(0, Math.round(ms));
    const tenths = Math.floor(clamped / 100);
    const totalSeconds = Math.floor(tenths / 10);
    const minutes = Math.floor(totalSeconds / 60);
    const seconds = totalSeconds % 60;
    const t = tenths % 10;
    return `${String(minutes).padStart(2, '0')}:${String(seconds).padStart(2, '0')}.${t}`;
  }

  for (const root of players) {
    const video = root.querySelector('[data-player-video]');
    const deck = root.querySelector('[data-player-deck]');
    const overlay = root.querySelector('[data-player-overlay]');
    const toggleBtn = root.querySelector('[data-player-toggle]');
    const iconPlay = root.querySelector('[data-icon-play]');
    const iconPause = root.querySelector('[data-icon-pause]');
    const muteBtn = root.querySelector('[data-player-mute]');
    const iconVol = root.querySelector('[data-icon-vol]');
    const iconMuted = root.querySelector('[data-icon-muted]');
    const fsBtn = root.querySelector('[data-player-fs]');
    const seek = root.querySelector('[data-player-seek]');
    const fill = root.querySelector('[data-player-fill]');
    const currentEl = root.querySelector('[data-player-current]');
    const totalEl = root.querySelector('[data-player-total]');
    const stateEl = root.querySelector('[data-player-state]');
    const ledEl = root.querySelector('[data-player-led]');
    const fallbackTimeEl = root.querySelector('[data-player-fallback-time]');

    if (!video || !deck || !toggleBtn || !seek) continue;

    // Ensure sample videos always show a crisp poster frame before playback.
    if (!video.poster && (video.currentSrc || video.getAttribute('src') || '').includes('/media/sample/')) {
      video.poster = '/media/sample/sample.jpg';
    }

    // Progressively replace native browser chrome with the D5 transport deck.
    video.controls = false;
    root.dataset.enhanced = 'true';
    deck.hidden = false;
    if (overlay) overlay.hidden = false;
    if (fallbackTimeEl) fallbackTimeEl.textContent = fallbackTimeEl.dataset.enhancedLabel || '30 fps · MP4';

    const fallbackDurationMs = Number(root.dataset.durationMs) || 0;
    let scrubbing = false;

    function durationMs() {
      if (Number.isFinite(video.duration) && video.duration > 0) {
        return Math.round(video.duration * 1000);
      }
      return fallbackDurationMs;
    }

    function syncTime(msOverride) {
      const dur = durationMs();
      const cur = typeof msOverride === 'number' ? msOverride : Math.round((video.currentTime || 0) * 1000);
      const ratio = dur > 0 ? Math.min(1, Math.max(0, cur / dur)) : 0;

      if (seek.max !== String(dur) && dur > 0) seek.max = String(dur);
      if (!scrubbing) seek.value = String(cur);
      if (fill) fill.style.transform = `scaleX(${ratio})`;

      const curText = formatMs(cur);
      const totalText = formatMs(dur);
      if (currentEl) currentEl.textContent = curText;
      if (totalEl) totalEl.textContent = totalText;
      seek.setAttribute('aria-valuetext', `${curText} of ${totalText}`);
    }

    function syncPlayback() {
      const playing = !video.paused && !video.ended;
      root.dataset.playing = String(playing);
      toggleBtn.setAttribute('aria-pressed', String(playing));
      toggleBtn.setAttribute('aria-label', playing ? 'Pause' : 'Play');
      if (iconPlay) iconPlay.toggleAttribute('hidden', playing);
      if (iconPause) iconPause.toggleAttribute('hidden', !playing);
      if (stateEl) stateEl.textContent = playing ? 'Playing' : (video.currentTime > 0 && !video.ended ? 'Paused' : 'Ready');
      if (ledEl) ledEl.dataset.on = playing ? 'white' : 'green';
    }

    function syncMute() {
      const muted = video.muted || video.volume === 0;
      if (!muteBtn) return;
      muteBtn.setAttribute('aria-pressed', String(muted));
      muteBtn.setAttribute('aria-label', muted ? 'Unmute' : 'Mute');
      if (iconVol) iconVol.toggleAttribute('hidden', muted);
      if (iconMuted) iconMuted.toggleAttribute('hidden', !muted);
    }

    function togglePlay() {
      if (video.dataset.hoverPlaying === 'true') {
        delete video.dataset.hoverPlaying;
        video.dataset.pinned = 'true';
        video.dataset.hoverState = 'pinned';
        if (video.dataset.hoverMuted === 'true') {
          video.muted = false;
          delete video.dataset.hoverMuted;
          syncMute();
        }
        syncPlayback();
        return;
      }
      if (video.paused || video.ended) {
        delete video.dataset.hoverPlaying;
        video.dataset.pinned = 'true';
        const promise = video.play();
        if (promise && typeof promise.catch === 'function') promise.catch(() => {});
      } else {
        delete video.dataset.pinned;
        video.pause();
      }
    }

    toggleBtn.addEventListener('click', togglePlay);
    if (overlay) overlay.addEventListener('click', togglePlay);
    video.addEventListener('click', togglePlay);

    if (muteBtn) {
      muteBtn.addEventListener('click', () => {
        video.muted = !video.muted;
        syncMute();
      });
    }

    if (fsBtn) {
      if (!document.fullscreenEnabled && !video.webkitSupportsFullscreen) {
        fsBtn.hidden = true;
      } else {
        fsBtn.addEventListener('click', () => {
          if (document.fullscreenElement) {
            document.exitFullscreen().catch(() => {});
          } else if (root.requestFullscreen) {
            root.requestFullscreen().catch(() => {});
          } else if (video.webkitEnterFullscreen) {
            video.webkitEnterFullscreen();
          }
        });
      }
    }

    seek.addEventListener('input', () => {
      scrubbing = true;
      const ms = Number(seek.value) || 0;
      syncTime(ms);
    });

    seek.addEventListener('change', () => {
      const ms = Number(seek.value) || 0;
      video.currentTime = ms / 1000;
      scrubbing = false;
      syncTime(ms);
    });

    root.addEventListener('keydown', (event) => {
      if (event.target === seek && (event.key === 'ArrowLeft' || event.key === 'ArrowRight')) return;
      if (event.key === ' ' || event.key === 'k' || event.key === 'K') {
        if (event.target.tagName === 'BUTTON' && event.key === ' ') return;
        event.preventDefault();
        togglePlay();
      } else if (event.key === 'ArrowLeft') {
        event.preventDefault();
        video.currentTime = Math.max(0, video.currentTime - 5);
      } else if (event.key === 'ArrowRight') {
        event.preventDefault();
        video.currentTime = Math.min(durationMs() / 1000, video.currentTime + 5);
      } else if (event.key === 'm' || event.key === 'M') {
        event.preventDefault();
        video.muted = !video.muted;
        syncMute();
      } else if (event.key === 'f' || event.key === 'F') {
        if (fsBtn && !fsBtn.hidden) {
          event.preventDefault();
          fsBtn.click();
        }
      }
    });

    video.addEventListener('error', () => {
      console.warn("[monitor] media failed:", video.currentSrc || video.getAttribute("src"), video.error?.message || video.error?.code || "load error");
      video.dataset.mediaError = "true";
    });
    video.addEventListener('loadedmetadata', () => syncTime());
    video.addEventListener('durationchange', () => syncTime());
    video.addEventListener('timeupdate', () => { if (!scrubbing) syncTime(); });
    video.addEventListener('play', syncPlayback);
    video.addEventListener('pause', syncPlayback);
    video.addEventListener('ended', () => { syncPlayback(); syncTime(); });
    video.addEventListener('volumechange', syncMute);

    const cues = [...document.querySelectorAll('[data-seek-ms]')];
    for (const cue of cues) {
      cue.addEventListener('click', () => {
        const ms = Number(cue.dataset.seekMs) || 0;
        video.currentTime = ms / 1000;
        syncTime(ms);
        for (const other of cues) other.dataset.active = String(other === cue);
        delete video.dataset.hoverPlaying;
        video.dataset.pinned = 'true';
        const promise = video.play();
        if (promise && typeof promise.catch === 'function') promise.catch(() => {});
      });
    }

    syncTime(0);
    syncPlayback();
    syncMute();
  }
})();
