"""الشيكات المستحقة + الخزنة + المصروفات."""
from __future__ import annotations
import datetime as dt
from sqlalchemy import select, func, or_, case
from sqlalchemy.orm import selectinload
from . import db
from .models import Payment, Expense, CashMove, Customer, Setting, AccountNode, Invoice, InvoiceLine, RoutingLine, BankMove

EXPENSE_CATS = ["كهرباء ومياه", "إيجار", "نقل وشحن", "صيانة", "مرتبات", "مصاريف إدارية", "عمولات", "ضرائب ورسوم",
                "دعاية وتسويق", "مشتريات نثرية", "بنزين وانتقالات", "أخرى"]


def _next(s, model, prefix, key):
    return db.next_number(s, key, prefix, model, model.number)


def _pref(s, key, default):
    """يقرا بادئة الترقيم من الإعدادات (قابلة للتعديل من شاشة الإعدادات)، وإلا الافتراضي."""
    o = s.get(Setting, key)
    return o.value.strip() if o and o.value and o.value.strip() else default


# ----------------------------------------------------------------- الشيكات
def checks(state="", d1=None, d2=None, q="") -> list[dict]:
    """الشيكات اللي اتسجّلت في التحصيل: state = '' الكل / 'due' تحت التحصيل / 'cashed' محصّل / 'bounced' مرتد"""
    with db.session() as s:
        st = select(Payment).options(selectinload(Payment.customer)).where(Payment.method == "شيك").order_by(Payment.due_date, Payment.id)
        if d1: st = st.where(Payment.due_date >= d1)
        if d2: st = st.where(Payment.due_date <= d2)
        if q:
            like = f"%{q}%"; st = st.join(Customer).where(or_(db.hit(like, Payment.ref), db.hit(like, Customer.name), db.hit(like, Payment.bank)))
        out = []
        for p in s.scalars(st):
            cs = p.check_state or ("مرتد" if p.status == "ملغي" else "تحت التحصيل")
            if state == "due" and cs != "تحت التحصيل": continue
            if state == "cashed" and cs != "محصّل": continue
            if state == "bounced" and cs != "مرتد": continue
            days = (p.due_date - dt.date.today()).days if p.due_date else None
            out.append(dict(id=p.id, number=p.number, customer=p.customer.name, customer_id=p.customer_id, amount=p.amount, currency=p.currency,
                            ref=p.ref, bank=p.bank, due=p.due_date, date=p.date, state=cs, days=days, notes=p.notes))
        return out


def set_check(payment_id, state, user_name="", reason=""):
    """علّم الشيك: «محصّل» أو «مرتد». المرتد بيلغي الإيصال فالرصيد يرجع على العميل."""
    from . import collections as col
    with db.session() as s:
        p = s.get(Payment, payment_id)
        if not p or p.method != "شيك": raise ValueError("مش شيك")
        if p.status == "ملغي": raise ValueError("الشيك ملغي")
    if state == "مرتد":
        if not (reason or "").strip(): raise ValueError("اكتب سبب ارتداد الشيك")
        col.cancel_payment(payment_id, reason or "شيك مرتد", user_name)
        with db.session() as s:
            pn = s.get(Payment, payment_id); pn.check_state = "مرتد"; num = pn.number; s.commit()
        _audit("شيك مرتد", num, reason or "", user_name)
        return
    with db.session() as s:
        p = s.get(Payment, payment_id); p.check_state = state; num = p.number; s.commit()
    _audit(f"شيك {state}", num, "", user_name)


def checks_stats():
    today = dt.date.today(); soon = today + dt.timedelta(days=7)
    with db.session() as s:
        base = select(func.coalesce(func.sum(Payment.amount), 0)).where(Payment.method == "شيك", Payment.status == "مسجل",
                                                                        or_(Payment.check_state == "", Payment.check_state == "تحت التحصيل"))
        cnt = lambda w: int(s.scalar(select(func.count(Payment.id)).where(Payment.method == "شيك", Payment.status == "مسجل",
                                     or_(Payment.check_state == "", Payment.check_state == "تحت التحصيل")).where(w)) or 0)
        return dict(due_amount=float(s.scalar(base) or 0), overdue=cnt(Payment.due_date < today), soon=cnt(Payment.due_date.between(today, soon)))


def checks_due_alert() -> int:
    today = dt.date.today(); soon = today + dt.timedelta(days=7)
    with db.session() as s:
        return int(s.scalar(select(func.count(Payment.id)).where(Payment.method == "شيك", Payment.status == "مسجل",
                   or_(Payment.check_state == "", Payment.check_state == "تحت التحصيل"), Payment.due_date <= soon)) or 0)


# ----------------------------------------------------------------- المصروفات
def _audit(action, target="", detail="", user=""):
    """تسجيل الحركة في سجل الرقابة والتدقيق (AuditLog) — بيتجاهل أي خطأ عشان ما يوقفش العملية."""
    try:
        from .hr import log_action
        log_action(action, target, detail, user or None)
    except Exception:
        pass


def _r2(x): return round(float(x or 0), 2)


# ===================================================================== الإيداعات البنكية (خزنة ← بنك)
def add_bank_deposit(bank, amount, user_name="", date=None, account_no="", ref="", notes="", direction="إيداع"):
    """إيداع: بياخد كاش من الخزنة (منصرف) ويزوّد رصيد البنك. سحب: العكس (بنك ← خزنة = وارد للخزنة).
    بيربط حركة البنك بحركة الخزنة عشان الاتنين يتظبطوا مع بعض."""
    amount = _r2(amount)
    if amount <= 0: raise ValueError("اكتب المبلغ")
    if not (bank or "").strip(): raise ValueError("اكتب اسم البنك")
    if direction not in ("إيداع", "سحب"): raise ValueError("النوع")
    bank = bank.strip()
    # حركة الخزنة المقابلة: إيداع = منصرف من الخزنة، سحب = وارد للخزنة
    cash_dir = "منصرف" if direction == "إيداع" else "وارد"
    reason = f"{direction} بنكي — {bank}"
    cm_num = add_cash(cash_dir, amount, reason, user_name=user_name, date=date, ref=ref, account=f"بنك {bank}")
    with db.session() as s:
        num = _next(s, BankMove, "BK", "bk_next")
        s.add(BankMove(number=num, date=date or dt.date.today(), bank=bank, direction=direction, amount=amount,
                       account_no=(account_no or "").strip(), ref=(ref or "").strip(), cash_move_number=cm_num,
                       notes=(notes or "").strip(), created_by=user_name))
        s.commit()
    _audit(f"{direction} بنكي", num, f"{bank} — {amount:,.2f}", user_name)
    return num


def bank_moves_list(d1=None, d2=None, bank="", q=""):
    with db.session() as s:
        st = select(BankMove).order_by(BankMove.id.desc())
        if d1: st = st.where(BankMove.date >= d1)
        if d2: st = st.where(BankMove.date <= d2)
        if bank: st = st.where(BankMove.bank == bank)
        if q: st = st.where(db.hit(q, BankMove.bank) | db.hit(q, BankMove.ref) | db.hit(q, BankMove.number))
        return [dict(id=m.id, number=m.number, date=f"{m.date:%d/%m/%Y}" if m.date else "", bank=m.bank, direction=m.direction, amount=_r2(m.amount),
                     account_no=m.account_no, ref=m.ref, cash=m.cash_move_number, notes=m.notes, by=m.created_by)
                for m in s.scalars(st.limit(3000))]


def bank_balances():
    """رصيد كل بنك = مجموع الإيداعات − السحوبات."""
    with db.session() as s:
        rows = s.execute(select(BankMove.bank,
                                func.coalesce(func.sum(case((BankMove.direction == "إيداع", BankMove.amount), else_=-BankMove.amount)), 0))
                         .group_by(BankMove.bank)).all()
        return [dict(bank=b, balance=_r2(bal)) for b, bal in rows if b]


def bank_names():
    with db.session() as s:
        return [b for (b,) in s.execute(select(BankMove.bank).distinct()).all() if b]


def save_routing(doc_type, doc_id, lines):
    """يحفظ سطور التوجيه الحسابي لمستند (صرف/وارد/صادر خزنة) — بيستبدل القديم.
    lines: list[dict(main, sub, amount, discount, net, notes)]."""
    with db.session() as s:
        prev = []                                    # شاشة التوجيه مفيهاش خانة البيان — نحافظ على المكتوب في السند
        for old in s.scalars(select(RoutingLine).where(RoutingLine.doc_type == doc_type, RoutingLine.doc_id == doc_id).order_by(RoutingLine.sort, RoutingLine.id)):
            prev.append((_r2(old.amount), _r2(old.discount), old.notes or "", old.est_notes or "")); s.delete(old)
        for i, ln in enumerate(lines or []):
            amt = _r2(ln.get("amount")); disc = _r2(ln.get("discount"))
            nt = ln.get("net"); net = _r2(nt) if nt not in (None, "") else _r2(amt - disc)
            main = (ln.get("main") or "").strip(); sub = (ln.get("sub") or "").strip()
            if not main and not sub and amt == 0: continue
            nt_, es_ = (ln.get("notes") or "").strip(), (ln.get("est_bayan") or "").strip()
            if not nt_ and not es_ and prev:
                hit = next((x for x in prev if x[:2] == (amt, disc)), None)
                if hit: prev.remove(hit); nt_, es_ = hit[2], hit[3]
            s.add(RoutingLine(doc_type=doc_type, doc_id=doc_id, main_account=main, sub_account=sub,
                              amount=amt, discount=disc, net=net, notes=nt_[:200], est_notes=es_[:200], sort=i))
        s.commit()


def routing_for(doc_type, doc_id) -> list[dict]:
    with db.session() as s:
        rows = s.scalars(select(RoutingLine).where(RoutingLine.doc_type == doc_type, RoutingLine.doc_id == doc_id)
                         .order_by(RoutingLine.sort, RoutingLine.id)).all()
        return [dict(id=r.id, main=r.main_account, sub=r.sub_account, amount=r.amount,
                     discount=r.discount, net=r.net, notes=r.notes, est_bayan=r.est_notes or "") for r in rows]


