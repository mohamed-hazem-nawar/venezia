# -*- coding: utf-8 -*-
"""خدمات شؤون العاملين (HR): استيراد التسكين، دليل الموظفين، الإحصائيات."""
from __future__ import annotations
import datetime as dt
import re
from sqlalchemy import select, func, or_
from . import db
from .models import Employee

STATUSES = {"active": "على رأس العمل", "suspended_temp": "موقوف مؤقتًا", "suspended_final": "موقوف نهائي"}

CURRENT_USER = ""   # المستخدم الحالي — بيتظبط عند الدخول (لسجل التدقيق)


def _d(v):
    """تحويل أي قيمة تاريخ من الإكسل إلى date."""
    if v is None or v == "":
        return None
    if isinstance(v, dt.datetime):
        return v.date()
    if isinstance(v, dt.date):
        return v
    s = str(v).strip()
    for fmt in ("%Y-%m-%d %H:%M:%S", "%Y-%m-%d", "%d/%m/%Y", "%d-%m-%Y", "%m/%d/%Y", "%Y%m%d"):
        try:
            return dt.datetime.strptime(s, fmt).date()
        except ValueError:
            continue
    return None


def _s(v):
    return "" if v is None else str(v).strip()


def _norm(s):
    """تطبيع نص العنوان: شيل التطويل (ـ) والمسافات عشان المطابقة تظبط."""
    return (s or "").replace("\u0640", "").replace(" ", "")


INS_DATE_HEADS = ("تاريخ الالتحاق بالتأمينات", "تاريخ الالتحاق بالتامينات", "تاريخ التعيين بالتأمينات", "تاريخ التعيين بالتامينات", "تاريخ التعين بالتامينات", "تاريخ تعيين التأمينات", "تاريخ التأمين")
FACTORIES = ("فينيسيا 1", "فينيسيا 2", "فينيسيا 3", "فينسيا 1", "فينسيا 2", "فينسيا 3")


def _factory_of(text):
    """استخراج المصنع (فينيسيا 1/2/3) من اسم القسم لو مذكور."""
    t = (text or "").replace("فينسيا", "فينيسيا")
    for n in ("1", "2", "3"):
        if f"فينيسيا {n}" in t or f"فينيسيا{n}" in t:
            return f"فينيسيا {n}"
    return ""


def import_tasqeen(path: str, sheet: str = "التسكين 2026م", deleted_sheet: str = "المحذوفين"):
    """استيراد ملف التسكين: ماستر الموظفين + شيت المحذوفين (موقوف نهائي).
    يرجّع (مضاف, محدَّث)."""
    import openpyxl
    wb = openpyxl.load_workbook(path, read_only=True, data_only=True)
    added = updated = 0

    def rows(ws, header_row):
        hdr = None
        for i, r in enumerate(ws.iter_rows(values_only=True), start=1):
            if i < header_row:
                continue
            if i == header_row:
                hdr = [_s(c) for c in r]
                continue
            if not any(c not in (None, "") for c in r):
                continue
            yield dict(zip(hdr, r))

    def key(d, *names):
        """العنوان المطابق بالظبط الأول، وبعده اللي بيبدأ بيه — و«تاريخ التعيين» مايلقطش عمود التأمينات ولا «القديم»."""
        nn = [_norm(n) for n in names]; ks = [k for k in d if k]
        for n in nn:
            for k in ks:
                if _norm(k) == n: return k
        ins = {_norm(x) for x in INS_DATE_HEADS}
        for n in nn:
            for k in ks:
                if _norm(k).startswith(n) and _norm(k) not in ins and not (n == _norm("تاريخ التعيين") and _norm("القديم") in _norm(k)): return k
        return None

    def col(d, *names):
        k = key(d, *names); return d[k] if k is not None else None

    def _find_master():
        # لو الاسم الافتراضي موجود استخدمه، وإلا دوّر على شيت فيه كود + اسم
        if sheet in wb.sheetnames:
            return wb[sheet]
        for cand in ("التسكين 2026م", "التسكين", "تسكين", "قاعدة العاملين"):
            if cand in wb.sheetnames:
                return wb[cand]
        for ws_ in wb.worksheets:
            try:
                hdr = [_norm(_s(c)) for c in next(ws_.iter_rows(values_only=True))]
            except StopIteration:
                continue
            has_code = any(h.startswith("الكود") or h.startswith("كود") for h in hdr)
            has_name = any(h.startswith("الاسم") for h in hdr)
            if has_code and has_name:
                return ws_
        return wb.active

    with db.session() as s:
        # الشيت الأساسي: التسكين (باكتشاف تلقائي للاسم)
        ws = _find_master()
        for d in rows(ws, header_row=1):
            code = _s(col(d, "الكود", "الكـــود"))
            name = _s(col(d, "الاسم", "الاســــم"))
            if not code or not name:
                continue
            emp = s.scalar(select(Employee).where(Employee.code == code))
            new = emp is None
            if new:
                emp = Employee(code=code, name=name)
                s.add(emp)
            emp.name = name
            def put(attr, conv, *names):      # العمود اللي مش في الملف مايمسحش المتسجل
                k = key(d, *names)
                if k is not None or new: setattr(emp, attr, conv(d.get(k)) if k is not None else conv(None))
            dept = _s(col(d, "القسم")) or ("" if new else emp.form_emp)
            emp.form_emp = dept
            emp.factory = _s(col(d, "المصنع")) or ("" if new else emp.factory) or _factory_of(dept)
            emp.sub_form_emp = _s(col(d, "القسم الفرعي")) or ("" if new else emp.sub_form_emp) or dept
            put("job", _s, "الوظيفه بالمصنع", "الوظيفه", "الوظيفة")
            put("hire_date", _d, "تاريــــخ التعيين  بالمصنع", "تاريخ التعيين")
            put("hire_date_old", _d, "تاريخ التعيين القديم")
            put("national_id", _s, "الرقم القومى", "الرقم القومي")
            put("insurance_no", _s, "الرقم التامينى", "الرقم التاميني", "الرقم التأميني", "الرقم التأمينى")
            put("insurance_job", _s, "الوظيفة بالتأمينات", "الوظيفه بالتامينات")
            emp.insurance_date = next((x for x in (_d(d[k]) for k in d if k and _norm(k) in {_norm(h) for h in INS_DATE_HEADS}) if x), None) or emp.insurance_date
            put("education", _s, "المؤهل")
            put("specialty", _s, "التخصص", "الشعبة", "التخصص اوالشعبة")
            put("marital", _s, "الحالة الاجتماعية")
            put("address", _s, "العنــــوان", "العنوان")
            put("box_no", _s, "رقم البوكس")
            put("mobile", norm_mobile, "رقم الموبايل", "الموبايل", "موبايل", "رقم التليفون", "التليفون", "الموبايل (11 رقم)")
            emp.contract = _s(col(d, "عقد")) or "عقد"
            emp.leave_date = _d(col(d, "تاريخ ترك الخدمة", "تاريخ الترك", "تاريخ الاستقالة", "تاريخ ترك العمل")) or emp.leave_date
            if emp.status != "suspended_final":
                emp.status = "active"
            added += new
            updated += (not new)

        # شيت المحذوفين: موقوف نهائي
        if deleted_sheet in wb.sheetnames:
            wsd = wb[deleted_sheet]
            for d in rows(wsd, header_row=1):
                code = _s(col(d, "الكود", "الكـــود"))
                name = _s(col(d, "الاسم", "الاســــم"))
                if not code or not name:
                    continue
                emp = s.scalar(select(Employee).where(Employee.code == code))
                new = emp is None
                if new:
                    emp = Employee(code=code, name=name)
                    s.add(emp)
                    added += 1
                emp.status = "suspended_final"
                emp.status_note = _s(col(d, "ملاحظات")) or "استقالة"
                dept = _s(col(d, "القسم"))
                emp.form_emp = emp.form_emp or dept
                emp.factory = emp.factory or _s(col(d, "المصنع")) or _factory_of(dept)
                emp.sub_form_emp = emp.sub_form_emp or dept
                emp.job = emp.job or _s(col(d, "الوظيفه بالمصنع", "الوظيفه", "الوظيفة"))
                emp.hire_date = emp.hire_date or _d(col(d, "تاريــــخ التعيين  بالمصنع", "تاريخ التعيين"))
                emp.leave_date = emp.leave_date or _d(col(d, "تاريخ ترك الخدمة", "تاريخ الترك", "تاريخ الاستقالة", "تاريخ ترك العمل"))
                emp.national_id = emp.national_id or _s(col(d, "الرقم القومى", "الرقم القومي"))
                emp.insurance_no = emp.insurance_no or _s(col(d, "الرقم التامينى", "الرقم التاميني"))
                emp.education = emp.education or _s(col(d, "المؤهل"))
                emp.specialty = emp.specialty or _s(col(d, "التخصص", "الشعبة", "التخصص اوالشعبة"))
                emp.marital = emp.marital or _s(col(d, "الحالة الاجتماعية"))
                emp.address = emp.address or _s(col(d, "العنــــوان", "العنوان"))
                emp.box_no = emp.box_no or _s(col(d, "رقم البوكس"))
                emp.mobile = emp.mobile or norm_mobile(col(d, "رقم الموبايل", "الموبايل", "موبايل"))
        s.commit()
    wb.close()
    return added, updated


def stats():
    with db.session() as s:
        total = s.scalar(select(func.count(Employee.id))) or 0
        active = s.scalar(select(func.count(Employee.id)).where(Employee.status == "active")) or 0
        temp = s.scalar(select(func.count(Employee.id)).where(Employee.status == "suspended_temp")) or 0
        final = s.scalar(select(func.count(Employee.id)).where(Employee.status == "suspended_final")) or 0
    return {"total": total, "active": active, "temp": temp, "final": final}


def factories():
    with db.session() as s:
        return [r[0] for r in s.execute(select(Employee.factory).distinct()).all() if r[0]]


def directory(status=None, factory=None, search=None, limit=400):
    with db.session() as s:
        q = select(Employee)
        if status and status != "all":
            q = q.where(Employee.status == status)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        if search:
            x = search.strip(); like = f"%{x}%"          # رقم قصير = كود بس، عشان كود 103193 مايجيبش موظف رقمه القومي فيه نفس الأرقام
            more = ([Employee.national_id, Employee.insurance_no, Employee.phone, Employee.mobile, Employee.card_code] if len(x) >= 7 else [Employee.card_code]) if x.isdigit() else [Employee.sub_form_emp, Employee.form_emp, Employee.job]
            q = q.where(or_(db.hit(like, Employee.name), db.hit(like, Employee.code), *(c.like(like) for c in more)))
        q = q.order_by(Employee.code).limit(limit)
        return s.scalars(q).all()


ST_AR = {"active": "على رأس العمل", "suspended_temp": "موقوف مؤقتًا", "suspended_final": "موقوف نهائي"}


def set_status(emp_id, status, note="", user=""):
    with db.session() as s:
        emp = s.get(Employee, emp_id)
        if not emp or emp.status == status: return
        was = emp.status; emp.status = status; tgt = f"{emp.code} — {emp.name}"
        if note: emp.status_note = note
        s.commit()
    log_action("حالة موظف", tgt, f"{ST_AR.get(was, was)} ← {ST_AR.get(status, status)}" + (f" — {note}" if note else ""), user=user or None)


def transfer_employee(emp_id, factory=None, dept=None, sub=None, user=""):
    """نقل موظف واحد من قسم/مصنع لآخر (نقل فردي)."""
    with db.session() as s:
        emp = s.get(Employee, emp_id)
        if not emp:
            return False
        was = (emp.factory or "", emp.form_emp or "")
        if factory:
            emp.factory = _s(factory)
        if dept and _s(dept) != (emp.form_emp or ""):          # نفس القسم: القسم الفرعي يفضل زي ما هو
            emp.form_emp = _s(dept)
            emp.sub_form_emp = _s(sub) if sub else _s(dept)
        now = (emp.factory or "", emp.form_emp or ""); tgt = f"{emp.code} — {emp.name}"; s.commit()
    if now != was: log_action("نقل موظف", tgt, f"{' / '.join(was)} ← {' / '.join(now)}", user=user or None)
    return True


# ====== المؤثرات (الدورة الشهرية 21 → 20) ======
import calendar as _cal
from .models import EmployeeEffect, EmployeeBalance

# أنواع المؤثرات (من نظام الشركة) + علامتها في الحساب
EFFECTS = ["حضور", "غياب", "راحة", "يوم سنوي", "نصف يوم سنوي", "عارضة", "مرضى", "إصابة",
           "بدون أجر", "نصف يوم بدون أجر", "يوم مدفوع الأجر", "عيادة", "بدل راحة",
           "بدل إصابة", "بدل إضافي", "مأمورية", "غير مكلف", "لا تغيير"]

# اللي بيخصم من الرصيد السنوي / العارض
ANNUAL_EFFECTS = {"يوم سنوي": 1.0, "نصف يوم سنوي": 0.5}
CASUAL_EFFECTS = {"عارضة": 1.0}


def cycle_bounds(year, month):
    """حدود الدورة الشهرية: من 21 الشهر السابق لـ 20 الشهر ده.
    دورة «شهر/سنة» = (21 من الشهر السابق) → (20 من الشهر)."""
    import datetime as _dt
    end = _dt.date(year, month, 20)
    pm = month - 1 or 12
    py = year if month > 1 else year - 1
    start = _dt.date(py, pm, 21)
    return start, end


def cycle_of(d=None):
    """(السنة، الشهر) بتوع الدورة اللي اليوم ده جواها: من يوم 21 الدورة بتبقى بتاعة الشهر الجاي."""
    d = d or dt.date.today()
    return (d.year, d.month) if d.day <= 20 else (d.year + d.month // 12, d.month % 12 + 1)


def cycle_label(year, month):
    AR = ["", "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"]
    pm = month - 1 or 12
    return f"{AR[month]} {year} (21 {AR[pm]} – 20 {AR[month]})"


def effects_summary(emp_id):
    """ملخص الموظف: الرصيد، المخصوم، المتبقي، إجمالي التأخيرات (من كل السجل)."""
    from . import leaves
    v = leaves.year_of(emp_id, dt.date.today().year)
    with db.session() as s: late = s.scalar(select(func.sum(EmployeeEffect.late_minutes)).where(EmployeeEffect.employee_id == emp_id)) or 0
    return {"annual_total": v.at, "casual_total": v.ct, "annual_used": v.au, "casual_used": v.cu, "annual_left": v.al, "casual_left": v.cl, "late_total": late}


def cycle_rows(emp_id, year, month):
    """صفوف الدورة الشهرية: يوم بيوم مع المؤثر المسجّل (أو «حضور» افتراضي)."""
    start, end = cycle_bounds(year, month)
    with db.session() as s:
        logs = {l.date: l for l in s.scalars(
            select(EmployeeEffect).where(EmployeeEffect.employee_id == emp_id,
                                         EmployeeEffect.date >= start, EmployeeEffect.date <= end)).all()}
    rows = []
    d = start
    while d <= end:
        l = logs.get(d)
        rows.append({"date": d, "effect": l.effect if l else "", "shift": l.shift if l else "",
                     "late": l.late_minutes if l else 0, "id": l.id if l else None})
        d += dt.timedelta(days=1)
    return rows


def query_period():
    """الفترة اللي الموظف بيشوف حركاته عنها على المكنة: المحددة من «ضبط الماكينة»، ولو خلصت (أو مش محددة) يبقى دورة الشهر."""
    from . import services as sv
    a, b, t = _d(sv.get_setting("gate_q_from")), _d(sv.get_setting("gate_q_to")), dt.date.today()
    return (a, b) if a and b and a <= t <= b else cycle_bounds(*cycle_of(t))[:2]


def cycle_counts(emp_id, year=None, month=None):
    """عدّادات الموظف في الدورة الحالية: حضور / غياب / أيام تأخير / دقائق تأخير،
    + تفصيل كل المؤثرات (breakdown) + عدد مرات تسجيل الانصراف (exits) في الدورة."""
    cy, cm = cycle_of(); d1, d2 = cycle_bounds(year or cy, month or cm)[:2] if year or month else query_period()
    with db.session() as s: rows = [{"date": l.date, "effect": l.effect, "late": l.late_minutes} for l in s.scalars(select(EmployeeEffect).where(EmployeeEffect.employee_id == emp_id, EmployeeEffect.date >= d1, EmployeeEffect.date <= d2).order_by(EmployeeEffect.date))]
    present = sum(1 for r in rows if r["effect"] == "حضور")
    absent = sum(1 for r in rows if r["effect"] == "غياب")
    late_days = sum(1 for r in rows if (r["late"] or 0) > 0)
    late_min = sum((r["late"] or 0) for r in rows)
    # تفصيل كل أنواع المؤثرات (ما عدا الحضور — ده ليه عدّاد لوحده) + تواريخ كل مؤثر
    breakdown = {}; breakdown_dates = {}
    for r in rows:
        ef = r["effect"]
        if ef and ef not in ("حضور", "لا تغيير"):
            breakdown[ef] = breakdown.get(ef, 0) + 1
            dd = r.get("date")
            if dd is not None:
                breakdown_dates.setdefault(ef, []).append(f"{dd:%d/%m/%Y}" if hasattr(dd, "year") else str(dd))
    # عدد مرات الانصراف فعلاً (ضربات كارت انصراف) داخل الدورة
    with db.session() as s:
        exits = s.scalar(select(func.count(CardSwipe.id)).where(
            CardSwipe.employee_id == emp_id, CardSwipe.kind == "انصراف",
            CardSwipe.swipe_at >= dt.datetime.combine(d1, dt.time()),              # func.date مش موجودة في SQL Server
            CardSwipe.swipe_at < dt.datetime.combine(d2 + dt.timedelta(days=1), dt.time()))) or 0
    return {"from": d1, "to": d2, "present": present, "absent": absent, "late_days": late_days,
            "late_minutes": late_min, "exits": int(exits),
            "breakdown": breakdown, "breakdown_dates": breakdown_dates}


LEAVE_BLOCK_TYPES = ("يوم سنوي", "نصف يوم سنوي", "عارضة")   # اللي بتتمنع لو الموظف موقوف صرف إجازات


def hhmm(t, what="الوقت", need=False):
    """وقت مكتوب بأي شكل (9:5 / 0930 / ٩:٣٠) → HH:MM. الغلط بيترفض بدل ما يتسجّل زي ما هو."""
    x = str(t or "").strip().translate(str.maketrans("٠١٢٣٤٥٦٧٨٩", "0123456789")).replace(".", ":").replace("؛", ":")
    if not x:
        if need: raise ValueError(f"اكتب {what}")
        return ""
    ap = re.search(r"(am|pm|ص|م)\s*$", x, re.I); pm = ap and ap[1].lower() in ("pm", "م"); x = x[:ap.start()].strip() if ap else x
    if x.isdigit() and len(x) in (3, 4): x = x[:-2] + ":" + x[-2:]
    elif x.isdigit() and len(x) < 3: x += ":00"
    m = re.fullmatch(r"(\d{1,2}):(\d{1,2})(?::\d{1,2})?", x)
    if not m or int(m[1]) > 23 or int(m[2]) > 59: raise ValueError(f"{what} «{t}» مش مظبوط — اكتبه زي 14:30")
    h = int(m[1])
    if ap and h <= 12: h = h % 12 + (12 if pm else 0)
    return f"{h:02d}:{int(m[2]):02d}"


def back_ok(out, back):
    """العودة قبل الخروج بالساعة مقبولة بس لو عدّت نص الليل (لحد 12 ساعة)."""
    m = lambda x: int(x[:2]) * 60 + int(x[3:5])
    try: bad = bool(out and back) and (m(back) - m(out)) % 1440 > 720
    except ValueError: return                                  # وقت قديم متسجّل بشكل غلط
    if bad: raise ValueError(f"وقت العودة {back} قبل وقت الخروج {out} — راجع الوقت")


def effects_between(emp_id, d1, d2) -> list[tuple]:
    """المؤثرات المتسجّلة للموظف في الفترة: [(اليوم، المؤثر)]."""
    with db.session() as s: return [tuple(r) for r in s.execute(select(EmployeeEffect.date, EmployeeEffect.effect).where(EmployeeEffect.employee_id == emp_id, EmployeeEffect.date >= d1, EmployeeEffect.date <= d2).order_by(EmployeeEffect.date))]


def set_effect(emp_id, date, effect, shift="", late=0, user="", force=False, extra=""):
    with db.session() as s:
        if not force and effect in LEAVE_BLOCK_TYPES:
            e = s.get(Employee, emp_id)
            if e and e.leave_blocked:
                raise ValueError(f"الموظف «{e.name}» موقوف صرف إجازات (استنفد رصيده). لازم إعادة تفعيل من صحيفة الإجازات.")
        l = s.scalar(select(EmployeeEffect).where(EmployeeEffect.employee_id == emp_id, EmployeeEffect.date == date))
        if effect in ("", "لا تغيير"):
            if l: s.delete(l)
        else:
            if not l:
                l = EmployeeEffect(employee_id=emp_id, date=date); s.add(l)
            l.effect = effect; l.shift = shift or l.shift or shift_on(emp_id, date, s=s); l.late_minutes = int(late or 0); l.created_by = user
            if extra: l.extra = extra
        s.commit()


def set_leave_block(emp_id, blocked, user=""):
    """إيقاف/تفعيل صرف الإجازات للموظف (استنفاد الرصيد)."""
    with db.session() as s:
        e = s.get(Employee, emp_id)
        if not e:
            raise ValueError("الموظف غير موجود")
        e.leave_blocked = bool(blocked); s.commit()
        try:
            log_action("إيقاف صرف إجازات" if blocked else "إعادة تفعيل صرف إجازات",
                       f"{e.code} - {e.name}", user=user or None)
        except Exception:
            pass


def is_leave_blocked(emp_id):
    with db.session() as s:
        e = s.get(Employee, emp_id)
        return bool(e and e.leave_blocked)


def leave_exhausted_ack_html(emp_id, date=None):
    """إقرار استنفاد رصيد الإجازات — للطباعة والتوقيع (بدون أي أرقام رصيد متبقٍّ)."""
    import html as _h
    date = date or dt.date.today()
    with db.session() as s:
        e = s.get(Employee, emp_id)
    name = _h.escape(e.name if e else "")
    code = _h.escape(e.code if e else "")
    dept = _h.escape((e.form_emp or "") if e else "")
    company = _company_name()
    return f"""<html dir="rtl"><body style="font-family:'Segoe UI',Tahoma;font-size:13pt;line-height:2.1;padding:16px 28px">
<div style="text-align:center"><b style="font-size:16pt">{_h.escape(company)}</b><br>
<span style="color:#555">إدارة الشؤون الإدارية والموارد البشرية</span></div>
<h2 style="text-align:center;color:#B45309;margin:20px 0;border:2px solid #B45309;border-radius:8px;padding:10px">
إقرار استنفاد رصيد الإجازات</h2>
<p style="text-align:left;color:#555">التاريخ: {date.strftime('%d/%m/%Y')}</p>
<p>أقر أنا الموظف / <b>{name}</b> — الكود <b>{code}</b> — قسم <b>{dept}</b></p>
<p>بأنني قد <b>استنفدت كامل رصيد إجازاتي</b> لدى الشركة، وأنه <b>لم يَعُد لديّ أي رصيد إجازات</b>.</p>
<p>وأتعهد بعدم المطالبة بأي إجازة بعد تاريخه إلا وفقًا للوائح الشركة وقانون العمل،
وأتحمّل ما يترتب على أي انقطاع عن العمل من جزاءات.</p>
<br><br>
<table width="100%" style="margin-top:30px"><tr>
<td style="text-align:center">توقيع الموظف<br><br>.............................</td>
<td style="text-align:center">مدير الشؤون الإدارية<br><br>.............................</td>
<td style="text-align:center">يعتمد ،، الإدارة<br><br>.............................</td>
</tr></table></body></html>"""


def add_balance(emp_id, annual=0, casual=0, year=None):
    from . import leaves
    leaves.set_balance(emp_id, float(annual or 0), float(casual or 0), add=True, year=year or 0)


def set_balance(emp_id, annual=None, casual=None, year=None):
    """رصيد السنة الكلي (شامل المرحّل): بيتسجّل رصيد السنة من غير ترحيل فوقه."""
    from . import leaves
    v = leaves.year_of(emp_id, year or dt.date.today().year)
    leaves.set_balance(emp_id, v.at if annual is None else float(annual), v.ct if casual is None else float(casual), year=year or 0, carry=False)


def find_employees(q, limit=30):
    """بحث سريع للموظف بالكود أو الاسم (للـ مؤثرات)."""
    with db.session() as s:
        like = f"%{q.strip()}%"
        return [(e.id, e.code, e.name, e.form_emp, e.sub_form_emp)
                for e in s.scalars(select(Employee).where(
                    or_(db.hit(like, Employee.name), db.hit(like, Employee.code))).order_by(Employee.code).limit(limit)).all()]


# ====== المرتب والاستحقاقات (سرّي — الاستحقاقات فقط) ======
import random as _rnd
from .models import (EmployeeSalary, SalaryEditLog, SalaryEditPermit, CardSwipe, Station,
                     ITCustody, ClinicVisit, PostalLetter, Warning, Certificate,
                     IncomeField, EmployeeIncomeValue, CashboxReceipt)


def get_salary(emp_id):
    import json
    with db.session() as s:
        sal = s.scalar(select(EmployeeSalary).where(EmployeeSalary.employee_id == emp_id))
        if not sal:
            return None
        try:
            extra = json.loads(sal.extra) if sal.extra else {}
        except Exception:
            extra = {}
        d = {"shamel": sal.shamel, "adaa": sal.adaa, "arbah": sal.arbah, "tamayoz": sal.tamayoz,
             "taqyeem": sal.taqyeem, "shahri": sal.shahri, "locked": sal.locked, "extra": extra,
             "tamayoz1": sal.tamayoz1, "tamayoz2": sal.tamayoz2, "tamayoz3": sal.tamayoz3, "tamayoz20": sal.tamayoz20}
        # الإجمالي = مجموع كل بند «داخل في الإجمالي» (ثابت أو مُدار) — بقيمته من العمود أو من extra
        total = 0.0
        for it in pay_all_items():
            if not it["in_total"]:
                continue
            total += float((getattr(sal, it["key"], 0) if it["col"] else extra.get(it["key"], 0)) or 0)
        d["total"] = total
        return d


def save_salary(emp_id, vals, user="", is_admin=False, first_time=False):
    """حفظ/تعديل المرتب. أول حفظ حر. بعد كده أي تعديل:
    - لازم أدمن أو تصريح معتمد.
    - بيتسجّل في SalaryEditLog (تنبيه للمدير).
    يرجّع (تم؟, رسالة)."""
    with db.session() as s:
        emp = s.get(Employee, emp_id)
        if not emp:
            return False, "الموظف غير موجود"
        sal = s.scalar(select(EmployeeSalary).where(EmployeeSalary.employee_id == emp_id))
        new = sal is None
        if new:
            sal = EmployeeSalary(employee_id=emp_id, created_by=user); s.add(sal); first_time = True
        # صلاحية التعديل (مش أول مرة)
        if not first_time and sal.locked and not is_admin:
            permit = s.scalar(select(SalaryEditPermit).where(
                SalaryEditPermit.employee_id == emp_id, SalaryEditPermit.status == "approved"))
            if not permit:
                return False, "المرتب متقفل — محتاج تصريح من المدير (قسم الاستحقاقات)."
            permit.status = "used"
        # سجّل التغييرات للتنبيه
        FIELDS = ["shamel", "adaa", "arbah", "tamayoz", "taqyeem", "shahri", "tamayoz1", "tamayoz2", "tamayoz3", "tamayoz20"]
        for f in FIELDS:
            if f in vals:
                old = getattr(sal, f) or 0
                nv = float(vals[f] or 0)
                if abs(old - nv) > 0.001 and not first_time:
                    s.add(SalaryEditLog(employee_id=emp_id, emp_code=emp.code, emp_name=emp.name,
                                        field=f, old_value=old, new_value=nv, by_user=user))
                setattr(sal, f, nv)
        # البنود الإضافية (extra) — بتيجي في vals["extra"] = {key: value}
        if "extra" in vals and isinstance(vals["extra"], dict):
            import json
            try:
                old_extra = json.loads(sal.extra) if sal.extra else {}
            except Exception:
                old_extra = {}
            lbls = {it["key"]: it["label"] for it in pay_custom_items()}
            new_extra = dict(old_extra)
            for k, val in vals["extra"].items():
                nv = float(val or 0)
                old = float(old_extra.get(k, 0) or 0)
                if abs(old - nv) > 0.001 and not first_time:
                    s.add(SalaryEditLog(employee_id=emp_id, emp_code=emp.code, emp_name=emp.name,
                                        field=lbls.get(k, k), old_value=old, new_value=nv, by_user=user))
                new_extra[k] = nv
            sal.extra = json.dumps(new_extra, ensure_ascii=False)
        sal.locked = True
        tgt = f"{emp.code} — {emp.name}"
        s.commit()
    log_action("تسجيل مرتب" if first_time else "تعديل مرتب", tgt, user=user or None)
    return True, "اتسجّل المرتب" if first_time else "اتعدّل المرتب (اتبعت تنبيه للمدير)"


def salary_alerts(unseen_only=True):
    with db.session() as s:
        q = select(SalaryEditLog).order_by(SalaryEditLog.created_at.desc())
        if unseen_only:
            q = q.where(SalaryEditLog.seen == False)
        return [{"id": l.id, "code": l.emp_code, "name": l.emp_name, "field": l.field,
                 "old": l.old_value, "new": l.new_value, "by": l.by_user, "at": l.created_at}
                for l in s.scalars(q.limit(200)).all()]


def mark_alerts_seen():
    with db.session() as s:
        for l in s.scalars(select(SalaryEditLog).where(SalaryEditLog.seen == False)).all():
            l.seen = True
        s.commit()


def request_salary_permit(emp_id, user, reason=""):
    with db.session() as s:
        emp = s.get(Employee, emp_id)
        s.add(SalaryEditPermit(employee_id=emp_id, emp_code=emp.code if emp else "", requested_by=user, reason=reason))
        s.commit()


def approve_salary_permit(permit_id, admin):
    with db.session() as s:
        p = s.get(SalaryEditPermit, permit_id)
        if p:
            p.status = "approved"; p.approved_by = admin; p.approved_at = dt.datetime.now()
            s.commit()


def salary_permits(status="pending"):
    with db.session() as s:
        q = select(SalaryEditPermit, Employee).join(Employee, Employee.id == SalaryEditPermit.employee_id)
        if status:
            q = q.where(SalaryEditPermit.status == status)
        return [{"id": p.id, "code": p.emp_code, "name": e.name, "by": p.requested_by,
                 "reason": p.reason, "status": p.status, "at": p.created_at}
                for p, e in s.execute(q.order_by(SalaryEditPermit.created_at.desc())).all()]


def entitlements(search=None, factory=None, limit=6000):
    """قائمة الاستحقاقات (المرتبات) — سرّية. الإجمالي = مجموع كل بند داخل في الإجمالي."""
    import json
    items = pay_all_items()
    with db.session() as s:
        q = select(Employee, EmployeeSalary).join(EmployeeSalary, EmployeeSalary.employee_id == Employee.id)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        if search:
            like = f"%{search.strip()}%"
            q = q.where(or_(db.hit(like, Employee.name), db.hit(like, Employee.code)))
        rows = []
        for e, sal in s.execute(q.order_by(Employee.code).limit(limit)).all():
            try:
                extra = json.loads(sal.extra) if sal.extra else {}
            except Exception:
                extra = {}
            vals = {}
            total = 0.0
            for it in items:
                v = float((getattr(sal, it["key"], 0) if it["col"] else extra.get(it["key"], 0)) or 0)
                vals[it["key"]] = v
                if it["in_total"]:
                    total += v
            rows.append({"id": e.id, "code": e.code, "name": e.name, "dept": e.form_emp, "sub": e.sub_form_emp,
                         "shamel": sal.shamel, "adaa": sal.adaa, "arbah": sal.arbah, "tamayoz": sal.tamayoz,
                         "shahri": sal.shahri, "total": total, "total_tz": sum(vals[it["key"]] for it in items if it.get("tz")), "extra": extra, "vals": vals})
        return rows


# ====== كروت الموظفين ======
def gen_card_code():
    return f"{_rnd.randint(0, 9999999999):010d}"


def set_card(emp_id, card_code, user=""):
    with db.session() as s:
        emp = s.get(Employee, emp_id)
        if not emp:
            return False, "الموظف غير موجود"
        clash = s.scalar(select(Employee).where(Employee.card_code == card_code, Employee.id != emp_id))
        if card_code and clash:
            return False, f"كود الكارت ده متسجّل للموظف {clash.name} ({clash.code})"
        emp.card_code = card_code
        tgt = f"{emp.code} — {emp.name}"
        s.commit()
    log_action("تسجيل كارت", tgt, card_code, user=user or None)
    return True, "اتحفظ كود الكارت"


def employee_by_card(card_code):
    with db.session() as s:
        e = s.scalar(select(Employee).where(Employee.card_code == card_code))
        if not e:
            return None
        return {"id": e.id, "code": e.code, "name": e.name, "dept": e.form_emp, "sub": e.sub_form_emp,
                "factory": e.factory, "card_code": e.card_code, "shift": e.shift, "status": e.status}


# ====== محطات الحضور + ضرب الكارت ======
def stations():
    with db.session() as s:
        return [{"id": st.id, "code": st.code, "name": st.name, "factory": st.factory, "active": st.active}
                for st in s.scalars(select(Station).order_by(Station.code)).all()]


def save_station(code, name, factory="", sid=None):
    with db.session() as s:
        st = s.get(Station, sid) if sid else s.scalar(select(Station).where(Station.code == code))
        if not st:
            st = Station(code=code, name=name, factory=factory); s.add(st)
        else:
            st.code = code; st.name = name; st.factory = factory
        s.commit()


def _overnight(g): return bool(g) and _hhmm_to_min(g["exit_close"]) < _hhmm_to_min(g["entry_open"])


def shift_on(emp_id, day, default="", s=None):
    """وردية الموظف في اليوم ده: من جدول الورديات اليومي (يدوي أو مستورد)، ولو مش متسجّل يوم ليه يبقى ورديته الثابتة."""
    from .models import EmployeeShiftDay as D
    if s is None:
        with db.session() as s1: return shift_on(emp_id, day, default, s1)
    x = s.scalar(select(D.shift).where(D.employee_id == emp_id, D.date == day))
    return x if x in SHIFTS else default or s.scalar(select(Employee.shift).where(Employee.id == emp_id)) or ""


def swipe_plan(emp_id, shift, now=None):
    """(النوع، يوم الشغل، الوردية) للضربة دلوقتي. الوردية اللي بتعدّي نص الليل: خروج الصبح بتاع وردية إمبارح،
    والضربة جوه نافذة الانصراف = انصراف حتى لو أول ضربة في اليوم (ناسي كارت الحضور)."""
    now = now or dt.datetime.now(); gs = gate_settings(); m = now.hour * 60 + now.minute; day = now.date(); y = day - dt.timedelta(days=1)
    with db.session() as s:
        sh, ys = shift_on(emp_id, day, shift, s), shift_on(emp_id, y, shift, s)
        if _overnight(gs.get(ys)) and m < _hhmm_to_min(gs[ys]["entry_open"]):      # وردية إمبارح الليلية: لسه ماخرجش منها، أو النهارده كمان ليلية
            l = s.scalar(select(EmployeeEffect).where(EmployeeEffect.employee_id == emp_id, EmployeeEffect.date == y, EmployeeEffect.effect == "حضور"))
            if _overnight(gs.get(sh)) or l and l.log_in and not l.out_time: day, sh = y, ys
    g = gs.get(sh)
    if g:
        w = lambda a, b: (lambda lo, hi: lo <= m <= hi if lo <= hi else m >= lo or m <= hi)(_hhmm_to_min(g[a]), _hhmm_to_min(g[b]))
        if w("entry_open", "entry_close"): return "حضور", day, sh
        if w("exit_open", "exit_close"): return "انصراف", day, sh
    with db.session() as s:
        l = s.scalar(select(EmployeeEffect).where(EmployeeEffect.employee_id == emp_id, EmployeeEffect.date == day, EmployeeEffect.effect == "حضور"))
        return ("انصراف" if l and l.log_in else "حضور"), day, sh


def swipe_card(card_code, station="", kind="", now=None):
    """ضربة كارت: تربط بالموظف وتسجّل الحركة على يوم الشغل بتاعها. يرجّع بيانات الموظف أو None.
    kind فاضي = تلقائي. already = اتسجّل قبل كده، clash = اليوم متسجّل عليه مؤثر تاني (غياب/إجازة) فالحضور مااتسجّلش."""
    now = now or dt.datetime.now(); emp = employee_by_card(card_code); already, clash, hm = False, "", now.strftime("%H:%M")
    if emp and emp.get("status") not in (None, "", "active"): raise ValueError(f"{emp['name']} ({emp['code']}) {ST_AR.get(emp['status'], 'موقوف')} — راجع شؤون العاملين")
    auto, day, sh = swipe_plan(emp["id"], emp["shift"], now) if emp else ("حضور", now.date(), ""); kind = kind or auto
    with db.session() as s:
        s.add(CardSwipe(card_code=card_code, station=station, kind=kind, employee_id=emp["id"] if emp else None, shift=sh, swipe_at=now))
        ex = s.scalar(select(EmployeeEffect).where(EmployeeEffect.employee_id == emp["id"], EmployeeEffect.date == day)) if emp else None
        if emp and kind == "حضور":
            if not ex: s.add(EmployeeEffect(employee_id=emp["id"], date=day, effect="حضور", shift=sh, log_in=hm, late_minutes=late_minutes_for(sh, hm)))      # التأخير بيتحسب لحظة الضربة
            elif ex.effect != "حضور": clash = ex.effect
            elif not ex.log_in: ex.log_in = hm                 # متحضّر يدوي من غير وقت
            else: already = True
        elif emp and ex and ex.effect == "حضور": ex.out_time = hm      # عشان «من بالداخل الآن» يعرف إنه خرج
        s.commit()
    return dict(emp, already=already, clash=clash, kind=kind, day=day) if emp else None


def recent_swipes(limit=50, station=None):
    with db.session() as s:
        q = select(CardSwipe, Employee).outerjoin(Employee, Employee.id == CardSwipe.employee_id)
        if station:
            q = q.where(CardSwipe.station == station)
        rows = []
        for sw, e in s.execute(q.order_by(CardSwipe.swipe_at.desc()).limit(limit)).all():
            rows.append({"id": sw.id, "card": sw.card_code, "name": e.name if e else "— غير معروف —",
                         "code": e.code if e else "", "station": sw.station, "kind": sw.kind, "at": sw.swipe_at})
        return rows


# ====== الورديات ======
SHIFTS = {
    "الوردية الأولى": ("07:30", "15:30", 0),      # صباحية — نافذة الحضور 7–9ص، الانصراف 2:05–4م
    "الوردية الثانية": ("15:00", "22:30", 0),     # مسائية — نافذة الحضور 2:30–4م، الانصراف 10:10–11م
    "الوردية الثالثة": ("22:00", "07:30", 1),     # ليلية — نافذة الحضور 10–11:10م — ساعة واحدة تتحسب للعامل
}
NIGHT_HOURS_PER_SHIFT = 1.0   # ساعة واحدة لكل ليلة تالتة (مش ساعتين)
DEFAULT_GRACE_MIN = 15        # فترة السماح الافتراضية (قابلة للتعديل من الإعدادات)

# ضبط ماكينة الحضور والانصراف (بوابة الأمن) — مواعيد لكل وردية، قابلة للتعديل:
#   entry_open / entry_close : نافذة الحضور (يفتح من / يقفل عند) — مفيش بصم بعد الإغلاق
#   late_from                : بدء احتساب التأخير من الساعة (أي بصمة بعدها = تأخير)
#   exit_open / exit_close   : نافذة الانصراف (يفتح من / يقفل عند)
SHIFT_KEYS = {"الوردية الأولى": "1", "الوردية الثانية": "2", "الوردية الثالثة": "3"}
GATE_DEFAULT = {
    "الوردية الأولى":  {"entry_open": "07:00", "late_from": "08:15", "entry_close": "09:00", "exit_open": "14:05", "exit_close": "16:00"},
    "الوردية الثانية": {"entry_open": "14:30", "late_from": "15:30", "entry_close": "16:00", "exit_open": "22:10", "exit_close": "23:00"},
    "الوردية الثالثة": {"entry_open": "22:00", "late_from": "23:10", "entry_close": "23:10", "exit_open": "07:45", "exit_close": "09:09"},
}
GATE_FIELDS = ("entry_open", "late_from", "entry_close", "exit_open", "exit_close")


def grace_minutes():
    """فترة السماح الحالية (دقائق) — من الإعدادات، افتراضي 15."""
    from . import services as sv
    try:
        v = sv.get_setting("late_grace_min")
        return int(v) if v else DEFAULT_GRACE_MIN
    except Exception:
        return DEFAULT_GRACE_MIN


def set_grace_minutes(minutes):
    from . import services as sv
    sv.set_settings({"late_grace_min": str(int(minutes))})


def _shift_start_min(shift):
    """بداية الوردية بالدقائق من منتصف الليل."""
    hm = SHIFTS.get(shift, SHIFTS["الوردية الأولى"])[0]
    h, m = hm.split(":")
    return int(h) * 60 + int(m)


def _hhmm_to_min(hm):
    try:
        h, m = str(hm).split(":")[:2]
        return int(h) * 60 + int(m)
    except (ValueError, IndexError):
        return 0


def gate_settings():
    """مواعيد ماكينة الحضور لكل وردية (من الإعدادات، وإلا الافتراضي)."""
    from . import services as sv
    out = {}
    for sh, default in GATE_DEFAULT.items():
        rec = dict(default)
        for f in GATE_FIELDS:
            try:
                v = sv.get_setting(f"gate_{SHIFT_KEYS[sh]}_{f}")
            except Exception:
                v = None
            if v:
                rec[f] = v
        out[sh] = rec
    return out


def set_gate_settings(mapping):
    """حفظ مواعيد الماكينة. mapping: {اسم الوردية: {entry_open, late_from, entry_close, exit_open, exit_close}}."""
    from . import services as sv
    data = {}
    for sh, rec in mapping.items():
        if sh not in SHIFT_KEYS:
            continue
        for f in GATE_FIELDS:
            if f in rec and rec[f]:
                data[f"gate_{SHIFT_KEYS[sh]}_{f}"] = rec[f]
    if data:
        sv.set_settings(data)


def late_from_times():
    """ساعة بدء احتساب التأخير لكل وردية."""
    g = gate_settings()
    return {sh: g[sh]["late_from"] for sh in g}


def set_late_from_times(mapping):
    """توافق خلفي: حفظ ساعة بدء التأخير فقط."""
    set_gate_settings({sh: {"late_from": v} for sh, v in mapping.items()})


LATE_TIER2_AFTER = 15   # دقائق بعد بدء التأخير تبدأ عندها «تأخير رقم 2»


def gate_attendance(date, shift=None, factory=None):
    """بيان دخول الموظفين الحاضرين بالبوابة فقط (حضور) — بأوقات الدخول وحالة التأخير."""
    lf = late_from_times()
    with db.session() as s:
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.date == date, EmployeeEffect.effect == "حضور")
        if shift and shift != "all":
            q = q.where(EmployeeEffect.shift == shift)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        rows = []
        for l, e in s.execute(q.order_by(Employee.form_emp, Employee.code)).all():
            lin = l.log_in or ""
            sh = l.shift or e.shift or "الوردية الأولى"
            status, tier = "بدون تأخير", 0
            ls = lf.get(sh)
            if lin and ls:
                m = late_minutes_for(sh, lin, lf)               # نفس حساب التأخيرات (والليلية بعد نص الليل)
                if m > 0:
                    tier = 2 if m > LATE_TIER2_AFTER else 1
                    status = f"تأخير رقم {tier}"
            rows.append({"id": e.id, "code": e.code, "name": e.name, "sub": e.sub_form_emp or "",
                         "dept": e.form_emp or "", "factory": e.factory or "", "shift": sh,
                         "status": status, "tier": tier, "log_in": lin, "out_time": l.out_time or ""})
    return rows


