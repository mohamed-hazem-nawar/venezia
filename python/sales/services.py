"""منطق البرنامج (من غير أي كود واجهة) — الواجهة وأي نسخة ويب بعدين بيستخدموا نفس الدوال."""
from __future__ import annotations
import datetime as dt
from decimal import Decimal, ROUND_HALF_UP
from sqlalchemy import select, func, case
from . import db
from .models import Setting, User, Customer, Item, Invoice, InvoiceLine, Warehouse, StockMove, EtaSendLog
from .security import hash_password, check_password, PERMS


def r2(x) -> float:
    return float(Decimal(str(x or 0)).quantize(Decimal("0.01"), ROUND_HALF_UP))


def r3(x) -> float:
    """تقريب الأمتار المربعة لـ3 خانات (القيمة الدقيقة من غير تقريب خشن) — #204."""
    return float(Decimal(str(x or 0)).quantize(Decimal("0.001"), ROUND_HALF_UP))


# ------------------------------------------------------------------ إعدادات
def get_setting(key, default=""):
    with db.session() as s:
        o = s.get(Setting, key)
        return o.value if o else default


def set_settings(values: dict):
    with db.session() as s:
        for k, v in values.items():
            o = s.get(Setting, k)
            if o: o.value = str(v)
            else: s.add(Setting(key=k, value=str(v)))
        s.commit()


# ------------------------------------------------------------------ مستخدمين
def users_count():
    with db.session() as s:
        return s.scalar(select(func.count(User.id))) or 0


def create_user(username, password, full_name="", is_admin=False, perms=(), screen_perms=""):
    username = username.strip()
    if not username or len(password) < 4:
        raise ValueError("اسم المستخدم مطلوب والباسورد 4 حروف على الأقل")
    with db.session() as s:
        if s.scalar(select(User.id).where(func.lower(User.username) == username.lower()).limit(1)):
            raise ValueError("اسم المستخدم ده موجود")
        u = User(username=username, full_name=full_name, pw_hash=hash_password(password), is_admin=is_admin,
                 perms=",".join(p for p in perms if p in PERMS), screen_perms=screen_perms or "")
        s.add(u); s.commit(); return u.id


def login(username, password):
    with db.session() as s:
        us = s.scalars(select(User).where(func.lower(User.username) == username.strip().lower(), User.active == True)).all()  # noqa — الحروف الكبيرة والصغيرة زي بعض
        u = next((x for x in us if x.username == username.strip()), us[0] if us else None)
        if u and check_password(password, u.pw_hash):
            return u
    return None


def stopped(username, password):
    """الاسم والباسورد صح بس الحساب موقوف؟ (الرسالة بتفرق للموظف)"""
    with db.session() as s:
        return any(check_password(password, u.pw_hash) for u in s.scalars(select(User).where(func.lower(User.username) == username.strip().lower(), User.active == False)))  # noqa


SHIFTS = {1: ("الوردية الأولى", "07:30", "15:00"), 2: ("الوردية التانية", "15:00", "22:30"), 3: ("الوردية التالتة", "22:30", "07:30")}
SHIFT_LIMITED = ()        # مفيش تقييد بالوردية — الصلاحية بس هي اللي بتتحكم (أي وقت)


def current_shift(now=None) -> int:
    t = (now or dt.datetime.now()).strftime("%H:%M")
    if "07:30" <= t < "15:00": return 1
    if "15:00" <= t < "22:30": return 2
    return 3


def shift_label(n) -> str:
    nm, a, b = SHIFTS[n]; return f"{nm} ({a} – {b})"


def can(user, perm, now=None) -> bool:
    if not user: return False
    if user.is_admin: return True
    if perm not in (user.perms or "").split(","): return False
    sh = (getattr(user, "review_shifts", "") or "").strip()
    if perm in SHIFT_LIMITED and sh:
        return str(current_shift(now)) in sh.split(",")
    return True


def has_perm(user, perm) -> bool:
    """عنده الصلاحية (من غير ما نبص على الوردية) — للعرض بس؛ التنفيذ بيتشيك بـ can()"""
    return bool(user and (user.is_admin or perm in (user.perms or "").split(",")))


def my_channels(u):
    """موظف المبيعات يشوف فواتير قسمه بس؛ المدير والحسابات والمراجعة والمخزن والضرايب يشوفوا الكل (None)."""
    h = lambda *p: any(has_perm(u, x) for x in p)
    if not u or u.is_admin or h("reports", "permit_approve", "collections", "delivery_review", "invoice_issue", "warehouse_issue"): return None
    return [c for c, on in (("local", h("permits") and not h("export_sales") or not h("cash_sales", "export_sales")), ("cash", h("cash_sales")), ("export", h("export_sales"))) if on]


def fix_invoice_channels():
    """فواتير قديمة اتسجلت كلها «محلي»: النقدي والدولار من غير إذن يروحوا شاشة قسمهم."""
    with db.session() as s:
        n = 0
        for w, ch in ((Invoice.currency == "USD", "export"), (Invoice.payment == "نقدي", "cash")):
            n += s.query(Invoice).filter(Invoice.channel == "local", Invoice.delivery_id.is_(None), w).update({Invoice.channel: ch}, synchronize_session=False)
        s.commit(); return n


def grades():
    """الفروز: الأربعة الأساسية + أي فرز جديد متسجل على صنف (خامس مثلاً)."""
    with db.session() as s: l = [canon_sorting(x) for x in s.scalars(select(Item.sorting).distinct())]
    return SORTINGS + sorted({x for x in l if x and x not in SORTINGS})


def item_kinds():
    with db.session() as s: return sorted({x.strip() for x in s.scalars(select(Item.kind).distinct()) if x and x.strip()})


def new_pick(grade, v, have):
    """قيمة جديدة في قايمة الفرز/النوع: لو هي نفس واحدة موجودة بكتابة مختلفة بيرجّع الموجودة بدل ما تتكرر."""
    v = " ".join(str(v or "").split())
    if not v: raise ValueError("اكتب الاسم الأول")
    if len(v) > 20: raise ValueError("الاسم طويل — 20 حرف بالكتير")
    if grade: v = canon_sorting(v)
    return next((x for x in have if fold(x) == fold(v)), v)


IDLE_DEFAULT = 120


def idle_minutes(user=None):
    """دقايق الخمول قبل الخروج الأوتوماتيك: اختيار المستخدم من «الملف الشخصي» الأول، وبعده إعداد البرنامج (ساعتين). 0 = مايقفلش (للمدير بس)."""
    num = lambda v: int(v) if str(v).strip().lstrip("-").isdigit() else None
    if user is not None:
        m = num(get_setting(f"idle_user_{user.id}", ""))
        if m is not None and (m > 0 or user.is_admin): return m
        if user.is_admin: return 0
    m = num(get_setting("idle_logout_min", "")); return IDLE_DEFAULT if m is None else m


def set_my_idle(user, v):
    v = str(v).strip()
    if v and not (v.isdigit() and int(v) <= 720): raise ValueError("اختار مدة من القايمة")
    if v == "0" and not user.is_admin: raise ValueError("«مايقفلش» للمدير بس")
    set_settings({f"idle_user_{user.id}": v})
    from . import audit
    audit.log(user.username, "مدة القفل التلقائي", user.username, details="زي إعداد البرنامج" if not v else "مايقفلش" if v == "0" else v + " دقيقة")


def still_active(uid):
    """المدير وقّف الحساب والموظف فاتح: بيخرج في خلال نص دقيقة. السيرفر واقف = مانخرّجش حد."""
    try:
        with db.session() as s: return bool(s.scalar(select(func.count(User.id)).where(User.id == uid, User.active == True)))  # noqa
    except Exception: return True


def shift_block_msg(user, what="المراجعة") -> str:
    sh = [int(x) for x in (getattr(user, "review_shifts", "") or "").split(",") if x.strip().isdigit()]
    return (f"صلاحية {what} عندك في " + " و".join(shift_label(n) for n in sh) + " بس — دلوقتي " + shift_label(current_shift())) if sh else f"مالكش صلاحية {what}"


def update_user(uid, full_name=None, perms=None, is_admin=None, active=None, new_password=None, review_shifts=None,
                email=None, job_title=None, inv_scope=None, old_password=None, photo=None, screen_perms=None):
    with db.session() as s:
        u = s.get(User, uid)
        if review_shifts is not None: u.review_shifts = ",".join(str(x) for x in sorted({int(x) for x in review_shifts}) if x in (1, 2, 3))
        if photo is not None: u.photo = photo
        if email is not None: u.email = email.strip()
        if job_title is not None: u.job_title = job_title.strip()
        if inv_scope is not None and inv_scope in ("local", "export", "both"): u.inv_scope = inv_scope
        if new_password and old_password is not None:   # تغيير المستخدم لباسوره بنفسه — لازم القديم يكون صح
            if not check_password(old_password, u.pw_hash): raise ValueError("كلمة المرور الحالية غلط")
        if full_name is not None: u.full_name = full_name
        if perms is not None: u.perms = ",".join(p for p in perms if p in PERMS)
        if screen_perms is not None: u.screen_perms = screen_perms
        if is_admin is not None: u.is_admin = is_admin
        if active is not None: u.active = active
        if new_password:
            if len(new_password) < 4: raise ValueError("الباسورد 4 حروف على الأقل")
            u.pw_hash = hash_password(new_password)
        if not (u.is_admin and u.active):
            others = s.scalar(select(func.count(User.id)).where(User.id != uid, User.is_admin == True, User.active == True))  # noqa
            if not others: raise ValueError("لازم يفضل مدير واحد نشط على الأقل")
        s.commit()


# ------------------------------------------------------------------ استيراد Excel
def _rows(path, expected=()):
    """صفوف أي ملف جداول (xlsx/xls/xlsb/ods/csv/html…) — شوف table_reader"""
    from .table_reader import read_rows
    return read_rows(path, expected)


SORTINGS = ["أول", "ثاني", "تجاري", "رابع"]


def canon_sorting(v) -> str:
    """توحيد كتابة الفرز: اول/أول/فرز اول/1 → أول … (اللي مش معروف بيفضل زي ما هو)"""
    t = str(v or "").strip()
    if not t: return ""
    u = t.replace("ى", "ي").replace("أ", "ا").replace("إ", "ا")
    if u in ("1", "A") or "اول" in u: return "أول"
    if u in ("2", "B") or "ثاني" in u or "تاني" in u: return "ثاني"
    if u in ("3", "C") or "تجار" in u: return "تجاري"
    if u in ("4", "D") or "رابع" in u: return "رابع"
    return t


def normalize_sortings() -> int:
    """بيوحّد الفرز في الأصناف والسطور القديمة (بيتشغّل مع فتح البرنامج — سريع ومش بيلمس حاجة متوحّدة)"""
    from .models import PermitLine, DeliveryLine, InvoiceLine
    n = 0
    with db.session() as s:
        for M in (Item, PermitLine, DeliveryLine, InvoiceLine):
            vals = [v for (v,) in s.execute(select(M.sorting).distinct()) if v and canon_sorting(v) != v]
            for v in vals:
                n += s.query(M).filter(M.sorting == v).update({M.sorting: canon_sorting(v)}, synchronize_session=False)
        s.commit()
    return n


def _t(v):
    if v is None: return ""
    if isinstance(v, float) and v.is_integer(): v = int(v)
    return str(v).strip()


def _f(v):
    from .table_reader import to_number
    return to_number(v)


# أسماء الأعمدة المقبولة (الملف الجديد + الملف القديم)
ITEM_COLS = {
    "code": ("كود الصنف", "كود", "الكود"), "gs1": ("باركود GS1", "GS1"), "name": ("اسم الصنف", "الاسم"), "size": ("المقاس",),
    "category": ("الفئة العامة",), "kind": ("النوع", "التصنيف"), "sorting": ("الفرز",), "pricing_spec": ("مواصفات التسعير",),
    "color": ("اللون",), "tiles": ("البلاطات",), "meters": ("المتر", "السعه المترية", "السعة المترية", "م²/كرتونة", "م/كرتونة"), "price": ("السعر", "السعر (ج.م)", "سعر المتر"), "price_usd": ("السعر بالدولار", "سعر التصدير ($)", "السعر ($)"),
    "min_stock": ("حد الطلب (م2)", "حد الطلب", "الحد الأدنى"), "status": ("الحالة",), "added": ("تاريخ الإضافة",),
}


ITEM_EDITABLE_FIELDS = {"price", "price_usd", "min_stock"}


def set_item_field(item_id, field, value):
    """تعديل حقل رقمي مسموح على صنف مباشرة (مثلاً سعر التصدير بالدولار من دليل أصناف التصدير).
    بيسجّل تغيير السعر في سجل الأسعار لو كان السعر المحلي. بيرجّع True لو اتعدّل."""
    if field not in ITEM_EDITABLE_FIELDS: return False
    if field == "price":
        from . import cycle as cy
        return cy.set_item_price(item_id, value)
    with db.session() as s:
        it = s.get(Item, item_id)
        if not it: return False
        setattr(it, field, round(float(value or 0), 2)); s.commit(); return True


def delete_items(ids):
    """بيحذف الأصناف المحددة. اللي عليهم حركات (فواتير/تصاريح/إذون) مابيتحذفوش عشان الروابط متبوظش — بيتعملوا «معطل».
    بيرجّع (عدد المحذوف، عدد المعطّل)."""
    from sqlalchemy.exc import IntegrityError
    deleted = skipped = 0
    with db.session() as s:
        for iid in ids:
            it = s.get(Item, iid)
            if not it:
                continue
            try:
                with s.begin_nested():          # savepoint لكل صنف لوحده
                    s.delete(it); s.flush()
                deleted += 1
            except IntegrityError:
                it = s.get(Item, iid)
                if it:
                    it.active = False
                skipped += 1
        s.commit()
    return deleted, skipped


