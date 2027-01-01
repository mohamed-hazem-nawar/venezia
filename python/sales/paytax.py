"""ملف ضريبة المرتبات الشهري لمنظومة الضرائب الموحدة (طلب المستخدم 1-1-2027): على الأجر التأميني بس وبنفس حسبة شيت
«تجميع بيانات الضرائب» — مالوش علاقة بالمرتبات اللي في البرنامج. (نفس Data/PayTax.cs)"""
import datetime as dt
import json
import math
from dataclasses import dataclass

from sqlalchemy import delete, func, select, update

from . import db, services as sv
from .models import Employee, EmployeeIncomeValue, PayrollEntry, PayTaxLine as P

DEF_EXEMPT, ALLOW_PCT = 1666.67, .30
MONTHS = ["", "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"]
HEAD = ["الكود", "الاسم", "الرقم القومى", "رقم الموبيل", "الوظيفة بالتامينات", "اسم الجهة", "الرقم التامينى", "تاريخ الالتحاق بالتامينات محول", "الاجر الاساسى التامينى", "البدلات", "العلاوات", "حصة العامل", "اعفاء شخصى"]
_COLS = None


def can_edit(u): return sv.has_perm(u, "settings") or sv.has_perm(u, "reports")


def _chk(u):
    if not can_edit(u): raise ValueError("مالكش صلاحية على ملف الضريبة")


def year_tax(u):
    """نفس معادلة الشيت (شرايح 2024 وما بعدها)."""
    if u <= 40000: return 0.0
    if u <= 55000: return (u - 40000) * .1
    if u <= 70000: return (u - 55000) * .15 + 1500
    if u <= 200000: return (u - 70000) * .2 + 3750
    if u <= 400000: return (u - 200000) * .225 + 29750
    if u <= 1200000: return (u - 400000) * .25 + 74750 + (15250 if u > 900000 else 10250 if u > 800000 else 6750 if u > 700000 else 4000 if u > 600000 else 0)
    return (u - 1200000) * .275 + 300000


@dataclass
class Ln:
    id: int = 0
    code: str = ""
    name: str = ""
    national_id: str = ""
    mobile: str = ""
    ins_job: str = ""
    company: str = ""
    ins_no: str = ""
    ins_date: str = ""
    base: float = 0.0
    allowances: float = 0.0
    increments: float = 0.0
    emp_share: float = 0.0
    exemption: float = 0.0
    manual: bool = False                 # مضاف بالإيد: الجلب من التسكين مابيلمسوش

    @property
    def gross(self): return self.base + self.allowances
    @property
    def year(self): return (self.gross - self.emp_share - self.exemption) * 12
    @property
    def tax(self): return year_tax(self.year) / 12
    @property
    def solid(self): return (self.gross + self.increments) * .0005
    @property
    def portal(self):
        """المتوقع على المنظومة: الوعاء السنوي بينزل لأقرب 10 جنيه."""
        return year_tax(math.floor(max(0.0, self.year) / 10 + 1e-9) * 10) / 12


F = [f for f in Ln.__dataclass_fields__ if f != "id"]
_TXT = dict(code=30, name=200, national_id=20, mobile=20, ins_job=150, company=150, ins_no=20, ins_date=10)


def cols():
    global _COLS
    if _COLS is None: _COLS = json.load(open(db.resource("assets", "paytax_cols.json"), encoding="utf-8"))
    return _COLS


def _ln(r): return Ln(id=r.id, **{f: getattr(r, f) for f in F})
def _load(s, y, m): return [_ln(r) for r in s.scalars(select(P).where(P.year == y, P.month == m).order_by(P.id))]


def lines(y, m):
    with db.session() as s: return _load(s, y, m)


def _put(s, y, m, l, user):
    v = {f: getattr(l, f) for f in F}
    for k, n in _TXT.items(): v[k] = str(v[k] or "")[:n]
    v.update(by_user=user[:60], at=dt.datetime.now())
    if l.id: s.execute(update(P).where(P.id == l.id).values(**v).execution_options(synchronize_session=False))
    else: s.add(P(year=y, month=m, **v))


def _t(v): return str(v if v is not None else "").strip()


def _digits(v):
    if isinstance(v, float) and v == int(v): v = int(v)
    t = _t(v); return t[:-2] if t.endswith(".0") else t


