"""أرصدة الإجازات سنة بسنة (منقول من HrData.cs/HrPay.cs): رصيد السنة + المرحّل − المستنفذ = الباقي، والباقي بيترحّل محسوب للسنة اللي بعدها."""
import datetime as dt
import re
from dataclasses import dataclass

from sqlalchemy import or_, select

from . import audit, db, hr
from .models import Employee, EmployeeBalance as EB, EmployeeEffect as Ef, LeaveReconcile, LeaveYear as LY

_A, _C = hr.ANNUAL_EFFECTS, hr.CASUAL_EFFECTS
F = lambda v: f"{v:.2f}".rstrip("0").rstrip(".") if abs(v or 0) > 1e-9 else "0"
_ty = lambda: dt.date.today().year


@dataclass
class Lv:
    """سنة واحدة: oa/oc رصيدها، ka/kc المرحّل، au/cu المستخدم (المسجّل + xa/xc من بره البرنامج)، row ليها رصيد متسجّل، year آخر سنة نزل فيها رصيد."""
    oa: float = 0; oc: float = 0; ka: float = 0; kc: float = 0; au: float = 0; cu: float = 0; xa: float = 0; xc: float = 0; carry: bool = False; row: bool = False; year: int = 0
    at = property(lambda s: s.oa + s.ka); ct = property(lambda s: s.oc + s.kc); al = property(lambda s: s.at - s.au); cl = property(lambda s: s.ct - s.cu)


def _all(s, y, eid=0):
    """{الموظف: {السنة: Lv}} من أول سنة مسجّلة لحد y. سنة منزلش ليها رصيد بتكمّل بالباقي زي ما هو (حتى السالب)."""
    w = lambda T: T.employee_id == eid if eid else T.employee_id > 0; own, used, o = {}, {}, {}
    for r in s.execute(select(LY.employee_id, LY.year, LY.annual, LY.casual, LY.carry, LY.used_a, LY.used_c).where(w(LY)).order_by(LY.id)): own.setdefault(r[0], {})[r[1]] = (r[2] or 0, r[3] or 0, bool(r[4]), r[5] or 0, r[6] or 0)
    for i, q, a, c in s.execute(select(EB.employee_id, EB.year, EB.annual_total, EB.casual_total).where(w(EB))): own.setdefault(i, {}).setdefault(_ty() if (q or 0) <= 2000 else q, (a or 0, c or 0, False, 0, 0))
    for i, d, e in s.execute(select(Ef.employee_id, Ef.date, Ef.effect).where(w(Ef), Ef.date <= dt.date(y, 12, 31), Ef.effect.in_([*_A, *_C]))):
        if d: u = used.setdefault(i, {}).setdefault(d.year, [0, 0]); u[0] += _A.get(e, 0); u[1] += _C.get(e, 0)
    for i in own.keys() | used.keys():
        b, u = own.get(i, {}), used.get(i, {}); last = 0; pa = pc = 0; d = o[i] = {}
        for q in range(min([y, *b, *u]), y + 1):
            ua, uc = u.get(q, (0, 0))
            if q in b: a, c, k, xa, xc = b[q]; last = q; v = Lv(a, c, max(0, pa) if k else 0, max(0, pc) if k else 0, ua + xa, uc + xc, xa, xc, k, True, q)
            else: v = Lv(0, 0, pa if last else 0, pc if last else 0, ua, uc, 0, 0, last > 0, False, last)
            d[q] = v; pa, pc = v.al, v.cl
    return o


def _of(s, y, eid=0): return {i: d[y] for i, d in _all(s, y, eid).items() if y in d}


def year_of(eid, y):
    with db.session() as s: return _of(s, y, eid).get(eid) or Lv()


def years(nxt=1): return [_ty() + nxt - i for i in range(31 + nxt)]