def log_price(s, it, new, method):
    """أي تغيير سعر (شاشة الصنف أو الاستيراد) بيتكتب في «سجل تغيير الأسعار» زي شاشة الأسعار."""
    from . import audit
    from .models import PriceLog
    old, new = r2(it.price or 0), r2(new or 0)
    if it.id and abs(old - new) >= 0.005:
        s.add(PriceLog(batch=dt.datetime.now().strftime("%Y%m%d%H%M%S"), item_id=it.id, code=it.code, name=it.name, old_price=old, new_price=new, method=method, user=audit.CURRENT or ""))


def import_items(path, apply=True):
    """بيستورد/بيحدّث الأصناف من Excel (على أساس الكود). apply=False: معاينة من غير حفظ."""
    from .table_reader import is_bad_number
    pick = lambda row, key: next((row[c] for c in ITEM_COLS[key] if c in row), None)
    new = upd = skipped = 0; dup = []; seen = set(); errors = []; preview = []
    with db.session() as s:
        existing = {i.code: i for i in s.scalars(select(Item))}
        for n, row in enumerate(_rows(path, [c for v in ITEM_COLS.values() for c in v]), start=2):
            code = _t(pick(row, "code"))
            if not code:
                if any(_t(v) for v in row.values()): errors.append(f"سطر {n}: كود الصنف فاضي")
                skipped += 1; continue
            if code in seen: dup.append(code); errors.append(f"سطر {n}: الكود {code} متكرر في الملف (هياخد آخر سطر)")
            bad = next((f"{ITEM_COLS[k][0]} «{pick(row, k)}»" for k in ("tiles", "meters", "price", "price_usd", "min_stock") if is_bad_number(pick(row, k)) or _f(pick(row, k)) < 0), None)
            if bad: errors.append(f"سطر {n}: كود {code} — {bad} مش رقم سليم"); skipped += 1; continue
            seen.add(code)
            vals = dict(gs1=_t(pick(row, "gs1")), name=_t(pick(row, "name")), size=_t(pick(row, "size")),
                        category=_t(pick(row, "category")), kind=_t(pick(row, "kind")), sorting=canon_sorting(_t(pick(row, "sorting"))),
                        pricing_spec=_t(pick(row, "pricing_spec")), color=_t(pick(row, "color")),
                        tiles_per_box=_f(pick(row, "tiles")), meters_per_box=_f(pick(row, "meters")),
                        price=_f(pick(row, "price")), price_usd=_f(pick(row, "price_usd")), min_stock=_f(pick(row, "min_stock")), active=_t(pick(row, "status")) != "معطل",
                        added_at=_t(pick(row, "added"))[:16])
            o = existing.get(code)
            if not o and not vals["name"]: errors.append(f"سطر {n}: صنف جديد ({code}) من غير اسم"); continue
            preview.append(("تحديث" if o else "جديد", code, vals["name"] or (o.name if o else ""),
                            f"{vals['price']:,.2f} ج.م" if vals["price"] else "", f"$ {vals['price_usd']:,.2f}" if vals["price_usd"] else ""))
            if o:
                upd += 1
                if apply:
                    for k, v in vals.items():
                        if k == "active" and not _t(pick(row, "status")) or not v and k != "active": continue   # خانة فاضية أو عمود مش في الملف: ما نمسحش الموجود
                        if k == "price": log_price(s, o, v, "استيراد Excel")
                        setattr(o, k, v)
            else:
                new += 1
                if apply: o = Item(code=code, **vals); s.add(o); existing[code] = o
                else: existing[code] = Item(code=code)
        if apply: s.commit()
        else: s.rollback()
    return dict(new=new, updated=upd, skipped=skipped, duplicates=dup, errors=errors, preview=preview)


def import_gs1(path, apply=True, create_missing=False):
    """استيراد ملف باركود GS1 الرسمي (اللي بينزل من مصلحة GS1) — بيربط كل باركود بصنفه عن طريق «Sku Number» = كود الصنف.
    بيحدّث الـ GS1 للأصناف الموجودة، وبيملا الاسم/المقاس/المتر لو كانوا فاضيين عند الصنف. الأصناف اللي مش موجودة بتتعدّى (إلا لو create_missing)."""
    # أسماء أعمدة ملف GS1 (إنجليزي) + البديل العربي لو حد عرّبه
    C = {"barcode": ("Barcode", "GTIN", "GS1", "باركود", "باركود GS1"), "code": ("Sku Number", "SKU", "Sku", "كود الصنف", "الكود"),
         "name_ar": ("Description Arabic", "Functional Name Arabic", "اسم الصنف", "الوصف بالعربي"),
         "name_en": ("Description English", "Functional Name English"), "variant": ("Variant English", "Variant Arabic", "المقاس"),
         "net": ("Net Content", "المتر", "السعة المترية"), "active": ("IsDiscontinued", "Active", "الحالة")}
    pick = lambda row, key: next((row[c] for c in C[key] if c in row), None)
    matched = created = filled = skipped = same = 0; errors = []; preview = []; seen = set()
    with db.session() as s:
        by_code = {i.code: i for i in s.scalars(select(Item))}
        by_code_l = {i.code.strip().lower(): i for i in by_code.values()}
        gs1_taken = {i.gs1: i.code for i in by_code.values() if i.gs1}
        for n, row in enumerate(_rows(path, [c for v in C.values() for c in v]), start=2):
            bc = _t(pick(row, "barcode")); code = _t(pick(row, "code"))
            if bc.endswith(".0"): bc = bc[:-2]
            if code.endswith(".0"): code = code[:-2]
            if not bc and not code: continue
            if not bc: errors.append(f"سطر {n}: مفيش باركود GS1 ({code})"); skipped += 1; continue
            if not code: errors.append(f"سطر {n}: الباركود {bc} من غير كود صنف (Sku) — مش هيتربط بصنف"); skipped += 1; continue
            if not bc.isdigit(): errors.append(f"سطر {n}: الباركود «{bc}» مش أرقام"); skipped += 1; continue
            if bc in seen: errors.append(f"سطر {n}: الباركود {bc} متكرر في الملف"); continue
            seen.add(bc)
            if bc in gs1_taken and gs1_taken[bc] != code:
                errors.append(f"سطر {n}: الباركود {bc} متسجّل قبل كده على صنف تاني ({gs1_taken[bc]})"); skipped += 1; continue
            it = by_code.get(code) or by_code_l.get(code.strip().lower())
            nm = _t(pick(row, "name_ar")) or _t(pick(row, "name_en")); sz = _t(pick(row, "variant")); net = _f(pick(row, "net"))
            if not it:
                if not create_missing: skipped += 1; preview.append(("مش موجود — اتعدّى", code, nm, bc)); continue
                if not nm: errors.append(f"سطر {n}: صنف جديد ({code}) من غير اسم"); continue
                it = Item(code=code, name=nm, size=sz, meters_per_box=net, gs1=bc); created += 1
                preview.append(("جديد", code, nm, bc))
                if apply: s.add(it); by_code[code] = it
                continue
            if it.gs1 == bc: same += 1
            else:
                matched += 1; preview.append(("تحديث الباركود", code, it.name, bc))
                if apply: it.gs1 = bc
            if apply:                                   # نملا الناقص بس، من غير ما نلغي حاجة موجودة
                if nm and not it.name: it.name = nm; filled += 1
                if sz and not it.size: it.size = sz
                if net and not it.meters_per_box: it.meters_per_box = net
        if apply: s.commit()
        else: s.rollback()
    return dict(new=created, updated=matched, same=same, skipped=skipped, filled=filled, errors=errors, preview=preview)


def import_customers(path, apply=True):
    """العملاء المحليين (الوكلاء التصدير ليهم استيراد لوحدهم). apply=False: معاينة بس."""
    new = upd = 0; errors = []; preview = []
    pick = lambda row, *names: next((row[c] for c in names if c in row), None)
    with db.session() as s:
        existing = {(c.tax_id or c.name): c for c in s.scalars(select(Customer).where(Customer.kind != "export"))}
        for n, row in enumerate(_rows(path, ("اسم العميل", "الرقم الضريبي", "نوع المستلم", "المحافظة", "العنوان", "التليفون", "اسم الشهرة")), start=2):
            name = _t(pick(row, "اسم العميل", "الاسم"))
            if not name:
                if any(_t(v) for v in row.values()): errors.append(f"سطر {n}: اسم العميل فاضي")
                continue
            tax = _t(pick(row, "الرقم الضريبي", "الرقم الضريبي/القومي", "الرقم الضريبى"))
            tax = tax.replace("-", "").replace(" ", "")
            if tax.endswith(".0"): tax = tax[:-2]
            if tax and any(ch.isalpha() for ch in tax): errors.append(f"سطر {n}: الرقم الضريبي لازم أرقام بس ({name})"); continue
            rt = _t(pick(row, "نوع المستلم"))
            rt = "B" if rt.startswith("B") or "شركة" in rt else "P"
            vals = dict(name=name, tax_id=tax, receiver_type=rt, governorate=_t(pick(row, "المحافظة")),
                        address=_t(pick(row, "العنوان")), phone=_t(pick(row, "التليفون", "الهاتف", "الموبايل")),
                        nickname=_t(pick(row, "اسم الشهرة")), old_code=_t(pick(row, "الكود في النظام القديم", "الكود القديم", "الكود")))
            o = existing.get(tax or name)
            preview.append(("تحديث" if o else "جديد", vals["old_code"], name, vals["governorate"]))
            if o:
                upd += 1
                if apply:
                    for k, v in vals.items():
                        if v: setattr(o, k, v)
            else:
                new += 1
                o = Customer(**vals)
                if apply: s.add(o)
                existing[tax or name] = o
        if apply: s.commit()
        else: s.rollback()
    return dict(new=new, updated=upd, errors=errors, preview=preview)


# ------------------------------------------------------------------ الفواتير
def bulk_update_prices(field, mode, amount, category="", ids=None, user=""):
    """تحديث أسعار الأصناف جماعيًا.
    field: 'price' (سعر محلي) أو 'price_usd' (سعر تصدير).
    mode: 'percent' (نسبة %)، 'add' (إضافة/خصم مبلغ)، 'set' (سعر ثابت جديد).
    ids: لو اتبعت list أكواد/IDs → بيتطبّق على المحدَّدين دول بس (وبيتجاهل الفئة).
    category: فاضي = كل الأصناف، أو فئة معيّنة. بيرجّع عدد الأصناف اللي اتغيّرت."""
    from .models import Item
    field = "price_usd" if field == "price_usd" else "price"
    amount = _f(amount)
    n = 0
    with db.session() as s:
        q = s.query(Item).filter(Item.active == True)  # noqa: E712
        if ids:
            q = q.filter(db.many(Item.id, list(ids)))
        elif category:
            q = q.filter(Item.category == category)
        for it in q.all():
            cur = getattr(it, field) or 0
            if mode == "percent":
                nv = r2(cur * (1 + amount / 100.0))
            elif mode == "add":
                nv = r2(cur + amount)
            else:
                nv = r2(amount)
            if nv < 0:
                nv = 0
            setattr(it, field, nv); n += 1
        s.commit()
    try:
        scope = (f"محدَّدين ({len(list(ids))})" if ids else (category or "كل الأصناف"))
        log_action("تحديث أسعار جماعي", scope, f"{field} / {mode} / {amount} — {n} صنف")
    except Exception:
        pass
    return n


NO_CREDIT = "حد الائتمان بيغيّره الحسابات أو المدير بس."
def can_credit(user): return has_perm(user, "permit_approve") or has_perm(user, "credit_override")


def can_credit_now():
    """المستخدم اللي فاتح البرنامج دلوقتي — من غير دخول (اختبار/استيراد) مفيش قفل."""
    from . import audit
    from .models import User
    if not audit.CURRENT: return True
    with db.session() as s: u = s.scalar(select(User).where(User.username == audit.CURRENT)); return u is None or can_credit(u)


def check_customer(name, tax, phone, limit=0):
    if not (name or "").strip(): raise ValueError("الاسم مطلوب")
    if any(c.isalpha() for c in tax or ""): raise ValueError("الرقم الضريبي / القومي لازم أرقام بس")
    if any(c.isalpha() for c in phone or ""): raise ValueError("التليفون فيه حروف")
    if (limit or 0) < 0: raise ValueError("حد الائتمان ماينفعش بالسالب")


def fold(t):
    """نص موحّد للبحث والمقارنة: أ/إ/آ = ا، ى = ي، ة = ه، ومن غير مسافات زيادة."""
    return " ".join(str(t or "").translate(str.maketrans("أإآىةؤئ", "ااايهوي", "\u0640\u064b\u064c\u064d\u064e\u064f\u0650\u0651\u0652")).lower().split())


def customer_warn(cid, name, tax):
    """تنبيه قبل الحفظ (مش منع): اسم أو رقم ضريبي متسجّل قبل كده، أو عدد أرقام غير 9/14."""
    tax = (tax or "").strip(); w = []
    with db.session() as s:
        for n, x in s.execute(select(Customer.name, Customer.tax_id).where(Customer.kind != "export", Customer.id != (cid or 0))):
            if fold(n) == fold(name): w.append(f"• فيه عميل بنفس الاسم: {n}")
            elif tax and x == tax: w.append(f"• الرقم الضريبي ده متسجّل للعميل: {n}")
    d = sum(c.isdigit() for c in tax)
    if tax and d not in (9, 14): w.append(f"• الرقم مكتوب {d} رقم — المفروض 9 للشركة أو 14 للرقم القومي")
    return "\n".join(w[:5])


