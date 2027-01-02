# -*- coding: utf-8 -*-
"""دفعة 27: باقي مراجعة الشؤون الحية — الورديات المجدولة، التحريك الجماعي، الجزاءات، المراسلات، الشهادات، القوايم السودا."""
import os, re, datetime as dt
os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
import openpyxl, pytest
from PySide6.QtCore import Qt, QDate
from PySide6.QtWidgets import QApplication, QPushButton
from sales import db, services as sv, hr
from sales.models import Employee, EmployeeEffect, EmployeeShiftDay, PenaltyEntry, AuditLog, EmployeeSalary
from tests.test_batch25 import _hr
from tests.test_batch26 import _card, _eff, S1, S3


def _x(path, head, rows):
    w = openpyxl.Workbook(); w.active.append(head); [w.active.append(r) for r in rows]; w.save(path); return str(path)


def test_schedule_drives_attendance(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); D = T - dt.timedelta(days=9); at = lambda d, h, m=0: dt.datetime.combine(d, dt.time(h, m)); N = D + dt.timedelta(days=1); _card(ids[0], "A"); _card(ids[1], "B")
    hr.assign_shift_range([ids[0]], D, D, S3, "mh"); assert hr.get_employee(ids[0])["shift"] == S1                      # يوم فات مايغيّرش الوردية الحالية
    r = hr.swipe_card("A", now=at(D, 22, 20)); assert (r["kind"], r["day"]) == ("حضور", D)
    r = hr.swipe_card("A", now=at(N, 8)); assert (r["kind"], r["day"]) == ("انصراف", D)
    r = hr.swipe_card("A", now=at(N + dt.timedelta(days=1), 7, 40)); assert r["kind"] == "حضور" and r["day"] == N + dt.timedelta(days=1)      # رجع لورديته الصبح
    assert (D, "حضور", "22:20", "08:00") in _eff(ids[0]); r = hr.third_shift_report(D.year, D.month); assert r["total_nights"] == 1
    hr.assign_shift_range([ids[2]], D, D, S3); hr.bulk_set_effect(D, "حضور", "code", "3"); hr.set_effect(ids[2], D, "حضور"); assert hr.third_shift_report(D.year, D.month)["total_nights"] == 2
    with pytest.raises(ValueError, match="سنة"): hr.assign_shift_range(ids, D, D + dt.timedelta(days=900), S1)
    hr.assign_shift_range(ids, T, T, "الوردية الثانية"); assert hr.get_employee(ids[0])["shift"] == "الوردية الثانية"


def test_big_shift_import(tmp_path, monkeypatch):
    import time
    ids, u, L, T = _hr(tmp_path, monkeypatch)
    with db.session() as s: s.add_all([Employee(code=str(5000 + i), name=f"ع{i}") for i in range(1000)]); s.commit()
    p = _x(tmp_path / "m.xlsx", ["كود الموظف"] + list(range(1, 32)), [[str(5000 + i)] + ["1", "3", "ر"] * 10 + ["2"] for i in range(1000)] + [["X9"] + ["1"] * 31]); miss = []; t0 = time.time()
    assert hr.import_shifts(p, year=2026, month=12, miss=miss) == 31000 and miss == ["X9"] and time.time() - t0 < 25
    with db.session() as s: assert s.query(EmployeeShiftDay).count() == 31000
    assert hr.import_shifts(p, mode="append", year=2026, month=12) == 0
    t0 = time.time(); assert hr.assign_shift_scope("all", "", dt.date(2026, 12, 1), dt.date(2026, 12, 31), S1)[1] == 1006 and time.time() - t0 < 25
    with db.session() as s: assert s.query(EmployeeShiftDay).count() == 1006 * 31


