# -*- coding: utf-8 -*-
"""التكاليف الصناعية = طبقة تقييم وتسعير فوق المخازن الموجودة — مش مخزن منفصل.
الأصناف وأرصدتها وحركاتها بتيجي من المخزن المناظر (Item + StockMove عبر warehouses):
  خامات→raw (المواد الخام) · قطع غيار→spare · كرتون→carton · تعبئة→packaging · زيوت→oils.
قسم التكاليف بيحط سعر الوحدة (unit_cost) على حركات الوارد اللي داخلة من غير سعر → المتوسط المرجح
المتحرك يتحدّث. المنصرف يتسعّر بالمتوسط الحالي تلقائياً. حاسبة تكلفة المتر (BOM) مستقلة."""
import datetime as dt
import json
from itertools import groupby
from sqlalchemy import select, func, or_
from . import db, warehouses as wh
from .models import StockMove, Item, CostBom, DesignCard, ProductionRun, Recipe


def r2(x):
    try: return round(float(x or 0), 2)
    except Exception: return 0.0


def r4(x):
    try: return round(float(x or 0), 4)
    except Exception: return 0.0


def _log(user, action, target="", details=""):
    from . import audit
    audit.log(user, action, target, details)


def norm_size(x) -> str:
    """60x60 = 60*60 = 60 × 60 — نفس المقاس بأي طريقة كتابة."""
    import re
    x = str(x or "").strip().translate(str.maketrans("٠١٢٣٤٥٦٧٨٩", "0123456789")); return re.sub(r"(?<=\d)\s*[xX*×]\s*(?=\d)", "×", x)


def _fold(x):
    """بحث من غير همزات وتاء مربوطة."""
    x = str(x or "").strip().lower()
    for a, b in db._FOLD: x = x.replace(a, b)
    return x


# قسم التكاليف → نوع المخزن المناظر
SECTION_KIND = {"خامات": "raw", "قطع غيار": "spare", "كرتون": "carton", "تعبئة": "packaging", "زيوت": "oils"}
SECTIONS = list(SECTION_KIND)


def _wh_id(section):
    w = wh.wh_by_kind(SECTION_KIND.get(section, "raw"))
    return (w["id"] if w else 0)


def _unit(section):
    return wh.KIND_UNIT.get(SECTION_KIND.get(section, "raw"), "وحدة")


def step(bal, avg, q, cost):
    """وارد على المتوسط المرجح المتحرك: (الرصيد، المتوسط، سعر الحركة). الرصيد السالب مالوش قيمة فمايدخلش في المتوسط."""
    p = cost if cost else avg; base = max(bal, 0.0)
    return bal + q, (base * avg + q * p) / (base + q), p


def avg_of(s, item_id, wid):
    """متوسط الصنف الحالي في المخزن (جوه نفس الجلسة) — بينتقل مع التحويل."""
    bal = avg = 0.0
    for q, c in s.execute(select(StockMove.qty, StockMove.unit_cost).where(StockMove.warehouse_id == wid, StockMove.item_id == item_id).order_by(StockMove.date, StockMove.id)):
        q = float(q or 0)
        if q > 0: bal, avg, _ = step(bal, avg, q, float(c or 0))
        else: bal += q
    return r4(avg)


def is_issue(kind):
    """منصرف فعلي للإنتاج/الأقسام — مش تحويل ولا تسوية جرد ولا إلغاء مشتريات (زي الأستاذ بالظبط)."""
    return not any(x in (kind or "") for x in ("تحويل", "تسوية", "جرد", "مشتريات"))


# وارد على مخزن الإنتاج التام بس مش إنتاج جديد
NOT_PRODUCTION = ("أول المدة", "افتتاحي", "إلغاء", "استرجاع", "مرتجع", "تسوية", "جرد", "تحويل", "مشتريات", "داخلي")


def _value(moves):
    """متوسط مرجح متحرك + رصيد من [(qty, unit_cost)] مرتّبة زمنياً. qty: موجب=وارد، سالب=منصرف.
    الوارد المسعّر يحرّك المتوسط؛ الوارد غير المسعّر يدخل بالمتوسط الحالي؛ المنصرف بالمتوسط الحالي."""
    bal = avg = 0.0
    for q, cost in moves:
        if q > 0:
            bal, avg, _ = step(bal, avg, q, cost)
        else:
            bal += q
    return r4(bal), r4(avg)


