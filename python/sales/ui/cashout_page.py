"""صادر الصندوق — سند الصرف (إذن صرف نقدية) بالشكل المرجعي (طروادة):
Master (رقم السند + تاريخ + اسم المستفيد) + Details (بنود: البيان | المبلغ | بيان الاستقطاعات |
قيمة الاستقطاع | التوجيه المحاسبي رئيسي/فرعي | الصافي) + إجماليات + تفقيط + طباعة مطابقة + قائمة أذون."""
import datetime as dt
from html import escape as _h
from PySide6.QtCore import Qt, QDate
from PySide6.QtWidgets import (QWidget, QVBoxLayout, QHBoxLayout, QGridLayout, QComboBox, QDoubleSpinBox,
                               QLineEdit, QDateEdit, QLabel, QTableWidget, QTableWidgetItem, QHeaderView,
                               QAbstractItemView, QInputDialog, QDialog)
from sqlalchemy import select
from .. import db, services as sv, finance as fin
from ..models import Expense
from ..tafqeet import tafqeet
from . import theme, cycle_widgets as cw, table_tools as tt

COLOR = "#B91C1C"


class VoucherGrid(QTableWidget):
    """بنود سند الصرف. كل سطر: البيان | المبلغ | بيان الاستقطاعات | قيمة الاستقطاع |
    ح رئيسي (combo يختار أو يكتب) | ح فرعي | الصافي (محسوب = المبلغ − الاستقطاع)."""
    COLS = ["البيان", "المبلغ", "بيان الاستقطاعات", "قيمة الاستقطاع", "ح رئيسي", "ح فرعي", "الصافي"]

    def __init__(self, on_total=None):
        super().__init__(0, len(self.COLS)); self.on_total = on_total
        self.setHorizontalHeaderLabels(self.COLS); self.setLayoutDirection(Qt.RightToLeft)
        self.setMinimumHeight(200)
        self.setShowGrid(True)                      # فواصل واضحة بين البنود والأعمدة
        self.setStyleSheet("QTableWidget{gridline-color:#B8C2CF} QTableWidget::item{border-right:1px solid #D4DBE3}")
        self._map = {}
        try:
            for m in fin.account_tree(): self._map[m["name"]] = [x["name"] for x in m.get("subs", [])]
        except Exception: self._map = {}
        hh = self.horizontalHeader()
        for i, w in enumerate((0, 125, 0, 115, 175, 145, 100)):      # البيان كان بيتزنق والأرقام واخدة المكان كله
            hh.setSectionResizeMode(i, QHeaderView.Interactive if w else QHeaderView.Stretch)
            if w: self.setColumnWidth(i, w)
        self.verticalHeader().setDefaultSectionSize(42); self._user_sized = True        # الأعمدة مقاسها ثابت هنا

    def _combo(self, items, cur=""):
        c = QComboBox(); c.setEditable(True); c.setInsertPolicy(QComboBox.NoInsert); c.addItem("")
        for it in items: c.addItem(it)
        if cur: c.setCurrentText(cur)
        return c

    def _spin(self, val=0.0):
        s = QDoubleSpinBox(); s.setRange(0, 1e12); s.setDecimals(2); s.setGroupSeparatorShown(True); s.setValue(float(val or 0))
        s.valueChanged.connect(self._recalc); return s

    def add_row(self, bayan="", amount=0.0, est_bayan="", est=0.0, main="", sub=""):
        r = self.rowCount(); self.insertRow(r)
        self.setItem(r, 0, QTableWidgetItem(bayan))
        self.setCellWidget(r, 1, self._spin(amount))
        self.setItem(r, 2, QTableWidgetItem(est_bayan))
        self.setCellWidget(r, 3, self._spin(est))
        cm = self._combo(list(self._map.keys()), main); self.setCellWidget(r, 4, cm)
        cs = self._combo(self._map.get(main, []), sub); self.setCellWidget(r, 5, cs)
        cm.currentTextChanged.connect(lambda t, w=cm: self._refill_sub(next((i for i in range(self.rowCount()) if self.cellWidget(i, 4) is w), -1), t))      # بعد حذف بند أرقام الصفوف بتتغيّر
        net = QTableWidgetItem(f"{amount - est:,.2f}"); net.setFlags(Qt.ItemIsEnabled); self.setItem(r, 6, net)
        self._recalc()

    def _refill_sub(self, row, main):
        cs = self.cellWidget(row, 5)
        if not cs: return
        cur = cs.currentText(); cs.blockSignals(True)
        if main.strip() in self._map and cur.strip() not in self._map[main.strip()]: cur = ""; cs.clear(); cs.addItem("")
        for s in self._map.get(main.strip(), []): cs.addItem(s)
        cs.setCurrentText(cur); cs.blockSignals(False)

    def del_row(self):
        r = self.currentRow()
        if r >= 0: self.removeRow(r); self._recalc()

    def _recalc(self, *_):
        tot = est = 0.0
        for r in range(self.rowCount()):
            a = self.cellWidget(r, 1).value() if self.cellWidget(r, 1) else 0
            d = self.cellWidget(r, 3).value() if self.cellWidget(r, 3) else 0
            net = round(a - d, 2); tot += a; est += d
            if self.item(r, 6): self.item(r, 6).setText(f"{net:,.2f}")
        if self.on_total: self.on_total(round(tot, 2), round(est, 2), round(tot - est, 2))

    def lines(self):
        out = []
        for r in range(self.rowCount()):
            a = self.cellWidget(r, 1).value() if self.cellWidget(r, 1) else 0
            d = self.cellWidget(r, 3).value() if self.cellWidget(r, 3) else 0
            if a <= 0: continue
            out.append(dict(notes=(self.item(r, 0).text() if self.item(r, 0) else "").strip(),
                            amount=round(a, 2), discount=round(d, 2), net=round(a - d, 2),
                            est_bayan=(self.item(r, 2).text() if self.item(r, 2) else "").strip(),
                            main=self.cellWidget(r, 4).currentText().strip() if self.cellWidget(r, 4) else "",
                            sub=self.cellWidget(r, 5).currentText().strip() if self.cellWidget(r, 5) else ""))
        return out


