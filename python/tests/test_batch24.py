# -*- coding: utf-8 -*-
"""دفعة 24: وارد الصندوق «حسابات أخرى» على جهاز المستخدم (2-1-2027)."""
import datetime as dt
import os

os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
import pytest
from sqlalchemy import select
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


def test_other_account_payer(W):
    """وارد لحسابات أخرى: الاسم والتليفون والرقم والبيان بيتعرضوا ويتعدّلوا ويتطبعوا ويتبحث بيهم."""
    from sales import finance as fin, records as rec
    from sales.models import CashMove
    n = fin.add_cash("وارد", 75.5, "فلان — سلفة", "u", dt.date.today(), ref="104", account="مبالغ تحت التسوية", extra=dict(payer="فلان", phone="0100", nat="104", desc="سلفة"))
    with db.session() as s: mid = s.scalar(select(CashMove.id).where(CashMove.number == n))
    i = rec.info("cash_moves", mid); p = dict(i["pairs"])
    assert p["الاسم"] == "فلان" and p["التليفون"] == "0100" and p["رقم العميل / الرقم القومي"] == "104" and "المرجع" not in p
    assert [f["key"] for f in i["fields"]] == ["payer", "phone", "nat", "desc"]
    with pytest.raises(ValueError): rec.update("cash_moves", mid, dict(phone="abc"), "u")
    assert rec.update("cash_moves", mid, dict(payer="علان", phone="0111", nat="29001", desc="سلفة"), "u") == 3
    assert rec.update("cash_moves", mid, dict(payer="علان"), "u") == 0
    r = next(x for x in fin.cash_receipts(q="0111") if x["number"] == n)
    assert r["party"] == "علان — سلفة" and r["payer"] == "علان" and r["nat"] == "29001" and r["ref"] == "29001"
    from sales.ui.cashin_page import CashInPage
    pg = CashInPage(W["u"]); pg._print_row(next(x for x in pg.rows if x["number"] == n)); assert "29001" in W["prints"][-1] and "0111" in W["prints"][-1] and "علان" in W["prints"][-1]
    o = fin.add_cash("وارد", 5, "سحب قديم", "u")                      # حركة قديمة من غير بيانات: البيان لسه موجود
    with db.session() as s: oid = s.scalar(select(CashMove.id).where(CashMove.number == o))
    assert dict(rec.info("cash_moves", oid)["pairs"])["البيان"] == "سحب قديم"
    w = fin.add_cash("منصرف", 1, "طالع", "u")
    with db.session() as s: wid = s.scalar(select(CashMove.id).where(CashMove.number == w))
    assert [f["key"] for f in rec.info("cash_moves", wid)["fields"]] == ["reason", "ref"]
