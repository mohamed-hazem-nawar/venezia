# -*- coding: utf-8 -*-
"""الويب: المخازن الستة كاملة — نفس تبويبات البرنامج (sales/ui/wh_pages.py) ونفس المنطق (sales/warehouses.py)."""
import datetime as dt
from urllib.parse import urlencode
from sqlalchemy import select
from sales import db, services as sv, screen_perms as SP, warehouses as wh, finance_import as fi
from sales.models import Item
import fin_web as F
from fin_web import table, ctx, btn, post, modal, m, num, pdate, rng, PR, REFRESH

KEY, TITLE, PERM = "wh_hub", "المخازن (كل المخازن)", ("warehouses",)
GREEN, RED, BLUE, AMBER, TEAL, PURPLE, INK = "#059669", "#DC2626", "#1D4ED8", "#B45309", "#0F766E", "#6D28D9", "#7A1026"
KINDS = [("finished", "مخزن الإنتاج التام"), ("spare", "مخزن قطع الغيار"), ("carton", "مخزن الكرتون"), ("packaging", "مخزن مهمات التعبئة والتغليف"), ("raw", "مخزن المواد الخام"), ("oils", "مخزن الزيوت والشحومات")]
TABS = [("dash", "لوحة المخزن"), ("in", "إذون الإضافة"), ("out", "إذون الصرف"), ("day", "إخطار حركة الصنف لليوم"), ("card", "كارتة الصنف (Bin Card)"), ("bal", "أرصدة وجرد المخزن"), ("log", "سجل الرقابة والتدقيق"), ("grp", "تقرير الأقسام")]
SPARE = [("custody", "أذون صرف العهد الشخصية"), ("equip", "المعدات والكبّات"), ("spare_sup", "موردي قطع الغيار"), ("contractor", "دليل غير المعيّنين والمقاولين")]
REG = {"equip": ("قائمة المعدات والكبّات", "سجل المعدات والأجهزة بالمصنع", "➕ إضافة معدة جديدة", [("كود", "code", "b"), ("اسم المعدة", "name", "r"), ("النوع", "etype", ""), ("المصنع", "factory", ""), ("الحالة", "state", "s")], wh.equip_list, wh.equip_add,
                 [("name", "اسم المعدة"), ("code", "كود المعدة"), ("etype", "النوع"), ("factory", "المصنع/الخط")]),
       "spare_sup": ("قائمة موردي قطع الغيار", "الموردون المسجّلون لقطع الغيار", "➕ إضافة مورد جديد", [("الكود", "code", "b"), ("اسم المورد", "name", "r"), ("التليفون", "phone", ""), ("ملاحظات", "note", "r"), ("الحالة", "state", "s")], wh.spare_supplier_list, wh.spare_supplier_add,
                     [("name", "اسم المورد"), ("code", "الكود"), ("phone", "التليفون"), ("note", "ملاحظات")]),
       "contractor": ("دليل غير المعيّنين والمقاولين", "العمالة المؤقتة والفنيون الخارجيون والمقاولون", "➕ إضافة شخص / فني", [("الاسم", "name", "b"), ("الرقم القومي", "national_id", ""), ("التليفون", "phone", ""), ("المهنة", "job", ""), ("المقاول/الجهة", "party", "r"), ("الحالة", "state", "s")], wh.contractor_list, wh.contractor_add,
                      [("name", "اسم الشخص"), ("national_id", "الرقم القومي"), ("phone", "التليفون"), ("job", "المهنة/التخصص"), ("party", "المقاول/الجهة")])}


def _vis(u):
    v = SP.visible_tabs(u, TITLE); return [k for k in KINDS if k[1] in v] or []


def _spec(kind):
    w = wh.wh_by_kind(kind) or dict(id=0, name=wh.KIND_LABELS.get(kind, "مخزن"), kind=kind); w["unit"] = wh.KIND_UNIT.get(kind, "عدد"); return w


