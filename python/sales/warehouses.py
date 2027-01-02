"""خدمات المخازن الموحّدة — الستة مخازن (إنتاج تام / قطع غيار / كرتون / مهمات تعبئة / مواد خام / زيوت وشحومات).
كل الحركات على StockMove (qty = متر مربع للمنتجات أو كمية عامة، boxes = كراتين/عدد). الرصيد = مجموع الكميات.
الوارد موجب والمنصرف سالب. بيعتمد على نفس جدول الحركات اللي المبيعات بتخصم منه، فمفيش ازدواج."""
import datetime as dt
import re
from sqlalchemy import case, func, or_, select
from . import db
from .models import StockMove, Item, Warehouse

KIND_LABELS = {"finished": "مخزن الإنتاج التام", "export": "مخزن التصدير", "spare": "مخزن قطع الغيار", "carton": "مخزن الكرتون",
               "packaging": "مخزن مهمات التعبئة والتغليف", "raw": "مخزن المواد الخام", "oils": "مخزن الزيوت والشحومات"}
# وحدة العرض الأساسية لكل مخزن (الإنتاج التام بالكراتين + متر، الباقي بالعدد/الكمية)
KIND_UNIT = {"finished": "كرتونة", "export": "كرتونة", "spare": "عدد", "carton": "كرتونة", "packaging": "وحدة", "raw": "طن/كجم", "oils": "لتر/عدد"}


def _r2(x): return round(float(x or 0), 2)
def _r3(x): return round(float(x or 0), 3)


def all_warehouses():
    """الستة مخازن مرتّبة [{id,name,kind,sort}]."""
    with db.session() as s:
        return [dict(id=w.id, name=w.name, kind=w.kind or "", sort=w.sort or 0)
                for w in s.scalars(select(Warehouse).order_by(Warehouse.sort, Warehouse.id))]


def wh_by_kind(kind):
    with db.session() as s:
        w = s.scalar(select(Warehouse).where(Warehouse.kind == kind))
        return dict(id=w.id, name=w.name, kind=w.kind or "", sort=w.sort or 0) if w else None


def summary(wid, low_level=10):
    """كروت اللوحة: إجمالي الأصناف المكوّدة / أصناف بها رصيد / إجمالي الكميات / منخفضة / نافدة + وارد ومنصرف اليوم."""
    today = dt.date.today()
    with db.session() as s:
        # أرصدة الأصناف في المخزن
        rows = s.execute(select(StockMove.item_id, func.sum(StockMove.qty), func.sum(StockMove.boxes))
                         .where(StockMove.warehouse_id == wid).group_by(StockMove.item_id)).all()
        n_items = len(rows)
        total_qty = _r2(sum(r[1] or 0 for r in rows)); total_boxes = _r2(sum(r[2] or 0 for r in rows))
        low = sum(1 for r in rows if 0 < (r[2] or r[1] or 0) <= low_level and (r[1] or 0) > -0.001)
        out = sum(1 for r in rows if abs(r[1] or 0) < 0.001 and abs(r[2] or 0) < 0.001)
        neg = sum(1 for r in rows if (r[1] or 0) < -0.001 or (r[2] or 0) < -0.001)
        tin = s.execute(select(func.coalesce(func.sum(StockMove.boxes), 0)).where(
            StockMove.warehouse_id == wid, StockMove.date == today, or_(StockMove.qty > 0, StockMove.boxes > 0))).scalar()
        tout = s.execute(select(func.coalesce(func.sum(StockMove.boxes), 0)).where(
            StockMove.warehouse_id == wid, StockMove.date == today, or_(StockMove.qty < 0, StockMove.boxes < 0))).scalar()
    return dict(n_items=n_items, total_qty=total_qty, total_boxes=total_boxes, low=low, out=out, neg=neg,
                today_in=_r2(tin), today_out=_r2(abs(tout or 0)))


def _moves_where(sel, wid, direction, d1, d2, q):
    sel = sel.where(StockMove.warehouse_id == wid)
    if direction == "in": sel = sel.where(or_(StockMove.qty > 0, StockMove.boxes > 0))
    elif direction == "out": sel = sel.where(or_(StockMove.qty < 0, StockMove.boxes < 0))
    if d1: sel = sel.where(StockMove.date >= d1)
    if d2: sel = sel.where(StockMove.date <= d2)
    m = re.fullmatch(r"(?:IN|OUT)-(\d{1,9})", (q or "").strip().upper())               # رقم الإذن اللي ظاهر في الجدول
    if m: sel = sel.where(or_(StockMove.id == int(m[1]), db.hit(q, StockMove.ref_no)))
    elif q: sel = sel.where(or_(db.hit(q, Item.code), db.hit(q, Item.name), db.hit(q, StockMove.notes),
                              db.hit(q, StockMove.kind), db.hit(q, StockMove.supplier), db.hit(q, StockMove.ref_no)))
    return sel