def _set(s, eid, a=None, c=None, add=False, year=0, carry=None, ua=None, uc=None):
    """رصيد سنة (0 = الحالية). carry = رحّل باقي اللي قبلها فوقه. ua/uc = إجمالي المستخدم (المسجّل بالتاريخ بيتخصم والباقي بيتحفظ كمستخدم من بره)."""
    year = int(year or _ty())
    if not 1980 <= year <= _ty() + 2: raise ValueError(f"السنة {year} مش مظبوطة")
    row = lambda y: s.scalar(select(LY).where(LY.employee_id == eid, LY.year == y).limit(1)); cur = s.scalar(select(EB).where(EB.employee_id == eid)); cy = 0 if cur is None else _ty() if (cur.year or 0) <= 2000 else cur.year
    if cur is not None and row(cy) is None: s.add(LY(employee_id=eid, year=cy, annual=cur.annual_total or 0, casual=cur.casual_total or 0)); s.flush()
    l = _of(s, year, eid).get(eid) or Lv(); na = (l.oa if add or a is None else 0) + (a or 0); nc = (l.oc if add or c is None else 0) + (c or 0); k = carry if carry is not None else (l.carry if l.row else add)

    def X(tot, x, used, n):
        if tot is None: return x
        d = used - x
        if tot < d - 1e-9: raise ValueError(f"مسجّل له {F(d)} يوم {n} بالتاريخ في سنة {year} — المستخدم مينفعش يبقى أقل من كده")
        return tot - d
    r = row(year) or LY(employee_id=eid, year=year); r.used_a, r.used_c = X(ua, l.xa, l.au, "سنوي"), X(uc, l.xc, l.cu, "عارضة"); r.annual, r.casual, r.carry, r.updated_at = float(na), float(nc), bool(k), dt.datetime.now(); s.add(r); s.flush()
    top = max(year, cy); v = _of(s, top, eid).get(eid) or Lv()
    if cur is None: cur = EB(employee_id=eid); s.add(cur)
    cur.annual_total, cur.casual_total, cur.year = v.at, v.ct, top; s.flush()


def set_balance(eid, a=None, c=None, **k):
    with db.session() as s: _set(s, eid, a, c, **k); s.commit()


def _hit(q):
    q = (q or "").strip(); return or_(Employee.name.contains(q), Employee.code.contains(q)) if q else Employee.id > 0


def balances(q="", year=0, limit=20000):
    y = int(year or _ty())
    with db.session() as s:
        b = _of(s, y); o = []
        for e in s.scalars(select(Employee).where(Employee.status == "active", _hit(q)).order_by(Employee.code).limit(limit)):
            x = b.get(e.id) or Lv(); o.append(dict(id=e.id, eid=e.id, code=e.code, name=e.name, dept=e.sub_form_emp, at=x.at, al=x.al, ct=x.ct, cl=x.cl, au=x.au, cu=x.cu, lt=x.al + x.cl, yr=x.year, annual_total=x.at, annual_left=x.al, casual_total=x.ct, casual_left=x.cl))
        return o


def _rows(d, y1, y2):
    o = []
    for y in range(y1, y2 + 1):
        v, n = d.get(y) or Lv(), d.get(y + 1) or Lv()
        o.append(dict(id=y, year=y, oa=v.oa, ka=v.ka, at=v.at, au=v.au, al=v.al, na=n.ka if n.row else None, oc=v.oc, kc=v.kc, ct=v.ct, cu=v.cu, cl=v.cl, nc=n.kc if n.row else None, ot=v.oa + v.oc, lt=v.al + v.cl, has=v.row, any=v.row or any((v.at, v.ct, v.au, v.cu)),
                      st="✓ نزل رصيدها" if v.row else f"مكمّلة بباقي {v.year}" if v.year else "مفيش رصيد مسجّل"))
    return o


def match(q, y1, y2):
    """مطابقة السنين لكل الموظفين: سطر لكل موظف لكل سنة."""
    y1, y2 = sorted((y1, y2))
    with db.session() as s:
        b = _all(s, y2 + 1); return [dict(r, eid=e.id, id=e.id * 10000 + r["year"], code=e.code, name=e.name, dept=e.form_emp) for e in s.scalars(select(Employee).where(Employee.status == "active", _hit(q)).order_by(Employee.code)) for r in _rows(b.get(e.id, {}), y1, y2)]