def gate_attendance_by_dept(date, shift=None, factory=None):
    """بيان مجمع بالأقسام: عدد الحاضرين وعدد المتأخرين لكل قسم فرعي."""
    rows = gate_attendance(date, shift, factory)
    g = {}
    for r in rows:
        d = g.setdefault(r["sub"] or r["dept"] or "—", {"dept": r["sub"] or r["dept"] or "—",
                                                         "present": 0, "late1": 0, "late2": 0})
        d["present"] += 1
        if r["tier"] == 1:
            d["late1"] += 1
        elif r["tier"] == 2:
            d["late2"] += 1
    return sorted(g.values(), key=lambda x: -x["present"])


def gate_open_for(shift, now_hhmm=None):
    """هل البوابة مفتوحة للبصم (حضور/انصراف) دلوقتي للوردية دي؟
    يرجّع (مفتوحة؟, رسالة). البصم ممنوع خارج نافذتي الحضور والانصراف."""
    g = gate_settings().get(shift)
    if not g:
        return True, ""
    if now_hhmm is None:
        now_hhmm = dt.datetime.now().strftime("%H:%M")
    now = _hhmm_to_min(now_hhmm)

    def _in(a, b):
        lo, hi = _hhmm_to_min(g[a]), _hhmm_to_min(g[b])
        return (lo <= now <= hi) if lo <= hi else (now >= lo or now <= hi)  # يلفّ بعد منتصف الليل

    if _in("entry_open", "entry_close"):
        return True, "نافذة الحضور"
    if _in("exit_open", "exit_close"):
        return True, "نافذة الانصراف"
    return False, f"البوابة مغلقة حاليًا خارج مواعيد {shift} (حضور {g['entry_open']}–{g['entry_close']})"


def _ignored_day(s, emp_id, day):
    """اليوم يتجاهل في التأخير لو فيه إذن أو مأمورية."""
    from .models import EmployeeExit, EmployeeEffect
    if s.scalar(select(EmployeeExit).where(EmployeeExit.employee_id == emp_id, EmployeeExit.date == day)):
        return True
    l = s.scalar(select(EmployeeEffect).where(EmployeeEffect.employee_id == emp_id, EmployeeEffect.date == day))
    if l and l.effect == "مأمورية":
        return True
    return False


def late_minutes_for(shift, log_in, late_from=None):
    """دقايق تأخير بصمة واحدة = وقت البصمة − ساعة «بدء احتساب التأخير» للوردية (0 لو مش متأخر)."""
    if not log_in:
        return 0
    if late_from is None:
        late_from = late_from_times()
    try:
        h, m = log_in.split(":")[:2]
        in_min = int(h) * 60 + int(m)
    except (ValueError, IndexError):
        return 0
    sh = shift if shift in late_from else "الوردية الأولى"
    thr = _hhmm_to_min(late_from[sh])
    # الوردية الثالثة ليلية: لو البصمة بعد منتصف الليل تُعامل كاليوم التالي
    if sh == "الوردية الثالثة" and in_min < 360 and thr > 720:
        in_min += 1440
    diff = in_min - thr
    return diff if diff > 0 else 0


def compute_lateness(year, month, user=""):
    """احتساب التأخير التلقائي من البصمات خلال الدورة (مطابق لماكينة بوابة الأمن):
    تأخير = وقت البصمة − ساعة «بدء احتساب التأخير» للوردية. يتجاهل أيام الإذن والمأمورية.
    يحدّث late_minutes في المؤثرات. يرجّع عدد السجلات اللي اتحسبت."""
    start, end = cycle_bounds(year, month)
    late_from = late_from_times()
    n = 0
    with db.session() as s:
        logs = s.scalars(select(EmployeeEffect).where(
            EmployeeEffect.date >= start, EmployeeEffect.date <= end,
            EmployeeEffect.effect == "حضور", EmployeeEffect.log_in != "")).all()
        for l in logs:
            if _ignored_day(s, l.employee_id, l.date):
                l.late_minutes = 0
                continue
            l.late_minutes = late_minutes_for(l.shift, l.log_in, late_from)
            n += 1
        s.commit()
    log_action("احتساب تأخير", f"دورة {month}/{year}", f"{n} بصمة", user=user or None)
    return n


def lateness_stats(year, month, factory=None):
    """إحصائيات التأخير: تصنيف الموظفين بعدد مرات التأخير (أول/تاني/3/4/5/بدون)."""
    start, end = cycle_bounds(year, month)
    with db.session() as s:
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.date >= start, EmployeeEffect.date <= end)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        times = {}      # emp_id -> عدد مرات التأخير
        minutes = {}    # emp_id -> إجمالي الدقايق
        emps = set()
        for l, e in s.execute(q).all():
            emps.add(l.employee_id)
            if l.late_minutes > 0:
                times[l.employee_id] = times.get(l.employee_id, 0) + 1
                minutes[l.employee_id] = minutes.get(l.employee_id, 0) + l.late_minutes
        buckets = {"1": 0, "2": 0, "3": 0, "4": 0, "5+": 0}
        for eid, cnt in times.items():
            if cnt == 1: buckets["1"] += 1
            elif cnt == 2: buckets["2"] += 1
            elif cnt == 3: buckets["3"] += 1
            elif cnt == 4: buckets["4"] += 1
            else: buckets["5+"] += 1
        return {"total_emps": len(emps), "late_emps": len(times), "clean": len(emps) - len(times),
                "buckets": buckets, "total_minutes": sum(minutes.values()),
                "in_1_5": sum(1 for c in times.values() if 1 <= c <= 5)}


def reset_lateness(year, month, factory=None, user=""):
    """تصفير تأخيرات الدورة (المصنع المختار بس لو متحدّد). يرجّع العدد."""
    start, end = cycle_bounds(year, month)
    with db.session() as s:
        q = select(EmployeeEffect).where(EmployeeEffect.date >= start, EmployeeEffect.date <= end, EmployeeEffect.late_minutes > 0)
        if factory and factory != "all": q = q.where(EmployeeEffect.employee_id.in_(select(Employee.id).where(Employee.factory == factory)))
        l = s.scalars(q).all()
        for x in l: x.late_minutes = 0
        s.commit()
    log_action("تصفير تأخيرات", f"دورة {month}/{year}", f"{len(l)} سجل" + (f" — {factory}" if factory and factory != "all" else ""), user=user or None); return len(l)


def assign_shift(emp_id, shift):
    with db.session() as s:
        emp = s.get(Employee, emp_id)
        if emp:
            emp.shift = shift; s.commit()


def shifts_list(factory=None, shift=None, search=None, limit=500):
    with db.session() as s:
        q = select(Employee)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        if shift and shift != "all":
            q = q.where(Employee.shift == shift)
        if search:
            like = f"%{search.strip()}%"
            q = q.where(or_(db.hit(like, Employee.name), db.hit(like, Employee.code)))
        return [{"id": e.id, "code": e.code, "name": e.name, "factory": e.factory,
                 "dept": e.form_emp, "sub": e.sub_form_emp, "shift": e.shift}
                for e in s.scalars(q.order_by(Employee.code).limit(limit)).all()]


def calendar_bounds(year, month):
    """حدود الشهر التقويمي (دورة الإضافي): 1 → 30/31."""
    import calendar as _cal
    last = _cal.monthrange(year, month)[1]
    return dt.date(year, month, 1), dt.date(year, month, last)


def third_shift_report(year, month, d1=None, d2=None, exclude_fridays=False,
                       exclude_dates=None, emp_id=None, factory=None, detail=False):
    """تقرير الوردية الثالثة (الليلية) = إضافي: ساعة واحدة لكل ليلة. دورة تقويمية (1→30/31).
    فلاتر: مدى تواريخ، استبعاد الجُمَع، استبعاد تواريخ محددة، موظف، مصنع. detail=أسلوب تفصيلي يوم بيوم."""
    start, end = calendar_bounds(year, month)
    if d1:
        start = d1
    if d2:
        end = d2
    excl = set(exclude_dates or [])
    with db.session() as s:
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.shift == "الوردية الثالثة", EmployeeEffect.effect == "حضور",
            EmployeeEffect.date >= start, EmployeeEffect.date <= end)
        if emp_id:
            q = q.where(EmployeeEffect.employee_id == emp_id)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        by_emp = {}; detail_rows = []; excluded = 0
        for l, e in s.execute(q.order_by(Employee.code, EmployeeEffect.date)).all():
            if (exclude_fridays and l.date.weekday() == 4) or (l.date in excl):
                excluded += 1
                continue
            d = by_emp.setdefault(l.employee_id, {"code": e.code, "name": e.name, "factory": e.factory,
                                                  "nights": 0, "first": l.date, "last": l.date})
            d["nights"] += 1; d["last"] = l.date
            if detail:
                detail_rows.append({"code": e.code, "name": e.name, "factory": e.factory,
                                    "date": l.date, "day": AR_DAYS[l.date.weekday()], "hours": NIGHT_HOURS_PER_SHIFT})
        rows = []
        for v in by_emp.values():
            v["hours"] = v["nights"] * NIGHT_HOURS_PER_SHIFT
            v["first_night"] = v["first"]; v["last_night"] = v["last"]
            rows.append(v)
        rows.sort(key=lambda r: -r["hours"])
        tot_nights = sum(r["nights"] for r in rows)
        return {"rows": rows, "detail_rows": detail_rows, "total_nights": tot_nights,
                "total_hours": tot_nights * NIGHT_HOURS_PER_SHIFT, "employees": len(rows),
                "excluded": excluded,
                "avg": round(tot_nights / len(rows), 1) if rows else 0}


# ====== التأخيرات ======
def delays(year=None, month=None, factory=None, search=None):
    with db.session() as s:
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.late_minutes > 0)
        if year and month:
            start, end = cycle_bounds(year, month)
            q = q.where(EmployeeEffect.date >= start, EmployeeEffect.date <= end)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        if search:
            like = f"%{search.strip()}%"
            q = q.where(or_(db.hit(like, Employee.name), db.hit(like, Employee.code)))
        rows = []
        for l, e in s.execute(q.order_by(EmployeeEffect.date.desc(), Employee.code)).all():      # كان بيقف عند 500
            rows.append({"id": e.id, "effect_id": l.id, "code": e.code, "name": e.name, "dept": e.form_emp, "date": l.date,
                         "shift": l.shift, "late": l.late_minutes, "log_in": l.log_in})
        return rows


def set_delay(emp_id, date, minutes, user=""):
    with db.session() as s:
        l = s.scalar(select(EmployeeEffect).where(EmployeeEffect.employee_id == emp_id, EmployeeEffect.date == date))
        if not l:
            l = EmployeeEffect(employee_id=emp_id, date=date, effect="حضور"); s.add(l)
        l.late_minutes = int(minutes or 0); l.created_by = user
        s.commit()


# ====== إحصائيات المؤثرات ======
def effects_stats(year, month, factory=None):
    start, end = cycle_bounds(year, month)
    with db.session() as s:
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.date >= start, EmployeeEffect.date <= end)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        counts = {e: 0 for e in EFFECTS}
        late_total = late_emps = 0
        emps = set()
        for l, e in s.execute(q).all():
            counts[l.effect] = counts.get(l.effect, 0) + 1
            emps.add(l.employee_id)
            if l.late_minutes > 0:
                late_total += l.late_minutes; late_emps += 1
        return {"counts": counts, "employees": len(emps), "late_total": late_total,
                "late_emps": late_emps, "total_moves": sum(counts.values())}


# ====== عهد تكنولوجيا المعلومات ======
def it_custody_list(status=None, search=None):
    with db.session() as s:
        q = select(ITCustody, Employee).join(Employee, Employee.id == ITCustody.employee_id)
        if status: q = q.where(ITCustody.status == status)
        if search:
            like = f"%{search.strip()}%"; q = q.where(or_(*(db.hit(like, c) for c in (Employee.name, Employee.code, ITCustody.item, ITCustody.serial))))
        return [{"id": c.id, "code": e.code, "name": e.name, "item": c.item, "serial": c.serial,
                 "qty": c.qty, "given": c.given_at, "returned": c.returned_at, "status": c.status, "note": c.note}
                for c, e in s.execute(q.order_by(ITCustody.given_at.desc(), ITCustody.id.desc())).all()]


def custody_holder(serial):
    """الجهاز بالسيريال ده لسه مع مين؟ (مسلّم ومارجعش)"""
    if not _s(serial): return ""
    with db.session() as s:
        e = s.scalar(select(Employee).join(ITCustody, ITCustody.employee_id == Employee.id).where(func.lower(ITCustody.serial) == _s(serial).lower(), ITCustody.status != "مرتجعة")); return f"{e.code} — {e.name}" if e else ""


def save_custody(emp_id, item, serial="", qty=1, note="", cid=None, user=""):
    with db.session() as s:
        c = s.get(ITCustody, cid) if cid else None
        if not c:
            c = ITCustody(employee_id=emp_id); s.add(c)
        c.item = item; c.serial = serial; c.qty = qty; c.note = note
        e = s.get(Employee, c.employee_id); s.commit(); log_action("تعديل عهدة" if cid else "تسليم عهدة", f"{e.code} — {e.name}", f"{item} {serial} × {qty}".strip(), user=user or None)


def return_custody(cid, user=""):
    with db.session() as s:
        c = s.get(ITCustody, cid)
        if not c or c.status == "مرتجعة": return False
        c.status = "مرتجعة"; c.returned_at = dt.date.today(); e = s.get(Employee, c.employee_id); s.commit()
        log_action("استرداد عهدة", f"{e.code} — {e.name}", f"{c.item} {c.serial} × {c.qty}".strip(), user=user or None); return True


# ====== العيادة ======
def clinic_list(search=None, limit=None):
    with db.session() as s:
        q = select(ClinicVisit, Employee).join(Employee, Employee.id == ClinicVisit.employee_id)
        if search:
            like = f"%{search.strip()}%"
            q = q.where(or_(db.hit(like, Employee.name), db.hit(like, Employee.code)))
        return [{"id": v.id, "code": e.code, "name": e.name, "date": v.date, "complaint": v.complaint,
                 "diagnosis": v.diagnosis, "treatment": v.treatment, "rest": v.rest_days}
                for v, e in s.execute(q.order_by(ClinicVisit.date.desc(), ClinicVisit.id.desc()).limit(limit)).all()]


def save_clinic(emp_id, complaint, diagnosis="", treatment="", rest_days=0, date=None, user="", vid=None):
    if date and date > dt.date.today(): raise ValueError("تاريخ الزيارة ماينفعش يبقى في المستقبل")
    with db.session() as s:
        v = s.get(ClinicVisit, vid) if vid else None
        if not v:
            v = ClinicVisit(employee_id=emp_id, date=date or dt.date.today()); s.add(v)
        v.employee_id = emp_id; v.complaint = complaint; v.diagnosis = diagnosis
        v.treatment = treatment; v.rest_days = int(rest_days or 0); v.by_user = user
        if date:
            v.date = date
        s.commit()
        return v.id


def employee_brief(emp_id):
    with db.session() as s:
        e = s.get(Employee, emp_id)
        if not e:
            return None
        return {"id": e.id, "code": e.code, "name": e.name, "dept": e.form_emp,
                "sub": e.sub_form_emp, "factory": e.factory, "job": e.job, "shift": e.shift}


# ====== حفظ/تعديل موظف ======
GOVERNORATES = ["القاهرة", "الجيزة", "القليوبية", "الإسكندرية", "الشرقية", "المنوفية", "الغربية",
                "الدقهلية", "البحيرة", "كفر الشيخ", "دمياط", "بورسعيد", "الإسماعيلية", "السويس",
                "الفيوم", "بني سويف", "المنيا", "أسيوط", "سوهاج", "قنا", "الأقصر", "أسوان",
                "مطروح", "شمال سيناء", "جنوب سيناء", "البحر الأحمر", "الوادي الجديد", "دمنهور"]
MARITAL = ["أعزب", "متزوج", "مطلق", "أرمل"]


def get_employee(emp_id):
    with db.session() as s:
        e = s.get(Employee, emp_id)
        if not e:
            return None
        return {c: getattr(e, c) for c in ("id", "code", "name", "factory", "form_emp", "sub_form_emp", "job",
                "hire_date", "hire_date_old", "national_id", "insurance_no", "insurance_job", "insurance_date", "education", "specialty",
                "marital", "address", "box_no", "phone", "mobile", "card_code", "contract", "contract_end", "leave_date", "shift", "status", "status_note", "photo", "managers_gate")}


def save_employee(data, emp_id=None, seen=""):
    """حفظ موظف جديد أو تعديل. يرجّع id."""
    from . import seen as _sn
    with db.session() as s:
        _sn.check(s, Employee, emp_id, seen)
        if emp_id:
            e = s.get(Employee, emp_id)
        else:
            code = _s(data.get("code"))
            if not code:
                raise ValueError("لازم كود الموظف")
            if s.scalar(select(Employee).where(Employee.code == code)):
                raise ValueError(f"الكود {code} متسجّل قبل كده")
            e = Employee(code=code); s.add(e)
        with s.no_autoflush:                                    # القديم المتسجّل غلط مايمنعش تعديل باقي البيانات
            if "national_id" in data and _s(data["national_id"]).strip() != (e.national_id or ""): data["national_id"] = check_nid(data["national_id"], emp_id, s)
        for k in ("name", "factory", "form_emp", "sub_form_emp", "job", "national_id", "insurance_no",
                  "insurance_job", "education", "specialty", "marital", "address", "box_no", "phone", "mobile", "contract", "shift", "photo", "status"):
            if k in data:
                setattr(e, k, norm_mobile(data[k]) if k == "mobile" else _s(data[k]))
        if "code" in data and not emp_id:
            pass  # الكود اتحط فوق
        elif "code" in data:
            e.code = _s(data["code"])
        for k in ("hire_date", "hire_date_old", "insurance_date", "leave_date"):
            if k in data: setattr(e, k, _d(data[k]))
        if e.leave_date and e.hire_date and e.leave_date < e.hire_date: raise ValueError("تاريخ ترك الخدمة قبل تاريخ التعيين")
        if "contract_end" in data:
            e.contract_end = _d(data["contract_end"])
        if "managers_gate" in data:
            e.managers_gate = bool(data["managers_gate"])
        if not e.factory and e.form_emp:
            e.factory = _factory_of(e.form_emp)
        s.commit()
        return e.id


# ====== استيراد ملفات الاستحقاقات (إجمالي الدخل + التميز) ======
def _rows_of(path, header_row=1):
    import openpyxl
    wb = openpyxl.load_workbook(path, read_only=True, data_only=True)
    ws = wb.active
    hdr = None; out = []
    for i, r in enumerate(ws.iter_rows(values_only=True), start=1):
        if i < header_row:
            continue
        if i == header_row:
            hdr = [_s(c) for c in r]; continue
        if not any(c not in (None, "") for c in r):
            continue
        out.append(dict(zip(hdr, r)))
    wb.close()
    return out


def _pick(d, *names):
    for n in names:                                  # المطابق بالظبط الأول («تاريخ التعيين» مايلقطش «تاريخ التعيين القديم»)
        for k, v in d.items():
            if k and _norm(k) == _norm(n): return v
    for n in names:
        nn = _norm(n)
        for k, v in d.items():
            if k and _norm(k).startswith(nn):
                return v
    return None


def _f(v):
    try:
        return float(str(v).replace(",", "").strip() or 0)
    except (ValueError, TypeError):
        return 0.0


# ============================================================ استيراد/تصدير موحّد + قوالب
AR_MARITAL = ["أعزب", "متزوج", "مطلق", "أرمل"]
CONTRACT_OPTS = ["عقد", "بدون"]
LEAVE_IMPORT = ["يوم سنوي", "نصف يوم سنوي", "عارضة", "مرضى", "إصابة"]


def _shift_names():
    return list(SHIFTS.keys())


IMPORT_SCHEMAS = {
    "employees": {
        "title": "الموظفين",
        "cols": [
            ("كود الموظف", "code", True), ("اسم الموظف", "name", True),
            ("المصنع", "factory", False), ("الإدارة / القسم", "form_emp", False),
            ("القسم الفرعي", "sub_form_emp", False), ("المسمى الوظيفي", "job", False),
            ("تاريخ التعيين", "hire_date", False), ("تاريخ التعيين القديم", "hire_date_old", False), ("الوردية", "shift", False),
            ("عقد / بدون", "contract", False), ("تاريخ انتهاء العقد", "contract_end", False),
            ("الرقم القومي", "national_id", False),
            ("الرقم التأميني", "insurance_no", False), ("الوظيفة بالتأمينات", "insurance_job", False),
            ("تاريخ الالتحاق بالتأمينات", "insurance_date", False),
            ("المؤهل", "education", False), ("التخصص", "specialty", False),
            ("الحالة الاجتماعية", "marital", False), ("العنوان", "address", False),
            ("رقم البوكس", "box_no", False), ("رقم الموبايل", "mobile", False),
        ],
        "validations": {"الوردية": _shift_names(), "عقد / بدون": CONTRACT_OPTS, "الحالة الاجتماعية": AR_MARITAL},
        "example": ["100099", "محمد أحمد علي", "فينيسيا 1", "الإنتاج", "خط 1", "عامل",
                    "15/01/2020", "", "الوردية الأولى", "عقد", "15/01/2027", "29001010100010", "1234567",
                    "عامل", "01/02/2020", "دبلوم صنايع", "كهرباء", "متزوج", "القاهرة", "12", "01000000000"],
    },
    "effects": {
        "title": "المؤثرات",
        "cols": [("كود الموظف", "code", True), ("التاريخ", "date", True),
                 ("الحركة", "effect", True), ("الوردية", "shift", False), ("التأخير (دقيقة)", "late", False)],
        "validations": {"الحركة": [e for e in EFFECTS if e != "لا تغيير"], "الوردية": _shift_names()},
        "example": ["100099", "20/12/2026", "حضور", "الوردية الأولى", "0"],
    },
    "leaves": {
        "title": "الإجازات",
        "cols": [("كود الموظف", "code", True), ("التاريخ", "date", True), ("نوع الإجازة", "effect", True)],
        "validations": {"نوع الإجازة": LEAVE_IMPORT},
        "example": ["100099", "20/12/2026", "يوم سنوي"],
    },
}


def import_headers(kind):
    return [c[0] for c in IMPORT_SCHEMAS[kind]["cols"]]


def import_template_data(kind):
    """رؤوس الأعمدة + صف مثال + القوائم المنسدلة — لإنشاء قالب فاضي."""
    sch = IMPORT_SCHEMAS[kind]
    return import_headers(kind), [sch["example"]], sch["validations"]


def _emp_by_code(code):
    if not _s(code):
        return None
    with db.session() as s:
        return s.scalar(select(Employee.id).where(Employee.code == _s(code)))


def _has_effect(emp_id, date):
    if not emp_id or not date:
        return False
    with db.session() as s:
        return s.scalar(select(EmployeeEffect.id).where(
            EmployeeEffect.employee_id == emp_id, EmployeeEffect.date == date)) is not None


