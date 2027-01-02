"""يوميات المشتريات والموردين (جوه الإدارة المالية):
سجل الموردين الموحّد + دليل الحسابات + يوميات الشراء بالنوع + اليومية الشهرية + إقرار الخصم نموذج 41."""
import datetime as dt
from PySide6.QtCore import Qt, QDate
from PySide6.QtWidgets import (QWidget, QVBoxLayout, QHBoxLayout, QDialog, QFormLayout, QComboBox, QDoubleSpinBox,
                               QLineEdit, QDateEdit, QLabel, QCheckBox, QTabWidget, QTableWidget, QTableWidgetItem,
                               QSpinBox, QAbstractItemView, QInputDialog)
from .. import db, suppliers as sup, form41, services as sv
from ..tafqeet import tafqeet
from . import theme, cycle_widgets as cw, table_tools as tt

COLOR = "#1E3A8A"
KINDS = {"خام": "المواد الخام", "قطع غيار": "قطع الغيار", "زيوت": "الزيوت والمحروقات", "تعبئة": "التعبئة والتغليف",
         "صيانة": "الصيانة والإصلاح", "كتابة وطباعة": "الكتابة والطباعة"}


def _tafqeet_row(lbl):
    lbl.setStyleSheet("color:#065F46;font-weight:bold;background:#ECFDF5;padding:6px;border-radius:6px")
    lbl.setWordWrap(True)


# ============================================================ سجل الموردين الموحّد
class SupplierDialog(QDialog):
    def __init__(self, parent=None, row=None):
        super().__init__(parent); self.setWindowTitle("مورد"); self.setLayoutDirection(Qt.RightToLeft); self.setMinimumWidth(560)
        self.sid = row["id"] if row else None
        v = QVBoxLayout(self); v.addWidget(theme.h2("بيانات المورد"))
        f = QFormLayout()
        self.name = QLineEdit(); f.addRow("اسم المورد الرسمي", self.name)
        self.tax = QLineEdit(); self.tax.setPlaceholderText("الرقم الضريبي"); f.addRow("الرقم الضريبي", self.tax)
        self.reg = QLineEdit(); f.addRow("السجل التجاري", self.reg)
        self.cat = QComboBox(); self.cat.addItems(sup.CATEGORIES); f.addRow("تصنيف التوريد", self.cat)
        self.act = QLineEdit(); self.act.setPlaceholderText("نشاط التوريد"); f.addRow("النشاط", self.act)
        self.contact = QLineEdit(); f.addRow("مسؤول الاتصال", self.contact)
        self.phone = QLineEdit(); f.addRow("الهاتف / الموبايل", self.phone)
        self.gov = QLineEdit(); f.addRow("المحافظة", self.gov)
        self.opening = QDoubleSpinBox(); self.opening.setRange(-1e9, 1e9); self.opening.setGroupSeparatorShown(True); f.addRow("رصيد افتتاحي (علينا)", self.opening)
        self.active = QCheckBox("مفعّل"); self.active.setChecked(True); f.addRow("", self.active)
        from . import cf_widgets as _cfw
        self._cf = _cfw.inputs("supplier"); _cfw.add_to_form(f, self._cf)
        v.addLayout(f)
        if row:
            self.name.setText(row.get("name", "")); self.tax.setText(row.get("tax_id", "")); self.reg.setText(row.get("reg_no", ""))
            self.cat.setCurrentText(row.get("category") or "خام"); self.act.setText(row.get("activity", "")); self.contact.setText(row.get("contact", ""))
            self.phone.setText(row.get("phone", "")); self.gov.setText(row.get("governorate", "")); self.opening.setValue(row.get("opening") or 0)
            self.active.setChecked(bool(row.get("active", True)))
            from ..models import Supplier as _Sup
            with db.session() as _s:
                _so = _s.get(_Sup, self.sid)
                if _so: _cfw.load(self._cf, _so)
        self.err = QLabel(""); self.err.setStyleSheet(f"color:{theme.RED}"); v.addWidget(self.err)
        h = QHBoxLayout(); h.addStretch(); h.addWidget(theme.btn("💾 حفظ", "primary", self.save)); h.addWidget(theme.btn("إلغاء", "", self.reject)); v.addLayout(h)

    def save(self):
        t = "".join(c for c in self.tax.text() if c.isdigit())
        if self.tax.text().strip() and len(t) != 9: self.err.setText("الرقم الضريبي لازم يبقى 9 أرقام (أو سيبه فاضي)"); return
        try:
            sup.save_supplier(dict(name=self.name.text(), tax_id=self.tax.text(), reg_no=self.reg.text(), category=self.cat.currentText(),
                                   activity=self.act.text(), contact=self.contact.text(), phone=self.phone.text(),
                                   governorate=self.gov.text(), opening=self.opening.value(), active=self.active.isChecked()), self.sid)
            from . import cf_widgets as _cfw
            from ..models import Supplier as _Sup
            with db.session() as _s:
                _so = _s.get(_Sup, self.sid) if self.sid else _s.query(_Sup).filter_by(name=self.name.text().strip()).order_by(_Sup.id.desc()).first()
                if _so: _cfw.save(_so, self._cf); _s.commit()
            self.accept()
        except Exception as e:
            self.err.setText(str(e))


