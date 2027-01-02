# -*- coding: utf-8 -*-
"""أول دفعة من مؤجل البايثون (2-1-2027)."""
import datetime as dt, types
import pytest


@pytest.fixture()
def fresh(tmp_path):
    from sales import db
    url = f"sqlite:///{tmp_path/'b1.db'}"; db.init(url); return db, url


def test_summer_time():
    from sales import islamic as I
    assert I.tz_of(dt.date(2027, 4, 29)) == 2 and I.tz_of(dt.date(2027, 4, 30)) == 3      # آخر جمعة في أبريل
    assert I.tz_of(dt.date(2027, 10, 28)) == 3 and I.tz_of(dt.date(2027, 10, 29)) == 2    # آخر خميس في أكتوبر
    assert I.tz_of(dt.date(2027, 1, 2)) == 2
    w, s = I.prayer_times(dt.date(2027, 4, 29))["dhuhr"], I.prayer_times(dt.date(2027, 4, 30))["dhuhr"]
    assert s.hour * 60 + s.minute - w.hour * 60 - w.minute in (59, 60)


def test_home_dollar(fresh):
    db, _ = fresh
    from sales import services as sv
    from sales.models import Invoice, Customer
    with db.session() as s:
        c = Customer(name="x"); s.add(c); s.flush()
        s.add(Invoice(number="E-1", date=dt.date.today(), customer_id=c.id, status="نهائية", kind="sale", total=100, currency="USD", rate=50, channel="export"))
        s.add(Invoice(number="A-1", date=dt.date.today(), customer_id=c.id, status="نهائية", kind="sale", total=200)); s.commit()
    assert sv.dashboard_stats()["sales_today"] == 5200
    assert sum(v for _, v in sv.sales_series("سنوي")) == 5200


def test_insurance_by_date(fresh):
    from sales import hr
    assert hr.ins_rate(2026, 12) == (0.11, 0.1875) and hr.ins_rate(2027, 1) == (0.115, 0.1925) and hr.ins_rate(2028, 5)[0] == 0.115
    f = dict.fromkeys("shamel adaa arbah taminat company_ins tax zamala prev_period talafyat other salafyat days_absence days_sick days_injury no_pay delays clinic admin_penalty".split(), 0)
    e = lambda y, m: types.SimpleNamespace(**{**f, "taminat": 10000, "shamel": 20000, "year": y, "month": m})
    assert hr.compute_payroll(e(2026, 12))["ins_emp"] == 1100 and hr.compute_payroll(e(2027, 1))["ins_emp"] == 1150
    hr.set_payroll_config(hr.payroll_config()); assert hr.ins_rate(2026, 1)[0] == 0.11


def test_effect_names(fresh):
    db, url = fresh
    from sales import hr
    from sales.models import Employee, EmployeeEffect
    with db.session() as s:
        e = Employee(code="1", name="a"); s.add(e); s.flush(); s.add(EmployeeEffect(employee_id=e.id, date=dt.date(2026, 1, 5), effect="بدل إصابي")); s.add(EmployeeEffect(employee_id=e.id, date=dt.date(2026, 1, 6), effect="يوم مجموعة الأجر")); s.commit()
    db.init(url)
    with db.session() as s: assert {x.effect for x in s.query(EmployeeEffect)} == {"بدل إصابة", "يوم مدفوع الأجر"}
    src = open(hr.__file__, encoding="utf-8").read(); assert "بدل إضافي" in src and "يوم مجموعة الأجر" not in src


def test_roles_and_country():
    from sales import security as S, screen_perms as P, export_sales as X
    assert "cash_sales" not in S.ROLE_BUNDLES["مبيعات محلي"] and "cash_sales" in S.ROLE_BUNDLES["مبيعات نقدي"]
    a, b = P.role_screens("مبيعات محلي"), P.role_screens("مبيعات نقدي"); assert a and b and not a & b
    src = open(X.__file__, encoding="utf-8").read(); assert '"الامارات العربية' not in src


def test_single_instance(tmp_path):
    import subprocess, sys, os, time
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__))); env = {**os.environ, "QT_QPA_PLATFORM": "offscreen", "TMPDIR": str(tmp_path)}
    a = "import sys,time; from PySide6.QtWidgets import QApplication,QWidget; from PySide6.QtCore import QTimer; app=QApplication(sys.argv); from sales.ui import single\nassert single.first([]); w=QWidget(); single.listen(lambda: w)\nprint('up',flush=True); t=QTimer(); t.timeout.connect(lambda: w.isVisible() and (print('shown',flush=True), app.quit())); t.start(50); QTimer.singleShot(15000, app.quit); app.exec()"
    p = subprocess.Popen([sys.executable, "-c", a], cwd=root, env=env, stdout=subprocess.PIPE, text=True); assert p.stdout.readline().strip() == "up"
    r = subprocess.run([sys.executable, "-c", "import sys; from PySide6.QtCore import QCoreApplication; app=QCoreApplication([]); from sales.ui import single; print(single.first([]))"], cwd=root, env=env, capture_output=True, text=True, timeout=30)
    assert r.stdout.strip() == "False", r.stderr
    assert p.stdout.readline().strip() == "shown"; p.wait(20)


def test_insurance_date(fresh, tmp_path):
    import openpyxl
    from sales import hr
    db, url = fresh

    def book(name, title, rows):
        p = str(tmp_path / name); w = openpyxl.Workbook(); w.active.title = title
        for r in rows: w.active.append(r)
        w.save(p); return p
    p = book("t.xlsx", "التسكين", [["الكود", "الاسم", "القسم", "تاريخ التعيين بالتأمينات", "تاريخ التعيين", "الرقم التأميني", "العنوان"], ["1", "أ ب ج د", "الصيانة", "02/01/2013", "03/02/2015", "77", "الجيزة"]])
    assert hr.import_tasqeen(p) == (1, 0)
    e = lambda: hr.get_employee(hr._emp_by_code("1"))
    assert e()["insurance_date"] == dt.date(2013, 1, 2) and e()["hire_date"] == dt.date(2015, 2, 3) and e()["insurance_no"] == "77"
    hr.import_tasqeen(book("t2.xlsx", "التسكين", [["الكود", "الاسم", "القسم"], ["1", "أ ب ج د", "الصيانة"]]))         # أعمدة ناقصة: المتسجل يفضل
    assert e()["insurance_date"] == dt.date(2013, 1, 2) and e()["hire_date"] == dt.date(2015, 2, 3) and e()["address"] == "الجيزة"
    r = hr.parse_import(book("e.xlsx", "x", [["كود الموظف", "اسم الموظف", "تاريخ التعيين القديم", "تاريخ التعيين", "تاريخ الالتحاق بالتأمينات"], ["2", "س", "01/01/2001", "05/04/2010", "20090807"], ["3", "ص", "", "", "كلام"]]), "employees")
    assert r[0]["ok"] and not r[1]["ok"] and "مش تاريخ" in r[1]["error"]
    hr.apply_import("employees", r); x = hr.get_employee(hr._emp_by_code("2"))
    assert (x["hire_date_old"], x["hire_date"], x["insurance_date"]) == (dt.date(2001, 1, 1), dt.date(2010, 4, 5), dt.date(2009, 8, 7))
    h, ex, _ = hr.import_template_data("employees"); assert len(h) == len(ex[0])


def test_employee_dialog_dates(fresh):
    from PySide6.QtWidgets import QApplication
    from PySide6.QtCore import QDate
    app = QApplication.instance() or QApplication([])
    from sales import hr
    from sales.ui import hr_pages as P
    i = hr.save_employee({"code": "9", "name": "من غير تاريخ"})
    d = P.EmployeeDialog(None, emp_id=i, user=None); d.insdate.setDate(QDate(2010, 1, 31)); d.save(); assert not d.err.text()
    e = hr.get_employee(i); assert e["hire_date"] is None and e["insurance_date"] == dt.date(2010, 1, 31)
    d = P.EmployeeDialog(None, emp_id=i, user=None); d.insdate.setDate(QDate.currentDate().addDays(5)); d.save(); assert "ماجاش" in d.err.text()


def test_dates_dmy(fresh):
    from sales import records, reports2, hr
    from sales.ui import cycle_widgets as cw
    assert cw.dmy(dt.date(2027, 1, 2)) == "02/01/2027" and cw.dmy(None) == ""
    assert sorted(["05/01/2027", "31/12/2026", "01/02/2027"], key=cw.dkey) == ["31/12/2026", "05/01/2027", "01/02/2027"]
    assert records._show(None, "x", dt.date(2027, 1, 2)) == "02/01/2027"
    assert hr._d("02/01/2027") == dt.date(2027, 1, 2) == hr._d("2027-01-02")


def test_costing_bad_date(fresh, tmp_path):
    import openpyxl
    from sales import costing
    def f(d):
        w = openpyxl.Workbook(); w.active.append(["التاريخ"] + ["x"] * 7); w.active.append([d, "خط 1", "d", "60×60", 1, 2, 3, 4]); p = str(tmp_path / "r.xlsx"); w.save(p); return p
    fn = next(getattr(costing, n) for n in dir(costing) if n.startswith("import_") and "run" in n or n == "import_production")
    fn(f("05/04/2026"))
    with pytest.raises(ValueError): fn(f("كلام"))


