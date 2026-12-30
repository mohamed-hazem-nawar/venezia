# -*- coding: utf-8 -*-
"""الويب: شاشات الشؤون الإدارية والبوابة بنفس أعمدة وتابات وأزرار البرنامج (sales/ui/hr_pages.py) ونفس المنطق (sales/hr.py)."""
import datetime as dt, re
from flask import redirect, url_for
from sales import hr
import fin_web as F
from fin_web import table, ctx, btn, post, modal, num, pdate, rng, PR, REFRESH
from pay_web import ALL, _bar, _p

HR = ("hr", "settings"); GATE = ("hr", "security_gate", "settings"); VIEW = ("hr", "reports", "settings"); SEC = ("security_gate", "settings")
TEAL, GREEN, AMBER, RED, BLUE, PURPLE, INK = "#0E7490", "#16A34A", "#D97706", "#DC2626", "#2563EB", "#7C3AED", "#0F172A"
SCR = {"hr_alerts": ("لوحة التنبيهات", VIEW), "hr_effects_stats": ("إحصائيات المؤثرات", VIEW), "hr_effects_inquiry": ("استعلام المؤثرات", VIEW), "hr_delays": ("تسجيل التأخيرات", HR), "hr_movement": ("حركة الموظفين والغياب", HR), "hr_checkout": ("تسجيل الانصراف والخروج", GATE), "hr_comprehensive": ("التقرير الشامل", VIEW),
       "hr_live": ("من بالداخل الآن", GATE + ("reports",)), "hr_leave_balances": ("أرصدة إجازات الموظفين", VIEW), "hr_leave_sheet": ("صحيفة الإجازات ومطابقة الرصيد", VIEW), "gate_machine": ("ضبط ماكينة الحضور والانصراف", SEC), "gate_attendance": ("بيان دخول الموظفين (حضور)", GATE + ("reports",))}
CODE = [("كود الموظف", "code", "b"), ("اسم الموظف", "name", "r")]; DEPT = ("القسم", "dept", "")
G = dict(view=True, view_export=True, tools=[PR])
_fac = lambda a: a.get("fac") if a.get("fac") in hr.factories() else "all"
_ff = lambda a: dict(name="fac", label="المصنع", type="select", options=[ALL] + hr.factories(), value=a.get("fac", ALL))
_emps = lambda: [f"{e.code} — {e.name}" for e in hr.directory(limit=6000)]
_ed = lambda u, p=HR: F._has(u, *p)


def _emp(t):
    c = str(t or "").split(" — ")[0].strip(); i = hr._emp_by_code(c) if c else None
    if not i: raise ValueError("اختار الموظف الأول" if not c else f"الكود «{c}» مش موجود")
    return i


def _hm(t, req=True):
    """7:00 AM أو 7:00 ص أو 14:05 → 24 ساعة."""
    x = re.fullmatch(r"\s*(\d{1,2}):(\d{2})\s*(AM|PM|ص|م)?\s*", str(t or "").upper())
    if not x:
        if not req and not str(t or "").strip(): return ""
        raise ValueError(f"الوقت «{t}» مش مظبوط — اكتبه زي 07:00")
    h, mi, ap = int(x[1]), int(x[2]), x[3]
    if ap in ("PM", "م") and h < 12: h += 12
    if ap in ("AM", "ص") and h == 12: h = 0
    if h > 23 or mi > 59: raise ValueError(f"الوقت «{t}» مش مظبوط")
    return f"{h:02d}:{mi:02d}"


def p_alerts(a, u):
    al = hr.hr_alerts(None if _fac(a) == "all" else _fac(a)); c = al["counts"]; b = [("كود", "code", "b"), ("الاسم", "name", "r"), DEPT, ("المصنع", "factory", "")]; w = lambda k, bad: (lambda r: bad if r.get(k) else "قرب")
    T = lambda t, k, i, cols: table(b + cols, al[k], title=f"{t} ({len(al[k])})", tid=i, id_key=None)
    return ctx("hr_alerts", "لوحة تنبيهات الشؤون الإدارية", "كل اللي محتاج متابعة في مكان واحد: قرب سن المعاش، بيانات ناقصة، عقود قربت تنتهي، كروت ناقصة، غياب كتير.", TEAL, [("قرب المعاش", c["pension"], AMBER), ("بيانات ناقصة", c["missing_data"], RED), ("عقود قربت تنتهي", c["contracts"], "#CA8A04"), ("كروت ناقصة", c["missing_cards"], PURPLE), ("غياب >5", c["absence"], "#B91C1C")],
               [T("قرب سن المعاش", "pension", "t1", [("السن الحالي", "age", ""), ("سن المعاش", "pension_age", ""), ("تاريخ المعاش", "retire_on", ""), ("الحالة", w("overdue", "⚠ تعدّى المعاش"), "s")]), T("بيانات ناقصة", "missing_data", "t2", [("الناقص", "gaps", "r")]), T("عقود قربت تنتهي", "contracts", "t3", [("تاريخ الانتهاء", "end", ""), ("باقي (يوم)", "days_left", ""), ("الحالة", w("expired", "⚠ انتهى"), "s")]),
                T("كروت ناقصة", "missing_cards", "t4", []), T("غياب أكثر من 5 أيام", "absence", "t5", [("الموبايل", "mobile", ""), ("أيام الغياب", "absences", "b")])], banner=[REFRESH], filters=[_ff(a)], export_title="تنبيهات الشؤون", **G)


