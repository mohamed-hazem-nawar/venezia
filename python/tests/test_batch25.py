# -*- coding: utf-8 -*-
"""دفعة 25: دليل الموظفين كان بيوقف البرنامج نص دقيقة — أزرار الصفوف للظاهر بس."""
import os, time

os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
from PySide6.QtWidgets import QApplication, QPushButton

from sales import db, services as sv
from sales.models import Employee


def test_directory_is_fast_and_buttons_follow_scroll(tmp_path, monkeypatch):
    app = QApplication.instance() or QApplication([]); db.init(f"sqlite:///{tmp_path}/b.db")
    with db.session() as s: s.add_all([Employee(code=str(1000 + i), name=f"موظف {i}", form_emp="إنتاج") for i in range(1000)]); s.commit()
    sv.create_user("mh", "1234", full_name="م", is_admin=True)
    from sales.ui.hr_pages import EmployeeDirectoryPage
    t0 = time.time(); p = EmployeeDirectoryPage(sv.login("mh", "1234")); p.resize(1000, 700); p.show(); app.processEvents(); p.refresh(); assert time.time() - t0 < 4
    def has(r): return p.t.cellWidget(r, 19) is not None
    assert p.t.rowCount() == 1000 and has(0) and not has(900)
    p.t.scrollToBottom(); [app.processEvents() for _ in range(5)]; assert has(999)
    got = []; monkeypatch.setattr(p, "_edit_id", got.append); next(b for b in p.t.cellWidget(999, 19).findChildren(QPushButton) if "تعديل" in b.text()).click(); assert got == [p.rows[999].id]
    for r in range(990): p.t.setRowHidden(r, True)
    p.t.scrollToTop(); [app.processEvents() for _ in range(5)]; assert has(990)
    p.q.setText("موظف 77"); p.reload(); assert 0 < p.t.rowCount() < 150 and has(0)


def test_big_action_tables(tmp_path):
    app = QApplication.instance() or QApplication([])
    from sales.ui import cycle_widgets as cw
    t = cw.table(["أ", "ب", "إجراءات"], (100, 100, 100)); t.resize(400, 300); t.show(); rows = [dict(id=i, a=i) for i in range(500)]; hit = []
    cw.fill(t, rows, [("a", ""), ("a", "")]); cw.add_actions(t, rows, lambda r: [("edit", lambda: hit.append(r["id"]))]); app.processEvents()
    assert t.cellWidget(0, 2) and not t.cellWidget(499, 2)
    t.scrollToBottom(); [app.processEvents() for _ in range(5)]; assert t.cellWidget(499, 2); t.cellDoubleClicked.emit(499, 0); assert hit == [499]
    cw.fill(t, rows[:3], [("a", ""), ("a", "")]); cw.add_actions(t, rows[:3], lambda r: [("edit", lambda: None)]); assert all(t.cellWidget(r, 2) for r in range(3))


def _hr(tmp_path, monkeypatch):
    import datetime as dt
    from sales.models import EmployeeEffect, EmployeeExit
    app = QApplication.instance() or QApplication([]); db.init(f"sqlite:///{tmp_path}/b.db")
    with db.session() as s:
        s.add_all([Employee(code=str(i), name=f"م{i}", factory="أ" if i < 4 else "ب", form_emp="إنتاج") for i in range(1, 7)]); s.commit(); ids = [e.id for e in s.query(Employee).order_by(Employee.id)]
    sv.create_user("mh", "1234", full_name="م", is_admin=True)
    from sales.ui import theme
    L = dict(ask=[], warn=[], info=[]); monkeypatch.setattr(theme, "ask", lambda p, t, *a, **k: L["ask"].append(t) or True); monkeypatch.setattr(theme, "warn", lambda p, t, *a: L["warn"].append(t)); monkeypatch.setattr(theme, "info", lambda p, t, *a, **k: L["info"].append(t))
    return ids, sv.login("mh", "1234"), L, dt.date.today()