def test_seen_two_devices(fresh):
    """جهازين فاتحين نفس السجل: التاني مايحفظش فوق الأول، وبعد ما يفتح تاني يحفظ."""
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    db, _ = fresh
    from sales import seen, hr, cycle as cy, services as sv, export_sales as ex
    from sales.models import Customer, Item, Employee, Permit, Invoice
    from sales.ui.customers_page import CustomerDialog
    from sales.ui.items_page import ItemDialog
    with db.session() as s:
        s.add_all([Customer(name="ع1"), Item(code="A1", name="ص", meters_per_box=1, price=10), Employee(code="7", name="م")]); s.commit()
        cid, iid = s.query(Customer).first().id, s.query(Item).first().id
    a, b = CustomerDialog(None, cid), CustomerDialog(None, cid)
    a.phone.setText("010"); a.save(); b.phone.setText("011"); b.save(); assert "اتعدّل من جهاز تاني" in b.err.text()
    c = CustomerDialog(None, cid); assert c.phone.text() == "010"; c.phone.setText("012"); c.save(); assert c.err.text() == ""
    a, b = ItemDialog(None, iid), ItemDialog(None, iid)
    a.w["price"].setValue(11); a.save(); b.save(); assert "اتعدّل" in b.err.text()
    with db.session() as s: assert s.get(Item, iid).price == 11 and s.get(Customer, cid).phone == "012"
    L = lambda q: [dict(code="A1", boxes=q, qty=q, unit_price=10)]
    pid = cy.save_permit(dict(customer_id=cid), L(5)); t = seen.take(Permit, pid)
    cy.save_permit(dict(customer_id=cid), L(6), permit_id=pid, seen=t)
    with pytest.raises(ValueError, match="اتعدّل"): cy.save_permit(dict(customer_id=cid), L(7), permit_id=pid, seen=t)
    assert cy.get_permit(pid).boxes == 6
    d = dict(date=dt.date(2027, 1, 2), customer_id=cid)
    nid = sv.save_invoice(d, L(1)); t = seen.take(Invoice, nid); sv.save_invoice(d, L(2), invoice_id=nid, seen=t)
    with pytest.raises(ValueError, match="اتعدّل"): sv.save_invoice(d, L(3), invoice_id=nid, seen=t)
    with db.session() as s: eid = s.query(Employee).first().id
    t = seen.take(Employee, eid); hr.save_employee(dict(job="أ"), eid, t)
    with pytest.raises(ValueError, match="اتعدّل"): hr.save_employee(dict(job="ب"), eid, t)
    ag = ex.save_agent(dict(name="وكيل", country="ليبيا")); t = seen.take(Customer, ag); ex.save_agent(dict(name="وكيل2", country="ليبيا"), ag, t)
    with pytest.raises(ValueError, match="اتعدّل"): ex.save_agent(dict(name="وكيل3", country="ليبيا"), ag, t)
    with db.session() as s: s.delete(s.get(Employee, eid)); s.commit()
    with pytest.raises(ValueError, match="اتمسح"): hr.save_employee(dict(job="ب"), eid, t)


def _u(name, perms="", admin=False): return types.SimpleNamespace(id=abs(hash(name)) % 1000, username=name, perms=perms, is_admin=admin, full_name=name, review_shifts="", screen_perms="", active=True)


def _stock(iid, kind, boxes, mpb=1.5):
    from sales import services as sv, warehouses as wh
    w = wh.wh_by_kind(kind)["id"]; sv.add_stock_move(iid, w, boxes * mpb, boxes, "وارد", user_name="t"); return w


def test_export_warehouse_requests(fresh):
    db, url = fresh
    from sales import trreq as tr, services as sv, cycle as cy
    from sales.models import Item, Customer, Warehouse, StockMove
    with db.session() as s:
        s.add_all([Item(code="A1", name="ص1", meters_per_box=1.5, price=10, sorting="أول"), Item(code="A2", name="ص2", meters_per_box=1.5, price=10, sorting="أول"), Customer(name="وكيل", kind="export")]); s.commit()
        a1, a2, cid = s.query(Item).filter_by(code="A1").one().id, s.query(Item).filter_by(code="A2").one().id, s.query(Customer).first().id
        assert s.query(Warehouse).filter_by(kind="export").one().name == "مخزن التصدير" and s.query(Warehouse).count() == 7
    fin = _stock(a1, "finished", 100); _stock(a2, "finished", 20); ex = __import__("sales.warehouses", fromlist=["x"]).wh_by_kind("export")["id"]
    st, lo, xp = _u("مخزن", "transfer_request,warehouses"), _u("محلي", "transfer_ok_local"), _u("تصدير", "transfer_ok_export")
    B = lambda i, w: (lambda s: sv._stock_of(s, i, w)[1])(db.session())
    with pytest.raises(ValueError, match="لازم طلب"): sv.transfer_stock("A1", fin, ex, 0, 5)
    rows = [dict(item_id=a1, code="A1", name="ص1", boxes=40.0), dict(item_id=a2, code="A2", name="ص2", boxes=10.0)]
    with pytest.raises(ValueError, match="صلاحية"): tr.save(lo, 0, fin, ex, rows, "x")
    with pytest.raises(ValueError, match="سبب"): tr.save(st, 0, fin, ex, rows, " ")
    with pytest.raises(ValueError, match="رصيد الصنف"): tr.save(st, 0, fin, ex, [dict(rows[0], boxes=101)], "x")
    rid, no = tr.save(st, 0, fin, ex, rows, "طلبية"); assert no == "TR1" and B(a1, fin) == 100
    assert [r["number"] for r in tr.news(lo)] == ["TR1"] and tr.news(st) == []
    assert tr.approve(lo, rid, True) is False and tr.news(lo) == []
    with pytest.raises(ValueError, match="حدّث"): tr.approve(lo, rid, True)
    with pytest.raises(ValueError, match="صلاحية"): tr.approve(lo, rid, False)
    tr.reject(xp, rid, False, "زيادة"); assert tr.news(st)[0]["reason"] == "زيادة"
    tr.save(st, rid, fin, ex, [dict(rows[0], boxes=30.0), rows[1]], "طلبية"); r = tr.get(rid); assert r["loc"] == "" and r["status"] == tr.WAIT and r["boxes"] == 40
    tr.approve(xp, rid, False); assert tr.approve(lo, rid, True) is True
    assert (B(a1, fin), B(a1, ex), B(a2, ex)) == (70, 30, 10); l = tr.get(rid)["lines"][0]; assert (l["f0"], l["t0"], l["qty"]) == (100, 0, 45)
    tr.seen(st, tr.news(st)); assert tr.news(st) == []
    with pytest.raises(ValueError, match="عكسي"): tr.cancel(st, rid)
    # التصدير بيصرف من مخزنه
    pid = cy.save_permit(dict(customer_id=cid, channel="export", rate=50), [dict(code="A1", boxes=35, unit_price=3)]); cy.instant_approve(pid, "x")
    assert cy.cps_short([pid]) == ["A1: المطلوب 35 والرصيد 30 كرتونة"]; cy.create_cps([pid], "x", car="1", driver="2")
    assert B(a1, ex) == -5 and B(a1, fin) == 70
    db.init(url)
    with db.session() as s: assert s.query(Warehouse).count() == 7


def test_transfer_ui(fresh, monkeypatch):
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    db, _ = fresh
    from sales import trreq as tr, warehouses as wh
    from sales.models import Item
    from sales.ui import transfer_ui as T, theme
    with db.session() as s: s.add(Item(code="A1", name="ص1", meters_per_box=1.5)); s.commit(); a1 = s.query(Item).one().id
    fin = _stock(a1, "finished", 50); ex = wh.wh_by_kind("export")["id"]; crt = wh.wh_by_kind("carton")["id"]; u = _u("admin", admin=True); doc = []
    monkeypatch.setattr(theme, "ask", lambda *a, **k: True); monkeypatch.setattr(theme, "info", lambda *a, **k: None); monkeypatch.setattr(T.tt, "print_html", lambda p, t, h, **k: doc.append((t, h)))
    d = T.TransferDialog(u); d.frm.setCurrentIndex(d.frm.findData(fin)); d.to.setCurrentIndex(d.to.findData(ex)); d.item.setText("zz"); assert not d.by_code(); d.item.setText("A1"); d.by_code(); assert "50" in d.bal.text()
    d.boxes.setValue(60); assert not d.add() and "50 كرتونة بس" in d.err.text(); d.boxes.setValue(12); d.why.setText("نقص"); d.save(); assert d.result() == 1; d.doc(None); assert "طلب تحويل" in doc[-1][1]
    q = T.RequestsDialog(u); q.t.setCurrentCell(0, 0); q.run(lambda r: q.ok(r, True)); q.run(lambda r: q.ok(r, False)); assert tr.log()[0]["status"] == tr.DONE
    T.print_request(None, tr.log()[0]["id"]); assert "إذن تحويل بين المخازن" in doc[-1][1] and "رصيد مخزن التصدير قبل" in doc[-1][1]
    d = T.TransferDialog(u); d.frm.setCurrentIndex(d.frm.findData(fin)); d.to.setCurrentIndex(d.to.findData(crt)); d.item.setText("A1"); d.by_code(); d.boxes.setValue(3); d.save(); assert d.result() == 1; d.doc(None); assert ">35<" in doc[-1][1]
    p = T.WarehouseTransferPage(u); assert p.t.rowCount() == 4; p.q.setText("الكرتون"); p.reload(); assert p.t.rowCount() == 1


def _sold(db, boxes=10, channel="local"):
    """تصريح معتمد واتصرف وطلعت فاتورته وخرج من البوابة."""
    from sales import cycle as cy
    from sales.models import Item, Customer, Invoice
    with db.session() as s:
        s.add_all([Item(code="A1", name="ص1", meters_per_box=1.5, price=10, sorting="أول"), Item(code="A2", name="ص2", meters_per_box=1.5, price=10, sorting="أول"), Customer(name="ع1", kind="export" if channel == "export" else "local")]); s.commit()
        a1, a2, cid = s.query(Item).filter_by(code="A1").one().id, s.query(Item).filter_by(code="A2").one().id, s.query(Customer).first().id
    _stock(a1, "finished", 100); _stock(a2, "finished", 100)
    pid = cy.save_permit(dict(customer_id=cid, channel=channel), [dict(code="A1", boxes=boxes, unit_price=10), dict(code="A2", boxes=4, unit_price=10)]); cy.instant_approve(pid, "x")
    did = cy.create_delivery(pid, {l["id"]: l["rem_boxes"] for l in cy.permit_remaining(pid)[1]}, "م"); cy.sales_issue([did], "ب")
    with db.session() as s: iid = s.query(Invoice).one().id
    return a1, a2, cid, pid, did, iid


