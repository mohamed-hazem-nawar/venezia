"""إضافات مخزن الإنتاج (موافقة المستخدم 1-1-2027): صرف/إضافة داخلي (شنفرة)، حفظ الأرصدة اليومي، بيان الإنتاج التام بالمتر
(المقاس × الفرز)، وشهادة مسحوبات عميل. (نفس Data/WhDay.cs)"""
import datetime as dt

from sqlalchemy import delete, func, select

from . import db, services as sv
from .models import Customer, DailyBalance as B, Delivery, Invoice, InvoiceLine, Item, Permit, StockMove as M

IN_CH, IN_RT, OUT_CH, OUT_IN = "إضافة داخلية — شنفرة", "إضافة داخلية — مردودات مصنع", "صرف داخلي — شنفرة", "صرف داخلي — داخل المصنع"
INTERNAL = [OUT_CH, OUT_IN, IN_CH, IN_RT]
r3 = sv.r3


def _chk(u):
    if not sv.has_perm(u, "warehouses"): raise ValueError("مالكش صلاحية على المخازن")


def _audit(u, a, t, d=""):
    from . import audit
    audit.log(u.username, a, t, details=d)


def _pair(s, iid, q, b, only):
    """الإنتاج التام: لو اتكتب كراتين بس المتر بيتحسب من سعة الكرتونة (والعكس)."""
    if only: return q or b, b or q
    mpb = s.scalar(select(Item.meters_per_box).where(Item.id == iid)) or 0
    if mpb:
        from .cycle import m2
        q = q or m2(b, mpb); b = b or r3(q / mpb)
    return q, b


def add_internal(u, wid, kind, d, rows, who="", notes=""):
    """إذن داخلي برقم لوحده (IO-) بكذا صنف: كلهم أو ولا واحد، والصرف مايعدّيش الرصيد. rows: [{item_id, code, boxes, qty}]."""
    _chk(u)
    if kind not in INTERNAL: raise ValueError("اختار نوع الإذن")
    if not rows: raise ValueError("ضيف صنف واحد على الأقل")
    if any((x.get("boxes") or 0) < 0 or (x.get("qty") or 0) < 0 or not (x.get("boxes") or x.get("qty")) for x in rows): raise ValueError("اكتب كمية لكل صنف")
    only = sv._counts_only(wid); out = kind in (OUT_CH, OUT_IN); nt = " — ".join(x for x in ((who or "").strip(), (notes or "").strip()) if x)
    with db.session() as s:
        no = db.next_number(s, "io_next", "IO", M, M.ref_no)
        for x in rows:
            q, b = x.get("qty") or 0, x.get("boxes") or 0
            if out: q, b = (-v for v in sv.take_out(s, x["item_id"], wid, q, b, only))
            else: q, b = _pair(s, x["item_id"], q, b, only)
            s.add(M(date=d, item_id=x["item_id"], warehouse_id=wid, qty=q, boxes=b, kind=kind, notes=nt[:300], ref_no=no, created_by=u.username)); s.flush()
        s.commit()
    _audit(u, "إذن داخلي", no, f"{kind} — {len(rows)} صنف"); return no


def cancel_internal(u, wid, no, why):
    """إلغاء الإذن الداخلي كله (بينزل «المحذوفات»). الإضافة اللي اتصرف منها ماتتلغيش."""
    _chk(u); why = (why or "").strip()
    if not why: raise ValueError("اكتب سبب الإلغاء")
    from . import trash
    a = trash.USER.set(u.username); b = trash.REASON.set(why)
    try:
        with db.session() as s:
            l = s.scalars(select(M).where(M.warehouse_id == wid, M.ref_no == no, M.kind.in_(INTERNAL))).all()
            if not l: raise ValueError("الإذن مش موجود (يمكن اتلغى)")
            for m in l:
                if (m.boxes or 0) > 0 or (m.qty or 0) > 0:
                    q, x = sv._stock_of(s, m.item_id, wid)
                    if x - (m.boxes or 0) < -.001 or q - (m.qty or 0) < -.001: raise ValueError(f"الصنف {s.get(Item, m.item_id).code} اتصرف من الكمية دي — لو اتلغى الإذن رصيده هيبقى بالسالب")
            for m in l: s.delete(m)
            s.commit()
    finally: trash.REASON.reset(b); trash.USER.reset(a)
    _audit(u, "إلغاء إذن داخلي", no, why)


