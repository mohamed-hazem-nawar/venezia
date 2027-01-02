# -*- coding: utf-8 -*-
"""دفعة 26: عيوب المراجعة الحية 1.0.106 — الليلية، التطبيق على الكل، F2، رسالة الخطأ، الترتيب، الطباعة."""
import os, datetime as dt
os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
import pytest
from PySide6.QtCore import Qt
from PySide6.QtTest import QTest
from PySide6.QtWidgets import QApplication, QDialog, QLabel, QVBoxLayout, QHBoxLayout, QLineEdit, QWidget, QScrollArea

from sales import db, services as sv, hr, records as R
from sales.models import Employee, EmployeeEffect, AuditLog
from tests.test_batch25 import _hr

NID = "29001010100017"; S1, S3 = "الوردية الأولى", "الوردية الثالثة"


def _card(i, c, sh=S1):
    with db.session() as s: e = s.get(Employee, i); e.card_code = c; e.shift = sh; s.commit()


def _eff(i):
    with db.session() as s: return {(e.date, e.effect, e.log_in, e.out_time) for e in s.query(EmployeeEffect).filter(EmployeeEffect.employee_id == i)}


def test_night_shift_card(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); _card(ids[0], "N1", S3); _card(ids[1], "D1"); D = T - dt.timedelta(days=5); at = lambda d, h, m=0: dt.datetime.combine(d, dt.time(h, m)); N = D + dt.timedelta(days=1)
    r = hr.swipe_card("N1", now=at(D, 22, 5)); assert r["kind"] == "حضور" and r["day"] == D
    r = hr.swipe_card("N1", now=at(N, 8)); assert r["kind"] == "انصراف" and r["day"] == D                       # خروج الصبح بتاع إمبارح
    r = hr.swipe_card("N1", now=at(N, 22, 30)); assert r["kind"] == "حضور" and r["day"] == N
    assert _eff(ids[0]) == {(D, "حضور", "22:05", "08:00"), (N, "حضور", "22:30", "")}
    hr.swipe_card("D1", now=at(D, 7, 30)); assert hr.swipe_card("D1", now=at(D, 7, 31))["already"]; hr.swipe_card("D1", now=at(D, 15)); assert _eff(ids[1]) == {(D, "حضور", "07:30", "15:00")}
    miss = hr.card_miss_report(D, N); assert [(m["code"], m["miss_entry"], m["miss_exit"]) for m in miss] == [("1", False, True)]        # الليلية الأولى كاملة والتانية ناسي الخروج
    r = hr.swipe_card("D1", now=at(N, 15)); assert r["kind"] == "انصراف" and (N, "حضور", "15:00", "") not in _eff(ids[1])      # ناسي الحضور: مايتسجّلش حضور متأخر 7 ساعات
    hr.set_effect(ids[1], N, "غياب"); assert hr.swipe_card("D1", now=at(N, 7, 40))["clash"] == "غياب"
    hr.set_status(ids[1], "suspended_temp", "تجربة", "mh")
    with pytest.raises(ValueError, match="موقوف"): hr.swipe_card("D1", now=at(N, 7, 40))
    with db.session() as s: a = s.query(AuditLog).filter(AuditLog.action == "حالة موظف").one(); assert "تجربة" in a.details and a.username == "mh"


