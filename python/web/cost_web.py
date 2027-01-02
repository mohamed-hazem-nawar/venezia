# -*- coding: utf-8 -*-
"""الويب: قسم التكاليف كامل (30 شاشة) — نفس الأعمدة والمعادلات اللي في البرنامج (sales/costing.py)."""
import datetime as dt
from sales import costing as cst, services as sv, finance_import as fi
import fin_web as F
from fin_web import table, ctx, btn, post, modal, m, n, num, pdate, rng, XL, PR, REFRESH

VIEW = ("cashbox", "expenses", "reports"); EDIT = ("cost_edit",)
TEAL, GREEN, AMBER, RED, PURPLE, BLUE = "#0F766E", "#166534", "#B45309", "#B91C1C", "#7C3AED", "#1D4ED8"
INK = ["أزرق", "بيج", "أسود", "وردي", "أصفر", "برتقالي"]
f4 = lambda k: (lambda r: f"{r[k]:,.4f}")

# المفتاح: (اسم الشاشة، قسم التكاليف) — نفس ترتيب القايمة في البرنامج
ITEMS = {"cost_spare_items": ("الأرصدة والتكاليف الافتتاحية", "قطع غيار"), "cost_spare_card": ("كارتة الصنف المالية (قطع غيار)", "قطع غيار"), "cost_raw_items": ("دليل وتسعير الخامات", "خامات"), "cost_raw_card": ("كارتة صنف الخامات", "خامات"),
         "cost_carton_items": ("دليل وأرصدة أصناف الكرتون", "كرتون"), "cost_carton_card": ("كارتة صنف المهمات والتعبئة", "تعبئة"), "cost_oil_items": ("دليل وتقييم أصناف الزيوت", "زيوت"), "cost_oil_card": ("كارتة الصنف بالمتوسط", "زيوت")}
PRICING = {"cost_spare_pricing": ("تسعير أذونات الإضافة (قطع غيار)", "قطع غيار"), "cost_raw_pricing": ("تسعير أذونات الخامات", "خامات"), "cost_carton_pricing": ("تسعير أذونات إضافة الكرتون", "كرتون"), "cost_tools_pricing": ("تسعير إضافة الأدوات والمطبوعات", "تعبئة"), "cost_oil_pricing": ("تسعير أذونات الزيوت", "زيوت")}
ISSUES = {"cost_spare_issues": ("بيان تكلفة منصرف قطع الغيار", "قطع غيار"), "cost_carton_issues": ("تسعير منصرف الكرتون والمهمات", "كرتون"), "cost_issues": ("أذونات منصرف التكاليف", "قطع غيار")}
RECEIPTS = {"cost_receipts": ("سجل أذونات وتوريدات المخزن", "كرتون"), "cost_oil_receipts": ("سجل أذون الإضافة والصرف (زيوت)", "زيوت")}
BOM = {"cost_meter_calc": "حاسبة تكلفة المتر المربع", "cost_bom": "معايير تكلفة التعبئة للمتر"}
RECIPES = {"cost_recipes": "بطاقات الخلطات والمعايير", "cost_mix": "تسجيل خلط المبخور"}
CENSUS = {"cost_census": "لوحة حصر الإنتاج التام", "cost_qc_census": "حصر الرقابة الفنية", "cost_census_import": "استيراد شيت إكسيل الإنتاج"}
ONE = {"cost_designs": "سجل بطاقات التكلفة المحفوظة", "cost_pool": "مجمع تكاليف الأقسام", "cost_product_meter": "كارتة تكلفة المتر المربع", "cost_cps_match": "مطابقة إضافات المخزن (CPS)", "cost_audit": "سجل رقابة وتدقيق التكاليف"}
TITLES = {**{k: v[0] for d in (ITEMS, PRICING, ISSUES, RECEIPTS) for k, v in d.items()}, **BOM, **RECIPES, **CENSUS, **ONE}
NAV = ("التكاليف", "🧮", "#9D174D", [
    ("::sub", "قسم قطع الغيار", [(k, TITLES[k]) for k in ("cost_spare_items", "cost_spare_pricing", "cost_spare_card", "cost_spare_issues")]),
    ("::sub", "قسم خامات الإنتاج", [(k, TITLES[k]) for k in ("cost_raw_items", "cost_raw_pricing", "cost_raw_card", "cost_meter_calc", "cost_recipes", "cost_designs")]),
    ("::sub", "الكرتون ومهمات التعبئة والمصنعيات", [(k, TITLES[k]) for k in ("cost_carton_items", "cost_carton_pricing", "cost_tools_pricing", "cost_carton_card", "cost_carton_issues", "cost_bom", "cost_receipts")]),
    ("::sub", "مخزن وتكاليف الزيوت", [(k, TITLES[k]) for k in ("cost_oil_items", "cost_oil_pricing", "cost_oil_card", "cost_oil_receipts", "cost_pool")]),
    ("::sub", "تكاليف الإنتاج التام", [(k, TITLES[k]) for k in ("cost_census", "cost_qc_census", "cost_census_import", "cost_product_meter", "cost_cps_match", "cost_mix")]),
    ("cost_issues", TITLES["cost_issues"]), ("cost_audit", TITLES["cost_audit"])])

