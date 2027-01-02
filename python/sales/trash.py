# -*- coding: utf-8 -*-
"""المحذوفات: سلة واحدة لكل البرنامج.
بتشتغل لوحدها على مستوى القاعدة: أي سجل يتمسح / يتلغي / يتوقف من أي شاشة (حالية أو جديدة) بينزل هنا بمين عمله وإمتى وليه، ويترجع.
  مسح   → السجل وسطوره بيتحفظوا كاملين، والاسترجاع بيرجّعهم زي ما كانوا.
  إلغاء → السجل مكانه، والاسترجاع بيرجّع حالته وبيعكس أثره (مخزن/تصريح...).
  إيقاف → السجل مكانه، والاسترجاع بيرجّعه نشط.
لو الاسترجاع مينفعش دلوقتي بيترفض بالسبب، والسجل يفضل في المحذوفات لحد ما ينفع."""
from __future__ import annotations
import contextvars, datetime as dt, json
from sqlalchemy import select, func, event, inspect as sa_inspect, Date, DateTime
from sqlalchemy.exc import IntegrityError
from sqlalchemy.orm import Session
from . import db, models as M
from .models import Trash

USER = contextvars.ContextVar("trash_user", default="")      # الويب: لكل طلب مستخدمه
DELETE, CANCEL, STOP = "مسح", "إلغاء", "إيقاف"
REASON = contextvars.ContextVar("trash_reason", default="")  # سبب المسح اللي المستخدم كتبه
KINDS = [DELETE, CANCEL, STOP]
BATCH = 20                                                   # أكتر من كده في مرة واحدة = بند واحد مجمّع


def _emp(s, i):
    e = s.get(M.Employee, i) if i else None
    return f"{e.code} — {e.name}" if e else ""


def _name(model, col="name"): return lambda s, i: (lambda o: getattr(o, col) if o else "")(s.get(model, i) if i else None)
_cust, _sup, _item = _name(M.Customer), _name(M.Supplier), _name(M.Item)


def _icode(s, i):
    o = s.get(M.Item, i) if i else None; return f"{o.code} {o.name}" if o else "—"          # الاسم بيتكرر في كذا صنف، الكود لأ


_e = lambda txt: (lambda s, o: " — ".join(x for x in (_emp(s, o.employee_id), str(txt(o) or "")) if x))
_channel = lambda o: {"cash": "المبيعات النقدية", "export": "مبيعات التصدير"}.get(getattr(o, "channel", "") or "", "المبيعات المحلية")
F, H, C = "الإدارة المالية والحسابات", "الشؤون الإدارية", "التكاليف"