def _w(q, u):
    """المخزن من عنوان الصفحة — ومسموح للمستخدم."""
    kinds = [k for k, _ in _vis(u)]; k = str((q or {}).get("w") or (kinds[0] if kinds else ""))
    if k not in kinds: raise ValueError("مالكش صلاحية على المخزن ده")
    w = _spec(k)
    if not w["id"]: raise ValueError("المخزن ده لسه مش متعرّف في قاعدة البيانات")
    return w


def _items():
    with db.session() as s: return [f"{c} — {nm}" for c, nm in s.execute(select(Item.code, Item.name).order_by(Item.code).limit(6000))]


def _item(text):
    t = (text or "").strip()
    if not t: raise ValueError("اختار الصنف الأول")
    with db.session() as s:
        i = s.scalar(select(Item).where(Item.code == t.split(" — ")[0].strip()))
        if not i: raise ValueError(f"الصنف «{t}» مش موجود في دليل الأصناف")
        return dict(id=i.id, code=i.code, name=i.name)


def page(a, u):
    vis = _vis(u)
    if not vis: return ctx(KEY, TITLE, "", "#64748B", warn="🔒 مالكش صلاحية على أي مخزن — كلّم مدير النظام.")
    kind = a.get("w") if a.get("w") in dict(vis) else vis[0][0]; w = _spec(kind); un = w["unit"]; tabs = TABS + (SPARE if kind == "spare" else [])
    tab = a.get("tab") if a.get("tab") in dict(tabs) else "dash"; ed = F._has(u, *PERM); q = a.get("q", ""); fin = kind == "finished"
    link = lambda **k: f"/p/{KEY}?" + urlencode(dict(dict(w=kind, tab=tab), **k))
    base = dict(navs=[[(n, link(w=k, tab="dash"), k == kind) for k, n in vis], [(n, link(tab=k), k == tab) for k, n in tabs]], hidden=dict(w=kind, tab=tab))
    C = lambda sub, color, kpis=(), tb=(), **k: ctx(KEY, w["name"], sub, color, kpis, list(tb), **{**base, **k})
    grid = dict(view=True, view_export=True, tools=[PR])
    if tab == "dash":
        s = wh.summary(w["id"]); k = [("إجمالي الأصناف بالمخزن", f"{s['n_items']:,}", BLUE), (f"إجمالي الكميات ({un})", m(s["total_boxes"]), GREEN), ("أصناف منخفضة", f"{s['low']:,}", AMBER), ("أصناف نافدة", f"{s['out']:,}", RED), (f"وارد اليوم ({un})", m(s["today_in"]), GREEN), (f"منصرف اليوم ({un})", m(s["today_out"]), RED)]
        if fin: d = wh.finished_today_sales(); k += [("مبيعات اليوم — محلي (كرتونة)", m(d["local"][0]), GREEN), ("مبيعات اليوم — تصدير (كرتونة)", m(d["export"][0]), BLUE), ("دعاية (كرتونة)", m(d["promo"][0]), AMBER), ("إجمالي المنصرف (كرتونة)", m(d["total"][0]), INK)]
        return C("لوحة المخزن — نظرة سريعة على الأصناف والكميات وحركة اليوم", BLUE, k, banner=[REFRESH])
    if tab in ("in", "out", "log"):
        d1, d2, dr = rng(a, 30); dirn = tab if tab != "log" else None; rows = wh.moves(w["id"], direction=dirn, d1=d1, d2=d2, q=q); sup = tab == "in" and not fin
        tin = sum(r["boxes"] for r in rows if r["boxes"] > 0); tout = sum(-r["boxes"] for r in rows if r["boxes"] < 0)
        cols = [("رقم الفاتورة", "ref_no", "b"), ("التاريخ", "date", "d"), ("المورد", "supplier", "r"), ("كود الصنف", "code", "b"), ("بيان الصنف", "name", "r"), (un, "boxes", "m"), ("سعر الوحدة", "unit_cost", "m"), ("القيمة", "value", "m"), ("المستخدم", "user", "")] if sup else \
               [("المستند", "number", "b"), ("التاريخ", "date", "d"), ("نوع الحركة", "kind", ""), ("كود الصنف", "code", "b"), ("بيان الصنف", "name", "r"), (un, "boxes", "m"), ("م²", "qty", "m"), ("البيان", "notes", "r"), ("المستخدم", "user", "")]
        k = [("عدد الإذون", f"{len(rows):,}", INK), (f"إجمالي الوارد ({un})", m(tin), GREEN), ("إجمالي القيمة", m(sum(r["value"] for r in rows)), BLUE) if sup else (f"إجمالي المنصرف ({un})", m(tout), RED)]
        add = ed and tab != "log"; lab = "استلام إذن إضافة جديد" if tab == "in" else "إذن صرف جديد"
        f = [dict(name="item", label="الصنف", type="combo", list="items", required=True, pick=True), dict(name="boxes", label=f"الكمية ({un})", type="money"), dict(name="qty", label="المتر المربع م² (اختياري)", type="money"), dict(name="date", label="التاريخ", type="date", value=str(dt.date.today()))]
        if sup: f += [dict(name="supplier", label="المورد", ph="اسم المورد / الجهة الموردة"), dict(name="ref", label="رقم الفاتورة", ph="رقم فاتورة التوريد / إذن الإضافة"), dict(name="cost", label="سعر الوحدة (لحساب القيمة)", type="money")]
        f += [dict(name="src", label="الجهة", ph="خط الإنتاج / الجهة" if tab == "in" else "جهة الصرف / خط الإنتاج / المعدة"), dict(name="notes", label="البيان", ph="بيان / ملاحظات")]
        return C({"in": "إذون استلام ووارد المخزن", "out": "إذون صرف وخروج المخزن", "log": "كل حركات الوارد والمنصرف بالتفصيل"}[tab], {"in": GREEN, "out": RED, "log": AMBER}[tab], k, [table(cols, rows)], dr=dr, search="كود/اسم الصنف أو البيان", export_title=f"{dict(tabs)[tab]} — {w['name']}",
                 banner=([modal("➕ " + lab, "mv", "green" if tab == "in" else "danger")] if add else []) + [REFRESH], lists=dict(items=_items()) if add else {}, modals=[dict(id="mv", title=f"{lab} — {w['name']}", action="move_" + tab, fields=f, submit="💾 حفظ الإذن")] if add else [], **grid)
    if tab in ("day", "card"):
        d1, d2, dr = rng(a, 0 if tab == "day" else 90); it = None; warn = None
        if a.get("item"):
            try: it = _item(a["item"])
            except ValueError as x: warn = str(x)
        c = wh.bin_card(it["id"], w["id"], d1, d2) if it else dict(rows=[], opening=0, total_in=0, total_out=0, balance=0); s = f" {un}" if tab == "card" else ""
        cols = [("التاريخ", "date", "d"), ("نوع الحركة", "kind", ""), ("رقم الإذن", "number", "b"), ("الجهة/البيان", "source", "r"), (f"وارد{s}", "vin", "m"), (f"منصرف{s}", "vout", "m")]
        if tab == "card": cols += [(f"رصيد{s}", "running", "m")] + ([("وارد م²", "qvin", "m"), ("منصرف م²", "qvout", "m"), ("رصيد م²", "running_qty", "m")] if fin else [])
        cols += [("المستخدم", "user", "")]
        k = [(f"الرصيد الافتتاحي ({un})", m(c["opening"]), BLUE), (f"إجمالي الوارد ({un})", m(c["total_in"]), GREEN), (f"إجمالي المنصرف ({un})", m(c["total_out"]), RED), (f"الرصيد الحالي ({un})", m(c["balance"]), TEAL)] if tab == "card" else ()
        imp = ed and tab == "card"
        return C("تتبّع الوارد والمنصرف والرصيد التراكمي لأي صنف" if tab == "card" else "اختر الصنف وشوف وارده ومنصرفه خلال الفترة", PURPLE if tab == "card" else AMBER, k, [table(cols, c["rows"], id_key=None)], dr=dr, warn=warn, caption=f"{it['code']} — {it['name']}" if it else None, hint=None if it else "اختار الصنف من الخانة تحت عشان تظهر حركته.",
                 filters=[dict(name="item", label="الصنف", type="combo", list="items", value=a.get("item", ""), pick="items", ph="اكتب الكود أو الاسم")], lists=dict(items=_items()), export_title=f"{dict(tabs)[tab]} — {w['name']}", banner=([btn("📋 نموذج", "", href="/fin-api/template/wh_moves"), modal("📥 استيراد حركات", "imp", "green")] if imp else []) + [REFRESH], modals=[F.import_modal("wh_moves")] if imp else [], **grid)
    if tab == "bal":
        st = a.get("st") if a.get("st") in ("متوفر", "منخفض", "نافد") else ""; rows = wh.balances(w["id"], q=q, status=st); cnt = lambda x: f"{sum(1 for r in rows if r['state'] == x):,}"
        tb = table([("كود الصنف", "code", "b"), ("اسم الصنف", "name", "r"), ("المقاس", "size", ""), ("المجموعة", "group", ""), (un, "boxes", "m"), ("م²", "qty", "m"), ("الحالة", "state", "s")], rows, id_key="item_id", data=lambda r: dict(name=f"{r['code']} — {r['name']}", boxes=r["boxes"], bal=m(r["boxes"] or r["qty"])))
        md = [F.import_modal("wh_opening"), dict(id="op", title="رصيد أول المدة — " + w["name"], action="opening", submit="💾 حفظ الرصيد", fields=[dict(name="item", label="الصنف", type="combo", list="items", required=True, pick=True), dict(name="boxes", label=f"الكمية ({un})", type="money"), dict(name="qty", label="المتر المربع م² (اختياري)", type="money"), dict(name="date", label="تاريخ بداية المدة", type="date", value=f"{dt.date.today().year}-01-01")])]
        return C("رصيد أول المدة (يدوي/Excel) + الرصيد الفعلي لكل صنف + حالة التوفّر + جرد فعلي", TEAL, [("إجمالي الأصناف", f"{len(rows):,}", BLUE), (f"إجمالي الكميات ({un})", m(sum(r["boxes"] for r in rows)), GREEN), ("أصناف منخفضة", cnt("منخفض"), AMBER), ("أصناف نافدة", cnt("نافد"), RED)], [tb], search="بحث بالكود أو الاسم", export_title="أرصدة " + w["name"],
                 filters=[dict(name="st", label="الحالة", type="select", options=[("", "كل الحالات"), "متوفر", "منخفض", "نافد"], value=st)], lists=dict(items=_items()) if ed else {}, modals=md if ed else [], view=True, view_export=True, tools=[PR],
                 banner=([modal("➕ رصيد أول المدة", "op", "green"), btn("⬇ نموذج Excel", "", href="/fin-api/template/wh_opening"), modal("📥 استيراد رصيد أول المدة", "imp", ""), btn("📋 تسجيل جرد فعلي", "primary", href=f"/p/warehouse_stocktake?wh={w['id']}")] if ed else []) + [REFRESH])
    if tab == "grp":
        rows = wh.group_report(w["id"], q=q)
        return C("أرصدة الأصناف مجمّعة حسب المجموعة/الفئة مع القيمة التقديرية", TEAL, [("عدد الأقسام", f"{len(rows):,}", BLUE), (f"إجمالي الرصيد ({un})", m(sum(r["total_boxes"] for r in rows)), GREEN), ("إجمالي القيمة التقديرية", m(sum(r["value"] for r in rows)), INK)],
                 [table([("المجموعة / الفئة", "group", "b"), ("عدد الأصناف", "items", ""), (f"إجمالي الرصيد ({un})", "total_boxes", "m"), ("إجمالي م²", "total_qty", "m"), ("القيمة التقديرية", "value", "m")], rows, id_key=None)], search="بحث باسم المجموعة", banner=[REFRESH], export_title="تقرير أقسام " + w["name"], **grid)
    if tab == "custody":
        st = a.get("st") if a.get("st") in ("سارية", "مرتجعة", "مفقودة") else ""; rows = wh.custody_list(q, st); s = wh.custody_stats()
        tb = table([("رقم إذن العهدة", "number", "b"), ("تاريخ الصرف", "date", "d"), ("المستلم", "recipient", "r"), ("نوع المستلم", "recipient_type", ""), ("الوظيفة", "role", ""), ("الصنف/المعدة", "item_desc", "r"), ("العدد", "count", "n"), ("السيريال", "serial", ""), ("الحالة", "status", "s")], rows, data=lambda r: dict(n=r["number"]),
                   acts=(lambda r: [post("↩ إرجاع", "cust_back", "green", confirm=f"العهدة {r['number']} رجعت؟"), post("مفقودة", "cust_lost", "danger", confirm=f"تسجيل العهدة {r['number']} مفقودة؟")] if r["status"] == "سارية" else []) if ed else None)
        f = [dict(name="recipient", label="المستلم", required=True, ph="اسم المستلم (طرف العهدة)"), dict(name="rtype", label="نوع المستلم", type="select", options=["موظف بالشركة", "مقاول", "عامل", "عمالة خارجية", "خارجي"]), dict(name="role", label="الوظيفة"), dict(name="item", label="الصنف/المعدة", required=True), dict(name="count", label="عدد المعدات", type="number", value="1", min=1, max=1000000), dict(name="serial", label="السيريال"), dict(name="notes", label="ملاحظات")]
        return C("إصدار وتوثيق أذون صرف المعدات والأدوات للموظفين والمقاولين", TEAL, [("إجمالي الأذون", f"{s['total']:,}", BLUE), ("عهد سارية", f"{s['active']:,}", GREEN), ("مفقودة", f"{s['lost']:,}", RED)], [tb], search="رقم الإذن / المستلم / الصنف / السيريال", filters=[dict(name="st", label="الحالة", type="select", options=[("", "كل الحالات"), "سارية", "مرتجعة", "مفقودة"], value=st)],
                 banner=([modal("➕ إنشاء إذن صرف عهدة", "cu", "primary")] if ed else []) + [REFRESH], modals=[dict(id="cu", title="إنشاء إذن صرف عهدة", action="custody", fields=f, submit="💾 صرف العهدة")] if ed else [], export_title="أذون العهد", **grid)
    t, sub, add, cols, get, _fn, fs = REG[tab]
    return C(sub, BLUE, (), [table(cols, get(q=q))], search="بحث", banner=([modal(add, "rg", "primary")] if ed else []) + [REFRESH], modals=[dict(id="rg", title=add.replace("➕ ", ""), action=tab, fields=[dict(name=k, label=l, required=k == "name") for k, l in fs])] if ed else [], export_title=t, **grid)


