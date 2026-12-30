# -*- coding: utf-8 -*-
"""مخازن العدد (خامات/قطع/كرتون/زيوت): اللي أمين المخزن بيسجله بالعدد لازم يوصل للتكاليف، والجرد يظبط الرصيد الظاهر."""
from sales import db, services as sv, warehouses as wh, costing as cst
from sales.models import Item, Warehouse


def test_count_moves_reach_costing(tmp_path):
    db.init(f"sqlite:///{tmp_path}/u.db")
    with db.session() as s:
        for k, n in wh.KIND_LABELS.items():
            w = s.query(Warehouse).filter_by(kind=k).first()
            if not w: s.add(Warehouse(name=n, kind=k))
        i = Item(code="RM1", name="كاولين"); f = Item(code="F1", name="بورسلين"); s.add_all([i, f]); s.commit(); iid, fid = i.id, f.id
    raw, fin = wh.wh_by_kind("raw")["id"], wh.wh_by_kind("finished")["id"]
    sv.add_stock_move(iid, raw, 0, 100, kind="وارد"); sv.add_stock_move(fid, fin, 0, 10, kind="وارد إنتاج تام")
    u = cst.unpriced_receipts("خامات"); assert len(u) == 1 and u[0]["qty"] == 100
    cst.price_receipt(u[0]["move_id"], 5); r = cst.items_valued("خامات")[0]; assert (r["balance"], r["avg"], r["value"]) == (100, 5, 500)
    assert wh.balances(fin)[0]["qty"] == 0                                             # الإنتاج التام زي ما هو: كرتونة ومتر منفصلين
    assert sv.stocktake_rows(raw)[0]["system_qty"] == 100
    sv.post_stocktake(raw, {iid: 90}, "t"); b = wh.balances(raw)[0]; assert b["boxes"] == 90 and cst.items_valued("خامات")[0]["balance"] == 90
    assert sv.post_stocktake(raw, {iid: 90}, "t")["adjusted"] == 0
