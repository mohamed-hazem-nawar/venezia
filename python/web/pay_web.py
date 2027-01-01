# -*- coding: utf-8 -*-
"""الويب: نسيان ضرب الكارت + الجزاءات والتلفيات + التميز الشهري + المرتب الشهري — نفس أعمدة ومعادلات البرنامج (sales/hr.py)."""
import datetime as dt, os, tempfile
from urllib.parse import urlencode, parse_qsl
from flask import request, send_file, redirect, url_for
from sales import hr, finance_import as fi
import fin_web as F
from fin_web import table, ctx, btn, post, modal, m, num, pdate, rng, PR, REFRESH

MONTHS = ["يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"]
ALL = "كل المصانع"; ADMIN = ("settings",)
TEAL, GREEN, AMBER, RED, BLUE, INK = "#0F766E", "#059669", "#B45309", "#B91C1C", "#1D4ED8", "#0F172A"
SCR = {"hr_card_miss": ("نسيان ضرب الكارت", ("hr", "security_gate", "reports", "settings")), "hr_penalties": ("الجزاءات والتلفيات", ADMIN), "hr_tamayoz": ("التميز الشهري", ADMIN), "hr_payroll": ("المرتب الشهري", ADMIN)}
# (المفتاح، العنوان، النوع): id هوية · in إدخال · calc محسوب · note ملاحظة · method طريقة الصرف — نفس ترتيب البرنامج
TCOLS = [("pay_method", "الصرف", "method"), ("code", "كود", "id"), ("name", "اسم الموظف", "id"), ("dept", "القسم", "id"), ("hire", "تاريخ التعيين", "id"), ("allowance", "العلاوة", "calc"), ("tax", "الضريبة", "in"), ("net", "الصافي", "calc"),
         ("tamayoz_fixed", "تميز 300+200", "in"), ("shamel", "الشامل", "in"), ("penalty_days", "أيام الجزاء", "in"), ("penalty_amount", "مبلغ الجزاء", "calc"), ("tamayoz_prev", "إجمالي تميز سابق", "in")]
PCOLS = [("pay_method", "الصرف", "method"), ("code", "كود", "id"), ("name", "اسم الموظف", "id"), ("dept", "القسم", "id"), ("hire", "تاريخ التعيين", "id"), ("taminat", "تامينات", "in"), ("shamel", "شامل", "in"), ("adaa", "الأداء", "in"), ("arbah", "الأرباح", "in"),
         ("gross_net_ins", "اجمالي شامل−تأمين", "calc"), ("company_ins", "الشركة", "in"), ("ins_emp", "العاملين", "calc"), ("tax", "الضريبة", "in"), ("zamala", "زمالة", "in"), ("prev_period", "مدة سابقة", "in"), ("talafyat", "تلفيات", "in"), ("other", "أخرى", "in"), ("salafyat", "سلفيات", "in"),
         ("absence", "الغياب", "calc"), ("sick", "المرضى+الإصابة", "calc"), ("admin", "الإداري+بدون أجر+التأخير", "calc"), ("total_ded", "جملة المستقطع", "calc"), ("net", "الصافي", "calc"), ("note", "ملاحظات", "note"), ("days_absence", "أيام الغياب", "in"), ("days_sick", "أيام المرضى", "in"),
         ("days_injury", "أيام الإصابة", "in"), ("no_pay", "بدون أجر", "in"), ("delays", "التأخيرات", "in"), ("clinic", "العيادة", "in"), ("admin_penalty", "الجزاء الإداري", "in"), ("abs_value", "قيمة الغياب", "calc"), ("abs_pen_shamel", "جزاء الغياب", "calc"), ("abs_pen_adaa", "نسبة غياب الأداء", "calc")]
CFG = [("month_days", "القسمة (عدد أيام الشهر)"), ("ins_rate", "نسبة تأمين العاملين % (لحد 12-2026)"), ("tier1", "شريحة يوم غياب"), ("tier2", "شريحة يومين"), ("tier3", "شريحة 3 أيام"), ("extra", "إضافي لكل يوم بعد 3"), ("sick_rate", "نسبة المرضى %"), ("delay_div", "قسمة التأخيرات"), ("clinic_rate", "نسبة العيادة %")]
PCT = {"ins_rate", "sick_rate", "clinic_rate"}


def _p(q):
    """(السنة، الشهر، المصنع) من عنوان الصفحة."""
    t = dt.date.today(); g = lambda k, d, lo, hi: int(q.get(k)) if str(q.get(k) or "").isdigit() and lo <= int(q.get(k)) <= hi else d
    fac = q.get("fac") or ALL; return g("y", t.year, 2020, 2100), g("mo", t.month, 1, 12), ("all" if fac not in hr.factories() else fac)


