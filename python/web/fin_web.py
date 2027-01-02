# -*- coding: utf-8 -*-
"""الإدارة المالية والحسابات في الويب — نقل شاشات البرنامج المكتبي شاشة شاشة (31 شاشة).
المصدر: sales/ui/finance_*.py + cashin_page.py + cashout_page.py + purchases_pages.py + sales_account_page.py.
الحسابات كلها من sales.finance / suppliers / form41 / collections نفسها — هنا واجهة وصلاحيات وطباعة بس."""
from __future__ import annotations
import datetime as dt, html as _html, io, os, tempfile, uuid
from flask import render_template, request, redirect, url_for, session, send_file, jsonify
from sqlalchemy import select
from sales import db, services as sv, finance as fin, suppliers as sup, form41, collections as col, banks
from sales import custom_fields as cf, import_guard as ig, screen_perms as SP
from sales.tafqeet import tafqeet
from sales.models import Customer, Supplier, Payment, Item

GREEN, RED, AMBER, PRIMARY, PURPLE, INK = "#166534", "#DC2626", "#D97706", "#1D4ED8", "#7C3AED", "#0F172A"
MONTHS = ["يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"]
PURCH_COLOR = "#1E3A8A"
KINDS = {"خام": "المواد الخام", "قطع غيار": "قطع الغيار", "زيوت": "الزيوت والمحروقات", "تعبئة": "التعبئة والتغليف",
         "صيانة": "الصيانة والإصلاح", "كتابة وطباعة": "الكتابة والطباعة"}
PURCH_KEYS = {"purch_raw": "خام", "purch_spare": "قطع غيار", "purch_oil": "زيوت", "purch_pack": "تعبئة",
              "purch_maintenance": "صيانة", "purch_writing": "كتابة وطباعة"}
PURCH_IMPORT = {"خام": "import_purchases_raw", "قطع غيار": "import_purchases_spare", "زيوت": "import_purchases_oil",
                "تعبئة": "import_purchases_pack", "صيانة": "import_purchases_maintenance", "كتابة وطباعة": "import_purchases_writing"}

# مفتاح الويب ← (اسم الشاشة في البرنامج، الصلاحيات اللي تفتحها) — نفس خريطة allowed في main_window.py
SCREENS = {
    "account_tree": ("شجرة التوجيه الحسابي", ("cashbox", "expenses", "settings")),
    "fin_cash_in": ("وارد الصندوق", ("collections", "collections_cancel", "reports")),
    "fin_cash_out": ("صادر الصندوق", ("expenses", "reports")),
    "fin_routing": ("توجيهات صادر الصندوق", ("expenses", "reports")),
    "fin_approve": ("الموافقة على تصاريح الصرف", ("expense_approve",)),
    "fin_audit": ("الرقابة والتدقيق", ("cashbox", "expenses", "reports")),
    "fin_ledger": ("الأستاذ العام", ("cashbox", "expenses", "reports")),
    "fin_trial": ("ميزان المراجعة", ("cashbox", "expenses", "reports")),
    "fin_income": ("قائمة الدخل", ("reports",)),
    "fin_balance": ("المركز المالي", ("reports",)),
    "fin_assets": ("الأصول الثابتة والإهلاك", ("cashbox", "expenses", "reports")),
    "fin_journal": ("قيود اليومية", ("cashbox", "expenses")),
    "fin_journal_view": ("معاينة قيد اليومية", ("cashbox", "expenses")),
    "purch_view": ("معاينة إذن الإضافة", ("reports", "settings")),
    "fin_cashbox": ("يومية حركة الخزينة", ("cashbox", "reports")),
    "fin_checks": ("وارد الشيكات (أوراق القبض)", ("checks", "collections", "reports")),
    "fin_bank": ("المقبوضات البنكية", ("collections", "reports")),
    "bank_deposits": ("الإيداعات البنكية (خزنة ← بنك)", ("finance", "collections", "reports")),
    "fin_cust_balances": ("حسابات العملاء وكشف الحركات", ("collections", "reports")),
    "fin_statement": ("كشف حساب العملاء", ("collections", "reports", "inv_view")),
    "fin_sup_statement": ("كشف حساب الموردين", ("purchases", "reports")),
    "fin_sales_account": ("حساب المبيعات", ("reports", "inv_view")),
    "fin_withdrawals": ("حساب مسحوبات العملاء", ("collections", "reports")),
    "fin_credit_cash": ("وارد الصندوق - عملاء آجل", ("cashbox", "collections", "reports")),
    "sup_register": ("سجل الموردين الموحّد", ("reports", "settings")),
    "sup_accounts": ("دليل وحسابات الموردين", ("reports", "settings")),
    "purch_raw": ("مشتريات المواد الخام", ("reports", "settings")),
    "purch_spare": ("مشتريات قطع الغيار", ("reports", "settings")),
    "purch_oil": ("مشتريات الزيوت والمحروقات", ("reports", "settings")),
    "purch_pack": ("مشتريات التعبئة والتغليف", ("reports", "settings")),
    "purch_maintenance": ("مشتريات الصيانة والإصلاح", ("reports", "settings")),
    "purch_writing": ("مشتريات الكتابة والطباعة", ("reports", "settings")),
    "purch_monthly": ("اليومية الشهرية للمشتريات", ("reports", "settings")),
    "form41": ("إقرار الخصم (نموذج 41)", ("reports", "settings")),
    "trash": ("المحذوفات", ("trash_view", "trash_restore")),
}
_SUB = ["sup_register", "sup_accounts", *PURCH_KEYS, "purch_monthly", "form41"]
NAV_ITEMS = [(k, v[0]) for k, v in SCREENS.items() if k not in _SUB and k != "trash"] + \
            [("::sub", "يومية المشتريات والموردين", [(k, SCREENS[k][0]) for k in _SUB])]

_user_fn = None          # بيتحط من register()


# =============================================================== مساعدين
def _u(): return _user_fn()
def _has(u, *perms): return bool(u) and (u.is_admin or any(sv.has_perm(u, p) for p in perms))


def can_open(u, key):
    title, perms = SCREENS[key]
    if title in SP.SCREEN_TABS: return bool(u) and bool(SP.parent_has_visible_tab(u, title, _has(u, *perms)))      # شاشة فيها تابات (المخازن)
    return bool(u) and SP.can_see(u, title, _has(u, *perms))


def e(v): return _html.escape("" if v is None else str(v))
def m(v): return f"{float(v or 0):,.2f}"
def n(v): return f"{v:,.2f}".rstrip("0").rstrip(".") if v else "0"
def d(v): return f"{v:%Y-%m-%d}" if v else ""


def pdate(v, default=None):
    try: return dt.date.fromisoformat(str(v or "").strip())
    except ValueError: return default


def num(v):
    try: return float(str(v or 0).replace(",", "").strip() or 0)
    except ValueError: raise ValueError(f"الرقم «{v}» مش مظبوط")


def rng(a, back=0, all_dates=False):
    """نفس cw.DateRange: (من، إلى، ctx) — «كل التواريخ» بترجّع None, None."""
    t = dt.date.today()
    touched = "d1" in a or "d2" in a or "all" in a
    is_all = a.get("all") == "1" if touched else all_dates
    d1 = pdate(a.get("d1"), t - dt.timedelta(days=back)); d2 = pdate(a.get("d2"), t)
    txt = "كل التواريخ" if is_all else (f"يوم {d1}" if d1 == d2 else f"من {d1} إلى {d2}")
    return (None if is_all else d1), (None if is_all else d2), dict(d1=str(d1), d2=str(d2), all=is_all, today=str(t), text=txt)


def btn(text, cls="", **k): return dict(text=text, cls=cls, **k)
def post(text, action, cls="", **k): return btn(text, cls, action=action, **k)
def modal(text, mid, cls="", **k): return btn(text, cls, modal=mid, **k)


def cell(v, k=""):
    """نفس أنواع cw.fill: b/m/n/d/r/s."""
    if k == "m": return dict(text=m(v), k="m")
    if k == "n": return dict(text=n(v), k="n")
    if k == "d": return dict(text=d(v), k="d")
    if k == "s":
        t = "" if v is None else str(v)
        good = ("معتمد ✓", "موجّه ✓", "محصّل", "مسجل", "مسجلة", "مفعّل", "نشط", "مسدّد", "دائن له", "مسعّر")
        bad = ("مرتد", "ملغي", "ملغاة", "موقوف", "مدين عليه")
        return dict(text=t, pill="ok" if t in good else "bad" if t in bad else "warn" if t else "neutral")
    return dict(text="" if v is None else str(v), k=k)


def table(cols, src, title="", tid="t", acts=None, data=None, cls=None, id_key="id"):
    """cols: [(العنوان، المفتاح أو دالة، النوع)]"""
    out = []
    for i, r in enumerate(src):
        cells = [cell(c[1](r) if callable(c[1]) else r.get(c[1]), c[2]) for c in cols]
        out.append(dict(id=r.get(id_key, i) if id_key else i, cells=cells, cls=(cls(r) if cls else ""),
                        acts=acts(r) if acts else [], data=data(r) if data else {}))
    return dict(id=tid, title=title, heads=[c[0] for c in cols], rows=out, has_acts=bool(acts))


def add_cf(tb, entity, model, ids):
    """أعمدة الحقول الإضافية (cf_widgets.fill_grid)."""
    defs = cf.get_defs(entity)
    if not defs: return
    good = [i for i in ids if isinstance(i, int)]; vals = {}
    with db.session() as s:
        for k in range(0, len(good), 900):
            for o in s.scalars(select(model).where(model.id.in_(good[k:k + 900]))): vals[o.id] = cf.read(o)
    tb["heads"] += defs
    for r, i in zip(tb["rows"], ids):
        v = vals.get(i, {}); r["cells"] += [cell(v.get(f"{entity}:{x}", v.get(x, ""))) for x in defs]


def cf_fields(entity, rec=None):
    ex = cf.read(rec) if rec is not None else {}
    return [dict(name="cf_" + x["label"], label=x["label"], type="select" if x["type"] == "list" else "text",
                 options=[""] + x["choices"], value=ex.get(f"{entity}:{x['label']}", ex.get(x["label"], ""))) for x in cf.field_defs(entity)]


def cf_save(entity, model, form, **match):
    defs = cf.get_defs(entity)
    if not defs: return
    with db.session() as s:
        o = s.scalars(select(model).filter_by(**match).order_by(model.id.desc())).first()
        if not o: return
        ex = cf.read(o)
        for lbl in defs:
            v = (form.get("cf_" + lbl) or "").strip()
            if v: ex[f"{entity}:{lbl}"] = v
            else: ex.pop(f"{entity}:{lbl}", None)
        o.extra = cf.dump(ex); s.commit()


def ctx(key, title, sub, color, kpis=(), tables=(), **k):
    tables = list(tables); first = tables[0] if tables else dict(heads=[], rows=[])
    return dict(_template="fin.html", key=key, active=key, heading=title, subtitle=sub, color=color, kpis=list(kpis), tables=tables,
                headers=first["heads"], rows=first["rows"],        # توافق مع التصدير العام في app.py
                saved=None, note=None, **k)


def cust_label(c): return c.name + (f"  — {c.old_code}" if c.old_code else "")


def customers(stopped=False):
    with db.session() as s:
        st = select(Customer).order_by(Customer.kind, Customer.name)
        return [dict(id=c.id, label=cust_label(c) + ("" if c.active else " (موقوف)")) for c in s.scalars(st if stopped else st.where(Customer.active == True))]  # noqa


def find_customer(text, stopped=False):
    """يقبل: «الاسم — الكود» زي القايمة، أو الكود، أو الاسم كامل."""
    t = (text or "").replace(" (موقوف)", "").strip()
    if not t: raise ValueError("اختار العميل من القايمة")
    norm = lambda x: " ".join((x or "").split())
    with db.session() as s:
        cs = [c for c in s.scalars(select(Customer)) if c.active or stopped]
    for test in (lambda c: norm(cust_label(c)) == norm(t), lambda c: (c.old_code or "") == t, lambda c: norm(c.name) == norm(t)):
        hit = [c for c in cs if test(c)]
        if len(hit) == 1: return hit[0]
        if len(hit) > 1: raise ValueError("فيه أكتر من عميل بنفس الاسم ده — اختاره من القايمة بالكود")
    raise ValueError(f"مالقيتش العميل «{t}» — اختاره من القايمة")


def accounts_map(): return {x["name"]: [y["name"] for y in x["subs"]] for x in fin.account_tree()}


def import_modal(key):
    return dict(id="imp", title="استيراد Excel", importer=key, fields=[
        dict(name="file", label="الملف", type="file", required=True),
        dict(name="user_pw", label="باسورد المستخدم", type="password", required=True),
        dict(name="import_pw", label="باسورد الاستيراد", type="password", required=True),
        dict(name="file_pw", label="باسورد فتح الملف (لو متقفل)", type="password")],
        hint="هتشوف معاينة قبل الحفظ. الاستيراد بيتسجّل باسمك ومن جهازك.", submit="معاينة")


def import_btns(key): return [btn("📋 نموذج", "", href=url_for("fin_template", key=key)), modal("استيراد Excel", "imp", "excel")]


XL = btn("تصدير Excel", "excel", js="exportXlsx")
PR = btn("طباعة", "", js="printTable")
REFRESH = btn("↻ تحديث", "", js="reload")


def payment_modal(method):
    """PaymentDialog — إيصال تحصيل/شيك/تحويل."""
    return dict(id="pay", title="إيصال تحصيل جديد", action="pay_new", wide=True, submit="حفظ", cust_info=True, fields=[
        dict(name="customer", label="العميل", type="combo", list="customers", required=True, pick=True),
        dict(name="amount", label="المبلغ", type="money", required=True, words=True),
        dict(name="date", label="التاريخ", type="date", value=str(dt.date.today())),
        dict(name="method", label="طريقة الدفع", type="select", options=col.METHODS, value=method),
        dict(name="ref", label="رقم المرجع (شيك / إيصال / تحويل)"),
        dict(name="bank", label="البنك", type="combo", list="banks"),
        dict(name="due", label="استحقاق الشيك", type="date", value=str(dt.date.today())),
        dict(name="notes", label="ملاحظات")] + cf_fields("payment"))