def sheet(eid, y1, y2, all_=False):
    """صحيفة من سنة لسنة: أيام الفترة، والسنين سنة ورا سنة، والرصيد عند آخر سنة."""
    y1, y2 = sorted((y1, y2))
    with db.session() as s:
        e = s.get(Employee, eid)
        if e is None: return None
        d = _all(s, y2 + 1, eid).get(eid, {}); v = d.get(y2) or Lv(); l = [x for x in s.scalars(select(Ef).where(Ef.employee_id == eid, Ef.date >= dt.date(y1, 1, 1), Ef.date <= dt.date(y2, 12, 31)).order_by(Ef.date)) if x.effect in hr.LEAVE_TYPES]
        rows = [dict(id=x.id, date=x.date, day=hr._ar_day(x.date), type=x.effect, shift=x.shift or "الوردية الأولى", by=x.created_by or "System") for x in l if all_ or hr.LEAVE_TYPES[x.effect] in ("annual", "casual")]
        return dict(id=e.id, code=e.code, name=e.name, dept=e.form_emp, sub=e.sub_form_emp, national_id=e.national_id, hire=e.hire_date, blocked=bool(e.leave_blocked), year=y2, at=v.at, ct=v.ct, au=v.au, cu=v.cu, al=v.al, cl=v.cl, half=sum(x.effect == "نصف يوم سنوي" for x in l), rows=[dict(r, i=i) for i, r in enumerate(rows, 1)], years=_rows(d, y1, y2))


def reconcile(eid, y1, y2, note="", user=""):
    """إقرار مطابقة: سطر في السجل لكل سنة ليها رصيد أو استخدام. إثبات بس — مابيغيّرش رصيد."""
    x = sheet(eid, y1, y2)
    if not x: raise ValueError("الموظف مش موجود")
    l = [r for r in x["years"] if r["any"]]
    if not l: raise ValueError("مفيش رصيد ولا إجازات مسجّلة للموظف في السنين دي — نزّل الرصيد الأول")
    with db.session() as s: [s.add(LeaveReconcile(employee_id=eid, emp_code=x["code"], emp_name=x["name"] or "", dept=x["dept"] or "", year=r["year"], annual=r["al"], casual=r["cl"], note=(note or "").strip()[:200] or "إقرار مطابقة الرصيد", by_user=user or "")) for r in l]; s.commit()
    audit.log(user, "مطابقة إجازات", f"{x['code']} — {x['name']}", details=f"سنة {l[0]['year']}" if len(l) == 1 else f"من {l[0]['year']} إلى {l[-1]['year']}"); return len(l)


def reconciles(y1, y2, eid=0):
    R = LeaveReconcile; y1, y2 = sorted((y1, y2))
    with db.session() as s: return [dict(id=r.id, code=r.emp_code, name=r.emp_name, dept=r.dept, year=r.year, annual=r.annual, casual=r.casual, note=r.note, by=r.by_user, at=r.created_at) for r in s.scalars(select(R).where(R.year >= y1, R.year <= y2, *([R.employee_id == eid] if eid else [])).order_by(R.created_at.desc(), R.year))]


def year_balances(ids, y):
    """توزيع أول السنة: رصيد السنة الجاية (y+1) لو نزل، والباقي من y، والمقترح بالخدمة والسن."""
    with db.session() as s:
        b, nx = _of(s, y), _of(s, y + 1); o = []
        for e in s.scalars(select(Employee).where(db.many(Employee.id, list(ids))).order_by(Employee.code)):
            x, n = b.get(e.id) or Lv(), nx.get(e.id) or Lv(); el, why, yr, age = hr.leave_entitlement(e)
            o.append(dict(id=e.id, code=e.code, name=e.name, dept=e.form_emp, factory=e.factory, annual=n.at if n.row else 0, casual=n.ct if n.row else 0, al=x.al, cl=x.cl, annual_left=x.al, casual_left=x.cl, years=yr, age=age, reason=why, eligible_30=el, sug=hr.annual_tier(yr, el), suggested_annual=hr.annual_tier(yr, el), suggested_casual=hr.LEAVE_CASUAL_DAYS))
        return o