def _bar(a, view=False):
    y, mo, fac = _p(a)
    f = [dict(name="y", label="السنة", type="number", value=y, min=2020, max=2100), dict(name="mo", label="الشهر", type="select", options=[(i + 1, x) for i, x in enumerate(MONTHS)], value=mo), dict(name="fac", label="المصنع", type="select", options=[ALL] + hr.factories(), value=ALL if fac == "all" else fac)]
    return f + ([dict(name="view", label="العرض", type="select", options=[("active", "النشطين"), ("removed", "المحذوفين احتياطي")], value=a.get("view", "active"))] if view else [])


def _file(key, what, a, **k): return f"/hr-file/{key}/{what}?" + urlencode({**{x: a.get(x) for x in ("y", "mo", "fac", "kind") if a.get(x)}, **k})
def _boss(u):
    if not u.is_admin: raise ValueError("🔒 سرّي — للمدير فقط.")


# =============================================================== نسيان ضرب الكارت
def p_miss(a, u):
    d1, d2, dr = rng(a, 0); fac = a.get("fac") if a.get("fac") in hr.factories() else "all"; summ = a.get("v") == "sum"
    if d1 is None: d2 = dt.date.today(); d1 = d2 - dt.timedelta(days=30)
    if summ:
        rows = hr.card_miss_summary(d1, d2, fac); tb = table([("كود الموظف", "code", "b"), ("اسم الموظف", "name", "r"), ("المصنع", "factory", ""), ("القسم", "dept", ""), ("أيام نسيان الحضور", "days_entry", ""), ("أيام نسيان الانصراف", "days_exit", ""), ("مجموع الأرباع", "quarters", ""), ("الخصم (يوم)", "penalty_days", "m")], rows, id_key=None)
        foot = f"عدد الموظفين: {len(rows)}   •   إجمالي أيام نسيان حضور: {sum(r['days_entry'] for r in rows)} / انصراف: {sum(r['days_exit'] for r in rows)}   •   إجمالي الخصم: {sum(r['penalty_days'] for r in rows):.2f} يوم"
    else:
        rows = hr.card_miss_report(d1, d2, fac); tb = table([("كود الموظف", "code", "b"), ("اسم الموظف", "name", "r"), ("المصنع", "factory", ""), ("القسم", "dept", ""), ("التاريخ", "date", ""), ("نسي الحضور", lambda r: "نعم" if r["miss_entry"] else "", ""), ("نسي الانصراف", lambda r: "نعم" if r["miss_exit"] else "", ""), ("الخصم (يوم)", "penalty", "m")], rows)
        foot = f"عدد الحالات: {len(rows)}   •   إجمالي أيام الخصم: {sum(r['penalty'] for r in rows):.2f}   •   (الخصم = الشامل÷30 × عدد أرباع اليوم)"
    return ctx("hr_card_miss", "نسيان ضرب الكارت (حضور/انصراف)", "مين نسي يضرب كارت الحضور (اتحضر يدوي من الجهاز) أو نسي الانصراف — كل واحدة خصم ربع يوم (الشامل÷30 × ¼)", TEAL, tables=[tb], dr=dr, foot=foot, banner=[REFRESH], view=True, view_export=True, tools=[PR], export_title="نسيان ضرب الكارت",
               filters=[dict(name="fac", label="المصنع", type="select", options=[ALL] + hr.factories(), value=ALL if fac == "all" else fac), dict(name="v", label="العرض", type="select", options=[("det", "تفصيلي (بالتواريخ)"), ("sum", "ملخص لكل موظف")], value="sum" if summ else "det")])


# =============================================================== الجزاءات والتلفيات
KINDS = {"jaza": ("جزاء", "الجزاءات", "الجزاء (أيام)", True), "rub": ("ربع يوم", "ربع يوم", "الإجمالي (أيام)", False), "ins": ("انصراف", "الانصراف", "الإجمالي (أيام)", False), "tal": ("تلفيات", "تلفيات", "القيمة (جنيه)", True), "tmz": ("جزاء تميز", "جزاء التميز", "عدد أيام الجزاء", True)}