# =============================================================== شاشات الصندوق
def p_account_tree(a, u):
    can = _has(u, "cashbox"); rows = []
    for x in fin.account_tree():
        rows.append(dict(id=x["id"], name=x["name"], kind="رئيسي", state="نشط" if x["active"] else "موقوف", main=x["id"], main_name=x["name"], subs=len(x["subs"])))
        rows += [dict(id=y["id"], name="↳ " + y["name"], raw=y["name"], kind="فرعي (مركز تكلفة)", state="نشط" if y["active"] else "موقوف",
                      main=x["id"], main_name=x["name"], subs=0) for y in x["subs"]]
    tb = table([("الحساب", "name", "b"), ("النوع", "kind", ""), ("الحالة", "state", "s")], rows,
               cls=lambda r: "acc-main" if r["kind"] == "رئيسي" else "acc-sub",
               data=lambda r: dict(name=r.get("raw") or r["name"], main=r["main"], main_name=r["main_name"],
                                   extra=" (ومعاه كل حساباته الفرعية)" if r["subs"] else ""))
    name = lambda label, v="": [dict(name="name", label=label, required=True, bind=v)]
    acts = [modal("＋ حساب رئيسي", "main", "green"),
            modal("＋ حساب فرعي", "sub", "blue", row=True, need="اختار الحساب الرئيسي اللي هتضيف تحته الفرعي."),
            modal("✎ إعادة تسمية", "ren", "", row=True), post("🚫 تفعيل/إيقاف", "toggle", row=True),
            post("🗑 حذف", "delete", "danger", row=True, confirm="تحذف «{name}»{extra}؟\nالحركات القديمة مش هتتأثر (بتحتفظ باسم التوجيه).")] if can else []
    return ctx("account_tree", "شجرة التوجيه الحسابي", "الحسابات الرئيسية ومراكز التكلفة الفرعية تحتها — دي اللي بتظهر كـ «التوجيه الحسابي» في وارد/صادر الصندوق والمصروفات وواردات البنوك",
               "#0F766E", tables=[tb], banner=acts + [REFRESH], modals=[
                   dict(id="main", title="حساب رئيسي جديد", action="add_main", fields=name("اسم الحساب الرئيسي")),
                   dict(id="sub", title="حساب فرعي جديد", action="add_sub", row=True, rowtext="مركز تكلفة فرعي تحت «{main_name}»", fields=name("اسم الحساب الفرعي")),
                   dict(id="ren", title="إعادة تسمية", action="rename", row=True, fields=name("الاسم الجديد", "name"))],
               hint="الحساب الرئيسي = بند أساسي (زي: المرتبات، موردين، مباني وإنشاءات). الفرعي = مركز تكلفة تحت رئيسي. الحركات القديمة بتحتفظ باسم التوجيه حتى لو عدّلت الشجرة."
                    + ("" if can else "  🔒 التعديل محتاج صلاحية «الخزنة»."))


CASHIN_KINDS = ["حساب العملاء (آجل)", "حساب العملاء نقدي", "حساب تصدير", "حسابات أخرى"]


def p_cash_in(a, u):
    can = _has(u, "collections", "cashbox"); d1, d2, dr = rng(a, 0); q = a.get("q", "")
    rows = fin.cash_receipts(d1, d2, q)
    for r in rows:
        rt = fin.routing_for("payment", r["id"]) if isinstance(r["id"], int) else []
        r["main"] = rt[0]["main"] if rt else ("حساب العملاء" if r.get("source") == "تحصيل عميل" else ""); r["sub"] = rt[0]["sub"] if rt else ""
    pr = lambda r: [btn("🖨", "", href=url_for("fin_print_receipt", number=r["number"]), tab=True, tip="طباعة الإيصال")] if isinstance(r["id"], int) else []
    tb = table([("العميل / الجهة", "party", "r"), ("رقم الإيصال", "number", "b"), ("التاريخ", "date", "d"), ("المبلغ", "amount", "m"), ("طريقة", "method", ""),
                ("ح رئيسي", "main", ""), ("ح فرعي", "sub", ""), ("المحاسب", lambda r: r.get("by", u.username), "")], rows, acts=pr,
               data=lambda r: dict(print=url_for("fin_print_receipt", number=r["number"]) if isinstance(r["id"], int) else ""))
    today = sum(r["amount"] for r in rows if r["date"] == dt.date.today())
    return ctx("fin_cash_in", "وارد الصندوق", "تسجيل الوارد للخزنة: تحصيل من العملاء (آجل/نقدي/تصدير) أو وارد لحسابات أخرى — مع التوجيه المحاسبي", "#065F46",
               [("إجمالي الوارد المعروض", m(sum(r["amount"] for r in rows)), "#065F46"), ("عدد الإيصالات", f"{len(rows):,}", PRIMARY),
                ("رصيد الخزنة الحالي", m(fin.cash_balance()), INK), ("النهارده", m(today), AMBER)], [tb],
               banner=[REFRESH], partial="cashin" if can else None, kinds=CASHIN_KINDS, customers=customers() if can else [], accounts=accounts_map(),
               search="بحث برقم الإيصال / العميل…", dr=dr, view=True, export_title="وارد الصندوق",
               tools=[btn("🖨 طباعة الإيصال", "", js="printRow", row=True, need="اختر إيصال من القائمة الأول (دوس على صفّه) عشان تطبعه.", noprint="الطباعة متاحة لإيصالات تحصيل العملاء."), XL])


def p_cash_out(a, u):
    can = _has(u, "expenses", "cashbox"); appr = _has(u, "expense_approve"); d1, d2, dr = rng(a, 0); q = a.get("q", "")
    rows = [x for x in fin.expenses_list(d1, d2, q) if x["status"] == "مسجل"]
    link = lambda r: url_for("fin_print_voucher", number=r["number"])
    tb = table([("رقم السند", "number", "b"), ("التاريخ", "date", "d"), ("اسم المستفيد", lambda r: r.get("notes") or r["category"], "r"),
                ("صافي المبلغ", "amount", "m"), ("المحاسب", "by", ""), ("حالة الاعتماد", lambda r: "معتمد ✓" if r["approved"] else "بانتظار الاعتماد", "s")], rows,
               acts=lambda r: [btn("🖨", "", href=link(r), tab=True, tip="طباعة السند")],
               data=lambda r: dict(number=r["number"], amount=m(r["amount"]), print=link(r)))
    tools = [btn("🖨 طباعة السند", "", js="printRow", row=True, need="اختر سند من القائمة الأول (دوس على صفّه) عشان تطبعه.")]
    if appr:
        tools += [post("✅ اعتماد السند", "approve", "green", row=True, confirm="اعتماد سند الصرف {number} بصافي {amount}؟"),
                  post("🗑 حذف السند", "delete", "danger", row=True, prompt="سبب حذف سند الصرف {number} ({amount})؟"), modal("♻ المحذوفات", "deleted")]
    deleted = [x for x in fin.expenses_list(include_deleted=True) if x["deleted"]] if appr else []
    dt_tb = table([("رقم السند", "number", "b"), ("التاريخ", "date", "d"), ("المستفيد", lambda r: r.get("notes") or r["category"], "r"), ("الصافي", "amount", "m"),
                   ("حذفه", lambda r: _del(r["id"])[0], ""), ("سبب الحذف", lambda r: _del(r["id"])[1], "")], deleted, tid="td",
                  acts=lambda r: [post("♻ استرجاع", "restore", "green", confirm=f"استرجاع السند {r['number']}؟")])
    return ctx("fin_cash_out", "صادر الصندوق — أذون الصرف النقدي", "إنشاء سند صرف ببنود متعددة، والتوجيه المحاسبي لكل بند، والطباعة الفورية", "#B91C1C",
               [("إجمالي الصادر المعروض", m(sum(r["amount"] for r in rows)), "#B91C1C"), ("عدد الأذون", f"{len(rows):,}", PRIMARY),
                ("رصيد الخزنة الحالي", m(fin.cash_balance()), INK)], [tb], banner=[REFRESH], partial="cashout" if can else None, accounts=accounts_map(),
               search="بحث برقم السند / المستفيد…", dr=dr, view=True, export_title="أذون الصرف", tools=tools + [XL],
               modals=[dict(id="deleted", title="سندات الصرف المحذوفة (قابلة للاسترجاع)", table=dt_tb, wide=True)] if appr else [])


def _del(eid):
    from sales.models import Expense
    with db.session() as s:
        x = s.get(Expense, eid); return (x.deleted_by or "", x.delete_reason or "") if x else ("", "")


def p_routing(a, u):
    can = _has(u, "expenses"); d1, d2, dr = rng(a, 0)
    rows = [x for x in fin.expenses_list(d1, d2, a.get("q", "")) if x["status"] == "مسجل"]
    for r in rows:
        rt = r["_rt"] = fin.routing_for("expense", r["id"])
        if rt:
            r["toj"] = rt[0]["main"] + (f" ← {rt[0]['sub']}" if rt[0]["sub"] else "") + (f"  (+{len(rt) - 1} بند)" if len(rt) > 1 else ""); r["st"] = "موجّه ✓"
        else: r["toj"] = "—"; r["st"] = "بانتظار التوجيه"
    tb = table([("رقم السند", "number", "b"), ("التاريخ", "date", "d"), ("اسم المستفيد", lambda r: r.get("notes") or r["category"], "r"), ("صافي السند", "amount", "m"),
                ("التوجيه المحاسبي", "toj", ""), ("حالة التوجيه", "st", "s")], rows,
               data=lambda r: dict(number=r["number"], payee=r.get("notes") or r["category"], amount=m(r["amount"]),
                                   lines=r["_rt"] or ([dict(main="", sub="", amount=r["amount"], discount=0)] if can else [])))
    done = sum(1 for r in rows if r["_rt"])
    return ctx("fin_routing", "توجيهات صادر الصندوق", "التوجيه المحاسبي لكل سند صرف — الحساب الرئيسي والفرعي وبنود التوجيه. (التوجيه اختياري؛ السند اللي من غير توجيه بيبان «بانتظار التوجيه»)", "#B45309",
               [("إجمالي السندات", f"{len(rows):,}", "#B45309"), ("موجّهة", f"{done:,}", GREEN), ("بانتظار التوجيه", f"{len(rows) - done:,}", AMBER)], [tb],
               banner=[REFRESH], search="بحث برقم السند / المستفيد…", dr=dr, view=True, export_title="توجيهات صادر الصندوق", accounts=accounts_map(),
               tools=[modal("✏️ توجيه السند", "route", "", row=True, need="اختر سند من القائمة."), XL],
               modals=[dict(id="route", title="التوجيه المحاسبي للسند", action="save_routing", row=True, wide=True, routing=True, readonly=not can,
                            rowtext="سند {number}   |   المستفيد: {payee}   |   صافي السند: {amount}", submit="💾 حفظ التوجيه", fields=[],
                            hint="اكتب الحساب الرئيسي والفرعي بإيدك أو اختار من القايمة — تقدر تضيف أكتر من سطر توجيه." if can else "عرض فقط — مفيش عندك صلاحية تعديل التوجيه.")])


def p_approve(a, u):
    d1, d2, dr = rng(a, 0); pend_only = a.get("pending") == "1"
    allr = [x for x in fin.expenses_list(d1, d2) if x["status"] == "مسجل"]
    rows = [x for x in fin.expenses_list(d1, d2, a.get("q", "")) if x["status"] == "مسجل" and not (pend_only and x["approved"])]
    tb = table([("رقم السند", "number", "b"), ("التاريخ", "date", "d"), ("اسم المستفيد", lambda r: r.get("notes") or r["category"], "r"), ("صافي السند", "amount", "m"),
                ("حالة الاعتماد", lambda r: "معتمد ✓" if r["approved"] else "بانتظار الاعتماد", "s"), ("اعتمده", "approved_by", "")], rows,
               data=lambda r: dict(number=r["number"], amount=m(r["amount"])))
    ok = sum(1 for r in allr if r["approved"])
    acts = [post("✅ اعتماد السند", "approve", "green", row=True, confirm="اعتماد سند الصرف {number} بصافي {amount}؟"),
            post("↩ إلغاء الاعتماد", "unapprove", row=True)] if _has(u, "expense_approve") else []
    return ctx("fin_approve", "الموافقة على تصاريح الصرف", "مراجعة واعتماد سندات الصرف قبل الصرف الفعلي — اعتماد المالية على السند", "#047857",
               [("بانتظار الاعتماد", f"{len(allr) - ok:,}", AMBER), ("معتمد", f"{ok:,}", GREEN), ("إجمالي السندات", f"{len(allr):,}", "#047857")], [tb],
               banner=[REFRESH], search="بحث برقم السند / المستفيد…", dr=dr, view=True, export_title="الموافقة على الصرف", tools=acts + [XL],
               filters=[dict(name="pending", label="بانتظار الاعتماد فقط", type="check", value=pend_only)])


def p_audit(a, u):
    d1, d2, dr = rng(a, 0, True); act = a.get("act", "")
    rows = fin.audit_rows(d1, d2, act, a.get("q", "")); k = fin.audit_stats(d1, d2)
    tb = table([("نوع الحركة", "action", "b"), ("رقم المستند", "target", ""), ("الموظف المسؤول", "user", "r"), ("التفاصيل", "details", "r"),
                ("التاريخ والوقت", lambda r: f"{r['at']:%Y-%m-%d %H:%M}" if r["at"] else "", ""), ("الجهاز", "computer", "")], rows)
    return ctx("fin_audit", "الرقابة والتدقيق", "سجل كامل لكل حركات الخزنة — مين عمل إيه وإمتى ومن أي جهاز. عرض فقط، مفيش تعديل ولا مسح.", PURPLE,
               [("إجمالي الحركات", f"{k['total']:,}", PURPLE), ("إنشاء سندات", f"{k['create']:,}", GREEN), ("إلغاء/حذف", f"{k['cancel']:,}", RED)], [tb],
               banner=[REFRESH], search="بحث برقم المستند / الموظف / التفاصيل…", dr=dr, view=True, tools=[XL], export_title="الرقابة والتدقيق",
               filters=[dict(name="act", type="select", options=[("", "كل أنواع الحركات")] + [(x, x) for x in fin.audit_actions()], value=act)])


# =============================================================== الدفاتر والقوائم
LEDGER_COLS = [("التاريخ", "date", "d"), ("المستند", "doc", ""), ("البيان", "desc", ""), ("مدين", "debit", "m"), ("دائن", "credit", "m"), ("الرصيد", "bal", "m")]


