# -*- coding: utf-8 -*-
"""دفعة 23: اللي طلع في مراجعة المالية على جهاز المستخدم (2-1-2027)."""
import datetime as dt
import os

os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
import pytest
from PySide6.QtWidgets import QApplication

from sales import collections as col, db, finance as fin, services as sv, suppliers as sup
from sales.models import Customer, Invoice, Item, StockMove

T = dt.date.today()


@pytest.fixture
def W(tmp_path, monkeypatch):
    QApplication.instance() or QApplication([]); db.init(f"sqlite:///{tmp_path}/b.db")
    with db.session() as s:
        s.add_all([Customer(name="محلي", kind="local", active=True), Customer(name="وكيل", kind="export", active=True, phone="010"), Customer(name="محلي", kind="local", active=True, old_code="77")]); s.commit()
        C = [c.id for c in s.query(Customer).order_by(Customer.id)]
    try: sv.create_user("mh", "1234", full_name="محمد", is_admin=True)
    except ValueError: pass
    from sales.ui import theme, table_tools as tt
    monkeypatch.setattr(theme, "ask", lambda *a, **k: True); monkeypatch.setattr(theme, "info", lambda *a, **k: None)
    warns, prints = [], []; monkeypatch.setattr(theme, "warn", lambda p, t, *a: warns.append(t)); monkeypatch.setattr(tt, "print_html", lambda p, t, h, **k: prints.append(h))
    return dict(C=C, u=sv.login("mh", "1234"), warns=warns, prints=prints)


def L(main, a, d=0, sub=""): return dict(main=main, sub=sub, amount=a, discount=d, net=round(a - d, 2), notes="ب")


def test_voucher_lines_go_to_their_accounts(W):
    n = fin.add_expense("فلان", 1450, "mh", routing=[L("صيانة وإصلاحات", 1000.75, 50.25), L("", 499.5)], account="صيانة وإصلاحات", notes="فلان <b>")
    eid = fin.expenses_list()[0]["id"]; fin.approve_expense(eid, "mh")
    r = {x["account"]: x["bal_debit"] for x in fin.trial_balance()[0]}; assert r["صيانة وإصلاحات"] == 950.5 and r[fin.AC_PENDING] == 499.5
    b = fin.balance_sheet(); assert b["balanced"] and not b["unclassified"] and fin.income_statement()["total_expense"] == 1450
    from sales.ui.cashout_page import print_voucher
    print_voucher(None, n); h = W["prints"][-1]; assert "1,000.75" in h and "499.50" in h and "50.25" in h and "1,450.00" in h and "<b>فلان" not in h and "&lt;b&gt;" in h


def test_split_routing_rounding():
    f = fin.split_routing
    assert f([], 10, "أ", "س") == [("أ", "س", 10)] and f([L("", 10)], 10, "أ") == [(fin.AC_PENDING, "", 10)]
    assert f([L("أ", 5), L("أ", 5), L("ب", 2.5)], 13, "ف") == [("أ", "", 10.5), ("ب", "", 2.5)]


def test_cash_in_screen(W):
    from sales.ui.cashin_page import CashInPage
    p = CashInPage(W["u"]); i = p.cust.findData(W["C"][1]); p.cust.setCurrentIndex(i)
    assert p.kind_group.checkedId() == 2 and p.cur.currentText() == "دولار" and not p.cur.isEnabled() and p.phone.text() == "010" and p.routing.sub.currentText() == "عملاء تصدير"
    p.amount.setValue(100); p.save(); p.cust.setCurrentIndex(p.cust.findData(W["C"][0])); assert p.kind_group.checkedId() == 0; p.phone.setText("0123"); p.amount.setValue(50); p.save()
    with db.session() as s: assert s.get(Customer, W["C"][0]).phone == "0123"
    p.kind_group.button(3).setChecked(True); assert p.routing.value() == ("", ""); p.cust.setEditText("أحمد علي"); p.phone.setText("0111"); p.notes.setText("إيجار"); p.amount.setValue(200)
    p.routing.main.setCurrentText("حساب العملاء"); p.routing.sub.setCurrentText("عملاء أجل"); p.routing.main.setCurrentText("إيرادات متنوعة"); assert p.routing.sub.currentText() == ""; p.save()
    assert not W["warns"] and "250.00" == p.k.cards[0][1].text() and "100.00 $" in p.k.cards[0][2].text() and fin.cash_balance() == 250
    r = next(x for x in p.rows if x["number"].startswith("CM")); assert r["main"] == "إيرادات متنوعة" and r["by"] == "mh"; p._print_row(r); h = W["prints"][-1]; assert "أحمد علي" in h and "إيجار" in h and "0111" in h
    assert len(fin.audit_rows()) == 3 and len(fin.credit_cash_receipts()) == 1