def p_pen(a, u):
    y, mo, fac = _p(a); tab = a.get("tab") if a.get("tab") in KINDS or a.get("tab") in ("agg", "rem") else "jaza"; tabs = [(k, v[1]) for k, v in KINDS.items()] + [("agg", "مجمع الجزاءات"), ("rem", "المحذوفين")]
    link = lambda t: "/p/hr_penalties?" + urlencode(dict(y=y, mo=mo, fac=ALL if fac == "all" else fac, tab=t)); ed = F._has(u, *ADMIN); md, bn, tl = [], [], [PR]
    if tab in KINDS:
        kind, _t, vl, why = KINDS[tab]; money = tab == "tal"; rows = hr.penalty_rows(kind, y, mo, "", fac); q = a.get("q", "").strip()
        rows = [r for r in rows if not q or q in str(r["code"]) or q in r["name"]]
        tb = table([("كود", "code", "b"), ("اسم الموظف", "name", "r"), ("القسم", "dept", ""), ("تاريخ", "date", "")] + ([("سبب الجزاء", "reason", "r")] if why else []) + [(vl, "value", "m" if money else "n")] + ([("موقع", "location", "")] if why else []), rows, data=lambda r: dict(t=f"{r['code']} — {r['name']}"))
        foot = f"عدد التسجيلات: {len(rows)}   •   الإجمالي: {sum(r['value'] for r in rows):,.2f} {'جنيه' if money else 'يوم'}"
        if ed:
            bn = [modal("➕ تسجيل", "new", "primary"), btn("⤓ قالب Excel", "", href=_file("hr_penalties", "template", a, kind=tab)), modal("⤒ استيراد Excel", "imp", "excel"), btn("⤓ تصدير Excel", "excel", href=_file("hr_penalties", "export", a, kind=tab))]
            md = [F.import_modal("hr_pen_" + tab), dict(id="new", title=f"تسجيل {kind}", action="add", submit="💾 تسجيل", fields=[dict(name="code", label="كود الموظف", type="combo", list="emps", required=True, pick=True), dict(name="date", label="تاريخ", type="date", value=str(dt.date.today())), dict(name="value", label=vl, type="money", required=True, value="" if money else "0.25")] + ([dict(name="reason", label="سبب الجزاء"), dict(name="location", label="موقع الجزاء")] if why else []))]
            tl = [post("🗑 حذف المحدَّد", "del", "danger", row=True, confirm="حذف تسجيل «{t}»؟ (بيروح للمحذوفات)")] + tl
    elif tab == "agg":
        rows = hr.penalty_aggregate(y, mo, "", fac); g = lambda k: (lambda r: f"{r.get(k, 0):g}")
        tb = table([("كود", "code", "b"), ("اسم الموظف", "name", "r"), ("القسم", "dept", ""), ("جزاء", g("jaza"), ""), ("ربع يوم", g("rub"), ""), ("انصراف", g("insiraf"), ""), ("الإجمالي (أيام)", g("days"), "b"), ("تلفيات (جنيه)", "talafyat", "m"), ("جزاء التميز (أيام)", g("tamayoz_days"), "")], rows, id_key=None)
        foot = f"موظفين عليهم جزاءات: {len(rows)}   •   إجمالي الأيام: {sum(r['days'] for r in rows):,.2f}   •   إجمالي التلفيات: {sum(r['talafyat'] for r in rows):,.2f} جنيه"
        if ed: bn = [post("🔗 ترحيل المجمع للمرتب (الجزاء الإداري + تلفيات)", "link", "green", confirm="ترحيل مجمع الجزاءات لمرتب الشهر ده؟"), btn("⤓ تصدير المجمع Excel", "excel", href=_file("hr_penalties", "agg", a))]
    else:
        rows = hr.removed_employees(fac); tb = table([("كود", "code", "b"), ("اسم الموظف", "name", "r"), ("القسم", "dept", ""), ("الوظيفة", "job", ""), ("تاريخ التعيين", "hire", ""), ("الحالة", "status", "s")], rows, id_key=None); foot = f"عدد المحذوفين: {len(rows)}"
    return ctx("hr_penalties", "الجزاءات والتلفيات", "سجّل كل يوم: جزاء/ربع يوم/انصراف (أيام) وتلفيات (فلوس) — والمجمع بيتحسب أوتوماتيك. الدورة: " + hr.cycle_label(y, mo), RED, tables=[tb], navs=[[(t, link(k), k == tab) for k, t in tabs]], hidden=dict(tab=tab), filters=_bar(a), search="كود أو اسم…" if tab in KINDS else None, foot=foot, banner=bn + [REFRESH], modals=md, tools=tl, view=True, view_export=True, export_title=dict(tabs)[tab],
               lists=dict(emps=[f"{e.code} — {e.name}" for e in hr.directory(limit=6000)]) if tab in KINDS and ed else {}, hint="المحذوفين = الموظفين «موقوف نهائي». بيتشالوا من المرتب أوتوماتيك." if tab == "rem" else None)


