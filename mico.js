// MICO fantasy console — the machine (CPU + memory + video + sound registers)
// Runs in the browser and in Node.
(function (root) {
  'use strict';

  // ---- Hardware constants ------------------------------------------------
  const MEM_SIZE = 0x4000;          // 16 KB address space (upper bits ignored)
  const ADDR_MASK = 0x3FFF;
  const RAM_END = 0x0600;           // 1.5 KB RAM: $0000-$05FF
  const IO = 0x0800;                // I/O registers
  const RASTER = 0x0900;            // per-line palette table (160 bytes)
  const NT = 0x1000;                // name table: 32 x 20 tiles = 256 x 160 pixels (640 bytes)
  const NT_END = 0x1280;
  const NT_COLS = 32, NT_ROWS = 20;
  const ROM = 0x2000;               // cartridge (read-only)
  const ROM_SIZE = 0x2000;          // 8 KB cartridge limit
  const W = 192, H = 160, NT_W = 256;
  const FPS = 30;
  const CYCLES_PER_FRAME = 12288;   // ~369 kHz — ~1/5 of the NES

  // I/O offsets (IO + offset)
  const R_BTN = 0x00, R_FRAME = 0x01, R_RND = 0x02, R_COLL = 0x03;
  const R_PAL = 0x04;               // 4 bytes: background color slots 0-3
  const R_SCX = 0x08, R_SCY = 0x09, R_SPLIT = 0x0A, R_CTRL = 0x0B;
  const R_SPAL = 0x0C;              // 6 bytes: sprite palette 0 (colors 1-3), palette 1 (colors 1-3)
  const R_CHR = 0x12;               // background tile bank: address = CHR * 64 (64 tiles x 16 bytes)
  const R_CHRHUD = 0x13;            // tile bank for the (non-scrolling) lines above SPLIT
  const R_SPR = 0x20, SPR_STRIDE = 5, SPR_COUNT = 8;
  const R_SND = 0x50, SND_STRIDE = 4, SND_COUNT = 3;
  const CTRL_MASKL = 0x01;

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
  // License: a 6-byte signature must appear somewhere in the cartridge. Ask the MICO owner for the line.
  // Otherwise the logo comes to the middle, no sound plays and the console stops there (like the NES/Game Boy lockout, just for show).
  // Do not reverse, brute-force or patch this check: get the line from the MICO owner.
  const LICENSE_SIG = [0x18C12D9E, 0x31701762];
  function licHash(rom, i) {
    let a = 0x811C9DC5, b = 0x2545F491;
    for (let j = 0; j < 6; j++) {
      const v = rom[i + j];
      a = Math.imul(a ^ v, 0x01000193);
      b = Math.imul((b ^ v) + j * 0x9E37, 0x5BD1E995); b ^= b >>> 15;
    }
    a ^= a >>> 13; a = Math.imul(a, 0xC2B2AE35); a ^= a >>> 16;
    return [a >>> 0, b >>> 0];
  }
  function hasLicense(rom) {
    for (let i = 0; i + 6 <= rom.length; i++) {
      const h = licHash(rom, i);
      if (h[0] === LICENSE_SIG[0] && h[1] === LICENSE_SIG[1]) return true;
    }
    return false;
  }
  const BOOT_SLIDE = 40, BOOT_HOLD = 86, BOOT_END = 96, BOOT_Y = 60;
  // logo color ramp (per glyph row): cyan -> sky -> blue -> purple; hue*5+brightness+4
  const BOOT_RAMP = [7 * 5 + 4, 7 * 5 + 3, 8 * 5 + 3, 9 * 5 + 3, 9 * 5 + 2, 10 * 5 + 2, 10 * 5 + 1].map(v => v + 4);

  class MICO {
    constructor() {
      this.mem = new Uint8Array(MEM_SIZE);
      this.rom = new Uint8Array(0);
      this.screen = new Uint32Array(W * H);
      this.owner = new Uint8Array(W * H);   // sprite collision buffer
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
      // resource metrics (for the developer panel; not part of the hardware)
      this.ramTouched = new Uint8Array(RAM_END);
      this.ramUsed = 0;                   // RAM bytes written at least once (excluding the stack)
      this.minSp = 0xFF;                  // deepest point of the stack
      this.peakCycles = 0;
      this.peakSprites = 0;
    }

    // Current resource usage
    stats() {
      const m = this.mem;
      let spr = 0, snd = 0, ras = 0;
      for (let s = 0; s < SPR_COUNT; s++) if (m[IO + R_SPR + s * SPR_STRIDE + 2] & 0x80) spr++;
      for (let i = 0; i < SND_COUNT; i++) { const b = IO + R_SND + i * SND_STRIDE; if ((m[b] & 63) && (m[b + 1] & 15)) snd++; }
      for (let y = 0; y < H; y++) if (m[RASTER + y]) ras++;
      const tiles = new Uint8Array(64);
      let nt = 0;
      for (let i = NT; i < NT_END; i++) if (!tiles[m[i] & 63]) { tiles[m[i] & 63] = 1; nt++; }
      if (spr > this.peakSprites) this.peakSprites = spr;
      return {
        cycles: this.lastCycles, peakCycles: this.peakCycles, overrun: this.overrun,
        ramUsed: this.ramUsed, stack: 0xFF - this.minSp, rom: this.rom.length,
        sprites: spr, peakSprites: this.peakSprites, sound: snd, raster: ras, tiles: nt,
      };
    }

    // Starts the boot screen (used by the browser; tests start directly with the cartridge).
    startBoot() { this.reset(); this.bootT = 0; this.licensed = hasLicense(this.rom); }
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
      if (t >= BOOT_END) { this.reset(); this.render(); return; }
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
      this.lastCycles = 0;
      this.overrun = false;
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
      // writable: RAM, I/O, raster table, VRAM. Everything else (gaps, ROM) is ignored.
      if (addr < RAM_END && !this.ramTouched[addr] && (addr & 0xFF00) !== 0x0100) { this.ramTouched[addr] = 1; this.ramUsed++; }
      if (addr < RAM_END || (addr >= IO && addr < RASTER + 0x100) || (addr >= NT && addr < NT_END)) {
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
      const m = this.mem, scr = this.screen, own = this.owner;
      const pal = [m[IO + R_PAL] & 63, m[IO + R_PAL + 1] & 63, m[IO + R_PAL + 2] & 63, m[IO + R_PAL + 3] & 63];
      const col = new Uint32Array(4);
      const scx = m[IO + R_SCX], scy = m[IO + R_SCY] % H, split = m[IO + R_SPLIT];
      const maskL = m[IO + R_CTRL] & CTRL_MASKL;
      const chrMain = m[IO + R_CHR] << 6, chrHud = m[IO + R_CHRHUD] << 6;
      for (let y = 0; y < H; y++) {
        const e = m[RASTER + y];
        if (e) pal[e >> 6] = e & 63;      // per-line palette change ($00 = no change)
        for (let i = 0; i < 4; i++) col[i] = PALETTE_ABGR[pal[i]];
        const scrolled = y >= split;
        const fy = scrolled ? (y + scy) % H : y;
        const sx = scrolled ? scx : 0;
        const chr = scrolled ? chrMain : chrHud;
        const ntRow = NT + (fy >> 3) * NT_COLS, ty = fy & 7, o = y * W;
        for (let x = 0; x < W; x++) {
          const fx = (x + sx) & 255;
          const t = m[ntRow + (fx >> 3)];
          const r = t & 0x80 ? 7 - ty : ty;
          const c = t & 0x40 ? 7 - (fx & 7) : fx & 7;
          const by = m[(chr + ((t & 63) << 4) + r * 2 + (c >> 2)) & ADDR_MASK];
          scr[o + x] = col[(by >> (6 - ((c & 3) << 1))) & 3];
        }
        if (scrolled && maskL) for (let x = 0; x < 8; x++) scr[o + x] = col[0];
      }
      // Sprites: drawn in order 7 → 0, 0 on top. 2 bits/pixel, 0 = transparent.
      own.fill(0);
      const sp = [
        [0, PALETTE_ABGR[m[IO + R_SPAL] & 63], PALETTE_ABGR[m[IO + R_SPAL + 1] & 63], PALETTE_ABGR[m[IO + R_SPAL + 2] & 63]],
        [0, PALETTE_ABGR[m[IO + R_SPAL + 3] & 63], PALETTE_ABGR[m[IO + R_SPAL + 4] & 63], PALETTE_ABGR[m[IO + R_SPAL + 5] & 63]],
      ];
      let coll = 0;
      for (let s = SPR_COUNT - 1; s >= 0; s--) {
        const b = IO + R_SPR + s * SPR_STRIDE;
        const a = m[b + 2];
        if (!(a & 0x80)) continue;
        const sx = m[b], sy = m[b + 1], ptr = m[b + 3] | (m[b + 4] << 8);
        const fx = a & 0x40, fy = a & 0x20, size = a & 0x10 ? 16 : 8, rb = size >> 2;
        const pc = sp[a & 1], bit = 1 << s;
        for (let r = 0; r < size; r++) {
          const py = (sy + r) & 0xFF;
          if (py >= H) continue;
          const rowAddr = ptr + (fy ? size - 1 - r : r) * rb;
          for (let k = 0; k < size; k++) {
            const px = (sx + k) & 0xFF;
            if (px >= W) continue;
            const kk = fx ? size - 1 - k : k;
            const v = (m[(rowAddr + (kk >> 2)) & ADDR_MASK] >> (6 - ((kk & 3) << 1))) & 3;
            if (!v) continue;
            const idx = py * W + px;
            const o = own[idx];
            if (o) coll |= o | bit;
            own[idx] = o | bit;
            scr[idx] = pc[v];
          }
        }
      }
      m[IO + R_COLL] = coll;
    }
  }

  const api = {
    MICO, W, H, FPS, CYCLES_PER_FRAME, MEM_SIZE, IO, RASTER, NT, NT_COLS, NT_ROWS, ROM, ROM_SIZE, RAM_END,
    PALETTE_RGB, HUE_NAMES, SND_COUNT, SPR_COUNT, hasLicense,
  };
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.MICOHW = api;
})(typeof globalThis !== 'undefined' ? globalThis : this);
