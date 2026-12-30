# -*- coding: utf-8 -*-
"""الويب: كارت الموظف (نقل/إيقاف/مستندات) + قائمة أسعار التصدير + سيارات التصدير بالدول — نفس البرنامج."""
import datetime as dt, html, os
from urllib.parse import quote
from flask import request, send_file, redirect, url_for
from sales import hr, db, records as R, finance_import as fi, export_sales as ex, gate_office as gate, services as sv
from sales.models import Item, EmployeeDocument
import fin_web as F
from fin_web import table, ctx, btn, post, modal, num, pdate, PR, XL, REFRESH

HR, XP, GT = ("hr", "settings"), ("export_sales", "exchange_rate"), ("security_gate", "reports", "settings")
SCR = {"hr_directory": ("دليل شؤون الموظفين", ("hr", "reports", "settings")), "export_prices": ("قائمة أسعار التصدير", XP), "gate_export_cars": ("سيارات التصدير بالدول (خروج)", GT)}
DIR = SCR["hr_directory"][0]
DOC_TYPES = ["شهادة الميلاد", "المؤهل / شهادة التخرج", "الموقف من التجنيد", "الكشف الطبي", "صورة البطاقة", "عقد العمل", "شهادة خبرة", "أخرى"]
STATUS = {"active": "على رأس العمل", "suspended_temp": "موقوف مؤقتًا", "suspended_final": "موقوف نهائي"}
EXTS = {".pdf": "application/pdf", ".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg"}


# =============================================================== كارت الموظف من الدليل: نقل / إيقاف / مستندات
def p_emp(a, u):
    eid = int(a["emp"]) if str(a.get("emp") or "").isdigit() else 0; e = hr.get_employee(eid)
    back = btn("↩ رجوع للدليل", "", href="/p/hr_directory")
    if not e: return ctx("hr_directory", DIR, "", "#0E7490", warn="الموظف مش موجود.", banner=[back])
    ed = R.can_act(u, DIR, R.EDIT, legacy=True); rm = R.can_act(u, DIR, R.DELETE, legacy=True); docs = hr.employee_docs(eid); st = e.get("status") or "active"
    tb = table([("نوع المستند", "type", "b"), ("الملف", lambda r: os.path.basename(r["path"] or "").replace("\\", "/").split("/")[-1], "r"), ("تاريخ الرفع", lambda r: f"{r['at']:%Y-%m-%d}" if r["at"] else "", "")], docs,
               acts=lambda r: [btn("👁 فتح", "", href=f"/hr-empdoc/{r['id']}", tab=True)] + ([post("🗑 حذف", "doc_del", "danger", confirm=f"حذف المستند «{r['type']}»؟")] if rm else []))
    up = f"""<form class="card" style="padding:14px" method="post" action="/hr-empdoc/upload/{eid}" enctype="multipart/form-data"><div class="fgrid"><div class="ff"><label>نوع المستند</label><select name="type">{''.join(f'<option>{html.escape(t)}</option>' for t in DOC_TYPES)}</select></div>
<div class="ff"><label>الملف (PDF أو صورة)</label><input type="file" name="file" accept=".pdf,.png,.jpg,.jpeg" required></div></div><div class="fbtns"><button class="fb primary" onclick="this.form.submit();return false">⬆ رفع المستند</button></div></form>""" if ed else ""
    acts = [modal("🔄 نقل", "move", "primary"), post("⏸ إيقاف", "stop", "danger", confirm=f"إيقاف {e['name']} مؤقتًا؟") if st == "active" else post("▶ استعاد", "back", "green", confirm=f"رجوع {e['name']} على رأس العمل؟"), btn("✏️ تعديل البيانات", "", href=f"/p/hr_directory?edit={eid}")] if ed else []
    return ctx("hr_directory", f"{e['code']} / {e['name']}", f"القسم: {e.get('form_emp') or '—'}  •  المصنع: {e.get('factory') or '—'}  •  الحالة: {STATUS.get(st, st)}", "#0E7490", tables=[tb], raw=up, banner=[back], tools=acts, view=False, lists=dict(facs=hr.factories(), deps=hr.departments()), warn=a.get("msg"),
               hint="ملفات الموظف: شهادة ميلاد، تخرج، موقف تجنيد، كشف طبي… بتتخزن على السيرفر.", modals=[dict(id="move", title=f"نقل «{e['name']}»", action="move", submit="🔄 نقل", fields=[dict(name="factory", label="المصنع الجديد", type="combo", list="facs", value=e.get("factory")), dict(name="dept", label="القسم الجديد", type="combo", list="deps", value=e.get("form_emp"))])] if ed else [])