MC = ["حضور", "غياب", "يوم سنوي", "نصف يوم سنوي", "عارضة", "مرضى", "إصابة", "بدون أجر", "راحة", "مأمورية", "عيادة", "بدل راحة", "غير مكلف"]
_cnt = lambda k: (lambda r: r["counts"].get(k, 0))


def p_stats(a, u):
    y, mo, fac = _p(a); d = hr.effects_stats(y, mo, fac); c = d["counts"]; C = lambda k: f"{c.get(k, 0):,}"
    k = [("إجمالي الموظفين", f"{d['employees']:,}", TEAL)] + [(l, C(x), co) for l, x, co in (("حضور", "حضور", GREEN), ("غياب", "غياب", RED), ("يوم سنوي", "يوم سنوي", AMBER), ("عارضة", "عارضة", TEAL), ("نصف يوم سنوي", "نصف يوم سنوي", "#CA8A04"), ("مرضى", "مرضى", PURPLE), ("بدل إصابي", "بدل إصابي", BLUE), ("عيادة", "عيادة", "#8B5CF6"), ("راحة أسبوعية", "راحة", TEAL), ("يوم مجموعة الأجر", "يوم مجموعة الأجر", "#3B82F6"), ("بدون أجر", "بدون أجر", "#334155"), ("إصابة", "إصابة", "#DB2777"), ("مأمورية", "مأمورية", BLUE), ("نصف يوم بدون أجر", "نصف يوم بدون أجر", "#64748B"), ("بدل راحة", "بدل راحة", "#CA8A04"), ("غير مكلف", "غير مكلف", "#94A3B8"))] + [("إجمالي التأخيرات", f"{d['late_total']:,}", "#9333EA")]
    tb = [table([("المؤثر", "k", "b"), ("العدد", "n", "")], [dict(k=x, n=c.get(x, 0)) for x in hr.effects_all() if x != "لا تغيير"], title="عدّاد المؤثرات", tid="t1", id_key=None), table([("الكود", "code", "b"), ("اسم الموظف", "name", "r"), DEPT] + [(x, _cnt(x), "") for x in MC] + [("تأخير", "late", "")], hr.effects_matrix(y, mo, fac), title="مصفوفة الحركات لجميع الموظفين", tid="t2", id_key=None),
          table([("الإدارة / القسم", "dept", "b")] + [(x, _cnt(x), "") for x in MC] + [("الإجمالي", "total", "b")], hr.effects_dept_summary(y, mo, fac), title="ملخص الإدارات والمصانع", tid="t3", id_key=None)]
    return ctx("hr_effects_stats", "إحصائيات المؤثرات", "لوحة أرقام المؤثرات خلال الدورة الشهرية لكل المصانع", TEAL, k, tb, banner=[REFRESH], filters=_bar(a), foot=f"📊 إجمالي الحركات المسجّلة بالفترة: {d['total_moves']:,}   —   عدد الموظفين المشمولين: {d['employees']:,}   —   الدورة: {hr.cycle_label(y, mo)}", export_title="إحصائيات المؤثرات", **G)


IQ = [("حضور", "حضور"), ("غياب", "غياب"), ("سنوي", "يوم سنوي"), ("نصف سنوي", "نصف يوم سنوي"), ("عارضة", "عارضة"), ("مرضى", "مرضى"), ("إصابة", "إصابة"), ("بدون أجر", "بدون أجر"), ("راحة", "راحة"), ("مأمورية", "مأمورية"), ("عيادة", "عيادة")]


def p_inq(a, u):
    y, mo, fac = _p(a); q = a.get("q", "").strip(); rows = [r for r in hr.effects_matrix(y, mo, fac) if not q or q in str(r["code"]) or q in r["name"]]
    return ctx("hr_effects_inquiry", "استعلام المؤثرات", "مصفوفة مؤثرات كل موظف خلال الدورة الشهرية: " + hr.cycle_label(y, mo), TEAL, tables=[table([("الكود", "code", "b"), ("اسم الموظف", "name", "r"), DEPT] + [(l, _cnt(k), "") for l, k in IQ] + [("تأخير", "late", "")], rows, id_key=None)], banner=[REFRESH], filters=_bar(a), search="كود أو اسم…", export_title="استعلام المؤثرات", **G)


