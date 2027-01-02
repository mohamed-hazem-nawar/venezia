"""دفعة 18: عيوب المراجعة الحية — خانات الأرقام، القوايم، البحث، اتجاه المقاس، حد الائتمان الجماعي."""
import os
os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
import pytest
from PySide6.QtCore import Qt, QLocale, QPoint
from PySide6.QtTest import QTest
from PySide6.QtWidgets import QApplication, QComboBox, QDoubleSpinBox, QLineEdit, QTableWidget, QTableWidgetItem, QVBoxLayout, QWidget
from sales import db, services as sv


@pytest.fixture(scope="module")
def app():
    QLocale.setDefault(QLocale("ar_EG")); a = QApplication.instance() or QApplication([]); a.setLayoutDirection(Qt.RightToLeft)
    from sales.ui import fit; fit.install(a); return a


@pytest.fixture()
def base(tmp_path):
    db.init(f"sqlite:///{tmp_path}/t.db"); return tmp_path


def _type(w, t):
    from PySide6.QtGui import QKeyEvent
    from PySide6.QtCore import QEvent
    for ch in t: QApplication.sendEvent(w, QKeyEvent(QEvent.KeyPress, 0, Qt.NoModifier, ch)); QApplication.processEvents()


def _show(*ws):
    w = QWidget(); v = QVBoxLayout(w)
    for x in ws: v.addWidget(x)
    w.resize(400, 200); w.show(); w.activateWindow(); QTest.qWait(30); return w


