# -*- coding: utf-8 -*-
"""دفعة 24: قسم التكاليف — اللي طلع في المراجعة الحية (2-1-2027)."""
import datetime as dt
import os

os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
import openpyxl
import pytest
from PySide6.QtWidgets import QApplication

from sales import costing as cst, db, records as rec, services as sv, warehouses as wh
from sales.models import AuditLog, Item, StockMove

T = dt.date.today()


@pytest.fixture
def W(tmp_path, monkeypatch):
    QApplication.instance() or QApplication([]); db.init(f"sqlite:///{tmp_path}/b.db")
    wh.ensure_warehouses() if hasattr(wh, "ensure_warehouses") else None
    w = wh.wh_by_kind("raw")["id"]
    with db.session() as s:
        s.add_all([Item(code="R1", name="كاولين", kind="خامة"), Item(code="R2", name="فلسبار")]); s.commit(); a, b = [i.id for i in s.query(Item).order_by(Item.id)]
        s.add_all([StockMove(date=T, item_id=a, warehouse_id=w, qty=100, kind="وارد", supplier="مورد"), StockMove(date=T, item_id=a, warehouse_id=w, qty=-30, kind="منصرف", notes="الفرن — وردية أولى"),
                   StockMove(date=T, item_id=a, warehouse_id=w, qty=-10, kind="منصرف", notes="الفرن — وردية تانية"), StockMove(date=T, item_id=b, warehouse_id=w, qty=5, kind="وارد")]); s.commit()
    try: sv.create_user("mh", "1234", full_name="محمد", is_admin=True)
    except ValueError: pass
    from sales.ui import theme, table_tools as tt
    asks, warns, infos, prints = [], [], [], []
    monkeypatch.setattr(theme, "ask", lambda p, t, *a, **k: asks.append(t) or True); monkeypatch.setattr(theme, "info", lambda p, t, *a, **k: infos.append(t)); monkeypatch.setattr(theme, "warn", lambda p, t, *a: warns.append(t)); monkeypatch.setattr(tt, "print_html", lambda p, t, h, **k: prints.append(h))
    return dict(u=sv.login("mh", "1234"), asks=asks, warns=warns, infos=infos, prints=prints, dir=tmp_path)


def acts():
    with db.session() as s: return [a.action for a in s.query(AuditLog)]


def xl(p, *rows):
    b = openpyxl.Workbook(); [b.active.append(list(r)) for r in rows]; b.save(p); return str(p)


def test_pricing_can_be_corrected(W):
    from sales.ui.cost_pages import CostPricingPage
    p = CostPricingPage(W["u"]); assert len(p.rows) == 2 and p.rows[0]["permit_no"].startswith("IN-")
    i = next(k for k, r in enumerate(p.rows) if r["code"] == "R1"); p.t.setCurrentCell(i, 1); p.price.setValue(12.5); p._price()
    assert cst.items_valued("خامات")[0]["avg"] == 12.5 and len(p.rows) == 1
    p.old.setChecked(True); assert p.rows[0]["price"] == 12.5; p.t.setCurrentCell(0, 1); assert p.price.value() == 12.5; p.price.setValue(10); p._price()
    assert cst.items_valued("خامات")[0]["avg"] == 10 and W["asks"] and {"تسعير إذن", "تعديل سعر إذن"} <= set(acts())
    d = cst.dept_costs("خامات"); assert d == [dict(dept="الفرن", count=2, qty=40, value=400)]
    from sales.ui.cost_pages2 import CostIssuesPage
    CostIssuesPage.SECTION, old = "خامات", CostIssuesPage.SECTION
    try: q = CostIssuesPage(W["u"]); assert len(q.rows) == 2 and q.rows[0]["permit"].startswith("OUT-"); q.q.setText("تانية"); q.reload(); assert len(q.rows) == 1
    finally: CostIssuesPage.SECTION = old


def test_import_prices_reports_skipped(W):
    bad = []; f = xl(W["dir"] / "p.xlsx", ["كود الصنف", "اسم الصنف (للمعلومية)", "سعر الوحدة"], ["R1", 999, 7.5], ["R2", "x", "حروف"], ["ZZ", "", 5], ["R2", "", None])
    assert cst.import_prices(f, "خامات", "mh", bad) == (1, 1) and len(bad) == 2 and cst.items_valued("خامات")[0]["avg"] == 7.5      # الاسم الرقمي (999) مابيتاخدش سعر
    with pytest.raises(ValueError): cst.import_prices(xl(W["dir"] / "q.xlsx", ["a", "b"], ["R1", 5]))