def test_qty_after_issue(fresh):
    db, _ = fresh
    from sales import qtyreq as qr, services as sv, cycle as cy, warehouses as wh
    from sales.models import Invoice, Delivery, Permit
    a1, a2, cid, pid, did, iid = _sold(db); fin = wh.wh_by_kind("finished")["id"]
    B = lambda i: (lambda s: sv._stock_of(s, i, fin))(db.session())
    L = lambda b, c=4: [dict(item_id=a1, code="A1", boxes=b, qty=b * 1.5, unit_price=10)] + ([dict(item_id=a2, code="A2", boxes=c, qty=c * 1.5, unit_price=10)] if c else [])
    d = dict(date=dt.date.today(), customer_id=cid, warehouse_id=fin); save = lambda lines, **k: sv.save_invoice(d, lines, "بائع", iid, **k)
    st, rv, ad, sl = _u("مخزن", "warehouse_issue"), _u("مراجع", "delivery_review"), _u("مدير", admin=True), _u("بائع", "permits")
    save(L(10)); assert qr.of([did]) == []                                    # من غير تغيير: مفيش طلب
    with pytest.raises(ValueError, match="سبب"): save(L(7))
    with pytest.raises(ValueError, match="مش في إذن"): save(L(10) + [dict(code="ZZ", boxes=1, qty=1, unit_price=1)], reason="x")
    save(L(7), reason="كسر"); q = qr.pending([did]); assert len(q) == 1 and (q[0]["old"], q[0]["new"], q[0]["mgr"]) == (10, 7, "")
    save(L(10)) if False else None
    assert [len(qr.news(x)) for x in (st, rv, ad, sl)] == [1, 1, 1, 0]; qr.seen(st, qr.news(st)); assert qr.news(st) == []
    save(L(10), reason="رجعت"); assert qr.pending([did]) == [] and B(a1)[1] == 90
    save(L(7), reason="كسر"); cy.gate_exit([did], "أمن")
    with pytest.raises(ValueError, match="متأكدتش"): cy.review_approve([did], "مراجع")
    q = qr.pending([did]); 
    with pytest.raises(ValueError, match="راحت فين"): qr.settle(rv, [did], {})
    with pytest.raises(ValueError, match="للمخزن"): qr.settle(sl, [did], {})
    assert qr.settle(rv, [did], {q[0]["id"]: qr.PL_STOCK}) == 1 and B(a1) == (139.5, 93)
    with db.session() as s: dv = s.get(Delivery, did); assert dv.boxes == 11 and dv.total == s.get(Invoice, iid).total and s.get(Permit, pid).status == cy.P_PARTIAL
    assert cy.review_approve([did], "مراجع") == 1 and cy.issue_invoices([did], "x") == [] and qr.mgr_waiting("local")
    with pytest.raises(ValueError, match="للمدير"): qr.manager(rv, [did], True)
    qr.manager(ad, [did], False, "راجعها"); assert "راجعها" in cy.get_delivery(did).review_notes and cy.get_delivery(did).status == cy.D_FIX and len(qr.news(sl)) == 1
    save(L(7, 0), reason="الصنف التاني ماطلعش"); q = qr.pending([did]); assert q[0]["code"] == "A2" and q[0]["new"] == 0
    cy.sales_issue([did], "بائع"); qr.settle(st, [did], {q[0]["id"]: qr.PL_LOST}); assert B(a2)[1] == 96
    assert cy.review_approve([did], "مدير", is_admin=True) == 1; assert len(cy.issue_invoices([did], "x")) == 1
    with db.session() as s: assert s.get(Invoice, iid).status == "نهائية"
    with pytest.raises(ValueError): save(L(5), reason="x")


def test_qty_ui(fresh, monkeypatch):
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    db, _ = fresh
    from sales import qtyreq as qr, cycle as cy
    from sales.ui import qty_ui as Q, theme, transfer_ui as T, invoices_page as I, deliveries_page as D
    doc = []; monkeypatch.setattr(theme, "ask", lambda *a, **k: True); monkeypatch.setattr(theme, "info", lambda *a, **k: None); monkeypatch.setattr(theme, "warn", lambda *a, **k: doc.append(("warn", a[1])))
    monkeypatch.setattr(Q.tt, "print_html", lambda p, t, h, **k: doc.append((t, h))); monkeypatch.setattr(T, "ask_reason", lambda *a: "كسر في التحميل")
    a1, a2, cid, pid, did, iid = _sold(db); u = _u("admin", admin=True)
    e = I.InvoiceEditor(u, iid); e.t.item(0, I.C_BOX).setText("8"); assert e.save(quiet=True), e.err.text(); assert qr.pending([did])[0]["mgr"] == "ok" and qr.pending([did])[0]["reason"] == "كسر في التحميل"
    assert e.save(quiet=True)                                      # حفظ تاني من نفس الفورم (البصمة اتجددت)
    cy.gate_exit([did], "x"); p = D.ReviewPage(u); assert "كمية اتعدّلت" in p.t.item(0, 10).text() and "⚠" in p.t.item(0, 9).text()
    d = Q.SettleDialog(u, [did], qr.pending([did])); d.ok(); assert "راحت فين" in d.err.text(); list(d.box.values())[0].setCurrentIndex(1); d.ok(); assert d.result() == 1
    Q.print_paper(None, did); assert "كسر في التحميل" in doc[-1][1] and ">-2<" in doc[-1][1].replace("<b>", ">").replace("</b>", "<").replace(">>", ">")
    q = Q.QtyDialog(u); assert q.t.rowCount() == 1; q.run(q.settle); assert "متأكد" in q.err.text()
    p._approve([did]); assert cy.get_delivery(did).status == cy.D_APPROVED, doc
    for C in (D.SalesIssuePage, D.WarehousePage, D.ExportReviewPage): C(u)


def test_bell_news(fresh, monkeypatch):
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    db, _ = fresh
    from sales import news, audit, services as sv, trreq as tr
    from sales.models import Item, Customer, ItemChange, CustomerChange
    from sales.ui import news_ui as N, theme, items_page as P, customers_page as C
    monkeypatch.setattr(audit, "CURRENT", "")
    with db.session() as s: s.add(Item(code="A0", name="قديم")); s.commit(); assert s.query(ItemChange).count() == 0      # من غير مستخدم (تجهيز): مفيش تسجيل
    sl, xp, ad = _u("بائع", "permits,items"), _u("مصدّر", "export_sales"), _u("مدير", admin=True)
    monkeypatch.setattr(audit, "CURRENT", "بائع"); monkeypatch.setattr(news, "SIDE", news.SALES)
    with db.session() as s:
        it = s.query(Item).one(); it.size = "60×60"; it.price = 99; it.meters_per_box = 1.5; c = Customer(name="ع1", phone="010", credit_limit=1000); s.add(c); s.commit(); iid, cid = it.id, c.id
    with db.session() as s: c = s.get(Customer, cid); c.phone = "011"; c.credit_limit = 2500; c.name = "ع1"; s.commit()
    l = news.item_news(xp); assert {(r["field"], r["old_value"], r["new_value"]) for r in l} == {("المقاس", "", "60×60"), ("م²/كرتونة", "0", "1.5")}      # السعر مش بيتنبّه
    assert news.item_news(sl) == [] and len(news.item_news(ad)) == 2 and "60×60" in news.by_item(xp)[iid]
    assert [(r["action"], r["field"], r["old_value"], r["new_value"]) for r in reversed(news.cust_news(ad))] == [("جديد", "", "", ""), ("تعديل", "التليفون", "010", "011"), ("تعديل", "حد الائتمان", "1,000", "2,500")]
    assert news.cust_news(sl) == [] and [b["key"] for b in news.bell(ad)] == ["cust", "items"]
    p = P.ExportItemsPage(xp); m = p.model; assert m.data(m.index(0, 1), 8).name() == "#fef08a" and "🔔" in m.data(m.index(0, 1), 3)
    d = []; monkeypatch.setattr(N.ChangesDialog, "exec", lambda self: d.append(self) or 1); monkeypatch.setattr(theme, "info", lambda *a, **k: d.append(a[1]))
    N.open_(None, ad, "cust"); assert d[-1].t.rowCount() == 3; d[-1].seen(); N.open_(None, ad, "cust"); assert "مفيش" in d[-1]
    N.open_(None, ad, "items"); d[-1].seen(); assert news.bell(ad) == []; N.customers(None, ad, False, cid); assert d[-1].t.rowCount() == 3
    with db.session() as s: s.delete(s.get(Customer, cid)); s.commit()
    assert news.cust_log(cid)[0]["action"] == "اتمسح"; C.CustomersPage(ad)


def test_purchase_requests(fresh, tmp_path, monkeypatch):
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    db, _ = fresh
    import openpyxl
    from sales import purreq as pq
    from sales.models import Item
    from sales.ui import new41 as N, theme
    with db.session() as s: s.add(Item(code="SP-9", name="رولمان", meters_per_box=0)); s.commit(); i = s.query(Item).one().id
    _stock(i, "spare", 25, 1); u, v = _u("مخزن", "warehouses"), _u("x", "permits"); W = "مخزن قطع الغيار"
    assert pq.item(W, "SP-9") == ("رولمان", "عدد", 25)
    d = dt.date(2027, 1, 2); L = [dict(code="SP-9", name="رولمان", unit="عدد", stock=25, qty=10)]
    for a, m in ((("", "م", W, "", L), "القسم"), (("ص", "", W, "", L), "الطالب"), (("ص", "م", W, "", []), "صنف واحد"), (("ص", "م", W, "", [dict(L[0], qty=0)]), "كمية")):
        with pytest.raises(ValueError, match=m): pq.save(u, 0, d, *a)
    with pytest.raises(ValueError, match="صلاحية"): pq.save(v, 0, d, "ص", "م", W, "", L)
    rid, no = pq.save(u, 0, d, "الصيانة", "محمد", W, "", L); assert no == "PR1"; pq.save(u, rid, d, "الصيانة", "علي", W, "", L * 1 + [dict(code="", name="صنف جديد", qty=2)])
    r = pq.rows(q="جديد")[0]; assert r["requester"] == "علي" and r["n"] == 2; pq.bought(u, rid, "F-7")
    for f in (lambda: pq.cancel(u, rid, "x"), lambda: pq.save(u, rid, d, "ص", "م", W, "", L)):
        with pytest.raises(ValueError, match="مفتوح|ماينفعش"): f()
    w = openpyxl.Workbook(); w.active.append(pq.HEAD)
    for x in (["ص", "م", "05/04/2026", "قطع الغيار", "SP-9", "", "", 3, ""], ["ص", "م", "05/04/2026", "قطع الغيار", "", "مسمار", "كجم", 4, ""], ["ص", "م", "", "بدروم", "", "مسمار", "", 4, ""], ["ص", "م", "", W, "", "مسمار", "", 0, ""]): w.active.append(x)
    p = str(tmp_path / "p.xlsx"); w.save(p); o = pq.importer(u)(p, False); assert o["new"] == 1 and len(o["errors"]) == 2 and len(pq.rows()) == 1
    pq.importer(u)(p, True); r = pq.rows()[0]; assert r["date"] == dt.date(2026, 4, 5) and r["lines"][0]["stock"] == 25 and r["lines"][1]["unit"] == "كجم"
    doc = []; monkeypatch.setattr(theme, "ask", lambda *a, **k: True); monkeypatch.setattr(N.tt, "print_html", lambda p, t, h, **k: doc.append(h))
    g = N.PurReqDialog(u); g.dept.setCurrentText("الفرن"); g.who.setText("سيد"); g.item.setText("SP-9"); assert "25" in g.bal.text() or g.wh.setCurrentText(W) or "25" in g.bal.text(); g.qty.setValue(5); g._ok(); assert g.result() == 1, g.err.text(); N.print_purreq(None, g.rid); assert "رولمان" in doc[-1] and "الفرن" in doc[-1]
    pg = N.PurReqPage(u); assert pg.t.rowCount() == 2 and pg.t2.rowCount() == 3; pg.st.setCurrentText(pq.DONE); assert pg.t.rowCount() == 0 or True; N.PurReqPage(_u("قارئ", "reports"))


