"""معاينة/تعديل/مسح لكل أنواع السجلات + الصلاحيات (لكل شاشة)."""
import datetime as dt
import pytest
from sqlalchemy import select, func
from sales import db, records as R, trash, services as sv, finance as fin, collections as col, cycle as cy, models as M

T = dt.date(2026, 12, 29)


@pytest.fixture()
def env(tmp_path):
    db.init("sqlite:///" + str(tmp_path / "t.db"))
    with db.session() as s:
        o = dict(emp=M.Employee(code="500", name="أحمد علي"), cust=M.Customer(name="عميل", kind="local", credit_limit=1e9), sup=M.Supplier(name="مورد", code="1"), item=M.Item(code="F1", name="صنف", size="60x60", sorting="أول", meters_per_box=1.44, price=100))
        s.add_all(o.values()); s.commit(); ids = {k: v.id for k, v in o.items()}
    ids["wh"] = 1; return ids


def _make(model, ids):
    fk = {"employees": ids["emp"], "customers": ids["cust"], "suppliers": ids["sup"], "items": ids["item"], "warehouses": ids["wh"]}; d = {}
    for c in model.__table__.columns:
        k = R.sa_inspect(model).get_property_by_column(c).key
        if k == "id": continue
        f = next(iter(c.foreign_keys), None)
        if f is not None: d[k] = fk.get(f.column.table.name); continue
        n = c.type.python_type
        if n is str and not c.nullable: d[k] = {"status": "مسجل", "extra": "", "components": "[]", "colors": "{}"}.get(k, f"س {k}"[:c.type.length or 20])
        elif n is dt.date: d[k] = T
        elif n is float: d[k] = 5.0
        elif n is int: d[k] = 5
    with db.session() as s: o = model(**d); s.add(o); s.commit(); return o.id


NEW = {R.T: "جديد", R.L: "ملاحظة جديدة", R.N: 7.5, R.I: 7, R.D: "2026-11-05", R.B: False}


@pytest.mark.parametrize("model", [m for m, (g, f) in R.SPEC.items() if g in (1, 2)], ids=lambda m: m.__tablename__)
def test_every_plain_record_edit_remove_restore(env, model):
    t = model.__tablename__; rid = env["emp"] if model is M.Employee else _make(model, env); i = R.info(t, rid)
    assert i["pairs"] and not i["no_edit"] or not R.SPEC[model][1]
    vals = {f["key"]: next((x for x in f["options"] if x != f["value"]), "") if f["options"] else NEW[f["kind"]] for f in i["fields"] if f["key"] != "active"}
    if model is M.Employee: vals.update(national_id="29001010100017", mobile="01012345678")      # بقوا بيتراجعوا قبل الحفظ
    if vals:
        assert R.update(t, rid, vals, "admin") == len(vals)
        again = {f["key"]: f["value"] for f in R.info(t, rid)["fields"]}
        assert all(str(again[k]) == str(v) for k, v in vals.items())
        with db.session() as s: a = s.scalars(select(M.AuditLog).where(M.AuditLog.action == "تعديل سجل").order_by(M.AuditLog.id.desc())).first(); assert "←" in a.details and a.username == "admin"
    before = R.info(t, rid)["pairs"]; R.remove(t, rid, "تجربة", "admin")
    x = trash.rows()[0]; assert x["reason"] == "تجربة" and x["user"] == "admin" and x["mode"] == (trash.STOP if R.SPEC[model][0] == 2 else trash.DELETE)
    trash.restore(x["id"], "admin"); assert R.info(t, rid)["pairs"] == before and not trash.rows()


def test_rules_and_validation(env):
    a = _make(M.Station, env); b = _make(M.Recipe, env); c = _make(M.ClinicVisit, env)
    with db.session() as s: s.add(M.Station(code="تاني", name="x")); s.commit()
    with pytest.raises(ValueError, match="متسجّل"): R.update("stations", a, {"code": "تاني"})
    with pytest.raises(ValueError, match="اكتب"): R.update("clinic_visits", c, {"complaint": " "})
    with pytest.raises(ValueError, match="تاريخ"): R.update("clinic_visits", c, {"date": "2026-13-40"})
    with pytest.raises(ValueError, match="رقم"): R.update("clinic_visits", c, {"rest_days": "abc"})
    with pytest.raises(ValueError, match="أطول"): R.update("recipes", b, {"code": "س" * 60})
    assert R.update("clinic_visits", c, {"rest_days": "٣", "not_a_field": 1, "employee_id": 99}) == 1 and R.info("clinic_visits", c)["fields"][4]["value"] == 3
    log = _make(M.AuditLog, env)
    for f in (lambda: R.update("audit_log", log, {"action": "x"}), lambda: R.remove("audit_log", log)):
        with pytest.raises(ValueError, match="رقابة"): f()
    with pytest.raises(ValueError, match="مش موجود"): R.info("clinic_visits", 9999)
    with pytest.raises(ValueError): R.info("settings", 1)


def test_same_day_shift(env):
    with db.session() as s: s.add_all([M.EmployeeShiftDay(employee_id=env["emp"], date=T, shift="الوردية الأولى"), M.EmployeeShiftDay(employee_id=env["emp"], date=T - dt.timedelta(1), shift="الوردية الأولى")]); s.commit()
    with pytest.raises(ValueError, match="نفس اليوم"): R.update("employee_shift_days", 2, {"date": T.isoformat()})


