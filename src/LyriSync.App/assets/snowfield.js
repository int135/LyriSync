// Original lightweight decorative snowfall; independent of lyrics/audio.
(() => {
  'use strict';
  const canvas = document.getElementById('background-snow');
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const controls = 'button,input,label,select,textarea,a,[contenteditable],[role=button],[role=switch],[role=dialog],.modal,.modal-backdrop,.progress-track,.timeline-seg,.sentence-row';
  // Drift preset, on a one-pixel crystal grid. Size and depth describe the
  // footprint of a snow crystal, not the size of an individual pixel.
  const density = .6, pixelSize = 1, flakeSize = 1, speed = 1;
  const windStrength = .25, swayStrength = .5, depthStrength = .6, twinkleStrength = .35;
  const opacity = 1, glow = .8, flakeColor = '#eaeaea';
  let enabled = false, lifetime = null, active = null, ctx = null, gradient = null;
  let w = 0, h = 0, ceiling = 0, terrainCeiling = 0;
  let terrain = new Float32Array(0), scratch = new Float32Array(0), caps = new Float32Array(0);
  let flakes = [], crystals = [], frameId = 0, timer = 0, last = 0, elapsed = 0;
  let pointer = null, previousX = null;
  const clamp = (v, lo, hi) => Math.max(lo, Math.min(hi, v));
  const capAt = u => ceiling * (.76 + .09 * Math.sin(u * 4.2 * Math.PI + .6) +
    .045 * Math.sin(u * 8.7 * Math.PI + 1.1));

  function shapeTerrain() {
    const old = terrain, oldCeiling = terrainCeiling;
    const count = clamp(Math.ceil(w / 14) + 1, 3, 180);
    terrain = new Float32Array(count);
    scratch = new Float32Array(count);
    caps = new Float32Array(count);
    for (let i = 0; i < count; i++) {
      const u = i / (count - 1);
      caps[i] = capAt(u);
      if (old.length && oldCeiling) {
        const position = u * (old.length - 1), j = Math.floor(position);
        const fraction = position - j;
        const value = old[j] * (1 - fraction) + old[Math.min(old.length - 1, j + 1)] * fraction;
        terrain[i] = Math.min(caps[i], value * ceiling / oldCeiling);
      } else {
        // Broad, low hills are visible from the start, then build naturally.
        terrain[i] = caps[i] * (.34 + .035 * Math.sin(u * 5.3 * Math.PI + .7));
      }
    }
    terrainCeiling = ceiling;
  }

  function makeCrystals() {
    // Four original small pixel crystals. Render the gentle glow once into
    // detached sprites, so the actual animation needs only one draw per flake.
    const patterns = [
      ['.#.', '###', '.#.'],
      ['..#..', '.#.#.', '#####', '.#.#.', '..#..'],
      ['...#...', '.#.#.#.', '..###..', '#######', '..###..', '.#.#.#.', '...#...'],
      ['....#....', '...###...', '..#.#.#..', '.#..#..#.', '#########',
        '.#..#..#.', '..#.#.#..', '...###...', '....#....'],
    ];
    const unit = pixelSize * flakeSize, padding = 2;
    crystals = patterns.map(pattern => {
      const sprite = document.createElement('canvas');
      sprite.width = sprite.height = pattern.length * unit + padding * 2;
      const ink = sprite.getContext('2d', { alpha: true });
      ink.fillStyle = flakeColor;
      ink.shadowColor = 'rgba(234,234,234,.40)';
      ink.shadowBlur = glow * 2;
      pattern.forEach((row, y) => {
        for (let x = 0; x < row.length; x++) {
          if (row[x] === '#') ink.fillRect(padding + x * unit, padding + y * unit, unit, unit);
        }
      });
      return sprite;
    });
  }

  function newFlake(initial = false) {
    const depth = Math.random();
    const fall = (22 + depth * 38) * speed;
    const crystal = depth > .94 ? 3 : depth > .79 ? 2 : depth > .50 ? 1 : 0;
    return {
      x: Math.random() * w, y: initial ? Math.random() * h : -2 - Math.random() * 48,
      depth, crystal, fall, wind: fall * windStrength,
      phase: Math.random() * Math.PI * 2,
    };
  }

  function resize() {
    if (!ctx) return;
    const oldW = w, oldH = h;
    w = Math.max(1, canvas.clientWidth);
    h = Math.max(1, canvas.clientHeight);
    ceiling = clamp(h * .045, 12, 36);
    const dpr = Math.min(1.5, window.devicePixelRatio || 1, 2100 / Math.max(w, h));
    canvas.width = Math.max(1, Math.round(w * dpr));
    canvas.height = Math.max(1, Math.round(h * dpr));
    ctx.setTransform(canvas.width / w, 0, 0, canvas.height / h, 0, 0);
    ctx.imageSmoothingEnabled = false;
    if (!crystals.length) makeCrystals();
    gradient = ctx.createLinearGradient(0, h - ceiling, 0, h);
    gradient.addColorStop(0, '#ffffff');
    gradient.addColorStop(1, '#f5f5f5');
    shapeTerrain();
    for (const flake of flakes) {
      if (oldW) flake.x *= w / oldW;
      if (oldH) flake.y *= h / oldH;
    }
    const count = clamp(Math.round(w * h * density / 4000), 36, 310);
    while (flakes.length < count) flakes.push(newFlake(true));
    flakes.length = count;
    draw();
  }

  function heightAt(x) {
    const position = clamp(x / w, 0, 1) * (terrain.length - 1);
    const i = Math.floor(position), j = Math.min(terrain.length - 1, i + 1);
    return terrain[i] + (terrain[j] - terrain[i]) * (position - i);
  }

  function deposit(x, depth) {
    const center = Math.round(clamp(x / w, 0, 1) * (terrain.length - 1));
    const amount = .78 + .38 * depth;
    // Spread each landing over several neighboring samples; never create spikes.
    for (let d = -2; d <= 2; d++) {
      const i = center + d;
      if (i < 0 || i >= terrain.length) continue;
      const weight = Math.exp(-d * d / 2.25);
      terrain[i] = Math.min(caps[i], terrain[i] + amount * weight);
    }
  }

  function diffuse(dt) {
    const blend = 1 - Math.exp(-dt * 1.2);
    for (let i = 0; i < terrain.length; i++) {
      const left = terrain[Math.max(0, i - 1)], right = terrain[Math.min(terrain.length - 1, i + 1)];
      scratch[i] = clamp(terrain[i] + ((left + right) / 2 - terrain[i]) * blend, 0, caps[i]);
    }
    const swap = terrain; terrain = scratch; scratch = swap;
  }

  function crest() {
    const step = w / (terrain.length - 1);
    ctx.moveTo(0, h - terrain[0]);
    for (let i = 1; i < terrain.length - 1; i++) {
      const x = i * step, y = h - terrain[i];
      ctx.quadraticCurveTo(x, y, x + step / 2, (y + h - terrain[i + 1]) / 2);
    }
    ctx.lineTo(w, h - terrain[terrain.length - 1]);
  }

  function draw() {
    if (!ctx || !terrain.length) return;
    ctx.clearRect(0, 0, w, h);
    ctx.fillStyle = gradient;
    ctx.beginPath(); crest(); ctx.lineTo(w, h); ctx.lineTo(0, h); ctx.closePath(); ctx.fill();
    // A restrained soft edge on the shallow white ground.
    ctx.beginPath(); crest();
    ctx.strokeStyle = 'rgba(221,229,232,.14)';
    ctx.lineWidth = .75;
    ctx.stroke();
    for (const flake of flakes) {
      const sprite = crystals[flake.crystal];
      if (!sprite) continue;
      // Brightness 1 / opacity 1 at the near plane, with depth attenuation
      // and a small individual twinkle. No edge fade.
      const depthOpacity = 1 - depthStrength * (1 - flake.depth);
      const twinkle = 1 - twinkleStrength * .22 * (1 - Math.sin(elapsed * .9 + flake.phase));
      ctx.globalAlpha = opacity * depthOpacity * twinkle;
      ctx.drawImage(sprite, Math.round(flake.x) - Math.floor(sprite.width / 2),
        Math.round(flake.y) - Math.floor(sprite.height / 2));
    }
    ctx.globalAlpha = 1;
  }

  function frame(now) {
    frameId = 0;
    if (!active) return;
    // The media-query/visibility event normally suspends first. Recheck here
    // as well so delayed events cannot leave an allocated idle raster.
    if (document.hidden || reduced.matches) { suspend(); return; }
    const dt = last ? Math.min(.08, (now - last) / 1000) : 0;
    last = now;
    elapsed += dt;
    for (let i = 0; i < flakes.length; i++) {
      const f = flakes[i];
      f.x += (f.wind + Math.sin(elapsed * .65 + f.phase + f.y * .012) *
        (8 + 14 * f.depth) * swayStrength) * dt;
      if (f.x > w + 1) f.x = -1;
      else if (f.x < -1) f.x = w + 1;
      f.y += f.fall * dt;
      if (f.y >= h - heightAt(f.x)) {
        deposit(f.x, f.depth);
        flakes[i] = newFlake();
      }
    }
    diffuse(dt);
    draw();
    // Around 30 FPS, with no work scheduled once the effect is suspended.
    timer = setTimeout(() => {
      timer = 0;
      if (active) frameId = requestAnimationFrame(frame);
    }, 22);
  }

  function brushRadius() { return clamp(w * .035, 28, 60); }

  function clearSnow(x) {
    const radius = brushRadius();
    for (let i = 0; i < terrain.length; i++) {
      const distance = Math.abs(i * w / (terrain.length - 1) - x);
      if (distance > radius) continue;
      const mask = Math.cos(distance / radius * Math.PI / 2) ** 2;
      terrain[i] *= 1 - mask;
    }
  }

  function eligible(e) {
    return e.pointerType === 'mouse' && e.clientX >= 0 && e.clientX < w &&
      e.clientY >= h - ceiling - 12 && e.clientY < h &&
      e.target instanceof Element && !e.target.closest(controls);
  }

  function releasePointer() { pointer = null; previousX = null; }

  function pointerDown(e) {
    if (e.button !== 0 || !eligible(e)) return;
    pointer = e.pointerId;
    previousX = e.clientX;
    clearSnow(previousX);
    draw();
  }

  function pointerMove(e) {
    if (pointer !== e.pointerId) return;
    if (!(e.buttons & 1) || !eligible(e)) { releasePointer(); return; }
    const distance = e.clientX - previousX;
    const steps = Math.max(1, Math.ceil(Math.abs(distance) / (brushRadius() * .35)));
    for (let j = 1; j <= steps; j++) clearSnow(previousX + distance * j / steps);
    previousX = e.clientX;
  }

  function suspend(resetTerrain = false) {
    active?.abort();
    active = null;
    clearTimeout(timer);
    cancelAnimationFrame(frameId);
    timer = frameId = last = 0;
    releasePointer();
    flakes.length = 0;
    for (const sprite of crystals) sprite.width = sprite.height = 1;
    crystals.length = 0;
    scratch = new Float32Array(0);
    caps = new Float32Array(0);
    gradient = ctx = null;
    canvas.hidden = true;
    canvas.width = canvas.height = 1;
    if (resetTerrain) {
      terrain = new Float32Array(0);
      terrainCeiling = elapsed = 0;
      w = h = 0;
    }
  }

  function sync() {
    suspend();
    if (!enabled || document.hidden || reduced.matches) return;
    canvas.hidden = false;
    ctx = canvas.getContext('2d', { alpha: true });
    if (!ctx) { canvas.hidden = true; return; }
    active = new AbortController();
    const opts = { passive: true, signal: active.signal };
    window.addEventListener('resize', resize, opts);
    // Observe only left mouse gestures on the background snow band, without
    // preventDefault, stopPropagation, focus changes or pointer capture.
    window.addEventListener('pointerdown', pointerDown, opts);
    window.addEventListener('pointermove', pointerMove, opts);
    window.addEventListener('pointerup', releasePointer, opts);
    window.addEventListener('pointercancel', releasePointer, opts);
    window.addEventListener('blur', releasePointer, opts);
    document.documentElement.addEventListener('pointerleave', releasePointer, opts);
    resize();
    frameId = requestAnimationFrame(frame);
  }

  function setEnabled(value) {
    const next = value === true;
    if (enabled === next) return;
    enabled = next;
    if (!enabled) {
      lifetime?.abort();
      lifetime = null;
      suspend(true);
      return;
    }
    lifetime = new AbortController();
    const opts = { signal: lifetime.signal };
    document.addEventListener('visibilitychange', sync, opts);
    reduced.addEventListener('change', sync, opts);
    window.addEventListener('pagehide', () => suspend(), opts);
    window.addEventListener('pageshow', sync, opts);
    sync();
  }
  window.LyriSyncSnow = Object.freeze({ setEnabled });
})();