SF = [("entry_open", "الحضور يفتح من"), ("entry_close", "الحضور يقفل عند"), ("late_from", "⏱ يبدأ التأخير من"), ("exit_open", "الانصراف يفتح من"), ("exit_close", "الانصراف يقفل عند")]


def _gate_modal():
    g = hr.gate_settings(); return dict(id="gt", title="مواعيد الورديات (الحضور/التأخير/الانصراف)", action="times", wide=True, submit="💾 حفظ وتطبيق", hint="بتتطبّق على كل الماكينات حالًا. الوقت بنظام 24 ساعة (07:00) أو 7:00 AM.", fields=[dict(name=f"{i}_{k}", label=f"{sh} — {l}", type="time", value=g[sh].get(k, "")) for i, sh in enumerate(g) for k, l in SF])


def a_times(f, u):
    g = hr.gate_settings(); hr.set_gate_settings({sh: {k: _hm(f.get(f"{i}_{k}")) for k, _l in SF} for i, sh in enumerate(g)}); return "اتحفظت مواعيد الورديات — اعمل «احتساب التأخير» تاني عشان يتطبّق ✓"


def p_gate(a, u):
    g = hr.gate_settings(); ed = _ed(u, SEC)
    return ctx("gate_machine", "ضبط ماكينة الحضور والانصراف (بوابة الأمن)", "التحكّم المركزي في مواعيد فتح وغلق نوافذ الحضور والانصراف للورديات لكافة البوابات. مفيش بصم بعد غلق النافذة.", RED, [("فترة السماح (دقيقة)", hr.grace_minutes(), AMBER)],
               [table([("الوردية", "sh", "b"), ("نافذة الحضور من", "entry_open", ""), ("نافذة الحضور إلى", "entry_close", ""), ("يبدأ احتساب التأخير من", "late_from", "b"), ("نافذة الانصراف من", "exit_open", ""), ("نافذة الانصراف إلى", "exit_close", "")], [dict(g[sh], sh=sh) for sh in g], id_key=None)],
               banner=([modal("🕒 ضبط مواعيد الورديات", "gt", "primary"), modal("⚙ فترة السماح", "gr")] if ed else []) + [REFRESH], modals=[_gate_modal(), dict(id="gr", title="فترة السماح للتأخير", action="grace", fields=[dict(name="g", label="دقائق السماح", type="number", min=0, max=120, value=hr.grace_minutes(), required=True)])] if ed else [], **G)


def a_grace(f, u): hr.set_grace_minutes(int(num(f.get("g")))); return "اتحفظت فترة السماح ✓"


def p_gatt(a, u):
    d = pdate(a.get("d"), dt.date.today()); sh = a.get("sh") if a.get("sh") in hr.SHIFTS else None; fac = None if _fac(a) == "all" else _fac(a); q = a.get("q", "").strip(); rows = hr.gate_attendance(d, sh, fac); vis = [r for r in rows if not q or q in str(r["code"]) or q in r["name"]]
    t1 = table([("#", "i", "")] + CODE + [("القسم الفرعي (المجموعة)", "sub", ""), ("المصنع/الإدارة", "dept", ""), ("الوردية", "shift", ""), ("حالة التأخير", "status", "s"), ("وقت الدخول", lambda r: f"AM {r['log_in']}" if r["log_in"] else "—", ""), ("وقت الانصراف", lambda r: f"PM {r['out_time']}" if r["out_time"] else "—", "")], [dict(r, i=i) for i, r in enumerate(vis, 1)], title="📋 بيان تفصيلي (حضور الموظفين)", tid="t1")
    t2 = table([("القسم / المجموعة", "dept", "b"), ("عدد الحاضرين", "present", ""), ("تأخير رقم 1", "late1", ""), ("تأخير رقم 2", "late2", "")], hr.gate_attendance_by_dept(d, sh, fac), title="🧩 بيان مجمع بالأقسام", tid="t2", id_key=None)
    return ctx("gate_attendance", "مكتب الأمن وبوابة الدخول — بيان دخول الموظفين (حضور البوابة)", "حصر حركة حضور ودخول العاملين الفعليين بالبوابة والورديات (حضور فقط)", RED, [("إجمالي الحاضرين بالبوابة", len(rows), GREEN), ("الأقسام المغطاة بالحضور", len({r["sub"] or r["dept"] for r in rows}), TEAL), ("المتأخرون", sum(1 for r in rows if r["tier"]), RED)], [t1, t2], banner=[REFRESH], search="بحث بالكود أو الاسم…",
               filters=[dict(name="d", label="تاريخ الحضور", type="date", value=str(d)), dict(name="sh", label="الوردية", type="select", options=["كل الورديات"] + list(hr.SHIFTS), value=sh or ""), _ff(a)], export_title=f"بيان دخول الموظفين {d}", **G)