def test_movement_page(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui.hr_pages import MovementAbsencePage; from sales.ui import record_ui as RU
    [hr.set_effect(i, T, "غياب") for i in ids[:3]]; p = MovementAbsencePage(u); RU.attach(p, "حركة الموظفين والغياب", u)
    p.t.item(0, 0).setCheckState(Qt.Checked); p.t.item(1, 0).setCheckState(Qt.Checked); p.apply(); assert "2 يوم غياب" in L["ask"][-1] and len(p.rows) == 1
    p.preview_bulk(); assert p.bt.rowCount() == 3 and p.by_apply.isEnabled(); p.by_scope.setCurrentIndex(2); assert not p.by_apply.isEnabled() and p._pending is None and p.bt.rowCount() == 0
    p.preview_bulk(); assert "اكتب القيمة" in L["warn"][-1]
    assert [b.text() for b in p.findChildren(QPushButton)].count("🗑 مسح") == 1 and p.bt._rec.ro                          # معاينة التطبيق الجماعي مفيهاش «مسح» يوقف الموظف


def test_penalties(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui.hr_pages import PenaltiesPage; from sales.ui import theme, hr_pages as H, record_ui as RU; from PySide6.QtWidgets import QFileDialog
    p = PenaltiesPage(u); RU.attach(p, "الجزاءات والتلفيات", u); t = p.t_jaza; n = lambda: len(t.rows); t.code.setText("1"); t._add(); assert "سبب" in L["warn"][-1] and not n()
    t.reason.setText("تأخير"); t.val.setValue(0); t._add(); assert "صفر" in L["warn"][-1]; t.val.setValue(.5); t._add(); assert n() == 1 and not L["ask"]
    monkeypatch.setattr(theme, "ask", lambda a, x, *k, **kk: L["ask"].append(x) and False); t.reason.setText("تأخير"); t._add(); assert n() == 1 and "نفس التسجيل" in L["ask"][-1]
    t.date.setDate(QDate(2025, 1, 1)); t._add(); assert "بره الدورة" in L["ask"][-1]
    assert p.agg_t._rec.ro and p.rem_t._rec.ro; p._link(); assert "ترحيل" in L["ask"][-1]
    y, m = p._yr_mo(); a, z = hr.cycle_bounds(y, m); f = _x(tmp_path / "p.xlsx", ["كود", "اسم الموظف", "القسم", "سبب الجزاء", "تاريخ الجزاء", "الجزاء", "موقع الجزاء"], [["2", "", "", "س", f"{a:%d/%m/%Y}", 1, ""], ["3", "", "", "س", "01/01/2020", 1, ""], ["99", "", "", "س", "", 1, ""], ["4", "", "", "س", "", .25, ""]])
    monkeypatch.setattr(QFileDialog, "getOpenFileName", staticmethod(lambda *k, **kk: (f, ""))); monkeypatch.setattr(H, "_import_gate", lambda *k: False); t._import(); assert n() == 1
    monkeypatch.setattr(H, "_import_gate", lambda *k: True); t._import(); assert n() == 3 and "99" in L["info"][-1] and "بره الدورة" in L["info"][-1]; t._import(); assert n() == 3 and "2 سطر متسجّل" in L["info"][-1]
    with db.session() as s: assert s.query(PenaltyEntry).filter(PenaltyEntry.employee_id == ids[1]).one().date == a


def test_letters(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui import hr_pages as H, table_tools as tt
    assert hr.gov_of("ميت القائد / مركزالعياط / الجيزة") == "الجيزة" and hr.gov_of("شارع القاهرة - الاسكندرية") == "الإسكندرية" and hr.gov_of("") == ""
    for i in range(310): hr.save_letter(f"م{i}", "", "", "شارع <1>", "")
    p = H.PostalQRPage(u); assert p.t.rowCount() == 310; out = []; monkeypatch.setattr(tt, "print_html", lambda a, ti, h, **k: out.append(h)); p.t.setCurrentCell(0, 1); p.print_covers(); assert out[0].count("إلى السيد") == 1 and "&lt;1&gt;" in out[0] and "المحافظة:" not in out[0]
    p.t.clearSelection(); p.t.setCurrentCell(-1, -1); p.print_covers(); assert out[1].count("إلى السيد") == 310 and "310" in L["ask"][-1]
    assert H._qr_cell("").text() == "—" and not H._qr_cell("1").pixmap().isNull()


def test_warnings_certs(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui import hr_pages as H, table_tools as tt; out = []; monkeypatch.setattr(tt, "print_html", lambda a, ti, h, **k: out.append(h))
    hr.save_warning(ids[0], "إنذار أول", "س", dt.date(2026, 1, 2), "", "mh"); p = H.WarningsPage(u); p.t.item(0, 0).setCheckState(Qt.Checked); p.print_sel(); assert "02/01/2026" in out[-1]
    c = H.CertificatesPage(u); c._pick(ids[0]); c.print_cert(); assert "الوظيفة" in L["ask"][-1] and "تاريخ التعيين" in L["ask"][-1]
    f = str(tmp_path / "c.docx"); hr.certificate_docx(f, ids[0], "بيان حالة", "البنك"); import zipfile; x = zipfile.ZipFile(f).read("word/document.xml").decode(); assert x.count("<w:bidi/>") > 5 and "<w:rtl/>" in x and "w:szCs" in x
    from sales.ui.print_invoice import bidi
    assert bidi("<p>السيد / <b>م</b> وذلك.</p>") == "<p>السيد / \u200f<b>م</b>\u200f وذلك.\u200f</p>"


def test_salary_import_is_logged_and_gated(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui import hr_pages as H; from PySide6.QtWidgets import QFileDialog
    f = _x(tmp_path / "s.xlsx", ["الكود", "الشامل"], [["1", 5000.5], ["77", 1]]); p = H.EntitlementsPage(u); monkeypatch.setattr(QFileDialog, "getOpenFileName", staticmethod(lambda *k, **kk: (f, "")))
    monkeypatch.setattr(H, "_import_gate", lambda *k: False); p.import_income(); assert not hr.entitlements()
    monkeypatch.setattr(H, "_import_gate", lambda *k: True); p.import_income(); assert "77" in L["info"][-1] and "5,000.50" in [p.t.item(0, c).text() for c in range(p.t.columnCount())]
    with db.session() as s: assert s.query(AuditLog).filter(AuditLog.action == "استيراد إجمالي الدخل", AuditLog.username == "mh").count() == 1


def test_delays(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); a, z = hr.cycle_bounds(*hr.cycle_of()); from sales.ui.hr_pages import DelaysPage
    with db.session() as s:
        s.add_all([Employee(code=f"z{i}", name=f"ز{i}", factory="ب") for i in range(600)]); s.commit(); s.add_all([EmployeeEffect(employee_id=e.id, date=a, effect="حضور", late_minutes=5) for e in s.query(Employee)]); s.commit()
    p = DelaysPage(u); assert p.t.rowCount() == 606; p.fac.setCurrentText("أ"); p.reset(); assert "أ" in L["ask"][-1] and len(hr.delays(*hr.cycle_of())) == 603


def test_gate_times_checked(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui import hr_pages as H
    d = H.GateTimesDialog(); d.save(); assert d.result() == 1 and not L["warn"]
    d = H.GateTimesDialog(); w = d.cards[S1]["late_from"]; w.setText("8:00 PM"); d.save(); assert "بدء التأخير" in L["warn"][-1]


def test_popups_white_and_header_box(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); app = QApplication.instance(); from sales.ui import fit, cycle_widgets as cw; from sales.ui.hr_pages import PostalQRPage
    f = fit._Watcher(app); app.installEventFilter(f); p = PostalQRPage(u); p.setStyleSheet("*{background:transparent}"); p.show(); app.processEvents(); p.gov.showPopup(); app.processEvents(); w = p.gov.view().window(); assert w.grab().toImage().pixelColor(30, w.height() - 12).name() == "#ffffff"; p.gov.hidePopup(); app.removeEventFilter(f); p.close()
    t = cw.table(["أ"], (80,)); cw.fill(t, [dict(id=i, a=i) for i in range(3)], [("a", "")]); cw.check_all(t); assert cw.all_checked(t); t.item(1, 0).setCheckState(Qt.Unchecked); assert not cw.all_checked(t) and cw.chosen_rows(t) == [0, 2]; t.setRowHidden(0, True); assert cw.chosen_rows(t) == [2]
