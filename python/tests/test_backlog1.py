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