# الموديل: (القسم، النوع اللي بيظهر، عنوان السجل)
INFO = {
    M.Invoice: (_channel, lambda o: "مرتجع" if o.kind == "return" else "فاتورة", lambda s, o: f"{o.number} — {_cust(s, o.customer_id)} — {o.total or 0:,.2f}"),
    M.Permit: (_channel, "تصريح بيع", lambda s, o: f"{o.number} — {_cust(s, o.customer_id)} — {o.total or 0:,.2f}"),
    M.Delivery: ("المخازن", "إذن تسليم", lambda s, o: f"{o.number} / {o.cp_number} — {_cust(s, o.customer_id)} — {o.boxes or 0:g} كرتونة"),
    M.Item: ("المبيعات المحلية", "صنف", lambda s, o: f"{o.code} — {o.name}"),
    M.Customer: (lambda o: "مبيعات التصدير" if o.kind == "export" else "المبيعات المحلية", "عميل", lambda s, o: o.name),
    M.Warehouse: ("المخازن", "مخزن", lambda s, o: o.name), M.SparePart: ("المخازن", "قطعة غيار", lambda s, o: f"{o.code} — {o.name}"),
    M.Payment: (F, "إيصال تحصيل", lambda s, o: f"{o.number} — {_cust(s, o.customer_id)} — {o.amount or 0:,.2f} {o.method}"),
    M.Expense: (F, "سند صرف", lambda s, o: f"{o.number} — {o.notes or o.category} — {o.amount or 0:,.2f}"),
    M.Purchase: (F, "فاتورة مشتريات", lambda s, o: f"{o.number} — {_sup(s, o.supplier_id)} — {o.total or 0:,.2f}"),
    M.SupplierPayment: (F, "دفعة مورد", lambda s, o: f"{o.number} — {_sup(s, o.supplier_id)} — {o.amount or 0:,.2f}"),
    M.Supplier: (F, "مورد", lambda s, o: o.name), M.AccountNode: (F, "حساب توجيه", lambda s, o: o.name),
    M.JournalEntry: (F, "قيد يومية", lambda s, o: f"{o.number} — {o.description}"), M.FixedAsset: (F, "أصل ثابت", lambda s, o: f"{o.number} — {o.name}"),
    M.CashMove: (F, "حركة خزنة", lambda s, o: f"{o.number} — {o.reason or o.account} — {o.amount or 0:,.2f}"), M.BankMove: (F, "حركة بنك", lambda s, o: f"{o.number} — {o.bank} — {o.amount or 0:,.2f}"),
    M.WithholdLine: (F, "سطر نموذج 41", lambda s, o: f"{o.name} — {o.amount or 0:,.2f}"), M.ExchangeRate: ("مبيعات التصدير", "سعر دولار", lambda s, o: f"{o.date:%Y-%m} — {o.rate:g}"), M.ExportPriceRule: ("مبيعات التصدير", "سعر تصدير", lambda s, o: f"{o.sizes} — {o.label}"),
    M.StockMove: ("المخازن", "حركة مخزن", lambda s, o: f"{o.kind} — {_icode(s, o.item_id)} — {o.boxes or o.qty or 0:g}"), M.SparePartMove: ("المخازن", "حركة قطع غيار", lambda s, o: f"{o.number} — {o.direction} — {o.qty or 0:g}"),
    M.Equipment: ("المخازن", "معدة", lambda s, o: f"{o.code} — {o.name}"), M.SpareSupplier: ("المخازن", "مورد قطع غيار", lambda s, o: o.name), M.Contractor: ("المخازن", "مقاول / خارجي", lambda s, o: o.name),
    M.Custody: ("المخازن", "عهدة شخصية", lambda s, o: f"{o.number} — {o.recipient} — {o.item_desc}"), M.ArchiveDelivery: ("المبيعات المحلية", "إذن أرشيف", lambda s, o: f"{getattr(o, 'number', '') or o.id}"),
    M.Recipe: (C, "خلطة", lambda s, o: f"{o.code} — {o.name}"), M.DesignCard: (C, "بطاقة تصميم", lambda s, o: f"{o.code} — {o.name}"), M.CostBom: (C, "معيار تعبئة", lambda s, o: o.size), M.ProductionRun: (C, "حصر إنتاج", lambda s, o: f"{o.date} — {o.design} — {o.size}"),
    M.Employee: (H, "موظف", lambda s, o: f"{o.code} — {o.name}"), M.Station: (H, "مكنة حضور", lambda s, o: o.name), M.CardSwipe: (H, "ضربة كارت", _e(lambda o: f"{o.kind} — {o.swipe_at:%Y-%m-%d %H:%M}")), M.EmployeeBalance: (H, "رصيد إجازات", _e(lambda o: o.year)),
    M.PayrollEntry: (H, "مرتب شهر", _e(lambda o: f"{o.year}/{o.month}")), M.TamayozEntry: (H, "تميز شهر", _e(lambda o: f"{o.year}/{o.month}")), M.EmployeeSalary: (H, "استحقاق موظف", _e(lambda o: "")),
    M.AuditLog: ("الإدارة", "سجل حركة", lambda s, o: f"{o.action} — {o.target}"), M.PriceLog: ("المبيعات المحلية", "تغيير سعر", lambda s, o: f"{o.code} — {o.old_price:g} ← {o.new_price:g}"), M.SalaryEditLog: (H, "تعديل مرتب", lambda s, o: f"{o.emp_code} — {o.emp_name}"),
    M.User: ("الإدارة", "مستخدم", lambda s, o: f"{o.username} — {o.full_name}"),
    M.EmployeeEffect: (H, "مؤثر موظف", _e(lambda o: f"{o.effect} — {o.date}")), M.EmployeeShiftDay: (H, "وردية موظف", _e(lambda o: f"{o.shift} — {o.date}")),
    M.Warning: (H, "إنذار / جزاء", _e(lambda o: f"{o.kind} — {o.date}")), M.Certificate: (H, "شهادة", _e(lambda o: f"{o.kind} — {o.date}")),
    M.PenaltyEntry: (H, "جزاء / تلفيات", _e(lambda o: "")), M.EmployeeDocument: (H, "مستند موظف", _e(lambda o: o.doc_type)),
    M.LeaveReconcile: (H, "إقرار إجازات", _e(lambda o: "")), M.CashboxReceipt: (H, "إيصال خزينة", _e(lambda o: "")),
    M.IncomeField: (H, "بند استحقاق", lambda s, o: o.label), M.EmployeeExit: (H, "إذن خروج", _e(lambda o: o.date)),
    M.ClinicVisit: ("العيادة والخدمات الطبية", "زيارة عيادة", _e(lambda o: f"{o.complaint} — {o.date}")),
    M.ITCustody: ("عهد تكنولوجيا المعلومات", "عهدة", _e(lambda o: o.item)), M.PostalLetter: (H, "مراسلة", lambda s, o: o.to_name),
}
# جداول مش سجلات لوحدها (سطور، إعدادات بتتكتب من الأول، سجلات رقابة)
SKIP = {M.RoutingLine, M.ExportPriceRule, M.Setting, M.AuditLog, M.ImportLog, M.EtaSendLog, M.PriceLog, M.ChatMessage, M.SalaryEditLog, Trash}
WITH = {M.EmployeeIncomeValue: M.IncomeField}                # بيتمسحوا مع اللي تبعه من غير FK