# ------------------------------------------------------------------ دليل أصناف التكاليف (من المخزن)
def items_valued(section="خامات", q="") -> list[dict]:
    """أصناف المخزن المناظر بأرصدتها ومتوسطها المرجح وقيمتها — كلها جاية من حركات المخزن نفسه."""
    wid = _wh_id(section)
    if not wid: return []
    unit = _unit(section)
    with db.session() as s:
        rows = s.execute(
            select(StockMove.item_id, StockMove.qty, StockMove.unit_cost, Item.code, Item.name, Item.size, Item.kind)
            .join(Item, StockMove.item_id == Item.id)
            .where(StockMove.warehouse_id == wid)
            .order_by(StockMove.item_id, StockMove.date, StockMove.id)).all()
        out = []
        for iid, grp in groupby(rows, key=lambda r: r[0]):
            g = list(grp)
            bal, avg = _value([(float(r[1] or 0), float(r[2] or 0)) for r in g])
            code, name, size, kind = g[0][3], g[0][4], g[0][5] or "", g[0][6] or ""
            if q:
                if _fold(q) not in _fold(f"{code} {name} {kind}"): continue
            out.append(dict(id=iid, item_id=iid, code=code, name=name, grp=kind, size=size, section=section,
                            unit=unit, balance=bal, avg=avg, value=r2(bal * avg)))
        out.sort(key=lambda r: r["code"] or "")
        return out


def item_stats(section="خامات") -> dict:
    rows = items_valued(section)
    unpriced = len(unpriced_receipts(section))
    return dict(count=len(rows), value=r2(sum(r["value"] for r in rows)), unit=_unit(section), unpriced=unpriced)


# ------------------------------------------------------------------ التسعير (Costing Bridge)
def unpriced_receipts(section="خامات", priced=False) -> list[dict]:
    """حركات الوارد في المخزن اللي داخلة من غير سعر وحدة — دي اللي قسم التكاليف بيسعّرها.
    priced=True: اللي اتسعّر قبل كده (عشان السعر الغلط يتصلّح)."""
    wid = _wh_id(section)
    if not wid: return []
    with db.session() as s:
        rows = s.execute(
            select(StockMove.id, StockMove.date, StockMove.ref_no, StockMove.supplier, StockMove.qty, StockMove.boxes,
                   Item.code, Item.name, Item.id, StockMove.unit_cost)
            .join(Item, StockMove.item_id == Item.id)
            .where(StockMove.warehouse_id == wid, StockMove.qty > 0,
                   StockMove.unit_cost > 0 if priced else or_(StockMove.unit_cost == 0, StockMove.unit_cost.is_(None)))
            .order_by(StockMove.date.desc(), StockMove.id.desc()).limit(3000)).all()
        return [dict(move_id=r[0], date=r[1], permit_no=wh.doc_no(r[0], r[4], r[5], r[2]), price=r4(r[9]), party=r[3] or "", qty=r4(r[4]), boxes=r4(r[5]),
                     code=r[6], name=r[7], item_id=r[8], section=section, unit=_unit(section)) for r in rows]


def price_receipt(move_id, unit_cost, user_name="") -> int:
    """تسعير حركة وارد (قسم التكاليف يحط سعر الوحدة) → المتوسط المرجح يتحدّث تلقائياً."""
    unit_cost = r4(unit_cost)
    if unit_cost <= 0: raise ValueError("اكتب سعر الوحدة")
    with db.session() as s:
        m = s.get(StockMove, move_id)
        if not m: raise ValueError("الحركة مش موجودة")
        if (m.qty or 0) <= 0: raise ValueError("دي مش حركة وارد")
        old = m.unit_cost or 0; m.unit_cost = unit_cost; iid = m.item_id; it = s.get(Item, iid); no = wh.doc_no(m.id, m.qty, m.boxes, m.ref_no); cd = it.code if it else ""; s.commit()
    _log(user_name, "تعديل سعر إذن" if old else "تسعير إذن", no, f"{cd} — " + (f"{old:,.4f} ← " if old else "") + f"{unit_cost:,.4f}"); return iid