def p_delays(a, u):
    y, mo, fac = _p(a); rows = hr.delays(y, mo, fac, a.get("q", "").strip()); s = hr.lateness_stats(y, mo, fac); bk = s["buckets"]; ed = _ed(u)
    tb = table(CODE + [DEPT, ("التاريخ", "date", "d"), ("الوردية", "shift", ""), ("وقت الحضور (البصمة)", "log_in", ""), ("التأخير (دقيقة)", "late", "b"), ("التأخير (قائمة)", lambda r: f"{r['late']} دقيقة" if r["late"] else "بدون تأخير", "s")], [dict(r, rid=f"{r['id']}|{r['date']}") for r in rows], id_key="rid", data=lambda r: dict(t=f"{r['code']} — {r['name']} — {r['date']}", late=r["late"] or 0))
    return ctx("hr_delays", "تسجيل ومتابعة تأخيرات الموظفين", "التأخير = البصمة − ساعة «بدء احتساب التأخير» للوردية (مطابق لماكينة بوابة الأمن). يتجاهل الإذن والمأمورية.", TEAL, [("إجمالي الموظفين", s["total_emps"], INK), ("المتأخرين (1–5)", s["in_1_5"], AMBER), ("بدون تأخير", s["clean"], GREEN), ("إجمالي الدقايق", s["total_minutes"], RED), ("تأخير أول مرة", bk["1"], TEAL), ("تأخير تاني مرة", bk["2"], PURPLE), ("تأخير 3 مرات", bk["3"], "#DB2777"), ("تأخير 4–5+", bk["4"] + bk["5+"], "#991B1B")],
               [tb], banner=([post("⚙ احتساب التأخير تلقائيًا", "calc", "primary"), modal("🕒 ضبط مواعيد الورديات (الحضور/التأخير)", "gt"), modal("➕ تسجيل تأخير", "nw", "green"), post("🧹 تصفير التأخيرات", "reset", "danger", confirm="تصفير كل التأخيرات في الدورة دي؟")] if ed else []) + [REFRESH], filters=_bar(a), search="كود أو اسم الموظف…", lists=dict(emps=_emps()) if ed else {}, export_title="التأخيرات", view=True, view_export=True,
               tools=([modal("✏️ تعديل التأخير", "ed", "primary", row=True, need="اختار سجل من الجدول")] if ed else []) + [PR], modals=[_gate_modal(), dict(id="ed", title="تعديل دقائق التأخير", action="late", row=True, rowtext="{t}", fields=[dict(name="late", label="التأخير (دقيقة)", type="number", min=0, max=600, bind="late", required=True)]), dict(id="nw", title="تسجيل تأخير", action="new", fields=[dict(name="emp", label="الموظف", type="combo", list="emps", required=True, pick=True), dict(name="date", label="التاريخ", type="date", value=str(dt.date.today())), dict(name="late", label="دقائق التأخير", type="number", min=0, max=600, required=True)])] if ed else [])


def a_late(f, u):
    e, _x, d = str(f.get("rid") or "").partition("|"); v = int(num(f.get("late")))
    if not e.isdigit() or not pdate(d) or not 0 <= v <= 600: raise ValueError("السجل أو الدقايق مش مظبوطة")
    hr.set_delay(int(e), pdate(d), v, u.username); return "التأخير اتعدّل ✓"


def a_new_late(f, u):
    v = int(num(f.get("late")))
    if not 0 <= v <= 600: raise ValueError("الدقايق من 0 لـ 600")
    hr.set_delay(_emp(f.get("emp")), pdate(f.get("date"), dt.date.today()), v, u.username); return "اتسجّل التأخير ✓"


def a_calc(f, u): y, mo, _f = _p(f.get("qs") or {}); return f"اتحسب التأخير تلقائيًا لـ {hr.compute_lateness(y, mo)} سجل حضور ✓"
def a_reset(f, u): y, mo, _f = _p(f.get("qs") or {}); hr.reset_lateness(y, mo); return "اتصفّرت التأخيرات ✓"


SC = [("all", "كل الموظفين"), ("factory", "مصنع"), ("dept", "قسم"), ("sub", "قسم فرعي"), ("code", "كود موظف")]