can = lambda u: sv.can(u, "cost_edit")


def p_items(key):
    title, sec = ITEMS[key]
    def page(a, u):
        rows = cst.items_valued(sec, a.get("q", "")); st = cst.item_stats(sec); ed = can(u); card = a.get("item")
        tb = [table([("كود الصنف", "code", "b"), ("اسم الصنف ومواصفاته", "name", "r"), ("المجموعة", "grp", ""), ("الوحدة", "unit", ""), ("الرصيد المخزني", "balance", "n"), ("المتوسط المرجح", f4("avg"), ""), ("قيمة الرصيد", "value", "m")], rows,
                    title=title, acts=lambda r: [btn("👁 كارتة الصنف", "blue", href=f"/p/{key}?item={r['id']}")], data=lambda r: dict(code=r["code"], name=r["name"], grp=r["grp"]))]
        cap = None
        if card and str(card).isdigit():
            head, mv = cst.item_card(int(card), sec)
            if head:
                tb = [table([("التاريخ", "date", "d"), ("الحركة", "kind", ""), ("رقم الإذن", "permit", "b"), ("المورد / الجهة", "party", "r"), ("الكمية", "qty", "n"), ("سعر الوحدة", f4("price"), ""), ("القيمة", "value", "m"), ("الرصيد التراكمي", "bal", "n"), ("المتوسط المرجح", f4("avg"), "")], mv, title=f"كارتة {head['code']}", tid="card")]
                cap = f"كارتة الصنف: {head['code']} — {head['name']}   |   الرصيد {n(head['balance'])} {head['unit']}   |   المتوسط {head['avg']:,.4f}   |   القيمة {m(head['value'])} ج.م"
        ban = ([btn("↩ رجوع للقايمة", "", href=f"/p/{key}")] if cap else []) + (F.import_btns(key) if ed else []) + [REFRESH]
        return ctx(key, title, "أصناف المخزن المناظر بأرصدتها ومتوسطها المرجح وقيمتها — جاية من حركات المخزن مباشرة", "#9D174D",
                   [("عدد الأصناف", f"{st['count']:,}", "#9D174D"), ("قيمة المخزون بالمتوسط", m(st["value"]) + " ج.م", GREEN), ("أذونات بانتظار التسعير", f"{st['unpriced']:,}", AMBER)], tb, banner=ban, caption=cap,
                   search=None if cap else "بحث بالكود / الاسم…", view=True, view_export=True, export_title=f"تكاليف_{sec}", tools=[PR] + ([modal("✏️ تعديل الصنف المحدّد", "it", "primary", row=True, need="اختر صنف من القايمة")] if ed and not cap else []),
                   modals=([F.import_modal(key), dict(id="it", title="تعديل بيانات الصنف", action="item", row=True, rowtext="{code} — {name}", hint="السعر بيتحدد من «تسعير الأذونات»، مش من هنا.", fields=[
                       dict(name="code", label="كود الصنف", required=True, bind="code"), dict(name="name", label="اسم الصنف", required=True, bind="name"), dict(name="grp", label="المجموعة", bind="grp")])] if ed else []))
    return page


