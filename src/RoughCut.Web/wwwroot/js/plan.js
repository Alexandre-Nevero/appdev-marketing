// The preview keeps decisions in its URL. Backend controllers supply the real workflow links.
(() => {
  const root = document.querySelector('[data-plan]');
  if (!root) return;
  const video = root.querySelector('[data-video]');
  const status = root.querySelector('[data-playing]');
  const idle = status?.textContent;
  const strip = root.querySelector('[data-strip]');
  const playhead = root.querySelector('[data-playhead]');
  const sourceMs = Number(root.dataset.sourceMs);
  let playing = null;

  function endClip(message = idle) {
    playing?.button.setAttribute('aria-pressed', 'false');
    playing = null;
    if (status) status.textContent = message;
  }

  function updatePlayhead() {
    if (!playhead || !video) return;
    playhead.hidden = strip.dataset.view === 'planned';
    playhead.style.left = `${Math.min(100, video.currentTime * 100000 / sourceMs)}%`;
  }

  if (video) {
    video.addEventListener('pause', () => { if (playing && video.paused) endClip(); });
    video.addEventListener('ended', () => endClip());
    video.addEventListener('timeupdate', () => {
      updatePlayhead();
      if (!playing || video.currentTime * 1000 < playing.end) return;
      if (playing.jump !== null) {
        video.currentTime = playing.jump / 1000;
        playing.end = Math.min(sourceMs, playing.jump + 3000);
        playing.jump = null;
      } else {
        video.pause();
      }
    });
  }

  async function playClip(button) {
    if (!video) return;
    if (playing?.button === button && !video.paused) {
      video.pause();
      return;
    }
    endClip();
    const join = button.hasAttribute('data-play-join');
    const [from, to] = (join ? button.dataset.playJoin : button.dataset.playRange).split('-').map(Number);
    const clip = { button, end: join ? from : to, jump: join ? to : null };
    playing = clip;
    try {
      video.currentTime = (join ? Math.max(0, from - 3000) : from) / 1000;
      await video.play();
      if (playing !== clip) return;
      button.setAttribute('aria-pressed', 'true');
      if (status) status.textContent = button.textContent.trim().replace(/^(Play|Hear) /, 'Playing ');
      const hint = button.closest('article')?.querySelector('[data-first-hint]');
      if (hint) hint.hidden = true;
    } catch {
      if (playing === clip) endClip('Could not play this part. Try the video controls.');
    }
  }

  for (const button of root.querySelectorAll('[data-play-range], [data-play-join]')) {
    button.addEventListener('click', () => { void playClip(button); });
  }
  // Each take or pause tile owns its video: seek to its start, play only its range, one at a time.
  const ownerOf = (element) => element.owner ?? element.closest('figure')?.querySelector('[data-play-media]');
  const tileVideos = [...root.querySelectorAll('[data-tile-video]')];
  const seekTile = (element) => {
    if (element.readyState >= 1) element.currentTime = Number(element.dataset.start) / 1000;
  };
  for (const element of tileVideos) {
    element.addEventListener('loadedmetadata', () => seekTile(element));
    seekTile(element);
    element.addEventListener('click', () => {
      (ownerOf(element) ?? element.closest('[data-detail]')?.querySelector('[data-play-media]'))?.click();
    });
    element.addEventListener('play', () => {
      for (const other of tileVideos) if (other !== element) other.pause();
      video?.pause();
      ownerOf(element)?.setAttribute('aria-pressed', 'true');
    });
    element.addEventListener('timeupdate', () => {
      const owner = ownerOf(element);
      if (owner) {
        const [start, end] = [Number(element.dataset.start), Number(element.dataset.end)];
        owner.style.setProperty('--progress', String(Math.min(1, Math.max(0, (element.currentTime * 1000 - start) / (end - start)))));
      }
      if (element.currentTime * 1000 >= Number(element.dataset.end)) element.pause();
    });
    element.addEventListener('pause', () => {
      ownerOf(element)?.setAttribute('aria-pressed', 'false');
    });
  }
  for (const button of root.querySelectorAll('[data-play-media]')) {
    button.addEventListener('click', async () => {
      const figure = button.closest('figure');
      let element = figure?.querySelector('[data-tile-video]');
      if (!element) {
        // Takes share the card's one stage video: switching takes points it at this take's range.
        element = button.closest('[data-detail]')?.querySelector('[data-stage-video]');
        if (!element || !figure) return;
        if (element.owner !== button) {
          element.owner?.setAttribute('aria-pressed', 'false');
          element.owner?.style.removeProperty('--progress');
          element.pause();
          element.owner = button;
          element.dataset.start = figure.dataset.start;
          element.dataset.end = figure.dataset.end;
        }
      }
      if (element.dataset.hoverPlaying === 'true' && !element.paused) {
        delete element.dataset.hoverPlaying;
        element.dataset.pinned = 'true';
        if (element.dataset.hoverMuted === 'true') {
          element.muted = false;
          delete element.dataset.hoverMuted;
        }
        button.setAttribute('aria-pressed', 'true');
        return;
      }
      if (!element.paused) {
        delete element.dataset.pinned;
        element.pause();
        return;
      }
      for (const other of tileVideos) {
        delete other.dataset.hoverPlaying;
        delete other.dataset.pinned;
        other.pause();
      }
      video?.pause();
      if (element.readyState < 1) {
        await new Promise((resolve) => element.addEventListener('loadedmetadata', resolve, { once: true }));
      }
      element.currentTime = Number(element.dataset.start) / 1000;
      // The press is the gesture that lets the take be heard.
      delete element.dataset.hoverPlaying;
      element.dataset.pinned = 'true';
      element.muted = false;
      try {
        await element.play();
        button.setAttribute('aria-pressed', 'true');
      } catch {
        element.controls = true;
      }
    });
  }
  const viewButtons = root.querySelectorAll('[data-view-set]');
  for (const button of viewButtons) {
    button.addEventListener('click', () => {
      strip.dataset.view = button.dataset.viewSet;
      strip.setAttribute('aria-label', button.dataset.viewSet === 'planned'
        ? 'Planned recording strip: your cut, with the removed parts closed up.'
        : 'Original recording strip: the whole recording, before any cuts.');
      for (const other of viewButtons) other.setAttribute('aria-pressed', String(other === button));
      if (video && video.readyState) updatePlayhead();
    });
  }

  const cards = [...root.querySelectorAll('[data-detail]')];
  if (!cards.length) return;
  const rows = [...root.querySelectorAll('[data-select]')];
  const previous = root.querySelector('[data-previous]');
  const next = root.querySelector('[data-continue]');
  const review = root.querySelector('[data-review-plan]');
  const keepRest = root.querySelector('[data-keep-rest]');
  const pendingCount = root.querySelector('[data-pending-count]');
  let active = cards.findIndex((card) => !card.hidden);
  const pending = (card) => card.dataset.value === 'pending';

  function refreshNavigation() {
    const remaining = cards.filter(pending).length;
    pendingCount.textContent = `${remaining} left`;
    previous.hidden = active === 0;
    next.hidden = remaining === 0 || pending(cards[active]);
    review.hidden = remaining > 0;
    if (keepRest) keepRest.hidden = remaining === 0;
  }

  function storeDecisions() {
    if (root.dataset.live === 'true') return;
    const here = new URL(location.href);
    const plan = new URL(review.href);
    for (const card of cards) {
      const key = `d${card.dataset.detail}`;
      here.searchParams.set(key, card.dataset.value);
      plan.searchParams.set(key, card.dataset.value);
    }
    history.replaceState(history.state, '', here);
    review.href = plan;
  }

  function setDecision(card, value) {
    card.dataset.value = value;
    const takes = card.querySelectorAll('[data-take]');
    for (const button of card.querySelectorAll('[data-decide]')) {
      button.setAttribute('aria-pressed', String(button.dataset.decide === value));
    }
    for (const take of takes) {
      const stays = value === 'kept' || value === `t${take.dataset.take}`;
      take.dataset.fate = stays ? 'stays' : 'out';
      take.querySelector('[data-fate-word]').textContent = stays ? 'Stays' : 'Comes out when you approve';
    }
    const outcome = card.querySelector('[data-outcome]');
    outcome.textContent = JSON.parse(outcome.dataset.says)[value];
    const n = card.dataset.detail;
    for (const piece of strip.querySelectorAll(`[data-piece][data-s="${n}"]`)) {
      piece.dataset.decision = piece.dataset.take ? (value === 'kept' || value === `t${piece.dataset.take}` ? 'kept' : 'removed') : value;
    }
    const row = root.querySelector(`[data-select="${n}"]`);
    if (row) {
      row.dataset.state = value === 'pending' ? 'pending' : value === 'kept' ? 'kept' : 'out';
      row.querySelector('[data-word]').textContent = value === 'kept'
        ? (takes.length ? 'Keeping both' : 'Kept') : value === 'removed' ? 'Removed' : `Using take ${value.slice(1)}`;
    }
  }

  function seekActive() {
    const card = cards[active];
    if (video && video.readyState) {
      video.currentTime = Number(card.dataset.start) / 1000;
    }
    for (const element of card.querySelectorAll('[data-tile-video]')) seekTile(element);
  }

  function select(index, focus = false) {
    if (index !== active) cards[index].classList.add('decision-enter');
    active = index;
    const current = cards[active];
    for (const card of cards) card.hidden = card !== current;
    for (const row of rows) {
      if (row.dataset.select === current.dataset.detail) {
        row.setAttribute('aria-current', 'true');
        // Bring the chip into view inside its own strip only. scrollIntoView would also scroll the page,
        // which on a phone jumps past the video to the queue below it on load.
        const list = row.closest('.d5r-playlist');
        if (list) list.scrollLeft += row.getBoundingClientRect().left - list.getBoundingClientRect().left - 8;
      } else row.removeAttribute('aria-current');
    }
    video?.pause();
    for (const element of tileVideos) element.pause();
    endClip();
    seekActive();
    refreshNavigation();
    if (focus) current.querySelector('h2').focus();
  }

  root.addEventListener('click', (event) => {
    const choice = event.target.closest('[data-decide]');
    const row = event.target.closest('[data-select]');
    const piece = event.target.closest('[data-piece][data-s]');
    if (choice) {
      setDecision(cards[active], choice.dataset.decide);
      storeDecisions();
      refreshNavigation();
    } else if (row) {
      select(cards.findIndex((card) => card.dataset.detail === row.dataset.select), true);
    } else if (piece) {
      const idx = cards.findIndex((card) => card.dataset.detail === piece.dataset.s);
      if (idx >= 0) select(idx, true);
    }
  });
  previous.addEventListener('click', () => select(active - 1, true));
  next.addEventListener('click', () => {
    const after = cards.findIndex((card, i) => i > active && pending(card));
    select(after < 0 ? cards.findIndex(pending) : after, true);
  });
  keepRest?.addEventListener('click', () => {
    for (const card of cards) if (pending(card)) setDecision(card, 'kept');
    storeDecisions();
    refreshNavigation();
    review.focus();
  });
  document.addEventListener('keydown', (event) => {
    if (event.metaKey || event.ctrlKey || event.altKey) return;
    const target = event.target;
    if (target instanceof Element && (target.closest('input, textarea, select, video') || target.isContentEditable)) return;
    const card = cards[active];
    if (!card || card.hidden) return;
    const buttons = [...card.querySelectorAll('.d5r-decide button')];
    const takes = buttons.filter((button) => button.dataset.decide?.startsWith('t')
      || button.value === 'RemoveLaterTake' || button.value === 'RemoveEarlierTake');
    const key = event.key.toLowerCase();
    const playButtons = [...card.querySelectorAll('[data-play-media]')];
    if (key === '1' && playButtons[0]) {
      event.preventDefault();
      playButtons[0].click();
      return;
    }
    if (key === '2' && playButtons[1]) {
      event.preventDefault();
      playButtons[1].click();
      return;
    }
    let button = null;
    if (takes.length) {
      if (key === 'arrowleft') button = takes[0];
      else if (key === 'arrowright') button = takes[1];
      else if (key === 'b') button = buttons.find((candidate) => candidate.dataset.decide === 'kept' || candidate.value === 'Keep');
    } else if (key === 'k') {
      button = buttons.find((candidate) => candidate.dataset.decide === 'kept' || candidate.value === 'Keep');
    } else if (key === 'r') {
      button = buttons.find((candidate) => candidate.dataset.decide === 'removed' || candidate.value === 'Remove');
    }
    if (!button) return;
    event.preventDefault();
    button.click();
  });
  video?.addEventListener('loadedmetadata', seekActive, { once: true });
  select(active);
})();
