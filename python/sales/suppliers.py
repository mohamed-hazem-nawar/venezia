"""الموردين والمشتريات: فاتورة شراء بتزوّد المخزن ورصيد المورد + مدفوعات الموردين + يومية."""
from __future__ import annotations
import datetime as dt
from sqlalchemy import select, func, or_
from sqlalchemy.orm import selectinload
from . import db
from .models import Supplier, Purchase, PurchaseLine, SupplierPayment, Item, StockMove, Setting, Warehouse


def _next(s, model, prefix, key):
    return db.next_number(s, key, prefix, model, model.number)


# --------------------------------------------------------- الموردين
CATEGORIES = ["خام", "قطع غيار", "زيوت", "تعبئة", "خدمات"]


def save_supplier(data, sid=None):
    if not (data.get("name") or "").strip(): raise ValueError("اكتب اسم المورد")
    if any(not c.isdigit() and c not in "- " for c in (data.get("tax_id") or "").strip()): raise ValueError("الرقم الضريبي أرقام بس — ده بيطلع في نموذج 41")
    with db.session() as s:
        o = s.get(Supplier, sid) if sid else Supplier()
        for k in ("code", "name", "phone", "contact", "tax_id", "reg_no", "category", "activity", "governorate", "address", "notes"):
            if k in data: setattr(o, k, (data.get(k) or "").strip())
        o.opening = round(float(data.get("opening") or 0), 2); o.active = bool(data.get("active", True))
        if not sid:
            s.add(o); s.flush()
            if not o.code: o.code = str(2000 + o.id)       # كود آلي زي النظام
        s.commit(); return o.id


def suppliers_list(q="", active_only=False, category=""):
    with db.session() as s:
        st = select(Supplier).order_by(Supplier.name)
        if active_only: st = st.where(Supplier.active == True)   # noqa
        if category: st = st.where(Supplier.category == category)
        if q: st = st.where(or_(db.hit(q, Supplier.name), db.hit(q, Supplier.phone), db.hit(q, Supplier.code), db.hit(q, Supplier.tax_id)))
        out = []
        for sup in s.scalars(st):
            out.append(dict(id=sup.id, code=sup.code, name=sup.name, phone=sup.phone, contact=sup.contact, tax_id=sup.tax_id,
                            reg_no=sup.reg_no, category=sup.category, activity=sup.activity, governorate=sup.governorate,
                            opening=sup.opening, balance=supplier_balance(sup.id), active=sup.active, notes=sup.notes))
        return out


def supplier_stats():
    with db.session() as s:
        total = s.scalar(select(func.count(Supplier.id))) or 0
        active = s.scalar(select(func.count(Supplier.id)).where(Supplier.active == True)) or 0  # noqa
        by = {}
        for cat in CATEGORIES:
            by[cat] = s.scalar(select(func.count(Supplier.id)).where(Supplier.category == cat)) or 0
        return dict(total=total, active=active, by=by)


def supplier_balance(supplier_id, until=None) -> float:
    """اللي علينا للمورد = رصيد افتتاحي + المشتريات − المدفوعات"""
    with db.session() as s:
        sup = s.get(Supplier, supplier_id)
        if not sup: return 0.0
        pq = select(func.coalesce(func.sum(Purchase.total), 0)).where(Purchase.supplier_id == supplier_id, Purchase.status == "مسجلة")
        yq = select(func.coalesce(func.sum(SupplierPayment.amount), 0)).where(SupplierPayment.supplier_id == supplier_id, SupplierPayment.status == "مسجل")
        if until: pq = pq.where(Purchase.date <= until); yq = yq.where(SupplierPayment.date <= until)
        return round((sup.opening or 0) + float(s.scalar(pq) or 0) - float(s.scalar(yq) or 0), 2)


# --------------------------------------------------------- المشتريات
# خريطة نوع المشتريات (عربي) → نوع الصنف في المخزن
_KIND_MAP = {"خام": "raw", "قطع غيار": "spare", "زيوت": "oils", "تعبئة": "packaging", "كرتون": "carton", "خدمات": ""}


def _item_kind(purchase_kind):
    return _KIND_MAP.get(purchase_kind, "")


