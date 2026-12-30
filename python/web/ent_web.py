# -*- coding: utf-8 -*-
"""الويب: الاستحقاقات (8 تابات) + تحليل التسكين (12 تاب) + ورديات الموظفين (4 تابات) — نفس أعمدة ومعادلات البرنامج (sales/hr.py + sales/hr_docs.py)."""
import datetime as dt, html, io, os, re, tempfile
from urllib.parse import urlencode
from flask import request, send_file, redirect, url_for
from sales import hr, db, hr_docs as HD, records as R, finance_import as fi
from sales.models import Employee
from sqlalchemy import select
import fin_web as F
from fin_web import table, ctx, btn, post, modal, m, num, pdate, rng, PR, XL, REFRESH
from pay_web import MONTHS, ALL, _boss

SCR = {"hr_entitlements": ("الاستحقاقات", ("settings",)), "hr_tasqeen": ("تحليل التسكين (داش بورد)", ("hr", "reports", "settings")), "hr_shifts": ("ورديات الموظفين", ("hr", "settings"))}
SAL, HRP = ("settings",), ("hr", "settings")
WINE, GOLD, TEAL, INK, GREEN, AMBER, RED, VIO = "#7A1026", "#D4A017", "#0E7490", "#0F172A", "#059669", "#D97706", "#DC2626", "#7C3AED"
SECRET = "🔒 الاستحقاقات سرّية — للمدير فقط."
ENT = [("sal", "مرتبات واستحقاقات العاملين"), ("permits", "تصاريح تعديل المرتب"), ("income", "إجمالي الدخل"), ("tax", "حساب الضرائب"), ("rcpt", "إيصالات الخزنة"), ("gov", "شهادة مرتب حكومية"), ("bank", "جواب البنك"), ("hours", "حساب ساعات العمل")]
TAXCOLS = [("tax_salary", "ضريبة المرتب"), ("tax_tamayoz", "ضريبة التميز"), ("tax_t2", "ضريبة تميز 2"), ("tax_t20", "ضريبة تميز 20"), ("tax_t3", "ضريبة تميز 3"), ("tax_final", "الضريبة الشهرية")]
DERIVED = {"tk_shamel", "ex_shamel"} | {f"{x}_{p}{i}" for x in ("tk", "ex") for p in "vtn" for i in (1, 2, 3)}      # زي IncomeDetailWidget.DERIVED_KEYS
SUMS = [("net", "صافي الدخل"), ("gross", "الإجمالي"), ("tamayoz", "علاوة التميز"), ("tamayoz3", "تميز 3"), ("other_rcpt", "إيصالات خارجية")]
SIGS = ["رئيس مجلس الإدارة — مهندس / فاروق مصطفى محمد", "المدير العام وعضو مجلس الإدارة المنتدب — الأستاذ / ياسر فاروق مصطفى محمد"]


def _fac(a, k="fac"): return a.get(k) if a.get(k) in hr.factories() else "all"
def _facf(fac, name="fac"): return dict(name=name, label="المصنع", type="select", options=[ALL] + hr.factories(), value=ALL if fac == "all" else fac)
def _nav(key, tabs, cur): return [[(t, f"/p/{key}?tab={k}", k == cur) for k, t in tabs]]
def _tab(a, tabs): return a.get("tab") if a.get("tab") in dict(tabs) else tabs[0][0]
def _emp(code):
    with db.session() as s: return s.scalar(select(Employee.id).where(Employee.code == (code or "").strip()))
def _qs(f): return f.get("qs") or {}
def _scope(f): fac = _fac(_qs(f)); return None if fac == "all" else fac
def _ids(f): return [int(i) for i in f.get("ids") or [] if str(i).isdigit()]
def _x(v): return html.escape(str(v)) if isinstance(v, str) else v


def _money(v): return f"{v:,.2f}" if v else ""


# =============================================================== الاستحقاقات
def p_ent(a, u):
    if not u.is_admin: return ctx("hr_entitlements", "الاستحقاقات (سرّي)", "", WINE, warn=SECRET)
    t = _tab(a, ENT); x = dict(sal=t_sal, permits=t_permits, income=t_income, tax=t_tax, rcpt=t_rcpt, gov=t_gov, bank=t_bank, hours=t_hours)[t](a, u)
    al = hr.salary_alerts(); items = hr.pay_all_items()
    k = dict(warn=f"🔔 تنبيه: اتعدّل المرتب لـ {len(al)} موظف: " + "، ".join(f"{r['name']}({r['code']})" for r in al[:6]) + (" …" if len(al) > 6 else "") if al else "", navs=_nav("hr_entitlements", ENT, t), hidden=dict(tab=t))
    k.update(x); mods = list(k.pop("modals", [])) + _pay_modals(items)
    return ctx("hr_entitlements", "الاستحقاقات (سرّي)", "إجمالي مرتبات واستحقاقات العاملين — الإجمالي = " + " + ".join(i["label"] for i in items if i["in_total"]), WINE, k.pop("kpis", ()), k.pop("tables", ()), modals=mods,
               banner=[modal("✏ تعديل أسامي البنود", "labels"), modal("⤓ استيراد إجمالي الدخل (Excel)", "imp_sal"), modal("⤓ استيراد التميز (Excel)", "imp_tmz"), REFRESH], export_title=dict(ENT)[t], **k)


def _imp_modal(mid, title, key, hint="", extra=()):
    d = F.import_modal(key); d.update(id=mid, title=title, fields=d["fields"][:1] + list(extra) + d["fields"][1:])
    if hint: d["hint"] = hint
    return d


CNT = [("11", "في الإجمالي + إجمالي الدخل"), ("10", "في الإجمالي بس"), ("01", "إجمالي الدخل بس (مش داخل في الإجمالي)"), ("00", "ولا واحد")]


def _pay_modals(items):
    cur = hr.pay_labels(); f = [dict(name="fx_" + k, label=f"{d} (ثابت — الاسم بس)", value=cur[k], ph=d) for k, d in hr.PAY_FIXED] + [dict(label="البنود الثابتة", type="static", value="دايماً داخلة في الإجمالي")]
    for i, it in enumerate(hr.pay_managed_items() + [dict(key="", label="", in_total=True, income=True)] * 3):
        f += [dict(name=f"l{i}", label=f"بند {i + 1}" if it["key"] else "➕ بند جديد", value=it["label"], ph="اسم البند (مثلاً: العلاوة السنوية 2027)"), dict(name=f"t{i}", label="يتحسب فين", type="select", options=CNT, value=f"{int(bool(it['in_total']))}{int(bool(it.get('income', True)))}")]
        f.append(dict(name=f"k{i}", type="hidden", label="", value=it["key"]))
    return [dict(id="labels", title="تعديل أسامي بنود الاستحقاقات", action="labels", wide=True, submit="💾 حفظ", fields=[x for x in f if x.get("type") != "hidden"] + [x for x in f if x.get("type") == "hidden"],
                 hint="الشامل / الأداء / الأرباح ثابتة مابتتحذفش — سيب الخانة فاضية ترجع للاسم الافتراضي. لحذف بند: امسح اسمه. «+ إجمالي الدخل» = يتعمله عمود مقابل في تاب إجمالي الدخل."),
            _imp_modal("imp_sal", "استيراد إجمالي الدخل — تحديث مرتب الموظفين", "hr_ent_income"), _imp_modal("imp_tmz", "استيراد التميز", "hr_ent_tamayoz")]