def bulk_customer_credit(governorate, limit, user="", count_only=False):
    """تحديد حد ائتمان جماعي للعملاء المحليين. governorate فاضي = الكل. بيرجّع العدد."""
    from .models import Customer
    lim = _f(limit)
    if not can_credit_now(): raise ValueError(NO_CREDIT)
    if lim < 0: raise ValueError("حد الائتمان ماينفعش بالسالب")
    n = 0
    with db.session() as s:
        q = s.query(Customer).filter(Customer.kind != "export")
        gov = fold(governorate); cs = [c for c in q.all() if not gov or fold(c.governorate) == gov]     # «اسيوط» = «أسيوط»
        if count_only: return len(cs)
        for c in cs:
            c.credit_limit = lim; n += 1
        s.commit()
    return n


def check_lines(lines):
    """سطور التصريح/الفاتورة: حروف مكان الأرقام، سعر أو كمية بالسالب، وخصم برّه 0–100% — بيترفضوا برسالة بدل ما يتحسبوا صفر في صمت."""
    from .table_reader import is_bad_number
    for l in lines:
        c = (str(l.get("code") or "")).strip()
        if not c: continue
        for k, n in (("boxes", "الكراتين"), ("qty", "الكمية"), ("unit_price", "السعر"), ("discount_pct", "الخصم")):
            v = l.get(k)
            if is_bad_number(v): raise ValueError(f"الصنف {c}: {n} «{v}» مش رقم")
            if _f(v) < 0: raise ValueError(f"الصنف {c}: {n} ماينفعش بالسالب")
        if _f(l.get("discount_pct")) > 100: raise ValueError(f"الصنف {c}: الخصم {_f(l.get('discount_pct')):g}% — لازم من 0 لـ 100")


def calc_line(qty, price, discount_pct=0.0, vat_rate=14.0):
    gross = r2(_f(qty) * _f(price))
    net = r2(gross * (1 - _f(discount_pct) / 100))
    vat = r2(net * _f(vat_rate) / 100)
    return dict(net=net, vat=vat, total=r2(net + vat), gross=gross)


def calc_totals(lines):
    sub = r2(sum(l["gross"] for l in lines)); net = r2(sum(l["net"] for l in lines))
    vat = r2(sum(l["vat"] for l in lines))
    return dict(subtotal=sub, discount=r2(sub - net), net=net, vat=vat, total=r2(net + vat))


def next_number(s, prefix_key="inv_prefix", next_key="inv_next", default_prefix="A-") -> str:
    prefix = (s.get(Setting, prefix_key).value if s.get(Setting, prefix_key) else default_prefix)
    o = s.get(Setting, next_key)
    if o is None:
        o = Setting(key=next_key, value="1"); s.add(o); s.flush()
    n = int(o.value or 1)
    while s.scalar(select(Invoice.id).where(Invoice.number == f"{prefix}{n}")):
        n += 1
    return f"{prefix}{n}", n, o


def save_invoice(data: dict, lines: list, user_name="", invoice_id=None, seen="", reason="", is_admin=False):
    """data: date, customer_id, warehouse_id, payment, notes, status — lines: list of dict (code, qty, unit_price, ...)"""
    if not data.get("customer_id"): raise ValueError("اختار العميل")
    check_lines(lines)
    clean = [l for l in lines if (l.get("code") or "").strip() and _f(l.get("qty")) > 0]
    if not clean: raise ValueError("الفاتورة فاضية — ضيف صنف بكمية")
    from . import seen as _sn
    with db.session() as s:
        _sn.check(s, Invoice, invoice_id, seen)
        if invoice_id:
            inv = s.get(Invoice, invoice_id)
            if inv.status != "مسودة": raise ValueError("الفاتورة دي مش مسودة — مينفعش تتعدّل")
            if inv.delivery_id:                      # فاتورة تبع إذن صرف: الكمية المتعدّلة بتتسجّل وتستنى المراجع والمدير
                from . import qtyreq
                qtyreq.sync(s, inv.delivery_id, clean, reason, user_name, is_admin)
            inv.lines.clear(); s.flush()
        else:
            if (data.get("payment") or "") == "نقدي":          # فاتورة نقدي = بادئة N-
                number, n, cnt = next_number(s, "cashinv_prefix", "cashinv_next", "N-")
            else:
                number, n, cnt = next_number(s)
            inv = Invoice(number=number, created_by=user_name, channel="cash" if (data.get("payment") or "") == "نقدي" else "local"); s.add(inv)
            cnt.value = str(n + 1)
        inv.date = data["date"]; inv.customer_id = data["customer_id"]; inv.warehouse_id = data.get("warehouse_id")
        inv.payment = data.get("payment", "آجل"); inv.notes = data.get("notes", ""); inv.status = data.get("status", "مسودة")
        if inv.status == "نهائية" and getattr(inv, "delivery_id", None):
            from .models import Delivery
            d = s.get(Delivery, inv.delivery_id)
            if d and d.status != "تمت الفوترة":
                inv.status = "مسودة"           # فاتورة إذن تسليم بتبقى نهائية لما المراجعة تعتمدها (أو بعد خروج التصدير)
        calc = []
        for i, l in enumerate(clean, 1):
            vr = 0.0 if inv.currency == "USD" else _f(l.get("vat_rate", 14)); c = calc_line(l["qty"], l["unit_price"], l.get("discount_pct", 0), vr)
            calc.append(c)
            inv.lines.append(InvoiceLine(line_no=i, item_id=l.get("item_id"), code=l["code"].strip(), gs1=l.get("gs1", ""),
                                         description=l.get("description", ""), size=l.get("size", ""), sorting=l.get("sorting", ""),
                                         color=l.get("color", ""), boxes=_f(l.get("boxes")), qty=_f(l["qty"]),
                                         unit_price=_f(l["unit_price"]), discount_pct=_f(l.get("discount_pct")),
                                         net=c["net"], vat_rate=vr, vat=c["vat"], total=c["total"]))
        t = calc_totals(calc)
        inv.subtotal, inv.discount, inv.vat, inv.total = t["subtotal"], t["discount"], t["vat"], t["total"]
        s.flush()
        if inv.status == "نهائية": _post_stock(s, inv, user_name)
        s.commit()
        return inv.id


def set_status(invoice_id, status, user_name=""):
    with db.session() as s:
        inv = s.get(Invoice, invoice_id)
        if inv.status == "ملغاة": raise ValueError("الفاتورة ملغاة بالفعل")
        if status == "ملغاة" and inv.eta_status in ("Valid", "Submitted", "في الانتظار"):
            raise ValueError("الفاتورة دي متبعتة لمصلحة الضرائب (" + inv.eta_status + ").\n"
                             "مينفعش تتلغي من هنا: اعمل لها مرتجع، أو ألغيها من بوابة المصلحة الأول.")
        if status == "ملغاة" and inv.kind == "sale":
            rets = s.scalar(select(func.count(Invoice.id)).where(Invoice.ref_invoice_id == inv.id, Invoice.status != "ملغاة"))
            if rets: raise ValueError("الفاتورة عليها مرتجعات — ألغي المرتجعات الأول")
        was_final = inv.status == "نهائية"
        inv.status = status; s.flush()
        if status == "نهائية" and not was_final: _post_stock(s, inv, user_name)
        if status == "ملغاة" and was_final: _post_stock(s, inv, user_name, reverse=True)
        if status == "ملغاة" and inv.delivery_id:          # الإذن يرجع "معتمد للفوترة" عشان يتفوتر تاني
            from .models import Delivery
            d = s.get(Delivery, inv.delivery_id)
            if d and d.invoice_id == inv.id: d.status = "بانتظار إذن التسليم والفاتورة"; d.invoice_id = None
        s.commit()


def delete_draft(invoice_id):
    with db.session() as s:
        inv = s.get(Invoice, invoice_id)
        if inv.status != "مسودة": raise ValueError("الحذف للمسودات بس — الفاتورة النهائية بتتلغي")
        from .models import Delivery
        if s.scalar(select(func.count(Delivery.id)).where(Delivery.invoice_id == inv.id)): raise ValueError("المسودة دي تبع إذن تسليم — ألغيها من المراجعة أو ألغي الإذن")
        s.delete(inv); s.commit()


def seed_items_if_empty():
    """أول تشغيل: كتالوج الأصناف الجاهز (assets/items_seed.xlsx — 12,933 صنف بباركود GS1) لو جدول الأصناف فاضي"""
    import os
    p = db.resource("assets", "items_seed.xlsx")
    with db.session() as s:
        if s.scalar(select(func.count(Item.id))) or not os.path.exists(p): return 0
    return import_items(p)["new"]


def sync_items_catalog():
    """بيزامن كتالوج الأصناف المرفق (assets/items_seed.xlsx) مع قاعدة البيانات:
    بيقارن بالكود → بيحدّث القديم وبيضيف الجديد (مواصفات التسعير وكله) من غير ما يمسح بياناتك
    (السعر مابيتمسحش لو الملف فاضي). بيشتغل مرة واحدة لكل نسخة كتالوج (مش كل تشغيل) عشان السرعة."""
    import os, hashlib
    p = db.resource("assets", "items_seed.xlsx")
    if not os.path.exists(p): return 0
    try:
        sig = hashlib.md5(open(p, "rb").read()).hexdigest()
    except Exception:
        return 0
    if get_setting("items_catalog_sig", "") == sig:
        return 0                               # نفس الكتالوج اتزامن قبل كده — مفيش داعي
    res = import_items(p)
    set_settings({"items_catalog_sig": sig})
    return res["new"] + res["updated"]


def seed_export_agents_if_empty():
    """أول تشغيل: يضيف وكلاء التصدير الجاهزين (assets/export_agents_seed.tsv) لو مفيش وكلاء تصدير"""
    import os, csv
    from . import export_sales as ex
    p = db.resource("assets", "export_agents_seed.tsv")
    with db.session() as s:
        if s.scalar(select(func.count(Customer.id)).where(Customer.kind == "export")) or not os.path.exists(p): return 0
        n = 0
        with open(p, encoding="utf-8") as f:
            for r in csv.DictReader(f, delimiter="\t"):
                s.add(Customer(name=r["name"].strip(), nickname=r["short"].strip(), kind="export", receiver_type="F",
                               country=r["country"].strip(), country_code=r["cc"].strip() or ex.COUNTRY_CODES.get(r["country"].strip(), ""), address=r["address"].strip(),
                               old_code=r["code"].strip(), notes="يحتاج مراجعة الاسم من الورق" if r.get("check") else ""))
                n += 1
        s.commit()
    return n


def seed_customers_if_empty():
    """أول تشغيل: يضيف العملاء الجاهزين (assets/customers_seed.xlsx) لو جدول العملاء فاضي"""
    import os
    p = db.resource("assets", "customers_seed.xlsx")
    with db.session() as s:
        if s.scalar(select(func.count(Customer.id)).where(Customer.kind != "export")) or not os.path.exists(p): return 0
    return import_customers(p)["new"]


# ------------------------------------------------------------------ استيراد المخازن
def import_warehouses(path):
    """ملف فيه عمود «المخزن» (أو «اسم المخزن»). بيضيف الجديد بس."""
    new = 0
    with db.session() as s:
        have = {w.name for w in s.scalars(select(Warehouse))}
        for row in _rows(path):
            name = _t(next((row[c] for c in ("المخزن", "اسم المخزن", "الاسم") if c in row), None))
            if name and name not in have:
                s.add(Warehouse(name=name)); have.add(name); new += 1
        s.commit()
    return dict(new=new)


# ------------------------------------------------------------------ استيراد / تصدير الفواتير
INVOICE_IMPORT_COLS = ["رقم الفاتورة في الملف", "التاريخ", "العميل", "الرقم الضريبي للعميل", "المخزن", "الدفع",
                       "كود الصنف", "الكراتين", "الكمية م2", "السعر", "الخصم %", "ملاحظات"]


def invoice_template_rows():
    return [["1", f"{dt.date.today():%d/%m/%Y}", "اسم العميل زي ما هو في البرنامج", "", "المخزن الرئيسي", "آجل",
             "كود الصنف", "", "100", "250", "0", ""]]


def _date(v):
    if isinstance(v, dt.datetime): return v.date()
    if isinstance(v, dt.date): return v
    t = _t(v)
    for fmt in ("%Y-%m-%d", "%d/%m/%Y", "%d-%m-%Y", "%Y/%m/%d"):
        try: return dt.datetime.strptime(t, fmt).date()
        except ValueError: pass
    return dt.date.today()