def p_move(a, u):
    ed = _ed(u); tab = "bulk" if a.get("tab") == "bulk" else "abs"; nv = [[(t, f"/p/hr_movement?tab={k}", k == tab) for k, t in (("abs", "تعديل الغياب"), ("bulk", "تحريك جماعي بالنطاق"))]]; H = ("تغيير حركة الموظفين (غياب ← حضور / راحة / غير مكلف)", "تحديد الموظفين الغايبين وتغيير حركتهم، أو تحريك جماعي بالنطاق (مصنع/قسم) ليوم إجازة", TEAL)
    if tab == "abs":
        d1, d2, dr = rng(a, 0); t = dt.date.today(); rows = hr.absence_list(d1 or dt.date(t.year, 1, 1), d2 or t, _fac(a))
        tb = table([("#", "i", "")] + CODE + [DEPT, ("التاريخ", "date", "d"), ("الحركة الحالية", "effect", "s")], [dict(r, i=i) for i, r in enumerate(rows, 1)])
        return ctx("hr_movement", *H, [("عدد أيام الغياب", len(rows), RED)], [tb], navs=nv, hidden=dict(tab=tab), dr=dr, filters=[_ff(a)], banner=[REFRESH], view=True, view_export=True, export_title="حركة وغياب", tools=([modal("✔ تغيير حركة المحدَّد", "mv", "green")] if ed else []) + [PR], modals=[dict(id="mv", title="تغيير حركة المحدَّدين", action="move", fields=[dict(name="to", label="غيّر إلى", type="select", options=["حضور", "راحة", "غير مكلف"])])] if ed else [])
    d = pdate(a.get("d"), dt.date.today()); sc = a.get("sc") if a.get("sc") in dict(SC) else ""; val = a.get("val", "").strip(); oe = a.get("oe") == "1" if "sc" in a else True; rows = hr.preview_bulk_effect(d, sc, val, oe) if sc and (val or sc == "all") else []
    tb = table([("#", "i", "")] + CODE + [DEPT, ("المصنع", "factory", ""), ("الحركة الحالية", "current", "")], [dict(r, i=i) for i, r in enumerate(rows, 1)], id_key=None)
    return ctx("hr_movement", *H, [("المتأثرين", len(rows), TEAL)], [tb], navs=nv, hidden=dict(tab=tab), banner=[REFRESH], view=True, view_export=True, export_title="تحريك جماعي", hint="اختار النطاق فتظهر معاينة المتأثرين، وبعدها دوس «تطبيق».", filters=[dict(name="d", label="اليوم", type="date", value=str(d)), dict(name="sc", label="النطاق", type="select", options=[("", "اختار…")] + SC, value=sc), dict(name="val", label="المصنع/القسم/الكود", type="combo", list="scope", value=val), dict(name="oe", label="اللي ملهمش حركة في اليوم ده بس (موصى به)", type="check", value=oe)],
               lists=dict(scope=hr.factories() + hr.departments()), tools=([modal(f"✔ تطبيق الحركة على {len(rows)} موظف", "bk", "green")] if ed and rows else []) + [PR], modals=[dict(id="bk", title=f"تطبيق حركة جماعية على {len(rows)} موظف يوم {d}", action="bulk", submit="تطبيق الآن", fields=[dict(name="to", label="الحركة", type="select", options=["غير مكلف", "راحة", "حضور", "غياب", "مأمورية"])])] if ed and rows else [])


def a_move(f, u):
    if f.get("to") not in ("حضور", "راحة", "غير مكلف"): raise ValueError("اختار الحركة")
    from sales import db; from sales.models import EmployeeEffect
    with db.session() as s: L = [(x.employee_id, x.date) for i in f.get("ids") or [] if str(i).isdigit() and (x := s.get(EmployeeEffect, int(i))) and x.effect == "غياب"]
    if not L: raise ValueError("اختار موظف واحد على الأقل.")
    for e, d in L: hr.set_effect(e, d, f["to"], user=u.username)
    return f"اتغيّرت حركة {len(L)} سجل إلى «{f['to']}» ✓"


def a_bulk(f, u):
    q = f.get("qs") or {}; sc = q.get("sc"); val = (q.get("val") or "").strip()
    if sc not in dict(SC) or (sc != "all" and not val) or f.get("to") not in ("غير مكلف", "راحة", "حضور", "غياب", "مأمورية"): raise ValueError("حدّد النطاق والحركة")
    n = hr.bulk_set_effect(pdate(q.get("d"), dt.date.today()), f["to"], sc, val, q.get("oe") == "1", user=u.username); return f"✔ اتطبّقت «{f['to']}» على {n} موظف"