def _generic_item(s, purchase_kind):
    """صنف عام محجوز لبنود «بدون صنف» — من غير تأثير على المخزن."""
    code = "عام-" + (purchase_kind or "خدمات")
    it = s.scalar(select(Item).where(Item.code == code))
    if not it:
        it = Item(code=code, name=f"بند بدون صنف ({purchase_kind or 'خدمات'})", kind=_item_kind(purchase_kind), active=True)
        s.add(it); s.flush()
    return it


def add_purchase(supplier_id, lines, user_name="", date=None, warehouse_id=None, ref="", notes="", number=None, set_cost=True,
                 kind="خام", deal_type="توريدات", vat_rate=14.0, wht_rate=None, auto_item=True):
    """lines: [{code/item_id, name?, boxes, qty, unit_cost}] — للمالية ونموذج 41: مابتزوّدش المخزن (أمين المخزن بيستلم البضاعة من شاشة المخازن)، بتحدّث تكلفة الصنف،
    وبتحسب ض.ق.م 14% وخصم أ.ت.ص (نموذج 41). صافي المستحق = قبل الضريبة + ض.ق.م − خصم أ.ت.ص.
    كود جديد (مش موجود) + auto_item → بيتضاف صنف جديد تلقائي. كود فاضي أو «0» → بند عام من غير مخزن."""
    from .services import _f, r2
    from .form41 import wht_for
    if not lines: raise ValueError("ضيف سطر واحد على الأقل")
    if wht_rate is None: wht_rate = wht_for(deal_type)
    with db.session() as s:
        sup = s.get(Supplier, supplier_id)
        if not sup: raise ValueError("اختار المورد")
        wk = {"خام": "raw", "قطع غيار": "spare", "زيوت": "oils", "تعبئة": "packaging"}.get(kind)            # كان أي شراء بيتكتب عليه «مخزن الإنتاج التام»
        wh = warehouse_id or (wk and s.scalar(select(Warehouse.id).where(Warehouse.kind == wk).order_by(Warehouse.id))) or s.scalar(select(Warehouse.id).order_by(Warehouse.id))
        p = Purchase(number=number or _next(s, Purchase, "PU", "pu_next"), date=date or dt.date.today(), supplier_id=supplier_id,
                     warehouse_id=wh, ref=(ref or "").strip(), notes=(notes or "").strip(), created_by=user_name,
                     kind=kind, deal_type=deal_type, supplier_tax=sup.tax_id or "", vat_rate=r2(vat_rate), wht_rate=r2(wht_rate))
        before = 0.0
        for ln in lines:
            raw_code = (str(ln.get("code") or "")).strip()
            generic = False
            if ln.get("item_id"):
                it = s.get(Item, ln["item_id"])
            elif raw_code and raw_code != "0":
                it = s.scalar(select(Item).where(or_(Item.code == raw_code, Item.gs1 == raw_code)))
                if not it:
                    if not auto_item:
                        raise ValueError(f"الصنف «{raw_code}» مش موجود")
                    # كود جديد → نضيفه صنف جديد تلقائي بالنوع المناسب
                    it = Item(code=raw_code, name=(ln.get("name") or "").strip() or raw_code, kind=_item_kind(kind), active=True)
                    s.add(it); s.flush()
            else:
                it = _generic_item(s, kind); generic = True     # فاضي / 0 → بند عام بدون مخزن

            boxes = _f(ln.get("boxes")); qty = _f(ln.get("qty")) or round(boxes * (it.meters_per_box or 0), 3); cost = _f(ln.get("unit_cost"))
            if generic and qty <= 0: qty = 1                     # بند عام: الكمية الافتراضية 1 عشان المبلغ = السعر
            if qty <= 0: raise ValueError(f"الكمية صفر للصنف {it.code}")
            lt = round(qty * cost, 2); before += lt
            desc = (ln.get("name") or "").strip() if generic else it.name
            p.lines.append(PurchaseLine(item_id=it.id, code=("" if generic else it.code), description=desc or it.name, boxes=boxes, qty=qty, unit_cost=cost, total=lt))
            if not generic:
                if set_cost and cost: it.cost = cost          # آخر سعر شراء = تكلفة الصنف
        p.before_tax = r2(before)
        p.vat = r2(before * r2(vat_rate) / 100)
        p.wht = r2(before * r2(wht_rate) / 100)
        p.total = r2(p.before_tax + p.vat - p.wht)        # صافي المستحق للمورد
        s.add(p); s.commit(); return p.number


