"""طلب الشراء (طلب المستخدم 1-1-2027): ورقة داخلية — القسم الطالب واسم الطالب والأصناف بالرصيد والكمية.
فاتورة المشتريات مش مستنياه ولا بتتوقف عليه. (نفس Data/PurReq.cs)"""
import datetime as dt

from sqlalchemy import delete, func, or_, select, update

from . import db, services as sv, warehouses as wh
from .models import Employee, Item, PurchaseRequest as R, PurchaseRequestLine as L

OPEN, DONE, OFF = "مفتوح", "اتشترى", "ملغي"
HEAD = ["القسم الطالب", "اسم الطالب", "التاريخ", "المخزن", "كود الصنف", "اسم الصنف", "الوحدة", "الكمية", "ملاحظات"]
WHS = [n for k, n in wh.KIND_LABELS.items() if k not in ("finished", "export")] + ["أخرى"]


def can_edit(u): return sv.has_perm(u, "warehouses") or sv.has_perm(u, "settings")


def _chk(u):
    if not can_edit(u): raise ValueError("مالكش صلاحية على طلبات الشراء")


def _audit(u, a, t, d=""):
    from . import audit
    audit.log(u.username, a, t, details=d)


def item(whname, code):
    """(الاسم، الوحدة، رصيد الصنف في مخزن الطلب)."""
    k = next((k for k, n in wh.KIND_LABELS.items() if n == whname), None); unit = wh.KIND_UNIT.get(k, ""); w = wh.wh_by_kind(k) if k else None
    with db.session() as s:
        it = s.scalar(select(Item).where(Item.code == code)) if code else None
        if not it: return "", unit, 0.0
        if not w: return it.name, unit, 0.0
        q, b = sv._stock_of(s, it.id, w["id"]); return it.name, unit, b or q


def _put(s, rid, rows):
    s.execute(delete(L).where(L.request_id == rid))
    for x in rows: s.add(L(request_id=rid, code=x.get("code", "")[:40], name=x["name"][:200], unit=(x.get("unit") or "")[:30], stock=x.get("stock") or 0, qty=x["qty"], notes=(x.get("notes") or "")[:200]))


def _ins(s, d, dept, who, w, notes, rows, user):
    no = db.next_number(s, "pr_next", "PR", R, R.number, sep=""); r = R(number=no, date=d, dept=dept[:100], requester=who[:100], wh=w[:80], notes=(notes or "")[:300], status=OPEN, user=user[:60]); s.add(r); s.flush(); _put(s, r.id, rows); s.flush(); return r.id, no


def save(u, rid, d, dept, who, w, notes, rows):
    """rows: [{code, name, unit, stock, qty, notes}] — بيرجّع (id، الرقم)."""
    _chk(u); dept, who = (dept or "").strip(), (who or "").strip()
    if not dept: raise ValueError("اكتب القسم الطالب")
    if not who: raise ValueError("اكتب اسم الطالب من القسم")
    if not rows: raise ValueError("ضيف صنف واحد على الأقل")
    for x in rows:
        if not (x.get("name") or "").strip(): raise ValueError("فيه سطر من غير اسم صنف")
        if (x.get("qty") or 0) <= 0: raise ValueError(f"اكتب كمية «{x['name']}»")
    with db.session() as s:
        if not rid: rid, no = _ins(s, d, dept, who, w, notes, rows, u.username)
        else:
            if s.execute(update(R).where(R.id == rid, R.status == OPEN).values(date=d, dept=dept[:100], requester=who[:100], wh=w[:80], notes=(notes or "")[:300]).execution_options(synchronize_session=False)).rowcount != 1:
                raise ValueError(f"الطلب حالته «{s.get(R, rid).status}» — ماينفعش يتعدّل")
            _put(s, rid, rows); no = s.scalar(select(R.number).where(R.id == rid))
        s.commit()
    _audit(u, "طلب شراء", no, f"{dept} — {who} — {len(rows)} صنف"); return rid, no


def _d(o): return {c.name: getattr(o, c.name) for c in o.__table__.columns}


def get(rid):
    with db.session() as s:
        r = s.get(R, rid)
        if not r: raise ValueError("الطلب مش موجود")
        return dict(_d(r), lines=[_d(x) for x in s.scalars(select(L).where(L.request_id == rid).order_by(L.id))])


