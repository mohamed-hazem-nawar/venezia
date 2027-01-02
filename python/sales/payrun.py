"""كشوف الصرف بره المرتب: الإضافي الشهري، التكليف، الحافز، تميز 2/20/3 — من ملفات المستخدم (1-1-2027) بنفس معادلاتها.
الدورة: نسخة كاملة ← نسخة صرف ← بنك/شير البنك ← خزينة المصنع بكشف توقيع ← المحذوفين. (نفس Data/PayRun.cs)"""
import calendar
import datetime as dt
import json
import math
import re
from collections import Counter

from sqlalchemy import delete, select, update

from . import db, hr, services as sv
from .models import (Employee, EmployeeEffect, EmployeeIncomeValue, EmployeeSalary, PayRun as R, PayRunLine as L)

KINDS = [("ot", "الإضافي الشهري"), ("duty", "التكليف"), ("bonus", "الحافز الشهري"), ("calc", "حساب حافز الإنتاج"), ("t2", "تميز 2"), ("t20", "تميز يوم 20"), ("t3", "تميز 3")]
NAMES = dict(KINDS)
DAYS = [("d_abs", "أيام الغياب"), ("d_ann", "أيام السنوي"), ("d_nopay", "بدون أجر"), ("d_sick", "المرضى"), ("d_inj", "الإصابة"), ("d_clin", "العيادة")]
MONTHS = hr._MONTH_AR
CFG = [("tax", "الضريبة العادية %", 10), ("ins", "تأمين العاملين % (0 = من غير تأمين)", 0), ("hours", "ساعات الشهر (القسمة)", 210), ("k_day", "معامل ساعة النهار", 1.35), ("k_night", "معامل ساعة الليل", 1.7),
       ("s1d", "وردية أولى — نهار", 7), ("s1n", "وردية أولى — ليل", 0), ("s2d", "وردية تانية — نهار", 4), ("s2n", "وردية تانية — ليل", 3), ("s3d", "وردية تالتة — نهار", 1), ("s3n", "وردية تالتة — ليل", 7),
       ("abs_pct", "خصم يوم الغياب من الحافز %", 10), ("limit", "أقصى مجموع أيام قبل الحرمان", 6)]
_DEF = {k: d for k, _, d in CFG}
SHIFTS = ["أولى", "تانية", "تالتة", "أولى + تانية", "تانية + تالتة", "أولى + تالتة"]
VARS = ["القيمة", "الأساس", "الساعات", "الخصم"]
FILE, HAND = "ملف", "يدوي"                     # مصدر أيام سطر الحافز لو مش من المؤثرات
NUM = {"base", "h1", "h2", "h3", "amount"} | {k for k, _ in DAYS}
_NS = {"synchronize_session": False}


def _audit(u, a, t="", d=""):
    from . import audit
    audit.log(u, a, t, details=d)


def _js(key):
    try: return json.loads(sv.get_setting(key, "") or "null")
    except ValueError: return None


def _d(o): return {c.name: getattr(o, c.name) for c in o.__table__.columns}


# ------------------------------------------------------------------ الكشف ومعاملاته
def runs(kind, y, m=None):
    with db.session() as s:
        q = select(R).where(R.kind == kind, R.year == y)
        if m: q = q.where(R.month == m)
        return [_d(r) for r in s.scalars(q.order_by(R.month, R.id))]


def run(rid):
    with db.session() as s:
        r = s.get(R, rid)
        if not r: raise ValueError("الكشف مش موجود")
        return _d(r)


def cfg_of(kind):
    """معاملات كل نوع: الضريبة والتأمين للكل، والباقي اللي يخصه."""
    ok = lambda k: k == "tax" or k == "ins" and kind not in ("bonus", "ot") or k == "hours" and kind in ("ot", "duty") or kind == "ot" and (k.startswith("k_") or k[0] == "s") or kind == "bonus" and k in ("abs_pct", "limit")
    return [x for x in CFG if ok(x[0])]


def _chk(v):
    for k, x in v.items():
        if k == "hours" and x <= 0: raise ValueError("ساعات الشهر لازم تبقى أكبر من صفر")
        if k in ("tax", "ins", "abs_pct") and not 0 <= x <= 100: raise ValueError("النسبة من 0 لـ 100")


def defaults(kind): j = _js("pr_cfg_" + kind) or {}; return {k: float(j.get(k, d)) for k, _, d in cfg_of(kind)}


def set_defaults(kind, v, user):
    """معاملات الكشوف الجديدة. الكشوف القديمة بتفضل بالنسب اللي اتصرفت بيها."""
    _chk(v); sv.set_settings({"pr_cfg_" + kind: json.dumps(v)}); _audit(user, "تعديل معاملات الحساب", NAMES[kind], "، ".join(f"{l}: {v[k]:g}" for k, l, _ in cfg_of(kind) if k in v))


def _j(r):
    try: x = json.loads(r["params"] or "{}"); return x if isinstance(x, dict) else {}
    except ValueError: return {}


def P(r, k):
    try: return float(_j(r).get(k, _DEF.get(k, 0)))
    except (TypeError, ValueError): return float(_DEF.get(k, 0))


def _save_j(rid, j):
    with db.session() as s: s.execute(update(R).where(R.id == rid).values(params=json.dumps(j, ensure_ascii=False))); s.commit()


def set_p(rid, v):
    r = run(rid); j = _j(r); _chk(v); j.update(v)
    if r["kind"] == "calc" and "qty" in v: j["tbl"] = bonus_table()
    _save_j(rid, j)


def new(kind, y, m, title="", user=""):
    """التكليف ممكن يبقى أكتر من واحد في الشهر (كل مناسبة لوحدها)، والباقي كشف واحد للشهر."""
    title = (title or "").strip(); l = runs(kind, y, m)
    if kind == "duty":
        if not title: raise ValueError("اكتب اسم التكليف (زي: ذكرى انتصارات أكتوبر 8-10)")
        if any(r["title"] == title for r in l): raise ValueError("فيه تكليف بنفس الاسم في الشهر ده")
    elif l: return l[0]["id"]
    with db.session() as s:
        r = R(kind=kind, year=y, month=m, title=title[:150], params="" if kind == "calc" else json.dumps(defaults(kind)), created_by=user); s.add(r); s.commit(); rid = r.id
    _audit(user, "كشف صرف جديد", NAMES[kind], f"{title} {m}/{y}".strip()); return rid


