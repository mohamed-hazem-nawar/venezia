"""تعديل كمية فاتورة تبع إذن صرف (قرار المستخدم 31-12-2026): المبيعات تعدّل لحد الاعتماد، والمخزن يوصله علم وورقة (رده اختياري)،
والفاتورة ماتبقاش نهائية غير بموافقة المراجع والمدير — بأي ترتيب. الرصيد بيتحرّك لما المخزن أو المراجع يأكد. (نفس Data/QtyReq.cs)"""
import datetime as dt

from sqlalchemy import func, or_, select, update

from . import db, services as sv
from .models import (Customer, Delivery, DeliveryLine, Invoice, Permit, PermitLine, QtyRequest as Q, StockMove)

WAIT, DONE, UNDO, OLD = "لسه متأكدتش", "اتأكدت", "رجعت زي ما كانت", "اتعدّلت تاني"
PL_STOCK, PL_LOST, PL_OUT = "سليمة في المخزن (ماتحملتش أو رجعت)", "اتكسرت أو ضاعت (الرصيد مايزيدش)", "الزيادة خرجت فعلًا"
NEED_REASON = "اكتب سبب تعديل الكمية"
LIVE = (WAIT, DONE)
_NS = {"synchronize_session": False}


def _rows(s, *where, limit=None, desc=False):
    q = (select(Q, Delivery, Invoice.number, Customer.name, Permit.number, Permit.channel).join(Delivery, Delivery.id == Q.delivery_id)
         .outerjoin(Invoice, Invoice.id == Delivery.invoice_id).outerjoin(Customer, Customer.id == Delivery.customer_id).outerjoin(Permit, Permit.id == Delivery.permit_id)
         .where(*where).order_by(Q.id.desc() if desc else Q.id))
    if limit: q = q.limit(limit)
    return [dict({c.name: getattr(r, c.name) for c in Q.__table__.columns}, line=r.delivery_line_id, old=r.old_boxes or 0, new=r.new_boxes or 0,
                 delivery=d.number, cp=d.cp_number, dstatus=d.status, invoice=inv or "", customer=cn or "", permit=pn or "", channel=ch or "local")
            for r, d, inv, cn, pn, ch in s.execute(q)]


def of(dids):
    """كل التعديلات السارية على إذون معينة."""
    dids = list(dids)
    if not dids: return []
    with db.session() as s: return _rows(s, Q.status.in_(LIVE), db.many(Q.delivery_id, dids))


def pending(dids): return [r for r in of(dids) if r["status"] == WAIT]


def my_channels(u):
    """موظف المبيعات يشوف قسمه بس؛ المدير والحسابات والمراجعة والمخزن يشوفوا الكل (None)."""
    h = lambda *p: any(sv.has_perm(u, x) for x in p)
    if not u or u.is_admin or h("reports", "permit_approve", "collections", "delivery_review", "invoice_issue", "warehouse_issue"): return None
    l = []
    if h("permits") and not h("export_sales") or not h("cash_sales", "export_sales"): l.append("local")
    if h("cash_sales"): l.append("cash")
    if h("export_sales"): l.append("export")
    return l


def log(u, days=60):
    with db.session() as s: l = _rows(s, Q.at >= dt.datetime.combine(dt.date.today() - dt.timedelta(days=days), dt.time()), limit=1500, desc=True)
    my = my_channels(u); return l if my is None else [r for r in l if r["channel"] in my]