def move_totals(wid, direction=None, d1=None, d2=None, q=""):
    """إجماليات كل الحركات (مش المعروض بس — الجدول آخره 1000 سطر): count, in, out, value"""
    b, c = func.coalesce(StockMove.boxes, 0), func.coalesce(StockMove.unit_cost, 0)
    with db.session() as s:
        n, i, o, v = s.execute(_moves_where(select(func.count(StockMove.id), func.sum(case((b > 0, b), else_=0)), func.sum(case((b < 0, -b), else_=0)),
                                                   func.sum(func.abs(case((b != 0, b), else_=func.coalesce(StockMove.qty, 0))) * c)).join(Item, StockMove.item_id == Item.id), wid, direction, d1, d2, q)).one()
    return dict(count=n or 0, tin=_r2(i), tout=_r2(o), value=_r2(v))


def doc_no(mid, qty, boxes, ref=""):
    """رقم إذن الحركة: رقم الفاتورة/الإذن لو مكتوب، وإلا IN-/OUT- ورقم الحركة — نفس الرقم في كل التابات."""
    return ref or f"{'OUT' if (qty or 0) < 0 or (boxes or 0) < 0 else 'IN'}-{mid}"


def stamp(wid):
    """بصمة حركات المخزن: لو اتغيّرت التابات التانية بتعيد حساب أرقامها."""
    with db.session() as s: return tuple(s.execute(select(func.count(StockMove.id), func.max(StockMove.id), func.sum(StockMove.qty), func.sum(StockMove.boxes)).where(StockMove.warehouse_id == wid)).one()) + (dt.date.today(),)


def moves(wid, direction=None, d1=None, d2=None, q="", limit=1000):
    """حركات المخزن للعرض (إذون إضافة / صرف / سجل تدقيق).
    direction: 'in' وارد موجب / 'out' منصرف سالب / None الكل."""
    with db.session() as s:
        sel = (select(StockMove.id, StockMove.date, StockMove.kind, StockMove.qty, StockMove.boxes,
                      StockMove.notes, StockMove.created_by, StockMove.created_at,
                      Item.code, Item.name, Item.size, StockMove.supplier, StockMove.ref_no, StockMove.unit_cost)
               .join(Item, StockMove.item_id == Item.id).order_by(StockMove.date.desc(), StockMove.id.desc()).limit(limit))
        sel = _moves_where(sel, wid, direction, d1, d2, q)
        out = []
        for r in s.execute(sel):
            boxes = _r3(r[4]); cost = _r2(r[13])
            out.append(dict(id=r[0], date=r[1], kind=r[2], qty=_r3(r[3]), boxes=boxes, notes=r[5] or "",
                            user=r[6] or "", at=r[7], code=r[8], name=r[9], size=r[10] or "",
                            supplier=r[11] or "", ref_no=r[12] or "", unit_cost=cost,
                            value=_r2(abs(boxes or r[3] or 0) * cost),
                            number=doc_no(r[0], r[3], r[4], r[12])))
        return out


def balances(wid, q="", status=""):
    """أرصدة وجرد المخزن: [{code,name,size,group,unit,opening,qty,boxes,state}]."""
    with db.session() as s:
        sel = (select(Item.id, Item.code, Item.name, Item.size, Item.kind,
                      func.sum(StockMove.qty), func.sum(StockMove.boxes))
               .join(Item, StockMove.item_id == Item.id)
               .where(StockMove.warehouse_id == wid)
               .group_by(Item.id, Item.code, Item.name, Item.size, Item.kind)
               .order_by(Item.code))
        if q: sel = sel.where(or_(db.hit(q, Item.code), db.hit(q, Item.name)))
        rows = []
        for r in s.execute(sel):
            qty = _r3(r[5]); boxes = _r3(r[6])
            st = "سالب" if qty < -0.001 or boxes < -0.001 else "نافد" if (abs(qty) < 0.001 and abs(boxes) < 0.001) else ("منخفض" if (boxes or qty) <= 10 else "متوفر")
            if status and st != status: continue
            rows.append(dict(item_id=r[0], code=r[1], name=r[2], size=r[3] or "", group=r[4] or "",
                             qty=qty, boxes=boxes, state=st))
        return rows