def apply(l, mode, user, year=0, carry=None):
    """l = [(الموظف، سنوي، عارضة)] — كله في حفظة واحدة."""
    g = lambda v: None if v is None else -v if mode == "deduct" else v; n = 0
    with db.session() as s:
        for i, a, c in l: _set(s, i, g(a), g(c), mode != "set", year, carry); n += 1
        s.commit()
    audit.log(user, "توزيع أرصدة إجازات", f"{n} موظف — {mode}", details=f"سنة {year or _ty()}"); return n


def adjust(ids, casual, days, year, reason, user):
    """زيادة أو خصم أيام لموظف أو أكتر، والخصم مابيعدّيش الباقي (يا كله يا مفيش)."""
    if not days: raise ValueError("اكتب عدد الأيام")
    kind, op, bad, log = "عارضة" if casual else "سنوي", "زيادة" if days > 0 else "خصم", [], []; ids = list(dict.fromkeys(ids))
    with db.session() as s:
        for i in ids:
            v = _of(s, year, i).get(i) or Lv(); left = v.cl if casual else v.al; e = s.get(Employee, i); n = f"{e.code} — {e.name}"
            if days < 0 and left + days < -1e-9: bad.append(f"{n} (الباقي {F(left)})"); continue
            _set(s, i, None if casual else days, days if casual else None, True, year); log.append((n, f"سنة {year}: {op} {F(abs(days))} يوم {kind} — الباقي {F(left)} ← {F(left + days)}" + (f" — {reason.strip()}" if (reason or "").strip() else "")))
        if bad: s.rollback(); raise ValueError(f"الخصم أكبر من الباقي، ومفيش حاجة اتحفظت: {'، '.join(bad[:5])}" + (f" و{len(bad) - 5} غيرهم" if len(bad) > 5 else ""))
        s.commit()
    for n, d in log: audit.log(user, f"{op} رصيد إجازات", n, details=d)
    return len(ids)


# ---------------------------------------------------------------- القالب والاستيراد
def _nh(t): return re.sub(r"[\s\u0640\u064b-\u0652\u200e\u200f]+", "", str(t or "")).translate(str.maketrans("أإآىة", "ااايه"))
def _tx(v): return "" if v is None else str(int(v)) if isinstance(v, float) and v == int(v) else str(v).strip()


_YES, _NO = {"", *map(_nh, ("نعم", "ايوه", "ايوة", "اه", "yes", "يترحل", "يرحل", "1"))}, set(map(_nh, ("لا", "0", "no", "مايترحلش", "ميترحلش", "مايترحل", "لا يترحل", "متترحلش", "ماتترحلش", "بدون ترحيل", "من غير ترحيل")))


