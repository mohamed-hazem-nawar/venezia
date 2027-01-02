"""أزرار «معاينة / تعديل / مسح» لكل جدول في البرنامج — نفس المكان ونفس الشكل، وبصلاحية لكل شاشة.
اللي مالوش صلاحية بيلاقي الزرار مكانه بس مقفول وبيقول له ليه."""
import html
from PySide6.QtCore import Qt, QDate, QTimer
from PySide6.QtWidgets import (QDialog, QVBoxLayout, QHBoxLayout, QFormLayout, QLabel, QLineEdit, QPlainTextEdit, QComboBox, QDateEdit, QDoubleSpinBox, QSpinBox, QCheckBox, QTableView, QTableWidget,
                               QWidget, QInputDialog, QMenu, QAbstractItemView)
from .. import records as R
from . import theme, cycle_widgets as cw

LOCK = "مالكش صلاحية {0} في «{1}» — المدير بيفتحها من «المستخدمين والصلاحيات»"
# نوع الشاشة الداخلية (تاب) → الجدول اللي صفوفها منه
TAB_TABLE = {"_MovesTab": "stock_moves", "_BinCardTab": "stock_moves", "_ItemMovementTab": "stock_moves", "_CustodyTab": "custodies", "_BalancesTab": "items", "InternalTab": "stock_moves", "_PenaltyEntryTab": "penalty_entries", "CashboxReceiptWidget": "cashbox_receipts",
             "CheckoutPage": "employee_effects"}
ATTR_TABLE = {("LeaveSheetPage", "rt"): "leave_reconciles", ("LeaveSheetPage", "t"): "employee_effects", ("LeaveSheetPage", "yt"): "", ("ListTab", "t"): "", ("MatchTab", "t"): "", ("BulkTab", "t"): "", ("WarehousePage", "t1"): "permits", ("PricesPage", "lt"): "price_log", ("ShiftsPage", "del_t"): "employee_shift_days",
              ("ShiftsPage", "nt"): "employees", ("MovementAbsencePage", "bt"): "employees", ("MovementAbsencePage", "t"): "employee_effects", ("PenaltiesPage", "agg_t"): "employees", ("PenaltiesPage", "rem_t"): "employees",
              ("EntitlementsPage", "t"): "employees", ("EntitlementsPage", "pt"): "", ("ExportPriceListPage", "miss"): ""}


RO_ATTRS = {("ShiftsPage", "nt"), ("ShiftsPage", "del_t"), ("MovementAbsencePage", "bt"), ("PenaltiesPage", "agg_t"), ("PenaltiesPage", "rem_t")}
RO_TABS = ("_GroupReportTab", "StatementTab", "DailyTab")      # تقارير محسوبة: معاينة بس من غير تعديل ومسح


class RecordView(QDialog):
    """معاينة أي سجل: البيانات + السطور + سجل التعديلات + طباعة."""
    def __init__(self, info, parent=None):
        super().__init__(parent); self.i = info; self.setLayoutDirection(Qt.RightToLeft); self.setWindowTitle(f"معاينة — {info['kind']}"); self.resize(820 if info["lines"] else 620, 560)
        v = QVBoxLayout(self); v.addWidget(cw.banner(f"{info['kind']}", info["title"]))
        f = QFormLayout(); f.setHorizontalSpacing(24); f.setVerticalSpacing(7)
        for a, b in info["pairs"]:
            l = QLabel(b); l.setWordWrap(True); l.setAlignment(Qt.AlignRight | Qt.AlignAbsolute | Qt.AlignVCenter); l.setTextInteractionFlags(Qt.TextSelectableByMouse); l.setStyleSheet("font-weight:600;background:transparent"); k = QLabel(a); k.setStyleSheet(f"color:{theme.MUTED};background:transparent"); f.addRow(k, l)
        v.addLayout(f)
        if info["lines"]:
            t = cw.table(info["heads"]); cw.fill(t, [dict(enumerate(r)) for r in info["lines"]], [(i, "") for i in range(len(info["heads"]))]); v.addWidget(t, 1); self.t = t
        if info["history"]:
            v.addWidget(theme.h2("سجل التعديلات"))
            for h in info["history"]:
                l = QLabel(f"{h['at']} — {h['user']}: {h['details']}"); l.setWordWrap(True); l.setStyleSheet("color:#92400E;background:transparent"); v.addWidget(l)
        if not info["lines"]: v.addStretch()
        b = QHBoxLayout(); b.addStretch(); b.addWidget(theme.btn("🖨 طباعة", "", self.print_)); b.addWidget(theme.btn("إغلاق", "primary", self.accept)); v.addLayout(b)

    def print_(self):
        from . import table_tools as tt
        i = self.i; tt.print_html(self, f"{i['kind']} {i['title']}"[:80], cw.document_html(i["kind"], i["title"], i["pairs"], i["heads"], i["lines"]))