def _move(sign):
    def f(d, u):
        w = _w(d.get("qs"), u); it = _item(d.get("item")); b, q = num(d.get("boxes")), num(d.get("qty")); fin = w["kind"] == "finished"
        if b < 0 or q < 0 or (b <= 0 and q <= 0): raise ValueError("اكتب الكمية")
        note = " — ".join(x for x in ((d.get("src") or "").strip(), (d.get("notes") or "").strip()) if x); sup = sign > 0 and not fin
        sv.add_stock_move(it["id"], w["id"], sign * q, sign * b, kind=("وارد إنتاج تام" if fin else "وارد") if sign > 0 else "منصرف", date=pdate(d.get("date"), dt.date.today()), notes=note, user_name=u.username,
                          supplier=(d.get("supplier") or "") if sup else "", ref_no=(d.get("ref") or "") if sup else "", unit_cost=num(d.get("cost")) if sup else 0.0)
        return "الإذن اتسجّل ✓"
    return f


def a_opening(d, u):
    w = _w(d.get("qs"), u); it = _item(d.get("item")); b, q = num(d.get("boxes")), num(d.get("qty"))
    if b <= 0 and q <= 0: raise ValueError("اكتب الكمية")
    wh.set_opening(it["id"], w["id"], b, q, date=pdate(d.get("date"), dt.date(dt.date.today().year, 1, 1)), user_name=u.username); return "رصيد أول المدة اتسجّل ✓"