def bin_card(item_id, wid, d1=None, d2=None):
    """كارتة الصنف (Bin Card): رصيد افتتاحي + حركات تراكمية (وارد/منصرف/رصيد).
    الرصيد الأساسي بوحدة المخزن (كرتونة/عدد = boxes)، والمتر م² (qty) رصيد موازٍ للإنتاج التام."""
    with db.session() as s:
        base = select(StockMove).where(StockMove.warehouse_id == wid, StockMove.item_id == item_id).order_by(StockMove.date, StockMove.id)
        ob = oq = 0.0
        if d1:
            ob = s.scalar(select(func.coalesce(func.sum(StockMove.boxes), 0)).where(
                StockMove.warehouse_id == wid, StockMove.item_id == item_id, StockMove.date < d1)) or 0.0
            oq = s.scalar(select(func.coalesce(func.sum(StockMove.qty), 0)).where(
                StockMove.warehouse_id == wid, StockMove.item_id == item_id, StockMove.date < d1)) or 0.0
            base = base.where(StockMove.date >= d1)
        if d2: base = base.where(StockMove.date <= d2)
        runb = _r3(ob); runq = _r3(oq); rows = []
        tin = tout = qin = qout = 0.0
        for m in s.scalars(base):
            b = m.boxes or 0; q = m.qty or 0
            runb = _r3(runb + b); runq = _r3(runq + q)
            if b >= 0: tin += b
            else: tout += -b
            if q >= 0: qin += q
            else: qout += -q
            rows.append(dict(date=m.date, kind=m.kind or "", move_id=m.id, number=doc_no(m.id, q, b, m.ref_no), source=" — ".join(x for x in (m.supplier, m.notes) if x),
                             vin=_r3(b) if b >= 0 else None, vout=_r3(-b) if b < 0 else None,
                             qvin=_r3(q) if q > 0 else None, qvout=_r3(-q) if q < 0 else None,
                             running=runb, running_qty=runq, user=m.created_by or ""))
        return dict(opening=_r3(ob), opening_qty=_r3(oq), rows=rows,
                    total_in=_r3(tin), total_out=_r3(tout), total_qin=_r3(qin), total_qout=_r3(qout),
                    balance=_r3(ob + tin - tout), balance_qty=_r3(oq + qin - qout))


def finished_today_sales(kind="finished"):
    """لمخزن الإنتاج التام: منصرف اليوم من المبيعات (محلي/تصدير/دعاية) بالكراتين والمتر — من غير الإذون اللي اتلغت النهارده.
    الإجمالي = كل اللي خرج من المخزن النهارده (نفس رقم «منصرف اليوم»)."""
    from .models import Delivery, Permit, Invoice
    out = dict(local=[0, 0], export=[0, 0], promo=[0, 0], total=[0, 0]); w = wh_by_kind(kind)
    if not w: return {k: tuple(v) for k, v in out.items()}
    with db.session() as s:
        rows = s.execute(select(StockMove.kind, StockMove.notes, StockMove.boxes, StockMove.qty, StockMove.invoice_id)
                         .where(StockMove.warehouse_id == w["id"], StockMove.date == dt.date.today())).all()
        docs = {}
        for kind, notes, b, q, inv in rows:
            kind = kind or ""; b = b or 0; q = q or 0
            if b < 0 or q < 0: out["total"][0] -= min(b, 0); out["total"][1] -= min(q, 0)
            if "دعاية" in kind: out["promo"][0] -= b; out["promo"][1] -= q; continue
            key = ("d", " / ".join((notes or "").split(" / ")[:2])) if kind in ("صرف تسليم", "إلغاء صرف", "استرجاع صرف") else ("i", inv) if inv and "مرتجع" not in kind else None
            if key: x = docs.setdefault(key, [0, 0]); x[0] -= b; x[1] -= q
        for (t, k), (b, q) in docs.items():
            if b <= 0 and q <= 0: continue
            ch = (s.scalar(select(Permit.channel).join(Delivery, Delivery.permit_id == Permit.id).where(Delivery.number == k.split(" / ")[-1])) if t == "d"
                  else s.scalar(select(Invoice.channel).where(Invoice.id == k)))
            x = out["export" if ch == "export" else "local"]; x[0] += b; x[1] += q
    return {k: (_r2(v[0]), _r2(v[1])) for k, v in out.items()}