def routing_map(doc_type, ids) -> dict:
    """التوجيه لكذا مستند مرة واحدة: {id: [سطور]} — استعلام لكل إيصال كان بيبطّأ الشاشة."""
    out, ids = {}, list(ids)
    with db.session() as s:
        for k in range(0, len(ids), 500):
            for r in s.scalars(select(RoutingLine).where(RoutingLine.doc_type == doc_type, RoutingLine.doc_id.in_(ids[k:k + 500])).order_by(RoutingLine.sort, RoutingLine.id)):
                out.setdefault(r.doc_id, []).append(dict(main=r.main_account or "", sub=r.sub_account or "", amount=r.amount or 0, discount=r.discount or 0, net=r.net or 0, notes=r.notes or ""))
    return out


AC_PENDING = "مصروفات بانتظار التوجيه"


def split_routing(lines, total, fallback, sub="") -> list[tuple]:
    """يوزّع مبلغ المستند على حسابات بنوده: [(الحساب، الفرعي، المبلغ)]. كان كله بيترحّل على حساب أول بند.
    البند اللي من غير حساب على «مصروفات بانتظار التوجيه» لحد ما يتوجّه، وأي فرق عن إجمالي المستند بيتحط على fallback."""
    total = _r2(total)
    if not any(r["main"] for r in lines): return [(AC_PENDING if lines else fallback, "" if lines else sub, total)]
    out = {}
    for r in lines:
        k = (r["main"], r["sub"] or "") if r["main"] else (AC_PENDING, ""); out[k] = _r2(out.get(k, 0) + (r["net"] or 0))
    d = _r2(total - sum(out.values()))
    if d: k = next((x for x in out if x[0] != AC_PENDING), (fallback, sub)); out[k] = _r2(out[k] + d)
    return [(a, b, v) for (a, b), v in out.items() if v]


def routing_total(doc_type, doc_id) -> float:
    return _r2(sum(r["net"] for r in routing_for(doc_type, doc_id)))


def add_expense(category, amount, user_name="", date=None, method="نقدي", ref="", notes="", number=None, account="", routing=None):
    amount = round(float(amount or 0), 2)
    if amount <= 0: raise ValueError("اكتب المبلغ")
    if not (category or "").strip(): raise ValueError("اختار بند المصروف")
    with db.session() as s:
        if number and s.scalar(select(func.count(Expense.id)).where(Expense.number == number)): raise ValueError("رقم المصروف موجود")
        e = Expense(number=number or _next(s, Expense, _pref(s, "ex_prefix", "EX"), "ex_next"), date=date or dt.date.today(), category=category.strip(),
                    amount=amount, method=method, ref=(ref or "").strip(), notes=(notes or "").strip(), account=(account or "").strip(), created_by=user_name)
        s.add(e); s.commit(); num = e.number; eid = e.id
    if routing: save_routing("expense", eid, routing)
    _audit("صرف نقدية", num, f"{category.strip()} — {amount:,.2f} — توجيه: {account or '—'}", user_name)
    return num


def cancel_expense(expense_id, reason, user_name=""):
    if not (reason or "").strip(): raise ValueError("اكتب سبب الإلغاء")
    with db.session() as s:
        e = s.get(Expense, expense_id)
        if not e or e.status == "ملغي": raise ValueError("ملغي بالفعل")
        e.status = "ملغي"; e.cancel_reason = f"{reason.strip()} — {user_name} {dt.datetime.now():%d/%m/%Y %H:%M}"[:200]; s.commit(); num = e.number
    _audit("إلغاء سند صرف", num, reason.strip(), user_name)
    return num


def approve_expense(expense_id, user_name="", approve=True):
    """الموافقة على سند الصرف (المراجعة) — أو إلغاء الموافقة."""
    with db.session() as s:
        e = s.get(Expense, expense_id)
        if not e or e.status != "مسجل": raise ValueError("السند مش موجود أو ملغي")
        e.approved = bool(approve); e.approved_by = user_name if approve else ""
        e.approved_at = dt.datetime.now() if approve else None
        s.commit(); num = e.number
    _audit("اعتماد سند صرف" if approve else "إلغاء اعتماد صرف", num, "", user_name)
    return num


def expense_mark_printed(expense_id):
    """زوّد عدّاد طباعة السند (رقابة ضد إعادة الطباعة الاحتيالية) — يرجّع العدد الجديد."""
    with db.session() as s:
        e = s.get(Expense, expense_id)
        if not e: return 0
        e.print_count = int(getattr(e, "print_count", 0) or 0) + 1
        s.commit(); n = e.print_count; num = e.number
    _audit("طباعة سند صرف", num, f"الطبعة رقم {n}", "")
    return n


def expense_soft_delete(expense_id, reason, user_name=""):
    """حذف soft لسند الصرف (قابل للاسترجاع) مع توثيق كامل."""
    if not (reason or "").strip(): raise ValueError("اكتب سبب الحذف")
    with db.session() as s:
        e = s.get(Expense, expense_id)
        if not e: raise ValueError("السند مش موجود")
        if getattr(e, "deleted", False): raise ValueError("محذوف بالفعل")
        e.deleted = True; e.deleted_by = user_name; e.deleted_at = dt.datetime.now()
        e.delete_reason = reason.strip()[:200]; s.commit(); num = e.number
    _audit("حذف سند صرف (soft)", num, reason.strip(), user_name)
    return num


def expense_restore(expense_id, user_name=""):
    """استرجاع سند صرف محذوف soft."""
    with db.session() as s:
        e = s.get(Expense, expense_id)
        if not e or not getattr(e, "deleted", False): raise ValueError("السند مش محذوف")
        e.deleted = False; e.deleted_by = ""; e.deleted_at = None; e.delete_reason = ""
        s.commit(); num = e.number
    _audit("استرجاع سند صرف", num, "", user_name)
    return num


def expense_set_lock(expense_id, unlock, user_name=""):
    """فتح/قفل سند الصرف للتعديل (رقابة المدير) — unlock=True يفتح للتعديل."""
    with db.session() as s:
        e = s.get(Expense, expense_id)
        if not e: raise ValueError("السند مش موجود")
        e.edit_unlocked = bool(unlock); e.edit_unlocked_by = user_name if unlock else ""
        s.commit(); num = e.number
    _audit("فتح تعديل سند" if unlock else "قفل سند", num, "", user_name)
    return num


def expenses_list(d1=None, d2=None, q="", category="", include_deleted=False) -> list[dict]:
    with db.session() as s:
        st = select(Expense).order_by(Expense.date.desc(), Expense.id.desc())
        if d1: st = st.where(Expense.date >= d1)
        if d2: st = st.where(Expense.date <= d2)
        if category: st = st.where(Expense.category == category)
        if not include_deleted: st = st.where(Expense.deleted == False)  # noqa: E712
        if q:
            like = f"%{q}%"; st = st.where(or_(db.hit(like, Expense.number), db.hit(like, Expense.category), db.hit(like, Expense.notes), db.hit(like, Expense.ref)))
        return [dict(id=e.id, number=e.number, date=e.date, category=e.category, amount=e.amount, method=e.method, ref=e.ref,
                     account=e.account, notes=e.notes, status=e.status, cancel=e.cancel_reason, by=e.created_by,
                     approved=bool(getattr(e, "approved", False)), approved_by=getattr(e, "approved_by", "") or "",
                     print_count=int(getattr(e, "print_count", 0) or 0), deleted=bool(getattr(e, "deleted", False)),
                     edit_unlocked=bool(getattr(e, "edit_unlocked", False))) for e in s.scalars(st.limit(5000))]


# ----------------------------------------------------------------- الخزنة
def add_cash(direction, amount, reason, user_name="", date=None, ref="", number=None, account="", routing=None, extra=None):
    """extra: بيانات اللي دفع {payer, phone, nat, desc} — بتطلع في الإيصال."""
    amount = round(float(amount or 0), 2); reason = (reason or "").strip()[:120]
    if amount <= 0: raise ValueError("اكتب المبلغ")
    if direction not in ("وارد", "منصرف"): raise ValueError("النوع")
    if not (reason or "").strip(): raise ValueError("اكتب السبب")
    with db.session() as s:
        _pfx, _key = (_pref(s, "ci_prefix", "CM"), "ci_next") if direction == "وارد" else ("CM", "cm_next")
        m = CashMove(number=number or _next(s, CashMove, _pfx, _key), date=date or dt.date.today(), direction=direction,
                     amount=amount, reason=reason.strip(), ref=(ref or "").strip(), account=(account or "").strip(), created_by=user_name)
        if extra and any(extra.values()):
            from . import custom_fields as cf
            m.extra = cf.dump({k: v for k, v in extra.items() if v})
        s.add(m); s.commit(); num = m.number; mid = m.id
    if routing: save_routing("cashin" if direction == "وارد" else "cashout", mid, routing)
    _audit(f"خزنة {direction}", num, f"{amount:,.2f} — {reason.strip()}", user_name)
    return num


def cash_short(amount):
    """تنبيه لو الصرف ده هينزّل الخزنة بالسالب (مش منع). فاضي = تمام."""
    b = cash_balance(); return "" if b - amount >= -.005 else f"⚠ رصيد الخزنة {b:,.2f} والمبلغ {amount:,.2f} — الخزنة هتنزل بالسالب ({b - amount:,.2f})."


def bank_short(bank, amount):
    b = next((x["balance"] for x in bank_balances() if x["bank"] == (bank or "").strip()), 0.0); return "" if b - amount >= -.005 else f"⚠ رصيد {bank} {b:,.2f} والمبلغ {amount:,.2f} — هينزل بالسالب ({b - amount:,.2f})."


def cash_balance(until=None) -> float:
    """الكاش في الخزنة = تحصيل نقدي + وارد يدوي + قيود يومية على الخزنة − مصروفات نقدي − منصرف يدوي − دفعات الموردين النقدي"""
    from .models import SupplierPayment, JournalEntry, JournalLine
    with db.session() as s:
        f = lambda q: float(s.scalar(q) or 0)
        pin = select(func.coalesce(func.sum(Payment.amount), 0)).where(Payment.status == "مسجل", Payment.method == "نقدي", Payment.currency == "EGP")
        exp = select(func.coalesce(func.sum(Expense.amount), 0)).where(Expense.status == "مسجل", Expense.method == "نقدي", Expense.approved == True)  # noqa: E712 — المعتمد بس هو اللي بيخصم من الخزنة
        cin = select(func.coalesce(func.sum(CashMove.amount), 0)).where(CashMove.status == "مسجل", CashMove.direction == "وارد")
        cout = select(func.coalesce(func.sum(CashMove.amount), 0)).where(CashMove.status == "مسجل", CashMove.direction == "منصرف")
        sup = select(func.coalesce(func.sum(SupplierPayment.amount), 0)).where(SupplierPayment.status == "مسجل", SupplierPayment.method == "نقدي")
        # #211: قيود اليومية على حساب الخزنة النقدية تتحسب في الكاش الفعلي (مدين = وارد، دائن = منصرف)
        jcash = select(func.coalesce(func.sum(JournalLine.debit - JournalLine.credit), 0)).select_from(JournalLine).join(
            JournalEntry, JournalEntry.id == JournalLine.entry_id).where(JournalEntry.status == "مسجل", JournalLine.account == AC_CASH)
        if until:
            sup = sup.where(SupplierPayment.date <= until)
            pin = pin.where(Payment.date <= until); exp = exp.where(Expense.date <= until)
            cin = cin.where(CashMove.date <= until); cout = cout.where(CashMove.date <= until)
            jcash = jcash.where(JournalEntry.date <= until)
        return round(f(pin) + f(cin) + f(jcash) - f(exp) - f(cout) - f(sup), 2)


