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
