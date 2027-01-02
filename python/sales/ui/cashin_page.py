"""وارد الصندوق — بالشكل المرجعي (طروادة):
راديو نوع الحساب (عملاء/عملاء نقدي/تصدير/حسابات أخرى) + حقول العميل + توجيه حسابي (رئيسي/فرعي
combo يختار أو يكتب + ➕) + جدول الحركات + طباعة إيصال لكل سطر."""
import datetime as dt
from PySide6.QtCore import Qt, QDate
from PySide6.QtWidgets import (QWidget, QVBoxLayout, QHBoxLayout, QGridLayout, QRadioButton, QButtonGroup,
                               QComboBox, QDoubleSpinBox, QLineEdit, QDateEdit, QLabel, QInputDialog, QGroupBox)
from sqlalchemy import select
from .. import db, services as sv, collections as col, finance as fin
from ..models import Customer
from . import theme, cycle_widgets as cw, table_tools as tt
from .collections_page import print_receipt, PaymentDialog

COLOR = "#065F46"
GREEN = theme.GREEN


class RoutingPick(QWidget):
    """توجيه حسابي لسطر واحد: ح رئيسي + ح فرعي — كل واحد combo editable (يختار من الشجرة أو يكتب
    حساب جديد بإيده) + زر ➕ يضيف الحساب للشجرة فورًا. الفرعي بيترشّح حسب الرئيسي المختار."""

    def __init__(self, parent=None):
        super().__init__(parent)
        self._map = {}
        self._load()
        g = QGridLayout(self); g.setContentsMargins(0, 0, 0, 0); g.setHorizontalSpacing(6); g.setVerticalSpacing(6)
        self.main = QComboBox(); self.main.setEditable(True); self.main.setMinimumHeight(34)
        self.main.setInsertPolicy(QComboBox.NoInsert); self.main.lineEdit().setPlaceholderText("اختر أو اكتب الحساب الرئيسي")
        self.sub = QComboBox(); self.sub.setEditable(True); self.sub.setMinimumHeight(34)
        self.sub.setInsertPolicy(QComboBox.NoInsert); self.sub.lineEdit().setPlaceholderText("اختر أو اكتب الحساب الفرعي")
        self._fill_main(); self.main.currentTextChanged.connect(self._main_changed)
        g.addWidget(QLabel("ت ح رئيسي"), 0, 0); g.addWidget(self.main, 0, 1)
        g.addWidget(theme.btn("➕", "green", self._add_main), 0, 2)
        g.addWidget(QLabel("ت ح فرعي"), 1, 0); g.addWidget(self.sub, 1, 1)
        g.addWidget(theme.btn("➕", "blue", self._add_sub), 1, 2)
        g.setColumnStretch(1, 1)

    def _load(self):
        self._map = {}
        try:
            for m in fin.account_tree():
                self._map[m["name"]] = [x["name"] for x in m.get("subs", [])]
        except Exception:
            self._map = {}

    def _main_changed(self, *_):
        """غيّر الرئيسي: الفرعي القديم لو مش تحته بيتمسح (كان بيتسجّل «إيرادات / عملاء أجل»)."""
        self._fill_sub(); m = self.main.currentText().strip()
        if m in self._map and self.sub.currentText().strip() not in self._map[m]: self.sub.setCurrentText("")

    def _fill_main(self):
        cur = self.main.currentText()
        self.main.blockSignals(True); self.main.clear(); self.main.addItem("")
        for m in self._map: self.main.addItem(m)
        self.main.setCurrentText(cur); self.main.blockSignals(False); self._fill_sub()

    def _fill_sub(self, *_):
        cur = self.sub.currentText(); m = self.main.currentText().strip()
        self.sub.blockSignals(True); self.sub.clear(); self.sub.addItem("")
        for s in self._map.get(m, []): self.sub.addItem(s)
        self.sub.setCurrentText(cur); self.sub.blockSignals(False)

    def _add_main(self):
        name, ok = QInputDialog.getText(self, "حساب رئيسي جديد", "اسم الحساب الرئيسي:")
        if ok and name.strip():
            try: fin.add_account(name.strip(), "main", None)
            except ValueError as e: theme.warn(self, str(e)); return
            self._load(); self._fill_main(); self.main.setCurrentText(name.strip())

    def _add_sub(self):
        m = self.main.currentText().strip()
        if not m: theme.info(self, "اختر الحساب الرئيسي الأول."); return
        tree = {x["name"]: x["id"] for x in fin.account_tree()}
        if m not in tree:
            if not theme.ask(self, f"الحساب الرئيسي «{m}» مش موجود في الشجرة — أضيفه الأول؟"): return
            fin.add_account(m, "main", None); tree = {x["name"]: x["id"] for x in fin.account_tree()}
        name, ok = QInputDialog.getText(self, "حساب فرعي جديد", f"حساب فرعي تحت «{m}»:")
        if ok and name.strip():
            try: fin.add_account(name.strip(), "sub", tree[m])
            except ValueError as e: theme.warn(self, str(e)); return
            self._load(); self._fill_sub(); self.sub.setCurrentText(name.strip())

    def value(self):
        return self.main.currentText().strip(), self.sub.currentText().strip()

    def clear(self):
        self.main.setCurrentText(""); self.sub.setCurrentText("")