def first_date() -> dt.date:
    """أول يوم عليه حركة مالية — بداية «كل التواريخ»."""
    from .models import SupplierPayment, JournalEntry
    with db.session() as s: l = [s.scalar(select(func.min(x.date))) for x in (Invoice, Payment, Expense, CashMove, BankMove, SupplierPayment, JournalEntry)]
    return min([d for d in l if d] + [dt.date.today()])


def cash_ledger(d1, d2) -> list[dict]:
    """كشف حركة الخزنة في فترة (وارد/منصرف) مرتّب بالتاريخ، مع رصيد أول المدة"""
    from .models import SupplierPayment
    rows = []
    with db.session() as s:
        for y in s.scalars(select(SupplierPayment).options(selectinload(SupplierPayment.supplier)).where(SupplierPayment.status == "مسجل",
                           SupplierPayment.method == "نقدي", SupplierPayment.date >= d1, SupplierPayment.date <= d2)):
            rows.append(dict(date=y.date, ref=y.number, desc=f"دفعة لمورد — {y.supplier.name}", vin=0.0, vout=y.amount))
        for p in s.scalars(select(Payment).options(selectinload(Payment.customer)).where(Payment.status == "مسجل", Payment.method == "نقدي",
                           Payment.currency == "EGP", Payment.date >= d1, Payment.date <= d2)):
            rows.append(dict(date=p.date, ref=p.number, desc=f"تحصيل نقدي — {p.customer.name}", vin=p.amount, vout=0.0))
        for e in s.scalars(select(Expense).where(Expense.status == "مسجل", Expense.method == "نقدي", Expense.approved == True, Expense.date >= d1, Expense.date <= d2)):  # noqa: E712
            rows.append(dict(date=e.date, ref=e.number, desc=f"مصروف — {e.category}" + (f" ({e.notes})" if e.notes else ""), vin=0.0, vout=e.amount))
        for m in s.scalars(select(CashMove).where(CashMove.status == "مسجل", CashMove.date >= d1, CashMove.date <= d2)):
            rows.append(dict(date=m.date, ref=m.number, desc=m.reason, vin=m.amount if m.direction == "وارد" else 0.0,
                             vout=m.amount if m.direction == "منصرف" else 0.0))
        # #211: قيود اليومية على حساب الخزنة النقدية تظهر في يومية حركة الخزينة (مدين = وارد، دائن = منصرف)
        from .models import JournalEntry, JournalLine
        for jl, je in s.execute(select(JournalLine, JournalEntry).join(JournalEntry, JournalEntry.id == JournalLine.entry_id).where(
                JournalEntry.status == "مسجل", JournalLine.account == AC_CASH, JournalEntry.date >= d1, JournalEntry.date <= d2)):
            rows.append(dict(date=je.date, ref=je.number, desc=je.description or "قيد يومية", vin=jl.debit or 0.0, vout=jl.credit or 0.0))
    rows.sort(key=lambda r: (r["date"], r["ref"]))
    bal = cash_balance(d1 - dt.timedelta(days=1)); out = [dict(date=d1, ref="", desc="رصيد أول المدة", vin=0.0, vout=0.0, bal=bal)]
    for r in rows: bal += r["vin"] - r["vout"]; r["bal"] = round(bal, 2); out.append(r)
    return out


# ----------------------------------------------------------------- قوائم عرض (وارد/صادر/بنكي)
def _pay_rows(methods, d1, d2, q):
    with db.session() as s:
        st = select(Payment).options(selectinload(Payment.customer)).where(Payment.status == "مسجل", Payment.method.in_(methods)).order_by(Payment.date.desc(), Payment.id.desc())
        if d1: st = st.where(Payment.date >= d1)
        if d2: st = st.where(Payment.date <= d2)
        if q:
            like = f"%{q}%"; st = st.join(Customer).where(or_(db.hit(like, Payment.number), db.hit(like, Payment.ref), db.hit(like, Customer.name)))
        return [dict(id=p.id, number=p.number, date=p.date, party=p.customer.name, amount=p.amount, method=p.method, ref=p.ref, bank=p.bank, notes=p.notes, currency=p.currency or "EGP", by=p.created_by or "", phone=p.customer.phone or "") for p in s.scalars(st.limit(5000))]


def cash_receipts(d1=None, d2=None, q=""):
    """وارد الصندوق: تحصيل نقدي من العملاء + إضافات كاش يدوية"""
    rows = [dict(r, source="تحصيل عميل") for r in _pay_rows(["نقدي"], d1, d2, q)]
    with db.session() as s:
        st = select(CashMove).where(CashMove.status == "مسجل", CashMove.direction == "وارد").order_by(CashMove.date.desc(), CashMove.id.desc())
        if d1: st = st.where(CashMove.date >= d1)
        if d2: st = st.where(CashMove.date <= d2)
        if q: st = st.where(or_(db.hit(q, CashMove.number), db.hit(q, CashMove.reason), db.hit(q, CashMove.ref), CashMove.extra.contains(q.strip()) if q.strip().isdigit() else db.hit(q, CashMove.reason)))
        from . import custom_fields as cf
        for m in s.scalars(st):
            x = cf.read(m); who = x.get("payer", "")
            rows.append(dict(id="C" + str(m.id), cid=m.id, number=m.number, date=m.date, party=m.reason, amount=m.amount, method="كاش", ref=m.ref, source="إضافة كاش", notes="", currency="EGP", by=m.created_by or "",
                             account=m.account or "", payer=who if who and m.reason.startswith(who) else "", phone=x.get("phone", ""), nat=x.get("nat", ""), desc=x.get("desc", "")))
    return sorted(rows, key=lambda r: r["date"], reverse=True)


def cash_payments(d1=None, d2=None, q=""):
    """صادر الصندوق: مصروفات نقدي + سحب/إيداع بنك"""
    rows = []
    for e in expenses_list(d1, d2, q):
        if e["status"] == "مسجل" and e["method"] == "نقدي":
            rows.append(dict(id="E" + str(e["id"]), number=e["number"], date=e["date"], party=e["category"], amount=e["amount"], source="مصروف", ref=e["ref"], notes=e["notes"]))
    with db.session() as s:
        st = select(CashMove).where(CashMove.status == "مسجل", CashMove.direction == "منصرف").order_by(CashMove.date.desc())
        if d1: st = st.where(CashMove.date >= d1)
        if d2: st = st.where(CashMove.date <= d2)
        if q: st = st.where(or_(db.hit(q, CashMove.number), db.hit(q, CashMove.reason)))
        rows += [dict(id="C" + str(m.id), number=m.number, date=m.date, party=m.reason, amount=m.amount, source="سحب/إيداع بنك", ref=m.ref, notes="") for m in s.scalars(st)]
        from .models import SupplierPayment, Supplier
        sy = select(SupplierPayment, Supplier.name).join(Supplier, SupplierPayment.supplier_id == Supplier.id).where(SupplierPayment.status == "مسجل", SupplierPayment.method == "نقدي")
        if d1: sy = sy.where(SupplierPayment.date >= d1)
        if d2: sy = sy.where(SupplierPayment.date <= d2)
        if q: sy = sy.where(or_(db.hit(q, SupplierPayment.number), db.hit(q, Supplier.name)))
        rows += [dict(id="S" + str(y.id), number=y.number, date=y.date, party=nm, amount=y.amount, source="دفعة لمورد", ref=y.ref, notes=y.notes) for y, nm in s.execute(sy)]
    return sorted(rows, key=lambda r: r["date"], reverse=True)


def bank_receipts(d1=None, d2=None, q=""):
    """المقبوضات البنكية: تحويل / إيداع بنكي"""
    return _pay_rows(["تحويل بنكي", "إيداع بنكي"], d1, d2, q)


def credit_cash_receipts(d1=None, d2=None, q=""):
    """وارد الصندوق - عملاء آجل: التحصيل النقدي من العملاء (بيقلّل مديونيتهم)"""
    return [r for r in _pay_rows(["نقدي"], d1, d2, q) if r["currency"] == "EGP"]


# ====================================================================== شجرة التوجيه الحسابي
# الحسابات الرئيسية الافتراضية (من النظام القديم) — المستخدم يقدر يضيف/يعدّل/يضيف حسابات فرعية (مراكز تكلفة)
DEFAULT_MAIN_ACCOUNTS = [
    "حساب رئيسي", "حساب العملاء", "حساب موردين", "موردين", "مدينون", "دائنون",
    "المرتبات", "إيرادات متنوعة", "توريد", "حساب شخصي", "حساب مصروفات تشغيل",
    "م إدارية وعمومية", "إدارة عموم", "مبالغ تحت التسوية", "مباني وإنشاءات",
    "وسائل نقل وانتقال", "صيانة وإصلاحات", "مصاريف بنكية",
]


def seed_accounts_if_empty():
    with db.session() as s:
        if s.scalar(select(func.count(AccountNode.id))):
            return
        for i, name in enumerate(DEFAULT_MAIN_ACCOUNTS):
            s.add(AccountNode(name=name, kind="main", parent_id=None, sort=i, active=True))
        s.commit()


def account_tree() -> list[dict]:
    """الشجرة كاملة: كل حساب رئيسي ومعاه حساباته الفرعية (مراكز التكلفة)."""
    seed_accounts_if_empty()
    with db.session() as s:
        nodes = list(s.scalars(select(AccountNode).order_by(AccountNode.sort, AccountNode.id)))
    mains = [n for n in nodes if n.parent_id is None]
    subs_by = {}
    for n in nodes:
        if n.parent_id is not None:
            subs_by.setdefault(n.parent_id, []).append(n)
    out = []
    for m in mains:
        out.append(dict(id=m.id, name=m.name, active=m.active,
                        subs=[dict(id=x.id, name=x.name, active=x.active) for x in subs_by.get(m.id, [])]))
    return out