def remove_run(rid, user):
    r = run(rid)
    with db.session() as s: s.execute(delete(L).where(L.run_id == rid)); s.execute(delete(R).where(R.id == rid)); s.commit()
    _audit(user, "حذف كشف صرف", NAMES[r["kind"]], f"{r['title']} {r['month']}/{r['year']}".strip())


def title_of(r):
    t = f"{MONTHS[r['month']]} {r['year']}"; return f"تكليف {r['title']} — {t}" if r["kind"] == "duty" else f"{NAMES[r['kind']]} — {t}"


# ------------------------------------------------------------------ حافز الإنتاج: حساب النسبة (ملف «حافز جديد»)
_TBL = dict(Base=65.0, Step=12000.0, Daily=[28000, 31144.1, 33311.1, 35478.1, 37645.1, 39811.1, 41978.1, 44145.1], At=[108000, 132000, 156000, 192000, 252000, 312000, 372000, 432000])


def _tbl(j): return j if isinstance(j, dict) and len(j.get("Daily") or []) > 1 and len(j["Daily"]) == len(j.get("At") or []) else dict(_TBL)
def bonus_table(): return _tbl(_js("pr_bonus_tbl"))
def table_of(r): j = _j(r).get("tbl"); return _tbl(j) if j else None


def set_bonus_table(t, user):
    if not 0 < t["Base"] < 100 or t["Step"] < 0: raise ValueError("أساس الفرز من 1 لـ 99، والزيادة مش بالسالب")
    for i, (d, a) in enumerate(zip(t["Daily"], t["At"])):
        if d <= 0 or a < 0 or i and d <= t["Daily"][i - 1]: raise ValueError(f"شريحة {i + 1}: المتوسط اليومي لازم يبقى أكبر من اللي قبله")
    sv.set_settings({"pr_bonus_tbl": json.dumps(t)}); _audit(user, "تعديل جدول حافز الإنتاج", f"أساس {t['Base']:g}% — زيادة {t['Step']:g}", " | ".join(f"{a:g}={b:g}" for a, b in zip(t["Daily"], t["At"])))


def bonus(qty, sort, glaze, disc, salaries, tbl=None):
    """النسبة = (حافز الإنتاج + زيادة الفرز + وفر الجليز − خصم الفرز الرابع) ÷ إجمالي المرتبات. بالجدول دايمًا (السطر من الكمية والعمود من
    الفرز + فرق الكمية بين السطرين)، والتناسب بس لو الكمية أقل من أول سطر — قرار المستخدم 1-1-2027."""
    if 0 < sort <= 1: sort *= 100
    T = tbl or bonus_table(); up = sort - T["Base"]; step = T["Step"] * up / 5; b = [(d * 30, a) for d, a in zip(T["Daily"], T["At"])]; msg = ""; p2 = g2 = 0.0
    if qty <= 0: msg = "اكتب كمية الإنتاج"
    elif up < 0: msg = f"الفرز الأول {sort:g}% أقل من {T['Base']:g}% — الجدول مفيهوش شريحة ليه، فزيادة الفرز صفر"
    if up < 0: step = 0.0
    if qty < b[0][0]: prod = qty * b[0][1] / b[0][0]; grade = step / b[0][0] * qty
    else:
        i = 0
        while i < len(b) - 2 and qty >= b[i + 1][0]: i += 1
        fr = (qty - b[i][0]) / (b[i + 1][0] - b[i][0]); prod = b[i][1]; grade = step; p2 = (b[i + 1][1] - b[i][1]) * fr; g2 = T["Step"] * (max(0.0, up) % 5) / 5 * fr
    tot = 0.0 if qty <= 0 else prod + grade + p2 + g2 + glaze - disc
    return dict(up=max(0.0, up), base_sort=T["Base"], prod=prod + p2, grade=grade + g2, glaze=glaze - disc, total=tot, pct=tot / salaries * 100 if salaries > 0 else 0.0, msg=msg)


def bonus_of(r): return bonus(*(P(r, k) for k in ("qty", "sort", "glaze", "disc", "salaries")), table_of(r))
def pct(r): return P(r, "pct_manual")          # المستخدم بيكتبها بنفسه — مفيش ربط أوتوماتيك بالحساب


def calcs(y): return [dict(bonus_of(r), id=r["id"], month=r["month"], ml=MONTHS[r["month"]], qty=P(r, "qty"), sort=P(r, "sort"), salaries=P(r, "salaries")) for r in runs("calc", y)]


# ------------------------------------------------------------------ معادلة الضريبة
_DIG = str.maketrans("٠١٢٣٤٥٦٧٨٩٫×÷−٪،", "0123456789.*/-%,")


def ph(t):
    """نص موحّد للمقارنة: من غير مسافات ولا تشكيل ولا همزات ولا «ال» في الأول."""
    t = re.sub(r"[\s\u0640\u064b-\u0652\u200e\u200f]+", "", str(t if t is not None else "")).lower().translate(str.maketrans("أإآىةؤئ", "ااايهوي")); return t[2:] if t.startswith("ال") else t