def _spare(d, u):
    if _w(d.get("qs"), u)["kind"] != "spare": raise ValueError("العملية دي في مخزن قطع الغيار بس")


def a_custody(d, u): _spare(d, u); return f"اتعمل إذن العهدة {wh.custody_add(d.get('recipient'), d.get('item'), count=int(num(d.get('count')) or 1), recipient_type=d.get('rtype') or 'موظف بالشركة', role=d.get('role'), serial=d.get('serial'), notes=d.get('notes'), user_name=u.username)} ✓"
def a_back(d, u): _spare(d, u); wh.custody_set_status(F._rid(d), "مرتجعة"); return "العهدة رجعت ✓"
def a_lost(d, u): _spare(d, u); wh.custody_set_status(F._rid(d), "مفقودة"); return "اتسجّلت مفقودة"
def _reg(k): return lambda d, u: (_spare(d, u), REG[k][5](*[d.get(x) for x, _ in REG[k][6]], user_name=u.username), "اتضاف ✓")[2]


_KIND = {}                                       # الملف المرفوع → المخزن (المعاينة والحفظ طلبين منفصلين)
def _imp(mk):
    def f(path, apply):
        from flask import request
        from urllib.parse import parse_qsl
        if not apply: _KIND[path] = _w(dict(parse_qsl((request.form.get("qs") or "").lstrip("?"))), F._u())["id"]
        r = mk(_KIND[path])(path, apply); r["preview"] = [["جديد"] + [str(v) for v in x.values()] for x in r["preview"]]
        if apply: _KIND.pop(path, None)
        return r
    return f