def account_options(active_only=True) -> list[dict]:
    """قائمة مسطّحة للاستخدام في القوائم المنسدلة (التوجيه الحسابي): [{id, label}].
    الحساب الفرعي بيظهر «الرئيسي ← الفرعي»."""
    seed_accounts_if_empty()
    with db.session() as s:
        nodes = list(s.scalars(select(AccountNode).order_by(AccountNode.sort, AccountNode.id)))
    names = {n.id: n.name for n in nodes}
    out = []
    for n in nodes:
        if active_only and not n.active:
            continue
        if n.parent_id is None:
            out.append(dict(id=n.id, label=n.name))
        else:
            out.append(dict(id=n.id, label=f"{names.get(n.parent_id, '')} ← {n.name}"))
    return out


def account_label(node_id) -> str:
    if not node_id:
        return ""
    with db.session() as s:
        n = s.get(AccountNode, int(node_id)) if str(node_id).isdigit() else None
        if not n:
            return ""
        if n.parent_id is None:
            return n.name
        p = s.get(AccountNode, n.parent_id)
        return f"{p.name if p else ''} ← {n.name}"


def add_account(name, kind="main", parent_id=None):
    name = (name or "").strip()
    if not name:
        raise ValueError("اكتب اسم الحساب")
    with db.session() as s:
        mx = s.scalar(select(func.coalesce(func.max(AccountNode.sort), 0))) or 0
        node = AccountNode(name=name, kind=("sub" if parent_id else "main"),
                           parent_id=int(parent_id) if parent_id else None, sort=mx + 1, active=True)
        s.add(node); s.commit(); return node.id


def rename_account(node_id, name):
    with db.session() as s:
        n = s.get(AccountNode, int(node_id))
        if n:
            n.name = (name or "").strip() or n.name; s.commit()


def toggle_account(node_id, active):
    with db.session() as s:
        n = s.get(AccountNode, int(node_id))
        if n:
            n.active = bool(active); s.commit()


def delete_account(node_id):
    """بيحذف الحساب (ومعاه فروعه لو رئيسي). مش بيأثر على حركات قديمة (بتحتفظ باسم التوجيه كنص)."""
    with db.session() as s:
        n = s.get(AccountNode, int(node_id))
        if not n:
            return
        if n.parent_id is None:
            for sub in s.scalars(select(AccountNode).where(AccountNode.parent_id == n.id)):
                s.delete(sub)
            s.flush()                          # الفروع تتمسح الأول — غير كده القاعدة بترفض حذف الرئيسي
        s.delete(n); s.commit()


# ----------------------------------------------------------------- حساب مسحوبات العملاء (الفواتير الآجلة)
def customer_invoice_items(d1=None, d2=None, q="", only_credit=True) -> list[dict]:
    """تفاصيل أصناف الفواتير — كل صنف جوه كل فاتورة مبيعات (تبويب تفاصيل الأصناف بمسحوبات العملاء)."""
    with db.session() as s:
        st = (select(Invoice.number, Invoice.date, Customer.name, Customer.tax_id,
                     InvoiceLine.code, InvoiceLine.description, InvoiceLine.size, InvoiceLine.sorting,
                     InvoiceLine.boxes, InvoiceLine.qty, InvoiceLine.unit_price, InvoiceLine.net,
                     InvoiceLine.vat, InvoiceLine.total)
              .join(InvoiceLine, InvoiceLine.invoice_id == Invoice.id)
              .join(Customer, Customer.id == Invoice.customer_id)
              .where(Invoice.kind == "sale", Invoice.status != "ملغاة")
              .order_by(Invoice.date.desc(), Invoice.number, InvoiceLine.line_no))
        if only_credit: st = st.where(Invoice.payment == "آجل")
        if d1: st = st.where(Invoice.date >= d1)
        if d2: st = st.where(Invoice.date <= d2)
        if q:
            like = f"%{q}%"
            st = st.where(or_(db.hit(like, Customer.name), db.hit(like, InvoiceLine.code),
                              db.hit(like, InvoiceLine.description), db.hit(like, Invoice.number)))
        out = []
        for r in s.execute(st.limit(10000)):
            cust = (r[2] or "") + (f" — {r[3]}" if r[3] else "")
            out.append(dict(number=r[0], date=r[1], customer=cust, code=r[4] or "", name=r[5] or "", size=r[6] or "",
                            sorting=r[7] or "", boxes=round(r[8] or 0, 2), qty=round(r[9] or 0, 2),
                            price=round(r[10] or 0, 2), net=round(r[11] or 0, 2), vat=round(r[12] or 0, 2),
                            total=round(r[13] or 0, 2), source="النظام الحديث"))
        return out


def customer_withdrawals(d1=None, d2=None, q="", only_credit=True):
    """الفواتير الآجلة للعملاء (مسحوباتهم) في فترة — مع الكراتين والأمتار والضريبة والصافي.
    بيرجّع (rows, kpis). only_credit=True يعرض الآجل بس؛ False يعرض الكل."""
    from sqlalchemy.orm import selectinload
    rows = []
    with db.session() as s:
        st = (select(Invoice).options(selectinload(Invoice.customer), selectinload(Invoice.lines))
              .where(Invoice.status == "نهائية", Invoice.kind == "sale"))
        if only_credit: st = st.where(Invoice.payment == "آجل")
        if d1: st = st.where(Invoice.date >= d1)
        if d2: st = st.where(Invoice.date <= d2)
        if q:
            like = f"%{q.strip()}%"
            st = st.join(Customer, Invoice.customer_id == Customer.id).where(
                or_(db.hit(like, Invoice.number), db.hit(like, Customer.name), db.hit(like, Customer.tax_id)))
        for inv in s.scalars(st.order_by(Invoice.date.desc(), Invoice.id.desc()).limit(5000)):
            boxes = round(sum(l.boxes or 0 for l in inv.lines), 2)
            meters = round(sum(l.qty or 0 for l in inv.lines), 2)
            before = round((inv.subtotal or 0) - (inv.discount or 0), 2)
            rows.append(dict(id=inv.id, number=inv.number, date=inv.date, customer=inv.customer.name if inv.customer else "",
                             boxes=boxes, meters=meters, before_tax=before, vat=round(inv.vat or 0, 2),
                             net=round(inv.total or 0, 2), payment=inv.payment))
    kpis = dict(count=len(rows), net=round(sum(r["net"] for r in rows), 2),
                meters=round(sum(r["meters"] for r in rows), 2), before_tax=round(sum(r["before_tax"] for r in rows), 2))
    return rows, kpis


# ----------------------------------------------------------------- حساب المبيعات — ترحيل تلقائي
def sales_account_ledger(d1=None, d2=None, q="", channel=""):
    """حساب المبيعات (الطرف الدائن من قيد الفاتورة): كل فاتورة نهائية بتترحّل تلقائيًا لحساب المبيعات
    لحظة ما تبقى نهائية — صافي المبيعات (قبل الضريبة) دائن، وضريبة القيمة المضافة حساب منفصل.
    channel: local / cash / export أو فاضي للكل. بيرجّع (rows, kpis)."""
    from sqlalchemy.orm import selectinload
    rows = []; rate = _month_rates()
    with db.session() as s:
        st = select(Invoice).options(selectinload(Invoice.customer)).where(Invoice.status == "نهائية", Invoice.kind == "sale")
        if channel == "export":
            st = st.where(Invoice.channel == "export") if hasattr(Invoice, "channel") else st
        if d1: st = st.where(Invoice.date >= d1)
        if d2: st = st.where(Invoice.date <= d2)
        if q:
            like = f"%{q}%"
            st = st.join(Customer, Invoice.customer_id == Customer.id).where(or_(db.hit(like, Invoice.number), db.hit(like, Customer.name)))
        for inv in s.scalars(st.order_by(Invoice.date.desc(), Invoice.id.desc()).limit(5000)):
            fx = invoice_fx(inv, rate); total = round(round(inv.total or 0, 2) * fx, 2); vat = round(round(inv.vat or 0, 2) * fx, 2)      # الدولار بيتحوّل للجنيه
            before = round((inv.subtotal or 0) - (inv.discount or 0), 2) if fx == 1 else round(total - vat, 2)
            rows.append(dict(id=inv.id, number=inv.number, date=inv.date, customer=inv.customer.name if inv.customer else "",
                             before_tax=before, vat=vat, credit=total, payment=inv.payment))
    kpis = dict(count=len(rows), credit=round(sum(r["credit"] for r in rows), 2),
                sales=round(sum(r["before_tax"] for r in rows), 2), vat=round(sum(r["vat"] for r in rows), 2))
    return rows, kpis


def invoice_posting(invoice_id):
    """القيد المحاسبي المزدوج لفاتورة (عرض فقط — محسوب تلقائيًا، مش بيتخزّن):
    مدين «حساب العملاء» (العميل) / دائن «حساب المبيعات» + «ضريبة القيمة المضافة»."""
    with db.session() as s:
        inv = s.get(Invoice, invoice_id)
        if not inv or inv.status != "نهائية": return []
        before = round((inv.subtotal or 0) - (inv.discount or 0), 2); vat = round(inv.vat or 0, 2); total = round(inv.total or 0, 2)
        cust = inv.customer.name if inv.customer else ""
    out = [dict(account="حساب العملاء", sub=cust, debit=total, credit=0)]
    out.append(dict(account="حساب المبيعات", sub="مبيعات", debit=0, credit=before))
    if vat: out.append(dict(account="ضريبة القيمة المضافة المستحقة", sub="ض.ق.م", debit=0, credit=vat))
    return out