def _mob(v):
    t = _digits(v).replace(" ", "").replace("-", ""); return "0" + t if len(t) == 10 and t[0] == "1" else t


def _audit(u, act, tgt, det=""):
    from . import audit
    audit.log(u.username, act, tgt, details=det)


def share_rate(y, m):
    from . import hr
    return hr.ins_rate(y, m)[0]


def save(u, y, m, l: Ln):
    _chk(u); l.code, l.name, l.mobile = _t(l.code), _t(l.name), _mob(l.mobile)
    if not l.code or not l.name: raise ValueError("الكود والاسم إجباري")
    if l.base <= 0: raise ValueError("اكتب الأجر الأساسي التأميني")
    with db.session() as s:
        dup = s.scalar(select(P.name).where(P.year == y, P.month == m, P.code == l.code, P.id != l.id).limit(1))
        if dup is not None: raise ValueError(f"الكود {l.code} موجود في الشهر ده باسم: {dup}")
        _put(s, y, m, l, u.username); s.commit()
    _audit(u, "ملف ضريبة المرتبات: " + ("تعديل" if l.id else "إضافة"), f"{m}/{y} — {l.code}", f"{l.name} — تأميني {l.base:,.2f}")


def remove(u, ids):
    _chk(u); ids = list(ids)
    if not ids: return 0
    with db.session() as s:
        c = "، ".join(s.scalars(select(P.code).where(db.many(P.id, ids)).limit(20))); n = 0
        for i in range(0, len(ids), 500): n += s.execute(delete(P).where(P.id.in_(ids[i:i + 500]))).rowcount
        s.commit()
    _audit(u, "ملف ضريبة المرتبات: شيل", f"{n} موظف", c); return n


def copy_from(u, y, m, y0, m0):
    """شهر جديد = نسخة من شهر قبله، وحصة العامل بنسبة التأمينات بتاعة الشهر الجديد."""
    _chk(u); a, b = share_rate(y0, m0), share_rate(y, m)
    with db.session() as s:
        if s.scalar(select(func.count(P.id)).where(P.year == y, P.month == m)): raise ValueError("الشهر ده فيه بيانات — امسحها الأول لو عايز تنسخ من جديد")
        l = _load(s, y0, m0)
        if not l: raise ValueError(f"شهر {m0}/{y0} فاضي")
        for x in l:
            x.id = 0
            if abs(a - b) > 1e-9: x.emp_share = x.base * b
            _put(s, y, m, x, u.username)
        s.commit()
    _audit(u, "ملف ضريبة المرتبات: نسخ شهر", f"{m0}/{y0} → {m}/{y}", f"{len(l)} موظف"); return len(l)


def set_increments(u, ids, v):
    _chk(u); ids = list(ids)
    if v < 0: raise ValueError("العلاوة ماينفعش بالسالب")
    with db.session() as s:
        n = sum(s.execute(update(P).where(P.id.in_(ids[i:i + 500])).values(increments=v).execution_options(synchronize_session=False)).rowcount for i in range(0, len(ids), 500)); s.commit()
    _audit(u, "ملف ضريبة المرتبات: علاوات", f"{n} موظف", f"{v:,.2f}"); return n


# ------------------------------------------------------------------ الاستيراد
def _pick(r, *ks): return next((r[k] for k in ks if r.get(k) not in (None, "")), None)