class RowView(RecordView):
    """صف في تقرير مجمّع: بيتعرض ككارت."""
    def __init__(self, title, pairs, parent=None): super().__init__(dict(kind=title, title=next((b for _a, b in pairs if b), ""), pairs=[p for p in pairs if p[1]], heads=[], lines=[], history=[]), parent)


class RecordForm(QDialog):
    """تعديل أي سجل: الخانات المسموحة بس، والمقفول مكتوب ليه."""
    def __init__(self, info, user, parent=None):
        super().__init__(parent); self.i = info; self.user = user; self.w = {}; self.setLayoutDirection(Qt.RightToLeft); self.setWindowTitle(f"تعديل — {info['kind']}"); self.setMinimumWidth(520)
        v = QVBoxLayout(self); v.addWidget(cw.banner(f"✏️ تعديل {info['kind']}", info["title"], color="#B45309")); f = QFormLayout(); f.setVerticalSpacing(9)
        for x in info["fields"]:
            k, val, o = x["kind"], x["value"], x["options"]
            if k == R.L: w = QPlainTextEdit(str(val)); w.setFixedHeight(64)
            elif k == R.B: w = QCheckBox("نعم"); w.setChecked(bool(val))
            elif k == R.N: w = QDoubleSpinBox(); w.setButtonSymbols(QDoubleSpinBox.NoButtons); w.setRange(0, 1e12); w.setDecimals(4 if isinstance(val, float) and round(val, 2) != val else 2); w.setGroupSeparatorShown(True); w.setValue(float(val or 0))
            elif k == R.I: w = QSpinBox(); w.setButtonSymbols(QSpinBox.NoButtons); w.setRange(0, 2_000_000_000); w.setValue(int(val or 0))
            elif k == R.D: w = QLineEdit("/".join(reversed(str(val).split("-"))) if val else ""); w.setPlaceholderText("يوم/شهر/سنة  مثلاً 29/12/2026")
            elif o: w = QComboBox(); w.setEditable(True); w.addItems([str(y) for y in o]); w.setCurrentText(str(val))
            else: w = QLineEdit(str(val))
            self.w[x["key"]] = w; f.addRow(x["label"] + (" *" if x["need"] else ""), w)
        v.addLayout(f)
        if info["group"] == 3: v.addWidget(theme.hint("المبلغ والكمية مقفولين هنا: مستند متسجّل. لو فيهم غلط ألغي المستند (بينزل «المحذوفات») واعمل واحد صح."))
        self.err = QLabel(""); self.err.setWordWrap(True); self.err.setStyleSheet("color:#DC2626;font-weight:bold"); v.addWidget(self.err)
        b = QHBoxLayout(); b.addStretch(); b.addWidget(theme.btn("إلغاء", "", self.reject)); b.addWidget(theme.btn("💾 حفظ التعديل", "primary", self.save)); v.addLayout(b)

    def values(self):
        g = lambda w: w.toPlainText() if isinstance(w, QPlainTextEdit) else w.isChecked() if isinstance(w, QCheckBox) else w.value() if isinstance(w, (QDoubleSpinBox, QSpinBox)) else w.currentText() if isinstance(w, QComboBox) else w.text()
        return {k: g(w) for k, w in self.w.items()}

    def save(self):
        try: self.n = R.update(self.i["table"], self.i["id"], self.values(), self.user.username); self.accept()
        except ValueError as e: self.err.setText(str(e))


# ------------------------------------------------------------------ النوافذ الأصلية للسجلات اللي ليها شاشة تعديل كاملة
def _own_view(page, user, table, rid):
    if table == "deliveries":
        from .deliveries_page import DeliveryView; return DeliveryView(rid, page)
    if table == "permits":
        from .permits_page import PermitEditor
        from .. import cycle as cy; return PermitEditor(user, rid, page, _channel(rid), readonly=True)


