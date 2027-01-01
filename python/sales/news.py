"""الجرس: تغييرات الأصناف بين المبيعات والتصدير (طلب 31-12-2026)، وتعديلات بيانات العملاء للمدير: مين وإمتى وأنهي خانة وكانت إيه وبقت إيه
(طلب 1-1-2027). بتتسجّل لوحدها مع أي حفظ — من الفورم أو الاستيراد أو التعديل الجماعي. (نفس Data/ItemNews.cs و CustNews.cs)"""
import datetime as dt
import json

from sqlalchemy import event, insert, or_, select
from sqlalchemy import inspect as sa_inspect
from sqlalchemy.orm import Session

from . import db, services as sv
from .models import Customer, CustomerChange as CC, Item, ItemChange as IC

SALES, EXPORT = "sales", "export"
SIDE = SALES                       # الناحية اللي بتتعدّل منها الأصناف دلوقتي (دليل المبيعات ولا التصدير)
ITEM_COLS = [("code", "الكود"), ("gs1", "GS1"), ("name", "الاسم"), ("size", "المقاس"), ("kind", "النوع"), ("sorting", "الفرز"), ("pricing_spec", "مواصفات التسعير"),
             ("color", "اللون"), ("meters_per_box", "م²/كرتونة"), ("active", "الحالة")]
CUST_COLS = [("old_code", "الكود"), ("name", "الاسم"), ("nickname", "اسم الشهرة"), ("tax_id", "الرقم الضريبي / القومي"), ("receiver_type", "نوع المستلم"), ("country", "الدولة"),
             ("governorate", "المحافظة / المدينة"), ("address", "العنوان"), ("phone", "التليفون"), ("notes", "ملاحظات"), ("since", "عميل منذ"), ("credit_limit", "حد الائتمان"),
             ("active", "الحالة"), ("extra", "خانات إضافية")]
RT = {"B": "شركة", "P": "شخص طبيعي", "F": "أجنبي"}


def side_name(s): return "التصدير" if s == EXPORT else "المبيعات"


def _txt(model, col, v):
    if col == "active": return "نشط" if v or v is None else ("معطل" if model is Item else "موقوف")
    if col == "meters_per_box": return f"{round(float(v or 0), 3):g}"
    if col == "credit_limit": return f"{float(v or 0):,.2f}".rstrip("0").rstrip(".")
    if col == "receiver_type": return RT.get(v, v or "")
    if col == "extra":
        try: d = json.loads(v) if v else {}
        except ValueError: d = {}
        return "، ".join(f"{k}: {x}" for k, x in d.items() if x) if isinstance(d, dict) else ""
    return str(v or "")


def _before(s, ctx, inst):
    from .trash import _user
    u = _user()
    if not u: return
    out = s.info.setdefault("_news", [])
    with s.no_autoflush:
        for o in s.new:
            if type(o) in (Item, Customer): out.append((o, "جديد", "", "", "", u))
        for o in s.deleted:
            if type(o) in (Item, Customer): out.append((o, "اتمسح", "", "", "", u))
        for o in s.dirty:
            m = type(o)
            if m not in (Item, Customer): continue
            st = sa_inspect(o)
            for col, label in ITEM_COLS if m is Item else CUST_COLS:
                h = st.attrs[col].history
                if not h.added: continue
                a, b = _txt(m, col, h.deleted[0] if h.deleted else None), _txt(m, col, h.added[0])
                if a != b and h.deleted: out.append((o, "تعديل", label, a, b, u))


def _after(s, ctx):
    out = s.info.pop("_news", None)
    if not out: return
    now = dt.datetime.now(); it, cu = [], []
    for o, act, f, a, b, u in out:
        if type(o) is Item:
            it.append(dict(at=now, item_id=o.id, code=(o.code or "")[:40], name=(o.name or "")[:200], side=SIDE, action=act, field=f, old_value=a[:200], new_value=b[:200], user=u[:60]))
        else: cu.append(dict(at=now, customer_id=o.id, name=(o.name or "")[:200], action=act, field=f, old_value=a[:300], new_value=b[:300], user=u[:60]))
    c = s.connection()
    if it: c.execute(insert(IC.__table__), it)
    if cu: c.execute(insert(CC.__table__), cu)


event.listen(Session, "before_flush", _before)
event.listen(Session, "after_flush", _after)


def _int(v): return int(v) if str(v or "").strip().isdigit() else 0
def _d(r): return {c.name: getattr(r, c.name) for c in r.__table__.columns}


def item_news(u):
    """اللي اليوزر لسه ماشافوش: المبيعات تشوف تعديلات التصدير، والتصدير تعديلات المبيعات، والمدير الاتنين."""
    if not u: return []
    h = lambda p: sv.has_perm(u, p); ex = h("export_sales"); lo = h("cash_sales") or (h("permits") and not ex) or h("price_bulk")
    if not ex and not lo: return []
    q = select(IC).where(IC.id > _int(sv.get_setting(f"item_seen_{u.id}", "0")))
    if not u.is_admin:
        q = q.where(IC.user != u.username)
        if not (ex and lo): q = q.where(IC.side == (SALES if ex else EXPORT))
    with db.session() as s: return [_d(r) for r in s.scalars(q.order_by(IC.id.desc()).limit(3000))]


def item_text(r):
    return ((f"{r['field']}: {r['old_value'] or 'فاضي'} ← {r['new_value'] or 'فاضي'}" if r["action"] == "تعديل" else "صنف جديد" if r["action"] == "جديد" else "اتمسح")
            + f" ({r['user']} — {side_name(r['side'])})")


def by_item(u):
    """رقم الصنف ← نص التغييرات (تلوين الصف في الدليل)."""
    out = {}
    for r in item_news(u): out.setdefault(r["item_id"], []).append(item_text(r))
    return {k: " | ".join(v[:4]) for k, v in out.items()}


def _seen(key, top): sv.set_settings({key: str(max(top, _int(sv.get_setting(key, "0"))))})
def item_seen(u, top): _seen(f"item_seen_{u.id}", top)
def cust_seen(u, top): _seen(f"cust_seen_{u.id}", top)


def cust_news(u):
    """اللي المدير لسه ماشافوش من تعديلات غيره (للمدير بس)."""
    if not u or not u.is_admin: return []
    with db.session() as s:
        return [_d(r) for r in s.scalars(select(CC).where(CC.id > _int(sv.get_setting(f"cust_seen_{u.id}", "0")), CC.user != u.username).order_by(CC.id.desc()).limit(3000))]


def cust_log(cid=0):
    with db.session() as s:
        q = select(CC)
        if cid: q = q.where(CC.customer_id == cid)
        return [_d(r) for r in s.scalars(q.order_by(CC.id.desc()).limit(3000))]


def bell(u):
    """كل أخبار الجرس للمستخدم: [{key, title, count, color, icon}]."""
    from . import qtyreq, trreq
    t, q, c, i = trreq.news(u), qtyreq.news(u), cust_news(u), item_news(u); n = lambda l, k: len({r[k] for r in l})
    al = [("tr", "طلبات تحويل بين المخازن", len(t), "#92400E", "box"), ("qty", "إذون كميتها اتعدّلت في الفاتورة", n(q, "delivery_id"), "#B45309", "edit"),
          ("cust", "عملاء بياناتهم اتعدّلت", n(c, "customer_id"), "#7C3AED", "edit"), ("items", "أصناف اتغيّرت", n(i, "item_id"), "#D97706", "edit")]
    return [dict(key=k, title=ti, count=x, color=co, icon=ic, page=None) for k, ti, x, co, ic in al if x]