def import_invoices(path, user_name=""):
    """كل صف = سطر صنف. الصفوف اللي ليها نفس «رقم الفاتورة في الملف» بتبقى فاتورة واحدة.
    الفواتير بتدخل «مسودة» بأرقام البرنامج نفسه، عشان تتراجع قبل ما تبقى نهائية."""
    pick = lambda row, *names: next((row[c] for c in names if c in row and row[c] not in (None, "")), None)
    groups, errors = {}, []
    with db.session() as s:
        items = {i.code: i for i in s.scalars(select(Item))}
        custs = list(s.scalars(select(Customer)))
        by_tax = {c.tax_id: c for c in custs if c.tax_id}; by_name = {c.name.strip(): c for c in custs}
        whs = {w.name: w.id for w in s.scalars(select(Warehouse))}
    for n, row in enumerate(_rows(path), start=2):
        key = _t(pick(row, "رقم الفاتورة في الملف", "رقم الفاتورة")) or f"صف{n}"
        code = _t(pick(row, "كود الصنف", "الكود"))
        it = items.get(code)
        if not it: errors.append(f"صف {n}: الصنف «{code}» مش موجود في الأصناف"); continue
        g = groups.get(key)
        if g is None:
            tax = _t(pick(row, "الرقم الضريبي للعميل", "الرقم الضريبي")); name = _t(pick(row, "العميل", "اسم العميل"))
            c = by_tax.get(tax) or by_name.get(name)
            if not c: errors.append(f"صف {n}: العميل «{name or tax}» مش موجود في العملاء"); continue
            g = groups[key] = dict(data=dict(date=_date(pick(row, "التاريخ")), customer_id=c.id,
                                             warehouse_id=whs.get(_t(pick(row, "المخزن"))), payment=_t(pick(row, "الدفع")) or "آجل",
                                             notes=(_t(pick(row, "ملاحظات")) + f" (مستورد من Excel: {key})").strip(), status="مسودة"),
                                   lines=[])
        price = _f(pick(row, "السعر")) or it.price
        g["lines"].append(dict(item_id=it.id, code=it.code, gs1=it.gs1, description=it.name, size=it.size, sorting=it.sorting,
                               color=it.color, boxes=_f(pick(row, "الكراتين")), qty=_f(pick(row, "الكمية م2", "الكمية")),
                               unit_price=price, discount_pct=_f(pick(row, "الخصم %", "الخصم")),
                               vat_rate=_f(get_setting("vat_rate", "14"))))
    created = []
    for key, g in groups.items():
        try: created.append(save_invoice(g["data"], g["lines"], user_name))
        except ValueError as e: errors.append(f"فاتورة {key}: {e}")
    return dict(created=len(created), errors=errors)


INVOICE_HEAD = ["رقم الفاتورة", "التاريخ", "العميل", "الرقم الضريبي للعميل", "المخزن", "الدفع", "الحالة",
                "الإجمالي قبل الخصم", "الخصم", "الضريبة", "الإجمالي", "العملة", "سعر الصرف"]
LINE_HEAD = ["رقم الفاتورة", "م", "كود الصنف", "GS1", "الصنف", "المقاس", "الفرز", "اللون", "الكراتين", "الكمية م2",
             "السعر", "الخصم %", "الصافي", "الضريبة", "الإجمالي"]


def invoices_export_data(invoice_ids):
    """بيرجّع شيتين: الفواتير + بنودها (لتصدير فاتورة واحدة أو أكتر)"""
    from sqlalchemy.orm import selectinload
    with db.session() as s:
        invs = list(s.scalars(select(Invoice).where(db.many(Invoice.id, list(invoice_ids)))
                              .options(selectinload(Invoice.lines), selectinload(Invoice.customer), selectinload(Invoice.warehouse))
                              .order_by(Invoice.date, Invoice.id)))
        heads = [[i.number, f"{i.date:%d/%m/%Y}", i.customer.name, i.customer.tax_id, i.warehouse.name if i.warehouse else "",
                  i.payment, i.status, i.subtotal, i.discount, i.vat, i.total, "دولار" if i.currency == "USD" else "جنيه", i.rate or 1] for i in invs]
        lines = [[i.number, l.line_no, l.code, l.gs1, l.description, l.size, l.sorting, l.color, l.boxes, l.qty,
                  l.unit_price, l.discount_pct, l.net, l.vat, l.total] for i in invs for l in i.lines]
    return heads, lines



# ------------------------------------------------------------------ المخزون
def default_warehouse_id(s):
    return s.scalar(select(Warehouse.id).where(Warehouse.active == True).order_by(Warehouse.id).limit(1))  # noqa


def channel_warehouse_id(s, channel):
    """التصدير بيصرف من «مخزن التصدير»، والمحلي والنقدي من الإنتاج التام."""
    return (channel == "export" and s.scalar(select(func.min(Warehouse.id)).where(Warehouse.kind == "export"))) or default_warehouse_id(s)


def _post_stock(s, inv, user_name="", reverse=False):
    """الفاتورة النهائية بتخصم من المخزن، والمرتجع بيرجّع للمخزن، والإلغاء بيعكس الحركة"""
    if getattr(inv, "delivery_id", None): return      # المخزون اتخصم وقت إذن المخزن
    sign = -1 if inv.kind == "sale" else 1
    if reverse: sign = -sign
    kind = "إلغاء " + ("فاتورة" if inv.kind == "sale" else "مرتجع") if reverse else ("مبيعات" if inv.kind == "sale" else "مرتجع مبيعات")
    wh = inv.warehouse_id or default_warehouse_id(s)
    for l in inv.lines:
        if not l.item_id: continue
        s.add(StockMove(date=inv.date, item_id=l.item_id, warehouse_id=wh, qty=sign * (l.qty or 0), boxes=sign * (l.boxes or 0),
                        kind=kind, invoice_id=inv.id, notes=inv.number, created_by=user_name))


def _counts_only(warehouse_id):
    """المخزن بيتحسب بالعدد/الوزن بس (كل المخازن ما عدا الإنتاج التام اللي ليه كرتونة ومتر)."""
    with db.session() as s: w = s.get(Warehouse, int(warehouse_id)); return bool(w and w.kind and w.kind not in ("finished", "export"))


OPENING_KINDS = ("رصيد أول المدة", "رصيد افتتاحي")


def _stock_of(s, item_id, warehouse_id):
    """(الكمية، العدد/الكراتين) — رصيد الصنف في المخزن دلوقتي."""
    q, b = s.execute(select(func.coalesce(func.sum(StockMove.qty), 0), func.coalesce(func.sum(StockMove.boxes), 0))
                     .where(StockMove.item_id == int(item_id), StockMove.warehouse_id == int(warehouse_id))).one()
    return round(float(q or 0), 4), round(float(b or 0), 4)


def take_out(s, item_id, warehouse_id, qty, boxes, only=None):
    """اللي هيخرج من المخزن (أرقام موجبة) — ممنوع يعدّي الرصيد. بيرجّع (الكمية، الكراتين) بعد التكملة:
    مخازن العدد: الكمية = العدد. الإنتاج التام: لو اتكتب كراتين بس، المتر بينزل بنسبتها من رصيد الصنف (والعكس)."""
    only = _counts_only(warehouse_id) if only is None else only
    qty = abs(_f(qty)); boxes = abs(_f(boxes)); bq, bb = _stock_of(s, item_id, warehouse_id)
    code = s.scalar(select(Item.code).where(Item.id == int(item_id))) or item_id
    if only:
        n = boxes or qty; bal = min(bq, bb) if bb and bq else (bq or bb)
        if n > bal + 1e-4: raise ValueError(f"رصيد الصنف {code} في المخزن {bal:,.2f} بس — مينفعش يخرج {n:,.2f}")
        return (qty or boxes), (boxes or qty)
    if boxes > bb + 1e-4: raise ValueError(f"رصيد الصنف {code} في المخزن {bb:,.2f} كرتونة بس — مينفعش يخرج {boxes:,.2f}")
    if qty > bq + 1e-4 and (not boxes or bq > 0): raise ValueError(f"رصيد الصنف {code} في المخزن {bq:,.2f} م² بس — مينفعش يخرج {qty:,.2f} م²")
    if boxes and not qty and bq > 0: qty = r3(bq * boxes / bb)
    elif qty and not boxes and bb > 0: boxes = r2(bb * qty / bq)
    return qty, boxes


def pair_up(s, item_id, qty, boxes):
    """إضافة للتام/التصدير بالكراتين بس: الأمتار بتتحسب من متر الكرتونة (والعكس)."""
    if (not qty) == (not boxes): return qty, boxes
    m = s.scalar(select(Item.meters_per_box).where(Item.id == int(item_id))) or 0
    if m <= 0: return qty, boxes
    return (r3(boxes * m), boxes) if not qty else (qty, r3(qty / m))


def put_opening(s, item_id, warehouse_id, qty, boxes, date, notes="رصيد أول المدة", user_name="", kind="رصيد أول المدة"):
    """رصيد أول المدة رقم واحد لكل صنف في المخزن: لو متسجّل قبل كده الجديد بيحل محل القديم (مش بيتجمع عليه). بيرجّع القديم أو None."""
    qty = _f(qty); boxes = _f(boxes)
    if qty < 0 or boxes < 0: raise ValueError("رصيد أول المدة ماينفعش بالسالب")
    if not qty and not boxes: raise ValueError("اكتب الكمية")
    if _counts_only(warehouse_id): qty = qty or boxes; boxes = boxes or qty
    else: qty, boxes = pair_up(s, item_id, qty, boxes)
    olds = s.scalars(select(StockMove).where(StockMove.item_id == int(item_id), StockMove.warehouse_id == int(warehouse_id),
                                             StockMove.kind.in_(OPENING_KINDS)).order_by(StockMove.id)).all()
    other = next((o for o in olds if o.date and o.date.year != date.year), None)
    if other: raise ValueError(f"الصنف له رصيد أول المدة سنة {other.date.year} ورصيده مكمّل منه — لو عايز تغيّره امسح القديم الأول")
    oq = sum(float(o.qty or 0) for o in olds); ob = sum(float(o.boxes or 0) for o in olds); bq, bb = _stock_of(s, item_id, warehouse_id)
    if olds and (bq - oq + qty < -1e-3 or bb - ob + boxes < -1e-3): raise ValueError("الصنف اتصرف منه أكتر من الرصيد الجديد — هيبقى بالسالب")
    if not olds:
        s.add(StockMove(date=date, item_id=int(item_id), warehouse_id=int(warehouse_id), qty=qty, boxes=boxes, kind=kind, notes=notes, created_by=user_name)); s.flush(); return None
    m = olds[0]; m.date = date; m.qty = qty; m.boxes = boxes; m.notes = notes; m.created_by = user_name or m.created_by
    if len(olds) > 1:
        from sqlalchemy import delete
        s.execute(delete(StockMove).where(StockMove.id.in_([o.id for o in olds[1:]])))
    s.flush(); return oq, ob


def strict_date(v, default):
    """تاريخ من ملف: فاضي = الافتراضي، ومكتوب غلط = خطأ (مش بيتغيّر من غير ما حد ياخد باله)."""
    if v in (None, ""): return default
    if isinstance(v, dt.datetime): return v.date()
    if isinstance(v, dt.date): return v
    t = _t(v).split(" ")[0]
    for fmt in ("%Y-%m-%d", "%d/%m/%Y", "%d-%m-%Y", "%Y/%m/%d"):
        try: return dt.datetime.strptime(t, fmt).date()
        except ValueError: pass
    raise ValueError(f"التاريخ «{_t(v)}» مش مفهوم — اكتبه سنة-شهر-يوم")


def add_stock_move(item_id, warehouse_id, qty, boxes=0.0, kind="وارد", date=None, notes="", user_name="",
                   supplier="", ref_no="", unit_cost=0.0):
    """إضافة رصيد يدوي: «رصيد افتتاحي» / «وارد» / «تسوية» (التسوية ممكن تكون بالسالب).
    supplier/ref_no/unit_cost = بيانات إذن المخازن اللي بتتورّد من موردين."""
    if not item_id or not warehouse_id: raise ValueError("اختار الصنف والمخزن")
    if not _f(qty) and not _f(boxes): raise ValueError("اكتب الكمية")
    qty = _f(qty); boxes = _f(boxes); only = _counts_only(warehouse_id)
    if only: qty = qty or boxes; boxes = boxes or qty       # مخازن الخامات والقطع: الكمية = العدد (التكاليف بتقرا من الكمية)
    if qty * boxes < 0: raise ValueError("الكمية والكراتين لازم يبقوا الاتنين وارد أو الاتنين منصرف")
    if kind in OPENING_KINDS:
        with db.session() as s: put_opening(s, item_id, warehouse_id, qty, boxes, date or dt.date.today(), notes, user_name, kind); s.commit()
        return
    with db.session() as s:
        if not only and qty >= 0 and boxes >= 0: qty, boxes = pair_up(s, item_id, qty, boxes)
        if qty < 0 or boxes < 0: qty, boxes = (-x for x in take_out(s, item_id, warehouse_id, qty, boxes, only))
        m = StockMove(date=date or dt.date.today(), item_id=item_id, warehouse_id=warehouse_id, qty=_f(qty), boxes=_f(boxes),
                      kind=kind, notes=notes, created_by=user_name,
                      supplier=(supplier or "").strip(), ref_no=(ref_no or "").strip(), unit_cost=_f(unit_cost)); s.add(m); s.commit(); return m.id


def warehouses(active_only=True) -> list[dict]:
    """قائمة المخازن [{id, name}]."""
    with db.session() as s:
        st = select(Warehouse).order_by(Warehouse.id)
        if active_only: st = st.where(Warehouse.active == True)  # noqa
        return [dict(id=w.id, name=w.name) for w in s.scalars(st)]


def _item_id_by_code(s, code):
    return s.scalar(select(Item.id).where(Item.code == code))


