"""المرتجعات: مرتجع على فاتورة مبيعات نهائية (بيرجّع الكمية للمخزن، ويتبعت للضرائب كإشعار خصم)."""
from PySide6.QtCore import Qt, QDate
from PySide6.QtWidgets import (QDialog, QVBoxLayout, QHBoxLayout, QFormLayout, QLineEdit, QTableWidget, QTableWidgetItem,
                               QAbstractItemView, QLabel, QDateEdit, QDoubleSpinBox, QHeaderView)
from sqlalchemy import select, func
from .. import db, services as sv
from ..models import Invoice
from . import theme
from .invoices_page import InvoicesPage
from .print_invoice import print_invoice


class ReturnDialog(QDialog):
    def __init__(self, user, parent=None, invoice_number=""):
        super().__init__(parent); self.user = user; self.inv_id = None; self.info = None
        self.setWindowTitle("مرتجع مبيعات جديد"); self.resize(1100, 620)
        v = QVBoxLayout(self); v.addWidget(theme.title("مرتجع مبيعات جديد"))
        top = QHBoxLayout()
        self.num = QLineEdit(invoice_number); self.num.setPlaceholderText("رقم فاتورة المبيعات (مثلاً A-125)")
        self.num.returnPressed.connect(self.load); top.addWidget(QLabel("الفاتورة الأصلية")); top.addWidget(self.num, 1); top.addWidget(theme.btn("تحميل الفاتورة", "primary", self.load))
        self.date = QDateEdit(QDate.currentDate()); self.date.setCalendarPopup(True); self.date.setDisplayFormat("dd/MM/yyyy")
        top.addWidget(QLabel("تاريخ المرتجع")); top.addWidget(self.date); v.addLayout(top)
        self.head = theme.hint("اكتب رقم الفاتورة ودوس «تحميل الفاتورة». المرتجع بياخد نفس أسعار وخصم الفاتورة الأصلية."); v.addWidget(self.head)
        self.t = QTableWidget(0, 9)
        self.t.setHorizontalHeaderLabels(["الكود", "الصنف", "المقاس", "الفرز", "المباع م2", "المتاح للمرتجع", "سعر المتر", "الكمية المرتجعة م2", "كام كرتونة"])
        self.t.verticalHeader().setVisible(False); self.t.setSelectionMode(QAbstractItemView.NoSelection)
        self.t.horizontalHeader().setSectionResizeMode(1, QHeaderView.Stretch); v.addWidget(self.t, 1)
        f = QFormLayout(); self.notes = QLineEdit(); self.notes.setPlaceholderText("سبب المرتجع (كسر، تغيير لون، ...)"); f.addRow("سبب المرتجع *", self.notes); v.addLayout(f)
        self.total = QLabel(""); self.total.setStyleSheet("font-size:13pt;font-weight:bold;color:#312e81"); v.addWidget(self.total)
        self.err = QLabel(""); self.err.setStyleSheet(f"color:{theme.RED}"); self.err.setWordWrap(True); v.addWidget(self.err)
        act = QHBoxLayout()
        act.addWidget(theme.btn("المرتجع كله", "", self.all_qty))
        act.addStretch(); act.addWidget(theme.btn("حفظ كمسودة", "", lambda: self.save("مسودة")))
        act.addWidget(theme.btn("حفظ واعتماد (يرجع للمخزن)", "green", lambda: self.save("نهائية")))
        act.addWidget(theme.btn("إلغاء", "", self.reject)); v.addLayout(act)
        self.spins = []
        if invoice_number: self.load()

    def load(self):
        num = self.num.text().strip()
        with db.session() as s:
            v = s.scalar(select(Invoice).where(func.upper(Invoice.number) == num.upper(), Invoice.kind == "sale")); iid = v and v.id; self.cur = "$" if v and v.currency == "USD" else "ج.م"; my = sv.my_channels(self.user)
            if v and my is not None and v.channel not in my: self.err.setText("الفاتورة دي مش تبع قسمك."); return
        if not iid: self.err.setText(f"مفيش فاتورة مبيعات رقم «{num}»"); return
        try: self.info = sv.returnable_lines(iid)
        except ValueError as e: self.err.setText(str(e)); return
        self.inv_id = iid; self.err.setText("")
        eta = self.info["eta_status"] or "لم ترسل"
        self.head.setText(f"الفاتورة {self.info['number']} — العميل: {self.info['customer']} — بتاريخ {self.info['date']:%d/%m/%Y} — حالة الضرائب: {eta}")
        ls = self.info["lines"]; self.t.setRowCount(len(ls)); self.spins = []
        for r, l in enumerate(ls):
            for c, val in enumerate((l["code"], l["description"], l["size"], l["sorting"], f"{l['sold']:g}", f"{l['left']:g}", f"{l['unit_price']:,.2f}")):
                it = QTableWidgetItem(val); it.setFlags(Qt.ItemIsEnabled); self.t.setItem(r, c, it)
            sp = QDoubleSpinBox(); sp.setRange(0, 1e7); sp.setButtonSymbols(QDoubleSpinBox.NoButtons);          # الحد بيتراجع برسالة — الخانة كانت بتبلع الرقم (200 تبقى 20)
            self.t.setItem(r, 8, QTableWidgetItem("")); sp.setDecimals(3); sp.setKeyboardTracking(False); sp.setEnabled(l["left"] > 0)
            sp.valueChanged.connect(self.recalc); self.t.setCellWidget(r, 7, sp); self.spins.append(sp)
        self.recalc()

    def all_qty(self):
        if not self.info: return
        for sp, l in zip(self.spins, self.info["lines"]): sp.setValue(l["left"])

    def qtys(self):
        return {l["line_id"]: sp.value() for sp, l in zip(self.spins, self.info["lines"]) if sp.value() > 0} if self.info else {}

    def recalc(self, *_):
        if not self.info: return
        over = [f"{l['code']}: كتبت {sp.value():g} والمتاح {l['left']:g}" for sp, l in zip(self.spins, self.info["lines"]) if sp.value() > l["left"] + 1e-6]
        for sp, l in zip(self.spins, self.info["lines"]): sp.setStyleSheet("background:#FEE2E2" if sp.value() > l["left"] + 1e-6 else "")
        for r, (sp, l) in enumerate(zip(self.spins, self.info["lines"])): self.t.item(r, 8).setText(f"{sv.r2(sp.value() * l['boxes_per_m']):g}" if sp.value() else ""); self.t.item(r, 8).setFlags(Qt.ItemIsEnabled)
        self.err.setText("الكمية أكبر من المتاح للمرتجع — " + "، ".join(over) if over else ""); self.over = bool(over)
        calc = [sv.calc_line(sp.value(), l["unit_price"], l["discount_pct"], l["vat_rate"]) for sp, l in zip(self.spins, self.info["lines"])]
        t = sv.calc_totals(calc)
        self.total.setText(f"الصافي: {t['net']:,.2f}   الضريبة: {t['vat']:,.2f}   إجمالي المرتجع: {t['total']:,.2f} {self.cur}")

    def save(self, status):
        if not self.inv_id: self.err.setText("حمّل الفاتورة الأصلية الأول"); return
        self.recalc()
        if self.over: return
        if not self.qtys(): self.err.setText("اكتب الكمية المرتجعة"); return
        if not self.notes.text().strip(): self.err.setText("اكتب سبب المرتجع"); self.notes.setFocus(); return
        if status == "نهائية" and not theme.ask(self, "تعتمد المرتجع؟ الكمية هترجع للمخزن ومش هتقدر تعدّله."): return
        try:
            self.ret_id = sv.create_return(self.inv_id, self.qtys(), self.user.username, self.date.date().toPython(), self.notes.text().strip(), status)
        except ValueError as e: self.err.setText(str(e)); return
        self.accept()