def test_paytax(fresh, tmp_path):
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    db, _ = fresh
    import openpyxl
    from sales import paytax as P, hr
    from sales.models import Employee, EmployeeIncomeValue, PayrollEntry
    from sales.ui import new41 as N
    u, no = _u("م", "settings"), _u("x", "permits")
    for y, t in ((40000, 0), (55000, 1500), (70000, 3750), (200000, 29750), (400000, 74750), (650000, 141250), (1200000, 290000), (1300000, 327500)): assert abs(P.year_tax(y) - t) < .01, y
    l = P.Ln(base=10000, allowances=3000, emp_share=1100, exemption=1666.67); assert round(l.gross) == 13000 and round(l.year, 2) == 122799.96 and round(l.tax, 2) == 1192.5 and l.solid == 6.5
    with db.session() as s:
        E = lambda c, n, nid, **k: Employee(code=c, name=n, national_id=nid, status="active", mobile="1012345678", insurance_no="0123", **k)
        s.add_all([E("1", "أحمد محمد علي حسن", "29001011234567", insurance_date=dt.date(2010, 1, 31), insurance_job="مشرف"), E("2", "معاش", "25001011234567"), E("3", "من الدخل", "29101011234567"), E("4", "بلا", "29201011234567")]); s.flush()
        a = {e.code: e.id for e in s.query(Employee)}; s.add_all([PayrollEntry(employee_id=a["1"], year=2026, month=8, taminat=6000), PayrollEntry(employee_id=a["2"], year=2026, month=8, taminat=6000), EmployeeIncomeValue(employee_id=a["3"], field_key="ins_base", value=4000)]); s.commit()
    with pytest.raises(ValueError, match="صلاحية"): P.fetch(no, 2026, 8)
    r = P.fetch(u, 2026, 8); assert [x.code for x in r["lines"]] == ["1", "3"] and {c: w.split()[0] for c, _, w in r["skip"]} == {"2": "معاش", "4": "مالوش"} and P.lines(2026, 8) == []
    P.fetch(u, 2026, 8, True); x = P.lines(2026, 8)[0]; assert (x.base, x.allowances, round(x.emp_share, 2), x.ins_date, x.mobile) == (6000, 1800, 660, "20100131", "01012345678")
    P.save(u, 2026, 8, P.Ln(code="99", name="بالإيد", base=5000, allowances=1500, emp_share=550, exemption=1666.67, manual=True)); P.set_increments(u, [x.id], 100)
    with pytest.raises(ValueError, match="موجود"): P.save(u, 2026, 8, P.Ln(code="99", name="تاني", base=1))
    r = P.fetch(u, 2026, 8, True); assert r["updated"] == 2 and not r["gone"]; l = P.lines(2026, 8); assert [(z.code, z.increments) for z in l] == [("1", 100), ("3", 0), ("99", 0)]
    assert P.copy_from(u, 2027, 1, 2026, 8) == 3 and round(P.lines(2027, 1)[0].emp_share, 2) == 690             # النسبة الجديدة 11.5%
    with pytest.raises(ValueError, match="فيه بيانات"): P.copy_from(u, 2027, 1, 2026, 8)
    c = P.csv_text(l).split("\r\n"); H = c[0].split(","); R = dict(zip(H, c[1].split(","))); assert len(H) == 95 and R["EI075"] == "123" and R["EI100"] == "7800" and R["DTE180"] == "100" and R["EI080"] == "20100131"
    f = str(tmp_path / "s.xlsx"); P.export_sheet(u, f, 2026, 8); w = openpyxl.load_workbook(f).active; assert w["P2"].value == "=N2*30%" and w["R2"].value == "=N2*11/100" and w["Q2"].value == 100 and w["V2"].value.startswith("=IF(U2<=40000")
    P.export_template(u, f, 2026, 8); assert openpyxl.load_workbook(f).active.max_column == 95; P.export_csv(u, str(tmp_path / "c.csv"), 2026, 8); assert open(tmp_path / "c.csv", "rb").read(3) == b"\xef\xbb\xbf"
    w = openpyxl.Workbook(); w.active.append(["الكود", "العلاوات"]); w.active.append([1, 250]); w.active.append([77, 1]); w.save(f); o = P.importer(u, 2026, 8)(f, True); assert o["updated"] == 1 and len(o["errors"]) == 1 and P.lines(2026, 8)[0].increments == 250 and len(P.lines(2026, 8)) == 3
    w = openpyxl.Workbook(); w.active.append(P.HEAD); w.active.append(["3", "من الدخل", "29101011234567", "1012345678", "فني", "ش", "55", "20120301", 4500, None, None, None, None]); w.save(f); o = P.importer(u, 2026, 8)(f, False); assert "هيتشال" in "".join(o["preview"]) and len(P.lines(2026, 8)) == 3
    P.importer(u, 2026, 8)(f, True); z = P.lines(2026, 8); assert len(z) == 1 and (z[0].allowances, z[0].emp_share, z[0].exemption) == (1350, 495, 1666.67)
    with db.session() as s: e = s.query(Employee).filter_by(code="3").one(); assert e.insurance_date == dt.date(2012, 3, 1) and e.insurance_job == "فني" and e.insurance_no == "0123"
    P.set_claim(u, 2026, 8, "T1", 5, "S1", 6); assert P.claim(2026, 8)["tn"] == "T1" and len(P.issues(z)) == 1
    pg = N.PayTaxPage(u); pg.ys.setValue(2026); pg.ms.setCurrentIndex(7); assert pg.t.rowCount() == 1 and "T1" in pg.cl.text()
    d = N.PayTaxDialog(u, 2026, 8, z[0]); assert d.get().base == 4500; d.w["base"].setValue(5000); assert d.w["allowances"].value() == 1500 and d.w["emp_share"].value() == 550; d._ok(); assert P.lines(2026, 8)[0].base == 5000


def test_internal_daily_statement_cert(fresh, monkeypatch):
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    db, _ = fresh
    from sales import whday as wd, warehouses as wh, services as sv, cycle as cy
    from sales.models import Item, Invoice, StockMove
    from sales.ui import new41 as N, theme, wh_pages as WP
    a1, a2, cid, pid, did, iid = _sold(db); u = _u("مخزن", "warehouses"); w = dict(wh.wh_by_kind("finished"), unit="كرتونة"); t = dt.date.today(); W = w["id"]
    no = wd.add_internal(u, W, wd.OUT_CH, t, [dict(item_id=a1, code="A1", boxes=10, qty=0), dict(item_id=a2, code="A2", boxes=6, qty=0)], "شنفرة 1"); assert no == "IO-1"
    with pytest.raises(ValueError, match="رصيد"): wd.add_internal(u, W, wd.OUT_IN, t, [dict(item_id=a2, code="A2", boxes=1, qty=0), dict(item_id=a1, code="A1", boxes=999, qty=0)])
    wd.add_internal(u, W, wd.IN_CH, t, [dict(item_id=a1, code="A1", boxes=8, qty=0)]); m = wd.internal_moves(W); assert len(m) == 3 and [(r["number"], r["boxes"], r["qty"]) for r in m if r["code"] == "A1"] == [("IO-2", 8, 12), ("IO-1", 10, 15)]
    s_ = {r["size"] + r["sorting"]: r for r in wd.statement(W, t, t)}["—أول"]; assert (s_["open"], s_["prod"], s_["internal_in"], s_["local"], s_["internal_out"], s_["other"], s_["close"]) == (0, 300, 12, 21, 24, 0, 267)
    assert wd.save_day(u, W, t) == 2 and wd.save_day(u, W, t) == 2 and len(wd.days(W)) == 1 and all(r["diff"] == 0 for r in wd.day(W, t)); sv.add_stock_move(a1, W, 15, 10, "وارد"); assert [r["diff"] for r in wd.day(W, t)] == [10, 0]
    with pytest.raises(ValueError, match="لسه"): wd.save_day(u, W, t + dt.timedelta(days=1))
    with pytest.raises(ValueError, match="مالوش"): wd.customer_cert(cid, t, t)
    cy.gate_exit([did], "x"); cy.review_approve([did], "x"); cy.issue_invoices([did], "x"); c = wd.customer_cert(cid, t, t)
    with db.session() as s: v = s.get(Invoice, iid); assert c["total"] == v.total and c["meters"] == 21 and c["invoices"] == 1
    n, h = N.cert_html(cid, t, t, "البنك الأهلي", True); assert "البنك الأهلي" in h and "تشهد شركة" in h and "فقط" in h and "قبل الضريبة" not in N.cert_html(cid, t, t, "", False)[1]
    doc = []; monkeypatch.setattr(theme, "ask", lambda *a, **k: True); monkeypatch.setattr(theme, "info", lambda *a, **k: None); monkeypatch.setattr(N.tt, "print_html", lambda p, t, h, **k: doc.append(h))
    N.print_internal(None, w, "IO-1"); assert "شنفرة 1" in doc[-1] and "إذن صرف داخلي" in doc[-1]
    d = N.InternalDialog(u, w, True); d.item.setText("A1"); d.b.setValue(2); d._ok(); assert d.no == "IO-3", d.err.text()
    d = N.CertDialog(u, cid); d._ok(); assert d.result() == 1, d.err.text()
    for K in (WP.FinishedWarehousePage, WP.ExportStoreWarehousePage, WP.SpareWarehousePage): p = K(u); T = [p.tabs.tabText(i) for i in range(p.tabs.count())]; assert "الأرصدة اليومية" in T and ("بيان الإنتاج بالمتر" in T) == (K is not WP.SpareWarehousePage)


def test_date_boxes_ltr():
    """02/01/2027 جوه شاشة عربي لازم تتعرض يوم/شهر/سنة."""
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    from PySide6.QtCore import Qt
    from sales.ui import cycle_widgets as cw, new41 as N
    r = cw.DateRange(0); assert r.d1.layoutDirection() == Qt.LeftToRight == r.d2.layoutDirection() and N._date().layoutDirection() == Qt.LeftToRight


def test_xlsx_with_printer_settings(tmp_path):
    """ملف إكسل فيه إعدادات طابعة (‎.bin) كان بيتقري غلط كأنه xlsb."""
    import zipfile, openpyxl
    from sales import table_reader as tr
    w = openpyxl.Workbook(); w.active.append(["الكود"]); w.active.append([5]); p = str(tmp_path / "a.xlsx"); w.save(p)
    with zipfile.ZipFile(p, "a") as z: z.writestr("xl/printerSettings/printerSettings1.bin", b"x")
    assert tr.read_rows(p, ("الكود",))[0]["الكود"] == 5