def test_bulk_needs_value_and_confirms(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui import bulk_dialogs as B, theme; from sales.ui.hr_pages import EmployeeDirectoryPage
    for sc in ("dept", "code", "factory", "codes"):
        with pytest.raises(ValueError): hr.employees_in_scope(sc, " ")
    assert len(hr.employees_in_scope("all")) == 6; hr.set_status(ids[5], "suspended_final"); p = EmployeeDirectoryPage(u); ans = dict(scope="قسم", value="", status="إيقاف"); monkeypatch.setattr(B, "ask_bulk", lambda *a, **k: dict(ans))
    st = lambda: [hr.get_employee(i)["status"] for i in ids]
    p.bulk_status(); assert "اكتب القيمة" in L["warn"][-1] and st().count("active") == 5
    monkeypatch.setattr(theme, "ask", lambda pr, t, *a, **k: L["ask"].append(t) and False); ans.update(scope="الكل"); p.bulk_status(); assert "5 موظف — كل الموظفين" in L["ask"][-1] and st().count("active") == 5
    monkeypatch.setattr(theme, "ask", lambda pr, t, *a, **k: True); ans.update(scope="مصنع", value="أ"); p.bulk_status(); assert st().count("suspended_temp") == 3
    ans.update(scope="الكل", value="", status="تفعيل"); p.bulk_status(); assert st().count("active") == 5 and st()[5] == "suspended_final"       # المحذوف مابيرجعش جماعي


def test_nid_everywhere(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch)
    for bad in ("123", "99999999999999", "29013010100017", "3270101" + "0100017"):
        with pytest.raises(ValueError): hr.save_employee(dict(name="أ", national_id=bad), ids[0])
        with pytest.raises(ValueError): R.update("employees", ids[0], dict(national_id=bad), "mh")
    hr.save_employee(dict(name="أ", national_id=NID), ids[0])
    with pytest.raises(ValueError, match="متسجّل للموظف"): hr.save_employee(dict(name="ب", national_id=NID), ids[1])
    with pytest.raises(ValueError, match="الموبايل"): R.update("employees", ids[0], dict(mobile="0100"), "mh")
    with db.session() as s: s.get(Employee, ids[2]).national_id = "55"; s.commit()
    hr.save_employee(dict(name="اسم جديد", national_id="55"), ids[2])                                # القديم الغلط مايمنعش باقي التعديل
    assert ("الحالة", "على رأس العمل") in R.info("employees", ids[0])["pairs"]
    from sales.ui import record_ui as RU; from sales.ui.hr_pages import EmployeeDialog
    assert isinstance(RU._own_edit(None, u, "employees", ids[0], {}), EmployeeDialog)
    x = R.info("employees", ids[0]); x["fields"] = [f for f in x["fields"] if f["key"] == "hire_date"]; x["fields"][0]["value"] = "2026-12-03"; rf = RU.RecordForm(x, u); assert rf.w["hire_date"].text() == "03/12/2026"


def test_f2_opens_picker(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); app = QApplication.instance(); from sales.ui import fit, cycle_widgets as cw; from sales.ui.hr_pages import EmployeeDirectoryPage; from PySide6.QtGui import QShortcut, QKeySequence
    w = QWidget(); v = QVBoxLayout(w); p = EmployeeDirectoryPage(u); v.addWidget(p); hit = []; QShortcut(QKeySequence("F2"), w, lambda: hit.append("main")); monkeypatch.setattr(cw, "open_table_picker", lambda t: hit.append(t)); had = hasattr(app, "_fit")
    f = fit._Watcher(app) if not had else None
    if f: app.installEventFilter(f)
    w.show(); w.activateWindow(); app.processEvents(); p.t.setFocus(); QTest.keyClick(p.t, Qt.Key_F2); app.processEvents(); assert hit == [p.t]
    if f: app.removeEventFilter(f)


def test_error_stays_next_to_save(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); app = QApplication.instance(); from sales.ui import fit; from sales.ui.hr_pages import EmployeeDialog
    d = EmployeeDialog(None, user=u); d.show(); fit.fit_dialog(d); app.processEvents(); d.save(); assert "لازم الكود" in d.err.text()
    sc = getattr(d, "_fit_scroll", None); assert sc is None or not sc.isAncestorOf(d.err); d.close()


def test_sort_and_export_visible_only(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); app = QApplication.instance(); from sales.ui import cycle_widgets as cw, table_tools as tt
    t = cw.table(["الكود", "الاسم"], (80, 120)); cw.fill(t, [dict(id=i, a=a, b=b) for i, (a, b) in enumerate((("10", "ج"), ("9", "أ"), ("", "ب"), ("200", "د")))] + [dict(id=99, a="", b="الإجمالي")], [("a", ""), ("b", "")]); t.show(); app.processEvents()
    col = lambda: [r[0] for r in tt._grid(t)[1]]; cw.sort_rows(t, 0); assert col() == ["9", "10", "200", "", ""] and tt._grid(t)[1][-1][1] == "الإجمالي"
    cw.sort_rows(t, 0, True); assert col() == ["200", "10", "9", "", ""] and t.item(0, 0).text() == "10"          # أرقام الصفوف زي ما هي
    cw._set_col_filter(t, 1, {"أ", "ج"}); assert [r[1] for r in tt._grid(t)[1]] == ["ج", "أ"]; cw.clear_all_filters(t); assert len(col()) == 5
    rows = [dict(id=i, a=str(i * 7919 % 1100)) for i in range(1100)]; import time; cw.fill(t, rows, [("a", ""), ("a", "")]); t0 = time.time(); cw.sort_rows(t, 0); assert time.time() - t0 < 1 and col()[:3] == ["0", "1", "2"]
    cw.fill(t, rows[:3], [("a", ""), ("a", "")]); assert col() == [r["a"] for r in rows[:3]]


def test_effects_and_cards(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui.hr_pages import EmployeeEffectsPage, CardRegistrationPage, AlertsPage; from sales.ui import record_ui as RU
    assert hr.cycle_of(dt.date(2026, 12, 20)) == (2026, 12) and hr.cycle_of(dt.date(2026, 12, 21)) == (2027, 1) and hr.cycle_of(dt.date(2027, 1, 2)) == (2027, 1) and hr.cycle_of(dt.date(2027, 11, 25)) == (2027, 12)
    a, _ = hr.cycle_bounds(*hr.cycle_of()); hr.set_effect(ids[0], a, "حضور", user="غيري"); p = EmployeeEffectsPage(u); p.load(ids[0]); p.save_changes(); assert "مفيش تعديلات" in L["info"][-1]
    p.editors[1][1].setCurrentText("غياب"); p.save_changes(); assert "اتحفظ 1 تعديل" in L["info"][-1]
    with db.session() as s: assert s.query(EmployeeEffect).filter(EmployeeEffect.date == a).one().created_by == "غيري"
    hr.set_card(ids[0], "C9"); c = CardRegistrationPage(u); RU.attach(c, "تسجيل كروت الموظفين", u); c.t._rec.remove(0); e = hr.get_employee(ids[0]); assert e["card_code"] == "" and e["status"] == "active" and "فك الكارت" in L["ask"][-1]
    c.load(ids[0]); c.card.clear(); c.save(); assert "اضرب الكارت" in L["warn"][-1]
    assert AlertsPage(u).tabs.count() == 5


def test_stop_needs_reason(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from PySide6.QtWidgets import QInputDialog; from sales.ui.hr_pages import EmployeeDirectoryPage
    p = EmployeeDirectoryPage(u); ans = ["", True]; monkeypatch.setattr(QInputDialog, "getText", staticmethod(lambda *a, **k: tuple(ans)))
    p._set_id(ids[0], "suspended_temp"); assert "سبب" in L["warn"][-1] and hr.get_employee(ids[0])["status"] == "active"
    ans[0] = "إجازة طويلة"; p._set_id(ids[0], "suspended_temp"); assert hr.get_employee(ids[0])["status"] == "suspended_temp"
    hr.transfer_employee(ids[1], "ج", "إنتاج", user="mh"); hr.transfer_employee(ids[1], "ج", "إنتاج", user="mh")
    with db.session() as s: assert s.query(AuditLog).filter(AuditLog.action == "نقل موظف").count() == 1


def test_typing_dates(tmp_path):
    from PySide6.QtCore import QDate, QEvent
    from PySide6.QtGui import QKeyEvent
    from PySide6.QtWidgets import QDateEdit, QDateTimeEdit
    from sales.ui import fit
    app = QApplication.instance() or QApplication([]); f = fit._Watcher(app); app.installEventFilter(f); w = QWidget(); v = QVBoxLayout(w); d = QDateEdit(); d.setDisplayFormat("dd/MM/yyyy"); d.setCalendarPopup(True); v.addWidget(d); w.show(); app.processEvents(); hits = []; d.dateChanged.connect(hits.append)
    def ty(s, start=(2027, 1, 2), all_=True):
        d.blockSignals(True); d.setDate(QDate(*start)); d.blockSignals(False); d._typed = None; d.setFocus(); app.processEvents(); hits.clear()
        if all_: d.lineEdit().selectAll()
        for c in s: app.sendEvent(d, QKeyEvent(QEvent.Type.KeyPress, 0, Qt.NoModifier, c))
        QTest.qWait(20); return d.date().toString("dd/MM/yyyy")
    assert ty("21122026") == "21/12/2026" and len(hits) == 1                                   # التحديث مرة واحدة
    assert ty("21/12/2026") == "21/12/2026" and ty("5/3/26") == "05/03/2026" and ty("٢١١٢٢٠٢٦") == "21/12/2026"
    assert ty("31122026", (2026, 2, 10)) == "31/12/2026" and ty("3104") == "30/04/2027" and ty("15") == "15/01/2027" and not hits
    QTest.qWait(750); assert len(hits) == 1
    d.setSelectedSection(QDateTimeEdit.MonthSection); d._typed = None; QTest.keyClicks(d, "9"); assert d.date() == QDate(2027, 9, 15)
    QApplication.clipboard().setText("2026-12-25"); d._typed = None; QTest.keyClick(d, Qt.Key_V, Qt.ControlModifier); assert d.date() == QDate(2026, 12, 25)
    d.setSpecialValueText("—"); d.setMinimumDate(QDate(1900, 1, 1)); assert ty("7", (1900, 1, 1)) == QDate(QDate.currentDate().year(), QDate.currentDate().month(), 7).toString("dd/MM/yyyy")
    app.removeEventFilter(f); w.close()