# ------------------------------------------------------------------ كارتة الصنف المالية (من المخزن)
def item_card(item_id, section="خامات") -> tuple[dict, list[dict]]:
    """كارتة الصنف المالية بالمتوسط المرجح المتحرك — من حركات المخزن."""
    wid = _wh_id(section)
    with db.session() as s:
        it = s.get(Item, item_id)
        if not it: return {}, []
        ms = s.scalars(select(StockMove).where(StockMove.warehouse_id == wid, StockMove.item_id == item_id)
                       .order_by(StockMove.date, StockMove.id)).all()
        bal = avg = 0.0; rows = []
        for m in ms:
            q = float(m.qty or 0); cost = float(m.unit_cost or 0)
            if q > 0:
                bal, avg, p = step(bal, avg, q, cost)
                val = r2(q * p); priced = bool(cost)
            else:
                bal += q; val = r2(q * avg); priced = True
            rows.append(dict(id=m.id, date=m.date, kind=m.kind, permit=wh.doc_no(m.id, m.qty, m.boxes, m.ref_no), party=" — ".join(x for x in (m.supplier, m.notes) if x),
                             qty=r4(q), price=r4(cost if q > 0 else avg), priced=priced, value=val,
                             bal=r4(bal), avg=r4(avg)))
        head = dict(code=it.code, name=it.name, section=section, unit=_unit(section), grp=it.kind or "", size=it.size or "",
                    balance=r4(bal), avg=r4(avg), value=r2(bal * avg), opening_qty=0, opening_price=0)
        return head, rows


# ------------------------------------------------------------------ تعديل بيانات الصنف (قسم التكاليف)
def update_item(item_id, code=None, name=None, grp=None, user_name=""):
    """تعديل بيانات الصنف المشتركة مع المخزن (الكود/الاسم/المجموعة) — قسم التكاليف.
    السعر بيتحدّد من التسعير (حركات الوارد)، مش حقل هنا."""
    with db.session() as s:
        it = s.get(Item, item_id)
        if not it: raise ValueError("الصنف مش موجود")
        was = f"{it.code} — {it.name} — {it.kind or ''}"
        if code is not None and code.strip() and code.strip() != it.code:
            nc = code.strip()
            if s.scalar(select(Item).where(Item.code == nc, Item.id != it.id)):
                raise ValueError("الكود موجود لصنف تاني")
            it.code = nc
        if name is not None and name.strip(): it.name = name.strip()
        if grp is not None: it.kind = grp.strip()
        now = f"{it.code} — {it.name} — {it.kind or ''}"; s.commit(); iid = it.id
    if now != was: _log(user_name, "تعديل صنف من التكاليف", now.split(" — ")[0], f"{was} ← {now}")
    return iid


# ------------------------------------------------------------------ استيراد أسعار من Excel (تسعير جماعي)
def prices_template(path, section="خامات"):
    """نموذج Excel لاستيراد أسعار التكاليف (كود الصنف + سعر الوحدة) — يسعّر الوارد غير المسعّر بالجملة."""
    import openpyxl
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = "أسعار التكاليف"
    ws.append(["كود الصنف", "اسم الصنف (للمعلومية)", "سعر الوحدة"])
    for r in items_valued(section)[:50]:
        ws.append([r["code"], r["name"], r["avg"] or ""])
    if ws.max_row == 1: ws.append(["مثال: SP-1001", "صنف من مخزن " + section, 125.0])
    try: ws.sheet_view.rightToLeft = True
    except Exception: pass
    for i, w in enumerate((20, 40, 16), start=1):
        ws.column_dimensions[chr(64 + i)].width = w
    wb.save(path); return path


