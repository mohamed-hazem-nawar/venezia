# -*- coding: utf-8 -*-
"""القوائم المالية — قائمة الدخل (الأرباح والخسائر) + المركز المالي (الميزانية).
تقارير قراءة فقط فوق محرّك القيود؛ تصنيف الحسابات تلقائي ويقدر المستخدم يراجعه ويعدّله."""
from PySide6.QtCore import Qt
from PySide6.QtGui import QColor
from PySide6.QtWidgets import (QWidget, QHBoxLayout, QVBoxLayout, QTableWidget, QTableWidgetItem,
                               QHeaderView, QDialog, QComboBox, QDialogButtonBox, QLabel, QAbstractItemView)
from .. import finance as fin
from . import theme, cycle_widgets as cw, table_tools as tt

COLOR = "#0F766E"


def _stmt_table():
    t = QTableWidget(0, 2); t.setHorizontalHeaderLabels(["البيان", "المبلغ"])
    t.setLayoutDirection(Qt.RightToLeft); t.verticalHeader().setVisible(False)
    t.setEditTriggers(QAbstractItemView.NoEditTriggers); t.setSelectionMode(QAbstractItemView.NoSelection)
    hh = t.horizontalHeader(); hh.setSectionResizeMode(0, QHeaderView.Stretch); hh.setSectionResizeMode(1, QHeaderView.ResizeToContents)
    t.setColumnWidth(1, 200)
    return t


def _fill(table, rows):
    """rows: list of (label, amount|None, style) — style: '', head, total, net."""
    table.setRowCount(len(rows))
    for i, (label, amt, style) in enumerate(rows):
        it = QTableWidgetItem("    " + label if style == "" else label)
        amt_it = QTableWidgetItem("" if amt is None else f"{amt:,.2f}")
        amt_it.setTextAlignment(Qt.AlignLeft | Qt.AlignVCenter)
        if style == "head":
            for x in (it, amt_it):
                f = x.font(); f.setBold(True); x.setFont(f); x.setBackground(QColor("#E2E8F0"))
        elif style == "total":
            for x in (it, amt_it):
                f = x.font(); f.setBold(True); x.setFont(f); x.setBackground(QColor("#F1F5F9"))
        elif style == "net":
            col = "#16A34A" if (amt or 0) >= 0 else "#DC2626"
            for x in (it, amt_it):
                f = x.font(); f.setBold(True); f.setPointSize(f.pointSize() + 1); x.setFont(f); x.setForeground(QColor(col))
        table.setItem(i, 0, it); table.setItem(i, 1, amt_it)


class AccountClassDialog(QDialog):
    """مراجعة وتعديل تصنيف الحسابات (أصل/خصم/حقوق ملكية/إيراد/مصروف)."""
    def __init__(self, parent=None):
        super().__init__(parent); self.setWindowTitle("مراجعة تصنيف الحسابات")
        self.setLayoutDirection(Qt.RightToLeft); self.setMinimumSize(560, 520)
        v = QVBoxLayout(self)
        v.addWidget(QLabel("التصنيف بيتحدد تلقائي؛ عدّل أي حساب غلط والقوائم هتتحدّث. الحساب المعدّل بإيدك بيفضل محفوظ."))
        self.t = QTableWidget(0, 2); self.t.setHorizontalHeaderLabels(["الحساب", "التصنيف"])
        self.t.setLayoutDirection(Qt.RightToLeft); self.t.verticalHeader().setVisible(False)
        self.t.horizontalHeader().setSectionResizeMode(0, QHeaderView.Stretch)
        self.t.setColumnWidth(1, 160); v.addWidget(self.t, 1)
        self._combos = []
        data = fin.accounts_with_class()
        self.t.setRowCount(len(data))
        for i, a in enumerate(data):
            it = QTableWidgetItem(a["account"]); it.setFlags(Qt.ItemIsEnabled)
            if a["custom"]:
                f = it.font(); f.setBold(True); it.setFont(f)
            self.t.setItem(i, 0, it)
            c = QComboBox(); c.addItems(["غير مصنّف"] + fin.ACC_CLASSES); c.setCurrentText(a["cls"])
            self.t.setCellWidget(i, 1, c); self._combos.append((a["account"], c))
        bb = QDialogButtonBox(QDialogButtonBox.Save | QDialogButtonBox.Cancel)
        bb.accepted.connect(self._save); bb.rejected.connect(self.reject)
        bb.button(QDialogButtonBox.Save).setText("حفظ التصنيف"); bb.button(QDialogButtonBox.Cancel).setText("إلغاء")
        v.addWidget(bb)

    def _save(self):
        for name, c in self._combos:
            cls = c.currentText()
            fin.set_account_class(name, "" if cls == "غير مصنّف" else cls)
        self.accept()