def evaluate(f, var):
    """معادلة بسيطة: + − × ÷ وأقواس و% وأكبر()/أقل() والكلمات القيمة/الأساس/الساعات/الخصم. زي: (القيمة − 300) × 10%"""
    s = (f or "").strip().lstrip("=").translate(_DIG); p = 0
    if not s: raise ValueError("اكتب المعادلة")

    def eat(c):
        nonlocal p
        while p < len(s) and s[p].isspace(): p += 1
        if p < len(s) and s[p] == c: p += 1; return True
        return False

    def bad(): return ValueError(f"المعادلة «{f}» مش مفهومة عند: {s[p:] or 'آخرها'}")

    def add():
        v = mul()
        while True:
            if eat("+"): v += mul()
            elif eat("-"): v -= mul()
            else: return v

    def mul():
        v = un()
        while True:
            if eat("*"): v *= un()
            elif eat("/"):
                d = un()
                if d == 0: return 0.0
                v /= d
            else: return v

    def un():
        if eat("-"): return -un()
        v = at()
        while eat("%"): v /= 100
        return v

    def at():
        nonlocal p
        if eat("("):
            v = add()
            if not eat(")"): raise bad()
            return v
        m = re.match(r"\d+(\.\d+)?|\.\d+", s[p:])
        if m: p += m.end(); return float(m.group())
        m = re.match(r"[^\W\d]+", s[p:])
        if not m: raise bad()
        p += m.end(); w = ph(m.group())
        if w in ("اكبر", "اقل", "max", "min"):
            if not eat("("): raise bad()
            v = [add()]
            while eat(","): v.append(add())
            if not eat(")"): raise bad()
            return max(v) if w in ("اكبر", "max") else min(v)
        x = var(w)
        if x is None: raise ValueError(f"«{m.group()}» مش معروفة في المعادلة — المتاح: {'، '.join(VARS)}")
        return x
    o = add(); eat("\0")
    if p < len(s): raise bad()
    return o


def _var(r, w):
    return r["gross"] if w == "قيمه" else r["base"] if w in ("اساس", "شامل", "شهري", "اجر") else r["hours"] if w == "ساعات" else r["ded"] if w == "خصم" else None


# ------------------------------------------------------------------ الحساب
def day_map(t):
    """{اليوم: (نهار، ليل)}"""
    try: j = json.loads(t) if t and t[0] == "{" else {}
    except ValueError: return {}
    return {int(k): (float(v[0]), float(v[1])) for k, v in j.items() if str(k).isdigit() and isinstance(v, list) and len(v) == 2}


def day_json(d): d = {str(k): [a, b] for k, (a, b) in sorted(d.items()) if a or b}; return json.dumps(d) if d else ""


def shift_hours(r, name):
    """تقسيم ساعات الوردية نهار/ليل؛ الورديتين بيتجمعوا (أولى+تانية 11 و3)."""
    ix = {"أولى": 1, "تانية": 2, "تالتة": 3}; l = [ix[x.strip()] for x in name.split("+") if x.strip() in ix]; return sum(P(r, f"s{i}d") for i in l), sum(P(r, f"s{i}n") for i in l)


def r2(v): return math.copysign(math.floor(abs(v) * 100 + .5 + 1e-7) / 100, v)


def calc(x, r):
    """بيحسب سطر واحد من مدخلاته (مابيتخزنش): الساعات والقيمة والخصم والضريبة والصافي والموقف."""
    k = r["kind"]; b = x["base"] or 0; ded = 0.0; x.update(hours=0.0, total_days=0.0, deprived=False, day=0.0, night=0.0)
    if k == "ot":
        m = day_map(x["days"]); d = sum(a for a, _ in m.values()) + (x["h3"] or 0); n = sum(a for _, a in m.values()); h = d * P(r, "k_day") + n * P(r, "k_night"); x.update(day=d, night=n, hours=h); g = b * h / P(r, "hours")
    elif k == "duty": h = x["hours"] = (x["h1"] or 0) + (x["h2"] or 0) + (x["h3"] or 0); g = b * h / P(r, "hours")
    elif k == "bonus":
        g = b * pct(r) / 100; ded = min(1.0, (x["d_abs"] or 0) * P(r, "abs_pct") / 100) * g; t = x["total_days"] = sum(x[c] or 0 for c, _ in DAYS); x["deprived"] = t > P(r, "limit") + 1e-9
    else: g = x["amount"] or 0
    x.update(gross=g, ded=ded, tax_err=""); md = x["tax_mode"] or ""; tv = x["tax_val"] or 0; tax = 0.0
    if md == "man": tax = tv
    elif md == "pct": tax = g * tv / 100
    elif md == "f":
        try: tax = evaluate(x["tax_f"], lambda w: _var(x, w))
        except ValueError as e: x["tax_err"] = str(e)
    elif md != "zero": tax = g * P(r, "tax") / 100
    ins = 0.0 if k in ("bonus", "ot") else g * P(r, "ins") / 100; net = r2(g - tax - ins - ded); dep = x["deprived"]           # الحافز من غير تأمين: التأمين بيتخصم في المرتب
    x.update(tax=tax, ins=ins, net=0.0 if dep else net, tax_l={"zero": "معفي الشهر ده", "man": "بالإيد", "pct": f"{tv:g}%", "f": "⚠ معادلة غلط" if x["tax_err"] else "معادلة"}.get(md, f"{P(r, 'tax'):g}%"),
             st="يتحرم" if dep else "سالب" if net < 0 else "—" if net == 0 else "يتصرف"); return x


def preview(x, r, v): return calc({**x, **v}, r)


def lines(rid, q="", factory="all", view="active", r=None):
    r = r or run(rid)
    with db.session() as s:
        fac = dict(s.execute(select(Employee.id, Employee.factory)).all()); l = [_d(x) for x in s.scalars(select(L).where(L.run_id == rid))]
    q = (q or "").strip(); out = []
    for x in l:
        if view != "all" and bool(x["removed"]) != (view == "removed"): continue
        x["factory"] = fac.get(x["employee_id"], "") or ""
        if factory not in ("", "all", "كل المصانع") and x["factory"] != factory or q and q not in x["code"] and q not in x["name"] and q not in x["dept"]: continue
        x["pay_method"] = "مصنع" if hr._is_treasury(x["pay_method"]) else "بنك"; out.append(calc(x, r))
    return sorted(out, key=lambda x: x["code"])


# ------------------------------------------------------------------ التعديل
def set_values(ids, v):
    for k, x in v.items():
        if k in NUM:
            if float(x) < 0: raise ValueError("مينفعش رقم بالسالب")
        elif k not in ("note", "pay_method", "days"): raise ValueError("العمود ده محسوب — مش بيتعدّل")
    if not v: return
    v = dict(v)
    if "pay_method" in v: v["pay_method"] = "مصنع" if hr._is_treasury(v["pay_method"]) else "بنك"
    if "note" in v: v["note"] = str(v["note"])[:200]
    _upd(ids, v)