def import_prices(path, section="خامات", user_name="", errors=None) -> tuple[int, int]:
    """استيراد أسعار من Excel (كود + سعر): يسعّر حركات الوارد غير المسعّرة للصنف. يرجّع (أصناف مسعّرة, حركات).
    errors: قايمة بتتملي باللي اتساب وليه (كان بيتساب ساكت)."""
    import openpyxl
    errors = errors if errors is not None else []
    wb = openpyxl.load_workbook(path, data_only=True); rows = list(wb.active.iter_rows(values_only=True)); wb.close(); wid = _wh_id(section)
    hi = next((i for i, r in enumerate(rows[:15]) if r and any("كود" in str(c or "") for c in r) and any("سعر" in str(c or "") for c in r)), None)
    if hi is None: raise ValueError("الملف لازم يكون فيه عمود «كود الصنف» وعمود «سعر الوحدة» — نزّل «نموذج أسعار»")
    cc = next(i for i, c in enumerate(rows[hi]) if "كود" in str(c or "")); pc = next(i for i, c in enumerate(rows[hi]) if "سعر" in str(c or ""))
    priced_items = priced_moves = 0
    with db.session() as s:
        for n, r in enumerate(rows[hi + 1:], hi + 2):
            code = r[cc] if len(r) > cc else None; code = str(int(code)) if isinstance(code, float) and code == int(code) else str(code or "").strip()
            if not code or code.startswith("مثال"): continue
            raw = r[pc] if len(r) > pc else None
            if raw in (None, ""): continue                                                # صنف من غير سعر في النموذج: لسه ماتسعّرش
            try: price = float(str(raw).replace(",", ""))
            except ValueError: errors.append(f"سطر {n}: السعر «{raw}» مش رقم ({code})"); continue
            if price <= 0: errors.append(f"سطر {n}: السعر لازم أكبر من صفر ({code})"); continue
            it = s.scalar(select(Item).where(Item.code == code))
            if not it: errors.append(f"سطر {n}: الكود {code} مش موجود"); continue
            ms = s.scalars(select(StockMove).where(StockMove.warehouse_id == wid, StockMove.item_id == it.id, StockMove.qty > 0, or_(StockMove.unit_cost == 0, StockMove.unit_cost.is_(None)))).all()
            if not ms: errors.append(f"سطر {n}: {code} مفيش عليه إذن مستني تسعير في مخزن {section}"); continue
            for m in ms: m.unit_cost = r4(price); priced_moves += 1
            priced_items += 1
        s.commit()
    if priced_moves: _log(user_name, "استيراد أسعار تكاليف", section, f"{priced_items} صنف — {priced_moves} حركة")
    return priced_items, priced_moves


# ------------------------------------------------------------------ BOM + حاسبة تكلفة المتر المربع
def meter_cost_from_bom(carton_price, carton_meters, cartons_per_pallet, pallet_price, waste_pct=2):
    """تكلفة التعبئة للمتر = تكلفة الكرتون + تكلفة البالتة (المعادلة المرجعية من طروادة).
    الكرتون/م = (سعر الكرتونة × (1 + الهالك)) ÷ أمتار الكرتونة ؛ البالتة/م = سعر البالتة ÷ (أمتار الكرتونة × كراتين/بالتة)."""
    cm = float(carton_meters or 0); cpp = float(cartons_per_pallet or 0)
    carton_m = (float(carton_price or 0) * (1 + float(waste_pct or 0) / 100.0) / cm) if cm > 0 else 0
    pallet_m = (float(pallet_price or 0) / (cm * cpp)) if (cm > 0 and cpp > 0) else 0
    return dict(carton_per_m=r4(carton_m), pallet_per_m=r4(pallet_m), total_per_m=r4(carton_m + pallet_m))


def bom_list() -> list[dict]:
    with db.session() as s:
        out = []
        for b in s.scalars(select(CostBom).order_by(CostBom.size)):
            c = meter_cost_from_bom(b.carton_price, b.carton_meters, b.cartons_per_pallet, b.pallet_price, b.waste_pct)
            out.append(dict(id=b.id, size=b.size, carton_item=b.carton_item, carton_price=r4(b.carton_price),
                            carton_meters=r4(b.carton_meters), cartons_per_pallet=r4(b.cartons_per_pallet),
                            pallet_price=r4(b.pallet_price), waste_pct=r4(b.waste_pct), **c))
        return out


def set_bom(size, carton_item="", carton_price=0, carton_meters=0, cartons_per_pallet=0, pallet_price=0, waste_pct=2, user_name=""):
    size = norm_size(size)
    if not size: raise ValueError("اكتب المقاس")
    if r4(carton_price) <= 0 and r4(pallet_price) <= 0: raise ValueError("اكتب سعر الكرتونة أو البالتة")
    if r4(carton_meters) <= 0: raise ValueError("اكتب أمتار الكرتونة")
    if r4(pallet_price) > 0 and r4(cartons_per_pallet) <= 0: raise ValueError("اكتب عدد الكراتين في البالتة")
    with db.session() as s:
        b = next((x for x in s.scalars(select(CostBom)) if norm_size(x.size) == size), None) or CostBom(); b.size = size
        b.carton_item = (carton_item or "").strip(); b.carton_price = r4(carton_price); b.carton_meters = r4(carton_meters)
        b.cartons_per_pallet = r4(cartons_per_pallet); b.pallet_price = r4(pallet_price); b.waste_pct = r4(waste_pct)
        if not b.id: s.add(b)
        s.commit(); bid = b.id
    _log(user_name, "حفظ معيار تعبئة", size, f"كرتونة {r4(carton_price)} / {r4(carton_meters)} م² — بالتة {r4(pallet_price)} / {r4(cartons_per_pallet)}"); return bid