def importer(u, y, m):
    """شيت «تجميع بيانات الضرائب» زي ما هو. الشهر بيبقى زي الشيت بالظبط: اللي مش في الملف بيتشال."""
    BASE = ("الاجر الاساسى التامينى", "الأجر الأساسي التأميني")

    def go(path, apply):
        _chk(u); data = list(enumerate(sv._rows(path, HEAD), start=2)); rate = share_rate(y, m); errors, preview, todo, seen = [], [], [], set(); new = upd = 0; num = lambda v: sv._f(v)
        with db.session() as s:
            old = {}
            for x in _load(s, y, m): old.setdefault(x.code, x)
            if data and all(_pick(r, *BASE) is None for _, r in data) and any(_pick(r, "العلاوات", "العلاوة") is not None for _, r in data):
                for n, r in data:                     # ملف فيه الكود والعلاوات بس: بيحدّث العلاوات والباقي زي ما هو
                    c, v = _digits(_pick(r, "الكود", "كود الموظف")), _pick(r, "العلاوات", "العلاوة")
                    if v is None or not c: continue
                    w = old.get(c)
                    if not w: errors.append(f"سطر {n}: الكود {c} مش في الشهر"); continue
                    if num(v) < 0: errors.append(f"سطر {n}: العلاوة بالسالب ({w.name})"); continue
                    upd += 1; preview.append(f"✎ {c} — {w.name} — علاوات {num(v):,.2f}")
                    if apply: s.execute(update(P).where(P.id == w.id).values(increments=num(v)).execution_options(synchronize_session=False))
                if apply: s.commit(); _audit(u, "ملف ضريبة المرتبات: استيراد علاوات", f"{m}/{y}", f"{upd} موظف")
                return dict(new=0, updated=upd, errors=errors, preview=preview)
            for n, r in data:
                c, nm = _digits(_pick(r, "الكود", "كود الموظف")), _t(_pick(r, "الاسم", "اسم الموظف"))
                if not c and not nm: continue
                if not c or not nm: errors.append(f"سطر {n}: الكود أو الاسم فاضي ({c}{nm})"); continue
                if c in seen: errors.append(f"سطر {n}: الكود {c} مكرر ({nm})"); continue
                seen.add(c); b = num(_pick(r, *BASE))
                if b <= 0: errors.append(f"سطر {n}: الأجر التأميني فاضي ({nm})"); continue
                f = lambda d, *k: d if _pick(r, *k) is None else num(_pick(r, *k)); d = _digits(_pick(r, "تاريخ الالتحاق بالتامينات محول")); dv = _pick(r, "تاريخ الالتحاق بالتامينات")
                if not d and dv is not None: d = sv.strict_date(dv, None).strftime("%Y%m%d")
                l = Ln(code=c, name=nm, national_id=_digits(_pick(r, "الرقم القومى", "الرقم القومي")), mobile=_mob(_pick(r, "رقم الموبيل", "الموبيل", "رقم التليفون")), ins_job=_t(_pick(r, "الوظيفة بالتامينات", "الوظيفة")),
                       company=_t(_pick(r, "اسم الجهة", "اسم الجهة/الفرع")), ins_no=_digits(_pick(r, "الرقم التامينى", "الرقم التأمينى")), ins_date=d, base=b, allowances=f(b * ALLOW_PCT, "البدلات"),
                       increments=f(0.0, "العلاوات"), emp_share=f(b * rate, "حصة العامل"), exemption=f(DEF_EXEMPT, "اعفاء شخصى"))
                w = old.get(c)
                if w: l.id, l.manual = w.id, w.manual; upd += 1
                else: new += 1
                todo.append(l); preview.append(f"{'✎' if l.id else '＋'} {c} — {nm} — تأميني {b:,.2f} — ضريبة {l.tax:,.2f}")
            gone = [x for x in old.values() if x.code not in seen] if todo else []
            if gone: preview.insert(0, f"🗑 هيتشال من الشهر {len(gone)} موظف مش في الملف: {'، '.join(x.name for x in gone[:10])}")
            preview.insert(0, f"الإجمالي: {len(todo):,} موظف — ضريبة {sum(x.tax for x in todo):,.2f} — مساهمة تكافلية {sum(x.solid for x in todo):,.2f}")
            emps = {e.code: e for e in s.scalars(select(Employee))}; fill = 0         # التسكين بيتكمّل من الشيت: الخانات الفاضية بس
            for l in todo:
                e = emps.get(l.code); hit = False
                if not e: continue
                if not e.insurance_date and _ymd(l.ins_date): hit = True; e.insurance_date = _ymd(l.ins_date)
                if not _t(e.insurance_no) and l.ins_no: hit = True; e.insurance_no = l.ins_no
                if not _t(e.insurance_job) and l.ins_job: hit = True; e.insurance_job = l.ins_job[:160]
                fill += hit
            if fill: preview.insert(1, f"📋 وهيكمّل في التسكين بيانات التأمينات الفاضية (التاريخ / الرقم / الوظيفة) لـ {fill:,} موظف")
            if not apply: s.rollback(); return dict(new=new, updated=upd, errors=errors, preview=preview)
            for l in todo: _put(s, y, m, l, u.username)
            _drop(s, gone); s.commit()
        _audit(u, "ملف ضريبة المرتبات: استيراد", f"{m}/{y}", f"{len(todo)} موظف"); return dict(new=new, updated=upd, errors=errors, preview=preview)
    return go