# الموديل: (الحقل، القيم الملغية، النوع)
STATES = {
    M.Invoice: ("status", ("ملغاة",), CANCEL), M.Permit: ("status", ("ملغى",), CANCEL), M.Delivery: ("status", ("ملغى", "ملغي"), CANCEL),
    M.Payment: ("status", ("ملغي",), CANCEL), M.Purchase: ("status", ("ملغاة",), CANCEL), M.SupplierPayment: ("status", ("ملغي",), CANCEL),
    M.JournalEntry: ("status", ("ملغي",), CANCEL), M.CashMove: ("status", ("ملغي",), CANCEL), M.WithholdLine: ("status", ("ملغي",), CANCEL), M.Employee: ("status", ("suspended_final",), STOP), M.FixedAsset: ("status", ("مستبعد",), CANCEL),
    **{m: ("active", (False,), STOP) for m in (M.Item, M.Customer, M.Supplier, M.User, M.AccountNode, M.Warehouse, M.SparePart, M.Equipment, M.SpareSupplier, M.Contractor, M.Station)},
}
_BY_TABLE = {mp.local_table.name: mp.class_ for mp in M.Base.registry.mappers}


# ------------------------------------------------------------------ التسجيل
def _user():
    from . import audit
    return USER.get() or audit.CURRENT or ""


def _dump(o):
    return {c.name: (v.isoformat() if isinstance(v, (dt.date, dt.datetime)) else v) for c in o.__table__.columns
            for v in [getattr(o, sa_inspect(type(o)).get_property_by_column(c).key)]}


def _info(s, o):
    sec, kind, title = INFO.get(type(o), ("أخرى", o.__tablename__, lambda s, o: str(getattr(o, "number", "") or getattr(o, "name", "") or f"#{o.id}")))
    call = lambda f: f(o) if callable(f) else f
    try: t = title(s, o)
    except Exception: t = f"#{o.id}"
    return call(sec), call(kind), (t or f"#{o.id}")[:300]


def _entry(mode, sec, kind, title, table, row_id, payload, reason=""):
    return Trash(at=dt.datetime.now(), username=_user()[:60], mode=mode, section=sec, kind=kind, title=title[:300], reason=(reason or "")[:300],
                 table_name=table, row_id=row_id, payload=json.dumps(payload, ensure_ascii=False))