def _purchase_stock(s, number):
    """الأذون القديمة كانت بتزوّد المخزن: {(الصنف، المخزن): [الكمية الأصلية، كراتينها، الصافي الحالي، كراتينه]}. الأذون الجديدة = فاضي."""
    out = {}
    for m in s.scalars(select(StockMove).where(StockMove.notes.in_([f"شراء {number}", f"إلغاء {number}", f"استرجاع {number}"]), StockMove.kind.in_(["مشتريات", "إلغاء مشتريات", "استرجاع مشتريات"])).order_by(StockMove.id)):
        r = out.setdefault((m.item_id, m.warehouse_id), [0.0, 0.0, 0.0, 0.0]); r[2] += m.qty; r[3] += m.boxes
        if m.kind == "مشتريات": r[0] += m.qty; r[1] += m.boxes
    return {k: v for k, v in out.items() if v[0]}


def cancel_purchase(purchase_id, reason, user_name=""):
    if not (reason or "").strip(): raise ValueError("اكتب السبب")
    with db.session() as s:
        p = s.get(Purchase, purchase_id)
        if not p or p.status == "ملغاة": raise ValueError("ملغاة بالفعل")
        p.status = "ملغاة"; p.cancel_reason = f"{reason.strip()} — {user_name} {dt.datetime.now():%d/%m/%Y %H:%M}"[:200]
        for (item, wh), (_q, _b, net, boxes) in _purchase_stock(s, p.number).items():      # لو الإذن قديم وكان مزوّد المخزن نرجّعه
            if net: s.add(StockMove(date=dt.date.today(), item_id=item, warehouse_id=wh, qty=-net, boxes=-boxes, kind="إلغاء مشتريات", notes=f"إلغاء {p.number}", created_by=user_name))
        s.commit(); return p.number


def purchases_list(d1=None, d2=None, q="", supplier_id=None, kind=""):
    with db.session() as s:
        st = select(Purchase).options(selectinload(Purchase.supplier)).order_by(Purchase.date.desc(), Purchase.id.desc())
        if d1: st = st.where(Purchase.date >= d1)
        if d2: st = st.where(Purchase.date <= d2)
        if supplier_id: st = st.where(Purchase.supplier_id == supplier_id)
        if kind: st = st.where(Purchase.kind == kind)
        if q:
            like = f"%{q}%"; st = st.join(Supplier).where(or_(db.hit(like, Purchase.number), db.hit(like, Purchase.ref), db.hit(like, Supplier.name)))
        return [dict(id=p.id, number=p.number, date=p.date, supplier=p.supplier.name, supplier_id=p.supplier_id, ref=p.ref,
                     kind=p.kind, deal_type=p.deal_type, supplier_tax=p.supplier_tax, before_tax=p.before_tax, vat=p.vat,
                     vat_rate=p.vat_rate, wht=p.wht, wht_rate=p.wht_rate, total=p.total, items=len(p.lines), status=p.status,
                     cancel=p.cancel_reason, notes=p.notes, by=p.created_by) for p in s.scalars(st.limit(5000))]


def purchases_stats(d1=None, d2=None, kind=""):
    """كروت يومية المشتريات: عدد الفواتير، إجمالي المشتريات (قبل الضريبة)، ض.ق.م، خصم أ.ت.ص، مشتريات اليوم."""
    with db.session() as s:
        st = select(func.count(Purchase.id), func.coalesce(func.sum(Purchase.before_tax), 0), func.coalesce(func.sum(Purchase.vat), 0),
                    func.coalesce(func.sum(Purchase.wht), 0)).where(Purchase.status == "مسجلة")
        if d1: st = st.where(Purchase.date >= d1)
        if d2: st = st.where(Purchase.date <= d2)
        if kind: st = st.where(Purchase.kind == kind)
        n, base, vat, wht = s.execute(st).one()
        today = s.scalar(select(func.coalesce(func.sum(Purchase.before_tax), 0)).where(Purchase.status == "مسجلة", Purchase.date == dt.date.today(), *([Purchase.kind == kind] if kind else []))) or 0
        return dict(count=int(n or 0), base=round(float(base or 0), 2), vat=round(float(vat or 0), 2),
                    wht=round(float(wht or 0), 2), today=round(float(today or 0), 2))