# ───────────────────────────────── مميزات مخزن قطع الغيار: عهد / معدات / موردين / مقاولون
from .models import Equipment, SpareSupplier, Contractor, Custody


def custody_add(recipient, item_desc, count=1, recipient_type="موظف بالشركة", role="", serial="", notes="", date=None, user_name=""):
    if not (recipient or "").strip(): raise ValueError("اكتب اسم المستلم")
    if not (item_desc or "").strip(): raise ValueError("اكتب الصنف/المعدة")
    with db.session() as s:
        num = db.next_number(s, "custody_no", "CUST-EX", Custody, Custody.number, sep="-", start=100000)
        c = Custody(number=num, date=date or dt.date.today(), recipient=recipient.strip(), recipient_type=recipient_type,
                    role=(role or "").strip(), item_desc=item_desc.strip(), count=int(count or 1), serial=(serial or "").strip(),
                    notes=(notes or "").strip(), status="سارية", created_by=user_name)
        s.add(c); s.commit(); return num


def custody_list(q="", status=""):
    with db.session() as s:
        sel = select(Custody).order_by(Custody.date.desc(), Custody.id.desc())
        if status: sel = sel.where(Custody.status == status)
        if q: sel = sel.where(or_(db.hit(q, Custody.number), db.hit(q, Custody.recipient), db.hit(q, Custody.item_desc), db.hit(q, Custody.serial)))
        return [dict(id=c.id, number=c.number, date=c.date, recipient=c.recipient, recipient_type=c.recipient_type,
                     role=c.role, item_desc=c.item_desc, count=c.count, status=c.status, serial=c.serial,
                     notes=c.notes, user=c.created_by) for c in s.scalars(sel)]


def custody_set_status(cid, status, user_name=""):
    with db.session() as s:
        c = s.get(Custody, cid)
        if c is None: raise ValueError("العهدة مش موجودة")
        if status not in ("سارية", "مرتجعة", "مفقودة"): raise ValueError("الحالة مش معروفة")
        if c.status == status: raise ValueError(f"العهدة {c.number} حالتها «{status}» بالفعل")
        c.status = status; no = c.number; s.commit()
    if user_name:
        from . import audit
        audit.log(user_name, "حالة عهدة", no, status)


def custody_stats():
    with db.session() as s:
        total = s.scalar(select(func.count(Custody.id))) or 0
        active = s.scalar(select(func.count(Custody.id)).where(Custody.status == "سارية")) or 0
        lost = s.scalar(select(func.count(Custody.id)).where(Custody.status == "مفقودة")) or 0
    return dict(total=total, active=active, lost=lost)


def equip_add(name, code="", etype="", factory="", user_name=""):
    if not (name or "").strip(): raise ValueError("اكتب اسم المعدة")
    with db.session() as s:
        s.add(Equipment(name=name.strip(), code=(code or "").strip(), etype=(etype or "").strip(),
                        factory=(factory or "").strip(), created_by=user_name)); s.commit()


def equip_list(q=""):
    with db.session() as s:
        sel = select(Equipment).order_by(Equipment.id.desc())
        if q: sel = sel.where(or_(db.hit(q, Equipment.name), db.hit(q, Equipment.code), db.hit(q, Equipment.factory)))
        return [dict(id=e.id, code=e.code, name=e.name, etype=e.etype, factory=e.factory,
                     state="مفعّل" if e.active else "موقوف") for e in s.scalars(sel)]


def spare_supplier_add(name, code="", phone="", note="", user_name=""):
    if not (name or "").strip(): raise ValueError("اكتب اسم المورد")
    with db.session() as s:
        s.add(SpareSupplier(name=name.strip(), code=(code or "").strip(), phone=(phone or "").strip(),
                            note=(note or "").strip(), created_by=user_name)); s.commit()


def spare_supplier_list(q=""):
    with db.session() as s:
        sel = select(SpareSupplier).order_by(SpareSupplier.id.desc())
        if q: sel = sel.where(or_(db.hit(q, SpareSupplier.name), db.hit(q, SpareSupplier.code)))
        return [dict(id=x.id, code=x.code, name=x.name, phone=x.phone, note=x.note,
                     state="مفعّل" if x.active else "موقوف") for x in s.scalars(sel)]


