# -*- coding: utf-8 -*-
"""قيود اليومية — دفتر اليومية العام: قيد يدوي متوازن (مدين = دائن) + عرض القيود المسجّلة.
جدول منفصل تمامًا، بيتضاف من غير ما يلمس أي عملية تانية، وبيظهر في الأستاذ العام وميزان المراجعة."""
from PySide6.QtCore import Qt, QDate
from PySide6.QtWidgets import (QWidget, QHBoxLayout, QComboBox, QDoubleSpinBox,
                               QLineEdit, QDateEdit, QLabel, QTableWidget, QTableWidgetItem, QHeaderView)
from .. import finance as fin, services as sv
from . import theme, cycle_widgets as cw

COLOR = "#0F766E"


class JournalGrid(QTableWidget):
    """سطور القيد: الحساب | حساب فرعي | مدين | دائن | بيان. الحساب combo يختار من الشجرة أو يكتب."""
    COLS = ["الحساب", "حساب فرعي / مركز تكلفة", "مدين", "دائن", "بيان"]

    def __init__(self, on_total=None):
        super().__init__(0, len(self.COLS)); self.on_total = on_total
        self.setHorizontalHeaderLabels(self.COLS); self.setLayoutDirection(Qt.RightToLeft)
        self.setMinimumHeight(210)
        self._map = {}
        try:
            for m in fin.account_tree(): self._map[m["name"]] = [x["name"] for x in m.get("subs", [])]
        except Exception: self._map = {}
        self._names = fin.ledger_account_names()
        hh = self.horizontalHeader()
        for i, mode in enumerate([QHeaderView.Stretch, QHeaderView.Stretch, QHeaderView.ResizeToContents,
                                  QHeaderView.ResizeToContents, QHeaderView.Stretch]):
            hh.setSectionResizeMode(i, mode)

    def _combo(self, items, cur=""):
        c = QComboBox(); c.setEditable(True); c.setInsertPolicy(QComboBox.NoInsert); c.addItem("")
        for it in items: c.addItem(it)
        if cur: c.setCurrentText(cur)
        return c

    def _spin(self, val=0.0):
        s = QDoubleSpinBox(); s.setRange(0, 1e12); s.setDecimals(2); s.setGroupSeparatorShown(True); s.setValue(float(val or 0))
        s.valueChanged.connect(self._recalc); return s

    def add_row(self, account="", sub="", debit=0.0, credit=0.0, notes=""):
        r = self.rowCount(); self.insertRow(r)
        cm = self._combo(self._names, account); self.setCellWidget(r, 0, cm)
        cs = self._combo(self._map.get(account, []), sub); self.setCellWidget(r, 1, cs)
        cm.currentTextChanged.connect(lambda t, row=r: self._refill_sub(row, t))
        self.setCellWidget(r, 2, self._spin(debit))
        self.setCellWidget(r, 3, self._spin(credit))
        self.setItem(r, 4, QTableWidgetItem(notes))
        self._recalc()

    def _refill_sub(self, row, main):
        cs = self.cellWidget(row, 1)
        if not cs: return
        cur = cs.currentText(); cs.clear(); cs.addItem("")
        for x in self._map.get(main, []): cs.addItem(x)
        cs.setCurrentText(cur)

    def _recalc(self, *_):
        if self.on_total: self.on_total(*self.totals())

    def totals(self):
        td = tc = 0.0
        for r in range(self.rowCount()):
            d = self.cellWidget(r, 2); c = self.cellWidget(r, 3)
            td += d.value() if d else 0; tc += c.value() if c else 0
        return round(td, 2), round(tc, 2)

    def lines(self):
        out = []
        for r in range(self.rowCount()):
            cm = self.cellWidget(r, 0); acc = cm.currentText().strip() if cm else ""
            cs = self.cellWidget(r, 1); sub = cs.currentText().strip() if cs else ""
            d = self.cellWidget(r, 2); deb = d.value() if d else 0
            c = self.cellWidget(r, 3); cre = c.value() if c else 0
            notes = self.item(r, 4).text().strip() if self.item(r, 4) else ""
            if acc and (deb or cre): out.append(dict(account=acc, sub=sub, debit=deb, credit=cre, notes=notes))
        return out

    def reset(self):
        self.setRowCount(0); self.add_row(); self.add_row()


