# -*- coding: utf-8 -*-
"""المحذوفات: أي مسح/إلغاء/إيقاف ينزل السلة ويرجع، ولو مينفعش يرجع يفضل فيها بالسبب."""
import datetime as dt, tempfile
import pytest
from sqlalchemy import select, func
from sales import db, services as sv, finance as fin, collections as col, suppliers as sup, hr, trash, cycle as cy
from sales import models as M

T = dt.date.today()


@pytest.fixture(autouse=True)
def _db():
    db.init("sqlite:///" + tempfile.mkdtemp() + "/s.db"); sv.create_user("u", "1234", is_admin=True)
    with db.session() as s:
        s.add_all([M.Customer(name="أحمد"), M.Customer(name="منى"), M.Item(code="F1", name="بورسلين", meters_per_box=1.0), M.Employee(code="7", name="سيد")]); s.commit()
    trash.USER.set("محاسب")


def get(m, **k):
    with db.session() as s: return s.scalars(select(m).filter_by(**k)).first()
def cnt(m):
    with db.session() as s: return s.scalar(select(func.count()).select_from(m))
def last(): return trash.rows()[0]
def stock():
    with db.session() as s: return s.scalar(select(func.coalesce(func.sum(M.StockMove.boxes), 0)))


def test_hr_deletes_come_back_identical():
    e = get(M.Employee).id
    w = hr.save_warning(e, "إنذار", "تأخير", date=T, penalty="يوم"); c = hr.save_certificate(e, "خبرة", "البنك")
    before = trash._dump(get(M.Warning))
    hr.delete_warning(w); hr.delete_certificate(c)
    assert cnt(M.Warning) == 0 and [r["kind"] for r in trash.rows()] == ["شهادة", "إنذار / جزاء"] and last()["user"] == "محاسب" and "سيد" in last()["title"]
    title, fields, _ = trash.preview(trash.rows()[1]["id"]); assert ("الموظف", "7 — سيد") in fields and ("السبب", "تأخير") in fields
    for r in trash.rows(): trash.restore(r["id"], "مدير")
    assert trash._dump(get(M.Warning)) == before and cnt(M.Certificate) == 1 and trash.rows() == [] and trash.stats()["back"] == 2
    with pytest.raises(ValueError): trash.restore(1)


def test_id_reused_gets_new_id():
    e = get(M.Employee).id; w = hr.save_warning(e, "إنذار", "١", date=T); hr.delete_warning(w); w2 = hr.save_warning(e, "إنذار", "٢", date=T)
    trash.restore(last()["id"]); assert cnt(M.Warning) == 2 and get(M.Warning, reason="٢").id == w2


def test_draft_invoice_with_lines_and_id_remap():
    it, c = get(M.Item).id, get(M.Customer).id
    mk = lambda: sv.save_invoice(dict(date=T, customer_id=c, status="مسودة"), [dict(item_id=it, code="F1", qty=q, unit_price=10, vat_rate=14) for q in (5, 6)])
    a = mk(); no = get(M.Invoice).number; sv.delete_draft(a); assert cnt(M.InvoiceLine) == 0 and last()["kind"] == "فاتورة"
    with db.session() as s: s.add(M.Invoice(number="Z", date=T, customer_id=c, status="مسودة")); s.commit()      # بياخد نفس الـ id
    trash.restore(last()["id"]); i = get(M.Invoice, number=no)
    with db.session() as s: assert [l.qty for l in s.scalars(select(M.InvoiceLine).filter_by(invoice_id=i.id))] == [5, 6]


def test_number_conflict_stays_in_bin():
    c = get(M.Customer, name="منى").id; sv.delete_customers([c]); r = last(); assert r["mode"] == "مسح" and cnt(M.Customer) == 1
    fin.add_account("جديد", "main"); n = get(M.AccountNode, name="جديد").id; fin.add_account("فرع", "sub", n); fin.delete_account(n)
    assert get(M.AccountNode, name="فرع") is None; k = [x for x in trash.rows() if x["kind"] == "حساب توجيه"]
    for x in sorted(k, key=lambda x: x["title"] != "جديد"): trash.restore(x["id"])
    assert get(M.AccountNode, name="فرع").parent_id == get(M.AccountNode, name="جديد").id
    trash.restore(r["id"]); assert get(M.Customer, name="منى")
    with db.session() as s: s.delete(s.get(M.Item, get(M.Item).id)); s.commit()
    r = last()
    with db.session() as s: s.add(M.Item(code="F1", name="تاني")); s.commit()
    with pytest.raises(ValueError, match="نفس الرقم أو الكود"): trash.restore(r["id"])
    assert last()["id"] == r["id"]


