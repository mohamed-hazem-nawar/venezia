"""الخروج: يتسجل في سجل الحركات، والجهاز اللي اتساب بيخرج لوحده (نفس إعداد idle_logout_min)."""
import os, sys, time
import pytest

sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "web"))


@pytest.fixture()
def client(tmp_path, monkeypatch):
    monkeypatch.setenv("VENEZIA_SECRET", "x" * 40)
    from sales import db, services as sv
    url = f"sqlite:///{tmp_path / 't.db'}"
    monkeypatch.setenv("VENEZIA_DB", url)
    import app as web
    db.init(url); web._DB_READY = True
    sv.create_user("boss", "1234", full_name="b", is_admin=True)
    c = web.app.test_client()
    yield c, web, sv
    web._DB_READY = False


def acts():
    from sales import audit
    return [(r["action"], r["username"]) if "username" in r else r for r in audit.rows()]


def login(c, pw="1234"):
    return c.post("/login", data={"username": "boss", "password": pw})


def test_login_logout_audited(client):
    c, web, sv = client
    login(c, "zz"); login(c); assert c.get("/alive").status_code == 204
    c.get("/logout"); assert c.get("/alive").status_code == 401
    t = str(acts())
    assert "محاولة دخول غلط" in t and "تسجيل دخول" in t and "تسجيل خروج" in t


def test_idle(client):
    c, web, sv = client
    login(c)
    with c.session_transaction() as s: uid = s["uid"]
    def back(m):
        with c.session_transaction() as s: s["last"] = time.time() - m * 60
    back(500); assert "logout" not in (c.get("/").headers.get("Location") or "")          # المدير مايقفلش إلا لو اختار مدة
    sv.set_settings({f"idle_user_{uid}": "60"})
    back(55); assert "logout" not in (c.get("/").headers.get("Location") or "")
    back(65); assert "logout" in c.get("/").headers["Location"]
    back(65); sv.set_settings({f"idle_user_{uid}": "0"}); assert "logout" not in (c.get("/").headers.get("Location") or "")
