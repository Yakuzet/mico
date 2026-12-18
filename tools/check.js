// Headless cartridge checker for MICO.
// Usage: node tools/check.js carts/mygame.asm [--frames 120] [--png shot.png] [--hold right+a] [--from 60]
//
// Assembles the cartridge, reports errors, size, license status, then runs it without the browser
// for N frames and reports CPU use per frame, frame overruns, crashes, RAM, stack, sprite use (incl. the
// 8-units-per-line limit) and background feature use (mirroring, attributes).
// --png saves the last frame as an image (192x160, scaled x3) so you can look at the result.
// --hold presses buttons from frame --from (default 30) to the end: left right up down a b,
// joined with '+'.
'use strict';
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');
const HW = require('../mico.js');
const { assemble } = require('../asm.js');

const args = process.argv.slice(2);
const file = args.find(a => /\.asm$/i.test(a));
const opt = (name, def) => { const i = args.indexOf('--' + name); return i >= 0 ? args[i + 1] : def; };
if (!file) { console.log('Usage: node tools/check.js carts/mygame.asm [--frames 120] [--png shot.png] [--hold right+a] [--from 30]'); process.exit(1); }

const src = fs.readFileSync(file, 'utf8');
const r = assemble(src);
if (r.errors.length) {
  console.log(`ASSEMBLY FAILED (${r.errors.length} error${r.errors.length > 1 ? 's' : ''}):`);
  for (const e of r.errors) console.log(`  line ${e.line}: ${e.msg}`);
  process.exit(1);
}
const lic = HW.licenseInfo(r.rom), licensed = !!lic && !lic.revoked && !lic.copied;
console.log(`cartridge : ${r.size} / ${HW.ROM_SIZE} bytes (${(100 * r.size / HW.ROM_SIZE).toFixed(1)}%), ${HW.ROM_SIZE - r.size} free`);
console.log(`license   : ${licensed ? (lic.bound ? 'yes (cart-bound: valid only for this exact cartridge)' : `yes (licensee #${lic.id})`) : lic && lic.copied ? 'PIRATE - a cart-bound license from another cartridge (or this one was changed). The console shows the PIRATE screen. Use your own license from the publisher.' : lic ? `REVOKED (licensee #${lic.id}) - this license is no longer accepted. Ask the publisher for a new one.` : 'MISSING - the console will stop at the boot logo. Your cartridge needs a license from the publisher.'}`);

const frames = +opt('frames', 120);
const from = +opt('from', 30);
const BITS = { left: 1, right: 2, up: 4, down: 8, a: 16, b: 32 };
const hold = (opt('hold', '') || '').split('+').filter(Boolean).reduce((m, k) => {
  if (!(k in BITS)) { console.log(`unknown button "${k}" (use: ${Object.keys(BITS).join(' ')})`); process.exit(1); }
  return m | BITS[k];
}, 0);

const m = new HW.MICO();
m.load(r.rom);                       // headless: skips the boot logo
let peak = 0, overruns = 0, sum = 0;
for (let f = 0; f < frames; f++) {
  m.buttons = f >= from ? hold : 0;
  m.runFrame();
  if (m.error) { console.log(`CRASH at frame ${f}: ${m.error}`); break; }
  const s = m.stats();
  sum += s.cycles; if (s.cycles > peak) peak = s.cycles; if (s.overrun) overruns++;
}
const s = m.stats();
const pct = c => (100 * c / HW.CYCLES_PER_FRAME).toFixed(0) + '%';
console.log(`ran       : ${frames} frames${hold ? ` (holding ${opt('hold')} from frame ${from})` : ''}`);
console.log(`cpu       : average ${pct(sum / frames)}, peak ${pct(peak)} of ${HW.CYCLES_PER_FRAME} cycles${overruns ? `, ${overruns} OVERRUN frames (slowdown)` : ', no overruns'}`);
console.log(`ram       : ${s.ramUsed} bytes touched, stack depth ${s.stack}`);
console.log(`video     : ${s.peakSprites} sprites peak, ${s.tiles} distinct tiles on screen, ${s.raster} raster lines`);
console.log(`sprites   : busiest line ${s.peakLineUnits} / ${HW.LINE_UNITS} units` +
  (s.overflowFrames ? `, ${s.overflowFrames} frames DROPPED sprite rows (more than ${HW.LINE_UNITS} units on a line)` : ', no dropped rows') +
  `, ${s.spritesFlipped} flipped, ${s.spritesBehind} behind the background`);
console.log(`background: mirrored cells H ${s.flipH} / V ${s.flipV} / both ${s.flipHV}, attribute cells: ${s.pageCells} tile page 1-3, ${s.palCells} extra palette; ${s.rowsUsed} / ${HW.NT_ROWS} name-table rows in use`);

const out = opt('png');
if (out) {
  const SC = 3, w = HW.W * SC, h = HW.H * SC, raw = Buffer.alloc((w * 3 + 1) * h);
  for (let y = 0; y < h; y++) {
    raw[y * (w * 3 + 1)] = 0;
    for (let x = 0; x < w; x++) {
      const c = m.screen[((y / SC) | 0) * HW.W + ((x / SC) | 0)], o = y * (w * 3 + 1) + 1 + x * 3;
      raw[o] = c & 255; raw[o + 1] = (c >>> 8) & 255; raw[o + 2] = (c >>> 16) & 255;
    }
  }
  const crcT = []; for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1; crcT[n] = c >>> 0; }
  const crc = b => { let c = 0xFFFFFFFF; for (const x of b) c = crcT[(c ^ x) & 255] ^ (c >>> 8); return (c ^ 0xFFFFFFFF) >>> 0; };
  const chunk = (t, d) => { const l = Buffer.alloc(4); l.writeUInt32BE(d.length); const td = Buffer.concat([Buffer.from(t), d]); const c = Buffer.alloc(4); c.writeUInt32BE(crc(td)); return Buffer.concat([l, td, c]); };
  const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(w, 0); ihdr.writeUInt32BE(h, 4); ihdr[8] = 8; ihdr[9] = 2;
  fs.writeFileSync(out, Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(raw)), chunk('IEND', Buffer.alloc(0))]));
  console.log(`screenshot: ${path.resolve(out)}`);
}