def p_out(a, u):
    d = pdate(a.get("d"), dt.date.today()); rows = hr.attendance_today(d, a.get("q", "").strip()); o = sum(1 for r in rows if r["out_time"]); ed = _ed(u, GATE); now = dt.datetime.now().strftime("%H:%M")
    tb = table([("#", "i", "")] + CODE + [DEPT, ("الوردية", "shift", ""), ("وقت الدخول", "log_in", ""), ("تسجيل الخروج", lambda r: "✓ خرج" if r["out_time"] else "— لم يسجّل", "s"), ("وقت الخروج", "out_time", "b")], [dict(r, i=i) for i, r in enumerate(rows, 1)])
    T = lambda act, t: dict(id=act, title=t, action=act, fields=[dict(name="tm", label="وقت الانصراف", type="time", value=now, required=True)])
    return ctx("hr_checkout", "تسجيل انصراف وخروج الموظفين", "حدّد الموظفين، طبّق وقت الانصراف عليهم دفعة واحدة، أو عيّن/ألغِ خروج لكل صف", TEAL, [("إجمالي الحضور", len(rows), TEAL), ("تم تسجيل انصرافهم", o, GREEN), ("بانتظار الانصراف", len(rows) - o, AMBER)], [tb], banner=[REFRESH], filters=[dict(name="d", label="التاريخ", type="date", value=str(d))], search="كود أو اسم الموظف…", view=True, view_export=True, export_title="الحضور والانصراف",
               tools=([modal("⏱ تطبيق الوقت على المحدد", "out_all", "primary"), modal("✔ تعيين خروج للمحدد (اللي ماسجّلش)", "out_new", "green"), post("✖ إلغاء خروج المحدد", "out_no", "danger", need="حدّد موظفين الأول", confirm="إلغاء خروج المحدَّدين؟")] if ed else []) + [PR], modals=[T("out_all", "تطبيق وقت الانصراف على المحدَّد"), T("out_new", "تعيين خروج للي ماسجّلش")] if ed else [])


def _out(mode):
    def f(d, u):
        day = pdate((d.get("qs") or {}).get("d"), dt.date.today()); by = {r["id"]: r for r in hr.attendance_today(day)}; L = [by[int(i)] for i in d.get("ids") or [] if str(i).isdigit() and int(i) in by]
        if not L: raise ValueError("حدّد موظفين الأول")
        t = "" if mode == "no" else _hm(d.get("tm")); L = [r for r in L if mode != "new" or not r["out_time"]]
        for r in L: hr.set_checkout(r["id"], t)
        return f"اتحفظ {len(L)} صف ✓"
    return f


def p_comp(a, u):
    d = pdate(a.get("d"), dt.date.today()); dep = a.get("dep") if a.get("dep") in hr.departments() else "all"; effs = [x for x in hr.effects_all() if x != "لا تغيير"]; kind = a.get("k") if a.get("k") in effs else "all"; md = a.get("md", "det")
    if md == "sec": kind = "حضور"
    x = hr.comprehensive(d, _fac(a), kind, dep); g = lambda k: (lambda r: r["c"].get(k, 0))
    tb = table([("الإدارة / القسم", "dept", "b"), ("إجمالي", "total", "")] + [(l, g(k), "") for l, k in (("حضور", "حضور"), ("غياب", "غياب"), ("سنوي", "يوم سنوي"), ("عارضة", "عارضة"), ("مرضى", "مرضى"), ("مأمورية", "مأمورية"), ("راحة", "راحة"))] + [("تأخير", "late", "")], x.get("grouped", []), id_key=None) if md == "grp" else \
        table([("الكود", "code", "b"), ("اسم الموظف", "name", "r"), ("المصنع", "factory", ""), DEPT, ("القسم الفرعي", "sub", ""), ("الوردية", "shift", ""), ("نوع الحركة", "effect", "b"), ("وقت الدخول", "log_in", ""), ("وقت الانصراف", "out_time", ""), ("مأموريات وأذونات", "mission", ""), ("التأخير", lambda r: r["late"] or "", "")], x["rows"], id_key=None)
    return ctx("hr_comprehensive", "تقرير متابعة حركات وحضور الموظفين الشامل", "تقرير تفصيلي لكافة حركات الموظفين اليومية: الحضور، التأخير، الغياب، المأموريات والأذونات، الإجازات والراحات", TEAL, [("إجمالي القوة", x["total"], TEAL), ("حضور فعلي", x["present"], GREEN), ("غياب", x["absent"], RED), ("مأموريات/أذونات", x.get("missions", 0), BLUE), ("إجازات سنوي/مرضي", x.get("leaves", 0), "#D4A017"), ("راحات أسبوعية", x.get("rests", 0), "#64748B")], [tb], banner=[REFRESH], export_title=f"التقرير الشامل {d}",
               filters=[dict(name="d", label="التاريخ", type="date", value=str(d)), _ff(a), dict(name="dep", label="القسم", type="select", options=["كل الأقسام"] + hr.departments(), value=dep), dict(name="k", label="الحركة", type="select", options=["كل الحركات"] + effs, value=kind), dict(name="md", label="النوع", type="select", options=[("det", "بيان حركات تفصيلي"), ("grp", "إحصائيات مجمعة بالأقسام"), ("sec", "تقرير مكتب الأمن (حضور فقط)")], value=md)], **G)