def parse_import(path, kind):
    """يقرأ الملف ويتحقق من كل صف. يرجّع [{row,data,emp_id,exists,ok,error}]."""
    sch = IMPORT_SCHEMAS[kind]
    allowed = {h: set(v) for h, v in sch["validations"].items()}
    raw = _rows_of(path)
    out = []
    for n, d in enumerate(raw, start=2):   # الصف 1 = الرؤوس
        rec = {key: _pick(d, header) for header, key, _req in sch["cols"]}
        errs = []
        for header, key, req in sch["cols"]:
            if req and not _s(rec.get(key)):
                errs.append(f"«{header}» فاضي")
        if "date" in rec and _s(rec.get("date")) and _d(rec["date"]) is None:
            errs.append("تاريخ غير مفهوم (اكتبه يوم/شهر/سنة)")
        for header, key, _req in sch["cols"]:
            val = _s(rec.get(key))
            if val and header in allowed and val not in allowed[header]:
                errs.append(f"«{header}» = «{val}» مش من القيم المسموحة")
        if kind == "employees":
            nat = _s(rec.get("national_id"))
            if nat and (len(nat) != 14 or not nat.isdigit()):
                errs.append(f"الرقم القومي لازم 14 رقم (دخلت {len(nat)})")
            for header, key in (("تاريخ التعيين", "hire_date"), ("تاريخ التعيين القديم", "hire_date_old"), ("تاريخ الالتحاق بالتأمينات", "insurance_date"), ("تاريخ انتهاء العقد", "contract_end")):
                if _s(rec.get(key)) not in ("", "-", "—") and _d(rec[key]) is None: errs.append(f"«{header}» = «{_s(rec[key])}» مش تاريخ مظبوط (اكتبه يوم/شهر/سنة)")
            mob = norm_mobile(rec.get("mobile"))
            if mob and (len(mob) != 11 or not mob.isdigit()):
                errs.append(f"الموبايل لازم 11 رقم (دخلت {len(mob)})")
        code = _s(rec.get("code"))
        eid = _emp_by_code(code)
        exists = eid is not None
        if kind in ("effects", "leaves") and code and not exists:
            errs.append(f"كود «{code}» مش موجود في الموظفين")
        out.append({"row": n, "data": rec, "emp_id": eid, "exists": exists,
                    "ok": not errs, "error": "؛ ".join(errs)})
    return out


def apply_import(kind, parsed, mode="both", user=""):
    """mode: add=إضافة الجديد بس • update=تحديث الموجود بس • both=الاتنين.
    يرجّع {added, updated, skipped, errors}."""
    added = updated = skipped = 0
    errors = []
    for r in parsed:
        if not r["ok"]:
            skipped += 1; errors.append(r); continue
        d, exists, eid = r["data"], r["exists"], r["emp_id"]
        try:
            if kind == "employees":
                if (exists and mode == "add") or (not exists and mode == "update"):
                    skipped += 1; continue
                payload = {k: v for k, v in d.items() if _s(v) != ""}
                save_employee(payload, emp_id=eid)
                updated += 1 if exists else 0; added += 0 if exists else 1
            else:  # effects / leaves
                date = _d(d["date"]); had = _has_effect(eid, date)
                if (had and mode == "add") or (not had and mode == "update"):
                    skipped += 1; continue
                set_effect(eid, date, _s(d["effect"]), shift=_s(d.get("shift")),
                           late=int(_f(d.get("late"))), user=user, force=True)
                updated += 1 if had else 0; added += 0 if had else 1
        except Exception as ex:
            rr = dict(r); rr["error"] = str(ex); skipped += 1; errors.append(rr)
    return {"added": added, "updated": updated, "skipped": skipped, "errors": errors}


def import_income(path, user="", miss=None):
    """ملف إجمالي الدخل: كود + قسم + اسم + كم يقبض. يحدّث مرتب الموظف.
    لو فيه أعمدة (شامل/أداء/أرباح/تميز) يستخدمها؛ غير كده يحط الإجمالي في الشامل."""
    rows = _rows_of(path)
    n = 0
    with db.session() as s:
        for d in rows:
            code = _s(_pick(d, "الكود", "كود"))
            if not code:
                continue
            e = s.scalar(select(Employee).where(Employee.code == code))
            if not e:
                if miss is not None: miss.append(code)
                continue
            sal = s.scalar(select(EmployeeSalary).where(EmployeeSalary.employee_id == e.id))
            if not sal:
                sal = EmployeeSalary(employee_id=e.id); s.add(sal)
            shamel = _pick(d, "الشامل"); adaa = _pick(d, "الأداء", "الاداء"); arbah = _pick(d, "الأرباح", "الارباح")
            tam = _pick(d, "التميز"); total = _pick(d, "الإجمالي", "الاجمالي", "الدخل", "صافي", "المرتب", "القيمة")
            shahri = _pick(d, "الشهري")
            if shamel is not None or adaa is not None or arbah is not None or tam is not None:
                sal.shamel = _f(shamel); sal.adaa = _f(adaa); sal.arbah = _f(arbah); sal.tamayoz = _f(tam)
            elif total is not None:
                sal.shamel = _f(total); sal.adaa = sal.arbah = sal.tamayoz = 0
            if shahri is not None:
                sal.shahri = _f(shahri)
            sal.locked = True
            n += 1
        s.commit()
    log_action("استيراد إجمالي الدخل", "", f"{n} موظف", user=user or None)
    return n


def import_tamayoz(path, user="", miss=None):
    """ملف التميز: كود + مرتب + تميز 1/2/3/20. يحدّث حقول التميز."""
    rows = _rows_of(path)
    n = 0
    with db.session() as s:
        for d in rows:
            code = _s(_pick(d, "الكود", "كود"))
            if not code:
                continue
            e = s.scalar(select(Employee).where(Employee.code == code))
            if not e:
                if miss is not None: miss.append(code)
                continue
            sal = s.scalar(select(EmployeeSalary).where(EmployeeSalary.employee_id == e.id))
            if not sal:
                sal = EmployeeSalary(employee_id=e.id); s.add(sal)
            t1 = _pick(d, "تميز 1", "تميز1"); t2 = _pick(d, "تميز 2", "تميز2")
            t3 = _pick(d, "تميز 3", "تميز3"); t20 = _pick(d, "تميز 20", "تميز20")
            base = _pick(d, "المرتب", "مرتب")
            if t1 is not None: sal.tamayoz1 = _f(t1)
            if t2 is not None: sal.tamayoz2 = _f(t2)
            if t3 is not None: sal.tamayoz3 = _f(t3)
            if t20 is not None: sal.tamayoz20 = _f(t20)
            tsum = sal.tamayoz1 + sal.tamayoz2 + sal.tamayoz3 + sal.tamayoz20
            if tsum:
                sal.tamayoz = tsum
            sal.locked = True
            n += 1
        s.commit()
    log_action("استيراد التميز", "", f"{n} موظف", user=user or None)
    return n


# ====== أرصدة الإجازات ======
def leave_balances(search=None, limit=20000, year=0):
    from . import leaves
    return leaves.balances(search, year, limit)


# ====== إذن خروج وعودة ======
def save_exit(emp_id, reason, out_time="", back_time="", kind="مهمة عمل", date=None, user="", xid=None):
    from .models import EmployeeExit
    out_time = hhmm(out_time, "وقت الخروج", need=True); back_time = hhmm(back_time, "وقت العودة"); back_ok(out_time, back_time)
    with db.session() as s:
        x = s.get(EmployeeExit, xid) if xid else None
        if not x and s.scalar(select(EmployeeExit.id).where(EmployeeExit.employee_id == emp_id, EmployeeExit.date == (date or dt.date.today()), func.coalesce(EmployeeExit.back_time, "") == "")): raise ValueError("الموظف ده متسجّل له خروج النهارده ولسه مرجعش — سجّل العودة الأول")
        if not x:
            x = EmployeeExit(employee_id=emp_id, date=date or dt.date.today()); s.add(x)
        x.employee_id = emp_id; x.reason = reason; x.out_time = out_time
        x.back_time = back_time; x.kind = kind; x.by_user = user
        if date:
            x.date = date
        s.commit()
        return x.id


def exits_list(date=None, limit=300):
    from .models import EmployeeExit
    with db.session() as s:
        q = select(EmployeeExit, Employee).join(Employee, Employee.id == EmployeeExit.employee_id)
        if date:
            q = q.where(EmployeeExit.date == date)
        return [{"id": x.id, "code": e.code, "name": e.name, "dept": e.sub_form_emp or e.form_emp, "date": x.date,
                 "reason": x.reason, "kind": x.kind, "out": x.out_time, "back": x.back_time}
                for x, e in s.execute(q.order_by(EmployeeExit.created_at.desc()).limit(limit)).all()]


def mark_return(exit_id, back_time):
    from .models import EmployeeExit
    with db.session() as s:
        x = s.get(EmployeeExit, exit_id)
        if x: t = hhmm(back_time, "وقت العودة", need=True); back_ok(x.out_time, t); x.back_time = t; s.commit()


# ====== التقرير الشامل ======
def comprehensive(day, factory=None, kind=None, dept=None):
    from .models import EmployeeExit
    with db.session() as s:
        scope = [Employee.status == "active"] + ([Employee.factory == factory] if factory and factory != "all" else []) + ([Employee.form_emp == dept] if dept and dept != "all" else [])
        force = s.scalar(select(func.count(Employee.id)).where(*scope)) or 0                 # القوة = الموظفين على رأس العمل في النطاق، مش عدد الحركات
        exits = {x.employee_id: x.reason or x.kind for x in s.scalars(
            select(EmployeeExit).join(Employee, Employee.id == EmployeeExit.employee_id).where(EmployeeExit.date == day, *scope[1:])).all()}
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.date == day)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        if dept and dept != "all":
            q = q.where(Employee.form_emp == dept)
        if kind and kind != "all":
            q = q.where(EmployeeEffect.effect == kind)
        rows = []
        grouped = {}
        for l, e in s.execute(q.order_by(Employee.code)).all():
            mission = exits.get(e.id, "") or ("مأمورية" if l.effect == "مأمورية" else "")
            rows.append({"emp_id": e.id, "code": e.code, "name": e.name, "dept": e.form_emp, "sub": e.sub_form_emp,
                         "factory": e.factory, "shift": l.shift, "effect": l.effect, "log_in": l.log_in,
                         "out_time": l.out_time, "mission": mission, "late": l.late_minutes})
            g = grouped.setdefault(e.form_emp or "—", {"c": {}, "late": 0, "total": 0})
            g["c"][l.effect] = g["c"].get(l.effect, 0) + 1
            g["late"] += l.late_minutes; g["total"] += 1
        pres = sum(1 for r in rows if r["effect"] == "حضور")
        absent = sum(1 for r in rows if r["effect"] == "غياب")
        missions = len({r["emp_id"] for r in rows if r["effect"] == "مأمورية"} | set(exits))            # الموظف مرة واحدة حتى لو مأمورية وإذن
        leaves = sum(1 for r in rows if r["effect"] in ("يوم سنوي", "نصف يوم سنوي", "عارضة", "مرضى"))
        rests = sum(1 for r in rows if r["effect"] in ("راحة", "بدل راحة"))
        glist = [{"dept": k, "c": v["c"], "late": v["late"], "total": v["total"]} for k, v in sorted(grouped.items())]
        return {"rows": rows, "total": force, "moves": len(rows), "none": max(force - len({r["emp_id"] for r in rows}), 0) if not (kind and kind != "all") else None, "present": pres, "absent": absent,
                "missions": missions, "leaves": leaves, "rests": rests, "grouped": glist}


# ====== استعلام المؤثرات (مصفوفة) ======
def effects_matrix(year, month, factory=None, limit=20000):
    start, end = cycle_bounds(year, month)
    with db.session() as s:
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.date >= start, EmployeeEffect.date <= end)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        by_emp = {}
        for l, e in s.execute(q).all():
            d = by_emp.setdefault(e.id, {"code": e.code, "name": e.name, "dept": e.sub_form_emp or e.form_emp,
                                         "counts": {x: 0 for x in EFFECTS}, "late": 0})
            d["counts"][l.effect] = d["counts"].get(l.effect, 0) + 1
            d["late"] += l.late_minutes
        return list(by_emp.values())[:limit]


def absence_report(year, month, min_days=5, factory=None):
    """كشف الغياب في الدورة: كل موظف وعدد أيام غيابه، الأكثر غياباً أولاً.
    over=True لمن تعدّى min_days (للإنذار الأول). يحسب كل أنواع الغياب."""
    start, end = cycle_bounds(year, month)
    ABSENT = ("غياب",)
    with db.session() as s:
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.date >= start, EmployeeEffect.date <= end, EmployeeEffect.effect.in_(ABSENT))
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        by_emp = {}
        for l, e in s.execute(q).all():
            d = by_emp.setdefault(e.id, {"emp_id": e.id, "code": e.code, "name": e.name, "dept": e.form_emp,
                                         "factory": e.factory, "mobile": e.mobile, "absences": 0, "days": []})
            d["absences"] += 1
            d["days"].append(l.date.strftime("%d/%m/%Y"))
    rows = sorted(by_emp.values(), key=lambda r: -r["absences"])
    for r in rows:
        r["over"] = r["absences"] > min_days
        r["days_text"] = "، ".join(sorted(r["days"], key=lambda x: (x[6:], x[3:5], x[:2])))
    return rows


PENSION_AGE = 60      # سن المعاش الحالي قبل بدء التدرّج (قانون 148/2019)

# جدول رفع سن المعاش التدريجي — قانون التأمينات 148 لسنة 2019:
# 60 حتى 30/6/2032 ثم +1 كل سنتين حتى 65 في يوليو 2040
PENSION_SCHEDULE = [(dt.date(2032, 7, 1), 61), (dt.date(2034, 7, 1), 62),
                    (dt.date(2036, 7, 1), 63), (dt.date(2038, 7, 1), 64),
                    (dt.date(2040, 7, 1), 65)]


def legal_pension_age(on_date):
    """سن المعاش المقرّر قانوناً في تاريخ معيّن."""
    age = 60
    for d, a in PENSION_SCHEDULE:
        if on_date >= d:
            age = a
    return age


def pension_on(national_id):
    """تاريخ المعاش من الرقم القومي (None لو الرقم مش سليم)."""
    return pension_for(nid_birthdate(national_id))[1]


def pension_for(birthdate):
    """سن وتاريخ خروج الموظف على المعاش حسب الجدول التدريجي (يعتمد على تاريخ بلوغه السن)."""
    if not birthdate:
        return None, None
    for age in range(60, 66):
        try:
            d = dt.date(birthdate.year + age, birthdate.month, min(birthdate.day, 28))
        except ValueError:
            d = birthdate + dt.timedelta(days=int(age * 365.25))
        if age >= legal_pension_age(d):
            return age, d
    d = dt.date(birthdate.year + 65, birthdate.month, min(birthdate.day, 28))
    return 65, d


def hr_alerts(factory=None, pension_within=1, contract_within=60, absence_min=5):
    """لوحة تنبيهات موحّدة: معاش قريب، بيانات ناقصة، كروت ناقصة، عقود قربت تنتهي، غياب كتير."""
    today = dt.date.today()
    with db.session() as s:
        q = select(Employee).where(Employee.status == "active")
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        emps = s.scalars(q).all()
    pension, missing, contracts = [], [], []
    for e in emps:
        base = {"id": e.id, "code": e.code, "name": e.name, "dept": e.form_emp, "factory": e.factory}
        age = age_from_nid(e.national_id)
        b = nid_birthdate(e.national_id)
        if b and age is not None and age <= 75:   # فوق 75 غالباً رقم قومي غلط
            p_age, p_date = pension_for(b)
            if p_date:
                days_left = (p_date - today).days
                if days_left <= pension_within * 365:   # قرب أو تعدّى
                    pension.append({**base, "age": age, "pension_age": p_age,
                                    "retire_on": p_date.strftime("%d/%m/%Y"),
                                    "overdue": p_date < today})
        gaps = []
        if _mobile_quality(e.mobile) != "سليم":
            gaps.append("الموبايل")
        if len(_s(e.national_id)) != 14 or not b or not 14 <= (age or 0) <= 90:
            gaps.append("الرقم القومي")
        if not _s(e.insurance_no):
            gaps.append("الرقم التأميني")
        elif not e.insurance_date:
            gaps.append("تاريخ التأمينات")
        if gaps:
            missing.append({**base, "gaps": "، ".join(gaps)})
        if e.contract == "عقد" and e.contract_end:
            left = (e.contract_end - today).days
            if left <= contract_within:
                contracts.append({**base, "end": e.contract_end.strftime("%d/%m/%Y"),
                                  "days_left": left, "expired": left < 0})
    pension.sort(key=lambda r: -r["age"])
    contracts.sort(key=lambda r: r["days_left"])
    cards = missing_cards(only_active=True)
    if factory and factory != "all":
        cards = [c for c in cards if c["factory"] == factory]
    absence = [r for r in absence_report(*cycle_of(today), absence_min, factory) if r["over"]]
    return {
        "pension": pension, "missing_data": missing, "contracts": contracts,
        "missing_cards": cards, "absence": absence,
        "counts": {"pension": len(pension), "missing_data": len(missing), "contracts": len(contracts),
                   "missing_cards": len(cards), "absence": len(absence)},
    }


# ====== سجل الإنذارات والجزاءات ======
WARNING_KINDS = ["لفت نظر", "إنذار أول", "إنذار ثانٍ", "إنذار ثالث", "إنذار نهائي"]


def warning_count(emp_id):
    with db.session() as s:
        return s.scalar(select(func.count(Warning.id)).where(Warning.employee_id == emp_id)) or 0


def next_warning_kind(emp_id):
    """الدرجة المقترحة للإنذار الجديد حسب عدد الإنذارات السابقة."""
    n = warning_count(emp_id)
    order = ["إنذار أول", "إنذار ثانٍ", "إنذار ثالث", "إنذار نهائي"]
    return order[min(n, len(order) - 1)]


def save_warning(emp_id, kind, reason, date=None, penalty="", user="", wid=None):
    with db.session() as s:
        e = s.get(Employee, emp_id)
        if not e:
            raise ValueError("الموظف غير موجود")
        w = s.get(Warning, wid) if wid else None
        if not w:
            w = Warning(employee_id=emp_id, date=date or dt.date.today()); s.add(w)
        w.employee_id = emp_id; w.emp_code = e.code; w.emp_name = e.name; w.dept = e.form_emp
        w.factory = e.factory; w.kind = kind; w.reason = reason; w.penalty = penalty; w.by_user = user
        if date:
            w.date = date
        s.commit()
        try:
            log_action("تعديل إنذار" if wid else "إصدار إنذار", f"{e.code} - {e.name}", f"{kind}: {reason}")
        except Exception:
            pass
        return w.id
        return w.id


def warnings_list(emp_id=None, kind=None, factory=None, limit=500):
    with db.session() as s:
        q = select(Warning)
        if emp_id:
            q = q.where(Warning.employee_id == emp_id)
        if kind and kind != "الكل":
            q = q.where(Warning.kind == kind)
        if factory and factory != "all":
            q = q.where(Warning.factory == factory)
        return [{"id": w.id, "emp_id": w.employee_id, "code": w.emp_code, "name": w.emp_name,
                 "dept": w.dept, "factory": w.factory, "kind": w.kind, "reason": w.reason,
                 "date": w.date.strftime("%d/%m/%Y") if w.date else "", "penalty": w.penalty,
                 "by_user": w.by_user}
                for w in s.scalars(q.order_by(Warning.date.desc(), Warning.id.desc()).limit(limit)).all()]


def delete_warning(wid):
    with db.session() as s:
        w = s.get(Warning, wid)
        if w:
            s.delete(w); s.commit()


def warning_letter_html(emp_id, kind, reason, date=None, penalty=""):
    """خطاب إنذار جاهز للطباعة — يتملّى من بيانات الموظف وبيانات الشركة."""
    import html as _h
    date = date or dt.date.today()
    with db.session() as s:
        e = s.get(Employee, emp_id)
    company = ""
    try:
        from . import services as _sv
        company = _sv.get_setting("company_name_ar") or ""
    except Exception:
        pass
    seq = {"إنذار أول": "الأول", "إنذار ثانٍ": "الثاني", "إنذار ثالث": "الثالث", "إنذار نهائي": "النهائي"}.get(kind, "")
    name = _h.escape(e.name if e else "")
    code = _h.escape(e.code if e else "")
    dept = _h.escape((e.form_emp or "") if e else "")
    job = _h.escape((e.job or "") if e else "")
    nid = _h.escape((e.national_id or "") if e else "")
    reason_h = _h.escape(reason or "")
    pen = f"<p><b>الجزاء المقرّر:</b> {_h.escape(penalty)}</p>" if penalty else ""
    return f"""<html dir="rtl"><body style="font-family:'Segoe UI',Tahoma;font-size:12pt;line-height:1.9;padding:10px 24px">
<div style="text-align:center"><b style="font-size:16pt">{_h.escape(company)}</b><br>
<span style="color:#555">إدارة الشؤون الإدارية والموارد البشرية</span></div>
<h2 style="text-align:center;color:#7A1026;margin:18px 0;border:2px solid #7A1026;border-radius:8px;padding:8px">
{_h.escape(kind)}{(' (' + seq + ')') if seq else ''}</h2>
<p style="text-align:left;color:#555">التاريخ: {date.strftime('%d/%m/%Y')}</p>
<p>السيد / <b>{name}</b></p>
<table style="margin:6px 0"><tr><td style="padding:2px 18px">الكود الوظيفي: <b>{code}</b></td>
<td style="padding:2px 18px">القسم / الإدارة: <b>{dept}</b></td></tr>
<tr><td style="padding:2px 18px">الوظيفة: <b>{job}</b></td>
<td style="padding:2px 18px">الرقم القومي: <b>{nid}</b></td></tr></table>
<p>تحية طيبة وبعد،،،</p>
<p>نحيطكم علماً بأنه قد صدر بحقكم <b>{_h.escape(kind)}</b> وذلك للسبب التالي:</p>
<p style="background:#FEF2F2;border-right:4px solid #7A1026;padding:10px 14px;border-radius:6px">{reason_h}</p>
{pen}
<p>وعليه يُرجى الالتزام بتعليمات العمل ولوائح الشركة، وتفادي تكرار المخالفة، حيث إن التكرار يعرّضكم لتوقيع الجزاءات الأشد
وفقاً للائحة الجزاءات وقانون العمل.</p>
<br><br>
<table width="100%" style="margin-top:30px"><tr>
<td style="text-align:center">توقيع الموظف بالعلم<br><br>.............................</td>
<td style="text-align:center">مدير الشؤون الإدارية<br><br>.............................</td>
<td style="text-align:center">يعتمد ،، الإدارة<br><br>.............................</td>
</tr></table></body></html>"""


def roster(factory=None, dept=None, shift=None, only_active=True):
    """كشف العاملين لكشوف الطباعة (حضور يومي…)."""
    with db.session() as s:
        q = select(Employee)
        if only_active:
            q = q.where(Employee.status == "active")
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        if dept:
            q = q.where(Employee.form_emp == dept)
        if shift and shift != "all":
            q = q.where(Employee.shift == shift)
        return [{"id": e.id, "code": e.code, "name": e.name, "dept": e.form_emp,
                 "sub": e.sub_form_emp, "factory": e.factory, "shift": e.shift,
                 "card_code": e.card_code, "job": e.job}
                for e in s.scalars(q.order_by(Employee.form_emp, Employee.code)).all()]


# ====== الشهادات والمستخرجات ======
CERT_KINDS = ["شهادة خبرة", "إفادة تأمينية", "بيان حالة وظيفية"]


def _company_name():
    try:
        from . import services as _sv
        return _sv.get_setting("company_name_ar") or ""
    except Exception:
        return ""


def _cert_body(e, kind, to_whom):
    """نص الشهادة حسب نوعها (متملّى من بيانات الموظف)."""
    name = e.name or ""
    job = e.job or "—"
    ins_job = e.insurance_job or e.job or "—"   # الوظيفة التأمينية
    hire = e.hire_date.strftime("%d/%m/%Y") if e.hire_date else "—"
    svc = service_years(e.hire_date)
    svc_t = f"{svc} سنة" if svc else "—"
    nid = e.national_id or "—"
    ins = e.insurance_no or "—"
    status = {"active": "على رأس العمل", "suspended_temp": "موقوف مؤقتًا",
              "suspended_final": "انتهت خدمته"}.get(e.status, "على رأس العمل")
    jh = to_whom or "لمن يهمه الأمر"
    if kind == "شهادة خبرة":
        return (f"تشهد إدارة الشؤون الإدارية والموارد البشرية بأن السيد / <b>{name}</b> "
                f"يعمل لدينا منذ <b>{hire}</b> ويشغل وظيفة <b>{ins_job}</b>، "
                f"وقد أمضى في خدمة الشركة مدة قدرها <b>{svc_t}</b> حتى تاريخه، وكان خلالها حسن السير والسلوك. "
                f"وقد أُعطيت له هذه الشهادة بناءً على طلبه لتقديمها إلى <b>{jh}</b> دون أدنى مسؤولية على الشركة.")
    if kind == "إفادة تأمينية":
        return (f"تفيد إدارة الشؤون الإدارية والموارد البشرية بأن السيد / <b>{name}</b> "
                f"الرقم القومي <b>{nid}</b> والرقم التأميني <b>{ins}</b>، "
                f"مؤمَّن عليه لدى الشركة اعتبارًا من تاريخ تعيينه <b>{hire}</b> وما زال مستمرًا في عمله حتى تاريخه. "
                f"وقد أُعطيت له هذه الإفادة بناءً على طلبه لتقديمها إلى <b>{jh}</b>.")
    # بيان حالة وظيفية
    return (f"بيان بحالة السيد / <b>{name}</b> الوظيفية لدى الشركة كالتالي:"
            f"<ul style='line-height:2'>"
            f"<li>الكود الوظيفي: <b>{e.code}</b></li>"
            f"<li>الوظيفة التأمينية: <b>{ins_job}</b></li>"
            f"<li>تاريخ التعيين: <b>{hire}</b></li>"
            f"<li>مدة الخدمة: <b>{svc_t}</b></li>"
            f"<li>الحالة الوظيفية: <b>{status}</b></li>"
            f"<li>الرقم القومي: <b>{nid}</b> — الرقم التأميني: <b>{ins}</b></li>"
            f"</ul>وقد أُعطي هذا البيان بناءً على طلبه لتقديمه إلى <b>{jh}</b>.")


def cert_missing(emp_id, kind):
    """بيانات ناقصة هتطلع «—» في الشهادة: بتتقال قبل الطباعة."""
    with db.session() as s:
        e = s.get(Employee, emp_id); l = [("الوظيفة", e.insurance_job or e.job)] if kind != "إفادة تأمينية" else []
        l += [("تاريخ التعيين", e.hire_date)] + ([] if kind == "شهادة خبرة" else [("الرقم القومي", e.national_id), ("الرقم التأميني", e.insurance_no)]); return [k for k, v in l if not v]


def certificate_html(emp_id, kind, to_whom="", date=None):
    """شهادة جاهزة للطباعة/PDF — متملّاة من بيانات الموظف."""
    date = date or dt.date.today()
    with db.session() as s:
        e = s.get(Employee, emp_id)
    company = _company_name()
    body = _cert_body(e, kind, to_whom) if e else ""
    return f"""<html dir="rtl"><body style="font-family:'Segoe UI',Tahoma;font-size:13pt;line-height:2;padding:16px 28px">
<div style="text-align:center"><b style="font-size:17pt">{company}</b><br>
<span style="color:#555">إدارة الشؤون الإدارية والموارد البشرية</span></div>
<h2 style="text-align:center;color:#0E7490;margin:22px 0;border:2px solid #0E7490;border-radius:8px;padding:10px">{kind}</h2>
<p style="text-align:left;color:#555">التاريخ: {date.strftime('%d/%m/%Y')}</p>
<p>{body}</p>
<br><br>
<table width="100%" style="margin-top:36px"><tr>
<td style="text-align:center">مدير الشؤون الإدارية<br><br>.............................</td>
<td style="text-align:center">يعتمد ،، الإدارة<br><br>.............................</td>
<td style="text-align:center">خاتم الشركة<br><br>.............................</td>
</tr></table></body></html>"""


def certificate_docx(path, emp_id, kind, to_whom="", date=None):
    """تصدير الشهادة كملف Word قابل للتعديل."""
    import re
    from docx import Document
    from docx.shared import Pt
    from docx.enum.text import WD_ALIGN_PARAGRAPH
    date = date or dt.date.today()
    with db.session() as s:
        e = s.get(Employee, emp_id)
    doc = Document()
    try:
        doc.sections[0].right_to_left = True
    except Exception:
        pass
    h = doc.add_paragraph(); h.alignment = WD_ALIGN_PARAGRAPH.CENTER
    r = h.add_run(_company_name()); r.bold = True; r.font.size = Pt(18)
    sub = doc.add_paragraph("إدارة الشؤون الإدارية والموارد البشرية"); sub.alignment = WD_ALIGN_PARAGRAPH.CENTER
    t = doc.add_paragraph(); t.alignment = WD_ALIGN_PARAGRAPH.CENTER
    tr = t.add_run(kind); tr.bold = True; tr.font.size = Pt(15)
    dp = doc.add_paragraph(f"التاريخ: {date.strftime('%d/%m/%Y')}"); dp.alignment = WD_ALIGN_PARAGRAPH.LEFT
    plain = re.sub(r"<[^>]+>", "", (_cert_body(e, kind, to_whom) if e else "").replace("</li>", "\n").replace("<li>", "• "))
    for line in [x for x in plain.split("\n") if x.strip()]:
        p = doc.add_paragraph(line.strip()); p.alignment = WD_ALIGN_PARAGRAPH.RIGHT
        for run in p.runs:
            run.font.size = Pt(13)
    doc.add_paragraph("")
    sig = doc.add_paragraph("مدير الشؤون الإدارية              يعتمد ،، الإدارة              خاتم الشركة")
    sig.alignment = WD_ALIGN_PARAGRAPH.CENTER
    from docx.oxml import OxmlElement                          # من اليمين للشمال فعلًا (الترقيم والنقطة كانوا بيتقلبوا في وورد)
    for p in doc.paragraphs:
        p._p.get_or_add_pPr().insert_element_before(OxmlElement("w:bidi"), "w:adjustRightInd", "w:snapToGrid", "w:spacing", "w:ind", "w:contextualSpacing", "w:jc", "w:rPr")
        if p.alignment in (WD_ALIGN_PARAGRAPH.RIGHT, WD_ALIGN_PARAGRAPH.LEFT): p.alignment = WD_ALIGN_PARAGRAPH.LEFT if p.alignment == WD_ALIGN_PARAGRAPH.RIGHT else WD_ALIGN_PARAGRAPH.RIGHT
        for r in p.runs: r.font.rtl = True; r.font.cs_bold = r.bold; r._r.get_or_add_rPr(); sz = r.font.size; c = OxmlElement("w:szCs"); c.set("{http://schemas.openxmlformats.org/wordprocessingml/2006/main}val", str(int((sz.pt if sz else 12) * 2))); r._r.rPr.insert_element_before(c, "w:highlight", "w:u", "w:effect", "w:bdr", "w:shd", "w:fitText", "w:vertAlign", "w:rtl", "w:cs", "w:lang")
    doc.save(path)
    return path


def save_certificate(emp_id, kind, to_whom="", date=None, user="", cert_id=None):
    with db.session() as s:
        e = s.get(Employee, emp_id)
        if not e:
            raise ValueError("الموظف غير موجود")
        c = s.get(Certificate, cert_id) if cert_id else None
        if not c:
            c = Certificate(employee_id=emp_id, date=date or dt.date.today()); s.add(c)
        c.employee_id = emp_id; c.emp_code = e.code; c.emp_name = e.name; c.dept = e.form_emp
        c.kind = kind; c.to_whom = to_whom; c.by_user = user
        if date:
            c.date = date
        s.commit()
        try:
            log_action("تعديل شهادة" if cert_id else "إصدار شهادة", f"{e.code} - {e.name}", f"{kind} — إلى: {to_whom}")
        except Exception:
            pass
        return c.id


def certificates_list(emp_id=None, kind=None, limit=500):
    with db.session() as s:
        q = select(Certificate)
        if emp_id:
            q = q.where(Certificate.employee_id == emp_id)
        if kind and kind != "الكل":
            q = q.where(Certificate.kind == kind)
        return [{"id": c.id, "emp_id": c.employee_id, "code": c.emp_code, "name": c.emp_name,
                 "dept": c.dept, "kind": c.kind, "to_whom": c.to_whom,
                 "date": c.date.strftime("%d/%m/%Y") if c.date else "", "by_user": c.by_user}
                for c in s.scalars(q.order_by(Certificate.date.desc(), Certificate.id.desc()).limit(limit)).all()]


def delete_certificate(cid):
    with db.session() as s:
        c = s.get(Certificate, cid)
        if c:
            s.delete(c); s.commit()


# ====== مراسلات البريد (QR) ======
def save_letter(to_name, governorate="", gov_no="", address="", phone="", lid=None):
    with db.session() as s:
        l = s.get(PostalLetter, lid) if lid else None
        if not l:
            l = PostalLetter(); s.add(l)
        l.to_name = to_name; l.governorate = governorate; l.gov_no = gov_no; l.address = address; l.phone = phone
        s.commit()
        return l.id


def gov_of(address):
    """المحافظة من العنوان: «ميت القائد / مركز العياط / الجيزة» ← الجيزة."""
    a = (address or "").replace("أ", "ا").replace("إ", "ا")
    hit = [(a.rfind(g.replace("أ", "ا").replace("إ", "ا")), g) for g in GOVERNORATES]
    p, g = max(hit, default=(-1, "")); return g if p >= 0 else ""