def p_ledger(a, u):
    d1, d2, dr = rng(a, 0, True); names = fin.ledger_account_names(); acc = (a.get("acc", names[0]) or "").strip()
    rows = fin.general_ledger(acc, d1, d2) if acc else []
    return ctx("fin_ledger", "الأستاذ العام (دفتر الأستاذ)", "حركة أي حساب — مدين/دائن ورصيد جاري — مجمّعة من الفواتير والخزنة والمصروفات والتوجيهات وقيود اليومية", "#0F766E",
               [("إجمالي المدين", m(sum(r["debit"] for r in rows)), PRIMARY), ("إجمالي الدائن", m(sum(r["credit"] for r in rows)), "#CA8A04"),
                ("الرصيد الحالي", m(rows[-1]["bal"] if rows else 0), "#0F766E")], [table(LEDGER_COLS, rows, id_key=None)],
               banner=[REFRESH], dr=dr, view=True, view_export=True, export_title="الأستاذ العام",
               filters=[dict(name="acc", label="الحساب", type="combo", options=names, value=acc)])


def p_trial(a, u):
    d1, d2, dr = rng(a, 0, True); rows, t = fin.trial_balance(d1, d2)
    ok = abs(t["bal_debit"] - t["bal_credit"]) < .01 and abs(t["debit"] - t["credit"]) < .01
    tb = table([("الحساب", "account", "b"), ("إجمالي مدين", "debit", "m"), ("إجمالي دائن", "credit", "m"), ("رصيد مدين", "bal_debit", "m"), ("رصيد دائن", "bal_credit", "m")], rows, id_key=None)
    return ctx("fin_trial", "ميزان المراجعة", "كل الحسابات وأرصدتها مدين/دائن في صفحة واحدة — إجمالي المدين لازم يساوي إجمالي الدائن", "#0F766E",
               [("إجمالي أرصدة المدين", m(t["bal_debit"]), PRIMARY), ("إجمالي أرصدة الدائن", m(t["bal_credit"]), "#CA8A04"),
                ("التوازن", "متوازن ✓" if ok else "فيه فرق ✗", "#16A34A" if ok else RED)], [tb], banner=[REFRESH], dr=dr, view=True, view_export=True, export_title="ميزان المراجعة")


def _stmt(key, title, sub, rows, kpis, warn, dr):
    tb = dict(id="t", title="", heads=["البيان", "المبلغ"], has_acts=False, plain=True, rows=[
        dict(id=i, acts=[], data={}, cls="st-" + (st or "line") + (" neg" if st == "net" and (amt or 0) < 0 else ""),
             cells=[dict(text=lbl, k="r"), dict(text="" if amt is None else m(amt), k="m")]) for i, (lbl, amt, st) in enumerate(rows)])
    return ctx(key, title, sub, "#0F766E", kpis, [tb], dr=dr, warn=warn, export_title=title.split(" (")[0],
               banner=[modal("مراجعة تصنيف الحسابات", "classes"), btn("⬇ تصدير Excel", "excel", js="exportXlsx"), REFRESH],
               modals=[dict(id="classes", title="مراجعة تصنيف الحسابات", action="classes", wide=True, submit="حفظ التصنيف", fields=[
                   dict(name=f"cls_{i}", label=x["account"] + (" ✎" if x["custom"] else ""), type="select", options=["غير مصنّف"] + fin.ACC_CLASSES, value=x["cls"], hidden=x["account"])
                   for i, x in enumerate(fin.accounts_with_class())],
                   hint="التصنيف بيتحدد تلقائي؛ عدّل أي حساب غلط والقوائم هتتحدّث. الحساب المعدّل بإيدك بيفضل محفوظ (عليه علامة ✎).")])


def p_income(a, u):
    d1, d2, dr = rng(a, 0, True); x = fin.income_statement(d1, d2)
    rows = [("الإيرادات", None, "head"), *[(r["account"], r["amount"], "") for r in x["revenues"]], ("إجمالي الإيرادات", x["total_revenue"], "total"),
            ("المصروفات", None, "head"), *[(r["account"], r["amount"], "") for r in x["expenses"]], ("إجمالي المصروفات", x["total_expense"], "total"),
            ("صافي الربح (أو الخسارة)", x["net_profit"], "net")]
    return _stmt("fin_income", "قائمة الدخل (الأرباح والخسائر)", "الإيرادات ناقص المصروفات = صافي الربح أو الخسارة خلال الفترة", rows,
                 [("إجمالي الإيرادات", m(x["total_revenue"]), "#0F766E"), ("إجمالي المصروفات", m(x["total_expense"]), "#CA8A04"),
                  ("صافي الربح", m(x["net_profit"]), "#16A34A" if x["net_profit"] >= 0 else RED)],
                 "⚠ حسابات غير مصنّفة مش داخلة في القائمة: " + "، ".join(x["unclassified"]) if x["unclassified"] else "", dr)


def p_balance(a, u):
    d1, d2, dr = rng(a, 0, True); b = fin.balance_sheet(d1, d2); L = lambda xs: [(r["account"], r["amount"], "") for r in xs]
    rows = [("الأصول", None, "head"), *L(b["assets"]), ("إجمالي الأصول", b["total_assets"], "total"),
            ("الخصوم (الالتزامات)", None, "head"), *L(b["liabilities"]), ("إجمالي الخصوم", b["total_liabilities"], "total"),
            ("حقوق الملكية", None, "head"), *L(b["equity"]), ("صافي ربح الفترة", b["net_profit"], ""), ("إجمالي حقوق الملكية", b["total_equity"], "total"),
            ("إجمالي الخصوم + حقوق الملكية", b["total_liab_equity"], "net")]
    return _stmt("fin_balance", "المركز المالي (الميزانية)", "الأصول لازم تساوي الخصوم + حقوق الملكية + صافي الربح", rows,
                 [("إجمالي الأصول", m(b["total_assets"]), "#0F766E"), ("الخصوم + حقوق الملكية", m(b["total_liab_equity"]), "#CA8A04"),
                  ("التوازن", "متوازن ✓" if b["balanced"] else "فيه فرق ✗", "#16A34A" if b["balanced"] else RED)],
                 "⚠ حسابات غير مصنّفة مش داخلة في الميزانية: " + "، ".join(b["unclassified"]) if b["unclassified"] else "", dr)


def p_assets(a, u):
    until = pdate(a.get("until"), dt.date.today()); rows = fin.assets_list(until, a.get("q", "")); st = fin.assets_stats(until)
    tb = table([("رقم", "number", "b"), ("اسم الأصل", "name", ""), ("التصنيف", "category", ""), ("تاريخ الشراء", "purchase_date", "d"), ("التكلفة", "cost", "m"),
                ("العمر (سنة)", "life_years", ""), ("الإهلاك الشهري", "monthly", "m"), ("مجمع الإهلاك", "accumulated", "m"), ("القيمة الدفترية", "book", "m")], rows)
    return ctx("fin_assets", "الأصول الثابتة والإهلاك", "سجل الأصول + إهلاك القسط الثابت + مجمع الإهلاك وصافي القيمة الدفترية", PURPLE,
               [("عدد الأصول", f"{st['count']:,}", PRIMARY), ("إجمالي التكلفة", m(st["cost"]), PURPLE), ("مجمع الإهلاك", m(st["accumulated"]), "#CA8A04"),
                ("صافي القيمة الدفترية", m(st["book"]), "#16A34A")], [tb], banner=[modal("➕ أصل جديد", "asset", "primary"), REFRESH],
               search="بحث برقم / اسم الأصل…", filters=[dict(name="until", label="الإهلاك محسوب حتى", type="date", value=str(until))], view=True, view_export=True,
               export_title="الأصول الثابتة", tools=[post("🗙 استبعاد المحدد", "dispose", row=True, prompt="سبب الاستبعاد:", prompt_opt=True, need="اختار أصل من الجدول الأول عشان تستبعده.")],
               modals=[dict(id="asset", title="تسجيل أصل ثابت", action="new", dep=True, fields=[
                   dict(name="name", label="اسم الأصل", required=True, ph="مثلاً: ماكينة تقطيع / سيارة نقل"), dict(name="category", label="التصنيف", type="select", options=fin.ASSET_CATS),
                   dict(name="cost", label="تكلفة الشراء", type="money", required=True), dict(name="salvage", label="القيمة التخريدية", type="money", value="0"),
                   dict(name="life", label="العمر الإنتاجي (سنة)", type="number", value="5", min=1, max=100), dict(name="date", label="تاريخ الشراء", type="date", value=str(dt.date.today())),
                   dict(name="notes", label="ملاحظات")])])


def p_journal(a, u):
    d1, d2, dr = rng(a, 30); rows = fin.journal_list(d1, d2, a.get("q", ""))
    tb = table([("رقم القيد", "number", "b"), ("التاريخ", "date", "d"), ("البيان", "description", ""), ("الإجمالي", "total", "m"), ("سجّله", "user", "")], rows,
               acts=lambda r: [btn("👁 معاينة", "blue", href=url_for("page", key="fin_journal_view", id=r["id"]), tip="معاينة تفاصيل القيد")])
    return ctx("fin_journal", "قيود اليومية (دفتر اليومية العام)", "قيد يدوي متوازن — إجمالي المدين لازم يساوي إجمالي الدائن — بيظهر في الأستاذ العام وميزان المراجعة", "#0F766E",
               tables=[tb], banner=[btn("قيد جديد", "", js="newEntry"), REFRESH], partial="journal", accounts=accounts_map(), ledger_names=fin.ledger_account_names(),
               tools=[post("↩ قيد عكسي للمحدد", "reverse", row=True, confirm="عمل قيد عكسي للقيد المحدد؟ (هيتعمل قيد جديد بمدين/دائن معكوسين — القيد الأصلي مش هيتمسح)", need="اختار قيد من القايمة الأول.")],
               search="بحث برقم القيد / البيان…", dr=dr, view=True, view_export=True, export_title="قيود اليومية", caption="القيود المسجّلة:")


def p_journal_view(a, u):
    e = fin.journal_entry(int(a.get("id") or 0))
    if not e:
        return ctx("fin_journal_view", "معاينة القيد", "", "#0F766E", warn="القيد مش موجود")
    tb = table([("الحساب", "account", "b"), ("الحساب الفرعي", "sub", ""), ("مدين", "debit", "m"), ("دائن", "credit", "m"), ("ملاحظات", "notes", "")],
               [dict(account=l["account"], sub=l["sub"] or "—", debit=l["debit"], credit=l["credit"], notes=l["notes"] or "—") for l in e["lines"]], id_key=None)
    return ctx("fin_journal_view", f"معاينة القيد {e['number']}", f"{e['date']} — {e['description'] or '—'} — الحالة: {e['status']}", "#0F766E",
               [("رقم القيد", e["number"], "#0F766E"), ("الإجمالي (مدين = دائن)", m(e["total"]), GREEN)],
               [tb], banner=[btn("↩ رجوع لليومية", "", href=url_for("page", key="fin_journal"))], view=True, view_export=True, export_title=f"قيد {e['number']}")


def p_purch_view(a, u):
    pid = int(a.get("id") or 0)
    p = next((x for x in sup.purchases_list() if x["id"] == pid), None)
    if not p:
        return ctx("purch_view", "معاينة إذن الإضافة", "", PURCH_COLOR, warn="الفاتورة مش موجودة")
    det = [("رقم الإذن", p["number"]), ("رقم فاتورة المورد", p["ref"] or "—"), ("التاريخ", str(p["date"])), ("المورد", p["supplier"]),
           ("الرقم الضريبي", p["supplier_tax"] or "—"), ("طبيعة التعامل", p["deal_type"] or "—"), ("المبلغ قبل الضريبة", m(p["before_tax"])),
           (f"ض.ق.م {p['vat_rate']:,.0f}%", m(p["vat"])), (f"الخصم أ.ت.ص {p['wht_rate']:,.0f}% (نموذج 41)", m(p["wht"])),
           ("صافي المستحق", m(p["total"])), ("عدد الأصناف", str(p["items"])), ("الحالة", p["status"]), ("ملاحظات", p["notes"] or "—"), ("سجّلها", p["by"] or "—")]
    if p["status"] == "ملغاة" and p.get("cancel"):
        det.append(("سبب الإلغاء", p["cancel"]))
    tb = table([("البيان", "k", "b"), ("القيمة", "v", "")], [dict(k=k, v=v) for k, v in det], id_key=None)
    return ctx("purch_view", f"معاينة إذن الإضافة {p['number']}", f"{p['supplier']} — {p['date']}", PURCH_COLOR,
               [("صافي المستحق", m(p["total"]), GREEN), ("قبل الضريبة", m(p["before_tax"]), PURCH_COLOR)],
               [tb], banner=[btn("↩ رجوع للمشتريات", "", href=url_for("page", key="purch_" + {"خام": "raw", "قطع غيار": "spare", "زيوت": "oil", "تعبئة": "pack", "صيانة": "maintenance", "كتابة وطباعة": "writing"}.get(p["kind"], "raw")))],
               view=True, view_export=True, export_title=f"إذن {p['number']}")


# =============================================================== الخزنة والبنوك
def p_cashbox(a, u):
    d1, d2, dr = rng(a, 7); t = dt.date.today(); f, g = d1 or t - dt.timedelta(days=7), d2 or t
    led = fin.cash_ledger(f, g); st = fin.checks_stats(); can = _has(u, "cashbox")
    link = lambda r: url_for("fin_print_cash", number=r["ref"]) if r["vin"] else ""
    tb = table([("التاريخ", "date", "d"), ("المستند", "ref", ""), ("البيان", "desc", "r"), ("وارد", "vin", "m"), ("منصرف", "vout", "m"), ("الرصيد", "bal", "m")], led, id_key=None,
               data=lambda r: dict(print=link(r)))
    fields = [dict(name="amount", label="المبلغ", type="money", required=True, routed=True), dict(name="date", label="التاريخ", type="date", value=str(t)),
              dict(name="account", label="التوجيه الحسابي", type="select", options=[("", "— اختر التوجيه —")] + [(o["label"], o["label"]) for o in fin.account_options()]),
              dict(name="reason", label="البيان / السبب", required=True, ph="سبب الحركة (مثال: إيداع في البنك / عهدة / إضافة رأس مال)"), dict(name="ref", label="مرجع / إيصال")]
    H = "توجيه متعدد السطور (اختياري) — لو استخدمته، المبلغ هيساوي مجموع صوافي السطور."
    return ctx("fin_cashbox", "الخزنة", "الكاش الموجود فعلًا — بيزيد بالتحصيل النقدي، وبينقص بالمصروفات النقدي والسحب", GREEN,
               [("الكاش في الخزنة الآن", m(fin.cash_balance()), GREEN), ("وارد الفترة", m(sum(r["vin"] for r in led)), PRIMARY),
                ("منصرف الفترة", m(sum(r["vout"] for r in led)), RED), ("شيكات تحت التحصيل", m(st["due_amount"]), PURPLE)], [tb], dr=dr, view=True, view_export=True, export_title="كشف الخزنة",
               banner=([modal("+ إيداع/إضافة كاش", "in", "green"), modal("− سحب/إيداع بنك", "out", "danger")] if can else []) + [REFRESH], accounts=accounts_map(),
               tools=[btn("🖨 إيصال احترافي (أصل + صورة)", "", js="printRow", row=True, need="اختار حركة من الكشف الأول.", noprint="الإيصال بيتطبع لحركة وارد (إيراد) بس."), XL, btn("طباعة الكشف", "", js="printTable")],
               modals=[dict(id="in", title="إيداع / إضافة كاش", action="cash_in", fields=fields, routing=True, wide=True, hint=H),
                       dict(id="out", title="سحب / إيداع بنك", action="cash_out", fields=fields, routing=True, wide=True, hint=H)] if can else [])