def _reason(o):
    if REASON.get(): return REASON.get()
    r = getattr(o, "delete_reason", "") if getattr(o, "deleted", False) else getattr(o, "cancel_reason", "")
    return (r or "").split(" — ")[0]


def _parent(o, gone):
    """السجل الأب لو بيتمسح في نفس العملية."""
    if type(o) in WITH: return next((g for g in gone if type(g) is WITH[type(o)]), None)
    for c in o.__table__.columns:
        for fk in c.foreign_keys:
            v = getattr(o, c.key, None)
            p = next((g for g in gone if g is not o and g.__tablename__ == fk.column.table.name and g.id == v), None) if v else None
            if p is not None: return p


def _before_flush(s, ctx, instances):
    try: _capture(s)
    except Exception:                                        # السلة ماتوقفش شغل حد — لكن المسح نفسه مايتمش من غير ما يتسجّل
        if any(type(o) not in SKIP for o in s.deleted): raise


def _capture(s):
    new = []
    with s.no_autoflush:
        gone = [o for o in s.deleted if type(o) not in SKIP]
        roots, kids = {}, {}
        for o in gone:
            p, top = _parent(o, gone), None
            while p is not None: top = p; p = _parent(p, gone)
            if top is None: roots.setdefault(type(o), []).append(o)
            else: kids.setdefault(id(top), []).append(o)
        for model, objs in roots.items():
            if model not in INFO and any(True for _ in model.__table__.foreign_keys) and model.__tablename__.endswith("_lines"): continue
            pack = lambda o: [dict(t=x.__tablename__, d=_dump(x)) for x in [o, *kids.get(id(o), [])]]
            if len(objs) > BATCH:
                sec, kind, _ = _info(s, objs[0])
                new.append(_entry(DELETE, sec, kind, f"{len(objs):,} {kind} اتمسحوا مرة واحدة", model.__tablename__, 0, dict(rows=[r for o in objs for r in pack(o)])))
            else:
                for o in objs:
                    sec, kind, title = _info(s, o); new.append(_entry(DELETE, sec, kind, title, model.__tablename__, o.id, dict(rows=pack(o)), _reason(o)))
        off = {}
        for o in s.dirty:
            if getattr(o, "_no_trash", False): continue
            spec = STATES.get(type(o)); model = type(o)
            if model is M.Expense:
                hd, hs = sa_inspect(o).attrs.deleted.history, sa_inspect(o).attrs.status.history
                if hd.has_changes(): (off.setdefault((model, CANCEL), []).append((o, dict(field="deleted", prev=False)))) if o.deleted else _close(s, o)
                elif hs.has_changes(): (off.setdefault((model, CANCEL), []).append((o, dict(field="status", prev=hs.deleted[0] if hs.deleted else "مسجل")))) if o.status == "ملغي" else _close(s, o)
                continue
            if not spec: continue
            h = getattr(sa_inspect(o).attrs, spec[0]).history
            if not h.has_changes(): continue
            now, was = getattr(o, spec[0]), (h.deleted[0] if h.deleted else None)
            if now in spec[1] and was not in spec[1]: off.setdefault((model, spec[2]), []).append((o, dict(field=spec[0], prev=was)))
            elif now not in spec[1] and (was in spec[1] or was is None): _close(s, o)
        for (model, mode), L in off.items():
            if len(L) > BATCH:
                sec, kind, _ = _info(s, L[0][0])
                new.append(_entry(mode, sec, kind, f"{len(L):,} {kind} — {mode} مرة واحدة", model.__tablename__, 0, dict(ids=[o.id for o, _ in L], **L[0][1])))
            else:
                for o, p in L: sec, kind, title = _info(s, o); new.append(_entry(mode, sec, kind, title, model.__tablename__, o.id, p, _reason(o)))
    s.add_all(new)


def _close(s, o):
    """السجل رجع من شاشته نفسها → يتشال من المحذوفات."""
    for t in s.scalars(select(Trash).where(Trash.table_name == o.__tablename__, Trash.row_id == o.id, Trash.restored_at.is_(None), Trash.mode != DELETE)):
        t.restored_at = dt.datetime.now(); t.restored_by = _user()[:60]