def test_design_keeps_ink_price(W):
    i = cst.save_design("T1", size="60x60", colors={"أزرق": 10}, ink_price_per_kg=500)
    from sales.ui.cost_pages2 import DesignDialog
    d = cst.design_cards()[0]; assert d["ink_price"] == 500 and d["size"] == "60×60"
    dlg = DesignDialog(W["u"], d); assert dlg.price.value() == 500 and "5.0000" in dlg.tot.text(); dlg._save(); assert cst.design_cards()[0]["ink_cost_m2"] == 5
    with pytest.raises(ValueError): cst.save_design("T1", colors={"أزرق": 1}, ink_price_per_kg=1)
    cst.set_bom("60*60", "", 14.4, 1.44, 50, 72, 0); c = cst.product_meter_cost("T1"); assert c["ink"] == 5 and c["packaging"] == 11 and c["total"] == 16
    cst.set_bom("60 x 60", "", 28.8, 1.44, 50, 72, 0); assert len(cst.bom_list()) == 1
    with pytest.raises(ValueError): cst.set_bom("30×60", carton_price=5)


def test_row_acts_hit_the_right_record(W):
    """التعديل والمسح كانوا بيستعملوا ترتيب الصف كأنه رقم السجل."""
    from sales.ui.cost_pages import MeterCostPage
    from sales.ui.cost_pages2 import ProductionCensusPage
    from sales.ui import cycle_widgets as cw
    for k in range(3): cst.add_production(T - dt.timedelta(days=k), f"خط {k}", f"D{k}", "60x60", first=10 + k, user_name="mh")
    p = ProductionCensusPage(W["u"]); p.t.setCurrentCell(2, 1); rid = cw.current_id(p.t); assert rid == p.rows[2]["id"] and p.rows[2]["design"] == "D2"
    heads = [p.t.horizontalHeaderItem(c).text() for c in range(p.t.columnCount())]; cells = [p.t.item(2, c).text() for c in range(p.t.columnCount())]
    assert rec.resolve("حصر الرقابة الفنية", heads, cells, rid) == ("production_runs", rid) and rec.resolve("حصر الرقابة الفنية", heads, cells, p.rows[0]["id"]) is None
    for z in ("60×60", "30×60"): cst.set_bom(z, "", 10, 1, 0, 0)
    m = MeterCostPage(W["u"]); m.t.setCurrentCell(1, 1); m._load(); assert m.size.text() == m.rows[1]["size"] and m.cp.value() == 10


def test_production_import(W):
    h = ["التاريخ", "الخط", "التصميم", "المقاس", "أول", "ثاني", "تجاري", "رابع"]
    f = xl(W["dir"] / "a.xlsx", h, ["02/01/2027", "خط 1", "D", "60x60", 100, 5, 0, 0], [dt.datetime(2027, 1, 2), "خط 2", "D", "60x60", "1,200", 0, 0, 0], ["الإجمالي", "", "", "", 1300]); inf = {}
    assert cst.import_production(f, "mh", inf) == 2 and cst.import_production(f, "mh", inf) == 0 and inf["skipped"] == 2
    with pytest.raises(ValueError, match="سطر 3"): cst.import_production(xl(W["dir"] / "b.xlsx", h, ["03/01/2027", "خط 1", "D", "", 1], ["03/01/2027", "خط 1", "D", "", "abc"]))
    with pytest.raises(ValueError, match="بالسالب"): cst.import_production(xl(W["dir"] / "c.xlsx", h, ["03/01/2027", "خط 1", "D", "", -1]))
    assert len(cst.production_census()) == 2


def test_cps_ignores_internal(W):
    with db.session() as s: s.add(StockMove(date=T, item_id=1, warehouse_id=wh.wh_by_kind("finished")["id"], qty=50, kind="إضافة داخلية — شنفرة")); s.commit()
    assert cst.cps_reconcile()["warehouse_added"] == 0


def test_all_cost_pages_open_and_print(W):
    from sales.ui import cost_pages as a, cost_pages2 as b
    cst.save_recipe("X", "خلطة", components=[dict(name="كاولين", pct=50, price=2)], user_name="mh")
    for c in (a.CostItemsPage, a.CostPricingPage, a.MeterCostPage, b.CostIssuesPage, b.CostReceiptsPage, b.DeptCostPoolPage, b.DesignCardsPage, b.ProductionCensusPage, b.CpsReconcilePage, b.ProductMeterCostPage, b.RecipesPage, b.CostAuditPage): c(W["u"]).reload()
    p = b.RecipesPage(W["u"]); p.t.setCurrentCell(0, 1)
    from PySide6.QtWidgets import QPushButton
    next(x for x in p.findChildren(QPushButton) if "طباعة" in x.text()).click(); assert W["prints"] and "كاولين" in W["prints"][-1]