def a_pen_add(f, u):
    tab = (f.get("qs") or {}).get("tab") or "jaza"
    if tab not in KINDS: raise ValueError("افتح تاب نوع الجزاء الأول")
    v = num(f.get("value")); code = str(f.get("code") or "").split(" — ")[0].strip()
    if v <= 0: raise ValueError("اكتب القيمة")
    if hr.penalty_add(code, KINDS[tab][0], pdate(f.get("date"), dt.date.today()), v, (f.get("reason") or "").strip(), (f.get("location") or "").strip(), "", u.username) is None: raise ValueError("الكود مش موجود.")
    return "اتسجّل ✓"


def a_pen_del(f, u): hr.penalty_delete(F._rid(f)); return "اتحذف ✓"
def _miss(x): return f" — ⚠ {len(x)} كود مش موجود: " + "، ".join(map(str, x[:10])) if x else ""
def a_pen_link(f, u): y, mo, _f = _p(f.get("qs") or {}); a, t, x = hr.payroll_link_penalties(y, mo); return f"اترحّل للمرتب: {a} جزاء إداري + {t} تلفيات" + (_miss(x) + " (اعمل «تجهيز الشهر» الأول)" if x else " ✓")


# =============================================================== المرتب والتميز (نفس الشكل)
SHEET = {"hr_payroll": dict(cols=PCOLS, rows=hr.payroll_rows, set=hr.set_payroll_value, left=hr.payroll_set_left, title="المرتب الشهري (سرّي)", sub="نسخه كامله شهرية — الدخل والخصومات والصافي بمعادلات حيّة؛ الخانات الخضراء إدخال والباقي محسوب", color=TEAL),
         "hr_tamayoz": dict(cols=TCOLS, rows=hr.tamayoz_rows, set=hr.set_tamayoz_value, left=hr.tamayoz_set_left, title="التميز الشهري (سرّي)", sub="علاوة التميز الشهرية — العلاوة = تميز(300+200)+تميز سابق، مبلغ الجزاء = أيام × الشامل ÷ القسمة", color="#6D28D9")}
_tr = lambda r: hr._is_treasury(r.get("pay_method"))


def _val(r, k, kind):
    if kind == "method": return "مصنع" if _tr(r) else "بنك"
    if kind in ("id", "note"): return r.get(k, "")
    v = r.get(k, 0) or 0; return f"{v:,.2f}" if v else ("0.00" if kind == "calc" else "")


