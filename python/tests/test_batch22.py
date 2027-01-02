# -*- coding: utf-8 -*-
"""دفعة 22: اللي طلع في مراجعة المخازن على جهاز المستخدم (2-1-2027)."""
import datetime as dt
import os

os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
import pytest
from PySide6.QtCore import Qt
from PySide6.QtWidgets import QApplication

from sales import db, purreq, services as sv, trash, warehouses as wh, whday as wd
from sales.models import Item, StockMove, Warehouse


@pytest.fixture
def W(tmp_path, monkeypatch):
    app = QApplication.instance() or QApplication([])
    db.init(f"sqlite:///{tmp_path}/b.db")
    with db.session() as s:
        for c, m in (("F1", 1.625), ("F2", 1.5), ("RM", 0)): s.add(Item(code=c, name="بورسلين" if c != "RM" else "رولمان", size="50×25", sorting="أول", kind="ديكور", meters_per_box=m, price=100, active=True))
        s.commit(); I = {i.code: i.id for i in s.query(Item)}
    try: sv.create_user("mh", "1234", full_name="محمد", is_admin=True)
    except ValueError: pass
    u = sv.login("mh", "1234"); fin, spare = dict(wh.wh_by_kind("finished"), unit="كرتونة"), dict(wh.wh_by_kind("spare"), unit="عدد")
    from sales.ui import theme, table_tools as tt
    monkeypatch.setattr(theme, "ask", lambda *a, **k: True); monkeypatch.setattr(theme, "info", lambda *a, **k: None)
    warns = []; monkeypatch.setattr(theme, "warn", lambda p, t, *a: warns.append(t)); prints = []; monkeypatch.setattr(tt, "print_html", lambda p, t, h, **k: prints.append((t, h)))
    return dict(I=I, u=u, fin=fin, spare=spare, warns=warns, prints=prints, app=app)


def neg(W, code, boxes, qty):
    with db.session() as s: s.add(StockMove(date=dt.date.today(), item_id=W["I"][code], warehouse_id=W["fin"]["id"], qty=qty, boxes=boxes, kind="صرف تسليم", notes="CP-1 / De-1")); s.commit()


def test_stocktake_leaves_untouched_and_counts_cartons(W):
    from sales.ui.wh_pages import StocktakeDialog
    neg(W, "F2", -3, -4.5); sv.add_stock_move(W["I"]["F1"], W["fin"]["id"], 0, 100, kind="وارد إنتاج تام")
    d = StocktakeDialog(W["u"], W["fin"]); row = {r["code"]: i for i, r in enumerate(d.rows)}
    d.save(); assert "ماكتبتش" in d.err.text()
    d.t.item(row["F1"], d.C).setText("90"); assert d.t.item(row["F1"], 5).text() == "-10"; d.save()
    b = {r["code"]: (r["boxes"], r["qty"]) for r in wh.balances(W["fin"]["id"])}
    assert b == {"F1": (90, 146.25), "F2": (-3, -4.5)}                                 # السالب ما اتلمسش
    d = StocktakeDialog(W["u"], W["fin"]); d.t.item(0, d.C).setText("abc"); d.save(); assert "مش مظبوط" in d.err.text() and d.t.item(0, 5).text() == "رقم غلط"
    d.t.item(0, d.C).setText("٩٠"); assert d.t.item(0, 5).text() == "0"


def test_tabs_refresh_after_move(W):
    from sales.ui.wh_pages import FinishedWarehousePage, _BalancesTab, _GroupReportTab
    sv.add_stock_move(W["I"]["F1"], W["fin"]["id"], 0, 10, kind="وارد إنتاج تام"); p = FinishedWarehousePage(W["u"])
    from sales.ui.fit import build_tab
    t = next(build_tab(p.tabs, i) for i in range(p.tabs.count()) if isinstance(build_tab(p.tabs, i), _BalancesTab)); p.tabs.setCurrentWidget(t); p.tabs.setCurrentIndex(0); assert t.t.item(0, 4).text() == "10"
    sv.add_stock_move(W["I"]["F1"], W["fin"]["id"], 0, 5, kind="وارد إنتاج تام"); p.tabs.setCurrentWidget(t); assert t.t.item(0, 4).text() == "15" and t.t.item(0, 5).text() == "24.375"
    t.st.setCurrentText("نافد"); assert t.t.rowCount() == 0


def test_item_field_types_code(W):
    from sales.ui.wh_pages import MoveDialog, OpeningDialog, _MovesTab
    d = MoveDialog(W["u"], W["fin"], "in"); d.it.e.setText("zz"); d.it.look(); assert d.it.item is None and "مش موجود" in d.it.msg.text()
    d.it.e.setText("F1"); d.boxes.setValue(8); d.save(); assert wh.balances(W["fin"]["id"])[0]["qty"] == 13
    r = wh.moves(W["fin"]["id"])[0]; assert r["number"] == f"IN-{d.mid}" and wh.moves(W["fin"]["id"], q=r["number"])[0]["id"] == r["id"] and not wh.moves(W["fin"]["id"], q="OUT-999")
    assert wh.bin_card(W["I"]["F1"], W["fin"]["id"])["rows"][0]["number"] == r["number"]
    assert d.qty.parent() is not None and MoveDialog(W["u"], W["spare"], "in").qty.parent() is None     # المتر مش بيظهر في مخازن العدد
    o = OpeningDialog(W["u"], W["fin"]); o.it.e.setText("F2"); o.boxes.setValue(4); o.save(); assert len(wh.balances(W["fin"]["id"])) == 2
    t = _MovesTab(W["u"], W["fin"], "in", "و", "", "#000"); t.print_row(r); assert "13" in W["prints"][-1][1] and "إذن إضافة" in W["prints"][-1][1]