def _upd(ids, v):
    ids = list(ids)
    with db.session() as s:
        for i in range(0, len(ids), 500): s.execute(update(L).where(L.id.in_(ids[i:i + 500])).values(**v).execution_options(**_NS))
        s.commit()


def _chk_day(d):
    if any(a < 0 or b < 0 or a + b > 24 for a, b in d): raise ValueError("ساعات اليوم الواحد من 0 لـ 24")


def set_days(lid, d): _chk_day(d.values()); _upd([lid], dict(days=day_json(d)))


def set_day(rid, day, l, user):
    """ساعات يوم واحد لمجموعة موظفين [(سطر، نهار، ليل)] — باقي أيامهم مابتتلمسش."""
    r = run(rid)
    if r["kind"] != "ot": raise ValueError("ساعات الأيام للإضافي بس")
    if not 1 <= day <= calendar.monthrange(r["year"], r["month"])[1]: raise ValueError(f"يوم {day} مش في الشهر ده")
    _chk_day([(a, b) for _, a, b in l])
    with db.session() as s:
        for i, a, b in l:
            x = s.get(L, i)
            if x and x.run_id == rid: m = day_map(x.days); m[day] = (a, b); x.days = day_json(m)
        s.commit()
    _audit(user, "ساعات إضافي ليوم", title_of(r), f"يوم {day} — {len(l)} موظف"); return len(l)


def set_tax(rid, ids, mode, val, f, user):
    """الضريبة لسطور الكشف ده بس: "" = النسبة العادية، pct، man، f معادلة، zero."""
    ids = list(ids)
    if mode not in ("", "pct", "man", "f", "zero"): raise ValueError("طريقة الضريبة مش معروفة")
    if mode in ("pct", "man") and val < 0 or mode == "pct" and val > 100: raise ValueError("قيمة الضريبة مش مظبوطة")
    if mode == "f": evaluate(f, lambda w: _var(dict(gross=1000.0, base=1000.0, hours=10.0, ded=0.0), w))
    _upd(ids, dict(tax_mode=mode, tax_val=val if mode in ("pct", "man") else 0, tax_f=(f or "").strip()[:200] if mode == "f" else "")); r = run(rid)
    _audit(user, "تعديل ضريبة كشف صرف", f"{NAMES[r['kind']]} {r['month']}/{r['year']}", f"{len(ids)} موظف — " + {"": "النسبة العادية", "pct": f"{val:g}%", "man": f"{val:g} جنيه", "zero": "معفي"}.get(mode, f)); return len(ids)


def set_removed(ids, on): _upd(ids, dict(removed=on))


def _base(s, kind):
    c = {"bonus": "shahri", "t2": "tamayoz2", "t20": "tamayoz20", "t3": "tamayoz3"}.get(kind, "shamel"); return dict(s.execute(select(EmployeeSalary.employee_id, getattr(EmployeeSalary, c))).all())


def _line(rid, e, **v): return L(run_id=rid, employee_id=e.id, code=e.code, name=(e.name or "")[:150], dept=(e.form_emp or "")[:150], pay_method=e.pay_method or "", **v)


def prepare(rid):
    """تجهيز الكشف: كل موظف على رأس العمل مش موجود فيه، بالأساس من «مرتبات واستحقاقات العاملين». التميز: اللي ليه مبلغ بس."""
    k = run(rid)["kind"]; tz = k[0] == "t"; n = 0
    with db.session() as s:
        by = {e.code: e.id for e in s.scalars(select(Employee))}
        for x in s.scalars(select(L).where(L.run_id == rid, L.employee_id == 0)): x.employee_id = by.get(x.code, 0)
        s.flush(); have = set(s.scalars(select(L.employee_id).where(L.run_id == rid))); b = _base(s, k)
        for e in s.scalars(select(Employee).where(Employee.status != "suspended_final")):
            v = b.get(e.id) or 0
            if e.id in have or tz and not v: continue
            s.add(_line(rid, e, **{"amount" if tz else "base": v})); n += 1
        s.commit()
    return n


def add(rid, eid):
    k = run(rid)["kind"]
    with db.session() as s:
        if s.scalar(select(L.id).where(L.run_id == rid, L.employee_id == eid).limit(1)): raise ValueError("الموظف ده موجود في الكشف")
        s.add(_line(rid, s.get(Employee, eid), **{"amount" if k[0] == "t" else "base": _base(s, k).get(eid) or 0})); s.commit()


# ------------------------------------------------------------------ تاريخ التكليف والثالثات
def span(r):
    j = _j(r)
    try: return dt.date.fromisoformat(j["d1"]), dt.date.fromisoformat(j["d2"])
    except (KeyError, TypeError, ValueError): return None


def _span_chk(a, b):
    if b < a: raise ValueError("تاريخ «إلى» قبل تاريخ «من»")
    if (b - a).days > 15: raise ValueError("التكليف أكتر من 16 يوم — راجع التواريخ")


def set_span(rid, a, b, user):
    _span_chk(a, b); r = run(rid); _save_j(rid, {**_j(r), "d1": a.isoformat(), "d2": b.isoformat()}); _audit(user, "تاريخ التكليف", title_of(r), f"{a:%d/%m/%Y}" + ("" if a == b else f" → {b:%d/%m/%Y}"))


def new_duty(y, m, title, a, b, user): _span_chk(a, b); i = new("duty", y, m, title, user); set_span(i, a, b, user); return i


def duty_days():
    """أيام التكليف المتسجلة {التاريخ: المناسبة} من كل كشوف التكليف."""
    o = {}
    with db.session() as s: l = [_d(r) for r in s.scalars(select(R).where(R.kind == "duty"))]
    for r in l:
        x = span(r)
        if x:
            for i in range((x[1] - x[0]).days + 1): o[x[0] + dt.timedelta(days=i)] = r["title"]
    return o


def skip_text(r): return str(_j(r).get("skip") or "")