def p_sheet(key):
    S = SHEET[key]; cols = S["cols"]; pay = key == "hr_payroll"
    def page(a, u):
        if not u.is_admin: return ctx(key, S["title"], "", "#64748B", warn="🔒 سرّي — للمدير فقط.")
        y, mo, fac = _p(a); view = "removed" if a.get("view") == "removed" else "active"; rows = S["rows"](y, mo, a.get("q", "").strip(), fac, view=view); act = S["rows"](y, mo, "", fac, view="active")
        C = [(l, (lambda k, kd: lambda r: _val(r, k, kd))(k, kd), "b" if k in ("code", "net") else "in" if kd in ("in", "note", "method") else "r" if k == "name" else "") for k, l, kd in cols]
        full = lambda rs, t, i, **k: table(C, rs, title=t, tid=i, **k); bank = [r for r in act if not _tr(r)]; fc = [r for r in act if _tr(r)]; srt = lambda rs: sorted([r for r in rs if (r.get("net") or 0) > 0], key=lambda r: str(r["code"]))
        inp = [(k, l) for k, l, kd in cols if kd == "in"]
        tb = [full(rows, "النسخة الكاملة", "t", data=lambda r: dict(t=f"{r['code']} — {r['name']}", **{k: (r.get(k) or "") for k, _l in inp}, note=r.get("note") or "", pay_method="مصنع" if _tr(r) else "بنك")), full(act, "نسخة صرف كاملة", "sarf"), full(bank, "البنك", "bank"),
              table([("كود", "code", "b"), ("الصافى", "net", "m"), ("الاسم", "name", "r")], srt(bank), title="شير البنك", tid="share"), full(fc, "خزينة المصنع", "fac"),
              table([("العدد", "i", ""), ("كود", "code", "b"), ("الاسم", "name", "r"), ("القسم", "dept", ""), ("المبلغ", "net", "m"), ("التوقيع", lambda r: "", "")], [dict(r, i=i + 1) for i, r in enumerate(srt(fc))], title="كشف خزينة المصنع", tid="kashf")]
        tot = [f"{l}: {sum(r.get(k) or 0 for r in rows):,.2f}" for k, l, kd in cols if kd in ("in", "calc") and any(r.get(k) for r in rows)]
        fl = lambda t, w, c="": btn(t, c, href=_file(key, w, a)); md = lambda i, t, imp: dict(F.import_modal(imp), id=i, title=t); rem = view == "removed"
        bn = [post("🗓 تجهيز الشهر", "ensure", "green")]
        if pay: bn += [post("🔗 ربط بالمؤثرات", "effects", "blue", confirm=f"هيتقرأ المؤثرات لدورة {hr.cycle_label(y, mo)} ويملا أعمدة الأيام (غياب/مرضى/إصابة/بدون أجر/عيادة/تأخيرات). متأكد؟"), post("🔁 ربط بالتسكين", "tasqeen", confirm="أي موظف اتوقف/اتشال من التسكين هيتنقل للمحذوفين احتياطي في الشهر ده. متأكد؟"), fl("⤓ قالب Excel", "template"), modal("⤒ استيراد Excel", "i1"),
                       fl("⤓ قالب خصومات (سلف/تلفيات/أخرى/جزاء)", "ded", "excel"), modal("⤒ استيراد خصومات", "i1", "excel"), modal("⤒ استيراد الجزاءات والتلفيات (ملف المؤثرات)", "i2", "blue"), modal("⤒ استيراد طريقة الصرف من ملف", "i3")]
        else: bn += [post("🔗 ترحيل جزاء التميز (من التسجيل اليومي)", "link", "blue", confirm="ترحيل أيام جزاء التميز من التسجيل اليومي؟"), post(f"⚖ احسب الضريبة (علاوة × {hr.tamayoz_config().get('tax_rate', 0):g}%)", "tax", confirm="حساب الضريبة على المحدَّدين (أو الكل لو مفيش تحديد)؟"), modal("⤒ استيراد جزاء التميز (ملف)", "i2"), modal("⤒ استيراد بيانات التميز", "i1", "excel"), fl("⤓ تصدير كشف التميز", "export", "excel")]
        bn += [fl("⤓ النسخة الكاملة (كل الشيتات)", "full", "excel"), fl("🏦 شير البنك", "bank"), fl("🏭 كشف خزينة المصنع", "treasury"), modal("⚙ معاملات الحساب" if pay else "⚙ معاملات التميز", "cfg")]
        cfg = hr.payroll_config() if pay else hr.tamayoz_config(); cf_ = [dict(name=k, label=l, type="signed", value=round((cfg.get(k) or 0) * (100 if k in PCT else 1), 4)) for k, l in CFG] if pay else [dict(name="month_days", label="القسمة (عدد أيام الشهر)", type="signed", value=cfg.get("month_days", 30)), dict(name="tax_rate", label="نسبة الضريبة %", type="signed", value=cfg.get("tax_rate", 10))]
        ef = [dict(name="pay_method", label="الصرف", type="select", options=["بنك", "مصنع"], bind="pay_method")] + [dict(name=k, label=l, type="signed", bind=k) for k, l in inp] + ([dict(name="note", label="ملاحظات", bind="note")] if pay else [])
        mods = [dict(id="ed", title="تعديل بيانات الشهر", action="row", row=True, wide=True, rowtext="{t}", fields=ef, submit="💾 حفظ وحساب"), dict(id="fill", title="تعميم قيمة (فيل داون)", action="fill", fields=[dict(name="col", label="العمود", type="select", options=inp), dict(name="val", label="القيمة (فاضي = يمسح)", type="signed"), dict(name="scope", label="على مين", type="select", options=[("sel", "المحدَّدين"), ("all", "كل الظاهرين")])]),
                dict(id="pm", title="طريقة الصرف للمحدَّد", action="method", fields=[dict(name="m", label="طريقة الصرف", type="select", options=["بنك", "مصنع"])]), dict(id="cfg", title="معاملات الحساب", action="cfg", fields=cf_), md("i1", "استيراد (بيحدّث الخلايا اللي فيها قيمة بس — مطابقة بالكود)", key), md("i2", "استيراد الجزاءات", key + "_pen")] + ([md("i3", "استيراد طريقة الصرف (لون خانة الكود: لون=بنك، بدون لون=مصنع)", key + "_method")] if pay else [])
        tl = [modal("✏️ تعديل الموظف", "ed", "primary", row=True, need="اختار موظف من الجدول"), modal("⬇ تعميم قيمة", "fill"), modal("💳 طريقة الصرف للمحدَّد", "pm"), post("↩ رجّع المحدَّد للنشطين", "back", "green", need="حدّد اللي عايز ترجّعه.") if rem else post("🗑 نقل السوالب (أو المحدَّد) للمحذوفين", "neg", "danger", confirm="نقل الموظفين اللي صافيهم سالب (أو المحدَّدين) للمحذوفين احتياطي؟"), PR]
        net = sum(r.get("net") or 0 for r in rows)
        return ctx(key, S["title"], S["sub"], S["color"], [("الشهر", f"{MONTHS[mo - 1]} {y}", INK), ("المحذوفين احتياطي" if rem else "النشطين", f"{len(rows):,}", BLUE), ("إجمالي الصافي", m(net), GREEN), ("بنك", m(sum(r.get("net") or 0 for r in srt(bank))), TEAL), ("خزينة المصنع", m(sum(r.get("net") or 0 for r in srt(fc))), AMBER)],
                   tb, banner=bn + [REFRESH], filters=_bar(a, True), search="كود أو اسم…", modals=mods, tools=tl, view=True, view_export=True, export_title=SCR[key][0] + f" {MONTHS[mo - 1]} {y}", foot="الإجماليات —  " + "   •   ".join(tot) if tot else None)
    return page


