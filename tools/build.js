// Embeds carts/*.asm files into examples.js (so it can be opened via file://).
// Usage: node tools/build.js
const fs = require('fs');
const path = require('path');
const dir = path.join(__dirname, '..', 'carts');
const carts = {};
for (const f of fs.readdirSync(dir).filter(f => f.endsWith('.asm')).sort()) {
  carts[f.replace(/\.asm$/, '')] = fs.readFileSync(path.join(dir, f), 'utf8').replace(/\r\n/g, '\n');
}
const out = '// AUTO-GENERATED: node tools/build.js — do not edit by hand, edit the carts/ folder.\n' +
  'window.MICO_EXAMPLES = ' + JSON.stringify(carts, null, 1) + ';\n';
fs.writeFileSync(path.join(__dirname, '..', 'examples.js'), out);
console.log('examples.js:', Object.keys(carts).join(', '));