def _channel(pid):
    from .. import db; from ..models import Permit
    with db.session() as s: return s.get(Permit, pid).channel or "local"


def _own_edit(page, user, table, rid, info):
    if table == "customers":
        from .. import db; from ..models import Customer
        with db.session() as s: exp = s.get(Customer, rid).kind == "export"
        if not exp:
            from .customers_page import CustomerDialog; return CustomerDialog(page, rid)
        from .export_pages import AgentDialog; return AgentDialog(page, rid)
    if table == "employees":                                    # نفس فورمة الدليل — كانت فورمة تانية من غير مراجعة للأرقام
        from .hr_pages import EmployeeDialog; return EmployeeDialog(page, emp_id=rid, user=user)
    if table == "users":
        from .admin_pages import UserDialog; return UserDialog(page, rid)
    if table == "permits":
        from .. import db, cycle as cy; from ..models import Permit
        with db.session() as s: st = s.get(Permit, rid).status
        if st in (cy.P_DRAFT, cy.P_REJECTED):
            from .permits_page import PermitEditor; return PermitEditor(user, rid, page, _channel(rid))


# ------------------------------------------------------------------ الأفعال
class Actions:
    def __init__(self, page, t, screen, user, table="", perm="", own=None): self.page, self.t, self.screen, self.user, self.table, self.perm = page, t, screen, user, table, perm or screen; self.own = own

    # ---- الصف اللي واقفين عليه
    def row(self):
        t = self.t
        if isinstance(t, QTableWidget):
            ch = [r for r in range(t.rowCount()) if t.item(r, 0) and t.item(r, 0).data(Qt.CheckStateRole) is not None and t.item(r, 0).checkState() == Qt.Checked]
            if len(ch) == 1: return ch[0]
        elif hasattr(t.model(), "mapFromSource") and hasattr(t.model().sourceModel(), "checked"):      # دليل الأصناف: المتعلّم بالمربع
            src = t.model().sourceModel(); ch = [r for r, x in enumerate(src.rows) if x[0] in src.checked] if src.checked else []
            ch = [r for r in (t.model().mapFromSource(src.index(r, 0)).row() for r in ch) if r >= 0]
            if len(ch) == 1: return ch[0]
        sel = t.selectionModel().selectedIndexes() if t.selectionModel() else []
        return t.currentIndex().row() if t.currentIndex().isValid() and (not sel or t.currentIndex() in sel) else (sel[0].row() if sel else -1)

    def heads(self): m = self.t.model(); return [R.clean_head(m.headerData(c, Qt.Horizontal)) for c in range(m.columnCount())]
    def cells(self, r): m = self.t.model(); return ["" if (x := m.index(r, c).data()) is None else str(x) for c in range(m.columnCount())]

    def rid(self, r):
        t = self.t
        if isinstance(t, QTableWidget):
            it = t.item(r, 0); d = it.data(Qt.UserRole) if it else None; data = getattr(t, "_data", None)
            if data is None and isinstance(getattr(self.own, "rows", None), list): data = self.own.rows      # الشاشة ماليا الجدول بإيدها وحافظة صفوفها
            if d is None:                                      # جداول بتحط الرقم في عمود تاني
                d = next((t.item(r, c).data(Qt.UserRole) for c in range(min(4, t.columnCount())) if t.item(r, c) and t.item(r, c).data(Qt.UserRole) is not None), None)
            if data is not None and r < len(data) and isinstance(data[r], dict):
                x = data[r]; k = "move_id" if self.table == "stock_moves" and "move_id" in x else "sd_id" if "sd_id" in x else "effect_id" if "effect_id" in x else "id"
                if x.get(k) is not None: return x[k]
                if self.table == "stock_moves" and str(x.get("number", "")).isdigit(): return int(x["number"])
            return d if isinstance(d, int) else None
        try: src = t.model().mapToSource(t.model().index(r, 0)).row(); return t.model().sourceModel().rows[src][0]
        except Exception: return None

    def record(self, r): return R.resolve(self.screen, self.heads(), self.cells(r), self.rid(r), self.table)

    def pick(self):
        r = self.row()
        if r < 0 or r >= self.t.model().rowCount(): theme.info(self.page, "علّم سطر واحد بالمربع (أو دوس عليه) وبعدين الزرار."); return None
        return r

    # ---- الصلاحية
    def allowed(self, act, table=None):
        table = table or self.table or R.BY_SCREEN.get(self.screen, "")
        legacy = None
        from .. import services as sv
        old = {"customers": "customers", "items": "items", "users": "users"}.get(table)
        if old and sv.has_perm(self.user, old): legacy = True
        return R.can_act(self.user, self.perm, act, legacy)

    def refresh(self):
        w = self.t.parentWidget()
        while w is not None:
            for n in ("reload", "refresh"):
                if callable(getattr(w, n, None)):
                    try: getattr(w, n)()
                    except TypeError: pass
                    return
            if w is self.page: return
            w = w.parentWidget()

    # ---- الشاشات اللي ليها نافذتها وباسوردها: بنستعملها زي ما هي
    def _page_way(self, table, act, rid):
        fn = {("items", R.EDIT): "edit_one", ("items", R.DELETE): "delete_one", ("customers", R.DELETE): "_delete"}.get((table, act)); p = self.page
        if fn and callable(getattr(p, fn, None)):
            was = getattr(p, "can_edit", None); p.can_edit = True
            try: getattr(p, fn)(rid)
            finally: p.can_edit = was
            return True
        if table == "items":
            from .items_page import ask_password
            return not ask_password(p, self.user, f"{act} صنف", pw_key="item_edit_pw_hash")
        if table == "customers" and callable(getattr(p, "_check_pw", None)): return not p._check_pw()
        return False

    def augment(self, row, acts):
        """عمود الإجراءات: معاينة ← تعديل ← طباعة… ← مسح، والمقفول بيبان رمادي."""
        table = self.table or R.BY_SCREEN.get(self.screen, "")
        if not table or R.SPEC[R.BY_TABLE[table]][0] == 4: return acts
        has = {k: f for k, f in acts if isinstance(k, str)}; rid = row.get("id")
        def here(fn):
            def go():
                for r in range(self.t.rowCount()):
                    if self.rid(r) == rid: self.t.setCurrentCell(r, 0); fn(r); return
            return go
        def gate(act, own, fn):
            if not self.allowed(act): return lambda: theme.warn(self.page, LOCK.format(act, self.perm))
            return own or here(fn)
        grey = lambda ic, name: (ic, "#94A3B8", f"🔒 {name} — محتاج صلاحية")
        ed, rm = self.allowed(R.EDIT), self.allowed(R.DELETE)
        out = [("view", has.get("view") or here(self.view)), ("edit" if ed else grey("edit", "تعديل"), gate(R.EDIT, has.get("edit"), self.edit))]
        out += [(k, f) for k, f in acts if k not in ("view", "edit", "delete") and f is not None]
        return out + [("delete" if rm else grey("trash", "مسح"), gate(R.DELETE, has.get("delete"), self.remove))]

    # ---- الأزرار
    def _hook(self, name, r, act=""):
        """التاب اللي ليه معاينة/تعديل/إلغاء بتاعه (إذن بكذا سطر)."""
        fn = getattr(self.own, name, None)
        if not callable(fn): return False
        if act and not self.allowed(act): theme.warn(self.page, LOCK.format(act, self.perm)); return True
        try: fn(self.rid(r))
        except ValueError as e: theme.warn(self.page, str(e))
        return True

    def view(self, r=None):
        r = self.pick() if r is None else r
        if r is None or self._hook("rec_view", r): return
        try:
            rec = self.record(r)
            if not rec: RowView(self.screen, list(zip(self.heads(), self.cells(r))), self.page).exec(); return
            (_own_view(self.page, self.user, *rec) or RecordView(R.info(*rec), self.page)).exec()
        except ValueError as e: theme.warn(self.page, str(e))

    def _rw(self, r, act):
        rec = self.record(r)
        if not rec: theme.info(self.page, "الصف ده مجموع أو تقرير — معاينة بس."); return None
        if not (R.writable(self.screen, rec[0]) or rec[0] == self.table): theme.info(self.page, f"السجل ده بيتعدّل ويتمسح من شاشته الأصلية — هنا معاينة بس.\n\n{R.info(*rec)['kind']}: {R.info(*rec)['title']}"); return None
        if not self.allowed(act, rec[0]): theme.warn(self.page, LOCK.format(act, self.perm)); return None
        return rec

    def edit(self, r=None):
        r = self.pick() if r is None else r
        if r is None or self._hook("rec_edit", r, R.EDIT): return
        try:
            rec = self._rw(r, R.EDIT)
            if not rec: return
            i = R.info(*rec)
            if i["no_edit"]: theme.warn(self.page, i["no_edit"]); return
            if self._page_way(rec[0], R.EDIT, rec[1]): return
            if (_own_edit(self.page, self.user, *rec, i) or RecordForm(i, self.user, self.page)).exec(): self.refresh()
        except ValueError as e: theme.warn(self.page, str(e))

    def remove(self, r=None):
        r = self.pick() if r is None else r
        if r is None or self._hook("rec_remove", r, R.DELETE): return
        try:
            rec = self._rw(r, R.DELETE)
            if not rec: return
            i = R.info(*rec)
            if i["no_remove"]: theme.warn(self.page, i["no_remove"]); return
            if self._page_way(rec[0], R.DELETE, rec[1]): return
            why, ok = QInputDialog.getMultiLineText(self.page, f"{i['verb']} — {i['kind']}", f"{i['verb']} «{i['title']}»؟\nهينزل في «المحذوفات» وتقدر ترجّعه.\n\nالسبب:", "")
            if not ok: return
            theme.info(self.page, R.remove(*rec, why, self.user.username), "تم"); self.refresh()
        except ValueError as e: theme.warn(self.page, str(e))

    def menu(self, pos):
        r = self.t.indexAt(pos).row()
        if r < 0: return
        m = QMenu(self.t); v = m.addAction("👁 معاينة"); e, d = (None, None) if getattr(self, "ro", False) else (m.addAction("✏️ تعديل"), m.addAction("🗑 مسح")); x = m.exec(self.t.viewport().mapToGlobal(pos))
        if x is None: return
        if x is v: self.view(r)
        elif x is e: self.edit(r)
        elif x is d: self.remove(r)