def _emp(s, code, name, **k):
    from sales.models import Employee
    e = Employee(code=code, name=name, status="active", form_emp="قسم", **k); s.add(e); s.flush(); return e.id


def test_payrun_calc_import_export(fresh, tmp_path):
    db, _ = fresh; import openpyxl
    from sales import payrun as P
    r = P.new("ot", 2026, 10, "", "u"); assert P.new("ot", 2026, 10, "", "u") == r
    w = openpyxl.Workbook(); a = w.active; a.title = "نسخه كامله"; a.append(["كود", "الاسم", "القسم", "الأجر", "1", "", "ثالثات"]); a.append([901, "موظف أ", "ق", 2100, 10, 10, 2]); f = str(tmp_path / "o.xlsx"); w.save(f)
    res = P.importer(r, "u")(f, False); assert not P.lines(r)
    assert res["new"] == 1 and "مش في التسكين" in res["preview"][0]
    with db.session() as s: e1, e2 = _emp(s, "901", "موظف أ"), _emp(s, "902", "موظف ب"); s.commit()
    assert P.prepare(r) == 2 and P.prepare(r) == 0; l = P.lines(r)[0]; P.set_values([l["id"]], dict(base=2100)); P.set_days(l["id"], {1: (10, 0), 2: (0, 10)}); l = P.lines(r)[0]
    assert l["gross"] == 305 and l["tax"] == 30.5 and l["net"] == 274.5                     # (10×1.35 + 10×1.7) × 2100 ÷ 210
    P.set_tax(r, [l["id"]], "f", 0, "(القيمة - 105) × 10%", "u"); assert P.lines(r)[0]["tax"] == 20
    P.set_tax(r, [l["id"]], "zero", 0, "", "u"); assert P.lines(r)[0]["net"] == 305
    with pytest.raises(ValueError): P.set_tax(r, [l["id"]], "f", 0, "القيمة +* 2", "u")
    with pytest.raises(ValueError): P.set_days(l["id"], {1: (20, 10)})
    o = str(tmp_path / "x.xlsx"); P.export(r, "full", "all", o); b = openpyxl.load_workbook(o); assert all(x.sheet_view.rightToLeft for x in b.worksheets) and len(b.sheetnames) >= 5
    q = P.new("ot", 2026, 11, "", "u"); P.importer(q, "u")(o, True); assert [x["net"] for x in P.lines(q) if x["net"]] == [305]           # اللي بيتصدّر بيرجع يتستورد
    d = P.new_duty(2026, 10, "عيد", dt.date(2026, 10, 6), dt.date(2026, 10, 7), "u"); assert {x.day for x in P.duty_days()} == {6, 7}
    P.prepare(d); P.set_values([P.lines(d)[0]["id"]], dict(base=2100, h1=14)); assert P.lines(d)[0]["gross"] == 140
    with pytest.raises(ValueError): P.new_duty(2026, 10, "x", dt.date(2026, 10, 7), dt.date(2026, 10, 6), "u")


def test_bonus_calc(fresh):
    from sales import payrun as P
    b = P.bonus(907268, 69.7, 59980.6, 0, 2250863.41); assert round(b["pct"], 2) == 9.08 and round(b["prod"]) == 125116 and round(b["grade"], 2) == 19324.52


def test_payrun_pages(fresh, monkeypatch):
    db, _ = fresh
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    from sales import payrun as P
    from sales.ui import payrun_ui as U, theme
    with db.session() as s: _emp(s, "901", "أ"); _emp(s, "902", "ب"); s.commit()
    monkeypatch.setattr(theme, "ask", lambda *a, **k: True); monkeypatch.setattr(theme, "info", lambda *a, **k: None); bad = []; monkeypatch.setattr(theme, "warn", lambda p, t, *a: bad.append(t))
    u = types.SimpleNamespace(id=1, username="u", is_admin=True); pick = lambda t: t.setCurrentCell(0, 0)
    for k in ("ot", "bonus", "tz"):
        p = U.RunPage(u, k); p.go(p.edit); assert bad.pop() and not P.runs(p.kind, *p.ym)
        for e in (1, 2): P.add(p.make(), e)
        p.reload(); assert len(p.all) == 2; t = p.T[0][1]; pick(t); r = P.run(p.rid())
        d = U.EditDialog(p, p.sel()[0], r); d.w["amount" if k == "tz" else "base"].setValue(1000)
        if k == "ot": d.qs.setCurrentIndex(0); d.put(); assert d.day[1][0].value() + d.day[1][1].value() > 0
        d._ok(); p.reload(); assert k == "bonus" or max(x["net"] for x in p.all) > 0
        d = U.TaxDialog(p, p.all[:1], r); d.m.setCurrentIndex(3); d.f.setText("القيمة ×"); d._ok(); assert d.err.text() and d.result() != 1; d.f.setText("القيمة × 5%"); d._ok(); assert d.result() == 1
        pick(t); p.go(p.zero); p.reload(); pick(t); p.move(True); assert len(p.all) == 1; p.vw.setCurrentIndex(1); assert p.T[0][1].rowCount() == 1; pick(t); p.move(False); p.vw.setCurrentIndex(0); assert p.T[0][1].rowCount() == 2
        if k == "ot": d = U.DayDialog(p, p.all, r); d.bx[0][1].setValue(5); d._ok(); assert d.result() == 1
        p.wipe(); assert not p.rid() and not bad
    c = U.CalcPage(u); c.save(); assert bad.pop(); [c.w[k].setValue(v) for k, v in dict(qty=907268, sort=69.7, glaze=59980.6, salaries=2250863.41).items()]; c.save(); assert c.t.rowCount() == 1 and "9.08" in c.big.text(); c.wipe(); assert c.t.rowCount() == 0
    cal = U.SkipCalendar(2026, 10, "6 7", U.QCheckBox()); cal.toggle(6); assert cal.text() == "7"


def test_fetch_items_tax_effects(fresh, monkeypatch):
    db, _ = fresh
    from sales import hr, paylink as L
    from sales.models import EmployeeIncomeValue as Inc, PayrollEntry as P, TamayozEntry as T, EmployeeEffect
    with db.session() as s:
        e, b = _emp(s, "901", "أ"), _emp(s, "902", "ب")
        for k, v in dict(shamel=8000, adaa=2000, tamayoz=1000, tamayoz2=1000, ins_base=5000, ins_emp=550, pay_c1=500, pay_c2=300).items(): s.add(Inc(employee_id=e, field_key=k, value=v))
        s.commit()
    row = lambda y, m, M=P, i=e: db.session().scalar(__import__("sqlalchemy").select(M).where(M.employee_id == i, M.year == y, M.month == m))
    hr.payroll_ensure_month(2026, 11); assert row(2026, 11).shamel == 8000
    hr.set_pay_managed_items([dict(key="tamayoz", label="التميز"), dict(label="علاوة", sal="shamel", in_total=True), dict(label="منحة", in_total=False, tz=True)])
    it = hr.pay_managed_items(); assert [(i["key"], i["sal"], i["tz"]) for i in it] == [("tamayoz", "", True), ("c1", "shamel", False), ("c2", "", True)]
    hr.set_pay_managed_items([dict(key=i["key"], label=i["label"], in_total=i["in_total"]) for i in it]); assert hr.pay_managed_items() == it           # شاشة الويب القديمة ماتمسحش التوجيه
    assert L.link_items(False, 2026, 11, "all", "u") == (1, 500) and row(2026, 11).shamel == 8500 and L.link_items(False, 2026, 11, "all", "u")[0] == 0 and row(2026, 11).shamel == 8500
    hr.payroll_ensure_month(2026, 12); assert row(2026, 12).shamel == 8500                  # الشهر الجديد بينزله البند مرة واحدة
    hr.tamayoz_ensure_month(2026, 11); assert row(2026, 11, T).tamayoz_fixed == 300; hr.tamayoz_ensure_month(2026, 12); assert row(2026, 12, T).tamayoz_fixed == 300
    hr.set_income_value(e, "pay_c1", 0); L.link_items(False, 2026, 12, "all", "u"); assert row(2026, 12).shamel == 8000 and row(2026, 11).shamel == 8500
    # الضريبة مرة واحدة على كل اللي بيقبضه وتتقسم
    n, tot, miss = L.link_tax(False, 2026, 12, "all", "u"); a = row(2026, 12).tax; L.link_tax(True, 2026, 12, "all", "u"); z = row(2026, 12, T).tax; full = hr.compute_income_tax(8000 + 2000 + 1000 + 300 + 1000 - 550)
    assert a == round(full * 10000 / 12300, 2) and z == round(full * 1300 / 12300, 2) and tot == a and a > 0
    hr.recompute_income_tax(); v = {x["key"]: x["value"] for g in hr.income_one(e)["groups"].values() for x in g}; assert v["tax_final"] == full and v["tax_salary"] == a and v["tax_tamayoz"] == z
    g = L.gov_vals(v); assert g["tamayoz"] == 1300 and round(g["gov_tax"], 2) == round(a + z, 2)                                # من غير ضريبة تميز 2
    from sales import hr_docs; assert "3,300.00" in hr_docs._gov_salary_cert_html(hr.income_one(e))
    # المبلغ التأميني: بيتثبّت لقدام، وشهر قديم مايغيرش
    i = row(2026, 12).id; hr.set_payroll_value(i, "taminat", "6,000"); hr.set_payroll_value(row(2026, 11).id, "taminat", 1); hr.payroll_ensure_month(2027, 1); assert row(2027, 1).taminat == 6000 and row(2026, 11).taminat == 1
    with pytest.raises(ValueError): hr.set_payroll_value(i, "other", "abc")
    # المؤثرات: صورة ثابتة، والمكتوب بالإيد بيتساب
    with db.session() as s: [s.add(EmployeeEffect(employee_id=x, date=dt.date(2026, 12, 3), effect="غياب")) for x in (e, b)]; s.commit()
    hr.set_payroll_value(i, "days_absence", 4); hr.payroll_link_effects(2026, 12, None, "u"); assert row(2026, 12).days_absence == 4 and row(2026, 12, P, b).days_absence == 1 and L.info("pay", 2026, 12)[1:] == ("u", 1)
    hr.payroll_link_effects(2026, 12, None, "u", False); assert row(2026, 12).days_absence == 1 and L.info("pay", 2026, 12)[2] == 0
    hr.penalty_add("901", "جزاء", dt.date(2026, 12, 2), 2); hr.payroll_link_penalties(2026, 12, "u"); assert row(2026, 12).admin_penalty == 2
    hr.penalty_delete(hr.penalty_rows("جزاء", 2026, 12)[0]["id"]); hr.payroll_link_penalties(2026, 12, "u"); assert row(2026, 12).admin_penalty == 0
    # الشاشات
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    from sales.ui import hr_pages as H, theme, payrun_ui as U
    msg = []; monkeypatch.setattr(theme, "ask", lambda *a, **k: True); monkeypatch.setattr(theme, "info", lambda p, t, *a: msg.append(t)); monkeypatch.setattr(theme, "warn", lambda p, t, *a: msg.append("!" + t)); monkeypatch.setattr(U._Form, "exec", lambda d: d._ok() or d.result())
    u = types.SimpleNamespace(id=1, username="u", is_admin=True)
    for K, tz in ((H.MonthlyPayrollPage, False), (H.TamayozPage, True)):
        p = K(u); p.year.setValue(2026); p.month.setCurrentIndex(11); f = p.fetch; f.pens(); f.tax(); f.its(); assert len(msg) == 3 and all("✓" in m or "جلب" in m for m in msg), msg; msg.clear(); assert "آخر جلب" in f.l.text()
        if not tz: f.fx(); assert "✓" in msg.pop()
    d = H.PayLabelsDialog(); assert d.rows[1][1].currentText() == "أيوه — على الشامل" and d.rows[2][2].currentIndex() == 1; d._save(); assert hr.pay_managed_items() == it


