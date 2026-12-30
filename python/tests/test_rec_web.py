# -*- coding: utf-8 -*-
"""الويب: صلاحية كل شاشة + معاينة/تعديل/مسح — المستخدم المحدود مايقدرش يعدّي القفل حتى لو بعت الطلب بنفسه."""
import os, subprocess, sys, textwrap
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CODE = '''
import os, sys; sys.path[:0] = [r"%(r)s/web", r"%(r)s"]
os.environ["VENEZIA_DB"] = "sqlite:///" + sys.argv[1]
import app as A
from sales import db, records as R, trash, services as sv, security
from sales.models import User, ClinicVisit, Employee
import datetime as dt
app = A.app; A._ensure_db(); app.config["WTF_CSRF_ENABLED"] = False
CL = "العيادة والخدمات الطبية"
with db.session() as s:
    def mk(n, role, perms, sp):
        u = User(username=n, full_name=n, is_admin=role == "مدير", perms=perms, screen_perms=sp, pw_hash=security.hash_password("p1"), active=True); s.add(u); return u
    mk("boss", "مدير", "", ""); mk("see", "مستخدم", "hr", "|".join([CL, R.MARK])); mk("ed", "مستخدم", "hr", "|".join([CL, R.token(CL, R.EDIT), R.MARK]))
    mk("rm", "مستخدم", "hr", "|".join([CL, R.token(CL, R.DELETE), R.MARK])); mk("none", "مستخدم", "invoices", "")
    e = Employee(code="1", name="علي"); s.add(e); s.flush()
    v = ClinicVisit(employee_id=e.id, date=dt.date(2026, 1, 2), complaint="صداع"); s.add(v); s.commit(); vid = v.id
def cl(n):
    c = app.test_client()
    with db.session() as s: uid = s.query(User).filter_by(username=n).first().id
    with c.session_transaction() as z: z["uid"] = uid
    return c
H = {"X-Fin": "1"}
def rec(c, what, **k): return c.post("/rec/" + what, json=dict(key="hr_clinic", table="clinic_visits", id=vid, **k), headers=H)
def view(c): return c.post("/rec/view", json=dict(key="hr_clinic", rid=vid, heads=[], cells=[]), headers=H)
assert view(cl("boss")).get_json()["ok"]
assert cl("none").get("/p/hr_clinic").status_code == 403 and view(cl("none")).status_code == 403
assert cl("see").get("/p/hr_clinic").status_code == 200
assert cl("see").get("/p/admin_users").status_code == 403 and cl("see").post("/p/admin_users/new", data=dict(username="x", role="مدير")).status_code == 403
assert rec(cl("see"), "save", values=dict(complaint="x")).status_code == 403 and rec(cl("see"), "remove", reason="x").status_code == 403
assert rec(cl("rm"), "save", values=dict(complaint="x")).status_code == 403
assert cl("ed").post("/rec/save", json=dict(key="hr_clinic", table="clinic_visits", id=vid, values=dict(complaint="x"))).status_code == 403      # من غير الهيدر
r = rec(cl("ed"), "save", values=dict(complaint="برد")).get_json(); assert r["ok"], r
with db.session() as s: assert s.get(ClinicVisit, vid).complaint == "برد"
assert rec(cl("ed"), "remove", reason="x").status_code == 403
r = rec(cl("rm"), "remove", reason="غلط").get_json(); assert r["ok"], r
x = trash.rows()[0]; assert x["reason"] == "غلط"; trash.restore(x["id"])
with db.session() as s: assert s.query(ClinicVisit).count() == 1
assert cl("ed").post("/rec/save", json=dict(key="hr_clinic", table="users", id=1, values=dict(role="مدير")), headers=H).status_code == 403   # جدول تاني من شاشة مسموحة
print("OK")
'''


def test_gate(tmp_path):
    code = CODE % dict(r=ROOT)
    p = subprocess.run([sys.executable, "-c", code, str(tmp_path / "g.db")], capture_output=True, text=True, timeout=120)
    assert "OK" in p.stdout, p.stderr[-1500:]