class SuppliersRegisterPage(QWidget):
    TITLE = "سجل الموردين الموحّد"
    SUB = "الدليل المركزي الشامل لجميع موردي المصنع (قطع غيار • خامات • زيوت • تعبئة • خدمات)"

    def __init__(self, user):
        super().__init__(); self.user = user
        v = QVBoxLayout(self); v.setContentsMargins(20, 20, 20, 20); v.setSpacing(12)
        v.addWidget(cw.banner(self.TITLE, self.SUB, [theme.btn("➕ إضافة مورد جديد", "primary", self.add)], color=COLOR))
        self.k = cw.Kpis(6); v.addWidget(self.k)
        b = QHBoxLayout()
        self.q = QLineEdit(); self.q.setPlaceholderText("اكتب اسم المورد، الكود أو الرقم الضريبي…"); cw.live(self.q, self.reload)
        self.cat = cw.combo(["الكل"] + sup.CATEGORIES, first=None); self.cat.currentIndexChanged.connect(self.reload)
        b.addWidget(self.q, 1); b.addWidget(QLabel("التصنيف")); b.addWidget(self.cat)
        b.addWidget(theme.btn("🔎 تصفية", "primary", self.reload))
        b.addWidget(theme.btn("💵 دفعة لمورد", "green", self.pay))
        b.addWidget(theme.btn("📋 نموذج", "", self.template))
        b.addWidget(theme.btn("استيراد Excel", "excel", self.imp))
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "سجل_الموردين")))
        v.addLayout(b)
        self.t = cw.table(["الكود", "اسم المورد الرسمي", "الرقم الضريبي", "السجل التجاري", "التصنيف", "النشاط",
                           "مسؤول الاتصال", "الهاتف", "المحافظة", "الرصيد علينا", "الحالة"],
                          (70, 240, 110, 100, 90, 140, 130, 110, 90, 110), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "سجل الموردين"))
        v.addWidget(self.t, 1); self.reload()

    def reload(self, *_):
        cat = "" if self.cat.currentText() == "الكل" else self.cat.currentText()
        self.rows = sup.suppliers_list(q=self.q.text().strip(), category=cat)
        st = sup.supplier_stats()
        self.k.set([("إجمالي الموردين", st["total"], COLOR), ("الموردين المفعّلين", st["active"], theme.GREEN),
                    ("قطع غيار", st["by"].get("قطع غيار", 0), "#DC2626"), ("خامات ومواد أولية", st["by"].get("خام", 0), "#D97706"),
                    ("زيوت ومحروقات", st["by"].get("زيوت", 0), "#0E7490"), ("تعبئة وتغليف", st["by"].get("تعبئة", 0), "#0F766E")])
        self.t.setRowCount(0)
        for r in self.rows:
            i = self.t.rowCount(); self.t.insertRow(i)
            vals = [r["code"], r["name"], r["tax_id"], r["reg_no"], r["category"], r["activity"], r["contact"], r["phone"],
                    r["governorate"], f"{r['balance']:,.2f}", "مفعّل" if r["active"] else "موقوف"]
            for c, val in enumerate(vals):
                it = QTableWidgetItem(str(val)); it.setTextAlignment(Qt.AlignCenter)
                if c == 0: it.setData(Qt.UserRole, r["id"])
                self.t.setItem(i, c, it)
        from . import cf_widgets as _cfw
        from ..models import Supplier as _Sup
        _cfw.fill_grid(self.t, "supplier", _Sup, [r.get("id") for r in self.rows], 11)

    def _sel(self):
        r = self.t.currentRow()
        return self.rows[r] if 0 <= r < len(self.rows) else None

    def imp(self):
        from . import import_dialog as imp
        from .. import finance_import as fi
        if imp.run(self, self.user, "سجل الموردين", fi.import_suppliers): self.reload()

    def template(self):
        from . import import_dialog as imp
        head = ["اسم المورد", "الرقم الضريبي", "الكود", "السجل التجاري", "التصنيف", "النشاط",
                "المحافظة", "العنوان", "الهاتف", "مسؤول الاتصال", "رصيد افتتاحي", "الحالة"]
        ex = [["المتحدة للتوريدات العمومية", "625800214", "208", "", "زيوت", "توريد زيوت ومحروقات",
               "القاهرة", "", "01000000000", "عمرو عاشور", 0, "نشط"]]
        imp.save_template(self, "سجل الموردين", head, ex, notes=(
            "اسم المورد إجباري. لو الرقم الضريبي (أو الاسم) موجود بيتحدّث، ولو جديد بيتضاف.",
            "التصنيف: خام / قطع غيار / زيوت / تعبئة / خدمات.",
            "الحالة: نشط أو معطل."), choices={"الحالة": ["نشط", "معطل"], "التصنيف": ["خام", "قطع غيار", "زيوت", "تعبئة", "خدمات"]})

    def add(self):
        if SupplierDialog(self).exec(): self.reload()

    def edit(self):
        r = self._sel()
        if not r: theme.info(self, "اختار مورد الأول."); return
        if SupplierDialog(self, r).exec(): self.reload()

    def rec_edit(self, rid):
        r = next((x for x in self.rows if x["id"] == rid), None)
        if r and SupplierDialog(self, r).exec(): self.reload()

    def pay(self):
        r = self._sel()
        if not r: theme.info(self, "اختار مورد الأول."); return
        d = SupplierPayDialog(self.user, r, self)
        if d.exec(): self.reload(); theme.info(self, f"اتسجّلت الدفعة {d.number} ✓", "تم")

    def refresh(self): self.reload()


