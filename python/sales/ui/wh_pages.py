"""واجهة المخازن الموحّدة — إطار واحد للستة مخازن (إنتاج تام / قطع غيار / كرتون / مهمات تعبئة / مواد خام / زيوت).
كل مخزن = تبويبات بنفس ترتيب المرجع: لوحة المخزن · إذون الإضافة · إذون الصرف · إخطار حركة الصنف لليوم ·
كارتة الصنف (Bin Card) · أرصدة وجرد المخزن · سجل الرقابة والتدقيق. مخزن الإنتاج التام بياخد لوحة المبيعات زيادة."""
import datetime as dt
from PySide6.QtCore import Qt, QDate
from PySide6.QtGui import QColor
from PySide6.QtWidgets import (QAbstractItemView, QCheckBox, QTableWidgetItem, QWidget, QVBoxLayout, QHBoxLayout, QLabel, QLineEdit, QComboBox, QDialog,
                               QFormLayout, QDateEdit, QTabWidget, QDoubleSpinBox, QFrame, QGridLayout)
from sqlalchemy import select
from . import cycle_widgets as cw, theme, table_tools as tt
from .. import db, services as sv, warehouses as wh
from ..models import Item

GREEN = "#059669"; RED = "#DC2626"; BLUE = "#1D4ED8"; AMBER = "#B45309"; TEAL = "#0F766E"; PURPLE = "#6D28D9"


def _items_list():
    with db.session() as s:
        rows = s.execute(select(Item.id, Item.code, Item.name, Item.size, Item.sorting).order_by(Item.code)).all()
    return [(f"{r[1]} — {r[2]}" + (f" ({r[3]})" if r[3] else "") + (f" {r[4]}" if r[4] else ""), dict(id=r[0], code=r[1], name=r[2], size=r[3] or "")) for r in rows]


def _pick_item(parent):
    d = cw.PickFromList(parent, "اختر الصنف", _items_list(), "ابحث بالكود أو الاسم…")
    return d.picked if d.exec() else None


def _find_item(text):
    """الصنف بكوده (أو GS1) — None لو مش موجود."""
    t = (text or "").split(" — ")[0].strip()
    if not t: return None
    with db.session() as s:
        r = s.execute(select(Item.id, Item.code, Item.name, Item.size, Item.meters_per_box).where((Item.code == t) | (Item.gs1 == t)).order_by(Item.code != t)).first()
    return dict(id=r[0], code=r[1], name=r[2], size=r[3] or "", mpb=float(r[4] or 0)) if r else None


class ItemField(QWidget):
    """خانة الصنف: اكتب الكود ودوس Enter، أو F2 للبحث بالاسم."""
    def __init__(self, owner, on_pick=None, wid=0, unit=""):
        super().__init__(); self.on_pick = on_pick; self.item = None; self.wid = wid; self.unit = unit; self._last = ""
        v = QVBoxLayout(self); v.setContentsMargins(0, 0, 0, 0); v.setSpacing(2); h = QHBoxLayout(); h.setContentsMargins(0, 0, 0, 0); v.addLayout(h)
        self.e = QLineEdit(); self.e.setPlaceholderText("اكتب كود الصنف ودوس Enter، أو F2 للبحث"); self.e.setMinimumWidth(190); h.addWidget(self.e, 1)
        h.addWidget(theme.btn("🔍 اختيار الصنف (F2)", "", self.pick)); self.msg = QLabel(""); self.msg.setStyleSheet(f"color:{TEAL};font-weight:bold;background:transparent"); self.msg.hide(); v.addWidget(self.msg)
        self.e.editingFinished.connect(self.look); self.e.returnPressed.connect(self.enter); self.owner = owner
        from PySide6.QtGui import QKeySequence, QShortcut
        QShortcut(QKeySequence("F2"), owner, activated=self.pick).setContext(Qt.WidgetWithChildrenShortcut)

    def say(self, t, bad=False):
        self.msg.setStyleSheet(f"color:{RED if bad else TEAL};font-weight:bold;background:transparent"); self.msg.setText("\u200f" + t if t else ""); self.msg.setVisible(bool(t))

    def pick(self):
        it = _pick_item(self)
        if it: self.set(_find_item(it["code"]) or it)

    def set(self, it):
        self.item = it; self._last = f"{it['code']} — {it['name']}"; self.e.setText(self._last); self.e.setCursorPosition(0); self.balance()
        if self.on_pick: self.on_pick()

    def balance(self):
        if not self.wid or not self.item: self.say(""); return
        with db.session() as s: q, b = sv._stock_of(s, self.item["id"], self.wid)
        self.say(f"الرصيد دلوقتي: {(b or q):,g} {self.unit}")

    def enter(self):
        self.look(); b = getattr(self.owner, "boxes", None)
        if self.item and b is not None: b.setFocus(Qt.TabFocusReason); b.selectAll()            # الكود اتعرف: على خانة الكمية على طول

    def look(self):
        t = self.e.text().strip()
        if t == self._last: return
        self._last = t; self.item = None; it = _find_item(t)
        if it: self.set(it)
        else: self.say(f"الصنف «{t}» مش موجود في دليل الأصناف — دوس F2 ودوّر بالاسم" if t else "", True)