# ----------------------------------------------------------------- الأستاذ العام وميزان المراجعة (قراءة فقط)
# أسماء الحسابات الرئيسية الثابتة في النظام
AC_CASH = "الخزنة النقدية"
AC_CUST = "حساب العملاء"
AC_SALES = "حساب المبيعات"
AC_VAT = "ضريبة القيمة المضافة المستحقة"
AC_BANK = "البنك"
AC_CHECKS = "شيكات تحت التحصيل"
AC_RETURNS = "مرتجعات المبيعات"
AC_SUPP = "حساب موردين"
AC_CLEAR = "توريدات تحت التسوية"            # فاتورة المشتريات مدين وإضافة المخزن دائن — بيقفلوا بعض
AC_WHT = "خصم أ.ت.ص مستحق للضرائب"
AC_FX = "فروق عملة"
AC_CASH_USD = "خزنة الدولار"
AC_OPEN = "أرصدة أول المدة (حقوق ملكية)"
AC_COUNT = "فروق جرد المخازن"
AC_TRANSFER = "تحويلات بين المخازن"
STOCK_ACCOUNTS = {"raw": ("مخزون المواد الخام", "مصروفات مواد خام منصرفة"), "spare": ("مخزون قطع الغيار", "مصروفات قطع غيار منصرفة"), "carton": ("مخزون الكرتون", "مصروفات كرتون منصرف"),
                  "packaging": ("مخزون التعبئة والتغليف", "مصروفات تعبئة وتغليف منصرفة"), "oils": ("مخزون الزيوت والشحومات", "مصروفات زيوت وشحومات منصرفة")}
PURCHASE_EXPENSE = {"صيانة": "مصروفات صيانة وإصلاح", "كتابة وطباعة": "مصروفات كتابة وطباعة", "خدمات": "مصروفات خدمات"}


def _month_rates():
    """سعر الدولار المتسجل للشهر (نفس current_rate) — بيتقرا مرة واحدة لكل شهر."""
    from .export_sales import current_rate
    seen = {}
    def rate(d):
        k = (d.year, d.month)
        if k not in seen: seen[k] = float(current_rate(d)["rate"] or 1)
        return seen[k]
    return rate


def invoice_fx(inv, rate) -> float:
    """سعر تحويل الفاتورة للجنيه: سعرها المتسجل عليها، وإلا سعر الشهر."""
    if (inv.currency or "EGP") == "EGP": return 1.0
    return float(inv.rate) if inv.rate and inv.rate != 1 else rate(inv.date)


def _stock_postings(s):
    """قيود مخازن الخامات/قطع الغيار/الكرتون/التعبئة/الزيوت من حركاتها بالمتوسط المرجح (نفس costing):
    المخزون أصل، ومايبقاش مصروف غير لما يتصرف. [(تاريخ، مستند، مدين، دائن، قيمة، بيان)]"""
    from itertools import groupby
    from .models import StockMove, Item, Warehouse
    from .costing import step
    out = []
    for w in s.scalars(select(Warehouse).where(Warehouse.kind.in_(list(STOCK_ACCOUNTS))).order_by(Warehouse.id)):
        stock, used = STOCK_ACCOUNTS[w.kind]
        q = select(StockMove.item_id, StockMove.date, StockMove.id, StockMove.qty, StockMove.unit_cost, StockMove.kind, StockMove.ref_no, StockMove.notes, Item.name) \
            .join(Item, StockMove.item_id == Item.id).where(StockMove.warehouse_id == w.id).order_by(StockMove.item_id, StockMove.date, StockMove.id)
        for _, g in groupby(s.execute(q).all(), key=lambda r: r[0]):
            bal = avg = 0.0
            for _, day, mid, qty, cost, kind, ref, notes, name in g:
                qty = float(qty or 0); cost = float(cost or 0); kind = kind or ""
                if qty > 0:
                    bal, avg, p = step(bal, avg, qty, cost); v = round(qty * p, 2)
                else: bal += qty; v = round(-qty * avg, 2)
                if not v: continue
                if "أول المدة" in kind or "افتتاحي" in kind: other = AC_OPEN
                elif "تسوية" in kind or "جرد" in kind: other = AC_COUNT
                elif "تحويل" in kind: other = AC_TRANSFER
                elif "مشتريات" in kind: other = AC_CLEAR
                elif "مرتجع" in kind: other = used if qty > 0 else AC_CLEAR
                else: other = AC_CLEAR if qty > 0 else used
                out.append((day, ref or f"حركة {mid}", stock if qty > 0 else other, other if qty > 0 else stock, v, f"{kind or ('وارد' if qty > 0 else 'صرف')} — {name}", (notes or "") if other == used else ""))
    return out


def bank_account(bank) -> str:
    """اسم حساب البنك في الأستاذ: نفس الاسم لنفس البنك في كل الحركات (إيداع/سحب/تحويل/شيك محصّل)."""
    b = (bank or "").strip()
    return AC_BANK if not b else b if "بنك" in b else f"بنك {b}"