class SupplierPayDialog(QDialog):
    """دفعة لمورد: بتقلّل اللي علينا ليه، والنقدي بينزل من الخزنة."""
    def __init__(self, user, row, parent=None):
        super().__init__(parent); self.user, self.row = user, row; self.number = ""; self.setWindowTitle("دفعة لمورد"); self.setLayoutDirection(Qt.RightToLeft); self.setMinimumWidth(520)
        v = QVBoxLayout(self); v.addWidget(theme.h2(f"دفعة لمورد: {row['name']}")); f = QFormLayout(); b = QLabel(f"{row['balance']:,.2f} ج.م"); b.setStyleSheet("font-weight:bold;color:#B45309"); f.addRow("الرصيد علينا", b)
        self.amount = QDoubleSpinBox(); self.amount.setRange(0, 1e12); self.amount.setDecimals(2); self.amount.setGroupSeparatorShown(True); f.addRow("المبلغ *", self.amount)
        self.date = QDateEdit(QDate.currentDate()); self.date.setCalendarPopup(True); self.date.setDisplayFormat("dd/MM/yyyy"); f.addRow("التاريخ", self.date)
        self.method = QComboBox(); self.method.addItems(["نقدي", "بنك", "شيك"]); f.addRow("طريقة الدفع", self.method); self.ref = QLineEdit(); self.ref.setPlaceholderText("رقم الشيك / التحويل"); f.addRow("مرجع", self.ref); self.notes = QLineEdit(); f.addRow("ملاحظات", self.notes); v.addLayout(f)
        self.err = QLabel(""); self.err.setStyleSheet(f"color:{theme.RED};font-weight:bold"); v.addWidget(self.err)
        h = QHBoxLayout(); h.addStretch(); h.addWidget(theme.btn("إلغاء", "", self.reject)); h.addWidget(theme.btn("💾 حفظ الدفعة", "primary", self.save)); v.addLayout(h)

    def save(self):
        from .. import finance as fin
        a = self.amount.value(); m = self.method.currentText(); w = []
        if a <= 0: self.err.setText("اكتب المبلغ"); return
        if m == "شيك" and not self.ref.text().strip(): self.err.setText("اكتب رقم الشيك"); return
        if a > (self.row["balance"] or 0) + .005: w.append(f"⚠ المبلغ أكبر من الرصيد اللي علينا ({self.row['balance']:,.2f}) — الزيادة هتبقى مقدّم عند المورد.")
        if m == "نقدي": w += [x for x in [fin.cash_short(a)] if x]
        if w and not theme.ask(self, "\n\n".join(w) + "\n\nتكمّل؟"): return
        try: self.number = sup.pay_supplier(self.row["id"], a, self.user.username, self.date.date().toPython(), m, self.ref.text(), self.notes.text())
        except ValueError as e: self.err.setText(str(e)); return
        self.accept()


class SuppliersAccountsPage(SuppliersRegisterPage):
    """دليل وحسابات الموردين (FI Suppliers) — نفس الدليل بتركيز على الأرصدة."""
    TITLE = "دليل وحسابات الموردين"
    SUB = "إدارة بيانات الموردين وأرقام التسجيل الضريبي وتصنيفات التوريد لمخازن الشركة"


