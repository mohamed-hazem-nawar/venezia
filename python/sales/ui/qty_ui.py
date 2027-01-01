"""تعديلات كميات الفواتير بعد الصرف: كشف للمخزن والمراجع والمدير، ونافذة «راحت فين»، وورقة المخزن (نفس MainWindow.QtyReq.cs)."""
from PySide6.QtCore import Qt
from PySide6.QtWidgets import QComboBox, QDialog, QHBoxLayout, QLabel, QVBoxLayout

from .. import qtyreq as qr, services as sv
from . import cycle_widgets as cw, table_tools as tt, theme
from .transfer_ui import ask_reason, q3

PICK = "— اختار الناقص راح فين —"


def sg(v): return ("+" if v > 0 else "") + q3(v)


def print_paper(parent, did):
    from .. import cycle as cy
    d = cy.get_delivery(did); q = qr.of([did])
    if not q: raise ValueError("مفيش كمية اتعدّلت في الإذن ده")
    h = cw.document_html("إذن تعديل كمية منصرفة", d.number, [("العميل / الوكيل", d.customer.name if d.customer else ""), ("التصريح", d.permit.number if d.permit else ""), ("إذن المخزن", d.cp_number),
                         ("الفاتورة", d.invoice.number if d.invoice else ""), ("تاريخ الصرف", cw.dmy(d.date)), ("العربية", d.car), ("السائق", d.driver)],
                         ["م", "الكود", "الصنف", "كانت (كرتونة)", "بقت (كرتونة)", "الفرق", "مين عدّل", "الوقت", "السبب", "الناقص راح فين"],
                         [(i, r["code"], r["name"], q3(r["old"]), q3(r["new"]), sg(r["new"] - r["old"]), r["user"], f"{r['at']:%d/%m/%Y %H:%M}", r["reason"], r["place"]) for i, r in enumerate(q, 1)],
                         [("إجمالي الفرق (كرتونة)", sg(sum(r["new"] - r["old"] for r in q)))], ("المبيعات", "أمين المخزن", "المراجعة", "المدير"))
    tt.print_html(parent, f"تعديل كمية {d.number}", h, landscape=True)


class SettleDialog(QDialog):
    """كل كمية اتعدّلت في الإذون دي: الناقص راح فين."""
    def __init__(self, user, dids, rows, parent=None):
        super().__init__(parent); self.user = user; self.dids = dids; self.box = {}; self.setLayoutDirection(Qt.RightToLeft); self.setWindowTitle("كميات اتعدّلت بعد الصرف"); self.setMinimumWidth(760); v = QVBoxLayout(self)
        for r in rows:
            l = QLabel(f"إذن {r['delivery']} — {r['code']} {r['name']}: كانت {q3(r['old'])} بقت {q3(r['new'])} كرتونة  ({r['user']}: {r['reason']})"); l.setWordWrap(True); l.setStyleSheet("font-weight:600"); v.addWidget(l)
            if r["new"] < r["old"]: c = QComboBox(); c.addItems([PICK, qr.PL_STOCK, qr.PL_LOST]); self.box[r["id"]] = c; v.addWidget(c)
            else: x = QLabel(f"زيادة {q3(r['new'] - r['old'])} كرتونة — هتتخصم من الرصيد"); x.setStyleSheet("color:#B45309;font-weight:bold"); v.addWidget(x)
        v.addWidget(theme.hint("سليمة: ترجع للرصيد. ضاعت: الرصيد مايزيدش. وفي الحالتين الناقص بيفضل باقي في التصريح: يتصرف بإذن جديد أو يتقفل."))
        self.err = QLabel(""); self.err.setStyleSheet(f"color:{theme.RED};font-weight:bold"); v.addWidget(self.err)
        h = QHBoxLayout(); h.addStretch(); h.addWidget(theme.btn("رجوع", "", self.reject)); h.addWidget(theme.btn("✓ تأكيد", "primary", self.ok)); v.addLayout(h)

    def ok(self):
        try: qr.settle(self.user, self.dids, {i: c.currentText() for i, c in self.box.items()})
        except ValueError as e: self.err.setText(str(e)); return
        self.accept()