def importer(year, user):
    """بأي عدد سنين: يا عمود «السنة» وسطر لكل سنة، يا سطر للموظف وأعمدة لكل سنة («إجمالي الرصيد 2026 / منهم عارضة 2026 / استنفذ سنوي 2026…»). «الإجمالي» شامل العارضة (21 منهم 7)."""
    def go(path, apply_):
        from . import table_reader as tr
        errs, pre, upd = [], [], 0
        with db.session() as s:
            ids = {e: i for e, i in s.execute(select(Employee.code, Employee.id))}
            for r in tr.read_rows(path, ("كود الموظف", "كود", "الكود")):
                R = [(_nh(k), v) for k, v in r.items()]; B = lambda v: _tx(v) == ""
                def V(*n):
                    for x in map(_nh, n):
                        for k, v in R:
                            if (k == x or k.startswith(x) and not re.search(r"\d", k[len(x):])) and not B(v): return v
                    return None
                c = _tx(V("كود", "الكود"))
                if c.endswith(".0"): c = c[:-2]
                if not c or c.startswith("مثال"): continue
                e = ids.get(c)
                if e is None: errs.append(f"كود {c} مش موجود"); continue
                kt = re.sub(r"[؟?.!]", "", _nh(_tx(V("يترحل", "ترحيل")))).lower()
                if kt not in _YES and kt not in _NO: errs.append(f"كود {c}: خانة «يترحّل الباقي؟» فيها «{kt}» — سيبها فاضية (يترحّل) أو اكتب «لا»"); continue
                done = False

                def num(v):
                    try: x = float(_tx(v).replace(",", ""))
                    except ValueError: x = -1
                    if not 0 <= x <= 365: raise ValueError(f"«{_tx(v)}» مش رقم أيام")
                    return x
                ys = sorted({int(m.group(1)) for k, _ in R if (m := re.match(r"(?:رصيدسنوي|رصيدعارضه|مستخدمسنوي|مستخدمعارضه|اجماليالرصيد|منهمعارضه|استنفذسنوي|استنفذعارضه)(\d{4})", k))})
                if ys: todo = [(y, V(f"إجمالي الرصيد {y}"), V(f"رصيد سنوي {y}"), V(f"منهم عارضة {y}", f"رصيد عارضة {y}"), V(f"استنفذ سنوي {y}", f"مستخدم سنوي {y}"), V(f"استنفذ عارضة {y}", f"مستخدم عارضة {y}")) for y in ys]
                else: todo = [(V("السنة", "سنة") or year, V("إجمالي الرصيد"), V("رصيد سنوي", "سنوي"), V("منهم عارضة", "رصيد عارضة", "عارضة"), V("استنفذ سنوي", "مستخدم سنوي"), V("استنفذ عارضة", "مستخدم عارضة"))]
                for y, tot, a, b, ua, uc in todo:
                    if all(map(B, (tot, a, b, ua, uc))): continue
                    try:
                        try: y = int(float(_tx(y)))
                        except ValueError: raise ValueError(f"السنة «{_tx(y)}» مش مظبوطة")
                        a, b, ua, uc = (None if B(z) else num(z) for z in (a, b, ua, uc))
                        if not B(tot):
                            q = num(tot); b = min(7, q) if b is None else b
                            if b > q: raise ValueError(f"العارضة ({F(b)}) أكبر من إجمالي الرصيد ({F(q)})")
                            a = q - b
                        _set(s, e, a, b, False, y, kt in _YES, ua, uc)
                    except ValueError as x: errs.append(f"كود {c} سنة {y}: {x}"); continue
                    done = True; pre.append(f"✎ {c} — سنة {y}: " + " — ".join(f"{n} {F(v)}" for n, v in (("سنوي", a), ("استنفذ سنوي", ua), ("عارضة", b), ("استنفذ عارضة", uc)) if v is not None))
                upd += done
            if not upd and not errs: raise ValueError("مفيش أي رصيد في الملف (راجع الأعمدة والقيم)")
            s.commit() if apply_ and upd else s.rollback()
        if apply_: audit.log(user, "استيراد أرصدة إجازات", f"{upd} موظف")
        return dict(new=0, updated=upd, errors=errs, preview=pre)
    return go


def template(path, q, y1, y2):
    """قالب السنين: سطر لكل موظف و4 أعمدة لكل سنة، وفيه المسجّل فعلاً."""
    from .ui.table_tools import write_xlsx
    y1, y2 = sorted((y1, y2)); g = {}
    for r in match(q, y1, y2): g.setdefault(r["code"], []).append(r)
    write_xlsx(path, f"أرصدة {y1}-{y2}", ["كود الموظف", "اسم الموظف", "القسم"] + [x for y in range(y1, y2 + 1) for x in (f"إجمالي الرصيد {y} (شامل العارضة)", f"منهم عارضة {y}", f"استنفذ سنوي {y}", f"استنفذ عارضة {y}")] + ["يترحّل الباقي؟ (فاضي = نعم، لا = مايترحّلش)"],
               [[c, l[0]["name"], l[0]["dept"]] + [x for r in l for x in ((r["ot"], r["oc"], r["au"], r["cu"]) if r["has"] else (None,) * 4)] + [None] for c, l in g.items()]); return len(g)