# ============================================================ فاتورة مشتريات (بالضريبة والخصم)
class PurchaseInvoiceDialog(QDialog):
    def __init__(self, user, kind, parent=None):
        super().__init__(parent); self.user = user; self.kind = kind
        self.setWindowTitle("إذن إضافة"); self.setLayoutDirection(Qt.RightToLeft); self.setMinimumWidth(720)
        v = QVBoxLayout(self); v.addWidget(theme.h2(f"إذن إضافة — {KINDS.get(kind, kind)}"))
        f = QFormLayout()
        # المورد: قائمة + كتابة بإيدك + F2
        self.sup = QComboBox(); self.sup.setEditable(True); self.sup.setInsertPolicy(QComboBox.NoInsert); self.sup.setMinimumHeight(34)
        for r in sup.suppliers_list(active_only=True):
            self.sup.addItem(f"{r['name']}  — {r['code']}", r["id"])
        self.sup.setCurrentIndex(-1); self.sup.lineEdit().setPlaceholderText("اختار المورد من القائمة أو اكتب اسم مورد جديد…")
        sr = QHBoxLayout(); sr.addWidget(self.sup, 1); sr.addWidget(theme.btn("🔍 F2", "", self._pick_supplier))
        f.addRow("المورد", sr)
        self.serial = QLabel("رقم الإذن: يتولّد تلقائيًا عند الحفظ (PU-تسلسلي)")
        self.serial.setStyleSheet("color:#6B7280"); f.addRow("رقم الإذن", self.serial)
        self.ref = QLineEdit(); self.ref.setPlaceholderText("رقم فاتورة المورد (اختياري)"); f.addRow("رقم الفاتورة", self.ref)
        self.date = QDateEdit(QDate.currentDate()); self.date.setCalendarPopup(True); self.date.setDisplayFormat("dd/MM/yyyy"); f.addRow("تاريخ الاستلام", self.date)
        # طبيعة التعامل: قائمة + كتابة بإيدك + كل نوع بنسبته — والقيم الجديدة بنسبتها بتتحفظ
        self.deal = QComboBox(); self.deal.setEditable(True); self.deal.setInsertPolicy(QComboBox.NoInsert)
        self._deal_rates = dict(form41.DEAL_RATES)          # نوع التعامل → نسبة خصم أ.ت.ص
        for pair in (sv.get_setting("purchase_deal_rates", "") or "").split("|"):
            if "=" in pair:
                nm, _, rt = pair.partition("=")
                try: self._deal_rates[nm.strip()] = float(rt)
                except ValueError: pass
        self.deal.addItems(list(self._deal_rates.keys()))
        self.deal.currentTextChanged.connect(self._on_deal_changed); f.addRow("طبيعة التعامل", self.deal)
        v.addLayout(f)
        # بنود الإذن: كود (اختياري) + بيان + كمية + سعر
        self.lt = QTableWidget(0, 4); self.lt.setHorizontalHeaderLabels(["كود الصنف (F2 أو فاضي)", "البيان", "الكمية", "سعر الوحدة"])
        self.lt.horizontalHeader().setStretchLastSection(True); self.lt.setMinimumHeight(150)
        self.lt.setColumnWidth(0, 180); self.lt.setColumnWidth(1, 220)
        self.lt.cellChanged.connect(self.recalc); v.addWidget(self.lt)
        hb = QHBoxLayout()
        hb.addWidget(theme.btn("📋 اختر صنف (F2)", "primary", self._pick_item))
        hb.addWidget(theme.btn("➕ سطر", "", self.add_line)); hb.addWidget(theme.btn("🗑 حذف سطر", "", self.del_line))
        hb.addStretch(); v.addLayout(hb)
        v.addWidget(theme.hint("كود الصنف: دوس F2 تختار من أصناف المخزن، أو اكتب كود جديد (هيتضاف تلقائي)، أو سيبه فاضي / 0 = بند بدون صنف."))
        self.add_line()
        # الضرائب
        g = QFormLayout()
        self.vat = QDoubleSpinBox(); self.vat.setRange(0, 100); self.vat.setValue(14); self.vat.setSuffix(" %"); self.vat.valueChanged.connect(self.recalc); g.addRow("ض.ق.م", self.vat)
        self.wht = QDoubleSpinBox(); self.wht.setRange(0, 100); self.wht.setSuffix(" %"); self.wht.valueChanged.connect(self.recalc); g.addRow("خصم أ.ت.ص (نموذج 41)", self.wht)
        self.sum = QLabel(""); self.sum.setStyleSheet("font-weight:bold"); g.addRow("الإجماليات", self.sum)
        v.addLayout(g)
        self.tf = QLabel(""); _tafqeet_row(self.tf); v.addWidget(self.tf)
        self.err = QLabel(""); self.err.setStyleSheet(f"color:{theme.RED}"); v.addWidget(self.err)
        h = QHBoxLayout(); h.addStretch(); h.addWidget(theme.btn("💾 حفظ الإذن", "primary", self.save)); h.addWidget(theme.btn("إلغاء", "", self.reject)); v.addLayout(h)
        self._on_deal_changed()                             # نسبة النوع المختار من الأول — غير كده الإذن بيتسجل بخصم 0% ومايظهرش في نموذج 41

    def keyPressEvent(self, e):
        if e.key() == Qt.Key_F2:
            self._pick_item(); return
        super().keyPressEvent(e)

    def add_line(self):
        i = self.lt.rowCount(); self.lt.insertRow(i)
        for c in range(4): self.lt.setItem(i, c, QTableWidgetItem(""))

    def del_line(self):
        r = self.lt.currentRow()
        if r >= 0: self.lt.removeRow(r); self.recalc()

    def _set_code(self, code):
        """يحط الكود في السطر الحالي، أو يضيف سطر جديد لو الحالي متملّي."""
        r = self.lt.currentRow()
        if r < 0 or (self.lt.item(r, 0) and self.lt.item(r, 0).text().strip()):
            self.add_line(); r = self.lt.rowCount() - 1
        self.lt.setItem(r, 0, QTableWidgetItem(code))

    def _pick_item(self):
        from ..models import Item
        from sqlalchemy import select
        k = sup._item_kind(self.kind)
        with db.session() as s:
            q = select(Item).where(Item.active == True)  # noqa
            if k: q = q.where(Item.kind == k)
            items = [(it.id, f"{it.code} — {it.name}", it.code) for it in s.scalars(q.order_by(Item.code))]
        if not items: theme.info(self, "مفيش أصناف مسجّلة في المخزن ده لسه."); return
        rows = [(iid, disp, False) for iid, disp, _c in items]
        dlg = cw.TablePicker(self, f"اختر صنف — {KINDS.get(self.kind, self.kind)}", rows)
        if dlg.exec():
            bycode = {iid: c for iid, _d, c in items}
            for iid in dlg.chosen: self._set_code(bycode.get(iid, ""))
            self.recalc()

    def _pick_supplier(self):
        rows = [(r["id"], f"{r['name']} — {r['code']}", False) for r in sup.suppliers_list(active_only=True)]
        if not rows: theme.info(self, "مفيش موردين — اكتب اسم المورد في الخانة."); return
        dlg = cw.TablePicker(self, "اختر مورد", rows)
        if dlg.exec() and dlg.chosen:
            idx = self.sup.findData(next(iter(dlg.chosen)))
            if idx >= 0: self.sup.setCurrentIndex(idx)

    def _lines(self):
        out = []
        for i in range(self.lt.rowCount()):
            code = (self.lt.item(i, 0).text() if self.lt.item(i, 0) else "").strip()
            name = (self.lt.item(i, 1).text() if self.lt.item(i, 1) else "").strip()
            qty = sv._f(self.lt.item(i, 2).text() if self.lt.item(i, 2) else 0)
            cost = sv._f(self.lt.item(i, 3).text() if self.lt.item(i, 3) else 0)
            has_code = code and code != "0"
            if not has_code and qty <= 0 and cost <= 0: continue    # سطر فاضي تمامًا
            out.append(dict(code=code, name=name, qty=qty, unit_cost=cost))
        return out

    def _on_deal_changed(self, *_):
        """لما طبيعة التعامل تتغيّر: لو ليها نسبة محفوظة نحطها تلقائي؛ لو نوع جديد نسيب النسبة للمستخدم."""
        if not hasattr(self, "wht"): return
        d = self.deal.currentText().strip()
        if d in self._deal_rates:
            self.wht.blockSignals(True); self.wht.setValue(self._deal_rates[d]); self.wht.blockSignals(False)
        self.recalc()

    def recalc(self, *_):
        if not hasattr(self, "wht"): return                 # لسه بيتبني
        before = sum((ln["qty"] or (1 if (not ln["code"] or ln["code"] == "0") else 0)) * ln["unit_cost"] for ln in self._lines())
        before = sv.r2(before); vat = sv.r2(before * self.vat.value() / 100); wht = sv.r2(before * self.wht.value() / 100); net = sv.r2(before + vat - wht)          # نفس تقريب الحفظ
        self.sum.setText(f"قبل الضريبة {before:,.2f}  +  ض.ق.م {vat:,.2f}  −  خصم {wht:,.2f}  =  صافي {net:,.2f} ج.م")
        self.tf.setText("التفقيط: " + tafqeet(net, "EGP"))

    def _resolve_supplier(self):
        sid = self.sup.currentData()
        if sid: return sid
        name = self.sup.currentText().strip()
        if not name: raise ValueError("اختار المورد من القائمة أو اكتب اسمه")
        for r in sup.suppliers_list(q=name):          # موجود بالاسم؟
            if (r["name"] or "").strip() == name: return r["id"]
        cat = self.kind if self.kind in ("خام", "قطع غيار", "زيوت", "تعبئة", "خدمات") else "خام"
        return sup.save_supplier(dict(name=name, category=cat))   # جديد → يتضاف تلقائي

    def _remember_deal(self):
        """يحفظ طبيعة التعامل بنسبتها الحالية — عشان تظهر وتقرا النسبة تلقائي المرة الجاية."""
        d = self.deal.currentText().strip()
        if not d: return
        rate = self.wht.value()
        # نحفظ لو نوع جديد، أو لو نسبته اتغيّرت عن المحفوظ
        if self._deal_rates.get(d) != rate:
            self._deal_rates[d] = rate
            extra = [f"{nm}={self._deal_rates[nm]:g}" for nm in self._deal_rates if nm not in form41.DEAL_RATES]
            sv.set_settings({"purchase_deal_rates": "|".join(extra)})

    def save(self):
        try:
            sid = self._resolve_supplier()
            lines = self._lines()
            if not lines: raise ValueError("ضيف سطر واحد على الأقل")
            self._remember_deal()
            num = sup.add_purchase(sid, lines, user_name=self.user.username, date=self.date.date().toPython(), ref=self.ref.text(),
                                   kind=self.kind, deal_type=self.deal.currentText(), vat_rate=self.vat.value(), wht_rate=self.wht.value())
            theme.info(self, f"تم حفظ إذن الإضافة رقم {num}")
            self.accept()
        except Exception as e:
            self.err.setText(str(e))