# ───────────────────────────────── نافذة إذن (إضافة / صرف)
class MoveDialog(QDialog):
    def __init__(self, user, wspec, direction, parent=None):
        super().__init__(parent); self.user = user; self.w = wspec; self.direction = direction; self.item = None
        self.setLayoutDirection(Qt.RightToLeft); self.setMinimumWidth(540)
        add = direction == "in"
        self.setWindowTitle(("استلام إذن إضافة" if add else "إذن صرف") + f" — {wspec['name']}")
        v = QVBoxLayout(self)
        head = QFrame(); head.setStyleSheet(f"background:{GREEN if add else RED};border-radius:10px")
        hv = QVBoxLayout(head)
        ht = QLabel(("➕ استلام إذن إضافة جديد (وارد)" if add else "➖ إذن صرف جديد (منصرف)"))
        ht.setStyleSheet("color:white;font-size:14pt;font-weight:bold;background:transparent"); hv.addWidget(ht)
        hs = QLabel(wspec["name"] + f"  ·  الوحدة: {wspec['unit']}"); hs.setStyleSheet("color:#F8FAFC;background:transparent"); hv.addWidget(hs)
        v.addWidget(head)
        f = QFormLayout()
        self.fin = wspec["kind"] in ("finished", "export")
        self.it = ItemField(self, None, wspec["id"], wspec["unit"]); f.addRow("الصنف *", self.it)
        self.boxes = QDoubleSpinBox(); self.boxes.setMaximum(1e12); self.boxes.setDecimals(3)
        f.addRow(f"الكمية ({wspec['unit']})", self.boxes)
        self.qty = QDoubleSpinBox(); self.qty.setMaximum(1e12); self.qty.setDecimals(3)
        if self.fin: f.addRow("المتر المربع م² (لو سبتها بتتحسب)", self.qty)      # المخازن اللي بالعدد مالهاش متر
        self.date = QDateEdit(QDate.currentDate()); self.date.setCalendarPopup(True); self.date.setDisplayFormat("dd/MM/yyyy")
        f.addRow("التاريخ", self.date)
        # المخازن اللي بتتورّد من موردين: مورد + رقم فاتورة + سعر الوحدة (عند الإضافة)
        self.supplied = add and wspec["kind"] not in ("finished", "export")
        self.supplier = QLineEdit(); self.ref = QLineEdit(); self.cost = QDoubleSpinBox(); self.cost.setMaximum(1e12); self.cost.setDecimals(2)
        if self.supplied:
            self.supplier.setPlaceholderText("اسم المورد / الجهة الموردة"); f.addRow("المورد", self.supplier)
            self.ref.setPlaceholderText("رقم فاتورة التوريد / إذن الإضافة"); f.addRow("رقم الفاتورة", self.ref)
            f.addRow("سعر الوحدة (لحساب القيمة)", self.cost)
        self.src = QLineEdit(); self.src.setPlaceholderText("خط الإنتاج / الجهة" if add else "جهة الصرف / خط الإنتاج / المعدة")
        f.addRow("الجهة", self.src)
        self.notes = QLineEdit(); self.notes.setPlaceholderText("بيان / ملاحظات"); f.addRow("البيان", self.notes)
        v.addLayout(f)
        self.err = QLabel(""); self.err.setStyleSheet(f"color:{RED};font-weight:bold"); v.addWidget(self.err)
        bar = QHBoxLayout(); bar.addStretch()
        bar.addWidget(theme.btn("إلغاء", "", self.reject))
        bar.addWidget(theme.btn("💾 حفظ الإذن", "primary", self.save)); v.addLayout(bar)

    def save(self):
        self.it.look(); self.item = self.it.item
        if not self.item: self.err.setText("اختار الصنف الأول"); return
        boxes = self.boxes.value(); qty = self.qty.value()
        if boxes <= 0 and qty <= 0: self.err.setText("اكتب الكمية"); return
        sign = 1 if self.direction == "in" else -1
        kind = ("وارد إنتاج تام" if self.w["kind"] == "finished" else "وارد") if self.direction == "in" else "منصرف"
        note = self.notes.text().strip()
        if self.src.text().strip(): note = (self.src.text().strip() + (" — " + note if note else ""))
        try:
            self.mid = sv.add_stock_move(self.item["id"], self.w["id"], sign * qty, sign * boxes, kind=kind,
                              date=self.date.date().toPython(), notes=note, user_name=self.user.username,
                              supplier=self.supplier.text() if self.supplied else "",
                              ref_no=self.ref.text() if self.supplied else "",
                              unit_cost=self.cost.value() if self.supplied else 0.0)
            self.accept()
        except Exception as e:
            self.err.setText(str(e))


# ───────────────────────────────── تبويب قائمة الإذون (إضافة/صرف) + سجل التدقيق
class _MovesTab(QWidget):
    def __init__(self, user, wspec, direction, title, sub, color, can_add=True):
        super().__init__(); self.user = user; self.w = wspec; self.direction = direction; self.can_add = can_add
        v = QVBoxLayout(self)
        btns = []
        if can_add and direction in ("in", "out"):
            btns = [theme.btn("➕ استلام إذن إضافة جديد" if direction == "in" else "➕ إذن صرف جديد",
                              "" if direction == "in" else "danger", self.new)]
        v.addWidget(cw.banner(title, sub, btns, color))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        bar = QHBoxLayout()
        self.q = QLineEdit(); self.q.setPlaceholderText("بحث: رقم الإذن / كود أو اسم الصنف / البيان"); cw.live(self.q, self.reload); bar.addWidget(self.q, 1)
        self.dr = cw.DateRange(30, on_change=self.reload); bar.addWidget(self.dr)
        v.addLayout(bar); bar = QHBoxLayout(); bar.addWidget(theme.btn("🖨 طباعة الإذن", "", self.prt)); bar.addStretch()
        bar.addWidget(theme.btn("⬇ تصدير Excel", "excel", lambda: tt.export_view(self, self.t, title))); v.addLayout(bar); tools = bar
        self.supplied = (direction == "in" and wspec["kind"] not in ("finished", "export"))
        if self.supplied:
            cols = ["رقم الفاتورة", "التاريخ", "المورد", "كود الصنف", "بيان الصنف", wspec["unit"], "سعر الوحدة", "القيمة", "المستخدم"]
            widths = (110, 95, 180, 90, 230, 90, 90, 110, 100)
            self._cols = [("ref_no", "b"), ("date", "d"), ("supplier", "r"), ("code", "b"), ("name", "r"),
                          ("boxes", "n"), ("unit_cost", "m"), ("value", "m"), ("user", "")]
        else:
            fin = wspec["kind"] in ("finished", "export")
            cols = ["المستند", "التاريخ", "نوع الحركة", "كود الصنف", "بيان الصنف", wspec["unit"]] + (["م²"] if fin else []) + ["البيان", "المستخدم"]
            widths = (100, 95, 120, 90, 240, 90) + ((90,) if fin else ()) + (200, 110)
            self._cols = [("number", "b"), ("date", "d"), ("kind", ""), ("code", "b"), ("name", "r"),
                          ("boxes", "n")] + ([("qty", "n")] if fin else []) + [(lambda r: " — ".join(x for x in (r["supplier"], r["notes"]) if x), "r"), ("user", "")]
        self.t = cw.table(cols, widths, multi=False); self.t._tools_bar = tools; v.addWidget(self.t, 1)      # معاينة/تعديل/مسح في نفس الصف
        self.reload()

    def new(self):
        d = MoveDialog(self.user, self.w, self.direction, self)
        if not d.exec(): return
        self.reload(); r = next((x for x in wh.moves(self.w["id"], q=f"IN-{d.mid}") if x["id"] == d.mid), None)
        if r and theme.ask(self, f"اتسجّل الإذن {r['number']} ✓\n\nتطبعه دلوقتي؟", "تم"): self.print_row(r)

    def prt(self):
        i = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == i), None)
        if r: self.print_row(r)
        else: theme.info(self, "علّم على إذن الأول")

    def print_row(self, r):
        fin = self.w["kind"] in ("finished", "export"); out = (r["boxes"] or r["qty"]) < 0; n = lambda v: f"{abs(v or 0):,.3f}".rstrip("0").rstrip(".") or "0"
        cost = [("سعر الوحدة", f"{r['unit_cost']:,.2f}"), ("القيمة", f"{r['value']:,.2f} ج.م")] if r["unit_cost"] else []
        h = cw.document_html("إذن صرف مخزن" if out else "إذن إضافة مخزن", r["number"], [("المخزن", self.w["name"]), ("التاريخ", cw.dmy(r["date"])), ("نوع الحركة", r["kind"]), ("المورد", r["supplier"]), ("البيان", r["notes"]), ("المستخدم", r["user"])],
                             ["م", "كود الصنف", "الصنف", "المقاس", self.w["unit"]] + (["م²"] if fin else []), [[1, r["code"], r["name"], r["size"], n(r["boxes"])] + ([n(r["qty"])] if fin else [])], cost, ("أمين المخزن", "المستلم" if out else "المورّد / المسلّم", "المدير"))
        tt.print_html(self, f"إذن {r['number']}", h, landscape=False)

    def reload(self, *_):
        d1, d2 = self.dr.range()
        self.rows = rows = wh.moves(self.w["id"], direction=self.direction, d1=d1, d2=d2, q=self.q.text().strip())
        cw.fill(self.t, rows, self._cols)
        T = wh.move_totals(self.w["id"], direction=self.direction, d1=d1, d2=d2, q=self.q.text().strip()); tin, tout = T["tin"], T["tout"]
        cnt = f"{T['count']:,}" + (f" (ظاهر آخر {len(rows):,})" if T["count"] > len(rows) else "")
        if self.direction == "out":
            self.k.set([("عدد الإذون", cnt, theme.PRIMARY), (f"إجمالي المنصرف ({self.w['unit']})", float(tout), RED), ("أصناف", len({r["code"] for r in rows}), BLUE)])
        elif self.supplied:
            self.k.set([("عدد الإذون", cnt, theme.PRIMARY),
                        (f"إجمالي الوارد ({self.w['unit']})", float(tin), GREEN),
                        ("إجمالي القيمة", float(T["value"]), BLUE)])
        else:
            self.k.set([("عدد الإذون", cnt, theme.PRIMARY),
                        (f"إجمالي الوارد ({self.w['unit']})", float(tin), GREEN),
                        (f"إجمالي المنصرف ({self.w['unit']})", float(tout), RED)])


