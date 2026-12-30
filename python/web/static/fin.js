/* منطق واجهة شاشات المالية — بديل cycle_widgets في الويب */
(function () {
  'use strict';
  const root = document.getElementById('fin'); if (!root) return;
  const $ = (s, r = document) => r.querySelector(s), $$ = (s, r = document) => [...r.querySelectorAll(s)];
  const KEY = root.dataset.key, D = JSON.parse($('#fdata').textContent);
  const fmt = v => (Number(v) || 0).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  const r2 = v => Math.round((v + Number.EPSILON) * 100) / 100, val = v => parseFloat(String(v).replace(/,/g, '')) || 0;
  const el = (t, p = {}, ...c) => { const x = Object.assign(document.createElement(t), p); x.append(...c); return x; };
  const debounce = (f, ms) => { let h; return (...a) => { clearTimeout(h); h = setTimeout(() => f(...a), ms); }; };
  const fill = (s, d) => s.replace(/\{(\w+)\}/g, (_, k) => d[k] ?? '');

  function toast(msg, bad) { const t = el('div', { className: 'ftoast' + (bad ? ' bad' : ''), textContent: msg }); t.setAttribute('role', 'status'); document.body.append(t); setTimeout(() => t.remove(), 4200); }
  const saved = sessionStorage.getItem('fin-toast'); if (saved) { sessionStorage.removeItem('fin-toast'); toast(saved); }
  const back = msg => { if (msg) sessionStorage.setItem('fin-toast', msg); location.reload(); };

  /* نافذة سؤال: تأكيد أو كتابة سبب */
  function ask(text, input, pw) {
    const d = $('#ask'), i = $('input', d); $('p', d).textContent = text; i.hidden = !input; i.type = pw ? 'password' : 'text'; i.value = ''; $('button', d).textContent = input ? 'موافق' : 'نعم'; d.returnValue = '';
    d.showModal(); if (input) i.focus();
    return new Promise(res => d.addEventListener('close', () => res(d.returnValue === 'ok' ? (input ? i.value : true) : null), { once: true }));
  }
  async function send(url, body, form) {
    try {
      const r = await fetch(url, { method: 'POST', headers: form ? { 'X-Fin': '1' } : { 'X-Fin': '1', 'Content-Type': 'application/json' }, body: form || JSON.stringify(body) });
      return await r.json();
    } catch (e) { return { ok: false, msg: 'الاتصال بالسيرفر اتقطع — اتأكد من القايمة الأول إن العملية ماتسجلتش قبل ما تعيدها.' }; }
  }

  /* ===== الجداول: تحديد + تشيك + تصفية أعمدة زي الإكسل + ترتيب ===== */
  let current = null; const filters = new Map();
  const activeT = () => $('.tcard:not([hidden]) table.fin'), body = t => [...t.tBodies[0].rows], offs = t => t.dataset.plain ? 0 : 1;
  const txt = (tr, c) => (tr.cells[c]?.innerText || '').trim(), rowData = tr => JSON.parse(tr.dataset.r || '{}');
  function count() { const t = activeT(), c = $('#cnt'); if (!t || !c) return; const a = body(t), v = a.filter(r => !r.hidden).length, k = $$('td.ck input:checked', t).length; c.textContent = (v === a.length ? `${v} صف` : `${v} من ${a.length} صف`) + (k ? ` — ${k} متعلّم` : ''); }
  function apply(t) { const f = filters.get(t) || new Map(); body(t).forEach(r => r.hidden = [...f].some(([c, s]) => !s.has(txt(r, c)))); $$('th[data-c]', t).forEach(h => { const on = f.has(+h.dataset.c + offs(t)); h.classList.toggle('on', on); const b = $('.flt', h); if (b) b.textContent = on ? '🔽' : '▾'; }); count(); }
  function select(tr) { const t = tr.closest('table'); $$('tr.sel', t).forEach(x => x.classList.remove('sel')); tr.classList.add('sel'); if (!t.closest('dialog')) current = tr; }
  $$('table.fin').forEach(t => {
    if (t.dataset.plain) return;
    t.tBodies[0].addEventListener('click', e => { const tr = e.target.closest('tr'); if (tr && !e.target.closest('a,button,input')) select(tr); });
    t.tBodies[0].addEventListener('dblclick', e => { const tr = e.target.closest('tr'); if (!tr || e.target.closest('a,button,input')) return; select(tr); const b = $('.ftools [data-b*="\\"modal\\": \\"edit\\""],.ftools [data-b*="\\"modal\\":\\"edit\\""]') || $('td.ac .fb', tr); if (b) b.click(); });
    t.addEventListener('change', e => { if (!e.target.matches('.ck input')) return; if (e.target.closest('thead')) body(t).forEach(r => { if (!r.hidden) mark(r, e.target.checked); }); else mark(e.target.closest('tr'), e.target.checked); count(); });
    $$('th[data-c]', t).forEach(h => h.addEventListener('click', () => popup(t, h)));
  });
  /* تعديل الخانة في مكانها (الأعمدة الخضراء) — دوبل كليك، Enter يحفظ، Esc يلغي */
  $$('table[data-edit]').forEach(t => {
    const E = JSON.parse(t.dataset.edit);
    t.tBodies[0].addEventListener('dblclick', e => {
      const td = e.target.closest('td.k-e'); if (!td || $('input', td)) return; const k = E.cols[td.cellIndex - offs(t)]; if (!k) return; e.stopImmediatePropagation();
      const old = td.innerText.trim(), i = el('input', { type: 'text', inputMode: 'decimal', value: old, className: 'ced' }); td.replaceChildren(i); i.focus(); i.select(); let done = false;
      const end = async ok => {
        if (done) return; done = true; const v = i.value.trim(); if (!ok || v === old) return td.replaceChildren(old);
        td.textContent = '…'; const j = await send(`/fin/${KEY}/${E.action}`, { rid: td.parentElement.dataset.id, col: k, v }); td.textContent = j.ok ? j.v : old; toast(j.msg, !j.ok);
      };
      i.onkeydown = x => { if (x.key === 'Enter') { x.preventDefault(); end(true); } else if (x.key === 'Escape') end(false); }; i.onblur = () => end(true);
    }, true);
  });
  const mark = (r, on) => { const c = $('td.ck input', r); if (c) c.checked = on; r.classList.toggle('chk', on); };
  let pop = null; const closePop = () => { pop?.remove(); pop = null; };
  document.addEventListener('mousedown', e => { if (pop && !pop.contains(e.target)) closePop(); });
  function popup(t, h) {
    closePop(); const c = +h.dataset.c + offs(t), f = filters.get(t) || new Map(), cur = f.get(c);
    const vals = [...new Set(body(t).map(r => txt(r, c)))].sort((a, b) => a.localeCompare(b, 'ar', { numeric: true })), pick = new Set(cur || vals), list = el('div', { className: 'vals' }), q = el('input', { type: 'search', placeholder: 'بحث في القيم…' });
    const shown = () => vals.filter(v => v.includes(q.value.trim()));
    const draw = () => { list.replaceChildren(...shown().slice(0, 1200).map(v => { const i = el('input', { type: 'checkbox', checked: pick.has(v) }); i.onchange = () => i.checked ? pick.add(v) : pick.delete(v); return el('label', {}, i, v || '(فاضي)'); })); };
    const b = (s, fn, k = '') => el('button', { type: 'button', className: 'fb sm ' + k, textContent: s, onclick: fn });
    const sort = dir => { const num = vals.every(v => !v || !isNaN(v.replace(/,/g, ''))); t.tBodies[0].append(...body(t).sort((x, y) => dir * (num ? val(txt(x, c)) - val(txt(y, c)) : txt(x, c).localeCompare(txt(y, c), 'ar', { numeric: true })))); closePop(); };
    q.oninput = draw;
    pop = el('div', { className: 'fpop' }, el('div', { className: 'rowb' }, b('⬆ تصاعدي', () => sort(1)), b('⬇ تنازلي', () => sort(-1))), q, el('div', { className: 'rowb', style: 'margin:7px 0 0' }, b('تحديد الكل', () => { shown().forEach(v => pick.add(v)); draw(); }), b('إلغاء التحديد', () => { shown().forEach(v => pick.delete(v)); draw(); })), list,
      el('div', { className: 'rowb' }, b('تطبيق', () => { const s = new Set(q.value.trim() ? shown().filter(v => pick.has(v)) : pick); if (s.size === vals.length) f.delete(c); else f.set(c, s); filters.set(t, f); apply(t); closePop(); }, 'primary'), b('إلغاء فلتر العمود', () => { f.delete(c); apply(t); closePop(); }), b('🧹 إلغاء كل التصفية', () => { filters.delete(t); apply(t); closePop(); })));
    root.append(pop); draw(); const R = h.getBoundingClientRect(); pop.style.top = Math.min(R.bottom + 4, innerHeight - pop.offsetHeight - 8) + 'px'; pop.style.left = Math.max(8, Math.min(R.left, innerWidth - 280)) + 'px'; q.focus();
  }

  /* ===== نافذة الاختيار F2 ===== */
  function picker(title, items, multi, done) {
    const d = $('#picker'), q = $('input[type=search]', d), list = $('.plist', d), all = $('.all', d), okb = $('[data-ok]', d), chosen = new Set(items.filter(i => i.on).map(i => i.id));
    $('h2', d).textContent = title; q.value = ''; all.hidden = okb.hidden = !multi; $('input', all).checked = false; let shown = [];
    const draw = () => {
      const w = q.value.trim().toLowerCase(); shown = items.filter(i => i.label.toLowerCase().includes(w));
      list.replaceChildren(...shown.slice(0, 1500).map(i => { if (!multi) return el('button', { type: 'button', textContent: i.label, onclick: () => { d.close(); done([i.id]); } }); const c = el('input', { type: 'checkbox', checked: chosen.has(i.id) }); c.onchange = () => c.checked ? chosen.add(i.id) : chosen.delete(i.id); return el('label', {}, c, i.label); }));
      if (shown.length > 1500) list.append(el('div', { className: 'more', textContent: `ظاهر أول 1500 من ${shown.length} — اكتب في البحث عشان تضيّق.` }));
    };
    const okf = () => { d.close(); done([...chosen]); }; q.oninput = draw; okb.onclick = okf; $('input', all).onchange = e => { shown.forEach(i => e.target.checked ? chosen.add(i.id) : chosen.delete(i.id)); draw(); };
    q.onkeydown = e => { if (e.key !== 'Enter') return; e.preventDefault(); if (multi) okf(); else if (shown.length) { d.close(); done([shown[0].id]); } }; draw(); d.showModal(); q.focus();
  }
  const listItems = id => $$('#dl-' + id + ' option').map(o => ({ id: o.value, label: o.value }));
  $$('[data-pick]').forEach(b => b.addEventListener('click', () => { const i = $('input', b.parentElement); picker('اختيار', listItems(b.dataset.pick), false, ([v]) => { i.value = v; i.dispatchEvent(new Event('input', { bubbles: true })); i.dispatchEvent(new Event('change', { bubbles: true })); }); }));

  /* ===== أوامر الأزرار ===== */
  const heads = t => $$('th[data-c] span', t).map(x => x.innerText), visible = t => body(t).filter(r => !r.hidden).map(r => heads(t).map((_, i) => txt(r, i + offs(t))));
  const selIds = () => { const t = activeT(); return t ? body(t).filter(r => !r.hidden && $('td.ck input', r)?.checked).map(r => r.dataset.id) : []; }, visIds = () => { const t = activeT(); return t ? body(t).filter(r => !r.hidden).map(r => r.dataset.id) : []; }, QS = () => Object.fromEntries(new URLSearchParams(location.search));
  const JS = {
    reload: () => location.reload(), submit: () => $('#filters').requestSubmit(),
    toggleAll: () => { const t = activeT(), r = body(t).filter(x => !x.hidden), on = !r.every(x => $('td.ck input', x)?.checked); r.forEach(x => mark(x, on)); const h = $('th.ck input', t); if (h) h.checked = on; count(); },
    clearFilters: () => { const u = new URL(location); u.search = ''; if (location.search) location = u; else { filters.clear(); $$('.tcard table').forEach(apply); } },
    pickRows: () => { const t = activeT(), rs = body(t); if (!rs.length) return toast('مفيش بيانات تختار منها'); picker('بحث واختيار', rs.map((r, i) => ({ id: i, on: $('td.ck input', r)?.checked, label: heads(t).map((_, k) => txt(r, k + offs(t))).filter(Boolean).join(' | ') })), true, ids => { const s = new Set(ids); rs.forEach((r, i) => mark(r, s.has(i))); if (ids.length === 1) { select(rs[ids[0]]); rs[ids[0]].scrollIntoView({ block: 'center' }); } count(); }); },
    printRow: b => { const u = rowData(current).print; if (!u) return toast(b.noprint || 'الصف ده مالوش مستند يتطبع', true); window.open(u, '_blank'); },
    newEntry: () => { const f = $('#topform'); f.reset(); $$('.lines', f).forEach(l => l._grid.reset()); f.elements.description.focus(); },
    exportXlsx: async () => {
      const t = activeT(), b = { key: KEY, title: root.dataset.title + ($('.ftabs button.on') && $('.ftabs button.on') !== $('.ftabs button') ? ' - ' + $('.ftabs button.on').textContent : ''), heads: heads(t), rows: visible(t) }; let r;
      for (;;) { r = await fetch('/fin-api/export', { method: 'POST', headers: { 'X-Fin': '1', 'Content-Type': 'application/json' }, body: JSON.stringify(b) }).catch(() => null); if (!r) return toast('الاتصال بالسيرفر اتقطع', true); if (r.ok) break; const j = await r.json(); if (!j.need_pw) return toast(j.msg, true); const p = await ask(j.msg, true, true); if (p === null) return; b.pw = p; }
      const a = el('a', { href: URL.createObjectURL(await r.blob()), download: decodeURIComponent((r.headers.get('content-disposition') || '').split("UTF-8''")[1] || 'export.xlsx') }); a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 5000); toast(`اتصدّر ${b.rows.length} صف ✓`);
    },
    noPerm: () => toast('مالكش صلاحية العملية دي — كلّم المدير', true),
    trashView: async () => {
      const j = await (await fetch('/fin-api/trash/' + current.dataset.id)).json(); if (!j.ok) return toast(j.msg, true);
      const row = (c, tag) => el('tr', {}, ...c.map(v => el(tag, { textContent: v }))), heads2 = [...new Set(j.lines.flatMap(l => l.map(x => x[0])))];
      const d = el('dialog', { className: 'fdlg wide' }, el('header', {}, el('h2', { textContent: j.title })), el('div', { className: 'body' }, el('table', { className: 'tprev' }, ...j.fields.map(f => el('tr', {}, el('th', { textContent: f[0] }), el('td', { textContent: f[1] })))),
        ...(j.lines.length ? [el('h3', { textContent: `السطور (${j.lines.length})` }), el('table', { className: 'tprev' }, row(heads2, 'th'), ...j.lines.map(l => { const o = Object.fromEntries(l); return row(heads2.map(h => o[h] ?? ''), 'td'); }))] : [])),
        el('footer', {}, el('button', { type: 'button', className: 'fb', textContent: 'إغلاق', onclick: () => d.close() })));
      d.id = 'tprev'; d.addEventListener('close', () => d.remove()); root.append(d); d.showModal();
    },
    trashRestore: async () => {
      const t = activeT(), k = body(t).filter(r => !r.hidden && $('td.ck input', r)?.checked), rs = k.length ? k : current ? [current] : []; if (!rs.length) return toast('اختار سجل من الجدول الأول', true);
      if (!await ask(rs.length === 1 ? `استرجاع «${rowData(rs[0]).title}»؟` : `استرجاع ${rs.length} سجل؟`)) return;
      const j = await send(`/fin/${KEY}/restore`, { ids: rs.map(r => r.dataset.id) }); j.ok ? back(j.msg) : toast(j.msg, true);
    },
    printTable: () => {
      const t = activeT(), rows = visible(t); if (!rows.length) return toast('مفيش بيانات تتطبع', true); const w = window.open('', '_blank'); if (!w) return toast('المتصفح منع نافذة الطباعة — اسمح بالنوافذ المنبثقة', true); const d = w.document; d.title = root.dataset.title; d.documentElement.dir = 'rtl';
      const tr = (c, tag) => { const x = d.createElement('tr'); c.forEach(v => { const y = d.createElement(tag); y.textContent = v; x.append(y); }); return x; }, tb = d.createElement('table'), h2 = d.createElement('h2'), h3 = d.createElement('h3'), st = d.createElement('style');
      st.textContent = '@page{size:A4;margin:10mm}body{font-family:Tahoma;font-size:9.5pt}h2,h3{text-align:center;margin:4px}table{width:100%;border-collapse:collapse;margin-top:10px}td,th{border:1px solid #888;padding:5px;text-align:center}th{background:#0B1B2B;color:#fff;-webkit-print-color-adjust:exact;print-color-adjust:exact}thead{display:table-header-group}tr{page-break-inside:avoid}'; h2.textContent = D.company; h3.textContent = root.dataset.title;
      const th = d.createElement('thead'), bd = d.createElement('tbody'); th.append(tr(heads(t), 'th')); rows.forEach(r => bd.append(tr(r, 'td'))); tb.append(th, bd); d.head.append(st); d.body.append(h2, h3, tb); setTimeout(() => w.print(), 250);
    }
  };
  document.addEventListener('click', async e => {
    const x = e.target.closest('[data-close]'); if (x) return x.closest('dialog').close();
    const btn = e.target.closest('[data-b]'); if (!btn) return; const b = JSON.parse(btn.dataset.b), inRow = btn.closest('tbody tr'), tr = inRow || current;
    if (inRow) select(inRow); if ((b.row || inRow) && !tr) return toast(b.need || 'اختار سطر من الجدول الأول', true);
    if (b.js) return JS[b.js](b); if (b.modal) return openModal(b.modal, tr); if (!b.action) return;
    const data = tr ? rowData(tr) : {}, req = { rid: tr?.dataset.id, ids: selIds(), qs: QS() }; if (b.need && !b.row && !req.ids.length) return toast(b.need, true);
    if (b.prompt) { const r = await ask(fill(b.prompt, data), true); if (r === null) return; if (!r.trim() && !b.prompt_opt) return toast('اكتب السبب الأول', true); req.reason = r; } else if (b.confirm && !await ask(fill(b.confirm, data))) return;
    btn.disabled = true; const j = await send(`/fin/${KEY}/${b.action}`, req); btn.disabled = false; j.ok ? back(j.msg) : toast(j.msg, true);
  });
  function openModal(id, tr) {
    const d = $('#m-' + id), f = $('form', d), data = tr ? rowData(tr) : {}; f.reset(); $('.ferr', f).textContent = ''; f._rid = d.dataset.row ? tr.dataset.id : null; f._token = null; const pv = $('.ipv', f); if (pv) { pv.hidden = true; $('.fgrid', f).hidden = false; $('footer .primary', f).textContent = 'معاينة'; $('footer .primary', f).disabled = false; }
    if (d.dataset.row) $$('[data-bind]', f).forEach(i => { if (!i.dataset.bind) return; const v = data[i.dataset.bind] ?? ''; if (i.type === 'checkbox') i.checked = !!v; else { if (i.tagName === 'SELECT' && v && ![...i.options].some(o => o.value === v)) i.add(new Option(v, v)); i.value = v; } });
    const rt = $('.rowtext', f); if (rt) rt.textContent = fill(rt.dataset.t, data); $$('.lines', f).forEach(l => l._grid.reset(data.lines)); $$('[data-wordsout],[data-depout]', f).forEach(x => { x.textContent = ''; }); const w = $('[data-wordsout]', f); if (w) w.hidden = true; const bl = $('[data-bal]', f); if (bl) bl.textContent = '—';
    if (f.dataset.purchase) { const r = D.rates[f.elements.deal.value.trim()]; if (r !== undefined) f.elements.wht.value = r; }
    f._sync?.(); d.showModal(); $('input:not([type=hidden]):not([type=date]):not([readonly]),select', $('.body', f))?.focus();
  }

  /* ===== شبكات البنود ===== */
  const SPEC = {
    voucher: { add: '➕ بند', start: 1, cols: [['notes', 'البيان', 'text'], ['amount', 'المبلغ', 'num'], ['est_bayan', 'بيان الاستقطاعات', 'text'], ['discount', 'قيمة الاستقطاع', 'num'], ['main', 'ح رئيسي', 'main'], ['sub', 'ح فرعي', 'sub'], ['net', 'الصافي', 'net']] },
    routing: { add: '➕ سطر توجيه', start: 0, clamp: true, cols: [['main', 'الحساب الرئيسي', 'main'], ['sub', 'الحساب الفرعي / مركز التكلفة', 'sub'], ['amount', 'المبلغ', 'num'], ['discount', 'خصم / استقطاع', 'num'], ['net', 'الصافي', 'net']] },
    journal: { add: '➕ سطر', start: 2, min: 2, cols: [['account', 'الحساب', 'ledger'], ['sub', 'حساب فرعي / مركز تكلفة', 'sub'], ['debit', 'مدين', 'num'], ['credit', 'دائن', 'num'], ['notes', 'بيان', 'text']] },
    purchase: { add: '➕ سطر', start: 1, cols: [['code', 'كود الصنف (F2 أو فاضي)', 'code'], ['name', 'البيان', 'text'], ['qty', 'الكمية', 'num'], ['unit_cost', 'سعر الوحدة', 'num']] }
  };
  let seq = 0;
  function Grid(host) {
    const s = SPEC[host.dataset.spec], ro = !!host.dataset.ro, f = host.closest('form'), tb = el('tbody'), tot = el('span', { className: 'tot' }), G = this;
    const rows = () => [...tb.rows]; let last = null;
    G.add = (d = {}) => {
      const tr = el('tr'); tr._i = {};
      s.cols.forEach(([k, , t]) => {
        const td = el('td', { className: t === 'num' ? '' : t === 'net' ? 'net' : 'wd' });
        if (t === 'net') tr._net = td; else {
          const i = el('input', { type: t === 'num' ? 'number' : 'text', value: d[k] ?? '', disabled: ro, autocomplete: 'off' }); if (t === 'num') { i.step = '0.01'; i.min = 0; i.placeholder = '0.00'; }
          i.setAttribute('aria-label', s.cols.find(c => c[0] === k)[1]); if (t === 'main') i.setAttribute('list', 'dl-mains'); if (t === 'ledger') i.setAttribute('list', 'dl-ledger');
          if (t === 'sub') { const dl = el('datalist', { id: 'dls' + ++seq }); i.setAttribute('list', dl.id); td.append(dl); tr._subs = dl; }
          if (t === 'main' || t === 'ledger') i.addEventListener('input', () => subs(tr, i.value)); i.addEventListener('focus', () => last = tr); tr._i[k] = i; td.append(i);
        } tr.append(td);
      });
      if (!ro) tr.append(el('td', { className: 'del' }, el('button', { type: 'button', className: 'fb sm', textContent: '✕', title: 'حذف السطر', onclick: () => { if (rows().length > (s.min || 0)) { tr.remove(); G.calc(); } } }))); tb.append(tr); subs(tr, d.main || d.account || ''); G.calc(); return tr;
    };
    const subs = (tr, m) => { if (tr._subs) tr._subs.replaceChildren(...(D.accounts[m.trim()] || []).map(v => el('option', { value: v }))); };
    G.lines = () => rows().map(tr => Object.fromEntries(Object.entries(tr._i).map(([k, i]) => [k, i.value])));
    G.fillCode = c => { let tr = last && last.isConnected ? last : rows()[0]; if (!tr || tr._i.code.value.trim()) tr = rows().find(r => !r._i.code.value.trim()) || G.add(); tr._i.code.value = c; last = null; G.calc(); };
    G.reset = d => { tb.replaceChildren(); last = null; if (d && d.length) d.forEach(G.add); else for (let i = 0; i < s.start; i++) G.add(); G.calc(); };
    G.calc = () => {
      const L = G.lines(), S = k => r2(L.reduce((a, l) => a + val(l[k]), 0)); tot.className = 'tot';
      if (host.dataset.spec === 'journal') { const a = S('debit'), b = S('credit'), ok = Math.abs(a - b) < .01 && a > 0; tot.textContent = ok ? `مدين ${fmt(a)}  =  دائن ${fmt(b)}   ✓ متوازن` : `مدين ${fmt(a)}   دائن ${fmt(b)}   (فرق ${fmt(a - b)})`; tot.classList.add(ok ? 'ok' : 'no'); return; }
      if (host.dataset.spec === 'purchase') { f._sync?.(); return; }
      let net = 0; rows().forEach((tr, i) => { let n = r2(val(L[i].amount) - val(L[i].discount)); if (s.clamp) n = Math.max(0, n); net += n; tr._net.textContent = fmt(n); }); net = r2(net); G.net = net;
      if (s.clamp) { tot.textContent = 'الإجمالي: ' + fmt(net); const a = $('[data-routed]', f); if (a) { const on = L.some(l => l.main || l.sub || val(l.amount)); if (on) a.value = net; a.readOnly = on; } } else tot.textContent = `الإجمالي: ${fmt(S('amount'))}   |   الاستقطاعات: ${fmt(S('discount'))}   |   الصافي: ${fmt(net)}`;
    };
    tb.addEventListener('input', G.calc); const bar = el('div', { className: 'lbar' });
    if (!ro) { if (host.dataset.spec === 'purchase') bar.append(el('button', { type: 'button', className: 'fb primary', textContent: '📋 اختر صنف (F2)', onclick: () => pickItem(G) })); bar.append(el('button', { type: 'button', className: 'fb green', textContent: s.add, onclick: () => Object.values(G.add()._i)[0].focus() }), el('button', { type: 'button', className: 'fb', textContent: '🗑 شيل آخر سطر', onclick: () => { if (rows().length > (s.min || 0)) { tb.lastElementChild?.remove(); G.calc(); } } })); } bar.append(tot);
    host.append(bar, el('div', { className: 'tw' }, el('table', {}, el('thead', {}, el('tr', {}, ...s.cols.map(c => el('th', { textContent: c[1] })), ...(ro ? [] : [el('th')]))), tb))); host._grid = G; G.reset();
  }
  let itemsCache = null;
  async function pickItem(G) { if (!itemsCache) itemsCache = (await (await fetch('/fin-api/items/' + KEY)).json()).items; if (!itemsCache.length) return toast('مفيش أصناف مسجّلة في المخزن ده لسه.', true); picker('اختر صنف', itemsCache.map(i => ({ id: i.code, label: i.label })), true, c => c.forEach(G.fillCode)); }
  $$('.lines').forEach(h => new Grid(h));

  /* ===== الفورمات ===== */
  const words = async (x, usd) => (await (await fetch(`/fin-api/words?x=${encodeURIComponent(x || 0)}${usd ? '&usd=1' : ''}`)).json()).text;
  $$('.fform').forEach(f => {
    const E = f.elements, err = $('.ferr', f), out = $('[data-wordsout]', f), am = $('[data-words]', f); let usd = false;
    const say = debounce(async () => { const t = await words(am.value, usd); out.textContent = t; out.hidden = !val(am.value); }, 250); am?.addEventListener('input', say);
    if (f.dataset.cust) {
      E.customer.addEventListener('change', async () => { const j = await (await fetch('/fin-api/customer?q=' + encodeURIComponent(E.customer.value))).json(); $('[data-bal]', f).textContent = j.text; usd = j.usd; say(); });
      f._sync = () => { E.due.disabled = E.method.value !== 'شيك'; E.bank.disabled = E.method.value === 'نقدي'; }; E.method.addEventListener('change', f._sync);
    }
    if (f.dataset.dep) { const g = debounce(async () => { $('[data-depout]', f).textContent = (await (await fetch('/fin-api/depreciation?' + new URLSearchParams({ cost: E.cost.value, salvage: E.salvage.value, life: E.life.value, date: E.date.value }))).json()).text; }, 200); f._sync = g; f.addEventListener('input', g); }
    if (f.dataset.purchase) {
      const say2 = debounce(async n => { out.textContent = 'التفقيط: ' + await words(n); out.hidden = false; }, 250);
      f._sync = () => { const G = $('.lines', f)._grid; if (!G) return; const b = r2(G.lines().reduce((a, l) => { const g = !l.code.trim() || l.code.trim() === '0'; return a + r2((val(l.qty) || (g ? 1 : 0)) * val(l.unit_cost)); }, 0)), v = r2(b * val(E.vat.value) / 100), w = r2(b * val(E.wht.value) / 100), n = r2(b + v - w); $('[data-ptot]', f).textContent = `قبل الضريبة ${fmt(b)}  +  ض.ق.م ${fmt(v)}  −  خصم ${fmt(w)}  =  صافي ${fmt(n)} ج.م`; say2(n); };
      E.deal.addEventListener('input', () => { const r = D.rates[E.deal.value.trim()]; if (r !== undefined) E.wht.value = r; f._sync(); }); [E.vat, E.wht].forEach(i => i.addEventListener('input', f._sync));
      f.addEventListener('keydown', e => { if (e.key === 'F2') { e.preventDefault(); e.stopPropagation(); e.target === E.supplier ? $('[data-pick]', f).click() : pickItem($('.lines', f)._grid); } });
    }
    if (E.kind && E.natid) {
      const kinds = () => { const k = +E.kind.value, o = k === 3; [E.customer, E.phone, E.natid].forEach(i => i.disabled = o); [E.main, E.sub, ...$$('[data-acc]', f)].forEach(i => i.disabled = !o); if (!o) { E.main.value = 'حساب العملاء'; E.sub.value = k === 2 ? 'عملاء تصدير' : k === 1 ? 'عملاء نقدي' : 'عملاء أجل'; } else { E.main.value = E.sub.value = ''; } sub(); };
      const sub = () => $('#dl-cashin-subs').replaceChildren(...(D.accounts[E.main.value.trim()] || []).map(v => el('option', { value: v }))); E.main.addEventListener('input', sub); E.kind.forEach(r => r.addEventListener('change', kinds)); f._sync = kinds; kinds();
      E.customer.addEventListener('change', async () => { const j = await (await fetch('/fin-api/customer?q=' + encodeURIComponent(E.customer.value))).json(); if (j.phone) E.phone.value = j.phone; });
      $$('[data-acc]', f).forEach(b => b.addEventListener('click', async () => { const isSub = b.dataset.acc === 'sub', m = E.main.value.trim(); if (isSub && !m) return toast('اختر الحساب الرئيسي الأول.', true); if (isSub && !(m in D.accounts) && !await ask(`الحساب الرئيسي «${m}» مش موجود في الشجرة — أضيفه الأول؟`)) return; const n = await ask(isSub ? `حساب فرعي تحت «${m}»:` : 'اسم الحساب الرئيسي:', true); if (!n || !n.trim()) return; const j = await send('/fin/fin_cash_in/account', { sub: isSub, main: m, name: n.trim() }); if (!j.ok) return toast(j.msg, true); D.accounts = j.accounts; $('#dl-mains').replaceChildren(...Object.keys(j.accounts).map(v => el('option', { value: v }))); (isSub ? E.sub : E.main).value = n.trim(); sub(); toast(j.msg); }));
    }
    f.addEventListener('input', () => { err.textContent = ''; });
    $('[data-clear]', f)?.addEventListener('click', () => { f.reset(); $$('.lines', f).forEach(l => l._grid.reset()); err.textContent = ''; f._sync?.(); });
    f.addEventListener('submit', async e => {
      e.preventDefault(); err.textContent = ''; const b = $('button.primary', f); if (b.disabled) return;
      if (f.dataset.import) return doImport(f, b, err);
      for (const i of $$('input[required]', f)) if (!i.value.trim()) { err.textContent = 'كمّل الخانة: ' + (i.closest('.ff')?.querySelector('label')?.innerText.replace('*', '').trim() || ''); i.focus(); return; }
      const d = Object.fromEntries(new FormData(f)); if (f._rid) d.rid = f._rid; d.ids = selIds(); if (d.scope === 'all') d.vis = visIds(); d.qs = QS(); const g = $('.lines', f)?._grid; if (g) d.lines = g.lines();
      if (f.dataset.confirm && !await ask(fill(f.dataset.confirm, { ...d, net: fmt(g?.net) }))) return;
      b.disabled = true; const j = await send(`/fin/${f.dataset.key}/${f.dataset.action}`, d); b.disabled = false; if (!j.ok) { err.textContent = j.msg; return; }
      if (j.ask) { f.closest('dialog')?.close(); if (await ask(j.ask)) window.open(j.open, '_blank'); } back(j.msg);
    });
  });
  async function doImport(f, b, err) {
    const fd = new FormData(); if (f._token) fd.append('token', f._token); else { if (!f.elements.file.files.length) { err.textContent = 'اختار ملف Excel الأول.'; return; } new FormData(f).forEach((v, k) => fd.append(k, v)); } fd.append('qs', location.search);
    b.disabled = true; const j = await send('/fin-api/import/' + f.dataset.import, null, fd); b.disabled = false; if (!j.ok) { err.textContent = j.msg; if (f._token) { f._token = null; $('.ipv', f).hidden = true; $('.fgrid', f).hidden = false; b.textContent = 'معاينة'; } return; }
    if (!j.preview) { f._token = null; return back(j.msg); } const p = j.preview, v = $('.ipv', f); f._token = p.token;
    v.replaceChildren(el('h4', { textContent: `«${p.page}»: هيتضاف ${p.new} جديد — وهيتحدّث ${p.updated}` + (p.n_err ? ` — ⚠ ${p.n_err} سطر مش هيتاخد` : '') }), ...p.errors.map(x => el('div', { className: 'er', textContent: '✗ ' + x })), ...p.rows.map(r => el('div', { textContent: (r[0] === 'جديد' ? '＋ ' : '✎ ') + r[0] + ': ' + r.slice(1).join(' — ') })));
    v.hidden = false; $('.fgrid', f).hidden = true; b.textContent = 'حفظ الاستيراد'; b.disabled = !(p.new || p.updated);
  }
  $$('dialog.fdlg').forEach(d => d.addEventListener('close', () => { const f = $('form[data-import]', d); if (f?._token) { const fd = new FormData(); fd.append('token', f._token); fd.append('cancel', '1'); f._token = null; send('/fin-api/import/' + f.dataset.import, null, fd); } }));

  /* ===== الفلاتر والتواريخ ===== */
  const F = $('#filters');
  if (F) {
    const go = () => F.requestSubmit(), all = $('#alld'), d1 = F.elements.d1, d2 = F.elements.d2, iso = d => d.toISOString().slice(0, 10), shift = (s, n) => { const d = new Date(s + 'T00:00:00Z'); d.setUTCDate(d.getUTCDate() + n); return iso(d); };
    const sync = () => { if (!all) return; d1.disabled = d2.disabled = all.checked; F.elements.all.value = all.checked ? 1 : 0; }; all?.addEventListener('change', () => { sync(); go(); });
    F.addEventListener('change', e => { if (e.target !== all && e.target.name && e.target.name !== 'q') go(); }); const q = F.elements.q;
    if (q) { q.addEventListener('input', debounce(() => { sessionStorage.setItem('fin-q', KEY); go(); }, 700)); if (sessionStorage.getItem('fin-q') === KEY) { sessionStorage.removeItem('fin-q'); q.focus(); q.setSelectionRange(q.value.length, q.value.length); } }
    $$('[data-day]', F).forEach(b => b.addEventListener('click', () => { const k = b.dataset.day; if (k === 'prev' || k === 'next') { if (all.checked) all.checked = false; else { const n = (Math.round((new Date(d2.value) - new Date(d1.value)) / 864e5) + 1) * (k === 'prev' ? -1 : 1); d1.value = shift(d1.value, n); d2.value = shift(d2.value, n); } } else { all.checked = false; d1.value = d2.value = shift($('.dr', F).dataset.today, +k); } sync(); go(); }));
  }
  $$('.ftabs button').forEach(b => b.addEventListener('click', () => { $$('.ftabs button').forEach(x => x.classList.toggle('on', x === b)); $$('.tcard').forEach(p => p.hidden = p.dataset.pane !== b.dataset.tab); current = null; count(); }));
  document.addEventListener('keydown', e => { if (e.key !== 'F2' || $('dialog[open]')) return; const p = document.activeElement?.parentElement?.querySelector?.('[data-pick]'); e.preventDefault(); p ? p.click() : JS.pickRows(); });
  count();
})();