def move_over(s, iid, from_wh, to_wh, qty, boxes, user_name, d, notes=""):
    """حركتين مربوطتين جوه نفس الحركة: صادر من المصدر ووارد للهدف. بيرجّع الأمتار اللي خرجت."""
    src, dst = _counts_only(from_wh), _counts_only(to_wh); oq, ob = take_out(s, iid, from_wh, qty, boxes, src)
    n = ob or oq; iq, ib = (n, n) if dst else ((0.0, n) if src else (oq, ob))       # مخزن العدد: الكمية = العدد
    from .costing import avg_of
    cost = avg_of(s, iid, int(from_wh)) if src and dst else 0.0                    # تكلفة الصنف بتتنقل معاه
    nt = (notes or "").strip() or "تحويل بين المخازن"
    s.add(StockMove(date=d, item_id=iid, warehouse_id=int(from_wh), qty=-oq, boxes=-ob, kind="تحويل صادر", notes=nt, created_by=user_name))
    s.add(StockMove(date=d, item_id=iid, warehouse_id=int(to_wh), qty=iq, boxes=ib, unit_cost=cost, kind="تحويل وارد", notes=nt, created_by=user_name))
    return oq


def transfer_stock(item_code, from_wh, to_wh, qty, boxes=0.0, user_name="", date=None, notes=""):
    """تحويل بين المخازن: بيطلّع من المخزن المصدر (سالب) ويدخل المخزن الهدف (موجب) بنفس الكمية — حركتين مربوطتين.
    بيتأكد إن الرصيد في المصدر يكفي."""
    qty = _f(qty); boxes = _f(boxes)
    if not item_code: raise ValueError("اختار الصنف")
    if not from_wh or not to_wh: raise ValueError("اختار المخزن المصدر والهدف")
    if int(from_wh) == int(to_wh): raise ValueError("المخزن المصدر والهدف لازم يكونوا مختلفين")
    if qty <= 0 and boxes <= 0: raise ValueError("اكتب الكمية")
    with db.session() as s:
        iid = _item_id_by_code(s, str(item_code).strip()) or (item_code if isinstance(item_code, int) and s.get(Item, item_code) else None)
        if not iid: raise ValueError(f"الصنف «{item_code}» مش موجود")
        from .trreq import _needs
        if _needs(s, from_wh, to_wh): raise ValueError("التحويل من أو إلى مخزن التصدير لازم طلب وموافقة المبيعات المحلية والتصدير")
        move_over(s, iid, from_wh, to_wh, qty, boxes, user_name, date or dt.date.today(), notes); s.commit()
    try:
        from .hr import log_action
        log_action("تحويل مخزون", str(item_code), f"{qty:,.2f} م² من مخزن {from_wh} إلى {to_wh}", user_name or None)
    except Exception:
        pass


def stocktake_rows(warehouse_id, q=""):
    """صفوف الجرد: كل صنف له رصيد في المخزن + الرصيد الدفتري الحالي (عشان يكتب الفعلي جنبه)."""
    rows = stock_balances(warehouse_id=warehouse_id, q=q, only_nonzero=False)
    if warehouse_id and _counts_only(warehouse_id):                  # مخزن بالعدد: الدفتري هو نفس الرصيد اللي ظاهر في «أرصدة المخزن»
        return [dict(item_id=r[0], code=r[1], name=r[2], size=r[3], sorting=r[4], system_qty=r2(r[7] or r[6])) for r in rows]
    return [dict(item_id=r[0], code=r[1], name=r[2], size=r[3], sorting=r[4], system_qty=r2(r[6])) for r in rows]


def toggle_warehouse(wid, user_name=""):
    """تفعيل/تعطيل مخزن. المخزن اللي فيه رصيد مايتعطلش (كان بيختفي من الفواتير والتحويل والرصيد لسه جواه)."""
    with db.session() as s:
        w = s.get(Warehouse, int(wid))
        if not w: raise ValueError("المخزن مش موجود")
        if w.active:
            n = sum(1 for q, b in s.execute(select(func.sum(StockMove.qty), func.sum(StockMove.boxes)).where(StockMove.warehouse_id == w.id).group_by(StockMove.item_id)) if abs(q or 0) > .001 or abs(b or 0) > .001)
            if n: raise ValueError(f"«{w.name}» فيه رصيد لـ {n:,} صنف — حوّل الرصيد أو سوّيه بجرد الأول، وبعدين عطّله")
        w.active = not w.active; s.commit(); on, nm = w.active, w.name
    from . import audit
    audit.log(user_name, "تفعيل مخزن" if on else "تعطيل مخزن", nm); return on


def rename_warehouse(wid, name, user_name=""):
    name = (name or "").strip()
    if not name: raise ValueError("اكتب اسم المخزن")
    with db.session() as s:
        w = s.get(Warehouse, int(wid))
        if not w: raise ValueError("المخزن مش موجود")
        if s.scalar(select(Warehouse.id).where(Warehouse.name == name, Warehouse.id != w.id)): raise ValueError("فيه مخزن تاني بنفس الاسم")
        old = w.name; w.name = name; s.commit()
    from . import audit
    audit.log(user_name, "تغيير اسم مخزن", old, name)


def r4(x): return round(float(x or 0), 4)


def post_stocktake(warehouse_id, counts, user_name="", date=None, by_boxes=False):
    """ترحيل الجرد: counts = {item_id: counted_qty}. بيعمل حركة تسوية بفرق (الفعلي − الدفتري) لكل صنف اختلف.
    بيرجّع عدد الأصناف اللي اتسوّت وإجمالي الفرق."""
    if not warehouse_id: raise ValueError("اختار المخزن")
    d = date or dt.date.today(); n = 0; total_diff = 0.0; only = _counts_only(warehouse_id)
    with db.session() as s:
        for iid, counted in (counts or {}).items():
            counted = _f(counted)
            if counted < 0: raise ValueError("الرصيد الفعلي ماينفعش بالسالب")
            if only:                                                # العدد والكمية يتظبطوا سوا على الفعلي
                bq, bb = (r2(x) for x in s.execute(select(func.coalesce(func.sum(StockMove.qty), 0), func.coalesce(func.sum(StockMove.boxes), 0)).where(StockMove.item_id == int(iid), StockMove.warehouse_id == int(warehouse_id))).one())
                book = bb or bq; diff = r2(counted - book)
                if abs(diff) < 0.0001: continue
                s.add(StockMove(date=d, item_id=int(iid), warehouse_id=int(warehouse_id), qty=r2(counted - bq), boxes=r2(counted - bb), kind="تسوية جرد", notes=f"جرد: الفعلي {counted:,.2f} − الدفتري {book:,.2f}", created_by=user_name))
                n += 1; total_diff += diff; continue
            if by_boxes:                                            # الإنتاج التام بيتعد بالكرتونة، والمتر بيتظبط معاها
                bq, bb = _stock_of(s, iid, warehouse_id); diff = r3(counted - bb)
                if abs(diff) < 0.0001: continue
                mpb = float(s.scalar(select(Item.meters_per_box).where(Item.id == int(iid))) or 0)
                q = counted * mpb if mpb > 0 else bq * counted / bb if bb > 0 else 0
                s.add(StockMove(date=d, item_id=int(iid), warehouse_id=int(warehouse_id), qty=r3(q - bq), boxes=diff, kind="تسوية جرد", notes=f"جرد بالكرتونة: الفعلي {counted:,g} − الدفتري {bb:,g}", created_by=user_name))
                n += 1; total_diff += diff; continue
            book = r4(s.scalar(select(func.coalesce(func.sum(StockMove.qty), 0)).where(StockMove.item_id == int(iid), StockMove.warehouse_id == int(warehouse_id))))      # 4 خانات: التقريب لخانتين كان بيسيب كسر بالسالب
            diff = r4(counted - book)
            if abs(diff) < 0.0001: continue
            mpb = float(s.scalar(select(Item.meters_per_box).where(Item.id == int(iid))) or 0)       # الكراتين بتتظبط مع المتر
            bdiff = r4(counted / mpb - _stock_of(s, iid, warehouse_id)[1]) if mpb > 0 else 0
            s.add(StockMove(date=d, item_id=int(iid), warehouse_id=int(warehouse_id), qty=diff, boxes=bdiff,
                            kind="تسوية جرد", notes=f"جرد: الفعلي {counted:,.2f} − الدفتري {book:,.2f}", created_by=user_name))
            n += 1; total_diff += diff
        s.commit()
    try:
        from .hr import log_action
        log_action("جرد مخزن", str(warehouse_id), f"تسوية {n} صنف — صافي الفرق {total_diff:,.2f} {'عدد' if only else 'كرتونة' if by_boxes else 'م²'}", user_name or None)
    except Exception:
        pass
    return dict(adjusted=n, total_diff=r2(total_diff))


def stock_balances(warehouse_id=None, q="", only_nonzero=True):
    """[(item_id, code, name, size, sorting, warehouse, qty, boxes)]"""
    with db.session() as s:
        sel = (select(Item.id, Item.code, Item.name, Item.size, Item.sorting, Warehouse.name,
                      func.sum(StockMove.qty), func.sum(StockMove.boxes))
               .join(Item, StockMove.item_id == Item.id).join(Warehouse, StockMove.warehouse_id == Warehouse.id)
               .group_by(Item.id, Item.code, Item.name, Item.size, Item.sorting, Warehouse.name)
               .order_by(Item.code, Warehouse.name))
        if warehouse_id: sel = sel.where(StockMove.warehouse_id == warehouse_id)
        if q: sel = sel.where(db.hit(q, Item.code) | db.hit(q, Item.name) | db.hit(q, Item.gs1))
        rows = [tuple(r) for r in s.execute(sel)]
    if only_nonzero: rows = [r for r in rows if abs(r[6] or 0) > 0.0001 or abs(r[7] or 0) > 0.0001]
    return [r[:6] + (r2(r[6]), r2(r[7])) for r in rows]


def item_cost_profit(q="") -> list[dict]:
    """تكلفة وربحية الأصناف: لكل صنف التكلفة/م والسعر/م وهامش الربح، والرصيد الحالي وقيمته بالتكلفة والبيع.
    تقرير للعرض فقط — من بيانات الأصناف والأرصدة الموجودة."""
    with db.session() as s:
        bal = (select(StockMove.item_id, func.coalesce(func.sum(StockMove.qty), 0).label("q"))
               .group_by(StockMove.item_id).subquery())
        sel = (select(Item.code, Item.name, Item.size, Item.sorting, Item.cost, Item.price, func.coalesce(bal.c.q, 0))
               .outerjoin(bal, bal.c.item_id == Item.id).where(Item.active == True).order_by(Item.code))  # noqa
        if q: sel = sel.where(db.hit(q, Item.code) | db.hit(q, Item.name))
        rows = s.execute(sel).all()
    out = []
    for code, name, size, sorting, cost, price, qty in rows:
        cost = r2(cost); price = r2(price); qty = r2(qty)
        known = cost > 0                                     # من غير تكلفة مفيش ربح يتحسب — كانت بتطلع 100%
        profit = r2(price - cost) if known else None; margin = (r2(profit / price * 100) if price else 0) if known else None
        out.append(dict(code=code, name=name, size=size or "", sorting=sorting or "",
                        cost=cost if known else None, price=price, profit=profit, margin=margin, qty=qty,
                        stock_cost=r2(qty * cost) if known else None, stock_sale=r2(qty * price), stock_profit=r2(qty * profit) if known else None))
    return out


def low_stock() -> list[dict]:
    """الأصناف اللي ليها «حد طلب» ورصيدها (كل المخازن) أقل منه"""
    with db.session() as s:
        bal = (select(StockMove.item_id, func.coalesce(func.sum(StockMove.qty), 0).label("q"), func.coalesce(func.sum(StockMove.boxes), 0).label("b"))
               .group_by(StockMove.item_id).subquery())
        rows = s.execute(select(Item.id, Item.code, Item.name, Item.size, Item.sorting, Item.min_stock, func.coalesce(bal.c.q, 0), func.coalesce(bal.c.b, 0))
                         .outerjoin(bal, bal.c.item_id == Item.id).where(Item.min_stock > 0, Item.active == True))  # noqa
        out = [dict(id=r[0], code=r[1], name=r[2], size=r[3], sorting=r[4], min=r2(r[5]), qty=r2(r[6]), boxes=r2(r[7]), short=r2(r[5] - r[6]))
               for r in rows if (r[6] or 0) < r[5]]
    return sorted(out, key=lambda x: -x["short"])


def item_balance(item_id, warehouse_id=None):
    with db.session() as s:
        sel = select(func.coalesce(func.sum(StockMove.qty), 0)).where(StockMove.item_id == item_id)
        if warehouse_id: sel = sel.where(StockMove.warehouse_id == warehouse_id)
        return r2(s.scalar(sel))


def stock_moves(item_code="", warehouse_id=None, d1=None, d2=None):
    with db.session() as s:
        sel = (select(StockMove.date, Item.code, Item.name, Warehouse.name, StockMove.kind, StockMove.qty, StockMove.boxes,
                      StockMove.notes, StockMove.created_by)
               .join(Item, StockMove.item_id == Item.id).join(Warehouse, StockMove.warehouse_id == Warehouse.id)
               .order_by(StockMove.date, StockMove.id))
        if item_code: sel = sel.where(Item.code == item_code)
        if warehouse_id: sel = sel.where(StockMove.warehouse_id == warehouse_id)
        if d1: sel = sel.where(StockMove.date >= d1)
        if d2: sel = sel.where(StockMove.date <= d2)
        return [tuple(r) for r in s.execute(sel.limit(20000))]