def t_sal(a, u):
    fac = _fac(a); items = hr.pay_all_items(); rows = hr.entitlements(a.get("q", ""), fac); n0 = lambda v: f"{float(v or 0):,.0f}"
    tb = table([("الكود", "code", "b"), ("اسم الموظف", "name", "r"), ("القسم", "sub", "")] + [(it["label"] + ("" if it["in_total"] else " *"), (lambda k: lambda r: n0(r["vals"].get(k)))(it["key"]), "") for it in items]
               + [("الإجمالي", lambda r: n0(r["total"]), "b"), ("الشهري", lambda r: n0(r["shahri"]), "")], rows)
    return dict(kpis=[("عدد الموظفين", f"{len(rows):,}", WINE), ("إجمالي المرتبات", m(sum(r["total"] for r in rows)), GOLD), ("إجمالي الشهري", m(sum(r["shahri"] or 0 for r in rows)), TEAL)], tables=[tb], search="كود أو اسم الموظف…", filters=[_facf(fac)], view=True, tools=[PR, XL], foot="* بند مش داخل في الإجمالي")


def t_permits(a, u):
    rows = hr.salary_permits("pending")
    tb = table([("الكود", "code", "b"), ("اسم الموظف", "name", "r"), ("طالب التعديل", "by", ""), ("السبب", "reason", "r"), ("الحالة", "status", "")], rows, acts=lambda r: [post("✅ اعتماد", "permit_ok", "green", confirm=f"اعتماد تصريح تعديل مرتب {r['name']}؟")])
    return dict(tables=[tb], view=True, tools=[XL], hint="طلبات تعديل المرتب من مُدخلي البيانات — اعتمدها عشان يقدروا يعدّلوا.")


def _nids(rows):
    out = {}; c = [r["id"] for r in rows]
    with db.session() as s:
        for i in range(0, len(c), 900): out.update(dict(s.execute(select(Employee.id, Employee.national_id).where(Employee.id.in_(c[i:i + 900]))).all()))
    return out


def t_income(a, u):
    fac = _fac(a); rows, flds = hr.income_rows(a.get("q", ""), fac); nid = _nids(rows); cfg = hr.derived_config()
    for r in rows:
        nd = nid.get(r["id"]) or ""; b, g, age = HD._parse_egy_nid(nd)
        r.update(_gender=g or "—", _age=age if age is not None else "—", _birth=b.strftime("%Y-%m-%d") if b else "—", _w=hr.name_word_count(r["name"]), _nd=len(str(nd)) if nd else 0)
    fixed = [("كود", "code", "b"), ("اسم الموظف", "name", "r"), ("القسم", "dept", ""), ("تاريخ التعيين", "hire", ""), ("الوظيفة", "job", "")]
    tb = table(fixed + [(f["label"], (lambda k: lambda r: _money(r.get(k)))(f["key"]), "e") for f in flds] + [("النوع", "_gender", ""), ("السن", "_age", ""), ("تاريخ الميلاد", "_birth", ""), ("عدد كلمات الاسم", "_w", ""), ("عدد أرقام ق.م", "_nd", "")],
               rows, data=lambda r: dict(print=f"/hr-doc/payslip?id={r['id']}", name=r["name"]))
    tb["edit"] = dict(action="cell", cols={len(fixed) + i: f["key"] for i, f in enumerate(flds)}); opt = [(f["key"], f["label"]) for f in flds]
    cf = [dict(name="base", label="عدد الساعات الأساسية", type="money", value=cfg["base_hours"])] + [dict(name=f"{p}{i}", label=f"معامل {t} الوردية {i + 1}", type="money", value=v) for p, t, key in (("tk", "تكليف", "tk_mult"), ("ex", "إضافي", "ex_mult")) for i, v in enumerate(cfg[key])] + [dict(name="tax", label="نسبة ضريبة الورديات %", type="money", value=round(cfg["shift_tax"] * 100, 4))]
    return dict(tables=[tb], search="كود أو اسم الموظف…", filters=[_facf(fac)], view=True, foot=f"عدد الموظفين: {len(rows)}   •   عدد البنود: {len(flds)}   •   الخضراء قابلة للتعديل  •  النوع/السن/العدّ والورديات محسوبة بالمعادلات",
                hint="الخانات الخضراء قابلة للتعديل (دوبل كليك). ورديات التكليف/الإضافي والنوع/السن محسوبة بالمعادلات — «احسب المعادلات» بيحدّثها. علّم على الموظفين واستعمل «⬇ ملء للمحددين» عشان تكتب نفس الرقم أو ترجّع المعادلة لمجموعة.",
                tools=[post("🧮 احسب المعادلات", "derive", "green"), modal("⚙ المعاملات", "coef"), modal("⬇ ملء للمحددين", "fill", "blue"), modal("✏ تسمية عمود", "rencol"), modal("➕ إيصال خارجي", "addcol"), btn("🖨 طباعة إيصال", "", js="printRow", row=True, need="اختار موظف من الجدول الأول."),
                       modal("📊 إحصائيات", "stats"), btn("📄 قالب", "", href="/hr-doc/income_template"), modal("⤓ استيراد", "imp_full", "excel"), XL],
                modals=[dict(id="coef", title="معاملات الورديات", action="coef", fields=cf + [dict(name="run", label="واحسب المعادلات لكل الموظفين بعد الحفظ", type="check")], hint="قيمة الوردية = المعامل × الشامل ÷ عدد الساعات  •  الضريبة = القيمة × النسبة  •  الصافي = القيمة − الضريبة"),
                        dict(id="fill", title="ملء للموظفين المحددين", action="fill", fields=[dict(name="col", label="العمود", type="select", options=opt), dict(name="mode", label="الطريقة", type="select", options=[("value", "نفس الرقم لكل المحددين"), ("formula", "بالمعادلة (حسب كل موظف)")]), dict(name="v", label="الرقم", type="signed")],
                             hint="«بالمعادلة» بترجّع الخانات اللي اتعدّلت بإيدك تتحسب تاني — وبتشتغل على أعمدة ورديات التكليف/الإضافي."),
                        dict(id="rencol", title="إعادة تسمية العمود", action="rencol", fields=[dict(name="col", label="العمود", type="select", options=opt), dict(name="name", label="الاسم الجديد", required=True)]),
                        dict(id="addcol", title="إضافة عمود إيصال خارجي", action="addcol", fields=[dict(name="name", label="اسم العمود الجديد (نوع الإيصال)", required=True)]), _stats(rows, opt),
                        _imp_modal("imp_full", "استيراد إجمالي الدخل (مفردات الدخل)", "hr_ent_full", "بعد الاستيراد بتتحسب الضريبة والمعادلات لوحدها.", [dict(name="mode", label="نوع التحديث", type="select", options=[("partial", "جزئي — الخانة الفاضية تتساب زي ما هي"), ("full", "كلي — الخانة الفاضية تتصفّر (الشيت هو المصدر الكامل)")])])])


def _stats(rows, cols):
    """📊 إحصائيات: المجموع والعدد والمتوسط والأعلى والأقل لكل عمود رقمي."""
    out = []
    for k, l in cols:
        v = [r.get(k) or 0 for r in rows if r.get(k)]
        if v: out.append(dict(l=l, s=sum(v), n=len(v), a=sum(v) / len(v), x=max(v), i=min(v)))
    return dict(id="stats", title="📊 إحصائيات الأعمدة", wide=True, table=table([("العمود", "l", "r"), ("المجموع", "s", "m"), ("عدد", "n", ""), ("المتوسط", "a", "m"), ("الأعلى", "x", "m"), ("الأقل", "i", "m")], out, tid="tst", id_key=None))


