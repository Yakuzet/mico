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
  // games added with "Add .mico file" ({ title, src } or { title, rom: base64 }), built-in games removed
  // from the Library, and genres picked in the box viewer: all kept in this browser
  let USER = LS.get('mico.userCarts', {});
  if (!USER || typeof USER !== 'object') USER = {};
  let hidden = LS.get('mico.hidden', []);
  const genreOf = LS.get('mico.genres', {});
  const has = n => USER[n] != null || (SRC[n] != null && !hidden.includes(n));
  const GENRES = ['Action', 'Adventure', 'Demo', 'Platformer', 'Puzzle', 'Racing', 'Rhythm', 'RPG', 'Shooter', 'Sports', 'Strategy', 'Other'];
  const hashHue = s => { let x = 7; for (const ch of s) x = (x * 31 + ch.charCodeAt(0)) >>> 0; return x % 12; };
  function romOf(name) {
    if (romCache[name] !== undefined) return romCache[name];
    const u = USER[name];
    if (u && u.rom) { const b = atob(u.rom), x = new Uint8Array(b.length); for (let k = 0; k < b.length; k++) x[k] = b.charCodeAt(k); return (romCache[name] = x); }
    const text = u ? u.src : SRC[name];
    const r = text != null ? MICOASM.assemble(text) : null;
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
  function metaOf(n) {
    const m = Object.assign({}, USER[n] ? { title: USER[n].title, developer: USER[n].developer || '' } : META[n] || {});
    if (genreOf[n]) m.genre = genreOf[n];
    return m;
  }
  const info = name => infoCache[name] || (infoCache[name] = makeInfo(name, metaOf(name)));
  const names = () => [...Object.keys(SRC).filter(n => !hidden.includes(n)), ...Object.keys(USER)];
  let favs = LS.get('mico.favs', null);
  if (!Array.isArray(favs)) { favs = names().filter(n => META[n]); LS.set('mico.favs', favs); }   // first visit: carts with box art
  favs = favs.filter(has);
  let recent = LS.get('mico.recent', []).filter(has);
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
    if ($('qCrt')) $('qCrt').classList.toggle('on', !!S.crt);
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
    placeRes();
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
  let homeZoom = Math.max(0.3, Math.min(1, +LS.get('mico.homeZoom', 1) || 1));   // the resize grip (1 = as big as fits)
  const isBare = () => document.body.classList.contains('bare');
  let held = null;                            // a cartridge on its way from a Library box (its shelf spot stays empty)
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
      const rig = $('rig'), cap = rig.querySelector('.rigCap'), bare = isBare(), S = RIG.screen;
      const aw = rig.clientWidth - 40, ah = rig.clientHeight - 24 - (bare ? 44 : cap.offsetHeight + 14);
      if (aw <= 0 || ah <= 0) return;
      const dpr = window.devicePixelRatio || 1;
      const maxW = (bare ? Math.min(aw, ah * HW.W / HW.H) : S.w * Math.min(aw / RIG.w, ah / RIG.h)) * homeZoom;
      let cssW;
      if (mode === 'fit') cssW = maxW;
      else if (+mode) cssW = +mode * HW.W;
      else {                                  // auto: whole pixels, unless that would leave a lot of room unused
        const k = Math.floor(maxW * dpr / HW.W);
        cssW = k >= 1 && k * HW.W / dpr >= maxW * 0.94 ? k * HW.W / dpr : maxW;
      }
      cssW = Math.max(96, cssW);
      if (bare) {
        const cssH = cssW * HW.H / HW.W;
        Object.assign(stage.style, { width: cssW + 'px', height: cssH + 'px' });
        Object.assign(glass.style, { left: '0px', top: '0px', width: cssW + 'px', height: cssH + 'px' });
        if (APP.canvas.parentElement === glass) { APP.canvas.style.width = cssW + 'px'; APP.canvas.style.height = cssH + 'px'; }
        return;
      }
      K = cssW / S.w;
      Object.assign(stage.style, { width: RIG.w * K + 'px', height: RIG.h * K + 'px' });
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
    $('tvHint').classList.remove('show');            // a switched-off screen shows nothing
    document.title = a.cart ? `${a.cart.title} — MICO` : 'MICO: Mini Entertainment Computer';
  });
  APP.canvas.addEventListener('animationend', e => { if (e.animationName === 'crtOn') APP.canvas.classList.remove('crtOn'); });
  glass.addEventListener('pointerdown', () => { if (!APP.powered && APP.cart) APP.power(true); });
  const press = id => { const b = $(id); b.classList.add('down'); setTimeout(() => b.classList.remove('down'), 140); };
  $('conPower').onclick = () => { press('conPower'); APP.power(); if (APP.powered && APP.cart) APP.canvas.focus(); };
  $('conReset').onclick = () => { press('conReset'); APP.reset(); APP.canvas.focus(); };
  $('conEject').onclick = () => { press('conEject'); eject(); };
  // screen only (no MICO around the picture), fullscreen, and the resize grip
  $('bPower').onclick = () => { APP.power(); if (APP.powered && APP.cart) APP.canvas.focus(); };
  $('bReset').onclick = () => { APP.reset(); APP.canvas.focus(); };
  $('bEject').onclick = () => eject();
  $('homeFs').onclick = () => APP.toggleFullscreen();
  function setView(v) {
    document.body.classList.toggle('bare', v === 'bare');
    LS.set('mico.view', v);
    for (const b of $('viewSeg').children) b.classList.toggle('on', b.dataset.v === v);
    if (slotNode && !flying && v !== 'bare') { requestAnimationFrame(() => { UI.layout(); }); }
    APP.fitScreen();
  }
  for (const b of $('viewSeg').children) b.onclick = () => setView(b.dataset.v);
  // Screen quick settings (under the cartridges): picture size and the CRT look
  const qSize = $('qSize');
  function showZoom() { qSize.value = Math.round(homeZoom * 100); $('qSizeV').textContent = qSize.value + '%'; }
  qSize.oninput = () => { homeZoom = +qSize.value / 100; showZoom(); UI.layout('fit'); };
  qSize.onchange = () => { LS.set('mico.homeZoom', homeZoom); UI.layout(); };
  qSize.ondblclick = () => { homeZoom = 1; LS.set('mico.homeZoom', 1); showZoom(); UI.layout(); };
  showZoom();
  $('qCrt').onclick = () => { $('optCrt').checked = !$('optCrt').checked; $('optCrt').onchange({ target: $('optCrt') }); };

  const rectOf = n => { const r = n.getBoundingClientRect(); return { left: r.left, top: r.top, width: r.width, height: r.height }; };
  const fitRect = (r, w = CW, h = CH) => { const s = Math.min(r.width / w, r.height / h); return { left: r.left + (r.width - w * s) / 2, top: r.top + (r.height - h * s) / 2, width: w * s, height: h * s }; };
  const homeOnScreen = () => tab === 'home' && !document.hidden && !!RIG && !isBare();
  const clunk = () => { stage.classList.remove('clunk'); void stage.offsetWidth; stage.classList.add('clunk'); };

  let busy = false;
  // Insert a cartridge. from: { cell } (a shelf cell: its own cartridge flies), { rect } (a screen
  // rectangle, e.g. the label side of a cartridge just taken out of its box), or nothing (no animation).
  async function insert(i, from, rom) {
    if (busy) return;
    rom = rom || romOf(i.name);
    if (!rom) { alert(`${i.title} could not be loaded (see the Dev tab log).`); if (held) { held.remove(); held = null; renderShelf(); } return; }
    busy = true;
    try {
      if (APP.cart) await eject(true);
      const node = nodeOf(i);
      node.classList.remove('tilt'); clearTimeout(node._t);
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
        layer.append(node);                     // the cartridge itself leaves the shelf (or the box)
        held = null;
        slotNode = node; slotInfo = i;
        if (from.cell) renderShelf();
        const front = { ...slotPose(0), y: slotPose(0).y - 6 * K };
        await move(node, arc(start, front, Math.max(90, stage.clientHeight * 0.3)), { duration: 1150 });
        setClip(true);
        await move(node, [{ transform: tf(front) }, { transform: tf(slotPose(0)), offset: 0.25 }, { transform: tf(slotPose(1)) }], { duration: 420, easing: 'cubic-bezier(.5,0,.75,.3)' });
        clunk();
        flying = false;
      } else {
        layer.append(node); slotNode = node; slotInfo = i; held = null;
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
        const shelfShown = () => !document.body.classList.contains('shelfOff') && !document.body.classList.contains('rackMin') && $('rack').offsetParent;
        const cellOf = () => i && $('rack').querySelector(`.rackItem[data-name="${CSS.escape(i.name)}"]`);
        renderShelf(node);                       // its shelf spot comes back, still empty
        // not on the shelf page that is showing (e.g. not a favourite): it goes back to Recent
        if (!cellOf() && i && recent.includes(i.name) && shelfShown()) { shelfMode = 'recent'; renderShelf(node); }
        let cell = shelfShown() ? cellOf() : null;
        if (cell) {
          const rr = $('rack').getBoundingClientRect(), c0 = cell.getBoundingClientRect();
          if (c0.top < rr.top || c0.bottom > rr.bottom) { cell.scrollIntoView({ block: 'nearest' }); await frame(); }
        }
        const out = slotPose(-0.12);
        if (cell) {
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
  // a cartridge file: it drops in from above the MICO
  APP.insertFile = (rom, name) => {
    const r = stage.getBoundingClientRect(), w = Math.max(80, r.width * 0.2);
    insert({ ...makeInfo(name, { title: name }, rom), file: true }, homeOnScreen() ? { rect: { left: r.left + r.width / 2 - w / 2, top: r.top - w * 1.4, width: w, height: w * CH / CW } } : null, rom);
  };

  // =====================================================================
  //  Home shelf: favourites / recent as standing 3D cartridges. Click one: it goes into the console.
  // =====================================================================
  let shelfMode = 'fav';
  for (const b of document.querySelectorAll('#shelfTabs button')) b.onclick = () => { shelfMode = b.dataset.shelf; renderShelf(); };
  // away: a cartridge node that is flying back right now (its spot stays empty until it lands)
  function renderShelf(away) {
    for (const b of document.querySelectorAll('#shelfTabs button')) b.classList.toggle('on', b.dataset.shelf === shelfMode);
    const rack = $('rack'), list = (shelfMode === 'fav' ? favs : recent).filter(has);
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
      if (inside || (away && node === away) || (held && node === held)) it.append(el('div', 'hole', inside ? 'IN THE<br>CONSOLE' : ''));
      else {
        const c = nodeOf(i); c.onclick = null; c.title = ''; c.style.opacity = ''; c.classList.remove('tilt'); it.append(c); cells.push([it, c]);
        // the cartridge turns to follow the mouse
        it.onpointermove = e => {
          if (c.parentElement !== it || flying) return;
          const r = it.getBoundingClientRect(), mx = ((e.clientX - r.left) / r.width - 0.5) * 2, my = ((e.clientY - r.top) / r.height - 0.4) * 2;
          const p = shelfPose(it);
          clearTimeout(c._t); c.classList.add('tilt');
          c.style.transform = tf({ ...p, y: p.y - 8, z: 34, ry: p.ry + mx * 36, rx: p.rx - my * 24, s: p.s * 1.04 });
        };
        it.onpointerleave = () => { if (c.parentElement !== it) return; c.style.transform = tf(shelfPose(it)); c._t = setTimeout(() => c.classList.remove('tilt'), 200); };
      }
      it.append(el('div', 'cap', esc(i.title)));
      it.title = inside ? 'In the console: click to eject' : `Play ${i.title}`;
      it.onclick = () => { if (slotInfo && slotInfo.name === n) eject(); else insert(i, { cell: it }); };
      rack.append(it);
    }
    for (const [it, c] of cells) c.style.transform = tf(shelfPose(it));
  }
  function reposeShelf() {
    for (const it of $('rack').querySelectorAll('.rackItem')) { const c = it.querySelector('.cart3d'); if (c && !c.classList.contains('tilt')) c.style.transform = tf(shelfPose(it)); }
  }
  new ResizeObserver(() => reposeShelf()).observe($('rack'));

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
    $('perfState').textContent = !APP.powered ? 'off' : !APP.cart ? 'no cartridge' : m.halted ? (m.pirate ? 'pirate copy' : 'no license') : m.booting ? 'booting' : APP.running ? (m.devBoot ? 'running (dev mode)' : 'running') : 'paused';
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

  // ---------- pane sizes and minimize buttons (kept in this browser) ----------
  // A drag handle sets a pane's width or height; double-click puts the default back.
  function splitter(h, target, o) {
    const prop = o.axis === 'x' ? 'width' : 'height', key = 'mico.size.' + o.key;
    const saved = LS.get(key, null);
    if (saved) target.style[prop] = saved + 'px';
    h.addEventListener('pointerdown', e => {
      e.preventDefault(); h.setPointerCapture(e.pointerId); h.classList.add('drag'); document.body.classList.add('resizing');
      const at = o.axis === 'x' ? e.clientX : e.clientY, s0 = prop === 'width' ? target.offsetWidth : target.offsetHeight;
      const mv = ev => {
        const d = (o.axis === 'x' ? ev.clientX : ev.clientY) - at;
        const v = Math.round(Math.max(o.min(), Math.min(o.max(), s0 - d)));
        target.style[prop] = v + 'px'; LS.set(key, v); if (o.after) o.after();
      };
      const up = () => {
        h.classList.remove('drag'); document.body.classList.remove('resizing');
        h.removeEventListener('pointermove', mv); h.removeEventListener('pointerup', up); h.removeEventListener('pointercancel', up);
        if (o.after) o.after();
      };
      h.addEventListener('pointermove', mv); h.addEventListener('pointerup', up); h.addEventListener('pointercancel', up);
    });
    h.ondblclick = () => { target.style[prop] = ''; LS.set(key, null); if (o.after) o.after(); };
  }
  const fit = () => APP.fitScreen();
  splitter($('shelfSplit'), $('shelf'), { axis: 'x', key: 'shelf', min: () => 240, max: () => Math.min(720, innerWidth * 0.6), after: () => { reposeShelf(); fit(); } });
  splitter($('perfSplit'), $('perf'), { axis: 'y', key: 'perf', min: () => 70, max: () => $('shelf').clientHeight - 150 });
  splitter($('splitEd'), $('devSide'), { axis: 'x', key: 'devSide', min: () => 320, max: () => $('dev').clientWidth - 300, after: fit });
  splitter($('splitInfo'), $('info'), { axis: 'x', key: 'info', min: () => 200, max: () => 620, after: fit });
  splitter($('splitLog'), $('devLog'), { axis: 'y', key: 'log', min: () => 34, max: () => $('devStageWrap').clientHeight - 150, after: fit });

  const bodyFlag = (cls, on) => { document.body.classList.toggle(cls, on); LS.set('mico.' + cls, on); };
  function syncPanels() {
    const b = document.body.classList;
    $('rackMin').innerHTML = b.contains('rackMin') ? '+' : '&ndash;'; $('rackMin').title = b.contains('rackMin') ? 'Show the cartridges' : 'Minimize';
    $('perfMin').innerHTML = b.contains('perfMin') ? '+' : '&ndash;'; $('perfMin').title = b.contains('perfMin') ? 'Show the performance meters' : 'Minimize';
    requestAnimationFrame(() => { reposeShelf(); fit(); });
  }
  for (const k of ['rackMin', 'perfMin', 'shelfOff', 'perfDetail']) document.body.classList.toggle(k, !!LS.get('mico.' + k, false));
  $('rackMin').onclick = () => { bodyFlag('rackMin', !document.body.classList.contains('rackMin')); syncPanels(); };
  $('perfMin').onclick = () => { bodyFlag('perfMin', !document.body.classList.contains('perfMin')); syncPanels(); };
  $('shelfHide').onclick = () => { bodyFlag('shelfOff', true); syncPanels(); };
  $('shelfRail').onclick = () => { bodyFlag('shelfOff', false); syncPanels(); };
  $('perfMore').onclick = () => {
    bodyFlag('perfDetail', !document.body.classList.contains('perfDetail'));
    if (document.body.classList.contains('perfMin')) bodyFlag('perfMin', false);
    placeRes(); syncPanels();
  };
  // the Dev tab's RESOURCES meters: shown under Performance when Details is on
  function placeRes() {
    const w = $('resWrap'), detail = document.body.classList.contains('perfDetail');
    $('perfMore').classList.toggle('on', detail);
    if (tab === 'home' && detail) { if (w.parentElement !== $('perfDetail')) $('perfDetail').append(w); }
    else if (w.parentElement !== $('info')) $('info').insertBefore(w, $('info').querySelector('.help'));
  }
  syncPanels();

  // =====================================================================
  //  Library: boxed cartridges
  // =====================================================================
  let libFilter = 'all';
  const sizeOf = n => { const r = romOf(n); return r ? r.length : 0; };
  const sizeText = b => b >= 1024 ? (b / 1024).toFixed(1) + ' KB' : b + ' B';
  const genreName = i => i.genre || 'No genre', devName = i => i.developer || 'Unknown developer';
  function buildLibrary() {
    libBuilt = true;
    const grid = $('libGrid');
    for (const c of grid.querySelectorAll('.cart3d')) c.remove();      // keep cartridge nodes alive
    grid.innerHTML = '';
    for (const n of names()) {
      const i = info(n);
      const g = el('div', 'game'); g.dataset.name = n;
      const w = el('div', 'boxWrap'); w.tabIndex = 0;
      const box = el('div', 'box');
      box.innerHTML = `<div class="bBack" style="background-image:url('${i.art.back}')"></div><div class="bSpine" style="background-image:url('${i.art.spine}')"></div>` +
        `<div class="bSide"></div><div class="bTop"></div><div class="bBot"></div><div class="bTray"></div>` +
        `<div class="lid"><div class="cover" style="background-image:url('${i.art.front}')"></div><div class="lidIn"></div></div>`;
      w.append(box);
      w.insertAdjacentHTML('beforeend', '<div class="star">&#9733;</div>');
      const del = el('button', 'del', '&#128465;'); del.title = 'Remove from the Library';
      del.onclick = e => { e.stopPropagation(); removeGame(i); };
      const hov = el('div', 'hov');
      const bf = el('button', 'btn fav'), bp = el('button', 'btn hot', '&#9654; Play');
      const favLabel = () => { bf.classList.toggle('on', isFav(n)); bf.innerHTML = isFav(n) ? '&#9733; Favorite' : '&#9734; Add to favorites'; };
      favLabel(); bf._sync = favLabel;
      bf.onclick = e => { e.stopPropagation(); if (isFav(n)) setFav(n, false); else favFromLibrary(i, w); };
      bp.onclick = e => { e.stopPropagation(); playFromLibrary(i, w); };
      hov.append(bf, bp); w.append(del, hov);
      w.onclick = () => { if (!w.classList.contains('busy')) openViewer(i, w); };
      w.onkeydown = e => { if (e.key === 'Enter') openViewer(i, w); };
      // the box turns towards the mouse
      w.onpointermove = e => {
        const r = w.getBoundingClientRect(), x = (e.clientX - r.left) / r.width, y = (e.clientY - r.top) / r.height;
        w.style.setProperty('--mx', ((x - 0.5) * 2).toFixed(3)); w.style.setProperty('--my', ((y - 0.5) * 2).toFixed(3));
        w.style.setProperty('--gx', x * 100 + '%'); w.style.setProperty('--gy', y * 100 + '%');
      };
      w.onpointerleave = () => { w.style.setProperty('--mx', 0); w.style.setProperty('--my', 0); };
      const sz = sizeOf(n);
      g.append(w, el('div', 'meta', `<b>${esc(i.title)}</b><small>${esc([i.developer, i.genre, sz ? sizeText(sz) : ''].filter(Boolean).join(' · ') || 'MICO cartridge')}</small>`));
      grid.append(g);
    }
    // genre filter: the genres of the games in the Library
    const gsel = $('libGenre'), keep = gsel.value;
    const gs = [...new Set(names().map(n => genreName(info(n))))].sort((a, b) => (a === 'No genre') - (b === 'No genre') || a.localeCompare(b));
    gsel.innerHTML = '<option value="">All genres</option>' + gs.map(g => `<option>${esc(g)}</option>`).join('');
    gsel.value = gs.includes(keep) ? keep : '';
    const hid = hidden.filter(n => SRC[n] != null).length;
    $('libRestore').hidden = !hid; $('libRestore').textContent = `Show removed (${hid})`;
    sortLibrary(); refreshFavMarks();
  }
  function sortLibrary() {
    const grid = $('libGrid'), k = $('libSort').value, q = $('libSearch').value.trim().toLowerCase(), gf = $('libGenre').value;
    for (const h of grid.querySelectorAll('.libGroup')) h.remove();
    const byTitle = (A, B) => A.title.localeCompare(B.title);
    const items = [...grid.querySelectorAll('.game')].sort((a, b) => {
      const A = info(a.dataset.name), B = info(b.dataset.name);
      if (k === 'dev') return devName(A).localeCompare(devName(B)) || byTitle(A, B);
      if (k === 'genre') return (genreName(A) === 'No genre') - (genreName(B) === 'No genre') || genreName(A).localeCompare(genreName(B)) || byTitle(A, B);
      if (k === 'size') return sizeOf(B.name) - sizeOf(A.name) || byTitle(A, B);
      return byTitle(A, B);
    });
    const hits = items.filter(g => {
      const i = info(g.dataset.name);
      return (!q || (i.title + ' ' + i.developer + ' ' + i.genre).toLowerCase().includes(q)) && (libFilter === 'all' || isFav(i.name)) && (!gf || genreName(i) === gf);
    });
    const groupOf = g => { const i = info(g.dataset.name); return k === 'genre' ? genreName(i) : k === 'dev' ? devName(i) : null; };
    let last = null;
    for (const g of items) {
      const hit = hits.includes(g);
      g.classList.toggle('hidden', !hit);
      const key = hit ? groupOf(g) : null;
      if (key != null && key !== last) {
        last = key;
        const n = hits.filter(x => groupOf(x) === key).length;
        grid.append(el('div', 'libGroup', `${esc(key)} <small>${n}</small>`));
      }
      grid.append(g);
    }
    $('libCount').textContent = `${hits.length} of ${items.length} game${items.length === 1 ? '' : 's'}`;
  }
  function refreshFavMarks() {
    for (const g of document.querySelectorAll('#libGrid .game')) {
      const w = g.querySelector('.boxWrap'); w.classList.toggle('isFav', isFav(g.dataset.name));
      const b = g.querySelector('.btn.fav'); if (b && b._sync) b._sync();
    }
    if (libFilter === 'fav') sortLibrary();
  }
  $('libSort').onchange = sortLibrary;
  $('libGenre').onchange = sortLibrary;
  $('libSearch').oninput = sortLibrary;
  for (const b of document.querySelectorAll('#libFilter button')) b.onclick = () => {
    libFilter = b.dataset.f;
    for (const x of document.querySelectorAll('#libFilter button')) x.classList.toggle('on', x === b);
    sortLibrary();
  };
  // Remove a game: a built-in one is only hidden ("Show removed" brings it back), an added file is deleted
  async function removeGame(i) {
    const own = USER[i.name] != null;
    if (!confirm(own ? `Remove ${i.title} from the Library?\nIt was added from a file, so it is deleted from this browser.`
      : `Remove ${i.title} from the Library?\n"Show removed" brings it back.`)) return;
    if (slotInfo && slotInfo.name === i.name) await eject();
    if (own) { delete USER[i.name]; LS.set('mico.userCarts', USER); delete romCache[i.name]; delete infoCache[i.name]; delete cartNodes[i.name]; }
    else { hidden = [...new Set([...hidden, i.name])]; LS.set('mico.hidden', hidden); }
    favs = favs.filter(has); LS.set('mico.favs', favs);
    recent = recent.filter(has); LS.set('mico.recent', recent);
    closeModal('viewer'); buildLibrary();
  }
  $('libRestore').onclick = () => { hidden = []; LS.set('mico.hidden', hidden); buildLibrary(); };
  // Open .mico file: play it once. Add .mico file: keep it in the Library (this browser).
  async function readCart(f) {
    if (/\.asm$/i.test(f.name)) {
      const text = await f.text(), r = MICOASM.assemble(text);
      if (r.errors.length) throw new Error(`${f.name}: line ${r.errors[0].line}: ${r.errors[0].msg}`);
      return { src: text, rom: r.rom };
    }
    const rom = new Uint8Array(await f.arrayBuffer());
    if (rom.length > HW.ROM_SIZE) throw new Error(`${f.name}: ${rom.length} bytes, more than a ${HW.ROM_SIZE}-byte cartridge`);
    return { rom };
  }
  const titleOf = f => f.name.replace(/\.(mico|asm)$/i, '').replace(/[-_]+/g, ' ').trim().replace(/\b\w/g, c => c.toUpperCase()) || 'Cartridge';
  $('libOpen').onclick = () => $('libOpenFile').click();
  $('libOpenFile').onchange = async e => {
    const f = e.target.files[0]; e.target.value = '';
    if (!f) return;
    let c; try { c = await readCart(f); } catch (err) { alert(err.message); return; }
    showTab('home'); await frame();
    APP.insertFile(c.rom, titleOf(f));
  };
  $('libAdd').onclick = () => $('libAddFile').click();
  $('libAddFile').onchange = async e => {
    const files = [...e.target.files]; e.target.value = '';
    const added = [], bad = [];
    for (const f of files) {
      let c; try { c = await readCart(f); } catch (err) { bad.push(err.message); continue; }
      let bin = ''; if (!c.src) for (const x of c.rom) bin += String.fromCharCode(x);
      const base = 'my-' + (f.name.replace(/\.(mico|asm)$/i, '').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '') || 'game');
      let name = base, k = 2;
      while (USER[name] != null || SRC[name] != null) name = base + '-' + k++;
      USER[name] = c.src ? { title: titleOf(f), src: c.src, added: Date.now() } : { title: titleOf(f), rom: btoa(bin), added: Date.now() };
      added.push(name);
    }
    try { LS.set('mico.userCarts', USER); }
    catch { for (const n of added) delete USER[n]; alert('This browser has no room left to keep these files.'); return; }
    if (bad.length) alert('Not added:\n' + bad.join('\n'));
    if (!added.length) return;
    buildLibrary();
    const g = $('libGrid').querySelector(`.game[data-name="${CSS.escape(added[0])}"]`);
    if (g) { g.scrollIntoView({ block: 'nearest', behavior: 'smooth' }); for (const n of added) { const x = $('libGrid').querySelector(`.game[data-name="${CSS.escape(n)}"]`); if (x) x.classList.add('flash'); } }
  };

  // The box opens (the cover swings round on the spine) and the 3D cartridge inside rises out of it.
  // The cartridge is the game's own node; it ends up held in #fx, at the same place on screen.
  async function openBox(i, w) {
    const box = w.querySelector('.box'), W = box.clientWidth, H = box.clientHeight;
    const node = nodeOf(i);
    node.classList.remove('tilt'); clearTimeout(node._t); node.onclick = null; node.style.opacity = '';
    held = node;
    const s = W * 0.74 / CW, inBox = { x: W / 2, y: H / 2, z: -11 + 13 * s, rx: 0, ry: 0, s };
    node.style.transform = tf(inBox);
    box.append(node);
    w.classList.add('busy'); box.classList.add('open');
    await wait(620);
    const up = { ...inBox, y: H * 0.34, z: inBox.z + 90, rx: -10 };
    await move(node, [{ transform: tf(inBox) }, { transform: tf(up) }], { duration: 430, easing: 'cubic-bezier(.2,.8,.3,1.1)' });
    const r = rectOf(node.querySelector('.cartFace'));
    const pose = { x: r.left + r.width / 2, y: r.top + r.height / 2, z: 0, rx: -10, ry: 0, s: r.width / CW };
    node.style.transform = tf(pose);
    $('fx').append(node);
    setTimeout(() => { box.classList.remove('open'); w.classList.remove('busy'); }, 300);
    return { node, rect: r, pose };
  }
  async function playFromLibrary(i, w) {
    if (busy || flying) return;
    if (slotInfo && slotInfo.name === i.name) { showTab('home'); return; }       // it is in the console already
    busy = true;
    let got;
    try { got = await openBox(i, w); } finally { busy = false; }
    showTab('home'); await frame();
    await insert(i, { rect: got.rect });
  }
  async function favFromLibrary(i, w) {
    if (busy || flying) return;
    if (slotInfo && slotInfo.name === i.name) { setFav(i.name, true); shelfMode = 'fav'; showTab('home'); return; }
    busy = true;
    try {
      const got = await openBox(i, w);
      setFav(i.name, true);
      shelfMode = 'fav';
      for (const k of ['shelfOff', 'rackMin']) if (document.body.classList.contains(k)) bodyFlag(k, false);
      syncPanels();
      showTab('home'); await frame();
      const item = [...document.querySelectorAll('.rackItem')].find(n => n.dataset.name === i.name);
      if (!item) { got.node.remove(); held = null; renderShelf(); return; }
      item.scrollIntoView({ block: 'nearest' }); await frame();
      const r = item.getBoundingClientRect(), p = shelfPose(item);
      await move(got.node, arc(got.pose, { ...p, x: r.left + p.x, y: r.top + p.y }, 150), { duration: 950 });
      held = null;
      renderShelf();
      const back = $('rack').querySelector(`.rackItem[data-name="${CSS.escape(i.name)}"]`);
      if (back) { back.classList.remove('flash'); void back.offsetWidth; back.classList.add('flash'); }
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
    const gl = el('label', 'vGenre', 'Genre '), gs = el('select', 'btn sel');
    gs.innerHTML = [...new Set([...GENRES, ...(i.genre ? [i.genre] : [])])].map(g => `<option${g === i.genre ? ' selected' : ''}>${esc(g)}</option>`).join('');
    if (!i.genre) gs.insertAdjacentHTML('afterbegin', '<option value="" selected>No genre</option>');
    gs.onchange = () => {
      if (gs.value) genreOf[i.name] = gs.value; else delete genreOf[i.name];
      LS.set('mico.genres', genreOf); delete infoCache[i.name];
      const ni = info(i.name); if (libBuilt) buildLibrary(); openViewer(ni, vFrom && document.contains(vFrom) ? vFrom : $('libGrid').querySelector(`.game[data-name="${CSS.escape(i.name)}"] .boxWrap`));
    };
    gl.append(gs);
    const brm = el('button', 'btn', '&#128465; Remove'); brm.title = 'Remove from the Library';
    brm.onclick = () => removeGame(i);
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
    acts.append(bp, bf, bm, gl, brm);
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
  // a page whose text runs into the page number gets a slightly smaller type (down to 12px)
  function fitPage(p) {
    const num = p.querySelector('.num'); if (!num) return;
    const last = () => { let e = num.previousElementSibling; return e && !e.classList.contains('hdr') ? e : null; };
    for (let fs = 15; fs > 12; fs -= 0.5) {
      const e = last(); if (!e) return;
      if (e.offsetTop + e.offsetHeight <= num.offsetTop - 6) return;
      p.style.fontSize = (fs - 0.5) + 'px';
    }
  }
  function renderSpread() {
    const b = $('book'); b.innerHTML = '';
    if (book.single) b.append(pageEl(book.at, 'right'));
    else b.append(pageEl(book.at, 'left'), pageEl(book.at + 1, 'right'));
    for (const p of b.children) fitPage(p);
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
    const b = $('book'), [L, R] = b.children, pw = R.offsetWidth, ph = R.offsetHeight;
    // A 3D page turn without nested 3D (no preserve-3d, no backface-visibility, no parent perspective,
    // which the book's shadow filter flattens in some browsers): the leaf is two flat faces, each with
    // its own perspective() rotateY(). The front lifts off and stands on edge at the spine (90deg),
    // then the back comes down from the edge onto the other side.
    const leaf = (page, onRight) => {
      const t = el('div', 'turn'); t.append(page);
      Object.assign(t.style, { width: pw + 'px', height: ph + 'px', left: onRight ? 'auto' : '0', right: onRight ? '0' : 'auto',
        transformOrigin: onRight ? 'left center' : 'right center' });
      const d = el('div', 'shade'); page.append(d); t.shade = d;
      return t;
    };
    let front, back;
    if (dir > 0) { front = leaf(pageEl(book.at + 1, 'right'), true); back = leaf(pageEl(to, 'left'), false); b.replaceChild(pageEl(to + 1, 'right'), R); }
    else { front = leaf(pageEl(book.at, 'left'), false); back = leaf(pageEl(to + 1, 'right'), true); b.replaceChild(pageEl(to, 'left'), L); }
    const P = 'perspective(1800px) ', up = dir > 0 ? -90 : 90;   // the free edge comes towards the reader
    back.style.visibility = 'hidden'; back.style.transform = P + `rotateY(${-up}deg)`;
    b.append(front, back);
    for (const p of [...front.children, ...back.children, ...b.children]) if (p.classList.contains('page')) fitPage(p);
    await Promise.all([
      anim(front, [{ transform: P + 'rotateY(0deg)' }, { transform: P + `rotateY(${up}deg)` }], { duration: 340, easing: 'cubic-bezier(.45,.05,.8,.6)' }),
      anim(front.shade, [{ opacity: 0 }, { opacity: 0.5 }], { duration: 340, easing: 'ease-in' })]);
    front.style.visibility = 'hidden'; back.style.visibility = '';
    await Promise.all([
      anim(back, [{ transform: P + `rotateY(${-up}deg)` }, { transform: P + 'rotateY(0deg)' }], { duration: 340, easing: 'cubic-bezier(.2,.4,.55,.95)' }),
      anim(back.shade, [{ opacity: 0.5 }, { opacity: 0 }], { duration: 340, easing: 'ease-out' })]);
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
  setView(LS.get('mico.view', 'tv') === 'bare' ? 'bare' : 'tv');
  const want = params.get('play');
  if (want && has(want)) {
    const i = info(want), rom = romOf(want);
    if (rom) {
      const node = nodeOf(i); layer.append(node); slotNode = node; slotInfo = i;
      node.onclick = e => { e.stopPropagation(); eject(); }; node.title = 'Click to eject';
      APP.setCart({ name: want, title: i.title, rom, info: i }); addRecent(want); renderShelf();
    }
  }
  if (!APP.powered) APP.power(true);          // the console is on when the page opens
  APP.emit();
  APP.fitScreen();
  requestAnimationFrame(() => APP.fitScreen());
})();