def _act(key):
    S = SHEET[key]; pay = key == "hr_payroll"; ok_cols = {k for k, _l, kd in S["cols"] if kd in ("in",)}
    ids = lambda f, k="ids": [int(x) for x in (f.get(k) or []) if str(x).isdigit()]; Q = lambda f: _p(f.get("qs") or {})
    def mine(f, k="ids"):
        y, mo, _fc = Q(f); ok = {r["id"] for v in ("active", "removed") for r in S["rows"](y, mo, "", "all", view=v)}; got = [i for i in ids(f, k) if i in ok]      # صفوف الشهر المفتوح بس
        return got
    def boss(fn):
        def g(f, u): _boss(u); return fn(f, u)
        return g
    def row(f, u):
        i = F._rid(f); y, mo, _x = Q(f); cur = next((r for v in ("active", "removed") for r in S["rows"](y, mo, "", "all", view=v) if r["id"] == i), None)
        if not cur: raise ValueError("الموظف ده مش في الشهر المفتوح"); 
        vals = {k: num(f.get(k)) if str(f.get(k) or "").strip() else 0 for k in ok_cols if k in f}; n = 0
        for k, v in vals.items():
            if abs(v - (cur.get(k) or 0)) > 1e-9: S["set"](i, k, v); n += 1
        if pay and (f.get("note") or "") != (cur.get("note") or ""): S["set"](i, "note", f.get("note") or ""); n += 1
        if f.get("pay_method") in ("بنك", "مصنع") and f["pay_method"] != ("مصنع" if _tr(cur) else "بنك"): S["set"](i, "pay_method", f["pay_method"]); n += 1
        return f"اتحفظ واتحسب ✓ ({n} خانة)" if n else "مفيش حاجة اتغيرت"
    def fill(f, u):
        k = f.get("col"); L = mine(f, "vis" if f.get("scope") == "all" else "ids")
        if k not in ok_cols: raise ValueError("اختار عمود إدخال")
        if not L: raise ValueError("حدّد موظفين الأول (أو اختار «كل الظاهرين»)")
        v = num(f.get("val")) if str(f.get("val") or "").strip() else ""
        for i in L: S["set"](i, k, v)
        return f"اتعمّمت على {len(L)} موظف ✓"
    def method(f, u):
        L = mine(f); y, mo, _x = Q(f); mt = "مصنع" if f.get("m") == "مصنع" else "بنك"
        if not L: raise ValueError("حدّد موظفين الأول.")
        hr.payroll_set_paymethod(L, mt, y, mo) if pay else hr.tamayoz_set_paymethod(L, mt); return f"اتطبّقت «{mt}» على {len(L)} موظف ✓"
    def cfg(f, u):
        c = hr.payroll_config() if pay else hr.tamayoz_config()
        for k in ([x for x, _l in CFG] if pay else ["month_days", "tax_rate"]):
            v = num(f.get(k))
            if v < 0 or (k in ("month_days", "delay_div") and v <= 0): raise ValueError("رقم مش مظبوط في المعاملات")
            c[k] = v / 100 if k in PCT else v
        (hr.set_payroll_config if pay else hr.set_tamayoz_config)(c); return "اتحفظت المعاملات ✓"
    def neg(f, u):
        L = mine(f); y, mo, fac = Q(f)
        L = L or [r["id"] for r in S["rows"](y, mo, "", fac, view="active") if (r.get("net") or 0) < 0]
        if not L: raise ValueError("مفيش صافي سالب في النشطين (تقدر تحدّد صفوف وتنقلهم).")
        S["left"](L, True); return f"اتنقل {len(L)} موظف للمحذوفين احتياطي ✓"
    def back(f, u):
        L = mine(f)
        if not L: raise ValueError("حدّد اللي عايز ترجّعه.")
        S["left"](L, False); return f"رجّع {len(L)} للنشطين ✓"
    def ensure(f, u): y, mo, _x = Q(f); n = (hr.payroll_ensure_month if pay else hr.tamayoz_ensure_month)(y, mo); return f"اتجهّز شهر {MONTHS[mo - 1]} {y} — اتضاف {n} موظف ✓"
    def effects(f, u): y, mo, fac = Q(f); n, s, e = hr.payroll_link_effects(y, mo, None if fac == "all" else fac); return f"اتربطت المؤثرات لـ {n} موظف (من {s:%Y-%m-%d} لـ {e:%Y-%m-%d}) ✓"
    def tasqeen(f, u): y, mo, _x = Q(f); return f"اتنقل {hr.payroll_sync_tasqeen(y, mo)} موظف (متوقفين في التسكين) للمحذوفين احتياطي ✓"
    def link(f, u): y, mo, _x = Q(f); n, x = hr.tamayoz_link_penalties(y, mo); return f"اترحّل جزاء التميز لـ {n} موظف" + (_miss(x) or " ✓")
    def tax(f, u): y, mo, fac = Q(f); return f"اتحسبت الضريبة لـ {hr.tamayoz_apply_tax(y, mo, fac, ids=mine(f) or None)} موظف ✓"
    A = dict(row=row, fill=fill, method=method, cfg=cfg, neg=neg, back=back, ensure=ensure, **(dict(effects=effects, tasqeen=tasqeen) if pay else dict(link=link, tax=tax)))
    return {k: boss(v) for k, v in A.items()}