# ───────────────────────────────── تبويب أرصدة وجرد المخزن
class _BalancesTab(QWidget):
    def __init__(self, user, wspec):
        super().__init__(); self.user = user; self.w = wspec
        v = QVBoxLayout(self)
        v.addWidget(cw.banner("أرصدة وجرد المخزن (كميات)", "رصيد أول المدة (يدوي/Excel) + الرصيد الفعلي لكل صنف + حالة التوفّر + جرد فعلي",
                              [theme.btn("➕ رصيد أول المدة", "", self.opening),
                               theme.btn("📥 استيراد رصيد أول المدة", "", self.import_opening),
                               theme.btn("⬇ نموذج Excel", "", self.template),
                               theme.btn("📋 تسجيل جرد فعلي", "primary", self.stocktake)], TEAL))
        self.k = cw.Kpis(5); v.addWidget(self.k)
        bar = QHBoxLayout()
        self.q = QLineEdit(); self.q.setPlaceholderText("بحث بالكود أو الاسم"); cw.live(self.q, self.reload); bar.addWidget(self.q, 1)
        self.st = QComboBox(); self.st.addItems(["كل الحالات", "متوفر", "منخفض", "نافد", "سالب"]); self.st.currentTextChanged.connect(self.reload); bar.addWidget(self.st)
        v.addLayout(bar)
        self.fin = wspec["kind"] in ("finished", "export")
        self.t = cw.table(["كود الصنف", "اسم الصنف", "المقاس", "المجموعة", self.w["unit"]] + (["م²"] if self.fin else []) + ["الحالة"],
                          (100, 260, 110, 150, 100) + ((100,) if self.fin else ()) + (90,), multi=True); v.addWidget(self.t, 1)
        v.addLayout(cw.view_tools(self, self.t, "أرصدة " + self.w["name"], lambda: self.st.setCurrentIndex(0)))
        self.reload()

    def reload(self, *_):
        st = self.st.currentText(); st = "" if st == "كل الحالات" else st
        rows = wh.balances(self.w["id"], q=self.q.text().strip(), status=st)
        cw.fill(self.t, rows, [("code", "b"), ("name", "r"), ("size", ""), ("group", ""),
                               ("boxes", "n")] + ([("qty", "n")] if self.fin else []) + [(lambda r: r["state"], "")], id_key="item_id")
        for i, r in enumerate(rows):
            c = self.t.item(i, self.t.columnCount() - 1); c.setForeground(QColor({"متوفر": GREEN, "منخفض": AMBER}.get(r["state"], RED)))
        self.k.set([("إجمالي الأصناف", len(rows), BLUE),
                    (f"إجمالي الكميات ({self.w['unit']})", float(sum(r["boxes"] for r in rows)), GREEN),
                    ("أصناف منخفضة", sum(1 for r in rows if r["state"] == "منخفض"), AMBER),
                    ("أصناف نافدة", sum(1 for r in rows if r["state"] == "نافد"), RED), ("أصناف بالسالب", sum(1 for r in rows if r["state"] == "سالب"), RED)])

    def stocktake(self):
        if StocktakeDialog(self.user, self.w, self).exec(): self.reload()

    def opening(self):
        if OpeningDialog(self.user, self.w, self).exec(): self.reload()

    def import_opening(self):
        from . import import_dialog as imp
        if imp.run(self, self.user, "رصيد أول المدة — " + self.w["name"], wh.import_opening(self.w["id"])): self.reload()

    def template(self):
        from . import import_dialog as imp
        imp.save_template(self, "رصيد أول المدة — " + self.w["name"],
                          ["كود الصنف", "الكمية", "م²", "التاريخ"],
                          [["C6060", 8666, 13002.84, f"{dt.date.today().year}-01-01"]],
                          notes=["الكمية = العدد/الكراتين حسب وحدة المخزن. م² اختياري (للإنتاج التام).",
                                 "التاريخ = بداية المدة (مثلاً 1/1). لو فاضي بياخد أول السنة الحالية.",
                                 "كود الصنف لازم يكون موجود في دليل الأصناف."])


class OpeningDialog(QDialog):
    """تسجيل رصيد أول المدة لصنف يدويًا (بتاريخ بداية المدة)."""
    def __init__(self, user, wspec, parent=None):
        super().__init__(parent); self.user = user; self.w = wspec; self.item = None
        self.setLayoutDirection(Qt.RightToLeft); self.setWindowTitle("رصيد أول المدة — " + wspec["name"]); self.setMinimumWidth(500)
        v = QVBoxLayout(self)
        head = QFrame(); head.setStyleSheet(f"background:{GREEN};border-radius:10px"); hv = QVBoxLayout(head)
        ht = QLabel("➕ رصيد أول المدة (اللحظة الأولى للمخزن)"); ht.setStyleSheet("color:white;font-size:13pt;font-weight:bold;background:transparent"); hv.addWidget(ht)
        hs = QLabel(wspec["name"] + f"  ·  الوحدة: {wspec['unit']}"); hs.setStyleSheet("color:#F8FAFC;background:transparent"); hv.addWidget(hs); v.addWidget(head)
        f = QFormLayout()
        self.it = ItemField(self, None, wspec["id"], wspec["unit"]); f.addRow("الصنف *", self.it)
        self.boxes = QDoubleSpinBox(); self.boxes.setMaximum(1e12); self.boxes.setDecimals(3); f.addRow(f"الكمية ({wspec['unit']})", self.boxes)
        self.qty = QDoubleSpinBox(); self.qty.setMaximum(1e12); self.qty.setDecimals(3)
        if wspec["kind"] in ("finished", "export"): f.addRow("المتر المربع م² (لو سبتها بتتحسب)", self.qty)
        self.date = QDateEdit(QDate(QDate.currentDate().year(), 1, 1)); self.date.setCalendarPopup(True); self.date.setDisplayFormat("dd/MM/yyyy")
        f.addRow("تاريخ بداية المدة", self.date)
        v.addLayout(f); self.err = QLabel(""); self.err.setStyleSheet(f"color:{RED};font-weight:bold"); v.addWidget(self.err)
        bar = QHBoxLayout(); bar.addStretch(); bar.addWidget(theme.btn("إلغاء", "", self.reject)); bar.addWidget(theme.btn("💾 حفظ الرصيد", "primary", self.save)); v.addLayout(bar)

    def save(self):
        self.it.look(); self.item = self.it.item
        if not self.item: self.err.setText("اختار الصنف"); return
        if self.boxes.value() <= 0 and self.qty.value() <= 0: self.err.setText("اكتب الكمية"); return
        try:
            wh.set_opening(self.item["id"], self.w["id"], self.boxes.value(), self.qty.value(),
                           date=self.date.date().toPython(), user_name=self.user.username); self.accept()
        except Exception as e: self.err.setText(str(e))


