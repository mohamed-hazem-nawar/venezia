/* معاينة / تعديل / مسح لأي صف في أي جدول */
(() => {
  const P = window.REC; if (!P) return;
  const el = (t, a = {}, ...k) => { const n = document.createElement(t); for (const [x, v] of Object.entries(a)) x.startsWith('on') ? n[x] = v : v === true ? n.setAttribute(x, '') : v !== false && v != null && n.setAttribute(x, v); n.append(...k.flat(Infinity).filter(x => x != null)); return n; };
  const call = async (u, b) => { try { const r = await fetch('/rec/' + u, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Fin': '1' }, body: JSON.stringify({ key: P.key, ...b }) }); return await r.json(); } catch (e) { return { ok: false, msg: 'مفيش اتصال بالسيرفر' }; } };
  const say = (m, bad) => { document.querySelectorAll('.rtoast').forEach(x => x.remove()); const t = el('div', { class: 'rtoast' + (bad ? ' bad' : ''), role: 'status' }, m); document.body.append(t); setTimeout(() => t.remove(), 6000); };
  const dlg = (title, body, foot, wide) => {
    const d = el('dialog', { class: 'rdlg' + (wide ? ' wide' : '') }, el('header', {}, el('h2', {}, title), el('button', { type: 'button', class: 'x', 'aria-label': 'إغلاق', onclick: () => d.close() }, '×')), el('div', { class: 'body' }, body), el('footer', {}, foot));
    d.addEventListener('close', () => d.remove()); document.body.append(d); d.showModal(); return d;
  };
  const lock = a => `مالكش صلاحية ${a} في «${P.title}» — المدير بيفتحها من «المستخدمين والصلاحيات»`;
  const clean = s => s.replace(/[▾▼🔽]/gu, '').trim();
  const heads = t => [...t.tHead.rows[0].cells].map(h => clean((h.querySelector('span') || h).innerText || ''));
  const cells = tr => [...tr.cells].map(c => c.innerText.trim());
  const pick = t => { const c = [...t.tBodies[0].rows].filter(r => r.querySelector('input[type=checkbox]:checked') && r.offsetParent); return c.length === 1 ? c[0] : t._row?.isConnected ? t._row : null; };
  const ask = async t => { const tr = pick(t); if (!tr) { say('اختار سطر من الجدول الأول (دوس عليه).', true); return; } const j = await call('view', { heads: heads(t), cells: cells(tr), rid: tr.dataset.rid || tr.dataset.id || null }); if (!j.ok) { say(j.msg, true); return; } j._tr = tr; return j; };
  const pairs = L => el('dl', { class: 'rp' }, L.map(([a, b]) => [el('dt', {}, a), el('dd', {}, b)]));
  const view = async t => {
    const j = await ask(t); if (!j) return;
    if (j.row) { const h = heads(t), c = cells(j._tr), L = h.map((x, i) => [x, c[i]]).filter(([a, b]) => a && b); dlg('معاينة — ' + (P.title || ''), pairs(L), [el('button', { type: 'button', class: 'btn ghost', onclick: e => e.target.closest('dialog').close() }, 'إغلاق')]); return; }
    const body = [el('div', { class: 'rt' }, j.title), pairs(j.pairs)];
    if (j.lines.length) body.push(el('div', { class: 'tw' }, el('table', { class: 'tbl' }, el('thead', {}, el('tr', {}, j.heads.map(h => el('th', {}, h)))), el('tbody', {}, j.lines.map(l => el('tr', {}, l.map(c => el('td', {}, c))))))));
    if (j.history.length) body.push(el('div', { class: 'rh' }, el('b', {}, 'سجل التعديلات'), j.history.map(h => el('div', {}, `${h.at} — ${h.user}: ${h.details}`))));
    dlg('معاينة — ' + j.kind, body, [el('button', { type: 'button', class: 'btn', onclick: e => { const d = e.target.closest('dialog'); document.documentElement.classList.add('printing-rec'); d.classList.add('prt'); print(); document.documentElement.classList.remove('printing-rec'); } }, '🖨 طباعة'), el('button', { type: 'button', class: 'btn ghost', onclick: e => e.target.closest('dialog').close() }, 'إغلاق')], j.lines.length > 0);
  };
  const stop = (j, act, no) => j.row ? 'الصف ده مجموع أو تقرير — معاينة بس.' : !j.writable ? `السجل ده بيتعدّل ويتمسح من شاشته الأصلية — هنا معاينة بس. (${j.kind}: ${j.title})` : !(act === 'تعديل' ? j.may_edit : j.may_del) ? lock(act) : no;
  const pwBox = j => j.need_pw ? el('label', { class: 'rf' }, el('span', {}, 'الباسورد *'), el('input', { type: 'password', name: '__pw', autocomplete: 'off' })) : null;
  const edit = async t => {
    if (!P.edit) return say(lock('تعديل'), true);
    const j = await ask(t); if (!j) return; const no = stop(j, 'تعديل', j.no_edit); if (no) return say(no, true);
    const err = el('div', { class: 'rerr', role: 'alert' }), f = el('form', { class: 'rform' }, j.fields.map((x, i) => {
      let w; const a = { name: x.key };
      if (x.kind === 'long') w = el('textarea', { ...a, rows: 2 }, String(x.value));
      else if (x.kind === 'bool') w = el('select', a, el('option', { value: '1', selected: !!x.value }, 'نعم'), el('option', { value: '0', selected: !x.value }, 'لا'));
      else if (x.options) { w = el('input', { ...a, value: x.value, list: 'rl' + i, autocomplete: 'off' }); }
      else w = el('input', { ...a, value: x.value, type: x.kind === 'date' ? 'date' : x.kind === 'num' || x.kind === 'int' ? 'number' : 'text', step: x.kind === 'num' ? 'any' : x.kind === 'int' ? '1' : null, min: x.kind === 'num' || x.kind === 'int' ? 0 : null });
      return el('label', { class: 'rf' + (x.kind === 'long' ? ' w' : '') }, el('span', {}, x.label + (x.need ? ' *' : '')), w, x.options ? el('datalist', { id: 'rl' + i }, x.options.map(o => el('option', { value: o }))) : null);
    }), pwBox(j), j.group === 3 ? el('p', { class: 'rn' }, 'المبلغ والكمية مقفولين هنا: مستند متسجّل. لو فيهم غلط ألغي المستند (بينزل «المحذوفات») واعمل واحد صح.') : null, err);
    const save = el('button', { type: 'button', class: 'btn green', onclick: async () => { save.disabled = true; const v = Object.fromEntries(new FormData(f)), pw = v.__pw; delete v.__pw; const r = await call('save', { table: j.table, id: j.id, values: v, pw }); save.disabled = false; if (!r.ok) { err.textContent = r.msg; return; } done(r.msg); } }, '💾 حفظ التعديل');
    f.onsubmit = e => { e.preventDefault(); save.click(); }; dlg('✏️ تعديل ' + j.kind, [el('div', { class: 'rt' }, j.title), f], [save, el('button', { type: 'button', class: 'btn ghost', onclick: e => e.target.closest('dialog').close() }, 'إلغاء')]);
  };
  const remove = async t => {
    if (!P.del) return say(lock('مسح'), true);
    const j = await ask(t); if (!j) return; const no = stop(j, 'مسح', j.no_remove); if (no) return say(no, true);
    const why = el('textarea', { rows: 2, name: 'why' }), err = el('div', { class: 'rerr', role: 'alert' }), pb = pwBox(j);
    const go = el('button', { type: 'button', class: 'btn red', onclick: async () => { go.disabled = true; const r = await call('remove', { table: j.table, id: j.id, reason: why.value, pw: pb?.querySelector('input').value }); go.disabled = false; if (!r.ok) { err.textContent = r.msg; return; } done(r.msg); } }, j.verb);
    dlg(`${j.verb} — ${j.kind}`, [el('div', { class: 'rt' }, `${j.verb} «${j.title}»؟`), el('p', { class: 'rn' }, 'هينزل في «المحذوفات» وتقدر ترجّعه.'), el('label', { class: 'rf w' }, el('span', {}, 'السبب' + (j.group === 3 ? ' *' : '')), why), pb, err], [go, el('button', { type: 'button', class: 'btn ghost', onclick: e => e.target.closest('dialog').close() }, 'رجوع')]); why.focus();
  };
  const done = m => { try { sessionStorage.setItem('recmsg', m); } catch (e) {} location.reload(); };
  try { const m = sessionStorage.getItem('recmsg'); if (m) { sessionStorage.removeItem('recmsg'); say(m); } } catch (e) {}
  const start = () => document.querySelectorAll('table.tbl:not(.rtg)').forEach(t => {
    if (!t.tHead || !t.tBodies[0] || t.closest('form,dialog,.lines') || t.dataset.norec) return;
    const b = (txt, cls, fn, ok = true, act = '') => el('button', { type: 'button', class: 'btn ' + (ok ? cls : 'ghost lk'), title: ok ? txt : lock(act), onclick: () => fn(t) }, ok ? txt : '🔒 ' + act);
    const bar = el('div', { class: 'recbar' }, b('👁 معاينة', 'ghost', view), P.own ? b('✏️ تعديل', 'ghost', edit, P.edit, 'تعديل') : null, P.own ? b('🗑 مسح', 'ghost rd', remove, P.del, 'مسح') : null);
    const w = t.closest('.tw') || t; w.parentElement.insertBefore(bar, w);
    t.tBodies[0].addEventListener('click', e => { const tr = e.target.closest('tr'); if (!tr || tr.classList.contains('total')) return; t._row?.classList.remove('recsel'); t._row = tr; tr.classList.add('recsel'); });
    if (!t.classList.contains('fin')) t.tBodies[0].addEventListener('dblclick', e => { if (!e.target.closest('a,button,input,select') && !e.target.closest('tr').querySelector('a[href*="edit="]')) view(t); });
  });
  document.readyState === 'loading' ? document.addEventListener('DOMContentLoaded', start) : start();
})();