# أنواع الوارد (الراديو) — زي المرجعي
KINDS = ["حساب العملاء (آجل)", "حساب العملاء نقدي", "حساب تصدير", "حسابات أخرى"]


class CashInPage(QWidget):
    LOADED = True                                              # البيانات بتتحمّل مع بناء الشاشة
    TITLE = "وارد الصندوق"

    def __init__(self, user):
        super().__init__(); self.user = user
        self.can = sv.has_perm(user, "collections") or sv.has_perm(user, "cashbox") or user.is_admin
        v = cw.page_layout(self)
        v.addWidget(cw.banner("وارد الصندوق", "تسجيل الوارد للخزنة: تحصيل من العملاء (آجل/نقدي/تصدير) أو وارد لحسابات أخرى — مع التوجيه المحاسبي",
                              [theme.btn("↻ تحديث", "", self.reload)], COLOR))
        self.k = cw.Kpis(4); v.addWidget(self.k)

        # ───── نموذج الإدخال: راديو (يسار) + الحقول والتوجيه (يمين) ─────
        form = QHBoxLayout()
        # الراديو
        gb = QGroupBox("نوع الحساب"); gb.setLayoutDirection(Qt.RightToLeft); rv = QVBoxLayout(gb)
        self.kind_group = QButtonGroup(self)
        for i, k in enumerate(KINDS):
            rb = QRadioButton(k); rv.addWidget(rb); self.kind_group.addButton(rb, i)
            if i == 0: rb.setChecked(True)
        rv.addStretch(); self.kind_group.idToggled.connect(self._on_kind)
        form.addWidget(gb)

        # الحقول + التوجيه
        fields = QGridLayout(); fields.setHorizontalSpacing(10); fields.setVerticalSpacing(8)
        self.date = QDateEdit(QDate.currentDate()); self.date.setCalendarPopup(True); self.date.setDisplayFormat("dd/MM/yyyy"); self.date.setMinimumHeight(34)
        self.amount = QDoubleSpinBox(); self.amount.setRange(0, 1e12); self.amount.setDecimals(2); self.amount.setGroupSeparatorShown(True); self.amount.setMinimumHeight(34)
        self.cust = QComboBox(); self.cust.setEditable(True); self.cust.setInsertPolicy(QComboBox.NoInsert); self.cust.setMinimumHeight(34)
        self.cust.lineEdit().setPlaceholderText("اكتب اسم العميل أو كوده…")
        self.phone = QLineEdit(); self.phone.setMinimumHeight(34); self.phone.setPlaceholderText("تليفون العميل")
        self.natid = QLineEdit(); self.natid.setMinimumHeight(34); self.natid.setPlaceholderText("رقم العميل / الرقم القومي")
        self.notes = QLineEdit(); self.notes.setMinimumHeight(34); self.notes.setPlaceholderText("البيان / ملاحظات")
        self.cur = QComboBox(); self.cur.addItems(["جنيه مصري", "دولار"]); self.cur.setMinimumHeight(34); self.cur.setEnabled(False); self.cur.setToolTip("العملة بتتحدد من العميل: وكيل التصدير دولار، والباقي جنيه")
        self.cust.currentIndexChanged.connect(self._on_cust)
        fields.addWidget(QLabel("التاريخ"), 0, 0); fields.addWidget(self.date, 0, 1)
        fields.addWidget(QLabel("المبلغ"), 0, 2); fields.addWidget(self.amount, 0, 3)
        fields.addWidget(QLabel("اسم العميل"), 1, 0); fields.addWidget(self.cust, 1, 1)
        fields.addWidget(QLabel("العملة"), 1, 2); fields.addWidget(self.cur, 1, 3)
        fields.addWidget(QLabel("تليفون العميل"), 2, 0); fields.addWidget(self.phone, 2, 1)
        fields.addWidget(QLabel("رقم العميل"), 2, 2); fields.addWidget(self.natid, 2, 3)
        fields.addWidget(QLabel("البيان"), 3, 0); fields.addWidget(self.notes, 3, 1, 1, 3)
        self.routing = RoutingPick()
        fields.addWidget(self.routing, 4, 0, 1, 4)
        fcol = QVBoxLayout(); fcol.addLayout(fields)
        btns = QHBoxLayout()
        self.b_save = theme.btn("💾 حفظ", "primary", self.save); self.b_save.setVisible(self.can)
        btns.addWidget(self.b_save); btns.addWidget(theme.btn("↻ تفريغ", "", self.clear_form)); btns.addStretch()
        fcol.addLayout(btns)
        form.addLayout(fcol, 1)
        v.addLayout(form)
        self._load_customers()
        self._on_kind()

        # ───── شريط الفلتر + الجدول ─────
        b = QHBoxLayout(); self.q = cw.search_box("بحث برقم الإيصال / العميل…", self.reload); b.addWidget(self.q, 1)
        self.dr = cw.DateRange(0, all_dates=False, on_change=self.reload); b.addWidget(self.dr)
        b.addWidget(theme.btn("🖨 طباعة الإيصال", "", self._print_cur))
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "وارد الصندوق"))); v.addLayout(b)
        self.t = cw.table(["العميل / الجهة", "رقم الإيصال", "التاريخ", "المبلغ", "طريقة", "ح رئيسي", "ح فرعي", "التليفون", "رقم العميل", "المحاسب", "إجراءات"],
                          (240, 95, 95, 120, 90, 150, 150, 120, 120, 110, 110), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "وارد الصندوق", export=False))
        v.addWidget(self.t, 1)
        self.reload()

    # ---------- مساعدين ----------
    def _load_customers(self):
        self.cust.clear(); self.cust.addItem("", None)
        with db.session() as s:
            for c in s.scalars(select(Customer).where(Customer.active == True).order_by(Customer.kind, Customer.name)):  # noqa
                self.cust.addItem(" ".join(c.name.split()) + (f"  — {c.old_code}" if c.old_code else "") + ("  ($)" if c.kind == "export" else ""), c.id)
        self.cust.setCurrentIndex(0)

    def _on_cust(self, *_):
        """العميل بيحدد النوع والعملة والتليفون لوحدهم."""
        cid = self.cust.currentData()
        if not cid or not hasattr(self, "routing"): return
        with db.session() as s: c = s.get(Customer, cid); exp, ph = c.kind == "export", c.phone or ""
        if ph: self.phone.setText(ph)
        k = self.kind_group.checkedId()
        if k != 3 and exp != (k == 2): self.kind_group.button(2 if exp else 0).setChecked(True)

    def _on_kind(self, *_):
        k = self.kind_group.checkedId()
        other = (k == 3)  # حسابات أخرى
        # للعملاء: التوجيه بيتحط تلقائي (حساب العملاء)؛ لحسابات أخرى: المستخدم يوجّه بنفسه
        self.routing.setEnabled(other)
        self.cust.lineEdit().setPlaceholderText("اسم اللي بيدفع أو الجهة (شخص، موظف، شركة…)" if other else "اكتب اسم العميل أو كوده…")
        self.cur.setCurrentIndex(1 if k == 2 else 0)
        if other: self.routing.clear()
        else:
            self.routing.main.setCurrentText("حساب العملاء")
            self.routing.sub.setCurrentText("عملاء تصدير" if k == 2 else ("عملاء نقدي" if k == 1 else "عملاء أجل"))

    def refresh(self): self.reload()

    def clear_form(self):
        self.amount.setValue(0); self.cust.setCurrentIndex(0); self.phone.clear(); self.natid.clear(); self.notes.clear()
        self.date.setDate(QDate.currentDate())
        if self.kind_group.checkedId() == 3: self.routing.clear()

    # ---------- حفظ ----------
    def save(self):
        amount = self.amount.value()
        if amount <= 0: theme.warn(self, "اكتب المبلغ"); return
        k = self.kind_group.checkedId(); d = self.date.date().toPython()
        main, sub = self.routing.value()
        routing = [dict(main=main, sub=sub, amount=amount, discount=0, net=amount)] if main else None
        try:
            if k == 3:  # حسابات أخرى → وارد كاش عام
                if not main: theme.warn(self, "اختر التوجيه المحاسبي (ح رئيسي)"); return
                who = self.cust.currentText().split("  — ")[0].strip(); nt = self.notes.text().strip()
                num = fin.add_cash("وارد", amount, " — ".join(x for x in (who, nt) if x) or main, self.user.username, d, ref=self.natid.text().strip(), routing=routing, account=main,
                                   extra=dict(payer=who, phone=self.phone.text().strip(), nat=self.natid.text().strip(), desc=nt))
            else:       # تحصيل من عميل
                cid = self.cust.currentData()
                if not cid: theme.warn(self, "اختر العميل"); return
                with db.session() as s:
                    c = s.get(Customer, cid); ph = self.phone.text().strip()
                    if ph and not (c.phone or "") and not any(x.isalpha() for x in ph): c.phone = ph; s.commit()      # تليفون جديد لعميل مالوش: بيتحفظ عنده
                num = col.add_payment(cid, amount, self.user.username, d, "نقدي", self.natid.text().strip(), "", None, self.notes.text().strip())
                if routing:
                    from ..models import Payment as _P
                    with db.session() as s:
                        p = s.scalar(select(_P).where(_P.number == num))
                        if p: fin.save_routing("payment", p.id, routing)
        except ValueError as e: theme.warn(self, str(e)); return
        theme.info(self, f"اتسجّل الوارد {num} ✓", "تم"); self.clear_form(); self.reload()

    # ---------- عرض ----------
    def reload(self, *_):
        d1, d2 = self.dr.range(); self.rows = fin.cash_receipts(d1, d2, self.q.text())
        P, C = fin.routing_map("payment", [r["id"] for r in self.rows if isinstance(r["id"], int)]), fin.routing_map("cashin", [r["cid"] for r in self.rows if not isinstance(r["id"], int)])
        for r in self.rows:
            rt = P.get(r["id"]) if isinstance(r["id"], int) else C.get(r["cid"])
            r["main"] = rt[0]["main"] if rt else ("حساب العملاء" if r.get("source") == "تحصيل عميل" else r.get("account", ""))
            r["sub"] = rt[0]["sub"] if rt else ""
        cw.fill(self.t, self.rows, [("party", "r"), ("number", "b"), ("date", "d"), (lambda r: f"{r['amount']:,.2f}" + (" $" if r["currency"] == "USD" else ""), ""), ("method", ""),
                                    ("main", ""), ("sub", ""), (lambda r: r.get("phone") or "", ""), (lambda r: r.get("nat") or (r["ref"] if r.get("source") == "تحصيل عميل" else "") or "", ""), ("by", "")])
        cw.add_actions(self.t, self.rows, lambda r: [("print", lambda: self._print_row(r))])
        egp = [r for r in self.rows if r["currency"] != "USD"]; usd = sum(r["amount"] for r in self.rows if r["currency"] == "USD")
        total = sum(r["amount"] for r in egp)
        self.k.set([("إجمالي الوارد المعروض" + (f" + {usd:,.2f} $" if usd else ""), f"{total:,.2f}", COLOR), ("عدد الإيصالات", len(self.rows), theme.PRIMARY),
                    ("رصيد الخزنة الحالي", f"{fin.cash_balance():,.2f}", "#0F172A"), ("النهارده", f"{sum(r['amount'] for r in egp if r['date'] == dt.date.today()):,.2f}", theme.AMBER)])

    def _print_row(self, r):
        if str(r.get("source")) == "تحصيل عميل" and isinstance(r["id"], int):
            print_receipt(self, r["number"])
        else:
            from .finance_pages import print_cash_receipt
            print_cash_receipt(self, dict(r, party=r.get("payer") or r["party"], desc=(r.get("desc") if r.get("payer") else "") or " / ".join(x for x in (r["main"], r["sub"]) if x)))

    def _print_cur(self):
        rid = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == rid), None)
        if not r:
            theme.info(self, "اختر إيصال من القائمة الأول (دوس على صفّه) عشان تطبعه — أو استخدم أيقونة الطباعة 🖨 اللي جنب كل إيصال.")
            return
        self._print_row(r)