# ================================================================== المنصرف والتوريدات والمجمّع (من المخزن)
def _costed_moves(section, direction):
    """يمشي على حركات المخزن ويرجّع الوارد (in) أو المنصرف (out) بالتكلفة بالمتوسط المرجح لحظتها."""
    wid = _wh_id(section)
    if not wid: return []
    unit = _unit(section)
    with db.session() as s:
        rows = s.execute(select(StockMove.id, StockMove.item_id, StockMove.date, StockMove.qty, StockMove.unit_cost,
                                StockMove.kind, StockMove.notes, StockMove.ref_no, StockMove.supplier, Item.code, Item.name)
                         .join(Item, StockMove.item_id == Item.id)
                         .where(StockMove.warehouse_id == wid)
                         .order_by(StockMove.item_id, StockMove.date, StockMove.id)).all()
        out = []
        for iid, grp in groupby(rows, key=lambda r: r[1]):
            bal = avg = 0.0
            for r in grp:
                mid, _, date, qty, cost, kind, notes, ref, supplier, code, name = r
                qty = float(qty or 0); cost = float(cost or 0)
                if qty > 0:
                    bal, avg, p = step(bal, avg, qty, cost)
                    if direction == "in":
                        out.append(dict(id=mid, date=date, code=code, name=name, qty=r4(qty), unit=unit,
                                        unit_cost=r4(p), value=r2(qty * p), priced=bool(cost), permit=wh.doc_no(mid, qty, 0, ref),
                                        supplier=supplier or "", kind=kind or "وارد"))
                else:
                    if direction == "out" and is_issue(kind):
                        out.append(dict(id=mid, date=date, code=code, name=name, qty=r4(-qty), unit=unit,
                                        unit_cost=r4(avg), value=r2(-qty * avg), dept=((notes or "").split(" — ")[0].strip() or "غير محدّد"), notes=notes or "",
                                        permit=wh.doc_no(mid, qty, 0, ref), kind=kind or "صرف"))
                    bal += qty
        out.sort(key=lambda r: (str(r["date"]), r["id"]), reverse=True)
        return out


def issues_list(section="قطع غيار", d1=None, d2=None) -> list[dict]:
    """بيان تكلفة المنصرف (الصرف للإنتاج/الأقسام) بالمتوسط المرجح لحظة الصرف."""
    out = _costed_moves(section, "out")
    if d1: out = [r for r in out if str(r["date"]) >= str(d1)]
    if d2: out = [r for r in out if str(r["date"]) <= str(d2)]
    return out


def receipts_log(section="قطع غيار", d1=None, d2=None) -> list[dict]:
    """سجل أذونات الوارد والتوريدات للمخزن."""
    out = _costed_moves(section, "in")
    if d1: out = [r for r in out if str(r["date"]) >= str(d1)]
    if d2: out = [r for r in out if str(r["date"]) <= str(d2)]
    return out


def dept_costs(section="قطع غيار", d1=None, d2=None) -> list[dict]:
    """مجمّع تكاليف الأقسام: المنصرف مجمّع حسب القسم المنصرف له (من بيان الصرف)."""
    pool = {}
    for r in issues_list(section, d1, d2):
        d = r["dept"] or "غير محدّد"
        p = pool.setdefault(d, dict(dept=d, count=0, qty=0.0, value=0.0))
        p["count"] += 1; p["qty"] = r4(p["qty"] + r["qty"]); p["value"] = r2(p["value"] + r["value"])
    return sorted(pool.values(), key=lambda x: -x["value"])


# ================================================================== بطاقات التصاميم والأحبار (Gr/Mq)
def design_cards(q="") -> list[dict]:
    with db.session() as s:
        out = []
        for d in s.scalars(select(DesignCard).where(DesignCard.active == True).order_by(DesignCard.code)):  # noqa: E712
            if q and _fold(q) not in _fold(f"{d.code} {d.name} {d.size}"): continue
            try: colors = json.loads(d.colors or "{}")
            except Exception: colors = {}
            out.append(dict(id=d.id, code=d.code, name=d.name, size=d.size, machine=d.machine,
                            total_grmq=r4(d.total_grmq), colors=colors, ink_cost_m2=r4(d.ink_cost_m2), ink_price=r2((d.ink_cost_m2 or 0) / d.total_grmq * 1000) if d.total_grmq else 0,
                            colors_txt=" · ".join(f"{k}:{v}" for k, v in colors.items())))
        return out


