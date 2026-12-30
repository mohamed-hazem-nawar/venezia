# -*- coding: utf-8 -*-
"""الويب: الاستحقاقات/التسكين/الورديات/الدليل — كل تاب بيفتح، والأرقام = sales/hr.py، والحذف الجماعي مايتنفذش غير بعد معاينة مطابقة."""
import os, subprocess, sys
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CODE = '''
import os, sys, datetime as dt, tempfile; sys.path[:0] = [r"%(r)s/web", r"%(r)s"]
os.environ["VENEZIA_DB"] = "sqlite:///" + sys.argv[1]
import app as A
from sales import db, hr, security
from sales.models import User, Employee, EmployeeSalary
A._ensure_db(); A.app.config["PROPAGATE_EXCEPTIONS"] = True
with db.session() as s:
    b = User(username="b", full_name="b", is_admin=True, perms="", pw_hash=security.hash_password("1"), active=True)
    l = User(username="l", full_name="l", is_admin=False, perms="hr,settings", screen_perms="ورديات الموظفين|الاستحقاقات|@أزرار", pw_hash=security.hash_password("1"), active=True); s.add_all([b, l])
    for i in range(620):
        e = Employee(code=str(1000 + i), name=f"موظف {i}", factory="ف1" if i %% 2 else "ف2", form_emp=f"ق{i %% 5}", status="active"); s.add(e); s.flush(); s.add(EmployeeSalary(employee_id=e.id, shamel=1000, adaa=10))
    s.commit(); B, L = b.id, l.id; E = s.query(Employee).filter_by(code="1600").one().id
def cl(u):
    c = A.app.test_client()
    with c.session_transaction() as z: z["uid"] = u
    return c
c, l = cl(B), cl(L); H = {"X-Fin": "1"}
def P(c, k, a, **j): return c.post(f"/fin/{k}/{a}", json=j, headers=H).get_json()
def G(u, c=c): r = c.get(u); assert r.status_code == 200, (u, r.status_code); return r.get_data(as_text=True)
for t in "sal permits income tax rcpt gov bank hours".split(): G("/p/hr_entitlements?tab=" + t)
for t in "days imp del night".split(): G("/p/hr_shifts?tab=" + t)
G("/p/hr_tasqeen"); assert "626,200.00" in G("/p/hr_entitlements")                     # كل الـ 620 موظف، مش أول 500
assert "موظف 600" in G("/p/hr_directory?q=1600") and "موظف 600" in G(f"/p/hr_directory?emp={E}")
assert "للمدير فقط" in l.get("/p/hr_entitlements").get_data(as_text=True) and not P(l, "hr_entitlements", "taxall")["ok"] and l.get(f"/hr-doc/payslip?id={E}").status_code == 302
assert P(c, "hr_entitlements", "cell", rid=E, col="shamel", v="9,000")["v"] == "9,000.00" and not P(c, "hr_entitlements", "cell", rid=E, col="code", v="1")["ok"]
for u in (f"payslip?id={E}", f"gov?id={E}&dest=<x>", "bank?amount=5"): h = G("/hr-doc/" + u); assert "<x>" not in h
S = "الوردية الثالثة"; q = dict(tab="del", d1="2026-01-01", d2="2026-01-02", sh=S)
assert P(c, "hr_shifts", "assign", scp="factory", factory="ف1", d1="2026-01-01", d2="2026-01-02", shift=S)["ok"]
m = hr.shifts_matching(dt.date(2026, 1, 1), dt.date(2026, 1, 2), S, limit=10); assert m["total"] == 620 and len(m["rows"]) == 10
assert not P(l, "hr_shifts", "kill", ok="تأكيد الحذف", n="620", qs=q)["ok"] and not P(c, "hr_shifts", "kill", ok="تأكيد الحذف", n="5", qs=q)["ok"]
assert P(c, "hr_shifts", "kill", ok="تأكيد الحذف", n="620", qs=q)["ok"] and hr.shift_stats()["total"] == 0
import openpyxl, ent_web
wb = openpyxl.Workbook(); w = wb.active; w.append(["كود الموظف"] + [str(i) for i in range(1, 32)]); w.append(["1600", "1", "3", "ر"] + [""] * 28); p = os.path.join(tempfile.mkdtemp(), "m.xlsx"); wb.save(p)
assert ent_web._shimp(p, dict(mode="replace", fmt="auto", y="2026", mo="2"), None) == 3 and hr.shift_stats()["latest"] == dt.date(2026, 2, 3)
r = c.get("/hr-doc/tasqeen"); import io; assert len(openpyxl.load_workbook(io.BytesIO(r.data)).sheetnames) == 10
print("OK")
'''


def test_ent_web(tmp_path):
    env = {**os.environ, "HOME": str(tmp_path), "PYTHONIOENCODING": "utf-8"}
    r = subprocess.run([sys.executable, "-c", CODE % dict(r=ROOT), str(tmp_path / "t.db")], capture_output=True, text=True, encoding="utf-8", cwd=str(tmp_path), env=env)
    assert r.returncode == 0 and "OK" in r.stdout, (r.stdout + r.stderr)[-3000:]