def p_checks(a, u):
    views = [("due", "تحت التحصيل"), ("cashed", "محصّلة"), ("bounced", "مرتدة"), ("", "الكل")]; st = a.get("st", "due"); can = _has(u, "checks")
    rows = fin.checks(st, q=a.get("q", "")); s = fin.checks_stats()
    days = lambda r: "—" if r["days"] is None else "النهارده" if r["days"] == 0 else f"فات {abs(r['days'])} يوم" if r["days"] < 0 else f"باقي {r['days']} يوم"
    tb = table([("رقم الشيك", "number", "b"), ("العميل", "customer", "r"), ("المبلغ", "amount", "m"), ("البنك", "bank", ""), ("تاريخ الاستحقاق", "due", "d"), ("باقي", days, ""),
                ("الحالة", "state", "s"), ("تاريخ التسجيل", "date", "d")], rows, data=lambda r: dict(ref=r["ref"] or r["number"], amount=m(r["amount"])))
    add_cf(tb, "payment", Payment, [r["id"] for r in rows]); need = "اختار الشيك الأول"
    tools = [post("✓ تحصّل", "cashed", "green", row=True, need=need, confirm="تعليم شيك {ref} بمبلغ {amount} إنه اتحصّل؟"),
             post("✗ ارتد (يرجع على العميل)", "bounced", "danger", row=True, need=need, prompt="سبب ارتداد شيك {ref} ({amount})؟", prompt_opt=True)] if can else []
    ban = [modal("➕ شيك وارد", "pay", "green")] if _has(u, "collections") else []
    return ctx("fin_checks", "الشيكات", "كل الشيكات اللي اتسجّلت في التحصيل — تنبيه قبل الاستحقاق، وعلّم الشيك «تحصّل» أو «ارتد»", PURPLE,
               [("تحت التحصيل (ج.م)", m(s["due_amount"]), PURPLE), ("فات ميعادها", f"{s['overdue']:,}", RED), ("خلال 7 أيام", f"{s['soon']:,}", AMBER)], [tb], banner=ban + [REFRESH],
               search="بحث برقم الشيك / العميل / البنك…", filters=[dict(name="st", type="select", options=views, value=st)], tools=tools + (import_btns("fin_checks") if can else []) + [XL],
               view=True, view_export=True, export_title="الشيكات", sumline=f"{len(rows):,} شيك", customers=customers() if ban else [], banks=banks.BANKS,
               modals=([import_modal("fin_checks")] if can else []) + ([payment_modal("شيك")] if ban else []))


def _money(key, title, sub, color, rows, cols, dr, u):
    tb = table(cols, rows, data=lambda r: dict(print=url_for("fin_print_cash", number=r["number"])))
    add_cf(tb, "payment", Payment, [r["id"] for r in rows]); tot = sum(r["amount"] for r in rows)
    ban = [modal("➕ تحصيل جديد", "pay", "green")] if _has(u, "collections") else []
    return ctx(key, title, sub, color, [("الإجمالي", m(tot), color), ("عدد الحركات", f"{len(rows):,}", PRIMARY)], [tb], banner=ban + [REFRESH], search="بحث…", dr=dr, view=True, export_title=title,
               tools=[btn("🖨 إيصال احترافي (أصل + صورة)", "", js="printRow", row=True, need="اختار حركة من الجدول الأول عشان تطبع إيصالها.")] + import_btns(key) + [XL, PR],
               sumline=f"{len(rows):,} حركة — {m(tot)} ج.م", customers=customers() if ban else [], banks=banks.BANKS,
               modals=[import_modal(key)] + ([payment_modal("تحويل بنكي" if key == "fin_bank" else "نقدي")] if ban else []))


def p_bank(a, u):
    d1, d2, dr = rng(a, 30)
    return _money("fin_bank", "المقبوضات البنكية", "تحصيل العملاء بتحويل أو إيداع بنكي (مش بيدخل الخزنة النقدي)", PRIMARY, fin.bank_receipts(d1, d2, a.get("q", "")),
                  [("المستند", "number", "b"), ("التاريخ", "date", "d"), ("العميل", "party", "r"), ("البنك", "bank", ""), ("مرجع التحويل", "ref", ""), ("المبلغ", "amount", "m")], dr, u)


def p_credit_cash(a, u):
    d1, d2, dr = rng(a, 30)
    return _money("fin_credit_cash", "وارد الصندوق - عملاء آجل", "التحصيل النقدي من العملاء — بيقلّل مديونيتهم", "#0D9488", fin.credit_cash_receipts(d1, d2, a.get("q", "")),
                  [("المستند", "number", "b"), ("التاريخ", "date", "d"), ("العميل", "party", "r"), ("مرجع", "ref", ""), ("المبلغ", "amount", "m")], dr, u)


def p_bank_deposits(a, u):
    rows = fin.bank_moves_list(q=a.get("q", "")); bals = fin.bank_balances(); can = _has(u, "finance")
    kp = [("إجمالي رصيد البنوك", f"{sum(b['balance'] for b in bals):,.0f}", PRIMARY)] + [(b["bank"], f"{b['balance']:,.0f}", GREEN if b["balance"] >= 0 else RED) for b in bals[:3]]
    kp += [("—", "0", "#94A3B8")] * (4 - len(kp))
    tb = table([("رقم", "number", ""), ("التاريخ", "date", ""), ("البنك", "bank", "r"), ("النوع", "direction", ""), ("المبلغ", "amount", "m"), ("رقم الحساب", "account_no", ""),
                ("المرجع", "ref", ""), ("حركة الخزنة", "cash", ""), ("بواسطة", "by", "")], rows)
    md = lambda i, t: dict(id=i, title=t, action=i, hint="الإيداع بيقلّل الخزنة النقدي ويزوّد رصيد البنك. السحب العكس.", fields=[
        dict(name="bank", label="البنك", type="combo", list="banks", required=True), dict(name="amount", label="المبلغ", type="money", required=True), dict(name="account_no", label="رقم الحساب البنكي"),
        dict(name="date", label="التاريخ", type="date", value=str(dt.date.today())), dict(name="ref", label="رقم الإشعار / مرجع"), dict(name="notes", label="ملاحظات")])
    names = list(dict.fromkeys([*banks.BANKS, *fin.bank_names()]))
    return ctx("bank_deposits", "الإيداعات البنكية", "تحويل النقدية بين الخزنة والبنك + متابعة رصيد كل بنك.", PRIMARY, kp, [tb], search="بحث بالبنك / المرجع…", tools=[XL], view=True, view_export=True,
               export_title="الإيداعات البنكية", banks=names, banner=[modal("⬆ إيداع (خزنة ← بنك)", "deposit", "green"), modal("⬇ سحب (بنك ← خزنة)", "withdraw", "amber")] if can else [],
               modals=[md("deposit", "إيداع بنكي — خزنة ← بنك"), md("withdraw", "سحب بنكي — بنك ← خزنة")] if can else [])


# =============================================================== حسابات العملاء والموردين والمبيعات
def _statement(cid, d1, d2):
    """نفس تقرير «كشف حساب عميل»؛ بنبعت الكود لو موجود عشان الاسم المتكرر ما يلخبطش."""
    with db.session() as s:
        c = s.get(Customer, cid)
        if not c: raise ValueError("مالقيتش العميل")
        code, name = c.old_code or c.tax_id or c.name, cust_label(c)
    return (name, *sv.report("كشف حساب عميل", d1, d2, item_code=code))


STMT_COLS = [("التاريخ", "a", ""), ("المستند", "b", ""), ("البيان", "c", "r"), ("مدين", "d", "m"), ("دائن", "e", "m"), ("الرصيد", "f", "m")]


def p_statement(a, u):
    d1, d2, dr = rng(a, 90); t = dt.date.today(); d1 = d1 or t.replace(month=1, day=1); d2 = d2 or t
    rows, final, err, title = [], "", "", ""
    if (a.get("cust") or a.get("cid") or "").strip():
        try:
            cid = int(a["cid"]) if (a.get("cid") or "").isdigit() else find_customer(a.get("cust"), stopped=True).id
            title, _h, raw, tot = _statement(cid, d1, d2); rows = [dict(zip("abcdef", r)) for r in raw]; final = m(tot[5])
        except ValueError as x: err = str(x)
    return ctx("fin_statement", "كشف حساب العملاء", "اختار العميل وشوف فواتيره ومرتجعاته وتحصيلاته والرصيد", PRIMARY, tables=[table(STMT_COLS, rows, id_key=None)], dr=dr, warn=err, view=True,
               view_export=True, export_title="كشف حساب العميل" + (f" — {title}" if title else ""), tools=[btn("عرض", "primary", js="submit"), XL, PR], customers=customers(stopped=True),
               filters=[dict(name="cust", label="العميل", type="combo", list="customers", value=title or a.get("cust", ""), ph="اكتب اسم العميل…", pick=True)], foot=f"الرصيد النهائي: {final}" if final else "")


def p_cust_balances(a, u):
    rows, t = sv.all_customer_balances(a.get("q", "")); y = dt.date.today()
    tb = table([("العميل", "name", "r"), ("الكود", "code", ""), ("مدين (فواتير)", "debit", "m"), ("دائن (سدادات)", "credit", "m"), ("صافي الرصيد", "net", "m"), ("الموقف", "status", "s")], rows,
               acts=lambda r: [btn("👁 كشف", "blue", href=url_for("page", key="fin_statement", cid=r["id"], d1=str(y.replace(month=1, day=1)), d2=str(y)), tip="كشف الحساب")])
    return ctx("fin_cust_balances", "حسابات العملاء وكشف الحركات", "كل العملاء بأرصدتهم (مدين الفواتير / دائن التحصيلات / صافي الرصيد) — اضغط «كشف» لحركات أي عميل", PRIMARY,
               [("مدين السوق (فواتير)", m(t["debit"]), PRIMARY), ("دائن الفترة (تحصيلات)", m(t["credit"]), GREEN), ("صافي رصيد السوق", m(t["net"]), RED),
                ("العملاء النشطين", f"{t['active']} من {t['count']}", PURPLE)], [tb], banner=[REFRESH], search="بحث بالاسم / الكود / الرقم الضريبي…", tools=[XL], view=True, export_title="أرصدة العملاء")


def p_sup_statement(a, u):
    d1, d2, dr = rng(a, 0, True); sups = sup.suppliers_list(); opts = [(str(x["id"]), x["name"]) for x in sups]
    sid = a.get("sup") or (opts[0][0] if opts else ""); rows = sup.supplier_statement(int(sid), d1, d2) if str(sid).isdigit() else []
    tb = table([("التاريخ", "date", "d"), ("المستند", "ref", ""), ("البيان", "desc", ""), ("مدين (دفعنا)", "debit", "m"), ("دائن (علينا)", "credit", "m"), ("الرصيد", "bal", "m")], rows, id_key=None)
    return ctx("fin_sup_statement", "كشف حساب الموردين", "حركة أي مورد — فواتير الشراء (علينا) والمدفوعات (دفعنا) ورصيده الجاري", "#B45309",
               [("إجمالي المشتريات", m(sum(r["credit"] for r in rows)), "#B45309"), ("إجمالي المدفوع", m(sum(r["debit"] for r in rows)), PRIMARY), ("الرصيد (علينا للمورد)", m(rows[-1]["bal"] if rows else 0), RED)],
               [tb], banner=[REFRESH], dr=dr, view=True, view_export=True, export_title="كشف حساب المورد", filters=[dict(name="sup", label="المورد", type="select", options=opts, value=str(sid))])


def p_sales_account(a, u):
    d1, d2, dr = rng(a, 0); rows, k = fin.sales_account_ledger(d1, d2, a.get("q", ""))
    tb = table([("رقم الفاتورة", "number", "b"), ("التاريخ", "date", "d"), ("العميل", "customer", "r"), ("صافي المبيعات (دائن)", "before_tax", "m"), ("ض.ق.م", "vat", "m"),
                ("إجمالي الفاتورة", "credit", "m"), ("نوع البيع", "payment", "")], rows)
    return ctx("fin_sales_account", "حساب المبيعات", "كل فاتورة نهائية بتترحّل تلقائيًا لحساب المبيعات (الطرف الدائن من القيد) — صافي المبيعات دائن، وضريبة القيمة المضافة حساب منفصل", PRIMARY,
               [("صافي المبيعات (دائن)", m(k["sales"]), PRIMARY), ("ضريبة القيمة المضافة", m(k["vat"]), AMBER), ("إجمالي الفواتير", m(k["credit"]), INK), ("عدد الفواتير", f"{k['count']:,}", PRIMARY)],
               [tb], banner=[REFRESH], search="بحث برقم الفاتورة / العميل…", dr=dr, view=True, tools=[XL], export_title="حساب المبيعات")