class PurchaseJournalPage(QWidget):
    KIND = "خام"

    def __init__(self, user):
        super().__init__(); self.user = user
        v = QVBoxLayout(self); v.setContentsMargins(20, 20, 20, 20); v.setSpacing(12)
        title = f"يومية مشتريات {KINDS.get(self.KIND, self.KIND)}"
        v.addWidget(cw.banner(title, "تسجيل ومتابعة فواتير المشتريات واحتساب ض.ق.م والخصم أ.ت.ص (نموذج 41)",
                              [theme.btn("➕ إذن إضافة جديد", "primary", self.new)], color=COLOR))
        self.k = cw.Kpis(5); v.addWidget(self.k)
        self.dr = cw.DateRange(all_dates=True, on_change=self.reload); v.addWidget(self.dr)
        b = QHBoxLayout(); b.addStretch(); b.addWidget(theme.btn("👁 معاينة الفاتورة", "", self.preview))
        b.addWidget(theme.btn("🚫 إلغاء فاتورة", "", self.cancel))
        b.addWidget(theme.btn("📋 نموذج Excel", "", self.template))
        b.addWidget(theme.btn("استيراد Excel", "excel", self.imp))
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, f"مشتريات_{self.KIND}"))); v.addLayout(b)
        self.t = cw.table(["رقم الإذن", "رقم الفاتورة", "التاريخ", "المورد", "الرقم الضريبي", "المبلغ قبل الضريبة",
                           "ض.ق.م 14%", "الخصم أ.ت.ص", "صافي المستحق", "الحالة"], (80, 100, 90, 200, 110, 120, 100, 100, 110), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "يومية المشتريات"))
        v.addWidget(self.t, 1); self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range(); self.rows = sup.purchases_list(d1=d1, d2=d2, kind=self.KIND)
        st = sup.purchases_stats(d1=d1, d2=d2, kind=self.KIND)
        self.k.set([("إجمالي الفواتير", st["count"], COLOR), ("إجمالي المشتريات", float(st["base"]), theme.GREEN),
                    ("ض.ق.م المضافة", float(st["vat"]), "#0E7490"), ("الخصم والتحصيل (أ.ت.ص)", float(st["wht"]), "#DC2626"),
                    ("مشتريات اليوم", float(st["today"]), "#D97706")])
        self.t.setRowCount(0)
        for r in self.rows:
            i = self.t.rowCount(); self.t.insertRow(i)
            vals = [r["number"], r["ref"], cw.dmy(r["date"]), r["supplier"], r["supplier_tax"], f"{r['before_tax']:,.2f}",
                    f"{r['vat']:,.2f}", f"{r['wht']:,.2f}", f"{r['total']:,.2f}", r["status"]]
            for c, val in enumerate(vals):
                it = QTableWidgetItem(str(val)); it.setTextAlignment(Qt.AlignCenter)
                if c == 0: it.setData(Qt.UserRole, r["id"])
                if r["status"] == "ملغاة": it.setForeground(Qt.red)
                self.t.setItem(i, c, it)

    def new(self):
        if PurchaseInvoiceDialog(self.user, self.KIND, self).exec(): self.reload()

    def preview(self):
        r = self.t.currentRow()
        if not (0 <= r < len(self.rows)): theme.info(self, "اختار فاتورة الأول."); return
        p = self.rows[r]
        from PySide6.QtWidgets import QDialog, QVBoxLayout, QLabel
        from .record_ui import RecordView
        from .. import records
        RecordView(records.info("purchases", p["id"]), self).exec()          # بالأصناف والطباعة — المعاينة القديمة كانت من غير أصناف

    def cancel(self):
        r = self.t.currentRow()
        if not (0 <= r < len(self.rows)): theme.info(self, "اختار فاتورة الأول."); return
        reason, ok = QInputDialog.getText(self, "إلغاء", "سبب الإلغاء:")
        if ok and reason.strip():
            sup.cancel_purchase(self.rows[r]["id"], reason, self.user.username); self.reload()

    _IMPORTERS = {"خام": "import_purchases_raw", "قطع غيار": "import_purchases_spare",
                  "زيوت": "import_purchases_oil", "تعبئة": "import_purchases_pack",
                  "صيانة": "import_purchases_maintenance", "كتابة وطباعة": "import_purchases_writing"}

    def imp(self):
        from . import import_dialog as imp
        from .. import finance_import as fi
        fn = getattr(fi, self._IMPORTERS.get(self.KIND, "import_purchases_raw"))
        if imp.run(self, self.user, f"مشتريات {KINDS.get(self.KIND, self.KIND)}", fn): self.reload()

    def template(self):
        from . import import_dialog as imp
        head = ["اسم المورد", "الرقم الضريبي", "رقم فاتورة المورد", "التاريخ", "طبيعة التعامل",
                "المبلغ قبل الضريبة", "نسبة ض.ق.م", "نسبة الخصم", "ملاحظات"]
        ex = [["المتحدة للتوريدات العمومية", "625800214", "6122", "2026-10-03", "زيوت ومحروقات", 8000, 14, 3, ""]]
        imp.save_template(self, f"مشتريات {KINDS.get(self.KIND, self.KIND)}", head, ex, notes=(
            "المبلغ قبل الضريبة إجباري. المورد بيتعرّف بالرقم الضريبي أو الاسم (لو مش موجود بيتضاف تلقائياً).",
            "طبيعة التعامل بتحدّد نسبة الخصم أ.ت.ص (نموذج 41) لو سبت «نسبة الخصم» فاضية: توريدات/مقاولات/نقل 1% · خدمات/زيوت/مطبوعات 3% · عمولة/مهن حرة 5%.",
            "التاريخ بصيغة YYYY-MM-DD. الفاتورة بتدخل «مسجلة» وبتظهر في نموذج 41 تلقائياً."),
            choices={"طبيعة التعامل": ["توريدات", "مقاولات", "خدمات", "زيوت ومحروقات", "عمولة / سمسرة", "مهن حرة", "نقل وشحن", "مطبوعات ودعاية", "أخرى"]})

    def refresh(self): self.reload()