def letters_list(limit=None):
    with db.session() as s:
        return [{"id": l.id, "to": l.to_name, "gov": l.governorate, "gov_no": l.gov_no,
                 "address": l.address, "phone": l.phone}
                for l in s.scalars(select(PostalLetter).order_by(PostalLetter.created_at.desc(), PostalLetter.id.desc()).limit(limit)).all()]


def import_delays(path, user="", miss=None):
    """استيراد تأخيرات: كود + تاريخ + دقائق التأخير (أو عمود التأخيرات من مؤثرات المرتب)."""
    rows = _rows_of(path)
    n = 0
    with db.session() as s:
        for d in rows:
            code = _s(_pick(d, "الكود", "كود"))
            if not code:
                continue
            e = s.scalar(select(Employee).where(Employee.code == code))
            if not e:
                if miss is not None: miss.append(code)
                continue
            day = _d(_pick(d, "التاريخ", "تاريخ"))
            mins = _pick(d, "التأخير", "دقائق", "التأخيرات")
            if day is not None and mins is not None:
                l = s.scalar(select(EmployeeEffect).where(EmployeeEffect.employee_id == e.id, EmployeeEffect.date == day))
                if not l:
                    l = EmployeeEffect(employee_id=e.id, date=day, effect="حضور"); s.add(l)
                l.late_minutes = max(0, int(_f(mins))); l.created_by = user or l.created_by; n += 1
        s.commit()
    log_action("استيراد تأخيرات", "", f"{n} سجل", user=user or None)
    return n


# ====== الورديات اليومية (إدارة وتعيين) ======
AR_DAYS = ["الإثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت", "الأحد"]


def shift_days(d1, d2, factory=None, shift=None, search=None, limit=5000):
    from .models import EmployeeShiftDay
    with db.session() as s:
        q = select(EmployeeShiftDay, Employee).join(Employee, Employee.id == EmployeeShiftDay.employee_id).where(
            EmployeeShiftDay.date >= d1, EmployeeShiftDay.date <= d2)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        if shift and shift != "all":
            q = q.where(EmployeeShiftDay.shift == shift)
        if search:
            like = f"%{search.strip()}%"
            q = q.where(or_(db.hit(like, Employee.name), db.hit(like, Employee.code)))
        rows = []
        for sd, e in s.execute(q.order_by(EmployeeShiftDay.date.desc(), Employee.code).limit(limit)).all():
            rows.append({"id": sd.id, "code": e.code, "name": e.name, "dept": e.form_emp, "sub": e.sub_form_emp,
                         "factory": e.factory, "date": sd.date, "day": AR_DAYS[sd.date.weekday()],
                         "shift": sd.shift, "modified_by": sd.modified_by, "modified_at": sd.modified_at})
        return rows


def update_shift_day(sd_id, new_shift, user=""):
    """تعديل وردية سجل واحد (تغيير وردية عامل في يوم) + تحديث آخر تعديل."""
    from .models import EmployeeShiftDay
    with db.session() as s:
        sd = s.get(EmployeeShiftDay, sd_id)
        if not sd:
            return False
        sd.shift = new_shift; sd.modified_by = user; sd.modified_at = dt.datetime.now()
        s.commit()
        return True


def add_shift_day(emp_id, date, shift, user=""):
    from .models import EmployeeShiftDay
    with db.session() as s:
        sd = s.scalar(select(EmployeeShiftDay).where(EmployeeShiftDay.employee_id == emp_id, EmployeeShiftDay.date == date))
        if not sd:
            sd = EmployeeShiftDay(employee_id=emp_id, date=date); s.add(sd)
        sd.shift = shift; sd.modified_by = user
        if date == dt.date.today():                            # تسجيل يوم فات أو جاي مايغيّرش وردية الموظف الحالية
            emp = s.get(Employee, emp_id)
            if emp: emp.shift = shift
        s.commit()


def assign_shift_range(emp_ids, d1, d2, shift, user=""):
    """تعيين وردية لمجموعة موظفين على مدى فترة."""
    from .models import EmployeeShiftDay as D
    ids = list(dict.fromkeys(emp_ids)); days = [d1 + dt.timedelta(days=i) for i in range((d2 - d1).days + 1)]
    if len(days) > 366: raise ValueError(f"الفترة {len(days)} يوم — أقصى حاجة سنة في المرة الواحدة. راجع التاريخ.")
    with db.session() as s:                                     # مرة واحدة (كان بيفتح الداتا لكل موظف في كل يوم)
        have = {(x.employee_id, x.date): x for x in s.scalars(select(D).where(D.date >= d1, D.date <= d2, db.many(D.employee_id, ids)))} if ids else {}
        for d in days:
            for e in ids:
                x = have.get((e, d))
                if x is None: s.add(D(employee_id=e, date=d, shift=shift, modified_by=user))
                else: x.shift, x.modified_by, x.modified_at = shift, user, dt.datetime.now()
        if d1 <= dt.date.today() <= d2 and ids:
            for e in s.scalars(select(Employee).where(db.many(Employee.id, ids))): e.shift = shift
        s.commit()
    log_action("تعيين وردية", shift, f"{len(ids)} موظف — من {d1:%d/%m/%Y} لـ {d2:%d/%m/%Y}", user=user or None)
    return len(ids) * len(days)


SHIFT_ALIASES = {
    "1": "الوردية الأولى", "اولى": "الوردية الأولى", "الأولى": "الوردية الأولى", "الاولى": "الوردية الأولى",
    "ص": "الوردية الأولى", "صباحية": "الوردية الأولى", "صباحي": "الوردية الأولى",
    "2": "الوردية الثانية", "ثانية": "الوردية الثانية", "الثانية": "الوردية الثانية",
    "م": "الوردية الثانية", "مسائية": "الوردية الثانية", "مسائي": "الوردية الثانية",
    "3": "الوردية الثالثة", "ثالثة": "الوردية الثالثة", "الثالثة": "الوردية الثالثة",
    "ل": "الوردية الثالثة", "ليلية": "الوردية الثالثة", "ليلي": "الوردية الثالثة",
    "ر": "راحة", "راحة": "راحة", "off": "راحة", "o": "راحة",
}


def _norm_shift(v):
    t = _s(v).strip()
    if not t:
        return ""
    if t in SHIFTS or t == "راحة":
        return t
    return SHIFT_ALIASES.get(_norm(t), SHIFT_ALIASES.get(t, ""))


def _is_matrix(rows):
    """اكتشاف تلقائي: لو فيه أعمدة أرقام أيام (1..31) يبقى مصفوفة شهرية."""
    if not rows:
        return False
    keys = [str(k).strip() for k in rows[0].keys()]
    day_cols = [k for k in keys if k.isdigit() and 1 <= int(k) <= 31]
    return len(day_cols) >= 10


def import_shifts(path, mode="replace", year=None, month=None, fmt="auto", miss=None):
    """استيراد ورديات. fmt: auto/list/matrix. mode: replace (تحديث) / append (إضافة فقط).
    - list: أعمدة كود + تاريخ + الوردية.
    - matrix: عمود كود + أعمدة أيام 1..31 (قيمة الخلية = الوردية/1/2/3/ر)، مع السنة والشهر."""
    from .models import EmployeeShiftDay
    rows = _rows_of(path)
    if fmt == "auto":
        fmt = "matrix" if _is_matrix(rows) else "list"
    n = 0
    with db.session() as s:
        codes = dict(s.execute(select(Employee.code, Employee.id)).all()); have = {}; loaded = set()
        def emp_of(code):
            i = codes.get(code) or codes.get(code[:-2] if code.endswith(".0") else code)
            if i is None and miss is not None and code not in miss: miss.append(code)
            return i
        def _upsert(eid, day, shift):
            nonlocal n
            if eid not in loaded: loaded.add(eid); have.update({(eid, x.date): x for x in s.scalars(select(EmployeeShiftDay).where(EmployeeShiftDay.employee_id == eid))})
            sd = have.get((eid, day))
            if sd and mode == "append":
                return
            if not sd:
                sd = have[(eid, day)] = EmployeeShiftDay(employee_id=eid, date=day); s.add(sd)
            else: sd.modified_at = dt.datetime.now()
            sd.shift = shift; n += 1

        if fmt == "matrix":
            y = year or dt.date.today().year
            m = month or dt.date.today().month
            for d in rows:
                code = _s(_pick(d, "الكود", "كود", "كود الموظف"))
                if not code:
                    continue
                e = emp_of(code)
                if not e:
                    continue
                for k, val in d.items():
                    kk = str(k).strip()
                    if not kk.isdigit():
                        continue
                    day_n = int(kk)
                    if not (1 <= day_n <= 31):
                        continue
                    sh = _norm_shift(val)
                    if not sh:
                        continue
                    try:
                        day = dt.date(y, m, day_n)
                    except ValueError:
                        continue
                    _upsert(e, day, sh)
        else:
            for d in rows:
                code = _s(_pick(d, "الكود", "كود", "كود الموظف"))
                day = _d(_pick(d, "التاريخ", "تاريخ"))
                sh = _norm_shift(_pick(d, "الوردية", "وردية"))
                if not code or day is None or not sh:
                    continue
                e = emp_of(code)
                if not e:
                    continue
                _upsert(e, day, sh)
        s.commit()
    log_action("استيراد ورديات", f"{fmt} — {mode}", f"{n} سجل")
    return n


def shift_stats():
    """إحصائيات الورديات: الإجمالي + الشهر الحالي + أحدث تاريخ."""
    from .models import EmployeeShiftDay
    today = dt.date.today()
    m1, m2 = calendar_bounds(today.year, today.month)
    with db.session() as s:
        total = s.scalar(select(func.count(EmployeeShiftDay.id))) or 0
        cur = s.scalar(select(func.count(EmployeeShiftDay.id)).where(
            EmployeeShiftDay.date >= m1, EmployeeShiftDay.date <= m2)) or 0
        latest = s.scalar(select(func.max(EmployeeShiftDay.date)))
        return {"total": total, "current_month": cur, "latest": latest}


def shifts_matching(d1, d2, shift=None, factory=None, sub=None, emp_id=None, limit=1000):
    """قائمة الورديات المطابقة لمعايير الحذف (للمعاينة) + عدّاد لكل نوع."""
    from .models import EmployeeShiftDay
    with db.session() as s:
        q = select(EmployeeShiftDay, Employee).join(Employee, Employee.id == EmployeeShiftDay.employee_id).where(
            EmployeeShiftDay.date >= d1, EmployeeShiftDay.date <= d2)
        if shift and shift != "all":
            q = q.where(EmployeeShiftDay.shift == shift)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        if sub:
            q = q.where(db.hit(sub, Employee.sub_form_emp))
        if emp_id:
            q = q.where(EmployeeShiftDay.employee_id == emp_id)
        rows = []
        # العدّاد على كل المطابق (مش المعروض بس) — ده العدد اللي هيتحذف فعلاً
        sub_q = q.with_only_columns(EmployeeShiftDay.shift, func.count(EmployeeShiftDay.id)).group_by(EmployeeShiftDay.shift)
        counts = {sh: c for sh, c in s.execute(sub_q).all()}
        for sd, e in s.execute(q.order_by(EmployeeShiftDay.date.desc()).limit(limit)).all():
            rows.append({"code": e.code, "name": e.name, "dept": e.form_emp, "sub": e.sub_form_emp,
                         "date": sd.date, "day": AR_DAYS[sd.date.weekday()], "shift": sd.shift})
        return {"rows": rows, "counts": counts, "total": sum(counts.values())}


def bulk_delete_shifts(d1, d2, shift=None, factory=None, sub=None, emp_id=None, user=""):
    """حذف ورديات مجمّع حسب المعايير. يرجّع عدد المحذوف."""
    from .models import EmployeeShiftDay
    with db.session() as s:
        q = select(EmployeeShiftDay).join(Employee, Employee.id == EmployeeShiftDay.employee_id).where(
            EmployeeShiftDay.date >= d1, EmployeeShiftDay.date <= d2)
        if shift and shift != "all":
            q = q.where(EmployeeShiftDay.shift == shift)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        if sub:
            q = q.where(db.hit(sub, Employee.sub_form_emp))
        if emp_id:
            q = q.where(EmployeeShiftDay.employee_id == emp_id)
        rows = s.scalars(q).all()
        n = len(rows)
        for sd in rows:
            s.delete(sd)
        s.commit()
    log_action("حذف ورديات", f"من {d1} إلى {d2}", f"{n} وردية — {shift or 'الكل'}", user=user or None)
    return n


def count_shift_days(d1, d2, shift=None, factory=None, sub=None, emp_id=None):
    from .models import EmployeeShiftDay
    with db.session() as s:
        q = select(func.count(EmployeeShiftDay.id)).select_from(EmployeeShiftDay).join(
            Employee, Employee.id == EmployeeShiftDay.employee_id).where(
            EmployeeShiftDay.date >= d1, EmployeeShiftDay.date <= d2)
        if shift and shift != "all":
            q = q.where(EmployeeShiftDay.shift == shift)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        if sub:
            q = q.where(db.hit(sub, Employee.sub_form_emp))
        if emp_id:
            q = q.where(EmployeeShiftDay.employee_id == emp_id)
        return s.scalar(q) or 0


def effects_dept_summary(year, month, factory=None):
    """ملخص المؤثرات بالإدارات/الأقسام."""
    start, end = cycle_bounds(year, month)
    with db.session() as s:
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.date >= start, EmployeeEffect.date <= end)
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        by = {}
        for l, e in s.execute(q).all():
            d = by.setdefault(e.form_emp or "—", {x: 0 for x in EFFECTS})
            d[l.effect] = d.get(l.effect, 0) + 1
        return [{"dept": k, "counts": v, "total": sum(v.values())} for k, v in sorted(by.items())]


# ====== إحصائيات الدليل V2 + المستندات ======
def directory_stats():
    """كروت دليل الموظفين V2."""
    from .models import EmployeeDocument
    with db.session() as s:
        total = s.scalar(select(func.count(Employee.id))) or 0
        active = s.scalar(select(func.count(Employee.id)).where(Employee.status == "active")) or 0
        temp = s.scalar(select(func.count(Employee.id)).where(Employee.status == "suspended_temp")) or 0
        final = s.scalar(select(func.count(Employee.id)).where(Employee.status == "suspended_final")) or 0
        with_photo = s.scalar(select(func.count(Employee.id)).where(Employee.photo != "")) or 0
        gate = s.scalar(select(func.count(Employee.id)).where(Employee.managers_gate == True)) or 0
        return {"total": total, "active": active, "temp": temp, "final": final, "photos": with_photo, "gate": gate}


def employee_docs(emp_id):
    from .models import EmployeeDocument
    with db.session() as s:
        return [{"id": d.id, "type": d.doc_type, "path": d.file_path, "note": d.note,
                 "at": d.uploaded_at} for d in s.scalars(
            select(EmployeeDocument).where(EmployeeDocument.employee_id == emp_id).order_by(EmployeeDocument.uploaded_at.desc())).all()]


def add_document(emp_id, doc_type, file_path, note=""):
    from .models import EmployeeDocument
    with db.session() as s:
        emp = s.get(Employee, emp_id)
        tgt = f"{emp.code} — {emp.name}" if emp else str(emp_id)
        s.add(EmployeeDocument(employee_id=emp_id, doc_type=doc_type, file_path=file_path, note=note))
        s.commit()
    log_action("رفع مستند", tgt, doc_type)


def delete_document(doc_id):
    from .models import EmployeeDocument
    tgt = dtype = None
    with db.session() as s:
        d = s.get(EmployeeDocument, doc_id)
        if d:
            emp = s.get(Employee, d.employee_id); dtype = d.doc_type
            tgt = f"{emp.code} — {emp.name}" if emp else str(d.employee_id)
            s.delete(d); s.commit()
    if tgt is not None:
        log_action("حذف مستند", tgt, dtype)


def import_letters(path):
    """استيراد مراسلات: اسم المرسل إليه + المحافظة + العنوان + التليفون."""
    rows = _rows_of(path)
    n = 0
    with db.session() as s:
        for d in rows:
            to = _s(_pick(d, "اسم المرسل", "المرسل", "الاسم"))
            if not to:
                continue
            s.add(PostalLetter(to_name=to, governorate=_s(_pick(d, "المحافظة")),
                               gov_no=_s(_pick(d, "رقم المحافظة")), address=_s(_pick(d, "العنوان")),
                               phone=_s(_pick(d, "التليفون", "الهاتف", "رقم التليفون"))))
            n += 1
        s.commit()
    return n


# ====== الانصراف والخروج ======
def attendance_today(day, search=None):
    with db.session() as s:
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.date == day, EmployeeEffect.effect == "حضور")
        if search:
            like = f"%{search.strip()}%"
            q = q.where(or_(db.hit(like, Employee.name), db.hit(like, Employee.code)))
        return [{"id": l.id, "code": e.code, "name": e.name, "dept": e.sub_form_emp or e.form_emp, "shift": l.shift,
                 "log_in": l.log_in, "out_time": l.out_time} for l, e in s.execute(q.order_by(Employee.code)).all()]


def set_checkout(effect_id, out_time):
    tgt = None
    with db.session() as s:
        l = s.get(EmployeeEffect, effect_id)
        if l:
            emp = s.get(Employee, l.employee_id)
            tgt = f"{emp.code} — {emp.name}" if emp else ""
            out_time = hhmm(out_time, "وقت الخروج")
            if (l.out_time or "") == out_time: return
            l.out_time = out_time; s.commit()
    if tgt is not None:
        log_action("تسجيل خروج", tgt, out_time)


def absence_list(d1, d2, factory=None, limit=20000):
    with db.session() as s:
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.date >= d1, EmployeeEffect.date <= d2, EmployeeEffect.effect == "غياب")
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        return [{"id": l.id, "emp_id": e.id, "code": e.code, "name": e.name, "dept": e.sub_form_emp or e.form_emp,
                 "date": l.date, "effect": l.effect}
                for l, e in s.execute(q.order_by(EmployeeEffect.date.desc()).limit(limit)).all()]


# ====== سجل التدقيق (مين عمل إيه) + الحضور اللحظي + الكروت الناقصة ======
# أنواع إجراءات الشؤون الإدارية (للفلترة في سجل التدقيق)
HR_ACTIONS = ["رفع مستند", "حذف مستند", "تسجيل خروج", "تسجيل كارت", "تسجيل مرتب", "تعديل مرتب", "حذف ورديات"]


def log_action(action, target="", detail="", user=None):
    """بيسجّل إجراء في سجل الحركات الموحّد (audit) — best-effort."""
    try:
        from . import audit
        audit.log(user if user is not None else CURRENT_USER, action, target, details=detail)
    except Exception:
        pass


def audit_log(limit=400, action=None, search=None, hr_only=True):
    """قراءة سجل التدقيق من سجل الحركات الموحّد (AuditLog)."""
    from .models import AuditLog
    with db.session() as s:
        q = select(AuditLog).order_by(AuditLog.id.desc())
        if action and action not in ("الكل", ""):
            q = q.where(AuditLog.action == action)
        elif hr_only:
            q = q.where(AuditLog.action.in_(HR_ACTIONS))
        if search:
            like = f"%{search.strip()}%"
            q = q.where(or_(db.hit(like, AuditLog.target), db.hit(like, AuditLog.username), db.hit(like, AuditLog.details)))
        return [{"id": a.id, "action": a.action, "target": a.target, "detail": a.details,
                 "by": a.username, "at": a.at} for a in s.scalars(q.limit(limit)).all()]


def audit_actions():
    return list(HR_ACTIONS)


def live_presence(day=None):
    """من بالداخل الآن: اللي حضر النهاردة وماسجّلش خروج — مجمّع لكل مصنع."""
    now = dt.datetime.now(); live = day is None; day = day or now.date()
    night = [k for k, g in gate_settings().items() if _overnight(g) and now.hour * 60 + now.minute < _hhmm_to_min(g["entry_open"])] if live else []      # وردية إمبارح الليلية لسه جوه
    with db.session() as s:
        q = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(EmployeeEffect.effect == "حضور", or_(
            EmployeeEffect.date == day, (EmployeeEffect.date == day - dt.timedelta(days=1)) & EmployeeEffect.shift.in_(night) & (func.coalesce(EmployeeEffect.log_in, "") != "") & (func.coalesce(EmployeeEffect.out_time, "") == "")))
        inside, left = [], []
        by_fac = {}
        for l, e in s.execute(q.order_by(Employee.factory, Employee.code)).all():
            fac = e.factory or "—"
            rec = {"code": e.code, "name": e.name, "factory": fac, "dept": e.sub_form_emp or e.form_emp,
                   "shift": l.shift, "log_in": l.log_in, "out_time": l.out_time,
                   "state": "خرج" if l.out_time else "بالداخل"}
            d = by_fac.setdefault(fac, {"factory": fac, "inside": 0, "left": 0, "total": 0})
            d["total"] += 1
            if l.out_time:
                left.append(rec); d["left"] += 1
            else:
                inside.append(rec); d["inside"] += 1
        return {"day": day, "inside": inside, "left": left,
                "n_inside": len(inside), "n_left": len(left), "n_total": len(inside) + len(left),
                "factories": [by_fac[k] for k in sorted(by_fac)]}


def missing_cards(search=None, only_active=True):
    """الموظفين اللي لسه ماتسجّلّهمش كارت."""
    with db.session() as s:
        q = select(Employee).where(or_(Employee.card_code == "", Employee.card_code.is_(None)))
        if only_active:
            q = q.where(Employee.status == "active")
        if search:
            like = f"%{search.strip()}%"
            q = q.where(or_(db.hit(like, Employee.name), db.hit(like, Employee.code)))
        return [{"id": e.id, "code": e.code, "name": e.name, "factory": e.factory,
                 "dept": e.form_emp, "sub": e.sub_form_emp} for e in s.scalars(q.order_by(Employee.code)).all()]


def missing_cards_count(only_active=True):
    with db.session() as s:
        q = select(func.count(Employee.id)).where(or_(Employee.card_code == "", Employee.card_code.is_(None)))
        if only_active:
            q = q.where(Employee.status == "active")
        return s.scalar(q) or 0


# ====== صحيفة الإجازات ومطابقة الرصيد ======
LEAVE_TYPES = {"يوم سنوي": "annual", "نصف يوم سنوي": "annual", "عارضة": "casual",
               "مرضى": "sick", "إصابة": "injury", "بدون أجر": "unpaid", "نصف يوم بدون أجر": "unpaid"}


def _ar_day(d):
    return AR_DAYS[d.weekday()]


def leave_sheet(emp_id, year, scope="annual_casual"):
    """صحيفة إجازات موظف لسنة واحدة (لأكتر من سنة: leaves.sheet)."""
    from . import leaves
    x = leaves.sheet(emp_id, year, year, scope == "all")
    return x and dict(x, annual_total=x["at"], casual_total=x["ct"], annual_used=x["au"], casual_used=x["cu"], annual_left=x["al"], casual_left=x["cl"], total_used=x["au"] + x["cu"])


def leave_reconcile(emp_id, year, note="", user=""):
    from . import leaves
    return leaves.reconcile(emp_id, year, year, note, user)


def leave_reconciles(year=None, search=None, limit=400):
    from .models import LeaveReconcile
    with db.session() as s:
        q = select(LeaveReconcile).order_by(LeaveReconcile.created_at.desc())
        if year:
            q = q.where(LeaveReconcile.year == year)
        if search:
            like = f"%{search.strip()}%"
            q = q.where(or_(db.hit(like, LeaveReconcile.emp_name), db.hit(like, LeaveReconcile.emp_code)))
        return [{"id": r.id, "code": r.emp_code, "name": r.emp_name, "dept": r.dept, "year": r.year,
                 "annual": r.annual, "casual": r.casual, "note": r.note, "by": r.by_user, "at": r.created_at}
                for r in s.scalars(q.limit(limit)).all()]


def delete_reconcile(rid):
    from .models import LeaveReconcile
    with db.session() as s:
        r = s.get(LeaveReconcile, rid)
        if r:
            s.delete(r); s.commit()


def leave_year_summary(emp_id, y1, y2):
    """ملخص السنوات: سنوي + عارض مستخدم وباقي لكل سنة في المدى."""
    from . import leaves
    return [{"year": r["year"], "annual_used": r["au"], "casual_used": r["cu"], "total": r["au"] + r["cu"], "annual_left": r["al"], "casual_left": r["cl"]} for r in (leaves.sheet(emp_id, y1, y2) or {}).get("years", [])]


# ====== تحليل التسكين: مشتقّات الرقم القومي + الداش بورد ======
import re as _re


def nid_birthdate(nid):
    """تاريخ الميلاد من الرقم القومي المصري (14 رقم)."""
    s = _s(nid).strip()
    if len(s) < 7 or not s[:7].isdigit():
        return None
    cen = {"2": 1900, "3": 2000, "4": 2100}.get(s[0])
    if not cen:
        return None
    try:
        return dt.date(cen + int(s[1:3]), int(s[3:5]), int(s[5:7]))
    except ValueError:
        return None


def check_nid(nid, emp_id=None, s=None):
    """الرقم القومي: 14 رقم، وتاريخ الميلاد اللي جواه معقول، ومش متسجّل لموظف تاني. فاضي = مسموح."""
    n = _s(nid).strip()
    if not n: return n
    if len(n) != 14 or not n.isdigit(): raise ValueError(f"الرقم القومي لازم يكون 14 رقم بالظبط (دخلت {len(n)})")
    b = nid_birthdate(n)
    if not b or b > dt.date.today() or (dt.date.today() - b).days < 14 * 365: raise ValueError("الرقم القومي مش مظبوط — تاريخ الميلاد اللي جواه غلط، راجعه من البطاقة")
    if s is not None:
        x = s.scalar(select(Employee).where(Employee.national_id == n, Employee.id != (emp_id or 0)))
        if x: raise ValueError(f"الرقم القومي ده متسجّل للموظف {x.name} ({x.code})")
    return n


def check_mobile(m):
    m = norm_mobile(m)
    if m and (len(m) != 11 or not m.isdigit() or not m.startswith("01")): raise ValueError(f"رقم الموبايل لازم يكون 11 رقم ويبدأ بـ01 (دخلت «{m}»)")
    return m


def nid_gender(nid):
    """النوع من الرقم القومي: الرقم 13 فردي=ذكر، زوجي=أنثى."""
    s = _s(nid).strip()
    if len(s) >= 13 and s[12].isdigit():
        return "ذكر" if int(s[12]) % 2 == 1 else "أنثى"
    return ""


def age_from_nid(nid, ref=None):
    b = nid_birthdate(nid)
    if not b:
        return None
    ref = ref or dt.date.today()
    return (ref - b).days // 365


def service_years(hire_date, ref=None):
    if not hire_date:
        return None
    ref = ref or dt.date.today()
    return round((ref - hire_date).days / 365.25, 1)


def base_job(job):
    """الوظيفة الأساسية = قبل أي قوس توضيحي."""
    return _s(job).split("(")[0].strip()


QUAL_GROUPS = ["بدون مؤهل", "محو أمية", "ابتدائية", "إعدادية", "ثانوية عامة",
               "دبلوم / متوسط", "معهد فني", "بكالوريوس", "ليسانس", "أخرى / غير مكتوب"]


def qual_group(education):
    t = _norm(_s(education))
    if not t or "بدون" in t:
        return "بدون مؤهل"
    if "محو" in t:
        return "محو أمية"
    if "ابتدائ" in t:
        return "ابتدائية"
    if "اعداد" in t or "إعداد" in t:
        return "إعدادية"
    if "ثانوي" in t:
        return "ثانوية عامة"
    if "معهد" in t:
        return "معهد فني"
    if t.startswith("ب") and ("/" in _s(education)[:3] or "بكالوريوس" in t):
        return "بكالوريوس"
    if "ليسانس" in t or t.startswith("ل"):
        return "ليسانس"
    if t.startswith("د") or "دبلوم" in t or "متوسط" in t or "صنايع" in t or "تلمذة" in t:
        return "دبلوم / متوسط"
    return "أخرى / غير مكتوب"


def _nid_quality(nid, seen):
    s = _s(nid).strip()
    if not s:
        return "ناقص"
    if s in seen:
        return "مكرر"
    if len(s) == 14 and s.isdigit() and nid_birthdate(s):
        return "سليم"
    return "غلط"


def norm_mobile(m):
    """توحيد رقم الموبايل المصري: إكسل بيشيل الصفر الأول لأنه رقم.
    نرجّع الصفر: 1100873766 → 01100873766 ، ونشيل كود الدولة 20/+20."""
    s = _s(m).strip()
    s = "".join(ch for ch in s if ch.isdigit())  # أرقام بس
    if not s:
        return ""
    if s.startswith("0020"):
        s = s[4:]
    elif s.startswith("20") and len(s) >= 12:
        s = s[2:]
    if len(s) == 10 and s.startswith("1"):   # ناقص الصفر الأول (من إكسل)
        s = "0" + s
    return s


def normalize_all_mobiles():
    """إصلاح لمرة واحدة للأرقام القديمة. بيتنفّذ مرة واحدة بس عشان ما يبطّأش فتح البرنامج كل مرة
    (الاستيراد والحفظ بيوحّدوا الموبايل بنفسهم، فمفيش داعي يلفّ على كل الموظفين كل مرة)."""
    from .models import Setting
    with db.session() as s:
        if s.get(Setting, "mobiles_normalized"):      # اتعمل قبل كده → تخطّي (فتح أسرع)
            return 0
        n = 0
        for e in s.scalars(select(Employee)).all():
            fixed = norm_mobile(e.mobile)
            if fixed != _s(e.mobile):
                e.mobile = fixed; n += 1
        s.merge(Setting(key="mobiles_normalized", value="1"))
        s.commit()
        return n


def _mobile_quality(m):
    s = norm_mobile(m)
    if not s:
        return "ناقص"
    if len(s) == 11 and s.startswith("01") and s.isdigit():
        return "سليم"
    return "غلط"


