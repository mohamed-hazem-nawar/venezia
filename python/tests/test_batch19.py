"""دفعة 19: النقدي والفاتورة — فتح المسودة مايغيّرش السعر والخصم، إصدار النقدي نهائي، والملف المتصدّر بيرجع يستورد."""
import os
os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
import pytest
from PySide6.QtCore import Qt
from PySide6.QtTest import QTest
from PySide6.QtWidgets import QApplication
from sales import db, services as sv, cycle as cy
from sales.models import Customer, Delivery, Invoice, Item, PriceLog


@pytest.fixture()
def env(tmp_path):
    a = QApplication.instance() or QApplication([]); db.init(f"sqlite:///{tmp_path}/t.db")
    sv.create_user("m", "1234", is_admin=True); u = sv.login("m", "1234")
    with db.session() as s:
        c = Customer(name="عميل", kind="local"); s.add_all([c, Item(code="A1", name="صنف", kind="ديكور", color="بيج", size="50×25", sorting="أول", price=100, meters_per_box=1.625), Item(code="A2", name="تاني", price=50, meters_per_box=1.5)]); s.commit(); cid = c.id
    return a, u, cid, tmp_path


def _approved(cid, ch):
    p = cy.save_permit(dict(customer_id=cid, channel=ch, payment="نقدي" if ch == "cash" else "آجل"), [dict(code="A1", boxes=3, unit_price=90, discount_pct=5), dict(code="A2", boxes=2)], "m", submit=ch == "local")
    cy.instant_approve(p, "m") if ch == "cash" else cy.approve_permits([p], "m")
    _, l = cy.permit_remaining(p); d = cy.create_delivery(p, {x["id"]: x["rem_boxes"] for x in l}, "m"); cy.sales_issue([d], "m"); cy.gate_exit([d], "m"); cy.review_approve([d], "m")
    with db.session() as s: return d, s.get(Delivery, d).invoice_id


def test_open_draft_keeps_price_and_discount(env):
    a, u, cid, _ = env
    from sales.ui.invoices_page import InvoiceEditor
    _, iid = _approved(cid, "local")
    with db.session() as s: before = [(l.code, l.description, l.unit_price, l.discount_pct, l.qty) for l in s.get(Invoice, iid).lines]; tot = s.get(Invoice, iid).total
    assert before[0][2:4] == (90, 5)
    e = InvoiceEditor(u, iid); e.show(); QTest.qWait(60)
    assert e._base == e._state(); assert e.line_data()[0]["unit_price"] == 90 and e.line_data()[0]["discount_pct"] == 5
    assert e.save("مسودة", quiet=True), e.err.text()
    with db.session() as s: i = s.get(Invoice, iid); assert [(l.code, l.description, l.unit_price, l.discount_pct, l.qty) for l in i.lines] == before and i.total == tot


def test_open_permit_keeps_price(env):
    a, u, cid, _ = env
    from sales.ui.permits_page import PermitEditor
    p = cy.save_permit(dict(customer_id=cid), [dict(code="A1", boxes=3, unit_price=90, discount_pct=5)], "m")
    e = PermitEditor(u, p); e.show(); QTest.qWait(60); assert e._base == e._state()


def test_cash_final_from_cash_page(env, monkeypatch):
    a, u, cid, _ = env
    from sales.ui import theme
    from sales.ui.invoices_page import CashInvoicesPage, InvoicesPage
    monkeypatch.setattr(theme, "ask", lambda *a, **k: True); monkeypatch.setattr(theme, "info", lambda *a, **k: None)
    _, loc = _approved(cid, "local"); _, csh = _approved(cid, "cash")
    c = CashInvoicesPage(u); c.reload(); assert "(1)" in c.b_issue.text(); c.issue_from_deliveries()
    with db.session() as s: assert s.get(Invoice, csh).status == "نهائية" and s.get(Invoice, loc).status == "مسودة"


def test_exported_items_import_back(env):
    a, u, cid, tmp = env
    from sales.ui import table_tools as tt
    from sales.ui.items_page import ItemsPage
    w = ItemsPage(u); w.reload(); h, r = tt._grid(w.table); assert "العمليات" not in h and not any("▾" in x for x in h)
    r[0][7] = 120; p = str(tmp / "x.xlsx"); tt.write_any(p, "x", ["   " + x + " ▾" for x in h], [[tt._num(v) for v in x] for x in r])
    o = sv.import_items(p); assert (o["new"], o["updated"], o["errors"]) == (0, 2, [])
    with db.session() as s: assert s.query(Item).filter_by(code="A1").one().price == 120 and s.query(PriceLog).one().method == "استيراد Excel"


def test_edit_uses_checked_item(env):
    a, u, cid, _ = env
    from sales.ui.items_page import ItemsPage
    from sales.ui import record_ui as ru
    w = ItemsPage(u); w.reload(); act = ru.Actions(w, w.table, "دليل أصناف المبيعات", u, "items"); rid = w.model.rows[1][0]
    w.model.setData(w.model.index(1, 0), Qt.Checked, Qt.CheckStateRole); assert act.rid(act.row()) == rid


def test_statement_three_decimals(env):
    a, u, cid, _ = env
    _approved(cid, "cash"); r = sv.sales_statement_m2(channel="cash"); assert r["totals"]["today_total"] == 7.875 and r["rows"][0]["today"]["أول"] == 4.875