def test_customer_with_invoices_is_stopped_and_visible():
    c = get(M.Customer, name="أحمد").id
    with db.session() as s: s.add(M.Invoice(number="A1", date=T, customer_id=c, payment="آجل", status="نهائية", total=100)); s.commit()
    sv.delete_customers([c]); assert get(M.Customer, name="أحمد").active is False and last()["mode"] == "إيقاف" and get(M.Invoice, number="A1")
    assert sv.all_customer_balances()[0][0]["name"] == "أحمد (موقوف)"
    trash.restore(last()["id"]); assert get(M.Customer, name="أحمد").active
    sv.delete_customers([c])
    with db.session() as s: s.get(M.Customer, c).active = True; s.commit()
    assert trash.rows() == []                                 # رجع من شاشته → خرج من السلة


def test_money_docs():
    c = get(M.Customer).id; fin.add_cash("وارد", 5000, "رأس مال"); n = col.add_payment(c, 100, date=T); p = get(M.Payment, number=n).id
    col.cancel_payment(p, "غلط", "x"); assert last()["reason"] == "غلط" and fin.cash_balance() == 5000
    trash.restore(last()["id"]); assert fin.cash_balance() == 5100
    n = col.add_payment(c, 70, date=T, method="شيك", ref="5"); p = get(M.Payment, number=n).id; fin.set_check(p, "مرتد", reason="رصيد"); trash.restore(last()["id"]); assert get(M.Payment, number=n).check_state == "تحت التحصيل"
    fin.add_expense("إيجار", 300); x = get(M.Expense).id; fin.approve_expense(x, "u"); fin.expense_soft_delete(x, "غلط", "x"); assert len(trash.rows()) == 1; trash.restore(last()["id"]); assert not get(M.Expense).deleted
    fin.cancel_expense(x, "غلط"); assert fin.cash_balance() == 5100; trash.restore(last()["id"]); assert fin.cash_balance() == 4800
    s1 = sup.save_supplier(dict(name="مورد")); sup.pay_supplier(s1, 50); sup.cancel_supplier_payment(get(M.SupplierPayment).id, "غلط"); trash.restore(last()["id"]); assert fin.cash_balance() == 4750
    sup.add_purchase(s1, [dict(code="F1", qty=9, boxes=9, unit_cost=2)]); assert stock() == 0                      # إذن المالية مابيزوّدش المخزن
    pu = get(M.Purchase); sup.cancel_purchase(pu.id, "غلط"); assert stock() == 0; trash.restore(last()["id"]); assert stock() == 0 and get(M.Purchase).status == "مسجلة"
    with db.session() as s: s.add(M.StockMove(date=T, item_id=get(M.Item).id, warehouse_id=1, qty=9, boxes=9, kind="مشتريات", notes=f"شراء {pu.number}")); s.commit()      # إذن قديم
    for _ in range(2): sup.cancel_purchase(pu.id, "غلط"); assert stock() == 0; trash.restore(last()["id"]); assert stock() == 9
    fin.add_journal_entry("ق", [dict(account="أ", debit=1, credit=0), dict(account="ب", debit=0, credit=1)]); fin.cancel_journal_entry(get(M.JournalEntry).id, "غلط"); assert not [r for r in fin.trial_balance()[0] if r["account"] == "أ"]; trash.restore(last()["id"]); assert [r for r in fin.trial_balance()[0] if r["account"] == "أ"]