def p_live(a, u):
    d = hr.live_presence(); v = a.get("v", "in"); rows = d["inside"] if v == "in" else d["left"] if v == "out" else d["inside"] + d["left"]
    return ctx("hr_live", "الحضور اللحظي — من بالداخل الآن", "متابعة لحظية: مين حضر النهاردة وماسجّلش خروج — مجمّع لكل مصنع. يتحدّث مع كل ضربة كارت.", TEAL, [("إجمالي حضور اليوم", d["n_total"], INK), ("بالداخل الآن", d["n_inside"], GREEN), ("سجّلوا خروج", d["n_left"], AMBER), ("عدد المصانع", len(d["factories"]), TEAL)] + [(f"بالداخل — {x['factory']}", x["inside"], TEAL) for x in d["factories"][:8]],
               [table(CODE + [("المصنع", "factory", ""), DEPT, ("الوردية", "shift", ""), ("وقت الحضور", "log_in", ""), ("الحالة", "state", "s"), ("وقت الخروج", "out_time", "")], rows, id_key=None)], banner=[REFRESH], filters=[dict(name="v", label="العرض", type="select", options=[("in", "بالداخل الآن"), ("out", "اللي خرجوا"), ("all", "الكل")], value=v)], export_title="الحضور اللحظي", **G)


def p_bal(a, u):
    rows = hr.leave_balances(a.get("q", "").strip()); f1 = lambda k: (lambda r: f"{r[k]:.1f}")
    return ctx("hr_leave_balances", "أرصدة إجازات الموظفين", "الرصيد السنوي والعارض والمتبقي لكل موظف على رأس العمل", TEAL, [("عدد الموظفين", f"{len(rows):,}", TEAL)], [table([("الكود", "code", "b"), ("اسم الموظف", "name", "r"), DEPT, ("رصيد سنوي", f1("annual_total"), ""), ("متبقي سنوي", f1("annual_left"), "b"), ("رصيد عارض", f1("casual_total"), ""), ("متبقي عارض", f1("casual_left"), "b")], rows, id_key=None, data=lambda r: dict(t=f"{r['code']} — {r['name']}", code=r["code"], annual=r["annual_total"], casual=r["casual_total"]))],
               banner=[REFRESH], search="كود أو اسم الموظف…", export_title="أرصدة الإجازات", view=True, view_export=True, tools=([modal("✏️ تعديل الرصيد", "bl", "primary", row=True, need="اختار موظف")] if _ed(u) else []) + [PR], modals=[dict(id="bl", title="تعديل رصيد الإجازات", action="bal", row=True, rowtext="{t}", fields=[dict(name="code", label="الكود", bind="code", required=True), dict(name="annual", label="رصيد سنوي", type="signed", bind="annual"), dict(name="casual", label="رصيد عارض", type="signed", bind="casual")])] if _ed(u) else [])


def a_bal(f, u):
    x, y = num(f.get("annual")), num(f.get("casual"))
    if x < 0 or y < 0: raise ValueError("الرصيد ماينفعش بالسالب")
    hr.set_balance(_emp(f.get("code")), annual=x, casual=y); hr.log_action("تعديل رصيد إجازات", str(f.get("code")), f"سنوي {x} — عارض {y}", u.username); return "الرصيد اتعدّل ✓"