def t_tax(a, u):
    c = hr.tax_config(); fac = _fac(a); rows, _f = hr.income_rows(a.get("q", ""), fac)
    for r in rows: r["_tx"] = sum((r.get(k, 0) or 0) for k in c["taxable_keys"]) - (r.get(c["insurance_key"], 0) or 0); r["_an"] = r["_tx"] * 12 - c["exemption"]
    tb = table([("الكود", "code", "b"), ("اسم الموظف", "name", "r"), ("القسم", "dept", ""), ("الصافي الضريبي/شهر", "_tx", "m"), ("الوعاء السنوي", "_an", "m")] + [(l, (lambda k: lambda r: _money(r.get(k)))(k), "b" if k == "tax_final" else "e") for k, l in TAXCOLS], rows)
    tb["edit"] = dict(action="taxcell", cols={5 + i: k for i, (k, _l) in enumerate(TAXCOLS[:-1])}); scope = "كل الموظفين" if fac == "all" else f"مصنع {fac}"; f = [dict(name="exm", label="الإعفاء السنوي", type="money", value=c["exemption"]), dict(name="top", label="نسبة ما فوق آخر شريحة %", type="money", value=round(c["top_rate"] * 100, 4))]
    for i in range(len(c["brackets"]) + 2):
        b = c["brackets"][i] if i < len(c["brackets"]) else ["", None]
        f += [dict(name=f"u{i}", label=f"شريحة {i + 1} — الحد الأعلى السنوي", value=f"{b[0]:g}" if b[1] is not None else ""), dict(name=f"r{i}", label=f"شريحة {i + 1} — النسبة %", value=f"{round(b[1] * 100, 4):g}" if b[1] is not None else "")]
    return dict(tables=[tb], search="كود أو اسم الموظف…", filters=[_facf(fac)], view=True, foot=f"عدد الموظفين: {len(rows)}   •   إجمالي الضريبة الشهرية: {sum(r.get('tax_final') or 0 for r in rows):,.2f}   •   الأعمدة الخضراء قابلة للتعديل بإيدك",
                hint="الضريبة بتتحسب بالمعادلة على (شامل+أداء+تميز+تميز2/20/3 − تأمينات الموظف)، وبتتوزّع على الأعمدة. الأعمدة الخضراء تقدر تعدّلها بالدوبل كليك.",
                tools=[modal("⚖ تعديل المعادلة", "eq"), post("🧮 احسب الضريبة لكل الموظفين", "taxall", "green"), modal("📊 إحصائيات", "stats"),
                       post("✅ طبّق على المرتبات", "taxapply", "primary", confirm=f"هيتم استبدال الضريبة والصافي في المرتبات بالضريبة المحسوبة بالمعادلة ({scope}).\nإجمالي الخصومات = تأمينات + الضريبة المحسوبة + زمالة + مدة سابقة، والصافي = الإجمالي − الخصومات.\nده هيغيّر الصافي اللي بيظهر في إيصال مفردات الدخل. متأكد؟"), XL],
                modals=[dict(id="eq", title="معادلة ضريبة الدخل (قابلة للتعديل)", action="taxcfg", wide=True, submit="💾 حفظ المعادلة", fields=f + [dict(name="run", label="واحسب الضريبة لكل الموظفين بعد الحفظ", type="check")],
                             hint="الوعاء السنوي = (الصافي الضريبي × 12) − الإعفاء  •  الصافي = (شامل+أداء+تميز+تميز2/20/3) − تأمينات الموظف. لحذف شريحة امسح الحد بتاعها."), _stats(rows, TAXCOLS)])


def t_rcpt(a, u):
    rows = hr.cashbox_receipts(a.get("q") or None); link = lambda r: f"/hr-doc/receipt?id={r['id']}"
    tb = table([("الكود", "code", "b"), ("اسم الموظف", "name", "r"), ("القسم", "dept", ""), ("المبلغ", "amount", "m"), ("سبب الصرف", "reason", "r"), ("التاريخ", "date", ""), ("العدد", "seq", "")], rows,
               acts=lambda r: [btn("🖨 طباعة", "", href=link(r), tab=True), post("🗑 حذف", "rcpt_del", "danger", confirm=f"حذف إيصال {r['name']} بمبلغ {m(r['amount'])}؟")])
    return dict(tables=[tb], search="كود / اسم / سبب…", view=True, hint="طلبات صرف للموظفين — بتتحفظ في السجل وتتطبع.", tools=[modal("➕ إيصال جديد", "new", "primary"), PR, XL],
                modals=[dict(id="new", title="إيصال خزنة جديد", action="rcpt_new", submit="💾 حفظ وطباعة", fields=[dict(name="code", label="كود الموظف", required=True), dict(name="amount", label="المبلغ", type="money", required=True, words=True), dict(name="reason", label="سبب الصرف", ph="مثال: فرق تميز شهر نوفمبر"), dict(name="note", label="البيان", value="حسب المرفق")])])


def _gov(one):
    v = {i["key"]: (i["value"] or 0) for g in one["groups"].values() for i in g}; g = v.get("shamel", 0) + v.get("adaa", 0) + v.get("tamayoz", 0) + v.get("arbah", 0)
    tax = v.get("deductions", 0) - v.get("ins_emp", 0) - v.get("zamala", 0) - v.get("prev_period", 0); return g, tax, g - v.get("ins_emp", 0) - tax - v.get("zamala", 0) - v.get("prev_period", 0)


def t_gov(a, u):
    code = (a.get("code") or "").strip(); dest = a.get("dest") or "بنك التنمية والائتمان الزراعي المصري"; e = _emp(code) if code else None; o = hr.income_one(e) if e else None; tb = []; tools = []; warn = None
    if o:
        g, tax, net = _gov(o); _b, sex, age = HD._parse_egy_nid(o.get("national_id")); addr = a.get("addr") or o.get("address") or ""
        rows = [("الاسم", o["name"]), ("الوظيفة", o.get("insurance_job") or o.get("job") or ""), ("القسم", o.get("dept") or ""), ("الرقم القومي", o.get("national_id") or ""), ("النوع", sex or "—"), ("السن", age if age is not None else "—"), ("العنوان", addr), ("الإجمالي الحكومي", m(g)), ("ضرائب", m(tax)), ("صافي الأجر المنصرف", m(net))]
        tb = [table([("البيان", "k", "b"), ("القيمة", "v", "r")], [dict(k=k, v=v) for k, v in rows], id_key=None)]; tools = [btn("🖨 طباعة الشهادة", "primary", href="/hr-doc/gov?" + urlencode(dict(id=e, dest=dest, addr=addr)), tab=True)]
    elif code: warn = "⚠ مفيش موظف بالكود ده"
    x = dict(tables=tb, tools=tools, filters=[dict(name="code", label="كود الموظف", type="text", value=code), dict(name="dest", label="لتقديمها إلى", type="text", value=dest), dict(name="addr", label="العنوان (فاضي = عنوان الموظف)", type="text", value=a.get("addr", ""))],
             hint="النوع والسن بيتحسبوا من الرقم القومي. الإجمالي الحكومي = الشامل + (الأداء+التميز) + الأرباح (بدون تميز2/20/3 والإيصالات).")
    return {**x, **(dict(warn=warn) if warn else {})}