def tasqeen_analysis(factory=None):
    """داش بورد تحليل التسكين — كل المقاييس من قاعدة الموظفين (مطابق لملف تسكين.xlsm)."""
    today = dt.date.today()
    with db.session() as s:
        q = select(Employee)
        emps = s.scalars(q).all()
    active = [e for e in emps if e.status != "suspended_final"]
    if factory and factory != "all":
        active = [e for e in active if e.factory == factory]
    deleted = sum(1 for e in emps if e.status == "suspended_final")

    ages, services = [], []
    males = females = aqd = bedoon = 0
    by_fac, by_dept, by_job, by_qual, by_qual_raw = {}, {}, {}, {}, {}
    nid_q = {"سليم": 0, "ناقص": 0, "غلط": 0, "مكرر": 0}
    mob_q = {"سليم": 0, "ناقص": 0, "غلط": 0}
    ins_q = {"سليم": 0, "ناقص": 0}
    seen_nid = set()
    by_marital, by_spec, by_year, by_gov = {}, {}, {}, {}
    age_bins = {"أقل من 25": 0, "25 - 34": 0, "35 - 44": 0, "45 - 54": 0, "55 فأكثر": 0}
    svc_bins = {"أقل من 5": 0, "5 - 9": 0, "10 - 19": 0, "20 - 29": 0, "30 فأكثر": 0}
    job_ins_mismatch = 0
    _GOVS = ("القاهرة", "الجيزة", "القليوبية", "الاسكندرية", "الإسكندرية", "المنوفية", "الغربية",
             "الدقهلية", "الشرقية", "البحيرة", "كفر الشيخ", "دمياط", "بورسعيد", "الاسماعيلية",
             "الإسماعيلية", "السويس", "بني سويف", "الفيوم", "المنيا", "اسيوط", "أسيوط", "سوهاج",
             "قنا", "الاقصر", "الأقصر", "اسوان", "أسوان", "مطروح", "شمال سيناء", "جنوب سيناء",
             "الوادي الجديد", "البحر الاحمر")

    def _gov_of(addr):
        a = _s(addr).strip()
        if not a:
            return "غير محدد"
        for g in _GOVS:
            if g in a or g.replace("ة", "ه") in a:
                return g
        parts = [p.strip() for p in a.replace("،", "/").replace(",", "/").split("/") if p.strip()]
        return parts[-1] if parts else "غير محدد"

    def _age_bin(a):
        return ("أقل من 25" if a < 25 else "25 - 34" if a < 35 else "35 - 44" if a < 45
                else "45 - 54" if a < 55 else "55 فأكثر")

    def _svc_bin(sv):
        return ("أقل من 5" if sv < 5 else "5 - 9" if sv < 10 else "10 - 19" if sv < 20
                else "20 - 29" if sv < 30 else "30 فأكثر")

    for e in active:
        g = nid_gender(e.national_id)
        if g == "ذكر":
            males += 1
        elif g == "أنثى":
            females += 1
        is_aqd = "بدون" not in _s(e.contract)
        aqd += is_aqd; bedoon += (not is_aqd)
        a = age_from_nid(e.national_id, today)
        if a and 15 < a < 80:
            ages.append(a)
        sv = service_years(e.hire_date, today)
        if sv and 0 <= sv < 60:
            services.append(sv)
        grp = qual_group(e.education)
        bj = base_job(e.job) or "—"
        fac = e.factory or "مشترك"
        dept = e.form_emp or "—"

        f = by_fac.setdefault(fac, {"factory": fac, "total": 0, "aqd": 0, "bedoon": 0, "males": 0, "females": 0, "ages": [], "svc": []})
        f["total"] += 1; f["aqd"] += is_aqd; f["bedoon"] += (not is_aqd)
        f["males"] += (g == "ذكر"); f["females"] += (g == "أنثى")
        if a and 15 < a < 80: f["ages"].append(a)
        if sv and 0 <= sv < 60: f["svc"].append(sv)

        d = by_dept.setdefault(dept, {"dept": dept, "factory": fac, "total": 0, "aqd": 0, "bedoon": 0,
                                      "males": 0, "females": 0, "ages": [], "svc": [], "jobs": set()})
        d["total"] += 1; d["aqd"] += is_aqd; d["bedoon"] += (not is_aqd)
        d["males"] += (g == "ذكر"); d["females"] += (g == "أنثى"); d["jobs"].add(bj)
        if a and 15 < a < 80: d["ages"].append(a)
        if sv and 0 <= sv < 60: d["svc"].append(sv)

        j = by_job.setdefault(bj, {"job": bj, "total": 0, "depts": set(), "variants": {}})
        j["total"] += 1; j["depts"].add(dept)
        j["variants"][_s(e.job)] = j["variants"].get(_s(e.job), 0) + 1

        by_qual[grp] = by_qual.get(grp, 0) + 1
        raw = _s(e.education) or "غير مكتوب"
        by_qual_raw[raw] = by_qual_raw.get(raw, 0) + 1

        nq = _nid_quality(e.national_id, seen_nid); nid_q[nq] = nid_q.get(nq, 0) + 1
        if e.national_id.strip():
            seen_nid.add(e.national_id.strip())
        mob_q[_mobile_quality(e.mobile or e.phone)] += 1
        ins_q["سليم" if _s(e.insurance_no).strip() else "ناقص"] += 1

        _mv = _s(e.marital) or "غير محدد"
        by_marital[_mv] = by_marital.get(_mv, 0) + 1
        _sp = _s(e.specialty).strip()
        _sp = "غير محدد" if _sp in ("", "0") else _sp
        by_spec[_sp] = by_spec.get(_sp, 0) + 1
        if e.hire_date:
            by_year[str(e.hire_date.year)] = by_year.get(str(e.hire_date.year), 0) + 1
        gov = _gov_of(e.address)
        by_gov[gov] = by_gov.get(gov, 0) + 1
        if a and 15 < a < 80:
            age_bins[_age_bin(a)] += 1
        if sv is not None and 0 <= sv < 60:
            svc_bins[_svc_bin(sv)] += 1
        jb_ins = base_job(e.insurance_job)
        if bj and bj != "—" and jb_ins and bj != jb_ins:
            job_ins_mismatch += 1

    n = len(active)
    _avg = lambda xs: round(sum(xs) / len(xs), 1) if xs else 0

    def _finish_group(dd, pct_base):
        out = []
        for v in dd.values():
            v["pct"] = round(v["total"] / pct_base * 100, 1) if pct_base else 0
            v["avg_age"] = _avg(v.pop("ages")); v["avg_svc"] = _avg(v.pop("svc"))
            if "jobs" in v:
                v["n_jobs"] = len(v.pop("jobs"))
            out.append(v)
        out.sort(key=lambda r: -r["total"])
        return out

    facs = _finish_group(by_fac, n)
    depts = _finish_group(by_dept, n)
    jobs = []
    for v in sorted(by_job.values(), key=lambda r: -r["total"]):
        variants = sorted(v["variants"].items(), key=lambda kv: -kv[1])
        jobs.append({"job": v["job"], "total": v["total"], "pct": round(v["total"] / n * 100, 1) if n else 0,
                     "n_depts": len(v["depts"]),
                     "variants": " | ".join(f"{k} ({c})" for k, c in variants[:6])})
    quals = [{"group": gname, "count": by_qual.get(gname, 0),
              "pct": round(by_qual.get(gname, 0) / n * 100, 1) if n else 0} for gname in QUAL_GROUPS if by_qual.get(gname)]
    quals_raw = [{"edu": k, "count": v, "pct": round(v / n * 100, 1) if n else 0}
                 for k, v in sorted(by_qual_raw.items(), key=lambda kv: -kv[1])]

    def _mk(dd, cap=0):
        out = [{"name": k, "count": v, "pct": round(v / n * 100, 1) if n else 0}
               for k, v in sorted(dd.items(), key=lambda kv: -kv[1])]
        return out[:cap] if cap else out
    marital = _mk(by_marital)
    specialty = _mk(by_spec, 60)
    govs = _mk(by_gov, 60)
    years = [{"name": k, "count": by_year[k], "pct": round(by_year[k] / n * 100, 1) if n else 0}
             for k in sorted(by_year.keys())]
    age_dist = [{"name": k, "count": v, "pct": round(v / n * 100, 1) if n else 0} for k, v in age_bins.items()]
    svc_dist = [{"name": k, "count": v, "pct": round(v / n * 100, 1) if n else 0} for k, v in svc_bins.items()]

    return {
        "total": n, "aqd": aqd, "bedoon": bedoon, "males": males, "females": females, "deleted": deleted,
        "avg_age": _avg(ages), "avg_svc": _avg(services),
        "n_depts": len(by_dept), "n_jobs": len(by_job),
        "nid_bad": nid_q["ناقص"] + nid_q["غلط"] + nid_q["مكرر"], "ins_bad": ins_q["ناقص"],
        "by_factory": facs, "by_dept": depts, "by_job": jobs, "by_qual": quals, "by_qual_raw": quals_raw,
        "quality": {"الرقم القومي": nid_q, "الموبايل": mob_q, "الرقم التأميني": ins_q},
        "by_marital": marital, "by_specialty": specialty, "by_gov": govs,
        "by_year": years, "age_dist": age_dist, "svc_dist": svc_dist, "job_ins_mismatch": job_ins_mismatch,
    }


def tasqeen_sheets(d):
    """شيتات «تصدير التحليل كامل» — واحدة للبرنامج والويب: {اسم: (العناوين، الصفوف)}."""
    return {
        "حصر الأقسام": (["القسم", "المصنع", "العدد", "النسبة%", "عقد", "بدون", "ذكور", "إناث", "عدد الوظائف", "متوسط السن", "متوسط الخدمة"],
                       [[r["dept"], r["factory"], r["total"], r["pct"], r["aqd"], r["bedoon"], r["males"], r["females"], r["n_jobs"], r["avg_age"], r["avg_svc"]] for r in d["by_dept"]]),
        "حصر الوظائف": (["الوظيفة", "العدد", "النسبة%", "عدد الأقسام", "أشكال الكتابة"],
                       [[r["job"], r["total"], r["pct"], r["n_depts"], r["variants"]] for r in d["by_job"]]),
        "حصر المؤهلات": (["مجموعة المؤهل", "العدد", "النسبة%"], [[r["group"], r["count"], r["pct"]] for r in d["by_qual"]]),
        "تحليل بالمصنع": (["المصنع", "الإجمالي", "عقد", "بدون", "ذكور", "إناث", "متوسط السن", "متوسط الخدمة"],
                        [[r["factory"], r["total"], r["aqd"], r["bedoon"], r["males"], r["females"], r["avg_age"], r["avg_svc"]] for r in d["by_factory"]]),
        "الحالة الاجتماعية": (["الحالة", "العدد", "النسبة%"], [[r["name"], r["count"], r["pct"]] for r in d["by_marital"]]),
        "التخصص": (["التخصص / الشعبة", "العدد", "النسبة%"], [[r["name"], r["count"], r["pct"]] for r in d["by_specialty"]]),
        "توزيع السن": (["الفئة العمرية", "العدد", "النسبة%"], [[r["name"], r["count"], r["pct"]] for r in d["age_dist"]]),
        "مدة الخدمة": (["مدة الخدمة", "العدد", "النسبة%"], [[r["name"], r["count"], r["pct"]] for r in d["svc_dist"]]),
        "سنة التعيين": (["سنة التعيين", "العدد", "النسبة%"], [[r["name"], r["count"], r["pct"]] for r in d["by_year"]]),
        "المحافظات": (["المحافظة", "العدد", "النسبة%"], [[r["name"], r["count"], r["pct"]] for r in d["by_gov"]]),
    }


def turnover_analysis():
    """معدل دوران التوظيف: إجمالي تراكمي + معدل سنوي (لو فيه تاريخ ترك خدمة) + تحليل المغادرين."""
    from collections import Counter
    today = dt.date.today()
    with db.session() as s:
        emps = s.scalars(select(Employee)).all()
    active = [e for e in emps if e.status != "suspended_final"]
    left = [e for e in emps if e.status == "suspended_final"]
    total_ever = len(active) + len(left)
    overall = round(len(left) / total_ever * 100, 1) if total_ever else 0
    has_leave = sum(1 for e in left if e.leave_date)

    # معدل سنوي: لكل سنة = (اللي تركوا فيها ÷ متوسط العمالة فيها) × 100
    hyears = [e.hire_date.year for e in emps if e.hire_date]
    by_year = []
    if hyears:
        y0, y1 = min(hyears), today.year
        for Y in range(y0, y1 + 1):
            hired = sum(1 for e in emps if e.hire_date and e.hire_date.year == Y)
            leftY = sum(1 for e in emps if e.leave_date and e.leave_date.year == Y)
            # عدد اللي كانوا على رأس العمل خلال السنة
            hc_end = sum(1 for e in emps if e.hire_date and e.hire_date.year <= Y
                         and (not e.leave_date or e.leave_date.year >= Y))
            hc_start = sum(1 for e in emps if e.hire_date and e.hire_date.year < Y
                           and (not e.leave_date or e.leave_date.year >= Y))
            avg_hc = round((hc_start + hc_end) / 2) if (hc_start + hc_end) else hc_end
            rate = round(leftY / avg_hc * 100, 1) if avg_hc else 0
            by_year.append({"year": Y, "hired": hired, "left": leftY,
                            "headcount": hc_end, "turnover": rate})

    def _mk(c, base):
        return [{"name": k, "count": v, "pct": round(v / base * 100, 1) if base else 0}
                for k, v in c.most_common()]
    nl = len(left)
    lv_dept = _mk(Counter(e.form_emp or "—" for e in left), nl)
    lv_job = _mk(Counter(base_job(e.job) or "—" for e in left), nl)
    lv_reason = _mk(Counter(_s(e.status_note) or "غير محدد" for e in left), nl)
    return {
        "active": len(active), "left": len(left), "total_ever": total_ever,
        "overall": overall, "has_leave": has_leave,
        "by_year": by_year, "lv_dept": lv_dept, "lv_job": lv_job, "lv_reason": lv_reason,
    }


# ====== التغيير بالنطاق + التحريك الجماعي ======
def employees_in_scope(scope, value="", only_active=True):
    """قائمة معرّفات الموظفين حسب النطاق:
    all=الكل • factory=مصنع • dept=قسم • sub=قسم فرعي • code=كود • employee=id موظف."""
    with db.session() as s:
        q = select(Employee.id)
        if only_active:
            q = q.where(Employee.status == "active")
        v = _s(value).strip()
        if scope not in ("all", "", None) and not v: raise ValueError("اكتب القيمة (المصنع / القسم / الكود) — من غيرها كان هيتطبّق على كل الموظفين")
        if scope == "factory" and v and v != "all":
            q = q.where(Employee.factory == v)
        elif scope == "dept" and v:
            q = q.where(Employee.form_emp == v)
        elif scope == "sub" and v:
            q = q.where(db.hit(v, Employee.sub_form_emp))
        elif scope == "code" and v:
            q = q.where(Employee.code == v)
        elif scope == "codes" and v:
            import re as _re
            codes = [x.strip() for x in _re.split(r"[,،\s]+", v) if x.strip()]
            if codes:
                q = q.where(Employee.code.in_(codes))
        elif scope == "employee" and v:
            q = q.where(Employee.id == int(v))
        elif scope == "search" and v:
            like = f"%{v}%"
            q = q.where(or_(db.hit(like, Employee.name), db.hit(like, Employee.code)))
        return [r[0] for r in s.execute(q).all()]


def departments(factory=None):
    with db.session() as s:
        q = select(Employee.form_emp).where(Employee.form_emp != "").distinct()
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        return sorted(r[0] for r in s.execute(q).all() if r[0])


def preview_bulk_effect(day, scope, value, only_empty=True, only_active=True):
    """معاينة اللي هتتطبّق عليهم الحركة الجماعية في يوم."""
    ids = set(employees_in_scope(scope, value, only_active))
    with db.session() as s:
        have = {}
        if ids:
            for l in s.scalars(select(EmployeeEffect).where(
                    EmployeeEffect.date == day, db.many(EmployeeEffect.employee_id, ids))).all():
                have[l.employee_id] = l.effect
        rows = []
        for e in s.scalars(select(Employee).where(db.many(Employee.id, ids)).order_by(Employee.code)).all():
            cur = have.get(e.id, "")
            if only_empty and cur:
                continue
            rows.append({"id": e.id, "code": e.code, "name": e.name, "dept": e.form_emp,
                         "factory": e.factory, "current": cur or "— لا حركة —"})
        return rows


def bulk_targets(scope, value, changes, only_active=True):
    """الموظفين اللي التعديل الجماعي هيغيّرهم فعلًا: [(id، كود، اسم)] — بيتعرضوا قبل التنفيذ.
    التفعيل أو الإيقاف الجماعي مابيلمسش الموقوف نهائي (المحذوفين) — ده بيتعمل واحد واحد."""
    ids = employees_in_scope(scope, value, only_active=only_active); ch = {k: v for k, v in (changes or {}).items() if v not in (None, "")}
    if not ids or not ch: return []
    with db.session() as s:
        return [(e.id, e.code, e.name) for e in s.scalars(select(Employee).where(db.many(Employee.id, ids)).order_by(Employee.code))
                if any((getattr(e, k, None) or "") != v for k, v in ch.items()) and not (ch.get("status") and e.status == "suspended_final")]


def bulk_employee_update(scope, value, changes, only_active=True):
    """تعديل جماعي لحقول الموظفين في نطاق. changes = dict اسم الحقل→القيمة. بيرجّع العدد."""
    ids = [x[0] for x in bulk_targets(scope, value, changes, only_active)]
    allowed = {"factory", "form_emp", "sub_form_emp", "shift", "contract", "status"}
    changes = {k: v for k, v in (changes or {}).items() if k in allowed and v not in (None, "")}
    if not ids or not changes:
        return 0
    n = 0
    with db.session() as s:
        for obj in s.scalars(select(Employee).where(db.many(Employee.id, ids))).all():
            for k, v in changes.items():
                setattr(obj, k, v)
            n += 1
        s.commit()
    try:
        log_action("تعديل جماعي للموظفين", f"{scope}={value}", str(changes))
    except Exception:
        pass
    return n


def bulk_set_effect(day, effect, scope, value, only_empty=True, shift="", user=""):
    """تطبيق حركة جماعية (غير مكلف/راحة/حضور/غياب…) على نطاق في يوم.
    only_empty=True يتجاهل اللي عندهم حركة (فالحضور بالكارت يفضل زي ما هو)."""
    rows = preview_bulk_effect(day, scope, value, only_empty)
    n = 0
    with db.session() as s:
        for r in rows:
            l = s.scalar(select(EmployeeEffect).where(
                EmployeeEffect.employee_id == r["id"], EmployeeEffect.date == day))
            if not l:
                l = EmployeeEffect(employee_id=r["id"], date=day, shift=shift or shift_on(r["id"], day, s=s) or "الوردية الأولى"); s.add(l)      # كان بيكتب «الأولى» للكل فسهرات التالتة بتضيع
            elif only_empty:
                continue
            l.effect = effect; l.created_by = user
            n += 1
        s.commit()
    log_action("تحريك جماعي", f"{effect} — {scope}:{value or 'الكل'}", f"{day} — {n} موظف", user=user or None)
    return n


def assign_shift_scope(scope, value, d1, d2, shift, user="", only_active=True):
    """تعيين وردية لنطاق كامل (قسم/مصنع/قسم فرعي/كود) على فترة."""
    ids = employees_in_scope(scope, value, only_active)
    return assign_shift_range(ids, d1, d2, shift, user), len(ids)


# ============================================================ بنود الاستحقاقات (قابلة للتعديل)
# ثابتة تماماً (تعديل الاسم بس، ودايماً داخلة في الإجمالي):
PAY_FIXED = [("shamel", "الشامل"), ("adaa", "الأداء"), ("arbah", "الأرباح")]
# بنود قابلة للتعديل والحذف — الافتراضي التميز والتقييم (ليهم أعمدة في الجدول)
PAY_MANAGED_DEFAULT = [("tamayoz", "التميز"), ("taqyeem", "التقييم")]
# البنود اللي قيمتها في عمود مستقل بجدول المرتب (مش في extra JSON):
_PAY_DB_COLS = {"shamel", "adaa", "arbah", "tamayoz", "taqyeem"}

# توافق للخلف: بعض الأماكن القديمة بتستخدم PAY_ITEMS
PAY_ITEMS = PAY_FIXED


def pay_labels():
    """أسامي البنود الثابتة الثلاثة (المخصّصة من الإعدادات أو الافتراضية)."""
    import json
    from .services import get_setting
    raw = get_setting("pay_labels", "")
    custom = {}
    if raw:
        try:
            custom = json.loads(raw)
        except Exception:
            custom = {}
    return {k: (str(custom.get(k)).strip() or d) if custom.get(k) else d for k, d in PAY_FIXED}


def set_pay_labels(mapping):
    """حفظ أسامي البنود الثابتة الثلاثة. mapping = {key: label}."""
    import json
    from .services import set_settings
    clean = {}
    for k, _d in PAY_FIXED:
        v = (mapping.get(k) or "").strip()
        if v:
            clean[k] = v
    set_settings({"pay_labels": json.dumps(clean, ensure_ascii=False)})
    sync_pay_to_income()


def pay_managed_items():
    """البنود القابلة للتعديل/الحذف — الافتراضي التميز والتقييم.
    list of {"key","label","in_total"}."""
    import json
    from .services import get_setting
    raw = get_setting("pay_managed_items", "")
    if not raw:
        return [{"key": k, "label": d, "in_total": True, "income": True, "sal": "", "tz": k == "tamayoz"} for k, d in PAY_MANAGED_DEFAULT]
    try:
        data = json.loads(raw)
    except Exception:
        return [{"key": k, "label": d, "in_total": True, "income": True, "sal": "", "tz": k == "tamayoz"} for k, d in PAY_MANAGED_DEFAULT]
    out = []
    for it in data:
        k = (it.get("key") or "").strip()
        lbl = (it.get("label") or "").strip()
        if k and lbl:
            out.append({"key": k, "label": lbl, "in_total": bool(it.get("in_total", True)),
                        "income": True, "sal": it.get("to") if it.get("to") in ("shamel", "adaa", "arbah") else "",      # بينزل على أنهي خانة في المرتب
                        "tz": bool(it.get("tz", k == "tamayoz"))})          # بينزل في التميز قبل الضريبة
    return out


def set_pay_managed_items(items):
    """حفظ البنود القابلة للتعديل. items = list of {"key"(اختياري),"label","in_total"}.
    بند من غير key بياخد key جديد (c1,c2,…) بعيد عن أسماء الأعمدة والمستخدَمة — الـkey بيثبت عشان القيم المحفوظة."""
    import json
    from .services import set_settings
    old = {i["key"]: i for i in pay_managed_items()}
    used = {it.get("key") for it in items if it.get("key")} | _PAY_DB_COLS | {k for k, _ in PAY_FIXED}
    n = 1
    clean = []
    for it in items:
        lbl = (it.get("label") or "").strip()
        if not lbl:
            continue
        k = (it.get("key") or "").strip()
        if not k:
            while f"c{n}" in used:
                n += 1
            k = f"c{n}"; used.add(k); n += 1
        o = old.get(k, {})                            # شاشة مابتعرضش «بينزل فين» ماتمسحش اللي متسجّل
        clean.append({"key": k, "label": lbl, "in_total": bool(it.get("in_total", True)),
                      "income": True, "to": it.get("sal", o.get("sal")) or "", "tz": bool(it.get("tz", o.get("tz", k == "tamayoz")))})
    set_settings({"pay_managed_items": json.dumps(clean, ensure_ascii=False)})
    sync_pay_to_income()


def pay_income_key(it):
    """مفتاح حقل «إجمالي الدخل» المقابل لبند المرتب: نفس المفتاح لو ليه عمود، وإلا pay_<key>."""
    return it["key"] if it["col"] else ("pay_" + it["key"])


def sync_pay_to_income():
    """يضمن إن كل بند استحقاق في المرتب له حقل مقابل في «إجمالي الدخل» بنفس الاسم.
    بيعمل الحقل لو مش موجود، وبيحدّث اسمه لو اتغيّر. مابيحذفش (عشان القيم المتخزّنة أمان)."""
    seed_income_fields()
    with db.session() as s:
        for it in pay_all_items():
            if not it.get("income", True):
                continue                                  # البند ده موجّه للمرتب بس — مايتعملش في إجمالي الدخل
            ik = pay_income_key(it)
            f = s.scalar(select(IncomeField).where(IncomeField.key == ik))
            if f:
                if f.label != it["label"]:
                    f.label = _s(it["label"])
            else:
                mx = s.scalar(select(func.max(IncomeField.ord))) or 100
                s.add(IncomeField(key=ik, label=_s(it["label"]), grp="استحقاق", ord=mx + 1, builtin=False))
        s.commit()


# أسماء قديمة (توافق للخلف)
def pay_custom_items():
    """البنود غير الثابتة اللي مش ليها عمود في الجدول (قيمتها في extra JSON)."""
    return [it for it in pay_managed_items() if it["key"] not in _PAY_DB_COLS]


def pay_all_items():
    """كل بنود الاستحقاقات بالترتيب: الثابتة الثلاثة + القابلة للتعديل.
    list of {"key","label","in_total","fixed","col"} — col=True يعني القيمة في عمود مستقل."""
    labels = pay_labels()
    out = [{"key": k, "label": labels[k], "in_total": True, "fixed": True, "col": True, "income": True} for k, _ in PAY_FIXED]
    for it in pay_managed_items():
        out.append({"key": it["key"], "label": it["label"], "in_total": it["in_total"],
                    "fixed": False, "col": it["key"] in _PAY_DB_COLS, "income": it.get("income", True), "sal": it["sal"], "tz": it["tz"]})
    return out


# ============================================================ إجمالي الدخل (مفردات الدخل)
INCOME_SEED = [
    ("shamel", "الشامل", "استحقاق"), ("adaa", "الأداء", "استحقاق"), ("arbah", "الأرباح", "استحقاق"),
    ("tamayoz", "علاوة التميز", "استحقاق"), ("tamayoz2", "تميز 2", "استحقاق"),
    ("tamayoz20", "تميز 20", "استحقاق"), ("tamayoz3", "تميز 3", "استحقاق"),
    ("other_rcpt", "إيصالات أخرى", "استحقاق"), ("gross", "الإجمالي (Gross)", "صافي"),
    ("ins_base", "المبلغ التأميني", "استقطاع"), ("ins_company", "تأمينات الشركة 18.75%", "استقطاع"),
    ("ins_emp", "تأمينات الموظف 11%", "استقطاع"), ("zamala", "زمالة", "استقطاع"),
    ("prev_period", "مدة سابقة", "استقطاع"), ("deductions", "إجمالي الخصومات", "استقطاع"),
    ("tax_salary", "ضريبة المرتب", "ضريبة"), ("tax_tamayoz", "ضريبة التميز", "ضريبة"),
    ("tax_t2", "ضريبة تميز 2", "ضريبة"), ("tax_t20", "ضريبة تميز 20", "ضريبة"),
    ("tax_t3", "ضريبة تميز 3", "ضريبة"), ("tax_final", "الضريبة النهائية", "ضريبة"),
    ("tk_shamel", "شامل التكليف", "تكليف"),
    ("tk_v1", "قيمة الوردية 1 (تكليف)", "تكليف"), ("tk_v2", "قيمة الوردية 2 (تكليف)", "تكليف"), ("tk_v3", "قيمة الوردية 3 (تكليف)", "تكليف"),
    ("tk_t1", "ضريبة الوردية 1 (تكليف)", "تكليف"), ("tk_t2", "ضريبة الوردية 2 (تكليف)", "تكليف"), ("tk_t3", "ضريبة الوردية 3 (تكليف)", "تكليف"),
    ("tk_n1", "صافي الوردية 1 (تكليف)", "تكليف"), ("tk_n2", "صافي الوردية 2 (تكليف)", "تكليف"), ("tk_n3", "صافي الوردية 3 (تكليف)", "تكليف"),
    ("ex_shamel", "شامل الإضافي", "اضافي"),
    ("ex_v1", "قيمة الوردية 1 (إضافي)", "اضافي"), ("ex_v2", "قيمة الوردية 2 (إضافي)", "اضافي"), ("ex_v3", "قيمة الوردية 3 (إضافي)", "اضافي"),
    ("ex_t1", "ضريبة الوردية 1 (إضافي)", "اضافي"), ("ex_t2", "ضريبة الوردية 2 (إضافي)", "اضافي"), ("ex_t3", "ضريبة الوردية 3 (إضافي)", "اضافي"),
    ("ex_n1", "صافي الوردية 1 (إضافي)", "اضافي"), ("ex_n2", "صافي الوردية 2 (إضافي)", "اضافي"), ("ex_n3", "صافي الوردية 3 (إضافي)", "اضافي"),
    ("net", "صافي الدخل", "صافي"), ("net2", "صافي 2", "صافي"),
]


def seed_income_fields():
    with db.session() as s:
        have = {f.key for f in s.scalars(select(IncomeField)).all()}
        n = 0
        for i, (key, label, grp) in enumerate(INCOME_SEED):
            if key in have:
                continue
            s.add(IncomeField(key=key, label=label, grp=grp, ord=i, builtin=True)); n += 1
        if n:
            s.commit()
        return n


def income_fields(grp=None, active_only=True):
    seed_income_fields()
    with db.session() as s:
        q = select(IncomeField)
        if active_only:
            q = q.where(IncomeField.active == True)  # noqa: E712
        if grp:
            q = q.where(IncomeField.grp == grp)
        return [{"key": f.key, "label": f.label, "grp": f.grp, "ord": f.ord, "builtin": f.builtin}
                for f in s.scalars(q.order_by(IncomeField.ord)).all()]


def rename_income_field(key, new_label):
    with db.session() as s:
        f = s.scalar(select(IncomeField).where(IncomeField.key == key))
        if f:
            f.label = _s(new_label); s.commit(); return True
    return False


def add_income_field(label, grp="خارجي"):
    with db.session() as s:
        mx = s.scalar(select(func.max(IncomeField.ord))) or 100
        key = "ext_" + str(int(dt.datetime.now().timestamp() * 1000))
        s.add(IncomeField(key=key, label=_s(label), grp=grp, ord=mx + 1, builtin=False)); s.commit()
        return key


def remove_income_field(key):
    with db.session() as s:
        f = s.scalar(select(IncomeField).where(IncomeField.key == key))
        if not f or f.builtin:
            return False
        s.delete(f)
        for v in s.scalars(select(EmployeeIncomeValue).where(EmployeeIncomeValue.field_key == key)).all():
            s.delete(v)
        s.commit()
        return True


def _income_colidx(hdr, *names):
    for nm in names:
        nn = _norm(nm)
        for i, h in enumerate(hdr):
            if h and _norm(h).startswith(nn):
                return i
    return None


def import_income_full(path, mode="partial"):
    """استيراد إجمالي الدخل: D.Base (الدخل) + شرائح الضرائب (الضرايب) + إيصالات خارجية.
    mode: partial = جزئي (الفاضي يُترك) | full = كلي (الفاضي يُصفّر).
    تحديث جزئي بالكود: الخانة الفاضية تُترك زي ما هي، والرقم (حتى 0) يُحدّث مكانه."""
    import openpyxl
    seed_income_fields()
    wb = openpyxl.load_workbook(path, read_only=True, data_only=True)

    def sheet_hdr_rows(*cands):
        for name in cands:
            if name in wb.sheetnames:
                ws = wb[name]
                it = ws.iter_rows(values_only=True)
                hdr = [_s(c) for c in next(it)]
                return hdr, it
        return None, None

    DMAP = [
        ("shamel", ["شامل"]), ("adaa", ["اداء"]), ("arbah", ["ارباح"]),
        ("tamayoz", ["علاوة التميز"]), ("tamayoz2", ["تميز 2"]), ("tamayoz20", ["تميز 20"]), ("tamayoz3", ["تميز 3"]),
        ("other_rcpt", ["ايصالات اخرى"]), ("gross", ["Gross Salary"]),
        ("ins_base", ["المبلغ التامينى"]), ("ins_company", ["Social company"]), ("ins_emp", ["Social ins"]),
        ("zamala", ["زمالة"]), ("prev_period", ["مدة سابقة"]), ("deductions", ["اجمالى الخصومات"]),
        ("net", ["Net Salary"]), ("net2", ["Net Salary2"]),
        ("tk_shamel", ["شامل التكليف"]),
        ("tk_v1", ["تكليف الوردية  الأولى", "تكليف الوردية الأولى"]), ("tk_v2", ["تكليف الوردية  التانية", "تكليف الوردية التانية"]), ("tk_v3", ["تكليف الوردية الثلثة"]),
        ("tk_t1", ["تكليف ضريبة الوردية الاولي"]), ("tk_t2", ["تكليف ضريبة الوردية الثانية"]), ("tk_t3", ["تكليف ضريبة الوردية الثالثة"]),
        ("tk_n1", ["تكليف صافي الوردية الأولى"]), ("tk_n2", ["تكليف صافي الوردية الثانية"]), ("tk_n3", ["تكليف صافي الوردية الثالثة"]),
        ("ex_shamel", ["شامل الاضافى"]),
        ("ex_v1", ["قيمة الوردية  الأولى", "قيمة الوردية الأولى"]), ("ex_v2", ["قيمة الوردية  التانية"]), ("ex_v3", ["قيمة الوردية الثلثة"]),
        ("ex_t1", ["ضريبة الوردية الاولي"]), ("ex_t2", ["ضريبة الوردية الثانية"]), ("ex_t3", ["ضريبة الوردية الثالثة"]),
        ("ex_n1", ["صافي الوردية الأولى بعد"]), ("ex_n2", ["صافي الوردية الثانية بعد"]), ("ex_n3", ["صافي الوردية الثالثة بعد"]),
    ]
    TMAP = [("tax_final", ["الضريبة النهائية"]), ("tax_salary", ["ضريبة المرتب"]), ("tax_tamayoz", ["ضريبة التميز"]),
            ("tax_t2", ["ضريبة تميز 2"]), ("tax_t20", ["ضريبة تميز 20"]), ("tax_t3", ["ضريبة تميز 3"])]

    with db.session() as s:
        emp_by_code = {_s(c): i for c, i in s.execute(select(Employee.code, Employee.id)).all()}
        updates = {}

        def process(hdr, it, mapping):
            if hdr is None:
                return
            ci_code = _income_colidx(hdr, "Employee Code", "الكود", "كود")
            if ci_code is None:
                return
            field_cols = [(key, _income_colidx(hdr, *names)) for key, names in mapping]
            for r in it:
                code = _s(r[ci_code]) if ci_code < len(r) else ""
                if not code or code not in emp_by_code:
                    continue
                eid = emp_by_code[code]
                for key, ci in field_cols:
                    if ci is None or ci >= len(r):
                        continue
                    v = r[ci]
                    if v is None or (isinstance(v, str) and v.strip() == ""):
                        if mode == "full":
                            updates[(eid, key)] = 0.0
                        continue
                    updates[(eid, key)] = _f(v)

        hdr, it = sheet_hdr_rows("D.Base", "D. Base", "DBase")
        process(hdr, it, DMAP)
        hdr, it = sheet_hdr_rows("شرائح الضرائب", "شرائح الضرايب")
        process(hdr, it, TMAP)

        # قالب البرنامج (شيت «مفردات الدخل») — يطابق بالمسمى الحالي أو المفتاح
        hdr, it = sheet_hdr_rows("مفردات الدخل")
        if hdr is not None:
            ci_code = _income_colidx(hdr, "Employee Code", "الكود", "كود")
            if ci_code is not None:
                allf = income_fields(active_only=False)
                by_label = {f["label"]: f["key"] for f in allf}
                by_key = {f["key"]: f["key"] for f in allf}
                tcols = []
                for i, h in enumerate(hdr):
                    hh = _s(h).strip()
                    if hh in by_label:
                        tcols.append((by_label[hh], i))
                    elif hh in by_key:
                        tcols.append((hh, i))
                for r in it:
                    code = _s(r[ci_code]) if ci_code < len(r) else ""
                    if not code or code not in emp_by_code:
                        continue
                    eid = emp_by_code[code]
                    for key, ci in tcols:
                        if ci >= len(r):
                            continue
                        v = r[ci]
                        if v is None or (isinstance(v, str) and v.strip() == ""):
                            if mode == "full":
                                updates[(eid, key)] = 0.0
                            continue
                        updates[(eid, key)] = _f(v)

        # إيصالات خارجية — أعمدة ديناميكية
        hdr, it = sheet_hdr_rows("ايصالات خارجية ", "ايصالات خارجية", "إيصالات خارجية")
        if hdr is not None:
            ci_code = _income_colidx(hdr, "الكود", "كود")
            if ci_code is not None:
                existing = {f["label"]: f["key"] for f in income_fields(active_only=False) if f["grp"] == "خارجي"}
                mx = s.scalar(select(func.max(IncomeField.ord))) or 100
                ext_cols = []
                for i, h in enumerate(hdr):
                    hh = _s(h).strip()
                    if not hh or i == ci_code:
                        continue
                    if hh in ("الاسم", "القسم") or _norm(hh).startswith(_norm("الاجمال")):
                        continue
                    if hh in existing:
                        key = existing[hh]
                    else:
                        mx += 1; key = "ext%d" % i
                        s.add(IncomeField(key=key, label=hh, grp="خارجي", ord=mx, builtin=False))
                        existing[hh] = key
                    ext_cols.append((key, i))
                s.commit()
                for r in it:
                    code = _s(r[ci_code]) if ci_code < len(r) else ""
                    if not code or code not in emp_by_code:
                        continue
                    eid = emp_by_code[code]
                    for key, ci in ext_cols:
                        if ci >= len(r):
                            continue
                        v = r[ci]
                        if v is None or (isinstance(v, str) and v.strip() == ""):
                            if mode == "full":
                                updates[(eid, key)] = 0.0
                            continue
                        updates[(eid, key)] = _f(v)

        existing_vals = {(ev.employee_id, ev.field_key): ev
                         for ev in s.scalars(select(EmployeeIncomeValue)).all()}
        n = 0
        for (eid, key), val in updates.items():
            ev = existing_vals.get((eid, key))
            if ev:
                ev.value = val
            else:
                s.add(EmployeeIncomeValue(employee_id=eid, field_key=key, value=val))
            n += 1
        s.commit()
    wb.close()
    return n