def p_pricing(key):
    title, sec = PRICING[key]
    def page(a, u):
        rows = cst.unpriced_receipts(sec); ed = can(u)
        tb = table([("رقم الإذن", "permit_no", "b"), ("التاريخ", "date", "d"), ("المورد / الجهة", "party", "r"), ("كود الصنف", "code", ""), ("اسم الصنف", "name", "r"), ("الكمية", "qty", "n"), ("الوحدة", "unit", "")], rows, id_key="move_id",
                   data=lambda r: dict(no=r["permit_no"] or "—", name=r["name"], qty=n(r["qty"])))
        return ctx(key, title, "قسم التكاليف هو اللي بيسعّر — حركات الوارد اللي داخلة المخزن من غير سعر، تحط لها سعر الوحدة فالمتوسط المرجح يتحدّث", AMBER,
                   [("أذونات بانتظار التسعير", f"{len(rows):,}", AMBER), ("إجمالي الكميات غير المسعّرة", m(sum(r["qty"] for r in rows)), "#0F172A")], [tb], banner=[REFRESH], view=True, view_export=True, export_title="أذونات غير مسعرة",
                   tools=([modal("💾 تسعير الإذن المحدّد", "pr", "primary", row=True, need="اختر إذن من القايمة.")] if ed else []) + [PR],
                   modals=[dict(id="pr", title="تسعير الإذن", action="price", row=True, rowtext="إذن {no} — {name} — الكمية {qty}", submit="💾 اعتماد السعر", fields=[dict(name="price", label="سعر الوحدة", type="signed", required=True, ph="0.0000")])] if ed else [])
    return page


def p_issues(key):
    title, sec = ISSUES[key]
    def page(a, u):
        d1, d2, dr = rng(a, 30); rows = cst.issues_list(sec, d1, d2); tot = sum(r["value"] for r in rows)
        tb = table([("التاريخ", "date", "d"), ("رقم الإذن", "permit", ""), ("كود الصنف", "code", "b"), ("اسم الصنف", "name", "r"), ("القسم المنصرف له", "dept", "r"), ("الكمية", "qty", "n"), ("تكلفة الوحدة", f4("unit_cost"), ""), ("القيمة", "value", "m")], rows)
        return ctx(key, title, "تكلفة المنصرف للإنتاج والأقسام بالمتوسط المرجح لحظة الصرف", RED, [("عدد الحركات", f"{len(rows):,}", RED), ("إجمالي تكلفة المنصرف", m(tot) + " ج.م", GREEN), ("إجمالي الكميات المنصرفة", f"{sum(r['qty'] for r in rows):,.0f}", BLUE)],
                   [tb], banner=[REFRESH], dr=dr, view=True, view_export=True, export_title="منصرف_" + sec, tools=[PR])
    return page


