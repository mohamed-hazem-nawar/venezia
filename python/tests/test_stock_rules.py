# -*- coding: utf-8 -*-
"""قواعد المخزن والتكاليف (مراجعة 2026-12-31): مفيش رصيد سالب، أول المدة بيتبدّل، والتكلفة بتتنقل مع التحويل."""
import datetime as dt
import openpyxl, pytest
from sales import db, services as sv, warehouses as wh, costing as cst, finance as fin, cycle as cy, trash, records as R
from sales.models import Item, Warehouse, Customer, StockMove


@pytest.fixture
def env(tmp_path):
    db.init(f"sqlite:///{tmp_path}/r.db")
    with db.session() as s:
        for k, n in wh.KIND_LABELS.items():
            if not s.query(Warehouse).filter_by(kind=k).first(): s.add(Warehouse(name=n, kind=k))
        s.add_all([Item(code=c, name=c, meters_per_box=1.5, price=100, active=True) for c in ("10011", "RM", "T")]); s.add(Customer(name="ع", old_code="1")); s.commit()
        ids = {i.code: i.id for i in s.query(Item)}
    return dict(ids=ids, **{k: wh.wh_by_kind(k)["id"] for k in wh.KIND_LABELS}, tmp=tmp_path)


def _bal(w, code): return next(((b["boxes"], b["qty"]) for b in wh.balances(w) if b["code"] == code), (0, 0))
def _xl(env, head, *rows):
    p = env["tmp"] / "f.xlsx"; wb = openpyxl.Workbook(); wb.active.append(head); [wb.active.append(r) for r in rows]; wb.save(p); return str(p)


def test_no_negative(env):
    for k in wh.KIND_LABELS:
        with pytest.raises(ValueError, match="مينفعش يخرج"): sv.add_stock_move(env["ids"]["T"], env[k], 0, -1, kind="منصرف")
        sv.add_stock_move(env["ids"]["T"], env[k], 0 if k != "finished" else 15, 10, kind="وارد")
        with pytest.raises(ValueError, match="10.00"): sv.add_stock_move(env["ids"]["T"], env[k], 0, -10.5, kind="منصرف")
        sv.add_stock_move(env["ids"]["T"], env[k], 0, -10, kind="منصرف"); assert _bal(env[k], "T") == (0, 0)      # الكراتين والمتر مع بعض


def test_transfer(env):
    i = env["ids"]
    with pytest.raises(ValueError): sv.transfer_stock("10011", env["finished"], env["spare"], 0, 5)
    sv.add_stock_move(i["10011"], env["finished"], 16.25, 10); sv.transfer_stock("10011", env["finished"], env["spare"], 0, 5)
    assert _bal(env["finished"], "10011") == (5, pytest.approx(8.12, abs=.01)) and _bal(env["spare"], "10011") == (5, 5)      # الكود الرقمي = كود مش رقم داخلي
    sv.add_stock_move(i["RM"], env["raw"], 0, 10, unit_cost=50); sv.transfer_stock("RM", env["raw"], env["oils"], 0, 4)
    assert cst.items_valued("زيوت")[0]["avg"] == 50 and not cst.unpriced_receipts("زيوت") and cst.issues_list("خامات") == [] and cst.dept_costs("خامات") == []


def test_average_after_negative():
    assert cst._value([(-10, 0), (16, 20)]) == (6, 20) and cst._value([(10, 100), (10, 200)]) == (20, 150)


def test_opening_replaces(env):
    T = env["ids"]["T"]; f = _xl(env, ["كود الصنف", "الكمية", "م²", "التاريخ"], ["T", 7, None, "2026-01-01"], ["T", 1, None, None], ["RM", -3, None, None], ["10011", 5, None, "غلط"], ["XX", 1, None, None])
    for k in ("raw", "finished"):
        r = wh.import_opening(env[k])(f, False); assert (r["new"], len(r["errors"])) == (1, 4) and _bal(env[k], "T") == (0, 0)
        for _ in range(2): r = wh.import_opening(env[k])(f, True)
        assert r["updated"] == 1 and _bal(env[k], "T")[0] == 7
        wh.set_opening(T, env[k], 9, 0, dt.date(2026, 1, 1)); assert _bal(env[k], "T")[0] == 9
        with pytest.raises(ValueError, match="2026"): wh.set_opening(T, env[k], 9, 0, dt.date(2027, 1, 1))
        sv.add_stock_move(T, env[k], 0, -8)
        with pytest.raises(ValueError, match="بالسالب"): wh.set_opening(T, env[k], 3, 0, dt.date(2026, 1, 1))


