#!/usr/bin/env node
// Packs a game into one .mico file to share: the cartridge and its box art.
//
//   node tools/pack.js carts/<name>.asm [out.mico]            carts/<name>.mico, for players
//   node tools/pack.js carts/<name>.asm --source [out.mico]   carts/<name>-source.mico, for the publisher
//
// A .mico is a zip with game.rom (the cartridge: the game itself, the only part the console runs)
// and, when carts/<name>/cart.json exists, cart.json with the pictures and manual of carts/<name>/.
// The game's size is game.rom alone, shown apart from the box art. The MICO app reads it
// with Library > Open game / Add game, and makes one with Save .mico in the box viewer.
// --source adds the game's source (source.asm): send that file to the publisher for a license. The
// publisher signs it and sends back a licensed <name>.mico, without the source, ready for players.
'use strict';
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');

const MAX_FILES = 64, MAX_FILE = 1 << 20, MAX_ART = 8 << 20;
const SEG = /^[A-Za-z0-9_][A-Za-z0-9._ -]*$/;
const ART_EXT = /\.(png|jpe?g|gif|webp|md|json)$/i;
const SOURCE = 'source.asm';

// ---------- zip (deflate), as the app reads it ----------
const CRC = new Int32Array(256).map((_, n) => { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1; return c; });
const crc32 = b => { let c = -1; for (const x of b) c = CRC[(c ^ x) & 255] ^ (c >>> 8); return (c ^ -1) >>> 0; };

/** [{ name, data }] -> the bytes of a zip file. */
function zip(files) {
  const local = [], central = [];
  let offset = 0;
  for (const f of files) {
    const nm = Buffer.from(f.name, 'utf8');
    const packed = zlib.deflateRawSync(f.data, { level: 9 });
    const crc = crc32(f.data);
    const h = Buffer.alloc(30);
    h.writeUInt32LE(0x04034b50, 0); h.writeUInt16LE(20, 4); h.writeUInt16LE(0x0800, 6); h.writeUInt16LE(8, 8);
    h.writeUInt16LE(0, 10); h.writeUInt16LE(0x21, 12);                    // 1980-01-01: the same file every time
    h.writeUInt32LE(crc, 14); h.writeUInt32LE(packed.length, 18); h.writeUInt32LE(f.data.length, 22);
    h.writeUInt16LE(nm.length, 26); h.writeUInt16LE(0, 28);
    local.push(h, nm, packed);
    const c = Buffer.alloc(46);
    c.writeUInt32LE(0x02014b50, 0); c.writeUInt16LE(20, 4); c.writeUInt16LE(20, 6); c.writeUInt16LE(0x0800, 8); c.writeUInt16LE(8, 10);
    c.writeUInt16LE(0, 12); c.writeUInt16LE(0x21, 14);
    c.writeUInt32LE(crc, 16); c.writeUInt32LE(packed.length, 20); c.writeUInt32LE(f.data.length, 24);
    c.writeUInt16LE(nm.length, 28); c.writeUInt32LE(offset, 42);
    central.push(c, nm);
    offset += 30 + nm.length + packed.length;
  }
  const cd = Buffer.concat(central);
  const end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0); end.writeUInt16LE(files.length, 8); end.writeUInt16LE(files.length, 10);
  end.writeUInt32LE(cd.length, 12); end.writeUInt32LE(offset, 16);
  return Buffer.concat([...local, cd, end]);
}

/** The bytes of a zip file -> [{ name, data }] (stored or deflated entries; files only). */
function unzip(buf) {
  let e = buf.length - 22;
  while (e >= 0 && buf.readUInt32LE(e) !== 0x06054b50) e--;
  if (e < 0) throw new Error('not a zip file');
  const n = buf.readUInt16LE(e + 10);
  let p = buf.readUInt32LE(e + 16);
  const out = [];
  for (let i = 0; i < n; i++) {
    if (buf.readUInt32LE(p) !== 0x02014b50) throw new Error('damaged zip file');
    const method = buf.readUInt16LE(p + 10), csize = buf.readUInt32LE(p + 20), size = buf.readUInt32LE(p + 24);
    const nl = buf.readUInt16LE(p + 28), xl = buf.readUInt16LE(p + 30), cl = buf.readUInt16LE(p + 32), lo = buf.readUInt32LE(p + 42);
    const name = buf.toString('utf8', p + 46, p + 46 + nl);
    p += 46 + nl + xl + cl;
    if (name.endsWith('/')) continue;
    if (size > MAX_ART) throw new Error(`${name} is too big`);
    const start = lo + 30 + buf.readUInt16LE(lo + 26) + buf.readUInt16LE(lo + 28);
    const raw = buf.subarray(start, start + csize);
    const data = method === 0 ? Buffer.from(raw) : method === 8 ? zlib.inflateRawSync(raw, { maxOutputLength: MAX_ART }) : null;
    if (!data) throw new Error(`${name}: unsupported compression`);
    out.push({ name, data });
  }
  return out;
}

