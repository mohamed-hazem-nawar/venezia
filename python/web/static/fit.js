/* سكرول لكل جدول + أعمدة متساوية بتملا العرض + قايمة بتتقفل */
(() => {
  const root = document.documentElement, small = () => innerWidth <= 1180;
  let saved = null; try { saved = localStorage.getItem('side'); } catch (e) {}
  root.classList.toggle('side-off', small() || saved === 'off');
  const wrap = t => {
    const p = t.parentElement;
    if (p.classList.contains('tw')) return;
    if (p.style.overflowX === 'auto' && p.children.length === 1) { p.style.overflowX = ''; p.classList.add('tw'); return; }
    const d = document.createElement('div'); d.className = 'tw'; p.insertBefore(d, t); d.appendChild(t);
  };
  const MAX = 360;
  /* كل عمود على قد كلامه، والمساحة الزيادة بترفع الأعمدة الأصغر لحد ما يتساووا */
  const fit = t => {
    const box = t.closest('.tw'), hs = t.tHead && t.tHead.rows[0] ? [...t.tHead.rows[0].cells].filter(h => h.offsetParent !== null) : [];
    if (!box || !box.clientWidth || hs.length < 2 || hs.some(h => h.colSpan > 1)) return;
    hs.forEach(h => { h.style.minWidth = ''; h.style.width = ''; }); t.style.width = 'auto';
    const w = hs.map(h => Math.ceil(h.getBoundingClientRect().width)), fixed = hs.map(h => /\bck\b|\bac\b/.test(h.className) || !h.textContent.trim());
    let extra = box.clientWidth - w.reduce((a, b) => a + b, 0) - 2; t.style.width = '100%';
    if (extra <= 0) return;
    const ix = w.map((_, i) => i).filter(i => !fixed[i]).sort((a, b) => w[a] - w[b]);
    for (let k = 0; k < ix.length && extra > 0; k++) {
      const next = k + 1 < ix.length ? w[ix[k + 1]] : Infinity, step = Math.min(next - w[ix[k]], Math.floor(extra / (k + 1)));
      for (let j = 0; j <= k; j++) w[ix[j]] += step; extra -= step * (k + 1); if (next === Infinity || step < next - w[ix[k]] && extra < k + 1) break;
    }
    hs.forEach((h, i) => { h.style.width = w[i] + 'px'; if (w[i] <= MAX) h.style.minWidth = w[i] + 'px'; });
  };
  const all = () => document.querySelectorAll('table.tbl').forEach(fit);
  const start = () => {
    document.querySelectorAll('table.tbl').forEach(wrap); all();
    /* كروت الاستيراد/الحذف/التعديل الجماعي بتبقى مقفولة سطر واحد فوق الجدول — دوسة على العنوان تفتحها */
    document.querySelectorAll('.content > .card > h2').forEach(h => {
      if (!/استيراد|حذف|جماعي/.test(h.textContent) || !h.parentElement.querySelector('form') || !document.querySelector('.content table.tbl')) return;
      const c = h.parentElement; c.classList.add('fold', 'shut'); h.tabIndex = 0; h.setAttribute('role', 'button');
      const tog = () => { c.classList.toggle('shut'); h.setAttribute('aria-expanded', !c.classList.contains('shut')); };
      h.setAttribute('aria-expanded', 'false'); h.onclick = tog; h.onkeydown = e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); tog(); } };
    });
    const bar = document.querySelector('.topbar');
    if (bar) {
      const b = document.createElement('button'); b.type = 'button'; b.className = 'menu-b'; b.textContent = '☰'; b.title = 'إخفاء / إظهار القايمة'; b.setAttribute('aria-label', b.title); bar.prepend(b);
      b.onclick = () => { const off = root.classList.toggle('side-off'); if (!small()) try { localStorage.setItem('side', off ? 'off' : 'on'); } catch (e) {} all(); };
    }
    document.addEventListener('click', e => { if (small() && !root.classList.contains('side-off') && !e.target.closest('.side,.menu-b')) root.classList.add('side-off'); });
    let tm; addEventListener('resize', () => { clearTimeout(tm); tm = setTimeout(all, 120); });
    addEventListener('beforeprint', () => document.querySelectorAll('table.tbl th').forEach(h => { h.style.width = h.style.minWidth = ''; }));
    addEventListener('afterprint', all);
    const act = document.querySelector('.side .item.active'); if (act) act.scrollIntoView({ block: 'center' });
  };
  document.readyState === 'loading' ? document.addEventListener('DOMContentLoaded', start) : start();
  /* العجلة فوق خانة رقم ماتغيّرش الرقم بالغلط */
  document.addEventListener('wheel', e => { const a = document.activeElement; if (a && a.type === 'number' && a.contains(e.target)) a.blur(); }, { passive: true });
})();
