"""تحويل طرفه مخزن التصدير (قرار المستخدم 31-12-2026): مسؤول المخزن يسجّل الطلب، وواحد من المبيعات المحلية وواحد من التصدير
يوافقوا بأي ترتيب، والرصيد مايتحركش غير بعد الموافقتين. الرفض بسبب مكتوب ويرجع للمخزن يتعدّل أو يتلغي. (نفس Data/TrReq.cs)"""
import datetime as dt

from sqlalchemy import delete, func, or_, select, update

from . import db, services as sv
from .models import Item, TransferLine as L, TransferRequest as R, Warehouse

WAIT, DONE, NO, OFF = "مستني الموافقات", "اتنفّذ", "مرفوض", "ملغي"


def is_store(u): return sv.has_perm(u, "transfer_request")
def can_loc(u): return sv.has_perm(u, "transfer_ok_local")
def can_exp(u): return sv.has_perm(u, "transfer_ok_export")


def _needs(s, a, b):
    return bool(s.scalar(select(func.count(Warehouse.id)).where(Warehouse.kind == "export", Warehouse.id.in_([int(a or 0), int(b or 0)]))))


def needs(a, b) -> bool:
    """أي تحويل طرفه مخزن التصدير لازم موافقتين — حتى لو الطرف التاني مخزن مخصّص."""
    with db.session() as s: return _needs(s, a, b)


def _lines(s, rid):
    q = select(L, Item).outerjoin(Item, Item.id == L.item_id).where(L.request_id == rid).order_by(L.id)
    return [dict(id=l.id, item_id=l.item_id, code=l.code, name=l.name, size=(i.size if i else "") or "", sorting=(i.sorting if i else "") or "",
                 boxes=l.boxes or 0, qty=l.qty or 0, f0=l.from_before or 0, t0=l.to_before or 0) for l, i in s.execute(q)]


def lines(rid):
    with db.session() as s: return _lines(s, rid)


def _row(s, r, names):
    ls = _lines(s, r.id)
    d = {c.name: getattr(r, c.name) for c in R.__table__.columns}
    return dict(d, wf=names.get(r.from_id, ""), wt=names.get(r.to_id, ""), lines=ls, n=len(ls), boxes=sum(x["boxes"] for x in ls),
                items="، ".join(f"{x['code']} ({x['boxes']:g})" for x in ls))


def _names(s): return dict(s.execute(select(Warehouse.id, Warehouse.name)).all())


def get(rid):
    with db.session() as s:
        r = s.get(R, rid)
        if not r: raise ValueError("طلب التحويل مش موجود")
        return _row(s, r, _names(s))


def log(days=60):
    with db.session() as s:
        a = dt.datetime.combine(dt.date.today() - dt.timedelta(days=days), dt.time()); n = _names(s)
        return [_row(s, r, n) for r in s.scalars(select(R).where(or_(R.at >= a, R.status == WAIT)).order_by(R.id.desc()).limit(500))]


def _audit(user, action, no, det=""):
    from . import audit
    audit.log(user, action, no, details=det)


def save(u, rid, from_id, to_id, rows, notes):
    """طلب جديد أو تعديل طلب مستني/مرفوض (أي تعديل بيرجّع الموافقتين من الأول). rows: [{item_id, code, name, boxes}]. بيرجّع (id, الرقم)."""
    if not is_store(u): raise ValueError("التحويل من أو إلى مخزن التصدير محتاج صلاحية «تسجيل الطلب» — مسؤول المخزن بس")
    if not from_id or not to_id: raise ValueError("اختار المخزن المصدر والهدف")
    if int(from_id) == int(to_id): raise ValueError("المخزن المصدر والهدف لازم يكونوا مختلفين")
    _chk(rows); notes = (notes or "").strip()
    if not notes: raise ValueError("اكتب سبب التحويل")
    with db.session() as s:
        if not _needs(s, from_id, to_id): raise ValueError("التحويل ده مش محتاج موافقات")
        for l in rows: sv.take_out(s, l["item_id"], from_id, 0, l["boxes"], False)
        vals = dict(at=dt.datetime.now(), from_id=int(from_id), to_id=int(to_id), notes=notes[:300], user=u.username[:60], status=WAIT, loc="", loc_by="",
                    loc_at=None, exp="", exp_by="", exp_at=None, reason="", done_at=None, seen=0)
        if not rid:
            no = db.next_number(s, "transfer_no", "TR", R, R.number, sep=""); r = R(number=no, **vals); s.add(r); s.flush(); rid = r.id
        else:
            if s.execute(update(R).where(R.id == rid, R.status.in_([WAIT, NO])).values(**vals).execution_options(synchronize_session=False)).rowcount != 1:
                raise ValueError(f"الطلب حالته «{s.get(R, rid).status}» — ماينفعش يتعدّل")
            no = s.scalar(select(R.number).where(R.id == rid)); s.execute(delete(L).where(L.request_id == rid))
        for l in rows:
            s.add(L(request_id=rid, item_id=l["item_id"], code=str(l["code"])[:40], name=str(l["name"])[:200], boxes=sv.r3(l["boxes"]), qty=0, from_before=0, to_before=0))
        s.commit()
    _audit(u.username, "طلب تحويل بين المخازن", no, "، ".join(f"{l['code']}: {l['boxes']:g}" for l in rows[:12])); return rid, no


def _chk(rows):
    if not rows: raise ValueError("ضيف صنف واحد على الأقل")
    if any(not l.get("item_id") or (l.get("boxes") or 0) <= 0 for l in rows): raise ValueError("اكتب عدد الكراتين لكل صنف")
    seen = set()
    for l in rows:
        if l["item_id"] in seen: raise ValueError(f"الصنف {l['code']} مكرر — اجمع كميته في سطر واحد")
        seen.add(l["item_id"])