event.listen(Session, "before_flush", _before_flush)


def backfill():
    """أول تشغيل: اللي ملغي أو موقوف من قبل السلة ينزل فيها (اللي اتمسح نهائي زمان مش موجود أصلًا)."""
    with db.session() as s:
        if s.get(M.Setting, "trash_backfilled"): return
        for model, (field, off, mode) in list(STATES.items()) + [(M.Expense, ("deleted", (True,), CANCEL)), (M.Expense, ("status", ("ملغي",), CANCEL))]:
            for o in s.scalars(select(model).where(getattr(model, field).in_(off))):
                sec, kind, title = _info(s, o); prev = dict(active=True, deleted=False).get(field, "")
                x = _entry(mode, sec, kind, title, model.__tablename__, o.id, dict(field=field, prev=prev), _reason(o))
                x.username = getattr(o, "deleted_by", "") or ""; x.at = getattr(o, "deleted_at", None) or getattr(o, "created_at", None) or dt.datetime.now(); x.old = True; s.add(x)
        s.add(M.Setting(key="trash_backfilled", value="1")); s.commit()


# ------------------------------------------------------------------ العرض
def _locked(t):
    if t.table_name == "invoices" and t.mode == CANCEL and t.kind == "فاتورة":
        return "بترجع مع إذن التسليم بتاعها" if json.loads(t.payload or "{}").get("prev") == "مسودة" else "فاتورة نهائية اتلغت — بتتعمل فاتورة جديدة"
    return ""


def rows(section="", mode="", q="", d1=None, d2=None, restored=False, limit=5000):
    with db.session() as s:
        st = select(Trash).order_by(Trash.at.desc(), Trash.id.desc())
        st = st.where(Trash.restored_at.is_not(None) if restored else Trash.restored_at.is_(None))
        if section: st = st.where(Trash.section == section)
        if mode: st = st.where(Trash.mode == mode)
        if d1: st = st.where(Trash.at >= dt.datetime.combine(d1, dt.time()))
        if d2: st = st.where(Trash.at < dt.datetime.combine(d2, dt.time()) + dt.timedelta(days=1))
        if q:
            k = f"%{q.strip()}%"; st = st.where(db.hit(q, Trash.title) | db.hit(q, Trash.kind) | db.hit(q, Trash.username) | db.hit(q, Trash.reason))
        return [dict(id=t.id, at=t.at, at_s="قبل السلة" if t.old else f"{t.at:%Y-%m-%d %H:%M}", user=t.username, mode=t.mode, section=t.section, kind=t.kind, title=t.title,
                     reason=t.reason, note=_locked(t), can=not _locked(t), back=f"{t.restored_at:%Y-%m-%d %H:%M} — {t.restored_by}" if t.restored_at else "") for t in s.scalars(st.limit(limit))]


def sections():
    with db.session() as s: return list(s.scalars(select(Trash.section).distinct().order_by(Trash.section)))


def stats():
    with db.session() as s:
        by = dict(s.execute(select(Trash.mode, func.count()).where(Trash.restored_at.is_(None)).group_by(Trash.mode)).all())
        return dict(total=sum(by.values()), back=s.scalar(select(func.count()).select_from(Trash).where(Trash.restored_at.is_not(None))) or 0, **{k: by.get(k, 0) for k in KINDS})


LABEL = dict(number="الرقم", code="الكود", name="الاسم", date="التاريخ", amount="المبلغ", total="الإجمالي", notes="ملاحظات", note="ملاحظات", reason="السبب", kind="النوع", status="الحالة",
             method="طريقة الدفع", ref="المرجع", bank="البنك", customer_id="العميل", supplier_id="المورد", employee_id="الموظف", item_id="الصنف", created_by="سجّله", by_user="سجّله", created_at="وقت التسجيل",
             description="البيان", qty="الكمية", boxes="الكراتين", complaint="الشكوى", diagnosis="التشخيص", treatment="العلاج", rest_days="أيام الراحة", phone="التليفون", address="العنوان", category="التصنيف",
             subtotal="قبل الخصم", discount="الخصم", vat="ض.ق.م", penalty="الجزاء", shift="الوردية", effect="المؤثر", unit_price="السعر", payment="الدفع", size="المقاس", sorting="الفرز", item="العهدة", serial="السيريال",
             out_time="الخروج", back_time="العودة", to_whom="موجّهة إلى", doc_type="نوع المستند", due_date="الاستحقاق", cancel_reason="سبب الإلغاء", username="اسم المستخدم", full_name="الاسم الكامل", label="الاسم", governorate="المحافظة",
             tax_id="الرقم الضريبي", approved_by="اعتمده", purchase_date="تاريخ الشراء", cost="التكلفة", before_tax="قبل الضريبة", account="الحساب", car="العربية", driver="السواق")
