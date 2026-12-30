# -*- coding: utf-8 -*-
"""اختبارات الأستاذ العام وميزان المراجعة وقيود اليومية — التوازن المحاسبي شرط أساسي."""
import tempfile
import pytest
from sales import db, services as sv, finance as fin


def _setup():
    db.init("sqlite:///" + tempfile.mkdtemp() + "/s.db")
    sv.create_user("u", "1234", full_name="المحاسب", is_admin=True)
    fin.seed_accounts_if_empty()


def test_trial_balance_balances():
    """ميزان المراجعة لازم يتوازن بعد خليط من وارد/صرف/مصروف."""
    _setup()
    fin.add_cash("وارد", 1000, "إيراد متنوع", "المحاسب",
                 routing=[dict(main="إيرادات أخرى", sub="", amount=1000, discount=0, net=1000)], account="إيرادات أخرى")
    fin.add_cash("منصرف", 450, "نثريات", "المحاسب",
                 routing=[dict(main="مصروفات إدارية", sub="", amount=450, discount=0, net=450)], account="مصروفات إدارية")
    fin.add_expense("كهرباء ومياه", 300, "المحاسب", method="نقدي", account="كهرباء")
    eid = fin.expenses_list()[0]["id"]; fin.approve_expense(eid, "المحاسب", True)
    rows, tot = fin.trial_balance()
    assert abs(tot["bal_debit"] - tot["bal_credit"]) < 0.01
    assert abs(tot["debit"] - tot["credit"]) < 0.01


def test_general_ledger_cash_matches_balance():
    """رصيد أستاذ الخزنة لازم يساوي cash_balance."""
    _setup()
    fin.add_cash("وارد", 500, "إيراد", "المحاسب",
                 routing=[dict(main="إيرادات أخرى", sub="", amount=500, discount=0, net=500)])
    gl = fin.general_ledger("الخزنة النقدية")
    assert abs(gl[-1]["bal"] - fin.cash_balance()) < 0.01


def test_journal_entry_requires_balance():
    """قيد اليومية لازم يكون متوازن، والغير متوازن يترفض."""
    _setup()
    num = fin.add_journal_entry("رأس مال افتتاحي", [
        dict(account="الخزنة النقدية", debit=5000, credit=0),
        dict(account="رأس المال", debit=0, credit=5000)], "المحاسب")
    assert num
    with pytest.raises(ValueError):
        fin.add_journal_entry("غير متوازن", [
            dict(account="أ", debit=100, credit=0),
            dict(account="ب", debit=0, credit=50)], "المحاسب")


def test_journal_preview_and_reverse():
    """معاينة القيد (سطوره) + القيد العكسي: بيعمل قيد جديد بمدين/دائن معكوسين ومتوازن، والأصلي يفضل مسجّل."""
    _setup()
    num = fin.add_journal_entry("قيد للعكس", [
        dict(account="الخزنة النقدية", debit=700, credit=0),
        dict(account="رأس المال", debit=0, credit=700)], "المحاسب")
    eid = next(e["id"] for e in fin.journal_list() if e["number"] == num)
    # معاينة
    det = fin.journal_entry(eid)
    assert det and len(det["lines"]) == 2 and det["total"] == 700 and det["status"] == "مسجل"
    # قيد عكسي
    rnum = fin.reverse_journal_entry(eid, "المحاسب")
    assert rnum and rnum != num
    rev = fin.journal_entry(next(e["id"] for e in fin.journal_list() if e["number"] == rnum))
    # المدين/الدائن اتعكسوا
    assert rev["lines"][0]["debit"] == 0 and rev["lines"][0]["credit"] == 700
    assert abs(sum(l["debit"] for l in rev["lines"]) - sum(l["credit"] for l in rev["lines"])) < 0.01
    # الأصلي لسه مسجّل
    assert fin.journal_entry(eid)["status"] == "مسجل"
    # العكس لقيد مش موجود يترفض
    with pytest.raises(ValueError):
        fin.reverse_journal_entry(999999, "المحاسب")


def test_journal_shows_in_trial_and_ledger():
    """قيد اليومية لازم يظهر في ميزان المراجعة والأستاذ ويفضل الميزان متوازن."""
    _setup()
    fin.add_journal_entry("رأس مال", [
        dict(account="الخزنة النقدية", debit=5000, credit=0),
        dict(account="رأس المال", debit=0, credit=5000)], "المحاسب")
    rows, tot = fin.trial_balance()
    assert "رأس المال" in {r["account"] for r in rows}
    assert abs(tot["bal_debit"] - tot["bal_credit"]) < 0.01
    gl = fin.general_ledger("رأس المال")
    assert abs(gl[-1]["bal"]) == 5000.0


def test_financial_statements_balance():
    """قائمة الدخل والمركز المالي: المركز المالي لازم يتوازن."""
    _setup()
    fin.add_journal_entry("رأس مال افتتاحي", [
        dict(account="الخزنة النقدية", debit=10000, credit=0),
        dict(account="رأس المال", debit=0, credit=10000)], "المحاسب")
    fin.add_cash("وارد", 2000, "إيراد خدمات", "المحاسب",
                 routing=[dict(main="إيرادات أخرى", sub="", amount=2000, discount=0, net=2000)], account="إيرادات أخرى")
    fin.add_expense("كهرباء ومياه", 500, "المحاسب", method="نقدي", account="مصروف كهرباء")
    eid = fin.expenses_list()[0]["id"]; fin.approve_expense(eid, "المحاسب", True)
    inc = fin.income_statement()
    assert inc["total_revenue"] == 2000.0 and inc["total_expense"] == 500.0 and inc["net_profit"] == 1500.0
    bs = fin.balance_sheet()
    assert bs["balanced"] and bs["total_assets"] == bs["total_liab_equity"]


def test_account_class_override():
    """تعديل تصنيف حساب يدويًا بيطغى على التلقائي."""
    _setup()
    assert fin.account_class("حساب المبيعات") == "إيراد"
    fin.set_account_class("حساب المبيعات", "خصم")
    assert fin.account_class("حساب المبيعات") == "خصم"
    fin.set_account_class("حساب المبيعات", "")
    assert fin.account_class("حساب المبيعات") == "إيراد"


def test_asset_depreciation():
    """إهلاك القسط الثابت: شهري ومجمع وقيمة دفترية، ومايتعداش التكلفة."""
    import datetime as dt
    _setup()
    fin.add_asset("ماكينة", 60000, 5, dt.date(2025, 1, 1), salvage=0, user_name="المحاسب")
    a = fin.assets_list(dt.date(2026, 1, 1))[0]
    assert a["monthly"] == 1000.0 and a["accumulated"] == 12000.0 and a["book"] == 48000.0
    # بعد انتهاء العمر: الإهلاك المجمع = التكلفة القابلة للإهلاك والقيمة الدفترية = التخريدية
    b = fin.assets_list(dt.date(2040, 1, 1))[0]
    assert b["accumulated"] == 60000.0 and b["book"] == 0.0