def p_receipts(key):
    title, sec = RECEIPTS[key]
    def page(a, u):
        d1, d2, dr = rng(a, 60); rows = cst.receipts_log(sec, d1, d2); pr = sum(1 for r in rows if r["priced"])
        tb = table([("التاريخ", "date", "d"), ("رقم الإذن", "permit", ""), ("المورد", "supplier", "r"), ("كود الصنف", "code", "b"), ("اسم الصنف", "name", "r"), ("الكمية", "qty", "n"), ("سعر الوحدة", lambda r: f"{r['unit_cost']:,.4f}" if r["priced"] else "—", ""),
                    ("القيمة", lambda r: f"{r['value']:,.2f}" if r["priced"] else "", ""), ("الحالة", lambda r: "مسعّر" if r["priced"] else "بانتظار التسعير", "s")], rows)
        return ctx(key, title, "كل أذونات الوارد والتوريدات للمخزن مع قيمتها وحالة التسعير", GREEN, [("عدد الأذونات", f"{len(rows):,}", GREEN), ("مسعّرة", f"{pr:,}", BLUE), ("بانتظار التسعير", f"{len(rows) - pr:,}", AMBER)],
                   [tb], banner=[REFRESH], dr=dr, view=True, view_export=True, export_title="توريدات_" + sec, tools=[PR])
    return page


def p_bom(key):
    title = BOM[key]
    def page(a, u):
        rows = cst.bom_list(); ed = can(u); g = lambda k, d="0": a.get(k) or d
        try: c = cst.meter_cost_from_bom(num(g("cp")), num(g("cm")), num(g("cpp")), num(g("pp")), num(g("wp", "2")))
        except ValueError: c = cst.meter_cost_from_bom(0, 0, 0, 0)
        tb = table([("المقاس", "size", "b"), ("الكرتونة", "carton_item", "r"), ("سعر الكرتونة", f4("carton_price"), ""), ("أمتار الكرتونة", f4("carton_meters"), ""), ("كراتين/بالتة", lambda r: f"{r['cartons_per_pallet']:,.2f}", ""), ("سعر البالتة", f4("pallet_price"), ""),
                    ("هالك %", lambda r: f"{r['waste_pct']:,.1f}", ""), ("كرتون/م", f4("carton_per_m"), ""), ("بالتة/م", f4("pallet_per_m"), ""), ("إجمالي تكلفة المتر", lambda r: f"{r['total_per_m']:,.4f} ج/م²", "b")], rows)
        F_ = [("cp", "سعر الكرتونة"), ("cm", "أمتار الكرتونة (م²)"), ("cpp", "كراتين / بالتة"), ("pp", "سعر البالتة الخشبية"), ("wp", "الهالك المعياري %")]
        return ctx(key, title, "تكلفة التعبئة للمتر = تكلفة الكرتون + تكلفة البالتة · الكرتون/م = (سعر الكرتونة×(1+هالك))÷أمتار الكرتونة · البالتة/م = سعر البالتة÷(أمتار الكرتونة×كراتين/بالتة)", TEAL,
                   [("تكلفة الكرتون/م", f"{c['carton_per_m']:,.4f}", BLUE), ("تكلفة البالتة/م", f"{c['pallet_per_m']:,.4f}", AMBER), ("إجمالي تكلفة التعبئة للمتر", f"{c['total_per_m']:,.4f} ج.م/م²", TEAL)], [tb], banner=([modal("💾 معيار جديد (BOM)", "bom", "primary")] if ed else []) + [REFRESH],
                   filters=[dict(name=k, label=l, type="number", value=a.get(k, "2" if k == "wp" else "")) for k, l in F_], view=True, view_export=True, export_title="معايير التعبئة", tools=[PR], hint="اكتب الأرقام في الخانات والحساب بيظهر في الكروت فوق.",
                   modals=[dict(id="bom", title="حفظ معيار تعبئة (المقاس الموجود بيتحدّث)", action="bom", fields=[dict(name="size", label="المقاس", required=True, ph="60×60"), dict(name="citem", label="الكرتونة المخصصة (كود/اسم)")] + [dict(name=k, label=l, type="signed", value=a.get(k, "2" if k == "wp" else "")) for k, l in F_])] if ed else [])
    return page


