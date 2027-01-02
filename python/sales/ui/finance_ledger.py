# -*- coding: utf-8 -*-
"""الأستاذ العام وميزان المراجعة — تقارير قراءة فقط فوق محرّك القيود الموحّد.
مابتكتبش ولا بتعدّل أي بيانات؛ بتقرا القيود المزدوجة من كل مصادر النظام وتعرضها مجمّعة."""
from PySide6.QtWidgets import QWidget, QHBoxLayout, QComboBox, QLabel
from PySide6.QtCore import Qt
from . import cycle_widgets as cw
from . import theme
from .. import finance as fin
from .. import suppliers as sup


class GeneralLedgerPage(QWidget):
    """الأستاذ العام: تختار حساب وتشوف كل حركاته مدين/دائن ورصيده الجاري."""
    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner("الأستاذ العام (دفتر الأستاذ)",
                              "حركة أي حساب — مدين/دائن ورصيد جاري — مجمّعة من الفواتير والخزنة والمصروفات والتوجيهات وقيود اليومية",
                              [theme.btn("تحديث", "", self.reload)], "#0F766E"))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout()
        lbl = QLabel("الحساب:"); lbl.setLayoutDirection(Qt.RightToLeft); b.addWidget(lbl)
        self.acc = QComboBox(); self.acc.setEditable(True); self.acc.setMinimumWidth(300)
        self.acc.setLayoutDirection(Qt.RightToLeft)
        self.acc.addItems(fin.ledger_account_names())
        self.acc.currentIndexChanged.connect(self.reload)
        self.acc.lineEdit().editingFinished.connect(self.reload)
        b.addWidget(self.acc)
        self.dr = cw.DateRange(0, all_dates=True, on_change=self.reload); b.addWidget(self.dr)
        b.addStretch(); v.addLayout(b)
        self.t = cw.table(["التاريخ", "المستند", "البيان", "مدين", "دائن", "الرصيد"],
                          (110, 120, 380, 130, 130, 150), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "الأستاذ العام")); v.addWidget(self.t, 1)
        self.reload()

    def reload(self, *_):
        acc = self.acc.currentText().strip()
        d1, d2 = self.dr.range()
        rows = fin.general_ledger(acc, d1, d2) if acc else []
        cw.fill(self.t, [dict(r, _i=i) for i, r in enumerate(rows)],
                [("date", "d"), ("doc", ""), ("desc", ""), ("debit", "m"), ("credit", "m"), ("bal", "m")], id_key="_i")
        deb = round(sum(r["debit"] for r in rows), 2); cre = round(sum(r["credit"] for r in rows), 2)
        bal = rows[-1]["bal"] if rows else 0.0
        self.k.set([("إجمالي المدين", f"{deb:,.2f}", theme.PRIMARY),
                    ("إجمالي الدائن", f"{cre:,.2f}", "#CA8A04"),
                    ("الرصيد الحالي", f"{bal:,.2f}", "#0F766E")])

    def refresh(self): self.reload()


class TrialBalancePage(QWidget):
    """ميزان المراجعة: كل الحسابات وإجمالي مدين/دائن وأرصدتها — لازم يتوازن."""
    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner("ميزان المراجعة",
                              "كل الحسابات وأرصدتها مدين/دائن في صفحة واحدة — إجمالي المدين لازم يساوي إجمالي الدائن",
                              [theme.btn("تحديث", "", self.reload)], "#0F766E"))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout(); self.dr = cw.DateRange(0, all_dates=True, on_change=self.reload)
        b.addWidget(self.dr); b.addStretch(); v.addLayout(b)
        self.t = cw.table(["الحساب", "إجمالي مدين", "إجمالي دائن", "رصيد مدين", "رصيد دائن"],
                          (340, 150, 150, 150, 150), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "ميزان المراجعة")); v.addWidget(self.t, 1)
        self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range()
        rows, tot = fin.trial_balance(d1, d2)
        cw.fill(self.t, [dict(r, _i=i) for i, r in enumerate(rows)],
                [("account", "b"), ("debit", "m"), ("credit", "m"), ("bal_debit", "m"), ("bal_credit", "m")], id_key="_i")
        ok = abs(tot["bal_debit"] - tot["bal_credit"]) < 0.01 and abs(tot["debit"] - tot["credit"]) < 0.01
        self.k.set([("إجمالي أرصدة المدين", f"{tot['bal_debit']:,.2f}", theme.PRIMARY),
                    ("إجمالي أرصدة الدائن", f"{tot['bal_credit']:,.2f}", "#CA8A04"),
                    ("التوازن", "متوازن ✓" if ok else "فيه فرق ✗", "#16A34A" if ok else "#DC2626")])

    def refresh(self): self.reload()


class SupplierStatementPage(QWidget):
    """كشف حساب المورد: تختار مورد وتشوف فواتيره ومدفوعاته ورصيده الجاري (اللي علينا)."""
    def __init__(self, user):
        super().__init__(); self.user = user; v = cw.page_layout(self)
        v.addWidget(cw.banner("كشف حساب الموردين",
                              "حركة أي مورد — فواتير الشراء (علينا) والمدفوعات (دفعنا) ورصيده الجاري",
                              [theme.btn("تحديث", "", self.reload)], "#B45309"))
        self.k = cw.Kpis(3); v.addWidget(self.k)
        b = QHBoxLayout()
        lbl = QLabel("المورد:"); lbl.setLayoutDirection(Qt.RightToLeft); b.addWidget(lbl)
        self.sup = QComboBox(); self.sup.setMinimumWidth(300); self.sup.setLayoutDirection(Qt.RightToLeft)
        for sp in sup.suppliers_list():
            self.sup.addItem(sp.get("name", ""), sp.get("id"))
        self.sup.currentIndexChanged.connect(self.reload)
        b.addWidget(self.sup)
        self.dr = cw.DateRange(0, all_dates=True, on_change=self.reload); b.addWidget(self.dr)
        b.addStretch(); v.addLayout(b)
        self.t = cw.table(["التاريخ", "المستند", "البيان", "مدين (دفعنا)", "دائن (علينا)", "الرصيد"],
                          (110, 120, 380, 140, 140, 150), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "كشف حساب المورد")); v.addWidget(self.t, 1)
        self.reload()

    def reload(self, *_):
        sid = self.sup.currentData()
        d1, d2 = self.dr.range()
        rows = sup.supplier_statement(sid, d1, d2) if sid is not None else []
        cw.fill(self.t, [dict(r, _i=i) for i, r in enumerate(rows)],
                [("date", "d"), ("ref", ""), ("desc", ""), ("debit", "m"), ("credit", "m"), ("bal", "m")], id_key="_i")
        deb = round(sum(r["debit"] for r in rows), 2); cre = round(sum(r["credit"] for r in rows), 2)
        bal = rows[-1]["bal"] if rows else 0.0
        self.k.set([("إجمالي المشتريات", f"{cre:,.2f}", "#B45309"),
                    ("إجمالي المدفوع", f"{deb:,.2f}", theme.PRIMARY),
                    ("الرصيد (علينا للمورد)", f"{bal:,.2f}", "#DC2626")])

    def refresh(self): self.reload()
