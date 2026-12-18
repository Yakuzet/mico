// MICO console front-end: logo, tabs, settings, Home (TV + console + favourites/recent shelf),
// Library (boxed cartridges), box viewer, manual reader and the cartridge animations.
// The emulator itself is in index.html (window.MICOAPP); this file never touches the hardware.
//
// Cartridge art comes from window.MICO_CARTS (tools/build.js embeds each carts/<name>/cart.json).
// A cart without art gets a generated box: cover, spine, label and screenshots taken by running it.
(function () {
  'use strict';
  const APP = window.MICOAPP, HW = window.MICOHW;
  const $ = id => document.getElementById(id);
  const SRC = window.MICO_EXAMPLES || {}, META = window.MICO_CARTS || {};
  const LS = {
    get(k, d) { try { const v = localStorage.getItem(k); return v == null ? d : JSON.parse(v); } catch { return d; } },
    set(k, v) { localStorage.setItem(k, JSON.stringify(v)); },
  };
  const esc = s => String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);
  const el = (tag, cls, html) => { const e = document.createElement(tag); if (cls) e.className = cls; if (html != null) e.innerHTML = html; return e; };
  const wait = ms => new Promise(r => setTimeout(r, ms));
  const frame = () => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)));
  const anim = (node, kf, opt) => node.animate(kf, Object.assign({ fill: 'forwards' }, typeof opt === 'number' ? { duration: opt } : opt)).finished;
  const PAL = HW.PALETTE_RGB.map(([r, g, b]) => `rgb(${r},${g},${b})`);
  const hueCol = (h, l) => PAL[4 + h * 5 + l];

  // =====================================================================
  //  5x7 pixel font + generated art (for carts without cart.json art)
  // =====================================================================
  const FONT = {
    A: [14, 17, 17, 31, 17, 17, 17], B: [30, 17, 17, 30, 17, 17, 30], C: [14, 17, 16, 16, 16, 17, 14], D: [30, 17, 17, 17, 17, 17, 30],
    E: [31, 16, 16, 30, 16, 16, 31], F: [31, 16, 16, 30, 16, 16, 16], G: [14, 17, 16, 23, 17, 17, 15], H: [17, 17, 17, 31, 17, 17, 17],
    I: [14, 4, 4, 4, 4, 4, 14], J: [7, 2, 2, 2, 2, 18, 12], K: [17, 18, 20, 24, 20, 18, 17], L: [16, 16, 16, 16, 16, 16, 31],
    M: [17, 27, 21, 21, 17, 17, 17], N: [17, 17, 25, 21, 19, 17, 17], O: [14, 17, 17, 17, 17, 17, 14], P: [30, 17, 17, 30, 16, 16, 16],
    Q: [14, 17, 17, 17, 21, 18, 13], R: [30, 17, 17, 30, 20, 18, 17], S: [15, 16, 16, 14, 1, 1, 30], T: [31, 4, 4, 4, 4, 4, 4],
    U: [17, 17, 17, 17, 17, 17, 14], V: [17, 17, 17, 17, 17, 10, 4], W: [17, 17, 17, 21, 21, 21, 10], X: [17, 17, 10, 4, 10, 17, 17],
    Y: [17, 17, 10, 4, 4, 4, 4], Z: [31, 1, 2, 4, 8, 16, 31],
    0: [14, 17, 19, 21, 25, 17, 14], 1: [4, 12, 4, 4, 4, 4, 14], 2: [14, 17, 1, 2, 4, 8, 31], 3: [31, 2, 4, 2, 1, 17, 14],
    4: [2, 6, 10, 18, 31, 2, 2], 5: [31, 16, 30, 1, 1, 17, 14], 6: [6, 8, 16, 30, 17, 17, 14], 7: [31, 1, 2, 4, 8, 8, 8],
    8: [14, 17, 17, 14, 17, 17, 14], 9: [14, 17, 17, 15, 1, 2, 12],
    ' ': [0, 0, 0, 0, 0, 0, 0], '!': [4, 4, 4, 4, 4, 0, 4], '?': [14, 17, 1, 2, 4, 0, 4], '.': [0, 0, 0, 0, 0, 12, 12],
    ',': [0, 0, 0, 0, 12, 4, 8], ':': [0, 12, 12, 0, 12, 12, 0], '-': [0, 0, 0, 31, 0, 0, 0], "'": [4, 4, 8, 0, 0, 0, 0],
    '/': [1, 1, 2, 4, 8, 16, 16], '+': [0, 4, 4, 31, 4, 4, 0], '&': [12, 18, 20, 8, 21, 18, 13], '(': [2, 4, 8, 8, 8, 4, 2],
    ')': [8, 4, 2, 2, 2, 4, 8], '#': [10, 10, 31, 10, 31, 10, 10], '_': [0, 0, 0, 0, 0, 0, 31],
  };
  const textW = (s, k = 1) => (s.length * 6 - 1) * k;
  function glyphs(c, str, x, y, col, k) {
    c.fillStyle = col;
    [...str.toUpperCase()].forEach((ch, n) => {
      const g = FONT[ch] || FONT['?'];
      for (let r = 0; r < 7; r++) for (let b = 0; b < 5; b++) if (g[r] >> (4 - b) & 1) c.fillRect(x + (n * 6 + b) * k, y + r * k, k, k);
    });
  }
  function ptext(c, str, x, y, col, k = 1, o = {}) {
    if (o.center) x = Math.round(x - textW(str, k) / 2);
    if (o.shadow) glyphs(c, str, x + k, y + k, o.shadow, k);
    if (o.outline) for (const [dx, dy] of [[-1, 0], [1, 0], [0, -1], [0, 1], [-1, -1], [1, 1], [-1, 1], [1, -1]]) glyphs(c, str, x + dx * (o.ow || 1), y + dy * (o.ow || 1), o.outline, k);
    glyphs(c, str, x, y, col, k);
  }
  function wrap(str, cols) {
    const out = []; let line = '';
    for (const w of String(str).split(/\s+/)) { if ((line + ' ' + w).trim().length > cols) { if (line) out.push(line); line = w; } else line = (line + ' ' + w).trim(); }
    if (line) out.push(line);
    return out;
  }
  const canvasOf = (w, h) => { const c = document.createElement('canvas'); c.width = w; c.height = h; const x = c.getContext('2d'); x.imageSmoothingEnabled = false; return [c, x]; };
  function brandBand(c, w) {
    c.fillStyle = PAL[0]; c.fillRect(0, 0, w, 15); c.fillStyle = PAL[1]; c.fillRect(0, 15, w, 1);
    [0, 2, 4, 7, 9].forEach((h, k) => { c.fillStyle = hueCol(h, 2); for (let j = 0; j < 15; j++) c.fillRect(w - 44 + k * 7 + ((15 - j) >> 1), j, 5, 1); });
    ptext(c, 'MICO', 5, 4, PAL[3], 1, { shadow: hueCol(7, 1) });
  }
  // Runs a cart in a private machine (no boot logo) and photographs it: used when a cart ships no screenshots
  function autoShots(rom) {
    const m = new HW.MICO(), out = [];
    try { m.load(rom); } catch { return out; }
    const at = [75, 210];
    for (let f = 0; f <= at[at.length - 1]; f++) {
      m.buttons = f > 100 ? 2 : 0;
      m.runFrame();
      if (m.error) break;
      if (at.includes(f)) {
        const [cv, cx] = canvasOf(HW.W, HW.H), id = cx.createImageData(HW.W, HW.H);
        new Uint32Array(id.data.buffer).set(m.screen); cx.putImageData(id, 0, 0);
        out.push(cv);
      }
    }
    return out;
  }
  function genArt(i, shots) {
    const h = i.hue, art = {};
    const title = i.title.toUpperCase(), dev = (i.developer || '').toUpperCase().slice(0, 18);
    const tk = title.length <= 5 ? 4 : title.length <= 7 ? 3 : title.length <= 11 ? 2 : 1;
    // front
    let [cv, c] = canvasOf(150, 225);
    for (let y = 0; y < 225; y++) { c.fillStyle = hueCol(h, Math.min(4, Math.floor(y / 225 * 4.99))); c.fillRect(0, y, 150, 1); }
    for (let y = 18; y < 210; y += 6) for (let x = (y % 12) / 2; x < 150; x += 12) { c.fillStyle = 'rgba(255,255,255,.08)'; c.fillRect(x, y, 2, 2); }
    brandBand(c, 150);
    ptext(c, title.slice(0, 24), 75, 26, PAL[3], tk, { center: true, outline: PAL[0], ow: tk > 1 ? 2 : 1, shadow: hueCol(h, 0) });
    if (shots[0]) { const y0 = 40 + tk * 7; c.fillStyle = PAL[0]; c.fillRect(13, y0 + 2, 128, 107); c.fillStyle = PAL[3]; c.fillRect(9, y0 - 2, 128, 107); c.drawImage(shots[0], 32, 25, 124, 103, 11, y0, 124, 103); }
    c.fillStyle = PAL[0]; c.fillRect(0, 211, 150, 14); ptext(c, dev, 5, 215, PAL[3]);
    art.front = cv.toDataURL();
    // back
    [cv, c] = canvasOf(150, 225);
    for (let y = 0; y < 225; y++) { c.fillStyle = y < 112 ? hueCol(h, 0) : PAL[0]; c.fillRect(0, y, 150, 1); }
    brandBand(c, 150);
    ptext(c, title.slice(0, 12), 75, 21, PAL[3], 2, { center: true, outline: PAL[0] });
    let y = 42;
    for (const line of wrap((i.description || i.tagline || 'A GAME FOR THE MICO MINI ENTERTAINMENT COMPUTER.').toUpperCase(), 23).slice(0, 7)) { ptext(c, line, 6, y, PAL[3]); y += 9; }
    y += 4;
    c.imageSmoothingEnabled = true;
    shots.slice(0, 2).forEach((s, k) => { const x = 8 + k * 70; c.fillStyle = PAL[3]; c.fillRect(x - 1, y - 1, 66, 55); c.drawImage(s, x, y, 64, 53); });
    c.imageSmoothingEnabled = false;
    c.fillStyle = PAL[3]; c.fillRect(6, 195, 40, 16); c.fillStyle = PAL[0];
    for (let k = 0; k < 34; k++) if ((k * 7 + (k >> 2)) % 3) c.fillRect(9 + k, 197, 1, 10);
    ptext(c, 'MICO', 112, 200, PAL[3]);
    art.back = cv.toDataURL();
    // spine
    [cv, c] = canvasOf(24, 225);
    for (let y2 = 0; y2 < 225; y2++) { c.fillStyle = hueCol(h, 1 + Math.floor(y2 / 225 * 3)); c.fillRect(0, y2, 24, 1); }
    c.fillStyle = PAL[0]; c.fillRect(0, 0, 24, 30);
    [0, 2, 4, 7, 9].forEach((hh, k) => { c.fillStyle = hueCol(hh, 2); c.fillRect(3 + k * 4, 22, 3, 3); });
    c.save(); c.translate(8, 27); c.rotate(-Math.PI / 2); ptext(c, 'MICO', 0, 0, PAL[3]); c.restore();
    c.save(); c.translate(5, 205); c.rotate(-Math.PI / 2); ptext(c, title.slice(0, 13), 0, 0, PAL[3], 2, { outline: PAL[0] }); c.restore();
    art.spine = cv.toDataURL();
    // label
    [cv, c] = canvasOf(80, 60);
    if (shots[0]) c.drawImage(shots[0], 56, 40, 80, 60, 0, 0, 80, 60); else { c.fillStyle = hueCol(h, 2); c.fillRect(0, 0, 80, 60); }
    c.fillStyle = 'rgba(0,0,0,.35)'; c.fillRect(0, 0, 80, 60);
    const lk = title.length <= 6 ? 2 : 1;
    ptext(c, title.slice(0, 13), 40, 24 - lk * 3, PAL[3], lk, { center: true, outline: PAL[0] });
    art.label = cv.toDataURL();
    return art;
  }

  // =====================================================================
  //  Cartridges: metadata, ROMs, favourites, recent
  // =====================================================================
  const infoCache = {}, romCache = {};
  const hashHue = s => { let x = 7; for (const ch of s) x = (x * 31 + ch.charCodeAt(0)) >>> 0; return x % 12; };
  function romOf(name) {
    if (romCache[name] !== undefined) return romCache[name];
    const r = SRC[name] != null ? MICOASM.assemble(SRC[name]) : null;
    if (!r || r.errors.length) { romCache[name] = null; if (r) APP.showLog(`${name} failed to assemble: line ${r.errors[0].line}: ${r.errors[0].msg}`); return null; }
    return (romCache[name] = r.rom);
  }
  function makeInfo(name, m = {}, rom = null) {
    const hue = m.hue != null ? m.hue : hashHue(name);
    const i = {
      name, hue, title: m.title || name.charAt(0).toUpperCase() + name.slice(1), developer: m.developer || '', publisher: m.publisher || '',
      year: m.year || '', genre: m.genre || '', players: m.players || '', tagline: m.tagline || '', description: m.description || '',
      shell: m.shell || hueCol(hue, 3), accent: m.accent || hueCol(hue, 2), art: Object.assign({}, m.art || {}),
      screenshots: (m.screenshots || []).slice(), manual: m.manual || null, generated: false,
    };
    if (!i.art.front || !i.art.back || !i.art.spine || !i.art.label || !i.screenshots.length) {
      const r = rom || romOf(name), shots = r ? autoShots(r) : [];
      if (!i.screenshots.length) { i.screenshots = shots.map(s => s.toDataURL()); i.autoShots = true; }
      const g = genArt(i, shots);
      for (const k of ['front', 'back', 'spine', 'label']) if (!i.art[k]) { i.art[k] = g[k]; i.generated = true; }
    }
    return i;
  }
  const info = name => infoCache[name] || (infoCache[name] = makeInfo(name, META[name]));
  const names = () => Object.keys(SRC);
  let favs = LS.get('mico.favs', null);
  if (!Array.isArray(favs)) { favs = names().filter(n => META[n]); LS.set('mico.favs', favs); }   // first visit: carts with box art
  favs = favs.filter(n => SRC[n] != null);
  let recent = LS.get('mico.recent', []).filter(n => SRC[n] != null);
  const isFav = n => favs.includes(n);
  function setFav(n, on) {
    favs = favs.filter(x => x !== n); if (on) favs.unshift(n);
    LS.set('mico.favs', favs); refreshFavMarks();
  }
  function addRecent(n) { recent = [n, ...recent.filter(x => x !== n)].slice(0, 5); LS.set('mico.recent', recent); }

  // ---------- cartridge DOM pieces ----------
  function cartFace(i) {
    const f = el('div', 'cartFace');
    f.style.setProperty('--s', i.shell); f.style.setProperty('--a', i.accent);
    f.innerHTML = `<div class="ridges"></div><div class="lbl"><img alt="" src="${esc(i.art.label)}"><b>${esc(i.title)}</b></div><div class="emb">MICO</div>`;
    return f;
  }
  function cartEnd(i) {
    const e = el('div', 'cartEnd');
    e.style.setProperty('--s', i.shell); e.style.setProperty('--a', i.accent);
    e.innerHTML = `<span class="notch" style="left:6px"></span><span class="notch" style="right:6px"></span><div class="tag"><b>${esc(i.title)}</b><small>${esc(i.developer)}</small></div>`;
    return e;
  }
  function cart3d(i) {
    const c = el('div', 'cart3d');
    const side = k => { const s = el('div', 'cartSide ' + k); s.style.setProperty('--s', i.shell); return s; };
    const back = el('div', 'cartBack'); back.style.setProperty('--s', i.shell);
    const bot = el('div', 'cartBot'); bot.style.setProperty('--s', i.shell);
    c.append(back, bot, side('l'), side('r'), cartEnd(i), cartFace(i));
    return c;
  }
  const CW = 210, CH = 236;            // cartridge front, CSS pixels at scale 1

  // =====================================================================
  //  Animated 16-bit logo
  // =====================================================================
  (function logo() {
    const cv = $('logo'), c = cv.getContext('2d');
    const L = {
      M: ['11000000011', '11100000111', '11110001111', '11011011011', '11001110011', '11000100011', '11000000011', '11000000011', '11000000011'],
      I: ['111111', '001100', '001100', '001100', '001100', '001100', '001100', '001100', '111111'],
      C: ['001111110', '011111111', '111000011', '110000000', '110000000', '110000000', '111000011', '011111111', '001111110'],
      O: ['001111100', '011111110', '111000111', '110000011', '110000011', '110000011', '111000111', '011111110', '001111100'],
    };
    const GR = {
      M: ['#ffe0f0', '#ff8cc4', '#ff4596', '#e0206f', '#a8104f'], I: ['#fff6c0', '#ffdf55', '#ffb21e', '#f08800', '#b35a00'],
      C: ['#ddffd6', '#82ff90', '#2fe46c', '#14a64e', '#0a6e36'], O: ['#d8f6ff', '#74dcff', '#2fa8ff', '#1a6fe0', '#1444a6'],
    };
    const Wd = 51, Ht = 16, mask = new Array(Wd * Ht).fill(null);
    let x0 = 5;
    for (const ch of 'MICO') {
      L[ch].forEach((row, y) => [...row].forEach((b, x) => { if (b === '1') mask[(y + 3) * Wd + x0 + x] = { ch, y }; }));
      x0 += L[ch][0].length + 2;
    }
    const at = (x, y) => x >= 0 && y >= 0 && x < Wd && y < Ht ? mask[y * Wd + x] : null;
    const sparks = [];
    let t = 0, last = 0;
    function draw(now) {
      requestAnimationFrame(draw);
      if (now - last < 33) return;
      last = now; t++;
      c.clearRect(0, 0, Wd, Ht);
      for (let y = 0; y < Ht; y++) for (let x = 0; x < Wd; x++) {
        const p = at(x, y);
        if (p) continue;
        if (at(x - 1, y - 1) || at(x - 1, y - 2)) { c.fillStyle = '#12082a'; c.fillRect(x, y, 1, 1); }    // drop shadow
        if (at(x - 1, y) || at(x + 1, y) || at(x, y - 1) || at(x, y + 1)) { c.fillStyle = '#1a0f33'; c.fillRect(x, y, 1, 1); }
      }
      const g = (t * 0.9) % 110 - 25;
      for (let y = 0; y < Ht; y++) for (let x = 0; x < Wd; x++) {
        const p = at(x, y);
        if (!p) continue;
        let col = GR[p.ch][Math.min(4, Math.floor(p.y * 5 / 9))];
        if (!at(x, y - 1)) col = GR[p.ch][0];                       // highlight on top edges
        const d = x + y * 0.7 - g;
        if (d >= 0 && d < 2.2) col = '#ffffff';
        else if (d >= 3.5 && d < 4.4) col = '#fff8d8';
        c.fillStyle = col; c.fillRect(x, y, 1, 1);
      }
      if (Math.random() < 0.08 && sparks.length < 3) {
        let x, y, n = 0;
        do { x = 4 + Math.floor(Math.random() * 43); y = 2 + Math.floor(Math.random() * 11); n++; } while (!at(x, y) && n < 30);
        sparks.push({ x, y, life: 12 });
      }
      for (const s of sparks) {
        const k = s.life > 8 ? 12 - s.life : s.life > 4 ? 4 : s.life;
        c.fillStyle = '#fffbe6';
        c.fillRect(s.x, s.y, 1, 1);
        if (k >= 2) { c.fillRect(s.x - 1, s.y, 3, 1); c.fillRect(s.x, s.y - 1, 1, 3); }
        if (k >= 4) { c.fillStyle = 'rgba(255,251,230,.6)'; c.fillRect(s.x - 2, s.y, 1, 1); c.fillRect(s.x + 2, s.y, 1, 1); c.fillRect(s.x, s.y - 2, 1, 1); c.fillRect(s.x, s.y + 2, 1, 1); }
        s.life--;
      }
      for (let k = sparks.length - 1; k >= 0; k--) if (sparks[k].life <= 0) sparks.splice(k, 1);
    }
    requestAnimationFrame(draw);
    cv.onclick = () => showTab('home');
  })();

  // =====================================================================
  //  Settings (saved in localStorage: mico.settings)
  // =====================================================================
  const PRESETS = [
    ['Sunset', '#3b1c71', '#d9577a', '#ffb36b'], ['Ocean', '#0d2357', '#1f7fbf', '#5ee7d8'], ['Grape', '#22093d', '#7b2ff7', '#f107a3'],
    ['Mint', '#0b3d3a', '#1fae8b', '#c6f56b'], ['Candy', '#ff5fa2', '#ff9f5a', '#ffe36b'], ['Arcade', '#0d0221', '#2a1456', '#ff3864'],
    ['Midnight', '#06051a', '#1d1b4f', '#3c2a74'], ['Forest', '#10240f', '#2f6b2a', '#d8c24a'],
  ];
  const DEF = { bg: PRESETS[0].slice(1), pattern: 'dots', crt: false, vol: 0.8 };   // CRT look is off by default
  let S = Object.assign({}, DEF, LS.get('mico.settings', {}));
  const PATTERNS = {
    dots: ['radial-gradient(rgba(255,255,255,.09) 1.2px, transparent 1.6px)', '18px 18px'],
    grid: ['linear-gradient(rgba(255,255,255,.06) 1px, transparent 1px), linear-gradient(90deg, rgba(255,255,255,.06) 1px, transparent 1px)', '28px 28px'],
    stripes: ['repeating-linear-gradient(45deg, rgba(255,255,255,.05) 0 14px, transparent 14px 28px)', 'auto'],
    none: ['none', 'auto'],
  };
  function applySettings() {
    const r = document.documentElement.style;
    r.setProperty('--bg1', S.bg[0]); r.setProperty('--bg2', S.bg[1]); r.setProperty('--bg3', S.bg[2]);
    const p = PATTERNS[S.pattern] || PATTERNS.dots;
    r.setProperty('--patternImg', p[0]); r.setProperty('--patternSize', p[1]);
    document.body.classList.toggle('crt', !!S.crt);
    APP.audio.setVolume(S.vol);
    $('bgC1').value = S.bg[0]; $('bgC2').value = S.bg[1]; $('bgC3').value = S.bg[2];
    $('bgPattern').value = S.pattern; $('optCrt').checked = !!S.crt; $('optVol').value = S.vol;
    for (const b of $('bgPresets').children) b.classList.toggle('on', b.dataset.k === S.bg.join());
  }
  function saveSettings() { LS.set('mico.settings', S); applySettings(); }
  for (const [n, a, b, c] of PRESETS) {
    const btn = el('button'); btn.title = n; btn.dataset.k = [a, b, c].join();
    btn.style.background = `linear-gradient(160deg, ${a}, ${b} 60%, ${c})`;
    btn.onclick = () => { S.bg = [a, b, c]; saveSettings(); };
    $('bgPresets').append(btn);
  }
  ['bgC1', 'bgC2', 'bgC3'].forEach((id, k) => { $(id).oninput = e => { S.bg = S.bg.slice(); S.bg[k] = e.target.value; saveSettings(); }; });
  $('bgPattern').onchange = e => { S.pattern = e.target.value; saveSettings(); };
  $('optCrt').onchange = e => { S.crt = e.target.checked; saveSettings(); APP.fitScreen(); };
  $('optVol').oninput = e => { S.vol = +e.target.value; saveSettings(); };
  $('setReset').onclick = () => { S = Object.assign({}, DEF); saveSettings(); $('scale').value = 'auto'; $('scale').onchange(); };
  $('settingsBtn').onclick = () => openModal('settings');
  applySettings();

  // ---------- modals ----------
  function openModal(id) { $(id).classList.add('on'); }
  function closeModal(id) { $(id).classList.remove('on'); }
  for (const m of document.querySelectorAll('.modal')) {
    m.addEventListener('pointerdown', e => { if (e.target === m) closeModal(m.id); });
    for (const x of m.querySelectorAll('[data-close]')) x.onclick = () => closeModal(m.id);
  }
  window.addEventListener('keydown', e => {
    if (e.key !== 'Escape') return;
    if ($('zoomShot').classList.contains('on')) { $('zoomShot').classList.remove('on'); return; }
    for (const id of ['manual', 'viewer', 'settings']) if ($(id).classList.contains('on')) { closeModal(id); return; }
  });

  // =====================================================================
  //  Tabs
  // =====================================================================
  let tab = null, libBuilt = false;
  function showTab(t) {
    if (!['home', 'library', 'dev'].includes(t)) t = 'home';
    tab = t;
    for (const v of document.querySelectorAll('.view')) v.classList.toggle('on', v.id === t);
    for (const b of document.querySelectorAll('#tabs button')) b.classList.toggle('on', b.dataset.tab === t);
    LS.set('mico.tab', t);
    history.replaceState(null, '', location.pathname + location.search + '#' + t);
    const glass = t === 'dev' ? $('devGlass') : $('tvGlass');
    if (APP.canvas.parentElement !== glass) glass.prepend(APP.canvas);
    if (t === 'library' && !libBuilt) buildLibrary();
    if (t === 'home') renderShelf();
    APP.fitScreen();
  }
  for (const b of document.querySelectorAll('#tabs button')) b.onclick = () => showTab(b.dataset.tab);

  // =====================================================================
  //  Home: the MICO (a Blender render from rig-art.js), its screen, buttons and front slot.
  //  Cartridges are real 3D objects (.cart3d). The one you click on the shelf is the one that
  //  travels: it arcs over to the console, lies down and slides into the slot.
  // =====================================================================
  const RIG = window.MICO_RIG;
  const stage = $('stage'), layer = $('cartLayer'), glass = $('tvGlass');
  if (RIG) stage.style.backgroundImage = `url('${RIG.img}')`;
  let K = 0.6;                                // render pixels -> CSS pixels
  let slotNode = null, slotInfo = null, flying = false;
  const cartNodes = {};                       // one 3D cartridge per game, reused everywhere
  const nodeOf = i => (i.dev || i.file) ? cart3d(i) : (cartNodes[i.name] || (cartNodes[i.name] = cart3d(i)));
  const f1 = v => (+v || 0).toFixed(2);
  // a pose: centre (x, y) and depth z in the parent's pixels, turn (ry, rx) in degrees, scale s
  const tf = p => `translate3d(${f1(p.x - CW / 2)}px, ${f1(p.y - CH / 2)}px, ${f1(p.z)}px) rotateY(${f1(p.ry)}deg) rotateX(${f1(p.rx)}deg) scale(${(+p.s).toFixed(4)})`;
  // in the slot: lying flat, label up, connector first. depth 0 = in front of the slot, 1 = pushed home
  function slotPose(depth) {
    const sl = RIG.slot, s = 0.88 * sl.w * K / CW, L = CH * s;
    const out = L / 2 + 24 * K, home = -L / 2 + L * 0.2;
    return { x: (sl.x + sl.w / 2) * K, y: (sl.y + sl.h / 2) * K, z: out + (home - out) * depth, ry: -180, rx: 90, s };
  }
  const SHELF = { rx: -14, ry: -26, s: 0.5 };
  const shelfPose = cell => ({ x: cell.clientWidth / 2, y: 16 + CH * SHELF.s / 2, z: 0, ...SHELF });
  // where a shelf cell's cartridge stands, in cartLayer coordinates
  function shelfPoseInLayer(cell) {
    const r = cell.getBoundingClientRect(), L = layer.getBoundingClientRect(), p = shelfPose(cell);
    return { ...p, x: r.left - L.left + p.x, y: r.top - L.top + p.y };
  }
  const setClip = on => { layer.style.clipPath = on ? `inset(${f1(RIG.slot.y * K)}px -2000px -2000px -2000px)` : 'none'; };
  // animate, then keep the end state as the element's own style
  async function move(node, kf, opt) {
    const a = node.animate(kf, Object.assign({ fill: 'forwards' }, typeof opt === 'number' ? { duration: opt } : opt));
    await a.finished;
    try { a.commitStyles(); } catch { /* not rendered */ }
    a.cancel();
  }
  const ease = t => t < 0.5 ? 2 * t * t : 1 - Math.pow(-2 * t + 2, 2) / 2;
  const lerp = (a, b, t) => a + (b - a) * t;
  // the arc: a curve that rises, crosses over and comes down in front of the target
  function arc(a, b, lift, n = 36) {
    const c = { x: (a.x + b.x) / 2, y: Math.min(a.y, b.y) - lift, z: Math.max(a.z, b.z) + 80 };
    const out = [];
    for (let k = 0; k <= n; k++) {
      const t = ease(k / n), u = 1 - t, r = Math.min(1, ease(k / n) * 1.15);
      out.push({ transform: tf({
        x: u * u * a.x + 2 * u * t * c.x + t * t * b.x, y: u * u * a.y + 2 * u * t * c.y + t * t * b.y, z: u * u * a.z + 2 * u * t * c.z + t * t * b.z,
        rx: lerp(a.rx, b.rx, r), ry: lerp(a.ry, b.ry, r), s: lerp(a.s, b.s, t) }) });
    }
    return out;
  }

  const UI = window.MICOUI = {
    // scale the render so its screen rectangle holds the picture at the chosen scale
    layout(mode = $('scale').value) {
      if (!RIG || tab !== 'home') return;
      const rig = $('rig'), cap = rig.querySelector('.rigCap');
      const aw = rig.clientWidth - 36, ah = rig.clientHeight - 24 - cap.offsetHeight;
      if (aw <= 0 || ah <= 0) return;
      const dpr = window.devicePixelRatio || 1, maxW = RIG.screen.w * Math.min(aw / RIG.w, ah / RIG.h);
      const cssW = mode === 'fit' ? maxW : +mode ? +mode * HW.W : Math.max(1, Math.floor(maxW * dpr / HW.W)) * HW.W / dpr;
      K = cssW / RIG.screen.w;
      Object.assign(stage.style, { width: RIG.w * K + 'px', height: RIG.h * K + 'px' });
      const S = RIG.screen;
      Object.assign(glass.style, { left: S.x * K + 'px', top: S.y * K + 'px', width: S.w * K + 'px', height: S.h * K + 'px' });
      if (APP.canvas.parentElement === glass) { APP.canvas.style.width = S.w * K + 'px'; APP.canvas.style.height = S.h * K + 'px'; }
      for (const [id, b] of [['conPower', RIG.power], ['conReset', RIG.reset], ['conEject', RIG.eject]]) {
        const d = b.r * 2.3 * K;
        Object.assign($(id).style, { left: b.x * K + 'px', top: b.y * K + 'px', width: d + 'px', height: d + 'px' });
      }
      const led = $('rigLed'), d = RIG.led.r * 2.6 * K;
      Object.assign(led.style, { left: RIG.led.x * K + 'px', top: RIG.led.y * K + 'px', width: d + 'px', height: d + 'px' });
      layer.style.perspective = RIG.persp * K + 'px';
      layer.style.perspectiveOrigin = `${RIG.vp[0] * K}px ${RIG.vp[1] * K}px`;
      if (slotNode && !flying) { slotNode.style.transform = tf(slotPose(1)); setClip(true); }
    },
    info, setFav, isFav, showTab,
  };
  let lastPowered = false;
  APP.onchange(a => {
    stage.classList.toggle('on', a.powered);
    glass.classList.toggle('off', !a.powered);
    if (a.powered !== lastPowered) {
      const cv = APP.canvas;
      cv.classList.remove('crtOn', 'crtOff'); void cv.offsetWidth;
      cv.classList.add(a.powered ? 'crtOn' : 'crtOff');
      lastPowered = a.powered;
    }
    const hint = $('tvHint');
    hint.textContent = a.powered ? '' : a.cart ? 'PRESS POWER' : 'INSERT A CARTRIDGE';
    hint.classList.toggle('show', !a.powered);
    document.title = a.cart ? `${a.cart.title} — MICO` : 'MICO: Mini Entertainment Computer';
  });
  APP.canvas.addEventListener('animationend', e => { if (e.animationName === 'crtOn') APP.canvas.classList.remove('crtOn'); });
  glass.addEventListener('pointerdown', () => { if (!APP.powered && APP.cart) APP.power(true); });
  const press = id => { const b = $(id); b.classList.add('down'); setTimeout(() => b.classList.remove('down'), 140); };
  $('conPower').onclick = () => { press('conPower'); APP.power(); if (APP.powered && APP.cart) APP.canvas.focus(); };
  $('conReset').onclick = () => { press('conReset'); APP.reset(); APP.canvas.focus(); };
  $('conEject').onclick = () => { press('conEject'); eject(); };

  // ---------- flat flying cartridge (out of a Library box) ----------
  function flyer(i) {
    const f = el('div', 'fly'); f.style.width = CW + 'px'; f.style.height = CH + 'px';
    const face = cartFace(i); face.style.left = face.style.top = '0'; f.append(face);
    $('fx').append(f); return f;
  }
  const T = (r, tilt = 0) => `translate(${r.left}px, ${r.top}px) scale(${r.width / CW}, ${r.height / CH}) translateY(${CH}px) perspective(700px) rotateX(${tilt}deg) translateY(${-CH}px)`;
  const rectOf = n => { const r = n.getBoundingClientRect(); return { left: r.left, top: r.top, width: r.width, height: r.height }; };
  const fitRect = (r, w = CW, h = CH) => { const s = Math.min(r.width / w, r.height / h); return { left: r.left + (r.width - w * s) / 2, top: r.top + (r.height - h * s) / 2, width: w * s, height: h * s }; };
  const homeOnScreen = () => tab === 'home' && !document.hidden && !!RIG;
  const clunk = () => { stage.classList.remove('clunk'); void stage.offsetWidth; stage.classList.add('clunk'); };

  let busy = false;
  // Insert a cartridge. from: { cell } (a shelf cell: its own cartridge flies), { rect, flat } (a screen
  // rectangle, e.g. a cartridge just taken out of its box), or nothing (no animation).
  async function insert(i, from, rom) {
    if (busy) return;
    rom = rom || romOf(i.name);
    if (!rom) { alert(`${i.title} could not be loaded (see the Dev tab log).`); if (from && from.flat) from.flat.remove(); return; }
    busy = true;
    try {
      if (APP.cart) await eject(true);
      const node = nodeOf(i);
      UI.layout();
      if (homeOnScreen() && from) {
        let start;
        if (from.cell) start = shelfPoseInLayer(from.cell);
        else {
          const L = layer.getBoundingClientRect(), r = from.rect;
          start = { x: r.left - L.left + r.width / 2, y: r.top - L.top + r.height / 2, z: 0, rx: 0, ry: 0, s: r.width / CW };
        }
        flying = true; setClip(false);
        node.style.transform = tf(start);
        layer.append(node);                     // the cartridge itself leaves the shelf
        if (from.flat) from.flat.remove();
        slotNode = node; slotInfo = i;
        if (from.cell) renderShelf();
        const front = { ...slotPose(0), y: slotPose(0).y - 6 * K };
        await move(node, arc(start, front, Math.max(90, stage.clientHeight * 0.3)), { duration: 1150 });
        setClip(true);
        await move(node, [{ transform: tf(front) }, { transform: tf(slotPose(0)), offset: 0.25 }, { transform: tf(slotPose(1)) }], { duration: 420, easing: 'cubic-bezier(.5,0,.75,.3)' });
        clunk();
        flying = false;
      } else {
        if (from && from.flat) from.flat.remove();
        layer.append(node); slotNode = node; slotInfo = i;
        node.style.transform = tf(slotPose(1)); setClip(true);
      }
      node.onclick = e => { e.stopPropagation(); eject(); };
      node.title = 'Click to eject';
      APP.setCart({ name: i.name, title: i.title, rom, info: i, dev: i.dev });
      APP.power(true);
      if (!i.dev && !i.file) addRecent(i.name);
      if (tab === 'home') { renderShelf(); APP.canvas.focus(); }
    } finally { busy = false; flying = false; }
  }
  // Eject: the cartridge slides out and flies back to its shelf spot (or up and away if it has none)
  async function eject(inner = false) {
    if (!APP.cart || (busy && !inner)) return;
    if (!inner) busy = true;
    const node = slotNode, i = slotInfo;
    try {
      APP.setCart(null);
      if (node && homeOnScreen()) {
        flying = true;
        UI.layout();
        setClip(true);
        await move(node, [{ transform: tf(slotPose(1)) }, { transform: tf(slotPose(-0.12)) }], { duration: 360, easing: 'cubic-bezier(.2,.9,.3,1.25)' });
        setClip(false);
        slotNode = null; slotInfo = null;
        renderShelf(node);                       // its shelf spot comes back, still empty
        const cell = i && $('rack').querySelector(`.rackItem[data-name="${CSS.escape(i.name)}"]`);
        const cr = cell && cell.getBoundingClientRect(), rr = $('rack').getBoundingClientRect();
        const out = slotPose(-0.12);
        if (cell && cr.top >= rr.top - 20 && cr.bottom <= rr.bottom + 20) {
          await move(node, arc(out, shelfPoseInLayer(cell), Math.max(90, stage.clientHeight * 0.3)), { duration: 950 });
          node.remove(); renderShelf();
          const back = $('rack').querySelector(`.rackItem[data-name="${CSS.escape(i.name)}"]`);
          if (back) { back.classList.remove('flash'); void back.offsetWidth; back.classList.add('flash'); }
        } else {
          await move(node, [{ transform: tf(out), opacity: 1 }, { transform: tf({ ...out, y: out.y - stage.clientHeight * 0.4, z: out.z + 200, rx: 30 }), opacity: 0 }], { duration: 600, easing: 'ease-in' });
          node.remove(); node.style.opacity = '';
        }
      } else if (node) node.remove();
      slotNode = null; slotInfo = null;
      setClip(false);
      if (tab === 'home') renderShelf();
    } finally { flying = false; if (!inner) busy = false; }
  }
  APP.eject = () => eject();
  APP.insertDev = rom => insert({ ...makeInfo('dev', { title: 'Dev build', developer: 'you', hue: 1, shell: '#9aa0b4', accent: '#5a6078' }, rom), dev: true }, null, rom);
  APP.insertFile = (rom, name) => insert({ ...makeInfo(name, { title: name }, rom), file: true }, null, rom);

  // =====================================================================
  //  Home shelf: favourites / recent as standing 3D cartridges. Click one: it goes into the console.
  // =====================================================================
  let shelfMode = 'fav';
  for (const b of document.querySelectorAll('#shelfTabs button')) b.onclick = () => { shelfMode = b.dataset.shelf; renderShelf(); };
  // away: a cartridge node that is flying back right now (its spot stays empty until it lands)
  function renderShelf(away) {
    for (const b of document.querySelectorAll('#shelfTabs button')) b.classList.toggle('on', b.dataset.shelf === shelfMode);
    const rack = $('rack'), list = (shelfMode === 'fav' ? favs : recent).filter(n => SRC[n] != null);
    for (const c of rack.querySelectorAll('.cart3d')) c.remove();          // keep the nodes alive, just detach them
    rack.innerHTML = '';
    if (!list.length) {
      const e = el('div', 'empty', shelfMode === 'fav'
        ? 'No favorites yet.<br>Find a game in the Library and press <b>&#9733; Add to favorites</b>.<br>'
        : 'Nothing played yet.<br>The last five games you play show up here.<br>');
      const b = el('button', 'btn hot', 'Open the Library'); b.onclick = () => showTab('library'); e.append(b);
      rack.append(e); return;
    }
    const cells = [];
    for (const n of list) {
      const i = info(n), it = el('div', 'rackItem');
      it.dataset.name = n;
      const inside = slotInfo && slotInfo.name === n, node = cartNodes[n];
      if (inside || (away && node === away)) it.append(el('div', 'hole', inside ? 'IN THE<br>CONSOLE' : ''));
      else { const c = nodeOf(i); c.onclick = null; c.title = ''; c.style.opacity = ''; it.append(c); cells.push([it, c]); }
      it.append(el('div', 'cap', esc(i.title)));
      it.title = inside ? 'In the console: click to eject' : `Play ${i.title}`;
      it.onclick = () => { if (slotInfo && slotInfo.name === n) eject(); else insert(i, { cell: it }); };
      rack.append(it);
    }
    for (const [it, c] of cells) c.style.transform = tf(shelfPose(it));
  }

  // ---------- performance (right panel, under the shelf) ----------
  const perf = { hist: [], f: 0, t: performance.now() };
  setInterval(() => {
    const m = APP.machine, now = performance.now();
    const live = APP.powered && APP.loaded && APP.running;
    const fps = live ? Math.max(0, (m.frame - perf.f) * 1000 / (now - perf.t)) : 0;
    perf.f = m.frame; perf.t = now;
    const cpu = live && !m.booting ? (m.overrun ? 1 : m.lastCycles / HW.CYCLES_PER_FRAME) : 0;
    perf.hist.push(cpu); if (perf.hist.length > 60) perf.hist.shift();
    if (tab !== 'home') return;
    const peak = Math.max(0, ...perf.hist.slice(-8));
    $('perfState').textContent = !APP.powered ? 'off' : !APP.cart ? 'no cartridge' : m.halted ? (m.pirate ? 'pirate copy' : 'no license') : m.booting ? 'booting' : APP.running ? 'running' : 'paused';
    $('perfFps').textContent = live ? `${Math.round(Math.min(HW.FPS, fps))} / ${HW.FPS}` : '–';
    $('perfCpu').textContent = live ? (m.overrun ? 'SLOWDOWN' : `${Math.round(cpu * 100)}% · peak ${Math.round(peak * 100)}%`) : '–';
    const bar = $('perfCpuBar');
    bar.style.width = cpu * 100 + '%';
    bar.style.background = cpu > 0.9 ? 'var(--bad)' : cpu > 0.7 ? 'var(--warn)' : 'var(--good)';
    let st = null; try { st = live ? m.stats() : null; } catch { st = null; }
    $('perfSpr').textContent = st ? `${st.sprites} / ${HW.SPR_COUNT} · peak ${st.peakSprites}` : '–';
    $('perfCol').textContent = live && !m.booting ? `${new Set(m.screen).size} / 64` : '–';
    $('perfRom').textContent = APP.cart ? `${APP.cart.rom.length} / ${HW.ROM_SIZE} B` : '–';
    const cv = $('perfSpark'), c = cv.getContext('2d'), w = cv.width, h = cv.height;
    c.clearRect(0, 0, w, h);
    c.strokeStyle = 'rgba(255,255,255,.12)'; c.beginPath(); c.moveTo(0, h * 0.3 + 0.5); c.lineTo(w, h * 0.3 + 0.5); c.stroke();
    const g = c.createLinearGradient(0, 0, 0, h); g.addColorStop(0, 'rgba(255,95,109,.85)'); g.addColorStop(0.35, 'rgba(255,205,117,.75)'); g.addColorStop(1, 'rgba(167,240,112,.55)');
    c.fillStyle = g; c.beginPath(); c.moveTo(0, h);
    perf.hist.forEach((v, k) => c.lineTo(w - (perf.hist.length - 1 - k) * (w / 59), h - 2 - v * (h - 4)));
    c.lineTo(w, h); c.closePath(); c.fill();
  }, 250);

  // =====================================================================
  //  Library: boxed cartridges
  // =====================================================================
  let libFilter = 'all';
  function buildLibrary() {
    libBuilt = true;
    const grid = $('libGrid');
    grid.innerHTML = '';
    for (const n of names()) {
      const i = info(n);
      const g = el('div', 'game'); g.dataset.name = n;
      const w = el('div', 'boxWrap'); w.tabIndex = 0;
      w.innerHTML = `<div class="spineEdge" style="background-image:url('${i.art.spine}')"></div><div class="cover" style="background-image:url('${i.art.front}')"></div><div class="glare"></div><div class="star">&#9733;</div>`;
      const hov = el('div', 'hov');
      const bf = el('button', 'btn fav'), bp = el('button', 'btn hot', '&#9654; Play');
      const favLabel = () => { bf.classList.toggle('on', isFav(n)); bf.innerHTML = isFav(n) ? '&#9733; Favorite' : '&#9734; Add to favorites'; };
      favLabel(); bf._sync = favLabel;
      bf.onclick = e => { e.stopPropagation(); if (isFav(n)) setFav(n, false); else favFromLibrary(i, w); };
      bp.onclick = e => { e.stopPropagation(); playFromLibrary(i, w); };
      hov.append(bf, bp); w.append(hov);
      w.onclick = () => openViewer(i, w);
      w.onkeydown = e => { if (e.key === 'Enter') openViewer(i, w); };
      w.onpointermove = e => { const r = w.getBoundingClientRect(); w.style.setProperty('--gx', ((e.clientX - r.left) / r.width * 100) + '%'); w.style.setProperty('--gy', ((e.clientY - r.top) / r.height * 100) + '%'); };
      g.append(w, el('div', 'meta', `<b>${esc(i.title)}</b><small>${esc([i.developer, i.genre].filter(Boolean).join(' · ') || 'MICO cartridge')}</small>`));
      grid.append(g);
    }
    sortLibrary(); refreshFavMarks();
  }
  function sortLibrary() {
    const grid = $('libGrid'), k = $('libSort').value, q = $('libSearch').value.trim().toLowerCase();
    const items = [...grid.children].sort((a, b) => {
      const A = info(a.dataset.name), B = info(b.dataset.name);
      return k === 'dev' ? (A.developer || '~').localeCompare(B.developer || '~') || A.title.localeCompare(B.title) : A.title.localeCompare(B.title);
    });
    let shown = 0;
    for (const g of items) {
      const i = info(g.dataset.name);
      const hit = (!q || (i.title + ' ' + i.developer + ' ' + i.genre).toLowerCase().includes(q)) && (libFilter === 'all' || isFav(i.name));
      g.classList.toggle('hidden', !hit); shown += hit;
      grid.append(g);
    }
    $('libCount').textContent = `${shown} of ${items.length} game${items.length === 1 ? '' : 's'}`;
  }
  function refreshFavMarks() {
    for (const g of document.querySelectorAll('#libGrid .game')) {
      const w = g.querySelector('.boxWrap'); w.classList.toggle('isFav', isFav(g.dataset.name));
      const b = g.querySelector('.btn.fav'); if (b && b._sync) b._sync();
    }
    if (libFilter === 'fav') sortLibrary();
  }
  $('libSort').onchange = sortLibrary;
  $('libSearch').oninput = sortLibrary;
  for (const b of document.querySelectorAll('#libFilter button')) b.onclick = () => {
    libFilter = b.dataset.f;
    for (const x of document.querySelectorAll('#libFilter button')) x.classList.toggle('on', x === b);
    sortLibrary();
  };
  $('libOpen').onclick = () => $('open').click();

  // The box opens, the cartridge slides out. Returns the cartridge flyer and where it is.
  async function openBox(i, w) {
    const r = rectOf(w.querySelector('.cover'));
    const fx = $('fx');
    const tray = el('div', 'openBox'); Object.assign(tray.style, { left: r.left + 'px', top: r.top + 'px', width: r.width + 'px', height: r.height + 'px' });
    tray.append(el('div', 'tray'));
    const cartR = fitRect({ left: r.left + r.width * 0.1, top: r.top + r.height * 0.14, width: r.width * 0.8, height: r.height * 0.72 });
    const lidBox = el('div', 'openBox'); Object.assign(lidBox.style, { left: r.left + 'px', top: r.top + 'px', width: r.width + 'px', height: r.height + 'px' });
    const pivot = el('div', 'lidPivot'), lid = el('div', 'lid'); lid.style.backgroundImage = `url('${i.art.front}')`;
    pivot.append(lid, el('div', 'lidBack')); lidBox.append(pivot);
    fx.append(tray);
    const f = flyer(i); f.style.transform = T(cartR);
    fx.append(lidBox);
    w.style.visibility = 'hidden';
    await anim(pivot, [{ transform: 'rotateY(0)' }, { transform: 'rotateY(-160deg)' }], { duration: 600, easing: 'cubic-bezier(.3,.7,.3,1)' });
    const out = { left: cartR.left + r.width * 0.25, top: cartR.top - r.height * 0.22, width: cartR.width * 1.15, height: cartR.height * 1.15 };
    await anim(f, [{ transform: T(cartR) }, { transform: T(out) }], { duration: 450, easing: 'cubic-bezier(.2,.8,.3,1.2)' });
    anim(tray, [{ opacity: 1 }, { opacity: 0 }], 300).then(() => tray.remove());
    anim(lidBox, [{ opacity: 1 }, { opacity: 0 }], 300).then(() => { lidBox.remove(); w.style.visibility = ''; });
    await wait(160);
    return { fly: f, rect: out };
  }
  async function playFromLibrary(i, w) {
    if (busy) return;
    const got = await openBox(i, w);
    showTab('home'); await frame();
    await insert(i, { rect: got.rect, flat: got.fly });
  }
  async function favFromLibrary(i, w) {
    if (busy) return;
    busy = true;
    try {
      const got = await openBox(i, w);
      setFav(i.name, true);
      shelfMode = 'fav';
      showTab('home'); await frame();
      const item = [...document.querySelectorAll('.rackItem')].find(n => n.dataset.name === i.name);
      const c = item && item.querySelector('.cart3d');
      if (!c) { got.fly.remove(); return; }
      item.scrollIntoView({ block: 'nearest' }); await frame();
      c.style.visibility = 'hidden';
      const cr = c.querySelector('.cartFace').getBoundingClientRect();
      const to = { left: cr.left, top: cr.top, width: cr.width, height: cr.height };
      const mid = { left: (got.rect.left + to.left) / 2, top: Math.min(got.rect.top, to.top) - 120, width: (got.rect.width + to.width) / 2, height: (got.rect.height + to.height) / 2 };
      await anim(got.fly, [{ transform: T(got.rect, 0) }, { transform: T(mid, -20) }, { transform: T(to, 0) }], { duration: 850, easing: 'ease-in-out' });
      got.fly.remove();
      c.style.visibility = '';
      item.classList.add('flash');
    } finally { busy = false; }
  }

  // =====================================================================
  //  Box viewer: 3D box (front / spine / back), info, screenshots, manual
  // =====================================================================
  let vRot = { x: 4, y: -22 }, vInfoCart = null, vFrom = null;
  const box3d = $('box3d');
  const setRot = () => { box3d.style.transform = `rotateX(${vRot.x}deg) rotateY(${vRot.y}deg)`; };
  function openViewer(i, fromBox) {
    vInfoCart = i; vFrom = fromBox || null;
    box3d.querySelector('.f').style.backgroundImage = `url('${i.art.front}')`;
    box3d.querySelector('.b').style.backgroundImage = `url('${i.art.back}')`;
    box3d.querySelector('.l').style.backgroundImage = `url('${i.art.spine}')`;
    box3d.querySelector('.r').style.backgroundImage = `linear-gradient(90deg, rgba(0,0,0,.5), rgba(0,0,0,.2)), url('${i.art.spine}')`;
    vRot = { x: 4, y: -22 }; setRot(); navOn('front');
    const rom = romOf(i.name);
    const facts = [['Developer', i.developer], ['Year', i.year], ['Genre', i.genre], ['Players', i.players], ['Size', rom ? `${rom.length} bytes` : ''],
      ['License', rom ? ({ ok: 'yes', none: 'none', pirate: 'PIRATE' })[HW.licenseState(rom)] : '']].filter(f => f[1] !== '' && f[1] != null);
    const v = $('vInfo');
    v.innerHTML = `<div><h3>${esc(i.title)}</h3>${i.tagline ? `<div class="tagline">${esc(i.tagline)}</div>` : ''}</div>
      <div class="facts">${facts.map(([k, x]) => `<span>${k} <b>${esc(x)}</b></span>`).join('')}</div>
      ${i.description ? `<p>${esc(i.description)}</p>` : ''}
      <div class="shots">${i.screenshots.map(s => `<img alt="screenshot" src="${esc(s)}">`).join('')}</div>
      ${i.generated ? `<small style="color:var(--dim)">This cartridge has no box art yet, so MICO made one${i.autoShots ? ' and took the screenshots itself' : ''}. Developers: see "Cartridge art" in the README.</small>` : ''}
      <div class="vActs"></div>`;
    for (const im of v.querySelectorAll('.shots img')) im.onclick = () => { $('zoomShot').querySelector('img').src = im.src; $('zoomShot').classList.add('on'); };
    const acts = v.querySelector('.vActs');
    const bp = el('button', 'btn hot', '&#9654; Play'), bf = el('button', 'btn fav' + (isFav(i.name) ? ' on' : ''), isFav(i.name) ? '&#9733; Favorite' : '&#9734; Add to favorites');
    const bm = el('button', 'btn pink', '&#128214; Manual');
    if (!i.manual) { bm.disabled = true; bm.style.opacity = 0.45; bm.title = 'This game has no manual'; }
    bp.onclick = () => {
      const r = rectOf(box3d.querySelector('.f'));
      closeModal('viewer');
      if (vFrom && tab === 'library') playFromLibrary(i, vFrom);
      else { showTab('home'); insert(i, { rect: fitRect(r) }); }
    };
    bf.onclick = () => {
      if (isFav(i.name)) { setFav(i.name, false); openViewer(i, vFrom); return; }
      closeModal('viewer');
      if (vFrom && tab === 'library') favFromLibrary(i, vFrom); else { setFav(i.name, true); renderShelf(); }
    };
    bm.onclick = () => openManual(i);
    acts.append(bp, bf, bm);
    openModal('viewer');
  }
  function navOn(k) { for (const b of $('boxNav').children) b.classList.toggle('on', b.dataset.v === k); }
  for (const b of $('boxNav').children) b.onclick = () => { vRot = { x: 4, y: { front: -22, spine: 72, back: 158 }[b.dataset.v] }; setRot(); navOn(b.dataset.v); };
  (function dragBox() {
    let drag = null;
    $('boxStage').addEventListener('pointerdown', e => { drag = { x: e.clientX, y: e.clientY, r: { ...vRot } }; box3d.classList.add('drag'); $('boxStage').setPointerCapture(e.pointerId); });
    $('boxStage').addEventListener('pointermove', e => {
      if (!drag) return;
      vRot = { x: Math.max(-35, Math.min(35, drag.r.x - (e.clientY - drag.y) * 0.3)), y: drag.r.y + (e.clientX - drag.x) * 0.5 }; setRot();
    });
    const end = () => { if (!drag) return; drag = null; box3d.classList.remove('drag'); navOn(''); };
    $('boxStage').addEventListener('pointerup', end); $('boxStage').addEventListener('pointercancel', end);
  })();
  $('zoomShot').onclick = () => $('zoomShot').classList.remove('on');

  // =====================================================================
  //  Manual: markdown pages (split by ---) printed as an old paper booklet
  // =====================================================================
  function mdPage(src) {
    const inl = s => esc(s).replace(/`([^`]+)`/g, '<code>$1</code>').replace(/\*\*([^*]+)\*\*/g, '<b>$1</b>').replace(/\*([^*]+)\*/g, '<i>$1</i>');
    const out = []; let list = null, para = [];
    const flush = () => { if (para.length) { out.push(`<p>${inl(para.join(' '))}</p>`); para = []; } if (list) { out.push(`<${list.t}>${list.items.map(x => `<li>${inl(x)}</li>`).join('')}</${list.t}>`); list = null; } };
    for (const raw of src.split('\n')) {
      const l = raw.trim();
      let m;
      if (!l) { flush(); continue; }
      if ((m = /^(#{1,3})\s+(.*)$/.exec(l))) { flush(); out.push(`<h${m[1].length}>${inl(m[2])}</h${m[1].length}>`); continue; }
      if ((m = /^!\[([^\]]*)\]\((\S+)\)$/.exec(l))) {
        flush();
        if (/^data:image\/(png|jpeg|gif|webp);base64,[A-Za-z0-9+/=]+$/.test(m[2])) out.push(`<figure><img alt="${esc(m[1])}" src="${m[2]}">${m[1] ? `<figcaption>${esc(m[1])}</figcaption>` : ''}</figure>`);
        continue;
      }
      if ((m = /^>\s?(.*)$/.exec(l))) { flush(); out.push(`<blockquote>${inl(m[1])}</blockquote>`); continue; }
      if ((m = /^([-*]|\d+\.)\s+(.*)$/.exec(l))) {
        if (para.length) { out.push(`<p>${inl(para.join(' '))}</p>`); para = []; }
        const t = /\d/.test(m[1]) ? 'ol' : 'ul';
        if (list && list.t !== t) flush();
        if (!list) list = { t, items: [] };
        list.items.push(m[2]); continue;
      }
      if (list) flush();
      para.push(l);
    }
    flush();
    return out.join('');
  }
  let book = null;
  function pageEl(k, side) {
    const p = el('div', 'page ' + side);
    if (k >= book.pages.length) { p.classList.add('blank'); return p; }
    p.innerHTML = `<div class="hdr"><span>${esc(book.title)}</span><span>Instruction booklet</span></div>${book.pages[k]}<div class="num">${k + 1}</div>`;
    return p;
  }
  function renderSpread() {
    const b = $('book'); b.innerHTML = '';
    if (book.single) b.append(pageEl(book.at, 'right'));
    else b.append(pageEl(book.at, 'left'), pageEl(book.at + 1, 'right'));
    const per = book.single ? 1 : 2;
    $('pgInfo').textContent = book.single ? `Page ${book.at + 1} of ${book.pages.length}` : `Pages ${book.at + 1}–${Math.min(book.at + 2, book.pages.length)} of ${book.pages.length}`;
    $('pgPrev').disabled = book.at === 0; $('pgNext').disabled = book.at + per >= book.pages.length;
  }
  function openManual(i) {
    book = { title: i.title, pages: i.manual.split(/^---\s*$/m).map(mdPage), at: 0, single: innerWidth < 820, busy: false };
    renderSpread(); openModal('manual');
  }
  async function turn(dir) {
    if (!book || book.busy) return;
    const per = book.single ? 1 : 2, to = book.at + dir * per;
    if (to < 0 || to >= book.pages.length) return;
    if (book.single) { book.at = to; renderSpread(); return; }
    book.busy = true;
    const b = $('book'), [L, R] = b.children, pw = R.offsetWidth;
    const t = el('div', 'turn'); Object.assign(t.style, { width: pw + 'px', height: R.offsetHeight + 'px' });
    if (dir > 0) { t.append(pageEl(book.at + 1, 'right'), Object.assign(pageEl(to, 'left back'), {})); b.replaceChild(pageEl(to + 1, 'right'), R); }
    else { t.style.left = '0'; t.style.right = 'auto'; t.style.transformOrigin = 'right center'; t.append(pageEl(book.at, 'left'), pageEl(to + 1, 'right back')); b.replaceChild(pageEl(to, 'left'), L); }
    b.append(t);
    await anim(t, [{ transform: 'rotateY(0)' }, { transform: `rotateY(${dir > 0 ? -180 : 180}deg)` }], { duration: 650, easing: 'cubic-bezier(.4,.1,.3,1)' });
    book.at = to; renderSpread(); book.busy = false;
  }
  $('pgPrev').onclick = () => turn(-1);
  $('pgNext').onclick = () => turn(1);
  window.addEventListener('keydown', e => {
    if (!$('manual').classList.contains('on')) return;
    if (e.key === 'ArrowRight') turn(1); else if (e.key === 'ArrowLeft') turn(-1);
  });

  // =====================================================================
  //  Startup: ?play=<cart> puts that cartridge in the console (press Power), #home / #library / #dev
  // =====================================================================
  const params = new URLSearchParams(location.search);
  const hash = location.hash.slice(1);
  let first = ['home', 'library', 'dev'].includes(hash) ? hash : params.has('play') ? 'home' : params.has('dev') ? 'dev' : LS.get('mico.tab', 'home');
  showTab(first);
  const want = params.get('play');
  if (want && SRC[want] != null) {
    const i = info(want), rom = romOf(want);
    if (rom) {
      const node = nodeOf(i); layer.append(node); slotNode = node; slotInfo = i;
      node.onclick = e => { e.stopPropagation(); eject(); }; node.title = 'Click to eject';
      APP.setCart({ name: want, title: i.title, rom, info: i }); addRecent(want); renderShelf();
    }
  }
  APP.emit();
  APP.fitScreen();
  requestAnimationFrame(() => APP.fitScreen());
})();