@pytest.mark.parametrize("x", [8, 60, 200])
def test_numbers_typed_as_is(app, x):
    sp = QDoubleSpinBox(); sp.setRange(0, 1e7); sp.setDecimals(3); sp.setKeyboardTracking(False); e = QLineEdit(); w = _show(e, sp); le = sp.lineEdit()
    assert le.text() == "0.000"
    for t, v in (("99", 99), ("3.25", 3.25), ("1234.5", 1234.5)):
        e.setFocus(); QTest.qWait(10)
        QTest.mouseDClick(le, Qt.LeftButton, Qt.NoModifier, QPoint(x, le.height() // 2)); QTest.qWait(10)
        QTest.keyClicks(le, t); sp.interpretText(); assert sp.value() == v
        e.setFocus(); QTest.qWait(10)
        QTest.mouseClick(le, Qt.LeftButton, Qt.NoModifier, QPoint(x, le.height() // 2)); QTest.qWait(10)
        QTest.keyClicks(le, t); sp.interpretText(); assert sp.value() == v
    w.close()


def _combo():
    c = QComboBox(); c.setEditable(True); c.setInsertPolicy(QComboBox.NoInsert)
    for i, n in enumerate(("أولاد العمدة", "عميل تجربة محلي", "ابرام واصف", "منارة أسيوط", "معرض اسيوط"), 1): c.addItem(n, i)
    c.setCurrentIndex(-1); return c


def test_combo_picks_what_is_typed(app):
    c = _combo(); e = QLineEdit(); w = _show(c, e); le = c.lineEdit(); le.setFocus()
    _type(le, "تجربه"); QTest.qWait(30)
    assert le.text() == "تجربه"                                     # مفيش تكميل غلط جوه الخانة
    p = c.completer().popup(); assert p.isVisible() and p.model().rowCount() == 1
    QTest.keyClick(p, Qt.Key_Down); QTest.keyClick(p, Qt.Key_Return); QTest.qWait(30)
    assert c.currentData() == 2 and c.currentText() == "عميل تجربة محلي"
    le.selectAll(); _type(le, "اسيوط"); p.hide(); e.setFocus(); QTest.qWait(30)
    assert c.currentData() is None and c.currentText() == "اسيوط"     # نتيجتين: مايفضلش العميل القديم
    le.setFocus(); le.selectAll(); _type(le, "ابرام"); p.hide(); e.setFocus(); QTest.qWait(30)
    assert c.currentData() == 3
    w.close()


def test_sizes_and_center(app):
    from sales.ui.fit import ltr_sizes
    from PySide6.QtWidgets import QStyleOptionViewItem
    t = QTableWidget(1, 1); t.setItem(0, 0, QTableWidgetItem("ديكور 50×25 أول")); w = _show(t)
    o = QStyleOptionViewItem(); t.itemDelegate().initStyleOption(o, t.model().index(0, 0))
    assert o.text == "ديكور \u200e50×25\u200e أول" and o.displayAlignment == Qt.AlignCenter and t.item(0, 0).text() == "ديكور 50×25 أول"
    assert ltr_sizes("60x60") == "\u200e60x60\u200e" and ltr_sizes("Co.") == "\u200eCo.\u200e" and ltr_sizes("أول") == "أول"; w.close()


def test_print_bidi_keeps_text():
    from sales.ui.print_invoice import bidi
    h = '<style>td{width:50x2}</style><td width="5">رقم: 200 &nbsp; 2,786.72 ج.م</td>'
    out = bidi(h); assert out.replace("\u200f", "").replace("\u200e", "") == h and "رقم: \u200f200" in out and "2,786.72\u200f ج.م" in out


def test_bulk_credit(base, app):
    from sales.models import Customer
    with db.session() as s:
        for n, g in (("أ", "أسيوط"), ("ب", "اسيوط"), ("ج", "القاهرة")): s.add(Customer(name=n, governorate=g, kind="local", credit_limit=7))
        s.commit()
    assert sv.bulk_customer_credit("اسيوط", 100, count_only=True) == 2
    assert sv.bulk_customer_credit("اسيوط", 100) == 2
    with db.session() as s: assert sorted(c.credit_limit for c in s.query(Customer)) == [7, 100, 100]


def test_pickers_fold(app):
    from sales.ui import cycle_widgets as cw
    d = cw.PickFromList(None, "x", [("عميل تجربة", 1), ("أحمد", 2)]); d.q.setText("تجربه"); assert d.lst.count() == 1
    d.q.setText("احمد"); assert d.lst.count() == 1
    t = cw.TablePicker(None, "x", [(1, "أسيوط | معرض", False), (2, "طنطا", False)]); t.q.setText("اسيوط"); assert len(t._visible()) == 1


def test_price_dialog_guards_and_method(base, app, monkeypatch):
    from sales.ui import extra_pages as ep, theme
    from sales.models import Item, PriceLog
    w = []; monkeypatch.setattr(theme, "warn", lambda *a, **k: w.append(a[1]))
    with db.session() as s: s.add_all([Item(code="A1", name="a", price=10), Item(code="A2", name="b", price=20)]); s.commit(); ids = [i.id for i in s.query(Item).order_by(Item.code)]
    d = ep.SmartPriceDialog(None, [dict(id=ids[0], code="A1", name="a", old=10), dict(id=ids[1], code="A2", name="b", old=20)], "inc", 5)
    d._apply_uniform(); assert w and d.t.item(0, 3).text() == "10.00"            # سعر موحّد فاضي مايصفّرش الأسعار
    d._apply_method(); d.t.item(1, 3).setText("30"); d._save(); assert d.apply("u") == 2
    with db.session() as s: assert [(p.code, p.new_price, p.method) for p in s.query(PriceLog).order_by(PriceLog.code)] == [("A1", 15, "زيادة مبلغ 5"), ("A2", 30, "تعديل مباشر")]


def test_return_loads_any_case_with_enter(base, app):
    from sales.models import Customer, Item
    from sales.ui.returns_page import ReturnDialog
    sv.create_user("m", "1234", is_admin=True); u = sv.login("m", "1234")
    with db.session() as s: c = Customer(name="ع", kind="local"); i = Item(code="X1", name="x", price=10, meters_per_box=1.5); s.add_all([c, i]); s.commit(); cid = c.id
    import datetime as dt
    iid = sv.save_invoice(dict(date=dt.date.today(), customer_id=cid, warehouse_id=1, payment="آجل", status="نهائية"), [dict(code="X1", qty=15, unit_price=10)], "m")
    from sales.models import Invoice
    with db.session() as s: n = s.get(Invoice, iid).number
    d = ReturnDialog(u); d.show(); d.num.setText(n.lower()); QTest.keyClick(d.num, Qt.Key_Return); QTest.qWait(20); assert d.inv_id == iid, d.err.text()