# =============================================================== الملفات (تنزيل واستيراد)
_FILES = {("hr_payroll", "template"): ("قالب_مرتب", lambda y, mo, f, p, k: hr.payroll_template(y, mo, p, None if f == "all" else f)), ("hr_payroll", "ded"): ("خصومات", lambda y, mo, f, p, k: hr.payroll_deductions_template(y, mo, p, f)), ("hr_payroll", "bank"): ("شير_البنك", lambda y, mo, f, p, k: hr.payroll_bank_share_xlsx(y, mo, p, f)),
          ("hr_payroll", "treasury"): ("كشف_خزينة_المصنع", lambda y, mo, f, p, k: hr.payroll_treasury_xlsx(y, mo, p, f)), ("hr_payroll", "full"): ("مرتب_كامل", lambda y, mo, f, p, k: hr.payroll_full_xlsx(y, mo, p, f)), ("hr_tamayoz", "export"): ("كشف_تميز", lambda y, mo, f, p, k: hr.tamayoz_export(y, mo, p, f)), ("hr_tamayoz", "bank"): ("شير_بنك_تميز", lambda y, mo, f, p, k: hr.tamayoz_bank_share_xlsx(y, mo, p, f)),
          ("hr_tamayoz", "treasury"): ("خزينة_تميز", lambda y, mo, f, p, k: hr.tamayoz_treasury_xlsx(y, mo, p, f)), ("hr_tamayoz", "full"): ("تميز_كامل", lambda y, mo, f, p, k: hr.tamayoz_full_xlsx(y, mo, p, f)), ("hr_penalties", "agg"): ("مجمع_الجزاءات", lambda y, mo, f, p, k: hr.penalty_aggregate_export(y, mo, p, f)),
          ("hr_penalties", "template"): ("قالب", lambda y, mo, f, p, k: hr.penalty_template(k, p, f)), ("hr_penalties", "export"): ("تسجيلات", lambda y, mo, f, p, k: hr.penalty_export(k, y, mo, p, f))}
_YM = {}