def note_internal(u, wid, no, notes):
    """البيان بس: الكميات مقفولة (الغلط بيتلغي ويتعمل إذن صح)."""
    _chk(u)
    with db.session() as s:
        l = s.scalars(select(M).where(M.warehouse_id == wid, M.ref_no == no, M.kind.in_(INTERNAL))).all()
        if not l: raise ValueError("الإذن مش موجود (يمكن اتلغى)")
        for m in l: m.notes = (notes or "").strip()[:300]
        s.commit()
    _audit(u, "تعديل بيان إذن داخلي", no, notes)


def internal_moves(wid, kind="", d1=None, d2=None, q=""):
    with db.session() as s:
        st = select(M, Item).join(Item, Item.id == M.item_id).where(M.warehouse_id == wid, M.kind.in_([kind] if kind else INTERNAL))
        if d1: st = st.where(M.date >= d1)
        if d2: st = st.where(M.date <= d2)
        if q: st = st.where(db.hit(q, Item.code) | db.hit(q, Item.name) | db.hit(q, M.ref_no) | db.hit(q, M.notes))
        return [dict(id=m.id, number=m.ref_no, date=m.date, kind=m.kind, code=i.code, name=i.name, size=i.size, sorting=i.sorting, boxes=abs(m.boxes or 0), qty=abs(m.qty or 0), notes=m.notes, user=m.created_by, out=m.kind in (OUT_CH, OUT_IN))
                for m, i in s.execute(st.order_by(M.date.desc(), M.id.desc()).limit(3000))]


# ------------------------------------------------------------------ الأرصدة اليومية
def _bal_at(s, wid, d):
    q = select(Item.id, Item.code, Item.name, Item.size, Item.sorting, func.sum(M.boxes), func.sum(M.qty)).join(M, M.item_id == Item.id).where(M.warehouse_id == wid, M.date <= d).group_by(Item.id, Item.code, Item.name, Item.size, Item.sorting).order_by(Item.code)
    return [dict(id=a, code=c, name=n, size=z, sorting=f, boxes=r3(b or 0), qty=r3(q_ or 0)) for a, c, n, z, f, b, q_ in s.execute(q)]


def save_day(u, wid, d):
    """بيحفظ أرصدة اليوم زي ما هي دلوقتي؛ حفظ تاني لنفس اليوم بيحل محل الأول."""
    _chk(u)
    if d > dt.date.today(): raise ValueError("ماينفعش تحفظ أرصدة يوم لسه ماجاش")
    with db.session() as s:
        l = _bal_at(s, wid, d)
        if not l: raise ValueError("مفيش أصناف ليها حركة في المخزن لحد اليوم ده")
        s.execute(delete(B).where(B.warehouse_id == wid, B.date == d)); now = dt.datetime.now()
        s.add_all([B(date=d, warehouse_id=wid, item_id=r["id"], boxes=r["boxes"], qty=r["qty"], by_user=u.username[:60], at=now) for r in l]); s.commit()
    _audit(u, "حفظ الأرصدة اليومي", f"{d:%d/%m/%Y}", f"مخزن {wid} — {len(l)} صنف"); return len(l)


def days(wid):
    with db.session() as s:
        return [dict(id=str(d), date=d, n=n, boxes=b or 0, qty=q or 0, by=u, at=a) for d, n, b, q, u, a in s.execute(select(B.date, func.count(B.id), func.sum(B.boxes), func.sum(B.qty), func.max(B.by_user), func.max(B.at)).where(B.warehouse_id == wid).group_by(B.date).order_by(B.date.desc()))]


def day(wid, d, q=""):
    """المحفوظ لليوم، وجنبه رصيد نفس اليوم من الحركات دلوقتي (الفرق = حركة اتسجلت أو اتعدلت بتاريخ قديم بعد الحفظ)."""
    with db.session() as s:
        l = [dict(id=i.id, code=i.code, name=i.name, size=i.size, sorting=i.sorting, boxes=b.boxes or 0, qty=b.qty or 0) for b, i in s.execute(select(B, Item).join(Item, Item.id == B.item_id).where(B.warehouse_id == wid, B.date == d).order_by(Item.code))]
        if not l: return []
        now = {r["id"]: r for r in _bal_at(s, wid, d)}
    have = {r["id"] for r in l}; l += [dict(r, boxes=0.0, qty=0.0) for r in now.values() if r["id"] not in have and (r["boxes"] or r["qty"])]
    for r in l: n = now.get(r["id"], {}); r["nboxes"], r["nqty"] = n.get("boxes", 0), n.get("qty", 0); r["diff"] = r3((r["nboxes"] - r["boxes"]) or (r["nqty"] - r["qty"]))
    return [r for r in l if not q or q in r["code"] or q in (r["name"] or "")]