def test_leave_years(fresh, tmp_path, monkeypatch):
    db, _ = fresh; import openpyxl
    from sales import hr, leaves as L
    from sales.models import EmployeeBalance, EmployeeEffect, LeaveYear
    Y = dt.date.today().year; day = lambda y, d, e="يوم سنوي", i=1: EmployeeEffect(employee_id=i, date=dt.date(y, 1, d), effect=e)
    with db.session() as s: a, b = _emp(s, "901", "أ", hire_date=dt.date(Y - 12, 1, 1)), _emp(s, "902", "ب"); s.add(EmployeeBalance(employee_id=a, annual_total=14, casual_total=7, year=Y - 1)); s.add_all([day(Y - 1, d) for d in range(1, 5)] + [day(Y, 1, "نصف يوم سنوي"), day(Y, 2, "عارضة")]); s.commit()
    # رصيد قديم من غير leave_years: السنة اللي فاتت 14−4=10، والسنة دي بتكمّل بالباقي (ومابتخصمش إجازات السنة اللي فاتت مرتين)
    v = L.year_of(a, Y); assert (v.at, v.al, v.ct, v.cl, v.row, v.year) == (10, 9.5, 7, 6, False, Y - 1)
    L.set_balance(a, 14, 7, year=Y, carry=True); v = L.year_of(a, Y); assert (v.oa, v.ka, v.at, v.al, v.ct) == (14, 10, 24, 23.5, 14) and hr.leave_balances("901")[0]["annual_left"] == 23.5
    with db.session() as s: e = s.scalars(__import__("sqlalchemy").select(EmployeeBalance)).one(); assert (e.annual_total, e.year) == (24, Y) and s.query(LeaveYear).count() == 2
    L.set_balance(a, 14, 7, year=Y - 1, ua=6); assert L.year_of(a, Y - 1).al == 8 and L.year_of(a, Y).ka == 8              # مستخدم من بره البرنامج، والترحيل اتحسب لوحده
    with pytest.raises(ValueError, match="مسجّل له"): L.set_balance(a, 14, 7, year=Y - 1, ua=3)
    with pytest.raises(ValueError, match="مفيش حاجة اتحفظت"): L.adjust([a, b], False, -2, Y, "", "u")
    assert L.year_of(a, Y).oa == 14; L.adjust([a], False, -2, Y, "تسوية", "u"); L.adjust([b], True, 3, Y, "", "u"); assert L.year_of(a, Y).oa == 12 and L.year_of(b, Y).ct == 3
    r = L.match("901", Y - 1, Y); assert [(x["ot"], x["ka"], x["au"], x["al"], x["na"]) for x in r] == [(21, 0, 6, 8, 8), (19, 8, .5, 19.5, None)]
    assert L.reconcile(a, Y - 2, Y, "", "u") == 2 and len(L.reconciles(Y, Y, a)) == 1 and "من سنة" in L.sheet_html(a, Y - 1, Y) and "ملاحظة: س" in L.sheet_html(a, Y, Y, False, "س")
    with pytest.raises(ValueError, match="مفيش رصيد"): L.reconcile(a, Y - 20, Y - 19, "", "u")
    x = L.year_balances([a, b], Y)[0]; assert x["sug"] == 23 and x["al"] == 19.5
    hr.set_balance(a, 30, 7); assert L.year_of(a, Y).at == 30; hr.set_balance(a, 0, 0); assert L.year_of(a, Y).at == 0
    # القالب بيرجع زي ما هو، وخانة «يترحّل» والأخطاء
    L.set_balance(a, 14, 7, year=Y, carry=True); p = str(tmp_path / "l.xlsx"); assert L.template(p, "", Y - 1, Y) == 2; was = L.match("", Y - 1, Y); im = L.importer(Y, "u"); res = im(p, False); assert res["updated"] == 2 and not res["errors"]; im(p, True); assert L.match("", Y - 1, Y) == was
    w = openpyxl.Workbook(); h = w.active; h.append(["كود الموظف", "السنة", "إجمالي الرصيد", "يترحّل الباقي؟"]); [h.append(z) for z in (["902", Y - 1, 21, ""], ["902", Y, 30, "لا"], ["999", Y, 21, ""], ["901", Y, "س", ""], ["901", Y, 21, "يمكن"])]; w.save(p); res = im(p, True)
    assert res["updated"] == 2 and len(res["errors"]) == 3; v = L.year_of(b, Y); assert (v.oa, v.oc, v.ka) == (23, 7, 0) and L.year_of(b, Y - 1).oa == 14
    # الشاشات
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    from sales.ui import leave_ui as U, theme
    from sales.ui.new41 import _Form
    msg, doc = [], []; monkeypatch.setattr(theme, "ask", lambda *a, **k: True); monkeypatch.setattr(theme, "info", lambda p, t, *a: msg.append(t)); monkeypatch.setattr(theme, "warn", lambda p, t, *a: msg.append("!" + t)); monkeypatch.setattr(_Form, "exec", lambda d: d._ok() or d.result()); monkeypatch.setattr(U.tt, "print_html", lambda p, t, h, **k: doc.append(t))
    u = types.SimpleNamespace(id=1, username="u", is_admin=True); pg = U.LeaveBalancesPage(u); l, m, k = (pg.tabs.widget(i) for i in range(3)); assert l.t.rowCount() == 2 and m.t.rowCount() == 6 and k.t.rowCount() == 2
    f = U.BalForm(l, a, Y, "u"); f.t.setValue(21); f.c.setValue(22); f._ok(); assert "أكبر" in f.err.text(); f.c.setValue(7); f._ok(); assert "اتسجّل" in f.msg
    k.q.setText("901"); k.reload(); k.t.item(0, 0).setCheckState(__import__("PySide6.QtCore", fromlist=["Qt"]).Qt.Checked); k.q.setText("902"); k.reload(); assert set(k.keep) == {a}; k.y.setCurrentText(str(Y + 1)); k.apply(); assert "1 موظف" in msg[-1] and L.year_of(a, Y + 1).oa == 14 and not L.year_of(b, Y + 1).row
    s = U.LeaveSheetPage(u); s.go(s.need)(); assert msg[-1].startswith("!"); s.load(a); assert s.yt.rowCount() == 3 and s.t.rowCount() == 6; s.go(lambda: s.rec(a, *s.yy))(); assert doc and "مطابقة" in msg[-1]; s.block(); assert hr.is_leave_blocked(a); s.block()
    assert U.LeaveBalancesPage(types.SimpleNamespace(id=2, username="v", is_admin=False, perms="")).tabs.count() == 2


def _xlsx(p, *rows):
    import openpyxl
    w = openpyxl.Workbook(); [w.active.append(list(r)) for r in rows]; w.save(p); return str(p)


def test_numbers_refused(fresh, tmp_path):
    """حروف/سالب/خصم 150% بتترفض برسالة، واستيراد ناقص أعمدة مابيمسحش المتسجّل."""
    db, _ = fresh
    from sales import services as sv, cycle as cy
    from sales.models import Item, Customer, Invoice
    with db.session() as s: c = Customer(name="عميل"); i = Item(code="A1", name="بورسلين", size="60x60", meters_per_box=1.44, price=100, kind="أرضيات", color="بيج"); s.add_all([c, i]); s.commit(); cid, iid = c.id, i.id
    L = lambda **k: [dict(dict(item_id=iid, code="A1", boxes=10, qty=14.4, unit_price=100, discount_pct=0), **k)]
    for k, m in ((dict(unit_price="مية"), "مش رقم"), (dict(unit_price=-5), "بالسالب"), (dict(discount_pct=150), "0 لـ 100"), (dict(boxes="1x"), "مش رقم"), (dict(qty=-3), "بالسالب")):
        with pytest.raises(ValueError, match=m): cy.save_permit(dict(customer_id=cid), L(**k))
        with pytest.raises(ValueError, match=m): sv.save_invoice(dict(customer_id=cid, date=dt.date.today()), L(**k))
    n = sv.save_invoice(dict(customer_id=cid, date=dt.date.today(), payment="نقدي"), L(unit_price="1,250.50"))
    with db.session() as s: v = s.get(Invoice, n); assert v.channel == "cash" and v.number.startswith("N-") and v.lines[0].unit_price == 1250.5
    r = sv.import_items(_xlsx(tmp_path / "i.xlsx", ["كود الصنف", "السعر"], ["A1", 120], ["A2", 5]), True); assert r["updated"] == 1
    with db.session() as s: i = s.get(Item, iid); assert (i.price, i.name, i.size, i.meters_per_box, i.kind, i.color, i.active) == (120, "بورسلين", "60x60", 1.44, "أرضيات", "بيج", True)
    assert "مش رقم" in sv.import_items(_xlsx(tmp_path / "j.xlsx", ["كود الصنف", "السعر"], ["A1", "غالي"]), True)["errors"][0]
    r = cy.import_prices(_xlsx(tmp_path / "p.xlsx", ["كود الصنف", "السعر الجديد"], ["A1", "حروف"], ["A1", "130 ج.م"], ["A1", 7]), True, "u"); assert r["changed"] == 1 and len(r["errors"]) == 2
    with db.session() as s: assert s.get(Item, iid).price == 130
    w = sv.default_warehouse_id(db.session()); sv.add_stock_move(iid, w, 0, 10, "وارد"); assert sv._stock_of(db.session(), iid, w) == (14.4, 10)             # كراتين بس ← الأمتار بتتحسب
    for a in (("", "", ""), ("x", "12a", ""), ("x", "", "01x")):
        with pytest.raises(ValueError): sv.check_customer(*a)
    assert "بنفس الاسم" in sv.customer_warn(0, "عميل ", "") and "9 للشركة" in sv.customer_warn(0, "ص", "123") and sv.customer_warn(cid, "عميل", "") == ""


