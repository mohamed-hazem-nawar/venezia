"""«جلب» في المرتب والتميز الشهري: صورة ثابتة وقت ما الزرار يتداس ومابتتغيرش لوحدها (منقول من HrPay.cs — نفس مفاتيح الإعدادات عشان البرنامجين على قاعدة واحدة)."""
import datetime as dt
import json

from sqlalchemy import func, or_, and_, select

from . import audit, db, hr
from . import services as sv
from .models import Employee, EmployeeEffect, EmployeeIncomeValue as Inc, EmployeeSalary, PayrollEntry, TamayozEntry

SAL, TZ = ("shamel", "adaa", "arbah"), ("tamayoz_fixed",)
FX_DAYS = {"days_absence", "days_sick", "days_injury", "no_pay", "clinic", "delays"}
_T = lambda tz: TamayozEntry if tz else PayrollEntry
_all = lambda f: f in (None, "", "all", "كل المصانع")
_now = lambda: f"{dt.datetime.now():%Y-%m-%d %H:%M}"


def _get(key):
    try: j = json.loads(sv.get_setting(key, "") or "{}"); return j if isinstance(j, dict) else {}
    except ValueError: return {}


def _put(key, at, by, **v): sv.set_settings({key: json.dumps(dict(at=at, by=by, **v), ensure_ascii=False)})
def fx_get(k, y, m): j = _get(f"fx_{k}_{y}_{m}"); return j.get("at") or "", j.get("by") or "", {int(x) for x in j.get("ids") or []}
def fx_put(k, y, m, at, by, ids): _put(f"fx_{k}_{y}_{m}", at, by, ids=sorted(ids))
def add_get(tz, y, m): j = _get(f"fx_add{'tz' if tz else 'pay'}_{y}_{m}"); return j.get("at") or "", j.get("by") or "", {int(k): v for k, v in (j.get("v") or {}).items()}
def add_save(tz, y, m, at, by, v): _put(f"fx_add{'tz' if tz else 'pay'}_{y}_{m}", at, by, v={str(k): x for k, x in v.items()})


def info(k, y, m):
    """آخر جلب: الوقت، مين، وعدد المكتوب بالإيد (للمؤثرات)."""
    a, b, ids = fx_get(k, y, m); return a, b, len(ids) if k == "pay" else 0


def when(t):
    try: return f"{dt.datetime.strptime(t, '%Y-%m-%d %H:%M'):%d/%m/%Y %H:%M}"
    except ValueError: return t


def info_text(k, name, y, m):
    a, b, h = info(k, y, m); return (f"آخر جلب ({name}): {when(a)} — {b}" if a else f"⚠ {name}: لسه ماتجابتش للشهر ده") + (f" ({h} بالإيد)" if h else "")


# ---------------------------------------------------------------- البنود المضافة (علاوة 2027 مثلًا)
def items(tz): return [i for i in hr.flow_items() if (i.get("tz") if tz else i.get("sal"))]


def income_of(s):
    o = {}
    for e, k, v in s.execute(select(Inc.employee_id, Inc.field_key, Inc.value)): o.setdefault(e, {})[k] = v or 0
    return o


def adds(s, tz):
    """القيمة من «إجمالي الدخل»، ولو صفر من مرتب الموظف."""
    it = items(tz); o = {}
    if not it: return o
    inc = income_of(s); sal = {x.employee_id: x for x in s.scalars(select(EmployeeSalary).order_by(EmployeeSalary.id))}
    for e in set(inc) | set(sal):
        d, r = inc.get(e, {}), sal.get(e); v = [0.0] * (1 if tz else 3)
        try: ex = json.loads(r.extra or "{}") if r else {}
        except ValueError: ex = {}
        for i in it:
            col = i["key"] in hr._PAY_DB_COLS; x = d.get(hr.item_ikey(i)) or 0
            if not x and r: x = (getattr(r, i["key"], 0) if col else ex.get(i["key"])) or 0
            v[0 if tz else SAL.index(i["sal"])] += x
        if any(v): o[e] = v
    return o


def put_add(v, tz, old, add):
    """بيشيل اللي نزل قبل كده ويحط الجديد، فماتتحسبش مرتين."""
    ch = False
    for j, k in enumerate(TZ if tz else SAL):
        d = (add[j] if add else 0) - (old[j] if old and j < len(old) else 0)
        if abs(d) >= .0001: v[k] = round((v[k] or 0) + d, 2); ch = True
    return ch