class StocktakeDialog(QDialog):
    """جرد فعلي: بيتكتب بوحدة المخزن (كرتونة/عدد)، والصنف اللي خانته فاضية مابيتلمسش."""
    def __init__(self, user, wspec, parent=None):
        super().__init__(parent); self.user = user; self.w = wspec; self.fin = wspec["kind"] in ("finished", "export"); self._busy = False
        self.setLayoutDirection(Qt.RightToLeft); self.setWindowTitle("جرد فعلي — " + wspec["name"]); self.resize(860, 620)
        v = QVBoxLayout(self); v.addWidget(theme.h2(f"اكتب العدد الفعلي بالـ{wspec['unit']} قدام الصنف اللي عدّيته"))
        v.addWidget(theme.hint("الخانة الفاضية = الصنف ماتجردش ومش هيتغيّر. اللي مش موجود خالص اكتب له صفر."))
        self.rows = [dict(item_id=r["item_id"], code=r["code"], name=r["name"], size=r["size"], book=r["boxes"] or (0 if self.fin else r["qty"]), qty=r["qty"]) for r in wh.balances(wspec["id"])]
        h = QHBoxLayout(); self.q = QLineEdit(); self.q.setPlaceholderText("بحث بالكود أو الاسم"); self.q.textChanged.connect(self.filter); h.addWidget(self.q, 1); self.only = QCheckBox("اللي اتكتب بس"); self.only.toggled.connect(self.filter); h.addWidget(self.only); v.addLayout(h)
        u = wspec["unit"]; self.t = cw.table(["كود", "الصنف", "المقاس", f"الدفتري ({u})", f"الفعلي ({u}) ✏", "الفرق"], (110, 250, 90, 120, 130, 110), multi=False); self.C = 4
        self.t.setEditTriggers(QAbstractItemView.AllEditTriggers); self._busy = True; self.t.setRowCount(len(self.rows)); ro = Qt.ItemIsEnabled | Qt.ItemIsSelectable
        for i, r in enumerate(self.rows):
            for c, x in enumerate((r["code"], r["name"], r["size"], self.n(r["book"]), "", "")):
                it = QTableWidgetItem(str(x)); it.setTextAlignment(Qt.AlignCenter); it.setFlags(ro | Qt.ItemIsEditable if c == self.C else ro)
                if c == self.C: it.setBackground(QColor("#FFFBEB"))
                self.t.setItem(i, c, it)
        self._busy = False; self.t.itemChanged.connect(self.changed); v.addWidget(self.t, 1); self.sum = QLabel(""); self.sum.setStyleSheet(f"color:{TEAL};font-weight:bold"); v.addWidget(self.sum)
        self.err = QLabel(""); self.err.setWordWrap(True); self.err.setStyleSheet(f"color:{RED};font-weight:bold"); v.addWidget(self.err)
        bar = QHBoxLayout(); bar.addStretch(); bar.addWidget(theme.btn("إلغاء", "", self.reject))
        bar.addWidget(theme.btn("💾 ترحيل الجرد", "primary", self.save)); v.addLayout(bar); self.total()

    @staticmethod
    def n(v): return f"{float(v or 0):,.3f}".rstrip("0").rstrip(".") or "0"

    def val(self, i):
        """الرقم المكتوب، None لو فاضي، ValueError لو مش رقم."""
        t = self.t.item(i, self.C).text().translate(str.maketrans("٠١٢٣٤٥٦٧٨٩٫", "0123456789.")).replace(",", "").replace("٬", "").strip()
        if not t: return None
        x = float(t)
        if not (0 <= x < 1e12): raise ValueError(t)
        return x

    def changed(self, it):
        if self._busy or it.column() != self.C: return
        self._busy = True; i = it.row(); d = self.t.item(i, 5); bad = False
        try: x = self.val(i)
        except ValueError: x = None; bad = True
        d.setText("رقم غلط" if bad else "" if x is None else self.n(round(x - self.rows[i]["book"], 3)))
        d.setForeground(QColor(RED if bad or (x is not None and x < self.rows[i]["book"]) else GREEN)); self._busy = False; self.total()

    def counts(self):
        o = {}
        for i, r in enumerate(self.rows):
            try: x = self.val(i)
            except ValueError: raise ValueError(f"الرقم المكتوب قدام الصنف {r['code']} مش مظبوط")
            if x is not None: o[r["item_id"]] = (x, r)
        return o

    def total(self):
        try: o = self.counts()
        except ValueError as e: self.err.setText(str(e)); return
        self.err.setText(""); d = [x - r["book"] for x, r in o.values() if abs(x - r["book"]) > 1e-4]
        self.sum.setText(f"اتجرد {len(o):,} من {len(self.rows):,} صنف — فيهم فرق: {len(d):,} — صافي الفرق: \u200e{sum(d):+,.10g}\u200e {self.w['unit']}")

    def filter(self, *_):
        q = sv.fold(self.q.text()); only = self.only.isChecked()
        for i, r in enumerate(self.rows): self.t.setRowHidden(i, bool(q and q not in sv.fold(f"{r['code']} {r['name']}")) or (only and not self.t.item(i, self.C).text().strip()))

    def save(self):
        self.t.setCurrentCell(-1, -1)                                # يقفل الخانة اللي لسه بتتكتب
        try:
            o = self.counts()
            if not o: raise ValueError("ماكتبتش العدد الفعلي لأي صنف")
            d = [(r["code"], r["book"], x) for x, r in o.values() if abs(x - r["book"]) > 1e-4]
            if not d: theme.info(self, f"اتجرد {len(o):,} صنف وكلهم مطابقين — مفيش فرق يتسجّل", "مطابق"); self.accept(); return
            m = "\n".join(f"{c}: الدفتري {self.n(a)} ← الفعلي {self.n(b)}" for c, a, b in d[:12]) + (f"\n… و{len(d) - 12:,} صنف كمان" if len(d) > 12 else "")
            if not theme.ask(self, f"هيتسوّى {len(d):,} صنف:\n\n{m}\n\nتأكيد؟", "ترحيل الجرد"): return
            r = sv.post_stocktake(self.w["id"], {i: x for i, (x, _r) in o.items()}, user_name=self.user.username, by_boxes=self.fin)
        except ValueError as e: self.err.setText(str(e)); return
        theme.info(self, f"اتسوّى {r['adjusted']:,} صنف — صافي الفرق \u200e{r['total_diff']:+,.10g}\u200e {self.w['unit']}", "تم الجرد"); self.accept()


