// MICO update banner: shows the engine version next to the title and, when a newer MICO is
// published, a slim bar at the top of the page: "MICO vX available (you have vY) - What's new - Update".
// With the MICO server (tools/serve.js) the Update button installs it in one press; otherwise it
// explains the one-time step. Asks /api/version first, then the published manifest on GitHub.
// Release notes: after an update (by the button, the terminal or Claude) a "What's new" window shows
// the notes of every version since the one this browser last ran, and Settings gets an "Updates"
// section with the notes of every release. The notes come from the local CHANGELOG.md (the kit's
// root, or sdk/ in the publisher's project), or from the published manifest when that can't be read.
(function () {
  'use strict';
  const MANIFEST_URL = 'https://raw.githubusercontent.com/Yakuzet/mico/main/mico-version.json';
  const DISMISS_KEY = 'mico.update.dismissed';
  const DONE_KEY = 'mico.update.done';
  const SEEN_KEY = 'mico.update.seen';            // the version this browser last ran
  const local = (window.MICOHW && MICOHW.VERSION) || '3.0.0';

  const cmp = (a, b) => {
    const x = String(a).split('.').map(Number), y = String(b).split('.').map(Number);
    for (let i = 0; i < 3; i++) if ((x[i] || 0) !== (y[i] || 0)) return (x[i] || 0) < (y[i] || 0) ? -1 : 1;
    return 0;
  };
  const el = (tag, props = {}, ...kids) => {
    const e = Object.assign(document.createElement(tag), props);
    for (const k of kids) e.append(k);
    return e;
  };

  // ---------- release notes: CHANGELOG.md -> [{ version, date, breaking, text }], newest first ----------
  function parseLog(log) {
    const out = [];
    for (const part of String(log).replace(/\r\n/g, '\n').split(/^## /m).slice(1)) {
      const m = /^(\d+\.\d+\.\d+)(?:\s*[-\u2013\u2014]\s*(\d{4}-\d{2}-\d{2}))?[^\n]*\n([\s\S]*)$/.exec(part);
      if (!m) continue;
      const body = m[3].replace(/^### Migration[^\n]*\n[\s\S]*?(?=^### |(?![\s\S]))/m, '');   // migration notes are for Claude
      out.push({ version: m[1], date: m[2] || null, breaking: /^### Breaking/m.test(m[3]), text: body.replace(/^### Breaking[^\n]*\n+/m, 'Breaking:\n').trim() });
    }
    return out;
  }
  let notesCache = null;
  function loadNotes() {
    if (notesCache) return notesCache;
    return notesCache = (async () => {
      for (const u of ['CHANGELOG.md', 'sdk/CHANGELOG.md']) {
        try {
          const r = await fetch(u + '?t=' + Date.now(), { cache: 'no-store' });
          if (r.ok) { const n = parseLog(await r.text()); if (n.length) return n; }
        } catch {}
      }
      try {                                 // opened as a file, or no CHANGELOG.md: the published notes
        const r = await fetch(MANIFEST_URL, { cache: 'no-store' });
        if (r.ok) { const m = await r.json(); return (m.notes || []).slice().sort((a, b) => cmp(b.version, a.version)); }
      } catch {}
      return [];
    })();
  }
  // a small Markdown subset: "- " lists (with indented continuation lines), "### " headings,
  // paragraphs, **bold**, *italic* and `code`
  function renderNotes(text) {
    const esc = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
    const inline = s => esc(s).replace(/`([^`]+)`/g, '<code>$1</code>').replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>').replace(/(^|[^*])\*([^*\s][^*]*)\*/g, '$1<em>$2</em>');
    const html = []; let list = null, para = null;
    const flush = () => {
      if (para) { html.push('<p>' + inline(para) + '</p>'); para = null; }
      if (list) { html.push('<ul>' + list.map(li => '<li>' + inline(li) + '</li>').join('') + '</ul>'); list = null; }
    };
    for (const raw of String(text || '').split('\n')) {
      const line = raw.replace(/\s+$/, '');
      if (!line.trim()) { flush(); continue; }
      let m;
      if ((m = /^#{3,6}\s+(.*)$/.exec(line))) { flush(); html.push('<h5>' + inline(m[1]) + '</h5>'); continue; }
      if (line === 'Breaking:') { flush(); html.push('<p class="brk">Breaking changes</p>'); continue; }
      if ((m = /^\s{0,3}[-*]\s+(.*)$/.exec(line))) { if (para) flush(); (list = list || []).push(m[1]); continue; }
      if (/^\s{2,}/.test(line) && list) { list[list.length - 1] += ' ' + line.trim(); continue; }
      if (list) flush();
      para = para ? para + ' ' + line.trim() : line.trim();
    }
    flush();
    return el('div', { className: 'micoNotes', innerHTML: html.join('') || '<p>No release notes.</p>' });
  }

  const css = `
  #micoUpd { display:flex; gap:10px; align-items:center; flex-wrap:wrap; padding:4px 12px; font-size:12px;
    background:#1d2b53; border-bottom:1px solid var(--acc, #41a6f6); color:var(--fg, #d8d8e8); }
  #micoUpd.done { background:#1a2e1f; border-color:var(--good, #a7f070); }
  #micoUpd b { color:var(--acc, #41a6f6); font-weight:normal; }
  #micoUpd.done b { color:var(--good, #a7f070); }
  #micoUpd .brk { color:var(--bad, #ef7d57); }
  #micoUpd a { color:var(--fg, #d8d8e8); text-decoration:underline dotted; cursor:pointer; }
  #micoUpd button { padding:1px 10px; font-size:12px; }
  #micoUpd .x { margin-left:auto; padding:1px 7px; }
  #micoUpd .msg { color:var(--dim, #7a7a9a); }
  #micoUpdMore { display:none; padding:8px 12px; font-size:12px; white-space:pre-wrap; max-height:40vh; overflow:auto;
    background:var(--panel, #151525); border-bottom:1px solid var(--line, #2a2a44); color:var(--fg, #d8d8e8); }
  #micoUpdMore.open { display:block; }
  #micoUpdMore h4 { margin:6px 0 2px; font-size:12px; font-weight:normal; color:var(--acc, #41a6f6); letter-spacing:1px; }
  #micoUpdMore h4:first-child { margin-top:0; }
  #micoUpdMore code { color:var(--good, #a7f070); }
  #micoUpdMore.notes { white-space:normal; }
  .micoNotes { font-size:13.5px; line-height:1.5; color:var(--fg, #d8d8e8); }
  .micoNotes h5 { margin:12px 0 4px; font-size:13px; letter-spacing:1px; color:var(--cyan, #41a6f6); text-transform:uppercase; }
  .micoNotes p { margin:6px 0; }
  .micoNotes ul { margin:4px 0 8px; padding-left:20px; }
  .micoNotes li { margin:3px 0; }
  .micoNotes code { font-family:var(--mono, monospace); font-size:12px; color:var(--good, #a7f070); background:rgba(0,0,0,.25); padding:0 4px; border-radius:4px; }
  .micoNotes strong { color:#fff; }
  .micoNotes .brk { color:var(--bad, #ef7d57); font-weight:700; }
  .micoRel { border:1px solid var(--line, #2a2a44); border-radius:12px; margin:6px 0; background:rgba(0,0,0,.18); }
  .micoRel > summary { cursor:pointer; padding:8px 12px; font-weight:700; list-style:none; display:flex; gap:10px; align-items:baseline; }
  .micoRel > summary::-webkit-details-marker { display:none; }
  .micoRel > summary::before { content:'\\25B8'; color:var(--dim, #7a7a9a); transition:transform .15s; }
  .micoRel[open] > summary::before { transform:rotate(90deg); }
  .micoRel > summary small { color:var(--dim, #7a7a9a); font-weight:normal; }
  .micoRel > summary .tag { font-size:11px; padding:1px 7px; border-radius:8px; background:var(--pink, #ff5fa2); color:#2a0016; }
  .micoRel > .micoNotes { padding:0 14px 10px; }
  #micoNew { position:fixed; inset:0; z-index:60; display:flex; align-items:center; justify-content:center; padding:20px;
    background:rgba(8,4,20,.6); backdrop-filter:blur(6px); animation:micoFade .25s; }
  @keyframes micoFade { from { opacity:0; } }
  #micoNew .mnBox { position:relative; width:620px; max-width:100%; max-height:100%; display:flex; flex-direction:column;
    background:linear-gradient(180deg, #2c1d5c, #1b1238); border:1px solid var(--line, #2a2a44); border-radius:22px;
    box-shadow:0 30px 80px rgba(0,0,0,.6); color:var(--fg, #d8d8e8); font-family:var(--ui, sans-serif); }
  #micoNew .mnHead { padding:22px 26px 10px; }
  #micoNew .mnHead h3 { margin:0; font:900 22px var(--ui, sans-serif); }
  #micoNew .mnHead h3 b { color:var(--gold, #ffcd4a); }
  #micoNew .mnHead div { color:var(--dim, #7a7a9a); font-size:13px; margin-top:2px; }
  #micoNew .mnBody { padding:4px 26px; overflow:auto; }
  #micoNew .mnFoot { padding:12px 26px 20px; display:flex; gap:12px; align-items:center; justify-content:flex-end; }
  #micoNew .mnFoot small { margin-right:auto; color:var(--dim, #7a7a9a); }
  #micoNew .mnX { position:absolute; top:12px; right:12px; width:34px; height:34px; border-radius:50%; border:0;
    background:rgba(255,255,255,.12); color:inherit; font-size:18px; cursor:pointer; }
  #micoNew .mnOk { border:0; border-radius:12px; padding:9px 18px; font-weight:700; cursor:pointer;
    background:linear-gradient(180deg, #ffe066, #ffb020); color:#3a1e00; box-shadow:0 3px 0 #a86a00; }
  #micoUpdSet .row { display:flex; gap:10px; align-items:center; flex-wrap:wrap; }
  #micoUpdSet .msg { color:var(--dim, #7a7a9a); font-size:13px; }
  #foot h1 .micoVer, header h1 .micoVer { font-size:11px; letter-spacing:0; margin-left:6px; color:var(--dim, #7a7a9a); font-weight:normal; }`;

  function versionLabel() {
    const h1 = document.querySelector('#foot h1, header h1');
    if (h1 && !h1.querySelector('.micoVer')) h1.append(el('small', { className: 'micoVer', textContent: 'v' + local, title: 'MICO engine version' }));
  }

  function bar(cls) {
    let b = document.getElementById('micoUpd');
    if (b) b.remove();
    const m = document.getElementById('micoUpdMore');
    if (m) m.remove();
    b = el('div', { id: 'micoUpd', className: cls || '' });
    const more = el('div', { id: 'micoUpdMore' });
    document.body.prepend(b, more);
    return [b, more];
  }

  function notesInto(more, info) {
    more.textContent = '';
    more.classList.add('notes');
    for (const n of info.notes || []) {
      more.append(el('h4', { textContent: 'v' + n.version + (n.date ? '  ' + n.date : '') }));
      if (n.breaking) more.append(el('div', { className: 'brk', textContent: 'Breaking changes: carts may need a fix (Claude does it after the update).' }));
      more.append(renderNotes(n.text));
    }
    for (const x of info.migrations || []) {
      more.append(el('h4', { textContent: 'Moving to v' + x.to }));
      more.append(el('div', { textContent: String(x.text || '').trim() }));
    }
    if (!more.childNodes.length) more.textContent = 'No release notes.';
  }

  function oneTimeStep(more) {
    more.textContent = '';
    more.classList.remove('notes');
    const viaServer = location.protocol.startsWith('http');
    more.append(
      el('h4', { textContent: 'One-time step' }),
      el('div', { textContent: viaServer
        ? 'This page is served by the old Python server, which cannot install updates. Close the window called "MICO server" and start MICO.cmd again (it uses Node.js when it is installed), then press Update here. Or use one of these:'
        : 'This page was opened as a file, so it cannot install updates. Start MICO.cmd (needs Node.js), then press Update. Or use one of these:' }),
      el('div', {}, '\u2022 Ask Claude: ', el('code', { textContent: 'update MICO' })),
      el('div', {}, '\u2022 In a terminal in the MICO folder: ', el('code', { textContent: 'node tools/update.js --yes' })),
      el('div', { className: 'msg', textContent: 'Your carts are not touched; replaced engine files are backed up in .mico-backup/.' }));
    more.classList.add('open');
  }

  async function doUpdate(btn, msg, more, info) {
    btn.disabled = true; btn.textContent = 'Updating\u2026'; msg.textContent = '';
    let r;
    try {
      const res = await fetch('/api/update', { method: 'POST', headers: { 'X-MICO-Update': '1' } });
      r = await res.json();
    } catch (e) { r = { ok: false, log: String(e) }; }
    if (!r.ok) {
      btn.disabled = false; btn.textContent = 'Retry';
      msg.textContent = 'Update failed (nothing was changed). Details below.';
      more.classList.remove('notes');
      more.textContent = r.error || r.log || 'unknown error';
      more.classList.add('open');
      return;
    }
    sessionStorage.setItem(DONE_KEY, JSON.stringify({ from: r.from, to: r.to, breaking: !!info.breaking }));
    msg.textContent = 'Updated to v' + r.to + '. Reloading\u2026';
    // the server may restart itself after updating its own file: wait until it answers again
    for (let i = 0; i < 40; i++) {
      try { const p = await fetch('/api/version', { cache: 'no-store' }); if (p.ok) break; } catch {}
      await new Promise(ok => setTimeout(ok, 250));
    }
    location.reload();
  }

  function show(info, api) {
    if (!info || !info.latest || info.dev || cmp(info.latest, local) <= 0) return;
    if (localStorage.getItem(DISMISS_KEY) === info.latest) return;
    const [b, more] = bar();
    const msg = el('span', { className: 'msg' });
    const what = el('a', { textContent: "What's new", tabIndex: 0 });
    what.onclick = () => { notesInto(more, info); more.classList.toggle('open'); };
    const btn = el('button', { className: 'primary', textContent: 'Update' });
    btn.onclick = () => (api && info.canUpdate ? doUpdate(btn, msg, more, info) : oneTimeStep(more));
    const x = el('button', { className: 'x', textContent: '\u00D7', title: 'Hide until the next version' });
    x.onclick = () => { localStorage.setItem(DISMISS_KEY, info.latest); b.remove(); more.remove(); };
    b.append(el('span', {}, 'MICO ', el('b', { textContent: 'v' + info.latest }), ' available (you have v' + local + ')'),
      info.breaking ? el('span', { className: 'brk', textContent: 'breaking changes' }) : '', what, btn, msg, x);
  }

  function showDone() {
    let d;
    try { d = JSON.parse(sessionStorage.getItem(DONE_KEY)); } catch {}
    sessionStorage.removeItem(DONE_KEY);
    if (!d) return false;
    const [b] = bar('done');
    const x = el('button', { className: 'x', textContent: '\u00D7', title: 'Close' });
    x.onclick = () => { b.remove(); const m = document.getElementById('micoUpdMore'); if (m) m.remove(); };
    b.append(el('span', {}, 'Updated to MICO ', el('b', { textContent: 'v' + local }), d.from ? ' (from v' + d.from + ').' : '.'),
      el('span', { className: 'msg', textContent: d.breaking
        ? 'This version has breaking changes: ask Claude to re-check your carts (or run node tools/check.js on each).'
        : 'Your carts were not touched.' }), x);
    return true;
  }

  async function check() {
    if (location.protocol.startsWith('http')) {
      try {
        const res = await fetch('/api/version', { cache: 'no-store' });
        if (res.ok && /json/.test(res.headers.get('content-type') || '')) { const i = await res.json(); show(i, true); return i.latest || null; }
      } catch {}
    }
    try {                                   // no MICO server (Python server or file://): ask GitHub directly
      const res = await fetch(MANIFEST_URL, { cache: 'no-store' });
      if (!res.ok) return null;
      const m = await res.json();
      if (!m || typeof m.version !== 'string') return null;
      if (cmp(m.version, local) <= 0) return m.version;
      const notes = (m.notes || []).filter(n => cmp(n.version, local) > 0 && cmp(n.version, m.version) <= 0)
        .sort((a, b) => cmp(b.version, a.version));
      const migrations = (m.migrations || []).filter(x => cmp(x.to, local) > 0 && cmp(x.to, m.version) <= 0);
      show({ latest: m.version, date: m.date, notes, migrations, canUpdate: false,
        breaking: notes.some(n => n.breaking) || migrations.length > 0 }, false);
      return m.version;
    } catch { return null; }                // offline: say nothing
  }

  // ---------- "What's new" window after an update ----------
  async function whatsNew(from) {
    const all = await loadNotes();
    let list = all.filter(n => cmp(n.version, local) <= 0 && (from ? cmp(n.version, from) > 0 : n.version === local));
    if (!list.length) list = all.filter(n => n.version === local);
    if (!list.length || document.getElementById('micoNew')) return;
    const close = () => { w.remove(); removeEventListener('keydown', key, true); };
    const key = e => { if (e.key === 'Escape') { e.stopPropagation(); close(); } };
    const body = el('div', { className: 'mnBody' });
    for (const n of list) {
      if (list.length > 1) body.append(el('div', { className: 'micoNotes', innerHTML: '<h5>v' + n.version + (n.date ? ' &middot; ' + n.date : '') + '</h5>' }));
      body.append(renderNotes(n.text));
    }
    const ok = el('button', { className: 'mnOk', textContent: 'Got it' });
    const x = el('button', { className: 'mnX', textContent: '\u00D7', title: 'Close' });
    const w = el('div', { id: 'micoNew' },
      el('div', { className: 'mnBox' }, x,
        el('div', { className: 'mnHead' },
          el('h3', { innerHTML: "What's new in MICO <b>v" + local + '</b>' }),
          el('div', { textContent: (from ? 'Updated from v' + from + '. ' : '') + 'Your carts were not touched.' })),
        body,
        el('div', { className: 'mnFoot' }, el('small', { textContent: 'Every release: Settings \u203A Updates' }), ok)));
    ok.onclick = x.onclick = close;
    w.addEventListener('pointerdown', e => { if (e.target === w) close(); });
    addEventListener('keydown', key, true);
    document.body.append(w);
  }
  function afterUpdate(done) {
    const seen = localStorage.getItem(SEEN_KEY);
    const knew = seen || Object.keys(localStorage).some(k => k.startsWith('mico.') && k !== SEEN_KEY);
    localStorage.setItem(SEEN_KEY, local);
    const from = seen || (done && done.from) || null;
    // a known older version: its notes since then. Used MICO before but no version on record (an
    // engine from before this window existed, updated in a terminal): this version's notes.
    if (from ? cmp(local, from) > 0 : knew) whatsNew(from);
  }

  // ---------- Settings > Updates: the version and the notes of every release ----------
  function settingsSection() {
    const set = document.querySelector('#settings .set');
    if (!set || document.getElementById('micoUpdSet')) return;
    const msg = el('span', { className: 'msg' });
    const btn = el('button', { className: 'btn sm', textContent: 'Check for updates' });
    btn.onclick = async () => {
      btn.disabled = true; msg.textContent = 'Checking\u2026';
      localStorage.removeItem(DISMISS_KEY);
      const latest = await check();
      btn.disabled = false;
      msg.textContent = !latest ? 'Could not reach GitHub.' : cmp(latest, local) > 0 ? 'v' + latest + ' is available: see the bar at the top of the page.' : 'You have the latest version.';
    };
    const list = el('div', {}, el('div', { className: 'msg', textContent: 'Loading release notes\u2026' }));
    const reset = set.querySelector('#setReset');
    const anchor = reset ? reset.closest('div').previousElementSibling : null;
    const nodes = [el('h4', { textContent: 'Updates' }),
      el('span', { textContent: 'Version' }),
      el('div', { id: 'micoUpdSet' }, el('div', { className: 'row' }, el('b', { textContent: 'MICO v' + local }), btn, msg)),
      el('span', { textContent: 'Release notes' }), list];
    if (anchor) for (const n of nodes) set.insertBefore(n, anchor); else set.append(...nodes);
    loadNotes().then(all => {
      list.textContent = '';
      if (!all.length) { list.append(el('div', { className: 'msg', textContent: 'No release notes found.' })); return; }
      all.forEach((n, i) => {
        const d = el('details', { className: 'micoRel', open: i === 0 });
        d.append(el('summary', {}, 'v' + n.version, n.date ? el('small', { textContent: n.date }) : '',
          n.version === local ? el('span', { className: 'tag', textContent: 'installed' }) : '',
          n.breaking ? el('small', { className: 'brk', textContent: 'breaking' }) : ''), renderNotes(n.text));
        list.append(d);
      });
    });
  }

  function start() {
    document.head.append(el('style', { textContent: css }));
    versionLabel();
    let done = null;
    try { done = JSON.parse(sessionStorage.getItem(DONE_KEY)); } catch {}
    if (!showDone()) check();
    afterUpdate(done);
    const sb = document.getElementById('settingsBtn');
    if (sb) sb.addEventListener('click', settingsSection); else settingsSection();
  }
  window.MICOUpdates = { loadNotes, renderNotes, whatsNew, version: local };
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start); else start();
})();