def t_bank(a, u):
    B = HD.BANK_LETTER; key = a.get("field") if a.get("field") in dict(SUMS) else "net"; fac = _fac(a); rows, _f = hr.income_rows("", fac); tot = sum((r.get(key, 0) or 0) for r in rows)
    amt = f"{tot:.2f}"; today = dt.date.today()
    return dict(kpis=[(f"إجمالي «{dict(SUMS)[key]}»" + ("" if fac == "all" else f" — {fac}"), m(tot), WINE), ("عدد الموظفين", f"{len(rows):,}", TEAL)], filters=[dict(name="field", label="البند", type="select", options=SUMS, value=key), _facf(fac)],
                hint="اختار البند والمصنع، والإجمالي بيتحسب لوحده. دوس «جواب البنك» عشان تراجع المبلغ والبيان والحسابات قبل الطباعة — المبلغ تقدر تعدّله بإيدك.", tools=[modal("🖨 جواب البنك", "letter", "primary")],
                modals=[dict(id="letter", title="جواب البنك — تحويل مرتبات", action="letter", wide=True, submit="🖨 طباعة الجواب", fields=[dict(name="amount", label="المبلغ", type="money", value=amt, required=True, words=True), dict(name="purpose", label="البيان (عن)", value=f"مرتب شهر {MONTHS[today.month - 1]} {today.year}"), dict(name="bank", label="البنك", value=B["bank"]),
                             dict(name="sig", label="التوقيع", type="select", options=[(str(i), s) for i, s in enumerate(SIGS)]), dict(name="from_acc", label="من حساب رقم", value=B["from_acc"]), dict(name="ccode", label="كود الشركة", value=B["company_code"]), dict(name="to_acc", label="إلى حساب رقم", value=B["to_acc"])])])


def t_hours(a, u):
    code = (a.get("code") or "").strip(); e = _emp(code) if code else None; o = hr.income_one(e) if e else None; sal = 0
    if o: sal = next((i["value"] or 0 for g in o["groups"].values() for i in g if i["key"] == "gross"), 0)
    x = dict(filters=[dict(name="code", label="كود الموظف (اختياري)", type="text", value=code)], hint="اكتب الحضور والانصراف بصيغة HH:MM (مثال 08:20 و 21:00). المدة والمبلغ بيتحسبوا أوتوماتيك.", raw=HOURS.replace("__NAME__", html.escape(o["name"] if o else "", True)).replace("__SAL__", f"{sal:.2f}" if sal else ""))
    if code and not o: x["warn"] = "⚠ مفيش موظف بالكود ده"
    return x


HOURS = """<div class="card" id="wh" style="padding:14px"><div class="fgrid">
<div class="ff"><label>اسم الموظف</label><input id="wh-n" value="__NAME__"></div><div class="ff"><label>المرتب</label><input id="wh-s" type="number" step="0.01" min="0" value="__SAL__"></div>
<div class="ff"><label>ساعات اليوم</label><input id="wh-h" type="number" step="0.5" min="1" max="24" value="7"></div><div class="ff"><label>الضريبة %</label><input id="wh-t" type="number" step="0.5" min="0" max="100" value="10"></div></div>
<div class="ffoot" id="wh-r"></div></div>
<div class="ftools"><button type="button" class="fb green" id="wh-add">➕ صف يوم</button><button type="button" class="fb" data-b='{"js":"printTable"}'>طباعة</button><button type="button" class="fb excel" data-b='{"js":"exportXlsx"}'>تصدير Excel</button></div>
<div class="card tcard" data-pane="wh"><div class="tw"><table class="tbl fin" data-plain="1" id="wh-tb"><thead><tr>
<th data-c="0"><span>التاريخ</span></th><th data-c="1"><span>الحضور</span></th><th data-c="2"><span>الانصراف</span></th><th data-c="3"><span>المدة (ساعات)</span></th><th data-c="4"><span>المبلغ</span></th><th></th></tr></thead><tbody></tbody></table></div></div>
<div class="ffoot" id="wh-tot"></div>
<script>(function(){const $=i=>document.getElementById(i),tb=$('wh-tb').tBodies[0],f=v=>v.toLocaleString('en-US',{minimumFractionDigits:2,maximumFractionDigits:2}),n=i=>parseFloat($(i).value)||0;
const mn=t=>{t=(t||'').trim();if(!t)return null;const p=t.replace('.',':').split(':'),h=parseInt(p[0],10),m=p.length>1?parseInt(p[1],10):0;return isNaN(h)||isNaN(m)?null:h*60+m};
const calc=()=>{const r=n('wh-s')/((n('wh-h')||1)*30);$('wh-r').textContent=`أجر الساعة: ${f(r)} ج   •   أجر الدقيقة: ${f(r/60)} ج   •   أجر اليوم: ${f(n('wh-s')/30)} ج`;let H=0,A=0;
[...tb.rows].forEach(x=>{const a=mn(x.cells[1].innerText),b=mn(x.cells[2].innerText);let d='',v='';if(a!==null&&b!==null){let k=b-a;if(k<0)k+=1440;H+=k;const y=k/60*r;A+=y;d=Math.floor(k/60)+':'+String(k%60).padStart(2,'0');v=f(y)}x.cells[3].textContent=d;x.cells[4].textContent=v});
const t=A*n('wh-t')/100;$('wh-tot').textContent=`إجمالي الساعات: ${Math.floor(H/60)}:${String(H%60).padStart(2,'0')}   •   المبلغ: ${f(A)} ج   •   الضريبة (${n('wh-t')}%): ${f(t)} ج   •   الصافي: ${f(A-t)} ج`};
const add=()=>{const x=tb.insertRow();for(let i=0;i<5;i++){const c=x.insertCell();if(i<3){c.contentEditable='plaintext-only';if(c.contentEditable!=='plaintext-only')c.contentEditable='true';c.className='k-e'}}const b=document.createElement('button');b.type='button';b.className='fb sm';b.textContent='✕';b.title='حذف الصف';b.onclick=()=>{x.remove();calc()};x.insertCell().append(b)};
for(let i=0;i<4;i++)add();$('wh-add').onclick=()=>{add();calc()};tb.addEventListener('input',calc);['wh-s','wh-h','wh-t'].forEach(i=>$(i).addEventListener('input',calc));calc()})()</script>"""


# ---------------------------------------------------------------- عمليات الاستحقاقات (للمدير بس)
def _adm(fn):
    def g(f, u): _boss(u); return fn(f, u)
    return g


def a_labels(f, u):
    hr.set_pay_labels({k: f.get("fx_" + k, "") for k, _d in hr.PAY_FIXED}); items = []
    for i in range(200):
        if f"l{i}" not in f: break
        if f[f"l{i}"].strip(): items.append(dict(key=f.get(f"k{i}") or None, label=f[f"l{i}"].strip(), in_total=str(f.get(f"t{i}") or "11")[0] == "1", income=str(f.get(f"t{i}") or "11")[-1] == "1"))
    hr.set_pay_managed_items(items); return "اتحفظت الأسامي الجديدة ✓"


def _cell(taxonly):
    def g(f, u):
        k = str(f.get("col") or ""); ok = {x for x, _l in TAXCOLS[:-1]} if taxonly else {x["key"] for x in hr.income_fields()}
        if k not in ok: raise ValueError("العمود ده مش بيتعدّل.")
        e = int(f.get("rid") or 0); v = num(f.get("v")); hr.set_income_value(e, k, v)
        if not taxonly: hr.mark_manual(e, k)                       # تعديل يدوي → بيثبت ومابيتحسبش بالمعادلة تاني
        return dict(msg="اتحفظ ✓", v=_money(v))
    return g


def a_fill(f, u):
    ids = _ids(f); k = f.get("col")
    if not ids: raise ValueError("علّم على الموظفين من الجدول الأول.")
    if k not in {x["key"] for x in hr.income_fields()}: raise ValueError("اختار العمود.")
    if f.get("mode") == "formula":
        if k not in DERIVED: raise ValueError("«بالمعادلة» بس للأعمدة المحسوبة (ورديات التكليف/الإضافي).")
        hr.mark_manual_bulk([(i, k) for i in ids], manual=False); hr.recompute_derived_fields(); return f"اترجّعت المعادلة لـ {len(ids)} خانة ✓"
    if not str(f.get("v") or "").strip(): raise ValueError("اكتب الرقم.")
    v = num(f.get("v"))
    for i in ids: hr.set_income_value(i, k, v)
    hr.mark_manual_bulk([(i, k) for i in ids], manual=True); return f"اتكتب {m(v)} لـ {len(ids)} موظف ✓"