# ───────────────────────────────── تبويب كارتة الصنف (Bin Card)
class _BinCardTab(QWidget):
    def __init__(self, user, wspec):
        super().__init__(); self.user = user; self.w = wspec; self.item = None
        v = QVBoxLayout(self)
        v.addWidget(cw.banner("كارتة الصنف المخزنية (Bin Card)", "تتبّع الوارد والمنصرف والرصيد التراكمي لأي صنف",
                              [theme.btn("📥 استيراد حركات", "", self.import_moves),
                               theme.btn("⬇ نموذج", "", self.template),
                               theme.btn("⬇ تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "كارتة " + self.w["name"])),
                               theme.btn("🖨 طباعة", "", self.prt)], PURPLE))
        bar = QHBoxLayout()
        self.it = ItemField(self, self.reload); bar.addWidget(self.it, 1)
        self.dr = cw.DateRange(90, on_change=self.reload); bar.addWidget(self.dr)
        v.addLayout(bar)
        self.k = cw.Kpis(4); v.addWidget(self.k)
        u = wspec["unit"]
        self._fin = wspec["kind"] in ("finished", "export")
        if self._fin:
            cols = ["التاريخ", "نوع الحركة", "رقم الإذن", "الجهة/البيان",
                    f"وارد {u} (+)", f"منصرف {u} (−)", f"رصيد {u}", "وارد م²", "منصرف م²", "رصيد م²", "المستخدم"]
            widths = (95, 125, 80, 190, 95, 95, 100, 90, 90, 100, 95)
            self._cols = [("date", "d"), ("kind", ""), ("number", "b"), ("source", "r"),
                          ("vin", "n"), ("vout", "n"), ("running", "n"),
                          ("qvin", "n"), ("qvout", "n"), ("running_qty", "n"), ("user", "")]
        else:
            cols = ["التاريخ", "نوع الحركة", "رقم الإذن", "الجهة/البيان", f"وارد {u} (+)", f"منصرف {u} (−)", f"الرصيد التراكمي ({u})", "المستخدم"]
            widths = (100, 130, 90, 240, 110, 110, 140, 110)
            self._cols = [("date", "d"), ("kind", ""), ("number", "b"), ("source", "r"),
                          ("vin", "n"), ("vout", "n"), ("running", "n"), ("user", "")]
        self.t = cw.table(cols, widths, multi=False); v.addWidget(self.t, 1)

    def prt(self):
        if not self.it.item: theme.info(self, "اختار الصنف الأول"); return
        c = self.card; n = StocktakeDialog.n; q = lambda a: f" ({n(c[a])} م²)" if self._fin else ""
        tt.print_view(self, self.t, "كارتة الصنف — " + self.w["name"], f"{self.it.e.text()} — {self.dr.text()} — الافتتاحي {n(c['opening'])}{q('opening_qty')} — الوارد {n(c['total_in'])}{q('total_qin')} — المنصرف {n(c['total_out'])}{q('total_qout')} — الرصيد {n(c['balance'])}{q('balance_qty')}")

    def import_moves(self):
        from . import import_dialog as imp
        if imp.run(self, self.user, "استيراد حركات — " + self.w["name"], wh.import_moves(self.w["id"])): self.reload()

    def template(self):
        from . import import_dialog as imp
        imp.save_template(self, "حركات مخزنية — " + self.w["name"],
                          ["كود الصنف", "نوع الحركة", "الكمية", "م²", "التاريخ", "البيان"],
                          [["C6060", "إضافة", 40, 60.0, f"{dt.date.today().year}-01-05", "وارد إنتاج"],
                           ["C6060", "صرف", 10, 15.0, f"{dt.date.today().year}-01-09", "منصرف للعميل"]],
                          notes=["نوع الحركة: لو فيها «صرف/منصرف/خصم» بتتحسب منصرف (−)، غير كده وارد (+).",
                                 "الكمية = العدد/الكراتين حسب وحدة المخزن. م² اختياري (للإنتاج التام).",
                                 "كود الصنف لازم يكون موجود في دليل الأصناف."])

    def reload(self, *_):
        if not self.it.item: return
        d1, d2 = self.dr.range(); self.card = c = wh.bin_card(self.it.item["id"], self.w["id"], d1, d2)
        cw.fill(self.t, c["rows"], self._cols)
        u = self.w["unit"]
        self.k.set([(f"الرصيد الافتتاحي ({u})", float(c["opening"]), BLUE), (f"إجمالي الوارد ({u})", float(c["total_in"]), GREEN),
                    (f"إجمالي المنصرف ({u})", float(c["total_out"]), RED), (f"رصيد آخر الفترة ({u})", float(c["balance"]), TEAL)])


# ───────────────────────────────── تبويب إخطار/استعلام حركة الصنف لليوم
class _ItemMovementTab(QWidget):
    def __init__(self, user, wspec):
        super().__init__(); self.user = user; self.w = wspec; self.item = None
        v = QVBoxLayout(self)
        v.addWidget(cw.banner("إخطار واستعلام حركة الصنف في اليوم", "اختر الصنف وشوف وارده ومنصرفه خلال الفترة", [], AMBER))
        bar = QHBoxLayout()
        self.it = ItemField(self, self.reload); bar.addWidget(self.it, 1)
        self.dr = cw.DateRange(0, on_change=self.reload); bar.addWidget(self.dr)
        bar.addWidget(theme.btn("استعلام", "primary", self.reload))
        v.addLayout(bar)
        self.t = cw.table(["التاريخ", "نوع الحركة", "رقم الإذن", "الجهة/البيان", "وارد", "منصرف", "المستخدم"],
                          (100, 130, 90, 260, 100, 100, 110), multi=False); v.addWidget(self.t, 1)

    def reload(self, *_):
        if not self.it.item: return
        d1, d2 = self.dr.range(); c = wh.bin_card(self.it.item["id"], self.w["id"], d1, d2)
        cw.fill(self.t, c["rows"], [("date", "d"), ("kind", ""), ("number", "b"), ("source", "r"),
                                    ("vin", "n"), ("vout", "n"), ("user", "")])


# ───────────────────────────────── لوحة المخزن (dashboard)
class _DashboardTab(QWidget):
    def __init__(self, user, wspec):
        super().__init__(); self.user = user; self.w = wspec
        v = QVBoxLayout(self)
        v.addWidget(cw.banner(wspec["name"], "لوحة المخزن — نظرة سريعة على الأصناف والكميات وحركة اليوم",
                              [theme.btn("🔄 تحديث", "", self.reload)], BLUE))
        self.k = cw.Kpis(5); v.addWidget(self.k)
        self.k2 = cw.Kpis(2); v.addWidget(self.k2)
        if wspec["kind"] in ("finished", "export"):
            lab = QLabel("إجمالي مبيعات اليوم المنصرفة من المخزن (محلي / تصدير / دعاية):")
            lab.setStyleSheet("font-weight:bold;color:#0F172A;background:transparent;margin-top:6px"); v.addWidget(lab)
            self.k3 = cw.Kpis(5); v.addWidget(self.k3)
        v.addStretch()
        self.reload()

    def reload(self, *_):
        sm = wh.summary(self.w["id"])
        self.k.set([("إجمالي الأصناف بالمخزن", sm["n_items"], BLUE),
                    (f"إجمالي الكميات ({self.w['unit']})", float(sm["total_boxes"]), GREEN),
                    ("أصناف منخفضة", sm["low"], AMBER), ("أصناف نافدة", sm["out"], RED), ("أصناف بالسالب", sm["neg"], RED if sm["neg"] else GREEN)])
        self.k2.set([(f"وارد اليوم ({self.w['unit']})", float(sm["today_in"]), GREEN),
                     (f"منصرف اليوم ({self.w['unit']})", float(sm["today_out"]), RED)])
        if self.w["kind"] in ("finished", "export"):
            d = wh.finished_today_sales(self.w["kind"])
            self.k3.set([("محلي (كرتونة)", float(d["local"][0]), GREEN), ("تصدير (كرتونة)", float(d["export"][0]), BLUE),
                         ("دعاية (كرتونة)", float(d["promo"][0]), AMBER), ("غير البيع: داخلي وتحويل وجرد", float(d["total"][0]) - sum(float(d[x][0]) for x in ("local", "export", "promo")), "#475569"), ("إجمالي المنصرف (كرتونة)", float(d["total"][0]), theme.PRIMARY)])


# ───────────────────────────────── تبويب تقرير الأقسام (الكميات والقيمة)
class _GroupReportTab(QWidget):
    def __init__(self, user, wspec):
        super().__init__(); self.user = user; self.w = wspec
        v = QVBoxLayout(self)
        v.addWidget(cw.banner("تقرير الأقسام — " + wspec["name"], "أرصدة الأصناف مجمّعة حسب المجموعة/الفئة مع القيمة التقديرية",
                              [theme.btn("🔄 عرض", "primary", self.reload)], TEAL))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        self.q = QLineEdit(); self.q.setPlaceholderText("بحث باسم المجموعة"); self.q.textChanged.connect(self.reload); v.addWidget(self.q)
        self.fin = wspec["kind"] in ("finished", "export")
        self.t = cw.table(["المجموعة / الفئة", "عدد الأصناف", f"إجمالي الرصيد ({wspec['unit']})"] + (["إجمالي م²"] if self.fin else []) + ["القيمة التقديرية"],
                          (300, 120, 160) + ((120,) if self.fin else ()) + (160,), multi=True); v.addWidget(self.t, 1)
        v.addLayout(cw.view_tools(self, self.t, "تقرير أقسام " + self.w["name"], self.q.clear))
        self.reload()

    def reload(self, *_):
        rows = wh.group_report(self.w["id"], q=self.q.text().strip())
        cw.fill(self.t, rows, [("group", "b"), ("items", ""), ("total_boxes", "n")] + ([("total_qty", "n")] if self.fin else []) + [("value", "m")], id_key="group")
        self.k.set([("عدد الأقسام", len(rows), BLUE),
                    (f"إجمالي الرصيد ({self.w['unit']})", float(sum(r['total_boxes'] for r in rows)), GREEN),
                    ("إجمالي القيمة التقديرية", float(sum(r['value'] for r in rows)), theme.PRIMARY)])


# ───────────────────────────────── الهب الموحّد لأي مخزن
class WarehouseHub(QWidget):
    KIND = "finished"
    def __init__(self, user):
        super().__init__(); self.user = user
        self.w = wh.wh_by_kind(self.KIND) or {"id": 0, "name": wh.KIND_LABELS.get(self.KIND, "مخزن"), "kind": self.KIND}
        self.w["unit"] = wh.KIND_UNIT.get(self.KIND, "عدد")
        v = QVBoxLayout(self); v.setContentsMargins(6, 6, 6, 6)
        self.tabs = QTabWidget(); self.tabs.setLayoutDirection(Qt.RightToLeft); v.addWidget(self.tabs)
        add_lbl = "إذون الإضافة (وارد إنتاج)" if self.KIND == "finished" else "إذون الإضافة (وارد)"
        from .fit import add_lazy
        add_lazy(self.tabs, lambda: _DashboardTab(user, self.w), "لوحة المخزن")
        add_lazy(self.tabs, lambda: _MovesTab(user, self.w, "in", add_lbl, "إذون استلام ووارد المخزن", GREEN), "إذون الإضافة")
        add_lazy(self.tabs, lambda: _MovesTab(user, self.w, "out", "إذون الصرف (منصرف)", "إذون صرف وخروج المخزن", RED), "إذون الصرف")
        add_lazy(self.tabs, lambda: _ItemMovementTab(user, self.w), "حركة الصنف في يوم")
        add_lazy(self.tabs, lambda: _BinCardTab(user, self.w), "كارتة الصنف")
        add_lazy(self.tabs, lambda: _BalancesTab(user, self.w), "أرصدة وجرد المخزن")
        add_lazy(self.tabs, lambda: _MovesTab(user, self.w, None, "سجل الرقابة والتدقيق", "كل حركات الوارد والمنصرف بالتفصيل", AMBER, can_add=False), "سجل الرقابة والتدقيق")
        add_lazy(self.tabs, lambda: _GroupReportTab(user, self.w), "تقرير الأقسام")
        from . import new41
        if self.KIND in ("finished", "export"): add_lazy(self.tabs, lambda: new41.InternalTab(user, self.w), "صرف وإضافة داخلي")
        add_lazy(self.tabs, lambda: new41.DailyTab(user, self.w), "الأرصدة اليومية")
        if self.KIND in ("finished", "export"): add_lazy(self.tabs, lambda: new41.StatementTab(user, self.w), "بيان الإنتاج بالمتر")
        self.extra_tabs(); self._seen = {}
        from .fit import tab_rows
        v.insertWidget(0, tab_rows(self.tabs, 6)); self.tabs.currentChanged.connect(self.fresh); self._seen = {0: wh.stamp(self.w["id"])}

    def fresh(self, *_):
        """إذن اتسجّل في تاب: باقي التابات كانت بتفضل على الرصيد القديم لحد ما تقفل البرنامج."""
        i = self.tabs.currentIndex(); t = self.tabs.widget(i); n = wh.stamp(self.w["id"])
        if t is None or self._seen.get(i) == n: return
        new = i not in self._seen; self._seen[i] = n
        if new: return                                       # لسه متبني حالاً بأرقام دلوقتي
        if callable(getattr(t, "reload", None)): t.reload()

    def refresh(self): self.fresh()

    def extra_tabs(self):
        """تبويبات خاصة بمخزن معيّن (تتضاف في الكلاس الفرعي)."""
        pass


# ───────────────────────────────── تبويب إذون صرف العهد الشخصية (قطع الغيار)
class _CustodyDialog(QDialog):
    def __init__(self, user, parent=None):
        super().__init__(parent); self.user = user; self.setLayoutDirection(Qt.RightToLeft)
        self.setWindowTitle("إنشاء إذن صرف عهدة"); self.setMinimumWidth(500)
        v = QVBoxLayout(self); f = QFormLayout()
        self.date = QDateEdit(QDate.currentDate()); self.date.setCalendarPopup(True); self.date.setDisplayFormat("dd/MM/yyyy"); f.addRow("تاريخ الصرف", self.date)
        self.recipient = QLineEdit(); self.recipient.setPlaceholderText("اسم المستلم (طرف العهدة)"); f.addRow("المستلم", self.recipient)
        self.rtype = QComboBox(); self.rtype.addItems(["موظف بالشركة", "مقاول", "عامل", "عمالة خارجية", "خارجي"]); f.addRow("نوع المستلم", self.rtype)
        self.role = QLineEdit(); self.role.setPlaceholderText("الوظيفة (رئيس قسم / عامل / سائق…)"); f.addRow("الوظيفة", self.role)
        self.item = QLineEdit(); self.item.setPlaceholderText("الصنف / المعدة"); f.addRow("الصنف/المعدة", self.item)
        self.count = QDoubleSpinBox(); self.count.setMaximum(1e6); self.count.setDecimals(0); self.count.setValue(1); f.addRow("عدد المعدات", self.count)
        self.serial = QLineEdit(); self.serial.setPlaceholderText("السيريال (اختياري)"); f.addRow("السيريال", self.serial)
        self.notes = QLineEdit(); self.notes.setPlaceholderText("ملاحظات"); f.addRow("ملاحظات", self.notes)
        v.addLayout(f); self.err = QLabel(""); self.err.setStyleSheet(f"color:{RED};font-weight:bold"); v.addWidget(self.err)
        bar = QHBoxLayout(); bar.addStretch(); bar.addWidget(theme.btn("إلغاء", "", self.reject)); bar.addWidget(theme.btn("💾 صرف العهدة", "primary", self.save)); v.addLayout(bar)

    def save(self):
        try:
            self.no = wh.custody_add(self.recipient.text(), self.item.text(), count=int(self.count.value()),
                           recipient_type=self.rtype.currentText(), role=self.role.text(), serial=self.serial.text(),
                           notes=self.notes.text(), date=self.date.date().toPython(), user_name=self.user.username); self.accept()
        except Exception as e: self.err.setText(str(e))


class _CustodyTab(QWidget):
    def __init__(self, user):
        super().__init__(); self.user = user
        v = QVBoxLayout(self)
        v.addWidget(cw.banner("منظومة إذون صرف العهد الشخصية", "إصدار وتوثيق أذون صرف المعدات والأدوات للموظفين والمقاولين",
                              [theme.btn("➕ إنشاء إذن صرف عهدة", "primary", self.new)], TEAL))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        bar = QHBoxLayout()
        self.q = QLineEdit(); self.q.setPlaceholderText("بحث: رقم الإذن / المستلم / الصنف / السيريال"); self.q.textChanged.connect(self.reload); bar.addWidget(self.q, 1)
        self.st = QComboBox(); self.st.addItems(["كل الحالات", "سارية", "مرتجعة", "مفقودة"]); self.st.currentTextChanged.connect(self.reload); bar.addWidget(self.st)
        bar.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "أذون العهد"))); v.addLayout(bar)
        bar = QHBoxLayout(); bar.addWidget(theme.btn("🖨 طباعة إذن العهدة", "", self.prt)); bar.addWidget(theme.btn("↩ رجّعها (مرتجعة)", "green", lambda: self._set("مرتجعة"))); bar.addWidget(theme.btn("⚠ مفقودة", "danger", lambda: self._set("مفقودة"))); bar.addWidget(theme.btn("رجوع لسارية", "", lambda: self._set("سارية"))); bar.addStretch(); v.addLayout(bar); tools = bar
        self.t = cw.table(["رقم إذن العهدة", "تاريخ الصرف", "المستلم", "نوع المستلم", "الوظيفة", "الصنف/المعدة", "العدد", "السيريال", "الحالة"],
                          (135, 95, 150, 110, 100, 170, 60, 95, 85), multi=False); self.t._tools_bar = tools; v.addWidget(self.t, 1)
        self.reload()

    def new(self):
        d = _CustodyDialog(self.user, self)
        if not d.exec(): return
        self.reload()
        if theme.ask(self, f"اتسجّل إذن العهدة {d.no} ✓\n\nتطبعه دلوقتي؟", "تم"): self.prt(d.no)

    def cur(self):
        i = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == i), None)
        if not r: theme.info(self, "علّم على عهدة الأول")
        return r

    def prt(self, no=None):
        r = next((x for x in wh.custody_list() if x["number"] == no), None) if isinstance(no, str) else self.cur()
        if not r: return
        h = cw.document_html("إذن صرف عهدة", r["number"], [("المستلم", r["recipient"]), ("تاريخ الصرف", cw.dmy(r["date"])), ("نوع المستلم", r["recipient_type"]), ("الوظيفة", r["role"]), ("الحالة", r["status"]), ("ملاحظات", r["notes"])],
                             ["م", "الصنف / المعدة", "العدد", "السيريال"], [[1, r["item_desc"], r["count"], r["serial"]]], (), ("أمين المخزن", "المستلم", "المدير"), "استلمت الأصناف المذكورة عاليه بحالة جيدة، وأتعهد بالمحافظة عليها وردّها عند الطلب.")
        tt.print_html(self, f"عهدة {r['number']}", h, landscape=False)

    def reload(self, *_):
        st = self.st.currentText(); st = "" if st == "كل الحالات" else st
        self.rows = rows = wh.custody_list(q=self.q.text().strip(), status=st)
        cw.fill(self.t, rows, [("number", "b"), ("date", "d"), ("recipient", "r"), ("recipient_type", ""),
                               ("role", ""), ("item_desc", "r"), ("count", ""), ("serial", ""), ("status", "s")])
        sstat = wh.custody_stats()
        self.k.set([("إجمالي أذون الصرف", sstat["total"], BLUE), ("عهد سارية", sstat["active"], GREEN), ("عهد مفقودة", sstat["lost"], RED)])

    def _set(self, status):
        r = self.cur()
        if not r: return
        if r["status"] == status: theme.info(self, f"العهدة {r['number']} حالتها «{status}» بالفعل"); return
        if not theme.ask(self, f"العهدة {r['number']} — {r['item_desc']} — {r['recipient']}\n\nتتسجّل «{status}»؟", "حالة العهدة"): return
        try: wh.custody_set_status(r["id"], status, self.user.username)
        except ValueError as e: theme.warn(self, str(e)); return
        self.reload()