def contractor_add(name, national_id="", phone="", job="", party="", user_name=""):
    if not (name or "").strip(): raise ValueError("اكتب اسم الشخص")
    with db.session() as s:
        s.add(Contractor(name=name.strip(), national_id=(national_id or "").strip(), phone=(phone or "").strip(),
                         job=(job or "").strip(), party=(party or "").strip(), created_by=user_name)); s.commit()


def contractor_list(q=""):
    with db.session() as s:
        sel = select(Contractor).order_by(Contractor.id.desc())
        if q: sel = sel.where(or_(db.hit(q, Contractor.name), db.hit(q, Contractor.national_id), db.hit(q, Contractor.party)))
        return [dict(id=c.id, name=c.name, national_id=c.national_id, phone=c.phone, job=c.job, party=c.party,
                     state="نشط" if c.active else "موقوف") for c in s.scalars(sel)]


def group_report(wid, q=""):
    """تقرير الأقسام: يجمّع أصناف المخزن حسب المجموعة/الفئة مع عدد الأصناف وإجمالي الرصيد والقيمة التقديرية."""
    with db.session() as s:
        # آخر سعر وحدة لكل صنف (من حركات الوارد)
        rows = s.execute(select(Item.id, Item.kind, func.sum(StockMove.qty), func.sum(StockMove.boxes))
                         .join(Item, StockMove.item_id == Item.id)
                         .where(StockMove.warehouse_id == wid)
                         .group_by(Item.id, Item.kind)).all()
        costs = dict(s.execute(select(StockMove.item_id, func.max(StockMove.unit_cost))
                               .where(StockMove.warehouse_id == wid, StockMove.unit_cost > 0)
                               .group_by(StockMove.item_id)).all())
        groups = {}
        for iid, grp, qty, boxes in rows:
            g = (grp or "— بدون مجموعة —")
            d = groups.setdefault(g, dict(group=g, items=0, total_qty=0.0, total_boxes=0.0, value=0.0))
            d["items"] += 1; d["total_qty"] += (qty or 0); d["total_boxes"] += (boxes or 0)
            d["value"] += (boxes or qty or 0) * float(costs.get(iid, 0) or 0)          # السالب بينقص مش بيزود
    out = [dict(group=d["group"], items=d["items"], total_qty=_r3(d["total_qty"]),
                total_boxes=_r3(d["total_boxes"]), value=_r2(d["value"]))
           for d in groups.values() if not q or q in d["group"]]
    out.sort(key=lambda r: -r["value"])
    return out


# ───────────────────────────────── رصيد أول المدة (يدوي + استيراد Excel)
_pick = lambda row, *names: next((row[c] for c in names if c in row and row[c] not in (None, "")), None)


def _log_opening(items, user_name=""):
    try:
        from .hr import log_action
        for code, old, new in items: log_action("استبدال رصيد أول المدة", str(code), f"كان {old:,.2f} وبقى {new:,.2f}", user_name or None)
    except Exception: pass


def set_opening(item_id, wid, boxes=0.0, qty=0.0, date=None, user_name=""):
    """تسجيل رصيد أول المدة لصنف يدويًا — لو متسجّل قبل كده بيتبدّل بالجديد."""
    from .services import put_opening, _f
    with db.session() as s:
        if not s.get(Item, item_id): raise ValueError("اختار الصنف")
        old = put_opening(s, item_id, wid, qty, boxes, date or dt.date(dt.date.today().year, 1, 1), user_name=user_name); code = s.get(Item, item_id).code; s.commit()
    if old: _log_opening([(code, old[1] or old[0], _f(boxes) or _f(qty))], user_name)