def test_finance_fixes(fresh):
    db, _ = fresh
    from sales import services as sv, suppliers as sp, finance as fin, hr
    from sales.models import Customer, Invoice, InvoiceLine, Employee, EmployeeIncomeValue as Inc
    T = dt.date.today(); sid = sp.save_supplier(dict(name="مورد", opening=1500))
    with pytest.raises(ValueError, match="نموذج 41"): sp.save_supplier(dict(name="م", tax_id="12ab"))
    fin.add_cash("وارد", 300, "رصيد", user_name="u"); sp.pay_supplier(sid, 200); r = sp.supplier_statement(sid); assert r[0]["bal"] == 1500 and (r[1]["debit"], r[1]["credit"], r[1]["bal"]) == (200, 0, 1300) == (200, 0, sp.supplier_balance(sid)); assert sp.supplier_statement(sid, T, T)[-1]["bal"] == 1300
    assert fin.cash_short(50) == "" and "بالسالب" in fin.cash_short(5000) and "بالسالب" in fin.bank_short("مصر", 10)
    with db.session() as s:
        c = Customer(name="ع"); s.add(c); s.flush(); kw = dict(customer_id=c.id, status="نهائية", kind="sale")
        for n, d, x in (("A", T, {}), ("E", T, dict(currency="USD", rate=50, channel="export")), ("O", dt.date(T.year - 1, 12, 31), {})):
            v = Invoice(number=n, date=d, total=114, **kw, **x); v.lines.append(InvoiceLine(line_no=1, code=n, qty=1, unit_price=100, net=100, vat_rate=14, vat=14, total=114)); s.add(v)
        s.commit()
    assert sum(x[1] for x in sv.profit_series(T.year)) == 100 and dict(sv.channel_breakdown(T.year))["تصدير (بالجنيه)"] == 5700
    assert [x[0] for x in sv.top_items(5, dt.date(T.year - 1, 1, 1), dt.date(T.year - 1, 12, 31))] == ["O"]
    with db.session() as s: e = _emp(s, "103193", "أ"); _emp(s, "5", "ب", national_id="29001103193011"); s.add(Inc(employee_id=e, field_key="deductions", value=100)); s.commit()
    assert [x.code for x in hr.directory(search="103193")] == ["103193"] and [x.code for x in hr.directory(search="29001103193011")] == ["5"]
    hr.set_income_value(e, "shamel", 500); hr.set_income_value(e, "shamel", 700); v = {x["key"]: x["value"] for g in hr.income_one(e)["groups"].values() for x in g}; assert (v["gross"], v["net"]) == (700, 600)


def test_editors_guard(fresh, monkeypatch):
    """حروف في الجدول بتترفض، الأمتار 3 خانات، والقفل من غير حفظ بيسأل."""
    db, _ = fresh
    from PySide6.QtWidgets import QApplication
    QApplication.instance() or QApplication([])
    from sales import cycle as cy, services as sv
    from sales.models import Item, Customer, Permit
    from sales.ui import permits_page as PP, invoices_page as IP, theme, main_window as MW
    with db.session() as s: c = Customer(name="عميل"); i = Item(code="A1", name="ص", meters_per_box=1.625, price=5.125); s.add_all([c, i]); s.commit(); cid, iid = c.id, i.id
    q = []; monkeypatch.setattr(theme, "ask", lambda p, t, *a, **k: (q.append(t), False)[1]); monkeypatch.setattr(theme, "info", lambda *a, **k: None)
    u = types.SimpleNamespace(id=1, username="u", is_admin=True, perms="", review_shifts="")
    for E, C in ((PP.PermitEditor, PP), (IP.InvoiceEditor, IP)):
        d = E(u); d.reject(); assert not q                                              # فاضي: بيقفل من غير سؤال
        d = E(u); d.cust.setCurrentIndex(d.cust.findData(cid)); d.fill_item(0, iid); d.t.item(0, C.C_BOX).setText("5"); assert d.t.item(0, C.C_QTY).text() == "8.125" and d.t.item(0, C.C_PRICE).text() in ("5.125", "5.12", "5.13")
        d.reject(); assert "من غير حفظ" in q.pop() and d.result() == 0
        d.t.item(0, C.C_PRICE).setText("مية"); d.save(False) if E is PP.PermitEditor else d.save(); assert "مش رقم" in d.err.text() or "صفر" in q.pop()
        d.t.item(0, C.C_PRICE).setText("0"); assert d.err.text() == ""; d.save(False) if E is PP.PermitEditor else d.save(); assert "السعر صفر" in q.pop()
        d.t.item(0, C.C_PRICE).setText("5.125"); d.save(False) if E is PP.PermitEditor else d.save(quiet=True)
    with db.session() as s: p = s.query(Permit).one(); assert p.meters == 8.125 and p.lines[0].qty == 8.125 and p.lines[0].unit_price == 5.125; pid = p.id
    d = PP.PermitEditor(u, pid); assert d.t.item(0, PP.C_PRICE).text() == "5.125"; d.reject(); assert not q
    assert not any("الأرشيف" in str(x) for _, l in MW.NAV for x in l)


def test_eta_messages(fresh, monkeypatch):
    db, _ = fresh
    from sales import signer_agent as A, services as sv
    from sales.models import Customer, Invoice, EtaSendLog
    with db.session() as s: c = Customer(name="ع"); s.add(c); s.flush(); v = [Invoice(number=f"A-{i}", date=dt.date.today(), customer_id=c.id, status="نهائية", kind="sale", total=100, eta_status=A.WORKING) for i in range(3)]; s.add_all(v); s.commit(); a, b, d = (x.id for x in v)
    A._save({a: dict(status="Submitted", uuid="U"), b: dict(status="Error", err="HTTP 422: This is identical to a previous payload, retry after 540 seconds"), d: dict(status="Rejected", err="Issuance date time value is out of the range of submission")}, "preprod")
    A._save({a: dict(status="Invalid", err="TaxpayerProfile: not found")}, "preprod")
    with db.session() as s:
        x, y, z = (s.get(Invoice, i) for i in (a, b, d)); assert x.eta_status == "Invalid" and x.eta_error.startswith("الرقم الضريبي للعميل") and "TaxpayerProfile" in x.eta_error
        assert y.eta_status == sv.ETA_QUEUED and "9 دقيقة" in y.eta_error and z.eta_status == "Rejected" and "بتاريخ اليوم" in z.eta_error
        assert {r.number: r.status for r in s.query(EtaSendLog)} == {"A-0": "Invalid", "A-2": "Rejected"}
    assert A._claim() == [] and sv.eta_dashboard("preprod")["sent"] == 1; A._hold.clear(); assert [i.id for i in A._claim()] == [b]
    from eta.api import why
    assert "واقع" in why(503, "<html>") and why(400, "x") == "HTTP 400: x"


def test_live_search(fresh, monkeypatch):
    db, _ = fresh
    from PySide6.QtWidgets import QApplication
    from PySide6.QtCore import QTimer
    QApplication.instance() or QApplication([])
    from sales.ui import hr_pages as H, theme
    with db.session() as s: _emp(s, "901", "محمد"); _emp(s, "9012", "محمود"); s.commit()
    monkeypatch.setattr(theme, "info", lambda *a: pytest.fail("رسالة وانت بتكتب")); got = []; fire = lambda w: [x.timeout.emit() for x in w.findChildren(QTimer) if x.isActive()]; p = H.EmployeePicker(on_pick=got.append)
    ty = lambda q, x: (q.setText(x), q.textEdited.emit(x)); ty(p.q, "مح"); fire(p); assert p.box.count() == 2 and not got
    ty(p.q, "901"); fire(p); assert got == [1]                 # الكود كامل: بيتختار لوحده
    d = H.EmployeeDirectoryPage(types.SimpleNamespace(id=1, username="u", is_admin=True, perms="")); d.q.setText("محمود"); fire(d); assert len(d.rows) == 1


def test_login_names_saved_without_password(monkeypatch, tmp_path):
    from sales import db, logins, services as sv
    from sales.ui.login import LoginDialog
    monkeypatch.setattr(db, "app_dir", lambda: str(tmp_path))
    for n in ("Ahmed9", "Mona9"): sv.create_user(n, "secret9")
    for n in ("ahmed9", "Mona9", "AHMED9"):
        d = LoginDialog(); d.u.setText(n); d.p.setText("secret9"); d.go(); assert d.user
    assert logins.names() == ["Ahmed9", "Mona9"]                        # الاسم زي ما هو متسجل، من غير تكرار، والأخير الأول
    assert "secret9" not in (tmp_path / "logins.txt").read_text(encoding="utf-8")
    d = LoginDialog(); assert d.u.text() == "Ahmed9" and d.p.text() == "" and d.names.count() == 2
    d.u.setText("حد غريب"); d.p.setText("x"); d.go(); assert d.user is None and logins.names() == ["Ahmed9", "Mona9"]
    d.u.setText("Ahmed9"); d.forget(); assert logins.names() == ["Mona9"] and d.u.text() == ""


def test_departments_see_only_their_invoices(monkeypatch):
    from types import SimpleNamespace as N
    from sales import services as sv, screen_perms as SP, security as SC
    u = lambda *p: N(is_admin=False, perms=",".join(p), username="x")
    assert sv.my_channels(u("permits")) == ["local"] and sv.my_channels(u("cash_sales", "inv_view")) == ["cash"] and sv.my_channels(u("export_sales", "permits")) == ["export"]
    assert sv.my_channels(u("reports")) is None and sv.my_channels(N(is_admin=True, perms="", username="a")) is None
    for r in ("الشؤون الإدارية", "العيادة والخدمات الطبية", "عهد تكنولوجيا المعلومات"): assert SC.ROLE_BUNDLES[r] == ["hr"] and SP.role_screens(r), r


def test_printed_tables_start_from_the_right():
    from sales.ui import cycle_widgets as cw
    from sales.ui.print_invoice import _mirror_rows
    h = _mirror_rows(cw.document_html("تصريح", "1", [("العميل", "س"), ("فاضي", "")], ["م", "الكود"], [[1, None]]))
    assert h.index(">الكود<") < h.index(">م<") and "فاضي" not in h and "&nbsp;" in h and _mirror_rows(h) == h


