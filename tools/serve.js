// MICO local server: serves this folder at http://127.0.0.1:8088/ (only to this computer) and lets
// the editor check for and install engine updates. Node.js only, no dependencies.
// Usage: node tools/serve.js [--port 8088] [--root <folder>]
//
//   GET  /api/version   installed and latest published version (latest is cached for 5 minutes)
//   POST /api/update    runs "node tools/update.js --yes" and returns its log
//
// Safety: it listens on 127.0.0.1 only, answers only requests whose Host is 127.0.0.1/localhost on
// this port (DNS rebinding), and POST /api/update needs the header "X-MICO-Update: 1" plus, when the
// browser sends one, an Origin of this server (other web pages cannot trigger it). Hidden files
// (.git, .claude, backups) are never served, there is no directory listing and no path escapes the folder.
'use strict';
const http = require('http');
const fs = require('fs');
const path = require('path');
const cp = require('child_process');
const crypto = require('crypto');

const argv = process.argv.slice(2);
const arg = (name, def) => { const i = argv.indexOf('--' + name); return i >= 0 && argv[i + 1] ? argv[i + 1] : def; };
const PORT = +(arg('port', process.env.MICO_PORT || 8088));
const ROOT = fs.realpathSync(path.resolve(arg('root', path.join(__dirname, '..'))));
const ROOT_REAL = fs.realpathSync.native(ROOT);
const UPDATER = path.join(ROOT, 'tools', 'update.js');
const SELF_HASH = fileHash(__filename);

const TYPES = {
  '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.json': 'application/json; charset=utf-8',
  '.md': 'text/markdown; charset=utf-8', '.asm': 'text/plain; charset=utf-8', '.txt': 'text/plain; charset=utf-8',
  '.css': 'text/css; charset=utf-8', '.ico': 'image/x-icon', '.png': 'image/png', '.gif': 'image/gif', '.svg': 'image/svg+xml',
  '.mico': 'application/octet-stream', '.wav': 'audio/wav', '.cmd': 'text/plain; charset=utf-8',
};
const HOSTS = new Set([`127.0.0.1:${PORT}`, `localhost:${PORT}`, `[::1]:${PORT}`]);