# --------------------------------------------------------- مدفوعات الموردين
def pay_supplier(supplier_id, amount, user_name="", date=None, method="نقدي", ref="", notes="", number=None):
    from .services import _f
    amount = round(_f(amount), 2)
    if amount <= 0: raise ValueError("اكتب المبلغ")
    with db.session() as s:
        if not s.get(Supplier, supplier_id): raise ValueError("اختار المورد")
        y = SupplierPayment(number=number or _next(s, SupplierPayment, "SP", "sp_next"), date=date or dt.date.today(),
                            supplier_id=supplier_id, amount=amount, method=method, ref=(ref or "").strip(), notes=(notes or "").strip(), created_by=user_name)
        s.add(y); s.commit(); no = y.number; nm = s.get(Supplier, supplier_id).name
    from .finance import _audit
    _audit("دفعة لمورد", no, f"{nm} — {amount:,.2f} — {method}", user_name); return no


def cancel_supplier_payment(payment_id, reason, user_name=""):
    if not (reason or "").strip(): raise ValueError("اكتب السبب")
    with db.session() as s:
        y = s.get(SupplierPayment, payment_id)
        if not y or y.status == "ملغي": raise ValueError("ملغي بالفعل")
        y.status = "ملغي"; y.cancel_reason = f"{reason.strip()} — {user_name} {dt.datetime.now():%d/%m/%Y %H:%M}"[:200]; s.commit(); return y.number


def supplier_payments_list(d1=None, d2=None, q="", supplier_id=None):
    with db.session() as s:
        st = select(SupplierPayment).options(selectinload(SupplierPayment.supplier)).order_by(SupplierPayment.date.desc(), SupplierPayment.id.desc())
        if d1: st = st.where(SupplierPayment.date >= d1)
        if d2: st = st.where(SupplierPayment.date <= d2)
        if supplier_id: st = st.where(SupplierPayment.supplier_id == supplier_id)
        if q:
            like = f"%{q}%"; st = st.join(Supplier).where(or_(db.hit(like, SupplierPayment.number), db.hit(like, Supplier.name)))
        return [dict(id=y.id, number=y.number, date=y.date, supplier=y.supplier.name, supplier_id=y.supplier_id, amount=y.amount,
                     method=y.method, ref=y.ref, notes=y.notes, status=y.status, cancel=y.cancel_reason, by=y.created_by) for y in s.scalars(st.limit(5000))]


def journal(d1, d2, supplier_id=None):
    """يومية المشتريات والموردين: فواتير شراء (مدين علينا) + مدفوعات (دائن) مرتّبة بالتاريخ"""
    rows = []
    for p in purchases_list(d1, d2, supplier_id=supplier_id):
        if p["status"] == "مسجلة": rows.append(dict(date=p["date"], ref=p["number"], supplier=p["supplier"], desc=f"فاتورة شراء ({p['items']} صنف)" + (f" — {p['ref']}" if p["ref"] else ""), debit=p["total"], credit=0.0))
    for y in supplier_payments_list(d1, d2, supplier_id=supplier_id):
        if y["status"] == "مسجل": rows.append(dict(date=y["date"], ref=y["number"], supplier=y["supplier"], desc=f"دفعة للمورد ({y['method']})", debit=0.0, credit=y["amount"]))
    return sorted(rows, key=lambda r: (r["date"], r["ref"]))


def supplier_statement(supplier_id, d1=None, d2=None):
    """كشف المورد محاسبيًا: الفاتورة دائن (علينا) والدفعة مدين (دفعنا) — زي الأستاذ العام. الرصيد الموجب = علينا للمورد."""
    import datetime as _dt
    rows = [dict(r, debit=r["credit"], credit=r["debit"]) for r in journal(d1, d2, supplier_id)]
    if d1: opening = round(supplier_balance(supplier_id, d1 - _dt.timedelta(days=1)), 2)
    else:                                              # «كل التواريخ» بتبدأ من الرصيد الافتتاحي
        with db.session() as s: o = s.get(Supplier, supplier_id); opening = round(float(o.opening or 0), 2) if o else 0.0
    bal = opening
    first = d1 or (rows[0]["date"] if rows else _dt.date.today())
    out = [dict(date=first, ref="", supplier="", desc="رصيد أول المدة", debit=0.0, credit=0.0, bal=bal)]
    for r in rows:
        bal = round(bal + r["credit"] - r["debit"], 2); r["bal"] = bal; out.append(r)
    return out
