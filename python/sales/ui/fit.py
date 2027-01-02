"""العرض على أي مقاس شاشة: سكرول لكل صفحة ونافذة، جداول كبيرة، وأعمدة متناسقة بتملا العرض.

- `page(w)`   بيحط الصفحة جوه سكرول (رأسي وأفقي) فمفيش زرار ولا خانة بتستخبى ولا النافذة بتكبر عن الشاشة.
- `install(app)` بيراقب البرنامج كله: أي جدول أعمدته تتظبط على قد كلامها وتتوزع بالتساوي على العرض،
  وأي نافذة أكبر من الشاشة بيطلع لها سكرول وأزرار الحفظ تفضل ظاهرة تحت.
"""
import re
from PySide6.QtGui import QColor, QGuiApplication, QKeySequence, QShortcut, QTextCharFormat
from PySide6.QtCore import QDate, QObject, QEvent, QTimer, Qt, QSize, QLocale, QIdentityProxyModel, SIGNAL, SLOT
from PySide6.QtWidgets import (QApplication, QScrollArea, QFrame, QWidget, QTableView, QHeaderView, QDialog, QVBoxLayout,
                               QHBoxLayout, QComboBox, QAbstractSpinBox, QDialogButtonBox, QPushButton, QMessageBox, QFileDialog,
                               QInputDialog, QProgressDialog, QSlider, QLineEdit, QLabel, QStackedWidget, QAbstractItemView, QTableWidget,
                               QStyledItemDelegate, QCompleter, QGridLayout, QCalendarWidget, QDateEdit, QDateTimeEdit)

MIN_COL, MAX_COL, SAMPLE = 64, 340, 60


# ------------------------------------------------------------------ شكل الخانة في كل الجداول
_SIZE = re.compile(r"(?<![\d.\u200e])(\d+(?:\.\d+)?\s?[×xX*]\s?\d+(?:\.\d+)?(?:\s?[×xX*]\s?\d+(?:\.\d+)?)?)")


_NEG = re.compile(r"[-−][\d,]*\.?\d+")


def ltr_sizes(s):
    """«50×25» جوه جدول عربي كانت بتتقري «25×50» — بنثبّت اتجاه المقاس للعرض بس (البيانات زي ما هي)."""
    if not s: return s
    if s[0] in "-−" and _NEG.fullmatch(s): return "\u200e" + s              # «-3.00» كانت بتبان «3.00-»
    if any("a" <= c.lower() <= "z" for c in s) and not any("\u0600" <= c <= "\u06ff" for c in s): return "\u200e" + s + "\u200e"      # «Co.» النقطة كانت بتطلع أول الاسم
    return _SIZE.sub("\u200e\\1\u200e", s) if any(c in s for c in "×xX*") else s


class CellDelegate(QStyledItemDelegate):
    """كل الكلام في نص الخانة بالظبط، والمقاس بيتقري زي ما اتكتب."""
    def initStyleOption(self, o, i):
        super().initStyleOption(o, i); o.displayAlignment = Qt.AlignCenter; o.text = ltr_sizes(o.text)


# ------------------------------------------------------------------ القوايم اللي بيتكتب فيها (عميل، مورد، حساب…)
class _Fold(QIdentityProxyModel):
    ROLE = Qt.UserRole + 77
    def data(self, i, role=Qt.DisplayRole):
        if role == self.ROLE:
            from ..services import fold
            return fold(super().data(i, Qt.DisplayRole))
        return super().data(i, role)


class _Completer(QCompleter):
    """بيدوّر في أي حتة في الاسم ومن غير ما يفرّق بين ه/ة وي/ى والهمزات."""
    def splitPath(self, p):
        from ..services import fold
        return [fold(p)]
    def pathFromIndex(self, i): return str(i.data(Qt.DisplayRole) or "")


def tame_combos(w):
    """أطول اسم عميل كان بيفرض عرض النافذة كلها فتطلع برّه الشاشة — القايمة تتمدد مع المكان بس."""
    for c in w.findChildren(QComboBox):
        if c.minimumSizeHint().width() > 240: c.setSizeAdjustPolicy(QComboBox.AdjustToMinimumContentsLengthWithIcon); c.setMinimumContentsLength(14 if side_width(340) < 340 else 22)


def side_width(n):
    s = QApplication.primaryScreen(); return 250 if s is not None and s.availableGeometry().width() < 1200 else n