def _ledger_entries(d1=None, d2=None) -> list[dict]:
    """محرّك القيود الموحّد (عرض فقط، مابيخزّنش حاجة): بيجمّع كل القيود المزدوجة من كل مصادر النظام
    (الفواتير، التحصيلات، الخزنة، المصروفات، البنوك، قيود اليومية اليدوية) في صورة قيود مدين/دائن.
    كل عملية بتطلّع طرفين متوازنين، فميزان المراجعة بيتوازن تلقائيًا. بيرجّع قائمة dict:
    {date, doc, account, sub, debit, credit, desc}."""
    E = []

    def add(date, doc, account, debit, credit, desc, sub=""):
        if not (debit or credit):
            return
        E.append(dict(date=date, doc=doc, account=account or "حسابات متنوعة", sub=sub,
                      debit=round(float(debit or 0), 2), credit=round(float(credit or 0), 2), desc=desc))

    with db.session() as s:
        routes = {}                                         # كل التوجيهات مرة واحدة (كانت استعلام لكل سند)
        for r in s.scalars(select(RoutingLine).order_by(RoutingLine.sort, RoutingLine.id)):
            routes.setdefault((r.doc_type, r.doc_id), []).append(dict(main=(r.main_account or "").strip(), sub=(r.sub_account or "").strip(), net=r.net))
        rate = _month_rates(); book = {}                    # عميل بالدولار: [الرصيد بالدولار، قيمته بالجنيه]
        def fx_cust(cid, usd, r):
            """قيمة الحركة على حساب العميل بالجنيه: اللي بيقفل رصيد قديم بيتقفل بسعره القديم، والباقي بسعر اليوم. الفرق = فروق عملة."""
            b = book.setdefault(cid, [0.0, 0.0]); part = min(abs(usd), abs(b[0])) if b[0] * usd < 0 else 0.0; sign = 1 if usd > 0 else -1
            egp = sign * (part * (b[1] / b[0]) if part else 0.0) + sign * (abs(usd) - part) * r
            egp = round(egp, 2); b[0] = round(b[0] + usd, 2); b[1] = round(b[1] + egp, 2)
            return egp
        def fx_post(d, doc, cid, cust, usd, r, other, desc, sub=""):
            """usd موجب = على العميل. other: [(حساب، مدين، دائن)] بالجنيه."""
            val = round(usd * r, 2); egp = fx_cust(cid, usd, r)
            if (d1 and d < d1) or (d2 and d > d2): return
            for acc, deb, cre, sb in other: add(d, doc, acc, deb, cre, desc, sb)
            add(d, doc, AC_CUST, max(egp, 0), max(-egp, 0), desc, cust); diff = round(val - egp, 2)
            add(d, doc, AC_FX, max(diff, 0), max(-diff, 0), f"فرق سعر الدولار — {cust}", cust)
        # 0) العملاء بالدولار: بالترتيب من الأول عشان الرصيد وفروق العملة
        usd_ev = [(i.date, 0, i.id, i) for i in s.scalars(select(Invoice).options(selectinload(Invoice.customer)).where(Invoice.status == "نهائية", Invoice.currency != "EGP", Invoice.kind.in_(["sale", "return"])))] + \
                 [(p.date, 1, p.id, p) for p in s.scalars(select(Payment).options(selectinload(Payment.customer)).where(Payment.status == "مسجل", Payment.currency != "EGP"))]
        for _, typ, _, x in sorted(usd_ev, key=lambda e: e[:3]):
            cust = x.customer.name if x.customer else ""
            if typ == 0:
                r = invoice_fx(x, rate); sg = 1 if x.kind == "sale" else -1; tot = round(round(x.total or 0, 2) * r, 2); vt = round(round(x.vat or 0, 2) * r, 2); bf = round(tot - vt, 2); c = (lambda v: (0, v) if sg > 0 else (v, 0))
                fx_post(x.date, x.number, x.customer_id, cust, sg * round(x.total or 0, 2), r, [(AC_SALES if sg > 0 else AC_RETURNS, *c(bf), "مبيعات" if sg > 0 else "مرتجعات"), (AC_VAT, *c(vt), "ض.ق.م")], f"{'فاتورة تصدير' if sg > 0 else 'مرتجع تصدير'} {round(x.total or 0, 2):,.2f}$ × {r:g} — {cust}")
            else:
                r = rate(x.date); v = round(x.amount * r, 2); acc = AC_CASH_USD if x.method == "نقدي" else AC_CHECKS if x.method == "شيك" and x.check_state != "محصّل" else bank_account(x.bank)
                fx_post(x.date, x.number, x.customer_id, cust, -x.amount, r, [(acc, v, 0, "")], f"تحصيل {x.amount:,.2f}$ × {r:g} — {cust}")

        # 1) الفواتير النهائية: مدين حساب العملاء / دائن حساب المبيعات + ض.ق.م
        sti = select(Invoice).options(selectinload(Invoice.customer)).where(Invoice.status == "نهائية", Invoice.kind == "sale", Invoice.currency == "EGP")
        if d1: sti = sti.where(Invoice.date >= d1)
        if d2: sti = sti.where(Invoice.date <= d2)
        for inv in s.scalars(sti):
            cust = inv.customer.name if inv.customer else ""
            before = round((inv.subtotal or 0) - (inv.discount or 0), 2); vat = round(inv.vat or 0, 2); total = round(inv.total or 0, 2)
            add(inv.date, inv.number, AC_CUST, total, 0, f"فاتورة مبيعات — {cust}", cust)
            add(inv.date, inv.number, AC_SALES, 0, before, f"مبيعات — {cust}", "مبيعات")
            add(inv.date, inv.number, AC_VAT, 0, vat, "ض.ق.م مستحقة", "ض.ق.م")

        # 1ب) المرتجعات النهائية: عكس الفاتورة — مدين المرتجعات + ض.ق.م / دائن حساب العملاء
        str_ = select(Invoice).options(selectinload(Invoice.customer)).where(Invoice.status == "نهائية", Invoice.kind == "return", Invoice.currency == "EGP")
        if d1: str_ = str_.where(Invoice.date >= d1)
        if d2: str_ = str_.where(Invoice.date <= d2)
        for inv in s.scalars(str_):
            cust = inv.customer.name if inv.customer else ""
            before = round((inv.subtotal or 0) - (inv.discount or 0), 2); vat = round(inv.vat or 0, 2); total = round(inv.total or 0, 2)
            add(inv.date, inv.number, AC_RETURNS, before, 0, f"مرتجع مبيعات — {cust}", "مرتجعات")
            add(inv.date, inv.number, AC_VAT, vat, 0, "ض.ق.م مرتجع", "ض.ق.م")
            add(inv.date, inv.number, AC_CUST, 0, total, f"مرتجع من {cust}", cust)

        # 2) التحصيلات النقدية: مدين الخزنة / دائن حساب العملاء (بيقفل مديونية العميل)
        stp = select(Payment).options(selectinload(Payment.customer)).where(Payment.status == "مسجل", Payment.method == "نقدي", Payment.currency == "EGP")
        if d1: stp = stp.where(Payment.date >= d1)
        if d2: stp = stp.where(Payment.date <= d2)
        for p in s.scalars(stp):
            cust = p.customer.name if p.customer else ""
            add(p.date, p.number, AC_CASH, p.amount, 0, f"تحصيل نقدي — {cust}", "")
            add(p.date, p.number, AC_CUST, 0, p.amount, f"تحصيل من {cust}", cust)

        # 2ب) التحويلات والإيداعات البنكية: مدين البنك / دائن حساب العملاء
        stt = select(Payment).options(selectinload(Payment.customer)).where(Payment.status == "مسجل", Payment.method.in_(["تحويل بنكي", "إيداع بنكي"]), Payment.currency == "EGP")
        if d1: stt = stt.where(Payment.date >= d1)
        if d2: stt = stt.where(Payment.date <= d2)
        for p in s.scalars(stt):
            cust = p.customer.name if p.customer else ""
            add(p.date, p.number, bank_account(p.bank), p.amount, 0, f"{p.method} — {cust}", "")
            add(p.date, p.number, AC_CUST, 0, p.amount, f"{p.method} من {cust}", cust)

        # 2ج) الشيكات: يوم الاستلام مدين «شيكات تحت التحصيل» / دائن العميل، ويوم التحصيل مدين البنك / دائن «شيكات تحت التحصيل».
        #     المرتد بيتلغي إيصاله فبيخرج من الأستاذ ويرجع على العميل. يوم التحصيل من سجل الحركات (وإلا الاستحقاق أو الاستلام).
        from .models import AuditLog
        inside = lambda d: (not d1 or d >= d1) and (not d2 or d <= d2)
        cashed = {}
        for num, at in s.execute(select(AuditLog.target, AuditLog.at).where(AuditLog.action == "شيك محصّل").order_by(AuditLog.id)):
            cashed[num] = at.date()
        for p in s.scalars(select(Payment).options(selectinload(Payment.customer)).where(Payment.status == "مسجل", Payment.method == "شيك", Payment.currency == "EGP")):
            cust = p.customer.name if p.customer else ""; no = p.ref or p.number
            if inside(p.date):
                add(p.date, p.number, AC_CHECKS, p.amount, 0, f"شيك {no} — {cust}", cust)
                add(p.date, p.number, AC_CUST, 0, p.amount, f"شيك {no} من {cust}", cust)
            if p.check_state == "محصّل":
                day = cashed.get(p.number) or max(p.due_date or p.date, p.date)
                if inside(day):
                    add(day, p.number, bank_account(p.bank), p.amount, 0, f"تحصيل شيك {no} — {cust}", "")
                    add(day, p.number, AC_CHECKS, 0, p.amount, f"تحصيل شيك {no} — {cust}", cust)

        # 3) الخزنة اليدوية (وارد/صادر): الطرف التاني من التوجيه المحاسبي اليدوي
        stc = select(CashMove).where(CashMove.status == "مسجل")
        if d1: stc = stc.where(CashMove.date >= d1)
        if d2: stc = stc.where(CashMove.date <= d2)
        # حركات الخزنة اللي وراها إيداع/سحب بنكي بتتقيّد مرة واحدة من البنوك (5) — غير كده بتتسجّل مرتين
        linked = {n for n in s.scalars(select(BankMove.cash_move_number)) if n}
        for m in s.scalars(stc):
            if m.number in linked: continue
            rt = [r for r in routes.get(("cashin" if m.direction == "وارد" else "cashout", m.id), []) if r["main"]]
            parts = split_routing(rt, m.amount, (m.account or "") or "حسابات متنوعة")
            if m.direction == "وارد":
                add(m.date, m.number, AC_CASH, m.amount, 0, m.reason, "")
                for other, osub, v in parts: add(m.date, m.number, other, 0, v, m.reason, osub)
            else:
                for other, osub, v in parts: add(m.date, m.number, other, v, 0, m.reason, osub)
                add(m.date, m.number, AC_CASH, 0, m.amount, m.reason, "")

        # 4) المصروفات المعتمدة: مدين حساب المصروف / دائن الخزنة أو البنك
        ste = select(Expense).where(Expense.status == "مسجل", Expense.approved == True)  # noqa: E712
        if d1: ste = ste.where(Expense.date >= d1)
        if d2: ste = ste.where(Expense.date <= d2)
        for e in s.scalars(ste):
            rt = routes.get(("expense", e.id), [])
            credit_acc = AC_CASH if e.method == "نقدي" else AC_BANK
            for acc, asub, v in split_routing(rt, e.amount, (e.account or "") or (e.category or "مصروفات"), e.category or ""):
                add(e.date, e.number, acc, v, 0, f"مصروف — {e.category}", asub or e.category or "")
            add(e.date, e.number, credit_acc, 0, e.amount, f"صرف — {e.category}", "")

        # 5) البنوك (إيداع خزنة←بنك / سحب): بين الخزنة والبنك
        stb = select(BankMove).where(BankMove.status == "مسجل") if hasattr(BankMove, "status") else select(BankMove)
        if d1: stb = stb.where(BankMove.date >= d1)
        if d2: stb = stb.where(BankMove.date <= d2)
        for bm in s.scalars(stb):
            bank = bank_account(getattr(bm, "bank", ""))
            if getattr(bm, "direction", "إيداع") == "إيداع":
                add(bm.date, getattr(bm, "number", ""), bank, bm.amount, 0, f"إيداع — {bank}", "")
                add(bm.date, getattr(bm, "number", ""), AC_CASH, 0, bm.amount, f"إيداع بنكي — {bank}", "")
            else:
                add(bm.date, getattr(bm, "number", ""), AC_CASH, bm.amount, 0, f"سحب بنكي — {bank}", "")
                add(bm.date, getattr(bm, "number", ""), bank, 0, bm.amount, f"سحب — {bank}", "")

        # 5ب) دفعات الموردين: مدين حساب الموردين / دائن الخزنة أو البنك
        from .models import SupplierPayment
        sty = select(SupplierPayment).options(selectinload(SupplierPayment.supplier)).where(SupplierPayment.status == "مسجل")
        if d1: sty = sty.where(SupplierPayment.date >= d1)
        if d2: sty = sty.where(SupplierPayment.date <= d2)
        for y in s.scalars(sty):
            nm = y.supplier.name if y.supplier else ""
            add(y.date, y.number, AC_SUPP, y.amount, 0, f"دفعة لمورد ({y.method}) — {nm}", nm)
            add(y.date, y.number, AC_CASH if y.method == "نقدي" else AC_BANK, 0, y.amount, f"دفعة لمورد — {nm}", "")

        # 5ج) أرصدة الموردين الافتتاحية + فواتير المشتريات: الصنف المخزني يستنى دخوله المخزن، والبند من غير صنف والصيانة والمطبوعات مصروف على طول
        from .models import Supplier, Purchase
        for y in s.scalars(select(Supplier).where(Supplier.opening != 0)):
            day = y.created_at.date() if getattr(y, "created_at", None) else dt.date.today()
            if inside(day): add(day, "", AC_OPEN, max(y.opening, 0), max(-y.opening, 0), f"رصيد أول المدة — {y.name}", y.name); add(day, "", AC_SUPP, max(-y.opening, 0), max(y.opening, 0), f"رصيد أول المدة — {y.name}", y.name)
        stu = select(Purchase).options(selectinload(Purchase.supplier), selectinload(Purchase.lines)).where(Purchase.status == "مسجلة")
        if d1: stu = stu.where(Purchase.date >= d1)
        if d2: stu = stu.where(Purchase.date <= d2)
        for p in s.scalars(stu):
            nm = p.supplier.name if p.supplier else ""; desc = f"مشتريات {p.kind} — {nm}"; base = p.before_tax or 0
            exp = base if p.kind in PURCHASE_EXPENSE else round(sum(l.total or 0 for l in p.lines if not l.code), 2)
            add(p.date, p.number, PURCHASE_EXPENSE.get(p.kind) or f"مصروفات مشتريات {p.kind} بدون صنف", exp, 0, desc, nm); add(p.date, p.number, AC_CLEAR, round(base - exp, 2), 0, desc, nm)
            add(p.date, p.number, AC_VAT, p.vat, 0, "ض.ق.م مشتريات", "ض.ق.م"); add(p.date, p.number, AC_WHT, 0, p.wht, f"خصم أ.ت.ص — {nm}", nm); add(p.date, p.number, AC_SUPP, 0, p.total, desc, nm)

        # 5د) المخازن: الإضافة تزوّد المخزون، والصرف يحوّله لمصروف بالمتوسط المرجح
        for day, doc, deb, cre, v, desc, sub in _stock_postings(s):
            if inside(day): add(day, doc, deb, v, 0, desc, sub); add(day, doc, cre, 0, v, desc, sub)

        # 6) قيود اليومية اليدوية (جدول منفصل — بيتضاف من غير ما يلمس أي عملية)
        for d, num, acc, deb, cre, desc, sub in _journal_ledger_rows(s, d1, d2):
            add(d, num, acc, deb, cre, desc, sub)

    return E


def _journal_ledger_rows(s, d1=None, d2=None):
    """سطور قيود اليومية اليدوية (لو الجدول موجود) — بترجّع tuples جاهزة للأستاذ."""
    try:
        from .models import JournalEntry, JournalLine
    except Exception:
        return []
    st = select(JournalLine, JournalEntry).join(JournalEntry, JournalLine.entry_id == JournalEntry.id).where(JournalEntry.status == "مسجل")
    if d1: st = st.where(JournalEntry.date >= d1)
    if d2: st = st.where(JournalEntry.date <= d2)
    out = []
    for jl, je in s.execute(st).all():
        out.append((je.date, je.number, jl.account, jl.debit, jl.credit, je.description or "قيد يومية", jl.sub or ""))
    return out