class JournalEntryPage(QWidget):
    """شاشة قيود اليومية: إدخال قيد متوازن + قائمة القيود المسجّلة."""
    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner("قيود اليومية (دفتر اليومية العام)",
                              "قيد يدوي متوازن — إجمالي المدين لازم يساوي إجمالي الدائن — بيظهر في الأستاذ العام وميزان المراجعة",
                              [theme.btn("قيد جديد", "", self.new_entry),
                               theme.btn("↩ قيد عكسي للمحدد", "", self.reverse),
                               theme.btn("تحديث", "", self.reload)], COLOR))
        self._can_reverse = sv.can(user, "settings")
        hb = QHBoxLayout()
        ld = QLabel("التاريخ:"); ld.setLayoutDirection(Qt.RightToLeft); hb.addWidget(ld)
        self.date = QDateEdit(QDate.currentDate()); self.date.setCalendarPopup(True); self.date.setDisplayFormat("yyyy-MM-dd")
        hb.addWidget(self.date)
        lb = QLabel("البيان:"); hb.addWidget(lb)
        self.desc = QLineEdit(); self.desc.setPlaceholderText("بيان القيد (مثلاً: تسوية رصيد / إثبات مصروف…)")
        hb.addWidget(self.desc, 1); v.addLayout(hb)

        self.grid = JournalGrid(on_total=self._totals); v.addWidget(self.grid)

        bb = QHBoxLayout()
        bb.addWidget(theme.btn("➕ سطر", "", lambda: self.grid.add_row()))
        bb.addWidget(theme.btn("🗑 شيل آخر سطر", "", self._del_row))
        bb.addStretch()
        self.sum_lbl = QLabel(""); bb.addWidget(self.sum_lbl)
        bb.addWidget(theme.btn("💾 حفظ القيد", "primary", self.save)); v.addLayout(bb)

        cap = QLabel("القيود المسجّلة:"); cap.setStyleSheet("font-weight:bold;margin-top:6px"); v.addWidget(cap)
        rowf = QHBoxLayout(); self.q = cw.search_box("بحث برقم القيد / البيان…", self.reload)
        rowf.addWidget(self.q, 1); self.dr = cw.DateRange(30, on_change=self.reload); rowf.addWidget(self.dr); v.addLayout(rowf)
        self.t = cw.table(["رقم القيد", "التاريخ", "البيان", "الإجمالي", "سجّله"], (110, 100, 400, 130, 130), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "قيود اليومية")); v.addWidget(self.t, 1)
        self.new_entry(); self.reload()

    def _del_row(self):
        if self.grid.rowCount() > 2:
            self.grid.removeRow(self.grid.rowCount() - 1); self._totals(*self.grid.totals())

    def _totals(self, td, tc):
        diff = round(td - tc, 2); ok = abs(diff) < 0.01 and td > 0
        if ok:
            self.sum_lbl.setText(f"مدين {td:,.2f}  =  دائن {tc:,.2f}   ✓ متوازن")
            self.sum_lbl.setStyleSheet("font-weight:bold;color:#16A34A;font-size:14px")
        else:
            self.sum_lbl.setText(f"مدين {td:,.2f}   دائن {tc:,.2f}   (فرق {diff:,.2f})")
            self.sum_lbl.setStyleSheet("font-weight:bold;color:#DC2626;font-size:14px")

    def new_entry(self):
        self.grid.reset(); self.desc.clear(); self.date.setDate(QDate.currentDate()); self._totals(*self.grid.totals())

    def save(self):
        try:
            num = fin.add_journal_entry(self.desc.text(), self.grid.lines(),
                                        getattr(self.user, "username", ""), self.date.date().toPython())
        except Exception as e:
            theme.warn(self, str(e)); return
        theme.info(self, f"اتسجّل القيد برقم {num}"); self.new_entry(); self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range()
        rows = fin.journal_list(d1, d2, self.q.text())
        cw.fill(self.t, rows, [("number", "b"), ("date", "d"), ("description", ""), ("total", "m"), ("user", "")], id_key="id")
        cw.add_actions(self.t, rows, lambda r: [("view", cw.on_row(self.t, r["id"], lambda: self._preview(r["id"])))])

    def _preview(self, eid):
        e = fin.journal_entry(eid)
        if not e:
            theme.warn(self, "القيد مش موجود"); return
        from PySide6.QtWidgets import QDialog, QVBoxLayout, QLabel
        d = QDialog(self); d.setWindowTitle(f"معاينة القيد {e['number']}"); d.setLayoutDirection(Qt.RightToLeft)
        d.setMinimumWidth(640); lay = QVBoxLayout(d)
        lay.addWidget(QLabel(f"<b>قيد {e['number']}</b> — {e['date']} — {e['description'] or '—'}   (الحالة: {e['status']})"))
        tt = cw.table(["الحساب", "الحساب الفرعي", "مدين", "دائن", "ملاحظات"], (200, 160, 120, 120, 160))
        rows = [dict(account=l["account"], sub=l["sub"] or "—",
                     debit=f"{l['debit']:,.2f}" if l["debit"] else "—",
                     credit=f"{l['credit']:,.2f}" if l["credit"] else "—", notes=l["notes"] or "—") for l in e["lines"]]
        cw.fill(tt, rows, [("account", "b"), ("sub", ""), ("debit", ""), ("credit", ""), ("notes", "")])
        lay.addWidget(tt)
        lay.addWidget(QLabel(f"<b>الإجمالي: مدين {e['total']:,.2f} = دائن {e['total']:,.2f}</b>"))
        d.resize(680, 420); d.exec()

    def reverse(self):
        if not getattr(self, "_can_reverse", False):
            theme.warn(self, "مالكش صلاحية عمل قيد عكسي"); return
        eid = cw.current_id(self.t)
        if not eid:
            theme.info(self, "اختار قيد من القايمة الأول"); return
        e = fin.journal_entry(eid)
        if not e:
            theme.warn(self, "القيد مش موجود"); return
        if not theme.ask(self, f"عمل قيد عكسي للقيد {e['number']}؟\n(هيتعمل قيد جديد بمدين/دائن معكوسين — القيد الأصلي مش هيتمسح)"):
            return
        try:
            num = fin.reverse_journal_entry(eid, getattr(self.user, "username", ""))
            theme.info(self, f"اتعمل القيد العكسي برقم {num}", "تم"); self.reload()
        except ValueError as ex:
            theme.warn(self, str(ex))

    def refresh(self): self.reload()