def test_import_moves(env):
    f = _xl(env, ["كود الصنف", "نوع الحركة", "الكمية", "التاريخ"], ["T", "صرف", 4, "2026-02-01"], ["T", "إضافة", 10, "2026-01-01"], ["T", "صرف", 50, "2026-03-01"], ["T", "صرف", -5, "2026-03-01"])
    r = wh.import_moves(env["raw"])(f, True); assert (r["new"], len(r["errors"])) == (2, 2) and _bal(env["raw"], "T") == (6, 6)


def test_stocktake_finished_boxes(env):
    T = env["ids"]["T"]; sv.add_stock_move(T, env["finished"], 15, 10); sv.post_stocktake(env["finished"], {T: 30}); assert _bal(env["finished"], "T") == (20, 30)


def test_cps_and_today(env):
    T = env["ids"]["T"]; w = env["finished"]; sv.add_stock_move(T, w, 15, 10, kind="وارد إنتاج تام")
    p = cy.save_permit(dict(customer_id=1), [dict(code="T", boxes=2)], "u"); cy.submit_permits([p]); cy.approve_permits([p], "a")
    d = cy.create_delivery(p, {cy.permit_remaining(p)[1][0]["id"]: 2}, "s"); t = wh.finished_today_sales(); assert t["local"][0] == 2 == t["total"][0]
    cy.cancel_delivery(d); t = wh.finished_today_sales(); assert t["local"][0] == 0 and t["total"][0] == wh.summary(w)["today_out"] == 2
    assert cst.cps_reconcile()["warehouse_added"] == 15


def test_recipe_and_census(env):
    a = [dict(name="طفلة", pct=60, price=10)]; i = cst.save_recipe("R", components=a)
    with pytest.raises(ValueError, match="موجود"): cst.save_recipe("R", components=a)
    with pytest.raises(ValueError, match="150"): cst.save_recipe("R2", components=[dict(name="أ", pct=80, price=1), dict(name="ب", pct=70, price=1)])
    with pytest.raises(ValueError): cst.save_recipe("R3")
    cst.save_recipe("R", "اسم", components=a + [dict(name="رمل", pct=40, price=5)], rid=i); assert len(cst.recipes_list()) == 1 and cst.recipes_list()[0]["cost_per_unit"] == 8
    with pytest.raises(ValueError): cst.add_production(None, "", "", "")


def test_restore_issue_checked(env):
    T = env["ids"]["T"]; w = env["raw"]; sv.add_stock_move(T, w, 0, 10); sv.add_stock_move(T, w, 0, -8, kind="منصرف")
    with db.session() as s: m = s.query(StockMove).order_by(StockMove.id.desc()).first().id
    R.remove("stock_moves", m, "غلط"); sv.add_stock_move(T, w, 0, -5, kind="منصرف")
    with pytest.raises(ValueError, match="بالسالب"): trash.restore(trash.rows()[0]["id"])
    assert _bal(w, "T") == (5, 5)


def test_role_screens_only_own_section():
    pytest.importorskip("PySide6")
    from sales import screen_perms as SP, security as SC
    tree = {t: h for h, items in SP.nav_tree() for k, t in items if k == "screen"}
    assert SP.role_screens("— بدون (أحدد يدوي) —") == set()
    for r, c in SC.ROLE_CYCLES.items():
        s = SP.role_screens(r); assert s and {tree[t] for t in s} <= set(c), r


def test_delivery_exact_meters(env):
    with db.session() as s: s.add(Item(code="E", name="e", meters_per_box=1.625, price=150, active=True)); s.commit(); i = s.query(Item).filter_by(code="E").first().id
    sv.add_stock_move(i, env["finished"], 16.25, 10)
    p = cy.save_permit(dict(customer_id=1), [dict(code="E", boxes=1)], "u"); cy.submit_permits([p]); cy.approve_permits([p], "a"); cy.create_delivery(p, {cy.permit_remaining(p)[1][0]["id"]: 1}, "s")
    with db.session() as s:
        from sales.models import Delivery, Permit
        assert s.query(Delivery).first().total == s.get(Permit, p).total == pytest.approx(277.88, abs=.01)