# ───────────────────────────────── سجلات بسيطة (معدات / موردي قطع غيار / مقاولون)
class _RegistryDialog(QDialog):
    def __init__(self, user, kind, parent=None):
        super().__init__(parent); self.user = user; self.kind = kind; self.setLayoutDirection(Qt.RightToLeft); self.setMinimumWidth(460)
        titles = {"equip": "إضافة معدة", "spare_sup": "إضافة مورد قطع غيار", "contractor": "إضافة شخص / فني"}
        self.setWindowTitle(titles.get(kind, "إضافة")); v = QVBoxLayout(self); f = QFormLayout(); self.fields = {}
        specs = {"equip": [("name", "اسم المعدة"), ("code", "كود المعدة"), ("etype", "النوع"), ("factory", "المصنع/الخط")],
                 "spare_sup": [("name", "اسم المورد"), ("code", "الكود"), ("phone", "التليفون"), ("note", "ملاحظات")],
                 "contractor": [("name", "اسم الشخص"), ("national_id", "الرقم القومي"), ("phone", "التليفون"), ("job", "المهنة/التخصص"), ("party", "المقاول/الجهة")]}
        for key, lbl in specs[kind]:
            e = QLineEdit(); self.fields[key] = e; f.addRow(lbl, e)
        v.addLayout(f); self.err = QLabel(""); self.err.setStyleSheet(f"color:{RED};font-weight:bold"); v.addWidget(self.err)
        bar = QHBoxLayout(); bar.addStretch(); bar.addWidget(theme.btn("إلغاء", "", self.reject)); bar.addWidget(theme.btn("💾 حفظ", "primary", self.save)); v.addLayout(bar)

    def save(self):
        g = {k: e.text() for k, e in self.fields.items()}
        try:
            if self.kind == "equip": wh.equip_add(g.get("name"), g.get("code"), g.get("etype"), g.get("factory"), self.user.username)
            elif self.kind == "spare_sup": wh.spare_supplier_add(g.get("name"), g.get("code"), g.get("phone"), g.get("note"), self.user.username)
            else: wh.contractor_add(g.get("name"), g.get("national_id"), g.get("phone"), g.get("job"), g.get("party"), self.user.username)
            self.accept()
        except Exception as e: self.err.setText(str(e))


