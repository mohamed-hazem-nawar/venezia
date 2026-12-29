import os, tempfile, datetime as dt
from sqlalchemy import select


def _setup():
    from sales import db
    db.init("sqlite:///" + tempfile.mkdtemp() + "/s.db")
    return db


def test_expense_debits_cash_only_after_approval():
    db = _setup()
    from sales import finance as fin
    from sales.models import Expense
    fin.add_cash("وارد", 10000, "تمويل الخزنة", "u", dt.date.today())
    bal0 = fin.cash_balance()
    num = fin.add_expense("مصروف اختبار", 1000, "u", dt.date.today(), "نقدي", notes="اختبار")
    # قبل الاعتماد: مايخصمش من الخزنة
    assert fin.cash_balance() == bal0, "السند غير المعتمد مش المفروض يخصم من الخزنة"
    with db.session() as s:
        eid = s.scalar(select(Expense.id).where(Expense.number == num))
    # بعد الاعتماد: يخصم
    fin.approve_expense(eid, "محمد خليف", True)
    assert fin.cash_balance() == bal0 - 1000, "بعد الاعتماد لازم يخصم من الخزنة"
    # إلغاء الاعتماد: يرجع
    fin.approve_expense(eid, "محمد خليف", False)
    assert fin.cash_balance() == bal0, "إلغاء الاعتماد لازم يرجّع الرصيد"