class RawPurchasesPage(PurchaseJournalPage): KIND = "خام"
class SparePurchasesPage(PurchaseJournalPage): KIND = "قطع غيار"
class OilPurchasesPage(PurchaseJournalPage): KIND = "زيوت"
class PackPurchasesPage(PurchaseJournalPage): KIND = "تعبئة"
class MaintenancePurchasesPage(PurchaseJournalPage): KIND = "صيانة"
class WritingPurchasesPage(PurchaseJournalPage): KIND = "كتابة وطباعة"


# ============================================================ اليومية الشهرية
class MonthlyPurchasesPage(QWidget):
    def __init__(self, user):
        super().__init__(); self.user = user
        v = QVBoxLayout(self); v.setContentsMargins(20, 20, 20, 20); v.setSpacing(12)
        v.addWidget(cw.banner("اليومية الشهرية للمشتريات", "كشف إجمالي وتفصيلي لحركات وفواتير المشتريات والضرائب والخصومات خلال الشهر", color=COLOR))
        self.k = cw.Kpis(4); v.addWidget(self.k)
        b = QHBoxLayout()
        self.year = QSpinBox(); self.year.setRange(2020, 2100); self.year.setValue(dt.date.today().year)
        self.month = QComboBox(); self.month.addItems([f"{m:02d} - {n}" for m, n in enumerate(
            ["يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"], 1)])
        self.month.setCurrentIndex(dt.date.today().month - 1)
        b.addWidget(QLabel("السنة")); b.addWidget(self.year); b.addWidget(QLabel("الشهر")); b.addWidget(self.month)
        b.addWidget(theme.btn("📊 استعراض اليومية", "primary", self.reload)); b.addStretch()
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "اليومية_الشهرية"))); v.addLayout(b)
        self.t = cw.table(["#", "النوع", "رقم الإذن", "رقم الفاتورة", "التاريخ", "المورد", "الرقم الضريبي",
                           "المبلغ الأساسي", "ض.ق.م", "الخصم أ.ت.ص", "صافي المستحق"], (50, 80, 80, 100, 90, 200, 110, 110, 90, 100), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "اليومية الشهرية للمشتريات"))
        v.addWidget(self.t, 1); self.reload()

    def reload(self, *_):
        d = form41.monthly(self.year.value(), self.month.currentIndex() + 1)
        self.k.set([("عدد الفواتير", d["count"], COLOR), ("إجمالي المشتريات", float(d["base"]), theme.GREEN),
                    ("ض.ق.م المضافة", float(d["vat"]), "#0E7490"), ("صافي المستحق للموردين", float(d["net"]), "#DC2626")])
        self.t.setRowCount(0)
        for r in d["rows"]:
            i = self.t.rowCount(); self.t.insertRow(i)
            vals = [r["n"], KINDS.get(r["kind"], r["kind"]), r["number"], r["invoice"], cw.dmy(r["date"]), r["supplier"],
                    r["tax_no"], f"{r['base']:,.2f}", f"{r['vat']:,.2f}", f"{r['wht']:,.2f}", f"{r['net']:,.2f}"]
            for c, val in enumerate(vals):
                it = QTableWidgetItem(str(val)); it.setTextAlignment(Qt.AlignCenter); self.t.setItem(i, c, it)

    def refresh(self): self.reload()