def skip_days(t, y, m, strict=True):
    """أرقام أيام الشهر اللي تتشال من الثالثات («6 7 25»)."""
    o = []; n = calendar.monthrange(y, m)[1]
    for x in re.split(r"[,،\s\-/و.]+", (t or "").translate(_DIG)):
        if not x: continue
        if x.isdigit() and 1 <= int(x) <= n: o.append(dt.date(y, m, int(x)))
        elif strict: raise ValueError(f"«{x}» مش يوم في الشهر")
    return o


def _stamp(j, user): j["fx_at"] = f"{dt.datetime.now():%Y-%m-%d %H:%M}"; j["fx_by"] = user; return j
def fx_info(r): j = _j(r); return str(j.get("fx_at") or ""), str(j.get("fx_by") or "")


def thirds(rid, no_fri, user, skip=""):
    """ساعة لكل ليلة حضور في الوردية الثالثة في شهر الكشف ← عمود «ثالثات». أيام التكليف والعطلات مابتتحسبش. اللي له ليالي ومش في الكشف بيتضاف.
    بيرجّع (موظفين، ساعات، اتضافوا، الأيام اللي اتشالت)."""
    r = run(rid)
    if r["kind"] != "ot": raise ValueError("الثالثات للإضافي بس")
    y, m = r["year"], r["month"]; off = sorted({d for d in duty_days() if (d.year, d.month) == (y, m)} | set(skip_days(skip, y, m)))
    t = {x["code"]: x["hours"] for x in hr.third_shift_report(y, m, exclude_fridays=no_fri, exclude_dates=off)["rows"]}
    if not t: raise ValueError(f"مفيش ولا ليلة حضور في الوردية الثالثة في {m}/{y} — سجّل الورديات والحضور الأول" + (" (أيام التكليف والعطلات مش محسوبة)" if off else ""))
    with db.session() as s: have = set(s.scalars(select(L.code).where(L.run_id == rid))); ids = dict(s.execute(select(Employee.code, Employee.id)).all())
    miss = [c for c in t if c not in have]
    for c in miss: add(rid, ids[c])
    n = 0
    with db.session() as s:
        for x in s.scalars(select(L).where(L.run_id == rid)): x.h3 = t.get(x.code, 0); n += x.h3 > 0
        s.get(R, rid).params = json.dumps(_stamp({**_j(r), "skip": (skip or "").strip()}, user), ensure_ascii=False); s.commit()
    h = sum(t.values()); _audit(user, "سحب الثالثات للإضافي", title_of(r), f"{n} موظف — {h:g} ساعة" + (" — من غير الجُمَع" if no_fri else "") + (" — من غير أيام: " + "، ".join(str(d.day) for d in off) if off else "")); return n, h, len(miss), off


def effects(rid, user, only=None, keep_hand=True):
    """«جلب المؤثرات» للحافز: صورة ثابتة من مؤثرات الدورة (21 لـ 20) وقت ما الزرار يتداس، ومابتتغيرش لوحدها."""
    r = run(rid); a, b = hr.cycle_bounds(r["year"], r["month"])[:2]; g = {}; pick = set(only) if only else None; n = 0
    with db.session() as s:
        for e, f in s.execute(select(EmployeeEffect.employee_id, EmployeeEffect.effect).where(EmployeeEffect.date >= a, EmployeeEffect.date <= b)): g.setdefault(e, Counter())[f] += 1
        for x in s.scalars(select(L).where(L.run_id == rid)):
            if not x.employee_id or keep_hand and x.days == HAND or pick is not None and x.id not in pick: continue
            c = g.get(x.employee_id) or Counter(); v = dict(d_abs=c["غياب"], d_ann=c["يوم سنوي"] + .5 * c["نصف يوم سنوي"], d_nopay=c["بدون أجر"] + .5 * c["نصف يوم بدون أجر"], d_sick=c["مرضى"], d_inj=c["إصابة"], d_clin=c["عيادة"])
            if x.days == "" and all((getattr(x, k) or 0) == z for k, z in v.items()): continue
            x.days = ""
            for k, z in v.items(): setattr(x, k, float(z))
            n += 1
        if pick is None: s.get(R, rid).params = json.dumps(_stamp(_j(r), user), ensure_ascii=False)
        s.commit()
    _audit(user, "جلب المؤثرات للحافز", title_of(r), f"من {a:%d/%m/%Y} لـ {b:%d/%m/%Y} — اتغيّر {n} موظف"); return n, a, b


# ------------------------------------------------------------------ جلب الضريبة (تميز 2 / 20 / 3)
def link_tax(rid, user, only=None):
    """الضريبة مرة واحدة بالشرايح على كل اللي الموظف بيقبضه في «إجمالي الدخل»، وهنا نصيب الكشف ده منها. (جابت كام، المجموع، مالهمش أرقام)"""
    r = run(rid); col = {"t2": "tax_t2", "t20": "tax_t20", "t3": "tax_t3"}.get(r["kind"])
    if not col: raise ValueError("جلب الضريبة هنا للتميز 2 و20 و3 بس")
    cfg = hr.tax_config(); pick = set(only) if only else None; n = miss = 0; tot = 0.0
    with db.session() as s:
        inc = {}
        for e, k, v in s.execute(select(EmployeeIncomeValue.employee_id, EmployeeIncomeValue.field_key, EmployeeIncomeValue.value)): inc.setdefault(e, {})[k] = v or 0
        for x in s.scalars(select(L).where(L.run_id == rid, L.removed == False)):  # noqa: E712
            if pick is not None and x.id not in pick: continue
            w, t = hr.tax_share(inc.get(x.employee_id, {}), cfg, col)
            if not w: miss += bool(x.amount); continue
            tot += t; x.tax_mode, x.tax_val, x.tax_f = "man", t, ""; n += 1
        s.commit()
    _audit(user, "جلب الضريبة لصرف التميز", title_of(r), f"{n} موظف — {tot:,.2f}"); return n, tot, miss


