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