def _imp(do, admin=True):
    """المعاينة بتعرض سطور الملف، والحفظ بيكتب على الشهر اللي كان مفتوح في الصفحة."""
    def f(path, apply):
        if not apply:
            if admin: _boss(F._u())
            from sales import table_reader as tr
            import openpyxl
            y, mo, _x = _p(dict(parse_qsl((request.form.get("qs") or "").lstrip("?")))); _YM[path] = (y, mo)
            try: ws = openpyxl.load_workbook(path, read_only=True, data_only=True).active; rows = [[str(c) for c in r if c not in (None, "")] for r in ws.iter_rows(values_only=True)]
            except Exception: rows = [[str(c) for c in (r.values() if isinstance(r, dict) else r) if c not in (None, "")] for r in tr.read_rows(path)] if hasattr(tr, "read_rows") else []
            rows = [r for r in rows if r]; return dict(new=0, updated=max(len(rows) - 1, 1), errors=[], preview=[["شهر " + f"{mo}/{y}"] + r[:9] for r in rows[:200]])
        y, mo = _YM.pop(path); n, miss = do(path, y, mo, F._u()); return dict(new=0, updated=n, errors=list(miss), preview=[])
    return f


def _two(fn):                                              # بترجّع (عدد، ناقصين) من أي شكل راجع
    def g(p, y, mo, u): r = fn(p, y, mo, u); return sum(x for x in r if isinstance(x, int) and not isinstance(x, bool)), next((x for x in r if isinstance(x, (list, tuple))), [])
    return g


def install(app, nav):
    for k, v in SCR.items(): F.SCREENS[k] = v
    F.BUILD.update(hr_card_miss=p_miss, hr_penalties=p_pen, hr_payroll=p_sheet("hr_payroll"), hr_tamayoz=p_sheet("hr_tamayoz"))
    F.ACTIONS.update({("hr_penalties", "add"): (ADMIN, a_pen_add), ("hr_penalties", "del"): (ADMIN, a_pen_del), ("hr_penalties", "link"): (ADMIN, a_pen_link)})
    for key in SHEET:
        for k, fn in _act(key).items(): F.ACTIONS[(key, k)] = (ADMIN, fn)
    I = {"hr_payroll": ("المرتب الشهري", lambda p, y, mo, u: hr.payroll_import(y, mo, p)[::2]), "hr_payroll_pen": ("المرتب الشهري", lambda p, y, mo, u: hr.payroll_import_penalties(p, y, mo)), "hr_payroll_method": ("المرتب الشهري", lambda p, y, mo, u: hr.payroll_import_paymethod(p, y, mo)[:3]),
         "hr_tamayoz": ("التميز الشهري", lambda p, y, mo, u: hr.tamayoz_import(p, y, mo)), "hr_tamayoz_pen": ("التميز الشهري", lambda p, y, mo, u: hr.tamayoz_import_penalties(p, y, mo))}
    for t, v in KINDS.items(): I["hr_pen_" + t] = ("الجزاءات والتلفيات", (lambda kd: lambda p, y, mo, u: hr.penalty_import(kd, y, mo, p, u.username))(v[0]))
    for k, (t, fn) in I.items():
        nm = "import_" + k; setattr(fi, nm, _imp(_two(fn), admin="pen_" not in k)); F.IMPORTS[k] = (t, nm, ADMIN, (["كود"], [["1"]], (), {})); F.SCREENS.setdefault(k, (t, ADMIN))
    g = next(g for g in nav if g[0] == "الشؤون الإدارية"); i = [x[0] for x in g[3]].index("hr_delays"); g[3].insert(i, ("hr_card_miss", SCR["hr_card_miss"][0]))
    j = [x[0] for x in g[3]].index("hr_entitlements") + 1; g[3][j:j] = [(k, SCR[k][0]) for k in ("hr_penalties", "hr_tamayoz", "hr_payroll")]

    @app.route("/hr-file/<key>/<what>")
    def hr_file(key, what):
        u = F._u(); spec = _FILES.get((key, what))
        if not u: return redirect(url_for("login"))
        if not spec or not F.can_open(u, key) or (key in SHEET and not u.is_admin): return redirect(url_for("home"))
        y, mo, fac = _p(request.args); kind = KINDS.get(request.args.get("kind"), KINDS["jaza"])[0]
        fd, p = tempfile.mkstemp(suffix=".xlsx"); os.close(fd)
        try:
            spec[1](y, mo, fac, p, kind); import io; b = io.BytesIO(open(p, "rb").read())
        finally: os.remove(p)
        return send_file(b, as_attachment=True, download_name=f"{spec[0]}{'_' + kind.replace(' ', '_') if key == 'hr_penalties' and what != 'agg' else ''}_{mo}_{y}.xlsx")