# ------------------------------------------------------------------ التركيب
def _owner(t, page):
    """الشاشة/التاب اللي الجدول بتاعها، واسم المتغيّر."""
    w = t.parentWidget()
    while w is not None:
        for k, x in vars(w).items():
            if x is t: return type(w).__name__, k, w
        if w is page: break
        w = w.parentWidget()
    return type(page).__name__, "", page


def _find_layout(lay, x):
    """(التخطيط الرأسي، المكان) اللي فيه العنصر ده."""
    for i in range(lay.count()):
        it = lay.itemAt(i)
        if it.widget() is x or it.layout() is x: return lay, i
        if it.layout():
            r = _find_layout(it.layout(), x)
            if r: return r


def bar(a):
    """صف الأزرار: التعديل والمسح بيتقفلوا من غير صلاحية بس بيفضلوا في مكانهم."""
    h = QHBoxLayout(); h.setSpacing(6); own = a.table or R.BY_SCREEN.get(a.screen, "") or bool(R.ALSO.get(a.screen))
    v = theme.btn("👁 معاينة", "", lambda: a.view()); h.addWidget(v); a.b_view = v
    if own and not getattr(a, "ro", False) and R.SPEC.get(R.BY_TABLE.get(a.table or R.BY_SCREEN.get(a.screen, "")), (0,))[0] != 4:
        for name, act, kind, fn in (("✏️ تعديل", R.EDIT, "", a.edit), ("🗑 مسح", R.DELETE, "danger", a.remove)):
            if act == R.DELETE and getattr(a, "no_del", False): continue
            ok = a.allowed(act); b = theme.btn(name if ok else "🔒 " + name.split(" ", 1)[1], kind if ok else "", lambda _=False, f=fn: f()); b.setProperty("rec_act", act)
            if not ok: b.setStyleSheet("color:#94A3B8;background:#F1F5F9"); b.setToolTip(LOCK.format(act, a.perm))
            h.addWidget(b)
    return h


