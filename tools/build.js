// Embeds carts/*.asm files into examples.js (so it can be opened via file://).
// Also embeds each cart's box art and manual when the cart has a carts/<name>/cart.json
// (format: README "Cartridge art and manual"); images become data: URLs.
// Usage: node tools/build.js
const fs = require('fs');
const path = require('path');
const dir = path.join(__dirname, '..', 'carts');
const carts = {}, meta = {}, warn = [];
const MIME = { '.png': 'image/png', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg', '.gif': 'image/gif', '.webp': 'image/webp' };
for (const f of fs.readdirSync(dir).filter(f => f.endsWith('.asm')).sort()) {
  const name = f.replace(/\.asm$/, '');
  carts[name] = fs.readFileSync(path.join(dir, f), 'utf8').replace(/\r\n/g, '\n');
  const cdir = path.join(dir, name), cj = path.join(cdir, 'cart.json');
  if (!fs.existsSync(cj)) continue;
  let m;
  try { m = JSON.parse(fs.readFileSync(cj, 'utf8')); } catch (e) { warn.push(`${name}/cart.json: ${e.message}`); continue; }
  // a file of the cart folder as a data: URL (only images, only inside the folder)
  const inline = rel => {
    if (typeof rel !== 'string') return null;
    const p = path.resolve(cdir, rel), mime = MIME[path.extname(p).toLowerCase()];
    if (!p.startsWith(cdir + path.sep)) { warn.push(`${name}: ${rel} is outside carts/${name}/`); return null; }
    if (!mime) { warn.push(`${name}: ${rel} is not an image (png, jpg, gif, webp)`); return null; }
    if (!fs.existsSync(p)) { warn.push(`${name}: ${rel} not found`); return null; }
    const buf = fs.readFileSync(p);
    if (buf.length > 300 * 1024) warn.push(`${name}: ${rel} is ${Math.round(buf.length / 1024)} KB, keep images under 300 KB`);
    return `data:${mime};base64,${buf.toString('base64')}`;
  };
  const out = {};
  for (const k of ['title', 'developer', 'publisher', 'year', 'genre', 'players', 'tagline', 'description', 'shell', 'accent', 'label_text'])
    if (m[k] !== undefined) out[k] = m[k];
  out.art = {};
  for (const k of ['front', 'back', 'spine', 'label']) { const d = m.art && inline(m.art[k]); if (d) out.art[k] = d; }
  out.screenshots = (m.screenshots || []).map(inline).filter(Boolean);
  if (m.manual) {
    const mp = path.resolve(cdir, m.manual);
    if (!mp.startsWith(cdir + path.sep) || !fs.existsSync(mp)) warn.push(`${name}: manual ${m.manual} not found`);
    else out.manual = fs.readFileSync(mp, 'utf8').replace(/\r\n/g, '\n')
      .replace(/!\[([^\]]*)\]\(([^)\s]+)\)/g, (all, alt, src) => { const d = inline(src); return d ? `![${alt}](${d})` : `*(missing picture: ${alt || src})*`; });
  }
  meta[name] = out;
}
const out = '// AUTO-GENERATED: node tools/build.js — do not edit by hand, edit the carts/ folder.\n' +
  'window.MICO_EXAMPLES = ' + JSON.stringify(carts, null, 1) + ';\n' +
  'window.MICO_CARTS = ' + JSON.stringify(meta) + ';\n';
fs.writeFileSync(path.join(__dirname, '..', 'examples.js'), out);
for (const w of warn) console.warn('warning: ' + w);
console.log('examples.js:', Object.keys(carts).join(', ') + (Object.keys(meta).length ? ` (art: ${Object.keys(meta).join(', ')})` : ''));