def ledger_account_names() -> list[str]:
    """أسماء الحسابات للأستاذ العام: الحسابات الرئيسية الثابتة + كل شجرة التوجيه الحسابي."""
    names = [AC_CASH, AC_CUST, AC_SALES, AC_RETURNS, AC_VAT, AC_BANK, AC_CHECKS, AC_SUPP, AC_CLEAR, AC_WHT, AC_FX, *(x for v in STOCK_ACCOUNTS.values() for x in v)]
    used = sorted({e["account"] for e in _ledger_entries(None, None) if e["account"]})      # أي حساب عليه حركة فعلًا
    for nm in [m["name"] for m in account_tree()] + used:
        if nm and nm not in names:
            names.append(nm)
    return names


def general_ledger(account, d1=None, d2=None) -> list[dict]:
    """الأستاذ العام لحساب معيّن: كل حركاته مدين/دائن مع رصيد جاري + رصيد أول المدة."""
    acc = (account or "").strip()
    opening = 0.0
    if d1:
        for e in _ledger_entries(None, d1 - dt.timedelta(days=1)):
            if e["account"] == acc:
                opening += e["debit"] - e["credit"]
    rows = [e for e in _ledger_entries(d1, d2) if e["account"] == acc]
    rows.sort(key=lambda r: (r["date"], str(r["doc"])))
    bal = round(opening, 2)
    first_date = d1 or (rows[0]["date"] if rows else dt.date.today())
    out = [dict(date=first_date, doc="", sub="", desc="رصيد أول المدة", debit=0.0, credit=0.0, bal=bal)]
    for r in rows:
        bal = round(bal + r["debit"] - r["credit"], 2); r["bal"] = bal; out.append(r)
    return out


def trial_balance(d1=None, d2=None):
    """ميزان المراجعة: كل الحسابات وإجمالي مدين/دائن ورصيدها. يرجّع (rows, totals)."""
    agg = {}
    for e in _ledger_entries(d1, d2):
        a = agg.setdefault(e["account"], dict(account=e["account"], debit=0.0, credit=0.0))
        a["debit"] += e["debit"]; a["credit"] += e["credit"]
    rows = []
    for a in agg.values():
        net = round(a["debit"] - a["credit"], 2)
        rows.append(dict(account=a["account"], debit=round(a["debit"], 2), credit=round(a["credit"], 2),
                         bal_debit=net if net > 0 else 0.0, bal_credit=-net if net < 0 else 0.0))
    rows.sort(key=lambda r: r["account"])
    totals = dict(debit=round(sum(r["debit"] for r in rows), 2), credit=round(sum(r["credit"] for r in rows), 2),
                  bal_debit=round(sum(r["bal_debit"] for r in rows), 2), bal_credit=round(sum(r["bal_credit"] for r in rows), 2))
    return rows, totals


def add_journal_entry(description, lines, user_name="", date=None, number=None):
    """تسجيل قيد يومية يدوي في دفتر اليومية العام. lines: list of dict {account, sub, debit, credit, notes}.
    مجموع المدين لازم يساوي مجموع الدائن، ولازم سطرين على الأقل. بيرجّع رقم القيد."""
    from .models import JournalEntry, JournalLine
    clean = []
    for ln in (lines or []):
        d = round(float(ln.get("debit") or 0), 2); c = round(float(ln.get("credit") or 0), 2)
        acc = (ln.get("account") or "").strip()
        if not acc or (d <= 0 and c <= 0):
            continue
        clean.append(dict(account=acc, sub=(ln.get("sub") or "").strip(), debit=d, credit=c, notes=(ln.get("notes") or "").strip()))
    if len(clean) < 2:
        raise ValueError("القيد لازم يكون فيه سطرين على الأقل (مدين ودائن)")
    td = round(sum(l["debit"] for l in clean), 2); tc = round(sum(l["credit"] for l in clean), 2)
    if abs(td - tc) > 0.01:
        raise ValueError(f"القيد مش متوازن: إجمالي المدين {td:,.2f} ≠ إجمالي الدائن {tc:,.2f}")
    with db.session() as s:
        je = JournalEntry(number=number or _next(s, JournalEntry, "JE", "je_next"),
                          date=date or dt.date.today(), description=(description or "").strip(), created_by=user_name)
        s.add(je); s.flush()
        for i, l in enumerate(clean):
            s.add(JournalLine(entry_id=je.id, account=l["account"], sub=l["sub"], debit=l["debit"], credit=l["credit"], notes=l["notes"], sort=i))
        s.commit(); num = je.number
    _audit("قيد يومية", num, f"{td:,.2f} — {(description or '').strip()}", user_name)
    return num


def journal_list(d1=None, d2=None, q="") -> list[dict]:
    """قائمة قيود اليومية المسجّلة (رأس كل قيد + إجماليه + سطوره)."""
    from .models import JournalEntry, JournalLine
    with db.session() as s:
        st = select(JournalEntry).where(JournalEntry.status == "مسجل").order_by(JournalEntry.date.desc(), JournalEntry.id.desc())
        if d1: st = st.where(JournalEntry.date >= d1)
        if d2: st = st.where(JournalEntry.date <= d2)
        if q: st = st.where(or_(db.hit(q, JournalEntry.number), db.hit(q, JournalEntry.description)))
        out = []
        for je in s.scalars(st.limit(3000)):
            lines = [dict(account=l.account, sub=l.sub, debit=l.debit, credit=l.credit, notes=l.notes)
                     for l in s.scalars(select(JournalLine).where(JournalLine.entry_id == je.id).order_by(JournalLine.sort, JournalLine.id))]
            tot = round(sum(l["debit"] for l in lines), 2)
            out.append(dict(id=je.id, number=je.number, date=je.date, description=je.description, total=tot, user=je.created_by, lines=lines))
        return out


def cancel_journal_entry(entry_id, reason, user_name=""):
    """إلغاء قيد يومية (مش بيتمسح — بيتعلّم ملغي فيختفي من الأستاذ وميزان المراجعة)."""
    from .models import JournalEntry
    with db.session() as s:
        je = s.get(JournalEntry, entry_id)
        if not je or je.status != "مسجل":
            raise ValueError("القيد مش موجود أو ملغي بالفعل")
        je.status = "ملغي"; je.cancel_reason = (reason or "").strip(); s.commit(); num = je.number
    _audit("إلغاء قيد يومية", num, (reason or "").strip(), user_name)
    return num


def journal_entry(entry_id) -> dict | None:
    """تفاصيل قيد يومية واحد (الرأس + سطوره) — للمعاينة."""
    from .models import JournalEntry, JournalLine
    with db.session() as s:
        je = s.get(JournalEntry, entry_id)
        if not je:
            return None
        lines = [dict(account=l.account, sub=l.sub, debit=l.debit, credit=l.credit, notes=l.notes)
                 for l in s.scalars(select(JournalLine).where(JournalLine.entry_id == je.id).order_by(JournalLine.sort, JournalLine.id))]
        td = round(sum(l["debit"] for l in lines), 2)
        return dict(id=je.id, number=je.number, date=je.date, description=je.description, status=je.status,
                    total=td, user=je.created_by, lines=lines)


def reverse_journal_entry(entry_id, user_name="", date=None):
    """قيد عكسي: بيعمل قيد يومية جديد متوازن بنفس السطور لكن المدين والدائن معكوسين — لتصحيح قيد مسجّل من غير ما يتمسح.
    القيد الأصلي بيفضل زي ما هو، والعكسي بيشيله من الأستاذ عمليًا. بيرجّع رقم القيد العكسي."""
    src = journal_entry(entry_id)
    if not src:
        raise ValueError("القيد مش موجود")
    if src["status"] != "مسجل":
        raise ValueError("القيد ملغي أو معكوس بالفعل")
    rev_lines = [dict(account=l["account"], sub=l["sub"], debit=l["credit"], credit=l["debit"], notes=l["notes"])
                 for l in src["lines"]]
    desc = f"قيد عكسي للقيد {src['number']}" + (f" — {src['description']}" if src["description"] else "")
    return add_journal_entry(desc, rev_lines, user_name, date or dt.date.today())


# ----------------------------------------------------------------- القوائم المالية (قائمة الدخل + المركز المالي)
ACC_CLASSES = ["أصل", "خصم", "حقوق ملكية", "إيراد", "مصروف"]


def _account_class_overrides() -> dict:
    """تصنيفات الحسابات اللي المستخدم عدّلها بإيده (متخزّنة في الإعدادات)."""
    import json
    with db.session() as s:
        v = s.scalar(select(Setting.value).where(Setting.key == "account_classes"))
    try:
        return json.loads(v) if v else {}
    except Exception:
        return {}


def set_account_class(name, cls):
    """تعديل تصنيف حساب يدويًا (بيفضل محفوظ ويطغى على التصنيف التلقائي)."""
    import json
    name = (name or "").strip()
    ov = _account_class_overrides()
    if cls:
        ov[name] = cls
    else:
        ov.pop(name, None)
    with db.session() as s:
        row = s.scalar(select(Setting).where(Setting.key == "account_classes"))
        if row:
            row.value = json.dumps(ov, ensure_ascii=False)
        else:
            s.add(Setting(key="account_classes", value=json.dumps(ov, ensure_ascii=False)))
        s.commit()