class _RegistryTab(QWidget):
    SPECS = {
        "equip": ("قائمة المعدات والكبّات", "سجل المعدات والأجهزة بالمصنع", "➕ إضافة معدة جديدة",
                  ["كود", "اسم المعدة", "النوع", "المصنع", "الحالة"], (110, 260, 120, 140, 90),
                  [("code", "b"), ("name", "r"), ("etype", ""), ("factory", ""), ("state", "s")], "equip_list"),
        "spare_sup": ("قائمة موردي قطع الغيار", "الموردون المسجّلون لقطع الغيار", "➕ إضافة مورد جديد",
                      ["الكود", "اسم المورد", "التليفون", "ملاحظات", "الحالة"], (100, 280, 130, 180, 90),
                      [("code", "b"), ("name", "r"), ("phone", ""), ("note", "r"), ("state", "s")], "spare_supplier_list"),
        "contractor": ("دليل غير المعيّنين والمقاولين", "العمالة المؤقتة والفنيون الخارجيون والمقاولون", "➕ إضافة شخص / فني",
                       ["الاسم", "الرقم القومي", "التليفون", "المهنة", "المقاول/الجهة", "الحالة"], (200, 130, 120, 140, 180, 80),
                       [("name", "b"), ("national_id", ""), ("phone", ""), ("job", ""), ("party", "r"), ("state", "s")], "contractor_list"),
    }
    def __init__(self, user, kind):
        super().__init__(); self.user = user; self.kind = kind
        title, sub, addlbl, heads, widths, self._cols, self._getter = self.SPECS[kind]
        v = QVBoxLayout(self)
        v.addWidget(cw.banner(title, sub, [theme.btn(addlbl, "primary", self.new),
                                           theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, title))], BLUE))
        self.q = QLineEdit(); self.q.setPlaceholderText("بحث"); self.q.textChanged.connect(self.reload); v.addWidget(self.q)
        self.t = cw.table(heads, widths, multi=False); v.addWidget(self.t, 1); self.reload()

    def new(self):
        if _RegistryDialog(self.user, self.kind, self).exec(): self.reload()

    def reload(self, *_):
        rows = getattr(wh, self._getter)(q=self.q.text().strip())
        cw.fill(self.t, rows, self._cols)