def p_recipes(key):
    title = RECIPES[key]
    def page(a, u):
        rows = cst.recipes_list(); ed = can(u)
        tb = table([("كود الخلطة", "code", "b"), ("الاسم", "name", "r"), ("النوع", "kind", "s"), ("المكوّنات (الخامة ونسبتها)", "comp_txt", "r"), ("تكلفة الوحدة", "cost_per_unit", "m")], rows, data=lambda r: dict(code=r["code"], name=r["name"] or "", kind=r["kind"], **{f"{k}{i}": c.get(v, "") for i, c in enumerate(r["components"][:6], 1) for k, v in (("n", "name"), ("p", "pct"), ("c", "price"))}))
        comp = [x for i in range(1, 7) for x in (dict(name=f"n{i}", label=f"الخامة {i}"), dict(name=f"p{i}", label="النسبة %", type="signed"), dict(name=f"c{i}", label="سعر الوحدة", type="signed"))]
        fs = [dict(name="code", label="كود الخلطة", required=True, ph="REC-BODY-STD"), dict(name="name", label="اسم الخلطة"), dict(name="kind", label="النوع", type="select", options=["جسم", "بطانة", "جليز", "حبر", "أخرى"])] + comp; H_ = "تكلفة الخلطة = مجموع (النسبة × السعر). المجموع مايعدّيش 100%."
        return ctx(key, title, "الخلطات المعيارية (جسم/بطانة/جليز/حبر) ومكوّناتها وتكلفتها للوحدة", BLUE, [("عدد الخلطات", f"{len(rows):,}", BLUE)], [tb], banner=([modal("➕ خلطة جديدة", "rc", "primary")] if ed else []) + [REFRESH], view=True, view_export=True, export_title="الخلطات", tools=([modal("✏️ تعديل المكوّنات", "re", "primary", row=True, need="اختر خلطة من القايمة")] if ed else []) + [PR],
                   modals=[dict(id="rc", title="خلطة معيارية", action="recipe", wide=True, hint=H_, fields=fs), dict(id="re", title="تعديل الخلطة", action="recipe_edit", row=True, rowtext="{code} — {name}", wide=True, hint=H_, fields=[dict(x, bind=x["name"]) for x in fs])] if ed else [])
    return page


def p_designs(a, u):
    rows = cst.design_cards(a.get("q", "")); ed = can(u)
    tb = table([("كود التصميم", "code", "b"), ("الاسم", "name", "r"), ("المقاس", "size", ""), ("الماكينة", "machine", "s"), ("معدلات الألوان (Gr/Mq)", "colors_txt", "r"), ("إجمالي Gr/Mq", f4("total_grmq"), ""), ("تكلفة الأحبار/م²", f4("ink_cost_m2"), "")], rows)
    return ctx("cost_designs", "بطاقات التصاميم والمعايرة (Gr/Mq)", "معدلات استهلاك الأحبار لكل تصميم وتكلفتها للمتر", PURPLE, [("عدد البطاقات", f"{len(rows):,}", PURPLE)], [tb], banner=([modal("➕ بطاقة تصميم", "ds", "primary")] if ed else []) + [REFRESH], search="بحث بالكود / الاسم…",
               view=True, view_export=True, export_title="بطاقات التصميم", tools=[PR], modals=[dict(id="ds", title="بطاقة تصميم (الكود الموجود بيتحدّث)", action="design", wide=True, hint="تكلفة الأحبار للمتر = مجموع المعدلات × سعر الكيلو ÷ 1000", fields=[
                   dict(name="code", label="كود التصميم", required=True), dict(name="name", label="اسم التصميم"), dict(name="size", label="المقاس", ph="60×60"), dict(name="machine", label="المصنع/الماكينة", type="select", options=["V3", "V2", "V1"]), dict(name="ink", label="سعر كيلو الحبر (ج.م)", type="signed", value="1000")]
                   + [dict(name=f"k{i}", label=f"{c} (Gr/Mq)", type="signed") for i, c in enumerate(INK)])] if ed else [])