def income_rows(search=None, factory=None, limit=4000):
    """صفوف مفردات الدخل: الهوية من التسكين + كل قيم البنود. يرجّع (الصفوف, تعريف الأعمدة)."""
    flds = income_fields()
    with db.session() as s:
        q = select(Employee).where(Employee.status != "suspended_final")
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        if search:
            like = "%" + search.strip() + "%"
            q = q.where(or_(db.hit(like, Employee.name), db.hit(like, Employee.code)))
        emps = s.scalars(q.order_by(Employee.code).limit(limit)).all()
        ids = [e.id for e in emps]
        vals = {}
        if ids:
            for ev in s.scalars(select(EmployeeIncomeValue).where(db.many(EmployeeIncomeValue.employee_id, ids))).all():
                vals.setdefault(ev.employee_id, {})[ev.field_key] = ev.value
        rows = []
        for e in emps:
            ev = vals.get(e.id, {})
            d = {"id": e.id, "code": e.code, "name": e.name, "dept": e.form_emp, "job": e.job,
                 "hire": e.hire_date.strftime("%d/%m/%Y") if e.hire_date else ""}
            for f in flds:
                d[f["key"]] = ev.get(f["key"], 0)
            rows.append(d)
        return rows, flds


def income_one(emp_id):
    """كل بيانات موظف واحد لإيصال مفردات الدخل (هوية + كل البنود + إيصالات خارجية غير صفرية)."""
    flds = income_fields()
    with db.session() as s:
        e = s.get(Employee, emp_id)
        if not e:
            return None
        ev = {x.field_key: x.value for x in s.scalars(
            select(EmployeeIncomeValue).where(EmployeeIncomeValue.employee_id == emp_id)).all()}
    out = {"code": e.code, "name": e.name, "dept": e.form_emp, "job": e.job,
           "insurance_job": e.insurance_job, "hire": e.hire_date.strftime("%d/%m/%Y") if e.hire_date else "",
           "national_id": e.national_id, "insurance_no": e.insurance_no, "mobile": e.mobile,
           "marital": e.marital, "address": e.address, "groups": {}}
    for f in flds:
        out["groups"].setdefault(f["grp"], []).append(
            {"key": f["key"], "label": f["label"], "value": ev.get(f["key"], 0)})
    return out


def income_template(path):
    """قالب مفردات الدخل: شيت «مفردات الدخل» فيه الأكواد والأسماء + كل الأعمدة (بالمسميات الحالية) فاضية للملء."""
    import openpyxl
    flds = income_fields()
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = "مفردات الدخل"
    ws.append(["Employee Code", "الاسم", "القسم"] + [f["label"] for f in flds])
    with db.session() as s:
        for e in s.scalars(select(Employee).where(Employee.status != "suspended_final").order_by(Employee.code)).all():
            ws.append([e.code, e.name, e.form_emp] + [""] * len(flds))
    wb.save(path)
    return True


def employee_folder(code):
    """فولدر مستندات الموظف باسم كوده (بيتعمل لو مش موجود) — كل مستنداته جواه."""
    import os
    base = os.path.join(db.app_dir(), "مستندات_الموظفين", _s(code).strip() or "بدون_كود")
    os.makedirs(base, exist_ok=True)
    return base


# ============================================================ معادلة ضريبة الدخل (قابلة للتعديل)
import json as _json_tax

DEFAULT_TAX_CFG = {
    "exemption": 20000,
    "brackets": [[40000, 0.0], [55000, 0.10], [70000, 0.15], [200000, 0.20], [400000, 0.225], [600000, 0.25]],
    "top_rate": 0.275,
    "taxable_keys": ["shamel", "adaa", "tamayoz", "tamayoz2", "tamayoz20", "tamayoz3"],
    "insurance_key": "ins_emp",
    # توزيع الضريبة على الأعمدة: كل عمود ضريبة ← بنود الدخل اللي بيتحسب عليها
    "split_map": {
        "tax_salary": ["shamel", "adaa"],   # ضريبة المرتب
        "tax_tamayoz": ["tamayoz"],         # ضريبة التميز
        "tax_t2": ["tamayoz2"],             # ضريبة تميز 2
        "tax_t20": ["tamayoz20"],           # ضريبة تميز 20
        "tax_t3": ["tamayoz3"],             # ضريبة تميز 3
    },
}


def tax_config():
    from .models import Setting
    with db.session() as s:
        st = s.get(Setting, "income_tax_cfg")
        if st and st.value:
            try:
                return {**DEFAULT_TAX_CFG, **_json_tax.loads(st.value)}
            except Exception:
                pass
    return dict(DEFAULT_TAX_CFG)


def set_tax_config(cfg):
    from .models import Setting
    with db.session() as s:
        s.merge(Setting(key="income_tax_cfg", value=_json_tax.dumps(cfg, ensure_ascii=False)))
        s.commit()


def compute_income_tax(net_monthly, cfg=None):
    """ضريبة الدخل الشهرية من صافي الدخل الضريبي الشهري — شرائح متدرجة قابلة للتعديل."""
    cfg = cfg or tax_config()
    annual = (net_monthly or 0) * 12 - cfg["exemption"]
    if annual <= 0:
        return 0.0
    tax = 0.0
    lower = 0
    for upper, rate in cfg["brackets"]:
        if annual <= lower:
            break
        tax += (min(annual, upper) - lower) * rate
        lower = upper
    if annual > lower:
        tax += (annual - lower) * cfg["top_rate"]
    return round(tax / 12, 2)


def flow_items():
    """بنود مضافة (علاوة 2027 مثلًا) بتنزل على الشامل/الأداء/الأرباح (sal) أو على التميز (tz)."""
    return [i for i in pay_managed_items() if i["key"] != "tamayoz" and (i.get("sal") or i.get("tz"))]


def item_ikey(i): return i["key"] if i["key"] in _PAY_DB_COLS else "pay_" + i["key"]


def tax_split(d, cfg, its=None):
    """(الضريبة، {العمود: (الدخل، نصيبه)}): بتتحسب مرة واحدة بالشرايح على كل اللي الموظف بيقبضه وتتقسم على أعمدتها."""
    its = flow_items() if its is None else its
    G = lambda k: (d.get(k) or 0) + sum(d.get(item_ikey(i)) or 0 for i in its if i.get("sal") == k or i.get("tz") and k == "tamayoz")
    tx = compute_income_tax(sum(G(k) for k in cfg["taxable_keys"]) - G(cfg["insurance_key"]), cfg); w = {c: sum(G(k) for k in ks) for c, ks in cfg.get("split_map", {}).items()}; tw = sum(w.values())
    return tx, {c: (x, round(tx * x / tw, 2) if tw else 0.0) for c, x in w.items()}


def tax_share(d, cfg, col, its=None): return tax_split(d, cfg, its)[1].get(col, (0, 0.0))


def recompute_income_tax(factory=None):
    """يحسب الضريبة النهائية بالمعادلة + يوزّعها على أعمدة الضريبة (M/T/T2/T20/T3)
    بالتناسب مع دخل الموظف في كل بند — تقدر تعدّلها بإيدك بعد كده."""
    cfg = tax_config(); its = flow_items()
    split_map = cfg.get("split_map", {})
    tax_cols = ["tax_final"] + list(split_map.keys())
    with db.session() as s:
        q = select(Employee).where(Employee.status != "suspended_final")
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        emps = s.scalars(q).all()
        ids = [e.id for e in emps]
        vals = {}
        if ids:
            for ev in s.scalars(select(EmployeeIncomeValue).where(db.many(EmployeeIncomeValue.employee_id, ids))).all():
                vals.setdefault(ev.employee_id, {})[ev.field_key] = ev.value
        existing = {}
        if ids:
            for ev in s.scalars(select(EmployeeIncomeValue).where(
                    EmployeeIncomeValue.field_key.in_(tax_cols),
                    db.many(EmployeeIncomeValue.employee_id, ids))).all():
                existing[(ev.employee_id, ev.field_key)] = ev

        def setv(eid, key, val):
            ev = existing.get((eid, key))
            if ev:
                ev.value = val
            else:
                ev = EmployeeIncomeValue(employee_id=eid, field_key=key, value=val)
                s.add(ev); existing[(eid, key)] = ev

        n = 0
        for e in emps:
            d = vals.get(e.id, {})
            tax, sh = tax_split(d, cfg, its); setv(e.id, "tax_final", tax)
            for col, (_w, x) in sh.items(): setv(e.id, col, x)          # التوزيع على الأعمدة اللي الموظف واخد فيها دخل
            n += 1
        s.commit()
        return n


def apply_computed_tax_to_salaries(factory=None):
    """ياخد الضريبة المحسوبة (tax_final) ويطبّقها على المرتبات فعلياً:
    إجمالي الخصومات = تأمينات الموظف + الضريبة المحسوبة + زمالة + مدة سابقة، والصافي = الإجمالي − الخصومات.
    (بيستبدل الضريبة والصافي المستوردين — استخدمه بعد ما تتأكد من المعادلة)."""
    with db.session() as s:
        q = select(Employee).where(Employee.status != "suspended_final")
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        emps = s.scalars(q).all()
        ids = [e.id for e in emps]
        vals = {}
        if ids:
            for ev in s.scalars(select(EmployeeIncomeValue).where(db.many(EmployeeIncomeValue.employee_id, ids))).all():
                vals.setdefault(ev.employee_id, {})[ev.field_key] = ev.value
        existing = {}
        if ids:
            for ev in s.scalars(select(EmployeeIncomeValue).where(
                    EmployeeIncomeValue.field_key.in_(["deductions", "net"]),
                    db.many(EmployeeIncomeValue.employee_id, ids))).all():
                existing[(ev.employee_id, ev.field_key)] = ev

        def setv(eid, key, val):
            ev = existing.get((eid, key))
            if ev:
                ev.value = val
            else:
                ev = EmployeeIncomeValue(employee_id=eid, field_key=key, value=val)
                s.add(ev); existing[(eid, key)] = ev

        n = 0
        for e in emps:
            d = vals.get(e.id, {})
            ins = d.get("ins_emp", 0) or 0
            zam = d.get("zamala", 0) or 0
            prev = d.get("prev_period", 0) or 0
            tax = d.get("tax_final", 0) or 0
            gross = d.get("gross", 0) or 0
            ded = ins + tax + zam + prev
            setv(e.id, "deductions", round(ded, 2))
            setv(e.id, "net", round(gross - ded, 2))
            n += 1
        s.commit()
    return n


DERIVED_CFG = {
    "base_hours": 210,            # عدد ساعات الشهر الأساسية (7×30)
    "tk_mult": [14, 14, 16],      # معاملات ورديات التكليف
    "ex_mult": [9.45, 10.5, 13.25],  # معاملات ورديات الإضافي
    "shift_tax": 0.10,            # ضريبة الورديات (10%)
}


def derived_config():
    from .models import Setting
    with db.session() as s:
        st = s.get(Setting, "derived_cfg")
        if st and st.value:
            try:
                return {**DERIVED_CFG, **_json_tax.loads(st.value)}
            except Exception:
                pass
    return dict(DERIVED_CFG)


def set_derived_config(cfg):
    from .models import Setting
    with db.session() as s:
        s.merge(Setting(key="derived_cfg", value=_json_tax.dumps(cfg, ensure_ascii=False)))
        s.commit()


# ============================= تثبيت التعديل اليدوي (الخانة اللي اتعدّلت بالإيد مابتتحسبش بالمعادلة تاني)
def manual_overrides():
    from .models import Setting
    with db.session() as s:
        st = s.get(Setting, "income_manual")
        if st and st.value:
            try:
                return set(_json_tax.loads(st.value))
            except Exception:
                pass
    return set()


def _save_manual(ov):
    from .models import Setting
    with db.session() as s:
        s.merge(Setting(key="income_manual", value=_json_tax.dumps(sorted(ov), ensure_ascii=False)))
        s.commit()


def mark_manual(eid, key, manual=True):
    """علّم خانة (موظف+بند) كتعديل يدوي (manual=True) أو رجّعها للمعادلة (manual=False)."""
    ov = manual_overrides(); k = f"{eid}:{key}"
    if manual:
        ov.add(k)
    else:
        ov.discard(k)
    _save_manual(ov)


def mark_manual_bulk(pairs, manual=True):
    """علّم مجموعة خانات مرة واحدة. pairs = [(eid, key), ...]."""
    ov = manual_overrides()
    for eid, key in pairs:
        k = f"{eid}:{key}"
        if manual:
            ov.add(k)
        else:
            ov.discard(k)
    _save_manual(ov)


def recompute_derived_fields(factory=None):
    """يحسب المعادلات المشتقّة (زي الإكسل): شامل التكليف/الإضافي = الشامل،
    قيمة كل وردية = المعامل × الشامل ÷ عدد الساعات، ضريبتها = القيمة × نسبة، صافيها = القيمة − الضريبة.
    الخانات المعلّمة كتعديل يدوي (mark_manual) مابتتحسبش — بتفضل زي ما كتبتها."""
    cfg = derived_config()
    base = cfg["base_hours"] or 210
    tx = cfg["shift_tax"]
    _manual = manual_overrides()
    with db.session() as s:
        q = select(Employee).where(Employee.status != "suspended_final")
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        emps = s.scalars(q).all()
        ids = [e.id for e in emps]
        vals = {}
        keys = ["tk_shamel", "tk_v1", "tk_v2", "tk_v3", "tk_t1", "tk_t2", "tk_t3", "tk_n1", "tk_n2", "tk_n3",
                "ex_shamel", "ex_v1", "ex_v2", "ex_v3", "ex_t1", "ex_t2", "ex_t3", "ex_n1", "ex_n2", "ex_n3", "shamel"]
        if ids:
            for ev in s.scalars(select(EmployeeIncomeValue).where(db.many(EmployeeIncomeValue.employee_id, ids))).all():
                vals.setdefault(ev.employee_id, {})[ev.field_key] = ev.value
        existing = {}
        if ids:
            for ev in s.scalars(select(EmployeeIncomeValue).where(
                    EmployeeIncomeValue.field_key.in_([k for k in keys if k != "shamel"]),
                    db.many(EmployeeIncomeValue.employee_id, ids))).all():
                existing[(ev.employee_id, ev.field_key)] = ev

        def setv(eid, key, val):
            if f"{eid}:{key}" in _manual:      # خانة اتعدّلت بالإيد → مابنحسبهاش
                return
            ev = existing.get((eid, key))
            if ev:
                ev.value = round(val, 2)
            else:
                ev = EmployeeIncomeValue(employee_id=eid, field_key=key, value=round(val, 2))
                s.add(ev); existing[(eid, key)] = ev

        n = 0
        for e in emps:
            d = vals.get(e.id, {})
            shamel = d.get("shamel", 0) or 0
            setv(e.id, "tk_shamel", shamel); setv(e.id, "ex_shamel", shamel)
            for i, mult in enumerate(cfg["tk_mult"], 1):
                v = mult * shamel / base
                setv(e.id, f"tk_v{i}", v); setv(e.id, f"tk_t{i}", v * tx); setv(e.id, f"tk_n{i}", v - v * tx)
            for i, mult in enumerate(cfg["ex_mult"], 1):
                v = mult * shamel / base
                setv(e.id, f"ex_v{i}", v); setv(e.id, f"ex_t{i}", v * tx); setv(e.id, f"ex_n{i}", v - v * tx)
            n += 1
        s.commit()
    return n


def name_word_count(name):
    """عدد كلمات الاسم (زي معادلة الإكسل LEN/SUBSTITUTE)."""
    return len((name or "").split()) if (name or "").strip() else 0


def set_income_value(emp_id, field_key, value):
    """تعديل يدوي لقيمة بند دخل لموظف. بند استحقاق: الفرق بيتزوّد على الإجمالي (Gross)، والصافي = الإجمالي − الخصومات."""
    est = {f["key"] for f in income_fields("استحقاق", active_only=False)}
    with db.session() as s:
        cur = {x.field_key: x for x in s.scalars(select(EmployeeIncomeValue).where(EmployeeIncomeValue.employee_id == emp_id))}; V = lambda k: (cur[k].value or 0) if k in cur else 0

        def put(k, v):
            if k in cur: cur[k].value = v
            else: cur[k] = EmployeeIncomeValue(employee_id=emp_id, field_key=k, value=v); s.add(cur[k])
        d = _f(value) - V(field_key)
        if field_key in est and d: put("gross", round(V("gross") + d, 2)); put("net", round(V("gross") - V("deductions"), 2))
        put(field_key, _f(value))
        s.commit()
        return True


# ============================================================ إيصالات الخزنة
def add_cashbox_receipt(code, amount, reason, note="حسب المرفق", user=""):
    """يسجّل إيصال خزنة لموظف (العدد = ترتيبه لنفس الموظف) ويرجّع الـ id."""
    from sqlalchemy import func as _f2
    with db.session() as s:
        e = s.scalar(select(Employee).where(Employee.code == _s(code)))
        seq = (s.scalar(select(_f2.count(CashboxReceipt.id)).where(CashboxReceipt.code == _s(code))) or 0) + 1
        r = CashboxReceipt(employee_id=(e.id if e else None), code=_s(code),
                           name=(e.name if e else ""), dept=(e.form_emp if e else ""),
                           amount=_f(amount), reason=_s(reason), note=(_s(note) or "حسب المرفق"),
                           seq=seq, created_by=_s(user))
        s.add(r); s.commit()
        return r.id


def cashbox_receipts(search=None, limit=1000):
    with db.session() as s:
        q = select(CashboxReceipt)
        if search:
            like = "%" + search.strip() + "%"
            q = q.where(or_(db.hit(like, CashboxReceipt.name), db.hit(like, CashboxReceipt.code),
                            db.hit(like, CashboxReceipt.reason)))
        rows = []
        for r in s.scalars(q.order_by(CashboxReceipt.created_at.desc()).limit(limit)).all():
            rows.append({"id": r.id, "code": r.code, "name": r.name, "dept": r.dept,
                         "amount": r.amount, "reason": r.reason, "seq": r.seq,
                         "date": r.created_at.strftime("%d/%m/%Y") if r.created_at else "",
                         "by": r.created_by})
        return rows


def cashbox_receipt_one(rid):
    with db.session() as s:
        r = s.get(CashboxReceipt, rid)
        if not r:
            return None
        return {"id": r.id, "code": r.code, "name": r.name, "dept": r.dept, "amount": r.amount,
                "reason": r.reason, "note": r.note or "حسب المرفق", "seq": r.seq,
                "date": r.created_at.strftime("%d/%m/%Y") if r.created_at else ""}


def delete_cashbox_receipt(rid):
    with db.session() as s:
        r = s.get(CashboxReceipt, rid)
        if r:
            s.delete(r); s.commit(); return True
    return False


# ============================================================ المرتب الشهري (نسخه كامله)
PAYROLL_CFG = {
    "month_days": 30,      # القسمة على 30
    "ins_rate": 0.11,      # تأمين الموظف = تامينات × 11%
    "tier1": 0.25, "tier2": 0.75, "tier3": 1.75, "extra": 2.0,   # شرائح جزاء الغياب (يوم/يومين/3/أكثر)
    "sick_rate": 0.75,     # المرضى = أيام × تامينات × 0.75 ÷ 30 ؛ الإصابة = أيام × تامينات ÷ 30
    "delay_div": 4,        # التأخيرات ÷ 4 × شامل ÷ 30
    "clinic_rate": 0.25,   # العيادة × 0.25 × شامل ÷ 30
}


INS_BY_DATE = {202701: (0.115, 0.1925)}      # من 1-1-2027: الموظف 11.5% والشركة 19.25% (كانت 11% و18.75%)


def _ins_table(base):
    from .models import Setting
    t = {0: (base, 0.1875), **INS_BY_DATE}
    with db.session() as s:
        st = s.get(Setting, "ins_rates")
        try:
            for x in _json_tax.loads(st.value) if st and st.value else []:
                if int(x.get("f", 0)) > 0: t[int(x["f"])] = (float(x.get("e", 0.115)), float(x.get("c", 0.1925)))
        except Exception: pass
    return dict(sorted(t.items()))


def ins_rate(year, month, cfg=None):
    """(نسبة الموظف، نسبة الشركة) بتاريخ السريان — الشهور القديمة بتفضل بنسبها. نفس جدول السي شارب (ins_rates)."""
    t = (cfg or {}).get("_ins") or _ins_table((cfg or payroll_config())["ins_rate"]); k = (year or 0) * 100 + (month or 0)
    return [v for f, v in t.items() if f <= k][-1]


def payroll_config():
    cfg = _payroll_config(); cfg["_ins"] = _ins_table(cfg["ins_rate"]); return cfg


def _payroll_config():
    from .models import Setting
    with db.session() as s:
        st = s.get(Setting, "payroll_cfg")
        if st and st.value:
            try:
                return {**PAYROLL_CFG, **_json_tax.loads(st.value)}
            except Exception:
                pass
    return dict(PAYROLL_CFG)


def set_payroll_config(cfg):
    from .models import Setting
    cfg = {k: v for k, v in cfg.items() if not k.startswith("_")}
    with db.session() as s:
        s.merge(Setting(key="payroll_cfg", value=_json_tax.dumps(cfg, ensure_ascii=False)))
        s.commit()


def _abs_tier(days, base, cfg):
    """جزاء الغياب المتدرّج على مبلغ (شامل أو أداء): يوم 0.25، يومين 0.75، 3 أيام 1.75، أكثر +2 لكل يوم."""
    md = cfg["month_days"] or 30
    d = days or 0
    if d <= 0:
        return 0.0
    if d == 1:
        return cfg["tier1"] * base / md
    if d == 2:
        return cfg["tier2"] * base / md
    if d == 3:
        return cfg["tier3"] * base / md
    return cfg["tier3"] * base / md + (d - 3) * cfg["extra"] * base / md


def compute_payroll(e, cfg=None):
    """يحسب الأعمدة المشتقّة لصف مرتب (زي معادلات الإكسل) ويرجّع dict."""
    cfg = cfg or payroll_config()
    md = cfg["month_days"] or 30
    F = e.shamel or 0; G = e.adaa or 0; H = e.arbah or 0; E = e.taminat or 0
    ins_emp = E * (ins_rate(e.year, e.month, cfg)[0] if getattr(e, "year", None) else cfg["ins_rate"])   # K — نسبة الشهر
    gross_net_ins = (F + G) - ins_emp                              # I
    abs_value = (e.days_absence or 0) * F / md                     # AE
    abs_pen_shamel = _abs_tier(e.days_absence, F, cfg)             # AF
    abs_pen_adaa = _abs_tier(e.days_absence, G, cfg)              # AG
    absence = abs_pen_shamel + abs_pen_adaa + abs_value            # R
    sick = ((e.days_sick or 0) * E * cfg["sick_rate"] / md if (e.days_sick or 0) > 0 else 0) \
        + ((e.days_injury or 0) * E / md if (e.days_injury or 0) > 0 else 0)   # S
    admin = ((e.no_pay or 0) * F / md if (e.no_pay or 0) > 0 else 0) \
        + ((e.admin_penalty or 0) * F / md if (e.admin_penalty or 0) > 0 else 0) \
        + ((e.delays or 0) / cfg["delay_div"] * F / md if (e.delays or 0) > 0 else 0) \
        + ((e.clinic or 0) * cfg["clinic_rate"] * F / md if (e.clinic or 0) > 0 else 0)   # T
    total_ded = (e.company_ins or 0) + ins_emp + (e.tax or 0) + (e.zamala or 0) + (e.prev_period or 0) \
        + (e.talafyat or 0) + (e.other or 0) + (e.salafyat or 0) + absence + sick + admin   # U
    net = (F + G + H) - total_ded                                 # V
    return {"ins_emp": round(ins_emp, 2), "gross_net_ins": round(gross_net_ins, 2),
            "abs_value": round(abs_value, 2), "abs_pen_shamel": round(abs_pen_shamel, 2),
            "abs_pen_adaa": round(abs_pen_adaa, 2), "absence": round(absence, 2),
            "sick": round(sick, 2), "admin": round(admin, 2),
            "total_ded": round(total_ded, 2), "net": round(net, 2)}


# الحقول المدخلة في المرتب الشهري (الاسم في الكود → العنوان)
PAYROLL_INPUTS = [
    ("taminat", "تامينات"), ("shamel", "شامل"), ("adaa", "الأداء"), ("arbah", "الأرباح"),
    ("company_ins", "الشركة"), ("tax", "الضريبة"), ("zamala", "زمالة"), ("prev_period", "مدة سابقة"),
    ("talafyat", "تلفيات"), ("other", "أخرى"), ("salafyat", "سلفيات"),
    ("days_absence", "أيام الغياب"), ("days_sick", "أيام المرضى"), ("days_injury", "أيام الإصابة"),
    ("no_pay", "بدون أجر"), ("delays", "التأخيرات"), ("clinic", "العيادة"), ("admin_penalty", "الجزاء الإداري"),
]


def payroll_ensure_month(year, month):
    """يتأكد إن فيه صف مرتب لكل موظف نشط في الشهر ده — ولو مش موجود يعمله وينسخ الأساسيات من آخر بيانات دخل."""
    from .models import PayrollEntry, EmployeeIncomeValue
    from . import paylink as L
    _tbl = payroll_config()["_ins"]
    with db.session() as s:
        emps = s.scalars(select(Employee).where(Employee.status != "suspended_final")).all()
        ids = [e.id for e in emps]
        have = {pe.employee_id for pe in s.scalars(
            select(PayrollEntry).where(PayrollEntry.year == year, PayrollEntry.month == month)).all()}
        inc = {}
        if ids:
            for ev in s.scalars(select(EmployeeIncomeValue).where(db.many(EmployeeIncomeValue.employee_id, ids))).all():
                inc.setdefault(ev.employee_id, {})[ev.field_key] = ev.value
        # آخر شهر سابق لكل موظف — عشان ننقل الشركة/الزمالة/المدة السابقة بقيمتها (أرقام ثابتة بتتنقل شهرياً)
        prior = {}
        if ids:
            from sqlalchemy import or_, and_
            for pe0 in s.scalars(select(PayrollEntry).where(
                    db.many(PayrollEntry.employee_id, ids),
                    or_(PayrollEntry.year < year,
                        and_(PayrollEntry.year == year, PayrollEntry.month < month)))
                    .order_by(PayrollEntry.year, PayrollEntry.month)).all():
                prior[pe0.employee_id] = pe0     # الأحدث يكسب (مرتّب تصاعدي)
        n = 0; add = L.adds(s, False); snap = L.add_get(False, year, month)
        for e in emps:
            if e.id in have:
                continue
            d = inc.get(e.id, {})
            pr = prior.get(e.id); base = d.get("ins_base") or (pr.taminat if pr else 0) or 0
            if pr is not None:   # تنقل بقيمتها من الشهر السابق (لو صفّرها تيجي 0)
                comp, zam, prev = (pr.company_ins or 0), (pr.zamala or 0), (pr.prev_period or 0)
                # حصة الشركة المحسوبة بنسبة شهرها بتتعاد بنسبة الشهر الجديد؛ والمكتوبة بالإيد بتتنقل زي ما هي
                if comp > 0 and (pr.taminat or 0) > 0 and any(abs(comp - pr.taminat * c) < .02 for _e, c in _tbl.values()): comp = round(base * ins_rate(year, month)[1], 2)
            else:                # أول شهر: الزمالة/المدة من الدخل، والشركة فاضية لحد ما يملاها/يستوردها
                comp, zam, prev = 0, (d.get("zamala", 0) or 0), (d.get("prev_period", 0) or 0)
            pe = PayrollEntry(employee_id=e.id, year=year, month=month,
                              taminat=base, shamel=d.get("shamel", 0) or 0,
                              adaa=d.get("adaa", 0) or 0, arbah=d.get("arbah", 0) or 0,
                              company_ins=comp, zamala=zam, prev_period=prev,
                              pay_method=getattr(e, "pay_method", "بنك") or "بنك")   # طريقة الصرف الثابتة
            a = add.get(e.id)
            if a:
                v = {k: getattr(pe, k) for k in L.SAL}; L.put_add(v, False, None, a); snap[2][e.id] = a
                for k in L.SAL: setattr(pe, k, v[k])
            s.add(pe); n += 1
        s.commit()
    if add and n: L.add_save(False, year, month, snap[0] or L._now(), snap[1] or "تجهيز الشهر", snap[2])
    return n


def payroll_no_income(year, month):
    """موظفين ليهم شامل في فورمة الموظف والمرتب الشهري عندهم فاضي (المرتب بياخد من «إجمالي الدخل» بس)."""
    from .models import PayrollEntry as P
    with db.session() as s: return [f"{c} — {n}" for c, n in s.execute(select(Employee.code, Employee.name).join(P, P.employee_id == Employee.id).join(EmployeeSalary, EmployeeSalary.employee_id == Employee.id).where(P.year == year, P.month == month, func.coalesce(P.shamel, 0) == 0, func.coalesce(EmployeeSalary.shamel, 0) > 0).order_by(Employee.code))]


def payroll_rows(year, month, q="", factory="all", view="active"):
    """صفوف المرتب الشهري (إدخال + محسوب) للشهر المحدّد.
    view: active = النشطين بس (المحذوفين مستثنين)، removed = المحذوفين احتياطي بس، all = الكل."""
    from .models import PayrollEntry
    cfg = payroll_config()
    ql = (q or "").strip()
    with db.session() as s:
        stmt = select(PayrollEntry, Employee).join(Employee, PayrollEntry.employee_id == Employee.id).where(
            PayrollEntry.year == year, PayrollEntry.month == month)
        if view == "active":
            # النشطين = مش سوالب الشهر ده (left_work) + مش محذوفين من دليل الموظفين (موقوف نهائي).
            # كده شيل الموظف من الدليل بيطلّعه من المرتب أوتوماتيك، ورجوعه نشط بيرجّعه.
            stmt = stmt.where(PayrollEntry.left_work == False,            # noqa: E712
                              Employee.status != "suspended_final")
        elif view == "removed":
            stmt = stmt.where(PayrollEntry.left_work == True)    # noqa: E712
        if factory and factory != "all":
            stmt = stmt.where(Employee.factory == factory)
        if ql:
            stmt = stmt.where((db.hit(ql, Employee.code)) | (db.hit(ql, Employee.name)))
        stmt = stmt.order_by(Employee.code)
        out = []
        for pe, e in s.execute(stmt).all():
            row = {"id": pe.id, "eid": e.id, "code": e.code, "name": e.name, "dept": e.form_emp,
                   "hire": e.hire_date.strftime("%d/%m/%Y") if e.hire_date else "",
                   "note": pe.note or "", "pay_method": pe.pay_method or "بنك", "left_work": pe.left_work}
            for key, _lbl in PAYROLL_INPUTS:
                row[key] = getattr(pe, key, 0) or 0
            row.update(compute_payroll(pe, cfg))
            out.append(row)
    return out


def set_payroll_value(entry_id, field, value):
    """تعديل خانة واحدة (المبلغ التأميني بيتثبّت لباقي السنة، والأيام بتتعلّم «بالإيد»)."""
    from . import paylink
    if field == "left_work": return bool(payroll_set_left([entry_id], bool(value)))
    return bool(paylink.set_values(False, [entry_id], field, value))


def payroll_link_effects(year, month, factory=None, user="", keep_hand=True):
    """«جلب المؤثرات» بحدود دورة الشهر (21 الشهر السابق → 20 الشهر): صورة ثابتة لحد الجلب اللي بعده."""
    from . import paylink
    return paylink.link_effects(year, month, factory, user, keep_hand)


def _payroll_hnorm(s):
    """تطبيع عنوان عمود للمطابقة: شيل التطويل/المسافات/«ال»، ووحّد الألف والهمزة والتاء المربوطة."""
    t = (s or "").replace("\u0640", "").replace(" ", "")
    for a in "أإآ":
        t = t.replace(a, "ا")
    t = t.replace("ة", "ه").replace("ى", "ي").replace("ؤ", "و").replace("ئ", "ي")
    if t.startswith("ال"):
        t = t[2:]
    return t


# مرادفات مقبولة لبعض الأعمدة (المفتاح: المفتاح الحقيقي)
_PAYROLL_IMPORT_ALIASES = {
    "taminat": ["تامينات", "التامينات", "الاجرالتاميني", "اجرتاميني", "التاميني"],
    "company_ins": ["الشركه", "شركه", "تامينشركه"],
    "days_absence": ["ايامالغياب", "غياب"],
    "days_sick": ["ايامالمرضي", "مرضي"],
    "days_injury": ["اياماصابه", "اصابه"],
    "delays": ["التاخيرات", "تاخير", "تاخيرات"],
    "clinic": ["العياده", "عياده"],
    "admin_penalty": ["الجزاءالاداري", "جزاءاداري"],
}