def smart_combo(c):
    """القايمة كانت بتكمّل الاسم غلط جوه الخانة، والسهم + Enter كان بيختار أول عميل في القايمة مش اللي مكتوب."""
    if c.property("smart") or not c.isEditable() or c.lineEdit() is None: return
    c.setProperty("smart", True)
    m = _Fold(c); m.setSourceModel(c.model()); k = _Completer(c); k.setModel(m)
    k.setCompletionRole(_Fold.ROLE); k.setFilterMode(Qt.MatchContains); k.setCaseSensitivity(Qt.CaseInsensitive)
    k.setCompletionMode(QCompleter.PopupCompletion); k.setMaxVisibleItems(14); c.setCompleter(k)
    def settle():
        """المكتوب لازم يبقى هو المختار: نتيجة واحدة = بتتختار، غير كده مفيش اختيار (بدل ما يفضل العميل القديم)."""
        if c.insertPolicy() != QComboBox.NoInsert: return
        from ..services import fold
        t = c.currentText(); i = c.currentIndex()
        if i >= 0 and c.itemText(i) == t or k.popup().isVisible() or not any(c.itemData(x) is not None for x in range(min(c.count(), 3))): return
        q = fold(t); hit = [x for x in range(c.count()) if q and fold(c.itemText(x)) == q] or [x for x in range(c.count()) if q and q in fold(c.itemText(x))]
        if len(hit) == 1: c.setCurrentIndex(hit[0]); c.setEditText(c.itemText(hit[0]))
        else: c.setCurrentIndex(-1); c.setEditText(t)
    c.lineEdit().editingFinished.connect(settle); c._settle = settle


# ------------------------------------------------------------------ الأعمدة
def fit_columns(t):
    """كل عمود على قد أطول كلمة فيه (عنوان أو بيانات)، والمساحة الزيادة بتتوزع بالتساوي — فالجدول يملا العرض من غير فراغ.
    لو المجموع أكبر من العرض بيفضل المقاس مقروء ويطلع سكرول أفقي. المستخدم لو سحب عمود بإيده مقاسه بيتساب زي ما هو."""
    m = t.model()
    if m is None or getattr(t, "_user_sized", False) or t.property("no_fit"): return
    hh = t.horizontalHeader(); n = hh.count(); vw = t.viewport().width()
    cols = [c for c in range(n) if not hh.isSectionHidden(c)]
    if not cols or vw < 60: return
    hh.setResizeContentsPrecision(SAMPLE)
    act = getattr(t, "_act_col", -1); base, fixed = {}, set()
    rows = min(m.rowCount(), 8)
    for c in cols:
        has_w = any(t.indexWidget(m.index(r, c)) is not None for r in range(rows))
        head = hh.sectionSizeHint(c) + 2
        if hh.sectionResizeMode(c) == QHeaderView.Fixed or c == act:
            fixed.add(c); base[c] = max(hh.sectionSize(c), head if c != act else 0)
            if c == act:                                        # الزراير ماتركبش على بعض — على قد أكتر صف فيه زراير
                W = [t.indexWidget(m.index(r, c)) for r in range(min(m.rowCount(), 80))]
                base[c] = max([base[c]] + [x.minimumSizeHint().width() + 6 for x in W if x is not None])
            continue
        w = max(head, t.sizeHintForColumn(c) + 8, MIN_COL)
        if has_w: w = max(w, *(x.sizeHint().width() + 8 for x in (t.indexWidget(m.index(r, c)) for r in range(rows)) if x is not None))
        base[c] = w if has_w else min(w, max(MAX_COL, head))      # عمود الزراير مايتقطعش
    free = [c for c in cols if c not in fixed] or cols
    extra = vw - sum(base.values())
    if extra > 0:                                               # نرفع الأعمدة الأصغر الأول لحد ما يتساووا، وبعدها الكل سوا
        lv = sorted(free, key=lambda c: base[c]); k = 0
        while extra > 0 and k < len(lv):
            nxt = base[lv[k + 1]] if k + 1 < len(lv) else None
            need = (nxt - base[lv[k]]) * (k + 1) if nxt is not None else extra
            step = min(extra, need) // (k + 1)
            for c in lv[:k + 1]: base[c] += step
            extra -= step * (k + 1)
            if nxt is None or step == 0 and need > 0: break
            k += 1
        base[lv[-1]] += max(extra, 0)
    t._fitting = True
    try:
        hh.setStretchLastSection(False); hh.setCascadingSectionResizes(False)
        for c in cols:
            if hh.sectionResizeMode(c) not in (QHeaderView.Interactive, QHeaderView.Fixed): hh.setSectionResizeMode(c, QHeaderView.Interactive)
            if hh.sectionSize(c) != base[c]: hh.resizeSection(c, base[c])
    finally:
        t._fitting = False


def _later(t):
    if getattr(t, "_fit_wait", False): return
    t._fit_wait = True
    def run():
        try:
            t._fit_wait = False
            if t.isVisible(): fit_columns(t)
        except RuntimeError: pass                              # الجدول اتقفل
    QTimer.singleShot(0, run)