def test_hhmm():
    import pytest
    from sales import hr
    assert [hr.hhmm(x) for x in ("9:5", "0930", "٩:٣٠", "14.30", "7", "", "4:05 PM", "12:10 am")] == ["09:05", "09:30", "09:30", "14:30", "07:00", "", "16:05", "00:10"]
    for x in ("25:00", "abc", "9:75"):
        with pytest.raises(ValueError): hr.hhmm(x)


def test_report_force_and_missions(tmp_path, monkeypatch):
    from sales import hr
    ids, u, L, T = _hr(tmp_path, monkeypatch)
    hr.set_effect(ids[0], T, "حضور"); hr.set_effect(ids[1], T, "مأمورية"); hr.save_exit(ids[1], "بنك", "10:00"); hr.save_exit(ids[5], "", "11:00", kind="إذن شخصي")
    d = hr.comprehensive(T); assert (d["total"], d["moves"], d["none"], d["missions"]) == (6, 2, 4, 2)
    d = hr.comprehensive(T, "أ"); assert (d["total"], d["missions"]) == (3, 1)          # إذن مصنع «ب» مابيتعدّش هنا
    from sales.ui.hr_pages import ComprehensiveReportPage
    p = ComprehensiveReportPage(u); assert p.k.cards[0][1].text() == "6" and "4" in p.k.cards[0][2].text()


def test_register_effects_asks_before_overwrite(tmp_path, monkeypatch):
    import datetime as dt
    from PySide6.QtCore import QDate
    from sales import hr
    from sales.ui.hr_pages import EffectsRegisterPage as P
    ids, u, L, T = _hr(tmp_path, monkeypatch); hr.set_effect(ids[0], T, "يوم سنوي")
    p = P(u); p.emp_id = ids[0]; p.eff.setCurrentText("حضور"); p.apply(); assert len(L["ask"]) == 1 and "يوم سنوي" in L["ask"][0] and hr.effects_between(ids[0], T, T)[0][1] == "حضور"
    p.apply(); assert len(L["ask"]) == 1
    p.d1.setDate(QDate(T.year - 2, 1, 1)); p.apply(); assert L["warn"] and len(hr.effects_between(ids[0], T - dt.timedelta(days=900), T)) == 1
    hr.set_leave_block(ids[1], True); p.emp_id = ids[1]; p.d1.setDate(QDate.currentDate()); p.eff.setCurrentText("يوم سنوي"); p.apply(); assert "موقوف" in L["warn"][-1]


def test_checkout_saves_only_changes(tmp_path, monkeypatch):
    from sales import hr
    from sales.models import AuditLog
    from sales.ui.hr_pages import CheckoutPage, ExitReturnPage
    ids, u, L, T = _hr(tmp_path, monkeypatch); [hr.set_effect(i, T, "حضور") for i in ids]
    p = CheckoutPage(u); p.save_all(); assert "مفيش" in L["info"][-1]
    p.t.item(0, 1).setSelected(True); p.out_time.setText("1530"); p.set_out(); assert p.val[0] == "15:30" and "ماتحفظش" in p.t.item(0, 6).text(); p.save_all()
    with db.session() as s: assert s.query(AuditLog).filter(AuditLog.action == "تسجيل خروج").count() == 1
    assert p.rows[0]["out_time"] == "15:30" and not p.rows[1]["out_time"]
    p.ed[1].setText("99:00"); p.save_all(); assert "مش مظبوط" in L["warn"][-1] and not hr.attendance_today(T)[1]["out_time"]
    e = ExitReturnPage(u); e.emp_id = ids[2]; e.out.setText("xx"); e.add(); assert "مش مظبوط" in L["warn"][-1]; e.out.setText("10:00"); e.add(); assert len(e.rows) == 1; e.add(); assert "لسه مرجعش" in L["warn"][-1]


def test_exit_back_before_out(tmp_path, monkeypatch):
    import pytest
    from sales import hr
    ids, u, L, T = _hr(tmp_path, monkeypatch)
    with pytest.raises(ValueError): hr.save_exit(ids[0], "", "14:00", "09:00")
    x = hr.save_exit(ids[0], "", "23:30")
    with pytest.raises(ValueError): hr.mark_return(x, "15:00")
    hr.mark_return(x, "00:30")                                    # عدّى نص الليل
