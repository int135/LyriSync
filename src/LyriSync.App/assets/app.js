(() => {
  'use strict';

  const webview = window.chrome && window.chrome.webview;
  const $ = (selector) => document.querySelector(selector);

  const dom = {
    app: $('#app'),

    topbar: $('.topbar'),
    windowMinimize: $('#window-minimize'),
    windowMaximize: $('#window-maximize'),
    windowMaximizeIcon: $('#window-maximize-icon'),
    windowRestoreIcon: $('#window-restore-icon'),
    windowFullscreen: $('#window-fullscreen'),
    windowClose: $('#window-close'),

    sessionPill: $('#session-pill'),
    sessionText: $('#session-text'),
    hotkeyChip: $('#hotkey-chip'),
    hotkeyChipText: $('#hotkey-chip-text'),
    topmostBtn: $('#topmost-btn'),
    settingsBtn: $('#settings-btn'),
    hotkeyBanner: $('#hotkey-banner'),
    hotkeyBannerText: $('#hotkey-banner-text'),
    hotkeyBannerBtn: $('#hotkey-banner-btn'),
    trackTitle: $('#track-title'),
    trackArtist: $('#track-artist'),
    timeElapsed: $('#time-elapsed'),
    timeTotal: $('#time-total'),
    progressFill: $('#progress-fill'),
    progressSlider: $('#progress-slider'),
    progressTrack: $('.progress-track'),
    prevBtn: $('#prev-btn'),
    playBtn: $('#play-btn'),
    nextBtn: $('#next-btn'),
    iconPlay: $('#icon-play'),
    iconPause: $('#icon-pause'),
    lineCounter: $('#line-counter'),
    loopBadge: $('#loop-badge'),
    pauseBadge: $('#pause-badge'),
    pauseBadgeSeconds: $('#pause-badge-seconds'),
    scriptBadge: $('#script-badge'),
    variantBadge: $('#variant-badge'),
    nextLine: $('#next-line'),
    nextLineRow: $('#next-line-row'),
    activeLineWrap: $('.lyric-reading'),
    activeLinePanel: $('#current-line-row'),
    previousLine: $('#previous-line'),
    previousLineRow: $('#previous-line-row'),
    lyricLayoutMode: $('#lyric-layout-mode'),
    lyricRows: $('#lyric-rows'),
    activeLine: $('#active-line'),
    emptyState: $('#empty-state'),
    emptyIcon: $('#empty-icon'),
    emptyTitle: $('#empty-title'),
    emptySub: $('#empty-sub'),
    emptyRetry: $('#empty-retry'),
    countdown: $('#countdown'),
    countdownRing: $('#countdown-ring'),
    countdownNum: $('#countdown-num'),
    countdownTitle: $('#countdown-title'),
    countdownSub: $('#countdown-sub'),
    countdownResume: $('#countdown-resume'),
    wordTimeline: $('#word-timeline'),
    layout: $('.layout'),
    listSide: $('#lyrics-side'),
    listToggle: $('#lyrics-list-toggle'),
    customBackground: $('#custom-background'),
    starEffects: $('#star-effects'),
    timelineVisibility: $('#timeline-visibility'),
    timelineCard: $('#timeline-card'),
    baseColor: $('#lyric-base-color'),
    sungColor: $('#lyric-sung-color'),
    resetColors: $('#reset-colors'),
    lyricFontScale: $('#lyric-font-scale'),
    lyricFontScaleLabel: $('#lyric-font-scale-label'),
    resetFontScale: $('#reset-font-scale'),
    pictureFile: $('#picture-file'),
    choosePicture: $('#choose-picture'),
    clearPicture: $('#clear-picture'),
    pictureOpacity: $('#picture-opacity'),
    pictureOpacityLabel: $('#picture-opacity-label'),
    appearanceStatus: $('#appearance-status'),

    modeStatus: $('#mode-status'),
    loopToggle: $('#loop-toggle'),
    autopauseToggle: $('#autopause-toggle'),
    bilingualToggle: $('#bilingual-toggle'),
    pauseMinus: $('#pause-minus'),
    pausePlus: $('#pause-plus'),
    pauseSeconds: $('#pause-seconds'),
    modeTip: $('#mode-tip'),
    sentenceCount: $('#sentence-count'),
    sentenceList: $('#sentence-list'),
    toastStack: $('#toast-stack'),
    settingsModal: $('#settings-modal'),
    settingsTabs: $('#settings-tabs'),
    settingsBackdrop: $('#settings-backdrop'),
    settingsClose: $('#settings-close'),
    settingsCancel: $('#settings-cancel'),
    settingsSave: $('#settings-save'),
    settingsError: $('#settings-error'),
    capturePrev: $('#capture-prev'),
    captureNext: $('#capture-next'),
    capturePrevBtn: $('#capture-prev-btn'),
    captureNextBtn: $('#capture-next-btn'),
    capturePrevLabel: $('#capture-prev-label'),
    captureNextLabel: $('#capture-next-label'),
  };

  const defaultHotkeys = {
    prev: { label: 'Ctrl + Alt + ←', code: 'ArrowLeft', ctrl: true, alt: true, shift: false, win: false },
    next: { label: 'Ctrl + Alt + →', code: 'ArrowRight', ctrl: true, alt: true, shift: false, win: false },
  };

  const defaultState = {
    connected: false,
    playing: false,
    status: 'none',
    title: '',
    artist: '',
    album: '',
    positionMs: 0,
    positionCapturedAtUtc: null,
    timelineUpdatedAtUtc: null,
    playbackRate: null,
    durationMs: 0,
    trackKey: '',
    lyricsStatus: 'idle',
    lyricsNote: null,
    lyricsSource: '',
    totalSentences: 0,
    activeSentence: -1,
    cursorSentence: -1,
    loopReplayPending: false,
    loopReplayEpoch: 0,
    loopEnabled: false,
    loopSentence: -1,
    autoPauseEnabled: false,
    bilingualEnabled: true,
    lyricsHasSecondary: false,
    lyricsSecondaryLabel: '',
    pauseSeconds: 5,
    countdownActive: false,
    countdownMode: 'none',
    countdownRemainingMs: 0,
    hotkeys: defaultHotkeys,
    hotkeysError: null,
    topmost: false,
    mtcError: '',
    appVersion: '',
  };

  const EMPTY_ICONS = {
    waiting: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 18V5l11-2v13"/><circle cx="6" cy="18" r="3"/><circle cx="17" cy="16" r="3"/></svg>',
    scanning: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M20 12a8 8 0 1 1-2.4-5.7"/><path d="M20 4v5h-5"/></svg>',
    notfound: '<svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="11" cy="11" r="7"/><path d="M20 20l-3.6-3.6"/><path d="M8.6 8.6l4.8 4.8M13.4 8.6l-4.8 4.8"/></svg>',
    prelude: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 6v12l9-6-9-6z"/><path d="M4 7v10"/></svg>',
  };

  const captureKeyNames = {
    ArrowLeft: '←', ArrowRight: '→', ArrowUp: '↑', ArrowDown: '↓',
    Space: 'Space', Enter: 'Enter', Tab: 'Tab', PageUp: 'PgUp', PageDown: 'PgDn',
    Home: 'Home', End: 'End', Insert: 'Insert', Delete: 'Delete',
    Backquote: '`', Minus: '-', Equal: '=', BracketLeft: '[', BracketRight: ']',
    Backslash: '\\', Semicolon: ';', Quote: "'", Comma: ',', Period: '.', Slash: '/',
  };

  let state = { ...defaultState, hotkeys: { ...defaultHotkeys } };
  let lyrics = null;
  let activeRenderKey = null;
  let emptyKind = null;
  let wordEls = new Map();
  let timelineEls = new Map();
  let sentenceRows = [];
  let lastListHighlightKey = null;
  let lastScrolledActive = -2;
  let lastTimelineWord = null;
  let countdownLocal = { active: false, endAt: 0, totalMs: 5000, mode: 'resume' };

  const modal = {
    open: false,
    side: null,
    pending: { prev: null, next: null },
    saving: false,
    saveTimer: null,
  };


  // UI preferences use their own local namespace. No host/media messages.
  const appearanceKey = 'lyrisync.ui.appearance.v1';
  const appearanceDefaults = { base: '#8d8d89', sung: '#a9e0d6', opacity: 28, fontScale: 0.85, lines: 2, stars: false, timeline: true };
  let appearance = { ...appearanceDefaults };
  let pictureUrl = null;
  let pictureRevision = 0;
  let pictureBusy = false;
  let listCollapsed = false;
  let settingsTrigger = null;

  function readAppearance() {
    try {
      const saved = JSON.parse(localStorage.getItem(appearanceKey) || '{}');
      for (const key of ['base', 'sung']) {
        if (typeof saved[key] === 'string' && /^#[0-9a-f]{6}$/i.test(saved[key])) appearance[key] = saved[key];
      }
      if (typeof saved.opacity === 'number' && Number.isFinite(saved.opacity)) {
        appearance.opacity = Math.round(clamp(saved.opacity, 0, 100));
      }
      appearance.stars = saved.stars === true;
      appearance.timeline = saved.timeline !== false;
      if ([1, 2, 3].includes(saved.lines)) appearance.lines = saved.lines;
      if (typeof saved.fontScale === 'number' && Number.isFinite(saved.fontScale)) {
        appearance.fontScale = Math.round(clamp(saved.fontScale, 0.7, 1.2) * 100) / 100;
      }
    } catch { /* Storage is optional. */ }
  }

  function saveAppearance() {
    try { localStorage.setItem(appearanceKey, JSON.stringify(appearance)); }
    catch { setText(dom.appearanceStatus, '外观设置仅在本次打开时生效：无法保存本地偏好。'); }
  }

  function applyAppearance() {
    const style = document.documentElement.style;
    style.setProperty('--lyric-base', appearance.base);
    style.setProperty('--lyric-sung', appearance.sung);
    style.setProperty('--picture-opacity', String(appearance.opacity / 100));
    style.setProperty('--lyric-font-scale', String(appearance.fontScale));
    dom.baseColor.value = appearance.base;
    dom.sungColor.value = appearance.sung;
    dom.pictureOpacity.value = String(appearance.opacity);
    setText(dom.pictureOpacityLabel, appearance.opacity + '%');
    dom.timelineVisibility.checked = appearance.timeline;
    const timelineChanged = dom.timelineCard.classList.contains('hidden') === appearance.timeline;
    dom.timelineCard.classList.toggle('hidden', !appearance.timeline);
    if (timelineChanged) {
      cancelRowMotion();
      measureFocusLayout();
      lastTimelineWord = null;
      if (appearance.timeline && !state.loopReplayPending && visualClock.identity === visualIdentity()) {
        updateWordProgress(visualClock.value);
      }
    }
    dom.starEffects.checked = appearance.stars;
    window.LyriSyncStarfield?.setEnabled(appearance.stars);
    dom.lyricLayoutMode.value = String(appearance.lines);
    if (dom.lyricRows.dataset.lines !== String(appearance.lines)) {
      cancelRowMotion();
      dom.lyricRows.dataset.lines = String(appearance.lines);
      renderPreviousRow(state.activeSentence);
      measureFocusLayout();
    }
    dom.lyricFontScale.value = String(Math.round(appearance.fontScale * 100));
    setText(dom.lyricFontScaleLabel, Math.round(appearance.fontScale * 100) + '%');
  }

  function openPictureDb() {
    return new Promise((resolve, reject) => {
      try {
        const request = indexedDB.open('lyrisync-ui-background-v1', 1);
        request.onupgradeneeded = () => {
          if (!request.result.objectStoreNames.contains('images')) request.result.createObjectStore('images');
        };
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
        request.onblocked = () => reject(new Error('database blocked'));
      } catch (error) { reject(error); }
    });
  }

  async function readPicture() {
    const db = await openPictureDb();
    try {
      return await new Promise((resolve, reject) => {
        const request = db.transaction('images', 'readonly').objectStore('images').get('active');
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
      });
    } finally { db.close(); }
  }

  async function writePicture(blob) {
    const db = await openPictureDb();
    try {
      await new Promise((resolve, reject) => {
        const transaction = db.transaction('images', 'readwrite');
        const store = transaction.objectStore('images');
        if (blob) store.put(blob, 'active');
        else store.delete('active');
        transaction.oncomplete = resolve;
        transaction.onerror = () => reject(transaction.error);
        transaction.onabort = () => reject(transaction.error);
      });
    } finally { db.close(); }
  }

  const validPicture = blob => blob instanceof Blob &&
    blob.size > 0 && blob.size <= 24 * 1024 * 1024 &&
    /^image\/(png|jpeg|webp|gif|bmp|x-ms-bmp)$/i.test(blob.type);

  async function showPicture(blob, revision) {
    if (!validPicture(blob)) throw new Error('invalid image');
    const url = URL.createObjectURL(blob);
    let applied = false;
    try {
      await new Promise((resolve, reject) => {
        const probe = new Image();
        probe.onload = () => probe.naturalWidth && probe.naturalHeight ? resolve() : reject(new Error('empty image'));
        probe.onerror = () => reject(new Error('decode failed'));
        probe.src = url;
      });
      if (revision !== pictureRevision) return false;
      const old = pictureUrl;
      dom.customBackground.src = url;
      pictureUrl = url;
      applied = true;
      if (old) URL.revokeObjectURL(old);
      return true;
    } finally {
      if (!applied) URL.revokeObjectURL(url);
    }
  }

  function setPictureBusy(enabled) {
    pictureBusy = enabled;
    dom.choosePicture.disabled = enabled;
    dom.clearPicture.disabled = enabled;
  }

  async function restorePicture() {
    const revision = pictureRevision;
    try {
      const blob = await readPicture();
      if (revision === pictureRevision && blob && await showPicture(blob, revision)) {
        setText(dom.appearanceStatus, '已恢复本地背景');
      }
    } catch {
      if (revision === pictureRevision) setText(dom.appearanceStatus, '未能恢复本地背景，当前使用黑色底色。');
    }
  }

  async function choosePicture() {
    const file = dom.pictureFile.files && dom.pictureFile.files[0];
    dom.pictureFile.value = '';
    if (!file || pictureBusy) return;
    if (!validPicture(file)) {
      setText(dom.appearanceStatus, '请选择 PNG、JPEG、WebP、GIF 或 BMP 图片，大小不超过 24 MB。');
      return;
    }
    const revision = ++pictureRevision;
    setPictureBusy(true);
    try {
      if (!await showPicture(file, revision)) return;
      try {
        await writePicture(file);
        setText(dom.appearanceStatus, '背景已保存到本机');
      } catch {
        setText(dom.appearanceStatus, '背景已应用，但无法持久化；关闭窗口后可能恢复之前的背景。');
      }
    } catch {
      setText(dom.appearanceStatus, '无法打开这张图片，请选择有效图片。');
    } finally { setPictureBusy(false); }
  }

  async function clearPicture() {
    if (pictureBusy) return;
    ++pictureRevision;
    dom.customBackground.removeAttribute('src');
    if (pictureUrl) URL.revokeObjectURL(pictureUrl);
    pictureUrl = null;
    setPictureBusy(true);
    try {
      await writePicture(null);
      setText(dom.appearanceStatus, '背景已清除，恢复纯黑');
    } catch {
      setText(dom.appearanceStatus, '当前背景已清除，但无法清除已保存的图片。');
    } finally { setPictureBusy(false); }
  }

  function toggleList() {
    listCollapsed = !listCollapsed;
    if (listCollapsed) cancelListScroll();
    dom.layout.classList.toggle('is-list-collapsed', listCollapsed);
    dom.listSide.inert = listCollapsed;
    dom.listSide.setAttribute('aria-hidden', String(listCollapsed));
    dom.listToggle.setAttribute('aria-expanded', String(!listCollapsed));
    dom.listToggle.title = listCollapsed ? '展开歌词列表' : '收起歌词列表';
    dom.listToggle.setAttribute('aria-label', dom.listToggle.title);
    if (!listCollapsed) {
      // Recenter the currently playing row after the side track regains width.
      window.requestAnimationFrame(() => scrollSentenceIntoView(state.activeSentence, { force: true, immediate: true }));
    }
  }

  // ------------------------------------------------------------------ helpers

  function send(message) {
    if (!webview) return;
    noteVisualIntent(message.type);
    webview.postMessage(message);
  }

  function setText(element, text) {
    if (element && element.textContent !== text) element.textContent = text;
  }

  function setClass(element, className, on) {
    element.classList.toggle(className, !!on);
  }

  function formatTime(ms) {
    const total = Math.max(0, Math.floor(ms / 1000));
    const minutes = Math.floor(total / 60);
    const seconds = total % 60;
    return `${minutes}:${String(seconds).padStart(2, '0')}`;
  }

  function formatPreciseTime(ms) {
    const tenths = Math.max(0, Math.floor(ms / 100));
    const minutes = Math.floor(tenths / 600);
    const seconds = Math.floor((tenths % 600) / 10);
    return `${minutes}:${String(seconds).padStart(2, '0')}.${tenths % 10}`;
  }

  function clamp(value, min, max) {
    return Math.min(max, Math.max(min, value));
  }

  function hasReadyLyrics() {
    return !!lyrics && state.lyricsStatus === 'ready' && lyrics.sentences.length > 0;
  }

  function selectedSentenceIndex() {
    if (!hasReadyLyrics()) return -1;
    if (state.loopEnabled && state.loopSentence >= 0) return state.loopSentence;
    if (state.cursorSentence >= 0) return state.cursorSentence;
    return state.activeSentence;
  }

  function isFunctionCode(code) {
    return /^F([1-9]|1[0-9]|2[0-4])$/.test(code || '');
  }

  function isValidCapture(capture) {
    if (!capture || !capture.code) return false;
    return isFunctionCode(capture.code) || capture.ctrl || capture.alt || capture.win;
  }

  function keyLabelForCode(code) {
    if (!code) return '未设置';
    if (captureKeyNames[code]) return captureKeyNames[code];
    if (/^Key[A-Z]$/.test(code)) return code.slice(3);
    if (/^Digit[0-9]$/.test(code)) return code.slice(5);
    if (isFunctionCode(code)) return code;
    if (/^Numpad/.test(code)) return code.replace('Numpad', 'Num');
    return code;
  }

  function formatCapture(capture) {
    if (!capture || !capture.code) return '未设置';
    const parts = [];
    if (capture.ctrl) parts.push('Ctrl');
    if (capture.alt) parts.push('Alt');
    if (capture.shift) parts.push('Shift');
    if (capture.win) parts.push('Win');
    parts.push(keyLabelForCode(capture.code));
    return parts.join(' + ');
  }

  function captureFromState(hotkey) {
    if (!hotkey) return null;
    return {
      code: hotkey.code || '',
      ctrl: !!hotkey.ctrl,
      alt: !!hotkey.alt,
      shift: !!hotkey.shift,
      win: !!hotkey.win,
    };
  }

  function toast(kind, message) {
    const item = document.createElement('div');
    item.className = `toast ${kind || 'info'}`;
    item.textContent = message;
    dom.toastStack.appendChild(item);
    while (dom.toastStack.children.length > 4) dom.toastStack.firstElementChild.remove();
    window.setTimeout(() => {
      item.classList.add('leaving');
      window.setTimeout(() => item.remove(), 260);
    }, 4200);
  }

  // ------------------------------------------------------------------ empty state

  function hideNextRow() {
    dom.nextLineRow.classList.add('hidden');
    dom.nextLine.replaceChildren();
    dom.nextLine.className = 'active-line queued-line';
  }

  function renderQueuedSentence(sentence, compact = null) {
    if (!sentence) {
      hideNextRow();
      return;
    }
    dom.nextLineRow.classList.remove('hidden');
    renderSentenceLine(dom.nextLine, sentence, { interactive: false, compact });
  }

  // The completed sentence is only a reading cue, never another seek target.
  function renderPreviousRow(active) {
    const sentence = appearance.lines === 3 && hasReadyLyrics() && active > 0
      ? lyrics.sentences[active - 1] : null;
    if (sentence) renderSentenceLine(dom.previousLine, sentence, { interactive: false, compact: false });
    else dom.previousLine.replaceChildren();
    dom.previousLineRow.classList.toggle('hidden', !sentence);
  }

  function showEmptyState(kind) {
    const waiting = kind === 'waiting';
    const scanning = kind === 'scanning';
    const notfound = kind === 'notfound';
    const prelude = kind === 'prelude';
    const derived = prelude && lyrics?.variant && lyrics.variant !== 'original';

    const title = waiting
      ? '等待 QQ 音乐播放'
      : scanning
        ? '正在提取逐词歌词…'
        : notfound
          ? '没有找到这首歌的逐词歌词'
          : derived ? '暂无原词' : '前奏';

    let sub;
    if (waiting) {
      sub = '打开 QQ 音乐播放一首歌，我会自动同步歌曲信息与逐词歌词。';
    } else if (scanning) {
      sub = '从 QQ 音乐内存中读取已解密的 QRC 逐词歌词。请确保客户端已显示歌词页或桌面歌词。';
    } else if (notfound) {
      const note = state.lyricsNote ? `${state.lyricsNote} ` : '';
      sub = `${note}请确认 QQ 音乐中已显示这首歌的歌词；需要带行时间或逐词时间的歌词。稍后会自动重试。`;
    } else {
      sub = derived ? '当前只有辅助歌词；等待其第一句，或重新载入原词。' : '准备好，第一句马上开始。';
    }

    if (emptyKind !== kind) {
      dom.emptyIcon.innerHTML = EMPTY_ICONS[kind] || EMPTY_ICONS.waiting;
      dom.emptyIcon.classList.toggle('scanning', scanning);
      emptyKind = kind;
    }
    setText(dom.emptyTitle, title);
    setText(dom.emptySub, sub);
    dom.emptyRetry.classList.toggle('hidden', !(notfound || derived));
    dom.activeLine.classList.add('hidden');
    dom.emptyState.classList.remove('hidden');
  }


  let renderedLyric = { trackKey: '', index: -1 };
  let rowMotion = [];
  let rowMotionGhosts = [];
  let rowMotionEpoch = 0;

  function reduceMotion() {
    return typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  }

  function cancelRowMotion() {
    for (const animation of rowMotion) animation.cancel();
    rowMotion = [];
    rowMotionEpoch++;
    for (const ghost of rowMotionGhosts) ghost.remove();
    rowMotionGhosts = [];
  }

  function resetRenderedLyric() {
    cancelRowMotion();
    renderedLyric = { trackKey: '', index: -1 };
  }

  // The singing line does not travel all the way from the preview slot.
  // Its word baseline is the layout anchor, independent of annotations/next row.
  let focusTrack = null;
  let observedStrip = null;
  let focusObserver = null;

  let dualProfileSource = null;
  let dualProfile = null;

  function doubleSlotHeight() {
    if (dualProfileSource !== lyrics || !dualProfile) {
      dualProfileSource = lyrics;
      let ipaRows = 0;
      for (const sentence of lyrics?.sentences || []) {
        for (const token of sentence.tokens || []) {
          ipaRows = Math.max(ipaRows, Number(!!token.ipa) + Number(!!token.weakIpa) + Number(!!token.linkToNext));
        }
      }
      dualProfile = { ipaRows: Math.min(2, ipaRows), secondary: !!lyrics?.hasSecondary, cantonese: isCantoneseRomanization() };
    }
    const scale = appearance.fontScale, w = window.innerWidth;
    const main = clamp(w * .035, 30, 49) * scale;
    let notes = dualProfile.ipaRows
      ? dualProfile.ipaRows * clamp(w * .0145, 13, 17) * scale * 1.42 + (dualProfile.ipaRows - 1) * 4 + 9 * scale : 0;
    if (dualProfile.secondary && state.bilingualEnabled) {
      notes = Math.max(notes, dualProfile.cantonese
        ? clamp(w * .018, 16, 21) * scale * 1.45 + 9 * scale
        : clamp(w * .019, 18, 24) * scale * 1.6 + 4);
    }
    return Math.ceil(main * 1.14 + 8 + notes);
  }

  function karaokeTokenLift(ink) {
    const token = ink.closest('.word-token');
    const transform = token ? getComputedStyle(token).transform : 'none';
    return transform === 'none' ? 0 : new DOMMatrixReadOnly(transform).m42;
  }

  function measureFocusLayout() {
    if (rowMotion.length || !dom.activeLineWrap.classList.contains('has-focus-line') ||
        dom.activeLineWrap.classList.contains('is-browsing')) return;
    const view = dom.activeLine.querySelector('.lyric-viewport');
    const strip = view?.firstElementChild;
    if (!strip || !view.clientWidth) return;
    const gap = parseFloat(getComputedStyle(dom.lyricRows).rowGap) || 0;
    // Minimum slot heights keep the pair stable when one sentence has no
    // romanization or translation. Longer annotations may still use extra room.
    const dualSlot = appearance.lines === 2 ? doubleSlotHeight() : 0;
    if (dualSlot) {
      dom.lyricRows.style.setProperty('--dual-slot', dualSlot + 'px');
    }
    const panelRect = dom.activeLinePanel.getBoundingClientRect();
    const first = strip.querySelector('.word-row, .token-punct') || strip;
    const ink = first.getBoundingClientRect();
    // Keep the line's layout anchor independent of the restored -2px
    // karaoke-token lift (including the 160ms intermediate positions).
    const tokenLift = karaokeTokenLift(first);
    const reading = dom.activeLineWrap;
    const layout = getComputedStyle(reading);
    const space = reading.clientHeight - parseFloat(layout.paddingTop) - parseFloat(layout.paddingBottom);
    // Dual lines form a single visual group. Single/triple modes retain the
    // central sung-word anchor. In dual mode reserve the next slot at the end
    // of the track too, so the last sung line does not jump.
    const readingRect = reading.getBoundingClientRect();
    const clientCenter = dom.app.getBoundingClientRect().top + dom.app.clientHeight / 2;
    const focusY = appearance.lines === 1
      ? clamp(clientCenter - readingRect.top - parseFloat(layout.paddingTop), 0, space)
      : space / 2;
    const center = dualSlot
      ? (space - (dualSlot * 1.88 + gap)) / 2
      : focusY - (ink.top - tokenLift - panelRect.top + ink.height / 2);
    // Only give up the central baseline if the current words and next preview
    // physically would not fit. Extreme annotations remain scroll-accessible.
    const nextInk = dom.nextLine.querySelector('.word-row, .token-punct');
    let nextLead = nextInk && dom.nextLineRow.offsetHeight > 0
      ? nextInk.getBoundingClientRect().bottom - dom.nextLineRow.getBoundingClientRect().top +
        gap : 0;
    const before = panelRect.top - dom.lyricRows.getBoundingClientRect().top;
    const prevSpace = appearance.lines === 3 && dom.previousLineRow.offsetHeight
      ? dom.previousLineRow.offsetHeight + gap : 0;
    const completeNext = dom.nextLineRow.offsetHeight ? dom.nextLineRow.getBoundingClientRect().height + gap : 0;
    if (prevSpace + panelRect.height + completeNext <= space) nextLead = completeNext;
    const upperLimit = Math.max(0, space - before - panelRect.height - nextLead);
    const top = Math.round(clamp(center - before, Math.min(prevSpace, upperLimit), upperLimit));
    dom.lyricRows.style.marginTop = top + 'px';
    const origin = strip.getBoundingClientRect().left;
    const marks = new Map();
    for (const [index, el] of wordEls) {
      const r = el.querySelector('.word-text').getBoundingClientRect();
      marks.set(index, { left: r.left - origin, width: r.width });
    }
    focusTrack = { view, marks, width: view.clientWidth, max: Math.max(0, view.scrollWidth - view.clientWidth) };
    if (focusObserver && observedStrip !== strip) {
      if (observedStrip) focusObserver.unobserve(observedStrip);
      observedStrip = strip;
      focusObserver.observe(strip);
    }
    if (visualClock.identity === visualIdentity()) followPosition(visualClock.value);
  }

  function followWord(index, fraction) {
    const track = focusTrack, mark = track?.marks.get(index);
    if (!mark || !track.max) return;
    // Keep the portion being sung in a comfortable reading column. Seeking and
    // replay re-use the same media clock; pauses never advance a free-running marquee.
    const left = clamp(mark.left + mark.width * fraction - track.width * .45, 0, track.max);
    if (Math.abs(track.view.scrollLeft - left) >= .5) track.view.scrollLeft = left;
  }

  function followPosition(position) {
    const tokens = activeVisualSentence()?.tokens;
    if (!tokens) return;
    let t = null;
    for (const token of tokens) {
      if (token.kind !== 'word') continue;
      if (position < token.startMs && t) break;
      t = token;
      if (position <= token.endMs) break;
    }
    if (t) followWord(t.index, clamp((position - t.startMs) / Math.max(1, t.endMs - t.startMs), 0, 1));
  }

  function visibleRowMap(index, includeOutgoing = false) {
    const rows = new Map();
    function add(sentenceIndex, node, ghost = null) {
      if (sentenceIndex < 0 || rows.has(sentenceIndex) || !node?.offsetHeight || node.classList.contains('hidden')) return;
      const ink = node.querySelector('.word-row, .token-punct');
      if (!ink) return;
      const rect = node.getBoundingClientRect(), text = ink.getBoundingClientRect();
      const opacity = (Number(getComputedStyle(node).opacity) || 0) *
        (ghost ? Number(getComputedStyle(ghost).opacity) : 1);
      if (ghost && opacity < .03) return;
      const rowScale = rect.width / Math.max(1, node.offsetWidth);
      rows.set(sentenceIndex, {
        node, rect, ink: text, anchor: text.top + text.height / 2 - karaokeTokenLift(ink) * rowScale, opacity,
        isOutgoing: !!ghost, scrollLeft: node.querySelector('.lyric-viewport')?.scrollLeft || 0,
      });
    }
    add(index - 1, dom.previousLineRow);
    add(index, dom.activeLinePanel);
    add(index + 1, dom.nextLineRow);
    // When a user immediately reverses an adjacent step, a sentence retiring
    // from the old track may still be on screen. Continue from that position.
    if (includeOutgoing) {
      for (const ghost of rowMotionGhosts) add(Number(ghost.dataset.sentenceIndex), ghost.firstElementChild, ghost);
    }
    return rows;
  }


  function laneGap(index, rows) {
    const item = rows.get(index);
    if (!item) return 0;
    const gaps = [rows.get(index - 1), rows.get(index + 1)].filter(Boolean)
      .map(neighbor => Math.abs(neighbor.anchor - item.anchor)).filter(x => x > 1);
    return gaps.length ? Math.min(...gaps) : 0;
  }

  function captureOutgoing(index, item) {
    const reading = dom.activeLineWrap.getBoundingClientRect();
    const ghost = document.createElement('div');
    ghost.className = 'lyric-rows lyric-motion-outgoing';
    ghost.dataset.lines = String(appearance.lines);
    ghost.dataset.sentenceIndex = String(index);
    ghost.style.setProperty('--dual-slot', dom.lyricRows.style.getPropertyValue('--dual-slot'));
    ghost.style.left = (item.rect.left - reading.left) + 'px';
    ghost.style.top = (item.rect.top - reading.top) + 'px';
    ghost.style.width = item.node.offsetWidth + 'px';
    ghost.setAttribute('aria-hidden', 'true');
    ghost.inert = true;
    const row = item.node.cloneNode(true);
    for (const el of [row, ...row.querySelectorAll('[id]')]) {
      if (el.id) { el.dataset.motionId = el.id; el.removeAttribute('id'); }
    }
    for (const el of row.querySelectorAll('[aria-live]')) el.removeAttribute('aria-live');
    row.style.position = 'relative'; row.style.inset = 'auto';
    row.style.transform = 'none'; row.style.opacity = '1';
    ghost.appendChild(row);
    return {
      ghost, scrolls: [...item.node.querySelectorAll('.lyric-viewport')].map(el => el.scrollLeft),
      scale: item.rect.width / Math.max(1, item.node.offsetWidth),
    };
  }

  function captureRowMotion(active) {
    const step = active - renderedLyric.index;
    const direction = !reduceMotion() && !state.loopReplayPending &&
      !dom.activeLineWrap.classList.contains('is-browsing') &&
      renderedLyric.trackKey === state.trackKey && renderedLyric.index >= 0 && Math.abs(step) === 1
      ? Math.sign(step) : 0;
    const oldRows = direction && appearance.lines > 1 ? visibleRowMap(renderedLyric.index, true) : new Map();
    const outgoing = [];
    if (oldRows.size) {
      const retained = new Set([active, active + 1]);
      if (appearance.lines === 3) retained.add(active - 1);
      for (const [index, item] of oldRows) {
        if (!retained.has(index) && !item.isOutgoing) outgoing.push({ index, item, ...captureOutgoing(index, item) });
      }
    }
    // Fast steps cancel the previous motion after capturing the actual rendered
    // positions. A same-line replay or a long seek never invents intermediate
    // lyric identities or starts a second playback operation.
    cancelRowMotion();
    return { direction, oldRows, outgoing };
  }

  function animateRows(snapshot, active) {
    renderedLyric = { trackKey: state.trackKey, index: active };
    const { direction, oldRows, outgoing } = snapshot;
    if (!direction || reduceMotion()) return;
    if (appearance.lines === 1) {
      rowMotion.push(dom.activeLinePanel.animate([{ opacity: .85 }, { opacity: 1 }], { duration: 180 }));
    } else {
      const newRows = visibleRowMap(active);
      const gap = laneGap(active, newRows) || laneGap(active - direction, oldRows)
        || Math.max(24, dom.activeLinePanel.offsetHeight);
      const options = { duration: Math.round(clamp(310 + gap * .55, 345, 435)),
        easing: 'cubic-bezier(.25,.38,.25,1)' };
      for (const [index, item] of newRows) {
        const old = oldRows.get(index);
        // Keep the completed line's horizontally visible portion while it
        // becomes the previous-line cue. The new live row still uses the
        // actual current token/time, never the outgoing row's progress.
        if (index < active && old?.scrollLeft) {
          const viewport = item.node.querySelector('.lyric-viewport');
          if (viewport) viewport.scrollLeft = old.scrollLeft;
        }
        // FLIP by actual sentence identity: the very same former preview
        // begins in its previous on-screen slot, then becomes the sung line.
        const dy = old ? old.anchor - item.anchor : direction * (laneGap(index, newRows) || gap);
        const scale = old ? clamp(old.ink.height / Math.max(1, item.ink.height), .65, 1.4) : 1;
        const origin = '50% ' + (item.anchor - item.rect.top) + 'px';
        rowMotion.push(item.node.animate([
          { transform: 'translateY(' + dy + 'px) scale(' + scale + ')', transformOrigin: origin,
            opacity: old ? old.opacity : .06 },
          { transform: 'translateY(0px) scale(1)', transformOrigin: origin, opacity: item.opacity },
        ], options));
      }

      for (const item of outgoing) {
        const ghost = item.ghost;
        dom.activeLineWrap.appendChild(ghost);
        rowMotionGhosts.push(ghost);
        const views = ghost.querySelectorAll('.lyric-viewport');
        item.scrolls.forEach((left, index) => { if (views[index]) views[index].scrollLeft = left; });
        const distance = laneGap(item.index, oldRows) || gap;
        const scale = clamp(item.scale, .65, 1.4);
        rowMotion.push(ghost.animate([
          { transform: 'translateY(0px) scale(' + scale + ')', transformOrigin: '0 0',
            opacity: item.item.opacity },
          { transform: 'translateY(' + (-direction * distance) + 'px) scale(' + scale + ')',
            transformOrigin: '0 0', opacity: 0 },
        ], options));
      }
    }
    if (!rowMotion.length) return;
    const epoch = rowMotionEpoch;
    Promise.allSettled(rowMotion.map(animation => animation.finished)).then(() => {
      if (epoch !== rowMotionEpoch) return;
      cancelRowMotion();
      measureFocusLayout();
    });
  }


  // ------------------------------------------------------------------ lyric rendering

  function clearLyricsDom() {
    cancelListScroll();
    closeLyricBrowse();
    focusTrack = null;
    resetVisualClock();
    resetRenderedLyric();
    listManualUntil = 0;
    activeRenderKey = null;
    emptyKind = null;
    wordEls.clear();
    timelineEls.clear();
    sentenceRows = [];
    lastListHighlightKey = null;
    lastScrolledActive = -2;
    lastTimelineWord = null;
    dom.activeLine.replaceChildren();
    dom.activeLine.classList.add('hidden');
    dom.emptyState.classList.add('hidden');
    dom.sentenceList.replaceChildren();
    const listPlaceholder = document.createElement('div');
    listPlaceholder.className = 'list-empty';
    listPlaceholder.textContent = '逐词歌词会自动同步到这里';
    dom.sentenceList.appendChild(listPlaceholder);
    dom.sentenceCount.textContent = '0 句';
    dom.wordTimeline.replaceChildren();
    const placeholder = document.createElement('div');
    placeholder.className = 'timeline-empty';
    placeholder.textContent = '载入逐词歌词后，这里会显示每个词的时刻与时长。';
    dom.wordTimeline.appendChild(placeholder);
    dom.lineCounter.textContent = '— / —';
    dom.loopBadge.classList.add('hidden');
    dom.pauseBadge.classList.add('hidden');
    dom.scriptBadge.classList.add('hidden');
    dom.variantBadge.classList.add('hidden');
    hideNextRow();
  }

  function syncBilingualClass() {
    const hasSecondary = !!(lyrics && lyrics.hasSecondary);
    const visible = hasSecondary && !!state.bilingualEnabled;
    if (document.body.classList.contains('is-bilingual') !== visible) cancelRowMotion();
    document.body.classList.toggle('is-bilingual', visible);
  }

  function syncLyricsView() {
    const ready = hasReadyLyrics();
    const active = state.activeSentence;
    const validActive = ready && active >= 0 && active < lyrics.sentences.length;

    dom.activeLineWrap.classList.toggle('has-focus-line', validActive);
    if (!validActive) dom.lyricRows.style.removeProperty('margin-top');
    if (!validActive) {
      focusTrack = null;
      renderPreviousRow(-1);
      if (renderedLyric.index >= 0) resetRenderedLyric();
      let kind;
      if (!state.connected) kind = 'waiting';
      else if (ready && active < 0) kind = 'prelude';
      else if (state.lyricsStatus === 'notfound') kind = 'notfound';
      else kind = 'scanning';

      showEmptyState(kind);
      if (kind === 'prelude') {
        renderQueuedSentence(lyrics.sentences[0]);
        dom.lineCounter.textContent = `-- / ${String(lyrics.sentences.length).padStart(2, '0')}`;
        dom.scriptBadge.classList.remove('hidden');
        dom.scriptBadge.textContent = (lyrics.variant && lyrics.variant !== 'original') ? (lyrics.variantLabel || '辅助歌词') : '前奏';
        dom.variantBadge.classList.add('hidden');
      } else {
        hideNextRow();
        dom.lineCounter.textContent = ready ? `-- / ${String(lyrics.sentences.length).padStart(2, '0')}` : '— / —';
        dom.scriptBadge.classList.add('hidden');
        dom.variantBadge.classList.add('hidden');
      }

      if (activeRenderKey !== null) {
        activeRenderKey = null;
        wordEls.clear();
        timelineEls.clear();
        dom.activeLine.replaceChildren();
        dom.wordTimeline.replaceChildren();
        const placeholder = document.createElement('div');
        placeholder.className = 'timeline-empty';
        placeholder.textContent = '载入逐词歌词后，这里会显示每个词的时刻与时长。';
        dom.wordTimeline.appendChild(placeholder);
      }
      return;
    }

    const sentence = lyrics.sentences[active];
    const key = `${state.trackKey}::${lyrics.title}::${active}`;
    if (activeRenderKey !== key) {
      const rowSnapshot = captureRowMotion(active);
      activeRenderKey = key;
      emptyKind = null;
      dom.emptyState.classList.add('hidden');
      dom.activeLine.classList.remove('hidden');
      const nextSentence = active + 1 < lyrics.sentences.length ? lyrics.sentences[active + 1] : null;
      renderPreviousRow(active);
      renderActiveSentence(sentence, false);
      renderTimeline(sentence);
      renderQueuedSentence(nextSentence, false);
      dom.lineCounter.textContent = `${String(active + 1).padStart(2, '0')} / ${String(lyrics.sentences.length).padStart(2, '0')}`;
      dom.scriptBadge.classList.remove('hidden');
      dom.scriptBadge.textContent = !(sentence.tokens || []).some(t => t.kind === 'word') ? '行级歌词' :
        sentence.script === 'ja' ? '日语 · 逐词' : sentence.script === 'zh'
        ? '中文 · 逐字'
        : sentence.script === 'romanized' ? '音译 · 逐词' : '英文 · 逐词';
      if (state.lyricsVariantLabel) {
        dom.variantBadge.textContent = state.lyricsVariantLabel;
        dom.variantBadge.title = '当前只找到这一版本；QQ 音乐切回原词后重新加载可更新。';
        dom.variantBadge.classList.remove('hidden');
      } else {
        dom.variantBadge.classList.add('hidden');
      }
      dom.activeLineWrap.scrollTop = 0;
      measureFocusLayout();
      animateRows(rowSnapshot, active);
      lastTimelineWord = null;
    }
  }


  // Existing line-level romanization has no independent word timing. Only
  // display it under individual Han tokens when the supplied data is plainly
  // one Cantonese syllable per individual character, in order.
  // Translation, split/mixed scripts and any ambiguity remain a
  // complete second line verbatim.
  function isCantoneseRomanization() {
    return !!lyrics && lyrics.secondaryKind === 'romanization' &&
      /粤语|粤拼|Jyutping|Cantonese/i.test(lyrics.secondaryLabel || '');
  }

  function getAlignedRomanization(sentence, words) {
    if (!isCantoneseRomanization() ||
        sentence.script !== 'zh' || !words.length ||
        typeof sentence.secondaryText !== 'string' || !sentence.secondaryText.trim()) return null;

    const syllables = sentence.secondaryText.trim().split(/\s+/u);
    if (syllables.length !== words.length ||
        !syllables.every(syllable => /^[a-z]{1,8}[1-9]?$/i.test(syllable))) return null;
    if (!words.every(token => token.isCjk === true && /^\p{Script=Han}$/u.test(token.text || ''))) return null;

    const suppliedHan = (String(sentence.plainText || '').match(/\p{Script=Han}/gu) || []).join('');
    if (suppliedHan !== words.map(token => token.text).join('')) return null;
    const indexed = new Map();
    words.forEach((token, index) => indexed.set(token.index, syllables[index]));
    return indexed.size === words.length ? indexed : null;
  }

  function sentenceRequiresCompact(sentence) {
    const words = (sentence.tokens || []).filter((token) => token.kind === 'word');
    return words.length > 14 || String(sentence.plainText || sentence.text || '').length > 62;
  }

  function suppliedUntimedText(sentence, words) {
    if (words.some(token => typeof token.text === 'string' && token.text.trim())) return '';
    return [sentence.plainText, sentence.text].find(text =>
      typeof text === 'string' && text.trim()) || '';
  }

  function renderSentenceLine(line, sentence, { interactive = false, wordMap = null, compact = null } = {}) {
    line.replaceChildren();
    const words = (sentence.tokens || []).filter((token) => token.kind === 'word');
    const romanization = getAlignedRomanization(sentence, words);
    const untimedText = suppliedUntimedText(sentence, words);
    line.className = `active-line ${['zh', 'ja'].includes(sentence.script) ? 'is-zh' : 'is-en'}${interactive ? '' : ' queued-line'}`;
    if (compact === null ? sentenceRequiresCompact(sentence) : compact) line.classList.add('compact');

    const viewport = document.createElement('div');
    viewport.className = 'lyric-viewport';
    const strip = document.createElement('div');
    strip.className = 'lyric-strip';
    viewport.appendChild(strip);
    line.appendChild(viewport);
    if (untimedText) {
      viewport.classList.add('untimed-han');
      const plain = document.createElement('span');
      plain.className = 'word-row han-static-line';
      plain.textContent = untimedText;
      plain.title = untimedText;
      strip.appendChild(plain);
    }
    for (const token of (untimedText ? [] : (sentence.tokens || []))) {
      if (token.kind === 'space') continue;
      if (token.kind === 'word') {
        const button = document.createElement(interactive ? 'button' : 'span');
        if (interactive) button.type = 'button';
        button.className = 'word-token future';
        if (token.ipa) button.classList.add('latin-token');
        const alignedRomanization = romanization ? romanization.get(token.index) : null;
        if (alignedRomanization) button.classList.add('has-aligned-romanization');
        button.dataset.token = String(token.index);
        button.style.setProperty('--p', '0%');
        if (interactive) {
          const hintParts = [token.text];
          if (token.ipa) hintParts.push(`/${token.ipa}/`);
          if (token.weakIpa) hintParts.push(`弱读 /${token.weakIpa}/`);
          if (token.linkToNext) hintParts.push(token.linkHint || '与下一个词连读');
          button.title = hintParts.join(' · ');
          button.setAttribute('aria-label', `${token.text}，${hintParts.slice(1).join('，') || '点击跳转到这个词'}`);
        }

        const row = document.createElement('span');
        row.className = 'word-row';
        const text = document.createElement('span');
        text.className = 'word-text';
        text.textContent = token.text;
        // A Han glyph must remain ordinary visible text even if Chromium's
        // gradient-text paint layer is lost during clipping or transforms.
        // The timed overlay uses exactly the same supplied text and --p.
        if (/\p{Script=Han}/u.test(token.text || '')) {
          text.classList.add('han-text');
          const paint = document.createElement('span');
          paint.className = 'han-paint';
          const overlay = document.createElement('span');
          overlay.className = 'han-progress-overlay';
          overlay.setAttribute('aria-hidden', 'true');
          overlay.textContent = token.text;
          paint.append(text, overlay);
          row.appendChild(paint);
        } else {
          row.appendChild(text);
        }
        if (token.linkToNext) {
          const mark = document.createElement('span');
          mark.className = 'link-mark';
          mark.textContent = '‿';
          mark.setAttribute('aria-hidden', 'true');
          row.appendChild(mark);
        }
        button.appendChild(row);

        if (token.ipa || token.weakIpa || token.linkToNext || alignedRomanization) {
          const meta = document.createElement('span');
          meta.className = 'word-meta';
          if (alignedRomanization && !token.ipa && !token.weakIpa && !token.linkToNext)
            meta.classList.add('romanization-only');
          if (alignedRomanization) {
            const syllable = document.createElement('span');
            syllable.className = 'aligned-romanization';
            syllable.textContent = alignedRomanization;
            meta.appendChild(syllable);
          }
          if (token.ipa) {
            const ipa = document.createElement('span');
            ipa.className = 'ipa';
            ipa.textContent = `/${token.ipa}/`;
            meta.appendChild(ipa);
          }
          if (token.weakIpa) {
            const weak = document.createElement('span');
            weak.className = 'weak';
            weak.textContent = `弱 /${token.weakIpa}/`;
            meta.appendChild(weak);
          }
          if (token.linkToNext) {
            const tag = document.createElement('span');
            tag.className = 'link-tag';
            tag.textContent = '连读';
            meta.appendChild(tag);
          }
          button.appendChild(meta);
        }

        if (interactive) {
          button.addEventListener('click', () => {
            if (state.activeSentence >= 0) {
              send({ type: 'seekWord', sentenceIndex: state.activeSentence, tokenIndex: token.index });
            }
          });
        }
        strip.appendChild(button);
        if (wordMap) wordMap.set(token.index, button);
      } else {
        const punct = document.createElement('span');
        punct.className = 'token-punct';
        punct.textContent = token.kind === 'untimed' ? (token.raw || token.text) : token.text;
        if (token.kind === 'untimed') punct.style.whiteSpace = 'pre';
        if (token.kind !== 'untimed') punct.setAttribute('aria-hidden', 'true');
        strip.appendChild(punct);
      }
    }



    if (sentence.secondaryText && !romanization) {
      const secondary = document.createElement('div');
      secondary.className = 'active-secondary' + (isCantoneseRomanization() ? ' is-jyutping' : '');
      if (lyrics && lyrics.secondaryLabel) {
        const label = document.createElement('span');
        label.className = 'secondary-label';
        label.textContent = lyrics.secondaryLabel;
        secondary.appendChild(label);
      }
      const text = document.createElement('span');
      text.className = 'secondary-text';
      text.textContent = sentence.secondaryText;
      secondary.appendChild(text);
      line.appendChild(secondary);
    }
  }

  function renderActiveSentence(sentence, compact = null) {
    wordEls.clear();
    renderSentenceLine(dom.activeLine, sentence, { interactive: true, wordMap: wordEls, compact });
  }

  function renderTimeline(sentence) {
    const container = dom.wordTimeline;
    container.replaceChildren();
    timelineEls.clear();
    const words = (sentence.tokens || []).filter((token) => token.kind === 'word');
    if (words.length === 0) {
      const placeholder = document.createElement('div');
      placeholder.className = 'timeline-empty';
      placeholder.textContent = '这一句没有可用的逐词时间。';
      container.appendChild(placeholder);
      return;
    }

    for (const token of words) {
      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'timeline-seg future';
      button.dataset.token = String(token.index);
      const duration = Math.max(1, token.endMs - token.startMs);
      button.style.setProperty('--grow', Math.max(0.45, duration / 100).toFixed(2));
      button.style.setProperty('--p', '0%');
      button.title = `跳到「${token.text}」 · ${formatPreciseTime(token.startMs)}`;
      button.setAttribute('aria-label', `${token.text}，${formatPreciseTime(token.startMs)}`);

      const word = document.createElement('span');
      word.className = 'seg-word';
      word.textContent = token.text;
      const ipa = document.createElement('span');
      ipa.className = `seg-ipa${token.ipa ? '' : ' empty'}`;
      ipa.textContent = token.ipa ? `/${token.ipa}/` : ' ';
      const time = document.createElement('span');
      time.className = 'seg-time';
      time.textContent = formatPreciseTime(token.startMs);
      const bar = document.createElement('span');
      bar.className = 'seg-bar';
      const fill = document.createElement('i');
      bar.appendChild(fill);
      button.append(word, ipa, time, bar);
      button.addEventListener('click', () => {
        if (state.activeSentence >= 0) {
          send({ type: 'seekWord', sentenceIndex: state.activeSentence, tokenIndex: token.index });
        }
      });
      container.appendChild(button);
      timelineEls.set(token.index, button);
    }
    container.scrollLeft = 0;
  }



  // Rendering clock only: never use this estimated value in a host command.
  // The last distinct real position sets a bounded prediction window.
  const visualClock = {
    identity: '', running: false, anchor: 0, anchorAt: 0, budget: 0,
    rate: 1, lastRaw: NaN, lastDistinctAt: 0, timelineStamp: NaN,
    value: 0, lastPaint: NaN, lastFrame: 0, raf: 0, intent: null,
  };

  function activeVisualSentence() {
    if (!state.connected || !hasReadyLyrics() || state.activeSentence < 0) return null;
    return lyrics.sentences[state.activeSentence] || null;
  }

  function stopVisualFrames() {
    visualClock.running = false;
    if (visualClock.raf) window.cancelAnimationFrame(visualClock.raf);
    visualClock.raf = 0;
  }

  function resetVisualClock() {
    stopVisualFrames();
    visualClock.identity = '';
    visualClock.lastRaw = NaN;
    visualClock.lastPaint = NaN;
    visualClock.intent = null;
  }

  function paintVisual(position, force = false) {
    if (force || !Number.isFinite(visualClock.lastPaint) || Math.abs(position - visualClock.lastPaint) >= 1) {
      visualClock.lastPaint = position;
      updateWordProgress(position);
    }
  }

  function noteVisualIntent(type) {
    if (!['togglePlay', 'seekPosition', 'seekSentence', 'seekWord', 'playSentence', 'prevSentence', 'nextSentence', 'setLoop'].includes(type)) return;
    stopVisualFrames();
    visualClock.intent = {
      track: state.trackKey,
      raw: Number(state.positionMs) || 0,
      playing: !!state.playing,
      sentence: state.activeSentence,
      until: performance.now() + 850,
    };
  }

  function visualPlaybackRate() {
    const rate = Number(state.playbackRate);
    return Number.isFinite(rate) && rate >= 0.2 && rate <= 4 ? rate : 1;
  }

  function visualIdentity() {
    return state.trackKey + '|' + state.activeSentence + '|' + state.loopReplayEpoch;
  }

  function predictedVisualPosition(now) {
    const sentence = activeVisualSentence();
    if (!sentence) return visualClock.lastRaw || 0;
    const estimate = visualClock.anchor + Math.min(Math.max(0, now - visualClock.anchorAt), visualClock.budget) * visualClock.rate;
    // Do not advance into an unconfirmed next sentence.
    const cap = Math.max(visualClock.anchor, Number(sentence.endMs) - 1);
    return Math.max(visualClock.anchor, Math.min(estimate, cap));
  }

  function startVisualFrames() {
    if (!visualClock.raf && visualClock.running &&
        (performance.now() < visualClock.anchorAt + visualClock.budget ||
         predictedVisualPosition(performance.now()) > visualClock.value + 1)) {
      visualClock.raf = window.requestAnimationFrame(visualFrame);
    }
  }

  function visualFrame(now) {
    visualClock.raf = 0;
    if (!visualClock.running || !activeVisualSentence() ||
        !state.playing || state.countdownActive || state.loopReplayPending || progressGesture ||
        visualIdentity() !== visualClock.identity) {
      stopVisualFrames();
      return;
    }
    const goal = predictedVisualPosition(now);
    const elapsed = clamp(now - visualClock.lastFrame, 0, 50);
    // Correct small sample errors smoothly, without visible backward flicker.
    // A real discontinuity is already reset in acceptVisualSnapshot.
    if (goal > visualClock.value) {
      visualClock.value = Math.min(goal, visualClock.value + elapsed * visualClock.rate * 1.85);
    }
    visualClock.lastFrame = now;
    paintVisual(visualClock.value);
    startVisualFrames();
  }

  function anchorVisual(position, now, identity, rate, timelineStamp, running, hostRaw = position) {
    stopVisualFrames();
    visualClock.identity = identity;
    visualClock.anchor = position;
    visualClock.anchorAt = now;
    visualClock.budget = 140;
    visualClock.rate = rate;
    visualClock.lastRaw = hostRaw;
    visualClock.lastDistinctAt = now;
    visualClock.timelineStamp = timelineStamp;
    visualClock.value = position;
    visualClock.lastFrame = now;
    visualClock.running = running;
    paintVisual(position, true);
    startVisualFrames();
  }

  function acceptVisualSnapshot({ reset = false, allowDuringReplay = false } = {}) {
    if (!activeVisualSentence()) {
      resetVisualClock();
      return;
    }
    const raw = Math.max(0, Number(state.positionMs) || 0);
    const now = performance.now();
    const identity = visualIdentity();
    const rate = visualPlaybackRate();
    const timelineStamp = Date.parse(state.timelineUpdatedAtUtc || '');
    const captureStamp = Date.parse(state.positionCapturedAtUtc || '');
    const epochChanged = identity !== visualClock.identity || reset;
    const intent = visualClock.intent;
    if (intent && (intent.track !== state.trackKey || intent.playing !== !!state.playing ||
        intent.sentence !== state.activeSentence || raw + 100 < intent.raw ||
        Math.abs(raw - intent.raw) > 1200 || now >= intent.until || reset)) {
      visualClock.intent = null;
    }

    if (state.loopReplayPending && !allowDuringReplay) {
      stopVisualFrames();
      return; // old tail snapshots cannot recolor the next round
    }
    const running = !!state.playing && !state.countdownActive && !state.loopReplayPending &&
      !progressGesture && !visualClock.intent;
    // The host's position already includes SMTC LastUpdatedTime extrapolation. The only
    // remaining age is host->WebView delivery; compensate it when the render clock runs.
    const deliveryAgeMs = running && Number.isFinite(captureStamp)
      ? clamp(Date.now() - captureStamp, 0, 450)
      : 0;
    const samplePosition = raw + deliveryAgeMs * rate;
    if (!running || epochChanged || !visualClock.running ||
        Math.abs(rate - visualClock.rate) > 0.01) {
      anchorVisual(samplePosition, now, identity, rate, timelineStamp, running, raw);
      return;
    }

    // An unchanged (or slightly jittery) sample cannot restart the clock.
    if (raw === visualClock.lastRaw || (raw < visualClock.lastRaw && raw >= visualClock.lastRaw - 45)) {
      startVisualFrames();
      return;
    }

    const interval = Math.max(1, now - visualClock.lastDistinctAt);
    const sampleDelta = samplePosition - visualClock.anchor;
    const jump = sampleDelta < -45 || sampleDelta > Math.max(360, interval * rate + 280) ||
      Math.abs(samplePosition - visualClock.value) > 480;
    if (jump) {
      anchorVisual(samplePosition, now, identity, rate, timelineStamp, true, raw);
      return;
    }

    // The public media update timestamp helps establish a credible reporting
    // cadence. Without a fresh timestamp use a shorter position-only window.
    const reportedInterval = timelineStamp - visualClock.timelineStamp;
    const timestampFresh = Number.isFinite(reportedInterval) && reportedInterval > 0 &&
      Number.isFinite(captureStamp) && captureStamp >= timelineStamp &&
      captureStamp - timelineStamp < 1200;
    visualClock.budget = timestampFresh
      ? clamp(reportedInterval * 1.35, 130, 450)
      : clamp(interval * 1.25, 120, 240);
    visualClock.anchor = samplePosition;
    visualClock.anchorAt = now;
    visualClock.lastRaw = raw;
    visualClock.lastDistinctAt = now;
    visualClock.timelineStamp = timelineStamp;
    visualClock.lastFrame = now;
    startVisualFrames();
  }

  function resetLoopPresentation() {
    // The host increments this generation only after a fresh paused rewind.
    // Same-song/same-sentence render keys therefore no longer retain the old
    // round's complete colors and horizontal timeline scroll position.
    dom.activeLine.classList.add('loop-visual-reset');
    dom.wordTimeline.classList.add('loop-visual-reset');
    for (const map of [wordEls, timelineEls]) {
      for (const element of map.values()) {
        element.classList.remove('done', 'now');
        element.classList.add('future');
        element.style.setProperty('--p', '0%');
      }
    }
    lastTimelineWord = null;
    dom.wordTimeline.scrollTo({ left: 0, behavior: 'auto' });
    if (focusTrack) focusTrack.view.scrollLeft = 0;
    void dom.activeLine.offsetWidth;
    window.requestAnimationFrame(() => {
      dom.activeLine.classList.remove('loop-visual-reset');
      dom.wordTimeline.classList.remove('loop-visual-reset');
    });
  }

  function updateWordProgress(positionMs) {
    if (!hasReadyLyrics()) return;
    const active = state.activeSentence;
    if (active < 0 || active >= lyrics.sentences.length) return;
    const sentence = lyrics.sentences[active];
    let firstWord = null;
    let currentWord = null;

    for (const token of sentence.tokens || []) {
      if (token.kind !== 'word') continue;
      if (firstWord === null) firstWord = token.index;
      if (positionMs >= token.startMs) currentWord = token.index;
    }
    // Coverage: the first word owns a leading gap, and the last started word owns
    // inter-word/tail gaps until the next word takes over. The fill itself still uses
    // each token's real duration, so this changes emphasis, not timing.
    if (currentWord === null) currentWord = firstWord;

    for (const token of sentence.tokens || []) {
      if (token.kind !== 'word') continue;
      let className;
      let fraction;
      if (token.index === currentWord) {
        className = 'now';
        if (positionMs <= token.startMs) fraction = 0;
        else if (positionMs >= token.endMs) fraction = 1;
        else fraction = clamp((positionMs - token.startMs) / Math.max(1, token.endMs - token.startMs), 0, 1);
      } else if (positionMs >= token.startMs) {
        className = 'done';
        fraction = 1;
      } else {
        className = 'future';
        fraction = 0;
      }
      const percent = `${(fraction * 100).toFixed(1)}%`;

      if (token.index === currentWord) followWord(token.index, fraction);
      const wordEl = wordEls.get(token.index);
      if (wordEl) {
        wordEl.classList.toggle('done', className === 'done');
        wordEl.classList.toggle('now', className === 'now');
        wordEl.classList.toggle('future', className === 'future');
        if (wordEl.style.getPropertyValue('--p') !== percent) wordEl.style.setProperty('--p', percent);
      }
      const browseWord = browseWordEls.get(token.index);
      if (browseWord && browseWord.style.getPropertyValue('--p') !== percent) browseWord.style.setProperty('--p', percent);
      const segEl = timelineEls.get(token.index);
      if (segEl) {
        segEl.classList.toggle('done', className === 'done');
        segEl.classList.toggle('now', className === 'now');
        segEl.classList.toggle('future', className === 'future');
        if (segEl.style.getPropertyValue('--p') !== percent) segEl.style.setProperty('--p', percent);
      }
    }

    if (currentWord !== lastTimelineWord && currentWord !== null) {
      lastTimelineWord = currentWord;
      const segEl = timelineEls.get(currentWord);
      if (segEl && appearance.timeline) {
        const rect = segEl.getBoundingClientRect();
        const container = dom.wordTimeline.getBoundingClientRect();
        if (rect.left < container.left + 12 || rect.right > container.right - 12) {
          dom.wordTimeline.scrollBy({
            left: rect.left - container.left - container.width / 2 + rect.width / 2,
            behavior: 'smooth',
          });
        }
      }
    }
  }

  // ------------------------------------------------------------------ sentence list

  function buildSentenceList() {
    cancelListScroll();
    sentenceRows = [];
    lastListHighlightKey = null;
    lastScrolledActive = -2;
    dom.sentenceList.replaceChildren();
    if (!lyrics || !lyrics.sentences.length) {
      const empty = document.createElement('div');
      empty.className = 'list-empty';
      empty.textContent = '逐词歌词会自动同步到这里';
      dom.sentenceList.appendChild(empty);
      dom.sentenceCount.textContent = '0 句';
      return;
    }

    const fragment = document.createDocumentFragment();
    lyrics.sentences.forEach((sentence, index) => {
      const row = document.createElement('button');
      row.type = 'button';
      row.className = 'sentence-row';
      row.dataset.index = String(index);
      row.title = `跳到第 ${index + 1} 句 · ${formatPreciseTime(sentence.startMs)}`;
      const number = document.createElement('span');
      number.className = 'row-index';
      number.textContent = String(index + 1).padStart(2, '0');
      const copy = document.createElement('span');
      copy.className = 'row-copy';
      const text = document.createElement('span');
      text.className = 'row-text';
      text.textContent = sentence.plainText || sentence.text || '';
      const secondary = document.createElement('span');
      secondary.className = 'row-secondary';
      secondary.textContent = sentence.secondaryText || '';
      const time = document.createElement('span');
      time.className = 'row-time';
      time.textContent = formatPreciseTime(sentence.startMs);
      copy.append(text);
      if (secondary.textContent) copy.appendChild(secondary);
      copy.appendChild(time);
      row.append(number, copy);
      row.addEventListener('click', () => send({ type: 'seekSentence', index }));
      fragment.appendChild(row);
      sentenceRows.push(row);
    });
    dom.sentenceList.appendChild(fragment);
    dom.sentenceCount.textContent = `${lyrics.sentences.length} 句`;
    updateSentenceListHighlight(true);
  }


  let listManualUntil = 0;
  let listPointerActive = false;


  let listScrollRaf = 0;
  let listScrollTarget = null;

  function cancelListScroll() {
    if (listScrollRaf) window.cancelAnimationFrame(listScrollRaf);
    listScrollRaf = 0;
    listScrollTarget = null;
  }

  function animateListScroll(target, immediate) {
    const container = dom.sentenceList;
    if (listScrollRaf && listScrollTarget !== null &&
        Math.abs(target - listScrollTarget) < 2 && !immediate) return;
    cancelListScroll();
    if (immediate || reduceMotion()) { container.scrollTop = target; return; }

    const from = container.scrollTop;
    const distance = target - from;
    if (Math.abs(distance) < 2) return;
    listScrollTarget = target;
    const duration = clamp(230 + Math.abs(distance) * .15, 230, 320);
    const started = performance.now();
    function frame(now) {
      if (listCollapsed || listPointerActive || performance.now() < listManualUntil) {
        cancelListScroll();
        return;
      }
      const t = clamp((now - started) / duration, 0, 1);
      const eased = 1 - Math.pow(1 - t, 3);
      container.scrollTop = from + distance * eased;
      if (t < 1) listScrollRaf = window.requestAnimationFrame(frame);
      else { listScrollRaf = 0; listScrollTarget = null; }
    }
    listScrollRaf = window.requestAnimationFrame(frame);
  }

  function postponeListFollow() {
    listManualUntil = performance.now() + 4500;
    // A wheel/scrollbar gesture should immediately take over an existing auto scroll.
    cancelListScroll();
  }

  function scrollSentenceIntoView(index, { force = false, immediate = false } = {}) {
    if (listCollapsed || (!force && (listPointerActive || performance.now() < listManualUntil))) return;
    const row = sentenceRows[index];
    if (!row) return;
    const container = dom.sentenceList;
    const rowRect = row.getBoundingClientRect();
    const containerRect = container.getBoundingClientRect();
    const target = clamp(container.scrollTop + rowRect.top - containerRect.top -
      (container.clientHeight - rowRect.height) / 2, 0, Math.max(0, container.scrollHeight - container.clientHeight));
    if (Math.abs(target - container.scrollTop) < 2) return;
    animateListScroll(target, immediate);
  }


  function updateSentenceListHighlight(force = false) {
    const active = hasReadyLyrics() ? state.activeSentence : -1;
    const loop = state.loopEnabled && hasReadyLyrics() ? state.loopSentence : -1;
    const key = `${active}|${loop}`;
    if (!force && key === lastListHighlightKey) return;
    lastListHighlightKey = key;
    sentenceRows.forEach((row, index) => {
      const isActive = index === active;
      row.classList.toggle('active', isActive);
      row.classList.toggle('loop-target', index === loop);
      if (isActive) row.setAttribute('aria-current', 'true');
      else row.removeAttribute('aria-current');
    });

    if (active >= 0 && active !== lastScrolledActive) {
      const jump = force || lastScrolledActive < 0 || Math.abs(active - lastScrolledActive) > 1;
      lastScrolledActive = active;
      window.requestAnimationFrame(() => {
        if (state.activeSentence === active) scrollSentenceIntoView(active, { force, immediate: jump });
      });
    }

  }


  // Dragging previews only the slider and elapsed label. A single committed
  // request carries the original track identity and duration; host state wins.
  let progressGesture = null;

  function progressAvailable() {
    return !!state.connected && !!state.trackKey &&
      Number.isFinite(Number(state.durationMs)) && Number(state.durationMs) > 0;
  }

  function paintProgress(position, duration) {
    const safe = clamp(Number(position) || 0, 0, Math.max(0, duration));
    dom.progressSlider.max = String(Math.max(1, duration));
    dom.progressSlider.value = String(Math.round(safe));
    dom.progressSlider.setAttribute('aria-valuetext', formatTime(safe) + ' / ' + formatTime(duration));
    setText(dom.timeElapsed, formatTime(safe));
    setText(dom.timeTotal, formatTime(duration));
    dom.progressFill.style.width = duration > 0 ? (safe / duration * 100) + '%' : '0%';
  }

  function sameSeekTrack(gesture) {
    return progressAvailable() && gesture.trackKey === state.trackKey &&
      gesture.duration === Number(state.durationMs);
  }

  function releaseProgressPointer(gesture) {
    if (gesture && gesture.pointerId !== null &&
        dom.progressSlider.hasPointerCapture(gesture.pointerId)) {
      try { dom.progressSlider.releasePointerCapture(gesture.pointerId); } catch { /* pointer ended */ }
    }
  }

  function discardProgressGesture() {
    const gesture = progressGesture;
    progressGesture = null;
    dom.progressTrack.classList.remove('is-seeking');
    releaseProgressPointer(gesture);
    paintProgress(Number(state.positionMs) || 0, Math.max(0, Number(state.durationMs) || 0));
  }

  function syncProgress() {
    dom.progressSlider.disabled = !progressAvailable();
    if (progressGesture && !sameSeekTrack(progressGesture)) discardProgressGesture();
    if (progressGesture) {
      paintProgress(progressGesture.position, progressGesture.duration);
    } else {
      paintProgress(Number(state.positionMs) || 0, Math.max(0, Number(state.durationMs) || 0));
    }
  }

  function beginProgressGesture(pointerId) {
    if (!progressAvailable()) return null;
    if (progressGesture) discardProgressGesture();
    progressGesture = {
      pointerId,
      trackKey: state.trackKey,
      duration: Number(state.durationMs),
      position: clamp(Number(state.positionMs) || 0, 0, Number(state.durationMs)),
    };
    dom.progressTrack.classList.add('is-seeking');
    stopVisualFrames();
    return progressGesture;
  }

  function previewProgress(position) {
    if (!progressGesture || !sameSeekTrack(progressGesture)) {
      if (progressGesture) discardProgressGesture();
      return;
    }
    progressGesture.position = Math.round(clamp(position, 0, progressGesture.duration));
    paintProgress(progressGesture.position, progressGesture.duration);
  }

  function pointerProgress(event) {
    if (!progressGesture) return;
    const rect = dom.progressSlider.getBoundingClientRect();
    const inset = 7;
    const fraction = clamp((event.clientX - rect.left - inset) / Math.max(1, rect.width - inset * 2), 0, 1);
    previewProgress(fraction * progressGesture.duration);
  }

  function commitProgressGesture() {
    const gesture = progressGesture;
    if (!gesture) return;
    const valid = sameSeekTrack(gesture);
    const positionMs = gesture.position;
    discardProgressGesture();
    if (valid) {
      send({ type: 'seekPosition', trackKey: gesture.trackKey, durationMs: gesture.duration, positionMs });
    }
  }

  function bindProgressSlider() {
    const slider = dom.progressSlider;
    slider.addEventListener('pointerdown', event => {
      if (!event.isPrimary || event.button !== 0 || slider.disabled) return;
      event.preventDefault();
      if (!beginProgressGesture(event.pointerId)) return;
      slider.focus({ preventScroll: true });
      try { slider.setPointerCapture(event.pointerId); }
      catch { discardProgressGesture(); return; }
      pointerProgress(event);
    });
    slider.addEventListener('pointermove', event => {
      if (progressGesture && progressGesture.pointerId === event.pointerId) pointerProgress(event);
    });
    slider.addEventListener('pointerup', event => {
      if (!progressGesture || progressGesture.pointerId !== event.pointerId) return;
      pointerProgress(event);
      commitProgressGesture();
    });
    for (const name of ['pointercancel', 'lostpointercapture']) {
      slider.addEventListener(name, event => {
        if (progressGesture && progressGesture.pointerId === event.pointerId) discardProgressGesture();
      });
    }
    const keyDelta = { ArrowLeft: -5000, ArrowRight: 5000, ArrowDown: -5000, ArrowUp: 5000, PageDown: -30000, PageUp: 30000 };
    const seekKey = key => key in keyDelta || key === 'Home' || key === 'End';
    slider.addEventListener('keydown', event => {
      if (slider.disabled || !seekKey(event.key)) return;
      event.preventDefault();
      if (!progressGesture && !beginProgressGesture(null)) return;
      if (!progressGesture || progressGesture.pointerId !== null) return;
      previewProgress(event.key === 'Home' ? 0 : event.key === 'End' ? progressGesture.duration : progressGesture.position + keyDelta[event.key]);
    });
    slider.addEventListener('keyup', event => {
      if (seekKey(event.key) && progressGesture && progressGesture.pointerId === null) {
        event.preventDefault();
        commitProgressGesture();
      }
    });
    // Native range actions from accessibility tools also use the same contract.
    slider.addEventListener('input', () => {
      const requested = Number(slider.value);
      if (!progressGesture && !beginProgressGesture(null)) return;
      if (progressGesture && progressGesture.pointerId === null) previewProgress(requested);
    });
    slider.addEventListener('change', () => {
      if (progressGesture && progressGesture.pointerId === null) commitProgressGesture();
    });
    slider.addEventListener('blur', () => {
      if (progressGesture && progressGesture.pointerId === null) discardProgressGesture();
    });
  }

  // ------------------------------------------------------------------ host state

  function updateState(next) {
    const previousReplayEpoch = state.loopReplayEpoch;
    state = { ...state, ...next };
    if (next.hotkeys) state.hotkeys = next.hotkeys;

    const connected = !!state.connected;
    document.body.classList.toggle('is-playing', !!state.playing);
    dom.app.classList.toggle('is-disconnected', !connected);

    if (connected) {
      setText(dom.trackTitle, state.title || '未知歌曲');
      dom.trackTitle.title = state.title || '';
      setText(dom.trackArtist, [state.artist, state.album].filter(Boolean).join(' · ') || '未知歌手');
      dom.trackArtist.title = [state.artist, state.album].filter(Boolean).join(' · ');
    } else {
      setText(dom.trackTitle, '等待 QQ 音乐播放…');
      dom.trackTitle.title = '';
      setText(dom.trackArtist, '打开 QQ 音乐并播放一首带逐词歌词的歌曲');
      dom.trackArtist.title = '';
    }

    syncProgress();

    dom.sessionPill.classList.toggle('playing', connected && state.playing);
    dom.sessionPill.classList.toggle('paused', connected && !state.playing);
    setText(dom.sessionText, !connected ? '等待 QQ 音乐' : (state.playing ? 'QQ 音乐 · 播放中' : 'QQ 音乐 · 已暂停'));

    const countdownActive = !!state.countdownActive;
    const iconPaused = countdownActive || (!state.playing && !state.loopReplayPending);
    dom.iconPlay.classList.toggle('hidden', !iconPaused);
    dom.iconPause.classList.toggle('hidden', iconPaused);
    dom.playBtn.disabled = !connected;
    dom.playBtn.title = state.loopReplayPending ? '取消循环回跳并暂停' : countdownActive ? '立即继续' : (state.playing ? '暂停' : '播放');
    dom.playBtn.setAttribute('aria-label', dom.playBtn.title);

    const hasLyrics = hasReadyLyrics();
    const nav = selectedSentenceIndex();
    dom.prevBtn.disabled = !hasLyrics || nav <= 0;
    dom.nextBtn.disabled = !hasLyrics || nav >= state.totalSentences - 1;

    dom.loopToggle.disabled = !hasLyrics;
    dom.loopToggle.setAttribute('aria-checked', String(!!state.loopEnabled));
    dom.loopToggle.title = state.loopEnabled ? '关闭单句循环' : '开启单句循环';
    dom.loopToggle.setAttribute('aria-label', dom.loopToggle.title);
    dom.autopauseToggle.setAttribute('aria-checked', String(!!state.autoPauseEnabled));
    dom.loopToggle.classList.toggle('on', !!state.loopEnabled);
    dom.autopauseToggle.classList.toggle('on', !!state.autoPauseEnabled);
    dom.bilingualToggle.disabled = !hasLyrics || !state.lyricsHasSecondary;
    dom.bilingualToggle.setAttribute('aria-checked', String(!!state.bilingualEnabled));
    dom.bilingualToggle.classList.toggle('on', !!state.bilingualEnabled);
    dom.bilingualToggle.title = state.lyricsHasSecondary
      ? (state.bilingualEnabled ? '关闭译文/拼音第二行' : '显示译文/拼音第二行')
      : '当前歌曲没有可用的译文或粤语拼音';
    syncBilingualClass();

    const seconds = Math.round(Number(state.pauseSeconds) || 5);
    setText(dom.pauseSeconds, String(seconds));
    setText(dom.pauseBadgeSeconds, String(seconds));
    dom.pauseMinus.disabled = seconds <= 1;
    dom.pausePlus.disabled = seconds >= 30;
    dom.loopBadge.classList.toggle('hidden', !state.loopEnabled);
    dom.pauseBadge.classList.toggle('hidden', !state.autoPauseEnabled);

    updateModeCopy();

    updateHotkeyState();
    updateTopmostState();
    updateCountdownState();
    updateNavigationUi(nav, hasLyrics);

    syncLyricsView();
    updateSentenceListHighlight();
    const replayRestarted = state.loopReplayEpoch !== previousReplayEpoch;
    if (replayRestarted) resetLoopPresentation();
    syncLyricBrowse();
    acceptVisualSnapshot({ reset: replayRestarted, allowDuringReplay: replayRestarted });
  }

  function updateNavigationUi(navIndex, hasLyrics) {
    const prevIndex = hasLyrics ? (navIndex >= 0 ? navIndex : state.activeSentence) : -1;
    dom.prevBtn.disabled = !hasLyrics || prevIndex <= 0;
    dom.nextBtn.disabled = !hasLyrics || (navIndex >= 0 ? navIndex : prevIndex) >= state.totalSentences - 1;
  }

  function updateModeCopy() {
    const loop = !!state.loopEnabled;
    const autoPause = !!state.autoPauseEnabled;
    const seconds = Math.round(Number(state.pauseSeconds) || 5);
    const loopNumber = state.loopSentence >= 0 ? state.loopSentence + 1 : 1;

    let status = '自由播放';
    let tip = '自由播放：不打断 QQ 音乐。需要跟唱练习时再打开循环或句末停顿。';
    if (loop && autoPause) {
      status = '循环 + 停顿';
      tip = `第 ${loopNumber} 句唱完后暂停 ${seconds} 秒，再回到本句开头重唱。`;
    } else if (loop) {
      status = '单句循环';
      tip = `第 ${loopNumber} 句唱完后自动回到句首，反复练习这一句。`;
    } else if (autoPause) {
      status = '句末停顿';
      tip = `每唱完一句自动暂停 ${seconds} 秒，然后继续播放下一句。`;
    }

    setText(dom.modeStatus, status);
    dom.modeStatus.classList.toggle('active', loop);
    dom.modeStatus.classList.toggle('amber', autoPause && !loop);
    setText(dom.modeTip, tip);
  }

  function updateHotkeyState() {
    const prev = state.hotkeys && state.hotkeys.prev ? state.hotkeys.prev : defaultHotkeys.prev;
    const next = state.hotkeys && state.hotkeys.next ? state.hotkeys.next : defaultHotkeys.next;
    setText(dom.hotkeyChipText, `${prev.label}  /  ${next.label}`);
    dom.hotkeyChip.title = `上一句：${prev.label}　下一句：${next.label}（点击修改）`;
    dom.hotkeyChip.classList.toggle('has-error', !!state.hotkeysError);
    dom.hotkeyBanner.classList.toggle('hidden', !state.hotkeysError);
    if (state.hotkeysError) setText(dom.hotkeyBannerText, state.hotkeysError);
  }

  function updateTopmostState() {
    dom.topmostBtn.setAttribute('aria-pressed', String(!!state.topmost));
    dom.topmostBtn.title = state.topmost ? '取消窗口置顶' : '窗口置顶';
  }

  function updateCountdownState() {
    if (!state.countdownActive) {
      countdownLocal.active = false;
      dom.countdown.classList.add('hidden');
      return;
    }

    const remaining = Math.max(0, Number(state.countdownRemainingMs) || 0);
    const totalMs = Math.max(1000, (Number(state.pauseSeconds) || 5) * 1000);
    if (!countdownLocal.active) {
      countdownLocal.active = true;
      countdownLocal.endAt = performance.now() + remaining;
      countdownLocal.totalMs = Math.max(totalMs, remaining);
    } else {
      const localRemaining = Math.max(0, countdownLocal.endAt - performance.now());
      if (Math.abs(localRemaining - remaining) > 350) {
        countdownLocal.endAt = performance.now() + remaining;
      }
      countdownLocal.totalMs = Math.max(totalMs, remaining);
    }
    countdownLocal.mode = state.countdownMode || 'resume';

    dom.countdown.classList.remove('hidden');
    const isLoop = countdownLocal.mode === 'loop';
    setText(dom.countdownTitle, isLoop ? '循环回放倒计时' : '休息一下，马上继续');
    setText(dom.countdownSub, isLoop ? '倒计时结束后回到本句开头' : '倒计时结束后自动播放下一句');
  }

  function updateCountdownFrame() {
    if (!countdownLocal.active) return;
    const remaining = Math.max(0, countdownLocal.endAt - performance.now());
    setText(dom.countdownNum, (remaining / 1000).toFixed(1));
    const fraction = clamp(remaining / Math.max(1, countdownLocal.totalMs), 0, 1);
    dom.countdownRing.style.setProperty('--remaining', fraction.toFixed(3));
  }

  // ------------------------------------------------------------------ host messages


  let windowChrome = { maximized: true, fullscreen: false };

  function updateWindowChrome(message) {
    windowChrome = { maximized: !!message.maximized, fullscreen: !!message.fullscreen };
    const restoring = windowChrome.maximized || windowChrome.fullscreen;
    dom.windowMaximizeIcon.classList.toggle('hidden', restoring);
    dom.windowRestoreIcon.classList.toggle('hidden', !restoring);
    const maximizeLabel = windowChrome.fullscreen ? '退出全屏' : restoring ? '还原窗口' : '最大化';
    dom.windowMaximize.title = maximizeLabel;
    dom.windowMaximize.setAttribute('aria-label', maximizeLabel);
    dom.windowFullscreen.title = windowChrome.fullscreen ? '退出全屏（Esc）' : '全屏（F11）';
    dom.windowFullscreen.setAttribute('aria-label', dom.windowFullscreen.title);
    dom.windowFullscreen.setAttribute('aria-pressed', String(windowChrome.fullscreen));
  }

  function bindWindowChrome() {
    dom.windowMinimize.addEventListener('click', () => send({ type: 'windowMinimize' }));
    dom.windowMaximize.addEventListener('click', () => send({ type: 'windowMaximize' }));
    dom.windowFullscreen.addEventListener('click', () => send({ type: 'windowFullScreen' }));
    dom.windowClose.addEventListener('click', () => send({ type: 'windowClose' }));

    // Only empty/branding header space can move the native window. All real
    // buttons retain their normal click behavior, including settings/always-on-top.
    const canDrag = event => event.target instanceof Element &&
      !event.target.closest('button, input, select, textarea, a, [role="button"], [contenteditable="true"]');
    dom.topbar.addEventListener('pointerdown', event => {
      if (!event.isPrimary || event.button !== 0 || !canDrag(event) ||
          windowChrome.fullscreen) return;
      if (event.detail > 1) return;
      event.preventDefault();
      send({ type: 'windowDrag' });
    });
    dom.topbar.addEventListener('dblclick', event => {
      if (!canDrag(event) || windowChrome.fullscreen) return;
      event.preventDefault();
      send({ type: 'windowMaximize' });
    });

    window.addEventListener('keydown', event => {
      if (event.defaultPrevented || event.repeat || modal.open || modal.saving) return;
      const target = event.target;
      if (target instanceof Element &&
          target.closest('input, textarea, select, [contenteditable="true"]')) return;
      if (event.key === 'F11' && !event.ctrlKey && !event.altKey && !event.metaKey) {
        event.preventDefault();
        send({ type: 'windowFullScreen' });
      } else if (event.key === 'Escape' && windowChrome.fullscreen) {
        event.preventDefault();
        send({ type: 'windowExitFullScreen' });
      }
    }, true);
  }

  function handleHostMessage(raw) {
    let message = raw;
    if (typeof message === 'string') {
      try { message = JSON.parse(message); } catch { return; }
    }
    if (!message || typeof message !== 'object' || !message.type) return;

    switch (message.type) {
      case 'windowChrome':
        updateWindowChrome(message);
        break;
      case 'state':
        updateState(message);
        break;
      case 'lyrics':
        resetRenderedLyric();
        listManualUntil = 0;
        lyrics = message.lyrics || null;
        activeRenderKey = null;
        emptyKind = null;
        lastScrolledActive = -2;
        lastListHighlightKey = null;
        syncBilingualClass();
        buildSentenceList();
        syncLyricsView();
        updateSentenceListHighlight(true);
        acceptVisualSnapshot({ reset: true });
        break;
      case 'lyricsCleared':
        lyrics = null;
        clearLyricsDom();
        syncBilingualClass();
        syncLyricsView();
        break;
      case 'notice':
        toast(message.kind || 'info', message.message || '');
        break;
      case 'hotkeyResult':
        handleHotkeyResult(message);
        break;
      default:
        break;
    }
  }

  // ------------------------------------------------------------------ settings modal

  function showSettingsPage(page) {
    if (modal.saving) return;
    modal.side = null;
    updateCaptureFields();
    for (const tab of dom.settingsTabs.querySelectorAll('[role="tab"]')) {
      const selected = tab.dataset.page === page;
      tab.setAttribute('aria-selected', String(selected));
      tab.tabIndex = selected ? 0 : -1;
      document.getElementById(tab.getAttribute('aria-controls')).classList.toggle('hidden', !selected);
    }
  }

  function openSettings(event) {
    settingsTrigger = event && event.currentTarget instanceof HTMLElement ? event.currentTarget : dom.settingsBtn;
    modal.open = true;
    modal.side = null;
    modal.saving = false;
    clearSaveTimer();
    modal.pending.prev = captureFromState(state.hotkeys && state.hotkeys.prev);
    modal.pending.next = captureFromState(state.hotkeys && state.hotkeys.next);
    dom.settingsModal.classList.remove('hidden');
    showSettingsPage(settingsTrigger === dom.hotkeyChip || settingsTrigger === dom.hotkeyBannerBtn ? 'hotkeys' : 'function');
    dom.app.inert = true;
    dom.settingsClose.focus();
    dom.settingsSave.disabled = false;
    dom.settingsSave.textContent = '保存快捷键';
    showModalError('');
    updateCaptureFields();
  }

  function closeSettings() {
    modal.open = false;
    modal.side = null;
    modal.saving = false;
    clearSaveTimer();
    dom.settingsModal.classList.add('hidden');
    dom.app.inert = false;
    if (settingsTrigger && settingsTrigger.isConnected) settingsTrigger.focus();
    settingsTrigger = null;
    dom.settingsSave.disabled = false;
    dom.settingsSave.textContent = '保存快捷键';
    dom.capturePrev.classList.remove('capturing');
    dom.captureNext.classList.remove('capturing');
  }

  function clearSaveTimer() {
    if (modal.saveTimer) {
      window.clearTimeout(modal.saveTimer);
      modal.saveTimer = null;
    }
  }

  function updateCaptureFields() {
    for (const side of ['prev', 'next']) {
      const field = side === 'prev' ? dom.capturePrev : dom.captureNext;
      const button = side === 'prev' ? dom.capturePrevBtn : dom.captureNextBtn;
      const label = side === 'prev' ? dom.capturePrevLabel : dom.captureNextLabel;
      const capturing = modal.side === side;
      field.classList.toggle('capturing', capturing);
      button.textContent = capturing ? '按下按键' : '修改';
      button.disabled = modal.saving;
      label.textContent = capturing ? '请按下新的组合键…' : formatCapture(modal.pending[side]);
    }
  }

  function showModalError(message) {
    dom.settingsError.textContent = message || '';
    dom.settingsError.classList.toggle('hidden', !message);
  }

  function startCapture(side) {
    if (modal.saving) return;
    modal.side = modal.side === side ? null : side;
    showModalError('');
    updateCaptureFields();
  }

  function handleCaptureKey(event) {
    if (!modal.open) return;
    if (modal.side === null) {
      if (event.key === 'Escape') {
        event.preventDefault();
        event.stopPropagation();
        closeSettings();
      }
      return;
    }

    if (['Control', 'Alt', 'Shift', 'Meta'].includes(event.key)) return;
    event.preventDefault();
    event.stopPropagation();

    if (event.key === 'Escape') {
      modal.side = null;
      showModalError('');
      updateCaptureFields();
      return;
    }

    const side = modal.side;
    const capture = {
      code: event.code,
      ctrl: event.ctrlKey,
      alt: event.altKey,
      shift: event.shiftKey,
      win: event.metaKey,
    };
    if (!isValidCapture(capture)) {
      showModalError('为避免影响打字，请使用 Ctrl / Alt / Win 组合键，或单独使用 F1–F24。');
      return;
    }
    modal.pending[side] = capture;
    modal.side = null;
    showModalError('');
    updateCaptureFields();
  }

  function saveSettings() {
    if (modal.saving) return;
    const prev = modal.pending.prev;
    const next = modal.pending.next;
    if (!prev || !next || !prev.code || !next.code) {
      showModalError('请先为上一句和下一句都录入快捷键。');
      return;
    }
    if (!isValidCapture(prev) || !isValidCapture(next)) {
      showModalError('快捷键需要包含 Ctrl / Alt / Win，或使用 F1–F24。');
      return;
    }
    if (prev.code === next.code && prev.ctrl === next.ctrl && prev.alt === next.alt &&
        prev.shift === next.shift && prev.win === next.win) {
      showModalError('上一句和下一句不能使用同一个快捷键。');
      return;
    }
    modal.saving = true;
    modal.side = null;
    showModalError('');
    dom.settingsSave.disabled = true;
    dom.settingsSave.textContent = '保存中…';
    updateCaptureFields();
    send({ type: 'setHotkeys', prev, next });
    clearSaveTimer();
    modal.saveTimer = window.setTimeout(() => {
      if (!modal.open) return;
      modal.saving = false;
      dom.settingsSave.disabled = false;
      dom.settingsSave.textContent = '保存快捷键';
      updateCaptureFields();
      showModalError('保存超时，请重试。');
    }, 3000);
  }

  function handleHotkeyResult(message) {
    clearSaveTimer();
    if (!modal.open) return;
    modal.saving = false;
    dom.settingsSave.disabled = false;
    dom.settingsSave.textContent = '保存快捷键';
    updateCaptureFields();
    if (message.ok) {
      closeSettings();
    } else {
      showModalError(message.error || '快捷键保存失败，请换一个组合键。');
    }
  }

  // ------------------------------------------------------------------ events



  // Scroll browsing is independent of the live playback sentence and token map.
  // Only the explicit play button sends a player-control message.
  let browseUi = null;
  let browseIndex = null;
  let browseTrackKey = '';
  let browseRenderedActive = -2;
  let browseWordEls = new Map();
  let browseAnimation = null;
  let browseWheelSum = 0;
  let browseWheelAt = -Infinity;
  let browseStepAt = -Infinity;
  let browseReturnTimer = 0;

  function armBrowseReturn() {
    clearTimeout(browseReturnTimer);
    if (browseIndex !== null) browseReturnTimer = setTimeout(closeLyricBrowse, 4000);
  }

  function makeBrowseUi() {
    const layer = document.createElement('div');
    layer.className = 'lyric-browse-layer hidden';
    layer.setAttribute('aria-label', '浏览歌词');

    const prev = document.createElement('div');
    prev.className = 'browse-neighbor';
    const center = document.createElement('div');
    center.className = 'browse-center';
    const play = document.createElement('button');
    play.className = 'browse-play';
    play.type = 'button';
    const triangle = document.createElement('span');
    triangle.className = 'browse-triangle';
    triangle.setAttribute('aria-hidden', 'true');
    triangle.textContent = '▶';
    const time = document.createElement('span');
    time.className = 'browse-start-time';
    play.append(triangle, time);

    const current = document.createElement('div');
    current.className = 'browse-current';
    const back = document.createElement('button');
    back.type = 'button';
    back.className = 'browse-return';
    back.textContent = '返回当前';
    back.title = '返回正在播放的歌词';
    center.append(play, current, back);

    const next = document.createElement('div');
    next.className = 'browse-neighbor';
    layer.append(prev, center, next);
    dom.activeLineWrap.appendChild(layer);
    browseUi = { layer, prev, center, current, next, play, time, back };
    back.addEventListener('click', closeLyricBrowse);
    play.addEventListener('click', () => {
      if (browseIndex === null || browseTrackKey !== state.trackKey || !hasReadyLyrics() ||
          !lyrics.sentences[browseIndex]) return;
      const index = browseIndex;
      const trackKey = browseTrackKey;
      closeLyricBrowse();
      send({ type: 'playSentence', index, trackKey });
    });
  }

  function closeLyricBrowse() {
    clearTimeout(browseReturnTimer);
    browseReturnTimer = 0;
    if (browseAnimation) { browseAnimation.cancel(); browseAnimation = null; }
    browseIndex = null;
    browseTrackKey = '';
    browseRenderedActive = -2;
    browseWordEls.clear();
    browseWheelSum = 0;
    if (!browseUi) return;
    browseUi.layer.classList.add('hidden');
    dom.activeLineWrap.classList.remove('is-browsing');
    measureFocusLayout();
  }

  function renderBrowseSentence(element, index) {
    const sentence = lyrics && lyrics.sentences[index];
    element.classList.toggle('hidden', !sentence);
    element.classList.toggle('is-live', !!sentence && index === state.activeSentence);
    element.replaceChildren();
    if (!sentence) return;

    const main = document.createElement('div');
    main.className = 'browse-primary';
    if (index === state.activeSentence && Array.isArray(sentence.tokens) && sentence.tokens.some(t => t.kind === 'word' && t.text)) {
      // Display existing real-time token progress only for the live sentence.
      for (const token of sentence.tokens || []) {
        const text = token.text || '';
        if (token.kind !== 'word') {
          main.append(document.createTextNode(text || (token.kind === 'space' ? ' ' : '')));
          continue;
        }
        if (token.leadSpace && !main.textContent.endsWith(' ')) main.append(document.createTextNode(' '));
        const span = document.createElement('span');
        span.className = 'browse-live-token';
        span.textContent = text;
        span.style.setProperty('--p', '0%');
        main.appendChild(span);
        browseWordEls.set(token.index, span);
        if (token.trailSpace) main.append(document.createTextNode(' '));
      }
    } else {
      main.textContent = suppliedUntimedText(sentence, sentence.tokens || []) || sentence.plainText || sentence.text || '';
    }
    element.appendChild(main);
    if (sentence.secondaryText) {
      const secondary = document.createElement('div');
      secondary.className = 'browse-secondary';
      secondary.textContent = sentence.secondaryText;
      element.appendChild(secondary);
    }
  }

  function renderLyricBrowse(direction = 0) {
    if (browseIndex === null || !browseUi || !hasReadyLyrics() || browseTrackKey !== state.trackKey) {
      closeLyricBrowse();
      return;
    }
    const sentence = lyrics.sentences[browseIndex];
    if (!sentence) { closeLyricBrowse(); return; }
    browseWordEls.clear();
    renderBrowseSentence(browseUi.prev, browseIndex - 1);
    renderBrowseSentence(browseUi.current, browseIndex);
    renderBrowseSentence(browseUi.next, browseIndex + 1);
    setText(browseUi.time, formatTime(sentence.startMs));
    browseUi.play.title = '从 ' + formatTime(sentence.startMs) + ' 播放这句';
    browseUi.play.setAttribute('aria-label', browseUi.play.title);
    cancelRowMotion();
    browseUi.layer.classList.remove('hidden');
    dom.activeLineWrap.classList.add('is-browsing');
    browseRenderedActive = state.activeSentence;
    if (!state.loopReplayPending && browseWordEls.size) {
      updateWordProgress(visualClock.identity === visualIdentity() && Number.isFinite(visualClock.lastPaint) ? visualClock.lastPaint : Number(state.positionMs) || 0);
    }
    if (browseAnimation) { browseAnimation.cancel(); browseAnimation = null; }
    if (direction && !reduceMotion()) {
      browseAnimation = browseUi.layer.animate([
        { transform: 'translateY(' + (direction * 17) + 'px)', opacity: .67 },
        { transform: 'translateY(0)', opacity: 1 },
      ], { duration: 160, easing: 'cubic-bezier(.2,.7,.2,1)', fill: 'none' });
    }
  }

  function syncLyricBrowse() {
    if (browseIndex === null) return;
    if (!hasReadyLyrics() || !state.connected || state.trackKey !== browseTrackKey) closeLyricBrowse();
    else if (browseRenderedActive !== state.activeSentence) renderLyricBrowse();
  }

  function handleLyricWheel(event) {
    if (event.ctrlKey || event.altKey || event.metaKey || event.shiftKey ||
        !hasReadyLyrics() || Math.abs(event.deltaX) >= Math.abs(event.deltaY) || !event.deltaY) return;

    if (browseIndex !== null) armBrowseReturn(); // Include touchpad micro-scrolls and list boundaries.
    const direction = event.deltaY > 0 ? 1 : -1;
    const base = browseIndex === null ? Math.max(-1, state.activeSentence) : browseIndex;
    const next = clamp(base + direction, 0, lyrics.sentences.length - 1);
    if (next === base) return;
    event.preventDefault();

    const now = performance.now();
    if (now - browseWheelAt > 180 || Math.sign(browseWheelSum) !== direction) browseWheelSum = 0;
    browseWheelAt = now;
    const units = event.deltaMode === 1 ? 19 : event.deltaMode === 2 ? Math.max(50, dom.activeLineWrap.clientHeight) : 1;
    browseWheelSum += event.deltaY * units;
    if (Math.abs(browseWheelSum) < 34 || now - browseStepAt < 95) return;

    browseWheelSum = 0;
    browseStepAt = now;
    browseIndex = next;
    browseTrackKey = state.trackKey;
    armBrowseReturn();
    renderLyricBrowse(direction);
  }

  function bindUi() {
    bindWindowChrome();
    makeBrowseUi();
    dom.activeLineWrap.addEventListener('wheel', handleLyricWheel, { passive: false });
    bindProgressSlider();
    dom.listToggle.addEventListener('click', toggleList);
    dom.sentenceList.addEventListener('wheel', postponeListFollow, { passive: true });
    dom.sentenceList.addEventListener('pointerdown', () => { listPointerActive = true; postponeListFollow(); });
    const releaseListPointer = () => {
      if (!listPointerActive) return;
      listPointerActive = false;
      listManualUntil = performance.now() + 4500;
    };
    window.addEventListener('pointerup', releaseListPointer);
    window.addEventListener('pointercancel', releaseListPointer);
    window.addEventListener('blur', releaseListPointer);
    dom.sentenceList.addEventListener('keydown', event => {
      if (['ArrowUp', 'ArrowDown', 'PageUp', 'PageDown', 'Home', 'End'].includes(event.key)) postponeListFollow();
    });

    dom.layout.addEventListener('transitionend', event => {
      if (event.target === dom.layout && event.propertyName === 'grid-template-columns' && !listCollapsed) {
        scrollSentenceIntoView(state.activeSentence, { force: true, immediate: true });
      }
    });
    dom.baseColor.addEventListener('input', () => { appearance.base = dom.baseColor.value; applyAppearance(); });
    dom.baseColor.addEventListener('change', saveAppearance);
    dom.sungColor.addEventListener('input', () => { appearance.sung = dom.sungColor.value; applyAppearance(); });
    dom.sungColor.addEventListener('change', saveAppearance);
    dom.resetColors.addEventListener('click', () => {
      appearance.base = appearanceDefaults.base;
      appearance.sung = appearanceDefaults.sung;
      applyAppearance();
      saveAppearance();
    });
    dom.pictureOpacity.addEventListener('input', () => {
      appearance.opacity = Number(dom.pictureOpacity.value);
      applyAppearance();
    });
    dom.pictureOpacity.addEventListener('change', saveAppearance);
    dom.timelineVisibility.addEventListener('change', () => {
      appearance.timeline = dom.timelineVisibility.checked;
      applyAppearance();
      saveAppearance();
    });
    dom.starEffects.addEventListener('change', () => {
      appearance.stars = dom.starEffects.checked;
      applyAppearance();
      saveAppearance();
    });
    dom.lyricLayoutMode.addEventListener('change', () => {
      appearance.lines = Number(dom.lyricLayoutMode.value);
      applyAppearance();
      saveAppearance();
    });
    dom.lyricFontScale.addEventListener('input', () => {
      cancelRowMotion();
      appearance.fontScale = Number(dom.lyricFontScale.value) / 100;
      applyAppearance();
    });
    dom.lyricFontScale.addEventListener('change', saveAppearance);
    dom.resetFontScale.addEventListener('click', () => {
      cancelRowMotion();
      appearance.fontScale = appearanceDefaults.fontScale;
      applyAppearance();
      saveAppearance();
    });
    dom.choosePicture.addEventListener('click', () => dom.pictureFile.click());
    dom.pictureFile.addEventListener('change', choosePicture);
    dom.clearPicture.addEventListener('click', clearPicture);

    dom.playBtn.addEventListener('click', () => send({ type: 'togglePlay' }));
    dom.prevBtn.addEventListener('click', () => send({ type: 'prevSentence' }));
    dom.nextBtn.addEventListener('click', () => send({ type: 'nextSentence' }));
    dom.countdownResume.addEventListener('click', () => send({ type: 'togglePlay' }));
    dom.emptyRetry.addEventListener('click', () => send({ type: 'retryLyrics' }));

    dom.loopToggle.addEventListener('click', () => {
      if (!hasReadyLyrics()) return;
      send({ type: 'setLoop', enabled: !state.loopEnabled });
    });
    dom.autopauseToggle.addEventListener('click', () => {
      send({ type: 'setAutoPause', enabled: !state.autoPauseEnabled });
    });
    dom.bilingualToggle.addEventListener('click', () => {
      if (!hasReadyLyrics() || !state.lyricsHasSecondary) return;
      send({ type: 'setBilingual', enabled: !state.bilingualEnabled });
    });
    dom.pauseMinus.addEventListener('click', () => {
      send({ type: 'setPauseSeconds', value: clamp(Math.round(Number(state.pauseSeconds) || 5) - 1, 1, 30) });
    });
    dom.pausePlus.addEventListener('click', () => {
      send({ type: 'setPauseSeconds', value: clamp(Math.round(Number(state.pauseSeconds) || 5) + 1, 1, 30) });
    });

    dom.topmostBtn.addEventListener('click', () => send({ type: 'setTopmost', enabled: !state.topmost }));
    dom.settingsTabs.addEventListener('click', event => {
      const tab = event.target.closest('[role="tab"]');
      if (tab) showSettingsPage(tab.dataset.page);
    });
    dom.settingsTabs.addEventListener('keydown', event => {
      if (!['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(event.key) || modal.saving) return;
      const tabs = [...dom.settingsTabs.querySelectorAll('[role="tab"]')];
      const current = tabs.indexOf(document.activeElement);
      if (current < 0) return;
      event.preventDefault();
      const index = event.key === 'Home' ? 0 : event.key === 'End' ? tabs.length - 1 :
        (current + (event.key === 'ArrowRight' ? 1 : -1) + tabs.length) % tabs.length;
      showSettingsPage(tabs[index].dataset.page);
      tabs[index].focus();
    });
    dom.hotkeyChip.addEventListener('click', openSettings);
    dom.settingsBtn.addEventListener('click', openSettings);
    dom.hotkeyBannerBtn.addEventListener('click', openSettings);

    dom.capturePrevBtn.addEventListener('click', () => startCapture('prev'));
    dom.captureNextBtn.addEventListener('click', () => startCapture('next'));
    dom.settingsClose.addEventListener('click', closeSettings);
    dom.settingsCancel.addEventListener('click', closeSettings);
    dom.settingsBackdrop.addEventListener('click', closeSettings);
    dom.settingsSave.addEventListener('click', saveSettings);

    window.addEventListener('keydown', handleCaptureKey, true);

    window.addEventListener('keydown', (event) => {
      if (modal.open || modal.saving) return;
      if (event.defaultPrevented || event.repeat) return;
      if (event.ctrlKey || event.altKey || event.metaKey) return;
      const target = event.target;
      const tag = target && target.tagName ? target.tagName.toLowerCase() : '';
      if (tag === 'input' || tag === 'textarea' || tag === 'select' || (target && target.isContentEditable)) return;

      if (event.code === 'Space') {
        if (tag === 'button') return;
        if (!state.connected) return;
        event.preventDefault();
        send({ type: 'togglePlay' });
      } else if (event.key === '[') {
        event.preventDefault();
        send({ type: 'prevSentence' });
      } else if (event.key === ']') {
        event.preventDefault();
        send({ type: 'nextSentence' });
      }
    });

    window.addEventListener('keydown', (event) => {
      if (event.key === 'Escape' && modal.open && modal.side === null && !modal.saving) {
        closeSettings();
      }
    });
  }

  function init() {
    bindUi();
    window.addEventListener('resize', cancelRowMotion, { passive: true });
    document.addEventListener('visibilitychange', () => { if (document.hidden) cancelRowMotion(); });
    window.matchMedia('(prefers-reduced-motion: reduce)').addEventListener('change', event => {
      if (event.matches) { cancelRowMotion(); measureFocusLayout(); }
    });
    if (typeof ResizeObserver === 'function') {
      focusObserver = new ResizeObserver(measureFocusLayout);
      for (const el of [dom.activeLineWrap, dom.activeLinePanel, dom.previousLineRow, dom.nextLineRow]) focusObserver.observe(el);
    }
    readAppearance();
    applyAppearance();
    void restorePicture();
    if (webview) webview.addEventListener('message', (event) => handleHostMessage(event.data));
    else window.addEventListener('message', (event) => handleHostMessage(event.data));
    window.setInterval(updateCountdownFrame, 50);
    updateState(state);
    // Small read-only test hook for local QA; it cannot reach the host except via send().
    window.__lyrisync = {
      getState: () => JSON.parse(JSON.stringify(state)),
      getLyrics: () => lyrics,
    };
    send({ type: 'ready' });
  }

  init();
})();