def _watch(t):
    """أول ما الجدول يظهر: نتابع بياناته وحجمه."""
    t._fit_on = True
    if type(t.itemDelegate()) is QStyledItemDelegate: t.setItemDelegate(CellDelegate(t))
    t.setHorizontalScrollMode(QAbstractItemView.ScrollPerPixel); t.setWordWrap(False)
    def dragged(*_):
        if not getattr(t, "_fitting", False) and QApplication.mouseButtons() & Qt.LeftButton: t._user_sized = True
    t.horizontalHeader().sectionResized.connect(dragged)
    m = t.model()
    if m is not None:
        for sig in (m.modelReset, m.rowsInserted, m.rowsRemoved, m.columnsInserted, m.columnsRemoved): sig.connect(lambda *_, t=t: _later(t))
        tm = QTimer(t); tm.setSingleShot(True); tm.setInterval(150); tm.timeout.connect(lambda t=t: _later(t)); t._fit_timer = tm
        QObject.connect(m, SIGNAL("dataChanged(QModelIndex,QModelIndex,QList<int>)"), tm, SLOT("start()"))   # C++ على طول — مايبطّأش ملء الجداول الكبيرة


# ------------------------------------------------------------------ الصفحات
class PageScroll(QScrollArea):
    """سكرول حوالين الصفحة. الجداول الرئيسية بتاخد أغلب ارتفاع الشاشة حتى لو الشاشة صغيرة، والباقي بالسكرول."""
    def __init__(self, w):
        super().__init__(); self.setObjectName("pagescroll"); self.setFrameShape(QFrame.NoFrame); self.setWidgetResizable(True)
        self.setStyleSheet("QScrollArea#pagescroll{background:transparent;border:none}"); self.viewport().setAutoFillBackground(False)
        self.viewport().setStyleSheet("background:transparent")
        self.setWidget(w); w.setAutoFillBackground(False); self.page = w

    def minimumSizeHint(self): return QSize(200, 160)
    def sizeHint(self): return QSize(900, 600)
    def resizeEvent(self, e): super().resizeEvent(e); self.grow()
    def showEvent(self, e): super().showEvent(e); QTimer.singleShot(0, self.grow)

    def grow(self):
        try:
            tame_combos(self.page); w = self.viewport().width(); wrap_banners(self.page, w); wrap_rows(self.page, w); wrap_frames(self.page, w); wrap_grids(self.page, w); grow_tables(self.page, self.viewport().height())
        except RuntimeError: pass


def add_lazy(tabs, make, title):
    """تاب بيتبني أول ما يتفتح بس (الشاشة أم 11 تاب كانت بتبنيهم كلهم قبل ما تظهر)."""
    w = QWidget(); w._make_tab = make; i = tabs.addTab(w, title)
    if not getattr(tabs, "_lazy_on", False):
        tabs._lazy_on = True; tabs.currentChanged.connect(lambda i: build_tab(tabs, i))
    if i == tabs.currentIndex(): build_tab(tabs, i)


def build_tab(tabs, i):
    """بيبني التاب لو لسه ماتبناش، ويرجّع الودجت الحقيقي."""
    w = tabs.widget(i); make = getattr(w, "_make_tab", None)
    if make is None: return w
    real = make(); cur = tabs.currentIndex(); title, tip = tabs.tabText(i), tabs.tabToolTip(i); was = tabs.blockSignals(True)
    try: tabs.removeTab(i); tabs.insertTab(i, real, title); tabs.setTabToolTip(i, tip); tabs.setCurrentIndex(cur)
    finally: tabs.blockSignals(was)
    w.deleteLater(); regrow(real); return real


def regrow(w):
    """الشاشة اللي حوالين العنصر ده تتظبط من جديد (تاب اتبنى أو اتفتح متأخر)."""
    p = w.parentWidget()
    while p is not None and not isinstance(p, PageScroll): p = p.parentWidget()
    if p is not None: QTimer.singleShot(0, p, p.grow)


def grow_tables(page, h):
    ts = [t for t in page.findChildren(QTableView) if t.isVisibleTo(page) and not isinstance(t.window(), QDialog)]
    seen = {}
    for t in ts: seen.setdefault(t.parentWidget(), []).append(t)
    for t in ts:
        if t.maximumHeight() < 16777215 and not getattr(t, "_grown", False): continue        # ارتفاع متحدد بالقصد
        if not hasattr(t, "_min0"): t._min0 = t.minimumHeight()
        alone = len(ts) == 1
        t.setMinimumHeight(max(t._min0, int(h * (0.62 if alone else 0.45)), 240)); t._grown = True