def _who(f, u, act=R.EDIT):
    if not R.can_act(u, DIR, act, legacy=True): raise ValueError("مالكش صلاحية العملية دي في دليل الموظفين — كلّم مدير النظام.")
    e = str((f.get("qs") or {}).get("emp") or "")
    if not e.isdigit() or not hr.get_employee(int(e)): raise ValueError("الموظف مش موجود.")
    return int(e)


def a_move(f, u):
    e = _who(f, u); fa, de = (f.get("factory") or "").strip(), (f.get("dept") or "").strip()
    if not fa and not de: raise ValueError("اكتب المصنع أو القسم الجديد.")
    hr.transfer_employee(e, fa, de); return f"تم النقل إلى: {de or fa} ✓"


def a_stop(f, u): hr.set_status(_who(f, u), "suspended_temp"); return "اتوقف الموظف مؤقتًا ✓"
def a_back(f, u): hr.set_status(_who(f, u), "active"); return "الموظف رجع على رأس العمل ✓"


def a_docdel(f, u):
    e = _who(f, u, R.DELETE); d = int(f.get("rid") or 0)
    if d not in [x["id"] for x in hr.employee_docs(e)]: raise ValueError("المستند مش بتاع الموظف ده.")
    hr.delete_document(d); return "اتحذف المستند ✓"


# =============================================================== قائمة أسعار التصدير
SUR = [("exp_add_dark", "أسود/كحلي"), ("exp_add_red", "أحمر/موف"), ("exp_add_laser", "ليزر"), ("exp_second_diff", "الفرز الثاني أقل بـ")]


def p_prices(a, u):
    can = sv.can(u, "exchange_rate"); ex.seed_price_rules_if_empty(); rules = ex.price_rules(); s = ex.surcharges(); c = ex.price_coverage(); gap = c["total"] - c["priced"]; pct = c["priced"] / c["total"] * 100 if c["total"] else 0
    t1 = table([("المقاس", "sizes", "b"), ("المواصفات", lambda r: ex.SPECS.get(r["spec"], r["spec"]), "r"), ("الوصف (زي الورقة)", "label", "r"), ("أول ($)", lambda r: f"{r['first']:.2f}", ""), ("ثاني ($)", lambda r: f"{r['second']:.2f}", ""), ("الحالة", lambda r: "مسعّر" if (r["first"] or 0) > 0 else "بدون سعر", "s")], rules, "قائمة الأسعار",
               data=lambda r: dict(sizes=r["sizes"], spec=r["spec"], label=r["label"], first=r["first"], second=r["second"]))
    t2 = table([("المقاس", "size", "b"), ("المواصفات", lambda r: ex.SPECS.get(r["spec"], r["spec"]), "r"), ("الفرز", "sorting", ""), ("العدد", "n", "n")], c["missing"], "الأصناف غير المسعّرة", tid="t2", id_key=None)
    f = lambda b: [dict(name="sizes", label="المقاس (زي 60*30 أو 60*20|60*14.5)", required=True, bind="sizes" if b else ""), dict(name="spec", label="المواصفات", type="select", options=list(ex.SPECS.items()), bind="spec" if b else ""), dict(name="label", label="الوصف (زي الورقة)", bind="label" if b else ""), dict(name="first", label="أول ($)", type="money", bind="first" if b else ""), dict(name="second", label="ثاني ($)", type="money", bind="second" if b else "")]
    tools = [modal("+ سطر", "add", "green"), modal("✏ تعديل السطر", "edit", "", row=True, need="اختار سطر من القايمة."), post("🗑 حذف السطر", "del", "danger", row=True, need="اختار سطر من القايمة.", confirm="حذف سعر {sizes} من القايمة؟"), modal("الزيادات ($ للمتر)", "sur"), modal("سعر صنف بعينه", "item"), btn("📋 نموذج", "", href=url_for("fin_template", key="export_prices")), modal("⬆ استيراد قائمة", "imp", "excel")] if can else []
    return ctx("export_prices", "قائمة أسعار التصدير", "سعر المتر بالدولار حسب المقاس والمواصفات — الفرز الأول والثاني، والزيادات للألوان والليزر.", "#0891B2", [(l, f"{s[k]:.3f} $", "#0891B2") for k, l in SUR], [t1, t2], banner=[REFRESH], view=True, tools=tools + [PR, XL],
               hint=f"التطبيق على أصناف الفرز الأول والثاني: {c['priced']:,} من {c['total']:,} اتسعّروا من القايمة ({pct:.0f}%)" + (f"  —  باقي {gap:,} صنف بدون سعر (شوف تاب «الأصناف غير المسعّرة»)" if gap else "  —  كله متسعّر ✓") + ("" if can else "   🔒 التعديل محتاج صلاحية «سعر الدولار الشهري وأسعار التصدير»."),
               foot="التصاريح الجديدة بتاخد الأسعار دي، والقديمة مش بتتغير.", modals=[dict(id="add", title="سطر جديد", action="add", fields=f(0)), dict(id="edit", title="تعديل السطر", action="edit", row=True, fields=f(1)), dict(id="sur", title="الزيادات ($ للمتر)", action="sur", fields=[dict(name=k, label=l, value=f"{s[k]:.3f}") for k, l in SUR]),
                       dict(id="item", title="سعر تصدير صنف بعينه", action="item", fields=[dict(name="code", label="كود الصنف", required=True), dict(name="price", label="سعر التصدير للمتر ($)", type="money", required=True)]), F.import_modal("export_prices")] if can else [])