def _drop(s, gone):
    ids = [x.id for x in gone]
    for i in range(0, len(ids), 500): s.execute(delete(P).where(P.id.in_(ids[i:i + 500])))


def _ymd(t):
    try: return dt.datetime.strptime(t, "%Y%m%d").date() if len(t) == 8 else None
    except ValueError: return None


# ------------------------------------------------------------------ الجلب من التسكين
def fetch(u, y, m, apply=False):
    """البيانات من دليل الموظفين، والأجر التأميني من مرتب الشهر (ولو مفيش: من إجمالي الدخل). من غير المعاش واللي مالوش مبلغ تأميني.
    المضاف بالإيد والعلاوات المكتوبة بيفضلوا. بيرجّع dict(lines, new, updated, gone, skip)."""
    from . import hr
    _chk(u); rate = share_rate(y, m); day = dt.date(y, m, 1); out, skip, got = [], [], set(); new = upd = 0
    with db.session() as s:
        cur = _load(s, y, m); by = {}
        for x in cur: by.setdefault(x.code, x)
        prev = {r.code: _ln(r) for r in s.scalars(select(P).where(P.year * 100 + P.month < y * 100 + m).order_by(P.year, P.month, P.id))}
        co = next((x.company for x in [*cur, *prev.values()] if x.company), None) or sv.get_setting("company_name_ar")
        pay = dict(s.execute(select(PayrollEntry.employee_id, PayrollEntry.taminat).where(PayrollEntry.year == y, PayrollEntry.month == m)).all())
        inc = dict(s.execute(select(EmployeeIncomeValue.employee_id, EmployeeIncomeValue.value).where(EmployeeIncomeValue.field_key == "ins_base")).all())
        for e in s.scalars(select(Employee).where(Employee.status != "suspended_final").order_by(Employee.code)):
            c = e.code; was = by.get(c)
            if was and was.manual: got.add(c); continue
            b = pay.get(e.id) or 0
            if b <= 0: b = inc.get(e.id) or 0
            if b <= 0: skip.append((c, e.name, "مالوش مبلغ تأميني")); continue
            pd = hr.pension_on(e.national_id)
            if pd and pd <= day: skip.append((c, e.name, f"معاش من {pd:%d/%m/%Y}")); continue
            p = was or prev.get(c); o = lambda v, z: _t(v) or (getattr(p, z) if p else "")
            own = p is not None and abs(p.base - b) < .005 and abs(p.allowances - p.base * ALLOW_PCT) > .011         # بدلات مكتوبة بالإيد
            l = Ln(id=was.id if was else 0, code=c, name=_t(e.name), national_id=_digits(o(e.national_id, "national_id")), mobile=_mob(o(e.mobile, "mobile")), ins_job=o(e.insurance_job, "ins_job"),
                   ins_no=_digits(o(e.insurance_no, "ins_no")), ins_date=f"{e.insurance_date:%Y%m%d}" if e.insurance_date else (p.ins_date if p else ""), company=(p.company if p and p.company else co) or "",
                   base=b, allowances=p.allowances if own else b * ALLOW_PCT, increments=was.increments if was else 0.0, emp_share=b * rate, exemption=p.exemption if p and p.exemption > 0 else DEF_EXEMPT)
            if c not in got: got.add(c); out.append(l); new += not was; upd += bool(was)
        gone = [x for x in cur if not x.manual and x.code not in got]; res = dict(lines=out, new=new, updated=upd, gone=[(x.code, x.name) for x in gone], skip=skip)
        if not apply: return res
        if not out: raise ValueError("مفيش موظفين ليهم مبلغ تأميني في المرتب ولا في إجمالي الدخل")
        for l in out: _put(s, y, m, l, u.username)
        _drop(s, gone); s.commit()
    _audit(u, "ملف ضريبة المرتبات: جلب من التسكين", f"{m}/{y}", f"{new} جديد، {upd} اتحدّث، {len(gone)} اتشال"); return res