def _permit(boxes=80):
    it, c = get(M.Item).id, get(M.Customer).id
    p = cy.save_permit(dict(date=T, customer_id=c), [dict(item_id=it, code="F1", description="x", m_per_box=1.0, boxes=boxes, unit_price=10, item_price=10, vat_rate=14)], "u", submit=True); cy.approve_permits([p], "u", override=True); return p


def test_delivery_shortage_example():
    wh = 1; it = get(M.Item).id; sv.add_stock_move(it, wh, 100, 100); p = _permit()
    with db.session() as s: line = s.scalar(select(M.PermitLine.id))
    d = cy.create_delivery(p, {line: 80}, "u"); assert stock() == 20
    cy.cancel_delivery(d, "u"); assert stock() == 100 and last()["kind"] == "إذن تسليم"
    sv.add_stock_move(it, wh, -90, -90, kind="صرف"); assert stock() == 10
    with pytest.raises(ValueError, match="ناقص 70 كرتونة"): trash.restore(last()["id"])
    assert stock() == 10 and last()["kind"] == "إذن تسليم" and get(M.Delivery).status == cy.D_CANCEL
    sv.add_stock_move(it, wh, 70, 70); trash.restore(last()["id"]); assert stock() == 0 and get(M.Delivery).status == cy.D_ISSUED and get(M.Permit).status == cy.P_DONE


def test_permit_needs_new_approval():
    p = _permit(); cy.cancel_permit(p); m = trash.restore(last()["id"]); assert "اعتماد" in m and get(M.Permit).status == cy.P_PENDING


def test_final_invoice_not_restorable_and_return_is():
    it, c = get(M.Item).id, get(M.Customer).id
    i = sv.save_invoice(dict(date=T, customer_id=c, status="نهائية", payment="آجل"), [dict(item_id=it, code="F1", qty=5, boxes=5, unit_price=10, vat_rate=14)])
    with db.session() as s: ln = s.scalar(select(M.InvoiceLine.id))
    r = sv.create_return(i, {ln: 2}, status="نهائية"); q = lambda: round(sum(x.qty for x in db.session().scalars(select(M.StockMove))), 2); assert q() == -3
    sv.set_status(r, "ملغاة"); assert q() == -5; trash.restore(last()["id"]); assert q() == -3; sv.set_status(r, "ملغاة")
    sv.set_status(i, "ملغاة"); x = last(); assert x["kind"] == "فاتورة" and not x["can"]
    with pytest.raises(ValueError, match="فاتورة جديدة"): trash.restore(x["id"])


def test_bulk_is_one_entry():
    e = get(M.Employee).id
    with db.session() as s: s.add_all([M.EmployeeShiftDay(employee_id=e, date=T - dt.timedelta(days=i), shift="أولى") for i in range(30)]); s.commit()
    hr.bulk_delete_shifts(T - dt.timedelta(days=60), T); assert len(trash.rows()) == 1 and "30" in last()["title"]
    trash.preview(last()["id"]); trash.restore(last()["id"]); assert cnt(M.EmployeeShiftDay) == 30


def test_cash_customer_balance():
    c = get(M.Customer).id
    with db.session() as s: s.add(M.Invoice(number="N1", date=T, customer_id=c, payment="نقدي", status="نهائية", total=1140, subtotal=1000, vat=140, currency="EGP")); s.commit()
    assert sv.customer_balance(c)["balance"] == 1140; col.add_payment(c, 1140, date=T); assert sv.customer_balance(c)["balance"] == 0
    assert sv.report("كشف حساب عميل", T, T, item_code="أحمد")[2][5] == 0 and fin.general_ledger(fin.AC_CUST)[-1]["bal"] == 0


def test_backfill_old_cancelled():
    c = get(M.Customer).id
    with db.session() as s:
        s.add(M.Payment(number="RC-old", customer_id=c, amount=5, status="ملغي", cancel_reason="قديم — x 2020", date=T)); s.delete(s.get(M.Setting, "trash_backfilled")); s.commit()
    trash.backfill(); trash.backfill(); assert len(trash.rows()) == 1 and last()["at_s"] == "قبل السلة" and last()["reason"] == "قديم"; trash.restore(last()["id"]); assert get(M.Payment).status == "مسجل"