def account_class(name, _ov=None) -> str:
    """تصنيف محاسبي للحساب: تعديل المستخدم أولًا، وإلا تصنيف تلقائي بالاسم.
    بيرجّع: أصل / خصم / حقوق ملكية / إيراد / مصروف / غير مصنّف."""
    n = (name or "").strip()
    ov = _ov if _ov is not None else _account_class_overrides()
    if n in ov:
        return ov[n]
    fixed = {AC_CASH: "أصل", AC_BANK: "أصل", AC_CUST: "أصل", AC_CHECKS: "أصل", AC_SALES: "إيراد", AC_VAT: "خصم", AC_CLEAR: "أصل", AC_TRANSFER: "أصل", AC_COUNT: "مصروف", AC_FX: "مصروف", AC_OPEN: "حقوق ملكية", AC_RETURNS: "إيراد",
             "المرتبات": "مصروف", "م إدارية وعمومية": "مصروف", "إدارة عموم": "مصروف", "وسائل نقل وانتقال": "مصروف", "صيانة وإصلاحات": "مصروف",        # حسابات الشجرة الجاهزة كانت «غير مصنّف» فبتوقع من قايمة الدخل
             "مباني وإنشاءات": "أصل", "مبالغ تحت التسوية": "أصل"}
    if n in fixed:
        return fixed[n]
    if n in EXPENSE_CATS or "مصروف" in n or "مصاريف" in n:
        return "مصروف"
    if "إيراد" in n or "ايراد" in n or "مبيعات" in n:
        return "إيراد"
    if "مورد" in n or "دائنون" in n or "قرض" in n or "التزام" in n or "ضريبة" in n or "ض.ق.م" in n or "أ.ت.ص" in n:
        return "خصم"
    if "رأس المال" in n or "رأس مال" in n or "ملكية" in n or "محتجز" in n or "أرباح مرحّلة" in n:
        return "حقوق ملكية"
    if ("عميل" in n or "عملاء" in n or "مدين" in n or "مخزون" in n or "خزنة" in n or "خزينة" in n
            or "بنك" in n or "صندوق" in n or "عهدة" in n or "أصول" in n or "أصل" in n):
        return "أصل"
    return "غير مصنّف"


def income_statement(d1=None, d2=None) -> dict:
    """قائمة الدخل (الأرباح والخسائر): الإيرادات − المصروفات = صافي الربح/الخسارة."""
    rows, _ = trial_balance(d1, d2)
    ov = _account_class_overrides()
    rev = []; exp = []; unclassified = []
    for r in rows:
        cls = account_class(r["account"], ov); net = round(r["debit"] - r["credit"], 2)
        if cls == "إيراد":
            rev.append(dict(account=r["account"], amount=round(-net, 2)))
        elif cls == "مصروف":
            exp.append(dict(account=r["account"], amount=round(net, 2)))
        elif cls == "غير مصنّف" and abs(net) > 0.001:
            unclassified.append(r["account"])
    tr = round(sum(x["amount"] for x in rev), 2); te = round(sum(x["amount"] for x in exp), 2)
    return dict(revenues=rev, expenses=exp, total_revenue=tr, total_expense=te,
                net_profit=round(tr - te, 2), unclassified=unclassified)


def balance_sheet(d1=None, d2=None) -> dict:
    """المركز المالي: الأصول = الخصوم + حقوق الملكية + صافي الربح."""
    rows, _ = trial_balance(d1, d2)
    ov = _account_class_overrides()
    assets = []; liabs = []; equity = []; unclassified = []
    for r in rows:
        cls = account_class(r["account"], ov); net = round(r["debit"] - r["credit"], 2)
        if cls == "أصل":
            assets.append(dict(account=r["account"], amount=net))
        elif cls == "خصم":
            liabs.append(dict(account=r["account"], amount=round(-net, 2)))
        elif cls == "حقوق ملكية":
            equity.append(dict(account=r["account"], amount=round(-net, 2)))
        elif cls == "غير مصنّف" and abs(net) > 0.001:
            unclassified.append(r["account"])
    inc = income_statement(d1, d2)
    ta = round(sum(x["amount"] for x in assets), 2)
    tl = round(sum(x["amount"] for x in liabs), 2)
    teq = round(sum(x["amount"] for x in equity) + inc["net_profit"], 2)
    return dict(assets=assets, liabilities=liabs, equity=equity, net_profit=inc["net_profit"],
                total_assets=ta, total_liabilities=tl, total_equity=teq, total_liab_equity=round(tl + teq, 2),
                balanced=abs(ta - (tl + teq)) < 0.01, unclassified=unclassified)


def accounts_with_class():
    """كل الحسابات اللي ليها حركة + تصنيفها الحالي (لشاشة مراجعة التصنيف)."""
    rows, _ = trial_balance()
    ov = _account_class_overrides()
    names = sorted({r["account"] for r in rows} | set(ledger_account_names()))
    return [dict(account=n, cls=account_class(n, ov), custom=(n in ov)) for n in names]


# ----------------------------------------------------------------- الأصول الثابتة والإهلاك (قسط ثابت)
ASSET_CATS = ["مباني وإنشاءات", "آلات ومعدات", "أثاث وتجهيزات", "سيارات ووسائل نقل", "أجهزة حاسب", "عدد وأدوات", "أخرى"]


def add_asset(name, cost, life_years, purchase_date=None, salvage=0, category="", user_name="", notes="", number=None):
    """تسجيل أصل ثابت جديد. بيرجّع رقم الأصل."""
    from .models import FixedAsset
    cost = round(float(cost or 0), 2)
    if not (name or "").strip():
        raise ValueError("اكتب اسم الأصل")
    if cost <= 0:
        raise ValueError("اكتب تكلفة الأصل")
    if int(life_years or 0) <= 0:
        raise ValueError("اكتب العمر الإنتاجي بالسنين")
    with db.session() as s:
        a = FixedAsset(number=number or _next(s, FixedAsset, "FA", "fa_next"), name=name.strip(), category=category,
                       cost=cost, salvage=round(float(salvage or 0), 2), life_years=int(life_years),
                       purchase_date=purchase_date or dt.date.today(), created_by=user_name, notes=(notes or "").strip())
        s.add(a); s.commit(); num = a.number
    _audit("أصل ثابت", num, f"{cost:,.2f} — {name.strip()}", user_name)
    return num


def _months_between(d1, d2):
    return max(0, (d2.year - d1.year) * 12 + (d2.month - d1.month))


def asset_depreciation(cost, salvage, life_years, purchase_date, until=None):
    """إهلاك القسط الثابت: شهري + مجمع + قيمة دفترية حتى تاريخ معيّن."""
    until = until or dt.date.today()
    depreciable = max(0.0, round(float(cost) - float(salvage), 2))
    monthly = round(depreciable / (int(life_years) * 12), 2) if life_years else 0.0
    months = min(int(life_years) * 12, _months_between(purchase_date, until))
    accumulated = min(depreciable, round(monthly * months, 2))
    book = round(float(cost) - accumulated, 2)
    return dict(monthly=monthly, accumulated=accumulated, book=book, months=months)


def assets_list(until=None, q="", category=""):
    """قائمة الأصول الثابتة المسجّلة مع الإهلاك والقيمة الدفترية حتى تاريخ."""
    from .models import FixedAsset
    until = until or dt.date.today()
    with db.session() as s:
        st = select(FixedAsset).where(FixedAsset.status == "مسجل").order_by(FixedAsset.purchase_date.desc(), FixedAsset.id.desc())
        if q: st = st.where(or_(db.hit(q, FixedAsset.number), db.hit(q, FixedAsset.name)))
        if category: st = st.where(FixedAsset.category == category)
        out = []
        for a in s.scalars(st.limit(5000)):
            dep = asset_depreciation(a.cost, a.salvage, a.life_years, a.purchase_date, until)
            out.append(dict(id=a.id, number=a.number, name=a.name, category=a.category, cost=round(a.cost, 2),
                            salvage=round(a.salvage, 2), life_years=a.life_years, purchase_date=a.purchase_date,
                            monthly=dep["monthly"], accumulated=dep["accumulated"], book=dep["book"], notes=a.notes))
        return out


def assets_stats(until=None):
    rows = assets_list(until)
    return dict(count=len(rows), cost=round(sum(r["cost"] for r in rows), 2),
                accumulated=round(sum(r["accumulated"] for r in rows), 2),
                book=round(sum(r["book"] for r in rows), 2),
                monthly=round(sum(r["monthly"] for r in rows), 2))


def dispose_asset(asset_id, reason, user_name=""):
    """استبعاد أصل (مش بيتمسح — بيتعلّم مستبعد)."""
    from .models import FixedAsset
    with db.session() as s:
        a = s.get(FixedAsset, asset_id)
        if not a or a.status != "مسجل":
            raise ValueError("الأصل مش موجود أو مستبعد بالفعل")
        a.status = "مستبعد"; a.notes = (a.notes + " | استبعاد: " + (reason or "")).strip(" |"); s.commit(); num = a.number
    _audit("استبعاد أصل", num, reason or "", user_name)
    return num


# ----------------------------------------------------------------- الرقابة والتدقيق (سجل حركات الخزنة)
_FIN_ACTIONS = ("صرف نقدية", "إلغاء سند صرف", "خزنة وارد", "خزنة منصرف", "إيداع بنكي", "سحب بنكي",
                "شيك مرتد", "شيك محصّل", "شيك تحت التحصيل", "اعتماد سند", "إلغاء اعتماد", "تحصيل من عميل", "إلغاء إيصال", "دفعة لمورد", "إلغاء دفعة")


def audit_rows(d1=None, d2=None, action="", q="", fin_only=True, limit=1500):
    """سجل الرقابة والتدقيق: كل حركة مالية (مين عمل إيه وإمتى ومن أي جهاز)."""
    from .models import AuditLog
    with db.session() as s:
        st = select(AuditLog).order_by(AuditLog.at.desc())
        if fin_only: st = st.where(or_(*[AuditLog.action.like(a + "%") for a in _FIN_ACTIONS]))
        if d1: st = st.where(AuditLog.at >= dt.datetime.combine(d1, dt.time.min))
        if d2: st = st.where(AuditLog.at <= dt.datetime.combine(d2, dt.time.max))
        if action: st = st.where(AuditLog.action == action)
        if q:
            like = f"%{q}%"; st = st.where(or_(db.hit(like, AuditLog.target), db.hit(like, AuditLog.details), db.hit(like, AuditLog.username)))
        return [dict(id=a.id, at=a.at, user=a.username, action=a.action, target=a.target, details=a.details, computer=a.computer)
                for a in s.scalars(st.limit(limit))]


def audit_actions():
    """أنواع الحركات المالية الموجودة فعلاً في السجل (للفلتر)."""
    from .models import AuditLog
    with db.session() as s:
        got = {a for (a,) in s.execute(select(AuditLog.action).distinct()) if a and any(a.startswith(f) for f in _FIN_ACTIONS)}
    return sorted(got)


def audit_stats(d1=None, d2=None):
    rows = audit_rows(d1, d2, limit=100000)
    return dict(total=len(rows), create=sum(1 for r in rows if r["action"] in ("صرف نقدية", "خزنة وارد", "خزنة منصرف", "تحصيل من عميل", "دفعة لمورد")),
                cancel=sum(1 for r in rows if "إلغاء" in r["action"]))