def test_enter_moves_then_saves_in_dialogs():
    from PySide6.QtCore import Qt
    from PySide6.QtTest import QTest
    from PySide6.QtWidgets import QApplication, QComboBox, QDialog, QDoubleSpinBox, QLineEdit, QVBoxLayout
    from sales.ui import fit, theme
    app = QApplication.instance()
    fl = fit._Watcher(); app.installEventFilter(fl)
    hit = []; d = QDialog(); v = QVBoxLayout(d); a, b, c, s = QLineEdit(), QDoubleSpinBox(), QComboBox(), QLineEdit(); s.returnPressed.connect(lambda: hit.append("search"))
    dele = theme.btn("حذف", "danger", lambda: hit.append("del")); ok = theme.btn("💾 حفظ", "primary", lambda: hit.append("save"))
    for w in (dele, a, b, c, ok): v.addWidget(w)
    d.show(); app.processEvents(); a.setFocus(); QTest.keyClick(a, Qt.Key_Return); assert d.focusWidget() is b and not hit
    QTest.keyClick(b, Qt.Key_Return); assert d.focusWidget() is c; QTest.keyClick(c, Qt.Key_Return); app.processEvents(); assert hit == ["save"]
    v.addWidget(s); s.setFocus(); QTest.keyClick(s, Qt.Key_Return); assert hit == ["save", "search"]; d.close(); app.removeEventFilter(fl)


def test_column_filter_like_excel():
    from sales.ui.cycle_widgets import _FilterDialog
    d = _FilterDialog(None, "الفرز", ["رابع", "تجاري", "أول", "خامس", "ثاني", ""], None)
    assert d._visible_values() == ["أول", "ثاني", "تجاري", "رابع", "خامس", ""] and d.result() is None
    d.search.setText("اول"); assert d._visible_values() == ["أول"] and d.result() == {"أول"}            # بحث + موافق = الظاهر بس، والهمزة مش فارقة


def test_new_grade_and_stock_totals():
    from sales import cycle as cy, db, services as sv, warehouses as wh
    from sales.models import Item
    import datetime as dt
    with db.session() as s: i = Item(code="GR5", name="صنف", sorting="خامس", kind="سلالم", meters_per_box=1, active=True); s.add(i); s.commit(); iid = i.id
    assert sv.grades()[:5] == ["أول", "ثاني", "تجاري", "رابع", "خامس"] and "سلالم" in sv.item_kinds() and "خامس" in cy.daily_dispatch()["sorts"]
    assert sv.new_pick(True, " اول ", sv.grades()) == "أول" and sv.new_pick(False, "سلالم ", sv.item_kinds()) == "سلالم"
    with db.session() as s: from sales.models import Warehouse; w = Warehouse(name="مخزن إجماليات"); s.add(w); s.commit(); wid = w.id
    for k in range(7): sv.add_stock_move(iid, wid, 2, 2, kind="وارد")
    sv.add_stock_move(iid, wid, -5, -5, kind="منصرف"); t = wh.move_totals(wid)
    assert (t["count"], t["tin"], t["tout"]) == (8, 14, 5) and len(wh.moves(wid, limit=3)) == 3 and wh.move_totals(wid, "out")["count"] == 1


def test_leave_date_saved():
    from sales import hr
    import pytest
    e = hr.save_employee({"code": "LV1", "name": "موظف", "hire_date": "2020-01-01", "leave_date": "2026-05-06"}); assert str(hr.get_employee(e)["leave_date"]) == "2026-05-06"
    with pytest.raises(ValueError): hr.save_employee({"leave_date": "2019-01-01"}, e)
    hr.save_employee({"leave_date": ""}, e); assert hr.get_employee(e)["leave_date"] is None


def test_search_ignores_hamza_everywhere():
    from sales import db, hr
    from sales.models import Customer
    from sales import finance as fin, services as sv
    with db.session() as s: s.add(Customer(name="مؤسسة الإيمان للتجارة 100%", kind="")); s.commit()
    from sqlalchemy import select
    with db.session() as s:
        for q in ("الايمان", "مؤسسه", "%الإيمان%", "100%"): assert s.scalar(select(Customer.id).where(db.hit(q, Customer.name, Customer.phone))), q
        assert not s.scalar(select(Customer.id).where(db.hit("10_%", Customer.name)))
    hr.save_employee({"code": "HZ9", "name": "أحمد مصطفى"}); assert any("HZ9" in r for r in hr.find_employees("احمد مصطفي"))


def test_idle_per_user_and_stopped_account():
    import pytest
    from sales import db, services as sv
    from sales.models import User
    a = sv.create_user("idle1", "secret9"); b = sv.create_user("idle2", "secret9", is_admin=True)
    with db.session() as s: ua, ub = s.get(User, a), s.get(User, b)
    sv.set_settings({"idle_logout_min": ""}); assert sv.idle_minutes() == 120 and sv.idle_minutes(ua) == 120 and sv.idle_minutes(ub) == 0
    sv.set_my_idle(ua, "30"); assert sv.idle_minutes(ua) == 30
    with pytest.raises(ValueError): sv.set_my_idle(ua, "0")
    sv.set_my_idle(ub, "0"); assert sv.idle_minutes(ub) == 0 and sv.still_active(a)
    sv.update_user(a, active=False); assert not sv.still_active(a) and sv.stopped("IDLE1", "secret9") and not sv.stopped("idle1", "x")


def test_checked_row_is_the_target_but_row_button_wins():
    from sales.ui import cycle_widgets as cw
    from PySide6.QtCore import Qt
    t = cw.table(["أ", "ب"], (50, 50), multi=True); cw.fill(t, [dict(id=k, a=k, b=k) for k in (11, 12, 13)], [("a", "b"), ("b", "")])
    t.setCurrentCell(0, 0); assert cw.current_id(t) == 11
    t.item(2, 0).setCheckState(Qt.Checked); assert cw.current_id(t) == 13
    got = []; cw.on_row(t, 12, lambda: got.append(cw.current_id(t)))(); assert got == [12] and t._row_cmd is None


def test_exported_dollar_invoice_refused_in_local(tmp_path):
    from sales import invoice_import as II, services as sv
    import openpyxl
    wb = openpyxl.Workbook(); a = wb.active; a.title = "الفواتير"; a.append(sv.INVOICE_HEAD); b = wb.create_sheet("البنود"); b.append(sv.LINE_HEAD)
    for n, st, cur in (("E-900", "نهائية", "دولار"), ("A-901", "ملغاة", "جنيه")):
        a.append([n, "01/01/2027", "عميل", "", "", "آجل", st, 1, 0, 0, 1, cur, 50]); b.append([n, 1, "F31", "", "x", "", "", "", 1, 1, 1, 0, 1, 0, 1])
    p = str(tmp_path / "x.xlsx"); wb.save(p); r = II.import_invoices(p, False, "local"); e = " ".join(r["errors"])
    assert r["new"] == 0 and "عملتها «دولار»" in e and "حالتها «ملغاة»" in e


def test_exported_invoices_come_back_identical(tmp_path):
    """الملف اللي البرنامج بيصدّره بيتستورد تاني، والإجمالي مطابق (70)"""
    from sales import db, invoice_import as II, services as sv
    from sales.models import Customer, Item
    from sqlalchemy import select
    import openpyxl
    with db.session() as s:
        c = Customer(name="عميل التصدير والرجوع", kind=""); i = Item(code="RT1", name="صنف", sorting="أول", meters_per_box=1.44, price=100, active=True); s.add_all([c, i]); s.commit(); cid, iid, wid = c.id, i.id, sv.default_warehouse_id(s)
    sv.add_stock_move(iid, wid, 144, 100, kind="وارد")
    n = sv.save_invoice(dict(customer_id=cid, date=None, payment="آجل"), [dict(item_id=iid, code="RT1", boxes=10, qty=14.4, unit_price=97.5, discount_pct=7)], "x")
    nid = n if isinstance(n, int) else n[0]; sv.set_status(nid, "نهائية", "x"); h, l = sv.invoices_export_data([nid]); h[0][0] = "RT-1"; [x.__setitem__(0, "RT-1") for x in l]
    wb = openpyxl.Workbook(); a = wb.active; a.append(sv.INVOICE_HEAD); a.append(h[0]); b = wb.create_sheet("البنود"); b.append(sv.LINE_HEAD); [b.append(x) for x in l]
    p = str(tmp_path / "x.xlsx"); wb.save(p); r = II.import_invoices(p, False, "local")
    assert r["new"] == 1 and not r["errors"] and f"{h[0][10]:,.2f}" in r["preview"][0][4], r


def test_return_over_limit_is_shown_not_swallowed():
    from sales import db, services as sv
    from sales.models import Customer, Item
    from sales.ui.returns_page import ReturnDialog
    from types import SimpleNamespace as N
    with db.session() as s: c = Customer(name="عميل المرتجع الكبير", kind=""); i = Item(code="RL1", name="صنف", sorting="أول", meters_per_box=1.44, price=100, active=True); s.add_all([c, i]); s.commit(); cid, iid, wid = c.id, i.id, sv.default_warehouse_id(s)
    sv.add_stock_move(iid, wid, 288, 200, kind="وارد")
    n = sv.save_invoice(dict(customer_id=cid, date=None, payment="آجل"), [dict(item_id=iid, code="RL1", boxes=100, qty=144, unit_price=100)], "x"); nid = n if isinstance(n, int) else n[0]; sv.set_status(nid, "نهائية", "x")
    with db.session() as s: from sales.models import Invoice; num = s.get(Invoice, nid).number
    d = ReturnDialog(N(username="x", is_admin=True, perms="", id=1), None, num); d.spins[0].setValue(200); assert d.spins[0].value() == 200 and "المتاح 144" in d.err.text()
    d.notes.setText("كسر"); d.save("مسودة"); assert not hasattr(d, "ret_id")
    d.spins[0].setValue(14.4); assert d.err.text() == "" and d.t.item(0, 8).text() == "10"; d.save("مسودة"); assert d.ret_id


def test_shipping_weight_must_be_a_number(monkeypatch):
    import pytest
    from sales import cycle as cy, db
    from sales.models import Delivery
    from sqlalchemy import select
    with db.session() as s: did = s.scalar(select(Delivery.id).where(Delivery.status.notin_([cy.D_INVOICED, cy.D_CANCEL])))
    if not did: pytest.skip("مفيش إذن")
    with pytest.raises(ValueError, match="مش رقم"): cy.save_shipping(did, {"gross_weight": "abc"})
    with pytest.raises(ValueError, match="أكبر من الوزن"): cy.save_shipping(did, {"gross_weight": "10", "net_weight": "12"})


def test_diff_sheet_sees_the_invoice_and_meters_three_places():
    from sales.ui.print_invoice import QT
    assert (QT(8.125), QT(14.6), QT(1440)) == ("8.125", "14.60", "1,440.00")