def sync(s, did, lines, reason, user, is_admin=False):
    """بعد حفظ فاتورة تبع إذن (جوه نفس الحركة): يقارن كميتها بالمنصرف ويسجّل الفرق، أو يشيله لو رجعت زي ما كانت."""
    from .cycle import D_APPROVED, D_FIX, D_OUT, D_WAIT
    st = s.scalar(select(Delivery.status).where(Delivery.id == did)) or ""; pool = list(lines); ch = []
    dl = s.scalars(select(DeliveryLine).where(DeliveryLine.delivery_id == did).order_by(DeliveryLine.line_no)).all(); bx = lambda x: round(sv._f(x.get("boxes")), 3)
    for l in dl:
        v = next((x for x in pool if x["code"].strip() == l.code and abs(bx(x) - (l.boxes or 0)) < .001), None) or next((x for x in pool if x["code"].strip() == l.code), None)
        if v is not None: pool.remove(v)
        nb = bx(v) if v is not None else 0.0
        if abs(nb - (l.boxes or 0)) >= .001: ch.append((l, nb))
    if pool: raise ValueError(f"الصنف {pool[0]['code']} مش في إذن الصرف — الفاتورة دي تبع إذن، والأصناف اللي فيها بس هي اللي كميتها تتعدّل. الصنف الجديد بتصريح جديد.")
    pend = s.scalars(select(Q).where(Q.delivery_id == did, Q.status == WAIT).order_by(Q.id)).all()
    if len(pend) == len(ch) and all(any(p.delivery_line_id == l.id and abs(p.new_boxes - n) < .001 for p in pend) for l, n in ch): return False
    if st not in (D_WAIT, D_OUT, D_FIX):
        raise ValueError("المراجع اعتمد الإذن خلاص — الكمية اتقفلت. لو لازم تتعدل خلّيه يرجّعه للمبيعات." if st == D_APPROVED else f"الإذن حالته «{st}» — الكمية ماتتعدّلش.")
    reason = (reason or "").strip()
    if not reason: raise ValueError(NEED_REASON)
    old = {p.delivery_line_id: p.new_boxes for p in pend}
    s.execute(update(Q).where(Q.delivery_id == did, Q.status == WAIT).values(status=OLD).execution_options(**_NS))
    s.execute(update(Q).where(Q.delivery_id == did, Q.mgr == "no").values(mgr="old").execution_options(**_NS))

    def add(l, o, n, status):
        m = is_admin and status == WAIT
        s.add(Q(at=dt.datetime.now(), delivery_id=did, delivery_line_id=l.id, code=(l.code or "")[:40], name=(l.description or "")[:200], old_boxes=o, new_boxes=n, reason=reason[:300],
                user=user[:60], status=status, mgr="ok" if m else "", mgr_by=user[:60] if m else "", mgr_at=dt.datetime.now() if m else None))
    for l, n in ch: add(l, l.boxes or 0, n, WAIT)
    for lid, n in old.items():
        l = next((x for x in dl if x.id == lid), None)
        if l is not None and all(c.id != lid for c, _ in ch): add(l, n, l.boxes or 0, UNDO)
    return True


def settle(u, dids, place):
    """المخزن أو المراجع: الكميات اتأكدت — الإذن والتصريح والرصيد بيتظبطوا. place: {رقم التعديل: الناقص راح فين}."""
    if not (sv.has_perm(u, "warehouse_issue") or sv.has_perm(u, "delivery_review")): raise ValueError("التأكيد للمخزن أو المراجعة بس")
    dids = list(dict.fromkeys(dids)); det = []; n = 0; now = dt.datetime.now()
    with db.session() as s:
        for did in dids:
            qs = s.scalars(select(Q).where(Q.delivery_id == did, Q.status == WAIT).order_by(Q.id)).all()
            for r in qs:
                if r.new_boxes < r.old_boxes and place.get(r.id) not in (PL_STOCK, PL_LOST): raise ValueError(f"الصنف {r.code}: اختار الكمية الناقصة راحت فين")
            for r in qs:
                pl = PL_OUT if r.new_boxes > r.old_boxes else place[r.id]
                if s.execute(update(Q).where(Q.id == r.id, Q.status == WAIT).values(status=DONE, decided_by=u.username[:60], decided_at=now, place=pl).execution_options(**_NS)).rowcount != 1:
                    raise ValueError("حد تاني أكّد التعديل ده دلوقتي — حدّث الشاشة")
                s.refresh(r); det.append(f"{r.code}: {r.old_boxes:g}←{r.new_boxes:g} {pl}"); n += 1
            if qs: _apply(s, did, qs, u.username)
        nums = list(s.scalars(select(Delivery.number).where(Delivery.id.in_(dids)))); s.commit()
    if n: _audit(u, "تأكيد تعديل كمية", nums, "، ".join(det[:12]))
    return n