# ------------------------------------------------------------------ مراجعة وتصدير
def issues(l):
    """اللي المنظومة بترفضه أو محتاج مراجعة قبل الرفع: [(الكود، الاسم، المشكلة)]."""
    from collections import Counter
    dn, di = Counter(x.national_id for x in l), Counter(x.ins_no for x in l); o = []
    for x in l:
        a = lambda t: o.append((x.code, x.name, t)); n = x.national_id
        if len(n) != 14 or not n.isdigit(): a("الرقم القومي فاضي" if not n else f"الرقم القومي {len(n)} رقم — المفروض 14")
        elif dn[n] > 1: a("الرقم القومي مكرر مع موظف تاني")
        if len(x.mobile) != 11 or not x.mobile.startswith("01"): a("الموبايل فاضي" if not x.mobile else f"الموبايل «{x.mobile}» مش 11 رقم يبدأ بـ01")
        if not x.ins_no: a("الرقم التأميني فاضي")
        elif di[x.ins_no] > 1: a("الرقم التأميني مكرر")
        if not _ymd(x.ins_date): a("تاريخ الالتحاق بالتأمينات مش مظبوط")
        if not x.ins_job: a("الوظيفة بالتأمينات فاضية")
        if len(x.name.split()) < 4: a("الاسم أقل من رباعي")
        if x.base <= 0: a("الأجر التأميني صفر")
    return o


def _cells(x):          # الرقم التأميني من غير أصفار في الأول: زي الملف اللي المنظومة قبلته من المستخدم
    return {"EI010": x.code, "EI015": x.name, "EI020": "01", "EI025": x.national_id, "EI030": x.mobile, "EI045": x.ins_job, "EI055": x.company, "EI060": "01", "EI130": "30", "EI070": "01",
            "EI075": x.ins_no.lstrip("0"), "EI080": x.ins_date, "EI100": x.gross, "EI105": x.allowances, "EI115": "02", "DTE160": x.gross, "DTE180": x.increments}


def csv_text(l):
    """الـCSV اللي بيترفع على المنظومة: 95 خانة بأكوادها، UTF-8."""
    q = lambda t: '"' + t.replace('"', '""') + '"' if any(c in t for c in ',"\n\r') else t
    f = lambda v: "" if v is None else f"{v:.10g}" if isinstance(v, (int, float)) else q(v); ks = [c[0] for c in cols()]
    return "".join(",".join(r) + "\r\n" for r in [ks] + [[f(d.get(k)) for k in ks] for d in map(_cells, l)])


def _need(y, m):
    l = lines(y, m)
    if not l: raise ValueError("الشهر فاضي")
    return l


def export_csv(u, path, y, m):
    l = _need(y, m)
    with open(path, "w", encoding="utf-8-sig", newline="") as f: f.write(csv_text(l))
    _audit(u, "تصدير ملف ضريبة المرتبات", f"{m}/{y} — CSV", f"{len(l)} موظف"); return len(l)


def export_template(u, path, y, m):
    import openpyxl
    from openpyxl.styles import Alignment, Font, PatternFill
    l = _need(y, m); wb = openpyxl.Workbook(); ws = wb.active; ws.title = "نموذج القطاع الخاص"; ws.sheet_view.rightToLeft = True; C = cols(); ix = {c[0]: i + 1 for i, c in enumerate(C)}
    ws.append([c[1] for c in C]); ws.append([c[0] for c in C])
    for r in ws.iter_rows(min_row=1, max_row=2):
        for c in r: c.font = Font(bold=True); c.fill = PatternFill("solid", fgColor="E2E8F0"); c.alignment = Alignment(horizontal="center", wrap_text=True)
    for i, x in enumerate(l, 3):
        for k, v in _cells(x).items():
            c = ws.cell(i, ix[k], v)
            if isinstance(v, str): c.number_format = "@"
    for i in range(1, len(C) + 1): ws.column_dimensions[openpyxl.utils.get_column_letter(i)].width = 16
    ws.freeze_panes = "A3"; wb.save(path); _audit(u, "تصدير ملف ضريبة المرتبات", f"{m}/{y} — نموذج القطاع الخاص", f"{len(l)} موظف"); return len(l)


SHEET = ["العدد", "الكود", "الاسم", "الرقم القومى", "رقم الموبيل", "الوظيفة بالتامينات", "اسم الجهة", "الرقم التامينى", "تاريخ الالتحاق بالتامينات", "تاريخ الالتحاق بالتامينات محول", "عدد الرقم القومى", "عدد الرقم الموبيل", "عدد الاسماء",
         "الاجر الاساسى التامينى", "الاجر الشامل", "البدلات", "العلاوات", "حصة العامل", "اعفاء شخصى", "صافى الدخل", "وعاء الضريبة", "الضريبة السنوية", "الضريبة الشهرية", "مساهمة تكافلية"]