# ------------------------------------------------------------------ الاستيراد من ملفات المستخدم
def _tx(v): return "" if v is None else str(int(v)) if isinstance(v, float) and v == int(v) else str(v).strip()
def _fl(v): return sv._f(v) if v not in (None, "") and not str(v).startswith("#") else 0.0


def _rows(ws, width=130):
    """صفوف الشيت كخلايا — بيقف بعد 400 صف فاضي ورا بعض (ملفات فيها مليون صف متنسّق فاضي)."""
    out = []; blank = 0
    for r in ws.iter_rows(max_col=width):
        if any(c.value not in (None, "") for c in r): blank = 0
        else:
            blank += 1
            if blank > 400: break
        out.append(r)
    return out


def _cell(r, c): return r[c - 1].value if c and c <= len(r) else None


def _code_col(rows): return next((c for c in range(1, 13) if rows and ph(_cell(rows[0], c)) in ("كود", "كودالموظف")), 0)


def importer(rid, user):
    """ملف الإضافي / التكليف / الحافز / التميز زي ما هو: الشيت الكامل، والبنك/الخزينة من شيتاتهم أو من لون الكود، والمحذوفين احتياطي."""
    def go(path, apply):
        import openpyxl
        r = run(rid); k = r["kind"]; errors, pre, warn = [], [], []; new_ = upd = 0
        try: wb = openpyxl.load_workbook(path, read_only=True, data_only=True)
        except Exception: raise ValueError("الملف مش إكسل سليم (xlsx / xlsm)")
        S = {w.title: _rows(w) for w in wb.worksheets}; nm = {t: ph(t) for t in S}
        main = next((t for n in ("نسخةكاملة", "الاصل", "مجمع", "نسخةصرفكاملة") for t in S if nm[t] == ph(n) and _code_col(S[t])), None) or next((t for t in S if _code_col(S[t])), None)
        if main is None: raise ValueError("مالقيتش شيت فيه عمود «كود»")
        rows = S[main]; code = _code_col(rows); H = {c: _tx(x.value) for c, x in enumerate(rows[0], 1) if _tx(x.value)}
        st = lambda *n: next((c for x in n for c, h in H.items() if ph(h).startswith(x)), 0)
        cn, cd, ct, cg = st("اسم"), st("قسم"), st("ضريبه"), st("قيمه"); cb = {"ot": st("اجر", "شامل"), "duty": st("شامل", "اجر"), "bonus": st("شهري")}.get(k) if k in ("ot", "duty", "bonus") else st("مبلغ", "تميز", "اجمالي"); c3 = st("ثالثات", "منهاثالثات") if k == "ot" else 0
        if not cb: raise ValueError(f"مالقيتش عمود {dict(ot='«الاجر»', duty='«شامل»', bonus='«شهرى»').get(k, '«المبلغ»')} في شيت «{main.strip()}» — اتأكد إن ده ملف {NAMES[k]}")
        dn = lambda h: int(re.sub(r" ن$", "", h)) if re.sub(r" ن$", "", h).isdigit() and 1 <= int(re.sub(r" ن$", "", h)) <= 31 else 0
        days = [(dn(h), c) for c, h in H.items() if dn(h) and (not c3 or c < c3)] if k == "ot" else []
        if k == "ot" and not days: raise ValueError("مالقيتش أعمدة الأيام (1 لـ 31) في الملف")
        sh = [st("ورديهاولي"), st("ورديهثانيه", "ورديهتانيه"), st("ورديهثالثه", "ورديهتالته")] if k == "duty" else []
        dc = [("d_abs", st("ايامالغياب")), ("d_ann", st("ايامالسنوي")), ("d_nopay", st("بدوناجر")), ("d_sick", st("مرضي")), ("d_inj", st("اصابه")), ("d_clin", st("عياده"))] if k == "bonus" else []
        cm = next((c for c, h in H.items() if ph(h) in ("صرف", "طريقهالصرف")), 0); cat = st("نسبه", "تصنيف") if k == "bonus" else 0; codes = lambda t: [x for x in (_tx(_cell(z, _code_col(S[t]) or 1)) for z in S[t]) if x.isdigit()]; meth, gone = {}, set()
        for t, n in nm.items():
            m = "بنك" if n.startswith(("شيرالبنك", "شيربنك", "بنك")) else "مصنع" if n.startswith(("خزينه", "خزنه", "كشفخزينه")) else ""
            if m: meth.update(dict.fromkeys(codes(t), m))
            if n.startswith("محذوفيناحتياطي") or n.startswith("المحذوفيناحتياطي"): gone.update(codes(t))          # «المحذوفين احتياطي» = مايتصرفلهمش الشهر ده
        tx = P(r, "tax"); seen, rate = set(), []; F = lambda z, c: _fl(_cell(z, c))
        with db.session() as s:
            emp = {e.code: e for e in s.scalars(select(Employee))}; old = {x.code: x for x in s.scalars(select(L).where(L.run_id == rid))}
            for n, z in enumerate(rows[1:], 2):
                c = _tx(_cell(z, code))
                if not c.isdigit(): continue
                if c in seen: errors.append(f"سطر {n}: كود {c} مكرر في الملف — اتاخد الأول بس"); continue
                seen.add(c); e = emp.get(c); name = e.name if e else _tx(_cell(z, cn)); dept = e.form_emp if e else _tx(_cell(z, cd)); b = F(z, cb); v = {}
                if not e: warn.append(f"⚠ كود {c} — {name}: مش في التسكين، هيتصرفله بالاسم اللي في الملف")
                if b < 0: errors.append(f"سطر {n}: كود {c} المبلغ بالسالب"); continue
                if k == "ot":
                    m = {d: (F(z, q), F(z, q + 1)) for d, q in days}; v.update(days=day_json(m), h3=F(z, c3), base=b); g = b * ((sum(a for a, _ in m.values()) + v["h3"]) * P(r, "k_day") + sum(a for _, a in m.values()) * P(r, "k_night")) / P(r, "hours")
                elif k == "duty": v.update(base=b, **{f"h{i + 1}": F(z, q) for i, q in enumerate(sh)}); g = b * (v["h1"] + v["h2"] + v["h3"]) / P(r, "hours")
                elif k == "bonus":
                    t = _tx(_cell(z, cat)); v.update(base=b, days=FILE, cat="" if t == "0" else t[:40], **{f: F(z, q) for f, q in dc}); g = F(z, cg)
                    if b > 0 and g > 0: rate.append(round(g / b * 100, 4))
                else: v["amount"] = g = b
                if ct:
                    t = F(z, ct); v["tax_mode"], v["tax_val"] = ("", 0.0) if not g and not t or abs(t - g * tx / 100) < .006 else ("zero", 0.0) if t == 0 else ("man", round(t, 2)); v["tax_f"] = ""
                    if v["tax_mode"]: warn.append(f"• {c} — {name}: " + ("من غير ضريبة في الملف" if t == 0 else f"ضريبة {t:,.2f} بدل {g * tx / 100:,.2f}"))
                ms = _tx(_cell(z, cm)); cell = z[code - 1]; filled = bool(getattr(cell, "fill", None) is not None and cell.fill.fill_type)
                v["pay_method"] = ("مصنع" if hr._is_treasury(ms) else "بنك") if ms else meth.get(c) or ("بنك" if filled else (e.pay_method if e else "") or "مصنع")
                x = old.get(c)
                if x:
                    upd += 1
                    for f, q in v.items(): setattr(x, f, q)
                    if c in gone: x.removed = True
                else:
                    new_ += 1
                    if c in gone: v["removed"] = True; warn.append(f"• {c} — {name}: في «المحذوفين احتياطي»، هيروح للمحذوفين")
                    s.add(L(run_id=rid, employee_id=e.id if e else 0, code=c, name=(name or "")[:150], dept=(dept or "")[:150], **v))
                pre.append(f"{'✎' if x else '＋'} {c} — {name} — {g:,.2f}")
            for c in sorted(set(meth) - seen): errors.append(f"كود {c}{' — ' + emp[c].name if c in emp else ''}: موجود في شيت البنك أو الخزينة ومش في «{main.strip()}» — ماتضافش، ضيفه من «➕ إضافة موظف»")
            pc = Counter(rate).most_common(1)[0][0] if rate else 0
            if pc: pre.insert(0, f"النسبة في الملف: {pc:g}% — هتتسجل نسبة الحافز للشهر ده")
            if not new_ + upd: raise ValueError("مفيش موظفين في الملف")
            s.commit() if apply else s.rollback()
        if apply:
            if pc: set_p(rid, dict(pct_manual=pc))
            _audit(user, "استيراد كشف صرف", f"{NAMES[k]} {r['month']}/{r['year']}", f"{new_} جديد، {upd} اتحدّث")
        return dict(new=new_, updated=upd, errors=errors, preview=warn + pre)
    return go


