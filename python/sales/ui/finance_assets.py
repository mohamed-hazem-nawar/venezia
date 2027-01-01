# -*- coding: utf-8 -*-
"""الأصول الثابتة والإهلاك — سجل الأصول + إهلاك القسط الثابت + صافي القيمة الدفترية."""
from PySide6.QtCore import Qt, QDate
from PySide6.QtWidgets import (QWidget, QHBoxLayout, QVBoxLayout, QDialog, QFormLayout, QLineEdit,
                               QComboBox, QDoubleSpinBox, QSpinBox, QDateEdit, QDialogButtonBox, QLabel, QInputDialog)
from .. import finance as fin
from . import theme, cycle_widgets as cw

COLOR = "#7C3AED"


class AssetDialog(QDialog):
    """تسجيل أصل ثابت جديد مع معاينة الإهلاك الشهري."""
    def __init__(self, user, parent=None):
        super().__init__(parent); self.user = user; self.number = None
        self.setWindowTitle("أصل ثابت جديد"); self.setLayoutDirection(Qt.RightToLeft); self.setMinimumWidth(460)
        v = QVBoxLayout(self)
        ttl = QLabel("تسجيل أصل ثابت"); ttl.setStyleSheet("font-weight:bold;font-size:15px"); v.addWidget(ttl)
        f = QFormLayout()
        self.name = QLineEdit(); self.name.setPlaceholderText("مثلاً: ماكينة تقطيع / سيارة نقل"); f.addRow("اسم الأصل:", self.name)
        self.cat = QComboBox(); self.cat.addItems(fin.ASSET_CATS); f.addRow("التصنيف:", self.cat)
        self.cost = QDoubleSpinBox(); self.cost.setRange(0, 1e12); self.cost.setDecimals(2); self.cost.setGroupSeparatorShown(True); f.addRow("تكلفة الشراء:", self.cost)
        self.salvage = QDoubleSpinBox(); self.salvage.setRange(0, 1e12); self.salvage.setDecimals(2); self.salvage.setGroupSeparatorShown(True); f.addRow("القيمة التخريدية:", self.salvage)
        self.life = QSpinBox(); self.life.setRange(1, 100); self.life.setValue(5); f.addRow("العمر الإنتاجي (سنة):", self.life)
        self.date = QDateEdit(QDate.currentDate()); self.date.setCalendarPopup(True); self.date.setDisplayFormat("dd/MM/yyyy"); f.addRow("تاريخ الشراء:", self.date)
        self.notes = QLineEdit(); f.addRow("ملاحظات:", self.notes)
        v.addLayout(f)
        self.prev = QLabel(""); self.prev.setStyleSheet("color:#7C3AED;font-weight:bold"); v.addWidget(self.prev)
        self.cost.valueChanged.connect(self._preview); self.salvage.valueChanged.connect(self._preview); self.life.valueChanged.connect(self._preview)
        bb = QDialogButtonBox(QDialogButtonBox.Save | QDialogButtonBox.Cancel)
        bb.accepted.connect(self._save); bb.rejected.connect(self.reject)
        bb.button(QDialogButtonBox.Save).setText("حفظ"); bb.button(QDialogButtonBox.Cancel).setText("إلغاء")
        v.addWidget(bb); self._preview()

    def _preview(self):
        dep = fin.asset_depreciation(self.cost.value(), self.salvage.value(), self.life.value(), self.date.date().toPython())
        self.prev.setText(f"الإهلاك الشهري ≈ {dep['monthly']:,.2f}   |   السنوي ≈ {dep['monthly'] * 12:,.2f}")

    def _save(self):
        try:
            self.number = fin.add_asset(self.name.text(), self.cost.value(), self.life.value(),
                                        self.date.date().toPython(), self.salvage.value(), self.cat.currentText(),
                                        getattr(self.user, "username", ""), self.notes.text())
        except Exception as e:
            theme.warn(self, str(e)); return
        self.accept()


class FixedAssetsPage(QWidget):
    """سجل الأصول الثابتة: تكلفة + إهلاك شهري/مجمع + قيمة دفترية."""
    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner("الأصول الثابتة والإهلاك",
                              "سجل الأصول + إهلاك القسط الثابت + مجمع الإهلاك وصافي القيمة الدفترية",
                              [theme.btn("➕ أصل جديد", "primary", self.new_asset), theme.btn("تحديث", "", self.reload)], COLOR))
        self.k = cw.Kpis(4); v.addWidget(self.k)
        b = QHBoxLayout(); self.q = cw.search_box("بحث برقم / اسم الأصل…", self.reload); b.addWidget(self.q, 1)
        lbl = QLabel("الإهلاك محسوب حتى:"); b.addWidget(lbl)
        self.until = QDateEdit(QDate.currentDate()); self.until.setCalendarPopup(True); self.until.setDisplayFormat("dd/MM/yyyy")
        self.until.dateChanged.connect(self.reload); b.addWidget(self.until)
        b.addWidget(theme.btn("🗙 استبعاد المحدد", "", self._dispose)); v.addLayout(b)
        self.t = cw.table(["رقم", "اسم الأصل", "التصنيف", "تاريخ الشراء", "التكلفة", "العمر (سنة)",
                           "الإهلاك الشهري", "مجمع الإهلاك", "القيمة الدفترية"],
                          (80, 220, 160, 110, 120, 90, 120, 130, 130), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "الأصول الثابتة")); v.addWidget(self.t, 1)
        self.reload()

    def new_asset(self):
        d = AssetDialog(self.user, self)
        if d.exec():
            theme.info(self, f"اتسجّل الأصل برقم {d.number}"); self.reload()

    def _dispose(self):
        rid = cw.current_id(self.t)
        if rid is None:
            theme.info(self, "اختار أصل من الجدول الأول عشان تستبعده."); return
        reason, ok = QInputDialog.getText(self, "استبعاد أصل", "سبب الاستبعاد:")
        if not ok:
            return
        try:
            fin.dispose_asset(rid, reason, getattr(self.user, "username", ""))
        except Exception as e:
            theme.warn(self, str(e)); return
        self.reload()

    def reload(self, *_):
        until = self.until.date().toPython()
        rows = fin.assets_list(until, self.q.text())
        cw.fill(self.t, rows, [("number", "b"), ("name", ""), ("category", ""), ("purchase_date", "d"),
                               ("cost", "m"), ("life_years", "r"), ("monthly", "m"), ("accumulated", "m"), ("book", "m")], id_key="id")
        st = fin.assets_stats(until)
        self.k.set([("عدد الأصول", st["count"], theme.PRIMARY), ("إجمالي التكلفة", f"{st['cost']:,.2f}", COLOR),
                    ("مجمع الإهلاك", f"{st['accumulated']:,.2f}", "#CA8A04"),
                    ("صافي القيمة الدفترية", f"{st['book']:,.2f}", "#16A34A")])

    def refresh(self): self.reload()