def import_stock(path, kind="رصيد افتتاحي", user_name=""):
    """ملف فيه: كود الصنف، المخزن، الكمية م2 (واختياري الكراتين). المخزن الفاضي = المخزن الرئيسي."""
    pick = lambda row, *names: next((row[c] for c in names if c in row and row[c] not in (None, "")), None)
    added, errors = 0, []; seen = set()
    with db.session() as s:
        items = {i.code: i.id for i in s.scalars(select(Item))}
        whs = {w.name: w.id for w in s.scalars(select(Warehouse))}; dflt = default_warehouse_id(s)
        for n, row in enumerate(_rows(path), start=2):
            code = _t(pick(row, "كود الصنف", "الكود")); iid = items.get(code)
            if not iid: errors.append(f"صف {n}: الصنف «{code}» مش موجود"); continue
            wn = _t(pick(row, "المخزن")); wid = whs.get(wn) if wn else dflt
            if not wid: errors.append(f"صف {n}: المخزن «{wn}» مش موجود"); continue
            qty, boxes = _f(pick(row, "الكمية م2", "الكمية", "الرصيد")), _f(pick(row, "الكراتين"))
            if not qty and not boxes: continue
            try:
                if qty < 0 or boxes < 0: raise ValueError("الكمية بالسالب")
                day = strict_date(pick(row, "التاريخ"), dt.date.today())
                if kind in OPENING_KINDS:
                    if (iid, wid) in seen: raise ValueError("الصنف مكرر في الملف لنفس المخزن")
                    seen.add((iid, wid)); put_opening(s, iid, wid, qty, boxes, day, _t(pick(row, "ملاحظات")), user_name, kind)
                else: s.add(StockMove(date=day, item_id=iid, warehouse_id=wid, qty=qty, boxes=boxes, kind=kind, notes=_t(pick(row, "ملاحظات")), created_by=user_name))
            except ValueError as e: errors.append(f"صف {n}: {code}: {e}"); continue
            added += 1
        s.commit()
    return dict(added=added, errors=errors)


STOCK_IMPORT_COLS = ["كود الصنف", "المخزن", "الكمية م2", "الكراتين", "التاريخ", "ملاحظات"]


# ------------------------------------------------------------------ المرتجعات
def returnable_lines(invoice_id):
    """بنود الفاتورة الأصلية مع الكمية اللي لسه ممكن ترجع"""
    with db.session() as s:
        inv = s.get(Invoice, invoice_id)
        if inv is None or inv.kind != "sale": raise ValueError("اختار فاتورة مبيعات")
        if inv.status != "نهائية": raise ValueError("المرتجع بيتعمل على فاتورة نهائية بس")
        done = {}
        for r in s.scalars(select(Invoice).where(Invoice.ref_invoice_id == inv.id, Invoice.status != "ملغاة")):
            for l in r.lines: done[l.code] = done.get(l.code, 0) + l.qty
        out = []
        for l in inv.lines:
            used = min(l.qty, done.get(l.code, 0)); done[l.code] = done.get(l.code, 0) - used; left = r3(l.qty - used)
            out.append(dict(line_id=l.id, item_id=l.item_id, code=l.code, gs1=l.gs1, description=l.description, size=l.size,
                            sorting=l.sorting, color=l.color, sold=l.qty, left=max(0.0, left), unit_price=l.unit_price,
                            discount_pct=l.discount_pct, vat_rate=l.vat_rate,
                            boxes_per_m=(l.boxes / l.qty) if l.qty else 0))
        return dict(number=inv.number, customer_id=inv.customer_id, customer=inv.customer.name, warehouse_id=inv.warehouse_id,
                    payment=inv.payment, date=inv.date, eta_status=inv.eta_status, lines=out)


def create_return(invoice_id, qtys: dict, user_name="", date=None, notes="", status="مسودة", return_id=None):
    """qtys: {line_id: الكمية المرتجعة}. المرتجع بياخد أسعار وخصم الفاتورة الأصلية."""
    info = returnable_lines(invoice_id)
    if date and info.get("date") and date < info["date"]: raise ValueError(f"تاريخ المرتجع قبل تاريخ الفاتورة ({info['date']:%d/%m/%Y})")
    lines = []
    for l in info["lines"]:
        q = _f(qtys.get(l["line_id"]))
        if q <= 0: continue
        if return_id is None and q > l["left"] + 0.0001:
            raise ValueError(f"الصنف {l['code']}: المتاح للمرتجع {l['left']:g} بس")
        lines.append(dict(item_id=l["item_id"], code=l["code"], gs1=l["gs1"], description=l["description"], size=l["size"],
                          sorting=l["sorting"], color=l["color"], boxes=r2(q * l["boxes_per_m"]), qty=q,
                          unit_price=l["unit_price"], discount_pct=l["discount_pct"], vat_rate=l["vat_rate"]))
    if not lines: raise ValueError("اكتب كمية مرتجعة لصنف واحد على الأقل")
    clean = [l for l in lines]
    with db.session() as s:
        if return_id:
            ret = s.get(Invoice, return_id)
            if ret.status != "مسودة": raise ValueError("المرتجع ده مش مسودة")
            ret.lines.clear(); s.flush()
        else:
            number, n, cnt = next_number(s, "ret_prefix", "ret_next", "R-")
            ret = Invoice(number=number, created_by=user_name, kind="return", ref_invoice_id=invoice_id); s.add(ret)
            cnt.value = str(n + 1)
        ret.date = date or dt.date.today(); ret.customer_id = info["customer_id"]; ret.warehouse_id = info["warehouse_id"]
        src = s.get(Invoice, invoice_id); ret.channel, ret.currency, ret.rate = src.channel, src.currency, src.rate      # مرتجع الدولار دولار
        ret.payment = info["payment"]; ret.notes = notes or f"مرتجع من الفاتورة {info['number']}"; ret.status = status
        calc = []
        for i, l in enumerate(clean, 1):
            c = calc_line(l["qty"], l["unit_price"], l["discount_pct"], l["vat_rate"]); calc.append(c)
            ret.lines.append(InvoiceLine(line_no=i, net=c["net"], vat=c["vat"], total=c["total"], **l))
        t = calc_totals(calc)
        ret.subtotal, ret.discount, ret.vat, ret.total = t["subtotal"], t["discount"], t["vat"], t["total"]
        s.flush()
        if status == "نهائية": _post_stock(s, ret, user_name)
        s.commit(); return ret.id


# ------------------------------------------------------------------ الفاتورة الإلكترونية (طابور وسيط التوقيع)
ETA_QUEUED = "في الانتظار"


def queue_eta(invoice_ids):
    """بيعلّم الفواتير إنها «في الانتظار» — وسيط التوقيع على جهاز التوكن بيلقطها ويبعتها"""
    ok, errors = 0, []
    with db.session() as s:
        for iid in invoice_ids:
            inv = s.get(Invoice, iid)
            if inv.status != "نهائية":
                errors.append(f"{inv.number}: لسه مش نهائية" + (" — مستنية المراجعة في المالية" if getattr(inv, "delivery_id", None) else "")); continue
            if inv.eta_status in ("Valid", "Submitted", ETA_QUEUED): errors.append(f"{inv.number}: حالتها {inv.eta_status}"); continue
            if inv.kind == "return":
                ref = inv.ref_invoice
                if not ref or ref.eta_status != "Valid" or not ref.eta_uuid:
                    errors.append(f"{inv.number}: الفاتورة الأصلية {ref.number if ref else ''} لازم تكون Valid عند المصلحة الأول"); continue
            _fill_gs1_from_catalog(s, inv)
            missing = [l.code for l in inv.lines if not (l.gs1 or "").strip()]
            if missing: errors.append(f"{inv.number}: أصناف من غير كود GS1: {', '.join(missing[:5])} — دوس «تعديل GS1» وكمّلها"); continue
            inv.eta_status = ETA_QUEUED; inv.eta_error = ""; ok += 1
        s.commit()
    return dict(queued=ok, errors=errors)


ETA_REJECTED = ("Invalid", "Rejected", "Error")


def eta_target() -> dict:
    """الشركة والبيئة اللي الإرسال رايح عليها (بيتحدد من صفحة «الفواتير الإلكترونية» ووسيط التوقيع بيمشي عليه)"""
    return dict(company=get_setting("eta_target_company", ""), env=get_setting("eta_target_env", "preprod") or "preprod")


def set_eta_target(company: str, env: str, user=None):
    if env not in ("preprod", "prod"): raise ValueError("البيئة لازم تجريبي أو فعلي")
    if env == "prod" and user is not None and not can(user, "eta_live"):
        raise PermissionError("مالكش صلاحية الإرسال الفعلي — اسأل مدير النظام")
    set_settings({"eta_target_company": company or "", "eta_target_env": env})


def record_eta_sent(items, env, source="app"):
    """بيسجّل/بيحدّث إرسال فواتير في سجل الإرسال الموحّد (EtaSendLog) — من البرنامج أو من ملف Excel.
    items: iterable of dict(number, kind='local'/'export'/'return', total, status='Submitted'/'Valid').
    بيطابق بالرقم + البيئة (upsert) عشان إعادة الإرسال ماتتعدّش مرتين. بيرجّع عدد الجديد."""
    now = dt.datetime.now(); today = now.date(); added = 0
    with db.session() as s:
        for it in items:
            num = str(it.get("number") or "").strip()
            status = (it.get("status") or "Submitted")
            if not num or status not in ("Submitted", "Valid"): continue
            row = s.scalar(select(EtaSendLog).where(EtaSendLog.number == num, EtaSendLog.env == env))
            if row:
                row.status = status; row.source = source                # يوم الإرسال الأصلي مابيتغيرش مع تحديث الحالة
                if it.get("kind"): row.kind = it["kind"]
                if it.get("total") is not None: row.total = float(it["total"] or 0)
            else:
                s.add(EtaSendLog(number=num, kind=(it.get("kind") or "local"), env=env, status=status,
                                 total=float(it.get("total") or 0), source=source, sent_at=now, day=today)); added += 1
        s.commit()
    return added


def eta_dashboard(env: str, day=None) -> dict:
    """أرقام صفحة الفواتير الإلكترونية. العدّادات اللي بتخص الإرسال بتتحسب من سجل الإرسال الموحّد
    (EtaSendLog) عشان تشتغل سواء الإرسال من البرنامج أو من ملف Excel؛ وحالات المراجعة/الانتظار من الفواتير."""
    day = day or dt.date.today()
    with db.session() as s:
        lcnt = lambda *w: s.scalar(select(func.count(EtaSendLog.id)).where(EtaSendLog.env == env, EtaSendLog.status.notin_(("Rejected", "Error")), *w)) or 0
        lsum = lambda *w: float(s.scalar(select(func.coalesce(func.sum(EtaSendLog.total), 0)).where(EtaSendLog.env == env, EtaSendLog.status.notin_(("Rejected", "Error")), *w)) or 0)
        today = (EtaSendLog.day == day)
        cnt = lambda *w: s.scalar(select(func.count(Invoice.id)).where(Invoice.status == "نهائية", *w)) or 0
        return dict(
            sent_today=lcnt(today),
            today_total=lcnt(),                                   # إجمالي الفواتير المُرسلة على البيئة
            today_value=lsum(today),                              # قيمة اللي اتبعت النهاردة
            today_local=lcnt(today, EtaSendLog.kind == "local"),
            today_export=lcnt(today, EtaSendLog.kind == "export"),
            sent=lcnt(),                                          # إجمالي المُرسل
            submitted=lcnt(EtaSendLog.status == "Submitted"),
            pending=cnt(Invoice.eta_status.in_(["", ETA_QUEUED, "جاري الإرسال"])),
            valid=lcnt(EtaSendLog.status == "Valid"),
            rejected=cnt(Invoice.eta_status.in_(ETA_REJECTED)),
        )


def eta_counts():
    with db.session() as s:
        return dict(s.execute(select(Invoice.eta_status, func.count(Invoice.id)).where(Invoice.eta_status != "")
                              .group_by(Invoice.eta_status)).all())


# ------------------------------------------------------------------ التقارير
REPORTS = ["تقرير آخر اليوم (بالوردية)", "تقرير تسليم الوردية", "مقارنة شهرية", "الأصناف الأكتر والأقل مبيعاً", "كشف حساب عميل",
           "نقص المخزون (تحت حد الطلب)", "المبيعات اليومية", "المبيعات حسب العميل", "المبيعات حسب الصنف", "المرتجعات", "أرصدة المخزون",
           "حركة صنف", "الفاتورة الإلكترونية"]