def _rule(f): return dict(sizes=(f.get("sizes") or "").strip().replace("×", "*").replace("x", "*").replace("X", "*"), spec=f.get("spec"), label=(f.get("label") or "").strip(), first=num(f.get("first")), second=num(f.get("second")))
def _rules(f):
    r = ex.price_rules(); i = next((i for i, x in enumerate(r) if str(x["id"]) == str(f.get("rid"))), None)
    if i is None: raise ValueError("السطر اتغيّر من جهاز تاني — حدّث الصفحة.")
    return r, i


def a_padd(f, u): ex.save_price_rules(ex.price_rules() + [_rule(f)], ex.surcharges(), u.username); return "اتضاف السطر ✓"
def a_pedit(f, u): r, i = _rules(f); r[i] = _rule(f); ex.save_price_rules(r, ex.surcharges(), u.username); return "اتحفظ السطر ✓"
def a_pdel(f, u): r, i = _rules(f); r.pop(i); ex.save_price_rules(r, ex.surcharges(), u.username); return "اتحذف السطر ✓"


def a_sur(f, u):
    v = {k: num(f.get(k)) for k, _l in SUR}
    if any(not 0 <= x <= 20 for x in v.values()): raise ValueError("الزيادة لازم تكون بين 0 و 20 دولار.")
    ex.save_price_rules(ex.price_rules(), v, u.username); return "اتحفظت الزيادات ✓"


def a_item(f, u):
    p = num(f.get("price"))
    if not 0 <= p < 100: raise ValueError("السعر بالدولار للمتر مش منطقي.")
    with db.session() as s:
        it = s.query(Item).filter_by(code=(f.get("code") or "").strip()).first()
        if not it: raise ValueError(f"الصنف «{f.get('code')}» مش موجود.")
        it.price_usd = p; s.commit()
    return "اتحفظ سعر الصنف ✓"


# =============================================================== سيارات التصدير بالدول
def p_cars(a, u):
    every = a.get("alld") == "1"; day = pdate(a.get("day"), dt.date.today()); d = gate.export_cars_by_country(None if every else day); q = (a.get("q") or "").strip()
    tb = table([("الدولة", "country", "b"), ("عدد السيارات", "cars", ""), ("تصاريح خروج", "permits", ""), ("خرجت من البوابة", "out", ""), ("داخل المصنع (انتظار)", "inside", ""), ("إجمالي الأمتار (م²)", "meters", "m"), ("إجمالي الكراتين", lambda r: f"{r['cartons']:,.0f}", "")], [r for r in d["countries"] if q in r["country"]], id_key=None)
    return ctx("gate_export_cars", "مكتب الأمن والبوابة — سيارات التصدير بالدول", "عدد السيارات الخارجة من بوابة الأمن وإجمالي الأمتار والكراتين لكل دولة.", "#DC2626",
               [("دول التصدير", d["n_countries"], "#0E7490"), ("إجمالي السيارات", d["total_cars"], "#2563EB"), ("خرجت من البوابة", d["total_out"], "#059669"), ("داخل المصنع (انتظار)", d["total_in"], "#B45309"), ("إجمالي الأمتار / الكراتين", f"{d['total_m']:,.0f} / {d['total_c']:,.0f}", "#DC2626")], [tb], banner=[REFRESH], search="بحث بالدولة…", view=True,
               filters=[dict(name="day", label="حركة اليوم", type="date", value=str(day)), dict(name="alld", label="كل التواريخ", type="check", value=every)], tools=[dict(PR, text="🖨 طباعة البيان A4"), XL], export_title="سيارات التصدير بالدول (خروج) — " + ("كل التواريخ" if every else f"حركة {day}"))