def _audit(u, act, nums, det=""):
    from . import audit
    audit.log(u.username, act, "، ".join(nums[:20]), details=det)


def _apply(s, did, reqs, user):
    from .cycle import D_CANCEL, P_APPROVED, P_DONE, P_PARTIAL, m2
    r3, r2 = sv.r3, sv.r2; d = s.get(Delivery, did)
    if d.status == D_CANCEL: raise ValueError(f"الإذن {d.number} ملغي")
    dl = {l.id: l for l in d.lines}
    for q in reqs:
        l = dl.get(q.delivery_line_id)
        if l is None or abs((l.boxes or 0) - q.old_boxes) >= .001: raise ValueError(f"الصنف {q.code}: كمية الإذن اتغيّرت — افتح الفاتورة واحفظها تاني")
        nb = q.new_boxes; nq = 0 if nb == 0 else (m2(nb, l.m_per_box) if l.m_per_box else r3(l.qty * nb / l.boxes)); fb, fq = r3(l.boxes - nb), r3(l.qty - nq)
        c = sv.calc_line(nq, l.unit_price, l.discount_pct, l.vat_rate)          # سطر الإذن بيفضل حتى لو بقى صفر، عشان لو الكمية رجعت تاني
        l.boxes, l.qty, l.net, l.vat, l.total = nb, nq, c["net"], c["vat"], c["total"]
        pl = s.get(PermitLine, l.permit_line_id) if l.permit_line_id else None
        if pl: pl.delivered_boxes = r3((pl.delivered_boxes or 0) - fb); pl.delivered_qty = r3((pl.delivered_qty or 0) - fq)
        if l.item_id:
            mv = lambda q_, b_, k: s.add(StockMove(date=dt.date.today(), item_id=l.item_id, warehouse_id=d.warehouse_id, qty=q_, boxes=b_, kind=k, notes=f"{d.cp_number} / {d.number} — عدّلها {q.user}"[:300], created_by=user))
            mv(fq, fb, "تعديل تسليم")
            if q.place == PL_LOST: mv(-fq, -fb, "هالك تحميل")
    t = sv.calc_totals([sv.calc_line(l.qty, l.unit_price, l.discount_pct, l.vat_rate) for l in d.lines])
    d.subtotal, d.discount, d.vat, d.total = t["subtotal"], t["discount"], t["vat"], t["total"]; d.boxes = r2(sum(l.boxes for l in d.lines)); d.meters = r2(sum(l.qty for l in d.lines))
    p = s.get(Permit, d.permit_id) if d.permit_id else None
    if p and p.status in (P_DONE, P_PARTIAL):        # المخزن يقدر يصرف الباقي بإذن جديد، أو يتقفل
        left = any(x.boxes - (x.delivered_boxes or 0) > .001 for x in p.lines); some = any((x.delivered_boxes or 0) > 1e-6 for x in p.lines)
        p.status = P_DONE if not left else P_PARTIAL if some else P_APPROVED


def _mgr_set(s, dids, v, note, user):
    if not dids: return 0
    return s.execute(update(Q).where(Q.mgr == "", Q.status.in_(LIVE), Q.delivery_id.in_(list(dids))).values(mgr=v, mgr_by=user[:60], mgr_at=dt.datetime.now(), note=(note or "")[:300]).execution_options(**_NS)).rowcount


def manager(u, dids, yes, note=""):
    """المدير: موافق أو رافض. الرفض بيرجّع الإذن للمبيعات بالسبب."""
    from .cycle import D_APPROVED, D_FIX, D_OUT
    note = (note or "").strip()
    if not u.is_admin: raise ValueError("الموافقة دي للمدير بس")
    if not yes and not note: raise ValueError("اكتب سبب الرفض")
    dids = list(dict.fromkeys(dids))
    with db.session() as s:
        if not _mgr_set(s, dids, "ok" if yes else "no", note, u.username): raise ValueError("مفيش تعديل مستني موافقة المدير هنا")
        nums = []
        for d in s.scalars(select(Delivery).where(Delivery.id.in_(dids))):
            nums.append(d.number)
            if not yes:
                if d.status in (D_OUT, D_APPROVED): d.status = D_FIX
                d.review_notes = f"المدير رفض تعديل الكمية: {note}"[:300]
        s.commit()
    _audit(u, "المدير وافق على تعديل كمية" if yes else "المدير رفض تعديل كمية", nums, note)