# ------------------------------------------------------------------ بيان الإنتاج التام بالمتر
DAY = ["prod", "internal_in", "ret", "local", "export", "internal_out", "other"]


def statement(wid, a, b):
    """المقاس × الفرز بالمتر: أول الفترة + إنتاج + إضافة داخلي + مرتجع − محلي − تصدير − داخلي ± أخرى = آخر الفترة."""
    from .costing import NOT_PRODUCTION
    g = {}

    def of(z, f): k = ((z or "").strip() or "—", (f or "").strip() or "—"); return g.setdefault(k, dict(size=k[0], sorting=k[1], open=0.0, **{x: 0.0 for x in DAY}))
    with db.session() as s:
        ch = dict(s.execute(select(Delivery.number, Permit.channel).join(Permit, Permit.id == Delivery.permit_id)).all()); ic = dict(s.execute(select(Invoice.id, Invoice.channel)).all())
        for z, f, q in s.execute(select(Item.size, Item.sorting, func.sum(M.qty)).join(M, M.item_id == Item.id).where(M.warehouse_id == wid, M.date < a).group_by(Item.size, Item.sorting)): of(z, f)["open"] += q or 0
        for z, f, k, n, inv, q in s.execute(select(Item.size, Item.sorting, M.kind, M.notes, M.invoice_id, M.qty).join(Item, Item.id == M.item_id).where(M.warehouse_id == wid, M.date >= a, M.date <= b)):
            k = k or ""; q = q or 0; p = (n or "").split(" / "); side = lambda c: "export" if c == "export" else "local"
            c = ("internal_out" if k in (OUT_CH, OUT_IN) else "internal_in" if k in (IN_CH, IN_RT) else "ret" if "مرتجع" in k
                 else side(ch.get(p[1].strip() if len(p) > 1 else "")) if k in ("صرف تسليم", "إلغاء صرف", "استرجاع صرف") else side(ic.get(inv)) if inv or k == "مبيعات"
                 else "prod" if q > 0 and not any(x in k for x in NOT_PRODUCTION) else "other")
            of(z, f)[c] += -q if c in ("local", "export", "internal_out") else q
    for r in g.values():
        for k in DAY + ["open"]: r[k] = r3(r[k])
        r["close"] = r3(r["open"] + r["prod"] + r["internal_in"] + r["ret"] - r["local"] - r["export"] - r["internal_out"] + r["other"])
    o = {"أول": 0, "ثاني": 1, "تجاري": 2, "رابع": 3}
    return sorted((r for r in g.values() if any(r[k] for k in DAY + ["open"])), key=lambda r: (r["size"], o.get(sv.canon_sorting(r["sorting"]), 4)))


# ------------------------------------------------------------------ شهادة مسحوبات عميل
def customer_cert(cid, a, b):
    """فواتيره النهائية ناقص مرتجعاته في الفترة، مجمّعة بالمقاس والفرز."""
    with db.session() as s:
        c = s.get(Customer, cid); inv = s.scalars(select(Invoice).where(Invoice.customer_id == cid, Invoice.status == "نهائية", Invoice.date >= a, Invoice.date <= b)).all()
        if not inv: raise ValueError("العميل ده مالوش فواتير نهائية في الفترة دي")
        if len({i.currency or "EGP" for i in inv}) > 1: raise ValueError("فواتير الفترة دي فيها جنيه ودولار — اختار فترة بعملة واحدة")
        g = {}; sg = lambda i: 1 if i.kind == "sale" else -1
        for i in inv:
            for l in i.lines: r = g.setdefault((l.size or "", l.sorting or ""), [0.0, 0.0, 0.0]); r[0] += sg(i) * (l.boxes or 0); r[1] += sg(i) * (l.qty or 0); r[2] += sg(i) * (l.net or 0)
        t = lambda f: round(sum(sg(i) * f(i) for i in inv), 2)
        return dict(name=c.name, tax_id=c.tax_id, invoices=sum(sg(i) > 0 for i in inv), currency=inv[0].currency or "EGP", meters=r3(sum(x[1] for x in g.values())), net=t(lambda i: (i.subtotal or 0) - (i.discount or 0)), vat=t(lambda i: i.vat or 0), total=t(lambda i: i.total or 0),
                    rows=[dict(size=k[0], sorting=k[1], boxes=r3(v[0]), qty=r3(v[1]), net=round(v[2], 2)) for k, v in sorted(g.items())])