def test_all_dates_and_statement_by_id(W):
    old = T - dt.timedelta(days=500); col.add_payment(W["C"][0], 30, "mh", old); col.add_payment(W["C"][2], 70, "mh", old)
    assert fin.first_date() == old
    from sales.ui.finance_pages import CashboxPage, CustomerStatementPage
    c = CashboxPage(W["u"]); c.dr.all.setChecked(True); assert c.k.cards[1][1].text() == "100.00"
    s = CustomerStatementPage(W["u"]); s.cust.setCurrentIndex(s.cust.findData(W["C"][2])); s.dr.all.setChecked(True); assert "-70.00" in s.lbl.text() and not W["warns"]


def test_usd_not_added_to_egp(W):
    with db.session() as s: s.add_all([Invoice(number=n, kind="sale", status="نهائية", customer_id=c, currency=k, rate=r, subtotal=100, total=100, date=T, channel=h) for n, c, k, r, h in (("A-1", W["C"][0], "EGP", 1, "local"), ("E-1", W["C"][1], "USD", 50, "export"))]); s.commit()
    rows, t = sv.all_customer_balances(); assert t["net"] == 100 and t["usd_net"] == 100 and {r["cur"] for r in rows} == {"$", "ج.م"}


def test_profit_without_cost_is_unknown(W):
    with db.session() as s: s.add_all([Item(code="A", name="ا", price=100, cost=0, active=True), Item(code="B", name="ب", price=100, cost=60, active=True)]); s.commit()
    r = {x["code"]: x for x in sv.item_cost_profit()}; assert r["A"]["margin"] is None and r["A"]["profit"] is None and r["B"]["margin"] == 40
    from sales.ui.finance_pages import ItemCostProfitPage
    p = ItemCostProfitPage(W["u"]); p.reload(); assert "—" in [p.t.item(i, 7).text() for i in range(2)]


def test_supplier_payment_dialog(W):
    from sales.ui.purchases_pages import SupplierPayDialog, SuppliersAccountsPage, SupplierDialog
    i = sup.save_supplier(dict(name="مورد", category="خام", opening=500)); i = getattr(i, "id", i); r = sup.suppliers_list()[0]
    d = SupplierPayDialog(W["u"], r); d.save(); assert d.err.text(); d.amount.setValue(200); d.method.setCurrentText("شيك"); d.save(); assert "الشيك" in d.err.text(); d.method.setCurrentText("نقدي"); d.save(); assert d.number
    p = SuppliersAccountsPage(W["u"]); assert p.rows[0]["balance"] == 300
    x = SupplierDialog(); x.name.setText("جديد"); x.tax.setText("123"); x.save(); assert "9" in x.err.text()


def test_green_button_on_green_banner():
    QApplication.instance() or QApplication([])
    from sales.ui import cycle_widgets as cw, theme
    a, b = theme.btn("x", "green"), theme.btn("y", "green"); x = cw.banner("t", "", [a], "#059669"); y = cw.banner("t", "", [b], "#1D4ED8"); assert x and y and a.objectName() == "" and b.objectName() == "green"