def before_review(dids, user, is_admin=False):
    """قبل اعتماد المراجع: كل تعديل لازم يتأكد، والمرفوض يرجع للمبيعات. لو المراجع هو المدير تبقى موافقة واحدة."""
    q = of(dids); no = lambda r: "، ".join(dict.fromkeys(x["delivery"] for x in r)); bad = [r for r in q if r["mgr"] == "no"]
    if bad: raise ValueError(f"المدير رفض تعديل الكمية في: {no(bad)} — رجّعها للمبيعات تتعدّل.")
    w = [r for r in q if r["status"] == WAIT]
    if w: raise ValueError(f"فيه كمية اتعدّلت ولسه متأكدتش في: {no(w)} — أكّدها من «تعديلات الكميات» وحدد الفرق راح فين، وبعدها اعتمد.")
    if is_admin and any(r["mgr"] == "" for r in q):
        with db.session() as s: _mgr_set(s, dids, "ok", "", user); s.commit()


def mgr_blocks(s, did):
    return bool(s.scalar(select(func.count(Q.id)).where(Q.delivery_id == did, Q.status.in_(LIVE), Q.mgr.in_(["", "no"]))))


def mgr_waiting(channel):
    from .cycle import D_APPROVED, deliveries_list
    return list(dict.fromkeys(r["delivery"] for r in of([d["id"] for d in deliveries_list(None, None, D_APPROVED, channel=channel)]) if r["mgr"] in ("", "no")))


def resent(s, did): s.execute(update(Q).where(Q.delivery_id == did, Q.mgr == "no").values(mgr="").execution_options(**_NS))


def drop(s, did, new_invoice=True):
    """فاتورة جديدة للإذن: التعديلات اللي متأكدتش راحت مع القديمة. إلغاء الإذن: كله راح."""
    s.execute(update(Q).where(Q.delivery_id == did, Q.status.in_([WAIT] if new_invoice else LIVE)).values(status=UNDO if new_invoice else OLD).execution_options(**_NS))


def _key(u): return f"qty_seen_{u.id}"


def _int(v): return int(v) if str(v or "").strip().isdigit() else 0


def news(u):
    """المدير: اللي مستني موافقته + الجديد. المخزن والمراجعة: الجديد للعلم. الموظف: رد المدير على تعديله."""
    if not u: return []
    w = [(Q.user == u.username) & (Q.seen == 0) & Q.mgr.in_(["ok", "no"]) & (Q.mgr_by != u.username)]
    if u.is_admin: w.append(Q.status.in_(LIVE) & (Q.mgr == ""))
    if sv.has_perm(u, "warehouse_issue") or sv.has_perm(u, "delivery_review"): w.append((Q.id > _int(sv.get_setting(_key(u), "0"))) & (Q.status != OLD) & (Q.user != u.username))
    with db.session() as s: return _rows(s, or_(*w), limit=1000, desc=True)


def seen(u, rows):
    if not rows: return
    m = max(r["id"] for r in rows)
    if sv.has_perm(u, "warehouse_issue") or sv.has_perm(u, "delivery_review"): sv.set_settings({_key(u): str(max(m, _int(sv.get_setting(_key(u), "0"))))})
    with db.session() as s: s.execute(update(Q).where(Q.user == u.username, Q.mgr != "", Q.id <= m).values(seen=1)); s.commit()


def mgr_text(r):
    if r["status"] in (UNDO, OLD): return "—"
    return {"ok": f"وافق ✓ ({r['mgr_by']})", "no": f"رفض ✗ ({r['mgr_by']}): {r['note']}", "old": "اترفض واتعدّل"}.get(r["mgr"], "لسه")


def st_text(r): return f"{r['place'].split(' (')[0]} — {r['decided_by']}" if r["status"] == DONE else r["status"]