def save_design(code, name="", size="", machine="V3", colors=None, ink_price_per_kg=0, rid=None, user_name=""):
    """rid = تعديل بطاقة موجودة. من غيره = بطاقة جديدة والكود الموجود مرفوض (كان بيمسح القديمة من غير سؤال).
    حفظ بطاقة تصميم + حساب تكلفة الأحبار للمتر = (مجموع Gr/Mq × سعر كيلو الحبر) ÷ 1000."""
    code = (code or "").strip()
    if not code: raise ValueError("اكتب كود التصميم")
    colors = {k: v for k, v in (colors or {}).items() if float(v or 0) > 0}
    if not colors: raise ValueError("اكتب معدل لون واحد على الأقل")
    if float(ink_price_per_kg or 0) <= 0: raise ValueError("اكتب سعر كيلو الحبر")
    total = sum(float(v or 0) for v in colors.values())
    ink_cost = r4(total * float(ink_price_per_kg or 0) / 1000.0)
    with db.session() as s:
        if s.scalar(select(DesignCard.id).where(DesignCard.code == code, DesignCard.active == True, DesignCard.id != (rid or 0))): raise ValueError(f"الكود «{code}» موجود لتصميم تاني — لو عايز تغيّره اختاره ودوس «تعديل»")  # noqa: E712
        d = s.get(DesignCard, rid) if rid else DesignCard()
        if d is None: raise ValueError("التصميم مش موجود")
        old = r4(d.ink_cost_m2); d.code = code; d.name = (name or "").strip(); d.size = norm_size(size); d.machine = machine
        d.colors = json.dumps(colors, ensure_ascii=False); d.total_grmq = r4(total); d.ink_cost_m2 = ink_cost
        if not d.id: s.add(d)
        s.commit(); did = d.id
    _log(user_name, "تعديل بطاقة تصميم" if rid else "بطاقة تصميم جديدة", code, f"تكلفة الحبر/م²: " + (f"{old:,.4f} ← " if rid else "") + f"{ink_cost:,.4f}"); return did


# ================================================================== حصر الإنتاج التام (بالفرز)
SORTS = ["أول", "ثاني", "تجاري", "رابع"]


def production_census(d1=None, d2=None, line="", design="", q="") -> list[dict]:
    with db.session() as s:
        st = select(ProductionRun).order_by(ProductionRun.date.desc(), ProductionRun.id.desc())
        if d1: st = st.where(ProductionRun.date >= d1)
        if d2: st = st.where(ProductionRun.date <= d2)
        if line: st = st.where(ProductionRun.line == line)
        if design: st = st.where(db.hit(design, ProductionRun.design))
        if q: st = st.where(or_(db.hit(q, ProductionRun.design), db.hit(q, ProductionRun.line), db.hit(q, ProductionRun.size)))
        rows = []
        for p in s.scalars(st.limit(5000)):
            tot = r2(p.first + p.second + p.commercial + p.fourth)
            rows.append(dict(id=p.id, date=p.date, line=p.line, design=p.design, size=p.size,
                             first=r2(p.first), second=r2(p.second), commercial=r2(p.commercial),
                             fourth=r2(p.fourth), total=tot, notes=p.notes))
        return rows


def production_totals(rows) -> dict:
    f = lambda k: r2(sum(x[k] for x in rows))
    tot = f("total")
    first = f("first")
    return dict(first=first, second=f("second"), commercial=f("commercial"), fourth=f("fourth"),
                total=tot, count=len(rows), first_pct=r2(first / tot * 100) if tot else 0)


def add_production(date, line, design, size, first=0, second=0, commercial=0, fourth=0, notes="", user_name=""):
    if min(r4(x) for x in (first, second, commercial, fourth)) < 0: raise ValueError("الكمية ماينفعش بالسالب")
    if not any(r4(x) for x in (first, second, commercial, fourth)): raise ValueError("اكتب كمية فرز واحد على الأقل")
    with db.session() as s:
        p = ProductionRun(date=date or dt.date.today(), line=(line or "").strip(), design=(design or "").strip(),
                          size=norm_size(size), first=r4(first), second=r4(second), commercial=r4(commercial),
                          fourth=r4(fourth), notes=(notes or "").strip(), created_by=user_name)
        s.add(p); s.commit(); pid = p.id; inf = f"{p.date:%d/%m/%Y} — {p.line} — {p.design} {p.size}"
    _log(user_name, "حصر إنتاج", inf, f"{r2(first + second + commercial + fourth):,.2f} م²"); return pid