def report(name, d1, d2, warehouse_id=None, item_code=""):
    """بيرجّع (العناوين, الصفوف, سطر الإجمالي أو None)"""
    from . import reports2
    if name in reports2.NAMES: return reports2.run(name, d1, d2, warehouse_id, item_code)
    from sqlalchemy.orm import selectinload
    with db.session() as s:
        base = select(Invoice).where(Invoice.date >= d1, Invoice.date <= d2, Invoice.status == "نهائية")
        if warehouse_id: base = base.where(Invoice.warehouse_id == warehouse_id)
        invs = list(s.scalars(base.options(selectinload(Invoice.lines), selectinload(Invoice.customer))))
    sales = [i for i in invs if i.kind == "sale"]; rets = [i for i in invs if i.kind == "return"]
    if name == "المبيعات اليومية":
        days = {}
        for i in invs:
            d = days.setdefault(i.date, [0, 0.0, 0.0, 0.0, 0.0])
            if i.kind == "sale": d[0] += 1; d[1] += i.subtotal - i.discount; d[2] += i.vat; d[3] += i.total
            else: d[4] += i.total
        rows = [[f"{k:%d/%m/%Y}", v[0], r2(v[1]), r2(v[2]), r2(v[3]), r2(v[4]), r2(v[3] - v[4])] for k, v in sorted(days.items())]
        head = ["اليوم", "عدد الفواتير", "الصافي قبل الضريبة", "الضريبة", "إجمالي المبيعات", "المرتجعات", "الصافي بعد المرتجعات"]
        tot = ["الإجمالي"] + [r2(sum(r[c] for r in rows)) for c in range(1, 7)]
        return head, rows, tot
    if name == "المبيعات حسب العميل":
        by = {}
        for i in invs:
            d = by.setdefault(i.customer.name, [i.customer.tax_id, 0, 0.0, 0.0])
            if i.kind == "sale": d[1] += 1; d[2] += i.total
            else: d[3] += i.total
        rows = sorted(([k, v[0], v[1], r2(v[2]), r2(v[3]), r2(v[2] - v[3])] for k, v in by.items()), key=lambda r: -r[5])
        head = ["العميل", "الرقم الضريبي", "عدد الفواتير", "المبيعات", "المرتجعات", "الصافي"]
        return head, rows, ["الإجمالي", "", sum(r[2] for r in rows), r2(sum(r[3] for r in rows)), r2(sum(r[4] for r in rows)), r2(sum(r[5] for r in rows))]
    if name == "المبيعات حسب الصنف":
        by = {}
        for i in invs:
            for l in i.lines:
                d = by.setdefault(l.code, [l.description, l.size, 0.0, 0.0, 0.0])
                if i.kind == "sale": d[2] += l.qty; d[4] += l.net
                else: d[3] += l.qty; d[4] -= l.net
        rows = sorted(([k, v[0], v[1], r2(v[2]), r2(v[3]), r2(v[2] - v[3]), r2(v[4])] for k, v in by.items()), key=lambda r: -r[6])
        head = ["كود الصنف", "الصنف", "المقاس", "الكمية المباعة م2", "المرتجع م2", "الصافي م2", "القيمة قبل الضريبة"]
        return head, rows, ["الإجمالي", "", ""] + [r2(sum(r[c] for r in rows)) for c in range(3, 7)]
    if name == "المرتجعات":
        with db.session() as s:
            refs = {i.id: i.number for i in s.scalars(select(Invoice).where(Invoice.id.in_([r.ref_invoice_id for r in rets if r.ref_invoice_id])))}
        rows = [[r.number, f"{r.date:%d/%m/%Y}", refs.get(r.ref_invoice_id, ""), r.customer.name, r2(r.subtotal - r.discount), r2(r.vat), r2(r.total), r.eta_status]
                for r in sorted(rets, key=lambda x: (x.date, x.id))]
        head = ["رقم المرتجع", "التاريخ", "الفاتورة الأصلية", "العميل", "الصافي", "الضريبة", "الإجمالي", "حالة الضرائب"]
        return head, rows, ["الإجمالي", "", "", "", r2(sum(r[4] for r in rows)), r2(sum(r[5] for r in rows)), r2(sum(r[6] for r in rows)), ""]
    if name == "أرصدة المخزون":
        rows = [list(r[1:]) for r in stock_balances(warehouse_id, item_code)]
        head = ["كود الصنف", "الصنف", "المقاس", "الفرز", "المخزن", "الرصيد م2", "الكراتين"]
        return head, rows, ["الإجمالي", "", "", "", "", r2(sum(r[5] for r in rows)), r2(sum(r[6] for r in rows))]
    if name == "حركة صنف":
        if not item_code: raise ValueError("اكتب كود الصنف في خانة البحث")
        rows, bal = [], 0.0
        for r in stock_moves(item_code, warehouse_id, None, d2):
            bal += r[5] or 0
            if r[0] >= d1: rows.append([f"{r[0]:%d/%m/%Y}", r[3], r[4], r[7], r2(r[5]) if r[5] > 0 else "", r2(-r[5]) if r[5] < 0 else "", r2(bal), r[8]])
        head = ["التاريخ", "المخزن", "الحركة", "المرجع", "وارد م2", "منصرف م2", "الرصيد", "المستخدم"]
        return head, rows, None
    if name == "الفاتورة الإلكترونية":
        rows = [[i.number, "مرتجع" if i.kind == "return" else "فاتورة", f"{i.date:%d/%m/%Y}", i.customer.name, r2(i.total),
                 i.eta_status or "لم ترسل", i.eta_env, i.eta_uuid, i.eta_error] for i in sorted(invs, key=lambda x: (x.date, x.id))]
        head = ["الرقم", "النوع", "التاريخ", "العميل", "الإجمالي", "حالة الضرائب", "البيئة", "UUID", "ملاحظات الرد"]
        return head, rows, None
    raise ValueError("تقرير مش معروف")



# ------------------------------------------------------------------ لوحة التحكم
def single_warehouse() -> bool:
    with db.session() as s:
        return (s.scalar(select(func.count(Warehouse.id)).where(Warehouse.active == True)) or 0) <= 1  # noqa


def customer_balance(customer_id):
    """رصيد العميل = كل فواتيره النهائية (آجل ونقدي) − المرتجعات − التحصيل.
    النقدي داخل لأن فلوسه بتتسجل في وارد الصندوق باسمه — غير كده بيبان كأن له فلوس."""
    with db.session() as s:
        q = lambda kind: s.scalar(select(func.coalesce(func.sum(Invoice.total), 0)).where(
            Invoice.customer_id == customer_id, Invoice.kind == kind, Invoice.status == "نهائية")) or 0
        c = s.get(Customer, customer_id)
        first = s.scalar(select(func.min(Invoice.date)).where(Invoice.customer_id == customer_id))
        from .models import Payment
        paid = s.scalar(select(func.coalesce(func.sum(Payment.amount), 0)).where(Payment.customer_id == customer_id, Payment.status == "مسجل")) or 0
        return dict(balance=r2(q("sale") - q("return") - paid), limit=r2(c.credit_limit or 0) if c else 0, paid=r2(paid),
                    since=(c.since if c and c.since else (str(first.year) if first else "")), name=c.name if c else "",
                    tax_id=c.tax_id if c else "")


def all_customer_balances(q="", active_only=True):
    """كل العملاء بأرصدتهم: مدين (فواتير نهائية − مرتجعات) / دائن (تحصيلات) / صافي / الموقف.
    بترجّع (rows, totals) — للنظرة الشاملة في «حسابات العملاء وكشف الحركات»."""
    from .models import Payment
    with db.session() as s:
        def _by_cust(kind):
            return dict(s.execute(
                select(Invoice.customer_id, func.coalesce(func.sum(Invoice.total), 0))
                .where(Invoice.status == "نهائية", Invoice.kind == kind)
                .group_by(Invoice.customer_id)).all())
        sales, rets = _by_cust("sale"), _by_cust("return")
        pays = dict(s.execute(
            select(Payment.customer_id, func.coalesce(func.sum(Payment.amount), 0))
            .where(Payment.status == "مسجل").group_by(Payment.customer_id)).all())
        custs = s.scalars(select(Customer)).all()
    ql = (q or "").strip().lower()
    rows = []
    for c in custs:
        debit = r2((sales.get(c.id, 0) or 0) - (rets.get(c.id, 0) or 0))
        credit = r2(pays.get(c.id, 0) or 0)
        net = r2(debit - credit)
        if debit == 0 and credit == 0:
            continue
        if active_only and not c.active and net == 0:      # الموقوف اللي عليه/له رصيد يفضل ظاهر
            continue
        if ql and ql not in (c.name or "").lower() and ql not in str(c.old_code or "").lower() and ql not in str(c.tax_id or "").lower():
            continue
        rows.append(dict(id=c.id, name=c.name + ("" if c.active else " (موقوف)"), code=c.old_code or "", debit=debit, credit=credit, net=net, usd=c.kind == "export", cur="$" if c.kind == "export" else "ج.م",
                         status=("مدين عليه" if net > 0 else ("دائن له" if net < 0 else "مسدّد"))))
    rows.sort(key=lambda r: (r["usd"], -r["net"]))
    egp = [r for r in rows if not r["usd"]]; usd = [r for r in rows if r["usd"]]          # الدولار مابيتجمعش على الجنيه
    tot_debit = r2(sum(r["debit"] for r in egp)); tot_credit = r2(sum(r["credit"] for r in egp))
    return rows, dict(debit=tot_debit, credit=tot_credit, net=r2(tot_debit - tot_credit), usd_debit=r2(sum(r["debit"] for r in usd)), usd_credit=r2(sum(r["credit"] for r in usd)), usd_net=r2(sum(r["net"] for r in usd)), usd_count=len(usd),
                      count=len(rows), active=sum(1 for r in rows if r["net"] != 0))


def dashboard_stats():
    today = dt.date.today(); yday = today - dt.timedelta(days=1); month = today.replace(day=1)
    prev_month = (month - dt.timedelta(days=1)).replace(day=1)
    with db.session() as s:
        live = (Invoice.status == "نهائية", Invoice.kind == "sale")
        fx = case((Invoice.currency == "USD", func.coalesce(Invoice.rate, 1)), else_=1)      # فواتير الدولار بسعر صرفها
        tot = lambda a, b=None: s.scalar(select(func.coalesce(func.sum(Invoice.total * fx), 0)).where(*live, Invoice.date >= a, Invoice.date <= (b or a))) or 0
        cnt = lambda *w: s.scalar(select(func.count(Invoice.id)).where(*w)) or 0
        t_today, t_yday = tot(today), tot(yday)
        n_today = cnt(*live, Invoice.date == today)
        sent_today = cnt(*live, Invoice.date == today, Invoice.eta_status.in_(["Valid", "Submitted"]))
        cust_m = s.scalar(select(func.count(func.distinct(Invoice.customer_id))).where(*live, Invoice.date >= month)) or 0
        cust_pm = s.scalar(select(func.count(func.distinct(Invoice.customer_id))).where(*live, Invoice.date >= prev_month, Invoice.date < month)) or 0
        drafts = cnt(Invoice.status == "مسودة")
        pending_eta = cnt(Invoice.eta_status.in_(["في الانتظار", "جاري الإرسال"]))
    low = int(float(get_setting("low_stock", "50") or 50))
    bal = stock_balances(only_nonzero=False)
    low_items = sum(1 for r in bal if (r[6] or 0) < low)
    pct = ((t_today - t_yday) / t_yday * 100) if t_yday else None
    return dict(sales_today=r2(t_today), pct=pct, inv_today=n_today, sent_today=sent_today, customers_month=cust_m,
                customers_diff=cust_m - cust_pm, low_items=low_items, low_limit=low, drafts=drafts, pending_eta=pending_eta)


MONTHS_AR = ["يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"]