def import_opening(wid):
    """استيراد أرصدة أول المدة من Excel: أعمدة كود الصنف / الكمية / م² / التاريخ. اللي متسجّل قبل كده بيتبدّل (استيراد نفس الملف مرتين مايضاعفش).
    يرجّع importer(path, apply) المتوافق مع import_dialog.run."""
    from .services import _rows, _t, _f, strict_date, put_opening
    def importer(path, apply=True):
        new = updated = 0; errors = []; preview = []; seen = set(); log = []
        with db.session() as s:
            for n, row in enumerate(_rows(path, ("كود الصنف",)), start=2):
                code = _t(_pick(row, "كود الصنف", "الكود", "كود"))
                if not code:
                    if any(_t(v) for v in row.values()): errors.append(f"سطر {n}: كود الصنف فاضي")
                    continue
                iid = s.scalar(select(Item.id).where(Item.code == code))
                if not iid:
                    errors.append(f"سطر {n}: الصنف «{code}» مش موجود في دليل الأصناف"); continue
                boxes = _f(_pick(row, "الكمية", "العدد", "الكراتين", "الرصيد")) or 0
                qty = _f(_pick(row, "المتر", "م2", "م²", "المتر المربع")) or 0
                if not boxes and not qty:
                    errors.append(f"سطر {n}: مفيش كمية"); continue
                if iid in seen: errors.append(f"سطر {n}: الصنف «{code}» مكرر في الملف — لازم سطر واحد لكل صنف"); continue
                try:
                    d = strict_date(_pick(row, "التاريخ"), dt.date(dt.date.today().year, 1, 1))
                    old = put_opening(s, iid, wid, qty, boxes, d, "رصيد أول المدة (استيراد)")
                except ValueError as e: errors.append(f"سطر {n}: {code}: {e}"); continue
                seen.add(iid)
                if old: updated += 1; log.append((code, old[1] or old[0], boxes or qty))
                else: new += 1
                preview.append(dict(code=code, boxes=boxes, qty=qty, date=str(d)))
            if apply: s.commit()
            else: s.rollback()                              # المعاينة مابتكتبش حاجة
        if apply: _log_opening(log)
        return dict(new=new, updated=updated, errors=errors, preview=preview)
    return importer


def import_moves(wid):
    """استيراد حركات مخزنية (وارد/منصرف) للمخزن: كود الصنف / نوع الحركة / الكمية / م² / التاريخ / البيان.
    نوع الحركة لو فيه «صرف/منصرف/خصم» → منصرف (−)، غير كده وارد (+). المنصرف مايعدّيش الرصيد."""
    from .services import _rows, _t, _f, strict_date, take_out, _counts_only
    def importer(path, apply=True):
        only = _counts_only(wid)                             # مخزن بالعدد: الكمية = العدد
        new = 0; errors = []; preview = []; todo = []
        with db.session() as s:
            for n, row in enumerate(_rows(path, ("كود الصنف",)), start=2):
                code = _t(_pick(row, "كود الصنف", "الكود", "كود"))
                if not code:
                    if any(_t(v) for v in row.values()): errors.append(f"سطر {n}: كود الصنف فاضي")
                    continue
                iid = s.scalar(select(Item.id).where(Item.code == code))
                if not iid:
                    errors.append(f"سطر {n}: الصنف «{code}» مش موجود في دليل الأصناف"); continue
                kind = _t(_pick(row, "نوع الحركة", "الحركة")) or "إضافة"
                sign = -1 if any(w in kind for w in ("صرف", "منصرف", "خصم", "إخراج")) else 1
                boxes = _f(_pick(row, "الكمية", "العدد", "الكراتين")) or 0; qty = _f(_pick(row, "المتر", "م2", "م²", "المتر المربع")) or 0
                if boxes < 0 or qty < 0: errors.append(f"سطر {n}: {code}: الكمية بالسالب — اكتبها موجبة ونوع الحركة هو اللي بيحدد"); continue
                if not boxes and not qty:
                    errors.append(f"سطر {n}: مفيش كمية"); continue
                try: d = strict_date(_pick(row, "التاريخ"), dt.date.today())
                except ValueError as e: errors.append(f"سطر {n}: {code}: {e}"); continue
                if only: qty = qty or boxes; boxes = boxes or qty
                todo.append((d, -sign, n, iid, code, kind, boxes, qty, _t(_pick(row, "البيان", "ملاحظة", "الجهة")) or ""))
            for d, out, n, iid, code, kind, boxes, qty, note in sorted(todo, key=lambda x: x[:3]):      # بترتيب التاريخ، والوارد قبل المنصرف
                if out > 0:
                    try: qty, boxes = (-x for x in take_out(s, iid, wid, qty, boxes, only))
                    except ValueError as e: errors.append(f"سطر {n}: {e}"); continue
                s.add(StockMove(date=d, item_id=iid, warehouse_id=wid, qty=qty, boxes=boxes, kind=kind, notes=note or "استيراد حركة")); s.flush()
                preview.append(dict(code=code, kind=kind, boxes=boxes, qty=qty, date=str(d))); new += 1
            if apply: s.commit()
            else: s.rollback()                              # المعاينة مابتكتبش حاجة
        return dict(new=new, updated=0, errors=errors, preview=preview)
    return importer