_REF = dict(customer_id=_cust, supplier_id=_sup, item_id=_item, employee_id=_emp)


def preview(tid):
    """معاينة: (العنوان، [(الحقل، القيمة)]، [سطور السجل])."""
    with db.session() as s:
        t = s.get(Trash, tid)
        if not t: raise ValueError("السجل مش موجود")
        p = json.loads(t.payload or "{}"); raw = p.get("rows")
        if raw is None:
            model = _BY_TABLE[t.table_name]; o = s.get(model, t.row_id) if t.row_id else None
            raw = [dict(d=_dump(x)) for x in [o, *(getattr(o, "lines", None) or [])]] if o is not None else [dict(d=_dump(x)) for x in s.scalars(select(model).where(model.id.in_(p.get("ids", [])[:500])))]
        show = lambda d: [(LABEL[k], (_REF[k](s, v) or v) if k in _REF else (f"{v:,.2f}" if isinstance(v, float) else str(v)[:16].replace("T", " ") if k.endswith("_at") else str(v)))
                          for k, v in d.items() if k in LABEL and v not in (None, "", 0) and not (k == "kind" and t.table_name in ("invoices", "customers", "items", "warehouses"))]
        return f"{t.kind}: {t.title}", (show(raw[0]["d"]) if raw and t.row_id else []), [show(x["d"]) for x in (raw[1:] if t.row_id else raw)[:500]]


# ------------------------------------------------------------------ الاسترجاع
def restore(tid, user_name=""):
    tok = USER.set(user_name) if user_name else None
    try:
        with db.session() as s:
            t = s.get(Trash, tid)
            if not t or t.restored_at: raise ValueError("السجل ده رجع قبل كده")
            if _locked(t): raise ValueError(_locked(t))
            p = json.loads(t.payload or "{}"); note = ""
            try:
                if t.mode == DELETE:
                    _insert(s, p["rows"]); s.flush()
                    for d in [x["d"] for x in p["rows"] if x.get("t") == "stock_moves" and ((x["d"].get("qty") or 0) < 0 or (x["d"].get("boxes") or 0) < 0)]:      # رجوع صرف
                        q, b = s.execute(select(func.coalesce(func.sum(M.StockMove.qty), 0), func.coalesce(func.sum(M.StockMove.boxes), 0)).where(M.StockMove.item_id == d["item_id"], M.StockMove.warehouse_id == d["warehouse_id"])).one()
                        if q < -.001 or b < -.001: raise ValueError("رصيد الصنف دلوقتي مايكفيش يرجّع الصرف ده — هيبقى بالسالب")
                else:
                    model = _BY_TABLE[t.table_name]; ids = p.get("ids") or [t.row_id]
                    for o in [x for k in range(0, len(ids), 900) for x in s.scalars(select(model).where(model.id.in_(ids[k:k + 900])))]: note = _undo(s, o, p, user_name) or note
                t.restored_at = dt.datetime.now(); t.restored_by = (user_name or _user())[:60]; s.commit()
            except IntegrityError:
                s.rollback(); raise ValueError(f"«{t.title}» مينفعش يرجع دلوقتي: فيه سجل تاني واخد نفس الرقم أو الكود، أو السجل اللي تابع له ممسوح — رجّعه الأول. هو لسه موجود في المحذوفات.") from None
            label = f"{t.kind}: {t.title}"
    finally:
        if tok: USER.reset(tok)
    from . import audit
    audit.log(user_name, "استرجاع من المحذوفات", label)
    return f"رجع ✓ — {label}" + (f" — {note}" if note else "")