# =============================================================== التسجيل
def install(app):
    F.SCREENS.update(SCR); F.BUILD.update(export_prices=p_prices, gate_export_cars=p_cars)
    for k, fn in dict(move=a_move, stop=a_stop, back=a_back, doc_del=a_docdel).items(): F.ACTIONS[("hr_directory", k)] = (HR, fn)
    for k, fn in dict(add=a_padd, edit=a_pedit, sur=a_sur, item=a_item).items(): F.ACTIONS[("export_prices", k)] = (("exchange_rate",), fn)
    F.ACTIONS[("export_prices", "del")] = (("exchange_rate",), a_pdel)
    fi.import_export_price_rules = lambda p, apply: ex.import_price_rules(p, apply)
    F.IMPORTS["export_prices"] = ("قائمة أسعار التصدير", "import_export_price_rules", ("exchange_rate",), (ex.PRICE_COLS, [["60*30", list(ex.SPECS.values())[0], "ديجيتال لامع + مط", 2.5, 2.3]], ("كل سطر = مقاس + مواصفات. لو موجودين السعر بيتحدّث، ولو جداد بيتضافوا — والباقي مش بيتمسح.", "المقاس يتكتب 60*30 (ولو أكتر من مقاس بنفس السعر: 60*20|60*14.5).", "السعر بالدولار للمتر. لو «ثاني» فاضي بيتحسب = أول − فرق الفرز التاني."), {"المواصفات": list(ex.SPECS.values())}))

    def go(eid, msg): return redirect(f"/p/hr_directory?emp={eid}&msg=" + quote(msg))

    @app.route("/hr-empdoc/upload/<int:eid>", methods=["POST"])
    def hr_empdoc_up(eid):
        u = F._u()
        if not u: return redirect(url_for("login"))
        if not F.can_open(u, "hr_directory") or not F._has(u, *HR) or not R.can_act(u, DIR, R.EDIT, legacy=True): return go(eid, "مالكش صلاحية ترفع مستندات.")
        f = request.files.get("file"); t = request.form.get("type"); e = hr.get_employee(eid); x = os.path.splitext(f.filename or "")[1].lower() if f else ""
        if not e or t not in DOC_TYPES or x not in EXTS: return go(eid, "اختار ملف PDF أو صورة، ونوع المستند.")
        d = os.path.join(db.app_dir(), "emp_docs"); os.makedirs(d, exist_ok=True)
        code = "".join(c for c in str(e["code"]) if c.isalnum() or c in "-_") or str(eid)
        p = os.path.join(d, f"{code}_{t.replace(' ', '_').replace('/', '-')}_{dt.datetime.now():%Y%m%d%H%M%S}{x}"); f.save(p); hr.add_document(eid, t, p); return go(eid, "اترفع المستند ✓")

    @app.route("/hr-empdoc/<int:did>")
    def hr_empdoc(did):
        u = F._u()
        if not u: return redirect(url_for("login"))
        if not F.can_open(u, "hr_directory"): return redirect(url_for("home"))
        with db.session() as s: d = s.get(EmployeeDocument, did); p = d.file_path if d else ""
        x = os.path.splitext(p or "")[1].lower()
        if not p or x not in EXTS or not os.path.exists(p): return F.doc("مش موجود", "<h3 style='text-align:center'>الملف مش موجود على السيرفر (ممكن يكون اترفع من جهاز تاني بالبرنامج).</h3>"), 404
        return send_file(p, mimetype=EXTS[x])