def export_sheet(u, path, y, m):
    """شيت «تجميع بيانات الضرائب» بنفس أعمدته ومعادلاته حية."""
    import openpyxl
    from openpyxl.styles import Alignment, Font, PatternFill
    l = _need(y, m); rate = share_rate(y, m); rt = f"{rate * 100:.3f}".rstrip("0").rstrip("."); wb = openpyxl.Workbook(); ws = wb.active; ws.title = MONTHS[m]; ws.sheet_view.rightToLeft = True; ws.append(SHEET)
    for i, c in enumerate(ws[1]):
        c.font = Font(bold=True, color="FFFFFF"); c.fill = PatternFill("solid", fgColor="5B21B6"); c.alignment = Alignment(horizontal="center", wrap_text=True); ws.column_dimensions[c.column_letter].width = 30 if i in (2, 5) else 16
    for r, x in enumerate(l, 2):
        v = {"A": f"=SUBTOTAL(3,$B$2:B{r})", "B": x.code, "C": x.name, "D": x.national_id, "E": x.mobile, "F": x.ins_job, "G": x.company, "H": x.ins_no, "I": _ymd(x.ins_date), "J": x.ins_date, "K": f"=LEN(D{r})", "L": f"=LEN(E{r})",
             "M": f'=LEN(TRIM(C{r}))-LEN(SUBSTITUTE(C{r}," ",""))+1', "N": x.base, "O": f"=N{r}+P{r}", "P": f"=N{r}*30%" if abs(x.allowances - x.base * ALLOW_PCT) < .011 else x.allowances, "Q": x.increments,
             "R": f"=N{r}*{rt}/100" if abs(x.emp_share - x.base * rate) < .011 else x.emp_share, "S": x.exemption, "T": f"=(O{r}-R{r}-S{r})*12", "U": f"=T{r}",
             "V": f"=IF(U{r}<=40000,0,IF(U{r}<=55000,(U{r}-40000)*10%,IF(U{r}<=70000,(U{r}-55000)*15%+1500,IF(U{r}<=200000,(U{r}-70000)*20%+3750,IF(U{r}<=400000,(U{r}-200000)*22.5%+29750,IF(U{r}<=1200000,(U{r}-400000)*25%+74750+IF(U{r}>900000,15250,IF(U{r}>800000,10250,IF(U{r}>700000,6750,IF(U{r}>600000,4000,0)))),(U{r}-1200000)*27.5%+300000))))))",
             "W": f"=V{r}/12", "X": f"=(O{r}+Q{r})*0.0005"}
        for k, z in v.items():
            if z is None: continue
            c = ws[f"{k}{r}"]; c.value = z
            if k in "BCDEFGHJ": c.number_format = "@"
            elif k == "I": c.number_format = "yyyy-mm-dd"
            elif k >= "N": c.number_format = "#,##0.00"
    e = len(l) + 2
    for k in "NOPQRSTUVWX": c = ws[f"{k}{e}"]; c.value = f"=SUM({k}2:{k}{e - 1})"; c.font = Font(bold=True); c.number_format = "#,##0.00"
    ws.freeze_panes = "A2"; wb.save(path); _audit(u, "تصدير ملف ضريبة المرتبات", f"{m}/{y} — شيت بالمعادلات", f"{len(l)} موظف"); return len(l)


# ------------------------------------------------------------------ المطالبتين من المنظومة
def claim(y, m):
    try: j = json.loads(sv.get_setting(f"paytax_claim_{y}_{m}", "") or "{}"); return dict(tn=j.get("tn", ""), t=float(j.get("t", 0)), sn=j.get("sn", ""), s=float(j.get("s", 0)))
    except (ValueError, TypeError, AttributeError): return dict(tn="", t=0.0, sn="", s=0.0)


def set_claim(u, y, m, tn, t, sn, s):
    _chk(u); sv.set_settings({f"paytax_claim_{y}_{m}": json.dumps(dict(tn=_t(tn), t=t, sn=_t(sn), s=s), ensure_ascii=False)}); _audit(u, "مطالبة ضريبة المرتبات", f"{m}/{y}", f"ضريبة {_t(tn)}: {t:,.2f} — تكافلية {_t(sn)}: {s:,.2f}")