def print_voucher(parent, number):
    """طباعة إذن صرف نقدية بالشكل المرجعي (ترويسة + بنود + إجماليات + تفقيط + تذييل)."""
    with db.session() as s:
        e = s.scalar(select(Expense).where(Expense.number == number))
        if not e: return
        if not getattr(e, "approved", False):
            if parent is not None: theme.warn(parent, "السند لسه مش معتمد — لازم يتعمد الأول قبل الطباعة والصرف من الخزنة.")
            return
        eid, edate, by, appr = e.id, e.date, e.created_by, getattr(e, "approved_by", "") or e.created_by
        payee = e.notes or e.category
    lines = fin.routing_for("expense", eid)
    company = sv.get_setting("company_name_ar") or "شركة سيراميكا فينيسيا (ش.م.م)"
    total = round(sum(l["amount"] for l in lines), 2)
    est = round(sum(l["discount"] for l in lines), 2)
    net = round(total - est, 2)
    body = ""
    for l in lines:
        toj = (l["main"] + (f" ← {l['sub']}" if l["sub"] else "")) if l["main"] else ""
        body += (f"<tr><td style='padding:5px;border:1px solid #333'>{_h(l['notes'])}</td>"
                 f"<td style='padding:5px;border:1px solid #333;text-align:center'>{l['amount']:,.2f}</td>"
                 f"<td style='padding:5px;border:1px solid #333'>{_h(l.get('est_bayan',''))}</td>"
                 f"<td style='padding:5px;border:1px solid #333;text-align:center'>{l['discount']:,.2f}</td>"
                 f"<td style='padding:5px;border:1px solid #333'>{_h(toj)}</td>"
                 f"<td style='padding:5px;border:1px solid #333;width:90px'>............</td></tr>")
    html = f"""<html dir="rtl"><body style="font-family:Tahoma;font-size:11pt;color:#111">
<table width="100%" style="border:2px solid #111;border-collapse:collapse"><tr>
  <td style="padding:10px;width:30%;text-align:center;border-left:1px solid #111">
    <img src="venezia-logo" width="46" height="46"><br>
    <b>Ceramica VENEZIA</b><br><span style="font-size:9pt">{company}</span></td>
  <td style="padding:10px;text-align:center"><h2 style="margin:0">إذن صرف نقدية</h2>
    <div style="font-size:15pt;letter-spacing:2px">{number}</div></td>
  <td style="padding:10px;width:30%;border-right:1px solid #111">
    بتاريخ: {edate:%d/%m/%Y}<br><br><b>اسم المستفيد:</b> {_h(payee)}</td>
</tr></table>
<table dir="rtl" width="100%" style="border-collapse:collapse;margin-top:10px">
<tr style="background:#EEE">
  <th style="padding:6px;border:1px solid #333">البيان</th><th style="padding:6px;border:1px solid #333">المبلغ</th>
  <th style="padding:6px;border:1px solid #333">بيان الاستقطاعات</th><th style="padding:6px;border:1px solid #333">قيمة الاستقطاع</th>
  <th style="padding:6px;border:1px solid #333">التوجيه المحاسبي</th><th style="padding:6px;border:1px solid #333">التوقيع</th></tr>
{body}</table>
<table width="100%" style="margin-top:10px"><tr><td style="width:55%"></td><td>
  <table width="100%"><tr><td><b>اجمالي المبلغ المستحق</b></td><td style="text-align:left">{total:,.2f}</td></tr>
  <tr><td><b>اجمالي الاستقطاعات</b></td><td style="text-align:left">{est:,.2f}</td></tr>
  <tr><td><b>صافي المبلغ المستحق</b></td><td style="text-align:left;font-weight:bold">{net:,.2f}</td></tr></table>
</td></tr></table>
<p style="text-align:center;border-top:1px dashed #333;border-bottom:1px dashed #333;padding:6px;margin-top:10px">
  # {tafqeet(net, 'EGP')} #</p>
<table width="100%" style="margin-top:22px;text-align:center"><tr>
  <td>اعتمده<br><br>{appr or '............'}</td>
  <td>توقيع المستلم<br><br>............</td>
  <td>حرّره<br><br>{by or '............'}<br>{edate:%d/%m/%Y}</td></tr></table>
</body></html>"""
    tt.print_html(parent, f"إذن صرف {number}", html, landscape=False)