class FinishedWarehousePage(WarehouseHub): KIND = "finished"


class ExportStoreWarehousePage(WarehouseHub): KIND = "export"


class SpareWarehousePage(WarehouseHub):
    KIND = "spare"
    def extra_tabs(self):
        from .fit import add_lazy
        add_lazy(self.tabs, lambda: _CustodyTab(self.user), "العهد الشخصية")
        add_lazy(self.tabs, lambda: _RegistryTab(self.user, "equip"), "المعدات والكبّات")
        add_lazy(self.tabs, lambda: _RegistryTab(self.user, "spare_sup"), "موردي قطع الغيار")
        add_lazy(self.tabs, lambda: _RegistryTab(self.user, "contractor"), "المقاولين وغير المعيّنين")
class CartonWarehousePage(WarehouseHub): KIND = "carton"
class PackagingWarehousePage(WarehouseHub): KIND = "packaging"
class RawWarehousePage(WarehouseHub): KIND = "raw"
class OilsWarehousePage(WarehouseHub): KIND = "oils"


# ───────────────────────────────── صفحة كل المخازن (تابات كبيرة جنب بعض فوق)
class AllWarehousesPage(QWidget):
    """المخازن كتابات كبيرة جنب بعض؛ تدوس على اسم المخزن فوق تفتح تاباته تحته.
    تحميل كسول: كل مخزن يتبني أول ما تفتح تابه (أسرع في الفتح)."""
    SPECS = [(FinishedWarehousePage, "مخزن الإنتاج التام"), (ExportStoreWarehousePage, "مخزن التصدير"), (SpareWarehousePage, "مخزن قطع الغيار"),
             (CartonWarehousePage, "مخزن الكرتون"), (PackagingWarehousePage, "مخزن مهمات التعبئة والتغليف"),
             (RawWarehousePage, "مخزن المواد الخام"), (OilsWarehousePage, "مخزن الزيوت والشحومات")]

    def __init__(self, user):
        super().__init__(); self.user = user
        v = QVBoxLayout(self); v.setContentsMargins(6, 6, 6, 6); v.setSpacing(0)
        # صلاحية لكل مخزن: نعرض بس المخازن اللي المستخدم مصرّح له بيها
        from .. import screen_perms as _SP
        vis = _SP.visible_tabs(user, "المخازن (كل المخازن)")
        self.SPECS = [sp for sp in AllWarehousesPage.SPECS if sp[1] in vis]
        if not self.SPECS:   # احتياطي: لو مفيش ولا مخزن (مفروض الشاشة أصلاً مش هتظهر)
            self.SPECS = list(AllWarehousesPage.SPECS)
        self.tabs = QTabWidget(); self.tabs.setLayoutDirection(Qt.RightToLeft)
        self.tabs.setStyleSheet(
            "QTabBar::tab{padding:12px 26px;margin-left:6px;border-radius:10px 10px 0 0;font-size:11pt;font-weight:bold;"
            "background:#F1F5F9;color:#334155;border:1px solid #CBD5E1;border-bottom:none;}"
            "QTabBar::tab:selected{background:#7A1026;color:white;border-color:#7A1026;}"
            "QTabBar::tab:hover:!selected{background:#E2E8F0;}"
            "QTabWidget::pane{border:1px solid #CBD5E1;border-radius:8px;top:-1px;background:white;}")
        self._built = [False] * len(self.SPECS)
        for _cls, name in self.SPECS:
            holder = QWidget(); hv = QVBoxLayout(holder); hv.setContentsMargins(0, 0, 0, 0)
            self.tabs.addTab(holder, name)
        from .fit import tab_rows
        v.addWidget(tab_rows(self.tabs, 4)); v.addWidget(self.tabs)
        self.tabs.currentChanged.connect(self._build)
        self._build(0)

    def refresh(self):
        h = self.tabs.currentWidget(); w = h.layout().itemAt(0).widget() if h and h.layout().count() else None
        if w is not None: w.fresh()

    def showEvent(self, e): super().showEvent(e); self.refresh()

    def _build(self, idx):
        if idx < 0: return
        if self._built[idx]: self.refresh(); return
        cls = self.SPECS[idx][0]
        holder = self.tabs.widget(idx)
        holder.layout().addWidget(cls(self.user))
        self._built[idx] = True
        from .fit import regrow
        regrow(holder)