def _insert(s, rows_):
    """بيرجّع الصفوف بنفس الـ id؛ ولو الرقم الداخلي اتاخد، بياخد واحد جديد والسطور بتتظبط عليه."""
    con = s.connection(); moved = {}
    def level(r): return sum(1 for c in M.Base.metadata.tables[r["t"]].columns for fk in c.foreign_keys if any(x["t"] == fk.column.table.name and x["t"] != r["t"] for x in rows_))
    for r in sorted(rows_, key=lambda r: (level(r), bool(r["d"].get("parent_id")))):
        tb = M.Base.metadata.tables[r["t"]]; d = {}
        for c in tb.columns:
            if c.name not in r["d"]: continue
            v = r["d"][c.name]
            if v is not None and isinstance(c.type, DateTime): v = dt.datetime.fromisoformat(v)
            elif v is not None and isinstance(c.type, Date): v = dt.date.fromisoformat(v)
            for fk in c.foreign_keys: v = moved.get((fk.column.table.name, v), v)
            d[c.name] = v
        old = d.get("id")
        if old is not None and con.execute(select(tb.c.id).where(tb.c.id == old)).first(): d.pop("id")
        new = con.execute(tb.insert().values(**d)).inserted_primary_key[0]
        if new != old: moved[(r["t"], old)] = new
        if r["t"] == "bank_moves" and d.get("cash_move_number"):       # حركة الخزنة بترجع مع حركة البنك
            c = s.scalar(select(M.CashMove).where(M.CashMove.number == d["cash_move_number"]))
            if c is not None and c.status == "ملغي": c.status = "مسجل"; c._no_trash = True


def _undo(s, o, p, user):
    """يرجّع حالة السجل ويعكس أثر الإلغاء."""
    model, prev = type(o), p.get("prev")
    if model is M.Expense:
        if p["field"] == "deleted": o.deleted = False; o.deleted_by = ""; o.deleted_at = None; o.delete_reason = ""
        else: o.status = "مسجل"; o.cancel_reason = ""
    elif "active" == p.get("field"): o.active = True
    elif model is M.Payment:
        o.status = "مسجل"; o.cancel_reason = ""
        if o.check_state == "مرتد": o.check_state = "تحت التحصيل"; return "الشيك رجع «تحت التحصيل»"
    elif model in (M.SupplierPayment, M.JournalEntry, M.WithholdLine): o.status = "مسجل"; o.cancel_reason = ""
    elif model is M.CashMove: o.status = "مسجل"
    elif model is M.Employee: o.status = prev or "active"; o.status_note = ""
    elif model is M.FixedAsset: o.status = "مسجل"
    elif model is M.Purchase:
        o.status = "مسجلة"; o.cancel_reason = ""
        from .suppliers import _purchase_stock
        for (item, wh), (q, b, net, _nb) in _purchase_stock(s, o.number).items():
            if abs(net) < 1e-9: s.add(M.StockMove(date=dt.date.today(), item_id=item, warehouse_id=wh, qty=q, boxes=b, kind="استرجاع مشتريات", notes=f"استرجاع {o.number}", created_by=user))
    elif model is M.Permit:
        if (o.channel or "local") == "local" and prev in ("معتمد", "", None):     # الاعتماد بيتعمل من الأول: رصيد العميل ممكن يكون اتغيّر
            o.status = "بانتظار الاعتماد"; o.approved_by = ""; o.approved_at = None; o.wh_released = False; return "محتاج اعتماد الحسابات من جديد"
        o.status = prev or "معتمد"
    elif model is M.Delivery: _undo_delivery(s, o, prev, user)
    elif model is M.Invoice: _undo_return(s, o, user)
    else: setattr(o, p["field"], prev)


