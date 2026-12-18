// MICO fantasy console — the machine (CPU + memory + video + sound registers)
// Runs in the browser and in Node.
(function (root) {
  'use strict';

  // Engine version (semver). Bump it for every published kit: the updater compares it.
  const VERSION = '4.2.3';

  // ---- Hardware constants ------------------------------------------------
  const MEM_SIZE = 0x4000;          // 16 KB address space (upper bits ignored)
  const ADDR_MASK = 0x3FFF;
  const RAM_END = 0x0600;           // 1.5 KB RAM: $0000-$05FF
  const IO = 0x0800;                // I/O registers
  const RASTER = 0x0900;            // per-line palette table (160 bytes)
  const NT = 0x1000;                // name table: 32 x 24 tiles = 256 x 192 pixels (768 bytes)
  const NT_COLS = 32, NT_ROWS = 24;
  const ATTR = 0x1300;              // attribute table: one byte per name-table cell (768 bytes)
  const SCREEN_END = 0x1600;        // screen memory = name table + attributes = 1.5 KB ($1000-$15FF)
  const ROM = 0x2000;               // cartridge (read-only)
  const ROM_SIZE = 0x2000;          // 8 KB cartridge limit
  const W = 192, H = 160, NT_W = 256, NT_H = NT_ROWS * 8;
  const FPS = 30;
  const CYCLES_PER_FRAME = 12288;   // ~369 kHz — ~1/5 of the NES

  // I/O offsets (IO + offset)
  const R_BTN = 0x00, R_FRAME = 0x01, R_RND = 0x02;   // $03: unused (plain I/O byte)
  const R_PAL = 0x04;               // 4 bytes: background color slots 0-3 (the line palette)
  const R_SCX = 0x08, R_SCY = 0x09, R_SPLIT = 0x0A, R_CTRL = 0x0B;
  const R_SPAL = 0x0C;              // 6 bytes: sprite palette 0 (colors 1-3), palette 1 (colors 1-3)
  const R_CHR = 0x12;               // background tile bank: address = CHR * 64 (up to 256 tiles x 16 bytes)
  const R_CHRHUD = 0x13;            // tile bank for the (non-scrolling) lines above SPLIT
  const R_BPAL = 0x14;              // 9 bytes: extra background palettes 1-3 (colors 1-3 each)
  const R_STAT = 0x1D;              // status, written by the video at the end of each frame
  const R_SPR = 0x20, SPR_STRIDE = 5, SPR_COUNT = 32;
  const R_SND = 0xC0, SND_STRIDE = 4, SND_COUNT = 3;
  const CTRL_MASKL = 0x01;
  const SA_ON = 0x80, SA_FLIPX = 0x40, SA_FLIPY = 0x20, SA_16 = 0x10, SA_BEHIND = 0x02, SA_PAL1 = 0x01;
  const STAT_OVERFLOW = 0x01;       // some line had more sprite rows than fit (8 units) and dropped some
  const STAT_HIT0 = 0x02;           // sprite 0 hit: an opaque slot-0 pixel was drawn over a non-zero background pixel
  const LINE_UNITS = 8;             // sprite units per line: 8x8 = 1, 16x16 = 2 (NES: 8 sprites x 8 px)

  // ---- 64-color master palette: 4 grays + 12 hues x 5 brightness levels ----
  function hsl(h, s, l) {
    const k = n => (n + h / 30) % 12;
    const a = s * Math.min(l, 1 - l);
    const f = n => l - a * Math.max(-1, Math.min(k(n) - 3, 9 - k(n), 1));
    return [f(0), f(8), f(4)].map(v => Math.round(v * 255));
  }
  const HUES = [0, 20, 38, 54, 85, 130, 165, 190, 208, 228, 262, 310];
  const HUE_NAMES = ['red', 'orange', 'amber', 'yellow', 'lime', 'green', 'sea', 'cyan', 'sky', 'blue', 'purple', 'pink'];
  const LIGHT = [0.17, 0.31, 0.47, 0.63, 0.80];
  const SAT = [0.50, 0.60, 0.72, 0.80, 0.85];
  const PALETTE_RGB = [[12, 10, 20], [60, 58, 76], [138, 136, 152], [244, 242, 234]];
  for (const h of HUES) for (let l = 0; l < 5; l++) {
    // hue shift: darks drift slightly toward blue, lights toward yellow (more natural ramps)
    const shift = h < 200 ? (2 - l) * -4 : (l - 2) * -4;
    PALETTE_RGB.push(hsl((h + shift + 360) % 360, SAT[l], LIGHT[l]));
  }
  const PALETTE_ABGR = new Uint32Array(PALETTE_RGB.map(([r, g, b]) =>
    (0xFF000000 | (b << 16) | (g << 8) | r) >>> 0));

  // Base cycles per addressing mode
  const MODE_CYC = [2, 2, 3, 4, 4, 5, 5, 6];
  // 0 imp, 1 imm, 2 zp, 3 zp,X, 4 abs, 5 abs,X, 6 abs,Y, 7 (zp),Y

  // ---- Boot ROM (the console's own logo; costs no cartridge bytes) ----
  // MICO = MIni COmputer: a mini entertainment computer.
  // Like the Game Boy: the logo slides down from the top, plays a "pi-ling", then the cartridge starts.
  // 5x7 glyphs, 1 byte per row (bit4 = left). 28 bytes of font in total.
  const BOOT_GLYPHS = [
    [0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11],   // M
    [0x1C, 0x08, 0x08, 0x08, 0x08, 0x08, 0x1C],   // I (3 wide)
    [0x0F, 0x10, 0x10, 0x10, 0x10, 0x10, 0x0F],   // C
    [0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E],   // O
  ];
  const BOOT_WIDTHS = [5, 3, 5, 5];
  // ---- License ------------------------------------------------------------
  // Every cartridge must contain a 51-byte license block issued by the publisher for that game:
  //   "MC" (2 bytes), $FF (1 byte), e (16 bytes), s (32 bytes)
  // (e, s) is a Schnorr signature over the Ed25519 curve with a 128-bit challenge. The console holds
  // only the public key, so it can check a license but nobody can make one without the publisher's
  // private key. Otherwise the logo comes to the middle, no sound plays and the console stops there.
  // Do not try to forge, brute-force or patch this: ask the publisher for a license.
  const LICENSE_PUB = '042da3dcc9adfd9d5d9d2373d16f2649ed1d54b9d0180de90a578cbf9c17588d';
  const LICENSE_LEN = 51, LICENSE_TAG = 'MICO license v1';
  // A license is made for one exact cartridge: the signature also covers SHA-256 of the whole ROM with
  // the license bytes zeroed, so the block only unlocks the console for that cartridge, byte for byte.
  // Copied into anything else, or left in a changed game, it no longer verifies and the console treats
  // the cartridge as a pirate copy. The third byte is always $FF (LICENSE_CART); blocks with another
  // value there (the per-person licenses of MICO 4.0 - 4.2) are no longer accepted.
  const LICENSE_CART = 0xFF, CART_TAG = 'MICO cart v1';
  const lic = (() => {
    const P = 2n ** 255n - 19n, L = 2n ** 252n + 27742317777372353535851937790883648493n;
    const md = (a, m = P) => { a %= m; return a < 0n ? a + m : a; };
    const pw = (b, e, m = P) => { let r = 1n; b = md(b, m); while (e > 0n) { if (e & 1n) r = r * b % m; b = b * b % m; e >>= 1n; } return r; };
    const inv = a => pw(a, P - 2n);
    const D = md(-121665n * inv(121666n)), D2 = D * 2n % P, I = pw(2n, (P - 1n) / 4n);
    const sqrtRatio = u => { let x = pw(u, (P + 3n) / 8n); if (md(x * x - u) !== 0n) x = x * I % P; return md(x * x - u) === 0n ? x : null; };
    const xFor = (y, odd) => {
      const yy = y * y % P, x = sqrtRatio(md((yy - 1n) * inv(yy * D + 1n)));
      if (x === null || (x === 0n && odd)) return null;
      return (x & 1n) === BigInt(odd) ? x : P - x;
    };
    const ZERO = [0n, 1n, 1n, 0n];
    const add = (p, q) => {
      const A = md((p[1] - p[0]) * (q[1] - q[0])), B = md((p[1] + p[0]) * (q[1] + q[0]));
      const C = md(p[3] * D2 % P * q[3]), Dd = md(p[2] * 2n * q[2]);
      const E = md(B - A), F = md(Dd - C), G = md(Dd + C), H = md(B + A);
      return [E * F % P, G * H % P, F * G % P, E * H % P];
    };
    const mul = (n, p) => { let r = ZERO; for (; n > 0n; n >>= 1n, p = add(p, p)) if (n & 1n) r = add(r, p); return r; };
    const By = 4n * inv(5n) % P, BASE = [xFor(By, 0), By, 1n, xFor(By, 0) * By % P];
    const encode = p => {
      const zi = inv(p[2]), x = p[0] * zi % P, y = p[1] * zi % P, out = new Uint8Array(32);
      let v = y; for (let i = 0; i < 32; i++) { out[i] = Number(v & 255n); v >>= 8n; }
      if (x & 1n) out[31] |= 0x80;
      return out;
    };
    const decode = b => {
      let y = 0n; for (let i = 31; i >= 0; i--) y = (y << 8n) | BigInt(i === 31 ? b[i] & 0x7F : b[i]);
      if (y >= P) return null;
      const x = xFor(y, b[31] >> 7); return x === null ? null : [x, y, 1n, x * y % P];
    };
    const le = b => { let v = 0n; for (let i = b.length - 1; i >= 0; i--) v = (v << 8n) | BigInt(b[i]); return v; };
    // SHA-256
    const K = new Uint32Array([0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5, 0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174, 0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da, 0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967, 0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85, 0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070, 0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3, 0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2]);
    const sha256 = msg => {
      const n = msg.length, len = ((n + 9 + 63) >> 6) << 6, b = new Uint8Array(len);
      b.set(msg); b[n] = 0x80;
      const bits = n * 8; for (let i = 0; i < 4; i++) b[len - 1 - i] = (bits >>> (8 * i)) & 255;
      const h = new Uint32Array([0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19]);
      const w = new Uint32Array(64), ro = (x, r) => (x >>> r) | (x << (32 - r));
      for (let o = 0; o < len; o += 64) {
        for (let i = 0; i < 16; i++) w[i] = (b[o + 4 * i] << 24) | (b[o + 4 * i + 1] << 16) | (b[o + 4 * i + 2] << 8) | b[o + 4 * i + 3];
        for (let i = 16; i < 64; i++) {
          const s0 = ro(w[i - 15], 7) ^ ro(w[i - 15], 18) ^ (w[i - 15] >>> 3), s1 = ro(w[i - 2], 17) ^ ro(w[i - 2], 19) ^ (w[i - 2] >>> 10);
          w[i] = w[i - 16] + s0 + w[i - 7] + s1;
        }
        let [a, bb, c, d, e, f, g, hh] = h;
        for (let i = 0; i < 64; i++) {
          const t1 = (hh + (ro(e, 6) ^ ro(e, 11) ^ ro(e, 25)) + ((e & f) ^ (~e & g)) + K[i] + w[i]) >>> 0;
          const t2 = ((ro(a, 2) ^ ro(a, 13) ^ ro(a, 22)) + ((a & bb) ^ (a & c) ^ (bb & c))) >>> 0;
          hh = g; g = f; f = e; e = (d + t1) >>> 0; d = c; c = bb; bb = a; a = (t1 + t2) >>> 0;
        }
        h[0] += a; h[1] += bb; h[2] += c; h[3] += d; h[4] += e; h[5] += f; h[6] += g; h[7] += hh;
      }
      const out = new Uint8Array(32); for (let i = 0; i < 32; i++) out[i] = (h[i >> 2] >>> (24 - 8 * (i & 3))) & 255;
      return out;
    };
    // challenge: first 16 bytes of SHA-256(R || public key || licensee id || tag)
    // cart-bound licenses (id $FF) append CART_TAG and the ROM hash
    const challenge = (R, pub, id, extra = []) => {
      const tag = Array.from(LICENSE_TAG, c => c.charCodeAt(0));
      return sha256(Uint8Array.from([...encode(R), ...pub, id, ...tag, ...extra])).slice(0, 16);
    };
    // what a cart-bound license signs: CART_TAG || SHA-256(ROM with the 51 license bytes zeroed)
    const cartExtra = (rom, i) => {
      const r = Uint8Array.from(rom); r.fill(0, i, i + LICENSE_LEN);
      return [...Array.from(CART_TAG, c => c.charCodeAt(0)), ...sha256(r)];
    };
    const hex = s => Uint8Array.from(s.match(/../g), x => parseInt(x, 16));
    let pubPt = null;
    function verify(rom, i) {
      const pub = hex(LICENSE_PUB);
      if (!pubPt) pubPt = decode(pub);
      const id = rom[i + 2], e = rom.slice(i + 3, i + 19), s = le(rom.slice(i + 19, i + 51));
      if (s >= L || !pubPt) return false;
      const R = add(mul(s, BASE), mul(md(-le(e), L), pubPt));   // R = s*B - e*P
      const e2 = challenge(R, pub, id, id === LICENSE_CART ? cartExtra(rom, i) : []);
      let diff = 0; for (let k = 0; k < 16; k++) diff |= e2[k] ^ e[k];
      return diff === 0;
    }
    return { P, L, BASE, ZERO, add, mul, encode, decode, le, sha256, challenge, cartExtra, verify };
  })();
  // Finds a valid license block: { id: 255, offset, bound: true } or null. When there is no valid block
  // but one that fails (a license copied from another cartridge, a changed game, or a forged one), it
  // returns { id: 255, offset, copied: true }.
  function licenseInfo(rom) {
    let copied = null;
    for (let i = 0; i + LICENSE_LEN <= rom.length; i++) {
      if (rom[i] !== 0x4D || rom[i + 1] !== 0x43 || rom[i + 2] !== LICENSE_CART || rom[i + 50] > 0x10) continue;   // "MC" $FF, s < 2^253 quick test
      if (lic.verify(rom, i)) return { id: LICENSE_CART, offset: i, bound: true };
      if (!copied) copied = { id: LICENSE_CART, offset: i, copied: true };
    }
    return copied;
  }
  function hasLicense(rom) { const l = licenseInfo(rom); return !!l && !l.copied; }
  // 'ok', 'none' (no license block: NO LICENSE screen) or 'pirate' (a license that is not this cartridge's)
  function licenseState(rom) { const l = licenseInfo(rom); return !l ? 'none' : l.copied ? 'pirate' : 'ok'; }
  // 3x5 letters for the lockout screens
  const LOCK_FONT = { D: 0x6B6E, M: 0x5F6D, V: 0x5B6A, A: 0x7BED, C: 0x7927, E: 0x79E7, I: 0x7497, L: 0x4927, N: 0x6B6D, O: 0x7B6F, P: 0x7BE4, R: 0x7BF5, S: 0x79CF, T: 0x7492 };
  const BOOT_SLIDE = 40, BOOT_HOLD = 86, BOOT_END = 96, BOOT_Y = 60;
  // logo color ramp (per glyph row): cyan -> sky -> blue -> purple; hue*5+brightness+4
  const BOOT_RAMP = [7 * 5 + 4, 7 * 5 + 3, 8 * 5 + 3, 9 * 5 + 3, 9 * 5 + 2, 10 * 5 + 2, 10 * 5 + 1].map(v => v + 4);

  class MICO {
    constructor() {
      this.mem = new Uint8Array(MEM_SIZE);
      this.rom = new Uint8Array(0);
      this.screen = new Uint32Array(W * H);
      // renderer scratch (not part of the hardware)
      this.cols = new Uint32Array(16);      // 4 background palettes x 4 colors for the current line
      this.bgv = new Uint8Array(W);         // background pixel values (0-3) of the current line
      this.claim = new Uint8Array(W);       // sprite pixel already decided on the current line
      this.sprList = new Int32Array(SPR_COUNT);
      this.buttons = 0;
      this.reset();
    }

    load(rom) {
      if (rom.length > ROM_SIZE) throw new Error(`Cartridge too large: ${rom.length} > ${ROM_SIZE} bytes`);
      this.rom = Uint8Array.from(rom);
      this.reset();
    }

    reset() {
      const m = this.mem;
      m.fill(0);
      m.set(this.rom, ROM);
      m[IO + R_PAL + 0] = 0;
      m[IO + R_PAL + 1] = 1;
      m[IO + R_PAL + 2] = 2;
      m[IO + R_PAL + 3] = 3;
      m[IO + R_SPAL + 0] = 0; m[IO + R_SPAL + 1] = 2; m[IO + R_SPAL + 2] = 3;
      m[IO + R_CHR] = m[IO + R_CHRHUD] = 0x18;   // $0600: empty region (always reads 0)
      m[IO + R_SPAL + 3] = 0; m[IO + R_SPAL + 4] = 2; m[IO + R_SPAL + 5] = 3;
      this.a = 0; this.x = 0; this.y = 0;
      this.sp = 0xFF; this.pc = ROM;
      this.fz = 0; this.fn = 0; this.fc = 0;
      this.frame = 0;
      this.debt = 0;
      this.waiting = false;
      this.error = null;
      this.lastCycles = 0;
      this.overrun = false;
      this.rng = 0xACE1;
      this.decayCnt = new Uint8Array(SND_COUNT);
      this.bootT = -1;                    // >= 0: boot logo is playing
      this.bootSkip = false;
      this.licensed = true;
      this.halted = false;                // license lockout: logo frozen in the middle
      this.pirate = false;                // a license that is not this cartridge's: glitch screen with PIRATE
      this.devBoot = false;               // unlicensed cartridge started in dev mode (editor build)
      // resource metrics (for the developer panel; not part of the hardware)
      this.ramTouched = new Uint8Array(RAM_END);
      this.ramUsed = 0;                   // RAM bytes written at least once (excluding the stack)
      this.minSp = 0xFF;                  // deepest point of the stack
      this.peakCycles = 0;
      this.peakSprites = 0;
      this.peakLineUnits = 0;             // most sprite units seen on one line
      this.overflowFrames = 0;            // frames in which some line dropped sprite rows
      this.peakTiles = 0;
      this.peakRows = 0;
      // filled by render(): what the last frame actually showed
      this.seenMain = new Uint8Array(NT_COLS * NT_ROWS);   // cells drawn in the scrolling region
      this.seenHud = new Uint8Array(NT_COLS * NT_ROWS);    // cells drawn in the HUD strip (above SPLIT)
      this.lineUnits = 0;                 // sprite units on the busiest line of the last frame
      this.overflowLines = 0;             // lines that dropped sprite rows in the last frame
      this.sprDrawn = 0;                  // bit mask: sprite slots with at least one row drawn
    }

    // Current resource usage (for the developer panel; costs the cartridge nothing)
    stats() {
      const m = this.mem;
      let spr = 0, snd = 0, ras = 0, flipped = 0, behind = 0, big = 0, fx = 0;
      for (let s = 0; s < SPR_COUNT; s++) {
        const a = m[IO + R_SPR + s * SPR_STRIDE + 2];
        if (!(a & SA_ON)) continue;
        spr++;
        if (a & SA_16) big++;
        if (a & SA_BEHIND) behind++;
        if ((a & (SA_FLIPX | SA_FLIPY)) && (this.sprDrawn >>> s) & 1) flipped++;
        if ((a & (SA_FLIPX | SA_FLIPY | SA_BEHIND)) && (this.sprDrawn >>> s) & 1) fx++;
      }
      for (let i = 0; i < SND_COUNT; i++) { const b = IO + R_SND + i * SND_STRIDE; if ((m[b] & 63) && (m[b + 1] & 15)) snd++; }
      for (let y = 0; y < H; y++) if (m[RASTER + y]) ras++;
      // background: every cell the last frame drew (scrolling region and HUD strip)
      const tm = new Uint8Array(256), th = new Uint8Array(256), rowShown = new Uint8Array(NT_ROWS), pals = new Uint8Array(4);
      let tilesMain = 0, tilesHud = 0, cells = 0, flipH = 0, flipV = 0, flipHV = 0, pageCells = 0, palCells = 0, attrCells = 0;
      for (let i = 0; i < NT_COLS * NT_ROWS; i++) {
        const sm = this.seenMain[i], sh = this.seenHud[i];
        if (!sm && !sh) continue;
        const e = m[NT + i], at = m[ATTR + i], t = ((at & 3) << 6) | (e & 63);
        if (sm && !tm[t]) { tm[t] = 1; tilesMain++; }
        if (sh && !th[t]) { th[t] = 1; tilesHud++; }
        cells++;
        rowShown[i >> 5] = 1;
        const f = e & 0xC0;
        if (f === 0x40) flipH++; else if (f === 0x80) flipV++; else if (f === 0xC0) flipHV++;
        if (at & 3) pageCells++;
        if (at & 0x0C) palCells++;
        if (at & 0x0F) attrCells++;
        pals[(at >> 2) & 3] = 1;
      }
      let rows = 0, rowsUsed = 0;
      for (let r = 0; r < NT_ROWS; r++) {
        if (rowShown[r]) rows++;
        for (let c = 0; c < NT_COLS; c++) if (m[NT + r * NT_COLS + c] || m[ATTR + r * NT_COLS + c]) { rowsUsed++; break; }
      }
      const sameBank = m[IO + R_CHR] === m[IO + R_CHRHUD];
      let tiles = tilesMain + tilesHud;
      if (sameBank) { tiles = 0; for (let t = 0; t < 256; t++) if (tm[t] || th[t]) tiles++; }
      if (spr > this.peakSprites) this.peakSprites = spr;
      if (tilesMain > this.peakTiles) this.peakTiles = tilesMain;
      if (rows > this.peakRows) this.peakRows = rows;
      return {
        cycles: this.lastCycles, peakCycles: this.peakCycles, overrun: this.overrun,
        ramUsed: this.ramUsed, stack: 0xFF - this.minSp, rom: this.rom.length,
        sprites: spr, peakSprites: this.peakSprites, sprites16: big, spritesBehind: behind, spritesFlipped: flipped, spritesFx: fx,
        lineUnits: this.lineUnits, peakLineUnits: this.peakLineUnits,
        overflowLines: this.overflowLines, overflowFrames: this.overflowFrames,
        sound: snd, raster: ras,
        tiles, tilesMain, tilesHud, peakTiles: this.peakTiles,
        cells, flipH, flipV, flipHV, pageCells, palCells, attrCells, palettes: pals[1] + pals[2] + pals[3],
        rows, peakRows: this.peakRows, rowsUsed,
      };
    }

    // Starts the boot screen (used by the browser; tests start directly with the cartridge).
    // Dev mode (opts.dev: a build from the editor) runs any cartridge, licensed or not, and marks
    // the boot with DEV MODE. On the console itself (Home / Library) a cartridge needs a license.
    startBoot(opts = {}) {
      this.reset(); this.bootT = 0;
      const st = licenseState(this.rom);
      this.devBoot = !!opts.dev && st !== 'ok';
      this.licensed = st === 'ok' || this.devBoot; this.pirate = !this.devBoot && st === 'pirate';
      this.lockT = 0; this.glitch = 0x5EED;
    }
    get booting() { return this.bootT >= 0; }

    bootFrame() {
      // skipped by pressing and releasing a button (waits for the release so the game doesn't see that press)
      if (!this.licensed) {
        // unlicensed cartridge: the logo slides in and stops silently in the middle; cannot be skipped, the cartridge never starts
        if (this.bootT < BOOT_SLIDE) this.bootT++;
        else this.halted = true;
      } else if (this.buttons) this.bootSkip = true;
      else if (this.bootSkip && this.bootT > 4) this.bootT = BOOT_END;
      const t = this.licensed ? this.bootT++ : this.bootT, m = this.mem;
      if (t >= BOOT_END) { const dev = this.devBoot; this.reset(); this.devBoot = dev; this.render(); return; }
      // sound: short low note + long, decaying high note (square wave), with a triangle bass underneath
      const snd = (ch, note, vol, wave, dec) => {
        const b = IO + R_SND + ch * SND_STRIDE;
        m[b] = note; m[b + 1] = vol; m[b + 2] = wave; m[b + 3] = dec; this.decayCnt[ch] = 0;
      };
      if (t === BOOT_SLIDE && this.licensed) snd(0, 44, 11, 0, 0);
      if (t === BOOT_SLIDE + 2) { snd(0, 49, 15, 0, 3); snd(1, 37, 12, 1, 3); }
      this.tickSound();
      const scr = this.screen, P = PALETTE_ABGR;
      scr.fill(P[0]);
      const ly = t < BOOT_SLIDE ? Math.round(-24 + (BOOT_Y + 24) * t / BOOT_SLIDE) : BOOT_Y;
      const fade = t > BOOT_HOLD ? (t - BOOT_HOLD) >> 1 : 0;   // lower the brightness step by step
      const shine = t >= BOOT_SLIDE && this.licensed ? (t - BOOT_SLIDE) * 6 - 10 : -99;  // diagonal shine
      let lw = 0;
      for (let i = 0; i < 4; i++) lw += BOOT_WIDTHS[i] * 3 + (i ? 3 : 0);
      const lx = (W - lw) >> 1;
      const put = (x, y, c) => { if (x >= 0 && x < W && y >= 0 && y < H) scr[y * W + x] = c; };
      const shade = (idx) => {             // darken a hue/brightness index by 'fade'
        if (idx < 4) return fade ? (idx - fade > 0 ? P[idx - fade] : P[0]) : P[idx];
        const l = ((idx - 4) % 5) - fade;
        return l < 0 ? P[0] : P[idx - fade];
      };
      for (const pass of [0, 1]) {         // 0: shadow (+1,+1), 1: logo
        let gx = lx;
        for (let g = 0; g < 4; g++) {
          const rows = BOOT_GLYPHS[g], w = BOOT_WIDTHS[g];
          for (let r = 0; r < 7; r++) for (let c = 0; c < w; c++) {
            if (!(rows[r] >> (4 - c) & 1)) continue;
            for (let dy = 0; dy < 3; dy++) for (let dx = 0; dx < 3; dx++) {
              const x = gx + c * 3 + dx, y = ly + r * 3 + dy;
              if (!pass) { put(x + 1, y + 1, shade(1)); continue; }
              const d = (x - lx) - (y - ly);
              const lit = d >= shine && d < shine + 5 && fade === 0;
              put(x, y, lit ? P[3] : shade(BOOT_RAMP[r]));
            }
          }
          gx += w * 3 + 3;
        }
      }
      // once the logo settles, a thin line opens out from the middle beneath it
      if (t >= BOOT_SLIDE && this.licensed) {
        const half = Math.min(lw >> 1, (t - BOOT_SLIDE) * 4);
        for (let x = -half; x < half; x++) put((W >> 1) + x, BOOT_Y + 25, shade(2));
      }
      if (this.halted) this.lockScreen(put, P);
      else if (this.devBoot && t >= BOOT_SLIDE && !fade) this.lockText('DEV MODE', BOOT_Y + 32, 2, P[4 + 2 * 5 + 3], put);
      this.lastCycles = 0;
      this.overrun = false;
    }

    lockText(str, y, sc, col, put) {     // centred 3x5 text, scaled by sc
      const x0 = (W - (str.length * 4 - 1) * sc) >> 1;
      [...str].forEach((ch, k) => {
        const g = LOCK_FONT[ch]; if (!g) return;
        for (let r = 0; r < 5; r++) for (let c = 0; c < 3; c++) if (g >> (14 - r * 3 - c) & 1)
          for (let dy = 0; dy < sc; dy++) for (let dx = 0; dx < sc; dx++) put(x0 + (k * 4 + c) * sc + dx, y + r * sc + dy, col);
      });
    }

    // Lockout screens, drawn over the frozen logo. NO LICENSE: the text blinks in under the logo.
    // PIRATE: the picture tears and corrupts, red PIRATE flickers over it and a noise buzz plays.
    lockScreen(put, P) {
      const t = this.lockT++, scr = this.screen;
      const rnd = () => { let s = this.glitch; s ^= s << 7; s &= 0xFFFF; s ^= s >> 9; s ^= s << 8; s &= 0xFFFF; this.glitch = s || 1; return s; };
      const text = (str, y, sc, col) => this.lockText(str, y, sc, col, put);
      if (!this.pirate) {
        if (t > 20 && (t < 60 || (t >> 4) & 1)) text('NO LICENSE', BOOT_Y + 40, 2, P[3]);
        return;
      }
      const m = this.mem, b = IO + R_SND;
      if (t % 6 === 0) { m[b] = 2 + (rnd() & 7); m[b + 1] = 9; m[b + 2] = 2; m[b + 3] = 2; this.decayCnt[0] = 0; }   // noise buzz
      if ((t >> 2) % 5) {                  // red PIRATE, drawn first so the tear below rips it too
        const red = P[4 + 0 * 5 + 3], dark = P[4 + 0 * 5 + 0];
        text('PIRATE', BOOT_Y + 37, 4, dark);
        text('PIRATE', BOOT_Y + 36, 4, red);
      }
      // tear: bands of lines slide sideways (some far), a few turn into solid colour bars
      const row = new Uint32Array(W);
      for (let y = 0; y < H;) {
        const h = 2 + (rnd() & 7), kind = rnd() & 7;
        const calm = ((t >> 4) & 3) === 1;  // every few beats the picture almost settles, so PIRATE reads clearly
        const sh = calm ? (kind === 0 ? (rnd() % 5) - 2 : 0) : kind < 3 ? (rnd() % 49) - 24 : kind < 5 ? (rnd() % 7) - 3 : 0;
        const bar = !calm && kind === 7 && (rnd() & 1) ? P[4 + (rnd() % 12) * 5 + 2] : 0;
        for (let yy = y; yy < y + h && yy < H; yy++) {
          if (bar && yy === y) { scr.fill(bar, yy * W, yy * W + W); continue; }
          if (!sh) continue;
          for (let x = 0; x < W; x++) row[x] = scr[yy * W + ((x - sh + W) % W)];
          scr.set(row, yy * W);
        }
        y += h;
      }
      for (let k = 0; k < 60; k++) { const v = rnd(); put(v % W, (v >> 8) % H, P[rnd() & 3]); }   // snow
    }

    // ---- Memory ----
    read(addr) {
      addr &= ADDR_MASK;
      if ((addr & 0xFF00) === IO) {
        const r = addr & 0xFF;
        if (r === R_BTN) return this.buttons & 0xFF;
        if (r === R_FRAME) return this.frame & 0xFF;
        if (r === R_RND) {
          let s = this.rng;
          s ^= s << 7; s &= 0xFFFF;
          s ^= s >> 9;
          s ^= s << 8; s &= 0xFFFF;
          this.rng = s || 1;
          return s & 0xFF;
        }
      }
      return this.mem[addr];
    }

    write(addr, v) {
      addr &= ADDR_MASK;
      // writable: RAM, I/O, raster table, name table + attributes. Everything else (gaps, ROM) is ignored.
      if (addr < RAM_END && !this.ramTouched[addr] && (addr & 0xFF00) !== 0x0100) { this.ramTouched[addr] = 1; this.ramUsed++; }
      if (addr < RAM_END || (addr >= IO && addr < RASTER + 0x100) || (addr >= NT && addr < SCREEN_END)) {
        this.mem[addr] = v & 0xFF;
      }
    }

    fetch() { const v = this.mem[this.pc]; this.pc = (this.pc + 1) & ADDR_MASK; return v; }
    fetch16() { const lo = this.fetch(); return lo | (this.fetch() << 8); }
    push(v) { this.mem[0x100 | this.sp] = v & 0xFF; this.sp = (this.sp - 1) & 0xFF; if (this.sp < this.minSp) this.minSp = this.sp; }
    pull() { this.sp = (this.sp + 1) & 0xFF; return this.mem[0x100 | this.sp]; }
    zn(v) { this.fz = v === 0 ? 1 : 0; this.fn = v >> 7; return v; }

    ea(m) {
      switch (m) {
        case 2: return this.fetch();
        case 3: return (this.fetch() + this.x) & 0xFF;
        case 4: return this.fetch16();
        case 5: return (this.fetch16() + this.x) & ADDR_MASK;
        case 6: return (this.fetch16() + this.y) & ADDR_MASK;
        case 7: {
          const z = this.fetch();
          const p = this.mem[z] | (this.mem[(z + 1) & 0xFF] << 8);
          return (p + this.y) & ADDR_MASK;
        }
      }
      return -1;
    }

    operand(m) { return m === 1 ? this.fetch() : this.read(this.ea(m)); }

    fault(msg, at) {
      this.error = `${msg} @ $${at.toString(16).toUpperCase().padStart(4, '0')}`;
      return 0;
    }

    // Executes one instruction, returns the cycles spent.
    step() {
      const at = this.pc;
      const op = this.fetch();
      const g = op >> 3, m = op & 7;
      let v, t;
      switch (g) {
        case 0: // MISC1
          switch (m) {
            case 0: return 2;                                   // NOP
            case 1: this.waiting = true; return 2;              // HLT
            case 2: { const lo = this.pull(); this.pc = (lo | (this.pull() << 8)) & ADDR_MASK; return 6; } // RTS
            case 3: this.fc = 0; return 2;                      // CLC
            case 4: this.fc = 1; return 2;                      // SEC
            case 5: this.push(this.a); return 3;                // PHA
            case 6: this.a = this.zn(this.pull()); return 4;    // PLA
            case 7: return this.fault('BRK', at);               // BRK
          }
          break;
        case 1: // MISC2
          switch (m) {
            case 0: this.x = this.zn(this.a); return 2;         // TAX
            case 1: this.a = this.zn(this.x); return 2;         // TXA
            case 2: this.y = this.zn(this.a); return 2;         // TAY
            case 3: this.a = this.zn(this.y); return 2;         // TYA
            case 4: this.x = this.zn((this.x + 1) & 0xFF); return 2; // INX
            case 5: this.x = this.zn((this.x - 1) & 0xFF); return 2; // DEX
            case 6: this.y = this.zn((this.y + 1) & 0xFF); return 2; // INY
            case 7: this.y = this.zn((this.y - 1) & 0xFF); return 2; // DEY
          }
          break;
        case 2: { // Branch
          const rel = this.fetch();
          let take;
          switch (m) {
            case 0: take = true; break;           // BRA
            case 1: take = this.fz === 1; break;  // BEQ
            case 2: take = this.fz === 0; break;  // BNE
            case 3: take = this.fc === 1; break;  // BCS
            case 4: take = this.fc === 0; break;  // BCC
            case 5: take = this.fn === 1; break;  // BMI
            case 6: take = this.fn === 0; break;  // BPL
            default: return this.fault('Invalid instruction', at);
          }
          if (take) { this.pc = (this.pc + ((rel ^ 0x80) - 0x80)) & ADDR_MASK; return 3; }
          return 2;
        }
        case 3: if (!m) break; this.a = this.zn(this.operand(m)); return MODE_CYC[m]; // LDA
        case 4: if (!m) break; this.x = this.zn(this.operand(m)); return MODE_CYC[m]; // LDX
        case 5: if (!m) break; this.y = this.zn(this.operand(m)); return MODE_CYC[m]; // LDY
        case 6: if (m < 2) break; this.write(this.ea(m), this.a); return MODE_CYC[m]; // STA
        case 7: if (m < 2) break; this.write(this.ea(m), this.x); return MODE_CYC[m]; // STX
        case 8: if (m < 2) break; this.write(this.ea(m), this.y); return MODE_CYC[m]; // STY
        case 9: // ADC
          if (!m) break;
          t = this.a + this.operand(m) + this.fc;
          this.fc = t > 0xFF ? 1 : 0; this.a = this.zn(t & 0xFF); return MODE_CYC[m];
        case 10: // SBC
          if (!m) break;
          t = this.a - this.operand(m) - (1 - this.fc);
          this.fc = t >= 0 ? 1 : 0; this.a = this.zn(t & 0xFF); return MODE_CYC[m];
        case 11: if (!m) break; this.a = this.zn(this.a & this.operand(m)); return MODE_CYC[m]; // AND
        case 12: if (!m) break; this.a = this.zn(this.a | this.operand(m)); return MODE_CYC[m]; // ORA
        case 13: if (!m) break; this.a = this.zn(this.a ^ this.operand(m)); return MODE_CYC[m]; // EOR
        case 14: case 15: case 16: { // CMP CPX CPY
          if (!m) break;
          const r = g === 14 ? this.a : g === 15 ? this.x : this.y;
          v = this.operand(m);
          this.fc = r >= v ? 1 : 0; this.zn((r - v) & 0xFF); return MODE_CYC[m];
        }
        case 17: case 18: case 19: case 20: case 21: case 22: { // INC DEC ASL LSR ROL ROR
          if (m === 1) break;
          let addr = -1;
          if (m === 0) v = this.a; else { addr = this.ea(m); v = this.read(addr); }
          switch (g) {
            case 17: v = (v + 1) & 0xFF; break;
            case 18: v = (v - 1) & 0xFF; break;
            case 19: this.fc = v >> 7; v = (v << 1) & 0xFF; break;
            case 20: this.fc = v & 1; v >>= 1; break;
            case 21: t = v >> 7; v = ((v << 1) | this.fc) & 0xFF; this.fc = t; break;
            case 22: t = v & 1; v = (v >> 1) | (this.fc << 7); this.fc = t; break;
          }
          this.zn(v);
          if (m === 0) { this.a = v; return 2; }
          this.write(addr, v); return MODE_CYC[m] + 2;
        }
        case 23: // JMP
          if (m === 4) { this.pc = this.fetch16() & ADDR_MASK; return 3; }
          if (m === 2) { const z = this.fetch(); this.pc = (this.mem[z] | (this.mem[(z + 1) & 0xFF] << 8)) & ADDR_MASK; return 5; }
          break;
        case 24: // JSR
          if (m !== 4) break;
          v = this.fetch16();
          this.push(this.pc >> 8); this.push(this.pc & 0xFF);
          this.pc = v & ADDR_MASK; return 6;
        case 25: // MISC3
          switch (m) {
            case 0: this.push(this.x); return 3;                // PHX
            case 1: this.x = this.zn(this.pull()); return 4;    // PLX
            case 2: this.push(this.y); return 3;                // PHY
            case 3: this.y = this.zn(this.pull()); return 4;    // PLY
            case 4: this.x = this.zn(this.sp); return 2;        // TSX
            case 5: this.sp = this.x; return 2;                 // TXS
          }
          break;
        case 26: // BIT
          if (!m) break;
          v = this.operand(m);
          this.fz = (this.a & v) === 0 ? 1 : 0; this.fn = v >> 7; return MODE_CYC[m];
      }
      return this.fault('Invalid instruction', at);
    }

    // Runs one frame: CPU budget, sound decay, video.
    runFrame() {
      if (this.bootT >= 0) { this.bootFrame(); return; }
      if (this.error) { this.render(); return; }
      let c = this.debt;
      this.waiting = false;
      while (c < CYCLES_PER_FRAME && !this.waiting && !this.error) c += this.step();
      if (this.waiting) {
        this.lastCycles = c;
        this.debt = 0;
        this.overrun = false;
      } else {
        this.lastCycles = CYCLES_PER_FRAME;
        this.debt = Math.max(0, c - CYCLES_PER_FRAME);
        this.overrun = true;            // didn't reach HLT in time: the game slows down
      }
      if (this.lastCycles > this.peakCycles) this.peakCycles = this.lastCycles;
      this.frame++;
      this.tickSound();
      this.render();
    }

    tickSound() {
      for (let i = 0; i < SND_COUNT; i++) {
        const b = IO + R_SND + i * SND_STRIDE;
        const dec = this.mem[b + 3];
        if (!dec || !this.mem[b + 1]) { this.decayCnt[i] = 0; continue; }
        if (++this.decayCnt[i] >= dec) { this.decayCnt[i] = 0; this.mem[b + 1]--; }
      }
    }

    sound(i) {
      const b = IO + R_SND + i * SND_STRIDE;
      return { note: this.mem[b] & 63, vol: this.mem[b + 1] & 15, wave: this.mem[b + 2] & 3 };
    }

    render() {
      const m = this.mem, scr = this.screen, P = PALETTE_ABGR;
      const pal = [m[IO + R_PAL] & 63, m[IO + R_PAL + 1] & 63, m[IO + R_PAL + 2] & 63, m[IO + R_PAL + 3] & 63];
      // cols[p*4 + v]: palette p (0 = line palette, 1-3 = BPAL1-3), pixel value v; v = 0 is always line slot 0
      const cols = this.cols, bgv = this.bgv, claim = this.claim;
      for (let p = 1; p < 4; p++) for (let v = 1; v < 4; v++) cols[p * 4 + v] = P[m[IO + R_BPAL + (p - 1) * 3 + v - 1] & 63];
      const scx = m[IO + R_SCX], scy = m[IO + R_SCY] % NT_H, split = m[IO + R_SPLIT];
      const maskL = m[IO + R_CTRL] & CTRL_MASKL;
      const chrMain = m[IO + R_CHR] << 6, chrHud = m[IO + R_CHRHUD] << 6;
      const seenMain = this.seenMain, seenHud = this.seenHud;
      seenMain.fill(0); seenHud.fill(0);
      // Sprites: enabled slots in priority order (slot 0 first = on top)
      const list = this.sprList;
      let nspr = 0;
      for (let s = 0; s < SPR_COUNT; s++) if (m[IO + R_SPR + s * SPR_STRIDE + 2] & SA_ON) list[nspr++] = s;
      const sp = [
        [0, P[m[IO + R_SPAL] & 63], P[m[IO + R_SPAL + 1] & 63], P[m[IO + R_SPAL + 2] & 63]],
        [0, P[m[IO + R_SPAL + 3] & 63], P[m[IO + R_SPAL + 4] & 63], P[m[IO + R_SPAL + 5] & 63]],
      ];
      let hit0 = 0, maxUnits = 0, overLines = 0, drawn = 0;
      for (let y = 0; y < H; y++) {
        const e = m[RASTER + y];
        if (e) pal[e >> 6] = e & 63;      // per-line palette change ($00 = no change)
        const c0 = P[pal[0]];
        cols[0] = cols[4] = cols[8] = cols[12] = c0;
        cols[1] = P[pal[1]]; cols[2] = P[pal[2]]; cols[3] = P[pal[3]];
        const scrolled = y >= split;
        const fy = scrolled ? (y + scy) % NT_H : y;
        const chr = scrolled ? chrMain : chrHud;
        const seen = scrolled ? seenMain : seenHud;
        const rowBase = (fy >> 3) * NT_COLS, ty = fy & 7, o = y * W;
        // ---- background, one tile cell at a time
        let x = 0, fx = scrolled ? scx : 0;
        while (x < W) {
          const cell = rowBase + ((fx >> 3) & 31);
          const t = m[NT + cell], at = m[ATTR + cell];
          seen[cell] = 1;
          const ta = chr + (((((at & 3) << 6) | (t & 63)) << 4) + (t & 0x80 ? 7 - ty : ty) * 2);
          const word = (m[ta & ADDR_MASK] << 8) | m[(ta + 1) & ADDR_MASK];
          const pb = at & 0x0C, hf = t & 0x40;
          let c = fx & 7;
          const n = Math.min(8 - c, W - x);
          for (let k = 0; k < n; k++, c++, x++) {
            const v = (word >> (hf ? c << 1 : 14 - (c << 1))) & 3;
            bgv[x] = v;
            scr[o + x] = cols[pb + v];
          }
          fx += n;
        }
        if (scrolled && maskL) for (let k = 0; k < 8; k++) { bgv[k] = 0; scr[o + k] = c0; }
        // ---- sprites: at most LINE_UNITS units per line (8x8 = 1, 16x16 = 2), lower slot first
        let units = 0, dropped = false, claimed = false;
        for (let i = 0; i < nspr; i++) {
          const s = list[i], b = IO + R_SPR + s * SPR_STRIDE;
          const a = m[b + 2], size = a & SA_16 ? 16 : 8;
          const row = (y - m[b + 1]) & 0xFF;
          if (row >= size) continue;
          const need = size >> 3;
          if (units + need > LINE_UNITS) { dropped = true; continue; }
          units += need;
          drawn |= 1 << s;
          if (!claimed) { claim.fill(0); claimed = true; }
          const sx = m[b], rb = size >> 2, fxp = a & SA_FLIPX, behind = a & SA_BEHIND;
          const rowAddr = (m[b + 3] | (m[b + 4] << 8)) + (a & SA_FLIPY ? size - 1 - row : row) * rb;
          const pc = sp[a & SA_PAL1], s0 = s === 0;
          for (let k = 0; k < size; k++) {
            const px = (sx + k) & 0xFF;
            if (px >= W) continue;
            const kk = fxp ? size - 1 - k : k;
            const v = (m[(rowAddr + (kk >> 2)) & ADDR_MASK] >> (6 - ((kk & 3) << 1))) & 3;
            if (!v) continue;
            // sprite 0 hit (NES rule): opaque slot-0 pixel over a non-zero background pixel, also with
            // S_BEHIND; the masked left strip has bgv = 0, so it cannot hit there
            if (s0 && bgv[px]) hit0 = STAT_HIT0;
            if (claim[px]) continue;          // a higher-priority sprite already owns this pixel
            claim[px] = 1;
            if (behind && bgv[px]) continue;  // S_BEHIND: hidden behind non-zero background pixels
            scr[o + px] = pc[v];
          }
        }
        if (units > maxUnits) maxUnits = units;
        if (dropped) overLines++;
      }
      m[IO + R_STAT] = (overLines ? STAT_OVERFLOW : 0) | hit0;
      this.lineUnits = maxUnits;
      this.overflowLines = overLines;
      this.sprDrawn = drawn >>> 0;
      if (maxUnits > this.peakLineUnits) this.peakLineUnits = maxUnits;
      if (overLines) this.overflowFrames++;
    }
  }

  const api = {
    VERSION, MICO, W, H, FPS, CYCLES_PER_FRAME, MEM_SIZE, IO, RASTER, NT, NT_COLS, NT_ROWS, ATTR, SCREEN_END, ROM, ROM_SIZE, RAM_END,
    PALETTE_RGB, HUE_NAMES, SND_COUNT, SPR_COUNT, LINE_UNITS, LICENSE_LEN, LICENSE_CART, hasLicense, licenseInfo, licenseState, licCrypto: lic,
  };
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.MICOHW = api;
})(typeof globalThis !== 'undefined' ? globalThis : this);