def production_template(path):
    import openpyxl
    wb = openpyxl.Workbook(); ws = wb.active; ws.title = "حصر الإنتاج"
    ws.append(["التاريخ", "الخط", "التصميم", "المقاس", "فرز أول م²", "فرز ثاني م²", "تجاري م²", "رابع/كسر م²"])
    ws.append([f"{dt.date.today():%d/%m/%Y}", "خط 1", "fashion/121", "60×60", 1000, 120, 60, 30])
    try: ws.sheet_view.rightToLeft = True
    except Exception: pass
    wb.save(path); return path


def _dmy(s, f):
    try: return dt.datetime.strptime(s.strip()[:10], f).date()
    except ValueError: return None


def import_production(path, user_name="", info=None) -> int:
    """استيراد شيت إكسيل الإنتاج: التاريخ|الخط|التصميم|المقاس|أول|ثاني|تجاري|رابع.
    كله أو مفيش: أي سطر غلط بيوقف الاستيراد برسالة بالسطر. السطر المتسجّل قبل كده بالظبط بيتساب (info["skipped"])."""
    import openpyxl
    wb = openpyxl.load_workbook(path, data_only=True); rows = list(wb.active.iter_rows(values_only=True)); wb.close(); info = info if info is not None else {}; info["skipped"] = 0; new, bad = [], []
    for n, r in enumerate(rows, 1):
        if not r or all(c in (None, "") for c in r): continue
        g = lambda i: (str(r[i]).strip() if len(r) > i and r[i] is not None else "")
        if "التاريخ" in g(0) or g(1) == "الخط" or g(2) == "التصميم": continue
        d = r[0]
        if isinstance(d, dt.datetime): d = d.date()
        elif isinstance(d, str): d = next((x for x in (_dmy(d, f) for f in ("%Y-%m-%d", "%d/%m/%Y", "%d-%m-%Y", "%Y/%m/%d")) if x), None)
        if not isinstance(d, dt.date):
            if g(0) in ("", "الإجمالي", "اجمالي", "الاجمالي", "إجمالي") and not g(2): continue          # سطر الإجمالي في آخر الشيت
            bad.append(f"سطر {n}: التاريخ «{r[0] or ''}» مش مفهوم — اكتبه يوم/شهر/سنة"); continue
        v = []
        for i in range(4, 8):
            try: x = float(g(i).replace(",", "") or 0)
            except ValueError: bad.append(f"سطر {n}: الكمية «{g(i)}» مش رقم"); break
            if x < 0: bad.append(f"سطر {n}: الكمية بالسالب ({g(i)})"); break
            v.append(r4(x))
        if len(v) < 4: continue
        if not any(v): bad.append(f"سطر {n}: كل الكميات أصفار"); continue
        new.append((d, g(1), g(2), norm_size(g(3)), *v))
    if bad: raise ValueError("\n".join(bad[:12]) + (f"\n… و{len(bad) - 12} سطر كمان" if len(bad) > 12 else "") + "\n\nماتسجّلش حاجة — صلّح الملف وارجع استورده.")
    if not new: raise ValueError("مفيش سطور إنتاج في الملف")
    with db.session() as s:
        have = {(p.date, p.line, p.design, norm_size(p.size), r4(p.first), r4(p.second), r4(p.commercial), r4(p.fourth)) for p in s.scalars(select(ProductionRun).where(ProductionRun.date >= min(x[0] for x in new), ProductionRun.date <= max(x[0] for x in new)))}
        add = [x for x in new if x not in have]; info["skipped"] = len(new) - len(add)
        s.add_all([ProductionRun(date=x[0], line=x[1], design=x[2], size=x[3], first=x[4], second=x[5], commercial=x[6], fourth=x[7], created_by=user_name) for x in add]); s.commit()
    _log(user_name, "استيراد حصر إنتاج", f"{len(add)} سطر", f"متسجّل قبل كده: {info['skipped']}"); return len(add)