def _short(s, lines, wh):
    """نواقص المخزن للسطور: [«الصنف: ناقص كذا»]."""
    need = {}
    for l in lines:
        if l.item_id: k = need.setdefault(l.item_id, [l.code, 0.0, 0.0]); k[1] += l.qty or 0; k[2] += l.boxes or 0
    out = []
    for i, (code, q, b) in need.items():
        hq, hb = s.execute(select(func.coalesce(func.sum(M.StockMove.qty), 0), func.coalesce(func.sum(M.StockMove.boxes), 0)).where(M.StockMove.item_id == i, M.StockMove.warehouse_id == wh)).one()
        if hq < q - .001: out.append(f"{code}: ناقص {b - hb:g} كرتونة ({q - hq:,.2f} م²)" if b > hb else f"{code}: ناقص {q - hq:,.2f} م²")
    return out


def _undo_delivery(s, d, prev, user):
    from . import cycle as cy
    p = s.get(M.Permit, d.permit_id)
    if p.status not in (cy.P_APPROVED, cy.P_PARTIAL): raise ValueError(f"الإذن {d.number} تابع لتصريح {p.number} وحالته «{p.status}» — رجّع التصريح أو اعتمده الأول. الإذن لسه موجود في المحذوفات.")
    pl = {l.id: l for l in p.lines}
    for x in d.lines:
        l = pl.get(x.permit_line_id)
        if l and x.boxes > l.boxes - l.delivered_boxes + 1e-6: raise ValueError(f"الصنف {x.code}: باقي التصريح {l.boxes - l.delivered_boxes:g} كرتونة والإذن محتاج {x.boxes:g} — اتصرف مكانه إذن تاني. الإذن لسه موجود في المحذوفات.")
    miss = _short(s, d.lines, d.warehouse_id)
    if miss: raise ValueError("البضاعة مش كفاية دلوقتي — " + "، ".join(miss[:6]) + ". الإذن لسه موجود في المحذوفات، ورجّعه أول ما الرصيد يكفي.")
    for x in d.lines:
        l = pl.get(x.permit_line_id)
        if l: l.delivered_boxes = cy.r2(l.delivered_boxes + x.boxes); l.delivered_qty = cy.r3(l.delivered_qty + x.qty)
        if x.item_id: s.add(M.StockMove(date=dt.date.today(), item_id=x.item_id, warehouse_id=d.warehouse_id, qty=-x.qty, boxes=-x.boxes, kind="استرجاع صرف", notes=f"{d.cp_number} / {d.number}", created_by=user))
    inv = s.get(M.Invoice, d.invoice_id) if d.invoice_id else None
    if inv is not None and inv.status == "ملغاة": inv.status = "مسودة"
    d.status = prev or (cy.D_WAIT if inv is not None else cy.D_ISSUED)
    p.status = cy.P_DONE if all(l.delivered_boxes >= l.boxes - 1e-6 for l in p.lines) else cy.P_PARTIAL


def _undo_return(s, inv, user):
    """مرتجع ملغي: يرجع مسودة ويتأكد من جديد إن الكمية لسه متاحة للمرتجع."""
    from . import services as sv
    left = {}
    for l in sv.returnable_lines(inv.ref_invoice_id)["lines"]: left[l["code"]] = left.get(l["code"], 0) + l["left"]
    for l in inv.lines:
        if (l.qty or 0) > left.get(l.code, 0) + .0001: raise ValueError(f"الصنف {l.code}: المتاح للمرتجع {left.get(l.code, 0):g} بس — اتعمل مرتجع تاني مكانه. المرتجع لسه موجود في المحذوفات.")
    was = json.loads(s.scalar(select(Trash.payload).where(Trash.table_name == "invoices", Trash.row_id == inv.id, Trash.restored_at.is_(None)).order_by(Trash.id.desc())) or "{}").get("prev") or "مسودة"
    inv.status = was
    if was == "نهائية": sv._post_stock(s, inv, user)


def restore_many(ids, user_name=""):
    """بيرجّع اللي ينفع ويقول ليه الباقي مرجعش: (رسايل النجاح، رسايل الرفض)."""
    ok, bad, left = [], [], [int(i) for i in ids]
    while left:                                              # اللي تابع لسجل تاني بيتجرّب تاني بعد ما التاني يرجع
        n = len(left); bad = []
        for i in list(left):
            try: ok.append(restore(i, user_name)); left.remove(i)
            except ValueError as x: bad.append(str(x))
        if len(left) == n: break
    return ok, bad