def p_withdrawals(a, u):
    d1, d2, dr = rng(a, 30, True); scope = a.get("scope", "1") == "1"; q = a.get("q", "").strip()
    rows, k = fin.customer_withdrawals(d1, d2, q, scope); items = fin.customer_invoice_items(d1, d2, q, scope)
    t1 = table([("رقم الفاتورة", "number", "b"), ("التاريخ", "date", "d"), ("اسم العميل", "customer", "r"), ("الكراتين", "boxes", "n"), ("الأمتار م²", "meters", "n"), ("الإجمالي قبل الضريبة", "before_tax", "m"),
                ("الضريبة 14%", "vat", "m"), ("الصافي شامل الضريبة", "net", "m"), ("الدفع", "payment", "")], rows, "فواتير المبيعات", "t")
    t2 = table([("رقم الفاتورة", "number", "b"), ("التاريخ", "date", "d"), ("اسم العميل والرقم الضريبي", "customer", "r"), ("كود الصنف", "code", ""), ("اسم الصنف", "name", "r"), ("المقاس", "size", ""), ("الفرز", "sorting", "s"),
                ("الكراتين", "boxes", "n"), ("الأمتار م²", "qty", "n"), ("السعر", "price", "m"), ("القيمة قبل الضريبة", "net", "m"), ("ض.ق.م 14%", "vat", "m"), ("الإجمالي شامل الضريبة", "total", "m"), ("المصدر", "source", "s")],
               items, "تفاصيل أصناف الفواتير", "ti", id_key=None)
    return ctx("fin_withdrawals", "حساب مسحوبات العملاء", "الفواتير الآجلة اللي العملاء سحبوها بالكراتين والأمتار والضريبة — وتفاصيل أصنافها", "#0F766E",
               [("إجمالي الفواتير الآجلة", f"{k['count']:,}", PRIMARY), ("الصافي شامل الضريبة", m(k["net"]), GREEN), ("الإجمالي قبل الضريبة", m(k["before_tax"]), "#0369A1"), ("إجمالي الأمتار م²", m(k["meters"]), PURPLE)],
               [t1, t2], banner=[REFRESH], search="بحث برقم الفاتورة / اسم العميل / الصنف…", dr=dr, view=True, view_export=True, tools=[XL, PR], export_title="مسحوبات العملاء",
               filters=[dict(name="scope", type="select", options=[("1", "الآجل فقط"), ("0", "كل الفواتير")], value="1" if scope else "0")], sumline=f"{k['count']:,} فاتورة — صافي {m(k['net'])} ج.م")


# =============================================================== الموردين والمشتريات
def _suppliers(key, title, sub, a, u):
    cat = a.get("cat", ""); rows = sup.suppliers_list(q=a.get("q", "").strip(), category=cat); st = sup.supplier_stats(); by = st["by"].get
    with db.session() as s: extra = {x.id: x for x in s.scalars(select(Supplier))} if cf.get_defs("supplier") else {}
    F = ("name", "tax_id", "reg_no", "category", "activity", "contact", "phone", "governorate", "opening")
    def data(r):
        out = {k: r[k] for k in F}; out["active"] = "1" if r["active"] else ""
        for f in cf_fields("supplier", extra.get(r["id"])) if extra else (): out[f["name"]] = f["value"]
        return out
    tb = table([("الكود", "code", ""), ("اسم المورد الرسمي", "name", "r"), ("الرقم الضريبي", "tax_id", ""), ("السجل التجاري", "reg_no", ""), ("التصنيف", "category", ""), ("النشاط", "activity", ""), ("مسؤول الاتصال", "contact", ""),
                ("الهاتف", "phone", ""), ("المحافظة", "governorate", ""), ("الرصيد علينا", "balance", "m"), ("الحالة", lambda r: "مفعّل" if r["active"] else "موقوف", "s")], rows, data=data)
    add_cf(tb, "supplier", Supplier, [r["id"] for r in rows])
    def form(i, t, row):
        L = [("name", "اسم المورد الرسمي"), ("tax_id", "الرقم الضريبي"), ("reg_no", "السجل التجاري"), ("category", "تصنيف التوريد"), ("activity", "النشاط"), ("contact", "مسؤول الاتصال"), ("phone", "الهاتف / الموبايل"), ("governorate", "المحافظة"), ("opening", "رصيد افتتاحي (علينا)")]
        fs = [dict(name=k, label=lb, required=k == "name", bind=k if row else "", type="select" if k == "category" else "signed" if k == "opening" else "text",
                   options=sup.CATEGORIES, value="0" if k == "opening" else "") for k, lb in L] + [dict(name="active", label="مفعّل", type="check", value=True, bind="active" if row else "")]
        for f in cf_fields("supplier"): fs.append(dict(f, bind=f["name"] if row else ""))
        return dict(id=i, title=t, action=i, fields=fs, row=row, wide=True, submit="💾 حفظ")
    md = [form("add", "بيانات المورد — إضافة", False), form("edit", "بيانات المورد — تعديل", True), import_modal(key)]
    tools = [modal("✏️ تعديل", "edit", row=True, need="اختار مورد الأول.")]
    if key == "sup_accounts":
        tools.append(modal("💵 دفعة لمورد", "paysup", "green", row=True, need="اختار مورد الأول."))
        md.append(dict(id="paysup", title="تسجيل دفعة لمورد", action="pay", row=True, rowtext="المورد: {name}", fields=[
            dict(name="amount", label="المبلغ", type="money", required=True, words=True), dict(name="date", label="التاريخ", type="date", value=str(dt.date.today())),
            dict(name="method", label="طريقة الدفع", type="select", options=["نقدي", "بنك", "شيك"]), dict(name="ref", label="مرجع"), dict(name="notes", label="ملاحظات")]))
    return ctx(key, title, sub, PURCH_COLOR, [("إجمالي الموردين", f"{st['total']:,}", PURCH_COLOR), ("الموردين المفعّلين", f"{st['active']:,}", GREEN), ("قطع غيار", f"{by('قطع غيار', 0):,}", RED),
                                              ("خامات ومواد أولية", f"{by('خام', 0):,}", AMBER), ("زيوت ومحروقات", f"{by('زيوت', 0):,}", "#0E7490"), ("تعبئة وتغليف", f"{by('تعبئة', 0):,}", "#0F766E")], [tb],
               banner=[modal("➕ إضافة مورد جديد", "add", "primary")], search="اكتب اسم المورد، الكود أو الرقم الضريبي…",
               filters=[dict(name="cat", label="التصنيف", type="select", options=[("", "الكل")] + [(c, c) for c in sup.CATEGORIES], value=cat)],
               tools=[btn("🔎 تصفية", "primary", js="submit")] + tools + import_btns(key) + [XL], modals=md, view=True, view_export=True, export_title="سجل الموردين")


def p_sup_register(a, u): return _suppliers("sup_register", "سجل الموردين الموحّد", "الدليل المركزي الشامل لجميع موردي المصنع (قطع غيار • خامات • زيوت • تعبئة • خدمات)", a, u)
def p_sup_accounts(a, u): return _suppliers("sup_accounts", "دليل وحسابات الموردين", "إدارة بيانات الموردين وأرقام التسجيل الضريبي وتصنيفات التوريد لمخازن الشركة", a, u)


def deal_rates():
    """form41.DEAL_RATES + الأنواع اللي المستخدم أضافها (purchase_deal_rates)."""
    out = dict(form41.DEAL_RATES)
    for pair in (sv.get_setting("purchase_deal_rates", "") or "").split("|"):
        if "=" in pair:
            nm, _, rt = pair.partition("=")
            try: out[nm.strip()] = float(rt)
            except ValueError: pass
    return out


def p_purchases(key):
    kind = PURCH_KEYS[key]
    def page(a, u):
        d1, d2, dr = rng(a, 0, True); rows = sup.purchases_list(d1=d1, d2=d2, kind=kind); st = sup.purchases_stats(d1=d1, d2=d2, kind=kind); rates = deal_rates()
        tb = table([("رقم الإذن", "number", "b"), ("رقم الفاتورة", "ref", ""), ("التاريخ", "date", "d"), ("المورد", "supplier", "r"), ("الرقم الضريبي", "supplier_tax", ""), ("المبلغ قبل الضريبة", "before_tax", "m"),
                    ("ض.ق.م 14%", "vat", "m"), ("الخصم أ.ت.ص", "wht", "m"), ("صافي المستحق", "total", "m"), ("الحالة", "status", "s")], rows, cls=lambda r: "canceled" if r["status"] == "ملغاة" else "",
                   acts=lambda r: [btn("👁 معاينة", "blue", href=url_for("page", key="purch_view", id=r["id"]), tip="معاينة إذن الإضافة")])
        return ctx(key, f"يومية مشتريات {KINDS[kind]}", "تسجيل ومتابعة فواتير المشتريات واحتساب ض.ق.م والخصم أ.ت.ص (نموذج 41)", PURCH_COLOR,
                   [("إجمالي الفواتير", f"{st['count']:,}", PURCH_COLOR), ("إجمالي المشتريات", m(st["base"]), GREEN), ("ض.ق.م المضافة", m(st["vat"]), "#0E7490"), ("الخصم والتحصيل (أ.ت.ص)", m(st["wht"]), RED), ("مشتريات اليوم", m(st["today"]), AMBER)],
                   [tb], banner=[modal("➕ إذن إضافة جديد", "purch", "primary")], dr=dr, view=True, view_export=True, export_title=f"مشتريات {kind}",
                   tools=[post("🚫 إلغاء فاتورة", "cancel", row=True, prompt="سبب الإلغاء:", need="اختار فاتورة الأول.")] + import_btns(key) + [XL], suppliers=[f"{x['name']}  — {x['code']}" for x in sup.suppliers_list(active_only=True)], rates=rates,
                   modals=[import_modal(key), dict(id="purch", title=f"إذن إضافة — {KINDS[kind]}", action="new", wide=True, purchase=True, submit="💾 حفظ الإذن", fields=[
                       dict(name="supplier", label="المورد", type="combo", list="suppliers", required=True, pick=True, ph="اختار المورد من القائمة أو اكتب اسم مورد جديد…"),
                       dict(name="serial", label="رقم الإذن", type="static", value="يتولّد تلقائيًا عند الحفظ (PU-تسلسلي)"), dict(name="ref", label="رقم الفاتورة", ph="رقم فاتورة المورد (اختياري)"),
                       dict(name="date", label="تاريخ الاستلام", type="date", value=str(dt.date.today())), dict(name="deal", label="طبيعة التعامل", type="combo", list="deals", value=next(iter(rates)))])])
    return page


def p_monthly(a, u):
    t = dt.date.today(); y = int(a.get("year") or t.year); mo = min(12, max(1, int(a.get("month") or t.month))); x = form41.monthly(y, mo)
    tb = table([("#", "n", ""), ("النوع", lambda r: KINDS.get(r["kind"], r["kind"]), ""), ("رقم الإذن", "number", ""), ("رقم الفاتورة", "invoice", ""), ("التاريخ", "date", "d"), ("المورد", "supplier", "r"), ("الرقم الضريبي", "tax_no", ""),
                ("المبلغ الأساسي", "base", "m"), ("ض.ق.م", "vat", "m"), ("الخصم أ.ت.ص", "wht", "m"), ("صافي المستحق", "net", "m")], x["rows"], id_key="n")
    return ctx("purch_monthly", "اليومية الشهرية للمشتريات", "كشف إجمالي وتفصيلي لحركات وفواتير المشتريات والضرائب والخصومات خلال الشهر", PURCH_COLOR,
               [("عدد الفواتير", f"{x['count']:,}", PURCH_COLOR), ("إجمالي المشتريات", m(x["base"]), GREEN), ("ض.ق.م المضافة", m(x["vat"]), "#0E7490"), ("صافي المستحق للموردين", m(x["net"]), RED)], [tb],
               tools=[btn("📊 استعراض اليومية", "primary", js="submit"), XL], view=True, view_export=True, export_title="اليومية الشهرية",
               filters=[dict(name="year", label="السنة", type="number", value=y, min=2020, max=2100), dict(name="month", label="الشهر", type="select", options=[(str(i), f"{i:02d} - {x}") for i, x in enumerate(MONTHS, 1)], value=str(mo))])