def _rows(s, tz, y, m, factory):
    T = _T(tz); q = select(T, Employee).join(Employee, T.employee_id == Employee.id).where(T.year == y, T.month == m)
    return s.execute(q if _all(factory) else q.where(Employee.factory == factory)).all()


def ensure(tz, y, m): return (hr.tamayoz_ensure_month if tz else hr.payroll_ensure_month)(y, m)


def link_items(tz, y, m, factory, user):
    """(عدد اللي اتغيّر، مجموع المضاف). في التميز ضريبة اللي اتغيّر بتتاخد من حساب الضرائب بالشرايح."""
    ensure(tz, y, m); was = add_get(tz, y, m)[2]; chg, tot, K = [], 0.0, TZ if tz else SAL
    with db.session() as s:
        A = adds(s, tz)
        for x, e in _rows(s, tz, y, m, factory):
            v = {k: getattr(x, k) or 0 for k in K}; a = A.get(e.id); tot += sum(a or [])
            if put_add(v, tz, was.get(e.id), a):
                for k in K: setattr(x, k, v[k])
                chg.append(x.id)
            if a: was[e.id] = a
            else: was.pop(e.id, None)
        s.commit()
    if tz and chg: link_tax(True, y, m, factory, user, chg)
    add_save(tz, y, m, _now(), user, was); audit.log(user, "جلب البنود " + ("للتميز" if tz else "للمرتب"), f"{m}/{y}", details=f"{len(chg)} موظف — {tot:,.2f}"); return len(chg), tot


def link_tax(tz, y, m, factory, user, only=None):
    """ضريبة المرتب/التميز من «حساب الضرائب»: (اتغيّر، المجموع، مالهمش أرقام في إجمالي الدخل — ضريبتهم بتفضل زي ما هي)."""
    ensure(tz, y, m); c = hr.tax_config(); its = hr.flow_items(); col = "tax_tamayoz" if tz else "tax_salary"; pick = set(only) if only is not None else None; n = miss = 0; tot = 0.0
    with db.session() as s:
        inc = income_of(s)
        for x, e in _rows(s, tz, y, m, factory):
            if pick is not None and x.id not in pick or e.status == "suspended_final": continue
            w, t = hr.tax_share(inc.get(e.id, {}), c, col, its)
            if not w: miss += bool((x.tamayoz_fixed or 0) + (x.tamayoz_prev or 0) if tz else (x.shamel or 0) + (x.adaa or 0)); continue
            tot += t
            if abs(t - (x.tax or 0)) >= .004: x.tax = t; n += 1
        s.commit()
    audit.log(user, "جلب الضريبة " + ("للتميز" if tz else "للمرتب"), f"{m}/{y}", details=f"{n} موظف — {tot:,.2f}"); return n, tot, miss


# ---------------------------------------------------------------- المؤثرات والجزاءات
def link_effects(y, m, factory=None, user="", keep_hand=True):
    """(عدد، من، إلى) — واللي أيامه مكتوبة بالإيد بيتساب لو keep_hand."""
    hand = fx_get("pay", y, m)[2]; ensure(False, y, m); a, b = hr.cycle_bounds(y, m)[:2]; n = 0
    with db.session() as s:
        g = {}
        for e, f, l in s.execute(select(EmployeeEffect.employee_id, EmployeeEffect.effect, EmployeeEffect.late_minutes).where(EmployeeEffect.date >= a, EmployeeEffect.date <= b)):
            d = g.setdefault(e, {}); d[f] = d.get(f, 0) + 1
            if (l or 0) > 0: d["_l"] = d.get("_l", 0) + 1
        for x, e in _rows(s, False, y, m, factory):
            if x.id in hand:
                if keep_hand: continue
                hand.discard(x.id)
            N = lambda k: g.get(e.id, {}).get(k, 0); x.days_absence, x.days_sick, x.days_injury, x.clinic, x.delays, x.no_pay = N("غياب"), N("مرضى"), N("إصابة"), N("عيادة"), N("_l"), N("بدون أجر") + .5 * N("نصف يوم بدون أجر"); n += 1
        s.commit()
    fx_put("pay", y, m, _now(), user, hand); audit.log(user, "جلب المؤثرات للمرتب", f"{m}/{y}", details=f"من {a:%d/%m/%Y} لـ {b:%d/%m/%Y} — {n} موظف{'' if _all(factory) else ' — ' + factory}"); return n, a, b


