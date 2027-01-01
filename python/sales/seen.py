"""منع الحفظ فوق تعديل جهاز تاني: بصمة السجل وقت ما الفورم اتفتح، وبتتراجع جوه حركة الحفظ نفسها."""
import hashlib

from sqlalchemy import select

from . import db
from .models import AuditLog, Customer, Employee, Invoice, InvoiceLine, Item, Permit, PermitLine

SPEC = {Permit: (PermitLine, "permit_id", "number"), Invoice: (InvoiceLine, "invoice_id", "number"), Employee: (None, "", "code"),
        Customer: (None, "", "name"), Item: (None, "", "code")}


def _stamp(s, model, rid) -> str:
    lines, fk, _ = SPEC[model]
    t = model.__table__
    rows = [tuple(r) for r in s.connection().execute(select(t).where(t.c.id == rid).with_hint(t, "WITH (UPDLOCK, HOLDLOCK)", "mssql"))]
    if lines is not None:
        k = lines.__table__
        rows += [tuple(r) for r in s.connection().execute(select(k).where(k.c[fk] == rid).order_by(k.c.id))]
    return hashlib.sha256(repr(rows).encode("utf-8")).hexdigest()


def take(model, rid) -> str:
    """بصمة السجل وسطوره — تتاخد قبل ما الفورم يقرا البيانات."""
    if not rid: return ""
    with db.session() as s: return _stamp(s, model, rid)


def check(s, model, rid, seen):
    """أول حاجة في حركة الحفظ: لو السجل اتغيّر بعد ما اتفتح الحفظ يقف، والمستخدم يعرف مين وإمتى."""
    if not rid or not seen or _stamp(s, model, rid) == seen: return
    t = model.__table__
    nm = s.connection().execute(select(t.c[SPEC[model][2]]).where(t.c.id == rid)).scalar()
    if nm is None: raise ValueError("السجل ده اتمسح من جهاز تاني بعد ما فتحته.")
    w = s.execute(select(AuditLog.username, AuditLog.at).where((AuditLog.target == nm) | AuditLog.target.startswith(nm + " ", autoescape=True))
                  .order_by(AuditLog.id.desc()).limit(1)).first()
    who = f" (آخر حركة: {w[0]} الساعة {w[1]:%H:%M})" if w else ""
    raise ValueError(f"⚠ «{nm}» اتعدّل من جهاز تاني بعد ما فتحته{who}، فماتحفظش عشان تعديله مايضيعش. "
                     "اقفل وافتحه تاني تشوف آخر تعديل، واكتب تعديلك عليه.")