def rows(d1=None, d2=None, status="", q=""):
    with db.session() as s:
        st = select(R)
        if d1: st = st.where(R.date >= d1)
        if d2: st = st.where(R.date <= d2)
        if status: st = st.where(R.status == status)
        if q: st = st.where(or_(*[c.contains(q) for c in (R.number, R.dept, R.requester, R.notes, R.done_ref)]) | R.id.in_(select(L.request_id).where(L.code.contains(q) | L.name.contains(q))))
        out = [_d(r) for r in s.scalars(st.order_by(R.id.desc()).limit(3000))]; by = {}
        if out:
            for x in s.scalars(select(L).where(L.request_id >= out[-1]["id"], L.request_id <= out[0]["id"]).order_by(L.id)): by.setdefault(x.request_id, []).append(_d(x))
    for r in out: l = r["lines"] = by.get(r["id"], []); r["n"] = len(l); r["items"] = "، ".join(f"{x['name']} ({x['qty']:g})" for x in l[:6]) + (" …" if len(l) > 6 else "")
    return out


def bought(u, rid, ref=""):
    _close(u, rid, DONE, dict(done_ref=(ref or "").strip()[:60]), "طلب شراء اتشترى", ref)


def cancel(u, rid, why):
    if not (why or "").strip(): raise ValueError("اكتب سبب الإلغاء")
    _close(u, rid, OFF, dict(reason=why.strip()[:200]), "إلغاء طلب شراء", why)


def _close(u, rid, st, vals, act, det):
    _chk(u)
    with db.session() as s:
        if s.execute(update(R).where(R.id == rid, R.status == OPEN).values(status=st, **vals).execution_options(synchronize_session=False)).rowcount != 1: raise ValueError("الطلب ده مش مفتوح")
        no = s.scalar(select(R.number).where(R.id == rid)); s.commit()
    _audit(u, act, no, det)


def depts():
    with db.session() as s: return sorted({x for x in [*s.scalars(select(R.dept).distinct()), *s.scalars(select(Employee.form_emp).distinct())] if x})


def importer(u):
    """السطور اللي ليها نفس القسم والطالب والتاريخ والمخزن بتبقى طلب واحد."""
    def go(path, apply):
        _chk(u); errors, g = [], {}; norm = lambda t: str(t).replace("أ", "ا").replace("إ", "ا").replace("ة", "ه").strip()
        for n, r in enumerate(sv._rows(path, HEAD), start=2):
            p = lambda *k: next((sv._t(r.get(x)) for x in k if sv._t(r.get(x))), ""); dp, wo, w, c, nm = p("القسم الطالب", "القسم"), p("اسم الطالب", "اسم الموظف من القسم الطالب"), p("المخزن") or "أخرى", p("كود الصنف", "الكود"), p("اسم الصنف", "الصنف")
            f = next((x for x in WHS if norm(x) == norm(w)), None) or next((x for x in WHS if norm(w) in norm(x)), None); q = sv._f(r.get("الكمية"))
            if not f: errors.append(f"سطر {n}: المخزن «{w}» مش معروف"); continue
            if not dp or not wo: errors.append(f"سطر {n}: القسم أو اسم الطالب فاضي"); continue
            name, unit, bal = item(f, c) if c else ("", item(f, "")[1], 0.0); nm = nm or name
            if not nm: errors.append(f"سطر {n}: " + (f"الكود «{c}» مش موجود ومفيش اسم" if c else "اسم الصنف فاضي")); continue
            if q <= 0: errors.append(f"سطر {n}: الكمية مش مظبوطة ({nm})"); continue
            try: d = sv.strict_date(r.get("التاريخ"), dt.date.today())
            except ValueError as e: errors.append(f"سطر {n}: {e}"); continue
            g.setdefault((dp, wo, d, f), []).append(dict(code=c, name=nm, unit=p("الوحدة") or unit, stock=bal, qty=q, notes=p("ملاحظات")))
        if apply:
            with db.session() as s:
                for (dp, wo, d, f), l in g.items(): _ins(s, d, dp, wo, f, "", l, u.username)
                s.commit()
            _audit(u, "استيراد طلبات شراء", f"{len(g)} طلب")
        return dict(new=len(g), updated=0, errors=errors, preview=[f"＋ طلب: {k[0]} — {k[1]} — {k[2]:%d/%m/%Y} — {len(l)} صنف" for k, l in g.items()])
    return go