def p_census(key):
    title = CENSUS[key]
    def page(a, u):
        d1, d2, dr = rng(a, 30); rows = cst.production_census(d1, d2); t = cst.production_totals(rows); ed = can(u)
        tb = table([("التاريخ", "date", "d"), ("الخط", "line", "s"), ("التصميم", "design", "b"), ("المقاس", "size", ""), ("فرز أول", "first", "n"), ("فرز ثاني", "second", "n"), ("تجاري", "commercial", "n"), ("رابع/كسر", "fourth", "n"), ("الإجمالي م²", "total", "n")], rows)
        return ctx(key, title, "حصر الإنتاج التام بالفرز (أول/ثاني/تجاري/رابع) لكل خط وتصميم", PURPLE, [("إجمالي الإنتاج", f"{t['total']:,.0f} م²", PURPLE), ("فرز أول", f"{t['first']:,.0f}", GREEN), ("فرز ثاني", f"{t['second']:,.0f}", BLUE), ("تجاري+رابع", f"{t['commercial'] + t['fourth']:,.0f}", AMBER), ("نسبة الأول %", f"{t['first_pct']:,.1f}%", TEAL)],
                   [tb], banner=([modal("➕ تسجيل حصر", "pd", "primary")] + F.import_btns(key) if ed else []) + [REFRESH], dr=dr, view=True, view_export=True, export_title="حصر_الإنتاج", tools=[PR],
                   modals=[F.import_modal(key), dict(id="pd", title="حصر إنتاج تام (الرقابة الفنية) بالفرز", action="census", fields=[dict(name="date", label="التاريخ", type="date", value=str(dt.date.today())), dict(name="line", label="خط الإنتاج", ph="خط 1 / 2 / 3"), dict(name="design", label="التصميم"), dict(name="size", label="المقاس", ph="60×60")]
                                                      + [dict(name=f"s{i}", label=f"فرز {s} (م²)", type="signed") for i, s in enumerate(cst.SORTS)])] if ed else [])
    return page


def p_pool(a, u):
    sec = a.get("sec") if a.get("sec") in cst.SECTIONS else "زيوت"; d1, d2, dr = rng(a, 30); rows = cst.dept_costs(sec, d1, d2); g = sum(r["value"] for r in rows) or 1
    tb = table([("القسم / مركز التكلفة", "dept", "b"), ("عدد الحركات", "count", "n"), ("إجمالي الكميات", "qty", "n"), ("إجمالي القيمة", "value", "m"), ("النسبة %", lambda r: f"{r['value'] / g * 100:,.1f}%", "")], rows)
    return ctx("cost_pool", "مجمّع تكاليف الأقسام", "إجمالي تكلفة المنصرف مجمّعة حسب القسم المنصرف له — لتوزيع التكاليف على الأقسام", TEAL, [("عدد الأقسام", f"{len(rows):,}", TEAL), ("إجمالي تكلفة المنصرف", m(sum(r["value"] for r in rows)) + " ج.م", GREEN)], [tb], banner=[REFRESH], dr=dr,
               filters=[dict(name="sec", label="القسم المصدر", type="select", options=cst.SECTIONS, value=sec)], view=True, view_export=True, export_title="مجمع_الأقسام", tools=[PR])


def p_product_meter(a, u):
    c = cst.product_meter_cost(a.get("design", "").strip(), a.get("size", "").strip())
    return ctx("cost_product_meter", "كارتة تكلفة المتر المربع", "تكلفة المتر للمنتج التام = تكلفة الأحبار (بطاقة التصميم) + تكلفة التعبئة (BOM المقاس)", TEAL,
               [("التصميم / المقاس", f"{c['design'] or '—'} · {c['size'] or '—'}", "#0F172A"), ("تكلفة الأحبار للمتر", f"{c['ink']:,.4f}", PURPLE), ("تكلفة التعبئة للمتر", f"{c['packaging']:,.4f}", AMBER), ("إجمالي تكلفة المتر", f"{c['total']:,.4f} ج.م/م²", TEAL)],
               banner=[REFRESH], filters=[dict(name="design", label="التصميم", type="select", options=[""] + [d["code"] for d in cst.design_cards()], value=a.get("design", "")), dict(name="size", label="المقاس", type="text", value=a.get("size", ""))], hint="اختر تصميم أو اكتب مقاس (المقاس بيتاخد من التصميم لو سيبته فاضي).")