def sales_series(mode="سنوي"):
    """[(التسمية, القيمة)] — سنوي: شهور السنة / ربع سنوي: الأرباع / شهري: أيام الشهر"""
    today = dt.date.today()
    with db.session() as s:
        rows = s.execute(select(Invoice.date, Invoice.kind, Invoice.total, Invoice.currency, Invoice.rate).where(
            Invoice.status == "نهائية", Invoice.date >= dt.date(today.year, 1, 1))).all()
    val = lambda r: (1 if r[1] == "sale" else -1) * (r[2] or 0) * ((r[4] or 1) if r[3] == "USD" else 1)
    if mode == "شهري":
        days = [0.0] * 31
        for r in rows:
            if r[0].month == today.month: days[r[0].day - 1] += val(r)
        n = (dt.date(today.year + (today.month == 12), today.month % 12 + 1, 1) - dt.timedelta(days=1)).day
        return [(str(d + 1), r2(days[d])) for d in range(n)]
    if mode == "ربع سنوي":
        q = [0.0] * 4
        for r in rows: q[(r[0].month - 1) // 3] += val(r)
        return [(f"الربع {i + 1}", r2(q[i])) for i in range(4)]
    m = [0.0] * 12
    for r in rows: m[r[0].month - 1] += val(r)
    return [(MONTHS_AR[i], r2(m[i])) for i in range(12)]


def profit_series(year=None):
    """[(الشهر, الإيراد, التكلفة, صافي الربح)] على مدار السنة — بعد المرتجعات ومن غير ض.ق.م (زي قائمة الدخل)."""
    year = year or dt.date.today().year
    rev = [0.0] * 12; cost = [0.0] * 12
    with db.session() as s:
        rows = s.execute(select(Invoice.date, Invoice.kind, InvoiceLine.qty, InvoiceLine.total - func.coalesce(InvoiceLine.vat, 0), Item.cost)
                         .join(InvoiceLine, InvoiceLine.invoice_id == Invoice.id)
                         .join(Item, Item.id == InvoiceLine.item_id, isouter=True)
                         .where(Invoice.status == "نهائية", Invoice.currency != "USD",
                                Invoice.date >= dt.date(year, 1, 1), Invoice.date <= dt.date(year, 12, 31))).all()
    for d, kind, qty, total, c in rows:
        sign = 1 if kind == "sale" else -1
        rev[d.month - 1] += sign * (total or 0)
        cost[d.month - 1] += sign * ((qty or 0) * (c or 0))
    return [(MONTHS_AR[i], r2(rev[i]), r2(cost[i]), r2(rev[i] - cost[i])) for i in range(12)]


def channel_breakdown(year=None):
    """توزيع المبيعات على القنوات: محلي آجل / نقدي / تصدير — كله بالجنيه، والتصدير بسعر صرف كل فاتورة."""
    year = year or dt.date.today().year
    local_credit = local_cash = export = 0.0
    with db.session() as s:
        rows = s.execute(select(Invoice.kind, Invoice.total, Invoice.currency, Invoice.payment, Invoice.rate).where(
            Invoice.status == "نهائية", Invoice.date >= dt.date(year, 1, 1), Invoice.date <= dt.date(year, 12, 31))).all()
    for kind, total, cur, pay, rate in rows:
        v = (total or 0) * (1 if kind == "sale" else -1)
        if cur == "USD": export += v * (rate or 1)
        elif (pay or "") == "نقدي": local_cash += v
        else: local_credit += v
    return [("محلي آجل", r2(local_credit)), ("نقدي", r2(local_cash)), ("تصدير (بالجنيه)", r2(export))]


def profit_totals(year=None):
    ps = profit_series(year)
    rev = sum(p[1] for p in ps); cost = sum(p[2] for p in ps); profit = rev - cost
    margin = (profit / rev * 100) if rev else 0
    return dict(revenue=r2(rev), cost=r2(cost), profit=r2(profit), margin=round(margin, 1))


def user_activity_series(username, days=14):
    """[(يوم, عدد الحركات)] لنشاط مستخدم معيّن آخر N يوم — للوحة الشخصية."""
    from .models import AuditLog
    today = dt.date.today(); start = today - dt.timedelta(days=days - 1)
    counts = {start + dt.timedelta(days=i): 0 for i in range(days)}
    with db.session() as s:
        rows = s.execute(select(AuditLog.at).where(AuditLog.username == username, AuditLog.at >= dt.datetime.combine(start, dt.time()))).all()
    for (at,) in rows:
        d = at.date()
        if d in counts: counts[d] += 1
    return [(d.strftime("%m-%d"), counts[d]) for d in sorted(counts)]


def top_items(n=5, since=None, until=None):
    since = since or dt.date.today().replace(month=1, day=1)
    with db.session() as s:
        rows = s.execute(select(InvoiceLine.code, InvoiceLine.description, InvoiceLine.size, Invoice.kind, InvoiceLine.qty)
                         .join(Invoice, InvoiceLine.invoice_id == Invoice.id)
                         .where(Invoice.status == "نهائية", Invoice.date >= since, *([Invoice.date <= until] if until else []))).all()
    by = {}
    for code, desc, size, kind, qty in rows:
        d = by.setdefault(code, [desc, size, 0.0]); d[2] += qty if kind == "sale" else -qty
    out = sorted(((c, v[0], v[1], r2(v[2])) for c, v in by.items()), key=lambda x: -x[3])[:n]
    return out


def recent_invoices(n=6):
    from sqlalchemy.orm import joinedload
    with db.session() as s:
        return [dict(id=i.id, number=i.number, customer=i.customer.name, date=i.date, kind=i.kind, total=i.total,
                     status=i.status, eta=i.eta_status, payment=i.payment)
                for i in s.scalars(select(Invoice).options(joinedload(Invoice.customer)).where(Invoice.status != "مسودة")
                                   .order_by(Invoice.date.desc(), Invoice.id.desc()).limit(n))]


# ------------------------------------------------------------------ قسم الفواتير الإلكترونية
def eta_documents(d1, d2, status="", kind="", q="", channel=""):
    """الفواتير والمرتجعات النهائية في الفترة مع حالتها عند المصلحة — channel: local (مبيعات محلي) / export (تصدير) / "" الاتنين"""
    from sqlalchemy.orm import joinedload
    with db.session() as s:
        sel = (select(Invoice).options(joinedload(Invoice.customer), joinedload(Invoice.ref_invoice))
               .where(Invoice.date >= d1, Invoice.date <= d2, Invoice.status == "نهائية"))
        if kind: sel = sel.where(Invoice.kind == kind)
        if channel == "export": sel = sel.where(Invoice.currency == "USD")
        elif channel == "local": sel = sel.where(Invoice.currency != "USD")
        if status == "لم ترسل": sel = sel.where(Invoice.eta_status == "")
        elif status == "مرفوضة": sel = sel.where(Invoice.eta_status.in_(["Invalid", "Rejected", "Error"]))
        elif status == "في الانتظار": sel = sel.where(Invoice.eta_status.in_([ETA_QUEUED, "جاري الإرسال"]))
        elif status: sel = sel.where(Invoice.eta_status == status)
        if q: sel = sel.join(Customer, Invoice.customer_id == Customer.id).where(
            db.hit(q, Invoice.number) | db.hit(q, Customer.name) | db.hit(q, Invoice.eta_uuid)
            | db.hit(q, Customer.tax_id) | db.hit(q, Invoice.kind))
        return [dict(id=i.id, number=i.number, kind=i.kind, date=i.date, customer=i.customer.name, tax_id=i.customer.tax_id, total=i.total,
                     channel="export" if i.currency == "USD" else "local",
                     eta=i.eta_status, uuid=i.eta_uuid, env=i.eta_env, err=i.eta_error, sent=i.eta_sent_at,
                     ref=i.ref_invoice.number if i.ref_invoice else "")
                for i in s.scalars(sel.order_by(Invoice.date.desc(), Invoice.id.desc()).limit(5000))]


def eta_unstick(invoice_ids):
    """لو وسيط اتقفل في نص الإرسال: «جاري الإرسال» ترجع «في الانتظار»"""
    with db.session() as s:
        n = 0
        for iid in invoice_ids:
            inv = s.get(Invoice, iid)
            if inv.eta_status == "جاري الإرسال": inv.eta_status = ETA_QUEUED; n += 1
        s.commit(); return n


def eta_cancel_queue(invoice_ids):
    with db.session() as s:
        n = 0
        for iid in invoice_ids:
            inv = s.get(Invoice, iid)
            if inv.eta_status == ETA_QUEUED: inv.eta_status = ""; n += 1
        s.commit(); return n


# ------------------------------------------------------------------ GS1
def gs1_ok(code) -> bool:
    import re
    s = re.sub(r"\D", "", str(code or ""))
    if len(s) not in (8, 12, 13, 14): return False
    total = sum(int(d) * (3 if i % 2 == 0 else 1) for i, d in enumerate(reversed(s[:-1])))
    return (10 - total % 10) % 10 == int(s[-1])


_SUG = None


def gs1_suggest(code, n=4):
    """أقرب أكواد أصناف ليها GS1 (من كتالوج البرنامج) — اقتراح بس. [(كود, GS1, اسم)]"""
    import difflib
    global _SUG
    if _SUG is None:
        with db.session() as s:
            _SUG = {i.code.upper(): (i.code, i.gs1, f"{i.name} {i.size} {i.sorting}".strip()) for i in s.scalars(select(Item).where(Item.gs1 != ""))}
    hit = _SUG.get(str(code).strip().upper())
    out = [hit] if hit else []
    for k in difflib.get_close_matches(str(code).strip().upper(), list(_SUG), n=n, cutoff=0.7):
        if _SUG[k] not in out: out.append(_SUG[k])
    return out[:n]


def set_items_gs1(mapping: dict) -> int:
    """mapping: {كود الصنف: GS1} — بيحدّث كتالوج البرنامج"""
    global _SUG
    n = 0
    with db.session() as s:
        for code, g in mapping.items():
            it = s.scalar(select(Item).where(Item.code == code))
            if it and g: it.gs1 = g; n += 1
        s.commit()
    _SUG = None
    return n



ETA_LOCKED = ("Valid", "Submitted", "في الانتظار", "جاري الإرسال")


def _fill_gs1_from_catalog(s, inv):
    """سطر من غير GS1 والكتالوج فيه كود للصنف ده: بيتكمّل لوحده (قبل الإرسال)"""
    n = 0
    for l in inv.lines:
        if (l.gs1 or "").strip(): continue
        it = s.get(Item, l.item_id) if l.item_id else s.scalar(select(Item).where(Item.code == l.code))
        if it and (it.gs1 or "").strip(): l.gs1 = it.gs1.strip(); n += 1
    return n


def invoice_gs1_lines(invoice_id):
    """[(كود, وصف, GS1)] لكل أصناف الفاتورة (من غير تكرار)"""
    with db.session() as s:
        inv = s.get(Invoice, invoice_id); out, seen = [], set()
        for l in inv.lines:
            if l.code not in seen: seen.add(l.code); out.append((l.code, " ".join(x for x in (l.description, l.size, l.sorting) if x), l.gs1 or ""))
        return dict(number=inv.number, eta=inv.eta_status, status=inv.status, lines=out)


def set_invoice_gs1(invoice_id, mapping: dict, save_catalog=True) -> int:
    """بيعدّل كود GS1 بس في سطور الفاتورة (حتى لو نهائية) — الكميات والأسعار والإجمالي زي ما هم.
    مش مسموح لو الفاتورة متبعتة أو في الطابور."""
    with db.session() as s:
        inv = s.get(Invoice, invoice_id)
        if inv.eta_status in ETA_LOCKED:
            raise ValueError(f"الفاتورة {inv.number} حالتها عند المصلحة «{inv.eta_status}» — مينفعش يتعدّل الـ GS1 بتاعها دلوقتي")
        n = 0
        for l in inv.lines:
            g = mapping.get(l.code)
            if g is not None and g != l.gs1: l.gs1 = g; n += 1
        s.commit()
    if save_catalog: set_items_gs1(mapping)
    return n


def missing_gs1(invoice_ids):
    """قبل الإرسال: بيكمّل اللي يتكمّل من الكتالوج، وبيرجّع الناقص {كود: (وصف, [أرقام الفواتير])}"""
    out = {}
    with db.session() as s:
        for iid in invoice_ids:
            inv = s.get(Invoice, iid)
            if inv is None or inv.eta_status in ETA_LOCKED: continue
            _fill_gs1_from_catalog(s, inv)
            for l in inv.lines:
                if not (l.gs1 or "").strip():
                    d = out.setdefault(l.code, [" ".join(x for x in (l.description, l.size, l.sorting) if x), []])
                    if inv.number not in d[1]: d[1].append(inv.number)
        s.commit()
    return {k: (v[0], v[1]) for k, v in out.items()}


def apply_gs1_to_invoices(invoice_ids, mapping: dict) -> int:
    """بيحط الأكواد في كل الفواتير المختارة (اللي مش مقفولة) + الكتالوج"""
    n = 0
    with db.session() as s:
        for iid in invoice_ids:
            inv = s.get(Invoice, iid)
            if inv is None or inv.eta_status in ETA_LOCKED: continue
            for l in inv.lines:
                g = mapping.get(l.code)
                if g and l.gs1 != g:
                    l.gs1 = g; n += 1
        s.commit()
    set_items_gs1(mapping)
    return n


def delete_customers(ids):
    """بيحذف العملاء المحددين. اللي عليهم حركات (تصاريح/فواتير) مابيتحذفوش — بيتعملوا «غير نشط».
    بيرجّع (عدد المحذوف، عدد المعطّل)."""
    from sqlalchemy.exc import IntegrityError
    deleted = skipped = 0
    with db.session() as s:
        for cid in ids:
            c = s.get(Customer, cid)
            if not c:
                continue
            try:
                with s.begin_nested():
                    s.delete(c); s.flush()
                deleted += 1
            except IntegrityError:
                c = s.get(Customer, cid)
                if c:
                    c.active = False
                skipped += 1
        s.commit()
    return deleted, skipped


def sales_statement_m2(day=None, cum_from=None, q="", channel="local"):
    """بيان المبيعات بالمتر المربع: لكل عميل م² بالفرز (أول/ثاني/تجاري/رابع) — مسحوبات اليوم + التراكمي + رصيد ما قبله.
    المصدر: إذون التسليم اللي خرجت فعلًا (منصرف). cum_from = بداية التراكمي، day = اليوم."""
    from .models import Delivery, DeliveryLine, Permit
    from .cycle import D_OUT, D_APPROVED, D_INVOICED
    day = day or dt.date.today()
    cum_from = cum_from or day.replace(day=1)
    SORTS = grades()
    delivered = (D_OUT, D_APPROVED, D_INVOICED)
    rows = {}
    with db.session() as s:
        sel = (select(Delivery.customer_id, Customer.name, Delivery.date, DeliveryLine.sorting, DeliveryLine.qty)
               .join(DeliveryLine, DeliveryLine.delivery_id == Delivery.id)
               .join(Customer, Customer.id == Delivery.customer_id)
               .join(Permit, Permit.id == Delivery.permit_id)
               .where(*([Permit.channel == channel] if channel else []), Delivery.status.in_(delivered),
                      Delivery.date >= cum_from, Delivery.date <= day))
        if q: sel = sel.where(db.hit(q.strip(), Customer.name))
        for cid, name, d, sort, qty in s.execute(sel):
            srt = canon_sorting(sort)
            if srt not in SORTS: srt = "رابع"            # أي فرز غير معروف → رابع عشان ما نضيّعش المتر
            r = rows.setdefault(cid, dict(customer=name, today={k: 0.0 for k in SORTS}, cum={k: 0.0 for k in SORTS}))
            qv = float(qty or 0)
            r["cum"][srt] += qv
            if d == day: r["today"][srt] += qv
    out = []
    for cid, r in rows.items():
        tt = sum(r["today"].values()); ct = sum(r["cum"].values())
        out.append(dict(customer=r["customer"],
                        prior=r3(ct - tt),
                        today={k: r3(r["today"][k]) for k in SORTS}, today_total=r3(tt),
                        cum={k: r3(r["cum"][k]) for k in SORTS}, cum_total=r3(ct)))
    out.sort(key=lambda x: -x["cum_total"])
    tot = dict(today={k: r3(sum(rr["today"][k] for rr in rows.values())) for k in SORTS},
               cum={k: r3(sum(rr["cum"][k] for rr in rows.values())) for k in SORTS})
    tot["today_total"] = r3(sum(tot["today"].values())); tot["cum_total"] = r3(sum(tot["cum"].values()))
    tot["prior"] = r3(tot["cum_total"] - tot["today_total"])
    return dict(rows=out, totals=tot, sorts=SORTS, day=day, cum_from=cum_from)