# ================================================================== كارتة تكلفة المتر للمنتج التام + CPS
def product_meter_cost(design_code="", size="") -> dict:
    """تكلفة المتر المربع للمنتج التام = أحبار (بطاقة التصميم) + تعبئة (BOM المقاس)."""
    ink = pack = 0.0
    with db.session() as s:
        if design_code:
            d = s.scalar(select(DesignCard).where(DesignCard.code == design_code, DesignCard.active == True))  # noqa: E712
            if d:
                ink = r4(d.ink_cost_m2)
                if not size: size = d.size
        if size:
            size = norm_size(size); b = next((x for x in s.scalars(select(CostBom)) if norm_size(x.size) == size), None)
            if b:
                c = meter_cost_from_bom(b.carton_price, b.carton_meters, b.cartons_per_pallet, b.pallet_price, b.waste_pct)
                pack = c["total_per_m"]
    return dict(design=design_code, size=size, has_ink=ink > 0, has_bom=pack > 0, ink=r4(ink), packaging=r4(pack), total=r4(ink + pack))


def cps_reconcile(d1=None, d2=None) -> dict:
    """مطابقة حصر المصنع (الإنتاج التام بالفرز) مع أذونات إضافة مخزن الإنتاج التام."""
    prod = production_totals(production_census(d1, d2))
    fin = wh.wh_by_kind("finished"); added = 0.0
    if fin:
        with db.session() as s:
            st = select(func.coalesce(func.sum(StockMove.qty), 0)).where(StockMove.warehouse_id.in_([w["id"] for w in (fin, wh.wh_by_kind("export")) if w]), StockMove.qty > 0,
                                                                                  *[~func.coalesce(StockMove.kind, "").contains(k) for k in NOT_PRODUCTION])
            if d1: st = st.where(StockMove.date >= d1)
            if d2: st = st.where(StockMove.date <= d2)
            added = float(s.scalar(st) or 0)
    return dict(census_total=prod["total"], census_first=prod["first"], warehouse_added=r2(added),
                diff=r2(prod["total"] - added), matched=abs(prod["total"] - added) < 0.5)


# ================================================================== الخلطات المعيارية (Recipes)
def recipes_list() -> list[dict]:
    with db.session() as s:
        out = []
        for r in s.scalars(select(Recipe).order_by(Recipe.kind, Recipe.code)):
            try: comp = json.loads(r.components or "[]")
            except Exception: comp = []
            cost = r2(sum(float(c.get("pct", 0)) / 100.0 * float(c.get("price", 0)) for c in comp))
            out.append(dict(id=r.id, code=r.code, name=r.name, kind=r.kind, components=comp,
                            comp_txt=" + ".join(f"{c.get('name','')} {c.get('pct',0)}%" for c in comp),
                            cost_per_unit=cost, notes=r.notes))
        return out


def save_recipe(code, name="", kind="جسم", components=None, notes=None, rid=None, user_name=""):
    """rid = تعديل خلطة موجودة. من غيره = خلطة جديدة، والكود الموجود مرفوض (عشان مكوّنات القديمة ماتتمسحش)."""
    code = (code or "").strip()
    if not code: raise ValueError("اكتب كود الخلطة")
    with db.session() as s:
        components = [c for c in (components or []) if (c.get("name") or "").strip() and float(c.get("pct") or 0) > 0]
        if not components: raise ValueError("اكتب خامة واحدة على الأقل ونسبتها")
        tot = sum(float(c["pct"]) for c in components)
        if tot > 100.01: raise ValueError(f"مجموع النسب {tot:g}% — مينفعش يعدّي 100%")
        if s.scalar(select(Recipe.id).where(Recipe.code == code, Recipe.id != (rid or 0))): raise ValueError(f"الكود «{code}» موجود لخلطة تانية — لو عايز تغيّرها اختارها ودوس «تعديل المكوّنات»")
        r = s.get(Recipe, rid) if rid else Recipe()
        if r is None: raise ValueError("الخلطة مش موجودة")
        r.code = code
        r.name = (name or "").strip(); r.kind = kind
        r.components = json.dumps(components or [], ensure_ascii=False); r.notes = (notes if notes is not None else r.notes or "").strip()
        if not r.id: s.add(r)
        s.commit(); out = r.id; txt = " + ".join(f"{c['name']} {float(c['pct']):g}%" for c in components)
    _log(user_name, "تعديل خلطة" if rid else "خلطة جديدة", code, txt); return out
