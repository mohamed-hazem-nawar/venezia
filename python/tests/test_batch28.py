# -*- coding: utf-8 -*-
"""دفعة 28: عهد الكمبيوتر والعيادة ومكتب الأمن (مراجعة حية 1.0.106)."""
import os, datetime as dt
os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
from PySide6.QtCore import Qt, QDate
from PySide6.QtWidgets import QApplication
from sales import db, services as sv, hr, gate_office as G
from sales.models import AuditLog, EmployeeEffect, EmployeeShiftDay
from tests.test_batch25 import _hr
from tests.test_batch26 import _card, S1, S3


def test_custody(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui import theme; from sales.ui.hr_pages import ITCustodyPage
    p = ITCustodyPage(u); p.pick_id = ids[0]; p.item.setText("لابتوب"); p.serial.setText("SN1"); p.add(); assert not L["ask"] and len(p.rows) == 1
    p.pick_id = ids[1]; p.item.setText("لابتوب"); p.serial.setText("sn1"); monkeypatch.setattr(theme, "ask", lambda a, t, *k, **kk: L["ask"].append(t) and False); p.add(); assert "1 — م1" in L["ask"][-1] and len(p.rows) == 1
    p.t.item(0, 0).setCheckState(Qt.Checked) if p.t.item(0, 0).flags() & Qt.ItemIsUserCheckable else p.t.setCurrentCell(0, 1); p.ret(); assert p.rows[0]["status"] != "مرتجعة" and "استرداد" in L["ask"][-1]
    monkeypatch.setattr(theme, "ask", lambda *k, **kk: True); p.t.setCurrentCell(0, 1); p.ret(); assert p.rows[0]["status"] == "مرتجعة" and p.t.item(0, 7).text() == f"{T:%d/%m/%Y}"; p.t.setCurrentCell(0, 1); p.ret(); assert "قبل كده" in L["info"][-1]
    p.q.setText("مفيش"); p.reload(); assert not p.rows; p.q.clear(); p.st.setCurrentText("مسلّمة"); assert not p.rows; p.st.setCurrentText("مرتجعة"); assert len(p.rows) == 1
    with db.session() as s: assert {a.action for a in s.query(AuditLog)} >= {"تسليم عهدة", "استرداد عهدة"}


def test_clinic(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui.hr_pages import ClinicPage
    [hr.save_clinic(ids[1], "قديم") for _ in range(305)]; p = ClinicPage(u); assert p.t.rowCount() == 305
    p.pick_id = ids[0]; p.complaint.setText("صداع"); d = T - dt.timedelta(days=3); p.day.setDate(QDate(d.year, d.month, d.day)); p.add(); p.q.setText("م1"); p.reload(); assert len(p.rows) == 1 and p.rows[0]["date"] == d and p.day.date() == QDate.currentDate()


def test_gate_times_12h_and_schedule(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui import hr_pages as H, table_tools as tt
    with db.session() as s: s.add_all([EmployeeEffect(employee_id=ids[0], date=T, effect="حضور", shift=S3, log_in="22:05", out_time="08:00"), EmployeeEffect(employee_id=ids[1], date=T, effect="حضور", shift=S3, log_in="00:10")]); s.commit()
    p = H.GateAttendancePage(u); c = lambda r, k: p.t.item(r, k).text().strip("\u200e"); assert (c(0, 7), c(0, 8)) == ("10:05 PM", "8:00 AM") and "تأخير رقم 2" in c(1, 6) and c(0, 6) == "بدون تأخير"
    out = []; monkeypatch.setattr(tt, "print_html", lambda a, t, h, **k: out.append(h)); p.q.setText("م1"); p.print_report(); assert "1 حاضر" in out[0] and "م2" not in out[0]


def test_query_period(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui.hr_pages import GateMachinePage
    assert hr.query_period() == tuple(hr.cycle_bounds(*hr.cycle_of())[:2]); a = T - dt.timedelta(days=100); hr.set_effect(ids[0], a, "غياب"); assert hr.cycle_counts(ids[0])["absent"] == 0
    p = GateMachinePage(u); p.q_from.setDate(QDate(a.year, a.month, a.day)); p.q_to.setDate(QDate.currentDate()); p.save(); assert hr.query_period() == (a, T) and hr.cycle_counts(ids[0])["absent"] == 1
    sv.set_settings({"gate_q_to": (T - dt.timedelta(days=1)).isoformat()}); assert hr.query_period()[0] != a


def test_dispatch_totals_visible(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.ui import hr_pages as H
    p = H.SecurityDispatchPage(u); assert isinstance(p.t.itemDelegate(), H.BgCellDelegate)


def test_payroll_warns_when_income_missing(tmp_path, monkeypatch):
    ids, u, L, T = _hr(tmp_path, monkeypatch); from sales.models import EmployeeSalary; from sales.ui.hr_pages import MonthlyPayrollPage
    with db.session() as s: s.add(EmployeeSalary(employee_id=ids[0], shamel=5000.5)); s.commit()
    p = MonthlyPayrollPage(u); p.ensure_month(); assert "1 موظف ليهم شامل" in L["info"][-1] and "1 — م1" in L["info"][-1]