def install(nav):
    F.SCREENS[KEY] = (TITLE, PERM); F.BUILD[KEY] = page; y = dt.date.today().year
    for k, fn in dict(move_in=_move(1), move_out=_move(-1), opening=a_opening, custody=a_custody, cust_back=a_back, cust_lost=a_lost, equip=_reg("equip"), spare_sup=_reg("spare_sup"), contractor=_reg("contractor")).items(): F.ACTIONS[(KEY, k)] = (PERM, fn)
    fi.import_wh_opening = _imp(wh.import_opening); fi.import_wh_moves = _imp(wh.import_moves)
    for k in ("wh_opening", "wh_moves"): F.SCREENS[k] = (TITLE, PERM)
    F.IMPORTS["wh_opening"] = ("رصيد أول المدة", "import_wh_opening", PERM, (["كود الصنف", "الكمية", "م²", "التاريخ"], [["C6060", 8666, 13002.84, f"{y}-01-01"]], ("الكمية = العدد/الكراتين حسب وحدة المخزن. م² اختياري (للإنتاج التام).", "التاريخ = بداية المدة. لو فاضي بياخد أول السنة الحالية.", "كود الصنف لازم يكون موجود في دليل الأصناف."), {}))
    F.IMPORTS["wh_moves"] = ("حركات مخزنية", "import_wh_moves", PERM, (["كود الصنف", "نوع الحركة", "الكمية", "م²", "التاريخ", "البيان"], [["C6060", "إضافة", 40, 60.0, f"{y}-01-05", "وارد إنتاج"], ["C6060", "صرف", 10, 15.0, f"{y}-01-09", "منصرف للعميل"]], ("نوع الحركة: لو فيها «صرف/منصرف/خصم» بتتحسب منصرف (−)، غير كده وارد (+).", "كود الصنف لازم يكون موجود في دليل الأصناف."), {}))
    g = next(g for g in nav if g[0] == "المخازن"); g[3].insert(1, (KEY, TITLE))