class DeletedVouchersDialog(QDialog):
    """سندات الصرف المحذوفة (soft delete) — عرض واسترجاع برقابة."""
    def __init__(self, user, parent=None):
        super().__init__(parent); self.user = user; self.setWindowTitle("سندات الصرف المحذوفة")
        self.setLayoutDirection(Qt.RightToLeft); self.resize(860, 520)
        v = QVBoxLayout(self); v.addWidget(theme.h2("المحذوفات (قابلة للاسترجاع)"))
        self.t = cw.table(["رقم السند", "التاريخ", "المستفيد", "الصافي", "حذفه", "سبب الحذف"], (110, 95, 230, 110, 110, 230))
        v.addWidget(self.t, 1)
        bb = QHBoxLayout(); bb.addWidget(theme.btn("♻ استرجاع المحدد", "primary", self._restore)); bb.addStretch()
        bb.addWidget(theme.btn("إغلاق", "", self.accept)); v.addLayout(bb); self.reload()

    def reload(self):
        self.rows = [r for r in fin.expenses_list(include_deleted=True) if r.get("deleted")]
        cw.fill(self.t, self.rows, [("number", "b"), ("date", "d"), (lambda r: r.get("notes") or r["category"], "r"),
                                    ("amount", "m"), ("deleted_by", ""), ("delete_reason", "r")], id_key="id")

    def _restore(self):
        rid = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == rid), None)
        if not r: theme.info(self, "اختر سند من القائمة."); return
        try: fin.expense_restore(r["id"], self.user.username)
        except ValueError as e: theme.warn(self, str(e)); return
        theme.info(self, f"اتسترجع السند {r['number']} ✓", "تم"); self.reload()