def _skip(t, page):
    from .fit import QAbstractSpinBox
    if type(t).__name__ in ("VoucherGrid", "JournalGrid") or not t.model(): return True       # شبكة إدخال مش قايمة سجلات
    p = t.parentWidget()
    while p is not None and p is not page:
        if type(p).__name__ in ("QCalendarWidget", "RoutingGrid", "QComboBoxPrivateContainer") or isinstance(p, QDialog): return True
        p = p.parentWidget()
    return False


def attach(page, screen, user):
    """بيتنادى أول ما الشاشة تتبني، وبعدها كل ما تتفتح (للتابات اللي بتتبني متأخر)."""
    x = getattr(page, "_vt_export", None)                       # زرار التصدير كان متكرر مرتين في نفس الشاشة
    if x is not None and any(b is not x and b.text().strip("⬇ ") == "تصدير Excel" for b in page.findChildren(type(x))): x.hide(); page._vt_export = None
    for t in page.findChildren(QTableView):
        if getattr(t, "_rec", None) is not None or _skip(t, page): continue
        cls, attr, own = _owner(t, page)
        table = ATTR_TABLE.get((cls, attr)); tab = TAB_TABLE.get(cls)
        if table is None: table = tab or ""
        if cls == "_RegistryTab": table = {"equip": "equipment", "spare_sup": "spare_suppliers", "contractor": "contractors"}[own.kind]
        perm = own.w.get("name", "") if isinstance(getattr(own, "w", None), dict) else ""
        if screen == "المخازن (كل المخازن)": perm = _wh_tab(t, page) or perm
        a = Actions(page, t, screen, user, table, perm, own if attr == "t" else None); t._rec = a; a.ro = cls in RO_TABS or (cls, attr) in RO_ATTRS
        a.no_del = table == "employees" and cls != "EmployeeDirectoryPage" and not callable(getattr(page, "rec_remove", None))      # «مسح» في كشف الجزاءات أو المرتبات كان بيوقف الموظف نفسه
        if (cls, attr) in ATTR_TABLE and not table: a.table = ""
        if attr == "t" and a.own is None and callable(getattr(page, "rec_remove", None)): a.own = page
        tools = getattr(t, "_tools_bar", None); b = bar(a)
        if tools is not None: tools.insertLayout(0, b)
        else:
            root = own.layout(); hit = _find_layout(root, t) if root else None
            if hit is None:
                pw = t.parentWidget(); hit = _find_layout(pw.layout(), t) if pw and pw.layout() else None
            if hit is None: continue
            lay, i = hit; b.addStretch()
            if isinstance(lay, QVBoxLayout): lay.insertLayout(i, b)
            else: continue
        if getattr(t, "_make", None): cw.add_actions(t, *t._make)
        if t.contextMenuPolicy() == Qt.DefaultContextMenu:
            t.setContextMenuPolicy(Qt.CustomContextMenu); t.customContextMenuRequested.connect(a.menu)
        if isinstance(t, QTableWidget) and getattr(t, "_act_col", None) is None and t.editTriggers() == QAbstractItemView.NoEditTriggers and not getattr(t, "_dbl_wired", False) and cls not in ("CustomersPage",) and not _has_dbl(t):
            t.cellDoubleClicked.connect(lambda r, c, a=a: a.view(r))