# ============================================================ إقرار الخصم نموذج 41
class Form41Page(QWidget):
    def __init__(self, user):
        super().__init__(); self.user = user
        v = QVBoxLayout(self); v.setContentsMargins(20, 20, 20, 20); v.setSpacing(12)
        v.addWidget(cw.banner("إقرار الخصم والتحصيل الربع سنوي (نموذج 41)",
                              "تقرير مبالغ الخصم تحت حساب الضريبة المسددة للموردين لتقديمها لمصلحة الضرائب المصرية",
                              [theme.btn("🖨 طباعة نموذج 41 المعتمد", "", self.print_form)], color="#991B1B"))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout()
        self.year = QSpinBox(); self.year.setRange(2020, 2100); self.year.setValue(dt.date.today().year)
        self.q = QComboBox(); self.q.addItems([lbl for lbl, _, _ in form41.QUARTERS]); self.q.setCurrentIndex((dt.date.today().month - 1) // 3)
        b.addWidget(QLabel("السنة الضريبية")); b.addWidget(self.year); b.addWidget(QLabel("الربع السنوي")); b.addWidget(self.q, 1)
        b.addWidget(theme.btn("⤓ استخراج نموذج 41", "primary", self.reload))
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "نموذج_41"))); v.addLayout(b)
        self.t = cw.table(["#", "الرقم الضريبي للممول", "اسم الممول (المورد)", "رقم الفاتورة", "تاريخ التعامل",
                           "طبيعة التعامل", "القيمة الإجمالية للتعامل", "النسبة", "الضريبة المحصلة"],
                          (50, 150, 220, 100, 100, 130, 150, 70), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "نموذج 41"))
        v.addWidget(self.t, 1); self.reload()

    def reload(self, *_):
        self.rep = form41.report(self.year.value(), self.q.currentIndex() + 1)
        self.k.set([("عدد العمليات الخاضعة للخصم", self.rep["count"], "#991B1B"),
                    ("إجمالي وعاء الخصم (القيمة الأساسية)", float(self.rep["base"]), theme.GREEN),
                    ("إجمالي الضريبة المستقطعة (الواجب توريدها)", float(self.rep["tax"]), "#D97706")])
        self.t.setRowCount(0)
        for r in self.rep["rows"]:
            i = self.t.rowCount(); self.t.insertRow(i)
            vals = [r["n"], r["tax_no"], r["supplier"], r["invoice"], cw.dmy(r["date"]), r["deal_type"],
                    f"{r['base']:,.2f}", f"{r['rate']:g}%", f"{r['tax']:,.2f}"]
            for c, val in enumerate(vals):
                it = QTableWidgetItem(str(val)); it.setTextAlignment(Qt.AlignCenter); self.t.setItem(i, c, it)

    def print_form(self):
        if not self.rep["rows"]: theme.info(self, "مفيش عمليات في الربع ده."); return
        from .. import services as _sv
        company = _sv.get_setting("company_name_ar") or "شركة سيراميكا فينيسيا (ش.م.م)"
        tax_id = _sv.get_setting("company_tax_id") or _sv.get_setting("tax_id") or "………………"
        C = "border:1px solid #333;padding:4px"
        body = "".join(
            f"<tr><td style='{C};text-align:center'>{r['n']}</td><td style='{C};text-align:center'>{r['tax_no']}</td>"
            f"<td style='{C}'>{r['supplier']}</td><td style='{C};text-align:center'>{r['invoice']}</td>"
            f"<td style='{C};text-align:center'>{cw.dmy(r['date'])}</td><td style='{C}'>{r['deal_type']}</td>"
            f"<td style='{C};text-align:left'>{r['base']:,.2f}</td><td style='{C};text-align:center'>{r['rate']:g}%</td>"
            f"<td style='{C};text-align:left'>{r['tax']:,.2f}</td></tr>" for r in self.rep["rows"])
        html = f"""<html dir="rtl"><body style="font-family:Tahoma;font-size:10.5pt;color:#111">
  <div style="text-align:center;margin-bottom:8px">
    <div style="font-size:13pt;font-weight:bold">مصلحة الضرائب المصرية</div>
    <div style="font-size:12pt;font-weight:bold;margin-top:3px">كشف الخصم والتحصيل تحت حساب الضريبة (نموذج 41)</div></div>
  <table width="100%" style="margin-bottom:8px;font-size:10pt">
    <tr><td><b>اسم الممول (الجهة المقدّمة):</b> {company}</td><td style="text-align:left"><b>الرقم الضريبي:</b> {tax_id}</td></tr>
    <tr><td><b>عن الفترة:</b> {self.rep['label']} {self.rep['year']}</td><td style="text-align:left"><b>تاريخ الإعداد:</b> {dt.date.today():%d/%m/%Y}</td></tr></table>
  <table width="100%" style="border-collapse:collapse;font-size:9.5pt">
    <tr style="background:#E5E7EB">
      <th style="{C}">م</th><th style="{C}">الرقم الضريبي للممول</th><th style="{C}">اسم الممول (المورد)</th>
      <th style="{C}">رقم الفاتورة</th><th style="{C}">تاريخ التعامل</th><th style="{C}">طبيعة التعامل</th>
      <th style="{C}">القيمة الإجمالية</th><th style="{C}">النسبة</th><th style="{C}">الضريبة المحصلة</th></tr>
    {body}
    <tr style="background:#F3F4F6;font-weight:bold"><td colspan="6" style="{C};text-align:center">الإجمالي</td>
      <td style="{C};text-align:left">{self.rep['base']:,.2f}</td><td style="{C}"></td>
      <td style="{C};text-align:left">{self.rep['tax']:,.2f}</td></tr></table>
  <p style="text-align:center;border:1px dashed #333;padding:5px;margin-top:8px">
    إجمالي الضريبة المحصلة والواجب توريدها: # {tafqeet(self.rep['tax'], 'EGP')} #</p>
  <table width="100%" style="margin-top:30px;text-align:center;font-size:10pt"><tr>
    <td>المحاسب المسؤول<br><br>………………</td><td>رئيس قسم الضرائب والمراجعة<br><br>………………</td>
    <td>مدير المالية العام<br><br>………………</td></tr></table></body></html>"""
        tt.print_html(self, "نموذج 41 — الخصم والتحصيل من المنبع", html)

    def refresh(self): self.reload()


