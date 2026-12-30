"""العرض على الشاشات الصغيرة: النافذة ماتكبرش عن الشاشة، الأعمدة تملا العرض، والنوافذ الطويلة بسكرول."""
import os
os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
from PySide6.QtWidgets import QApplication, QDialog, QVBoxLayout, QHBoxLayout, QLineEdit, QPushButton, QWidget, QTableWidgetItem
from sales.ui import fit, theme, cycle_widgets as cw

app = QApplication.instance() or QApplication([])


def _pump(n=12):
    import time
    for _ in range(n): app.processEvents(); time.sleep(.02)


def test_columns_fill_and_headers_fit():
    fit.install(app); t = cw.table(["الكود", "اسم العميل", "الإجمالي قبل الضريبة", "ملاحظات"]); t.resize(900, 300); t.show()
    t.setRowCount(2); t.setItem(0, 1, QTableWidgetItem("شركة النور للسيراميك والبورسلين")); _pump()
    hh = t.horizontalHeader(); w = [hh.sectionSize(i) for i in range(4)]
    assert abs(sum(w) - t.viewport().width()) <= 2 and all(hh.sectionSize(i) >= hh.sectionSizeHint(i) for i in range(4))
    t.resize(320, 300); _pump()
    assert all(hh.sectionSize(i) >= hh.sectionSizeHint(i) for i in range(4)) and t.horizontalScrollBar().maximum() > 0; t.close()


def test_page_scrolls_and_toolbar_wraps():
    p = QWidget(); v = QVBoxLayout(p); h = QHBoxLayout(); v.addLayout(h); bs = [QPushButton(f"زرار طويل رقم {i}") for i in range(12)]
    for b in bs: h.addWidget(b)
    t = cw.table(["أ", "ب"]); v.addWidget(t); s = fit.page(p); s.resize(700, 420); s.show(); _pump()
    assert p.minimumSizeHint().width() <= s.viewport().width() and all(b.parentWidget() is p and b.isVisible() for b in bs) and t.height() >= 240; s.close()


def test_tall_dialog_scrolls_and_keeps_buttons():
    fit.install(app); d = QDialog(); v = QVBoxLayout(d); E = [QLineEdit() for _ in range(60)]
    for e in E: v.addWidget(e)
    h = QHBoxLayout(); ok = QPushButton("حفظ"); h.addWidget(ok); v.addLayout(h); d.show(); _pump()
    assert d._fit_scroll.verticalScrollBar().maximum() > 0 and d.height() <= d.screen().availableGeometry().height()
    assert ok.isVisible() and not d._fit_scroll.isAncestorOf(ok) and d._fit_scroll.isAncestorOf(E[-1]); d.close()
