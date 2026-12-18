// MICO engine updater. Node.js only, no dependencies.
//
//   node tools/update.js            same as --check
//   node tools/update.js --check    is there a newer engine? (offline is fine: it just says so)
//   node tools/update.js --yes      update the engine now (backs up every replaced file)
//   node tools/update.js --rollback undo the last update
//   node tools/update.js --ack      mark the last update as handled (carts re-checked)
//   node tools/update.js --hook     for Claude Code's SessionStart hook (prints JSON only when needed)
//
// What it updates: the engine files listed in mico-version.json (mico.js, asm.js, the MICO app's
// source in native/ and its assets/, the launcher, docs, tools). The app is rebuilt the next time
// MICO.cmd starts it. It never touches your own carts. The example carts (carts/hello.asm,
// carts/starter.asm) are only replaced if you never changed them; otherwise the new version is
// written next to yours as <name>.asm.new.
//
// Where it updates from: https://raw.githubusercontent.com/Yakuzet/mico (the published kit).
// Every downloaded file is checked against the SHA-256 in the manifest before anything is written.
// If this folder is a git clone of that repository, it uses git instead (fast-forward pull), so
// later pulls keep working.
//
// MICO_UPDATE_BASE (testing only) replaces the download base URL, MICO_UPDATE_GIT (testing only)
// is an extra accepted git remote URL.
'use strict';
const fs = require('fs');
const path = require('path');
const crypto = require('crypto');
const cp = require('child_process');

const REPO = 'Yakuzet/mico';
const BRANCH = 'main';
const DEFAULT_BASE = 'https://raw.githubusercontent.com/' + REPO;
const SCHEMA = 1;                       // manifest format this updater understands
const KIT = path.resolve(__dirname, '..');
const MANIFEST = 'mico-version.json';
const BACKUP_DIR = '.mico-backup';
const PENDING = '.mico-update-pending.json';
const SEEN = '.mico-seen.json';         // engine version the last Claude session saw (finds updates done by hand)
const LOCK = '.mico-update.lock';
const MAX_FILE = 8 * 1024 * 1024;

function base() {
  return (process.env.MICO_UPDATE_BASE || DEFAULT_BASE).replace(/\/+$/, '');
}

// ---------------------------------------------------------------- versions

const SEMVER = /^(\d{1,4})\.(\d{1,4})\.(\d{1,4})$/;
function cmpVer(a, b) {
  const x = SEMVER.exec(a), y = SEMVER.exec(b);
  if (!x || !y) throw new Error(`bad version: ${!x ? a : b}`);
  for (let i = 1; i <= 3; i++) if (+x[i] !== +y[i]) return +x[i] < +y[i] ? -1 : 1;
  return 0;
}