def a_coef(f, u):
    c = hr.derived_config(); b = num(f.get("base"))
    if b <= 0: raise ValueError("عدد الساعات لازم يكون أكبر من صفر.")
    c.update(base_hours=b, tk_mult=[num(f.get(f"tk{i}")) for i in range(3)], ex_mult=[num(f.get(f"ex{i}")) for i in range(3)], shift_tax=num(f.get("tax")) / 100); hr.set_derived_config(c)
    return f"اتحفظت المعاملات واتحسبت المعادلات لـ {hr.recompute_derived_fields()} موظف ✓" if f.get("run") else "اتحفظت المعاملات ✓"


def a_rencol(f, u):
    if f.get("col") not in {x["key"] for x in hr.income_fields()} or not (f.get("name") or "").strip(): raise ValueError("اختار العمود واكتب الاسم الجديد.")
    hr.rename_income_field(f["col"], f["name"].strip()); return "اتغيّر اسم العمود ✓"


def a_taxcfg(f, u):
    c = hr.tax_config(); br = []
    for i in range(100):
        if f"u{i}" not in f: break
        if str(f[f"u{i}"]).strip(): br.append([num(f[f"u{i}"]), num(f.get(f"r{i}")) / 100])
    if any(b[1] < 0 or b[1] > 1 for b in br): raise ValueError("النسبة لازم تكون بين 0 و 100.")
    c.update(exemption=num(f.get("exm")), brackets=sorted(br, key=lambda x: x[0]), top_rate=num(f.get("top")) / 100); hr.set_tax_config(c)
    return f"اتحفظت المعادلة واتحسبت الضريبة لـ {hr.recompute_income_tax()} موظف ✓" if f.get("run") else "اتحفظت المعادلة ✓"


def a_rcpt(f, u):
    if not _emp(f.get("code")): raise ValueError("اكتب كود موظف صحيح الأول.")
    if num(f.get("amount")) <= 0: raise ValueError("اكتب المبلغ.")
    r = hr.add_cashbox_receipt(f["code"].strip(), num(f["amount"]), (f.get("reason") or "").strip(), (f.get("note") or "").strip() or "حسب المرفق", u.username)
    return dict(msg="اتحفظ الإيصال ✓", ask="اتحفظ الإيصال. تطبعه دلوقتي؟", open=f"/hr-doc/receipt?id={r}")


def a_letter(f, u):
    if num(f.get("amount")) <= 0: raise ValueError("اكتب المبلغ.")
    return dict(msg="", ask=f"طباعة جواب البنك بمبلغ {m(num(f['amount']))}؟", open="/hr-doc/bank?" + urlencode({k: f.get(k, "") for k in ("amount", "purpose", "bank", "sig", "from_acc", "ccode", "to_acc")}))


def _del_rcpt(f, u): hr.delete_cashbox_receipt(int(f.get("rid") or 0)); return "اتحذف الإيصال ✓"
def _permit(f, u): hr.approve_salary_permit(int(f.get("rid") or 0), u.username); return "اتعمد التصريح ✓"


# =============================================================== تحليل التسكين
def p_tasqeen(a, u):
    fac = _fac(a); d = hr.tasqeen_analysis(fac); tv = hr.turnover_analysis(); C = lambda h: [(h, "name", "r"), ("العدد", "count", ""), ("النسبة %", "pct", "")]; T = []
    def add(cols, rows, title): T.append(table(cols, rows, title, tid=f"t{len(T)}", id_key=None))
    P = lambda *x: [(h, k, "r" if i == 0 else "") for i, (h, k) in enumerate(x)]
    add(P(("المصنع", "factory"), ("الإجمالي", "total"), ("عقد", "aqd"), ("بدون عقد", "bedoon"), ("ذكور", "males"), ("إناث", "females"), ("متوسط السن", "avg_age"), ("متوسط مدة الخدمة", "avg_svc")), d["by_factory"], "تحليل بالمصنع")
    add(P(("القسم", "dept"), ("المصنع", "factory"), ("العدد", "total"), ("النسبة %", "pct"), ("عقد", "aqd"), ("بدون", "bedoon"), ("ذكور", "males"), ("إناث", "females"), ("عدد الوظائف", "n_jobs"), ("متوسط السن", "avg_age"), ("متوسط الخدمة", "avg_svc")), d["by_dept"], "حصر الأقسام")
    add([("الوظيفة", "job", "r"), ("العدد", "total", ""), ("النسبة %", "pct", ""), ("عدد الأقسام", "n_depts", ""), ("أشكال كتابة الوظيفة (وعددها)", "variants", "r")], d["by_job"], "حصر الوظائف")
    add(P(("مجموعة المؤهل", "group"), ("العدد", "count"), ("النسبة %", "pct")), d["by_qual"], "حصر المؤهلات"); add(P(("المؤهل (كما هو مكتوب)", "edu"), ("العدد", "count"), ("النسبة %", "pct")), d["by_qual_raw"], "المؤهل كما هو مكتوب")
    for h, k, t in (("الحالة الاجتماعية", "by_marital", "الحالة الاجتماعية"), ("التخصص / الشعبة", "by_specialty", "التخصص / الشعبة"), ("الفئة العمرية", "age_dist", "توزيع السن"), ("مدة الخدمة (سنة)", "svc_dist", "توزيع مدة الخدمة"), ("سنة التعيين", "by_year", "سنة التعيين"), ("المحافظة", "by_gov", "المحافظات")): add(C(h), d[k], t)
    add([("السنة", "year", "b"), ("تعيينات", "hired", ""), ("تاركين", "left", ""), ("العمالة", "headcount", ""), ("معدل الدوران %", "turnover", "")], tv["by_year"], "معدل الدوران")
    for h, k, t in (("قسم المغادرين", "lv_dept", "المغادرون حسب القسم"), ("وظيفة المغادرين", "lv_job", "المغادرون حسب الوظيفة"), ("سبب الترك", "lv_reason", "المغادرون حسب السبب")): add(C(h), tv[k], t)
    add([("البيان", "k", "r")] + [(x, (lambda x: lambda r: r["v"].get(x, "—" if x == "مكرر" else 0))(x), "") for x in ("سليم", "ناقص", "غلط", "مكرر")], [dict(k=k, v=v) for k, v in d["quality"].items()], "جودة البيانات")
    c = lambda k: f"{d[k]:,}"
    return ctx("hr_tasqeen", "داش بورد تحليل التسكين", "إجمالي العاملين ومتوسطات وتوزيعات وجودة البيانات (الرقم القومي والموبايل والرقم التأميني) — يتحدّث من قاعدة الموظفين.", TEAL,
               [("إجمالي العاملين", c("total"), INK), ("عقد", c("aqd"), GREEN), ("بدون عقد", c("bedoon"), AMBER), ("ذكور", c("males"), "#2563EB"), ("إناث", c("females"), "#DB2777"), ("المحذوفين (استقالات)", c("deleted"), RED), ("متوسط السن", d["avg_age"], TEAL), ("متوسط مدة الخدمة (سنة)", d["avg_svc"], VIO),
                ("عدد الأقسام", d["n_depts"], "#334155"), ("عدد الوظائف المجمّعة", d["n_jobs"], "#0891B2"), ("رقم قومي فيه مشكلة", d["nid_bad"], RED), ("رقم تأميني فيه مشكلة", d["ins_bad"], "#B45309"), ("عدد المحافظات", len(d["by_gov"]), TEAL), ("عدد التخصصات", len(d["by_specialty"]), "#0891B2"), ("سنوات التعيين", len(d["by_year"]), VIO), ("وظيفة بالمصنع ≠ بالتأمينات", d["job_ins_mismatch"], "#DB2777")],
               T, banner=[REFRESH], filters=[_facf(fac)], tools=[btn("⤓ تصدير التحليل كامل Excel", "excel", href="/hr-doc/tasqeen?" + urlencode(dict(fac=fac))), PR, XL], view=True, export_title="تحليل التسكين",
               foot=f"معدل الدوران الإجمالي (تراكمي): {tv['overall']}%    •    على رأس العمل: {tv['active']:,}    •    تركوا الخدمة: {tv['left']:,}" + ("" if tv["has_leave"] else "  —  (لسه مفيش تواريخ ترك خدمة: ضيف عمود «تاريخ ترك الخدمة» للشيت وأعد الاستيراد عشان يظهر المعدل السنوي)"))