def wrap_rows(page, width):
    """صف أزرار/فلاتر أعرض من الشاشة بينقسم على صفين (أو أكتر) بدل ما يتقطع."""
    for q in page.findChildren(QLineEdit):
        if "بحث" in (q.placeholderText() or "") and q.minimumWidth() < 190 and q.maximumWidth() > 190: q.setMinimumWidth(190)
    for v in [x for x in page.findChildren(QVBoxLayout)]:
        i = 0
        while i < v.count():
            h = v.itemAt(i).layout(); i += 1
            if not isinstance(h, QHBoxLayout) or h.count() < 2: continue
            own = v.parentWidget(); lost = 0                    # الهوامش اللي بين الصفحة والصف ده
            while own is not None:
                l = own.layout(); m = l.contentsMargins() if l else None
                lost += (m.left() + m.right()) if m else 0
                if own is page: break
                own = own.parentWidget()
            room = width - lost - 8
            if h.minimumSize().width() <= room: continue
            sp = max(h.spacing(), 0); used = 0; cut = None
            for k in range(h.count()):
                w = h.itemAt(k).minimumSize().width()
                if w and used and used + sp + w > room: cut = k; break
                used += (sp if used and w else 0) + w
            if not cut or any(isinstance(h.itemAt(k).widget(), QLabel) and k == cut - 1 for k in range(h.count())) and cut > 1: cut = (cut or 1) - 1 or cut
            if not cut: continue
            nh = QHBoxLayout(); nh.setSpacing(h.spacing())
            while h.count() > cut:
                st = h.stretch(cut); it = h.takeAt(cut)
                if it.widget() is not None: nh.addWidget(it.widget(), st)
                elif it.layout() is not None: nh.addLayout(it.layout(), st)
                else: nh.addStretch(max(st, 1)) if it.expandingDirections() & Qt.Horizontal else nh.addSpacing(it.sizeHint().width())
            if nh.count() > 1 or isinstance(nh.itemAt(0).widget(), QPushButton): nh.addStretch(1)
            v.insertLayout(i, nh)             # والصف الجديد نفسه بيتراجع في اللفة الجاية


def _room(own, page, width):
    lost = 0
    while own is not None:
        l = own.layout(); m = l.contentsMargins() if l else None; lost += (m.left() + m.right()) if m else 0
        if own is page: break
        own = own.parentWidget()
    return width - lost - 8


def wrap_banners(page, width):
    """عنوان الشاشة وجنبه أزرار كتير: على الشاشة الصغيرة الأزرار بتنزل تحت العنوان."""
    for b in page.findChildren(QFrame, "banner"):
        if not getattr(b, "_box", None) or b.minimumSizeHint().width() <= _room(b.parentWidget(), page, width): continue
        h, v = b._box; b._box = None; row = QHBoxLayout(); row.setSpacing(6); ws = [h.itemAt(i).widget() for i in range(h.count()) if h.itemAt(i).widget() is not None]
        for w in ws: h.removeWidget(w); row.addWidget(w)
        row.addStretch(1); v.addLayout(row); wrap_rows(b, _room(b.parentWidget(), page, width))


def wrap_frames(page, width):
    """كارت كل عناصره في صف واحد أعرض من الشاشة: بيتقسم صفوف."""
    for x in page.findChildren(QFrame):
        h = x.layout()
        if type(h) is not QHBoxLayout or h.count() < 4 or x.objectName() == "banner": continue
        room = _room(x, page, width)
        if h.minimumSize().width() <= room: continue
        its = [(h.itemAt(i).widget(), h.stretch(i)) for i in range(h.count()) if h.itemAt(i).widget() is not None or h.itemAt(i).layout() is not None]
        if any(w is None for w, _ in its): continue
        m, sp = h.contentsMargins(), max(h.spacing(), 4)
        while h.count(): h.takeAt(0)
        QWidget().setLayout(h); v = QVBoxLayout(x); v.setContentsMargins(m); v.setSpacing(6); row = None; used = 0
        for k, (w, st) in enumerate(its):
            need = max(w.minimumSizeHint().width(), w.minimumWidth()) + sp
            if isinstance(w, QLabel) and w.minimumSizeHint().width() > room: w.setWordWrap(True); need = room // 2
            nxt = max(its[k + 1][0].minimumSizeHint().width(), its[k + 1][0].minimumWidth()) if isinstance(w, QLabel) and k + 1 < len(its) else 0      # العنوان مايتفصلش عن خانته
            if row is None or used and used + need + nxt > room:
                if row is not None: row.addStretch(1)
                row = QHBoxLayout(); row.setSpacing(sp); v.addLayout(row); used = 0
            row.addWidget(w, st); used += need
        row.addStretch(1)


