// Mockup only: decisions are never saved. D4 passes sample choices between screens in the URL.
(() => {
  const all = (selector) => [...document.querySelectorAll(selector)];
  const timeline = document.querySelector('[data-view-host]');
  const ranges = timeline ? [...timeline.querySelectorAll('.blk')].map((el) => ({
    el,
    start: Number(el.dataset.start),
    length: Number(el.dataset.length),
  })) : [];
  const draft = all('[data-cuts]');
  const draftLink = document.querySelector('[data-draft-link]');
  const holdHost = document.querySelector('[data-hold-host]');
  const sourceDuration = 552;
  const sourceRail = holdHost?.querySelector('.source-rail');
  const sourcePosition = sourceRail?.querySelector('[data-source-position]');
  const sourceVideo = holdHost?.querySelector('[data-source-video]');
  const sourcePlay = holdHost?.querySelector('[data-source-play]');
  const scrubber = sourceRail?.querySelector('.source-scrub');
  const wideReview = sourceVideo && matchMedia('(min-width: 1200px) and (min-height: 501px)');
  const reviewNav = holdHost?.querySelector('.review-nav');
  const compactReview = reviewNav && matchMedia('(max-width: 760px), (max-height: 500px) and (pointer: coarse)');
  let selection = ranges.findLast(({ el }) => el.getAttribute('aria-current') === 'true');
  let holdKey;
  let previewTime = selection?.start ?? 0;
  let shownTime = previewTime;
  let positionOnTimeline;
  let beforeHold;

  function timecode(seconds) {
    const tenths = Math.round(seconds * 10);
    return `${String(Math.floor(tenths / 600)).padStart(2, '0')}:${String(tenths % 600).padStart(3, '0').replace(/.$/, '.$&')}`;
  }

  function paintPosition(time) {
    shownTime = time;
    const position = timecode(time);
    holdHost.querySelector('[data-position]').textContent = position;
    sourceRail.style.setProperty('--source-at', `${time / sourceDuration * 100}%`);
    sourcePosition.textContent = position;
    scrubber.value = time;
    scrubber.setAttribute('aria-valuetext', position);
    if (positionOnTimeline) {
      timeline.querySelector('.playhead').style.setProperty('--a', positionOnTimeline(time));
    }
  }

  function seekSource(time) {
    previewTime = Math.max(0, Math.min(Number(scrubber.max), time));
    if (wideReview.matches && sourceVideo.hasAttribute('src')) {
      sourceVideo.pause();
      const target = Math.round(previewTime * 10) / 10;
      if (sourceVideo.currentTime !== target) sourceVideo.currentTime = target;
      if (sourceVideo.readyState >= 2) return;
    }
    paintPosition(Math.round(previewTime * 10) / 10);
  }

  function refreshTimeline() {
    if (!timeline) return;
    const cuts = ranges.filter(({ el: { dataset: { state, part } } }) =>
      state === 'removed' || (state === 'use-a' && part === 'b') || (state === 'use-b' && part === 'a'));
    const duration = sourceDuration - cuts.reduce((sum, cut) => sum + cut.length, 0);
    const planned = timeline.dataset.viewMode === 'planned';
    const rulerDuration = planned ? duration : sourceDuration;
    const at = (time) => planned ? time - cuts.reduce((sum, cut) =>
      sum + Math.min(cut.length, Math.max(0, time - cut.start)), 0) : time;
    const percent = (time) => `${time / rulerDuration * 100}%`;
    timeline.querySelectorAll('.tick').forEach((el, i) => el.style.setProperty('--a', percent(i * 60)));
    timeline.querySelectorAll('.section').forEach((el) => {
      const start = at(Number(el.dataset.start));
      const end = at(Number(el.dataset.end));
      el.style.setProperty('--a', percent(start));
      el.style.setProperty('--w', percent(end - start));
    });
    ranges.forEach(({ el, start, length }) => {
      el.style.setProperty('--a', percent(at(start)));
      el.style.setProperty('--w', percent(at(start + length) - at(start)));
    });
    const output = timeline.querySelector('[data-runtime]');
    if (output) output.textContent = timecode(duration);
    if (selection) {
      positionOnTimeline = (time) => percent(at(time));
      paintPosition(shownTime);
    }
  }

  function paintTake() {
    const id = selection.el.dataset.id;
    const other = ranges.find((range) => range !== selection && range.el.dataset.id === id);
    if (!other) return;
    const current = beforeHold === undefined ? selection : other;
    holdHost.querySelector(`[data-detail="${id}"] [data-preview-take]`).textContent = current.el.dataset.takeNumber;
    holdHost.querySelector(`[data-detail="${id}"] [data-compare-take]`).textContent = other.el.dataset.takeNumber;
  }

  function hold(active) {
    if (!active) holdKey = undefined;
    if (!holdHost || active === (beforeHold !== undefined)) return;
    const other = ranges.find((range) => range !== selection && range.el.dataset.id === selection.el.dataset.id);
    if (!other) return;
    const next = active ? other.start : beforeHold;
    beforeHold = active ? previewTime : undefined;
    holdHost.dataset.holding = String(active);
    paintTake();
    seekSource(next);
  }

  function refresh() {
    const ids = [...new Set(all('[data-id][data-state]').map((el) => el.dataset.id))];
    const open = ids.filter((id) => document.querySelector(`[data-id="${id}"]`).dataset.state === 'pending').length;
    all('[data-count="pending"]').forEach((el) => {
      el.textContent = String(open);
      el.dataset.zero = String(open === 0);
    });
    all('[data-when="open"]').forEach((el) => { el.hidden = open === 0; });
    all('[data-when="done"]').forEach((el) => { el.hidden = open !== 0; });
    if (draftLink && open === 0) {
      const url = new URL(draftLink.href);
      draft.forEach(({ dataset: { id, state } }) => url.searchParams.set(id, state));
      draftLink.href = url.href;
    }
    refreshTimeline();
  }

  function showReviewPane(pane) {
    holdHost.dataset.reviewPane = pane;
    for (const tab of reviewNav.querySelectorAll('[role="tab"]')) {
      const selected = tab.dataset.reviewTo === (pane === 'evidence' ? 'decisions' : pane);
      tab.setAttribute('aria-selected', String(selected));
      tab.tabIndex = selected ? 0 : -1;
    }
    if (holdHost.dataset.holding === 'true') hold(false);
  }

  function select(id, source) {
    all('[data-select]').forEach((el) => el.setAttribute('aria-current', String(el.dataset.select === id)));
    all('[data-detail]').forEach((el) => { el.hidden = el.dataset.detail !== id; });
    if (holdHost) {
      hold(false);
      const candidates = ranges.filter(({ el }) => el.dataset.id === id);
      selection = candidates.find(({ el }) => el === source) ?? candidates.at(-1);
      if (source && compactReview?.matches) {
        showReviewPane('evidence');
        const detail = document.getElementById(`decision-${id}`);
        detail.parentElement.scrollTop = 0;
        detail.querySelector('h2').focus({ preventScroll: true });
      }
      paintTake();
      seekSource(selection.start);
    }
  }

  function setState(id, state) {
    all(`[data-id="${id}"]`).forEach((el) => { el.dataset.state = state; });
    all(`[data-set][data-for="${id}"][aria-pressed]`).forEach((el) => {
      el.setAttribute('aria-pressed', String(el.dataset.set === state));
    });
    all(`[data-state-word][data-for="${id}"]`).forEach((el) => {
      el.textContent = el.getAttribute(`data-word-${state}`) ?? state;
    });
    all(`[data-said][data-for="${id}"]`).forEach((el) => {
      el.textContent = el.getAttribute(`data-${state}`) ?? '';
    });
    // Deciding a row also brings up its evidence, so a decision is never made out of sight.
    if (document.querySelector(`[data-select="${id}"]`)) select(id);
    refresh();
  }

  function disarm(button) {
    if (button.dataset.armed !== 'true') return;
    clearTimeout(button.disarmTimer);
    button.dataset.armed = 'false';
    const label = button.querySelector('[data-label]');
    if (label) label.textContent = button.dataset.idle;
  }

  function approve(button) {
    if (button.dataset.armed !== 'true') {
      const label = button.querySelector('[data-label]');
      if (label) {
        button.dataset.idle = label.textContent;
        label.textContent = button.dataset.confirm;
      }
      button.dataset.armed = 'true';
      button.disarmTimer = setTimeout(() => disarm(button), 5000);
      return;
    }
    clearTimeout(button.disarmTimer);
    document.documentElement.dataset.approved = 'true';
    all('[data-plan-state]').forEach((el) => { el.textContent = 'approved'; });
    all('[data-plan-led]').forEach((el) => el.classList.replace('led-amber', 'led-green'));
    all('[data-before-approve]').forEach((el) => { el.hidden = true; });
    all('[data-after-approve]').forEach((el) => { el.hidden = false; });
    document.querySelector('[data-after-approve][tabindex]')?.focus();
  }

  function say(text, scrollTo) {
    const box = document.querySelector('[data-player-msg]');
    if (box) {
      box.textContent = text;
      box.hidden = false;
    }
    const target = scrollTo && document.getElementById(scrollTo);
    if (target) {
      const instant = matchMedia('(prefers-reduced-motion: reduce)').matches;
      target.scrollIntoView({ behavior: instant ? 'auto' : 'smooth', block: 'center' });
    }
  }

  document.addEventListener('click', (event) => {
    const el = event.target.closest('[data-set], [data-select], [data-approve], [data-play], [data-show-take], [data-view], [data-keep-all], [data-review-to]');
    if (!el) return;
    if (el.dataset.set) setState(el.dataset.for, el.dataset.set);
    else if (el.dataset.select) select(el.dataset.select, el);
    else if (el.hasAttribute('data-approve')) approve(el);
    else if (el.dataset.reviewTo) {
      const pane = el.dataset.reviewTo;
      showReviewPane(pane);
      const focus = el.hasAttribute('data-review-back')
        ? draft.find((item) => item.dataset.id === selection.el.dataset.id)
        : document.getElementById(pane === 'decisions' ? 'decisions-title' : `review-${pane}`);
      focus.focus();
    } else if (el === sourcePlay && wideReview.matches) {
      if (sourceVideo.paused) {
        sourceVideo.play().catch(() => say('The sample video could not play.'));
      } else {
        sourceVideo.pause();
      }
    } else if (el.dataset.play) say(el.dataset.play, el.dataset.scroll);
    else if (el.dataset.showTake) {
      document.querySelector('[data-take]')?.setAttribute('data-take', el.dataset.showTake);
      all('[data-show-take]').forEach((key) => key.setAttribute('aria-pressed', String(key === el)));
    } else if (el.dataset.view) {
      const host = el.closest('[data-view-host]');
      host.dataset.viewMode = el.dataset.view;
      host.querySelectorAll('[data-view]').forEach((key) => key.setAttribute('aria-pressed', String(key === el)));
      refreshTimeline();
    } else if (el.hasAttribute('data-keep-all')) {
      draft.filter((item) => item.dataset.state === 'pending').forEach((item) => setState(item.dataset.id, 'kept'));
      draftLink.focus();
    }
  });

  if (holdHost) {
    holdHost.addEventListener('pointerdown', (event) => {
      const button = event.target.closest('[data-hold]');
      if (!button || event.button !== 0 || !event.isPrimary) return;
      button.setPointerCapture(event.pointerId);
      hold(true);
    });
    holdHost.addEventListener('lostpointercapture', () => hold(false));
    document.addEventListener('keyup', (event) => {
      if (event.code === holdKey) hold(false);
    });
    window.addEventListener('blur', () => hold(false));
  }

  // An armed approval never waits around: it disarms after 5 s, when focus leaves it, or on Escape.
  document.addEventListener('focusout', (event) => {
    if (event.target instanceof Element && event.target.matches('[data-approve]')) disarm(event.target);
  });

  document.addEventListener('keydown', (event) => {
    if (event.key === 'Escape') {
      all('[data-approve]').forEach(disarm);
      hold(false);
      return;
    }
    if (event.altKey || event.ctrlKey || event.metaKey || event.target.closest?.('input, textarea, select')) return;
    const holdButton = all('[data-hold]:not([hidden])').find((button) => button.getClientRects().length);
    if (holdButton && (event.code === 'KeyB' ||
        (event.target === holdButton && (event.key === ' ' || event.key === 'Enter')))) {
      event.preventDefault();
      if (!event.repeat) {
        holdKey = event.code;
        hold(true);
      }
      return;
    }
    const row = event.target.closest?.('[data-nav-list] [data-select]');
    if (row && (event.key === 'ArrowUp' || event.key === 'ArrowDown')) {
      event.preventDefault();
      const next = draft[draft.indexOf(row) + (event.key === 'ArrowUp' ? -1 : 1)];
      if (next) {
        select(next.dataset.select);
        next.focus();
      }
      return;
    }
    const shortcut = all('[data-key]').find((el) => el.dataset.key === event.key && el.offsetParent !== null);
    if (shortcut) {
      event.preventDefault();
      shortcut.click();
    }
  });

  all('[data-said]').forEach((el) => el.setAttribute('aria-live', 'polite'));
  const returning = new URLSearchParams(location.search);
  draft.forEach(({ dataset: { id } }) => {
    const state = returning.get(id);
    if (all(`[data-for="${id}"][data-set]`).some((button) => button.dataset.set === state)) setState(id, state);
  });
  if (sourceRail) {
    sourceRail.style.setProperty('--minor-step', `${15 / sourceDuration * 100}%`);
    for (const mark of sourceRail.querySelectorAll('[data-select]')) {
      const range = ranges.findLast(({ el }) => el.dataset.id === mark.dataset.select);
      mark.style.setProperty('--at', `${range.start / sourceDuration * 100}%`);
    }
    const scrubTo = (time) => {
      hold(false);
      seekSource(time);
    };
    scrubber.addEventListener('input', () => scrubTo(scrubber.valueAsNumber));
    // In wide Review, the wheel moves the source; Alt keeps normal page and panel scrolling.
    holdHost.addEventListener('wheel', (event) => {
      const mode = event.deltaMode;
      if (!wideReview.matches || event.altKey || event.ctrlKey ||
          Math.abs(event.deltaY) <= Math.abs(event.deltaX)) return;
      event.preventDefault();
      const pixels = event.deltaY * (mode === 1 ? 16 : mode === 2 ? sourceRail.clientHeight : 1);
      const origin = sourceVideo.paused ? previewTime : sourceVideo.currentTime;
      scrubTo(origin + pixels / 30);
    }, { passive: false });

    const paintFrame = (time) => {
      if (!wideReview.matches || sourceVideo.seeking) return;
      if (!sourceVideo.paused) previewTime = time;
      paintPosition(time);
    };
    if (sourceVideo.requestVideoFrameCallback) {
      const frame = (_, { mediaTime }) => {
        paintFrame(mediaTime);
        sourceVideo.requestVideoFrameCallback(frame);
      };
      sourceVideo.requestVideoFrameCallback(frame);
    } else {
      sourceVideo.addEventListener('timeupdate', () => paintFrame(sourceVideo.currentTime));
    }
    sourceVideo.addEventListener('seeked', () => paintFrame(sourceVideo.currentTime));
    for (const event of ['play', 'pause', 'ended']) {
      sourceVideo.addEventListener(event, () => {
        const paused = sourceVideo.paused;
        sourcePlay.setAttribute('aria-label', paused ? 'Play' : 'Pause');
        sourcePlay.querySelector('use').setAttribute('href', `/sandbox/icons.svg#ph-${paused ? 'play' : 'pause'}`);
      });
    }
    sourceVideo.addEventListener('error', () => say('The sample video failed to load. Reload to try again.'));

    const syncVideo = () => {
      if (!wideReview.matches) {
        sourceVideo.pause();
        return;
      }
      if (!sourceVideo.hasAttribute('src')) sourceVideo.src = sourceVideo.dataset.src;
      seekSource(previewTime);
    };
    wideReview.addEventListener('change', syncVideo);
    syncVideo();
  }
  // Small-screen pane bars follow the WAI-ARIA tabs pattern: arrow keys, Home and End move
  // between tabs and show their pane while focus stays on the tab.
  const compactMedia = '(max-width: 760px), (max-height: 500px) and (pointer: coarse)';
  function onTabKeys(tablist, activate) {
    tablist.addEventListener('keydown', (event) => {
      const tabs = [...tablist.querySelectorAll('[role="tab"]')];
      const i = tabs.indexOf(event.target);
      if (i < 0) return;
      const next = {
        ArrowRight: tabs[(i + 1) % tabs.length],
        ArrowLeft: tabs[(i - 1 + tabs.length) % tabs.length],
        Home: tabs[0],
        End: tabs[tabs.length - 1],
      }[event.key];
      if (!next) return;
      event.preventDefault();
      activate(next);
      next.focus();
    });
  }

  function syncPanelRoles(tabs, on) {
    for (const tab of tabs) {
      const panel = document.getElementById(tab.getAttribute('aria-controls'));
      if (on) panel.setAttribute('role', 'tabpanel');
      else panel.removeAttribute('role');
    }
  }

  if (reviewNav) {
    const reviewTabs = [...reviewNav.querySelectorAll('[role="tab"]')];
    showReviewPane('decisions');
    syncPanelRoles(reviewTabs, compactReview.matches);
    onTabKeys(reviewNav, (tab) => showReviewPane(tab.dataset.reviewTo));
    compactReview.addEventListener('change', () => {
      syncPanelRoles(reviewTabs, compactReview.matches);
      const active = document.activeElement;
      const pane = active.closest('[data-review-surface]')?.dataset.reviewSurface;
      if (compactReview.matches && pane) showReviewPane(pane);
      else if (!compactReview.matches && active.closest('.review-compact')) {
        draft.find((item) => item.dataset.id === selection.el.dataset.id).focus();
      }
    });
  }

  // First and Approve: one pane at a time on small screens; every pane shows on wider ones.
  for (const host of all('[data-panes]')) {
    const tablist = host.querySelector('[role="tablist"]');
    const tabs = [...tablist.querySelectorAll('[role="tab"]')];
    const compact = matchMedia(compactMedia);
    let active = host.dataset.panes;
    const apply = () => {
      host.dataset.pane = active;
      for (const tab of tabs) {
        const selected = tab.dataset.paneTab === active;
        tab.setAttribute('aria-selected', String(selected));
        tab.tabIndex = selected ? 0 : -1;
        document.getElementById(tab.getAttribute('aria-controls')).hidden = compact.matches && !selected;
      }
      syncPanelRoles(tabs, compact.matches);
    };
    const activate = (tab) => {
      active = tab.dataset.paneTab;
      apply();
    };
    tablist.addEventListener('click', (event) => {
      const tab = event.target.closest('[role="tab"]');
      if (tab) activate(tab);
    });
    onTabKeys(tablist, activate);
    compact.addEventListener('change', apply);
    apply();
  }
  refresh();
})();