def _payroll_import_colmap():
    """خريطة عنوان-مطبّع → مفتاح الحقل (كل مدخلات المرتب + ملاحظات + طريقة الصرف)."""
    m = {}
    for k, lbl in PAYROLL_INPUTS:
        m[_payroll_hnorm(lbl)] = k
    m[_payroll_hnorm("ملاحظات")] = "note"
    m[_payroll_hnorm("طريقة الصرف")] = "pay_method"
    for k, alts in _PAYROLL_IMPORT_ALIASES.items():
        for a in alts:
            m[_payroll_hnorm(a)] = k
    return m


def payroll_template(year, month, path, factory=None, with_values=False):
    """قالب Excel للمرتب الشهري: كود + اسم + قسم + أعمدة المدخلات.
    افتراضياً أعمدة المدخلات فاضية (with_values=False) عشان المستخدم يملا اللي عايزه بس."""
    import openpyxl
    from openpyxl.styles import Font, PatternFill, Alignment
    from .models import PayrollEntry
    labels = [lbl for _k, lbl in PAYROLL_INPUTS] + ["ملاحظات", "طريقة الصرف"]
    keys = [k for k, _l in PAYROLL_INPUTS] + ["note", "pay_method"]
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = f"مرتب {month}-{year}"
    ws.sheet_view.rightToLeft = True
    head = ["كود", "اسم الموظف", "القسم"] + labels
    ws.append(head)
    hf = Font(bold=True, color="FFFFFF"); fill = PatternFill("solid", fgColor="7A1026")
    for c in ws[1]:
        c.font = hf; c.fill = fill; c.alignment = Alignment(horizontal="center")
    with db.session() as s:
        stmt = select(PayrollEntry, Employee).join(Employee, PayrollEntry.employee_id == Employee.id).where(
            PayrollEntry.year == year, PayrollEntry.month == month)
        if factory and factory != "all":
            stmt = stmt.where(Employee.factory == factory)
        stmt = stmt.order_by(Employee.code)
        for pe, e in s.execute(stmt).all():
            row = [e.code, e.name, e.form_emp]
            if with_values:
                for k in keys:
                    row.append(getattr(pe, k, "") if k in ("note", "pay_method") else (getattr(pe, k, 0) or 0))
            else:
                row += [""] * len(keys)
            ws.append(row)
    ws.column_dimensions["A"].width = 10; ws.column_dimensions["B"].width = 26; ws.column_dimensions["C"].width = 20
    wb.save(path)
    return path


DEDUCTION_IMPORT = [("salafyat", "سلفيات"), ("talafyat", "تلفيات"), ("other", "أخرى"), ("admin_penalty", "الجزاء الإداري")]


def payroll_import_penalties(path, year, month):
    """استيراد الجزاءات والتلفيات من ملف المؤثرات للشهر المفتوح:
    - شيت «مجمع الجزاءات» عمود «الإجمالي» (أيام = جزاء+ربع يوم+انصراف) → «الجزاء الإداري» (admin_penalty).
      البرنامج بيحوّلها فلوس لوحده (× الشامل ÷ 30).
    - شيت «تلفيات» عمود «القيمه» (فلوس) → مجمّع لكل موظف → «تلفيات» (talafyat).
    يطابق بالكود، يكتب على صفوف الشهر المفتوح. يرجّع (عدد جزاءات، عدد تلفيات، أكواد مش موجودة)."""
    import openpyxl
    from .models import PayrollEntry
    wb = openpyxl.load_workbook(path, data_only=True, read_only=True)
    names = {n.strip(): n for n in wb.sheetnames}

    def _sheet(*cands):
        for c in cands:
            if c in names:
                return wb[names[c]]
        return None

    def _col(hdr, *cands):
        for i, h in enumerate(hdr):
            if _s(h).strip() in cands:
                return i
        return -1

    def _num(v):
        try:
            return float(v) if v not in (None, "", "nodata") else 0.0
        except (ValueError, TypeError):
            return 0.0

    adm = {}   # كود → أيام (الجزاء الإداري)
    ws = _sheet("مجمع الجزاءات")
    if ws is not None:
        hdr = list(next(ws.iter_rows(min_row=1, max_row=1, values_only=True)))
        ci_tot = _col(hdr, "الاجمالى", "الإجمالي", "الاجمالي")
        if ci_tot >= 0:
            for r in ws.iter_rows(min_row=2, values_only=True):
                code = _s(r[0]).replace(".0", "")
                if code.isdigit():
                    adm[code] = _num(r[ci_tot]) if ci_tot < len(r) else 0.0

    tal = {}   # كود → فلوس (مجمّعة)
    ws = _sheet("تلفيات")
    if ws is not None:
        hdr = list(next(ws.iter_rows(min_row=1, max_row=1, values_only=True)))
        ci_val = _col(hdr, "القيمه", "القيمة", "الجزاء")
        if ci_val >= 0:
            for r in ws.iter_rows(min_row=2, values_only=True):
                code = _s(r[0]).replace(".0", "")
                if code.isdigit() and ci_val < len(r):
                    v = _num(r[ci_val])
                    if v:
                        tal[code] = tal.get(code, 0.0) + v
    wb.close()

    n_adm = n_tal = 0
    missing = set()
    with db.session() as s:
        emp_by_code = {_s(c): i for c, i in s.execute(select(Employee.code, Employee.id)).all()}
        pe_by_emp = {pe.employee_id: pe for pe in s.scalars(select(PayrollEntry).where(
            PayrollEntry.year == year, PayrollEntry.month == month)).all()}
        for code, days in adm.items():
            eid = emp_by_code.get(code)
            if not eid:
                missing.add(code); continue
            pe = pe_by_emp.get(eid)
            if pe is not None:
                pe.admin_penalty = days; n_adm += 1
        for code, money in tal.items():
            eid = emp_by_code.get(code)
            if not eid:
                missing.add(code); continue
            pe = pe_by_emp.get(eid)
            if pe is not None:
                pe.talafyat = money; n_tal += 1
        s.commit()
    return n_adm, n_tal, sorted(missing)


# ====================================================================== قسم الجزاءات (تسجيل يومي داخل البرنامج)
PENALTY_KINDS = ["جزاء", "ربع يوم", "انصراف", "تلفيات", "جزاء تميز"]   # 3 جزاء إداري(أيام) + تلفيات(فلوس) + جزاء تميز(أيام مستقلة)
PENALTY_DAY_KINDS = ("جزاء", "ربع يوم", "انصراف")          # دي بتتجمّع في الجزاء الإداري (أيام) — «جزاء تميز» مستقل للتميز


def removed_employees(factory="all"):
    """الموظفين المحذوفين (موقوف نهائي) — اتشالوا من دليل الموظفين. list من dict."""
    out = []
    with db.session() as s:
        q = select(Employee).where(Employee.status == "suspended_final")
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        for e in s.scalars(q.order_by(Employee.code)).all():
            out.append({"code": e.code, "name": e.name, "dept": e.form_emp or e.factory or "",
                        "job": e.job or "", "hire": e.hire_date.strftime("%d/%m/%Y") if e.hire_date else "",
                        "status": STATUSES.get(e.status, e.status)})
    return out


def emp_brief(code):
    """بيانات مختصرة لموظف بالكود: dict(code,name,dept) أو None لو مش موجود."""
    c = _s(code).strip()
    if not c:
        return None
    with db.session() as s:
        e = s.scalar(select(Employee).where(Employee.code == c))
        if not e:
            return None
        return {"code": e.code, "name": e.name, "dept": e.form_emp or e.factory or ""}


def penalty_add(emp_code, kind, date, value, reason="", location="", note="", user=""):
    """يضيف تسجيل جزاء/تلفيات لموظف بالكود. يرجّع id التسجيل، أو None لو الكود مش موجود."""
    from .models import PenaltyEntry
    code = _s(emp_code).strip()
    with db.session() as s:
        eid = s.scalar(select(Employee.id).where(Employee.code == code))
        if not eid:
            return None
        pe = PenaltyEntry(employee_id=eid, kind=kind, date=date, value=float(value or 0),
                          reason=reason or "", location=location or "", note=note or "", created_by=user or "")
        s.add(pe); s.commit()
        return pe.id


def penalty_same(emp_code, kind, date, value):
    """نفس الجزاء (موظف + نوع + يوم + قيمة) متسجّل قبل كده؟"""
    from .models import PenaltyEntry as P
    with db.session() as s: return s.scalar(select(func.count(P.id)).join(Employee, Employee.id == P.employee_id).where(Employee.code == _s(emp_code).strip(), P.kind == kind, P.date == date, func.abs(P.value - float(value or 0)) < .001)) or 0


def penalty_rows(kind, year, month, q="", factory="all"):
    """تسجيلات نوع معيّن في دورة الشهر (21 السابق → 20 الحالي) مع اسم/قسم الموظف — للتاب."""
    from .models import PenaltyEntry
    start, end = cycle_bounds(year, month)
    out = []
    with db.session() as s:
        qy = select(PenaltyEntry, Employee).join(Employee, Employee.id == PenaltyEntry.employee_id).where(
            PenaltyEntry.kind == kind, PenaltyEntry.date >= start, PenaltyEntry.date <= end)
        if factory and factory != "all":
            qy = qy.where(Employee.factory == factory)
        term = (q or "").strip()
        if term:
            qy = qy.where(or_(db.hit(term, Employee.code), db.hit(term, Employee.name)))
        for pe, e in s.execute(qy.order_by(PenaltyEntry.date, Employee.code)).all():
            out.append({"id": pe.id, "code": e.code, "name": e.name, "dept": e.factory or "",
                        "reason": pe.reason, "date": pe.date, "value": pe.value, "location": pe.location})
    return out


def penalty_delete(entry_id):
    from .models import PenaltyEntry
    with db.session() as s:
        pe = s.get(PenaltyEntry, entry_id)
        if pe:
            s.delete(pe); s.commit(); return True
    return False


def penalty_aggregate(year, month, q="", factory="all"):
    """مجمع الجزاءات: لكل موظف عليه تسجيلات في الدورة →
    dict(code,name,dept, jaza, rub, insiraf, days=الإجمالي بالأيام, talafyat=فلوس)."""
    from .models import PenaltyEntry
    start, end = cycle_bounds(year, month)
    agg = {}
    with db.session() as s:
        qy = select(PenaltyEntry, Employee).join(Employee, Employee.id == PenaltyEntry.employee_id).where(
            PenaltyEntry.date >= start, PenaltyEntry.date <= end)
        if factory and factory != "all":
            qy = qy.where(Employee.factory == factory)
        term = (q or "").strip()
        if term:
            qy = qy.where(or_(db.hit(term, Employee.code), db.hit(term, Employee.name)))
        for pe, e in s.execute(qy).all():
            d = agg.setdefault(e.id, {"code": e.code, "name": e.name, "dept": e.factory or "",
                                      "jaza": 0.0, "rub": 0.0, "insiraf": 0.0, "days": 0.0,
                                      "talafyat": 0.0, "tamayoz_days": 0.0})
            if pe.kind == "جزاء":
                d["jaza"] += pe.value
            elif pe.kind == "ربع يوم":
                d["rub"] += pe.value
            elif pe.kind == "انصراف":
                d["insiraf"] += pe.value
            elif pe.kind == "تلفيات":
                d["talafyat"] += pe.value
            elif pe.kind == "جزاء تميز":
                d["tamayoz_days"] += pe.value
    for d in agg.values():
        d["days"] = round(d["jaza"] + d["rub"] + d["insiraf"], 3)
        d["talafyat"] = round(d["talafyat"], 2)
        d["tamayoz_days"] = round(d["tamayoz_days"], 3)
    return sorted(agg.values(), key=lambda x: _s(x["code"]))


def tamayoz_link_penalties(year, month, user=""):
    """(عدد اتحدّث، أكواد عليها جزاء تميز مش موجودة في تميز الشهر)."""
    from . import paylink
    r = paylink.link_penalties(year, month, True, user); return r[2], r[3]


def payroll_link_penalties(year, month, user=""):
    """(عدد جزاءات، عدد تلفيات، أكواد عليها جزاءات مش موجودة في المرتب)."""
    from . import paylink
    r = paylink.link_penalties(year, month, False, user); return r[0], r[1], r[3]


# ---- استيراد/تصدير Excel لتابات الجزاءات (بنفس شكل ملف الجزاءات)
PENALTY_SHEET = {
    "جزاء":    {"title": "الجزاءات", "value": "الجزاء",   "reason": True,  "date": True},
    "ربع يوم": {"title": "ربع يوم",  "value": "الاجمالي", "reason": False, "date": False},
    "انصراف":  {"title": "الانصراف", "value": "الاجمالي", "reason": False, "date": False},
    "تلفيات":  {"title": "تلفيات",   "value": "القيمة",   "reason": True,  "date": True},
    "جزاء تميز": {"title": "جزاء التميز", "value": "عدد أيام الجزاء", "reason": True, "date": True},
}


def _penalty_headers(kind):
    m = PENALTY_SHEET[kind]
    h = ["كود", "اسم الموظف", "القسم"]
    if m["reason"]: h += ["سبب الجزاء"]
    if m["date"]:   h += ["تاريخ الجزاء"]
    h += [m["value"]]
    if m["reason"]: h += ["موقع الجزاء"]
    return h


def _xlsx_head(ws, head):
    from openpyxl.styles import Font, PatternFill, Alignment
    ws.sheet_view.rightToLeft = True
    ws.append(head)
    hf = Font(bold=True, color="FFFFFF"); fill = PatternFill("solid", fgColor="7A1026")
    for c in ws[1]:
        c.font = hf; c.fill = fill; c.alignment = Alignment(horizontal="center")
    ws.column_dimensions["B"].width = 26; ws.column_dimensions["C"].width = 18


def penalty_export(kind, year, month, path, factory="all"):
    """تصدير تسجيلات نوع جزاء في الدورة لملف Excel."""
    import openpyxl
    m = PENALTY_SHEET[kind]
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = m["title"]
    _xlsx_head(ws, _penalty_headers(kind))
    rows = penalty_rows(kind, year, month, "", factory)
    for r in rows:
        line = [r["code"], r["name"], r["dept"]]
        if m["reason"]: line += [r["reason"]]
        if m["date"]:   line += [f"{r['date']:%d/%m/%Y}" if hasattr(r["date"], "year") else str(r["date"])]
        line += [r["value"]]
        if m["reason"]: line += [r["location"]]
        ws.append(line)
    wb.save(path); return len(rows)


def penalty_template(kind, path, factory="all"):
    """قالب استيراد فاضي: كود+اسم+قسم لكل النشطين وأعمدة القيمة/السبب فاضية."""
    import openpyxl
    m = PENALTY_SHEET[kind]
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = m["title"]
    head = _penalty_headers(kind); _xlsx_head(ws, head)
    n = 0
    with db.session() as s:
        q = select(Employee).where(Employee.status != "suspended_final")
        if factory and factory != "all":
            q = q.where(Employee.factory == factory)
        for e in s.scalars(q.order_by(Employee.code)).all():
            ws.append([e.code, e.name, e.form_emp or ""] + [""] * (len(head) - 3)); n += 1
    wb.save(path); return n


def penalty_import(kind, year, month, path, user=""):
    """استيراد تسجيلات جزاء من Excel (مطابقة بالكود). القيمة الفاضية/صفر بتتساب.
    لو مفيش تاريخ → آخر يوم في الدورة. نفس السطر المتسجّل قبل كده بيتساب (الملف لو اترفع مرتين مايتخصمش مرتين).
    يرجّع (عدد مضاف، أكواد مش موجودة، متكرر اتساب، تاريخ بره الدورة أو غلط)."""
    import openpyxl, datetime as _dt
    from .models import PenaltyEntry
    m = PENALTY_SHEET[kind]
    cycle_start, cycle_end = cycle_bounds(year, month)
    wb = openpyxl.load_workbook(path, data_only=True, read_only=True)
    ws = wb.active
    hdr = [_s(h).strip() for h in next(ws.iter_rows(min_row=1, max_row=1, values_only=True))]

    def ci(*names):
        for i, h in enumerate(hdr):
            if h in names:
                return i
        return -1

    ci_code = ci("كود", "الكود", "الكـــود")
    ci_val = ci(m["value"], "الجزاء", "الاجمالي", "الإجمالي", "القيمة", "القيمه")
    ci_reason = ci("سبب الجزاء", "السبب")
    ci_date = ci("تاريخ الجزاء", "التاريخ", "تاريخ")
    ci_loc = ci("موقع الجزاء", "الموقع")
    added = dup = 0; bad = []
    missing = set()
    if ci_code < 0 or ci_val < 0: raise ValueError(f"الملف ناقصه عمود «{'كود' if ci_code < 0 else m['value']}» — استخدم القالب")
    with db.session() as s:
        have = {(p.employee_id, p.date, round(p.value, 3), p.reason or "") for p in s.scalars(select(PenaltyEntry).where(PenaltyEntry.kind == kind, PenaltyEntry.date >= cycle_start, PenaltyEntry.date <= cycle_end))}
        emp_by_code = {_s(c): i for c, i in s.execute(select(Employee.code, Employee.id)).all()}
        for r in ws.iter_rows(min_row=2, values_only=True):
            if ci_code < 0 or ci_code >= len(r):
                continue
            code = _s(r[ci_code]).replace(".0", "").strip()
            if not code:
                continue
            eid = emp_by_code.get(code)
            if not eid:
                missing.add(code); continue
            val = 0.0
            if 0 <= ci_val < len(r):
                try:
                    val = float(r[ci_val]) if r[ci_val] not in (None, "", "nodata") else 0.0
                except (ValueError, TypeError):
                    val = 0.0
            if not val:
                continue
            d = cycle_end
            if 0 <= ci_date < len(r) and r[ci_date]:
                d = _d(r[ci_date])
                if d is None or not cycle_start <= d <= cycle_end: bad.append(f"{code}: {_s(r[ci_date])[:10]}"); continue
            reason = _s(r[ci_reason]) if 0 <= ci_reason < len(r) else ""
            loc = _s(r[ci_loc]) if 0 <= ci_loc < len(r) else ""
            if (eid, d, round(val, 3), reason) in have: dup += 1; continue
            s.add(PenaltyEntry(employee_id=eid, kind=kind, date=d, value=val,
                               reason=reason, location=loc, created_by=user or ""))
            added += 1
        s.commit()
    wb.close()
    log_action("استيراد جزاءات", kind, f"{month}/{year} — {added} تسجيل", user=user or None)
    return added, sorted(missing), dup, bad


def penalty_aggregate_export(year, month, path, factory="all"):
    """تصدير مجمع الجزاءات (جزاء/ربع/انصراف/الإجمالي أيام/تلفيات) لملف Excel."""
    import openpyxl
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = "مجمع الجزاءات"
    _xlsx_head(ws, ["كود", "اسم الموظف", "القسم", "جزاء", "ربع يوم", "انصراف", "الإجمالي (أيام)", "تلفيات (جنيه)"])
    agg = penalty_aggregate(year, month, "", factory)
    for r in agg:
        ws.append([r["code"], r["name"], r["dept"], r["jaza"], r["rub"], r["insiraf"], r["days"], r["talafyat"]])
    wb.save(path); return len(agg)


def payroll_deductions_template(year, month, path, factory=None):
    """قالب Excel مخصّص لخصومات المرتب: كود + اسم + قسم + (سلفيات/تلفيات/أخرى/الجزاء الإداري) فاضية.
    يُستورد بـ payroll_import (بيطابق بالعنوان ويحدّث الموجود بس)."""
    import openpyxl
    from openpyxl.styles import Font, PatternFill, Alignment
    from .models import PayrollEntry
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = f"خصومات {month}-{year}"
    ws.sheet_view.rightToLeft = True
    head = ["كود", "اسم الموظف", "القسم"] + [lbl for _k, lbl in DEDUCTION_IMPORT]
    ws.append(head)
    hf = Font(bold=True, color="FFFFFF"); fill = PatternFill("solid", fgColor="7A1026")
    for c in ws[1]:
        c.font = hf; c.fill = fill; c.alignment = Alignment(horizontal="center")
    n = 0
    with db.session() as s:
        stmt = select(PayrollEntry, Employee).join(Employee, PayrollEntry.employee_id == Employee.id).where(
            PayrollEntry.year == year, PayrollEntry.month == month)
        if factory and factory != "all":
            stmt = stmt.where(Employee.factory == factory)
        stmt = stmt.order_by(Employee.code)
        for _pe, e in s.execute(stmt).all():
            ws.append([e.code, e.name, e.form_emp, "", "", "", ""]); n += 1
    ws.column_dimensions["B"].width = 26
    ws.column_dimensions["C"].width = 18
    wb.save(path)
    return n


def payroll_import(year, month, path):
    """تحديث جزئي من Excel للمرتب الشهري.
    - يطابق الصف بالكود.
    - يحدّث بس الخلايا اللي فيها قيمة؛ الخلية الفاضية تتساب زي ما هي (ما تتغيّرش).
    - الصفر (0) قيمة مقصودة فتتكتب.
    يرجّع: (عدد الموظفين المتحدّثين، عدد الخلايا المتغيّرة، أكواد مش موجودة)."""
    import openpyxl
    from .models import PayrollEntry
    from .paylink import ins_base
    colmap = _payroll_import_colmap()
    wb = openpyxl.load_workbook(path, read_only=True, data_only=True)
    ws = wb.active
    rows = list(ws.iter_rows(values_only=True))
    if not rows:
        return (0, 0, [])
    header = [_s(h) for h in rows[0]]
    code_idx = None
    for i, h in enumerate(header):
        if _payroll_hnorm(h) in ("كود", "كودالموظف", "code"):
            code_idx = i; break
    if code_idx is None:
        raise ValueError("مفيش عمود «كود» في الملف")
    col_keys = {}
    for i, h in enumerate(header):
        if i == code_idx:
            continue
        key = colmap.get(_payroll_hnorm(h))
        if key:
            col_keys[i] = key
    if not col_keys:
        raise ValueError("مفيش أعمدة معروفة للتحديث (زي: تامينات/شامل/تلفيات/أخرى...)")
    emp_updated = set(); cells = 0; missing = []
    with db.session() as s:
        pairs = s.execute(select(PayrollEntry, Employee).join(
            Employee, PayrollEntry.employee_id == Employee.id).where(
            PayrollEntry.year == year, PayrollEntry.month == month)).all()
        by_code = {}
        for pe, e in pairs:
            by_code[_s(e.code)] = pe
        for r in rows[1:]:
            if code_idx >= len(r) or r[code_idx] in (None, ""):
                continue
            code = _s(r[code_idx])
            if code.endswith(".0"):
                code = code[:-2]
            pe = by_code.get(code)
            if not pe:
                missing.append(code); continue
            for i, key in col_keys.items():
                if i >= len(r):
                    continue
                val = r[i]
                if val is None or (isinstance(val, str) and val.strip() == ""):
                    continue      # فاضي = ما يتغيّرش
                if key in ("note", "pay_method"):
                    setattr(pe, key, str(val))
                else:
                    try:
                        setattr(pe, key, float(val))
                    except (ValueError, TypeError):
                        continue
                    if key == "taminat": ins_base(s, pe, float(val))
                cells += 1; emp_updated.add(code)
        s.commit()
    return (len(emp_updated), cells, missing)


def payroll_set_left(entry_ids, left=True):
    """نقل صفوف مرتب للمحذوفين احتياطي (left=True) أو رجوعهم للنشطين (left=False)."""
    from .models import PayrollEntry
    n = 0
    with db.session() as s:
        for eid in entry_ids:
            pe = s.get(PayrollEntry, eid)
            if pe:
                pe.left_work = bool(left); n += 1
        s.commit()
    return n


def payroll_sync_tasqeen(year, month):
    """ربط بالتسكين: أي موظف اتوقف/اتشال من التسكين (suspended_final) يتنقل للمحذوفين في المرتب."""
    from .models import PayrollEntry
    moved = 0
    with db.session() as s:
        pairs = s.execute(select(PayrollEntry, Employee).join(
            Employee, PayrollEntry.employee_id == Employee.id).where(
            PayrollEntry.year == year, PayrollEntry.month == month,
            PayrollEntry.left_work == False)).all()               # noqa: E712
        for pe, e in pairs:
            if e.status == "suspended_final":
                pe.left_work = True; moved += 1
        s.commit()
    return moved


# ============================================================ نسخة الصرف: بنك / خزينة المصنع
def _is_treasury(pay_method):
    m = pay_method or ""
    return ("خزين" in m) or ("مصنع" in m) or ("كاش" in m) or ("نقد" in m)


def payroll_disbursement_lists(year, month, factory="all"):
    """تقسيم الصرف: (قائمة البنك، قائمة خزينة المصنع).
    النشطين بس (المحذوفين مستثنين)، والصافي > 0، مرتّبين بالكود.
    كل صف: {id, code, name, dept, net, pay_method}."""
    rows = payroll_rows(year, month, "", factory, view="active")
    bank, treasury = [], []
    for r in rows:
        net = r.get("net", 0) or 0
        if net <= 0:
            continue
        rec = {"id": r["id"], "code": r["code"], "name": r["name"], "dept": r.get("dept", ""),
               "net": net, "pay_method": r.get("pay_method", "بنك")}
        (treasury if _is_treasury(r.get("pay_method")) else bank).append(rec)
    bank.sort(key=lambda x: str(x["code"]))
    treasury.sort(key=lambda x: str(x["code"]))
    return bank, treasury


def payroll_bank_share_xlsx(year, month, path, factory="all"):
    """شير البنك: كود | الصافى | الاسم (اللي بيتصرفوا بنك، صافي>0). يرجّع (عدد، إجمالي)."""
    import openpyxl
    from openpyxl.styles import Font, PatternFill, Alignment
    bank, _tre = payroll_disbursement_lists(year, month, factory)
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = "شير البنك"
    ws.sheet_view.rightToLeft = True
    ws.append(["كود", "الصافى", "الاسم"])
    for c in ws[1]:
        c.font = Font(bold=True, color="FFFFFF"); c.fill = PatternFill("solid", fgColor="1F6F43")
        c.alignment = Alignment(horizontal="center")
    tot = 0.0
    for r in bank:
        ws.append([r["code"], round(r["net"], 2), r["name"]]); tot += r["net"]
    ws.column_dimensions["A"].width = 12; ws.column_dimensions["B"].width = 14; ws.column_dimensions["C"].width = 30
    wb.save(path)
    return len(bank), tot


_MONTH_AR = ["", "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"]


def _fill_treasury_ws(ws, header_title, tre):
    """يملا شيت كشف خزينة المصنع (جاهز للطباعة) في ورقة موجودة. يرجّع الإجمالي."""
    from openpyxl.styles import Font, PatternFill, Alignment, Border, Side
    from openpyxl.worksheet.properties import PageSetupProperties
    from .tafqeet import tafqeet
    ws.sheet_view.rightToLeft = True
    bold = Font(bold=True)
    ws.merge_cells("A1:F1"); ws["A1"] = _company_name()
    ws["A1"].font = Font(bold=True, size=14); ws["A1"].alignment = Alignment(horizontal="center")
    ws.merge_cells("A2:F2"); ws["A2"] = header_title
    ws["A2"].font = Font(bold=True, size=12); ws["A2"].alignment = Alignment(horizontal="center")
    ws.append([])
    ws.append(["العدد", "كود", "الاسم", "القسم", "المبلغ", "التوقيع"])
    hdr = ws.max_row
    for c in ws[hdr]:
        c.font = Font(bold=True, color="FFFFFF"); c.fill = PatternFill("solid", fgColor="7A1026")
        c.alignment = Alignment(horizontal="center")
    thin = Border(*[Side(style="thin", color="C9CED6")] * 4)
    tot = 0.0
    for i, r in enumerate(tre, 1):
        ws.append([i, r["code"], r["name"], r["dept"], round(r["net"], 2), ""])
        tot += r["net"]
        for c in ws[ws.max_row]:
            c.border = thin
    ws.append(["الاجمالى", "", "", "", round(tot, 2), ""])
    for c in ws[ws.max_row]:
        c.font = bold; c.fill = PatternFill("solid", fgColor="D9D9D9"); c.alignment = Alignment(horizontal="center")
    ws.append(["", "", "", tafqeet(tot), "", ""])
    ws[ws.max_row][3].alignment = Alignment(horizontal="center")
    ws.append([]); ws.append([])
    sig1 = ws.max_row + 1
    ws.append(["مسئول الاستحقاقات", "", "", "المراجعة", "", ""])
    ws.append([]); ws.append([])
    sig2 = ws.max_row + 1
    ws.append(["مدير شئون العاملين", "", "", "نائب المدير العام والعضو المنتدب", "", ""])
    for rr in (sig1, sig2):   # ادمج خانات التوقيع (A:C يمين، D:F شمال) عشان الأسماء تظهر كاملة
        ws.merge_cells(f"A{rr}:C{rr}"); ws.merge_cells(f"D{rr}:F{rr}")
        ws[f"A{rr}"].font = bold; ws[f"A{rr}"].alignment = Alignment(horizontal="center")
        ws[f"D{rr}"].font = bold; ws[f"D{rr}"].alignment = Alignment(horizontal="center")
    for col, w in zip("ABCDEF", [7, 12, 28, 24, 13, 16]):
        ws.column_dimensions[col].width = w
    # إعداد الطباعة: كل الأعمدة في صفحة واحدة عرضًا (التوقيع ما يطلعش لوحده)، عمودي، متوسّط
    ws.page_setup.orientation = "portrait"
    ws.page_setup.fitToWidth = 1; ws.page_setup.fitToHeight = 0
    ws.sheet_properties.pageSetUpPr = PageSetupProperties(fitToPage=True)
    ws.print_options.horizontalCentered = True
    ws.page_margins.left = ws.page_margins.right = 0.3
    ws.page_margins.top = ws.page_margins.bottom = 0.5
    return tot


def _write_treasury_sheet(path, sheet_title, header_title, tre):
    """كشف خزينة المصنع كملف مستقل جاهز للطباعة. يرجّع (عدد، إجمالي)."""
    import openpyxl
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = sheet_title
    tot = _fill_treasury_ws(ws, header_title, tre)
    wb.save(path)
    return len(tre), tot


def _fill_bank_share_ws(ws, bank):
    """يملا شيت شير البنك (كود/الصافى/الاسم) في ورقة موجودة. يرجّع الإجمالي."""
    from openpyxl.styles import Font, PatternFill, Alignment
    ws.sheet_view.rightToLeft = True
    ws.append(["كود", "الصافى", "الاسم"])
    for c in ws[1]:
        c.font = Font(bold=True, color="FFFFFF"); c.fill = PatternFill("solid", fgColor="1F6F43")
        c.alignment = Alignment(horizontal="center")
    tot = 0.0
    for r in bank:
        ws.append([r["code"], round(r["net"], 2), r["name"]]); tot += r["net"]
    ws.column_dimensions["A"].width = 12; ws.column_dimensions["B"].width = 14; ws.column_dimensions["C"].width = 30
    return tot


def _fill_data_ws(ws, rows, cols):
    """يملا شيت بيانات كامل (أعمدة cols=[(key,label)]) في ورقة موجودة، بإعداد طباعة landscape مقروء."""
    from openpyxl.styles import Font, PatternFill, Alignment
    from openpyxl.worksheet.properties import PageSetupProperties
    ws.sheet_view.rightToLeft = True
    ws.append([l for _k, l in cols])
    for c in ws[1]:
        c.font = Font(bold=True, color="FFFFFF"); c.fill = PatternFill("solid", fgColor="7A1026")
        c.alignment = Alignment(horizontal="center")
    for r in rows:
        ws.append([r.get(k, "") for k, _l in cols])
    ws.column_dimensions["B"].width = 26; ws.column_dimensions["C"].width = 18
    ws.freeze_panes = "A2"
    ws.page_setup.orientation = "landscape"
    ws.page_setup.fitToWidth = 1; ws.page_setup.fitToHeight = 0
    ws.sheet_properties.pageSetUpPr = PageSetupProperties(fitToPage=True)
    ws.page_margins.left = ws.page_margins.right = 0.2


def payroll_treasury_xlsx(year, month, path, factory="all"):
    """كشف خزينة المصنع (المرتب) جاهز للطباعة. يرجّع (عدد، إجمالي)."""
    _bank, tre = payroll_disbursement_lists(year, month, factory)
    return _write_treasury_sheet(path, "كشف خزينة المصنع",
                                 f"كشف خزينة المصنع — المرتب — {_MONTH_AR[month]} {year}", tre)


PAYROLL_FULL_COLS = [
    ("pay_method", "الصرف"), ("code", "كود"), ("name", "اسم الموظف"), ("dept", "القسم"), ("hire", "تاريخ التعيين"),
    ("taminat", "تامينات"), ("shamel", "شامل"), ("adaa", "الأداء"), ("arbah", "الأرباح"),
    ("gross_net_ins", "اجمالي شامل−تأمين"), ("company_ins", "الشركة"), ("ins_emp", "العاملين"),
    ("tax", "الضريبة"), ("zamala", "زمالة"), ("prev_period", "مدة سابقة"),
    ("talafyat", "تلفيات"), ("other", "أخرى"), ("salafyat", "سلفيات"),
    ("absence", "الغياب"), ("sick", "المرضى+الإصابة"), ("admin", "الإداري+بدون أجر+التأخير"),
    ("total_ded", "جملة المستقطع"), ("net", "الصافي"),
    ("days_absence", "أيام الغياب"), ("days_sick", "أيام المرضى"), ("days_injury", "أيام الإصابة"),
    ("no_pay", "بدون أجر"), ("delays", "التأخيرات"), ("clinic", "العيادة"), ("admin_penalty", "الجزاء الإداري"),
]