def _wh_tab(t, page):
    """اسم المخزن (التاب الكبير) اللي الجدول جواه — صلاحية كل مخزن لوحدها."""
    tb = getattr(page, "tabs", None); w = t
    while w is not None and tb is not None:
        i = tb.indexOf(w)
        if i >= 0: return tb.tabText(i)
        w = w.parentWidget()
    return ""


def gate_buttons(page, screen, user):
    """أزرار التعديل والمسح القديمة في الشاشة: نفس الصلاحية — بتتقفل مكانها."""
    if getattr(user, "is_admin", False) or not R.has_acts(screen): return
    from .. import screen_perms as SP
    if R.MARK not in SP.parse(getattr(user, "screen_perms", "") or ""): return
    from PySide6.QtWidgets import QPushButton
    for b in page.findChildren(QPushButton):
        x = b.text().strip()
        if b.property("rec_act") or not x: continue
        act = R.EDIT if x.startswith(("✎", "✏", "تعديل")) else R.DELETE if any(k in x for k in ("🗑", "حذف", "🚫 إلغاء", "إلغاء الفاتورة", "إلغاء المرتجع", "🗙", "تعطيل")) and "سطر" not in x and "بند" not in x and "تصفية" not in x else ""
        if act and not R.can_act(user, screen, act): b.setEnabled(False); b.setToolTip(LOCK.format(act, screen))


def _has_dbl(t):
    if getattr(t, "_dbl_wired", False): return True
    from PySide6.QtCore import SIGNAL
    return t.receivers(SIGNAL("cellDoubleClicked(int,int)")) > 0 or t.receivers(SIGNAL("doubleClicked(QModelIndex)")) > 0 or t.receivers(SIGNAL("itemDoubleClicked(QTableWidgetItem*)")) > 0