# =============================================================== ورديات الموظفين
SHT = [("days", "إدارة الورديات اليومية"), ("imp", "استيراد الورديات (Excel)"), ("del", "حذف الورديات المجمّع"), ("night", "تقرير الوردية الثالثة (إضافي)")]
SHN = "ورديات الموظفين"; CONFIRM = "تأكيد الحذف"; ALLS, ALLD = "كل الورديات", "كل أنواع الورديات"


def _month(a):
    t = dt.date.today(); g = lambda k, d, lo, hi: int(a.get(k)) if str(a.get(k) or "").isdigit() and lo <= int(a.get(k)) <= hi else d
    return g("y", t.year, 2020, 2100), g("mo", t.month, 1, 12)


def _mrange(a):
    t = dt.date.today(); b = dict(a.items() if hasattr(a, "items") else a); b.setdefault("d1", str(t.replace(day=1))); b.setdefault("d2", str(t)); d1, d2, dr = rng(b, 0)
    if d1 is None: d1, d2 = dt.date(2000, 1, 1), dt.date(2100, 1, 1)
    return min(d1, d2), max(d1, d2), dr


def _delp(a): d1, d2, dr = _mrange(a); sh = a.get("sh") if a.get("sh") in [*hr.SHIFTS, "راحة"] else "all"; return (d1, d2, sh, _fac(a), (a.get("sub") or "").strip() or None), dr


def p_shifts(a, u):
    t = _tab(a, SHT); k = dict(days=s_days, imp=s_imp, night=s_night)[t](a, u) if t != "del" else s_del(a, u)
    return ctx("hr_shifts", "إدارة وتعيين ورديات الموظفين", "تعيين وتغيير وردية كل عامل (فردي أو مجموعة) على فترة • الوردية الثالثة (الليلية) = ساعة واحدة للعامل تُحسب إضافي", TEAL, k.pop("kpis", ()), k.pop("tables", ()),
               navs=_nav("hr_shifts", SHT, t), hidden=dict(tab=t), banner=[REFRESH], export_title="ورديات الموظفين" if t == "days" else dict(SHT)[t], **k)


def s_days(a, u):
    d1, d2, dr = _mrange(a); fac = _fac(a); sh = a.get("sh") if a.get("sh") in hr.SHIFTS else "all"; rows = hr.shift_days(d1, d2, fac, sh, a.get("q", ""), limit=5000)
    tb = table([("كود الموظف", "code", "b"), ("اسم الموظف", "name", "r"), ("القسم", "dept", ""), ("القسم الفرعي", "sub", ""), ("اليوم", "day", ""), ("التاريخ", "date", "d"), ("الوردية", "shift", "b"), ("آخر تعديل", lambda r: f"{r['modified_at']:%Y-%m-%d %H:%M}" if r["modified_at"] else "", "")], rows,
               data=lambda r: dict(name=r["name"], code=r["code"], date=str(r["date"]), shift=r["shift"]), acts=lambda r: [modal("✎", "edit", tip="تغيير الوردية")])
    t = str(dt.date.today()); S = list(hr.SHIFTS)
    return dict(tables=[tb], search="بحث بكود أو اسم الموظف…", dr=dr, filters=[_facf(fac), dict(name="sh", label="الوردية", type="select", options=[ALLS] + S, value=ALLS if sh == "all" else sh)], view=True, tools=[modal("➕ إضافة/تعيين وردية", "assign", "primary"), PR, XL],
                foot="⚠ المعروض أول 5000 سجل — ضيّق الفترة أو المصنع عشان تشوف الباقي." if len(rows) >= 5000 else "", lists=dict(depts=hr.departments()),
                modals=[dict(id="edit", title="تغيير وردية الموظف", action="edit", row=True, rowtext="{name} ({code}) — {date}", fields=[dict(name="shift", label="الوردية الجديدة", type="select", options=S, bind="shift")]),
                        dict(id="assign", title="تعيين/تغيير وردية بالنطاق", action="assign", wide=True, submit="تطبيق", hint="النطاق «موظفين محددين»: اكتب الأكواد مفصولة بمسافة أو فاصلة. القسم والقسم الفرعي: اكتب الاسم. المصنع: اختاره من القايمة. «كل الموظفين»: سيب الخانات فاضية.",
                             fields=[dict(name="scp", label="النطاق", type="select", options=[("employees", "موظفين محددين"), ("dept", "قسم كامل"), ("factory", "مصنع كامل"), ("sub", "قسم فرعي"), ("code", "كود موظف"), ("all", "كل الموظفين")]), dict(name="codes", label="كود / أكواد الموظفين"), dict(name="dept", label="القسم", type="combo", list="depts"), dict(name="factory", label="المصنع", type="select", options=[""] + hr.factories()), dict(name="sub", label="القسم الفرعي"),
                                     dict(name="d1", label="من تاريخ", type="date", value=t, required=True), dict(name="d2", label="إلى تاريخ", type="date", value=t, required=True), dict(name="shift", label="الوردية", type="select", options=S)])])


def s_imp(a, u):
    st = hr.shift_stats(); y, mo = _month(a); T = dt.date.today()
    ex = [dict(name="fmt", label="نمط وهيكل الملف", type="select", options=[("auto", "اكتشاف تلقائي ذكي"), ("list", "نمط القائمة (أعمدة كود/تاريخ/وردية)"), ("matrix", "المصفوفة الشهرية (أعمدة الأيام 1..31)")]), dict(name="mode", label="معالجة التكرار", type="select", options=[("replace", "استبدال وتحديث ورديات الفترة (موصى به)"), ("append", "إضافة فقط بدون حذف (Append)")]),
          dict(name="mo", label="شهر المصفوفة", type="select", options=[(i + 1, x) for i, x in enumerate(MONTHS)], value=mo), dict(name="y", label="سنة المصفوفة", type="select", options=[str(T.year + i) for i in (-1, 0, 1)], value=y)]
    return dict(kpis=[("إجمالي الورديات المسجلة", f"{st['total']:,}", INK), ("ورديات الشهر الحالي", f"{st['current_month']:,}", TEAL), ("أحدث تاريخ وردية", f"{st['latest']:%Y-%m-%d}" if st["latest"] else "—", GREEN)],
                hint="المصفوفة الشهرية: عمود كود + أعمدة أيام 1..31، وقيمة الخلية = الوردية (الأولى/الثانية/الثالثة أو 1/2/3/ر). حدّد الشهر والسنة وانت بتستورد.",
                tools=[btn("📄 قالب القائمة (كود/تاريخ/وردية)", "", href="/hr-doc/shift_list"), btn("📄 قالب المصفوفة الشهرية", "", href="/hr-doc/shift_matrix"), modal("⤓ اختيار ملف واستيراد", "imp", "excel")], modals=[_imp_modal("imp", "استيراد ورديات الموظفين من Excel", "hr_shifts_days", "", ex)])