# ---------------------------------------------------------------- الورقة
def sheet_html(eid, y1, y2, all_=False, note=""):
    import html
    y1, y2 = sorted((y1, y2)); x = sheet(eid, y1, y2, all_)
    if not x: raise ValueError("الموظف مش موجود")
    E = lambda t: html.escape(str(t or "")); D = lambda d: f"{d:%d/%m/%Y}" if d else ""; tr = lambda t, c: "<tr>" + "".join(f"<{t}>{z}</{t}>" for z in c) + "</tr>"
    T = lambda h, b: "<table width='100%' cellspacing='0' cellpadding='5' border='1' style='border-collapse:collapse;border-color:#94A3B8'>" + tr("th", h).replace("<th>", "<th style='background:#E8EEF4'>") + "".join(tr("td", r).replace("<td>", "<td align='center'>") for r in b) + "</table>"
    span = f"سنة {y2}" if y1 == y2 else f"من سنة {y1} إلى سنة {y2}"; Y = x["years"]; N = lambda v: "—" if v is None else F(v)
    part = lambda t, *k: f"<h4>{t}</h4>" + T(["السنة", "رصيد السنة", "مرحّل من اللي قبلها", "الإجمالي", "استنفذ", "الباقي", "رحّل للسنة الجديدة"], [[f"<b>{r['year']}</b>"] + [N(r[z]) for z in k[:4]] + [f"<b>{N(r[k[4]])}</b>", N(r[k[5]])] for r in Y])
    return (f"<html dir='rtl'><body style=\"font-family:'Segoe UI',Tahoma;font-size:11pt\"><div style='text-align:center'><b style='font-size:15pt'>{E(hr._company_name())}</b><br>إدارة الشؤون الإدارية والموارد البشرية</div><h2 style='text-align:center;color:#0E7490'>{'إقرار مطابقة رصيد الإجازات' if note else 'صحيفة إجازات الموظف'} — {span}</h2>"
            + T(["الكود", "اسم الموظف", "القسم", "القسم الفرعي", "تاريخ التعيين"], [[E(x["code"]), E(x["name"]), E(x["dept"]), E(x["sub"]), D(x["hire"])]])
            + "<h4>إجمالي الرصيد (سنوي + عارضة)</h4>" + T(["السنة", "رصيد السنة", "منهم سنوي", "منهم عارضة", "مرحّل من اللي قبلها", "استنفذ", "إجمالي الباقي"], [[f"<b>{r['year']}</b>", f"<b>{F(r['ot'])}</b>", F(r["oa"]), F(r["oc"]), F(r["ka"] + r["kc"]), F(r["au"] + r["cu"]), f"<b>{F(r['lt'])}</b>"] for r in Y])
            + part("السنوي (من غير العارضة)", "oa", "ka", "at", "au", "al", "na") + part("العارضة", "oc", "kc", "ct", "cu", "cl", "nc")
            + ("" if note else "<h4>الأيام المسجّلة</h4>" + (T(["م", "التاريخ", "اليوم", "نوع الإجازة", "الوردية", "المسجّل"], [[r["i"], D(r["date"]), E(r["day"]), E(r["type"]), E(r["shift"]), E(r["by"])] for r in x["rows"]]) if x["rows"] else f"<p>مفيش إجازات مسجّلة بالتاريخ {span}</p>"))
            + f"<p>أقر أنا الموظف / <b>{E(x['name'])}</b> بأن رصيد إجازاتي {span} الموضّح أعلاه (المستحق والمستنفذ والباقي والمرحّل) صحيح ومطابق.</p>" + (f"<p>ملاحظة: {E(note)}</p>" if note else "")
            + "<br><table width='100%'><tr>" + "".join(f"<td align='center'>{z}<br><br>....................</td>" for z in ("توقيع الموظف", "مسؤول الإجازات", "مدير الشؤون الإدارية")) + f"</tr></table><p style='color:#555'>تاريخ الطباعة: {D(dt.date.today())}</p></body></html>")