// The installed version is whatever mico.js says. Kits from before the updater had no VERSION: 3.0.0.
function localVersion(dir = KIT) {
  let src;
  try { src = fs.readFileSync(path.join(dir, 'mico.js'), 'utf8'); } catch { return null; }
  const m = /\bVERSION\s*=\s*['"](\d+\.\d+\.\d+)['"]/.exec(src);
  return m ? m[1] : '3.0.0';
}

// The owner's source project builds the kit; it must never update itself from the kit.
function isSourceProject(dir = KIT) {
  return fs.existsSync(path.join(dir, 'tools', 'mksdk.js')) || fs.existsSync(path.join(dir, 'sdk', 'CLAUDE.md'));
}

// ---------------------------------------------------------------- hashing

// Text files are hashed with CRLF turned into LF, so a git checkout with autocrlf still matches.
const TEXT = /\.(js|json|html|md|cmd|asm|txt|sh|cs|xaml|csproj|sln|hlsl|ps1)$|(^|\/)\.gitignore$/i;
function hashOf(buf, rel) {
  if (TEXT.test(rel)) buf = Buffer.from(buf.toString('latin1').replace(/\r\n/g, '\n'), 'latin1');
  return crypto.createHash('sha256').update(buf).digest('hex');
}
function hashFile(rel, dir = KIT) {
  try { return hashOf(fs.readFileSync(path.join(dir, rel)), rel); } catch { return null; }
}

// ---------------------------------------------------------------- manifest checks

// A manifest path must be a plain relative path inside the kit, in a place the kit actually uses.
const SEG = /^[A-Za-z0-9_][A-Za-z0-9._-]*$/;
const DOT_FILES = new Set(['.gitignore', '.claude/settings.json', '.claude/launch.json']);
function pathProblem(p, kind) {
  if (typeof p !== 'string' || !p || p.length > 160) return 'not a short string';
  if (p.includes('\\') || p.includes(':') || p.includes('\0') || p.startsWith('/')) return 'absolute or not a plain path';
  const segs = p.split('/');
  if (segs.some(s => s === '' || s === '.' || s === '..')) return 'contains an empty, "." or ".." part';
  if (!DOT_FILES.has(p) && !segs.every(s => SEG.test(s))) return 'has characters or hidden parts that are not allowed';
  const top = segs.length === 1;
  const okPlace = {
    engine: (top && /\.(js|html|md|cmd|ico|json|txt|sh)$/.test(p)) || (segs.length === 2 && segs[0] === 'tools' && /\.js$/.test(p)) || p === '.gitignore' ||
      // the MICO app: its source (built by MICO.cmd, never bin/ or obj/) and what it reads at run time
      (segs[0] === 'native' && segs.length >= 3 && segs.length <= 5 && !segs.some(s => /^(bin|obj)$/i.test(s)) && /\.(cs|xaml|csproj|hlsl|ps1)$/.test(p)) ||
      (segs[0] === 'assets' && segs.length >= 2 && segs.length <= 3 && /\.(json|mp3|md)$/.test(p)),
    generated: p === 'examples.js',
    example: segs.length === 2 && segs[0] === 'carts' && /\.asm$/.test(p),
    config: p === '.claude/settings.json' || p === '.claude/launch.json',
  }[kind];
  if (okPlace === undefined) return `unknown kind "${kind}"`;
  if (!okPlace) return `a "${kind}" file is not allowed there`;
  if (p === MANIFEST || p === PENDING || p === LOCK || p === SEEN) return 'reserved name';
  const abs = path.resolve(KIT, p);
  if (!abs.startsWith(KIT + path.sep)) return 'outside the kit';
  return null;
}

function validateManifest(m) {
  if (!m || typeof m !== 'object') throw new Error('manifest is not an object');
  if (!SEMVER.test(m.version)) throw new Error('manifest has no valid version');
  if (!Array.isArray(m.files) || !m.files.length) throw new Error('manifest lists no files');
  const seen = new Set();
  for (const f of m.files) {
    const why = pathProblem(f && f.path, f && f.kind);
    if (why) throw new Error(`manifest rejected: "${f && f.path}" ${why}`);
    if (seen.has(f.path.toLowerCase())) throw new Error(`manifest rejected: "${f.path}" listed twice`);
    seen.add(f.path.toLowerCase());
    if (f.kind !== 'generated' && !/^[0-9a-f]{64}$/.test(f.sha256)) throw new Error(`manifest rejected: "${f.path}" has no sha256`);
    if (f.old && (!Array.isArray(f.old) || !f.old.every(h => /^[0-9a-f]{64}$/.test(h)))) throw new Error(`manifest rejected: "${f.path}" has bad old hashes`);
  }
  for (const k of ['mico.js', 'tools/update.js']) if (!seen.has(k)) throw new Error(`manifest rejected: ${k} is missing`);
  if (m.ref !== undefined && (!/^[A-Za-z0-9._\/-]{1,80}$/.test(m.ref) || m.ref.split('/').some(s => !s || s === '.' || s === '..'))) throw new Error('manifest rejected: bad ref');
  return m;
}

function readLocalManifest(dir = KIT) {
  try { return JSON.parse(fs.readFileSync(path.join(dir, MANIFEST), 'utf8')); } catch { return null; }
}

// ---------------------------------------------------------------- network

function fetchBuf(url, timeoutMs = 15000, redirects = 3) {
  return new Promise((resolve, reject) => {
    let mod;
    if (url.startsWith('https://')) mod = require('https');
    else if (url.startsWith('http://') && process.env.MICO_UPDATE_BASE) mod = require('http');
    else return reject(new Error('refusing non-https URL ' + url));
    const req = mod.get(url, { headers: { 'User-Agent': 'mico-updater', 'Cache-Control': 'no-cache' } }, res => {
      if ([301, 302, 307, 308].includes(res.statusCode) && res.headers.location && redirects > 0) {
        res.resume();
        return resolve(fetchBuf(new URL(res.headers.location, url).href, timeoutMs, redirects - 1));
      }
      if (res.statusCode !== 200) { res.resume(); const e = new Error(`HTTP ${res.statusCode} for ${url}`); e.status = res.statusCode; return reject(e); }
      const parts = []; let n = 0;
      res.on('data', d => { n += d.length; if (n > MAX_FILE) { req.destroy(new Error('file too large: ' + url)); } else parts.push(d); });
      res.on('end', () => resolve(Buffer.concat(parts)));
      res.on('error', reject);
    });
    req.setTimeout(timeoutMs, () => req.destroy(new Error('timed out: ' + url)));
    req.on('error', reject);
  });
}

async function fetchManifest(timeoutMs) {
  const buf = await fetchBuf(`${base()}/${BRANCH}/${MANIFEST}`, timeoutMs);
  let m;
  try { m = JSON.parse(buf.toString('utf8')); } catch { throw new Error('the published manifest is not valid JSON'); }
  return validateManifest(m);
}

// Files come from the release tag named in the manifest (immutable); the branch is the fallback
// for a tag that was not pushed. Either way the hash must match.
async function fetchFile(m, f) {
  const refs = [...new Set([m.ref || 'v' + m.version, BRANCH])];
  let last;
  for (const ref of refs) {
    try {
      const buf = await fetchBuf(`${base()}/${ref}/${f.path}`);
      const h = hashOf(buf, f.path);
      if (h === f.sha256) return buf;
      last = new Error(`${f.path}: SHA-256 mismatch (got ${h.slice(0, 12)}…, manifest says ${f.sha256.slice(0, 12)}…)`);
    } catch (e) { last = e; }
  }
  throw last;
}

// ---------------------------------------------------------------- summaries

function newerNotes(m, from) {
  return (m.notes || []).filter(n => SEMVER.test(n.version) && cmpVer(n.version, from) > 0 && cmpVer(n.version, m.version) <= 0)
    .sort((a, b) => cmpVer(b.version, a.version));
}
function crossedMigrations(m, from) {
  return (m.migrations || []).filter(x => SEMVER.test(x.to) && cmpVer(x.to, from) > 0 && cmpVer(x.to, m.version) <= 0)
    .sort((a, b) => cmpVer(a.to, b.to));
}
// Update levels: X.0.0 is a major update, X.Y.0 a normal update, X.Y.Z a patch.
function levelOf(v) { const p = String(v).split('.').map(Number); return p[2] ? 'patch' : p[1] ? 'normal update' : 'major update'; }
function levelBetween(from, to) {
  const a = String(from).split('.').map(Number), b = String(to).split('.').map(Number);
  return a[0] !== b[0] ? 'major update' : a[1] !== b[1] ? 'normal update' : 'patch';
}
function indent(text, pad = '    ') { return String(text).trim().split(/\r?\n/).map(l => pad + l).join('\n'); }

async function status(timeoutMs = 10000) {
  noticeManualUpdate();
  const local = localVersion();
  const out = { local, latest: null, update: false, notes: [], migrations: [], breaking: false, error: null, source: isSourceProject() };
  try {
    const m = await fetchManifest(timeoutMs);
    out.latest = m.version; out.date = m.date;
    if (local && cmpVer(m.version, local) > 0 && !out.source) {
      out.update = true;
      out.notes = newerNotes(m, local);
      out.migrations = crossedMigrations(m, local);
      out.breaking = out.notes.some(n => n.breaking) || out.migrations.length > 0;
    }
  } catch (e) { out.error = e.message; }
  out.pending = readPending();
  return out;
}

function describe(s) {
  const lines = [];
  if (s.source) lines.push(`This is the MICO source project (engine ${s.local}); it is never updated from the kit.`);
  else if (!s.local) lines.push('No mico.js here: run this from a MICO kit.');
  else if (s.error) lines.push(`MICO ${s.local} installed. Could not check for updates (${s.error}). That is fine offline.`);
  else if (!s.update) lines.push(`MICO ${s.local} is up to date (latest published: ${s.latest}).`);
  else {
    lines.push(`MICO ${s.latest} is available: ${levelBetween(s.local, s.latest)} (${s.date || 'new'}); you have ${s.local}.`);
    for (const n of s.notes) lines.push(`  ${n.version}${n.date ? ' (' + n.date + ')' : ''}  [${levelOf(n.version).toUpperCase()}]${n.breaking ? ' [BREAKING]' : ''}\n${indent(n.text)}`);
    for (const x of s.migrations) lines.push(`  Migration to ${x.to}:\n${indent(x.text)}`);
    lines.push('Update with:  node tools/update.js --yes   (replaced files are backed up, your carts are not touched)');
  }
  if (s.pending) lines.push(pendingText(s.pending));
  return lines.join('\n');
}

// ---------------------------------------------------------------- pending note (for Claude)

function markSeen(v = localVersion()) {
  try { if (v) fs.writeFileSync(path.join(KIT, SEEN), JSON.stringify({ version: v }) + '\n'); } catch {}
}
// The engine changed without this updater (git pull, a new zip copied over): leave the same note
// the updater leaves, so Claude still re-checks the carts and applies the migration notes.
function noticeManualUpdate() {
  if (isSourceProject()) return;
  const local = localVersion();
  if (!local) return;
  let seen = null;
  try { seen = JSON.parse(fs.readFileSync(path.join(KIT, SEEN), 'utf8')).version; } catch {}
  if (seen && SEMVER.test(seen) && cmpVer(local, seen) > 0 && !readPending()) {
    const m = readLocalManifest() || {};
    const notes = SEMVER.test(m.version || '') ? newerNotes(m, seen) : [];
    const migrations = SEMVER.test(m.version || '') ? crossedMigrations(m, seen) : [];
    try {
      fs.writeFileSync(path.join(KIT, PENDING), JSON.stringify({ from: seen, to: local, date: new Date().toISOString().slice(0, 10),
        via: 'outside the updater (git pull or a new copy of the kit)', breaking: notes.some(n => n.breaking) || migrations.length > 0,
        migrations, newFiles: [], localEdits: [] }, null, 1));
    } catch {}
  }
  if (seen !== local) markSeen(local);
}

function readPending() {
  try { return JSON.parse(fs.readFileSync(path.join(KIT, PENDING), 'utf8')); } catch { return null; }
}
function pendingText(p) {
  let t = `The MICO engine was updated from ${p.from} to ${p.to} on ${p.date} (via ${p.via}); the carts have not been re-checked since.`;
  if (p.migrations && p.migrations.length) t += '\nMigration notes:\n' + p.migrations.map(x => `  to ${x.to}:\n${indent(x.text)}`).join('\n');
  if (p.newFiles && p.newFiles.length) t += `\nNew versions written next to changed example carts: ${p.newFiles.join(', ')}`;
  if (p.localEdits && p.localEdits.length) t += `\nHand edits to engine files were replaced (copies in ${BACKUP_DIR}/): ${p.localEdits.join(', ')}`;
  t += '\nWhen the carts are checked: node tools/update.js --ack';
  return t;
}

// ---------------------------------------------------------------- small fs helpers

function writeAtomic(abs, buf) {
  fs.mkdirSync(path.dirname(abs), { recursive: true });
  const tmp = `${abs}.mico-tmp-${process.pid}`;
  const fd = fs.openSync(tmp, 'w');
  try { fs.writeSync(fd, buf); fs.fsyncSync(fd); } finally { fs.closeSync(fd); }
  try { fs.renameSync(tmp, abs); }
  catch (e) {                           // Windows: a reader may briefly hold the target open
    for (let i = 0; i < 20; i++) {
      cp.spawnSync(process.execPath, ['-e', 'setTimeout(()=>{},100)']);
      try { fs.renameSync(tmp, abs); return; } catch {}
    }
    fs.rmSync(tmp, { force: true });
    throw e;
  }
}

function lock() {
  const p = path.join(KIT, LOCK);
  try {
    const st = fs.statSync(p);
    if (Date.now() - st.mtimeMs > 10 * 60 * 1000) fs.rmSync(p, { force: true });
  } catch {}
  try { fs.writeFileSync(p, String(process.pid), { flag: 'wx' }); }
  catch { throw new Error(`another update is running (remove ${LOCK} if that is not true)`); }
  return () => fs.rmSync(p, { force: true });
}

function newBackupDir(from) {
  const root = path.join(KIT, BACKUP_DIR);
  let name = from, i = 2;
  while (fs.existsSync(path.join(root, name))) name = `${from}-${i++}`;
  fs.mkdirSync(path.join(root, name), { recursive: true });
  return name;
}
function saveRecord(name, rec) {
  fs.writeFileSync(path.join(KIT, BACKUP_DIR, name, 'record.json'), JSON.stringify(rec, null, 1));
  fs.writeFileSync(path.join(KIT, BACKUP_DIR, 'last.json'), JSON.stringify({ dir: name }, null, 1));
}
// The rollback point before this update (kept in the record, so a failed update can hand it back).
function lastBackup() {
  try { const d = JSON.parse(fs.readFileSync(path.join(KIT, BACKUP_DIR, 'last.json'), 'utf8')).dir; return SEG.test(d) ? d : null; }
  catch { return null; }
}
// A failed update whose files were all put back: forget it, so --rollback still undoes the previous
// (real) update, and no empty backup folders pile up.
function forgetBackup(name, prevLast) {
  const root = path.join(KIT, BACKUP_DIR);
  if (prevLast && fs.existsSync(path.join(root, prevLast))) fs.writeFileSync(path.join(root, 'last.json'), JSON.stringify({ dir: prevLast }, null, 1));
  else fs.rmSync(path.join(root, 'last.json'), { force: true });
  fs.rmSync(path.join(root, name), { recursive: true, force: true });
}

function git(args, opts = {}) {
  const r = cp.spawnSync('git', args, { cwd: KIT, encoding: 'utf8', timeout: opts.timeout || 60000, maxBuffer: 32 << 20 });
  if (opts.check !== false && r.status !== 0) {
    const e = new Error(`git ${args.join(' ')} failed: ${(r.stderr || r.stdout || (r.error && r.error.message) || '').trim()}`);
    e.result = r; throw e;
  }
  return r;
}
function gitBuf(args) {
  const r = cp.spawnSync('git', args, { cwd: KIT, timeout: 60000, maxBuffer: 32 << 20 });
  return r.status === 0 ? r.stdout : null;
}

function regenerateExamples(log) {
  if (!fs.existsSync(path.join(KIT, 'tools', 'build.js'))) return;
  const r = cp.spawnSync(process.execPath, [path.join(KIT, 'tools', 'build.js')], { cwd: KIT, encoding: 'utf8' });
  log(r.status === 0 ? `  rebuilt examples.js (${(r.stdout || '').trim().replace(/^examples\.js:\s*/, 'carts: ')})` : `  WARNING: tools/build.js failed: ${(r.stderr || '').trim()}`);
  // git clone: if it came out identical to the committed file, refresh git's index entry, otherwise
  // (with core.autocrlf the checkout had another size) git keeps showing it as modified
  if (fs.existsSync(path.join(KIT, '.git')) && gitMode()) {
    const head = gitBuf(['show', 'HEAD:examples.js']), now = fs.readFileSync(path.join(KIT, 'examples.js'));
    if (head && hashOf(head, 'examples.js') === hashOf(now, 'examples.js')) git(['add', '--', 'examples.js'], { check: false });
  }
}

// ---------------------------------------------------------------- git mode

// A git clone of the published kit is updated with git: writing files into it would leave the
// working tree dirty and block every later "git pull".
function gitMode() {
  if (!fs.existsSync(path.join(KIT, '.git'))) return null;
  const r = cp.spawnSync('git', ['remote', 'get-url', 'origin'], { cwd: KIT, encoding: 'utf8' });
  if (r.error || r.status !== 0) return null;
  const top = cp.spawnSync('git', ['rev-parse', '--show-toplevel'], { cwd: KIT, encoding: 'utf8' });
  const same = (a, b) => { try { a = fs.realpathSync.native(a); b = fs.realpathSync.native(b); } catch { return false; }
    return process.platform === 'win32' ? a.toLowerCase() === b.toLowerCase() : a === b; };
  if (top.status !== 0 || !same(path.resolve(top.stdout.trim()), KIT)) return null;
  const url = r.stdout.trim();
  const ok = /github\.com[/:]Yakuzet\/mico(\.git)?\/?$/i.test(url) || (process.env.MICO_UPDATE_GIT && url === process.env.MICO_UPDATE_GIT);
  return ok ? url : null;
}

// Puts aside the user's versions of the paths git is about to change (and only those), so the
// fast-forward can happen. They are given back afterwards by restoreLocal.
function stashLocal(fromRef, toRef, kinds) {
  const changing = new Set(git(['diff', '--name-only', '-z', '--no-renames', fromRef, toRef]).stdout.split('\0').filter(Boolean));
  const st = git(['status', '--porcelain=v1', '-z', '--no-renames', '--untracked-files=all']).stdout.split('\0').filter(Boolean);
  const saved = [], edits = [];
  for (const e of st) {
    const code = e.slice(0, 2), p = e.slice(3);
    if (!changing.has(p)) continue;                               // git will not touch it: leave it alone
    const abs = path.join(KIT, p);
    const buf = fs.existsSync(abs) ? fs.readFileSync(abs) : null;
    const kind = kinds.get(p) || (p.startsWith('carts/') ? 'example' : 'engine');
    const untracked = code === '??';
    saved.push({ path: p, buf, kind, untracked });
    if (untracked) fs.rmSync(abs, { force: true });
    else git(['checkout', fromRef, '--', p]);
    if (kind === 'engine' && p !== 'examples.js' && buf) {
      const target = gitBuf(['show', `${toRef}:${p}`]);
      if (!target || hashOf(target, p) !== hashOf(buf, p)) edits.push(p);
    }
  }
  return { saved, edits };
}

// After a failed merge: everything exactly as it was.
function putBack(saved) {
  for (const s of saved) {
    const abs = path.join(KIT, s.path);
    if (s.buf) writeAtomic(abs, s.buf); else fs.rmSync(abs, { force: true });
  }
}

function restoreLocal(saved, oldHead, log, newFiles) {
  for (const s of saved) {
    const abs = path.join(KIT, s.path);
    if (s.path === 'examples.js') continue;                        // regenerated afterwards
    if (s.kind === 'engine') continue;                              // engine: hand edits stay in the backup
    if (!s.buf) {                                                   // user deleted it: keep it deleted
      if (fs.existsSync(abs)) fs.rmSync(abs);
      continue;
    }
    const now = fs.existsSync(abs) ? fs.readFileSync(abs) : null;
    const before = s.untracked ? null : gitBuf(['show', `${oldHead}:${s.path}`]);
    const upstreamChanged = now && (!before || hashOf(before, s.path) !== hashOf(now, s.path));
    if (now && hashOf(now, s.path) === hashOf(s.buf, s.path)) continue;
    if (upstreamChanged) { writeAtomic(abs + '.new', now); newFiles.push(s.path + '.new'); log(`  ${s.path}: you changed it, the new version is in ${s.path}.new`); }
    writeAtomic(abs, s.buf);
  }
}

async function applyGit(m, from, url, log) {
  if (fs.existsSync(path.join(KIT, '.git', 'MERGE_HEAD')) || fs.existsSync(path.join(KIT, '.git', 'rebase-merge')) || fs.existsSync(path.join(KIT, '.git', 'rebase-apply')))
    throw new Error('a git merge or rebase is in progress in this folder; finish it first');
  log(`Git clone of ${url}: updating with git (a fast-forward), so later "git pull" keeps working.`);
  const head0 = git(['rev-parse', 'HEAD']).stdout.trim();
  git(['fetch', '--quiet', 'origin', BRANCH], { timeout: 120000 });
  const remote = git(['rev-parse', 'FETCH_HEAD']).stdout.trim();
  const kinds = new Map(m.files.map(f => [f.path, f.kind]));
  const prevLast = lastBackup();
  const dir = newBackupDir(from);
  const rec = { from, to: m.version, mode: 'git', head0, prevLast, date: new Date().toISOString(), files: [], created: [] };
  saveRecord(dir, rec);
  let saved = [], edits = [];
  try {
    ({ saved, edits } = stashLocal(head0, remote, kinds));
    for (const s of saved) if (s.buf) {                            // keep a copy of everything we put aside
      const b = path.join(KIT, BACKUP_DIR, dir, 'local', s.path);
      fs.mkdirSync(path.dirname(b), { recursive: true }); fs.writeFileSync(b, s.buf);
    }
  } catch (e) { putBack(saved); forgetBackup(dir, prevLast); throw e; }
  const newFiles = [];
  try {
    const anc = git(['merge-base', '--is-ancestor', head0, remote], { check: false }).status === 0;
    if (anc) git(['merge', '--ff-only', '--quiet', remote]);
    else if (git(['merge-base', '--is-ancestor', remote, head0], { check: false }).status === 0) log('  already contains the published version');
    else {
      log('  your clone has its own commits: merging the published version into it');
      const r = git(['merge', '--no-edit', '--quiet', remote], { check: false });
      if (r.status !== 0) { git(['merge', '--abort'], { check: false }); throw new Error('the merge has conflicts, nothing was changed (' + (r.stdout + r.stderr).trim().split(/\r?\n/).pop() + '). Your clone has its own commits to files the update changes: merge with "git pull" and resolve the conflicts, or update the files directly with  node tools/update.js --yes --no-git'); }
    }
  } catch (e) { putBack(saved); forgetBackup(dir, prevLast); throw e; }
  restoreLocal(saved, head0, log, newFiles);
  rec.head1 = git(['rev-parse', 'HEAD']).stdout.trim();
  saveRecord(dir, rec);
  const changed = git(['diff', '--name-only', head0, rec.head1]).stdout.split(/\r?\n/).filter(Boolean);
  for (const p of changed) log(`  updated ${p}`);
  // the pulled manifest describes the files we have now: check them
  const now = readLocalManifest();
  if (now) for (const f of now.files) {
    if (f.kind !== 'engine') continue;
    const h = hashFile(f.path);
    if (h !== f.sha256) log(`  WARNING: ${f.path} does not match the published hash`);
  }
  return { newFiles, localEdits: edits, backup: dir };
}

// ---------------------------------------------------------------- file mode (zip copies)

async function applyFiles(m, from, log, stage) {
  const old = readLocalManifest();
  const oldHash = new Map(old && Array.isArray(old.files) ? old.files.map(f => [f.path, f.sha256]) : []);
  if (stage.backup && !SEG.test(stage.backup)) throw new Error('bad --backup');
  const prevLast = stage.backup ? null : lastBackup();
  const dir = stage.backup || newBackupDir(from);
  const recPath = path.join(KIT, BACKUP_DIR, dir, 'record.json');
  const rec = fs.existsSync(recPath) ? JSON.parse(fs.readFileSync(recPath, 'utf8'))
    : { from, to: m.version, mode: 'files', prevLast, date: new Date().toISOString(), files: [], created: [] };
  const backup = rel => {
    const src = path.join(KIT, rel);
    if (!fs.existsSync(src)) { if (!rec.created.includes(rel)) rec.created.push(rel); return; }
    const dst = path.join(KIT, BACKUP_DIR, dir, 'files', rel);
    if (fs.existsSync(dst)) return;
    fs.mkdirSync(path.dirname(dst), { recursive: true });
    fs.copyFileSync(src, dst);
    rec.files.push(rel);
  };
  // Anything that goes wrong from here on: put every replaced file back (the updater too, when the
  // first stage already replaced it), hand back the previous rollback point, and drop this backup.
  const fail = e => {
    log(`  FAILED (${e.message}); putting the old files back`);
    try { restoreRecord(dir, rec, () => {}, true); forgetBackup(dir, rec.prevLast); }
    catch (e2) { log(`  could not put everything back (${e2.message}): run  node tools/update.js --rollback`); }
    throw e;
  };

  try {
    // 1. the updater updates itself first, then the new one does the rest
    const self = m.files.find(f => f.path === 'tools/update.js');
    if (!stage.stage2 && hashFile(self.path) !== self.sha256) {
      const buf = await fetchFile(m, self);
      backup(self.path); saveRecord(dir, rec);
      writeAtomic(path.join(KIT, self.path), buf);
      log('  updated tools/update.js (the updater itself), continuing with the new one');
      return { reexec: dir };
    }

    // 2. plan
    const plan = [], newFiles = [], edits = [], skipped = [];
    for (const f of m.files) {
      if (f.kind === 'generated') continue;
      const have = hashFile(f.path);
      if (have === f.sha256) continue;
      const known = new Set([...(f.old || []), oldHash.get(f.path)].filter(Boolean));   // versions we shipped
      if (f.kind === 'engine') {
        // a file we never shipped in this form: a hand edit, or the user's own file with that name
        if (have && !known.has(have) && (known.size || old)) edits.push(f.path);
        plan.push({ f, to: f.path });
        continue;
      }
      // example carts and Claude settings: replace only what the user never changed
      if (!have) {
        if (f.kind === 'example' && oldHash.has(f.path)) { skipped.push(f.path); continue; }   // the user deleted it
        plan.push({ f, to: f.path });
        continue;
      }
      const upstreamSame = oldHash.has(f.path) ? oldHash.get(f.path) === f.sha256 : !(f.old || []).length;
      if (known.has(have)) plan.push({ f, to: f.path });
      else if (upstreamSame) continue;                              // the user changed it, we did not: nothing to offer
      else if (hashFile(f.path + '.new') !== f.sha256) { plan.push({ f, to: f.path + '.new' }); newFiles.push(f.path + '.new'); }
    }
    // engine files the new version dropped (only if they are still exactly what we shipped)
    const nowPaths = new Set(m.files.map(f => f.path));
    const removed = old && Array.isArray(old.files) ? old.files.filter(f => f.kind === 'engine' && !nowPaths.has(f.path) &&
      !pathProblem(f.path, 'engine') && hashFile(f.path) === f.sha256) : [];

    // 3. download and verify everything before touching anything
    for (const p of plan) { log(`  downloading ${p.f.path}`); p.buf = await fetchFile(m, p.f); }

    // 4. write: mico.js last, so an interrupted update still reports the old version and can rerun
    plan.sort((a, b) => (a.to === 'mico.js') - (b.to === 'mico.js'));
    for (const p of plan) {
      backup(p.to); saveRecord(dir, rec);
      writeAtomic(path.join(KIT, p.to), p.buf);
      log(`  ${p.to === p.f.path ? 'updated' : 'wrote'} ${p.to}`);
    }
    for (const f of removed) {
      backup(f.path); saveRecord(dir, rec);
      fs.rmSync(path.join(KIT, f.path));
      log(`  removed ${f.path} (no longer part of MICO, kept in the backup)`);
    }
    // the generated examples.js of the browser kits (before the app): gone once nothing lists it
    if (old && Array.isArray(old.files) && old.files.some(f => f.path === 'examples.js') && !nowPaths.has('examples.js') && fs.existsSync(path.join(KIT, 'examples.js'))) {
      fs.rmSync(path.join(KIT, 'examples.js'));
      log('  removed examples.js (the MICO app reads carts/ itself)');
    }
    backup(MANIFEST); saveRecord(dir, rec);
    writeAtomic(path.join(KIT, MANIFEST), Buffer.from(JSON.stringify(m, null, 1) + '\n'));
    for (const s of skipped) log(`  ${s}: you deleted it, left it deleted`);
    for (const n of newFiles) log(`  ${n.replace(/\.new$/, '')}: you changed it, the new version is in ${n}`);
    return { newFiles, localEdits: edits, backup: dir };
  } catch (e) { return fail(e); }
}

function isOurPath(rel) {
  if (rel === MANIFEST) return true;
  const base = rel.replace(/\.new$/, '');
  return ['engine', 'generated', 'example', 'config'].some(k => !pathProblem(base, k));
}
// all = true (a failed update): also remove the .new files it wrote
function restoreRecord(dir, rec, log, all = false) {
  for (const rel of rec.files) {
    if (!isOurPath(rel)) continue;
    const src = path.join(KIT, BACKUP_DIR, dir, 'files', rel);
    if (!fs.existsSync(src)) continue;
    const buf = fs.readFileSync(src), dst = path.join(KIT, rel);
    if (fs.existsSync(dst) && fs.readFileSync(dst).equals(buf)) continue;   // never replaced (or already back)
    writeAtomic(dst, buf); log(`  restored ${rel}`);
  }
  for (const rel of rec.created) {
    if (!isOurPath(rel) || (rel.endsWith('.new') && !all)) continue;   // .new files: the user may want them
    fs.rmSync(path.join(KIT, rel), { force: true }); log(`  removed ${rel}`);
  }
}

// ---------------------------------------------------------------- commands

async function apply(opts, log = console.log) {
  if (isSourceProject()) throw new Error('this is the MICO source project; it is never updated from the kit');
  const from = localVersion();
  if (!from) throw new Error('no mico.js here: run this from a MICO kit');
  const unlock = opts.stage2 ? () => {} : lock();
  try {
    const m = await fetchManifest(20000);
    if (cmpVer(m.version, from) <= 0 && !opts.force) {
      log(`MICO ${from} is up to date (latest published: ${m.version}).`);
      return { updated: false, from, to: from };
    }
    if (!opts.stage2) log(`Updating MICO ${from} -> ${m.version}`);
    const url = opts.files ? null : gitMode();
    let r;
    if (url) r = await applyGit(m, from, url, log);
    else {
      if (fs.existsSync(path.join(KIT, '.git')) && !opts.stage2) log('  (git folder that is not a clone of the published kit: updating files directly)');
      r = await applyFiles(m, from, log, opts);
      if (r.reexec) {                   // the lock stays ours; the second stage does not take it
        const args = process.argv.slice(2).filter(a => a !== '--stage2' && !a.startsWith('--backup='));
        const c = cp.spawnSync(process.execPath, [__filename, ...args, '--stage2', '--backup=' + r.reexec, '--from=' + from], { cwd: KIT, stdio: 'inherit', env: process.env });
        return { updated: c.status === 0, from, to: m.version, exitCode: c.status, reexec: true };
      }
    }
    regenerateExamples(log);
    const realFrom = opts.from || from;
    const to = localVersion();
    const notes = newerNotes(m, realFrom), migrations = crossedMigrations(m, realFrom);
    const pending = { from: realFrom, to, date: new Date().toISOString().slice(0, 10), via: opts.via || 'command line',
      breaking: notes.some(n => n.breaking) || migrations.length > 0, migrations, newFiles: r.newFiles, localEdits: r.localEdits };
    fs.writeFileSync(path.join(KIT, PENDING), JSON.stringify(pending, null, 1));
    markSeen(to);
    log(`\nMICO updated (${levelBetween(realFrom, to)}): ${realFrom} -> ${to}. Backup: ${BACKUP_DIR}/${r.backup}/ (undo with: node tools/update.js --rollback)`);
    if (r.localEdits.length) log(`Hand edits to engine files were replaced (copies in the backup): ${r.localEdits.join(', ')}`);
    if (notes.length) log('\nWhat changed:\n' + notes.map(n => `  ${n.version}  [${levelOf(n.version).toUpperCase()}]${n.breaking ? ' [BREAKING]' : ''}\n${indent(n.text)}`).join('\n'));
    if (migrations.length) log('\nMigration notes (check your carts):\n' + migrations.map(x => `  to ${x.to}:\n${indent(x.text)}`).join('\n'));
    log('\nNext: re-check every cart with  node tools/check.js carts/<name>.asm  and then run  node tools/update.js --ack');
    return { updated: true, from: realFrom, to, ...r, breaking: pending.breaking };
  } finally { unlock(); }
}

function rollback(log = console.log) {
  if (isSourceProject()) throw new Error('this is the MICO source project; nothing to roll back');
  let last;
  try { last = JSON.parse(fs.readFileSync(path.join(KIT, BACKUP_DIR, 'last.json'), 'utf8')); } catch { throw new Error('no update to roll back'); }
  if (!last.dir || !SEG.test(last.dir)) throw new Error('backup record is damaged');
  const dir = last.dir, rec = JSON.parse(fs.readFileSync(path.join(KIT, BACKUP_DIR, dir, 'record.json'), 'utf8'));
  const unlock = lock();
  try {
    log(`Rolling back MICO ${rec.to} -> ${rec.from}`);
    if (rec.mode === 'git') {
      if (!SEMVER.test(rec.from) || !/^[0-9a-f]{40,64}$/.test(rec.head0)) throw new Error('backup record is damaged');
      const head = git(['rev-parse', 'HEAD']).stdout.trim();
      const kinds = new Map((readLocalManifest() || { files: [] }).files.map(f => [f.path, f.kind]));
      const { saved } = stashLocal(head, rec.head0, kinds);
      try { git(['reset', '--keep', '--quiet', rec.head0]); } catch (e) { putBack(saved); throw e; }
      restoreLocal(saved, head, log, []);
      log(`  git: back at ${rec.head0.slice(0, 10)} (the next update will fast-forward again)`);
    } else restoreRecord(dir, rec, log);
    regenerateExamples(log);
    fs.renameSync(path.join(KIT, BACKUP_DIR, 'last.json'), path.join(KIT, BACKUP_DIR, dir, 'rolled-back.json'));
    fs.rmSync(path.join(KIT, PENDING), { force: true });
    markSeen();
    log(`MICO is ${localVersion()} again.`);
  } finally { unlock(); }
}

async function hook() {
  // Claude Code SessionStart hook: prints context JSON only when there is something to say.
  // Never fails the session: every error ends in a silent exit 0, and it gives up after ~4 s.
  const kill = setTimeout(() => process.exit(0), 4000);
  try {
    const s = await status(3500);
    const parts = [];
    if (s.update) {
      parts.push(`MICO engine update available: installed ${s.local}, latest ${s.latest}${s.date ? ' (' + s.date + ')' : ''}.` +
        (s.breaking ? ' It contains breaking changes for carts.' : ''));
      for (const n of s.notes) parts.push(`Changes in ${n.version}${n.breaking ? ' [BREAKING]' : ''}:\n${indent(n.text, '  ')}`);
      for (const x of s.migrations) parts.push(`Migration notes for ${x.to}:\n${indent(x.text, '  ')}`);
      parts.push('CLAUDE.md, section "Engine updates", describes the procedure: `node tools/update.js --yes` applies it (replaced files are backed up in .mico-backup/, carts are not touched), then every cart in carts/ is re-checked with tools/check.js.');
    }
    if (s.pending) parts.push(pendingText(s.pending) + '\n(CLAUDE.md, section "Engine updates", describes what to do after an update.)');
    if (parts.length) {
      let text = parts.join('\n\n');
      if (text.length > 9000) text = text.slice(0, 9000) + '\n… (run node tools/update.js --check for the rest)';
      // exit only once the JSON is flushed (stdout pipes are asynchronous on some systems)
      return process.stdout.write(JSON.stringify({ hookSpecificOutput: { hookEventName: 'SessionStart', additionalContext: text } }) + '\n',
        () => { clearTimeout(kill); process.exit(0); });
    }
  } catch {}
  clearTimeout(kill);
  process.exit(0);
}

async function main() {
  const a = process.argv.slice(2);
  const has = f => a.includes(f);
  const val = k => { const x = a.find(s => s.startsWith(k + '=')); return x ? x.slice(k.length + 1) : undefined; };
  if (process.env.MICO_UPDATE_BASE && !has('--hook')) console.error(`(testing: downloads come from ${base()})`);
  if (has('--help') || has('-h')) { console.log(fs.readFileSync(__filename, 'utf8').split('\n').slice(0, 21).map(l => l.replace(/^\/\/ ?/, '')).join('\n')); return; }
  if (has('--hook')) return hook();
  try {
    if (has('--rollback')) return rollback();
    if (has('--ack')) { fs.rmSync(path.join(KIT, PENDING), { force: true }); console.log('OK: update marked as handled.'); return; }
    if (has('--yes') || has('--apply')) {
      const r = await apply({ force: has('--force'), files: has('--no-git'), stage2: has('--stage2'), backup: val('--backup'), from: val('--from'), via: val('--via') });
      if (r.reexec && r.exitCode !== 0) process.exitCode = r.exitCode || 1;
      return;
    }
    const s = await status();
    if (has('--json')) console.log(JSON.stringify(s, null, 1)); else console.log(describe(s));
  } catch (e) {
    console.error('Update failed: ' + e.message + '\nNothing else was changed. Your carts are untouched.');
    process.exitCode = 1;
  }
}

module.exports = { status, describe, apply, rollback, localVersion, isSourceProject, cmpVer, hashOf, pathProblem, validateManifest, readPending, KIT };
if (require.main === module) main();