def link_penalties(y, m, tz, user=""):
    """(إداري، تلفيات، تميز، أكواد ناقصة). جزاء اتجاب قبل كده واتمسح من التسجيل اليومي بيرجع صفر."""
    k = "tz" if tz else "pen"; was = fx_get(k, y, m)[2]; ensure(tz, y, m); ag = hr.penalty_aggregate(y, m); got, miss = set(), []; a = t = z = 0
    with db.session() as s:
        by = {str(e.code): x for x, e in _rows(s, tz, y, m, None)}
        for r in ag:
            if not (r["tamayoz_days"] if tz else r["days"] or r["talafyat"]): continue
            x = by.get(str(r["code"]))
            if x is None: miss.append(r["code"]); continue
            got.add(x.id)
            if tz: x.penalty_days = r["tamayoz_days"]; z += 1; continue
            if r["days"]: x.admin_penalty = r["days"]; a += 1
            if r["talafyat"]: x.talafyat = r["talafyat"]; t += 1
        for x in by.values():
            if x.id in was and x.id not in got:
                if tz: x.penalty_days = 0
                else: x.admin_penalty = x.talafyat = 0
        s.commit()
    fx_put(k, y, m, _now(), user, got); audit.log(user, "جلب جزاء التميز" if tz else "جلب الجزاءات للمرتب", f"{m}/{y}", details=f"{z} موظف" if tz else f"{a} إداري + {t} تلفيات"); return a, t, z, sorted(miss)


# ---------------------------------------------------------------- الكتابة بالإيد
def ins_base(s, x, v):
    """المبلغ التأميني بيتحط أول السنة ومابيتغيرش غير بالإيد: التعديل بيتكتب في «إجمالي الدخل» فالشهور الجاية تمشي عليه. شهر قديم مايغيرش اللي بعده."""
    P = PayrollEntry
    if s.scalar(select(func.count(P.id)).where(P.employee_id == x.employee_id, or_(P.year > x.year, and_(P.year == x.year, P.month > x.month)))): return
    r = s.scalar(select(Inc).where(Inc.employee_id == x.employee_id, Inc.field_key == "ins_base"))
    if r: r.value = v
    else: s.add(Inc(employee_id=x.employee_id, field_key="ins_base", value=v))


def set_values(tz, ids, field, val):
    """تعديل/تعميم خانة: القيمة الغلط بترفض برسالة بدل ما تضيع في صمت."""
    T = _T(tz); t = str(val if val is not None else "").strip()
    if field == "pay_method": v = "مصنع" if hr._is_treasury(t) else "بنك"
    elif field == "note": v = t[:200]
    else:
        try: v = float(t.replace(",", "") or 0)
        except ValueError: raise ValueError(f"الرقم «{t}» مش مظبوط")
        if v != v or abs(v) > 1e12: raise ValueError(f"الرقم «{t}» مش مظبوط")
    ym = {}
    with db.session() as s:
        for x in s.scalars(select(T).where(db.many(T.id, list(ids)))):
            setattr(x, field, v); ym.setdefault((x.year, x.month), set()).add(x.id)
            if field == "pay_method":
                e = s.get(Employee, x.employee_id)
                if e: e.pay_method = v
            if field == "taminat" and not tz: ins_base(s, x, v)
        s.commit()
    if not tz and field in FX_DAYS:
        for (y, m), q in ym.items(): a, b, h = fx_get("pay", y, m); fx_put("pay", y, m, a, b, h | q)
    return sum(map(len, ym.values()))


def gov_vals(v):
    """أرقام المفردات الحكومية: الشامل/الأداء/الأرباح/التميز العادي (ومعاهم البنود اللي بتنزل عليهم) وضريبتهم هم بس — من غير تميز 2 و20 و3."""
    o = dict(v); V = lambda k: v.get(k) or 0
    for i in hr.flow_items():
        x = V(hr.item_ikey(i))
        if x and i.get("sal"): o[i["sal"]] = (o.get(i["sal"]) or 0) + x
        if x and i.get("tz"): o["tamayoz"] = (o.get("tamayoz") or 0) + x
    o["gov_tax"] = V("tax_salary") + V("tax_tamayoz") if sum(map(V, ("tax_salary", "tax_tamayoz", "tax_t2", "tax_t20", "tax_t3"))) > 0 else V("deductions") - V("ins_emp") - V("zamala") - V("prev_period"); return o
