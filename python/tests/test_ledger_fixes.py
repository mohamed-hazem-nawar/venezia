# -*- coding: utf-8 -*-
"""إصلاحات الأستاذ العام: الإيداع البنكي مرة واحدة، التحويلات والشيكات توصل للأستاذ، والدفع النقدي للمورد يخصم من الخزنة."""
import datetime as dt
import tempfile
from sales import db, services as sv, finance as fin, collections as col, suppliers as sup
from sales.models import Customer, Invoice, Payment

T = dt.date.today()


def _setup():
    db.init("sqlite:///" + tempfile.mkdtemp() + "/s.db")
    sv.create_user("u", "1234", is_admin=True); fin.seed_accounts_if_empty()
    with db.session() as s:
        c = Customer(name="عميل"); s.add(c); s.flush()
        for no, kind, sub in (("A-1", "sale", 1000), ("R-1", "return", 100)):
            s.add(Invoice(number=no, date=T, customer_id=c.id, payment="آجل", status="نهائية", kind=kind, subtotal=sub, discount=0, vat=sub * .14, total=sub * 1.14, currency="EGP"))
        s.commit(); return c.id


def bal(acc, d1=None, d2=None): return fin.general_ledger(acc, d1, d2)[-1]["bal"]


def _ok():
    _, t = fin.trial_balance(); assert abs(t["debit"] - t["credit"]) < .01
    assert abs(bal(fin.AC_CASH) - fin.cash_balance()) < .01
    assert abs(fin.cash_ledger(T, T)[-1]["bal"] - fin.cash_balance()) < .01


def test_bank_deposit_once():
    _setup(); fin.add_cash("وارد", 10000, "رأس مال", account="رأس المال")
    fin.add_bank_deposit("بنك مصر", 1000); fin.add_bank_deposit("CIB", 500); fin.add_bank_deposit("بنك مصر", 200, direction="سحب")
    assert fin.cash_balance() == 8700 and bal("بنك مصر") == 800 and bal("بنك CIB") == 500 and bal("بنك بنك مصر") == 0
    assert fin.account_class("بنك CIB") == "أصل"; _ok(); assert fin.balance_sheet()["balanced"]


def test_customer_ledger_equals_statement():
    c = _setup(); same = lambda: abs(bal(fin.AC_CUST) - sv.customer_balance(c)["balance"]) < .01
    assert bal(fin.AC_CUST) == 1026 and same()
    col.add_payment(c, 100, date=T, method="نقدي"); col.add_payment(c, 200, date=T, method="تحويل بنكي", bank="بنك مصر"); col.add_payment(c, 50, date=T, method="إيداع بنكي")
    n = col.add_payment(c, 300, date=T - dt.timedelta(days=9), method="شيك", ref="55", bank="بنك مصر", due_date=T + dt.timedelta(days=5)); assert same()
    assert bal("بنك مصر") == 200 and bal(fin.AC_BANK) == 50 and bal(fin.AC_CHECKS) == 300; _ok()
    with db.session() as s: pid = s.query(Payment).filter_by(number=n).one().id
    fin.set_check(pid, "محصّل"); assert bal("بنك مصر") == 500 and bal(fin.AC_CHECKS) == 0 and same()
    assert bal("بنك مصر", None, T - dt.timedelta(days=1)) == 0 and bal(fin.AC_CHECKS, None, T - dt.timedelta(days=1)) == 300   # التحصيل بتاريخه مش بتاريخ الاستلام
    n = col.add_payment(c, 70, date=T, method="شيك", ref="66")
    with db.session() as s: pid = s.query(Payment).filter_by(number=n).one().id
    fin.set_check(pid, "مرتد", reason="رصيد"); assert bal(fin.AC_CHECKS) == 0 and same(); _ok()


def test_cash_supplier_payment_reduces_cash():
    _setup(); fin.add_cash("وارد", 5000, "رأس مال", account="رأس المال"); s1 = sup.save_supplier(dict(name="مورد"))
    sup.pay_supplier(s1, 1200, method="نقدي"); sup.pay_supplier(s1, 300, method="بنك")
    assert fin.cash_balance() == 3800 and bal(fin.AC_SUPP) == 1500 and bal(fin.AC_BANK) == -300; _ok()
    assert any(r["party"] == "مورد" for r in fin.cash_payments(T, T, "مورد"))
    sup.cancel_supplier_payment(sup.supplier_payments_list()[-1]["id"], "غلط"); assert fin.cash_balance() == 5000; _ok()


def test_purchases_are_stock_until_issued():
    from sales import costing as cost, warehouses as wh, services as sv
    from sales.models import Item, Supplier
    from sqlalchemy import select
    _setup(); s1 = sup.save_supplier(dict(name="مناجم", opening=500)); raw = wh.wh_by_kind("raw")["id"]
    n = sup.add_purchase(s1, [dict(code="RM", qty=10, unit_cost=100), dict(code="", name="نقل", qty=1, unit_cost=50)], kind="خام", vat_rate=14, wht_rate=1)
    prof = lambda: fin.income_statement()["net_profit"]; p0 = prof()
    assert bal(fin.AC_CLEAR) == 1000 and bal("مصروفات مشتريات خام بدون صنف") == 50 and bal(fin.AC_WHT) == -10.5 and -bal(fin.AC_SUPP) == sup.supplier_balance(s1); _ok()
    with db.session() as s: it = s.scalar(select(Item.id).where(Item.code == "RM"))
    sv.add_stock_move(it, raw, 10, kind="وارد", unit_cost=100); assert bal(fin.AC_CLEAR) == 0 and bal("مخزون المواد الخام") == 1000 and prof() == p0      # الشراء مش مصروف
    sv.add_stock_move(it, raw, -4, kind="صرف", notes="الأفران"); assert prof() == p0 - 400 and bal("مخزون المواد الخام") == 600 == cost.item_stats("خامات")["value"]; _ok()
    sup.add_purchase(s1, [dict(code="", name="تصليح", qty=1, unit_cost=70)], kind="صيانة", vat_rate=0, wht_rate=0); assert prof() == p0 - 470; _ok(); assert fin.balance_sheet()["balanced"]


def test_export_usd_ledger():
    from sales import export_sales as ex
    from sales.models import Customer
    _setup(); D = dt.date
    ex.set_rate(50, D(2026, 5, 1)); ex.set_rate(52, D(2026, 6, 1))
    with db.session() as s:
        c = Customer(name="Al", kind="export"); s.add(c); s.flush(); c = c.id
        s.add(Invoice(number="E1", date=D(2026, 5, 9), customer_id=c, payment="آجل", status="نهائية", kind="sale", channel="export", currency="USD", rate=50, subtotal=1000, total=1000)); s.commit()
    b0 = bal(fin.AC_CUST); col.add_payment(c, 600, date=D(2026, 6, 2), method="تحويل بنكي", bank="بنك مصر")
    assert bal(fin.AC_CUST) - b0 == -30000 and bal("بنك مصر") == 31200 and bal(fin.AC_FX) == -1200; _ok()
    col.add_payment(c, 500, date=D(2026, 6, 3), method="نقدي"); assert round(bal(fin.AC_CUST) - b0, 2) == -(50000 + 100 * 52) and bal(fin.AC_CASH_USD) == 26000; _ok()      # 100$ دفعة مقدمة بسعر يومها
    assert bal(fin.AC_CUST, D(2026, 6, 3)) == bal(fin.AC_CUST); assert sv.customer_balance(c)["balance"] == -100