def _method_txt(r):
    return "مصنع" if _is_treasury(r.get("pay_method")) else "بنك"


def payroll_full_xlsx(year, month, path, factory="all"):
    """النسخة الكاملة للمرتب بكل الشيتات زي ملفك:
    نسخة كاملة / نسخة صرف كاملة / البنك / شير البنك / خزينة المصنع / كشف خزينة المصنع. يرجّع عدد الصفوف."""
    import openpyxl
    all_rows = payroll_rows(year, month, "", factory, view="all")       # النسخة الكاملة = الكل (بالمحذوفين)
    pay_rows = payroll_rows(year, month, "", factory, view="active")    # نسخة صرف كاملة = بعد شيل المحذوفين
    for r in all_rows + pay_rows:
        r["pay_method"] = _method_txt(r)
    bank = [r for r in pay_rows if r["pay_method"] == "بنك"]
    fac = [r for r in pay_rows if r["pay_method"] == "مصنع"]
    bank_pay = sorted([r for r in bank if (r.get("net", 0) or 0) > 0], key=lambda x: str(x["code"]))
    fac_pay = sorted([r for r in fac if (r.get("net", 0) or 0) > 0], key=lambda x: str(x["code"]))
    wb = openpyxl.Workbook()
    ws0 = wb.active; ws0.title = "نسخة كاملة"; _fill_data_ws(ws0, all_rows, PAYROLL_FULL_COLS)
    _fill_data_ws(wb.create_sheet("نسخة صرف كاملة"), pay_rows, PAYROLL_FULL_COLS)
    _fill_data_ws(wb.create_sheet("البنك"), bank, PAYROLL_FULL_COLS)
    _fill_bank_share_ws(wb.create_sheet("شير البنك"), bank_pay)
    _fill_data_ws(wb.create_sheet("خزينة المصنع"), fac, PAYROLL_FULL_COLS)
    _fill_treasury_ws(wb.create_sheet("كشف خزينة المصنع"),
                      f"كشف خزينة المصنع — المرتب — {_MONTH_AR[month]} {year}", fac_pay)
    wb.save(path)
    return len(all_rows)


def payroll_set_paymethod(entry_ids, method, year=None, month=None):
    """تحديد طريقة الصرف (بنك/خزينة) لصفوف محدّدة — ويحفظها ثابتة على الموظف."""
    from .models import PayrollEntry
    method = "مصنع" if _is_treasury(method) else "بنك"
    n = 0
    with db.session() as s:
        for eid in entry_ids:
            pe = s.get(PayrollEntry, eid)
            if not pe:
                continue
            pe.pay_method = method
            e = s.get(Employee, pe.employee_id)
            if e:
                e.pay_method = method
            n += 1
        s.commit()
    return n


# ====================================================================== التميز الشهري (نسخة مصغّرة من المرتب)
TAMAYOZ_INPUTS = [("shamel", "الشامل"), ("tamayoz_fixed", "تميز 300+200"),
                  ("tamayoz_prev", "إجمالي تميز سابق"), ("tax", "الضريبة"), ("penalty_days", "أيام الجزاء")]

TAMAYOZ_CFG = {
    "month_days": 30,      # القسمة على 30 في مبلغ الجزاء (أيام × الشامل ÷ أيام الشهر)
    "tax_rate": 10.0,      # نسبة ضريبة التميز % (الضريبة = العلاوة × النسبة) — للحساب الجماعي
}


def tamayoz_config():
    from .models import Setting
    with db.session() as s:
        st = s.get(Setting, "tamayoz_cfg")
        if st and st.value:
            try:
                return {**TAMAYOZ_CFG, **_json_tax.loads(st.value)}
            except Exception:
                pass
    return dict(TAMAYOZ_CFG)


def set_tamayoz_config(cfg):
    from .models import Setting
    with db.session() as s:
        s.merge(Setting(key="tamayoz_cfg", value=_json_tax.dumps(cfg, ensure_ascii=False)))
        s.commit()


def _tz_compute(te, md=30):
    """معادلات التميز: العلاوة = ثابت+سابق؛ مبلغ الجزاء = أيام × الشامل ÷ أيام الشهر؛ الصافي = (العلاوة−الضريبة)−الجزاء."""
    allowance = (te.tamayoz_fixed or 0) + (te.tamayoz_prev or 0)
    pen = round((te.penalty_days or 0) * (te.shamel or 0) / (md or 30), 2)
    net = round((allowance - (te.tax or 0)) - pen, 2)
    return {"allowance": round(allowance, 2), "penalty_amount": pen, "net": net}


def tamayoz_apply_tax(year, month, factory="all", ids=None):
    """حساب الضريبة جماعيًا = العلاوة × نسبة الضريبة% (من الإعدادات). لو ids اتبعت → على المحدَّدين بس.
    بيكتب في عمود الضريبة (اللي يقدر يعدّله يدوي بعد كده). يرجّع عدد اللي اتحسبت."""
    from .models import TamayozEntry
    rate = (tamayoz_config().get("tax_rate", 0) or 0) / 100.0
    n = 0
    with db.session() as s:
        q = select(TamayozEntry).where(TamayozEntry.year == year, TamayozEntry.month == month)
        if ids:
            q = q.where(db.many(TamayozEntry.id, list(ids)))
        for te in s.scalars(q).all():
            allowance = (te.tamayoz_fixed or 0) + (te.tamayoz_prev or 0)
            te.tax = round(allowance * rate, 2); n += 1
        s.commit()
    return n


def tamayoz_rows(year, month, q="", factory="all", view="active"):
    """صفوف التميز الشهري (إدخال + محسوب). view: active/removed/all (نفس منطق المرتب)."""
    from .models import TamayozEntry
    ql = (q or "").strip()
    md = tamayoz_config().get("month_days", 30) or 30
    with db.session() as s:
        stmt = select(TamayozEntry, Employee).join(Employee, TamayozEntry.employee_id == Employee.id).where(
            TamayozEntry.year == year, TamayozEntry.month == month)
        if view == "active":
            stmt = stmt.where(TamayozEntry.left_work == False,            # noqa: E712
                              Employee.status != "suspended_final")
        elif view == "removed":
            stmt = stmt.where(TamayozEntry.left_work == True)             # noqa: E712
        if factory and factory != "all":
            stmt = stmt.where(Employee.factory == factory)
        if ql:
            stmt = stmt.where((db.hit(ql, Employee.code)) | (db.hit(ql, Employee.name)))
        out = []
        for te, e in s.execute(stmt.order_by(Employee.code)).all():
            row = {"id": te.id, "eid": e.id, "code": e.code, "name": e.name, "dept": e.form_emp,
                   "hire": e.hire_date.strftime("%d/%m/%Y") if e.hire_date else "",
                   "pay_method": te.pay_method or "بنك", "left_work": te.left_work,
                   "shamel": te.shamel or 0, "tamayoz_fixed": te.tamayoz_fixed or 0,
                   "tamayoz_prev": te.tamayoz_prev or 0, "tax": te.tax or 0, "penalty_days": te.penalty_days or 0}
            row.update(_tz_compute(te, md))
            out.append(row)
    return out


def set_tamayoz_value(entry_id, field, value):
    from . import paylink
    paylink.set_values(True, [entry_id], field, value)


def tamayoz_ensure_month(year, month):
    """صف تميز لكل موظف نشط — بينقل الشامل من مرتب نفس الشهر، والتميز الثابت/السابق/الضريبة من آخر شهر تميز."""
    from .models import TamayozEntry, PayrollEntry
    from . import paylink as L
    from sqlalchemy import or_, and_
    with db.session() as s:
        emps = s.scalars(select(Employee).where(Employee.status != "suspended_final")).all()
        ids = [e.id for e in emps]
        have = {te.employee_id for te in s.scalars(select(TamayozEntry).where(
            TamayozEntry.year == year, TamayozEntry.month == month)).all()}
        sham = {pe.employee_id: (pe.shamel or 0) for pe in s.scalars(select(PayrollEntry).where(
            PayrollEntry.year == year, PayrollEntry.month == month)).all()}
        prior = {}
        if ids:
            for te0 in s.scalars(select(TamayozEntry).where(
                    db.many(TamayozEntry.employee_id, ids),
                    or_(TamayozEntry.year < year, and_(TamayozEntry.year == year, TamayozEntry.month < month)))
                    .order_by(TamayozEntry.year, TamayozEntry.month)).all():
                prior[te0.employee_id] = te0
        n = 0; add = L.adds(s, True); snap = L.add_get(True, year, month); olds = {}
        for e in emps:
            if e.id in have:
                continue
            pr = prior.get(e.id)
            te = TamayozEntry(employee_id=e.id, year=year, month=month,
                              shamel=sham.get(e.id, (pr.shamel if pr else 0)) or 0,
                              tamayoz_fixed=(pr.tamayoz_fixed if pr else 0) or 0,
                              tamayoz_prev=(pr.tamayoz_prev if pr else 0) or 0,
                              tax=(pr.tax if pr else 0) or 0,
                              pay_method=getattr(e, "pay_method", "بنك") or "بنك")
            if pr is not None and (pr.year, pr.month) not in olds: olds[(pr.year, pr.month)] = L.add_get(True, pr.year, pr.month)[2]
            a = add.get(e.id); v = {"tamayoz_fixed": te.tamayoz_fixed}; L.put_add(v, True, olds[(pr.year, pr.month)].get(e.id) if pr is not None else None, a); te.tamayoz_fixed = v["tamayoz_fixed"]      # الثابت منقول من الشهر اللي فات وفيه بنوده: بتتشال وينزل الجديد
            if a: snap[2][e.id] = a
            s.add(te); n += 1
        s.commit()
    if add and n: L.add_save(True, year, month, snap[0] or L._now(), snap[1] or "تجهيز الشهر", snap[2])
    return n


def tamayoz_import_penalties(path, year, month):
    """استيراد جزاء التميز: كود + «عدد أيام الجزاء» → penalty_days على صفوف الشهر المفتوح.
    يرجّع (عدد اتحدّث، أكواد مش موجودة في تميز الشهر)."""
    from .models import TamayozEntry
    rows = _rows_of(path)
    days = {}
    for d in rows:
        code = _s(_pick(d, "كود", "الكود", "الكـــود")).replace(".0", "").strip()
        if not code:
            continue
        v = _pick(d, "عدد ايام الجزاء", "عدد أيام الجزاء", "الاجمالي", "أيام الجزاء")
        try:
            v = float(v) if v not in (None, "", "nodata") else 0.0
        except (ValueError, TypeError):
            v = 0.0
        if v:
            days[code] = days.get(code, 0.0) + v
    n = 0
    missing = set()
    with db.session() as s:
        emp_by_code = {_s(c): i for c, i in s.execute(select(Employee.code, Employee.id)).all()}
        te_by_emp = {te.employee_id: te for te in s.scalars(select(TamayozEntry).where(
            TamayozEntry.year == year, TamayozEntry.month == month)).all()}
        for code, v in days.items():
            eid = emp_by_code.get(code)
            te = te_by_emp.get(eid) if eid else None
            if te is None:
                missing.add(code); continue
            te.penalty_days = v; n += 1
        s.commit()
    return n, sorted(missing)


def tamayoz_set_paymethod(entry_ids, method):
    from .models import TamayozEntry
    method = "مصنع" if _is_treasury(method) else "بنك"
    n = 0
    with db.session() as s:
        for eid in entry_ids:
            te = s.get(TamayozEntry, eid)
            if not te:
                continue
            te.pay_method = method
            e = s.get(Employee, te.employee_id)
            if e:
                e.pay_method = method
            n += 1
        s.commit()
    return n


def tamayoz_set_left(entry_ids, left=True):
    from .models import TamayozEntry
    with db.session() as s:
        for eid in entry_ids:
            te = s.get(TamayozEntry, eid)
            if te:
                te.left_work = bool(left)
        s.commit()


def _tamayoz_disb(year, month, factory="all"):
    rows = tamayoz_rows(year, month, "", factory, view="active")
    bank, tre = [], []
    for r in rows:
        net = r.get("net", 0) or 0
        if net <= 0:
            continue
        rec = {"code": r["code"], "name": r["name"], "dept": r.get("dept", ""), "net": net}
        (tre if _is_treasury(r.get("pay_method")) else bank).append(rec)
    bank.sort(key=lambda x: str(x["code"])); tre.sort(key=lambda x: str(x["code"]))
    return bank, tre


def tamayoz_bank_share_xlsx(year, month, path, factory="all"):
    """شير بنك التميز: كود | الصافى | الاسم. يرجّع (عدد، إجمالي)."""
    import openpyxl
    from openpyxl.styles import Font, PatternFill, Alignment
    bank, _t = _tamayoz_disb(year, month, factory)
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = "شير بنك التميز"
    ws.sheet_view.rightToLeft = True
    ws.append(["كود", "الصافى", "الاسم"])
    for c in ws[1]:
        c.font = Font(bold=True, color="FFFFFF"); c.fill = PatternFill("solid", fgColor="1F6F43")
        c.alignment = Alignment(horizontal="center")
    tot = 0.0
    for r in bank:
        ws.append([r["code"], round(r["net"], 2), r["name"]]); tot += r["net"]
    ws.column_dimensions["A"].width = 12; ws.column_dimensions["B"].width = 14; ws.column_dimensions["C"].width = 30
    wb.save(path)
    return len(bank), tot


def tamayoz_treasury_xlsx(year, month, path, factory="all"):
    """كشف خزينة مصنع التميز جاهز للطباعة. يرجّع (عدد، إجمالي)."""
    _b, tre = _tamayoz_disb(year, month, factory)
    return _write_treasury_sheet(path, "كشف خزينة مصنع التميز",
                                 f"كشف خزينة المصنع — التميز — {_MONTH_AR[month]} {year}", tre)


TAMAYOZ_FULL_COLS = [
    ("pay_method", "الصرف"), ("code", "كود"), ("name", "اسم الموظف"), ("dept", "القسم"), ("hire", "تاريخ التعيين"),
    ("allowance", "العلاوة"), ("tax", "الضريبة"), ("net", "الصافي"),
    ("tamayoz_fixed", "تميز 300+200"), ("shamel", "الشامل"),
    ("penalty_days", "عدد أيام الجزاء"), ("penalty_amount", "مبلغ الجزاء"), ("tamayoz_prev", "إجمالي تميز سابق"),
]


def tamayoz_full_xlsx(year, month, path, factory="all"):
    """النسخة الكاملة للتميز بكل الشيتات زي ملفك:
    نسخة كاملة / نسخة صرف كاملة / البنك / شير البنك / خزينة المصنع / كشف خزينة المصنع. يرجّع عدد الصفوف."""
    import openpyxl
    all_rows = tamayoz_rows(year, month, "", factory, view="all")       # النسخة الكاملة = الكل (بالمحذوفين)
    pay_rows = tamayoz_rows(year, month, "", factory, view="active")    # نسخة صرف كاملة = بعد شيل المحذوفين
    for r in all_rows + pay_rows:
        r["pay_method"] = _method_txt(r)
    bank = [r for r in pay_rows if r["pay_method"] == "بنك"]
    fac = [r for r in pay_rows if r["pay_method"] == "مصنع"]
    bank_pay = sorted([r for r in bank if (r.get("net", 0) or 0) > 0], key=lambda x: str(x["code"]))
    fac_pay = sorted([r for r in fac if (r.get("net", 0) or 0) > 0], key=lambda x: str(x["code"]))
    wb = openpyxl.Workbook()
    ws0 = wb.active; ws0.title = "نسخة كاملة"; _fill_data_ws(ws0, all_rows, TAMAYOZ_FULL_COLS)
    _fill_data_ws(wb.create_sheet("نسخة صرف كاملة"), pay_rows, TAMAYOZ_FULL_COLS)
    _fill_data_ws(wb.create_sheet("البنك"), bank, TAMAYOZ_FULL_COLS)
    _fill_bank_share_ws(wb.create_sheet("شير البنك"), bank_pay)
    _fill_data_ws(wb.create_sheet("خزينة المصنع"), fac, TAMAYOZ_FULL_COLS)
    _fill_treasury_ws(wb.create_sheet("كشف خزينة المصنع"),
                      f"كشف خزينة المصنع — التميز — {_MONTH_AR[month]} {year}", fac_pay)
    wb.save(path)
    return len(all_rows)


def tamayoz_export(year, month, path, factory="all"):
    """تصدير كشف التميز الكامل (بنفس أعمدة ملفك): كود/اسم/قسم/العلاوة/الضريبة/الصافي/تميز300+200/الشامل/أيام الجزاء/مبلغ الجزاء/تميز سابق."""
    import openpyxl
    from openpyxl.styles import Font, PatternFill, Alignment
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = f"تميز {month}-{year}"
    ws.sheet_view.rightToLeft = True
    head = ["كود", "اسم الموظف", "القسم", "تاريخ التعيين", "العلاوة", "الضريبة", "الصافي",
            "تميز 300+200", "الشامل", "عدد أيام الجزاء", "مبلغ الجزاء", "إجمالي تميز سابق", "الصرف"]
    ws.append(head)
    for c in ws[1]:
        c.font = Font(bold=True, color="FFFFFF"); c.fill = PatternFill("solid", fgColor="7A1026")
        c.alignment = Alignment(horizontal="center")
    rows = tamayoz_rows(year, month, "", factory, view="active")
    for r in rows:
        ws.append([r["code"], r["name"], r["dept"], r["hire"], r["allowance"], r["tax"], r["net"],
                   r["tamayoz_fixed"], r["shamel"], r["penalty_days"], r["penalty_amount"],
                   r["tamayoz_prev"], "مصنع" if _is_treasury(r["pay_method"]) else "بنك"])
    ws.column_dimensions["B"].width = 26; ws.column_dimensions["C"].width = 18
    wb.save(path)
    return len(rows)


def tamayoz_import(path, year, month):
    """استيراد بيانات التميز من Excel (مطابقة بالكود، تحديث الموجود):
    يقرأ تميز 300+200 / إجمالي تميز سابق / الضريبة / الشامل لو موجودين بالعناوين. يرجّع (عدد، مفقود)."""
    from .models import TamayozEntry
    rows = _rows_of(path)
    n = 0
    missing = set()
    with db.session() as s:
        emp_by_code = {_s(c): i for c, i in s.execute(select(Employee.code, Employee.id)).all()}
        te_by_emp = {te.employee_id: te for te in s.scalars(select(TamayozEntry).where(
            TamayozEntry.year == year, TamayozEntry.month == month)).all()}
        for d in rows:
            code = _s(_pick(d, "كود", "الكود", "الكـــود")).replace(".0", "").strip()
            if not code:
                continue
            eid = emp_by_code.get(code)
            te = te_by_emp.get(eid) if eid else None
            if te is None:
                missing.add(code); continue
            fx = _pick(d, "تميز 300+200", "تميز 300ج + 200ج", "تميز 300ج + 200ج ")
            pv = _pick(d, "إجمالي تميز سابق", "اجمالى تميز 2024 بدون 300ج", "اجمالى تميز 2024 بدون 300ج ", "تميز سابق")
            tx = _pick(d, "الضريبة", "الضريبه")
            sh = _pick(d, "الشامل", "الشامل ")
            if fx is not None: te.tamayoz_fixed = _f(fx)
            if pv is not None: te.tamayoz_prev = _f(pv)
            if tx is not None: te.tax = _f(tx)
            if sh is not None: te.shamel = _f(sh)
            n += 1
        s.commit()
    return n, sorted(missing)


def payroll_import_paymethod(path, year=None, month=None):
    """استيراد طريقة الصرف من لون خانة الكود — زي ماكرو FillKind بالظبط:
    أي لون في خانة الكود = بنك، بدون لون = مصنع.
    بيقرا من شيت «نسخة صرف كاملة» (نسخة طبق الأصل من النسخة الكاملة) لو موجود، وإلا «نسخه كامله».
    لو مفيش الشيتات دي، يرجع لعضوية شيتات «بنك»/«خزينة المصنع».
    يحفظها ثابتة على الموظف، ويحدّث صفوف الشهر المفتوح لو اتبعت.
    يرجّع (عدد بنك، عدد مصنع، أكواد مش موجودة، اسم الشيت المستخدم)."""
    import openpyxl
    from .models import PayrollEntry
    wb = openpyxl.load_workbook(path, data_only=True)   # مش read_only عشان الألوان
    names = {_payroll_hnorm(n): n for n in wb.sheetnames}

    def _find(*keys):
        for k in keys:
            nm = names.get(_payroll_hnorm(k))
            if nm:
                return nm
        return None

    def _has_fill(cell):
        f = cell.fill
        return bool(f and f.patternType and f.patternType != "none")

    def _code(v):
        c = _s(v)
        return c[:-2] if c.endswith(".0") else c

    by_method = {}
    used = None
    # نقرا من النسخة الكاملة الأول (ده اللي المستخدم بيشتغل عليه ويلوّنه)، وإلا نسخة صرف كاملة
    color_sheet = _find("نسخه كامله", "نسخة كاملة", "نسخة صرف كاملة", "نسخه صرف كامله")
    if color_sheet:
        used = color_sheet
        for row in wb[color_sheet].iter_rows(min_row=2):
            cell = row[0]
            if cell.value is None:
                continue
            code = _code(cell.value)
            if code.isdigit():
                by_method[code] = "بنك" if _has_fill(cell) else "مصنع"
    if not by_method:   # fallback: عضوية شيتات بنك/خزينة
        for k, m in (("بنك", "بنك"), ("البنك", "بنك"), ("خزينة المصنع", "مصنع")):
            nm = names.get(_payroll_hnorm(k))
            if not nm:
                continue
            for row in wb[nm].iter_rows(min_row=2, max_col=1, values_only=True):
                code = _code(row[0])
                if code.isdigit():
                    by_method[code] = m
            used = "شيتات بنك/خزينة"
    wb.close()
    if not by_method:
        raise ValueError("مفيش شيت «نسخة صرف كاملة» ولا «نسخه كامله» ولا شيتات بنك/خزينة في الملف")
    nb = nt = 0
    missing = []
    with db.session() as s:
        emap = {_s(e.code): e for e in s.scalars(select(Employee)).all()}
        for code, method in by_method.items():
            e = emap.get(code)
            if not e:
                missing.append(code); continue
            e.pay_method = method
            if method == "بنك":
                nb += 1
            else:
                nt += 1
        if year and month:
            pairs = s.execute(select(PayrollEntry, Employee).join(
                Employee, PayrollEntry.employee_id == Employee.id).where(
                PayrollEntry.year == year, PayrollEntry.month == month)).all()
            for pe, e in pairs:
                pe.pay_method = e.pay_method or "بنك"
        s.commit()
    return nb, nt, missing, used


def auto_swipe_kind(emp_id):
    """نوع الضربة التلقائي دلوقتي (swipe_plan)."""
    with db.session() as s: sh = s.scalar(select(Employee.shift).where(Employee.id == emp_id)) or ""
    return swipe_plan(emp_id, sh)[0]


def card_miss_report(start, end, factory="all"):
    """تقرير نسيان ضرب الكارت (شاشة مستقلة، مش مربوطة بالمرتب):
    لكل يوم حضور في المدى — لو مفيش ضربة كارت حضور = نسي الحضور (اتحضر يدوي)،
    ولو مفيش ضربة انصراف = نسي الانصراف. كل واحدة خصم ربع يوم.
    بيتجاهل يوم النهاردة (لسه مكملش)."""
    from .models import EmployeeEffect, CardSwipe
    import datetime as _dt
    today = _dt.date.today()
    start_dt = _dt.datetime.combine(start, _dt.time.min)
    end_dt = _dt.datetime.combine(end + _dt.timedelta(days=1), _dt.time.max)      # خروج الليلية بيبقى اليوم اللي بعده
    gs = gate_settings(); rows = []; n = _dt.datetime.now(); nowm = n.hour * 60 + n.minute
    def work_day(sw):
        g = gs.get(sw.shift); m = sw.swipe_at.hour * 60 + sw.swipe_at.minute
        return sw.swipe_at.date() - _dt.timedelta(days=1) if _overnight(g) and m < _hhmm_to_min(g["entry_open"]) else sw.swipe_at.date()
    with db.session() as s:
        swipes = {}   # (emp_id, يوم الشغل) -> set(kinds)
        for sw in s.scalars(select(CardSwipe).where(
                CardSwipe.swipe_at >= start_dt, CardSwipe.swipe_at <= end_dt,
                CardSwipe.employee_id.isnot(None))).all():
            swipes.setdefault((sw.employee_id, work_day(sw)), set()).add(sw.kind)
        stmt = select(EmployeeEffect, Employee).join(Employee, Employee.id == EmployeeEffect.employee_id).where(
            EmployeeEffect.date >= start, EmployeeEffect.date <= end, EmployeeEffect.effect == "حضور")
        if factory and factory != "all":
            stmt = stmt.where(Employee.factory == factory)
        for l, e in s.execute(stmt.order_by(Employee.factory, Employee.code, EmployeeEffect.date)).all():
            g = gs.get(l.shift or e.shift)
            if l.date >= today or (l.date == today - _dt.timedelta(days=1) and _overnight(g) and nowm <= _hhmm_to_min(g["exit_close"])):
                continue                                        # اليوم لسه مكملش (والليلية لسه ماخرجتش)
            kinds = swipes.get((e.id, l.date), set())
            me = "حضور" not in kinds
            mx = "انصراف" not in kinds
            if not (me or mx):
                continue
            rows.append({"id": l.id, "code": e.code, "name": e.name, "factory": e.factory or "—",
                         "dept": e.form_emp, "date": l.date.strftime("%d/%m/%Y"),
                         "miss_entry": me, "miss_exit": mx,
                         "penalty": 0.25 * ((1 if me else 0) + (1 if mx else 0))})
    return rows


def card_miss_summary(start, end, factory="all"):
    """ملخص نسيان الكارت لكل موظف: عدد أيام نسيان الحضور، أيام نسيان الانصراف،
    مجموع الأرباع، وإجمالي الخصم بالأيام (الأرباع × 0.25)."""
    rows = card_miss_report(start, end, factory)
    agg = {}
    for r in rows:
        a = agg.setdefault(r["code"], {"code": r["code"], "name": r["name"], "factory": r["factory"],
                                       "dept": r["dept"], "days_entry": 0, "days_exit": 0, "quarters": 0})
        if r["miss_entry"]:
            a["days_entry"] += 1; a["quarters"] += 1
        if r["miss_exit"]:
            a["days_exit"] += 1; a["quarters"] += 1
    out = []
    for a in agg.values():
        a["penalty_days"] = round(a["quarters"] * 0.25, 2)
        out.append(a)
    out.sort(key=lambda x: (x["factory"], str(x["code"])))
    return out


def effect_rows_range(emp_id, d1, d2):
    """صفوف المؤثرات يوم بيوم من d1 لـ d2 (فترة حرة) — زي cycle_rows بس مش مقيّدة بدورة الشهر."""
    with db.session() as s:
        logs = {l.date: l for l in s.scalars(
            select(EmployeeEffect).where(EmployeeEffect.employee_id == emp_id,
                                         EmployeeEffect.date >= d1, EmployeeEffect.date <= d2)).all()}
    rows = []
    d = d1
    while d <= d2:
        l = logs.get(d)
        rows.append({"date": d, "effect": l.effect if l else "", "shift": l.shift if l else "",
                     "late": l.late_minutes if l else 0, "id": l.id if l else None})
        d += dt.timedelta(days=1)
    return rows


# ============================================================ حركات مخصّصة (يضيفها المستخدم)
# باليتة ألوان مميّزة للحركات الجديدة (نص + خلفية خفيفة) — بعيدة عن ألوان الحركات الأساسية
_EFFECT_PALETTE = [
    ("#0D9488", "#CCFBF1"), ("#CA8A04", "#FEF9C3"), ("#DB2777", "#FCE7F3"),
    ("#7C3AED", "#EDE9FE"), ("#EA580C", "#FFEDD5"), ("#0369A1", "#E0F2FE"),
    ("#65A30D", "#ECFCCB"), ("#C026D3", "#FAE8FF"), ("#B91C1C", "#FEE2E2"),
    ("#1D4ED8", "#DBEAFE"), ("#047857", "#D1FAE5"), ("#9A3412", "#FFEDD5"),
]


def custom_effects():
    """الحركات اللي أضافها المستخدم: list of {"label","color","bg"}."""
    import json
    from .services import get_setting
    raw = get_setting("custom_effects", "")
    if not raw:
        return []
    try:
        data = json.loads(raw)
    except Exception:
        return []
    out = []
    for it in data:
        lbl = (it.get("label") or "").strip()
        if lbl and lbl not in EFFECTS:
            out.append({"label": lbl, "color": it.get("color") or "#334155",
                        "bg": it.get("bg") or "#F1F5F9", "desc": (it.get("desc") or "").strip()})
    return out


def set_custom_effects(items):
    """حفظ الحركات المخصّصة. items = list of {"label", "color"(اختياري), "bg"(اختياري)}.
    البند الجديد بياخد لون من الباليتة مش مستخدم (غير مكرر)."""
    import json
    from .services import set_settings
    used_colors = {c for c, _ in []}
    clean = []
    pal_i = 0
    for it in items:
        lbl = (it.get("label") or "").strip()
        if not lbl or lbl in EFFECTS:
            continue
        color = it.get("color"); bg = it.get("bg")
        if not color or not bg:
            # دوّر على لون من الباليتة مش مستخدم في الحركات المخصّصة دي
            while pal_i < len(_EFFECT_PALETTE) and _EFFECT_PALETTE[pal_i][0] in used_colors:
                pal_i += 1
            color, bg = _EFFECT_PALETTE[pal_i % len(_EFFECT_PALETTE)]
            pal_i += 1
        used_colors.add(color)
        clean.append({"label": lbl, "color": color, "bg": bg, "desc": (it.get("desc") or "").strip()})
    set_settings({"custom_effects": json.dumps(clean, ensure_ascii=False)})


def effect_desc_custom(label):
    """وصف الحركة المخصّصة لو موجود."""
    for c in custom_effects():
        if c["label"] == label:
            return c.get("desc") or ""
    return ""


def effects_all(include_no_change=True):
    """كل الحركات: الأساسية + المخصّصة (المخصّصة قبل «لا تغيير»)."""
    base = [e for e in EFFECTS if e != "لا تغيير"]
    customs = [c["label"] for c in custom_effects()]
    out = base + customs
    if include_no_change and "لا تغيير" in EFFECTS:
        out = out + ["لا تغيير"]
    return out


# ============================================================ أرصدة الإجازات: توزيع جماعي + استحقاق قانوني
# قانون العمل المصري 12/2003 م47: الإجازة 21 يوم بعد سنة، وتزيد لـ30 يوم لمن أمضى 10 سنين خدمة أو تجاوز سن 50.
LEAVE_BASE_DAYS = 21
LEAVE_SENIOR_DAYS = 30
LEAVE_SENIORITY_YEARS = 10
LEAVE_SENIOR_AGE = 50
# تدرّج السنوي (العارضة 7 ثابتة منفصلة؛ الإجمالي = السنوي + 7)
LEAVE_ANNUAL_FIRST  = 8    # أول سنة تعيين  → إجمالي 15
LEAVE_ANNUAL_BASE   = 14   # بعد أول سنة    → إجمالي 21
LEAVE_ANNUAL_SENIOR = 23   # مستحق قانوناً (10 سنين خدمة أو سن 50) → إجمالي 30
LEAVE_CASUAL_DAYS   = 7


def annual_tier(yrs, elig):
    """السنوي المقترح حسب التدرّج: مستحق 23، أول سنة 8، غير كده 14."""
    if elig:
        return LEAVE_ANNUAL_SENIOR
    if (yrs or 0) < 1:
        return LEAVE_ANNUAL_FIRST
    return LEAVE_ANNUAL_BASE


def emp_service_years(emp, ref=None):
    """سنين الخدمة من تاريخ التعيين (بالمصنع أو القديم لو أقدم)."""
    ref = ref or dt.date.today()
    hd = emp.hire_date or getattr(emp, "hire_date_old", None)
    old = getattr(emp, "hire_date_old", None)
    if old and (not hd or old < hd):
        hd = old
    if not hd:
        return 0.0
    return round((ref - hd).days / 365.25, 1)


def leave_entitlement(emp, ref=None):
    """هل الموظف مستحق ترقية الإجازة لـ30 يوم؟ يرجّع (مستحق؟, السبب, سنين الخدمة, السن)."""
    yrs = emp_service_years(emp, ref)
    age = age_from_nid(emp.national_id, ref) or 0
    reasons = []
    if yrs >= LEAVE_SENIORITY_YEARS:
        reasons.append(f"خدمة {yrs:.0f} سنة")
    if age >= LEAVE_SENIOR_AGE:
        reasons.append(f"سن {age}")
    return (bool(reasons), " + ".join(reasons), yrs, age)


def year_balance_rows(scope="all", value="", year=None):
    """صفوف توزيع أول السنة لنطاق: رصيد السنة الجديدة لو نزل + الباقي من year + المقترح بالخدمة والسن."""
    from . import leaves
    return leaves.year_balances(employees_in_scope(scope, value, only_active=True), year or dt.date.today().year)


def apply_year_balances(emp_ids, annual=None, casual=None, mode="set", user="", year=0, carry=None):
    from . import leaves
    return leaves.apply([(i, annual, casual) for i in emp_ids], mode, user, year, carry)