def settle(parent, user, dids) -> bool:
    """True = مفيش كميات معلّقة (أو اتأكدت كلها)."""
    l = qr.pending(dids); return not l or bool(SettleDialog(user, list(dids), l, parent).exec())


class QtyDialog(QDialog):
    def __init__(self, user, news=False, parent=None):
        super().__init__(parent); self.user = user; self.news = news; self.setLayoutDirection(Qt.RightToLeft); self.resize(1280, 560); v = QVBoxLayout(self)
        self.setWindowTitle("كميات اتعدّلت في فواتير" if news else "تعديلات كميات الفواتير (آخر 60 يوم)")
        self.t = cw.table(["الوقت", "الإذن", "الفاتورة", "العميل", "الكود", "كانت", "بقت", "الفرق", "مين عدّل", "السبب", "المخزن", "المدير"], (125, 80, 80, 170, 120, 70, 70, 70, 95, 160, 170, 150), multi=False); v.addWidget(self.t, 1)
        h = QHBoxLayout(); B = lambda s, k, f: h.addWidget(theme.btn(s, k, lambda: self.run(f))); B("🖨 ورقة التعديل", "", lambda r: print_paper(self, r["delivery_id"]))
        if sv.has_perm(user, "warehouse_issue") or sv.has_perm(user, "delivery_review"): B("📦 تأكيد الكمية (المخزن — اختياري)", "gold", self.settle)
        if user.is_admin: B("✓ المدير: موافق", "green", lambda r: (qr.manager(user, [r["delivery_id"]], True), self.load())); B("✗ المدير: رفض", "danger", self.refuse)
        h.addStretch(); v.addLayout(h); self.err = QLabel(""); self.err.setStyleSheet(f"color:{theme.RED};font-weight:bold"); v.addWidget(self.err)
        v.addWidget(theme.hint("الفاتورة اللي كميتها اتعدّلت بتبقى نهائية لما المراجع والمدير يوافقوا الاتنين — بأي ترتيب. رد المخزن اختياري: لو ماردش، المراجع بيحدد وهو بيعتمد."))
        h = QHBoxLayout(); h.addStretch(); h.addWidget(theme.btn("بعدين" if news else "إغلاق", "", self.reject))
        if news: h.addWidget(theme.btn("✓ اطّلعت", "primary", lambda: (qr.seen(self.user, self.rows), self.accept())))
        v.addLayout(h); self.load()

    def load(self):
        self.rows = qr.news(self.user) if self.news else qr.log(self.user)
        cw.fill(self.t, [dict(id=r["id"], at=f"{r['at']:%d/%m/%Y %H:%M}", d=r["delivery"], i=r["invoice"], c=r["customer"], k=r["code"], o=q3(r["old"]), n=q3(r["new"]), f=sg(r["new"] - r["old"]), u=r["user"], w=r["reason"], s=qr.st_text(r), m=qr.mgr_text(r)) for r in self.rows],
                [("at", ""), ("d", "b"), ("i", ""), ("c", "r"), ("k", ""), ("o", ""), ("n", ""), ("f", ""), ("u", ""), ("w", "r"), ("s", ""), ("m", "")])

    def run(self, f):
        i = cw.current_id(self.t); r = next((x for x in self.rows if x["id"] == i), None)
        if not r and len({x["delivery_id"] for x in self.rows}) == 1: r = self.rows[0]
        if not r: self.err.setText("دوس على سطر من الجدول الأول"); return
        self.err.setText("")
        try: f(r)
        except ValueError as e: self.err.setText(str(e))

    def settle(self, r):
        if not qr.pending([r["delivery_id"]]): raise ValueError("التعديل ده متأكد خلاص")
        if settle(self, self.user, [r["delivery_id"]]): self.load()

    def refuse(self, r):
        w = ask_reason(self, f"رفض تعديل الكمية — إذن {r['delivery']}", "سبب الرفض *")
        if w: qr.manager(self.user, [r["delivery_id"]], False, w); self.load()


def button(page):
    def go():
        if not qr.log(page.user): theme.info(page, "مفيش كميات اتعدّلت في آخر 60 يوم"); return
        QtyDialog(page.user, False, page).exec(); page.reload()
    return theme.btn("🔁 تعديلات الكميات", "", go)