def s_del(a, u):
    p, dr = _delp(a); go = "d1" in a; d = hr.shifts_matching(*p) if go else dict(rows=[], counts={}, total=0); can = R.can_act(u, SHN, R.DELETE, legacy=True)
    tb = table([("كود الموظف", "code", "b"), ("اسم الموظف", "name", "r"), ("القسم", "dept", ""), ("القسم الفرعي", "sub", ""), ("التاريخ", "date", "d"), ("اليوم", "day", ""), ("الوردية", "shift", "b")], d["rows"], id_key=None)
    parts = "  •  ".join(f"{k}: {v:,}" for k, v in d["counts"].items()) or "لا يوجد"
    return dict(tables=[tb], dr=dr, filters=[dict(name="sh", label="نوع الوردية", type="select", options=[ALLD] + list(hr.SHIFTS) + ["راحة"], value=ALLD if p[2] == "all" else p[2]), _facf(p[3]), dict(name="sub", label="القسم الفرعي", type="text", value=p[4] or "")],
                hint="⚠ بيحذف كل الورديات المسجّلة ضمن المعايير. حدّد الفترة ودوس بحث عشان تشوف المعاينة، وبعدها اكتب «تأكيد الحذف». (الحذف بيتسجّل في سجل التدقيق)", view=True,
                foot=(f"⚠ عدد الورديات المطابقة: {d['total']:,}   ({parts})" + (f"  —  المعروض أول {len(d['rows']):,}" if len(d["rows"]) < d["total"] else "")) if go else "", tools=([btn("🗑 تنفيذ الحذف النهائي", "danger", modal="kill") if can else btn("🔒 تنفيذ الحذف", "", js="noPerm")] if d["total"] else []) + [XL],
                modals=[dict(id="kill", title=f"حذف {d['total']:,} وردية (بتنزل في المحذوفات)", action="kill", submit="🗑 تنفيذ الحذف النهائي الآن", hint=parts, fields=[dict(name="ok", label="اكتب «تأكيد الحذف» للتفعيل", ph=CONFIRM, required=True), dict(name="n", label="عدد الورديات", type="select", options=[(str(d["total"]), f"{d['total']:,} وردية")])])] if can and d["total"] else [])


def s_night(a, u):
    y, mo = _month(a); fac = _fac(a); det = a.get("style") == "detail"; nf = a.get("nofri") == "1"; d = hr.third_shift_report(y, mo, exclude_fridays=nf, factory=fac, detail=det)
    base = [("كود الموظف", "code", "b"), ("اسم الموظف", "name", "r"), ("المصنع", "factory", "")]
    tb = table(base + [("التاريخ", "date", "d"), ("اليوم", "day", "")], d["detail_rows"], id_key=None) if det else table(base + [("أول سهرة", "first_night", "d"), ("آخر سهرة", "last_night", "d"), ("عدد الليالي", "nights", ""), ("الساعات المستحقة (إضافي)", "hours", "b")], d["rows"], id_key=None)
    return dict(kpis=[("إجمالي الموظفين", d["employees"], VIO), ("إجمالي سهرات الوردية الثالثة", d["total_nights"], AMBER), ("متوسط السهرات/موظف", d["avg"], GREEN), ("الأيام المستبعدة", d["excluded"], "#64748B")], tables=[tb], view=True, tools=[PR, XL],
                filters=[dict(name="mo", label="الشهر (تقويمي 1→30/31)", type="select", options=[(i + 1, x) for i, x in enumerate(MONTHS)], value=mo), dict(name="y", label="السنة", type="number", value=y, min=2020, max=2100), _facf(fac), dict(name="style", label="أسلوب التقرير", type="select", options=[("total", "إجمالي عدد السهرات لكل موظف"), ("detail", "تفصيلي الحركات يومًا بيوم")], value="detail" if det else "total"), dict(name="nofri", label="استبعاد كل أيام الجُمَع في الفترة", type="check", value=nf)],
                hint="الوردية الثالثة = إضافي: ساعة واحدة لكل ليلة، بالدورة التقويمية (1 → 30/31)، منفصلة عن دورة المؤثرات.")


def a_edit(f, u):
    if f.get("shift") not in hr.SHIFTS: raise ValueError("اختار الوردية.")
    hr.update_shift_day(int(f.get("rid") or 0), f["shift"], u.username); return "اتغيّرت الوردية ✓"


def a_assign(f, u):
    d1, d2, sc, sh = pdate(f.get("d1")), pdate(f.get("d2")), f.get("scp"), f.get("shift")
    if not d1 or not d2: raise ValueError("حدّد التاريخ من / إلى.")
    if sh not in hr.SHIFTS: raise ValueError("اختار الوردية.")
    d1, d2 = min(d1, d2), max(d1, d2); g = lambda k: (f.get(k) or "").strip()
    if (d2 - d1).days > 366: raise ValueError("الفترة أكبر من سنة — راجع التواريخ.")
    if sc == "employees":
        codes = [c for c in re.split(r"[\s,،;]+", g("codes")) if c]; ids = {c: _emp(c) for c in codes}; bad = [c for c, i in ids.items() if not i]
        if not codes: raise ValueError("اكتب كود موظف واحد على الأقل.")
        if bad: raise ValueError("أكواد مش موجودة: " + "، ".join(bad[:10]))
        n = hr.assign_shift_range(list(ids.values()), d1, d2, sh, u.username); cnt = len(ids)
    else:
        v = dict(dept=g("dept"), factory=g("factory"), sub=g("sub"), code=g("codes"), all="").get(sc)
        if v is None: raise ValueError("اختار النطاق.")
        if sc != "all" and not v: raise ValueError(dict(dept="حدّد القسم الأول.", sub="حدّد القسم الفرعي الأول.", code="اكتب كود الموظف.", factory="اختار المصنع.")[sc])
        n, cnt = hr.assign_shift_scope(sc, v, d1, d2, sh, u.username)
        if not cnt: raise ValueError("مفيش موظفين في النطاق ده.")
    return f"اتعيّنت الوردية لـ {cnt} موظف × الأيام = {n} سجل ✓"


def a_kill(f, u):
    if not R.can_act(u, SHN, R.DELETE, legacy=True): raise ValueError("مالكش صلاحية المسح في الشاشة دي — كلّم مدير النظام.")
    if (f.get("ok") or "").strip() != CONFIRM: raise ValueError("اكتب «تأكيد الحذف» زي ما هي.")
    if "d1" not in _qs(f): raise ValueError("اعمل المعاينة الأول.")
    p, _dr = _delp(_qs(f))
    if str(hr.shifts_matching(*p, limit=1)["total"]) != str(f.get("n")): raise ValueError("عدد الورديات اتغيّر من بعد المعاينة — حدّث الصفحة وراجعها تاني.")
    return f"اتحذف {hr.bulk_delete_shifts(*p)} وردية (اتسجّل في سجل التدقيق) ✓"


# =============================================================== الاستيراد + المستندات + التسجيل
_OPT = {}


