// MICO assembler — two-pass. assemble(source) → { rom, size, errors, symbols }
(function (root) {
  'use strict';

  const ROM = 0x2000, ROM_SIZE = 0x2000, ROM_END = ROM + ROM_SIZE;

  const IMPLIED = {
    NOP: 0x00, HLT: 0x01, RTS: 0x02, CLC: 0x03, SEC: 0x04, PHA: 0x05, PLA: 0x06, BRK: 0x07,
    TAX: 0x08, TXA: 0x09, TAY: 0x0A, TYA: 0x0B, INX: 0x0C, DEX: 0x0D, INY: 0x0E, DEY: 0x0F,
    PHX: 0xC8, PLX: 0xC9, PHY: 0xCA, PLY: 0xCB, TSX: 0xCC, TXS: 0xCD,
  };
  const BRANCH = { BRA: 0, BEQ: 1, BNE: 2, BCS: 3, BCC: 4, BMI: 5, BPL: 6 };
  // group number, allowed modes (bit mask)
  const ALL = 0b11111110, STORE = 0b11111100, RMW = 0b11111101;
  const MEMOPS = {
    LDA: [3, ALL], LDX: [4, ALL], LDY: [5, ALL],
    STA: [6, STORE], STX: [7, STORE], STY: [8, STORE],
    ADC: [9, ALL], SBC: [10, ALL], AND: [11, ALL], ORA: [12, ALL], EOR: [13, ALL],
    CMP: [14, ALL], CPX: [15, ALL], CPY: [16, ALL],
    INC: [17, RMW], DEC: [18, RMW], ASL: [19, RMW], LSR: [20, RMW], ROL: [21, RMW], ROR: [22, RMW],
    JMP: [23, 0b00010100], JSR: [24, 0b00010000], BIT: [26, ALL],
  };
  const MODE_NAME = ['A/implied', '#immediate', 'zp', 'zp,X', 'absolute', 'absolute,X', 'absolute,Y', '(zp),Y'];
  const MODE_LEN = [1, 2, 2, 2, 3, 3, 3, 2];

  // Built-in symbols (hardware registers)
  const BUILTIN = {
    BTN: 0x0800, FRAME: 0x0801, RND: 0x0802,
    PAL0: 0x0804, PAL1: 0x0805, PAL2: 0x0806, PAL3: 0x0807,
    SCX: 0x0808, SCY: 0x0809, SPLIT: 0x080A, CTRL: 0x080B,
    SPAL0: 0x080C, SPAL1: 0x080F, CHR: 0x0812, CHRHUD: 0x0813,
    BPAL1: 0x0814, BPAL2: 0x0817, BPAL3: 0x081A, STAT: 0x081D,
    RASTER: 0x0900, NT: 0x1000, NTATTR: 0x1300, ROM: 0x2000,
    B_LEFT: 1, B_RIGHT: 2, B_UP: 4, B_DOWN: 8, B_A: 16, B_B: 32,
    S_ON: 0x80, S_FLIPX: 0x40, S_FLIPY: 0x20, S_16: 0x10, S_BEHIND: 0x02, S_PAL1: 0x01,
    C_MASKL: 0x01, ST_OVER: 0x01, ST_HIT0: 0x02,
    W_SQUARE: 0, W_TRI: 1, W_NOISE: 2, W_SAW: 3,
  };
  for (let s = 0; s < 32; s++) {
    const b = 0x0820 + s * 5;
    BUILTIN[`SPR${s}X`] = b; BUILTIN[`SPR${s}Y`] = b + 1; BUILTIN[`SPR${s}A`] = b + 2;
    BUILTIN[`SPR${s}L`] = b + 3; BUILTIN[`SPR${s}H`] = b + 4;
  }
  for (let c = 0; c < 3; c++) {
    const b = 0x08C0 + c * 4;
    BUILTIN[`SND${c}NOTE`] = b; BUILTIN[`SND${c}VOL`] = b + 1;
    BUILTIN[`SND${c}WAVE`] = b + 2; BUILTIN[`SND${c}DEC`] = b + 3;
  }

  class AsmError extends Error {}

  // ---- Expression evaluator ----
  function tokenize(s) {
    const toks = [];
    let i = 0;
    while (i < s.length) {
      const ch = s[i];
      if (/\s/.test(ch)) { i++; continue; }
      let mm;
      const rest = s.slice(i);
      if ((mm = /^\$[0-9a-fA-F]+/.exec(rest))) { toks.push({ t: 'n', v: parseInt(mm[0].slice(1), 16) }); i += mm[0].length; continue; }
      if ((mm = /^%[01]+/.exec(rest))) { toks.push({ t: 'n', v: parseInt(mm[0].slice(1), 2) }); i += mm[0].length; continue; }
      if ((mm = /^[0-9]+/.exec(rest))) { toks.push({ t: 'n', v: parseInt(mm[0], 10) }); i += mm[0].length; continue; }
      if ((mm = /^'(\\?.)'/.exec(rest))) { toks.push({ t: 'n', v: mm[1].slice(-1).charCodeAt(0) }); i += mm[0].length; continue; }
      if ((mm = /^\.?[A-Za-z_][\w.]*/.exec(rest))) { toks.push({ t: 'id', v: mm[0] }); i += mm[0].length; continue; }
      if ((mm = /^(<<|>>|[-+*/&|^~()<>])/.exec(rest))) { toks.push({ t: 'op', v: mm[0] }); i += mm[0].length; continue; }
      throw new AsmError(`Unrecognized character: '${ch}'`);
    }
    return toks;
  }

  // Returns null if the value is unknown (forward references in the first pass)
  function evaluate(expr, lookup) {
    const toks = tokenize(expr);
    let p = 0;
    const peek = () => toks[p];
    const isOp = (v) => toks[p] && toks[p].t === 'op' && toks[p].v === v;
    const bin = (a, b, f) => (a === null || b === null ? null : f(a, b));
    const levels = [['|'], ['^'], ['&'], ['<<', '>>'], ['+', '-'], ['*', '/']];
    const fns = {
      '|': (a, b) => a | b, '^': (a, b) => a ^ b, '&': (a, b) => a & b,
      '<<': (a, b) => a << b, '>>': (a, b) => a >> b,
      '+': (a, b) => a + b, '-': (a, b) => a - b, '*': (a, b) => a * b,
      '/': (a, b) => { if (!b) throw new AsmError('Division by zero'); return Math.trunc(a / b); },
    };
    function level(n) {
      if (n === levels.length) return unary();
      let v = level(n + 1);
      while (peek() && peek().t === 'op' && levels[n].includes(peek().v)) {
        const op = toks[p++].v;
        v = bin(v, level(n + 1), fns[op]);
      }
      return v;
    }
    function unary() {
      if (isOp('-')) { p++; const v = unary(); return v === null ? null : -v; }
      if (isOp('~')) { p++; const v = unary(); return v === null ? null : ~v & 0xFFFF; }
      if (isOp('<')) { p++; const v = unary(); return v === null ? null : v & 0xFF; }
      if (isOp('>')) { p++; const v = unary(); return v === null ? null : (v >> 8) & 0xFF; }
      return atom();
    }
    function atom() {
      const t = toks[p++];
      if (!t) throw new AsmError('Missing expression');
      if (t.t === 'n') return t.v;
      if (t.t === 'id') return lookup(t.v);
      if (t.t === 'op' && t.v === '(') {
        const v = level(0);
        if (!isOp(')')) throw new AsmError("Missing ')'");
        p++;
        return v;
      }
      throw new AsmError(`Unexpected '${t.v}'`);
    }
    const v = level(0);
    if (p < toks.length) throw new AsmError(`Extra: '${toks[p].v}'`);
    return v;
  }

  // Strips the comment (;) while respecting quotes
  function stripComment(line) {
    let q = null;
    for (let i = 0; i < line.length; i++) {
      const c = line[i];
      if (q) { if (c === '\\') i++; else if (c === q) q = null; }
      else if (c === '"' || c === "'") q = c;
      else if (c === ';') return line.slice(0, i);
    }
    return line;
  }

  // Split on commas (without breaking quotes/parentheses)
  function splitArgs(s) {
    const out = []; let cur = '', q = null, depth = 0;
    for (let i = 0; i < s.length; i++) {
      const c = s[i];
      if (q) { cur += c; if (c === '\\') { cur += s[++i] || ''; } else if (c === q) q = null; continue; }
      if (c === '"' || c === "'") { q = c; cur += c; continue; }
      if (c === '(') depth++;
      if (c === ')') depth--;
      if (c === ',' && depth === 0) { out.push(cur.trim()); cur = ''; continue; }
      cur += c;
    }
    if (cur.trim()) out.push(cur.trim());
    return out;
  }

  function assemble(src) {
    const lines = src.split(/\r?\n/);
    const symbols = Object.assign({}, BUILTIN);
    const userSyms = new Set();
    const modeMemo = new Map();      // line → mode chosen in the first pass
    const errors = [];
    let rom, pc, scope, pass;

    function qualify(name) {
      if (name[0] === '.') {
        if (!scope) throw new AsmError(`Local label '${name}' cannot be used before a global label`);
        return scope + name;
      }
      return name;
    }
    function lookup(name) {
      const q = name[0] === '.' ? qualify(name) : name;
      const key = Object.prototype.hasOwnProperty.call(symbols, q) ? q
        : Object.prototype.hasOwnProperty.call(symbols, q.toUpperCase()) && BUILTIN[q.toUpperCase()] !== undefined ? q.toUpperCase() : null;
      if (key !== null) return symbols[key];
      if (pass === 2) throw new AsmError(`Undefined symbol: ${name}`);
      return null;
    }
    function define(name, value) {
      const q = qualify(name);
      if (pass === 1) {
        if (userSyms.has(q)) throw new AsmError(`Symbol defined twice: ${name}`);
        if (BUILTIN[q.toUpperCase()] !== undefined) throw new AsmError(`'${name}' is a reserved name`);
        userSyms.add(q);
      }
      symbols[q] = value;
    }
    function emit(b) {
      if (pc >= ROM_END) throw new AsmError(`Cartridge full! 8192 byte limit exceeded`);
      if (pass === 2) rom[pc - ROM] = b & 0xFF;
      pc++;
    }
    function val(expr, bytes) {
      const v = evaluate(expr, lookup);
      if (v === null) return 0;
      if (pass === 2) {
        const max = bytes === 1 ? 0xFF : 0xFFFF;
        if (v < -(max + 1) / 2 || v > max) throw new AsmError(`Value does not fit (${bytes} bytes): ${v}`);
      }
      return v & (bytes === 1 ? 0xFF : 0xFFFF);
    }

    function doLine(raw, li) {
      let line = stripComment(raw).trim();
      if (!line) return;
      // label
      let mm = /^(\.?[A-Za-z_][\w]*)\s*:/.exec(line);
      if (mm) {
        const name = mm[1];
        if (name[0] !== '.') scope = name;
        define(name, pc);
        line = line.slice(mm[0].length).trim();
        if (!line) return;
      }
      // constant: NAME = expression
      mm = /^([A-Za-z_]\w*)\s*=\s*(.+)$/.exec(line);
      if (mm) {
        const v = evaluate(mm[2], lookup);
        if (v === null) { if (pass === 2) throw new AsmError(`Could not resolve constant: ${mm[1]}`); }
        define(mm[1], v === null ? 0 : v);
        return;
      }
      mm = /^(\S+)\s*(.*)$/.exec(line);
      const word = mm[1].toUpperCase(), rest = mm[2].trim();

      if (word[0] === '.') return directive(word, rest);
      if (IMPLIED[word] !== undefined) {
        if (rest) throw new AsmError(`${word} takes no operand`);
        emit(IMPLIED[word]); return;
      }
      if (BRANCH[word] !== undefined) {
        const target = evaluate(rest, lookup);
        emit((2 << 3) | BRANCH[word]);
        let off = 0;
        if (pass === 2) {
          off = target - (pc + 1);
          if (off < -128 || off > 127) throw new AsmError(`Branch too far (${off}). Use JMP.`);
        }
        emit(off & 0xFF);
        return;
      }
      const info = MEMOPS[word];
      if (!info) throw new AsmError(`Unknown instruction: ${word}`);
      const [grp, allowed] = info;
      let mode, expr;
      let ix;
      if (!rest || /^A$/i.test(rest)) { mode = 0; }
      else if (rest[0] === '#') { mode = 1; expr = rest.slice(1); }
      else if ((ix = /^\((.+)\)\s*,\s*[Yy]$/.exec(rest))) { mode = 7; expr = ix[1]; }
      else if (grp === 23 && (ix = /^\((.+)\)$/.exec(rest))) { mode = 2; expr = ix[1]; }
      else {
        let idx = null;
        if ((ix = /^(.+?)\s*,\s*([XxYy])$/.exec(rest))) { expr = ix[1]; idx = ix[2].toUpperCase(); }
        else expr = rest;
        if (grp === 23 || grp === 24) mode = 4;
        else if (idx === 'Y') mode = 6;
        else {
          if (pass === 1) {
            const v = evaluate(expr, lookup);
            const zp = v !== null && v >= 0 && v < 0x100;
            mode = idx === 'X' ? (zp ? 3 : 5) : (zp ? 2 : 4);
            modeMemo.set(li, mode);
          } else mode = modeMemo.get(li);
        }
      }
      if (!((allowed >> mode) & 1)) throw new AsmError(`${word} has no '${MODE_NAME[mode]}' addressing mode`);
      emit((grp << 3) | mode);
      const len = MODE_LEN[mode];
      if (len === 2) emit(val(expr, 1));
      else if (len === 3) { const v = val(expr, 2); emit(v & 0xFF); emit(v >> 8); }
    }

    function directive(word, rest) {
      switch (word) {
        case '.DB': case '.BYTE':
          for (const a of splitArgs(rest)) {
            const s = /^"((?:\\.|[^"])*)"$/.exec(a);
            if (s) for (const ch of s[1].replace(/\\(.)/g, '$1')) emit(ch.charCodeAt(0));
            else emit(val(a, 1));
          }
          return;
        case '.DW': case '.WORD':
          for (const a of splitArgs(rest)) { const v = val(a, 2); emit(v & 0xFF); emit(v >> 8); }
          return;
        case '.DS': case '.FILL': {
          const [n, f] = splitArgs(rest);
          const count = evaluate(n, lookup);
          if (count === null) throw new AsmError('.ds size must be known in advance');
          const fill = f ? val(f, 1) : 0;
          for (let i = 0; i < count; i++) emit(fill);
          return;
        }
        case '.ORG': {
          const a = evaluate(rest, lookup);
          if (a === null) throw new AsmError('.org address must be known in advance');
          if (a < pc) throw new AsmError(`.org cannot go backwards ($${a.toString(16)} < $${pc.toString(16)})`);
          while (pc < a) emit(0);
          return;
        }
        case '.ALIGN': {
          const n = evaluate(rest, lookup);
          if (!n) throw new AsmError('.align value required');
          while (pc % n) emit(0);
          return;
        }
        case '.EQU': {
          const [n, e] = rest.split(/\s+/, 2);
          const v = evaluate(rest.slice(n.length), lookup);
          define(n, v === null ? 0 : v);
          return;
        }
      }
      throw new AsmError(`Unknown directive: ${word}`);
    }

    for (pass = 1; pass <= 2; pass++) {
      pc = ROM; scope = null;
      rom = new Uint8Array(ROM_SIZE);
      for (let i = 0; i < lines.length; i++) {
        try { doLine(lines[i], i); }
        catch (e) {
          if (!(e instanceof AsmError)) throw e;
          errors.push({ line: i + 1, msg: e.message });
          if (/Cartridge full/.test(e.message)) break;
        }
      }
      if (pass === 1 && errors.length) break;
    }
    const size = pc - ROM;
    const user = {};
    for (const k of userSyms) user[k] = symbols[k];
    return { rom: rom.slice(0, size), size, errors, symbols: user };
  }

  const api = { assemble, BUILTIN, ROM_SIZE };
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  else root.MICOASM = api;
})(typeof globalThis !== 'undefined' ? globalThis : this);
