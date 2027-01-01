(() => {
  'use strict';
  // Original compact vector silhouettes. These fixed paints deliberately do
  // not depend on the user's lyric colors or on locally installed fonts.
  const head = (x, y, rx = 4.65, ry = 3.35) =>
    '<ellipse cx="' + x + '" cy="' + y + '" rx="' + rx + '" ry="' + ry +
    '" transform="rotate(-22 ' + x + ' ' + y + ')" fill="currentColor"/>';
  const stem = (x, y, top) => '<path d="M' + x + ' ' + y + 'V' + top +
    '" fill="none" stroke="currentColor" stroke-width="2.1" stroke-linecap="round"/>';
  const ink = d => '<path d="' + d + '" fill="currentColor"/>';
  const variants = [
    ['#e1e5e9', head(12,25) + stem(15.8,23.5,5.4)],
    ['#b5cde5', head(10.5,25) + stem(14.3,23.5,5.4) +
      ink('M14.3 5.2C17.4 7.3 21.9 8.1 24 10.5C26.1 12.8 26.3 16 24.1 18.2C24.6 14.2 20.9 12.5 14.3 10.7Z')],
    ['#dcc9a5', head(7.7,25.2,4.5,3.2) + head(23.2,21.7,4.5,3.2) +
      stem(11.45,23.8,9.9) + stem(26.95,20.35,6.4) +
      ink('M10.4 8.8L28 4.85L28 8L10.4 12Z')],
    ['#c9bfe3', head(10.3,25.8) + stem(14.2,24.2,4.1) +
      ink('M14.2 3.9C16.9 6.3 22.3 6.42 24.7 10.3C25.6 11.7 25.3 13.6 24.1 15C24 10.8 18.3 10.15 14.2 9.2Z') +
      ink('M14.2 11.1C16.9 13.5 21.6 13.3 23.7 16.4C24.8 18 24.6 19.8 23.4 21.4C23 17.35 18.9 16.25 14.2 16.1Z')],
    ['#b9d5d6', head(7.6,25.4,4.5,3.2) + head(23.1,21.9,4.5,3.2) +
      stem(11.4,24,9.55) + stem(26.95,20.55,5.95) +
      ink('M10.35 8.5L28 4.65L28 7.5L10.35 11.4Z') +
      ink('M10.35 14L28 10.05L28 12.9L10.35 16.75Z')],
  ];

  // Every actual word onset has one brief, fixed media-time pulse.
  const lifetimeMs = 320;
  const takeoffMs = 58;
  const fadeMs = 115;
  let enabled = false;
  let node = null; // At most one note is ever visible, independent of word count.
  let variant = -1;
  const centerShifts = [4.5, 1.1, 1.3, 1.4, 1.3];
  const shapes = new Map();
  const clamp = (x, low, high) => Math.min(high, Math.max(low, x));
  const smooth = x => { const t = clamp(x, 0, 1); return t*t*(3-2*t); };

  function hide() {
    // Do not rely on SVGElement.hidden, which varies across WebView versions.
    if (node && !node.hasAttribute('hidden')) node.setAttribute('hidden', '');
  }

  function setEnabled(value) {
    enabled = value === true;
    if (!enabled && node) {
      node.remove();
      node = null;
      variant = -1;
    }
  }

  function create(container) {
    node = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    node.id = 'lyric-note-particle';
    node.classList.add('lyric-note-particle');
    node.setAttribute('viewBox', '0 0 34 34');
    node.setAttribute('aria-hidden', 'true');
    node.setAttribute('focusable', 'false');
    node.setAttribute('hidden', '');
    container.appendChild(node);
    return node;
  }

  // Use each vector's measured ink bounds, plus its stem's stroke. Rotate
  // those bounds with the actual angle rather than the entire invisible SVG box.
  function inkEnvelope(el, current, angle) {
    let box = shapes.get(current);
    if (!box) {
      const r = el.firstElementChild.getBBox();
      if (r.width > 0 && r.height > 0) {
        const s = centerShifts[current], pad = 1.15;
        box = { left: (r.x+s-pad-17)/34, right: (r.x+r.width+s+pad-17)/34,
          top: (r.y-pad-17)/34, bottom: (r.y+r.height+pad-17)/34 };
        shapes.set(current, box);
      } else box = { left: -.43, right: .43, top: -.44, bottom: .44 };
    }
    const a = angle * Math.PI/180, c = Math.cos(a), s = Math.sin(a);
    const xs = [], ys = [];
    for (const x of [box.left, box.right]) for (const y of [box.top, box.bottom]) {
      xs.push(x*c-y*s);
      ys.push(x*s+y*c);
    }
    return { left: Math.min(...xs), right: Math.max(...xs),
      top: Math.min(...ys), bottom: Math.max(...ys) };
  }

  // Read the previous visible lyric ink once per paint; a much narrower
  // actual note may fit a tight three-line slot even when its full SVG
  // rectangle could not. The overlay never consumes layout space.
  function previousInk(previous, wordTop, desired) {
    if (!previous || previous.classList.contains('hidden') || !previous.offsetHeight) return [];
    const bounds = previous.getBoundingClientRect();
    if (bounds.bottom < wordTop - desired - 12 || bounds.top >= wordTop) return [];
    const result = [];
    for (const item of previous.querySelectorAll('.word-row, .word-meta, .secondary-text, .token-punct')) {
      const r = item.getBoundingClientRect();
      if (r.height > 0 && r.width > 0 && r.top < wordTop && r.bottom > wordTop - desired - 12) result.push(r);
    }
    return result;
  }

  function fitAt(x, desired, envelope, bottom, readingTop, obstacles) {
    const height = envelope.bottom-envelope.top;
    function room(size) {
      const left = x + size*envelope.left - .6;
      const right = x + size*envelope.right + .6;
      let top = readingTop + .75;
      for (const r of obstacles) if (r.left < right && r.right > left) top = Math.max(top, r.bottom + .6);
      return bottom - top;
    }
    let size = desired;
    if (room(size) < size*height) {
      let low = 0, high = desired;
      for (let i = 0; i < 7; i++) {
        const mid = (low+high)/2;
        if (room(mid) >= mid*height) low = mid; else high = mid;
      }
      size = low;
    }
    return { x, size, rise: Math.min(9, Math.max(0, room(size)-size*height)), inkHeight: size*height };
  }

  function paint({ container, word, previous, ordinal, elapsed, duration }) {
    if (!enabled || !word?.isConnected || !(duration > 0) || !Number.isFinite(elapsed) || elapsed < 0 || elapsed >= lifetimeMs) { hide(); return; }
    const area = container.getBoundingClientRect();
    const rect = word.getBoundingClientRect();
    const clip = word.closest('.lyric-viewport')?.getBoundingClientRect();
    if (!clip || rect.height < 1 || area.height < 1 || rect.top <= area.top + 3 || rect.top > area.bottom) { hide(); return; }
    const visibleLeft = Math.max(area.left, clip.left, rect.left);
    const visibleRight = Math.min(area.right, clip.right, rect.right);
    if (visibleRight - visibleLeft < 3) { hide(); return; }

    // A very long current token can itself be wider than the screen:
    // keep the note above its visible, currently sung portion.
    // Keep the text anchor tied to the word's actual position, not the
    // independent short particle lifetime.
    const wordProgress = clamp(elapsed / duration,0,1);
    const center = (rect.left + rect.right) / 2;
    const sungX = rect.left + rect.width * wordProgress;
    const desired = clamp(rect.height * .55, 17, 25);
    const half = desired / 2;
    const x = clamp(rect.width > clip.width * .65 ? sungX : center,
        Math.max(area.left, clip.left) + half + 2, Math.min(area.right, clip.right) - half - 2);
    if (visibleRight < x - half || visibleLeft > x + half) { hide(); return; }

    // A quick ease-out makes even a very short real token visible in its
    // first frames. The rest of the effect always follows the same brief
    // envelope, irrespective of a sustained vowel or a longer word.
    // A subsequent timed word can immediately take over the single node.
    const t = clamp(elapsed / takeoffMs, 0, 1);
    const pop = 1 - (1-t)*(1-t)*(1-t);
    const fade = smooth((lifetimeMs - elapsed) / fadeMs);
    const drift = smooth(elapsed / lifetimeMs);
    const direction = ordinal % 2 ? 1 : -1;
    const current = ((ordinal % variants.length) + variants.length) % variants.length;
    const angle = direction * (-7 + 12 * drift);
    const el = node || create(container);
    if (variant !== current) {
      variant = current;
      el.style.color = variants[current][0];
      el.innerHTML = '<g transform="translate(' + centerShifts[current] + ' 0)">' + variants[current][1] + '</g>';
      el.dataset.noteVariant = String(current + 1);
      if (!shapes.has(current)) {
        // getBBox requires a rendered SVG. This synchronous measurement is
        // invisible, and the node is hidden again if no safe room is found.
        el.style.opacity = '0';
        el.removeAttribute('hidden');
      }
    }
    const envelope = inkEnvelope(el, current, angle);
    const obstacles = previousInk(previous, rect.top, desired);
    // Account for concurrent 2px current-word highlight lift.
    const bottom = rect.top - 2.5;
    const driftX = direction*2.2*drift;
    const centerX = x + driftX;
    let fit = fitAt(centerX, desired, envelope, bottom, area.top, obstacles);
    // A compact previous row may contain a small inter-word space. A
    // slight sidestep within the current token makes better use of the gap.
    if (fit.inkHeight < 10 && obstacles.length) {
      const step = Math.min(8, (visibleRight-visibleLeft)*.23);
      for (const delta of [-step, step]) {
        const alternative = fitAt(clamp(centerX+delta, visibleLeft, visibleRight), desired,
          envelope, bottom, area.top, obstacles);
        if (alternative.inkHeight > fit.inkHeight + 2) fit = alternative;
      }
    }
    if (fit.inkHeight < 3.5) { hide(); return; }
    const scale = (.55 + .45 * pop) * fit.size / 24;
    const y = bottom - fit.size*envelope.bottom - fit.rise*drift;
    el.style.transform = 'translate3d(' + (fit.x-12).toFixed(2) + 'px,' +
      (y-12).toFixed(2) + 'px,0) rotate(' + angle.toFixed(2) + 'deg) scale(' + scale.toFixed(3) + ')';
    el.style.opacity = (.88 * pop * fade).toFixed(3);
    el.removeAttribute('hidden');
  }

  window.LyriSyncNoteParticles = { setEnabled, hide, paint, lifetimeMs };
})();