class ReturnsPage(InvoicesPage):
    KIND = "return"; TITLE = "المرتجعات"; SUB = "مرتجعات المبيعات من العملاء — المرتجع بيرجّع الكمية للمخزون وبيتبعت للضرائب كإشعار"

    def __init__(self, user):
        super().__init__(user)
        self.q.setPlaceholderText("بحث: رقم المرتجع / اسم العميل")
        self.t._orig_headers[0] = "رقم المرتجع"; self.t.setHorizontalHeaderItem(0, QTableWidgetItem("رقم المرتجع"))
        for b in self.findChildren(type(theme.btn(""))):
            t = b.text()
            if t in ("استيراد فواتير Excel", "نموذج ملف الاستيراد"): b.hide()
            elif t == "إلغاء الفاتورة": b.setText("إلغاء المرتجع")
            elif t == "طباعة الفاتورة / PDF": b.setText("طباعة المرتجع / PDF")
            elif t == "تصدير الفاتورة Excel": b.setText("تصدير المرتجع Excel")
            elif t == "فتح": b.setText("فتح / اعتماد")

    def new(self):
        d = ReturnDialog(self.user, self)
        if d.exec(): self.reload()

    def open(self):
        i = self._id()
        if not i: return
        with db.session() as s: inv = s.get(Invoice, i); st, num = inv.status, inv.number
        if st == "مسودة":
            if theme.ask(self, f"المرتجع {num} مسودة. تعتمده دلوقتي؟ (الكمية هترجع للمخزن)"):
                try: sv.set_status(i, "نهائية", self.user.username)
                except ValueError as e: theme.warn(self, str(e))
                self.reload()
        else:
            try: theme.info(self, "اتحفظ الـ PDF في:\n" + print_invoice(i), "تم")
            except Exception as e: theme.warn(self, f"مقدرتش أعمل PDF: {e}")


class CashReturnsPage(ReturnsPage):
    CHANNEL = "cash"; TITLE = "مرتجعات النقدي"


class ExportReturnsPage(ReturnsPage):
    CHANNEL = "export"; TITLE = "مرتجعات التصدير"