def _imp(do, admin):
    """معاينة بسطور الملف، والاختيارات (نوع التحديث/الشهر…) بتتحفظ لحد التأكيد."""
    def f(path, apply):
        if admin: _boss(F._u())
        if not apply:
            _OPT[path] = {k: request.form.get(k) for k in ("mode", "fmt", "y", "mo")}; rows = [r for r in hr._rows_of(path) if any(v not in (None, "") for v in r.values())]
            return dict(new=0, updated=len(rows), errors=[] if rows else ["الملف فاضي أو العناوين مش متعرّف عليها"], preview=[["سطر"] + [f"{k}: {v}" for k, v in r.items() if v not in (None, "")][:8] for r in rows[:200]])
        return dict(new=0, updated=do(path, _OPT.pop(path, {}), F._u()), errors=[], preview=[])
    return f


def _full(p, o, u): n = hr.import_income_full(p, mode="full" if o.get("mode") == "full" else "partial"); hr.recompute_income_tax(); hr.recompute_derived_fields(); return n
def _shimp(p, o, u): return hr.import_shifts(p, mode="append" if o.get("mode") == "append" else "replace", fmt=o.get("fmt") if o.get("fmt") in ("list", "matrix") else "auto", year=int(o.get("y") or 0) or None, month=int(o.get("mo") or 0) or None)


def _wb(sheets, name):
    import openpyxl
    from openpyxl.styles import Font, PatternFill, Alignment
    from openpyxl.utils import get_column_letter as L
    wb = openpyxl.Workbook(); wb.remove(wb.active)
    for t, h, rs in sheets:
        ws = wb.create_sheet(t[:31]); ws.sheet_view.rightToLeft = True; ws.append(h); ws.freeze_panes = "A2"
        for c in ws[1]: c.font = Font(bold=True, color="FFFFFF"); c.fill = PatternFill("solid", fgColor="312E81"); c.alignment = Alignment(horizontal="center")
        for r in rs: ws.append(list(r))
        for i, x in enumerate(h, 1): ws.column_dimensions[L(i)].width = min(max([10, len(str(x)) + 2] + [len(str(r[i - 1] or "")) + 2 for r in rs[:500]]), 50)
    b = io.BytesIO(); wb.save(b); b.seek(0); return send_file(b, as_attachment=True, download_name=name)


def _doc(h):                                                # نفس مستند البرنامج + زرار طباعة
    bar = "<style>@media print{.nb{display:none}}@page{size:A4;margin:10mm}body{max-width:200mm;margin:0 auto}</style><div class='nb' style='margin:8px'><button onclick='print()' style='padding:9px 20px;font:bold 11pt Tahoma'>🖨 طباعة / PDF</button></div>"
    return re.sub(r"(<body[^>]*>)", lambda x: "<meta charset='utf-8'>" + x.group(1) + bar, h, count=1)


def _clean(o): return {k: ({g: [{**i, "label": _x(i["label"])} for i in v] for g, v in x.items()} if k == "groups" else _x(x)) for k, x in o.items()}


def install(app):
    F.SCREENS.update(SCR); F.BUILD.update(hr_entitlements=p_ent, hr_tasqeen=p_tasqeen, hr_shifts=p_shifts)
    A = dict(labels=a_labels, cell=_cell(False), taxcell=_cell(True), fill=a_fill, coef=a_coef, rencol=a_rencol, addcol=lambda f, u: (hr.add_income_field(f["name"].strip(), "خارجي"), "اتضاف العمود ✓")[1], derive=lambda f, u: f"اتحسبت المعادلات المشتقّة (ورديات التكليف/الإضافي) لـ {hr.recompute_derived_fields(_scope(f))} موظف ✓",
             taxcfg=a_taxcfg, taxall=lambda f, u: f"اتحسبت الضريبة لـ {hr.recompute_income_tax(_scope(f))} موظف بالمعادلة واتوزّعت على الأعمدة ✓", taxapply=lambda f, u: f"اتطبّقت الضريبة المحسوبة على مرتبات {hr.apply_computed_tax_to_salaries(_scope(f))} موظف، والصافي اتحدّث ✓", rcpt_new=a_rcpt, rcpt_del=_del_rcpt, permit_ok=_permit, letter=a_letter)
    for k, fn in A.items(): F.ACTIONS[("hr_entitlements", k)] = (SAL, _adm(fn))
    for k, fn in dict(edit=a_edit, assign=a_assign, kill=a_kill).items(): F.ACTIONS[("hr_shifts", k)] = (HRP, fn)
    for k, t, fn, adm in (("hr_ent_income", "الاستحقاقات", lambda p, o, u: hr.import_income(p), True), ("hr_ent_tamayoz", "الاستحقاقات", lambda p, o, u: hr.import_tamayoz(p), True), ("hr_ent_full", "الاستحقاقات", _full, True), ("hr_shifts_days", SHN, _shimp, False)):
        setattr(fi, "import_" + k, _imp(fn, adm)); F.IMPORTS[k] = (t, "import_" + k, SAL if adm else HRP, (["كود"], [["1"]], (), {})); F.SCREENS.setdefault(k, (t, SAL if adm else HRP))

    @app.route("/hr-doc/<what>")
    def hr_doc(what):
        u = F._u(); a = request.args; key = "hr_tasqeen" if what == "tasqeen" else "hr_shifts" if what.startswith("shift_") else "hr_entitlements"
        if not u: return redirect(url_for("login"))
        if not F.can_open(u, key) or (key == "hr_entitlements" and not u.is_admin): return redirect(url_for("home"))
        rid = int(a.get("id")) if str(a.get("id") or "").isdigit() else 0; miss = (F.doc("مش موجود", "<h3 style='text-align:center'>المستند مش موجود.</h3>"), 404)
        if what == "tasqeen": return _wb([(k, h, r) for k, (h, r) in hr.tasqeen_sheets(hr.tasqeen_analysis(_fac(a))).items()], "تحليل_التسكين.xlsx")
        if what == "shift_list": return _wb([("قالب القائمة", ["كود الموظف", "التاريخ", "الوردية"], [["100005", "2026-12-21", "الوردية الأولى"], ["100008", "2026-12-21", "الوردية الثالثة"]])], "قالب_الورديات_قائمة.xlsx")
        if what == "shift_matrix": return _wb([("مصفوفة شهرية", ["كود الموظف"] + [str(i) for i in range(1, 32)], [["100005", "1", "1", "ر", "2", "2"] + [""] * 26, ["100008", "3", "3", "ر", "1", "1"] + [""] * 26])], "قالب_الورديات_مصفوفة.xlsx")
        if what == "income_template":
            fd, p = tempfile.mkstemp(suffix=".xlsx"); os.close(fd)
            try: hr.income_template(p); b = io.BytesIO(open(p, "rb").read())
            finally: os.remove(p)
            return send_file(b, as_attachment=True, download_name="قالب_مفردات_الدخل.xlsx")
        if what == "receipt": r = hr.cashbox_receipt_one(rid); return _doc(HD._cashbox_receipt_html({k: _x(v) for k, v in r.items()})) if r else miss
        if what in ("payslip", "gov"):
            o = hr.income_one(rid)
            if not o: return miss
            o = _clean(o); return _doc(HD._income_payslip_html(o) if what == "payslip" else HD._gov_salary_cert_html(o, dest=_x(a.get("dest") or "—"), addr=_x(a.get("addr") or "") or o.get("address") or ""))
        if what == "bank":
            B = HD.BANK_LETTER; g = lambda k, d="": _x((a.get(k) or "").strip() or d); gm = a.get("sig") == "1"
            try: amt = num(a.get("amount"))
            except ValueError: return miss
            return _doc(HD._bank_letter_html(amt, g("purpose", "—"), bank=g("bank", B["bank"]), from_acc=g("from_acc"), to_acc=g("to_acc"), sig_title=B["gm_title" if gm else "chairman_title"], sig_name=B["gm" if gm else "chairman"], company_code=g("ccode", B["company_code"])))
        return miss