def p_cps(a, u):
    d1, d2, dr = rng(a, 30); r = cst.cps_reconcile(d1, d2); ok = r["matched"]
    return ctx("cost_cps_match", "مطابقة إضافات المخزن (CPS)", "مطابقة حصر المصنع (الإنتاج التام بالفرز) مع أذونات إضافة مخزن الإنتاج التام", AMBER, [("حصر المصنع (م²)", f"{r['census_total']:,.0f}", PURPLE), ("إضافات المخزن (م²)", f"{r['warehouse_added']:,.0f}", BLUE), ("الفرق", f"{r['diff']:,.0f}", GREEN if ok else RED), ("الموقف", "مطابق ✓" if ok else "فرق ⚠", GREEN if ok else RED)],
               banner=[REFRESH], dr=dr, warn=None if ok else f"⚠ يوجد فرق {r['diff']:,.0f} م² بين حصر المصنع وإضافات المخزن — محتاج مراجعة", hint="✅ مطابقة تامة — حصر المصنع = إضافات مخزن الإنتاج التام" if ok else None)


def p_audit(a, u):
    rows = [dict(section=s, **cst.item_stats(s)) for s in cst.SECTIONS]
    tb = table([("قسم التكاليف", "section", "b"), ("عدد الأصناف", "count", "n"), ("قيمة المخزون بالمتوسط", "value", "m"), ("أذونات بانتظار التسعير", "unpriced", "n"), ("الموقف", lambda r: "يحتاج تسعير" if r["unpriced"] else "مكتمل", "s")], rows)
    return ctx("cost_audit", TITLES["cost_audit"], "نظرة رقابية على كل مخازن التكاليف: الأصناف المسعّرة وغير المسعّرة وقيمة المخزون", AMBER, [("إجمالي قيمة مخزون التكاليف", m(sum(r["value"] for r in rows)) + " ج.م", GREEN), ("إجمالي أذونات بانتظار التسعير", f"{sum(r['unpriced'] for r in rows):,}", AMBER)], [tb], banner=[REFRESH], view=True, view_export=True, export_title="رقابة التكاليف", tools=[PR])


# ------------------------------------------------------------------ الأفعال
def _x(f, k): v = num(f.get(k)); return v if v >= 0 else (_ for _ in ()).throw(ValueError("ماينفعش رقم بالسالب"))


def a_item(f, u): cst.update_item(F._rid(f), f.get("code"), f.get("name"), f.get("grp")); return "بيانات الصنف اتحدّثت ✓"
def a_price(f, u): cst.price_receipt(F._rid(f), num(f.get("price")), u.username); return "اتسعّر الإذن — المتوسط المرجح اتحدّث ✓"
def a_bom(f, u): cst.set_bom(f.get("size"), f.get("citem"), *[_x(f, k) for k in ("cp", "cm", "cpp", "pp", "wp")]); return f"اتحفظ معيار المقاس {f.get('size')} ✓"
def a_census(f, u): cst.add_production(pdate(f.get("date"), dt.date.today()), f.get("line"), f.get("design"), f.get("size"), *[_x(f, f"s{i}") for i in range(4)], user_name=u.username); return "اتسجّل الحصر ✓"
def a_design(f, u): cst.save_design(f.get("code"), f.get("name"), f.get("size"), f.get("machine") or "V3", {c: _x(f, f"k{i}") for i, c in enumerate(INK) if _x(f, f"k{i}") > 0}, _x(f, "ink"), rid=next((d["id"] for d in cst.design_cards() if d["code"] == (f.get("code") or "").strip()), None), user_name=u.username); return "اتحفظت بطاقة التصميم ✓"