def p_sheet(a, u):
    t = dt.date.today(); y = int(a["y"]) if str(a.get("y", "")).isdigit() and 2000 < int(a["y"]) < 2100 else t.year; sc = "all" if a.get("sc") == "all" else "annual_casual"; ed = _ed(u); sh = None; cap = warn = None; k = []; tb = []; bl = False; eid = None
    if a.get("emp"):
        try: eid = _emp(a["emp"]); sh = hr.leave_sheet(eid, y, sc)
        except ValueError as x: warn = str(x)
    if sh:
        bl = hr.is_leave_blocked(eid); cap = f"{sh['name']} ({sh['code']}) — {sh['dept']} — {sh['sub']}" + ("   🚫 موقوف صرف إجازات (استنفد رصيده)" if bl else "")
        k = [("الرصيد السنوي الحالي", f"{sh['annual_left']:.2f}", GREEN), ("الرصيد العارض الحالي", f"{sh['casual_left']:.2f}", TEAL), (f"سنوي ({y})", sh["annual_total"], "#D4A017"), ("نصف سنوي", sh["half"], "#CA8A04"), (f"عارضة ({y})", sh["casual_total"], TEAL), ("إجمالي سنوي + عارضة", sh["annual_total"] + sh["casual_total"], INK)]
        tb = [table([("م", "i", ""), ("التاريخ", "date", "d"), ("اليوم", "day", ""), ("نوع الإجازة", "type", "b"), ("الوردية", "shift", ""), ("المسجّل", "by", "")], [dict(r, i=i) for i, r in enumerate(sh["rows"], 1)], title="صحيفة الإجازات", tid="t1", id_key=None),
              table([("السنة", "year", "b"), ("سنوي مستخدم", "annual_used", "n"), ("عارض مستخدم", "casual_used", "n"), ("الإجمالي", "total", "n"), ("متبقي سنوي", "annual_left", "n"), ("متبقي عارض", "casual_left", "n")], hr.leave_year_summary(eid, 2022, t.year), title="ملخص السنوات (2022–الآن)", tid="t2", id_key=None)]
    tb.append(table(CODE + [DEPT, ("السنوي", "annual", "n"), ("العارضة", "casual", "n"), ("البيان / ملاحظات", "note", "r"), ("سجّل بواسطة", "by", ""), ("التاريخ", lambda r: str(r["at"] or "")[:16], "")], hr.leave_reconciles(y), title="سجل إقرار مطابقة الرصيد", tid="t3"))
    act = [post("✔ إقرار مطابقة وترحيل الرصيد", "rec", "green", confirm="تأكيد إقرار مطابقة وترحيل رصيد إجازات الموظف للسنة دي؟"), post("إعادة تفعيل صرف الإجازات" if bl else "🚫 استنفاد الرصيد (إيقاف + إقرار)", "block", "" if bl else "danger", confirm="تسمح بصرف إجازات تاني للموظف ده؟" if bl else "إيقاف صرف الإجازات للموظف ده (استنفد رصيده)؟ هيتمنع تسجيل أي إجازة ليه لحد ما تعيد تفعيله.")] if ed and sh else []
    if sh and bl: act.append(btn("🖨 إقرار استنفاد الرصيد", "", href=f"/hr-ack/{eid}", tab=True))
    return ctx("hr_leave_sheet", "صحيفة الإجازات ومطابقة الأرصدة", "استخراج وطباعة بيان صحيفة الإجازات السنوي والعارضة، وإقرار مطابقة وترحيل الرصيد، ومتابعة من تم تسليمهم.", TEAL, k, tb, caption=cap, warn=warn, banner=act + [REFRESH], filters=[dict(name="emp", label="الموظف", type="combo", list="emps", pick="emps", value=a.get("emp", ""), ph="كود أو اسم الموظف"), dict(name="y", label="السنة", type="select", options=[str(x) for x in range(2022, t.year + 2)], value=str(y)), dict(name="sc", label="نطاق الإجازات", type="select", options=[("annual_casual", "السنوي والعارضة فقط"), ("all", "جميع الإجازات")], value=sc)],
               lists=dict(emps=_emps()), hint=None if sh else "اختار الموظف عشان تظهر صحيفته — تحت سجل الإقرارات.", export_title="صحيفة الإجازات", **G)


def _qe(f): q = f.get("qs") or {}; return _emp(q.get("emp")), int(q.get("y") or dt.date.today().year)
def a_rec(f, u): e, y = _qe(f); hr.leave_reconcile(e, y, "إقرار مطابقة الرصيد", u.username); return "اتسجّل إقرار المطابقة ✓"
def a_block(f, u): e, _y = _qe(f); b = hr.is_leave_blocked(e); hr.set_leave_block(e, not b, u.username); return "اتعاد تفعيل صرف الإجازات ✓" if b else "اتوقف صرف الإجازات — اطبع الإقرار من الزرار فوق"


def install(app):
    F.SCREENS.update(SCR)
    F.BUILD.update(hr_alerts=p_alerts, hr_effects_stats=p_stats, hr_effects_inquiry=p_inq, hr_delays=p_delays, hr_movement=p_move, hr_checkout=p_out, hr_comprehensive=p_comp, hr_live=p_live, hr_leave_balances=p_bal, hr_leave_sheet=p_sheet, gate_machine=p_gate, gate_attendance=p_gatt)
    for k, a, p, fn in (("hr_delays", "late", HR, a_late), ("hr_delays", "new", HR, a_new_late), ("hr_delays", "calc", HR, a_calc), ("hr_delays", "reset", HR, a_reset), ("hr_delays", "times", HR, a_times), ("gate_machine", "times", SEC, a_times), ("gate_machine", "grace", SEC, a_grace), ("hr_movement", "move", HR, a_move), ("hr_movement", "bulk", HR, a_bulk),
                        ("hr_checkout", "out_all", GATE, _out("all")), ("hr_checkout", "out_new", GATE, _out("new")), ("hr_checkout", "out_no", GATE, _out("no")), ("hr_leave_balances", "bal", HR, a_bal), ("hr_leave_sheet", "rec", HR, a_rec), ("hr_leave_sheet", "block", HR, a_block)): F.ACTIONS[(k, a)] = (p, fn)

    @app.route("/hr-ack/<int:eid>")
    def hr_ack(eid):
        u = F._u()
        if not u or not F.can_open(u, "hr_leave_sheet"): return redirect(url_for("home"))
        return "<!doctype html><html dir=rtl lang=ar><meta charset=utf-8><title>إقرار استنفاد الرصيد</title><body onload='print()' style='font-family:Tahoma'>" + (hr.leave_exhausted_ack_html(eid) or "") + "</body></html>"