# ============================================================ الهَب الرئيسي (تاب داخل الإدارة المالية)
class PurchasesHub(QWidget):
    def __init__(self, user):
        super().__init__(); self.user = user
        v = QVBoxLayout(self); v.setContentsMargins(0, 0, 0, 0)
        self.tabs = QTabWidget(); v.addWidget(self.tabs)
        self.pages = [
            ("سجل الموردين الموحّد", SuppliersRegisterPage(user)),
            ("دليل وحسابات الموردين", SuppliersAccountsPage(user)),
            ("مشتريات المواد الخام", RawPurchasesPage(user)),
            ("مشتريات قطع الغيار", SparePurchasesPage(user)),
            ("مشتريات الزيوت والمحروقات", OilPurchasesPage(user)),
            ("مشتريات التعبئة والتغليف", PackPurchasesPage(user)),
            ("اليومية الشهرية للمشتريات", MonthlyPurchasesPage(user)),
            ("إقرار الخصم (نموذج 41)", Form41Page(user)),
        ]
        for name, pg in self.pages:
            self.tabs.addTab(pg, name)
        self.tabs.currentChanged.connect(self._refresh_tab)

    def _refresh_tab(self, i):
        pg = self.pages[i][1]
        if hasattr(pg, "refresh"): pg.refresh()

    def refresh(self):
        if self.pages: self.pages[self.tabs.currentIndex()][1].refresh()