def importer_calc(rid):
    """ملف «حافز جديد»: شيت الشهر ← الكمية والفرز والجليز وإجمالي المرتبات."""
    def go(path, apply):
        import openpyxl
        r = run(rid); mn = ph(MONTHS[r["month"]]); wb = openpyxl.load_workbook(path, data_only=True); w = next((x for x in wb.worksheets if mn in ph(x.title) and str(r["year"]) in x.title), None)
        if w is None: raise ValueError(f"مفيش شيت لشهر {MONTHS[r['month']]} {r['year']} في الملف")
        def find(t): return next(((i, c) for i in range(1, 46) for c in range(1, 9) if t in ph(_tx(w.cell(i, c).value)).replace("=", "")), None)
        def right(t):
            p = find(t)
            for c in range(p[1] + 1, p[1] + 5) if p else ():
                v = w.cell(p[0], c).value
                if v in (None, ""): continue
                if isinstance(v, (int, float)): return float(v)
                m = re.search(r"\d+(\.\d+)?", str(v))
                if m: return float(m.group())
            return 0.0
        q, so, gl, di, sa = (right(t) for t in ("كميهالانتاجالتام", "فرزاول", "وفراوالعجز", "قيمهالخصمفيالفرزالرابع", "اجماليالمرتبات"))
        if q <= 0: raise ValueError(f"مالقيتش كمية الإنتاج التام في شيت «{w.title.strip()}»")
        if so <= 1: so *= 100
        if apply: set_p(rid, dict(qty=q, sort=so, glaze=gl, disc=di, salaries=sa))
        return dict(new=0, updated=1, errors=[], preview=[f"الشيت: {w.title.strip()}", f"كمية الإنتاج: {q:,.2f}", f"فرز أول: {so:g}%", f"وفر الجليز: {gl:,.2f}", f"خصم الفرز الرابع: {di:,.2f}", f"إجمالي المرتبات: {sa:,.2f}", f"النسبة المحسوبة: {bonus(q, so, gl, di, sa)['pct']:.2f}%"])
    return go


# ------------------------------------------------------------------ ملفات الصرف
def cols(kind, ins=True):
    c = {"ot": [("day", "ساعات نهار"), ("night", "ساعات ليل"), ("h3", "منها ثالثات"), ("hours", "إجمالي الساعات بالمعامل"), ("base", "الأجر")], "duty": [("base", "الشامل"), ("h1", "وردية أولى"), ("h2", "وردية تانية"), ("h3", "وردية تالتة"), ("hours", "إجمالي الساعات")], "bonus": [("cat", "التصنيف"), ("base", "الشهري")]}.get(kind, [])
    c = c + [("gross", "القيمة" if c else "المبلغ"), ("tax", "الضريبة")] + ([("ins", "التأمين")] if ins and kind not in ("bonus", "ot") else []) + ([("ded", "خصم الغياب")] if kind == "bonus" else []) + [("net", "الصافي")]
    return c + DAYS + [("total_days", "مجموع الأيام"), ("st", "الموقف")] if kind == "bonus" else c


def _xl(f, at):
    """معادلة الضريبة العربي ← معادلة إكسل."""
    def w(m): t = ph(m.group()); return {"اكبر": "MAX", "max": "MAX", "اقل": "MIN", "min": "MIN"}.get(t) or at(t)
    return re.sub(r"[^\W\d]+", w, (f or "").strip().lstrip("=").translate(_DIG))