class CashOutPage(QWidget):
    TITLE = "صادر الصندوق"

    def __init__(self, user):
        super().__init__(); self.user = user
        self.can = sv.has_perm(user, "expenses") or sv.has_perm(user, "cashbox") or user.is_admin
        self.can_approve = sv.has_perm(user, "expense_approve") or user.is_admin
        v = cw.page_layout(self)
        v.addWidget(cw.banner("صادر الصندوق — أذون الصرف النقدي",
                              "إنشاء سند صرف ببنود متعددة، والتوجيه المحاسبي لكل بند، والطباعة الفورية",
                              [theme.btn("↻ تحديث", "", self.reload)], COLOR))
        self.k = cw.Kpis(3); v.addWidget(self.k)

        # ───── رأس السند ─────
        head = QGridLayout(); head.setHorizontalSpacing(10)
        self.num = QLabel("—"); self.num.setStyleSheet("font-weight:bold;font-size:13pt;color:#B91C1C")
        self.date = QDateEdit(QDate.currentDate()); self.date.setCalendarPopup(True); self.date.setDisplayFormat("dd/MM/yyyy"); self.date.setMinimumHeight(34)
        self.payee = QLineEdit(); self.payee.setMinimumHeight(34); self.payee.setPlaceholderText("اسم المستفيد")
        head.addWidget(QLabel("رقم السند"), 0, 0); head.addWidget(self.num, 0, 1)
        head.addWidget(QLabel("التاريخ"), 0, 2); head.addWidget(self.date, 0, 3)
        head.addWidget(QLabel("اسم المستفيد"), 0, 4); head.addWidget(self.payee, 0, 5)
        head.setColumnStretch(5, 1); v.addLayout(head)

        # ───── بنود السند ─────
        bar = QHBoxLayout()
        bar.addWidget(theme.btn("➕ بند", "green", lambda: self.grid.add_row()))
        bar.addWidget(theme.btn("✕ حذف البند", "", lambda: self.grid.del_row())); bar.addStretch()
        self.lbl_tot = QLabel("الإجمالي: 0.00"); self.lbl_est = QLabel("الاستقطاعات: 0.00")
        self.lbl_net = QLabel("الصافي: 0.00"); self.lbl_net.setStyleSheet("font-weight:bold;color:#B91C1C;font-size:12pt")
        for l in (self.lbl_tot, self.lbl_est, self.lbl_net): bar.addWidget(l)
        v.addLayout(bar)
        self.grid = VoucherGrid(on_total=self._on_total); v.addWidget(self.grid)
        self.grid.add_row()
        actions = QHBoxLayout(); actions.addStretch()
        self.b_save = theme.btn("💾 حفظ السند (بانتظار الاعتماد)", "primary", self.save); self.b_save.setVisible(self.can)
        actions.addWidget(self.b_save); actions.addWidget(theme.btn("↻ سند جديد", "", self.new_voucher)); v.addLayout(actions)

        # ───── قائمة الأذون ─────
        b = QHBoxLayout(); self.q = cw.search_box("بحث برقم السند / المستفيد…", self.reload); b.addWidget(self.q, 1)
        self.dr = cw.DateRange(0, all_dates=False, on_change=self.reload); b.addWidget(self.dr)
        b.addWidget(theme.btn("🖨 طباعة السند", "", self._print_cur))
        if self.can_approve:
            b.addWidget(theme.btn("✅ اعتماد السند", "green", self._approve_cur))
            b.addWidget(theme.btn("🗑 حذف السند", "danger", self._soft_delete_cur))
            b.addWidget(theme.btn("♻ المحذوفات", "", self._show_deleted))
        b.addWidget(theme.btn("تصدير Excel", "excel", lambda: tt.export_view(self, self.t, "أذون الصرف"))); v.addLayout(b)
        self.t = cw.table(["رقم السند", "التاريخ", "اسم المستفيد", "صافي المبلغ", "المحاسب", "حالة الاعتماد", "إجراءات"],
                          (110, 95, 250, 120, 110, 120, 100), multi=True)
        v.addLayout(cw.view_tools(self, self.t, "أذون الصرف", export=False))
        v.addWidget(self.t, 1)
        self.new_voucher(); self.reload()

    def refresh(self): self.reload()

    def _on_total(self, tot, est, net):
        self.lbl_tot.setText(f"الإجمالي: {tot:,.2f}"); self.lbl_est.setText(f"الاستقطاعات: {est:,.2f}")
        self.lbl_net.setText(f"الصافي: {net:,.2f}")

    def new_voucher(self):
        self.num.setText("(تلقائي عند الحفظ)"); self.payee.clear(); self.date.setDate(QDate.currentDate())
        self.grid.setRowCount(0); self.grid.add_row()

    def save(self):
        payee = self.payee.text().strip()
        if not payee: theme.warn(self, "اكتب اسم المستفيد"); return
        lines = self.grid.lines()
        if not lines: theme.warn(self, "أضف بند واحد على الأقل بمبلغ"); return
        net = round(sum(l["net"] for l in lines), 2)
        if net <= 0: theme.warn(self, "صافي السند لازم يكون أكبر من صفر"); return
        if any(l["net"] < 0 for l in lines): theme.warn(self, "فيه بند الاستقطاع بتاعه أكبر من مبلغه"); return
        bare = sum(1 for l in lines if not l["main"])
        if not theme.ask(self, f"حفظ سند صرف لـ «{payee}» بصافي {net:,.2f}؟" + (f"\n\n⚠ {bare} بند من غير حساب — هيستنى في «توجيهات صادر الصندوق»." if bare else "")): return
        main0 = next((l["main"] for l in lines if l["main"]), "")
        try:
            num = fin.add_expense(category=payee, amount=net, user_name=self.user.username, date=self.date.date().toPython(),
                                  method="نقدي", notes=payee, account=main0, routing=lines)
        except ValueError as e: theme.warn(self, str(e)); return
        theme.info(self, f"اتحفظ السند {num} — بانتظار الاعتماد قبل الطباعة والصرف من الخزنة.", "تم")
        self.new_voucher(); self.reload()

    def reload(self, *_):
        d1, d2 = self.dr.range()
        self.rows = [e for e in fin.expenses_list(d1, d2, self.q.text()) if e["status"] == "مسجل"]
        cw.fill(self.t, self.rows, [("number", "b"), ("date", "d"), (lambda r: r.get("notes") or r["category"], "r"),
                                    ("amount", "m"), ("by", ""), (lambda r: "معتمد ✓" if r.get("approved") else "بانتظار الاعتماد", "s")])
        cw.add_actions(self.t, self.rows, lambda r: [("print", lambda r=r: self._print_and_count(r))])
        total = sum(r["amount"] for r in self.rows)
        self.k.set([("إجمالي الصادر المعروض", f"{total:,.2f}", COLOR), ("عدد الأذون", len(self.rows), theme.PRIMARY),
                    ("رصيد الخزنة الحالي", f"{fin.cash_balance():,.2f}", "#0F172A")])

    def _print_cur(self):
        rid = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == rid), None)
        if not r:
            theme.info(self, "اختر سند من القائمة الأول (دوس على صفّه) عشان تطبعه — أو استخدم أيقونة الطباعة 🖨 اللي جنب كل سند.")
            return
        print_voucher(self, r["number"])

    def _approve_cur(self):
        rid = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == rid), None)
        if not r: theme.info(self, "اختر سند من القائمة."); return
        if r.get("approved"): theme.info(self, "السند معتمد بالفعل."); return
        w = fin.cash_short(r["amount"]) if r.get("method", "نقدي") == "نقدي" else ""
        if not theme.ask(self, f"اعتماد سند الصرف {r['number']} بصافي {r['amount']:,.2f}؟" + (f"\n\n{w}\nتكمّل؟" if w else "")): return
        try: fin.approve_expense(r["id"], self.user.username, True)
        except ValueError as e: theme.warn(self, str(e)); return
        theme.info(self, f"اتعتمد السند {r['number']} ✓", "تم"); self.reload()

    def _print_and_count(self, r):
        print_voucher(self, r["number"])
        if not r.get("approved"): return
        try: fin.expense_mark_printed(r["id"])
        except Exception: pass
        self.reload()

    def _soft_delete_cur(self):
        rid = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == rid), None)
        if not r: theme.info(self, "اختر سند من القائمة."); return
        reason, ok = QInputDialog.getText(self, "حذف سند صرف", f"سبب حذف سند الصرف {r['number']} ({r['amount']:,.2f})؟")
        if not ok or not reason.strip(): return
        try: fin.expense_soft_delete(r["id"], reason.strip(), self.user.username)
        except ValueError as e: theme.warn(self, str(e)); return
        theme.info(self, "اتحذف — تقدر تسترجعه من «المحذوفات».", "تم"); self.reload()

    def _show_deleted(self):
        DeletedVouchersDialog(self.user, self).exec(); self.reload()