def test_all_dates_in_warehouse_tabs(W):
    from sales.ui.wh_pages import _MovesTab, _BinCardTab, _find_item
    sv.add_stock_move(W["I"]["F1"], W["fin"]["id"], 0, 7, kind="وارد", date=dt.date.today() - dt.timedelta(days=400))
    t = _MovesTab(W["u"], W["fin"], "in", "و", "", "#000"); assert t.t.rowCount() == 0; t.dr.all.setChecked(True); assert t.t.rowCount() == 1
    b = _BinCardTab(W["u"], W["fin"]); b.it.set(_find_item("F1")); assert b.t.rowCount() == 0 and b.card["opening"] == 7; b.dr.all.setChecked(True); assert b.t.rowCount() == 1 and b.card["opening"] == 0
    b.prt(); assert "الافتتاحي 0" in W["prints"][-1][1] or "الافتتاحي" in W["prints"][-1][1]


def test_internal_permit_cancel(W):
    w = W["fin"]["id"]; u = W["u"]; sv.add_stock_move(W["I"]["F1"], w, 0, 20, kind="وارد إنتاج تام"); sv.add_stock_move(W["I"]["F2"], w, 0, 20, kind="وارد إنتاج تام")
    L = [dict(item_id=W["I"][c], code=c, boxes=5, qty=0) for c in ("F1", "F2")]; no = wd.add_internal(u, w, wd.OUT_CH, dt.date.today(), L, "ش")
    with pytest.raises(ValueError): wd.cancel_internal(u, w, no, " ")
    wd.note_internal(u, w, no, "بيان جديد"); assert {r["notes"] for r in wd.internal_moves(w)} == {"بيان جديد"}
    wd.cancel_internal(u, w, no, "غلط"); assert not wd.internal_moves(w) and [r["boxes"] for r in wh.balances(w)] == [20, 20]
    i = wd.add_internal(u, w, wd.IN_CH, dt.date.today(), L[:1]); sv.add_stock_move(W["I"]["F1"], w, 0, -23, kind="منصرف")
    with pytest.raises(ValueError, match="السالب"): wd.cancel_internal(u, w, i, "غلط")


def test_warehouse_toggle_and_rename(W):
    w = W["fin"]["id"]; sv.add_stock_move(W["I"]["F1"], w, 0, 20, kind="وارد")
    with pytest.raises(ValueError, match="رصيد"): sv.toggle_warehouse(w, "mh")
    o = wh.wh_by_kind("oils")["id"]; assert sv.toggle_warehouse(o, "mh") is False and sv.toggle_warehouse(o, "mh") is True
    with pytest.raises(ValueError, match="نفس الاسم"): sv.rename_warehouse(o, W["fin"]["name"], "mh")


def test_custody_lost_and_print(W):
    from sales.ui.wh_pages import _CustodyTab
    no = wh.custody_add("أحمد", "شنيور", date=dt.date(2026, 5, 1)); t = _CustodyTab(W["u"]); t.prt(no); assert "شنيور" in W["prints"][-1][1]
    t.t.setCurrentCell(0, 0); t._set("مفقودة"); assert wh.custody_stats()["lost"] == 1


def test_report_tabs_have_no_edit(W):
    from sales.ui.wh_pages import AllWarehousesPage
    from sales.ui.record_ui import attach
    sv.add_stock_move(W["I"]["F1"], W["fin"]["id"], 0, 20, kind="وارد إنتاج تام"); wd.add_internal(W["u"], W["fin"]["id"], wd.OUT_CH, dt.date.today(), [dict(item_id=W["I"]["F1"], code="F1", boxes=5, qty=0)])
    p = AllWarehousesPage(W["u"]); attach(p, "المخازن (كل المخازن)", W["u"]); h = p.tabs.currentWidget().layout().itemAt(0).widget(); from sales.ui.fit import build_tab; [(h.tabs.setCurrentIndex(i)) for i in range(h.tabs.count())]; attach(p, "المخازن (كل المخازن)", W["u"]); T = {type(h.tabs.widget(i)).__name__: h.tabs.widget(i) for i in range(h.tabs.count())}
    acts = lambda n: [b.text() for b in T[n].findChildren(__import__("PySide6.QtWidgets", fromlist=["x"]).QPushButton) if b.property("rec_act")]
    assert not acts("_GroupReportTab") and not acts("StatementTab") and len(acts("InternalTab")) == 2
    t = T["InternalTab"]; t.reload(); t.t.setCurrentCell(0, 0); t.t._rec.view(); assert "IO-1" in W["prints"][-1][1]


def test_negative_number_display():
    from sales.ui.fit import ltr_sizes
    assert ltr_sizes("-3.00") == "\u200e-3.00" and ltr_sizes("-1,234.5") == "\u200e-1,234.5" and ltr_sizes("3.00") == "3.00" and ltr_sizes("-") == "-"