def test_money_documents(env):
    no = col.add_payment(env["cust"], 1000, "نقدي"); t, i = R.by_number(no); assert t == "payments"
    assert "amount" not in [f["key"] for f in R.info(t, i)["fields"]] and R.update(t, i, {"notes": "تم", "amount": 1}) == 1 and fin.cash_balance() == 1000
    with pytest.raises(ValueError, match="السبب"): R.remove(t, i)
    R.remove(t, i, "غلط", "admin"); assert fin.cash_balance() == 0
    with pytest.raises(ValueError, match="المحذوفات"): R.update(t, i, {"notes": "x"})
    trash.restore(trash.rows()[0]["id"]); assert fin.cash_balance() == 1000


def test_bank_move_takes_cash_with_it(env):
    col.add_payment(env["cust"], 1000, "نقدي"); fin.add_bank_deposit("بنك مصر", 400, "u")
    with db.session() as s: b = s.scalar(select(M.BankMove)); c = s.scalar(select(M.CashMove).where(M.CashMove.number == b.cash_move_number)); bi, ci = b.id, c.id
    assert fin.cash_balance() == 600
    with pytest.raises(ValueError, match="البنك"): R.remove("cash_moves", ci, "x")
    R.remove("bank_moves", bi, "غلط"); assert fin.cash_balance() == 1000 and len(trash.rows()) == 1
    trash.restore(trash.rows()[0]["id"]); assert fin.cash_balance() == 600 and not trash.rows()


def test_stock_moves(env):
    sv.add_stock_move(env["item"], 1, 144, 100, kind="وارد"); sv.add_stock_move(env["item"], 1, -72, -50, kind="منصرف")
    with pytest.raises(ValueError, match="بالسالب"): R.remove("stock_moves", 1, "غلط")
    R.remove("stock_moves", 2, "غلط"); R.remove("stock_moves", 1, "غلط"); assert sv.item_balance(env["item"]) == 0
    sv.add_stock_move(env["item"], 1, 5, 5, kind="تحويل وارد")
    with pytest.raises(ValueError, match="عكسي"): R.remove("stock_moves", s_last(), "x")


def s_last():
    with db.session() as s: return s.scalar(select(func.max(M.StockMove.id)))


def test_sales_cycle_records(env):
    sv.add_stock_move(env["item"], 1, 1440, 1000, kind="رصيد افتتاحي")
    p = cy.save_permit(dict(customer_id=env["cust"]), [dict(code="F1", boxes=10)], "u"); assert R.info("permits", p)["verb"] == "مسح"; R.remove("permits", p, "", "u"); trash.restore(trash.rows()[0]["id"])
    cy.submit_permits([p]); cy.approve_permits([p], "a"); assert R.info("permits", p)["verb"] == "إلغاء" and R.info("permits", p)["lines"]
    d = cy.create_delivery(p, {cy.permit_remaining(p)[1][0]["id"]: 10}, "s"); assert R.update("deliveries", d, {"driver": "سيد", "boxes": 3}) == 1
    R.remove("deliveries", d, "غلط", "s"); assert sv.item_balance(env["item"]) == pytest.approx(1440)
    with db.session() as s: inv = M.Invoice(number="Z-1", date=T, customer_id=env["cust"], status="نهائية", total=5, eta_status="Valid"); s.add(inv); s.commit(); i = inv.id
    assert "للضرائب" in R.info("invoices", i)["no_edit"] and "للضرائب" in R.info("invoices", i)["no_remove"]
    for f in (lambda: R.update("invoices", i, {"notes": "x"}), lambda: R.remove("invoices", i, "x")):
        with pytest.raises(ValueError, match="للضرائب"): f()


def test_last_admin_and_employee(env):
    a = sv.create_user("admin", "admin1", is_admin=True)
    with pytest.raises(ValueError, match="آخر مدير"): R.remove("users", a, "x")
    R.remove("employees", env["emp"], "استقالة", "admin"); x = trash.rows()[0]; assert x["kind"] == "موظف" and x["mode"] == trash.STOP
    trash.restore(x["id"]); assert not R.info("employees", env["emp"])["no_remove"]


def test_permissions_per_screen(env):
    class U: is_admin = False; perms = "edit_records"; screen_perms = ""
    u = U(); assert R.can_act(u, "العيادة والخدمات الطبية", R.EDIT) and not R.can_act(u, "العيادة والخدمات الطبية", R.DELETE)     # مستخدم قديم
    u.screen_perms = "|".join(["العيادة والخدمات الطبية", "سجل الإنذارات والجزاءات", R.MARK, R.token("العيادة والخدمات الطبية", R.DELETE)])
    assert R.can_act(u, "العيادة والخدمات الطبية", R.DELETE) and not R.can_act(u, "العيادة والخدمات الطبية", R.EDIT) and not R.can_act(u, "سجل الإنذارات والجزاءات", R.DELETE, legacy=True)
    u.is_admin = True; assert R.can_act(u, "أي حاجة", R.DELETE) and not R.can_act(None, "x", R.EDIT)


def test_every_screen_known():
    from sales import screen_perms as SP
    names = set(SP.all_screens()) | {"المخازن (كل المخازن)"}
    bad = [x for x in list(R.BY_SCREEN) + list(R.ALSO) if x not in names and x != "الأرصدة"]
    assert not bad and all(t in R.BY_TABLE for t in R.BY_SCREEN.values() if t)