class IncomeStatementPage(QWidget):
    """قائمة الدخل (الأرباح والخسائر): الإيرادات − المصروفات = صافي الربح."""
    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner("قائمة الدخل (الأرباح والخسائر)",
                              "الإيرادات ناقص المصروفات = صافي الربح أو الخسارة خلال الفترة",
                              [theme.btn("مراجعة تصنيف الحسابات", "", self._classes),
                               theme.btn("⬇ تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "قائمة الدخل")),
                               theme.btn("تحديث", "", self.reload)], COLOR))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout(); self.dr = cw.DateRange(0, all_dates=True, on_change=self.reload)
        b.addWidget(self.dr); b.addStretch(); v.addLayout(b)
        self.warn = QLabel(""); self.warn.setStyleSheet("color:#B45309;font-weight:bold"); v.addWidget(self.warn)
        self.t = _stmt_table(); v.addWidget(self.t, 1)
        self.reload()

    def _classes(self):
        if AccountClassDialog(self).exec():
            self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range(); inc = fin.income_statement(d1, d2)
        rows = [("الإيرادات", None, "head")]
        for r in inc["revenues"]:
            rows.append((r["account"], r["amount"], ""))
        rows.append(("إجمالي الإيرادات", inc["total_revenue"], "total"))
        rows.append(("المصروفات", None, "head"))
        for r in inc["expenses"]:
            rows.append((r["account"], r["amount"], ""))
        rows.append(("إجمالي المصروفات", inc["total_expense"], "total"))
        rows.append(("صافي الربح (أو الخسارة)", inc["net_profit"], "net"))
        _fill(self.t, rows)
        self.k.set([("إجمالي الإيرادات", f"{inc['total_revenue']:,.2f}", "#0F766E"),
                    ("إجمالي المصروفات", f"{inc['total_expense']:,.2f}", "#CA8A04"),
                    ("صافي الربح", f"{inc['net_profit']:,.2f}", "#16A34A" if inc["net_profit"] >= 0 else "#DC2626")])
        self.warn.setText("⚠ حسابات غير مصنّفة مش داخلة في القائمة: " + "، ".join(inc["unclassified"]) if inc["unclassified"] else "")

    def refresh(self): self.reload()


class BalanceSheetPage(QWidget):
    """المركز المالي (الميزانية): الأصول = الخصوم + حقوق الملكية + صافي الربح."""
    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner("المركز المالي (الميزانية)",
                              "الأصول لازم تساوي الخصوم + حقوق الملكية + صافي الربح",
                              [theme.btn("مراجعة تصنيف الحسابات", "", self._classes),
                               theme.btn("⬇ تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "المركز المالي")),
                               theme.btn("تحديث", "", self.reload)], COLOR))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout(); self.dr = cw.DateRange(0, all_dates=True, on_change=self.reload)
        b.addWidget(self.dr); b.addStretch(); v.addLayout(b)
        self.warn = QLabel(""); self.warn.setStyleSheet("color:#B45309;font-weight:bold"); v.addWidget(self.warn)
        self.t = _stmt_table(); v.addWidget(self.t, 1)
        self.reload()

    def _classes(self):
        if AccountClassDialog(self).exec():
            self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range(); bs = fin.balance_sheet(d1, d2)
        rows = [("الأصول", None, "head")]
        for r in bs["assets"]:
            rows.append((r["account"], r["amount"], ""))
        rows.append(("إجمالي الأصول", bs["total_assets"], "total"))
        rows.append(("الخصوم (الالتزامات)", None, "head"))
        for r in bs["liabilities"]:
            rows.append((r["account"], r["amount"], ""))
        rows.append(("إجمالي الخصوم", bs["total_liabilities"], "total"))
        rows.append(("حقوق الملكية", None, "head"))
        for r in bs["equity"]:
            rows.append((r["account"], r["amount"], ""))
        rows.append(("صافي ربح الفترة", bs["net_profit"], ""))
        rows.append(("إجمالي حقوق الملكية", bs["total_equity"], "total"))
        rows.append(("إجمالي الخصوم + حقوق الملكية", bs["total_liab_equity"], "net"))
        _fill(self.t, rows)
        tag = "متوازن ✓" if bs["balanced"] else "فيه فرق ✗"
        self.k.set([("إجمالي الأصول", f"{bs['total_assets']:,.2f}", "#0F766E"),
                    ("الخصوم + حقوق الملكية", f"{bs['total_liab_equity']:,.2f}", "#CA8A04"),
                    ("التوازن", tag, "#16A34A" if bs["balanced"] else "#DC2626")])
        self.warn.setText("⚠ حسابات غير مصنّفة مش داخلة في الميزانية: " + "، ".join(bs["unclassified"]) if bs["unclassified"] else "")

    def refresh(self): self.reload()