def a_recipe(f, u, edit=False):
    comp = [dict(name=(f.get(f"n{i}") or "").strip(), pct=_x(f, f"p{i}"), price=_x(f, f"c{i}")) for i in range(1, 7) if (f.get(f"n{i}") or "").strip() and _x(f, f"p{i}") > 0]
    cst.save_recipe(f.get("code"), f.get("name"), f.get("kind") or "جسم", comp, rid=F._rid(f) if edit else None); return "اتعدّلت الخلطة ✓" if edit else "اتحفظت الخلطة ✓"


def _sheet(path):
    import openpyxl
    ws = openpyxl.load_workbook(path, data_only=True, read_only=True).active; return [list(r) for r in ws.iter_rows(values_only=True) if any(c not in (None, "") for c in r)]


def _imp_prices(sec):
    def f(path, apply):
        if apply: bad = []; _i, mv = cst.import_prices(path, sec, errors=bad); return dict(new=0, updated=mv, errors=bad, preview=[])
        rows = _sheet(path)[1:]; return dict(new=0, updated=len(rows), errors=[], preview=[r[:3] for r in rows])
    return f


def _imp_census(path, apply):
    if apply: return dict(new=cst.import_production(path), updated=0, errors=[], preview=[])
    rows = _sheet(path)[1:]; return dict(new=len(rows), updated=0, errors=[], preview=[r[:8] for r in rows])


def install(nav, key_group):
    """بيتنادى قبل fin_web.register."""
    for k, t in TITLES.items(): F.SCREENS[k] = (t, VIEW)
    for d, mk in ((ITEMS, p_items), (PRICING, p_pricing), (ISSUES, p_issues), (RECEIPTS, p_receipts), (BOM, p_bom), (RECIPES, p_recipes), (CENSUS, p_census)):
        for k in d: F.BUILD[k] = mk(k)
    F.BUILD.update(cost_designs=p_designs, cost_pool=p_pool, cost_product_meter=p_product_meter, cost_cps_match=p_cps, cost_audit=p_audit)
    for ks, act, fn in ((ITEMS, "item", a_item), (PRICING, "price", a_price), (BOM, "bom", a_bom), (CENSUS, "census", a_census), (RECIPES, "recipe", a_recipe), (RECIPES, "recipe_edit", lambda f, u: a_recipe(f, u, True)), (("cost_designs",), "design", a_design)):
        for k in ks: F.ACTIONS[(k, act)] = (EDIT, fn)
    for k, (t, sec) in ITEMS.items():
        nm = "import_cost_" + k; setattr(fi, nm, _imp_prices(sec)); F.IMPORTS[k] = (t, nm, EDIT, (["كود الصنف", "اسم الصنف (للمعلومية)", "سعر الوحدة"], [["SP-1001", "صنف من المخزن", 125.0]], ("بيسعّر حركات الوارد غير المسعّرة للصنف.",), {}))
    fi.import_cost_census = _imp_census
    for k, t in CENSUS.items(): F.IMPORTS[k] = (t, "import_cost_census", EDIT, (["التاريخ", "الخط", "التصميم", "المقاس", "فرز أول م²", "فرز ثاني م²", "تجاري م²", "رابع/كسر م²"], [["2026-12-29", "خط 1", "fashion/121", "60×60", 1000, 120, 60, 30]], ("كل سطر = حصر يوم لتصميم.",), {}))
    i = next(i for i, g in enumerate(nav) if g[0] == "الإدارة المالية والحسابات"); nav.insert(i + 1, NAV)
    return "التكاليف"