def _side(u, local):
    if not (can_loc(u) if local else can_exp(u)):
        raise ValueError("معندكش صلاحية موافقة المبيعات المحلية على التحويل" if local else "معندكش صلاحية موافقة مبيعات التصدير على التحويل")
    return "loc" if local else "exp"


def approve(u, rid, local) -> bool:
    """موافقة قسم. لما الموافقتين يكملوا الرصيد بيتحرك في نفس الخطوة. بيرجّع True لو التحويل اتنفّذ."""
    c = _side(u, local); now = dt.datetime.now()
    with db.session() as s:
        n = s.execute(update(R).where(R.id == rid, R.status == WAIT, getattr(R, c) == "").values({c: "ok", c + "_by": u.username[:60], c + "_at": now})
                      .execution_options(synchronize_session=False)).rowcount
        if n != 1: raise ValueError("الطلب ده اتوافق عليه من قسمك أو اتقفل خلاص — حدّث الشاشة")
        r = s.get(R, rid)
        if r.user == u.username and not u.is_admin: raise ValueError("اللي عمل طلب التحويل مايوافقش عليه بنفسه")
        go = r.loc == "ok" and r.exp == "ok"; no = r.number
        if go:
            by = f"{no} — محلي: {r.loc_by}، تصدير: {r.exp_by} — {r.notes}"[:250]
            for l in s.scalars(select(L).where(L.request_id == rid).order_by(L.id)).all():
                f0, t0 = sv._stock_of(s, l.item_id, r.from_id)[1], sv._stock_of(s, l.item_id, r.to_id)[1]
                l.qty = sv.move_over(s, l.item_id, r.from_id, r.to_id, 0, l.boxes, r.user, dt.date.today(), by); l.from_before = f0; l.to_before = t0; s.flush()
            r.status = DONE; r.done_at = now
        s.commit()
    _audit(u.username, "موافقة المحلي على تحويل" if local else "موافقة التصدير على تحويل", no, "التحويل اتنفّذ" if go else "مستني القسم التاني"); return go


def reject(u, rid, local, why):
    c = _side(u, local); why = (why or "").strip()
    if not why: raise ValueError("اكتب سبب الرفض")
    with db.session() as s:
        n = s.execute(update(R).where(R.id == rid, R.status == WAIT).values({"status": NO, c: "no", c + "_by": u.username[:60], c + "_at": dt.datetime.now(), "reason": why[:300], "seen": 0})
                      .execution_options(synchronize_session=False)).rowcount
        if n != 1: raise ValueError("الطلب ده اتقفل خلاص — حدّث الشاشة")
        no = s.scalar(select(R.number).where(R.id == rid)); s.commit()
    _audit(u.username, "رفض تحويل بين المخازن", no, why)


def cancel(u, rid):
    if not is_store(u): raise ValueError("الإلغاء لمسؤول المخزن بس")
    with db.session() as s:
        if s.execute(update(R).where(R.id == rid, R.status.in_([WAIT, NO])).values(status=OFF, seen=1).execution_options(synchronize_session=False)).rowcount != 1:
            raise ValueError(f"الطلب حالته «{s.get(R, rid).status}» — لو اتنفّذ اعمل طلب عكسي")
        no = s.scalar(select(R.number).where(R.id == rid)); s.commit()
    _audit(u.username, "إلغاء طلب تحويل", no)


def news(u):
    """الجرس: كل قسم اللي مستني موافقته (بيفضل لحد ما يرد)، والمخزن نتيجة طلباته لحد ما يطّلع."""
    if not u: return []
    w = [(R.user == u.username) & (R.seen == 0) & R.status.in_([DONE, NO])]
    if can_loc(u): w.append((R.status == WAIT) & (R.loc == ""))
    if can_exp(u): w.append((R.status == WAIT) & (R.exp == ""))
    with db.session() as s:
        n = _names(s); return [_row(s, r, n) for r in s.scalars(select(R).where(or_(*w)).order_by(R.id.desc()))]


def seen(u, rows):
    ids = [r["id"] for r in rows if r["status"] in (DONE, NO) and r["user"] == u.username]
    if not ids: return
    with db.session() as s: s.execute(update(R).where(R.id.in_(ids)).values(seen=1)); s.commit()


def side(r, c):
    return f"وافق ✓ ({r[c + '_by']})" if r[c] == "ok" else f"رفض ✗ ({r[c + '_by']})" if r[c] == "no" else ("لسه" if r["status"] == WAIT else "—")


def transfer_all(u, rows, from_id, to_id, notes=""):
    """تحويل عادي (من غير مخزن التصدير) بكذا صنف: كلهم أو ولا واحد."""
    if not from_id or not to_id: raise ValueError("اختار المخزن المصدر والهدف")
    if int(from_id) == int(to_id): raise ValueError("المخزن المصدر والهدف لازم يكونوا مختلفين")
    _chk(rows)
    with db.session() as s:
        if _needs(s, from_id, to_id): raise ValueError("التحويل ده لازم موافقات")
        for l in rows: sv.move_over(s, l["item_id"], from_id, to_id, 0, l["boxes"], u.username, dt.date.today(), notes); s.flush()
        s.commit()
    _audit(u.username, "تحويل مخزون", "، ".join(str(l["code"]) for l in rows[:12]), "، ".join(f"{l['code']}: {l['boxes']:g}" for l in rows[:12]))