def _f41(a):
    t = dt.date.today(); return form41.report(int(a.get("year") or t.year), min(4, max(1, int(a.get("quarter") or (t.month - 1) // 3 + 1))))


def p_form41(a, u):
    x = _f41(a); q = a.get("quarter") or str((dt.date.today().month - 1) // 3 + 1)
    tb = table([("#", "n", ""), ("الرقم الضريبي للممول", "tax_no", ""), ("اسم الممول (المورد)", "supplier", "r"), ("رقم الفاتورة", "invoice", ""), ("تاريخ التعامل", "date", "d"), ("طبيعة التعامل", "deal_type", ""),
                ("القيمة الإجمالية للتعامل", "base", "m"), ("النسبة", lambda r: f"{r['rate']:g}%", ""), ("الضريبة المحصلة", "tax", "m")], x["rows"], id_key="n")
    return ctx("form41", "إقرار الخصم والتحصيل الربع سنوي (نموذج 41)", "تقرير مبالغ الخصم تحت حساب الضريبة المسددة للموردين لتقديمها لمصلحة الضرائب المصرية", "#991B1B",
               [("عدد العمليات الخاضعة للخصم", f"{x['count']:,}", "#991B1B"), ("إجمالي وعاء الخصم (القيمة الأساسية)", m(x["base"]), GREEN), ("إجمالي الضريبة المستقطعة (الواجب توريدها)", m(x["tax"]), AMBER)], [tb],
               banner=[btn("🖨 طباعة نموذج 41 المعتمد", "", href=url_for("fin_print_form41", year=x["year"], quarter=q), tab=True)], tools=[btn("⤓ استخراج نموذج 41", "primary", js="submit"), XL], view=True, view_export=True, export_title="نموذج 41",
               filters=[dict(name="year", label="السنة الضريبية", type="number", value=x["year"], min=2020, max=2100),
                        dict(name="quarter", label="الربع السنوي", type="select", options=[(str(i), lb[0]) for i, lb in enumerate(form41.QUARTERS, 1)], value=str(q))])


BUILD = {"account_tree": p_account_tree, "fin_cash_in": p_cash_in, "fin_cash_out": p_cash_out, "fin_routing": p_routing, "fin_approve": p_approve, "fin_audit": p_audit,
         "fin_ledger": p_ledger, "fin_trial": p_trial, "fin_income": p_income, "fin_balance": p_balance, "fin_assets": p_assets, "fin_journal": p_journal, "fin_cashbox": p_cashbox,
         "fin_checks": p_checks, "fin_bank": p_bank, "bank_deposits": p_bank_deposits, "fin_cust_balances": p_cust_balances, "fin_statement": p_statement, "fin_sup_statement": p_sup_statement,
         "fin_sales_account": p_sales_account, "fin_withdrawals": p_withdrawals, "fin_credit_cash": p_credit_cash, "sup_register": p_sup_register, "sup_accounts": p_sup_accounts,
         **{k: p_purchases(k) for k in PURCH_KEYS}, "purch_monthly": p_monthly, "form41": p_form41,
         "fin_journal_view": p_journal_view, "purch_view": p_purch_view}


# =============================================================== الحفظ والأفعال — (الصلاحيات، الدالة) — الصلاحيات هي نفسها اللي بتظهر الزرار
def _rid(f):
    v = str(f.get("rid") or "")
    if not v.isdigit(): raise ValueError("اختار سطر من الجدول الأول")
    return int(v)


def _lines(f):
    x = f.get("lines") or []
    if not isinstance(x, list): raise ValueError("البنود مش مظبوطة")
    return x


def _routing(f, clamp=True):
    out = []
    for l in _lines(f):
        a, x = num(l.get("amount")), num(l.get("discount")); main, sb = (l.get("main") or "").strip(), (l.get("sub") or "").strip()
        if not main and not sb and a == 0: continue
        out.append(dict(main=main, sub=sb, amount=a, discount=x, net=round(max(0.0, a - x), 2)))
    return out


def a_cash_in(f, u):
    amount = num(f.get("amount")); k = int(f.get("kind") or 0); day = pdate(f.get("date"), dt.date.today())
    if amount <= 0: raise ValueError("اكتب المبلغ")
    main, sb = (f.get("main") or "").strip(), (f.get("sub") or "").strip(); notes = (f.get("notes") or "").strip()
    if k != 3: main, sb = "حساب العملاء", ("عملاء تصدير" if k == 2 else "عملاء نقدي" if k == 1 else "عملاء أجل")
    routing = [dict(main=main, sub=sb, amount=amount, discount=0, net=amount)] if main else None
    if k == 3:
        if not main: raise ValueError("اختر التوجيه المحاسبي (ح رئيسي)")
        no = fin.add_cash("وارد", amount, notes or main, u.username, day, routing=routing, account=main)
    else:
        no = col.add_payment(find_customer(f.get("customer")).id, amount, u.username, day, "نقدي", (f.get("natid") or "").strip(), "", None, notes)
        with db.session() as s: pid = s.scalar(select(Payment.id).where(Payment.number == no))
        fin.save_routing("payment", pid, routing)
    return f"اتسجّل الوارد {no} ✓"


def a_voucher(f, u):
    payee = (f.get("payee") or "").strip()
    if not payee: raise ValueError("اكتب اسم المستفيد")
    lines = [dict(notes=(l.get("notes") or "").strip(), est_bayan=(l.get("est_bayan") or "").strip(), amount=round(num(l.get("amount")), 2), discount=round(num(l.get("discount")), 2),
                  net=round(num(l.get("amount")) - num(l.get("discount")), 2), main=(l.get("main") or "").strip(), sub=(l.get("sub") or "").strip()) for l in _lines(f) if num(l.get("amount")) > 0]
    if not lines: raise ValueError("أضف بند واحد على الأقل بمبلغ")
    net = round(sum(l["net"] for l in lines), 2)
    if net <= 0: raise ValueError("صافي السند لازم يكون أكبر من صفر")
    no = fin.add_expense(category=payee, amount=net, user_name=u.username, date=pdate(f.get("date"), dt.date.today()), method="نقدي", notes=payee,
                         account=next((l["main"] for l in lines if l["main"]), ""), routing=lines)
    return f"اتحفظ السند {no} — بانتظار الاعتماد قبل الطباعة والصرف من الخزنة."


def a_approve(f, u):
    i = _rid(f); r = next((x for x in fin.expenses_list() if x["id"] == i), None)
    if not r: raise ValueError("السند مش موجود")
    if r["approved"]: raise ValueError("السند معتمد بالفعل.")
    return f"اتعتمد السند {fin.approve_expense(i, u.username, True)} ✓"


def a_unapprove(f, u):
    i = _rid(f); r = next((x for x in fin.expenses_list() if x["id"] == i), None)
    if not r or not r["approved"]: raise ValueError("اختر سند معتمد.")
    fin.approve_expense(i, u.username, False); return "اتلغى الاعتماد."


def a_cash_move(direction):
    def run(f, u):
        rt = _routing(f); amt = round(sum(l["net"] for l in rt), 2) if rt else num(f.get("amount")); acc = f.get("account") or (rt and (rt[0]["sub"] or rt[0]["main"])) or ""
        return f"اتسجلت {fin.add_cash(direction, amt, f.get('reason'), u.username, pdate(f.get('date'), dt.date.today()), f.get('ref'), account=acc, routing=rt or None)} ✓"
    return run


def a_pay(f, u):
    c = find_customer(f.get("customer")); meth = f.get("method") or "نقدي"
    no = col.add_payment(c.id, num(f.get("amount")), u.username, pdate(f.get("date"), dt.date.today()), meth, f.get("ref"), "" if meth == "نقدي" else f.get("bank"),
                         pdate(f.get("due"), dt.date.today()) if meth == "شيك" else None, f.get("notes"))
    cf_save("payment", Payment, f, number=no); return dict(msg=f"اتسجّل التحصيل {no} ✓", open=url_for("fin_print_receipt", number=no), ask=f"اتسجّل التحصيل {no} ✓\nتطبع الإيصال دلوقتي؟")


def a_classes(f, u):
    known = {x["account"]: x for x in fin.accounts_with_class()}
    for k, v in f.items():
        nm = f.get("h_" + k)
        # المعدّل بس: غير كده أول «حفظ» كان هيثبّت كل التصنيف التلقائي كأنه تعديل يدوي
        if k.startswith("cls_") and nm in known and v != known[nm]["cls"]: fin.set_account_class(nm, "" if v == "غير مصنّف" else v)
    return "اتحفظ التصنيف ✓"


def a_supplier(edit):
    def run(f, u):
        x = {k: f.get(k, "") for k in ("name", "tax_id", "reg_no", "category", "activity", "contact", "phone", "governorate")}
        sid = sup.save_supplier(dict(x, opening=num(f.get("opening")), active=bool(f.get("active"))), _rid(f) if edit else None)
        cf_save("supplier", Supplier, f, id=sid); return "اتحفظ المورد ✓"
    return run


def a_purchase(kind):
    def run(f, u):
        name = (f.get("supplier") or "").strip()
        if not name: raise ValueError("اختار المورد من القائمة أو اكتب اسمه")
        lines = []
        for l in _lines(f):
            code, qty, cost = (l.get("code") or "").strip(), num(l.get("qty")), num(l.get("unit_cost"))
            if (not code or code == "0") and qty <= 0 and cost <= 0: continue
            lines.append(dict(code=code, name=(l.get("name") or "").strip(), qty=qty, unit_cost=cost))
        if not lines: raise ValueError("ضيف سطر واحد على الأقل")
        sl = sup.suppliers_list(); hit = [x for x in sl if f"{x['name']}  — {x['code']}" == name] or [x for x in sl if (x["name"] or "").strip() == name]
        sid = hit[0]["id"] if hit else sup.save_supplier(dict(name=name, category=kind if kind in sup.CATEGORIES else "خام"))
        deal = (f.get("deal") or "").strip(); wht = num(f.get("wht")); rates = deal_rates()
        no = sup.add_purchase(sid, lines, user_name=u.username, date=pdate(f.get("date"), dt.date.today()), ref=f.get("ref"), kind=kind, deal_type=deal, vat_rate=num(f.get("vat")), wht_rate=wht)
        if deal and rates.get(deal) != wht:                 # _remember_deal
            rates[deal] = wht; sv.set_settings({"purchase_deal_rates": "|".join(f"{k}={v:g}" for k, v in rates.items() if k not in form41.DEAL_RATES)})
        return f"تم حفظ إذن الإضافة رقم {no}"
    return run


def a_sub(f, u):
    i = _rid(f); main = next((x["id"] for x in fin.account_tree() if x["id"] == i or any(y["id"] == i for y in x["subs"])), None)
    if not main: raise ValueError("اختار الحساب الرئيسي")
    fin.add_account(f.get("name"), "sub", main); return "اتضاف الحساب ✓"


def a_toggle(f, u):
    i = _rid(f); on = {}
    for x in fin.account_tree(): on[x["id"]] = x["active"]; on.update({y["id"]: y["active"] for y in x["subs"]})
    fin.toggle_account(i, not on.get(i)); return "اتغيّرت الحالة ✓"


def ok(msg, fn): return lambda f, u: (fn(f, u), msg)[1]


APPROVE = ("expense_approve",)
# =============================================================== المحذوفات (كل البرنامج)
def p_trash(a, u):
    from sales import trash
    d1, d2, dr = rng(a, 0, True); done = a.get("done") == "1"; can = _has(u, "trash_restore"); s = trash.stats()
    rows = trash.rows(a.get("sec", ""), a.get("mode", ""), a.get("q", ""), d1, d2, restored=done)
    tb = table([("النوع", "kind", "b"), ("السجل", "title", "r"), ("القسم", "section", ""), ("العملية", "mode", ""), ("السبب", "reason", "r"), ("الموظف", "user", ""), ("التاريخ والوقت", "at_s", ""),
                ("رجع", "back", "") if done else ("ملاحظات", "note", "r")], rows, data=lambda r: dict(title=f"{r['kind']}: {r['title']}"))
    tools = [btn("👁 معاينة", js="trashView", row=True, need="اختار سجل من الجدول الأول")]
    if not done: tools.append(btn("♻ استرجاع", "primary", js="trashRestore") if can else btn("🔒 استرجاع", js="noPerm"))
    return ctx("trash", "المحذوفات", "أي حاجة اتمسحت أو اتلغت أو اتوقفت من أي قسم — مين وإمتى وليه — وترجع من هنا", "#475569",
               [("في المحذوفات دلوقتي", f"{s['total']:,}", INK), ("اتمسح", f"{s['مسح']:,}", RED), ("اتلغى / اتوقف", f"{s['إلغاء'] + s['إيقاف']:,}", AMBER), ("رجع قبل كده", f"{s['back']:,}", GREEN)], [tb],
               banner=[REFRESH], search="بحث بالاسم / الرقم / النوع / الموظف / السبب…", dr=dr, view=True, tools=tools + [XL], export_title="المحذوفات",
               filters=[dict(name="sec", type="select", options=[("", "كل الأقسام")] + [(x, x) for x in trash.sections()], value=a.get("sec", "")),
                        dict(name="mode", type="select", options=[("", "مسح وإلغاء وإيقاف")] + [(x, x) for x in trash.KINDS], value=a.get("mode", "")), dict(name="done", label="وريني اللي رجع", type="check", value=done)])


def a_trash_restore(j, u):
    from sales import trash
    ids = [int(x) for x in j.get("ids") or []]
    if not ids: raise ValueError("اختار سجل من الجدول الأول")
    ok, bad = trash.restore_many(ids, u.username)
    if not ok: raise ValueError("\n".join(bad[:10]))
    return "\n".join((ok if len(ok) == 1 else [f"رجع {len(ok)} سجل ✓"]) + bad[:10])


BUILD["trash"] = p_trash
ACTIONS = {
    ("trash", "restore"): (("trash_restore",), a_trash_restore),
    ("account_tree", "add_main"): (("cashbox",), ok("اتضاف الحساب ✓", lambda f, u: fin.add_account(f.get("name"), "main", None))),
    ("account_tree", "add_sub"): (("cashbox",), a_sub),
    ("account_tree", "rename"): (("cashbox",), ok("اتغيّر الاسم ✓", lambda f, u: fin.rename_account(_rid(f), f.get("name")))),
    ("account_tree", "toggle"): (("cashbox",), a_toggle),
    ("account_tree", "delete"): (("cashbox",), ok("اتحذف ✓", lambda f, u: fin.delete_account(_rid(f)))),
    ("fin_cash_in", "new"): (("collections", "cashbox"), a_cash_in),
    ("fin_cash_in", "account"): (("collections", "cashbox"), None),        # ➕ حساب رئيسي/فرعي من جوه الوارد
    ("fin_cash_out", "new"): (("expenses", "cashbox"), a_voucher),
    ("fin_cash_out", "approve"): (APPROVE, a_approve),
    ("fin_cash_out", "delete"): (APPROVE, ok("اتحذف — تقدر تسترجعه من «المحذوفات».", lambda f, u: fin.expense_soft_delete(_rid(f), f.get("reason"), u.username))),
    ("fin_cash_out", "restore"): (APPROVE, lambda f, u: f"اتسترجع السند {fin.expense_restore(_rid(f), u.username)} ✓"),
    ("fin_approve", "approve"): (APPROVE, a_approve), ("fin_approve", "unapprove"): (APPROVE, a_unapprove),
    ("fin_routing", "save_routing"): (("expenses",), ok("اتحفظ التوجيه ✓", lambda f, u: fin.save_routing("expense", _rid(f), _routing(f)))),
    ("fin_income", "classes"): (("reports",), a_classes), ("fin_balance", "classes"): (("reports",), a_classes),
    ("fin_assets", "new"): ((), lambda f, u: f"اتسجّل الأصل برقم {fin.add_asset(f.get('name'), num(f.get('cost')), int(num(f.get('life'))), pdate(f.get('date'), dt.date.today()), num(f.get('salvage')), f.get('category'), u.username, f.get('notes'))}"),
    ("fin_assets", "dispose"): ((), ok("اتستبعد الأصل ✓", lambda f, u: fin.dispose_asset(_rid(f), f.get("reason"), u.username))),
    ("fin_journal", "new"): ((), lambda f, u: f"اتسجّل القيد برقم {fin.add_journal_entry(f.get('description'), [dict(l, debit=num(l.get('debit')), credit=num(l.get('credit'))) for l in _lines(f)], u.username, pdate(f.get('date'), dt.date.today()))}"),
    ("fin_journal", "reverse"): (("cashbox", "expenses"), lambda f, u: f"اتعمل القيد العكسي برقم {fin.reverse_journal_entry(_rid(f), u.username)}"),
    ("fin_cashbox", "cash_in"): (("cashbox",), a_cash_move("وارد")), ("fin_cashbox", "cash_out"): (("cashbox",), a_cash_move("منصرف")),
    ("fin_checks", "cashed"): (("checks",), ok("اتحصّل ✓", lambda f, u: fin.set_check(_rid(f), "محصّل", u.username))),
    ("fin_checks", "bounced"): (("checks",), ok("اتعلّم مرتد — والمبلغ رجع على العميل.", lambda f, u: fin.set_check(_rid(f), "مرتد", u.username, f.get("reason")))),
    **{(k, "pay_new"): (("collections",), a_pay) for k in ("fin_checks", "fin_bank", "fin_credit_cash")},
    **{("bank_deposits", k): (("finance",), (lambda way: lambda f, u: f"اتسجّلت {fin.add_bank_deposit(f.get('bank'), num(f.get('amount')), u.username, pdate(f.get('date'), dt.date.today()), f.get('account_no'), f.get('ref'), f.get('notes'), direction=way)} ✓")(w))
       for k, w in (("deposit", "إيداع"), ("withdraw", "سحب"))},
    **{(k, x): ((), a_supplier(x == "edit")) for k in ("sup_register", "sup_accounts") for x in ("add", "edit")},
    ("sup_accounts", "pay"): ((), lambda f, u: f"اتسجّلت الدفعة {sup.pay_supplier(_rid(f), num(f.get('amount')), u.username, pdate(f.get('date'), dt.date.today()), f.get('method') or 'نقدي', f.get('ref'), f.get('notes'))} ✓"),
    **{(k, "new"): ((), a_purchase(v)) for k, v in PURCH_KEYS.items()},
    **{(k, "cancel"): ((), lambda f, u: f"اتلغت الفاتورة {sup.cancel_purchase(_rid(f), f.get('reason'), u.username)}") for k in PURCH_KEYS},
}


def a_inline_account(f, u):
    main = (f.get("main") or "").strip(); name = (f.get("name") or "").strip()
    if not name: raise ValueError("اكتب اسم الحساب")
    if f.get("sub"):
        tree = {x["name"]: x["id"] for x in fin.account_tree()}
        if not main: raise ValueError("اختر الحساب الرئيسي الأول.")
        fin.add_account(name, "sub", tree.get(main) or fin.add_account(main, "main", None))
    else: fin.add_account(name, "main", None)
    return dict(msg="اتضاف الحساب ✓", accounts=accounts_map())


ACTIONS[("fin_cash_in", "account")] = (("collections", "cashbox"), a_inline_account)

# =============================================================== الاستيراد والنماذج
_PAY_HEAD = ["التاريخ", "اسم العميل", "الرقم الضريبي", "المبلغ", "طريقة الدفع", "المرجع", "البنك", "التوجيه الحسابي", "ملاحظات"]
_PAY = (_PAY_HEAD, [["2026-12-19", "اسلام السيد حسن", "", 80000, "نقدي", "94695", "", "حساب العملاء", ""]], ("المبلغ واسم العميل إجباريين. لو العميل مش موجود بيتضاف تلقائياً.", "التاريخ بصيغة YYYY-MM-DD."), {})
_SUPT = (["اسم المورد", "الرقم الضريبي", "الكود", "السجل التجاري", "التصنيف", "النشاط", "المحافظة", "العنوان", "الهاتف", "مسؤول الاتصال", "رصيد افتتاحي", "الحالة"],
         [["المتحدة للتوريدات العمومية", "625800214", "208", "", "زيوت", "توريد زيوت ومحروقات", "القاهرة", "", "01000000000", "عمرو عاشور", 0, "نشط"]],
         ("اسم المورد إجباري. لو الرقم الضريبي (أو الاسم) موجود بيتحدّث، ولو جديد بيتضاف.", "التصنيف: خام / قطع غيار / زيوت / تعبئة / خدمات.", "الحالة: نشط أو معطل."),
         {"الحالة": ["نشط", "معطل"], "التصنيف": sup.CATEGORIES})
_PURT = (["اسم المورد", "الرقم الضريبي", "رقم فاتورة المورد", "التاريخ", "طبيعة التعامل", "المبلغ قبل الضريبة", "نسبة ض.ق.م", "نسبة الخصم", "ملاحظات"],
         [["المتحدة للتوريدات العمومية", "625800214", "6122", "2026-10-03", "زيوت ومحروقات", 8000, 14, 3, ""]],
         ("المبلغ قبل الضريبة إجباري. المورد بيتعرّف بالرقم الضريبي أو الاسم (لو مش موجود بيتضاف تلقائياً).",
          "طبيعة التعامل بتحدّد نسبة الخصم أ.ت.ص (نموذج 41) لو سبت «نسبة الخصم» فاضية: توريدات/مقاولات/نقل 1% · خدمات/زيوت/مطبوعات 3% · عمولة/مهن حرة 5%.",
          "التاريخ بصيغة YYYY-MM-DD. الفاتورة بتدخل «مسجلة» وبتظهر في نموذج 41 تلقائياً."), {"طبيعة التعامل": form41.DEAL_TYPES})
IMPORTS = {
    "fin_checks": ("وارد الشيكات", "import_checks", ("checks",), (["اسم العميل", "الرقم الضريبي", "رقم الشيك", "المبلغ", "البنك الساحب", "تاريخ الاستلام", "تاريخ الاستحقاق", "ملاحظات"],
                   [["حسين رمضان", "", "123456", 100000, "", "2026-12-19", "2026-06-17", ""]],
                   ("المبلغ واسم العميل إجباريين. لو العميل مش موجود بيتضاف تلقائياً.", "كل الشيكات بتدخل حالة «تحت التحصيل». التواريخ بصيغة YYYY-MM-DD."), {})),
    "fin_bank": ("المقبوضات البنكية", "import_bank", (), _PAY), "fin_credit_cash": ("وارد الصندوق - عملاء آجل", "import_collections", (), _PAY),
    "sup_register": ("سجل الموردين", "import_suppliers", (), _SUPT), "sup_accounts": ("سجل الموردين", "import_suppliers", (), _SUPT),
    **{k: (f"مشتريات {KINDS[v]}", PURCH_IMPORT[v], (), _PURT) for k, v in PURCH_KEYS.items()},
}
_PENDING = {}            # token → (المستخدم، الشاشة، مسار الملف، اسم الملف)


def _drop(token):
    x = _PENDING.pop(token, None)
    if x:
        try: os.remove(x[2])
        except OSError: pass


def _xlsx(wb, name):
    buf = io.BytesIO(); wb.save(buf); buf.seek(0)
    return send_file(buf, as_attachment=True, download_name=name, mimetype="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")


def _template(title, head, examples, notes, choices):
    """نفس import_dialog.save_template: البيانات + مثال + قوائم + تعليمات."""
    import openpyxl
    from openpyxl.styles import Font, PatternFill, Alignment
    from openpyxl.worksheet.datavalidation import DataValidation
    from openpyxl.utils import get_column_letter as L
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = "البيانات"; exs = wb.create_sheet("مثال")
    for sh, colr in ((ws, "0F766E"), (exs, "64748B")):
        sh.sheet_view.rightToLeft = True; sh.append(head)
        for i, c in enumerate(sh[1], 1): c.font = Font(bold=True, color="FFFFFF"); c.fill = PatternFill("solid", fgColor=colr); c.alignment = Alignment(horizontal="center"); sh.column_dimensions[L(i)].width = 22
    ws.freeze_panes = "A2"
    for r in examples:
        exs.append(r)
        for c in exs[exs.max_row]: c.fill = PatternFill("solid", fgColor="FFF7D6")
    if choices:
        ls = wb.create_sheet("قوائم"); ls.sheet_state = "hidden"
        for i, (nm, vals) in enumerate(choices.items(), 1):
            for j, v in enumerate([nm, *vals], 1): ls.cell(j, i, v)
            dv = DataValidation(type="list", formula1=f"='قوائم'!${L(i)}$2:${L(i)}${len(vals) + 1}", allow_blank=True); ws.add_data_validation(dv); T = L(head.index(nm) + 1); dv.add(f"{T}2:{T}5000")
    ins = wb.create_sheet("تعليمات"); ins.sheet_view.rightToLeft = True; ins.column_dimensions["A"].width = 110
    for x in [f"نموذج استيراد: {title}", "", "• اكتب البيانات في شيت «البيانات» من غير ما تغيّر أسماء الأعمدة.", "• شيت «مثال» فيه سطر يوضّح شكل البيانات (مش بيترفع).",
              "• الأرقام تتكتب عادي: 1,250.50 أو ١٢٥٠٫٥ أو «250 ج.م» — البرنامج بيفهمها.", "• الاستيراد محتاج صلاحية + باسورد المستخدم + باسورد الاستيراد، وبيتسجل باسمك ومن جهازك.",
              "• قبل الحفظ البرنامج هيوريك معاينة: كام جديد وكام هيتحدّث والسطور اللي فيها غلط."] + [f"• {x}" for x in notes]: ins.append([x])
    ins["A1"].font = Font(bold=True, size=14, color="0F766E")
    return _xlsx(wb, f"نموذج استيراد - {title}.xlsx")


# =============================================================== الطباعة — نفس HTML البرنامج المكتبي (بيانات المستخدم متعقّمة)
def company(): return sv.get_setting("company_name_ar") or "شركة سيراميكا فينيسيا (ش.م.م)"
def doc(title, body): return render_template("fin_print.html", title=title, body=body)


def voucher_html(number, x, lines):
    td = "padding:5px;border:1px solid #333"; tot = round(sum(l["amount"] for l in lines), 2); est = round(sum(l["discount"] for l in lines), 2); net = round(tot - est, 2)
    body = "".join(f"<tr><td style='{td}'>{e(l['notes'])}</td><td style='{td};text-align:center'>{l['amount']:,.0f}</td><td style='{td}'>{e(l.get('est_bayan', ''))}</td><td style='{td};text-align:center'>{l['discount']:,.0f}</td>"
                   f"<td style='{td}'>{e(l['main'] + (' ← ' + l['sub'] if l['sub'] else '')) if l['main'] else ''}</td><td style='{td};width:90px'>............</td></tr>" for l in lines)
    th = "".join(f"<th style='padding:6px;border:1px solid #333'>{h}</th>" for h in ("البيان", "المبلغ", "بيان الاستقطاعات", "قيمة الاستقطاع", "التوجيه المحاسبي", "التوقيع"))
    by = e(x["by"] or "............")
    return f"""<table width="100%" style="border:2px solid #111;border-collapse:collapse"><tr>
<td style="padding:10px;width:30%;border-left:1px solid #111">بتاريخ: {d(x['date'])}<br><br><b>اسم المستفيد:</b> {e(x['notes'] or x['category'])}</td>
<td style="padding:10px;text-align:center"><h2 style="margin:0">إذن صرف نقدية</h2><div style="font-size:15pt;letter-spacing:2px">{e(number)}</div></td>
<td style="padding:10px;width:30%;text-align:center;border-right:1px solid #111"><div style="font-size:26pt;color:#C00;font-weight:bold">V</div><b>Ceramica VENEZIA</b><br><span style="font-size:9pt">{e(company())}</span></td></tr></table>
<table width="100%" style="border-collapse:collapse;margin-top:10px"><tr style="background:#EEE">{th}</tr>{body}</table>
<table style="margin-top:10px;width:45%"><tr><td><b>اجمالي المبلغ المستحق</b></td><td style="text-align:left">{tot:,.0f}</td></tr><tr><td><b>اجمالي الاستقطاعات</b></td><td style="text-align:left">{est:,.0f}</td></tr>
<tr><td><b>صافي المبلغ المستحق</b></td><td style="text-align:left;font-weight:bold">{net:,.0f}</td></tr></table>
<p style="text-align:center;border-top:1px dashed #333;border-bottom:1px dashed #333;padding:6px;margin-top:10px"># {tafqeet(net, 'EGP')} #</p>
<table width="100%" style="margin-top:22px;text-align:center"><tr><td>طباعة الاذن بواسطة<br><br>{by}<br>{d(x['date'])}</td><td>توقيع المستلم<br><br>............</td><td>الإدارة<br><br>{by}</td></tr></table>"""


def receipt_html(r, bal, phone):
    cur = "دولار أمريكي" if r["currency"] == "USD" else "جنيه مصري"; ln = lambda a, b: f'<tr><td><b>{a} :</b> &nbsp;{b}</td></tr>'
    meth = r["method"] + (f" — رقم {r['ref']}" if r["ref"] else "") + (f" — {r['bank']}" if r["bank"] else "") + (f" — استحقاق {d(r['due'])}" if r["due"] else "")
    cancel = f'<div style="color:#B91C1C;font-weight:bold;text-align:center">— إيصال ملغي — {e(r["cancel"])}</div>' if r["status"] == "ملغي" else ""
    def card(lbl): return f"""<div style="border:1.5px solid #0B1B2B;padding:10px"><table width="100%"><tr><td width="16%" align="center"><img src="{url_for('static', filename='venezia_mark.png')}" height="46"></td>
<td align="center"><div style="font-size:15pt;font-weight:bold">{e(company())}</div><div style="font-size:9pt;color:#64748B">Ceramica Venezia Group</div></td><td width="30%" align="left" style="font-size:9pt">التاريخ: {d(r['date'])}<br>
<b style="color:{'#065F46' if lbl == 'أصل' else '#9A3412'};font-size:11pt">نسخة: {lbl}</b></td></tr></table><div class="bar" style="background:#065F46">إيصال استلام نقدية — رقم {e(r['number'])}</div><table class="g" width="100%">
{ln('استلمنا من السيد/السادة', e(r['customer']))}{ln('رقم التليفون', e(phone))}{ln('مبلغ وقدره', f"<b style='font-size:13pt'>{m(r['amount'])}</b> {cur}<br><span style='color:#475569;font-size:10pt'>{tafqeet(r['amount'], r['currency'])}</span>")}
{ln('وذلك عن', e(r['notes'] or '................................'))}{ln('طريقة الدفع', e(meth))}{ln('الرصيد بعد التحصيل', f'{m(bal)} {cur}')}</table>{cancel}
<table width="100%" style="margin-top:12px;font-size:10pt;text-align:center"><tr><td>المستلم: {e(r['by'])}<br><br>..............</td><td>المراجعة<br><br>..............</td><td>الاعتماد<br><br>..............</td></tr></table></div>"""
    return card("أصل") + '<div class="cut">✂ ──────────── يُقطع من هنا ──────────── ✂</div>' + card("صورة")


def cash_receipt_html(number, day, party, amount, desc):
    rw = lambda a, b: f'<div class="rw"><span>{a}</span><b>{b}</b></div>'
    def half(lbl): return f"""<div class="rc"><div class="hd"><div class="co">{e(sv.get_setting('company_name_ar', '') or 'الشركة')}</div><div class="ti">إيصال استلام نقدية</div><div class="lbl">{lbl}</div></div>
<div class="rw"><span>رقم الإيصال:</span><b>{e(number)}</b><span style="margin-right:30px">التاريخ:</span><b>{d(day)}</b></div>{rw('استلمنا من السيد /', e(party or '………………'))}<div class="rw amt"><span>مبلغًا وقدره:</span><b>{m(amount)} ج.م</b></div>
{rw('فقط لا غير:', tafqeet(amount, 'EGP'))}{rw('وذلك عن:', e(desc or '………………'))}<div class="sg"><div>المستلم</div><div>المحاسب</div><div>أمين الخزينة</div></div></div>"""
    return half("أصل") + half("صورة")


def form41_html(x):
    tax = sv.get_setting("company_tax_id") or sv.get_setting("tax_id") or "………………"
    rows = "".join(f"<tr><td>{r['n']}</td><td>{e(r['tax_no'])}</td><td class='r'>{e(r['supplier'])}</td><td>{e(r['invoice'])}</td><td>{d(r['date'])}</td><td class='r'>{e(r['deal_type'])}</td><td class='l'>{m(r['base'])}</td><td>{r['rate']:g}%</td><td class='l'>{m(r['tax'])}</td></tr>" for r in x["rows"])
    th = "".join(f"<th>{h}</th>" for h in ("م", "الرقم الضريبي للممول", "اسم الممول (المورد)", "رقم الفاتورة", "تاريخ التعامل", "طبيعة التعامل", "القيمة الإجمالية", "النسبة", "الضريبة المحصلة"))
    return f"""<div style="text-align:center"><div style="font-size:13pt;font-weight:bold">مصلحة الضرائب المصرية</div><div style="font-size:12pt;font-weight:bold;margin:3px 0 8px">كشف الخصم والتحصيل تحت حساب الضريبة (نموذج 41)</div></div>
<table width="100%" style="margin-bottom:8px;font-size:10pt"><tr><td><b>اسم الممول (الجهة المقدّمة):</b> {e(company())}</td><td style="text-align:left"><b>الرقم الضريبي:</b> {e(tax)}</td></tr>
<tr><td><b>عن الفترة:</b> {x['label']} {x['year']}</td><td style="text-align:left"><b>تاريخ الإعداد:</b> {dt.date.today()}</td></tr></table>
<table class="f41" width="100%"><tr>{th}</tr>{rows}<tr class="tot"><td colspan="6">الإجمالي</td><td class="l">{m(x['base'])}</td><td></td><td class="l">{m(x['tax'])}</td></tr></table>
<p style="text-align:center;border:1px dashed #333;padding:5px">إجمالي الضريبة المحصلة والواجب توريدها: # {tafqeet(x['tax'], 'EGP')} #</p>
<table width="100%" style="margin-top:30px;text-align:center;font-size:10pt"><tr><td>المحاسب المسؤول<br><br>………………</td><td>رئيس قسم الضرائب والمراجعة<br><br>………………</td><td>مدير المالية العام<br><br>………………</td></tr></table>"""


# =============================================================== التسجيل في التطبيق
def register(app, PAGES, user_fn, common_fn, key_group):
    global _user_fn
    _user_fn = user_fn

    def wrap(key, fn):
        def page(a):
            u = _u()
            if not can_open(u, key):
                return ctx(key, SCREENS[key][0], "", "#64748B", warn="🔒 مالكش صلاحية تفتح الشاشة دي — كلّم مدير النظام.")
            return fn(a, u)
        return page
    for k, fn in BUILD.items():
        PAGES[k] = wrap(k, fn); key_group[k] = "الإدارة" if k == "trash" else "الإدارة المالية والحسابات"

    @app.context_processor
    def _fin_nav():                                     # القايمة بتوري شاشات المالية المسموحة بس
        u = _u() if session.get("uid") else None
        return dict(fin_hidden=[k for k in SCREENS if not (u and can_open(u, k))])

    def guard(key, perms=()):
        u = _u()
        if not u: return None, (jsonify(ok=False, msg="سجّل الدخول الأول"), 401)
        if request.method == "POST" and request.headers.get("X-Fin") != "1": return None, (jsonify(ok=False, msg="طلب مش مسموح"), 403)
        if not can_open(u, key) or (perms and not _has(u, *perms)): return None, (jsonify(ok=False, msg="مالكش صلاحية تعمل العملية دي — كلّم مدير النظام."), 403)
        return u, None

    @app.route("/fin/<key>/<action>", methods=["POST"])
    def fin_action(key, action):
        spec = ACTIONS.get((key, action))
        if not spec: return jsonify(ok=False, msg="العملية مش معروفة"), 404
        u, err = guard(key, spec[0])
        if err: return err
        try: res = spec[1](request.get_json(force=True, silent=True) or {}, u)
        except (ValueError, TypeError) as x: return jsonify(ok=False, msg=str(x))
        except Exception as x:
            app.logger.exception("fin action %s/%s", key, action); return jsonify(ok=False, msg=f"حصل خطأ ومفيش حاجة اتحفظت: {str(x)[:160]}")
        return jsonify(ok=True, **(res if isinstance(res, dict) else dict(msg=res)))

    @app.route("/fin-api/trash/<int:tid>")
    def trash_preview(tid):
        from sales import trash
        u, err = guard("trash")
        if err: return err
        try: t, f, l = trash.preview(tid)
        except ValueError as x: return jsonify(ok=False, msg=str(x)), 404
        return jsonify(ok=True, title=t, fields=f, lines=l)

    @app.route("/fin-api/words")
    def fin_words():
        if not _u(): return jsonify(text=""), 401
        try: x = num(request.args.get("x"))
        except ValueError: x = 0
        return jsonify(text=tafqeet(x, "USD" if request.args.get("usd") == "1" else "EGP"))

    @app.route("/fin-api/customer")
    def fin_customer():
        u = _u()
        if not _has(u, "collections", "reports", "cashbox"): return jsonify(text=""), 403
        try: c = find_customer(request.args.get("q"))
        except ValueError: return jsonify(text="—", usd=False)
        ci = sv.customer_balance(c.id); usd = c.kind == "export"; cur = "$" if usd else "ج.م"; b = ci["balance"]
        return jsonify(usd=usd, phone=c.phone or "", text=(f"عليه {m(b)} {cur}" if b >= 0 else f"ليه رصيد دائن {m(abs(b))} {cur}") + (f"   (حد الائتمان {m(ci['limit'])})" if ci["limit"] else ""))

    @app.route("/fin-api/items/<key>")
    def fin_items(key):
        if key not in PURCH_KEYS or not can_open(_u(), key): return jsonify(items=[]), 403
        k = sup._item_kind(PURCH_KEYS[key])
        with db.session() as s:
            st = select(Item.code, Item.name).where(Item.active == True)  # noqa
            if k: st = st.where(Item.kind == k)
            return jsonify(items=[dict(code=c, label=f"{c} — {nm}") for c, nm in s.execute(st.order_by(Item.code))])

    @app.route("/fin-api/depreciation")
    def fin_dep():
        if not _u(): return jsonify(text=""), 401
        try: x = fin.asset_depreciation(num(request.args.get("cost")), num(request.args.get("salvage")), max(1, int(num(request.args.get("life")))), pdate(request.args.get("date"), dt.date.today()))
        except ValueError: return jsonify(text="")
        return jsonify(text=f"الإهلاك الشهري ≈ {m(x['monthly'])}   |   السنوي ≈ {m(x['monthly'] * 12)}")

    @app.route("/fin-api/export", methods=["POST"])
    def fin_export():
        """تصدير الجدول زي ما هو ظاهر (بعد البحث والتصفية) — table_tools.export_view."""
        b = request.get_json(force=True, silent=True) or {}; u, err = guard(b.get("key") if b.get("key") in SCREENS else "fin_ledger")
        if err: return err
        if ig.preview_export_password_set() and not ig.check_preview_export(str(b.get("pw") or "")):
            return jsonify(ok=False, need_pw=True, msg="الباسورد غلط." if b.get("pw") else "اكتب باسورد المعاينة والتصدير:"), 403
        import openpyxl
        from openpyxl.styles import Font, PatternFill, Alignment
        from openpyxl.utils import get_column_letter as L
        def val(v):
            t = str(v or "").replace(",", "").strip()
            if not (t.replace(".", "", 1).lstrip("-").isdigit() and t.isascii()): return v
            return v if (len(t) > 1 and t[0] == "0" and "." not in t) or len(t) > 15 else float(t)       # كود بيبدأ بصفر يفضل نص
        title = str(b.get("title") or "تصدير"); wb = openpyxl.Workbook(); ws = wb.active; ws.title = "".join(c for c in title if c not in '[]:*?/\\')[:31] or "تصدير"; ws.sheet_view.rightToLeft = True
        for r, row in enumerate([b.get("heads") or [], *(b.get("rows") or [])], 1):
            for c, v in enumerate(row, 1):
                x = ws.cell(r, c); v = val(v) if r > 1 else v; x.value = v
                if isinstance(v, str): x.data_type = "s"                       # نص يبدأ بـ «=» مايتحوّلش معادلة
                elif isinstance(v, float): x.number_format = "#,##0.00"
                if r == 1: x.font = Font(bold=True, color="FFFFFF"); x.fill = PatternFill("solid", fgColor="7A1026"); x.alignment = Alignment(horizontal="center")
        for c, h in enumerate(b.get("heads") or [], 1):
            ws.column_dimensions[L(c)].width = min(50, max(10, max([len(str(h))] + [len(str(r[c - 1] or "")) for r in (b.get("rows") or [])[:500] if len(r) >= c]) + 3))
        ws.freeze_panes = "A2"; return _xlsx(wb, f"{title}_{dt.datetime.now():%Y-%m-%d_%H%M}.xlsx")

    @app.route("/fin-api/template/<key>")
    def fin_template(key):
        if key not in IMPORTS or not can_open(_u(), key): return redirect(url_for("home"))
        t = IMPORTS[key]; return _template(t[0], *t[3])

    @app.route("/fin-api/import/<key>", methods=["POST"])
    def fin_import(key):
        """صلاحية ← باسوردين ← معاينة ← حفظ ← سجل — import_dialog.run."""
        from sales import finance_import as fi, table_reader as tr
        if key not in IMPORTS: return jsonify(ok=False, msg="الاستيراد مش متاح هنا"), 404
        page, fname, perms, _t = IMPORTS[key]; u, err = guard(key, perms)
        if err: return err
        good, why = ig.can_import(u)
        if not good: return jsonify(ok=False, msg=why)
        fn = getattr(fi, fname); token = request.form.get("token")
        if token:                                          # تأكيد بعد المعاينة
            x = _PENDING.get(token)
            if not x or x[0] != u.id or x[1] != key: return jsonify(ok=False, msg="المعاينة انتهت — ارفع الملف تاني.")
            try:
                if request.form.get("cancel"): ig.log(u.username, page, x[3], result="إلغاء", note="اتلغى بعد المعاينة"); return jsonify(ok=True, msg="")
                r = fn(x[2], True)
            except Exception as ex:
                ig.log(u.username, page, x[3], result="خطأ", note=str(ex)); return jsonify(ok=False, msg=f"حصل خطأ أثناء الحفظ ومفيش حاجة اتغيرت: {str(ex)[:160]}")
            finally: _drop(token)
            ig.log(u.username, page, x[3], r["new"], r["updated"], "تم", f"{len(r['errors'])} سطر اتجاهل")
            return jsonify(ok=True, msg=f"تم الاستيراد ✓ — جديد: {r['new']:,} — اتحدّث: {r['updated']:,}")
        good, why = ig.verify(u, request.form.get("user_pw", ""), request.form.get("import_pw", ""), page)
        if not good: return jsonify(ok=False, msg=why)
        f = request.files.get("file")
        if not f or not f.filename: return jsonify(ok=False, msg="اختار ملف Excel الأول.")
        fd, path = tempfile.mkstemp(suffix=os.path.splitext(f.filename)[1].lower() or ".xlsx"); os.close(fd); f.save(path)
        try:
            if tr.is_encrypted(path):
                try: new = tr.decrypt_to_temp(path, request.form.get("file_pw") or "VelvetSweatshop")
                except ValueError: os.remove(path); return jsonify(ok=False, msg="الملف متقفل بباسورد — اكتب باسورد فتح الملف الصح.")
                os.remove(path); path = new
            r = fn(path, False)
        except Exception as ex:
            ig.log(u.username, page, f.filename, result="خطأ", note=str(ex))
            if os.path.exists(path): os.remove(path)
            return jsonify(ok=False, msg=f"الملف فيه مشكلة ومقدرتش أقراه: {str(ex)[:160]}")
        for t in [t for t, x in _PENDING.items() if x[0] == u.id]: _drop(t)
        token = uuid.uuid4().hex; _PENDING[token] = (u.id, key, path, f.filename)
        return jsonify(ok=True, preview=dict(token=token, page=page, new=r["new"], updated=r["updated"], errors=r["errors"][:300], n_err=len(r["errors"]), rows=[[str(c) for c in x if c] for x in r["preview"][:500]]))

    def deny(): return doc("غير مسموح", "<h3 style='text-align:center;color:#B91C1C'>مالكش صلاحية تطبع المستند ده.</h3>"), 403
    def missing(t): return doc("مش موجود", f"<h3 style='text-align:center;color:#B91C1C'>{e(t)}</h3>"), 404

    @app.route("/fin-print/voucher/<number>")
    def fin_print_voucher(number):
        if not can_open(_u(), "fin_cash_out"): return deny()
        x = next((r for r in fin.expenses_list(q=number) if r["number"] == number), None)
        if not x: return missing("السند مش موجود.")
        if not x["approved"]: return missing("السند لسه مش معتمد — لازم يتعمد الأول قبل الطباعة والصرف من الخزنة.")
        fin.expense_mark_printed(x["id"]); return doc(f"إذن صرف {number}", voucher_html(number, x, fin.routing_for("expense", x["id"])))

    @app.route("/fin-print/receipt/<number>")
    def fin_print_receipt(number):
        if not _has(_u(), "collections", "collections_cancel", "reports", "cashbox", "checks"): return deny()
        r = next((x for x in col.payments_list(q=number) if x["number"] == number), None)
        if not r: return missing("الإيصال مش موجود.")
        with db.session() as s: c = s.get(Customer, r["customer_id"]); phone = c.phone if c else ""
        return doc(f"إيصال {number}", receipt_html(r, sv.customer_balance(r["customer_id"])["balance"], phone))

    @app.route("/fin-print/cash/<number>")
    def fin_print_cash(number):
        """إيصال احترافي (أصل + صورة) لحركة وارد: تحصيل عميل أو إضافة كاش."""
        from sales.models import CashMove
        if not _has(_u(), "collections", "reports", "cashbox"): return deny()
        with db.session() as s:
            p = s.scalar(select(Payment).where(Payment.number == number, Payment.status == "مسجل")); c = s.scalar(select(CashMove).where(CashMove.number == number, CashMove.status == "مسجل", CashMove.direction == "وارد"))
            if p: body = cash_receipt_html(p.number, p.date, p.customer.name, p.amount, p.notes or f"تحصيل {p.method}")
            elif c: body = cash_receipt_html(c.number, c.date, c.reason, c.amount, c.reason)
            else: return missing("الإيصال بيتطبع لحركة وارد (إيراد) بس.")
        return doc(f"إيصال {number}", body)

    @app.route("/fin-print/form41")
    def fin_print_form41():
        if not can_open(_u(), "form41"): return deny()
        x = _f41(request.args)
        return doc("نموذج 41 — الخصم والتحصيل من المنبع", form41_html(x)) if x["rows"] else missing("مفيش عمليات في الربع ده.")