function fileHash(p) { try { return crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex'); } catch { return null; } }

// update.js is loaded fresh each time, so an update of the updater takes effect at once
function updater() {
  if (!fs.existsSync(UPDATER)) return null;
  delete require.cache[require.resolve(UPDATER)];
  return require(UPDATER);
}
const isSource = () => fs.existsSync(path.join(ROOT, 'tools', 'mksdk.js')) || fs.existsSync(path.join(ROOT, 'sdk', 'CLAUDE.md'));
function rootVersion() {
  try { const m = /\bVERSION\s*=\s*['"](\d+\.\d+\.\d+)['"]/.exec(fs.readFileSync(path.join(ROOT, 'mico.js'), 'utf8')); return m ? m[1] : '3.0.0'; }
  catch { return null; }
}

let cache = null, cacheAt = 0, updating = false;
async function versionInfo(refresh) {
  const local = rootVersion();
  if (isSource()) return { local, latest: null, update: false, dev: true, canUpdate: false };
  const u = updater();
  if (!u) return { local, latest: null, update: false, canUpdate: false, error: 'tools/update.js is missing' };
  if (refresh || !cache || Date.now() - cacheAt > 5 * 60 * 1000 || cache.local !== local) {
    const s = await u.status(8000);
    cache = { local: s.local, latest: s.latest, date: s.date, update: s.update, breaking: s.breaking, notes: s.notes,
      migrations: s.migrations, error: s.error, pending: s.pending, canUpdate: true };
    cacheAt = s.error ? 0 : Date.now();               // do not cache a failed (offline) check
  } else cache.pending = u.readPending();
  return cache;
}

function send(res, code, body, type = 'application/json; charset=utf-8', extra = {}) {
  const buf = Buffer.isBuffer(body) ? body : Buffer.from(typeof body === 'string' ? body : JSON.stringify(body));
  res.writeHead(code, { 'Content-Type': type, 'Content-Length': buf.length, 'Cache-Control': 'no-store',
    'X-Content-Type-Options': 'nosniff', ...extra });
  res.end(buf);
}

function allowedUpdatePost(req) {
  if (req.headers['x-mico-update'] !== '1') return 'missing X-MICO-Update header';
  const origin = req.headers.origin;
  if (origin !== undefined) {
    let host;
    try { const u = new URL(origin); host = u.protocol === 'http:' ? u.host : null; } catch { host = null; }
    if (!host || !HOSTS.has(host)) return 'foreign Origin';
  }
  const site = req.headers['sec-fetch-site'];
  if (site && site !== 'same-origin' && site !== 'none') return 'cross-site request';
  return null;
}

function runUpdate() {
  return new Promise(resolve => {
    const c = cp.spawn(process.execPath, [UPDATER, '--yes', '--via=the editor (Update button)'], { cwd: ROOT, env: process.env });
    let log = '';
    c.stdout.on('data', d => { log += d; process.stdout.write(d); });
    c.stderr.on('data', d => { log += d; process.stderr.write(d); });
    const t = setTimeout(() => c.kill(), 5 * 60 * 1000);
    c.on('close', code => { clearTimeout(t); resolve({ ok: code === 0, code, log }); });
    c.on('error', e => { clearTimeout(t); resolve({ ok: false, code: -1, log: log + e.message }); });
  });
}

async function api(req, res, url) {
  if (url.pathname === '/api/version' && (req.method === 'GET' || req.method === 'HEAD')) {
    try { return send(res, 200, await versionInfo(url.searchParams.has('refresh'))); }
    catch (e) { return send(res, 200, { local: rootVersion(), update: false, error: e.message, canUpdate: false }); }
  }
  if (url.pathname === '/api/update') {
    if (req.method !== 'POST') return send(res, 405, { ok: false, error: 'POST only' }, undefined, { Allow: 'POST' });
    const why = allowedUpdatePost(req);
    if (why) { console.log(`refused POST /api/update: ${why}`); return send(res, 403, { ok: false, error: why }); }
    if (isSource()) return send(res, 403, { ok: false, error: 'this is the MICO source project; it is never updated from the kit' });
    if (updating) return send(res, 409, { ok: false, error: 'an update is already running' });
    req.resume();
    updating = true;
    const from = rootVersion();
    let r;
    try { r = await runUpdate(); } finally { updating = false; }
    cache = null;
    const restart = r.ok && fileHash(__filename) !== SELF_HASH;
    send(res, r.ok ? 200 : 500, { ok: r.ok, from, to: rootVersion(), log: r.log, restart });
    if (restart) setTimeout(restartSelf, 200);
    return;
  }
  return send(res, 404, { error: 'unknown API' });
}

// The updater replaced this file: hand the port over to the new version (same window, same output).
function restartSelf() {
  console.log('tools/serve.js was updated: restarting the server');
  server.close(() => {
    const c = cp.spawn(process.execPath, [__filename, ...argv], { cwd: process.cwd(), stdio: 'inherit', env: process.env });
    c.on('exit', code => process.exit(code || 0));
  });
  if (server.closeAllConnections) server.closeAllConnections();
}

function serveFile(req, res, url) {
  if (req.method !== 'GET' && req.method !== 'HEAD') return send(res, 405, 'Method not allowed', 'text/plain', { Allow: 'GET, HEAD' });
  let rel;
  try { rel = decodeURIComponent(url.pathname); } catch { return send(res, 400, 'Bad request', 'text/plain'); }
  if (rel === '/') return send(res, 302, '', 'text/plain', { Location: '/index.html' });
  if (rel.includes('\0') || rel.includes('\\')) return send(res, 400, 'Bad request', 'text/plain');
  const segs = rel.split('/').filter(Boolean);
  if (segs.some(s => s === '..' || s.startsWith('.'))) return send(res, 404, 'Not found', 'text/plain');
  const abs = path.resolve(ROOT, ...segs);
  if (abs !== ROOT && !abs.startsWith(ROOT + path.sep)) return send(res, 404, 'Not found', 'text/plain');
  fs.stat(abs, (err, st) => {
    if (err || !st.isFile()) return send(res, 404, 'Not found', 'text/plain');
    // the real long path decides (Windows 8.3 names such as GIT~1 are other names for .git)
    let real;
    try { real = path.relative(ROOT_REAL, fs.realpathSync.native(abs)); } catch { return send(res, 404, 'Not found', 'text/plain'); }
    if (!real || path.isAbsolute(real) || real.split(path.sep).some(s => s === '..' || s.startsWith('.')))
      return send(res, 404, 'Not found', 'text/plain');
    const type = TYPES[path.extname(abs).toLowerCase()] || 'application/octet-stream';
    res.writeHead(200, { 'Content-Type': type, 'Content-Length': st.size, 'Cache-Control': 'no-cache', 'X-Content-Type-Options': 'nosniff' });
    if (req.method === 'HEAD') return res.end();
    fs.createReadStream(abs).on('error', () => res.destroy()).pipe(res);
  });
}

const server = http.createServer((req, res) => {
  if (!HOSTS.has(String(req.headers.host || '').toLowerCase())) return send(res, 421, 'Wrong host: open http://127.0.0.1:' + PORT + '/', 'text/plain');
  let url;
  try { url = new URL(req.url, `http://127.0.0.1:${PORT}`); } catch { return send(res, 400, 'Bad request', 'text/plain'); }
  if (url.pathname.startsWith('/api/')) return api(req, res, url).catch(e => send(res, 500, { ok: false, error: e.message }));
  serveFile(req, res, url);
});
server.on('error', e => {
  if (e.code === 'EADDRINUSE') console.error(`Port ${PORT} is already in use: MICO (or another server) is already running. Open http://127.0.0.1:${PORT}/MICO.html`);
  else console.error(e.message);
  process.exit(1);
});
server.listen(PORT, '127.0.0.1', () => {
  console.log(`MICO ${rootVersion() || ''} at http://127.0.0.1:${PORT}/MICO.html  (editor: /index.html). Closing this window stops the console.`);
});