def wrap_grids(page, width):
    """صف فلاتر (العنوان فوق والخانة تحته) أعرض من الشاشة: بيتقسم على صفين — والكلام الطويل بينزل سطر."""
    for g in page.findChildren(QGridLayout):
        if g.rowCount() != 2 or g.columnCount() < 5 or getattr(g, "_cut", False): continue
        n = g.columnCount(); cell = [(g.itemAtPosition(0, c), g.itemAtPosition(1, c)) for c in range(n)]
        if any(a is None or b is None or not isinstance(a.widget(), QLabel) or b.widget() is None for a, b in cell): continue
        room = _room(g.parentWidget(), page, width)
        if g.minimumSize().width() <= room: continue
        ws = [(a.widget(), b.widget()) for a, b in cell]; sp = max(g.horizontalSpacing(), 6); need = [max(x.minimumSizeHint().width(), x.minimumWidth(), y.minimumSizeHint().width(), y.minimumWidth()) + sp for x, y in ws]
        per = n
        while per > 2 and sum(max(need[c::per]) for c in range(per)) > room: per -= 1
        per = max(per, 2)
        for x, y in ws: g.removeWidget(x); g.removeWidget(y)
        for c in range(n): g.setColumnStretch(c, 1 if c < per else 0)
        for k, (x, y) in enumerate(ws): g.addWidget(x, k // per * 2, k % per); g.addWidget(y, k // per * 2 + 1, k % per)
        g._cut = True; page._grids = getattr(page, "_grids", []) + [g]
    for x in page.findChildren(QLabel):
        if not x.wordWrap() and len(x.text()) > 40 and x.minimumSizeHint().width() > _room(x.parentWidget(), page, width): x.setWordWrap(True)


def page(w): return PageScroll(w)


def tab_rows(tabs, per=7):
    """تابات كتير: بتتعرض في صفين ظاهرين كلهم بدل ما تستخبى ورا السهم. بترجّع الصف اللي يتحط فوق التابات."""
    from PySide6.QtWidgets import QButtonGroup, QGridLayout, QSizePolicy
    w = QWidget(); g = QGridLayout(w); g.setContentsMargins(0, 0, 0, 0); g.setSpacing(4); bg = QButtonGroup(w); bg.setExclusive(True); w.b = []
    for i in range(tabs.count()):
        b = QPushButton(tabs.tabText(i)); b.setCheckable(True); b.setCursor(Qt.PointingHandCursor); b.setSizePolicy(QSizePolicy.Ignored, QSizePolicy.Fixed); b.setToolTip(tabs.tabText(i)); bg.addButton(b, i); g.addWidget(b, i // per, i % per); w.b.append(b)
        b.setStyleSheet("QPushButton{background:#EEF2F7;color:#334155;border:1px solid #D5DCE6;border-radius:8px;padding:7px 2px;font-weight:bold;font-size:10pt}QPushButton:checked{background:#7A1026;color:#FFFFFF;border-color:#7A1026}")
    for c in range(per): g.setColumnStretch(c, 1)
    bg.idClicked.connect(tabs.setCurrentIndex); tabs.currentChanged.connect(lambda i: w.b[i].setChecked(True)); w.b[tabs.currentIndex()].setChecked(True); tabs.tabBar().hide(); return w


# ------------------------------------------------------------------ النوافذ المنبثقة
def fit_dialog(d):
    if getattr(d, "_fit_done", False) or isinstance(d, (QMessageBox, QFileDialog, QInputDialog, QProgressDialog)): return
    d._fit_done = True; lay = d.layout(); scr = d.screen() or QApplication.primaryScreen()
    if lay is None or scr is None or d.windowState() & Qt.WindowFullScreen: return
    av = scr.availableGeometry(); mh, mw = av.height() - 44, av.width() - 16; tame_combos(d)
    hint, mn = lay.sizeHint(), lay.totalMinimumSize()
    want = QSize(max(d.width(), min(hint.width(), mw)), max(d.height(), min(hint.height(), mh)))
    small = [t for t in d.findChildren(QTableView) if t.minimumHeight() < 220 and t.maximumHeight() == 16777215]
    for t in small: t.setMinimumHeight(220)                     # جدول البنود جوه النافذة مايبقاش شريط صغير
    lay.invalidate(); lay.activate(); mn = lay.totalMinimumSize()
    if mn.height() > mh or mn.width() > mw or hint.height() > mh:
        foot = None
        if isinstance(lay, QVBoxLayout) and lay.count() > 1:    # صف الأزرار الأخير يفضل ثابت تحت
            it = lay.itemAt(lay.count() - 1); x, l = it.widget(), it.layout()
            if isinstance(x, QDialogButtonBox) or (isinstance(l, QHBoxLayout) and any(isinstance(l.itemAt(i).widget(), QPushButton) for i in range(l.count()))):
                foot = x or l; lay.takeAt(lay.count() - 1)
        inner = QWidget(); inner.setObjectName("dlginner"); m = lay.contentsMargins()
        inner.setLayout(lay)                                    # بينقل كل العناصر معاه
        sc = QScrollArea(); sc.setObjectName("dlgscroll"); sc.setFrameShape(QFrame.NoFrame); sc.setWidgetResizable(True); sc.setWidget(inner)
        out = QVBoxLayout(d); out.setContentsMargins(0, 0, 0, 0); out.setSpacing(0); out.addWidget(sc, 1)
        if foot is not None:
            f = QHBoxLayout(); f.setContentsMargins(m.left(), 8, m.right(), 10); out.addLayout(f)
            f.addWidget(foot) if isinstance(foot, QWidget) else f.addLayout(foot)
        er = getattr(d, "err", None)                           # سبب رفض الحفظ كان بينزل آخر الفورمة ومابيبانش: مكانه فوق زرار الحفظ
        if foot is not None and isinstance(er, QLabel) and inner.isAncestorOf(er): er.setWordWrap(True); er.setContentsMargins(m.left(), 2, m.right(), 2); out.insertWidget(1, er)
        d._fit_scroll = sc
        if d.maximumHeight() < 16777215: d.setMaximumHeight(max(d.maximumHeight(), 200))
        d.setMinimumSize(min(d.minimumWidth(), mw), min(d.minimumHeight(), mh))
    d.setMinimumSize(min(d.minimumWidth(), mw), min(d.minimumHeight(), mh))
    d.resize(min(want.width(), mw), min(want.height(), mh))
    g = d.frameGeometry()
    if not av.contains(g): d.move(max(av.left() + 4, min(d.x(), av.right() - d.width() - 4)), max(av.top() + 4, min(d.y(), av.bottom() - d.height() - 36)))


# ------------------------------------------------------------------ المراقب العام
_SAVE = ("حفظ", "تسجيل", "متابعة", "تأكيد", "تطبيق")


def _in_table(w):
    while w is not None:
        if isinstance(w, QAbstractItemView): return True
        w = w.parentWidget()
    return False


_AR = {"ok": "تمام", "cancel": "إلغاء", "yes": "نعم", "no": "لا", "close": "إغلاق", "save": "حفظ", "apply": "تطبيق", "open": "فتح"}


def _arabic(d):
    """أزرار النوافذ الجاهزة (رسالة / سؤال / خانة واحدة) بالعربي ومن اليمين."""
    if not isinstance(d, (QMessageBox, QInputDialog)): return
    d.setLayoutDirection(Qt.RightToLeft)
    for b in d.findChildren(QPushButton):
        t = _AR.get(b.text().replace("&", "").strip().lower())
        if t: b.setText(t)


def enter(o):
    """Enter في أي نافذة (طلب المستخدم 1-1-2027): بينقل للخانة اللي بعدها، وفي آخر خانة بيحفظ.
    المستندات اللي فيها جدول أصناف: بينقل بس ومابيحفظش. خانات البحث والباركود ليها شغلها فبتتساب. True = اتعامل معاه."""
    d = o.window()
    if not isinstance(d, QDialog) or isinstance(d, (QMessageBox, QFileDialog, QInputDialog)) or _in_table(o): return False
    w = o.parentWidget() if isinstance(o, QLineEdit) and isinstance(o.parentWidget(), (QComboBox, QAbstractSpinBox)) else o
    if isinstance(w, QLineEdit) and w.receivers(SIGNAL("returnPressed()")): return False
    btn = [b for b in d.findChildren(QPushButton) if b.isVisible() and b.isEnabled()]
    if any(b.isDefault() for b in btn): return False
    l, n = [], d.nextInFocusChain()
    while n is not None and n is not d and len(l) < 500:
        if isinstance(n, (QLineEdit, QAbstractSpinBox, QComboBox)) and not isinstance(n.parentWidget(), (QComboBox, QAbstractSpinBox)) and n.isVisible() and n.isEnabled() \
                and n.focusPolicy() & Qt.TabFocus and not (hasattr(n, "isReadOnly") and n.isReadOnly()) and not _in_table(n): l.append(n)
        n = n.nextInFocusChain()
    if w not in l: return False
    if isinstance(w, QAbstractSpinBox): w.interpretText()
    i = l.index(w) + 1
    if i < len(l):
        l[i].setFocus(Qt.TabFocusReason)
        if hasattr(l[i], "selectAll"): l[i].selectAll()
        return True
    if any(t.isVisible() for t in d.findChildren(QTableWidget)): return True
    b = next((b for k in ("primary", "green") for b in btn if b.objectName() == k and any(x in b.text() for x in _SAVE)), None)
    if b is not None: b.setFocus(); QTimer.singleShot(0, b, b.click)          # بعد ما الضغطة تخلص: الحفظ ممكن يقفل النافذة
    return True


def f2_target(w):
    """أقرب F2 للمكان اللي واقفين فيه: الجدول/التاب ← الشاشة ← البرنامج."""
    key = QKeySequence(Qt.Key_F2)
    while w is not None:
        l = [x for x in w.findChildren(QShortcut, options=Qt.FindDirectChildrenOnly) if x.key() == key and x.isEnabled()]
        if l: return next((x for x in l if getattr(x, "_tbl", None) is not None and x._tbl.isVisible()), l[0])
        w = None if w.isWindow() else w.parentWidget()
    return None


POPUP = {"QComboBoxPrivateContainer": "QWidget{background:white;color:#0F172A} QAbstractItemView{border:1px solid #CBD5E1;outline:0;selection-background-color:#7A1026;selection-color:white}",
         "QCalendarPopup": "QWidget{background:white;color:#0F172A} QAbstractItemView{selection-background-color:#7A1026;selection-color:white;alternate-background-color:#F1F5F9} QToolButton{background:white;color:#0F172A;border:none;padding:4px 8px} QToolButton:hover{background:#E2E8F0;border-radius:4px}",
         "QMenu": "QMenu{background:white;color:#0F172A}"}


def calendar_look(o):
    """الأسبوع من السبت، والجمعة بس بالأحمر."""
    o.setLocale(QLocale("ar_AE")); o.setFirstDayOfWeek(Qt.Saturday); o.setMinimumSize(400, 236)
    for n in range(1, 8): f = QTextCharFormat(); f.setForeground(QColor("#DC2626" if n == 5 else "#0F172A")); o.setWeekdayTextFormat(Qt.DayOfWeek(n), f)


def popup_look(o, cls):
    """القوايم المنسدلة والتقويم: أبيض دايمًا وجوه الشاشة — خلفية الصفحة الشفافة كانت بتوصلهم فبيطلعوا سود ومش مقروئين."""
    if not o.property("_pop"): o.setProperty("_pop", True); o.setStyleSheet(POPUP[cls] + (o.styleSheet() if cls == "QMenu" else ""))
    def inside():
        if cls == "QCalendarPopup": o.resize(o.sizeHint().expandedTo(QSize(404, 240)))
        g = o.screen().availableGeometry(); r = o.frameGeometry(); x, y = max(g.left(), min(r.x(), g.right() - r.width())), max(g.top(), min(r.y(), g.bottom() - r.height()))
        if (x, y) != (r.x(), r.y()): o.move(x, y)
    if cls == "QCalendarPopup": QTimer.singleShot(0, o, inside)


AR_NUM = str.maketrans("٠١٢٣٤٥٦٧٨٩", "0123456789")
_SEC = {QDateTimeEdit.DaySection: "d", QDateTimeEdit.MonthSection: "m", QDateTimeEdit.YearSection: "y"}


def _date_later(d, x, now=False):
    """بيغيّر التاريخ وانت بتكتب، والشاشة بتتحدّث مرة واحدة لما تخلّص (مش مع كل رقم)."""
    old = d.date(); d.blockSignals(True); d.setDate(x); d.blockSignals(False); tm = getattr(d, "_date_tm", None)
    if tm is None:
        tm = d._date_tm = QTimer(d); tm.setSingleShot(True); tm.setInterval(700); d._told = old
        tm.timeout.connect(lambda: d.date() != d._told and (setattr(d, "_told", d.date()), d.dateChanged.emit(d.date()), d.userDateChanged.emit(d.date())))
    if not tm.isActive(): d._told = old
    tm.stop(); tm.start(0 if now else 700)


def type_date(d, ev):
    """كتابة التاريخ بالأرقام: 21122026 أو 21/12/2026 أو 5/3/26 أو اليوم بس. (الخانة كانت بتتعلّم كلها بالضغطة وبترفض أي رقم.)"""
    if d.isReadOnly() or not d.isEnabled(): return False
    if ev.matches(QKeySequence.Paste):
        m = re.search(r"(\d{1,4})\D(\d{1,2})\D(\d{1,4})", QGuiApplication.clipboard().text().translate(AR_NUM))
        if m:
            a, b, c = map(int, m.groups()); a, c = (c, a) if a > 31 else (a, c); x = QDate(c + 2000 if c < 100 else c, b, a)
            if x.isValid(): _date_later(d, x, True)
        d._typed = None; return True
    t = ev.text().translate(AR_NUM)
    if ev.modifiers() & (Qt.ControlModifier | Qt.AltModifier) or len(t) != 1 or t not in "0123456789/-.":
        if ev.key() not in (Qt.Key_Shift, Qt.Key_Control, Qt.Key_Alt): d._typed = None
        return False
    secs = [d.sectionAt(i) for i in range(d.sectionCount())]
    if any(s not in _SEC for s in secs) or "MMM" in d.displayFormat(): return False
    st = getattr(d, "_typed", None)
    if st is None:
        le = d.lineEdit(); whole = le.selectedText() == le.text() or le.text() == d.specialValueText()
        st = d._typed = {"i": 0 if whole or d.currentSection() not in secs else secs.index(d.currentSection()), "buf": "", "got": {}}
    if t in "/-.":
        if not st["buf"]: return True
        done = True
    else:
        st["buf"] += t; k = _SEC[secs[st["i"]]]; n = int(st["buf"])
        done = len(st["buf"]) == 4 or (len(st["buf"]) == 2 and n not in (19, 20)) if k == "y" else len(st["buf"]) == 2 or n > (3 if k == "d" else 1)
    k = _SEC[secs[st["i"]]]; n = int(st["buf"])
    if done or k != "y":
        if n: st["got"][k] = n + 2000 if k == "y" and n < 100 else n
        base = QDate.currentDate() if d.specialValueText() and d.date() == d.minimumDate() else d.date(); g = st["got"]
        y, mo = g.get("y", base.year()), min(g.get("m", base.month()), 12); _date_later(d, QDate(y, mo, min(g.get("d", base.day()), QDate(y, mo, 1).daysInMonth())), done and st["i"] == len(secs) - 1)
    if done: st["i"] += 1; st["buf"] = ""
    if st["i"] >= len(secs): d._typed = None; d.setSelectedSection(secs[0])
    else: d.setSelectedSection(secs[st["i"]])
    return True


class _Watcher(QObject):
    def eventFilter(self, o, ev):
        k = ev.type()
        if k == QEvent.Type.Show:
            if isinstance(o, QTableView) and not isinstance(o.parentWidget(), QCalendarWidget):
                if not getattr(o, "_fit_on", False): _watch(o)
                _later(o)
            elif isinstance(o, QDialog):
                _arabic(o)
                try: fit_dialog(o)
                except Exception: pass
            elif isinstance(o, QComboBox): smart_combo(o)
            elif isinstance(o, QWidget) and o.isWindow() and o.metaObject().className() in POPUP: popup_look(o, o.metaObject().className())
            elif isinstance(o, QWidget) and isinstance(o.parentWidget(), QStackedWidget): regrow(o)      # تاب جوه الشاشة اتفتح: صفوفه بتتقسم على قد العرض
            elif isinstance(o, QCalendarWidget): calendar_look(o)       # شهور وأيام بالعربي بأرقام 1 2 3
        elif k in (QEvent.Type.MouseButtonDblClick, QEvent.Type.MouseButtonRelease) and isinstance(o, QLineEdit) and isinstance(o.parentWidget(), QAbstractSpinBox) \
                and not isinstance(o.parentWidget(), QDateTimeEdit) and not o.isReadOnly():
            if k == QEvent.Type.MouseButtonDblClick or getattr(o, "_fresh", False): o._fresh = False; QTimer.singleShot(0, o, o.selectAll)     # أول ضغطة = الرقم كله متعلّم، فالكتابة تستبدله
        elif k == QEvent.Type.FocusIn and isinstance(o, QAbstractSpinBox) and not isinstance(o, QDateTimeEdit) and o.lineEdit() is not None:
            o.lineEdit()._fresh = ev.reason() == Qt.MouseFocusReason
        elif k in (QEvent.Type.ShortcutOverride, QEvent.Type.KeyPress) and ev.key() == Qt.Key_F2 and isinstance(o, QWidget) and not ev.modifiers():
            sc = f2_target(o)                                   # F2 كان متسجّل في الشاشة وفي البرنامج مع بعض فمابيعملش حاجة
            if sc is None: return False
            if k == QEvent.Type.ShortcutOverride: ev.accept(); return True
            sc.activated.emit(); return True
        elif k in (QEvent.Type.FocusIn, QEvent.Type.MouseButtonPress) and isinstance(o if k == QEvent.Type.FocusIn else o.parent(), QDateEdit): (o if k == QEvent.Type.FocusIn else o.parent())._typed = None
        elif k == QEvent.Type.KeyPress and isinstance(o, QDateEdit) and ev.key() not in (Qt.Key_Return, Qt.Key_Enter) and type_date(o, ev): return True
        elif k == QEvent.Type.KeyPress and ev.key() in (Qt.Key_Return, Qt.Key_Enter) and isinstance(o, (QLineEdit, QAbstractSpinBox, QComboBox)):
            return enter(o)
        elif k == QEvent.Type.Resize:
            if isinstance(o, QTableView) and getattr(o, "_fit_on", False): _later(o)
        elif k == QEvent.Type.Wheel:                             # العجلة فوق قايمة/رقم/تاريخ تحرّك الصفحة، ماتغيّرش القيمة بالغلط
            if isinstance(o, (QComboBox, QAbstractSpinBox, QSlider)): ev.ignore(); return True
        return False


def install(app):
    QLocale.setDefault(QLocale("en_US"))                         # ويندوز العربي كان بيقلب الأرقام ٣٫٢٥ ويبلع العلامة العشرية وقت الكتابة
    app._fit = _Watcher(app); app.installEventFilter(app._fit)
