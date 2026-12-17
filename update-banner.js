// MICO update banner: shows the engine version next to the title and, when a newer MICO is
// published, a slim bar at the top of the page: "MICO vX available (you have vY) - What's new - Update".
// With the MICO server (tools/serve.js) the Update button installs it in one press; otherwise it
// explains the one-time step. Asks /api/version first, then the published manifest on GitHub.
(function () {
  'use strict';
  const MANIFEST_URL = 'https://raw.githubusercontent.com/Yakuzet/mico/main/mico-version.json';
  const DISMISS_KEY = 'mico.update.dismissed';
  const DONE_KEY = 'mico.update.done';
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
  header h1 .micoVer { font-size:11px; letter-spacing:0; margin-left:6px; color:var(--dim, #7a7a9a); font-weight:normal; }`;

  function versionLabel() {
    const h1 = document.querySelector('header h1');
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
    for (const n of info.notes || []) {
      more.append(el('h4', { textContent: 'v' + n.version + (n.date ? '  ' + n.date : '') }));
      if (n.breaking) more.append(el('div', { className: 'brk', textContent: 'Breaking changes: carts may need a fix (Claude does it after the update).' }));
      more.append(el('div', { textContent: String(n.text || '').trim() }));
    }
    for (const x of info.migrations || []) {
      more.append(el('h4', { textContent: 'Moving to v' + x.to }));
      more.append(el('div', { textContent: String(x.text || '').trim() }));
    }
    if (!more.childNodes.length) more.textContent = 'No release notes.';
  }

  function oneTimeStep(more) {
    more.textContent = '';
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
        if (res.ok && /json/.test(res.headers.get('content-type') || '')) return show(await res.json(), true);
      } catch {}
    }
    try {                                   // no MICO server (Python server or file://): ask GitHub directly
      const res = await fetch(MANIFEST_URL, { cache: 'no-store' });
      if (!res.ok) return;
      const m = await res.json();
      if (!m || typeof m.version !== 'string' || cmp(m.version, local) <= 0) return;
      const notes = (m.notes || []).filter(n => cmp(n.version, local) > 0 && cmp(n.version, m.version) <= 0)
        .sort((a, b) => cmp(b.version, a.version));
      const migrations = (m.migrations || []).filter(x => cmp(x.to, local) > 0 && cmp(x.to, m.version) <= 0);
      show({ latest: m.version, date: m.date, notes, migrations, canUpdate: false,
        breaking: notes.some(n => n.breaking) || migrations.length > 0 }, false);
    } catch {}                              // offline: say nothing
  }

  function start() {
    document.head.append(el('style', { textContent: css }));
    versionLabel();
    if (!showDone()) check();
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start); else start();
})();