// cart.json, the pictures and the manual of a carts/<name>/ folder: [{ name, data }] and their size
function artFiles(cartDir, die) {
  const files = [];
  let bytes = 0;
  if (!fs.existsSync(path.join(cartDir, 'cart.json'))) return { files, bytes };
  // text files: cart.json and the manual it names (not the developer's own notes)
  let manual = null;
  try { const m = JSON.parse(fs.readFileSync(path.join(cartDir, 'cart.json'), 'utf8')).manual; if (typeof m === 'string') manual = m.replace(/\\/g, '/').replace(/^[./]+/, ''); }
  catch (e) { die(`${path.join(cartDir, 'cart.json')}: ${e.message}`); }
  const walk = (dir, rel) => {
    for (const e of fs.readdirSync(dir, { withFileTypes: true }).sort((a, b) => a.name < b.name ? -1 : 1)) {
      const r2 = rel ? rel + '/' + e.name : e.name;
      if (!SEG.test(e.name)) continue;
      if (e.isDirectory()) { if (r2.split('/').length < 3) walk(path.join(dir, e.name), r2); continue; }
      if (!ART_EXT.test(e.name)) continue;
      if ((/\.json$/i.test(e.name) && r2 !== 'cart.json') || (/\.md$/i.test(e.name) && r2 !== manual)) continue;
      const data = fs.readFileSync(path.join(dir, e.name));
      if (data.length > MAX_FILE) die(`${r2} is ${data.length >> 10} KB: box art files are at most ${MAX_FILE >> 10} KB`);
      bytes += data.length;
      if (bytes > MAX_ART) die(`the box art is over ${MAX_ART >> 20} MB`);
      files.push({ name: r2, data });
      if (files.length > MAX_FILES) die(`more than ${MAX_FILES} box art files`);
    }
  };
  walk(cartDir, '');
  return { files, bytes };
}

const kb = n => n >= 1024 ? (n / 1024).toFixed(1) + ' KB' : n + ' B';

function main(argv) {
  const die = m => { console.error('pack: ' + m); process.exit(1); };
  const withSource = argv.includes('--source');
  const [src, outArg] = argv.filter(a => a !== '--source');
  if (!src || !/\.asm$/i.test(src)) {
    console.log('usage: node tools/pack.js carts/<name>.asm [--source] [out.mico]');
    process.exit(1);
  }
  if (!fs.existsSync(src)) die(`${src} not found`);
  const { assemble, ROM_SIZE } = require('../asm.js');
  const HW = require('../mico.js');

  const text = fs.readFileSync(src, 'utf8').replace(/\r\n/g, '\n');
  const r = assemble(text);
  if (r.errors.length) die(`${src}: line ${r.errors[0].line}: ${r.errors[0].msg}`);
  const rom = Buffer.from(r.rom);
  if (rom.length > ROM_SIZE) die(`the game is ${rom.length} bytes: the console's cartridge holds ${ROM_SIZE} bytes`);

  // the license is 51 bytes inside the cartridge: a game sent for a license must leave room for it
  const LIC = require('../mico.js').LICENSE_LEN;
  if (withSource && !HW.licenseInfo(r.rom) && rom.length + LIC > ROM_SIZE)
    die(`the license needs ${LIC} free bytes in the cartridge, and this game leaves ${ROM_SIZE - rom.length}: make the game ${rom.length + LIC - ROM_SIZE} bytes smaller first`);

  const name = path.basename(src, path.extname(src));
  const cartDir = path.join(path.dirname(src), name);
  const out = outArg || path.join(path.dirname(src), name + (withSource ? '-source' : '') + '.mico');
  const art = artFiles(cartDir, die);
  if (withSource && !art.files.some(f => f.name === 'cart.json'))
    die(`no ${path.join(cartDir, 'cart.json')}: the publisher needs it (title and developer) to license the game`);

  const files = [{ name: 'game.rom', data: rom }, ...art.files];
  if (withSource) files.push({ name: SOURCE, data: Buffer.from(text, 'utf8') });
  fs.writeFileSync(out, zip(files));

  const li = HW.licenseInfo(r.rom), lic = !li ? 'none' : li.copied ? 'pirate' : 'ok';
  console.log(`${out}: game ${rom.length} bytes (a cartridge holds ${ROM_SIZE}), box art ${art.bytes ? kb(art.bytes) + ` in ${art.files.length} files` : 'none'}`);
  if (withSource) console.log('with the source: send this file to the publisher for a license (not to players). The publisher sends back a licensed .mico without the source.');
  if (!art.bytes) console.log(`no ${path.join(cartDir, 'cart.json')}: the game will get a plain box (README "Cartridge box art and manual")`);
  if (!withSource && lic !== 'ok') console.log(lic === 'pirate'
    ? 'warning: the license does not match this game (PIRATE): ask the publisher to sign it again'
    : 'note: no license yet: the console will not start it. For a license: node tools/pack.js ' + src + ' --source, and send that file to the publisher');
}

if (require.main === module) main(process.argv.slice(2));
module.exports = { zip, unzip, SOURCE };