def _live(ws, l, r, cs, first, ot):
    """معادلات إكسل حية: الساعات والقيمة والضريبة والخصم والصافي والإجماليات. بيرجّع حرف عمود الصافي."""
    from openpyxl.styles import Font
    from openpyxl.utils import get_column_letter as G
    at = {k: G(first + i) for i, (k, _) in enumerate(cs)}; k = r["kind"]; N = lambda p: f"{P(r, p):.10g}"
    for i, e in enumerate(l, 2):
        A = lambda x: f"{at[x]}{i}"
        def F(c, f): ws[A(c)] = "=" + f
        if ot:
            O = lambda s: "+".join(f"{G(4 + d * 2 + s)}{i}" for d in range(31)); F("day", f"{O(0)}+{A('h3')}"); F("night", O(1)); F("hours", f"{A('day')}*{N('k_day')}+{A('night')}*{N('k_night')}")
        elif k == "duty": F("hours", f"{A('h1')}+{A('h2')}+{A('h3')}")
        if k in ("ot", "duty"): F("gross", f"{A('base')}*{A('hours')}/{N('hours')}")
        elif k == "bonus":
            F("gross", f"{A('base')}*{pct(r):.10g}/100"); F("ded", f"MIN(1,{A('d_abs')}*{N('abs_pct')}/100)*{A('gross')}"); F("total_days", f"SUM({A(DAYS[0][0])}:{A(DAYS[-1][0])})"); F("st", f'IF({A("total_days")}>{N("limit")},"يتحرم","")')
        g = A("gross"); md = e["tax_mode"] or ""
        if md == "pct": F("tax", f"{g}*{e['tax_val']:.10g}/100")
        elif md == "f" and not e["tax_err"]: F("tax", _xl(e["tax_f"], lambda v: g if v == "قيمه" else (A("hours") if "hours" in at else "0") if v == "ساعات" else (A("ded") if "ded" in at else "0") if v == "خصم" else A("base") if "base" in at else "0"))
        elif md == "": F("tax", f"{g}*{N('tax')}/100")
        if "ins" in at: F("ins", f"{g}*{N('ins')}/100")
        n = f"ROUND({g}-{A('tax')}{'-' + A('ins') if 'ins' in at else ''}{'-' + A('ded') if k == 'bonus' else ''},2)"; F("net", f"IF({A('total_days')}>{N('limit')},0,{n})" if k == "bonus" else n)
    z = len(l) + 2
    for c, a in at.items():
        if c in ("cat", "st"): continue
        if l: ws[f"{a}{z}"] = f"=SUM({a}2:{a}{z - 1})"
        for i in range(2, z + 1): ws[f"{a}{i}"].number_format = "#,##0.00" if c in ("base", "gross", "ins", "tax", "net", "ded") else "0.##"
    if l:
        ws.cell(z, 2, "الإجمالي")
        for c in ws[z]: c.font = Font(bold=True)
    return at["net"]


def split(l):
    """(اللي هيتصرفلهم، البنك، الخزينة)"""
    pay = [x for x in l if x["net"] > 0]; return pay, [x for x in pay if x["pay_method"] == "بنك"], [x for x in pay if x["pay_method"] != "بنك"]


def export(rid, what, factory, path):
    """full = كل الشيتات / bank = شير البنك / tre = كشف خزينة المصنع بالتوقيع."""
    import openpyxl
    r = run(rid); k = r["kind"]; al = lines(rid, "", factory, r=r); pay, bk, tr = split(al); cs = cols(k, P(r, "ins") > 0); wb = openpyxl.Workbook(); ws = wb.active; t = "كشف خزينة المصنع — " + title_of(r)
    if what == "bank":
        if not bk: raise ValueError("مفيش حد بيتصرفله بنك في الكشف ده")
        ws.title = "شير البنك"; hr._fill_bank_share_ws(ws, bk)
    elif what == "tre":
        if not tr: raise ValueError("مفيش حد بيتصرفله من خزينة المصنع في الكشف ده")
        ws.title = "كشف خزينة المصنع"; hr._fill_treasury_ws(ws, t, tr)
    else:
        if not al: raise ValueError("الكشف فاضي")
        ot = k == "ot"; dh = [(f"{d}{c}", f"{d} {'ن' if c == 0 else 'ل'}") for d in range(1, 32) for c in (0, 1)] if ot else []; wb.remove(ws)

        def sheet(n, l):
            w = wb.create_sheet(n); dd = [(f"_{a}", b) for a, b in dh]
            hr._fill_data_ws(w, [dict(x, **({f"_{d}{c}": (m.get(d, (0, 0))[c] or None) for d in range(1, 32) for c in (0, 1)} if ot else {})) for x in l for m in [day_map(x["days"]) if ot else {}]], [("code", "كود"), ("name", "الاسم"), ("dept", "القسم")] + dd + cs + [("pay_method", "الصرف")])
            return _live(w, l, r, cs, 4 + len(dh), ot)
        sheet("نسخة كاملة", al); sheet("نسخة صرف كاملة", pay); nc = sheet("بنك", bk); w = wb.create_sheet("شير البنك"); hr._fill_bank_share_ws(w, bk)
        for i in range(len(bk)): w.cell(i + 2, 2).value = f"='بنك'!{nc}{i + 2}"
        sheet("خزينة المصنع", tr); w = wb.create_sheet("كشف خزينة المصنع"); hr._fill_treasury_ws(w, t, tr); z = next(c.row for c in w["A"] if c.value == "العدد") + 1
        for i in range(len(tr)): w.cell(z + i, 5).value = f"='خزينة المصنع'!{nc}{i + 2}"
        if tr: w.cell(z + len(tr), 5).value = f"=SUM(E{z}:E{z + len(tr) - 1})"
        sheet("المحذوفين", lines(rid, "", factory, "removed", r))
    wb.save(path); T = lambda l: sum(x["net"] for x in l); return f"{title_of(r)}: بنك {len(bk)} موظف بـ {T(bk):,.2f} — خزينة {len(tr)} موظف بـ {T(tr):,.2f}"
